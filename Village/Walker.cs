using Landscape;
using OpenTK.Mathematics;

namespace Village;

// All obstacles, sorted into squares: only those in the square where somebody walks have to be checked.
internal sealed class ObstacleGrid
{
    private const float Size = 8;
    private readonly Dictionary<Vector2i, List<Obstacle>> _squares = new();

    public ObstacleGrid(IEnumerable<Obstacle> obstacles)
    {
        foreach (Obstacle obstacle in obstacles)
        {
            // everything that reaches into a square belongs to it, with room for the body
            Vector2 reach = new(obstacle.HalfSize.Length + obstacle.Radius + Walker.BodyRadius + 0.2f);
            Vector2i from = Square(obstacle.Center - reach), to = Square(obstacle.Center + reach);
            for (int x = from.X; x <= to.X; x++)
                for (int z = from.Y; z <= to.Y; z++)
                {
                    if (!_squares.TryGetValue(new(x, z), out List<Obstacle>? square)) _squares[new(x, z)] = square = new();
                    square.Add(obstacle);
                }
        }
    }

    public List<Obstacle> Near(Vector2 p) => _squares.GetValueOrDefault(Square(p)) ?? [];

    private static Vector2i Square(Vector2 p) => new((int)MathF.Floor(p.X / Size), (int)MathF.Floor(p.Y / Size));
}

// Somebody who walks through the village, like the Walker of Landscape. Buildings, walls, fences, trees and water stop him or
// her, and so does the end of the map. No keyboard and no OpenGL here, so it can be tested.
internal sealed class Walker(Terrain terrain, ObstacleGrid obstacles, IReadOnlyList<OpenHouse>? houses = null)
{
    public const float BodyRadius = 0.25f, EyeHeight = 1.58f;
    private const float Speed = 2.6f, FastSpeed = 6;        // meters per second
    private const float MaxDepth = 0.3f;                    // of the water
    public const float HighestStep = 0.5f;                  // e.g. from the jetty into the water
    private const float LongestStep = 0.1f;                 // shorter than the body, so nobody jumps through a wall
    private const float MaxPitch = 1.5f;
    private const float ExitSize = 9;                       // how far from the middle of an exit one still notices it

    private Vector2 _velocity;
    private float _ground;                                  // follows _floor a little later, so steps are soft
    private float _floor;                                   // below the feet
    private readonly IReadOnlyList<OpenHouse> _houses = houses ?? [];

    // What moves by itself: the people
    public Func<IEnumerable<Obstacle>> Moving { get; set; } = () => [];

    public Vector2 Position { get; private set; }           // x and z
    public float Yaw { get; private set; }                  // 0 = looking to the north (-z), as in MouseCamera
    public float Pitch { get; private set; }

    // The number of the way out of the village where the last step was stopped, otherwise null
    public int? Exit { get; private set; }

    public Vector3 Eye => new(Position.X, _ground + EyeHeight, Position.Y);
    public Vector3 Forward => new(MathF.Sin(Yaw) * MathF.Cos(Pitch), MathF.Sin(Pitch), -MathF.Cos(Yaw) * MathF.Cos(Pitch));

    // Begins here, or at the nearest free place
    // feet: which floor, if there are two above each other
    public void Place(Vector2 position, Vector3 direction, float feet = Buildings.GroundHeight)
    {
        _floor = feet;
        Position = position;
        for (int i = 1; !IsFree(Position) && i < 200000; i++)
        {
            // a spiral around the wanted place
            (float sin, float cos) = MathF.SinCos(i * 2.4f);
            Position = position + new Vector2(sin, cos) * 0.15f * MathF.Sqrt(i);
        }
        _velocity = Vector2.Zero;
        _ground = _floor = Ground(Position);
        Exit = null;
        Yaw = MathF.Atan2(direction.X, -direction.Z);
        Pitch = MathF.Asin(Math.Clamp(direction.Normalized().Y, -0.99f, 0.99f));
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

        Exit = null;
        Vector2 way = _velocity * deltaTime;
        int steps = (int)MathF.Ceiling(way.Length / LongestStep);
        for (int i = 0; i < steps; i++) Step(way / steps);
        _ground = MathHelper.Lerp(_ground, _floor, 1 - MathF.Exp(-10 * deltaTime));
    }

    private void Step(Vector2 way)
    {
        // If it does not go on, only to the east or west, or only to the north or south: so one slides along the bank
        foreach (Vector2 part in new[] { way, new Vector2(way.X, 0), new Vector2(0, way.Y) })
        {
            // An obstacle pushes the body away, so one slides along it. In a corner there are two: therefore repeat it.
            Vector2 next = Position + part;
            for (int i = 0; i < 4; i++)
                foreach (Obstacle obstacle in Near(next)) next += obstacle.Push(next, BodyRadius);

            if (!terrain.IsOnMap(next)) Exit ??= NearestExit(next);
            if (!IsFree(next) || MathF.Abs(Ground(next) - _floor) > HighestStep) continue;
            Position = next;
            _floor = Ground(next);
            return;
        }
    }

    private static int? NearestExit(Vector2 p)
    {
        for (int i = 0; i < Layout.Exits.Length; i++)
            if ((Layout.ToWorld(Layout.Exits[i]) - p).Length < ExitSize) return i;
        return null;
    }

    internal bool IsFree(Vector2 p) => terrain.IsOnMap(p) && Ground(p) > -MaxDepth
        && !Near(p).Any(obstacle => obstacle.Touches(p, BodyRadius));

    // What stands on the same floor, with the doors that are closed now
    private IEnumerable<Obstacle> Near(Vector2 p)
    {
        IEnumerable<Obstacle> near = _houses.FirstOrDefault(house => house.IsUpstairs(p, _floor))?.UpstairsObstacles ?? obstacles.Near(p);
        return near.Concat(Moving()).Concat(_houses.SelectMany(house => house.Doors).Where(door => MathF.Abs(door.Hinges[0].Y - _floor) < 1.5f).Select(door => door.Blocking).OfType<Obstacle>());
    }

    private float Ground(Vector2 p)
    {
        float height = MathF.Max(terrain.Height(p), Buildings.FloorAt(p) ?? float.MinValue);
        foreach (OpenHouse house in _houses) height = MathF.Max(height, house.FloorAt(p, _floor) ?? float.MinValue);
        return height;
    }
}
