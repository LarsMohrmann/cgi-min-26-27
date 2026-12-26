using Engine;
using Engine.Deferred;
using Engine.Geometry;
using Engine.OpenGL;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;

namespace Painting;

public enum PaintingStyle { None, Oil, Watercolor }

// Makes the finished image look painted:
//   deferred.ImageEffect = new PaintingEffect(renderer) { Style = PaintingStyle.Oil, Camera = camera };
// Both styles begin with the same passes:
//  1. noise that sticks to the surfaces in the world (painting_noise)
//  2. direction of the brush (structure_tensor, half size), blurred so that neighboring strokes agree
//  3. areas of one color with sharp edges (kuwahara)
// Oil:        4. brush strokes along the direction (oil_strokes)   5. light on the thick paint, canvas (oil_light)
// Watercolor: 4. layers of paint (watercolor_wash)   5. borders of the areas, sharp and blurred (watercolor_edges)
//             6. pigment on paper (watercolor)
public sealed class PaintingEffect : IImageEffect, IDisposable
{
    private readonly OpenGlRenderer _renderer;
    private readonly Mesh _quad = new(Primitives.CreateFullscreenQuad());

    private readonly PaintingNoiseMaterial _noiseMaterial = new();
    private readonly StructureTensorMaterial _tensorMaterial = new();
    private readonly BlurMaterial _blurMaterial = new();
    private readonly KuwaharaMaterial _kuwaharaMaterial = new();
    private readonly OilStrokesMaterial _oilStrokesMaterial = new();
    private readonly OilLightMaterial _oilLightMaterial = new();
    private readonly WatercolorWashMaterial _washMaterial = new();
    private readonly WatercolorEdgesMaterial _edgesMaterial = new();
    private readonly WatercolorMaterial _watercolorMaterial = new();

    // of the last frame, to see how fast something moves over the screen; null = there was none yet
    private Matrix4? _previousViewProjection;

    // created with the first image and again when its size changes
    private RenderTarget? _noise, _tensor, _tensorBlurred, _simple, _painted, _edges, _wideEdges, _wideEdgesBlurred;

    public PaintingEffect(OpenGlRenderer renderer)
    {
        _renderer = renderer ?? throw new ArgumentNullException(nameof(renderer));
    }

    // With None the image stays as it is; then better set DeferredRendering.ImageEffect to null, that costs nothing.
    public PaintingStyle Style { get; set; }

    // None -> Oil -> Watercolor -> None, for a key or a button
    public void NextStyle() => Style = (PaintingStyle)(((int)Style + 1) % 3);

    // The camera the image is drawn with
    public Camera Camera { get; set; } = new(Vector3.Zero, -Vector3.UnitZ);

    // Objects that move: without an entry here, the pattern of the paint flows over them.
    public List<MovingObject> MovingObjects => _noiseMaterial.Objects;

    // All sizes in pixels for an image with 1080 rows; they grow with the image.
    public float OilRadius { get; set; } = 6;           // details smaller than this disappear
    public float OilStrokeLength { get; set; } = 34;
    public float OilStrokeWidth { get; set; } = 9;
    public float OilRelief { get; set; } = 1.6f;        // height of the paint
    public float OilCanvas { get; set; } = 0.22f;       // height of the threads
    public float WatercolorRadius { get; set; } = 6;
    public float WatercolorWobbleSize { get; set; } = 22;
    public float WatercolorLevels { get; set; } = 7;    // number of brightness steps

    // The value of a command line option; null = no style
    public static PaintingStyle ParseStyle(string? name) =>
        name is null ? PaintingStyle.None
        : Enum.TryParse(name, ignoreCase: true, out PaintingStyle style) && Enum.IsDefined(style) ? style
        : throw new ArgumentException($"Unknown style '{name}'. Allowed: {string.Join(", ", Enum.GetNames<PaintingStyle>()).ToLowerInvariant()}.");

    public void Draw(Texture image, GBuffer gBuffer)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(gBuffer);
        if (_noise is null || _noise.Width != image.Width || _noise.Height != image.Height) CreateTargets(image.Width, image.Height);

        float scale = image.Height / 1080.0f;
        Matrix4 viewProjection = Camera.ViewMatrix * Camera.GetProjectionMatrix((float)image.Width / image.Height);
        float pixelSize = 2 * MathF.Tan(MathHelper.DegreesToRadians(Camera.FieldOfViewDegrees) / 2) / image.Height;

        // 1. noise
        _noiseMaterial.GBuffer = gBuffer;
        _noiseMaterial.InverseViewProjection = viewProjection.Inverted();
        _noiseMaterial.PreviousViewProjection = _previousViewProjection ?? viewProjection;
        _previousViewProjection = viewProjection;
        _noiseMaterial.PixelSize = pixelSize * scale;
        _noiseMaterial.MediumSize = Style == PaintingStyle.Oil ? OilStrokeWidth : WatercolorWobbleSize;
        DrawInto(_noise!, _noiseMaterial);

