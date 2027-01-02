using Engine.Animation;
using Engine.Gltf;
using Engine.Materials.Deferred;
using Engine.OpenGL;
using Engine.Scenes;
using Landscape;
using OpenTK.Mathematics;

namespace Village;

// Somebody who lives in the village. The figure comes from a .glb file, see Assets/people.py. Angle: where they look, in degrees on
// the plan, 0 = north, clockwise. Who sits: the position is the middle of the seat
internal sealed record Villager(string Name, string Model, string Animation, Vector2 Position, float Angle)
{
    public bool LooksAtHero { get; init; }  // turns the head, see Gaze; Villagers.LookAtHero changes it during the game
    public TimeOfDay[]? Times { get; init; }    // only then they are here, null = always
    public bool Sits => Animation.StartsWith("Sitting");
    public Vector2[]? Way { get; init; }    // places on the plan where they walk again and again, in a circle
}

// Where somebody is who walks a closed way. The corners are round, because the way is a curve (Catmull-Rom spline). No OpenGL here.
internal sealed class Stroll
{
    // How fast the feet of "Walk_Loop" go over the ground: 1.3 meters in 1.33 seconds. With another speed they would slide,
    // so the animation is slowed down by the same Pace.
    public const float Pace = 0.85f, Speed = 0.975f * Pace;
    private const float Politeness = 1.3f;  // meters to somebody who stands in the way

    private readonly Vector2[] _points;     // on the curve, close to each other
    private float _walked, _speed;

    public Vector2 Position { get; private set; }
    public Vector2 Direction { get; private set; }
    public bool IsWaiting { get; private set; }

    public Stroll(Vector2[] corners)
    {
        var points = new List<Vector2>();
        for (int i = 0; i < corners.Length; i++)
        {
            Vector2 Corner(int k) => corners[(i + k + corners.Length) % corners.Length];
            for (float t = 0; t < 0.999f; t += 0.02f)
                points.Add(0.5f * (2 * Corner(0) + (Corner(1) - Corner(-1)) * t + (2 * Corner(-1) - 5 * Corner(0) + 4 * Corner(1) - Corner(2)) * t * t
                    + (3 * Corner(0) - Corner(-1) - 3 * Corner(1) + Corner(2)) * t * t * t));
        }
        points.Add(points[0]);
        _points = points.ToArray();
        Update(0, new Vector2(float.MaxValue));
    }

    public void Update(float deltaTime, Vector2 hero)
    {
        Vector2 toHero = hero - Position;
        // waits a little longer than necessary, so that nobody starts and stops all the time
        IsWaiting = toHero.Length < (IsWaiting ? Politeness + 0.3f : Politeness) && Vector2.Dot(toHero, Direction) > 0;
        _speed = MathHelper.Lerp(_speed, IsWaiting ? 0 : Speed, 1 - MathF.Exp(-8 * deltaTime));
        _walked += _speed * deltaTime;
        Position = At(_walked);
        Direction = (At(_walked + 0.5f) - Position).Normalized();
    }

    private Vector2 At(float distance)
    {
        distance %= Length;
        for (int i = 1; i < _points.Length; i++)
        {
            float piece = (_points[i] - _points[i - 1]).Length;
            if (distance <= piece) return Vector2.Lerp(_points[i - 1], _points[i], distance / piece);
            distance -= piece;
        }
        return _points[0];
    }

    public float Length => _points.Zip(_points.Skip(1), (a, b) => (b - a).Length).Sum();
}

// Turns the head of somebody softly to the hero who comes close, but not further than a neck can do it. Angles in radians, in the
// coordinates of the figure (looks along +z). No OpenGL here.
internal sealed class Gaze
{
    private const float Near = 5, Far = 6;                      // meters: begins to look, stops
    private const float MaxYaw = 0.8f, MaxUp = 0.35f, MaxDown = 0.25f;
    private const float Patience = 1.5f;                        // whoever is further aside is not followed any more
    private const float Quickness = 3.5f;

