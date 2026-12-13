using OpenTK.Mathematics;

namespace Engine.UI;

// Anchor points relative to the parent rectangle: (0, 0) = top left, (1, 1) = bottom right.
// Any value in between works as well, e.g. new Vector2(0.5f, 0.25f).
public static class Anchor
{
    public static readonly Vector2 TopLeft = new(0.0f, 0.0f);
    public static readonly Vector2 Top = new(0.5f, 0.0f);
    public static readonly Vector2 TopRight = new(1.0f, 0.0f);
    public static readonly Vector2 Left = new(0.0f, 0.5f);
    public static readonly Vector2 Center = new(0.5f, 0.5f);
    public static readonly Vector2 Right = new(1.0f, 0.5f);
    public static readonly Vector2 BottomLeft = new(0.0f, 1.0f);
    public static readonly Vector2 Bottom = new(0.5f, 1.0f);
    public static readonly Vector2 BottomRight = new(1.0f, 1.0f);
}

// Describes where a UI element is, relative to its parent (like the RectTransform of Unity):
//   min = parent.Min + AnchorMin * parent.Size + OffsetMin
//   max = parent.Min + AnchorMax * parent.Size + OffsetMax
// AnchorMin == AnchorMax: the element hangs at one point of the parent and keeps its size.
// AnchorMin != AnchorMax: the element is stretched with the parent.
// Anchors are relative (0..1), offsets are in canvas units.
public readonly record struct UiRect(Vector2 AnchorMin, Vector2 AnchorMax, Vector2 OffsetMin, Vector2 OffsetMax)
{
    // The rectangle in canvas units, for a given parent rectangle.
    public Box2 Resolve(Box2 parent)
    {
        Vector2 min = parent.Min + AnchorMin * parent.Size + OffsetMin;
        Vector2 max = parent.Min + AnchorMax * parent.Size + OffsetMax;
        return new Box2(min, max);
    }

    // Fixed size at an anchor point. The element's own corner (or center) sits at the anchor:
    // At(Anchor.BottomRight, ...) puts the bottom right corner of the element into the bottom right
    // corner of the parent. The margin moves it away from the edges, towards the middle.
    public static UiRect At(Vector2 anchor, Vector2 size, Vector2 margin = default)
    {
        // 1 at the left/top edge, 0 in the middle, -1 at the right/bottom edge
        Vector2 direction = Vector2.One - 2.0f * anchor;
        Vector2 offsetMin = -anchor * size + margin * direction;
        return new UiRect(anchor, anchor, offsetMin, offsetMin + size);
    }

    // Fixed size at a position in canvas units (e.g. from Canvas.WorldToCanvas). The pivot says which
    // point of the element is at the position: (0.5, 1) = bottom center.
    public static UiRect AtPosition(Vector2 position, Vector2 size, Vector2 pivot)
    {
        Vector2 offsetMin = position - pivot * size;
        return new UiRect(Vector2.Zero, Vector2.Zero, offsetMin, offsetMin + size);
    }

    // Stretched between two relative points of the parent, e.g. Relative((0.7, 0), (1, 1)) = the right 30 %.
    public static UiRect Relative(Vector2 min, Vector2 max, float margin = 0.0f)
    {
        return new UiRect(min, max, new Vector2(margin), new Vector2(-margin));
    }

    // The whole parent, with a margin on all sides.
    public static UiRect Fill(float margin = 0.0f) => Relative(Vector2.Zero, Vector2.One, margin);

    // A row with a fixed height at a distance from the top of the parent, over the whole width
    // (minus a margin left and right). Good for lists of widgets inside a panel.
    public static UiRect Row(float top, float height, float sideMargin = 0.0f)
    {
        return new UiRect(Anchor.TopLeft, Anchor.TopRight,
            new Vector2(sideMargin, top), new Vector2(-sideMargin, top + height));
    }
}
