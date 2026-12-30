using Landscape;
using OpenTK.Mathematics;

namespace Village;

// A door that swings into the room until it almost lies at the wall. It has one leaf, or two (Hinges). No OpenGL here, so it can be tested.
internal sealed class Door
{
    private const float Seconds = 0.9f, OpenAngle = 2.85f, Reach = 2.4f;

    private readonly float _angle;              // of the closed door
    private readonly Obstacle _obstacle;
    private float _time;                        // 0 = closed, 1 = open

    public Vector3[] Hinges { get; }            // one for every leaf
    public float[] Ends { get; }                // where they are: -1 = at the left side, 1 = at the right side
    public Vector2 Middle { get; }
    public Vector2 Size { get; }                // of one leaf
    public float Arch { get; }                  // so much lower is the leaf at its hinge
    public bool IsOpen { get; private set; }    // or on its way there

    // thickness: of the wall the door is in. It swings to the back of the wall, away from the normal of its side
    public Door(Building building, Opening opening, float thickness, params float[] ends)
    {
        Side side = opening.Side;
        Ends = ends;
        Vector2 World(Vector3 local) => building.WorldPosition + Obstacle.Turn(local.Xz, building.Radians);
        Hinges = ends.Select(end =>
        {
            Vector2 hinge = World(side.At(opening.X + end * opening.Half, 0, -thickness));
            return new Vector3(hinge.X, Buildings.GroundHeight + opening.Bottom, hinge.Y);
        }).ToArray();
        Middle = World(side.At(opening.X, 0, -thickness / 2));
        Size = new Vector2(2 * opening.Half / Hinges.Length, opening.Top - opening.Bottom);
        Arch = opening.Arch;
        _angle = building.Radians + MathF.Atan2(side.Normal.X, side.Normal.Z);
        _obstacle = new Obstacle(Middle, 0, new Vector2(opening.Half, thickness / 2), _angle);
    }

    // 0 = closed, 1 = open; it begins and ends slowly
    public float Amount => _time * _time * (3 - 2 * _time);
    public bool IsMoving => _time > 0 && _time < 1;
    public float AngleOf(int leaf) => _angle + -Ends[leaf] * OpenAngle * Amount;

    // Nobody walks through it before it is half open
    public Obstacle? Blocking => IsOpen && _time > 0.5f ? null : _obstacle;

    // Is somebody close to it, and looks at it?
    public bool IsInReach(Vector3 eye, Vector3 forward)
    {
        Vector2 way = Middle - eye.Xz;
        return MathF.Abs(eye.Y - Hinges[0].Y - Walker.EyeHeight) < 1 && way.Length < Reach && (way.Length < 0.6f || Vector2.Dot(way.Normalized(), forward.Xz.Normalized()) > 0.6f);
    }

    // It does not close where somebody stands
    public void Toggle(Vector2 body)
    {
        if (!IsOpen || !_obstacle.Touches(body, Walker.BodyRadius)) IsOpen = !IsOpen;
    }

    public void OpenAtOnce() => (IsOpen, _time) = (true, 1);

    public void Update(float deltaTime) => _time = Math.Clamp(_time + (IsOpen ? deltaTime : -deltaTime) / Seconds, 0, 1);
}
