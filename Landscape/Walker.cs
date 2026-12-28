using OpenTK.Mathematics;

namespace Landscape;

// Somebody who walks through the landscape: the eyes follow the ground; trees, walls, deep water and steep slopes stop him or
// her. No keyboard and no OpenGL here, so it can be tested.
internal sealed class Walker(Obstacles obstacles)
{
    public const float BodyRadius = 0.25f, EyeHeight = 1.65f;
    private const float Speed = 1.8f, FastSpeed = 4.5f;     // meters per second
    private const float MaxDepth = 0.3f;                    // of the water
    private const float SteepNormal = 0.8f;                 // y of the normal: about 37 degrees
    private const float LongestStep = 0.1f;                 // shorter than the body, so nobody jumps through a wall
    private const float MaxPitch = 1.5f;

    private Vector2 _velocity;
    private float _ground;

    public Vector2 Position { get; private set; }           // x and z
    public float Yaw { get; private set; }                  // 0 = looking to the north (-z), as in MouseCamera
    public float Pitch { get; private set; }

    public Vector3 Eye => new(Position.X, _ground + EyeHeight, Position.Y);
    public Vector3 Forward => new(MathF.Sin(Yaw) * MathF.Cos(Pitch), MathF.Sin(Pitch), -MathF.Cos(Yaw) * MathF.Cos(Pitch));

    // Begins here, or at the nearest free place
    public void Place(Vector2 position, Vector3 direction)
    {
        Position = position;
        for (int i = 1; !IsFree(Position) && i < 4000; i++)
        {
            // a spiral around the wanted place
            (float sin, float cos) = MathF.SinCos(i * 2.4f);
            Position = position + new Vector2(sin, cos) * 0.15f * MathF.Sqrt(i);
        }
        _velocity = Vector2.Zero;
        _ground = Ground(Position);
        Yaw = MathF.Atan2(direction.X, -direction.Z);
        Pitch = MathF.Asin(direction.Normalized().Y);
    }

    public void Look(float right, float up)
    {
        Yaw += right;
        Pitch = Math.Clamp(Pitch + up, -MaxPitch, MaxPitch);
    }

    // right and forward: -1..1
    public void Walk(float right, float forward, bool isFast, float deltaTime)
    {
        (float sin, float cos) = MathF.SinCos(Yaw);
        Vector2 wanted = new Vector2(sin, -cos) * forward + new Vector2(cos, sin) * right;
        if (wanted.Length > 1) wanted.Normalize();          // not faster diagonally
        // starting and stopping takes a moment
        _velocity = Vector2.Lerp(_velocity, wanted * (isFast ? FastSpeed : Speed), 1 - MathF.Exp(-9 * deltaTime));

        Vector2 way = _velocity * deltaTime;
        int steps = (int)MathF.Ceiling(way.Length / LongestStep);
        for (int i = 0; i < steps; i++) Step(way / steps);
        _ground = MathHelper.Lerp(_ground, Ground(Position), 1 - MathF.Exp(-10 * deltaTime));
    }

    private void Step(Vector2 way)
    {
        // Not further into the lake and not up a steep slope: only the part of the way along the slope remains.
        Vector3 normal = Terrain.Normal(Position.X, Position.Y);
        Vector2 downhill = normal.Xz.LengthSquared > 0 ? normal.Xz.Normalized() : Vector2.Zero;
        float down = Vector2.Dot(way, downhill);
        bool isDeep = Terrain.Height(Position.X + way.X, Position.Y + way.Y) < -MaxDepth;
        if (isDeep && down > 0 || normal.Y < SteepNormal && down < 0) way -= downhill * down;

        // An obstacle pushes the body away, so one slides along it. In a corner there are two: therefore repeat it.
        Vector2 next = Position + way;
        for (int i = 0; i < 4; i++)
            foreach (Obstacle obstacle in obstacles.Near(next)) next += obstacle.Push(next, BodyRadius);
        if (IsFree(next)) Position = next;
    }

    private bool IsFree(Vector2 p) => Terrain.Contains(p) && Terrain.Height(p.X, p.Y) > -MaxDepth - 0.05f
        && !obstacles.Near(p).Any(obstacle => obstacle.Touches(p, BodyRadius));

    private static float Ground(Vector2 p) => MathF.Max(Terrain.Height(p.X, p.Y), Huts.FloorAt(p) ?? float.MinValue);
}
