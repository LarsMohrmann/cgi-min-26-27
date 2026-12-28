using OpenTK.Mathematics;

namespace Tests;

internal static class Triangles
{
    // Does the line from one point to the other hit the triangle?
    public static bool Hit(Vector3 from, Vector3 to, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 d = to - from, ab = b - a, ac = c - a;
        Vector3 p = Vector3.Cross(d, ac);
        float determinant = Vector3.Dot(ab, p);
        if (MathF.Abs(determinant) < 1e-9f) return false;
        float u = Vector3.Dot(from - a, p) / determinant;
        Vector3 q = Vector3.Cross(from - a, ab);
        float v = Vector3.Dot(d, q) / determinant, t = Vector3.Dot(ac, q) / determinant;
        return u >= 0 && v >= 0 && u + v <= 1 && t is >= 0 and <= 1;
    }
}
