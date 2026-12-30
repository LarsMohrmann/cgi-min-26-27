using Landscape;
using OpenTK.Mathematics;

namespace Village;

// A hole in the wall of a house: a window or the door. X: along the wall, Half: half of its width
internal readonly record struct Opening(Side Side, float X, float Half, float Bottom, float Top, bool IsDoor)
{
    public Vector3 Middle => Side.At(X, (Bottom + Top) / 2, -Room.WallThickness / 2);
    public float Area => 2 * Half * (Top - Bottom);
}

// The ground floor of a house one can enter. Its walls have real holes. The glass in them has only one side: from outside one sees the
// panes, from inside back-face culling removes them, and one looks through the hole at the village.
internal sealed class Room
{
    public const float WallThickness = 0.3f, Floor = 0.12f;     // Floor: above GroundHeight

    public Building Building { get; }
    public Opening[] Openings { get; }
    public Door Door { get; }
    public float Ceiling { get; }
    public Matrix4 ToWorld { get; }
    public Matrix4 ToRoom { get; }

    public Room(Building building, IEnumerable<Opening> openings, float ceiling)
    {
        (Building, Openings, Ceiling) = (building, openings.ToArray(), ceiling);
        Vector2 p = building.WorldPosition;
        ToWorld = Matrix4.CreateRotationY(building.Radians) * Matrix4.CreateTranslation(p.X, Buildings.GroundHeight, p.Y);
        ToRoom = ToWorld.Inverted();
        Door = new Door(building, Openings.Single(o => o.IsDoor));
    }

    public Vector2 InnerSize => Building.Size - new Vector2(2 * WallThickness);

    public bool Contains(Vector3 world)
    {
        Vector3 p = Vector3.TransformPosition(world, ToRoom);
        return MathF.Abs(p.X) < InnerSize.X / 2 && MathF.Abs(p.Z) < InnerSize.Y / 2 && p.Y > 0 && p.Y < Ceiling;
    }
}

// A door that swings into the room until it almost lies at the wall. No OpenGL here, so it can be tested.
internal sealed class Door
{
    private const float Seconds = 0.9f, OpenAngle = 2.85f, Reach = 2.4f;

    private readonly float _angle;              // of the closed door
    private readonly Obstacle _obstacle;
    private float _time;                        // 0 = closed, 1 = open

    public Vector3 Hinge { get; }
    public Vector2 Middle { get; }
    public Vector2 Size { get; }
    public bool IsOpen { get; private set; }    // or on its way there

    public Door(Building building, Opening opening)
    {
        Side side = opening.Side;
        Vector2 World(Vector3 local) => building.WorldPosition + Obstacle.Turn(local.Xz, building.Radians);
        Vector2 hinge = World(side.At(opening.X - opening.Half, 0, -Room.WallThickness));
        Hinge = new Vector3(hinge.X, Buildings.GroundHeight + opening.Bottom, hinge.Y);
        Middle = World(side.At(opening.X, 0, -Room.WallThickness / 2));
        Size = new Vector2(2 * opening.Half, opening.Top - opening.Bottom);
        _angle = building.Radians + MathF.Atan2(side.Normal.X, side.Normal.Z);
        _obstacle = new Obstacle(Middle, 0, new Vector2(opening.Half, Room.WallThickness / 2), _angle);
    }

    // 0 = closed, 1 = open; it begins and ends slowly
    public float Amount => _time * _time * (3 - 2 * _time);
    public bool IsMoving => _time > 0 && _time < 1;
    public float Angle => _angle + OpenAngle * Amount;

    // Nobody walks through it before it is half open
    public Obstacle? Blocking => IsOpen && _time > 0.5f ? null : _obstacle;

    // Is somebody close to it, and looks at it?
    public bool IsInReach(Vector3 eye, Vector3 forward)
    {
        Vector2 way = Middle - eye.Xz;
        return way.Length < Reach && (way.Length < 0.6f || Vector2.Dot(way.Normalized(), forward.Xz.Normalized()) > 0.6f);
    }

    // It does not close where somebody stands
    public void Toggle(Vector2 body)
    {
        if (!IsOpen || !_obstacle.Touches(body, Walker.BodyRadius)) IsOpen = !IsOpen;
    }

    public void OpenAtOnce() => (IsOpen, _time) = (true, 1);

    public void Update(float deltaTime) => _time = Math.Clamp(_time + (IsOpen ? deltaTime : -deltaTime) / Seconds, 0, 1);
}
