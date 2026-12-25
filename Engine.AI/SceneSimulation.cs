using Engine.Physics;
using Engine.Scenes;
using OpenTK.Mathematics;

namespace Engine.AI;

// Brings a scene to life: spin, move and the physics of its nodes. The state only depends on the time since
// the start, not on the frame rate: the same moment always looks the same on the same computer.
public sealed class SceneSimulation : IDisposable
{
    private const double PhysicsStep = 1.0 / 60.0;

    private readonly PhysicsWorld? _physics;
    private readonly List<(SceneNode Node, NodeData Data)> _animated;
    private long _physicsSteps;

    public SceneSimulation(BuiltScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        _animated = scene.Nodes.Where(n => n.Value.Spin is not null || n.Value.Move is not null).Select(n => (n.Key, n.Value)).ToList();
        if (scene.Colliders.Count == 0) return;

        _physics = new PhysicsWorld(scene.File.Data.Gravity ?? new Vector3(0, -9.81f, 0));
        foreach ((SceneNode node, Collider collider) in scene.Colliders)
        {
            NodeData data = scene.Nodes[node];
            BodyData body = data.Body!;
            float friction = body.Friction ?? 0.5f, bounciness = body.Bounciness ?? 0;
            if (body.Type == BodyTypeData.Dynamic)
                _physics.AddDynamic(node, collider, body.Mass ?? 1, friction, bounciness, body.Velocity ?? Vector3.Zero);
            else if (data.Spin is not null || data.Move is not null)
                _physics.AddMoved(node, collider, friction, bounciness);
            else
                _physics.AddFixed(node, collider, friction, bounciness);
        }
    }

    // Seconds since the start
    public double Time { get; private set; }

    // Moves the time forward. The physics always runs in steps of the same length, whatever seconds is.
    public void Advance(double seconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(seconds);
        Time += seconds;

        if (_physics is not null)
        {
            // the small addition makes up for rounding errors, e.g. 0.49999999 steps too few
            double steps = Time / PhysicsStep + 1e-6;
            while (_physicsSteps < (long)steps)
            {
                _physicsSteps++;
                Animate(_physicsSteps * PhysicsStep);       // elevators push while they move
                _physics.Step((float)PhysicsStep);
            }
            _physics.ApplyPoses((float)(steps - _physicsSteps));
        }
        Animate(Time);
    }

    private void Animate(double time)
    {
        foreach ((SceneNode node, NodeData data) in _animated)
        {
            if (data.Spin is not null)
            {
                Vector3 start = (data.RotationDegrees ?? Vector3.Zero) * (MathF.PI / 180);
                // whole turns are left out, they would only cost precision
                Vector3 speed = data.Spin.DegreesPerSecond;
                double degreesPerSecond = speed.Length;
                float angle = (float)(degreesPerSecond * time % 360 * Math.PI / 180);
                node.Rotation = degreesPerSecond == 0 ? Quaternion.FromEulerAngles(start)
                    : Quaternion.FromEulerAngles(start) * Quaternion.FromAxisAngle(speed.Normalized(), angle);
            }
            if (data.Move is not null) node.Position = PositionOnPath(data.Position ?? Vector3.Zero, data.Move, time);
        }
    }

    private static Vector3 PositionOnPath(Vector3 start, MoveData move, double time)
    {
        MoveModeData mode = move.Mode ?? MoveModeData.PingPong;
        List<Vector3> points = [start, .. move.Points];
        if (mode == MoveModeData.Loop) points.Add(start);

        double length = 0;
        for (int i = 1; i < points.Count; i++) length += Vector3.Distance(points[i - 1], points[i]);

        double way = time * (move.Speed ?? 1);
        way = mode switch
        {
            MoveModeData.Once => Math.Min(way, length),
            MoveModeData.Loop => way % length,
            _ => length - Math.Abs(way % (2 * length) - length)     // there and back: 0 ... length ... 0
        };

        for (int i = 1; i < points.Count; i++)
        {
            double part = Vector3.Distance(points[i - 1], points[i]);
            if (way <= part) return part == 0 ? points[i] : Vector3.Lerp(points[i - 1], points[i], (float)(way / part));
            way -= part;
        }
        return points[^1];
    }

    public void Dispose() => _physics?.Dispose();
}
