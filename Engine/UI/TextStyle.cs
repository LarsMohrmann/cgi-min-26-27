using OpenTK.Mathematics;

namespace Engine.UI;

// Optional effects for text, all calculated from the distance field of the font.
public sealed record TextStyle
{
    // Outline around the letters in distance units: 0 = none, 0.1 = thin, 0.3 = thick (max. about 0.4).
    public float OutlineWidth { get; init; }
    public Vector4 OutlineColor { get; init; } = new(0, 0, 0, 1);

    // Shadow: the text is drawn a second time, moved and blurred, behind the text.
    // Offset in canvas units; (0, 0) = no shadow.
    public Vector2 ShadowOffset { get; init; }
    public Vector4 ShadowColor { get; init; } = new(0, 0, 0, 0.6f);

    // Blur of the shadow in distance units (0 = sharp, 0.2 = soft).
    public float ShadowSoftness { get; init; } = 0.15f;
}
