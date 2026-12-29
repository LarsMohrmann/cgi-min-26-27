using OpenTK.Mathematics;

namespace Village;

// Distances to lines and areas, seen from above
internal static class Lines
{
    public static float Distance(Vector2 p, Vector2[] line)
    {
        float nearest = float.MaxValue;
        for (int i = 0; i + 1 < line.Length; i++) nearest = MathF.Min(nearest, DistanceSquared(p, line[i], line[i + 1]));
        return MathF.Sqrt(nearest);
    }

    // To the border of an area: positive inside, negative outside
    public static float DistanceInside(Vector2 p, Vector2[] area)
    {
        float distance = MathF.Sqrt(MathF.Min(MathF.Pow(Distance(p, area), 2), DistanceSquared(p, area[^1], area[0])));
        return Contains(area, p) ? distance : -distance;
    }

    // A line from p to the east crosses the border an odd number of times if p is inside
    public static bool Contains(Vector2[] area, Vector2 p)
    {
        bool isInside = false;
        for (int i = 0, k = area.Length - 1; i < area.Length; k = i++)
        {
            Vector2 a = area[i], b = area[k];
            if (a.Y > p.Y != b.Y > p.Y && p.X < a.X + (p.Y - a.Y) / (b.Y - a.Y) * (b.X - a.X)) isInside = !isInside;
        }
        return isInside;
    }

    private static float DistanceSquared(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 way = b - a;
        float t = Math.Clamp(Vector2.Dot(p - a, way) / way.LengthSquared, 0, 1);
        return (p - a - way * t).LengthSquared;
    }
}
