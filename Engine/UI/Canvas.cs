using OpenTK.Mathematics;

namespace Engine.UI;

// The surface the UI is drawn on, in canvas units instead of pixels (like the Canvas Scaler of Unity,
// "Scale With Screen Size"). With MatchWidthOrHeight = 1 the canvas is always ReferenceHeight units
// high, whatever the resolution; the width follows the aspect ratio:
//   1920 x 1080 pixels -> 1920 x 1080 units,  1280 x 720 -> 1920 x 1080,
//   2560 x 1080 (21:9) -> 2560 x 1080,         1024 x 768 (4:3) -> 1440 x 1080.
// A wider screen therefore shows more room at the sides; elements anchored at an edge move with it.
// Origin top left, x to the right, y down (as text lines and the mouse position).
public sealed class Canvas
{
    public Canvas(float referenceWidth = 1920.0f, float referenceHeight = 1080.0f)
    {
        if (referenceWidth <= 0) throw new ArgumentOutOfRangeException(nameof(referenceWidth));
        if (referenceHeight <= 0) throw new ArgumentOutOfRangeException(nameof(referenceHeight));
        ReferenceWidth = referenceWidth;
        ReferenceHeight = referenceHeight;
        Resize((int)referenceWidth, (int)referenceHeight);
    }

    // The resolution the UI is designed for.
    public float ReferenceWidth { get; }
    public float ReferenceHeight { get; }

    // 1 = the height stays ReferenceHeight (default), 0 = the width stays ReferenceWidth,
    // 0.5 = in between (useful if the window can also be very narrow or in portrait format).
    // Takes effect with the next Resize.
    public float MatchWidthOrHeight { get; set; } = 1.0f;

    // Size of the framebuffer in pixels (set by Resize).
    public int FramebufferWidth { get; private set; }
    public int FramebufferHeight { get; private set; }

    // Pixels per canvas unit.
    public float Scale { get; private set; } = 1.0f;

    // Size of the canvas in canvas units.
    public float Width => FramebufferWidth / Scale;
    public float Height => FramebufferHeight / Scale;
    public Vector2 Size => new(Width, Height);

    // The whole canvas as rectangle: the parent of all top level UI elements.
    public Box2 Rect => new(0, 0, Width, Height);

    // Call this whenever the framebuffer size changes.
    public void Resize(int framebufferWidth, int framebufferHeight)
    {
        if (framebufferWidth <= 0 || framebufferHeight <= 0) return;
        FramebufferWidth = framebufferWidth;
        FramebufferHeight = framebufferHeight;

        // How much larger is the screen than the reference, horizontally and vertically?
        // Mixed in logarithmic space, so that "twice as large" and "half as large" count the same (as in Unity).
        float widthScale = MathF.Log2(framebufferWidth / ReferenceWidth);
        float heightScale = MathF.Log2(framebufferHeight / ReferenceHeight);
        Scale = MathF.Pow(2.0f, MathHelper.Lerp(widthScale, heightScale, MatchWidthOrHeight));
    }

    // Orthographic projection from canvas units to -1..1. top = 0 and bottom = Height turns the y axis down.
    public Matrix4 ProjectionMatrix => Matrix4.CreateOrthographicOffCenter(0, Width, Height, 0, -1, 1);

    // Mouse position (window coordinates, MouseState.Position) -> canvas units. The window size is
    // given in the same coordinates (ClientSize); on high DPI screens it can differ from the framebuffer.
    public Vector2 WindowToCanvas(Vector2 windowPosition, Vector2i clientSize)
    {
        if (clientSize.X <= 0 || clientSize.Y <= 0) return Vector2.Zero;
        return windowPosition / (Vector2)clientSize * Size;
    }

    // Where a point of the 3D world appears on the canvas, e.g. for a name above an object.
    // null if the point is behind the camera.
    public Vector2? WorldToCanvas(Vector3 worldPosition, Camera camera)
    {
        ArgumentNullException.ThrowIfNull(camera);
        Vector4 clip = new Vector4(worldPosition, 1.0f) * camera.ViewMatrix * camera.GetProjectionMatrix(Width / Height);
        if (clip.W <= 0) return null;

        // -1..1 (y up) -> 0..Width, 0..Height (y down)
        Vector2 ndc = clip.Xy / clip.W;
        return new Vector2((ndc.X * 0.5f + 0.5f) * Width, (0.5f - ndc.Y * 0.5f) * Height);
    }
}
