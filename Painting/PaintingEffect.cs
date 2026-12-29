using Engine;
using Engine.Deferred;
using Engine.Geometry;
using Engine.OpenGL;
using OpenTK.Graphics.OpenGL4;
using OpenTK.Mathematics;

namespace Painting;

public enum PaintingStyle { None, Oil, Watercolor, Brushstrokes, FineBrushstrokes }

// Makes the finished image look painted:
//   deferred.ImageEffect = new PaintingEffect(renderer) { Style = PaintingStyle.Oil, Camera = camera };
// All styles begin with the same passes:
//  1. noise that sticks to the surfaces in the world (painting_noise)
//  2. direction of the brush (structure_tensor, half size), blurred so that neighboring strokes agree
//  3. areas of one color with sharp edges (kuwahara)
// Oil:        4. brush strokes along the direction (oil_strokes)   5. light on the thick paint, canvas (oil_light)
// Watercolor: 4. layers of paint (watercolor_wash)   5. borders of the areas, sharp and blurred (watercolor_edges)
//             6. pigment on paper (watercolor)
// Brushstrokes: 4. a thin first layer (underpainting)   5. thousands of single strokes (brushstroke), first with a
//             broad brush, then with finer ones where there are details   6. light on the paint (oil_light)
// FineBrushstrokes: the same with smaller brushes, and calmer while the camera moves; before 1. comes a mix with the
//             last frame (steady)
public sealed class PaintingEffect : IImageEffect, IDisposable
{
    private readonly OpenGlRenderer _renderer;
    private readonly Mesh _quad = new(Primitives.CreateFullscreenQuad());

    private readonly SteadyMaterial _steadyMaterial = new();
    private readonly PaintingNoiseMaterial _noiseMaterial = new();
    private readonly StructureTensorMaterial _tensorMaterial = new();
    private readonly BlurMaterial _blurMaterial = new();
    private readonly KuwaharaMaterial _kuwaharaMaterial = new();
    private readonly OilStrokesMaterial _oilStrokesMaterial = new();
    private readonly OilLightMaterial _oilLightMaterial = new();
    private readonly UnderpaintingMaterial _underpaintingMaterial = new();
    private readonly BrushstrokeMaterial _brushstrokeMaterial = new();
    private readonly Mesh _strip = new(CreateStrip(6)), _shortStrip = new(CreateStrip(2));
    private readonly WatercolorWashMaterial _washMaterial = new();
    private readonly WatercolorEdgesMaterial _edgesMaterial = new();
    private readonly WatercolorMaterial _watercolorMaterial = new();

    // of the last frame, to see how fast something moves over the screen; null = there was none yet
    private Matrix4? _previousViewProjection;
    private Vector3 _previousPosition;
    private bool _hasLastSteady;        // is there an image of the last frame?

    // created with the first image and again when its size changes
    private RenderTarget? _steady, _lastSteady, _noise, _tensor, _tensorBlurred, _simple, _painted, _edges, _wideEdges, _wideEdgesBlurred;

    public PaintingEffect(OpenGlRenderer renderer)
    {
        _renderer = renderer ?? throw new ArgumentNullException(nameof(renderer));
    }

    // With None the image stays as it is; then better set DeferredRendering.ImageEffect to null, that costs nothing.
    public PaintingStyle Style { get; set; }

    // None -> Oil -> Watercolor -> Brushstrokes -> FineBrushstrokes -> None, for a key or a button
    public void NextStyle() => Style = (PaintingStyle)(((int)Style + 1) % 5);

    // The image consists of single strokes, coarse or fine: things smaller than a stroke cannot be recognized.
    public bool HasBrushstrokes => Style is PaintingStyle.Brushstrokes or PaintingStyle.FineBrushstrokes;

    // How much darker the corners of the image are, for oil and brush strokes: 0 = not at all, 0.55 = clearly, but calm
    public float Vignette { get; set; }

    // Where the ground moves too fast for the eye, brush strokes point in the direction of the movement. This is made for a
    // car; for somebody who walks it looks like speed, so turn it off there: all strokes stay on the ground.
    public bool SpeedStrokes { get; set; } = true;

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
    public float WatercolorPaperAge { get; set; }               // 0 = white paper, 1 = very old and yellow

    // The brushes, from the first layer to the last: half length and half width; how much detail the image needs there
    public (float Length, float Width, float MinDetail)[] Brushes { get; set; } =
        [(80, 19, 0), (42, 9, 0.045f), (20, 4, 0.1f)];
    public (float Length, float Width, float MinDetail)[] FineBrushes { get; set; } =
        [(56, 13, 0), (30, 6.3f, 0.045f), (14, 2.8f, 0.1f)];
    public float FineBrushRadius { get; set; } = 4.5f;  // like OilRadius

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