    private readonly Animator _animator;
    private readonly int _neck, _head;
    private readonly Vector3 _joint;                            // of the head, where the mesh was modelled
    private Vector2 _turn, _speed;                              // x = to the side, y = up, in addition to the animation
    private Quaternion _rotation = Quaternion.Identity;

    public bool IsAllowed { get; set; } = true;                 // depends on the story, e.g. not while somebody is angry
    public bool IsLooking { get; private set; }

    public Gaze(Animator animator, Skeleton skeleton)
    {
        _animator = animator;
        _neck = Array.FindIndex(skeleton.Bones, bone => bone.Name == "neck_01");
        _head = Array.FindIndex(skeleton.Bones, bone => bone.Name == "Head");
        _joint = skeleton.Bones[_head].ToBone.Inverted().Row3.Xyz;
    }

    // Where the face looks to
    public Vector3 Direction => Vector3.TransformVector(Vector3.UnitZ, _animator.Matrices[_head]).Normalized();

    // hero: the eyes, in the coordinates of the figure. After Animator.Update, the head turns in the next frame.
    public void Update(float deltaTime, Vector3 hero)
    {
        Vector3 eyes = Vector3.TransformPosition(_joint + new Vector3(0, 0.08f, 0), _animator.Matrices[_head]);
        Vector2 way = Angles(hero - eyes), animated = Angles(Vector3.Transform(Direction, _rotation.Inverted()));
        IsLooking = IsAllowed && (hero - eyes).Length < (IsLooking ? Far : Near) && MathF.Abs(way.X) < (IsLooking ? Patience + 0.15f : Patience);
        Vector2 goal = IsLooking ? new Vector2(Math.Clamp(way.X, -MaxYaw, MaxYaw), Math.Clamp(way.Y, -MaxDown, MaxUp)) - animated : Vector2.Zero;

        // like a spring that does not swing: begins and ends softly
        for (float rest = MathF.Min(deltaTime, 0.1f); rest > 0; rest -= 0.01f)
        {
            float step = MathF.Min(rest, 0.01f);
            _speed += (Quickness * Quickness * (goal - _turn) - 2 * Quickness * _speed) * step;
            _turn += _speed * step;
        }
        // first up or down, then to the side: so the head does not tilt
        Vector3 side = new(MathF.Cos(animated.X), 0, -MathF.Sin(animated.X));
        _rotation = Quaternion.FromAxisAngle(Vector3.UnitY, _turn.X) * Quaternion.FromAxisAngle(side, -_turn.Y);
        _animator.Turns[_neck] = Quaternion.Slerp(Quaternion.Identity, _rotation, 0.4f);
        _animator.Turns[_head] = Quaternion.Slerp(Quaternion.Identity, _rotation, 0.6f);
    }

    private static Vector2 Angles(Vector3 way) => new(MathF.Atan2(way.X, way.Z), MathF.Atan2(way.Y, way.Xz.Length));
}

// All people of the village: loads their figures and moves them.
internal sealed class Villagers : IDisposable
{
    private const float BodyRadius = 0.3f;
    private const float StandingPace = 0.5f;    // the animations are made for a game with fights, here nobody is in a hurry

    private sealed record Person(GltfResources Model, string Animation, Animator Animator, SceneNode Node, Stroll? Stroll, Gaze Gaze, TimeOfDay[]? Times)
    {
        public bool IsHere { get; set; } = true;
    }

    // In a room most of the light of the sky is missing: occlusion in the green channel, see GBufferMaterial.MaskMap
    private readonly Texture _roomLight = Texture.FromColor(0, 40, 0, 40);
    private readonly Dictionary<(string Name, bool IsInside), GltfResources> _models = new();
    private readonly List<Person> _people = new();
    private readonly Scene _scene;
    private readonly Terrain _terrain;

