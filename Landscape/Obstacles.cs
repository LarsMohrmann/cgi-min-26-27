using OpenTK.Mathematics;

namespace Landscape;

// Something one cannot walk through, seen from above: a rectangle with round corners. Without HalfSize it is a circle.
internal readonly record struct Obstacle(Vector2 Center, float Radius, Vector2 HalfSize = default, float Angle = 0)
{
    // How far and in which direction must a circle move to leave the obstacle? Zero if they do not touch.
    public Vector2 Push(Vector2 center, float radius)
    {
        // into the coordinates of the rectangle, there the nearest point is easy to find
        Vector2 local = Turn(center - Center, -Angle);
        Vector2 away = local - Vector2.Clamp(local, -HalfSize, HalfSize);
        float distance = away.Length, missing = Radius + radius - distance;
        if (missing <= 0 || distance < 0.0001f) return Vector2.Zero;
        return Turn(away / distance * missing, Angle);
    }

    public bool Touches(Vector2 center, float radius)
    {
        Vector2 local = Turn(center - Center, -Angle);
        return (local - Vector2.Clamp(local, -HalfSize, HalfSize)).Length < Radius + radius - 0.001f;
    }

    // x and z of a rotation around the y axis, the same direction as Matrix4.CreateRotationY
    public static Vector2 Turn(Vector2 p, float angle)
    {
        (float sin, float cos) = MathF.SinCos(angle);
        return new(p.X * cos + p.Y * sin, p.Y * cos - p.X * sin);
    }
}

// All obstacles of the landscape. Plants are only looked up around the place where somebody walks.
internal sealed class Obstacles(IEnumerable<Obstacle> people)
{
    private const float Reach = 4;      // no plant is wider

    private readonly Obstacle[] _always = [.. Huts.Obstacles(), .. people];
    private readonly Dictionary<int, Obstacle[]> _plants = new();

    public IEnumerable<Obstacle> Near(Vector2 p)
    {
        IEnumerable<Obstacle> found = _always;
        // near the border of a tile also the plants of its neighbors
        foreach (int tile in new[] { (-1, -1), (1, -1), (-1, 1), (1, 1) }.Select(d => Terrain.TileAt(p + new Vector2(d.Item1, d.Item2) * Reach)).Distinct())
        {
            if (!_plants.TryGetValue(tile, out Obstacle[]? plants)) _plants[tile] = plants = Plants.Obstacles(tile).ToArray();
            found = found.Concat(plants);
        }
        return found;
    }
}