        Matrix4 previous = _previousViewProjection ?? viewProjection;
        float moved = _previousViewProjection is null ? 0 : (Camera.Position - _previousPosition).Length;
        if (Style == PaintingStyle.FineBrushstrokes)
        {
            image = Steady(image, gBuffer, viewProjection, previous);
            // What moves too fast loses its strokes. Looking around does not count here: everything moves together, and
            // the eye can follow. So this is the last position of the camera, but with the direction of now.
            previous = Matrix4.CreateTranslation(moved == 0 ? Vector3.Zero : Camera.Position - _previousPosition) * viewProjection;
        }
        else _hasLastSteady = false;
        if (HasBrushstrokes && !SpeedStrokes) previous = viewProjection;     // as if the camera stood still
        _previousPosition = Camera.Position;

        // 1. noise
        _noiseMaterial.GBuffer = gBuffer;
        _noiseMaterial.InverseViewProjection = viewProjection.Inverted();
        _noiseMaterial.PreviousViewProjection = previous;
        _previousViewProjection = viewProjection;
        _noiseMaterial.PixelSize = pixelSize * scale;
        _noiseMaterial.MediumSize = Style == PaintingStyle.Oil ? OilStrokeWidth : WatercolorWobbleSize;
        DrawInto(_noise!, _noiseMaterial);

        // 2. direction of the brush
        _tensorMaterial.Image = image;
        _tensorMaterial.Noise = _noise!.ColorTexture;
        _tensorMaterial.GBuffer = gBuffer;
        _tensorMaterial.SeesInDarkness = HasBrushstrokes;
        DrawInto(_tensor!, _tensorMaterial);
        Blur(_tensor!, _tensorBlurred!, 2.5f * scale);

        // 3. areas of one color
        _kuwaharaMaterial.Image = image;
        _kuwaharaMaterial.Tensor = _tensor!.ColorTexture;
        _kuwaharaMaterial.Radius = scale * Style switch
        {
            PaintingStyle.Oil => OilRadius,
            PaintingStyle.FineBrushstrokes => FineBrushRadius,
            _ => WatercolorRadius
        };
        DrawInto(_simple!, _kuwaharaMaterial);

