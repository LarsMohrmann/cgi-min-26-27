using Engine.OpenGL;

namespace Engine.UI;

// A graphic for frames, panels and buttons that can be stretched to any size ("9-slice", "9-patch").
// The texture is cut into 3 x 3 parts by four borders (in texture pixels):
//
//   +----+------------+----+
//   | TL |    top     | TR |    corners: always the same size
//   +----+------------+----+
//   |left|   center   |right|   edges: stretched in one direction
//   +----+------------+----+
//   | BL |   bottom   | BR |    center: stretched in both directions
//   +----+------------+----+
//
// So rounded corners and the border keep their shape, however large the element is.
public sealed class NineSlice
{
    public NineSlice(Texture texture, int border) : this(texture, border, border, border, border) { }

    public NineSlice(Texture texture, int left, int top, int right, int bottom)
    {
        Texture = texture ?? throw new ArgumentNullException(nameof(texture));
        if (left < 0 || top < 0 || right < 0 || bottom < 0 || left + right > texture.Width || top + bottom > texture.Height)
            throw new ArgumentException("The borders do not fit into the texture.");
        Left = left;
        Top = top;
        Right = right;
        Bottom = bottom;
    }

    public Texture Texture { get; }

    // borders in texture pixels
    public int Left { get; }
    public int Top { get; }
    public int Right { get; }
    public int Bottom { get; }

    // Size of one texture pixel of the corners in canvas units (2 = corners twice as large).
    public float BorderScale { get; set; } = 1.0f;
}