    // Nobody can walk through them
    public IEnumerable<Obstacle> Obstacles => _people.Where(person => person.IsHere).Select(person => new Obstacle(person.Node.Position.Xz, BodyRadius));

    public Villagers(Scene scene, Terrain terrain)
    {
        (_scene, _terrain) = (scene, terrain);
        foreach (Villager villager in Layout.Villagers)
        {
            Vector2 place = Layout.ToWorld(villager.Position);
            bool isInside = Buildings.FloorAt(place) is not null && Buildings.StepAt(place) is null;
            if (!_models.TryGetValue((villager.Model, isInside), out GltfResources? model))
            {
                _models[(villager.Model, isInside)] = model = GltfModel.Load(Path.Combine(AppContext.BaseDirectory, "Assets", villager.Model)).Upload();
                if (isInside)
                    foreach (GBufferMaterial material in model.Materials.Values) material.MaskMap = _roomLight;
            }

            var animator = new Animator(model.Skeleton!);
            animator.Play(model.Animations[villager.Animation]);
            animator.Time = 0.9f * _people.Count;       // not all in step
            SceneNode node = scene.Add(model.CreateNode(villager.Name, animator));
            float angle = MathHelper.DegreesToRadians(villager.Angle);
            Stand(node, place, new Vector2(MathF.Sin(angle), -MathF.Cos(angle)));
            _people.Add(new Person(model, villager.Animation, animator, node, villager.Way is null ? null : new Stroll(Layout.ToWorld(villager.Way)),
                new Gaze(animator, model.Skeleton!) { IsAllowed = villager.LooksAtHero }, villager.Times));
        }
    }

    private void Stand(SceneNode node, Vector2 place, Vector2 direction)
    {
        node.Position = new Vector3(place.X, MathF.Max(_terrain.Height(place), Buildings.FloorAt(place) ?? 0), place.Y);
        node.Rotation = Quaternion.FromAxisAngle(Vector3.UnitY, MathF.Atan2(direction.X, direction.Y));     // figures look along +z
    }

    // Does somebody turn the head to the hero who comes close? name: as in Layout.Villagers
    public void LookAtHero(string name, bool isAllowed) => _people.Single(person => person.Node.Name == name).Gaze.IsAllowed = isAllowed;

    // Who is in the village at this time?
    public void Show(TimeOfDay time)
    {
        foreach (Person person in _people)
        {
            bool isHere = person.Times?.Contains(time) ?? true;
            if (isHere && !person.IsHere) _scene.Add(person.Node);
            if (!isHere && person.IsHere) _scene.Root.RemoveChild(person.Node);
            person.IsHere = isHere;
        }
    }

    // hero: where the eyes of the hero are
    public void Update(float deltaTime, Vector3 hero)
    {
        foreach (Person person in _people)
        {
            if (person.Stroll is Stroll stroll)
            {
                stroll.Update(deltaTime, hero.Xz);
                Stand(person.Node, stroll.Position, stroll.Direction);
            }
            bool isWalking = person.Stroll is { IsWaiting: false };
            person.Animator.Play(person.Model.Animations[isWalking ? "Walk_Loop" : person.Animation]);
            person.Animator.Update(deltaTime * (isWalking ? Stroll.Pace : StandingPace));
            person.Gaze.Update(deltaTime, Vector3.TransformPosition(hero, person.Node.LocalMatrix.Inverted()));
        }
    }

    // Those who walk take their brush strokes with them. Like MovingDoors: place, middle and half of the size
    public IEnumerable<(Matrix4 Place, Vector3 Middle, Vector3 Half)> Walking() =>
        _people.Where(person => person.IsHere && person.Stroll is not null).Select(person => (person.Node.LocalMatrix, new Vector3(0, 0.95f, 0), new Vector3(0.45f, 1, 0.6f)));

    public void Dispose()
    {
        foreach (GltfResources model in _models.Values) model.Dispose();
        _roomLight.Dispose();
    }
}
