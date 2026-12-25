using BepuPhysics;
using BepuPhysics.Collidables;
using BepuUtilities.Memory;
using Engine.Scenes;
using Vector3 = OpenTK.Mathematics.Vector3;
using Quaternion = OpenTK.Mathematics.Quaternion;
using N = System.Numerics;

namespace Engine.Physics;

// Rigid body physics for nodes of the scene graph, calculated by the library BepuPhysics 2:
//   world.AddFixed(floor, new Collider.Box(...));       ground, walls
//   world.AddDynamic(ball, new Collider.Sphere(1));     falls, rolls, is pushed
//   world.AddMoved(platform, ...);                      moved by the program, pushes the others
// Then call Step with a constant time step (e.g. in FixedUpdate) and ApplyPoses before drawing.
// The nodes must not have a parent (except the root of the scene). Units: meters, kilograms, seconds.
// It uses one thread, so the same steps always lead to the same result on the same computer.
public sealed class PhysicsWorld : IDisposable
{
    // One node with the pose before and after the last step
    private sealed class Entry
    {
        public required SceneNode Node;
        public required BodyHandle Handle;
        public required Vector3 Offset;
        public required bool IsDynamic;
        public RigidPose Previous, Current;
    }

    private readonly BufferPool _pool = new();
    private readonly Simulation _simulation;
    private readonly CollidableProperty<Surface> _surfaces = new();
    private readonly List<Entry> _entries = new();
    private readonly List<Touch> _touches = new();
    private readonly List<(Touch Touch, float Speed)> _impacts = new();

    public PhysicsWorld() : this(new Vector3(0, -9.81f, 0)) { }

    public PhysicsWorld(Vector3 gravity)
    {
        // several small steps inside of every step keep stacks of boxes stable
        _simulation = Simulation.Create(_pool, new ContactCallbacks(_surfaces, _touches), new GravityCallbacks(ToNumerics(gravity)),
            new SolveDescription(velocityIterationCount: 2, substepCount: 8));
        _simulation.Timestepper.CollisionsDetected += (deltaTime, _) => FindImpacts(deltaTime);
    }

    // An object that never moves. friction: 0 = ice, 1 = rubber. bounciness: which part
    // of the speed is left after an impact, 0 = none, 1 = all; if two objects touch, the larger value counts.
    public void AddFixed(SceneNode node, Collider collider, float friction = 0.5f, float bounciness = 0)
    {
        (TypedIndex shape, Vector3 offset, _) = AddShape(collider, null);
        StaticHandle handle = _simulation.Statics.Add(new StaticDescription(PoseOf(node, offset), shape));
        _surfaces.Allocate(handle) = new Surface(friction, bounciness);
    }

    // An object the physics moves.
    public void AddDynamic(SceneNode node, Collider collider, float mass = 1.0f, float friction = 0.5f, float bounciness = 0,
                           Vector3 velocity = default)
    {
        if (!(mass > 0)) throw new ArgumentOutOfRangeException(nameof(mass));
        (TypedIndex shape, Vector3 offset, BodyInertia inertia) = AddShape(collider, mass);
        AddBody(node, offset, true, friction, bounciness, BodyDescription.CreateDynamic(
            PoseOf(node, offset), new BodyVelocity(ToNumerics(velocity)), inertia, shape, NeverSleep));
    }

    // An object the program moves, e.g. an elevator: set Position and Rotation of the node before every Step.
    // It pushes dynamic objects, but nothing can push it.
    public void AddMoved(SceneNode node, Collider collider, float friction = 0.5f, float bounciness = 0)
    {
        (TypedIndex shape, Vector3 offset, _) = AddShape(collider, null);
        AddBody(node, offset, false, friction, bounciness, BodyDescription.CreateKinematic(PoseOf(node, offset), shape, NeverSleep));
    }

    // Sleeping saves time in large worlds, but a sleeping object does not notice when a platform below it starts to move.
    private static BodyActivityDescription NeverSleep => new(-1);

