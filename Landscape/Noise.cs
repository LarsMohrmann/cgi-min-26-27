using OpenTK.Mathematics;

namespace Landscape;

// Random hills: smooth random values that are the same for the same place every time.
internal static class Noise
{
    // Gradient noise ("Perlin noise"), about -1..1, with hills of about the size 1. Every point of the grid has a
    // random slope; in between, the slopes of the four corners are mixed.
    public static float Gradient(Vector2 p)
    {
        int x = (int)MathF.Floor(p.X), y = (int)MathF.Floor(p.Y);
        var f = new Vector2(p.X - x, p.Y - y);
        float u = Fade(f.X), v = Fade(f.Y);
        float bottom = MathHelper.Lerp(Corner(x, y, f), Corner(x + 1, y, f - Vector2.UnitX), u);
        float top = MathHelper.Lerp(Corner(x, y + 1, f - Vector2.UnitY), Corner(x + 1, y + 1, f - Vector2.One), u);
        return MathHelper.Lerp(bottom, top, v) * 1.5f;
    }

    // Large hills with smaller hills on them, and so on: every octave has half the size and half the height.
    public static float Hills(Vector2 p, int octaves)
    {
        float sum = 0, height = 0.5f;
        for (int i = 0; i < octaves; i++)
        {
            sum += Gradient(p) * height;
            p = Turn(p) * 2;
            height *= 0.5f;
        }
        return sum;
    }

    // Mountains, 0..1: 1 - |noise| has sharp ridges where the noise is 0. Small ridges only grow on the large ones,
    // the valleys stay smooth.
    public static float Ridges(Vector2 p, int octaves)
    {
        float sum = 0, height = 0.5f, above = 1;
        for (int i = 0; i < octaves; i++)
        {
            float ridge = 1 - MathF.Min(MathF.Abs(Gradient(p)), 1);
            ridge *= ridge;
            sum += ridge * height * above;
            above = Math.Clamp(ridge * 1.6f, 0, 1);
            p = Turn(p) * 2.1f;
            height *= 0.42f;
        }
        return sum;
    }

    // every octave is turned, otherwise the directions of the grid would add up and become visible
    private static Vector2 Turn(Vector2 p) => new(p.X * 0.8f - p.Y * 0.6f + 17.3f, p.X * 0.6f + p.Y * 0.8f - 9.1f);

    private static float Fade(float t) => t * t * t * (t * (t * 6 - 15) + 10);

    private static float Corner(int x, int y, Vector2 toPoint)
    {
        uint n = (uint)x * 1597334673u ^ (uint)y * 3812015801u;
        n = (n ^ (n >> 15)) * 2246822519u;
        n ^= n >> 13;
        float angle = n / (float)uint.MaxValue * MathF.Tau;
        return MathF.Cos(angle) * toPoint.X + MathF.Sin(angle) * toPoint.Y;
    }
}