        // 2. direction of the brush
        _tensorMaterial.Image = image;
        _tensorMaterial.Noise = _noise!.ColorTexture;
        _tensorMaterial.GBuffer = gBuffer;
        DrawInto(_tensor!, _tensorMaterial);
        Blur(_tensor!, _tensorBlurred!, 2.5f * scale);

        // 3. areas of one color
        _kuwaharaMaterial.Image = image;
        _kuwaharaMaterial.Tensor = _tensor!.ColorTexture;
        _kuwaharaMaterial.Radius = (Style == PaintingStyle.Oil ? OilRadius : WatercolorRadius) * scale;
        DrawInto(_simple!, _kuwaharaMaterial);

        if (Style == PaintingStyle.Watercolor) DrawWatercolor(gBuffer, pixelSize, scale);
        else DrawOil(scale);
    }

    private void DrawOil(float scale)
    {
        _oilStrokesMaterial.Image = _simple!.ColorTexture;
        _oilStrokesMaterial.Tensor = _tensor!.ColorTexture;
        _oilStrokesMaterial.Noise = _noise!.ColorTexture;
        _oilStrokesMaterial.StrokeLength = OilStrokeLength * scale;
        DrawInto(_painted!, _oilStrokesMaterial);

        _oilLightMaterial.Strokes = _painted!.ColorTexture;
        _oilLightMaterial.Scale = scale;
        _oilLightMaterial.Relief = OilRelief;
        _oilLightMaterial.Canvas = OilCanvas;
        DrawOntoScreen(_oilLightMaterial);
    }

    private void DrawWatercolor(GBuffer gBuffer, float pixelSize, float scale)
    {
        _washMaterial.Image = _simple!.ColorTexture;
        _washMaterial.Noise = _noise!.ColorTexture;
        _washMaterial.Levels = WatercolorLevels;
        DrawInto(_painted!, _washMaterial);

        _edgesMaterial.Image = _painted!.ColorTexture;
        _edgesMaterial.GBuffer = gBuffer;
        _edgesMaterial.PixelSize = pixelSize;
        DrawInto(_edges!, _edgesMaterial);
        // the same in half the size, blurred
        DrawInto(_wideEdges!, _edgesMaterial);
        Blur(_wideEdges!, _wideEdgesBlurred!, 3.5f * scale);

        _watercolorMaterial.Wash = _painted.ColorTexture;
        _watercolorMaterial.Edges = _edges!.ColorTexture;
        _watercolorMaterial.WideEdges = _wideEdges!.ColorTexture;
        _watercolorMaterial.Noise = _noise.ColorTexture;
        _watercolorMaterial.Scale = scale;
        DrawOntoScreen(_watercolorMaterial);
    }

    private void DrawInto(RenderTarget target, FullscreenMaterial material)
    {
        target.Bind();
        _renderer.Draw(_quad, material, Matrix4.Identity, Camera);
    }

    private void DrawOntoScreen(FullscreenMaterial material)
    {
        GL.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        GL.Viewport(0, 0, _noise!.Width, _noise.Height);
        _renderer.Draw(_quad, material, Matrix4.Identity, Camera);
    }

    // Horizontal into the other target, vertical back
    private void Blur(RenderTarget target, RenderTarget other, float sigma)
    {
        _blurMaterial.Sigma = sigma;
        _blurMaterial.Texture = target.ColorTexture;
        _blurMaterial.Direction = Vector2.UnitX;
        DrawInto(other, _blurMaterial);
        _blurMaterial.Texture = other.ColorTexture;
        _blurMaterial.Direction = Vector2.UnitY;
        DrawInto(target, _blurMaterial);
    }

    private void CreateTargets(int width, int height)
    {
        DisposeTargets();
        int halfWidth = Math.Max(width / 2, 1), halfHeight = Math.Max(height / 2, 1);
        _noise = new RenderTarget(width, height, PixelInternalFormat.Rgba8, false);
        _tensor = new RenderTarget(halfWidth, halfHeight, PixelInternalFormat.Rgba16f, false);
        _tensorBlurred = new RenderTarget(halfWidth, halfHeight, PixelInternalFormat.Rgba16f, false);
        _simple = new RenderTarget(width, height, PixelInternalFormat.Rgba8, false);
        _painted = new RenderTarget(width, height, PixelInternalFormat.Rgba16f, false);
        _edges = new RenderTarget(width, height, PixelInternalFormat.Rgba8, false);
        _wideEdges = new RenderTarget(halfWidth, halfHeight, PixelInternalFormat.Rgba8, false);
        _wideEdgesBlurred = new RenderTarget(halfWidth, halfHeight, PixelInternalFormat.Rgba8, false);
    }

    private void DisposeTargets()
    {
        foreach (RenderTarget? target in new[] { _noise, _tensor, _tensorBlurred, _simple, _painted, _edges, _wideEdges, _wideEdgesBlurred })
            target?.Dispose();
    }

    public void Dispose()
    {
        DisposeTargets();
        _quad.Dispose();
    }
}