    private void AddBody(SceneNode node, Vector3 offset, bool isDynamic, float friction, float bounciness, BodyDescription description)
    {
        BodyHandle handle = _simulation.Bodies.Add(description);
        _surfaces.Allocate(handle) = new Surface(friction, bounciness);
        _entries.Add(new Entry
        {
            Node = node, Handle = handle, Offset = offset, IsDynamic = isDynamic,
            Previous = description.Pose, Current = description.Pose
        });
    }

    // Moves the time forward by one step. Always use the same length, about 1/50 to 1/100 of a second.
    public void Step(float deltaTime)
    {
        // Moved objects get the velocity that leads them to their new place. If they were only put there,
        // they would not take along what stands on them.
        foreach (Entry entry in _entries.Where(e => !e.IsDynamic))
        {
            RigidPose target = PoseOf(entry.Node, entry.Offset);
            BodyReference body = _simulation.Bodies[entry.Handle];
            body.Velocity.Linear = (target.Position - entry.Current.Position) / deltaTime;
            body.Velocity.Angular = AngularVelocity(entry.Current.Orientation, target.Orientation, deltaTime);
        }

        _touches.Clear();
        _simulation.Timestep(deltaTime);
        Bounce();

        foreach (Entry entry in _entries)
        {
            BodyReference body = _simulation.Bodies[entry.Handle];
            // no rounding errors that add up over time
            if (!entry.IsDynamic) body.Pose = PoseOf(entry.Node, entry.Offset);
            entry.Previous = entry.Current;
            entry.Current = body.Pose;
        }
    }

    // Writes the positions into the dynamic nodes. The screen is usually drawn more often than the physics is
    // calculated: blend goes from 0 (before the last step) to 1 (after it), so that the movement looks smooth.
    public void ApplyPoses(float blend = 1.0f)
    {
        foreach (Entry entry in _entries.Where(e => e.IsDynamic))
        {
            N.Quaternion rotation = N.Quaternion.Slerp(entry.Previous.Orientation, entry.Current.Orientation, blend);
            N.Vector3 center = N.Vector3.Lerp(entry.Previous.Position, entry.Current.Position, blend);
            entry.Node.Rotation = new Quaternion(rotation.X, rotation.Y, rotation.Z, rotation.W);
            entry.Node.Position = ToOpenTk(center - N.Vector3.Transform(ToNumerics(entry.Offset), rotation));
        }
    }

    // ----- bouncing -----------------------------------------------------------------------------------
    // The springs of Bepu cannot reach a given bounciness, so it is calculated here with the law of
    // impact: speed after = bounciness * speed before, measured along the normal of the contact.

    // Impacts slower than this (in m/s) do not bounce, otherwise objects would never come to rest.
    private const float SlowestBounce = 0.5f;

    // Called by Bepu within the step: the contacts are known, but the velocities have not changed yet.
    private void FindImpacts(float deltaTime)
    {
        _impacts.Clear();
        foreach (Touch touch in _touches)
        {
            float speed = -SeparationSpeed(touch);
            bool reachesSurface = speed * deltaTime >= -touch.Depth;
            if (speed > SlowestBounce && reachesSurface) _impacts.Add((touch, speed));
        }
    }

    // After the step: the contacts have stopped the objects, now they get the speed for bouncing back.
    private void Bounce()
    {
        foreach ((Touch touch, float speed) in _impacts)
        {
            float now = SeparationSpeed(touch);
            float wanted = touch.Bounciness * speed;
            bool stopped = -now < 0.9f * speed;
            if (!stopped || now >= wanted) continue;

            // how much does a push of 1 change the speed? Depends on the masses and on where it hits.
            Push(touch, 1);
            float change = SeparationSpeed(touch) - now;
            if (change > 0) Push(touch, (wanted - now) / change - 1);
        }
    }

    // How fast the two contact points move apart (negative = towards each other)
    private float SeparationSpeed(Touch touch) => N.Vector3.Dot(touch.Normal,
        PointVelocity(touch.Pair.A, touch.Offset) - PointVelocity(touch.Pair.B, OffsetFromB(touch)));

    // The contact point relative to the center of B; Bepu gives it relative to A.
    private N.Vector3 OffsetFromB(Touch touch) => touch.Offset + Center(touch.Pair.A) - Center(touch.Pair.B);