        if (Style == PaintingStyle.Watercolor) DrawWatercolor(gBuffer, pixelSize, scale);
        else if (HasBrushstrokes) DrawBrushstrokes(gBuffer, viewProjection, pixelSize, scale, moved);
        else DrawOil(scale);
    }

    // The image, mixed with the last frame
    private Texture Steady(Texture image, GBuffer gBuffer, Matrix4 viewProjection, Matrix4 previousViewProjection)
    {
        (_steady, _lastSteady) = (_lastSteady, _steady);
        _steadyMaterial.Image = image;
        _steadyMaterial.History = _lastSteady!.ColorTexture;
        _steadyMaterial.GBuffer = gBuffer;
        _steadyMaterial.ViewProjection = viewProjection;
        _steadyMaterial.PreviousViewProjection = previousViewProjection;
        _steadyMaterial.Amount = _hasLastSteady ? 0.9f : 0;
        _steadyMaterial.Objects = MovingObjects;
        DrawInto(_steady!, _steadyMaterial);
        _hasLastSteady = true;
        return _steady!.ColorTexture;
    }

    private void DrawOil(float scale)
    {
        _oilStrokesMaterial.Image = _simple!.ColorTexture;
        _oilStrokesMaterial.Tensor = _tensor!.ColorTexture;
        _oilStrokesMaterial.Noise = _noise!.ColorTexture;
        _oilStrokesMaterial.StrokeLength = OilStrokeLength * scale;
        DrawInto(_painted!, _oilStrokesMaterial);
        DrawOilLight(scale);
    }

    private void DrawBrushstrokes(GBuffer gBuffer, Matrix4 viewProjection, float pixelSize, float scale, float moved)
    {
        _underpaintingMaterial.Image = _simple!.ColorTexture;
        DrawInto(_painted!, _underpaintingMaterial);

        _brushstrokeMaterial.GBuffer = gBuffer;
        _brushstrokeMaterial.Image = _simple.ColorTexture;
        _brushstrokeMaterial.Tensor = _tensor!.ColorTexture;
        _brushstrokeMaterial.ViewProjection = viewProjection;
        _brushstrokeMaterial.PreviousViewProjection = _noiseMaterial.PreviousViewProjection;
        _brushstrokeMaterial.PixelSize = pixelSize;
        _brushstrokeMaterial.Objects = MovingObjects;

        // The depth buffer sorts the strokes by the order of painting, not by the distance.
        GL.Enable(EnableCap.DepthTest);
        GL.Clear(ClearBufferMask.DepthBufferBit);
        bool isFine = Style == PaintingStyle.FineBrushstrokes;
        var brushes = isFine ? FineBrushes : Brushes;
        _brushstrokeMaterial.Calm = isFine;
        _brushstrokeMaterial.PointsPerCell = isFine ? 4 : 3;
        // below 1 cm per frame nothing is too fast for the eye: no strokes that are fixed to the screen
        _brushstrokeMaterial.Kinds = !SpeedStrokes || isFine && moved < 0.01f ? 2 : 3;
        for (int i = 0; i < brushes.Length; i++)
        {
            _brushstrokeMaterial.StrokeSize = new Vector2(brushes[i].Length, brushes[i].Width) * scale;
            _brushstrokeMaterial.MinDetail = brushes[i].MinDetail;
            _brushstrokeMaterial.Layer = (float)i / brushes.Length;
            // small strokes need fewer triangles
            _renderer.Draw(isFine && i > 0 ? _shortStrip : _strip, _brushstrokeMaterial, Matrix4.Identity, Camera, _brushstrokeMaterial.Instances);
        }
        GL.Disable(EnableCap.DepthTest);
        DrawOilLight(scale);
    }

    private void DrawOilLight(float scale)
    {
        _oilLightMaterial.Strokes = _painted!.ColorTexture;
        _oilLightMaterial.Smooth = HasBrushstrokes;     // the strokes have hard edges
        _oilLightMaterial.Scale = scale;
        _oilLightMaterial.Relief = OilRelief;
        _oilLightMaterial.Canvas = OilCanvas;
        _oilLightMaterial.Vignette = Vignette;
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
        _watercolorMaterial.PaperAge = WatercolorPaperAge;
        DrawOntoScreen(_watercolorMaterial);
    }

    // A strip of quads, along x and y from -1 to 1
    private static MeshData CreateStrip(int quads)
    {
        var vertices = new List<Vertex>();
        var indices = new List<uint>();
        for (uint i = 0; i <= quads; i++)
        {
            float x = 2.0f * i / quads - 1;
            vertices.Add(new Vertex(new Vector3(x, -1, 0), Vector3.UnitZ, Vector2.Zero));
            vertices.Add(new Vertex(new Vector3(x, 1, 0), Vector3.UnitZ, Vector2.Zero));
            if (i < quads) indices.AddRange([2 * i, 2 * i + 2, 2 * i + 1, 2 * i + 1, 2 * i + 2, 2 * i + 3]);
        }
        return new MeshData(vertices.ToArray(), indices.ToArray());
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
        _steady = new RenderTarget(width, height, PixelInternalFormat.Rgba16f, false);
        _lastSteady = new RenderTarget(width, height, PixelInternalFormat.Rgba16f, false);
        _hasLastSteady = false;
        _noise = new RenderTarget(width, height, PixelInternalFormat.Rgba8, false);
        _tensor = new RenderTarget(halfWidth, halfHeight, PixelInternalFormat.Rgba16f, false);
        _tensorBlurred = new RenderTarget(halfWidth, halfHeight, PixelInternalFormat.Rgba16f, false);
        _simple = new RenderTarget(width, height, PixelInternalFormat.Rgba8, false);
        _painted = new RenderTarget(width, height, PixelInternalFormat.Rgba16f, true);     // depth: order of the brush strokes
        _edges = new RenderTarget(width, height, PixelInternalFormat.Rgba8, false);
        _wideEdges = new RenderTarget(halfWidth, halfHeight, PixelInternalFormat.Rgba8, false);
        _wideEdgesBlurred = new RenderTarget(halfWidth, halfHeight, PixelInternalFormat.Rgba8, false);
    }

    private void DisposeTargets()
    {
        foreach (RenderTarget? target in new[] { _steady, _lastSteady, _noise, _tensor, _tensorBlurred, _simple, _painted, _edges, _wideEdges, _wideEdgesBlurred })
            target?.Dispose();
    }

    public void Dispose()
    {
        DisposeTargets();
        _quad.Dispose();
        _strip.Dispose();
        _shortStrip.Dispose();
    }
}
