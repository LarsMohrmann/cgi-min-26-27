using OpenTK.Mathematics;

namespace Landscape;

// When and where does lightning strike? The time is divided into parts of 9 seconds with one stroke each, at a random moment.
// Always the same for the same time, so there is nothing to store.
internal readonly record struct Lightning(float Strength, float Angle, int Seed)
{
    private const float Period = 9;

    // Where it strikes, seen from everywhere: so far away that walking changes nothing. Angle 0 = north (-z).
    public Vector3 Direction => new Vector3(MathF.Sin(Angle), 0.45f, -MathF.Cos(Angle)).Normalized();

    public static Lightning At(float time)
    {
        int seed = (int)MathF.Floor(time / Period);
        var random = new Random(seed);
        float begin = 1 + 6 * random.NextSingle();
        float angle = 1.9f * (random.NextSingle() - 0.5f);      // mostly behind the lake
        float t = time - seed * Period - begin;

        // Two flashes shortly after each other. Not more: fast flickering is unpleasant and for some people dangerous.
        float strength = Flash(t) + 0.6f * Flash(t - 0.38f);
        return new Lightning(strength < 0.01f ? 0 : strength, angle, seed);
    }

    // suddenly bright, then slowly dark
    private static float Flash(float t) => t < 0 ? 0 : MathF.Exp(-7 * t);
}