    private N.Vector3 Center(CollidableReference collidable) => collidable.Mobility == CollidableMobility.Static
        ? _simulation.Statics[collidable.StaticHandle].Pose.Position
        : _simulation.Bodies[collidable.BodyHandle].Pose.Position;

    private N.Vector3 PointVelocity(CollidableReference collidable, N.Vector3 offset)
    {
        if (collidable.Mobility == CollidableMobility.Static) return N.Vector3.Zero;
        BodyVelocity velocity = _simulation.Bodies[collidable.BodyHandle].Velocity;
        return velocity.Linear + N.Vector3.Cross(velocity.Angular, offset);
    }

    private void Push(Touch touch, float strength)
    {
        if (touch.Pair.A.Mobility == CollidableMobility.Dynamic)
            _simulation.Bodies[touch.Pair.A.BodyHandle].ApplyImpulse(touch.Normal * strength, touch.Offset);
        if (touch.Pair.B.Mobility == CollidableMobility.Dynamic)
            _simulation.Bodies[touch.Pair.B.BodyHandle].ApplyImpulse(-touch.Normal * strength, OffsetFromB(touch));
    }

    // ----- helpers ------------------------------------------------------------------------------------

    private (TypedIndex Shape, Vector3 Offset, BodyInertia Inertia) AddShape(Collider collider, float? mass)
    {
        switch (collider)
        {
            case Collider.Sphere sphere:
                return Add(new Sphere(sphere.Radius), collider.Offset);
            case Collider.Box box:
                return Add(new Box(box.Size.X, box.Size.Y, box.Size.Z), collider.Offset);
            case Collider.ConvexHull hull:
                // the same corner appears in many triangles
                N.Vector3[] points = hull.Points.Distinct().Select(ToNumerics).ToArray();
                var convex = new ConvexHull(points, _pool, out N.Vector3 center);
                return Add(convex, collider.Offset + ToOpenTk(center));
            case Collider.Triangles mesh when mass is null:
                _pool.Take(mesh.Points.Length / 3, out Buffer<Triangle> triangles);
                // Bepu expects the corners clockwise
                for (int i = 0; i < triangles.Length; i++)
                    triangles[i] = new Triangle(ToNumerics(mesh.Points[i * 3]), ToNumerics(mesh.Points[i * 3 + 2]), ToNumerics(mesh.Points[i * 3 + 1]));
                return (_simulation.Shapes.Add(new BepuPhysics.Collidables.Mesh(triangles, N.Vector3.One, _pool)), collider.Offset, default);
            default:
                throw new ArgumentException("Triangles are only possible for objects that are not dynamic, use ConvexHull.");
        }

        (TypedIndex, Vector3, BodyInertia) Add<T>(T shape, Vector3 offset) where T : unmanaged, IConvexShape =>
            (_simulation.Shapes.Add(shape), offset, mass is float m ? shape.ComputeInertia(m) : default);
    }

    private static RigidPose PoseOf(SceneNode node, Vector3 offset)
    {
        var rotation = N.Quaternion.Normalize(new N.Quaternion(node.Rotation.X, node.Rotation.Y, node.Rotation.Z, node.Rotation.W));
        return new RigidPose(ToNumerics(node.Position) + N.Vector3.Transform(ToNumerics(offset), rotation), rotation);
    }

    private static N.Vector3 AngularVelocity(N.Quaternion from, N.Quaternion to, float deltaTime)
    {
        N.Quaternion difference = to * N.Quaternion.Conjugate(from);
        if (difference.W < 0) difference = N.Quaternion.Negate(difference);     // the shorter way
        var axis = new N.Vector3(difference.X, difference.Y, difference.Z);
        float sine = axis.Length();
        return sine < 1e-7f ? N.Vector3.Zero : axis / sine * (2 * MathF.Atan2(sine, difference.W) / deltaTime);
    }

    private static N.Vector3 ToNumerics(Vector3 v) => new(v.X, v.Y, v.Z);
    private static Vector3 ToOpenTk(N.Vector3 v) => new(v.X, v.Y, v.Z);

    public void Dispose()
    {
        _simulation.Dispose();
        _pool.Clear();
    }
}
