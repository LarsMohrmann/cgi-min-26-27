namespace Village;

// One stripe of the trim sheet, a texture with all materials below each other (see Assets/trimsheet.py). It has no end to the left
// and to the right, so a surface can be as long as it wants. Higher surfaces are made of several rows of the stripe.
// Top, Height: in pixels. Fit: one row is enough, the stripe is stretched to the width of a beam.
// Border: so much is left out above and below, in pixels. Otherwise the next stripe would shine through, on bright plaster even from
// far away.
// Shuffle: every row begins at another place of the stripe, otherwise one would see the same stones again and again.
internal sealed record Trim(int Top, int Height, bool Fit = false, bool Shuffle = true, float Border = 0.5f)
{
    private const float Size = 1024, PixelsPerMeter = 256;

    public static readonly Trim
        Plaster = new(0, 256, Shuffle: false, Border: 12),
        Stone = new(256, 256),
        Tiles = new(512, 192),
        Thatch = new(704, 128),
        Beam = new(832, 64, Fit: true),
        Plank = new(896, 64),
        Glass = new(960, 64, Shuffle: false);

    public bool IsWood => this == Beam || this == Plank;            // the grain goes along the longer side
    public float Meters => Height / PixelsPerMeter;

    public static float U(float meters) => meters * PixelsPerMeter / Size;

    // part: 0 = lower edge of the stripe, 1 = upper edge
    public float V(float part) => 1 - (Top + Border + (1 - part) * (Height - 2 * Border)) / Size;
}
