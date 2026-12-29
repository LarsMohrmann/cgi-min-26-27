using Engine.Deferred;
using Engine.Materials;
using Engine.OpenGL;
using OpenTK.Mathematics;

namespace Painting;

// The passes of the painting effect, each drawn on a fullscreen quad. What they do is explained in the shaders.

internal abstract class FullscreenMaterial(string fragmentFile) : Material
{
    protected override ShaderSource ShaderSource { get; } =
        ShaderSource.FromEmbeddedResources(typeof(FullscreenMaterial), "fullscreen.vert.glsl", fragmentFile);

    protected static Vector2 TexelSize(Texture texture) => new(1.0f / texture.Width, 1.0f / texture.Height);
}

// An object that moves through the world and carries the pattern of the paint with it: a box with this center and
// half size (in the coordinates of the object).
public readonly record struct MovingObject(Matrix4 World, Vector3 Center, Vector3 HalfSize)
{
    public const int MaxCount = 16;        // as in the shaders

    // box from -1 to 1 -> world
    internal Matrix4 Box => Matrix4.CreateScale(HalfSize) * Matrix4.CreateTranslation(Center) * World;

    internal static int SetUniforms(ShaderProgram shader, List<MovingObject> objects, bool withSize = true)
    {
        int count = Math.Min(objects.Count, MaxCount);
        shader.SetInt("uObjectCount", count);
        for (int i = 0; i < count; i++)
        {
            shader.SetMatrix4($"uObjectInverse[{i}]", objects[i].Box.Inverted());
            if (withSize) shader.SetVector3($"uObjectSize[{i}]", objects[i].HalfSize);
        }
        return count;
    }
}

internal sealed class PaintingNoiseMaterial() : FullscreenMaterial("painting_noise.frag.glsl")
{
    public GBuffer GBuffer { get; set; } = null!;
    public Matrix4 InverseViewProjection { get; set; }
    public Matrix4 PreviousViewProjection { get; set; }
    public float PixelSize { get; set; }
    public float MediumSize { get; set; }
    public List<MovingObject> Objects { get; } = new();

    protected override void ApplyUniforms(ShaderProgram shader)
    {
        shader.SetTexture("gPosition", GBuffer.PositionTexture, 0);
        shader.SetTexture("gNormal", GBuffer.NormalTexture, 1);
        shader.SetTexture("gColor", GBuffer.ColorTexture, 2);
        shader.SetMatrix4("uInverseViewProjection", InverseViewProjection);
        shader.SetMatrix4("uPreviousViewProjection", PreviousViewProjection);
        shader.SetVector2("uScreenSize", new Vector2(GBuffer.Width, GBuffer.Height));
        shader.SetFloat("uPixelSize", PixelSize);
        shader.SetFloat("uMediumSize", MediumSize);

        MovingObject.SetUniforms(shader, Objects);
    }
}

// Only for FineBrushstrokes: mixes the image with the last frame
internal sealed class SteadyMaterial() : FullscreenMaterial("steady.frag.glsl")
{
    public Texture Image { get; set; } = null!;
    public Texture History { get; set; } = null!;
    public GBuffer GBuffer { get; set; } = null!;
    public Matrix4 ViewProjection { get; set; }
    public Matrix4 PreviousViewProjection { get; set; }
    public float Amount { get; set; }
    public List<MovingObject> Objects { get; set; } = null!;

    protected override void ApplyUniforms(ShaderProgram shader)
    {
        shader.SetTexture("uImage", Image, 0);
        shader.SetTexture("uHistory", History, 1);
        shader.SetTexture("gPosition", GBuffer.PositionTexture, 2);
        shader.SetTexture("gColor", GBuffer.ColorTexture, 3);
        shader.SetMatrix4("uViewProjection", ViewProjection);
        shader.SetMatrix4("uInverseViewProjection", ViewProjection.Inverted());
        shader.SetMatrix4("uPreviousViewProjection", PreviousViewProjection);
        shader.SetFloat("uAmount", Amount);
        MovingObject.SetUniforms(shader, Objects, withSize: false);
    }
}

internal sealed class StructureTensorMaterial() : FullscreenMaterial("structure_tensor.frag.glsl")
{
    public Texture Image { get; set; } = null!;
    public Texture Noise { get; set; } = null!;
    public GBuffer GBuffer { get; set; } = null!;
    public bool SeesInDarkness { get; set; }

    protected override void ApplyUniforms(ShaderProgram shader)
    {
        shader.SetTexture("uImage", Image, 0);
        shader.SetTexture("uNoise", Noise, 1);
        shader.SetTexture("gPosition", GBuffer.PositionTexture, 2);
        shader.SetTexture("gNormal", GBuffer.NormalTexture, 3);
        shader.SetTexture("gColor", GBuffer.ColorTexture, 4);
        shader.SetVector2("uTexelSize", TexelSize(Image) * 2);      // drawn in half the size
        shader.SetInt("uSeesInDarkness", SeesInDarkness ? 1 : 0);
    }
}

internal sealed class BlurMaterial() : FullscreenMaterial("blur.frag.glsl")
{
    public Texture Texture { get; set; } = null!;
    public Vector2 Direction { get; set; }
    public float Sigma { get; set; }

    protected override void ApplyUniforms(ShaderProgram shader)
    {
        shader.SetTexture("uTexture", Texture, 0);
        shader.SetVector2("uStep", Direction * TexelSize(Texture));
        shader.SetFloat("uSigma", Sigma);
    }
}

internal sealed class KuwaharaMaterial() : FullscreenMaterial("kuwahara.frag.glsl")
{
    public Texture Image { get; set; } = null!;
    public Texture Tensor { get; set; } = null!;
    public float Radius { get; set; }

    protected override void ApplyUniforms(ShaderProgram shader)
    {
        shader.SetTexture("uImage", Image, 0);
        shader.SetTexture("uTensor", Tensor, 1);
        shader.SetVector2("uTexelSize", TexelSize(Image));
        shader.SetFloat("uRadius", Radius);
    }
}

internal sealed class OilStrokesMaterial() : FullscreenMaterial("oil_strokes.frag.glsl")
{
    public Texture Image { get; set; } = null!;
    public Texture Tensor { get; set; } = null!;
    public Texture Noise { get; set; } = null!;
    public float StrokeLength { get; set; }

    protected override void ApplyUniforms(ShaderProgram shader)
    {
        shader.SetTexture("uImage", Image, 0);
        shader.SetTexture("uTensor", Tensor, 1);
        shader.SetTexture("uNoise", Noise, 2);
        shader.SetVector2("uTexelSize", TexelSize(Image));
        shader.SetFloat("uStrokeLength", StrokeLength);
    }
}

internal sealed class OilLightMaterial() : FullscreenMaterial("oil_light.frag.glsl")
{
    public Texture Strokes { get; set; } = null!;
    public float Scale { get; set; }
    public float Relief { get; set; }
    public float Canvas { get; set; }
    public bool Smooth { get; set; }
    public float Vignette { get; set; }

    protected override void ApplyUniforms(ShaderProgram shader)
    {
        shader.SetTexture("uStrokes", Strokes, 0);
        shader.SetVector2("uTexelSize", TexelSize(Strokes));
        shader.SetFloat("uScale", Scale);
        shader.SetFloat("uRelief", Relief);
        shader.SetFloat("uCanvas", Canvas);
        shader.SetFloat("uSmooth", Smooth ? 0.5f : 0.0f);
        shader.SetFloat("uVignette", Vignette);
    }
}

internal sealed class UnderpaintingMaterial() : FullscreenMaterial("underpainting.frag.glsl")
{
    public Texture Image { get; set; } = null!;

    protected override void ApplyUniforms(ShaderProgram shader) => shader.SetTexture("uImage", Image, 0);
}

// One layer of brush strokes, drawn with a strip (Instances times) instead of the fullscreen quad
internal sealed class BrushstrokeMaterial : Material
{
    protected override ShaderSource ShaderSource { get; } =
        ShaderSource.FromEmbeddedResources(typeof(BrushstrokeMaterial), "brushstroke.vert.glsl", "brushstroke.frag.glsl");

    public GBuffer GBuffer { get; set; } = null!;
    public Texture Image { get; set; } = null!;
    public Texture Tensor { get; set; } = null!;
    public Matrix4 ViewProjection { get; set; }
    public Matrix4 PreviousViewProjection { get; set; }
    public float PixelSize { get; set; }
    public List<MovingObject> Objects { get; set; } = null!;

    public Vector2 StrokeSize { get; set; }     // half length and half width in pixels
    public float MinDetail { get; set; }
    public float Layer { get; set; }

    public bool Calm { get; set; }              // see the shader
    public int PointsPerCell { get; set; } = 3; // in each direction; with too few, a stroke is missing now and then
    public int Kinds { get; set; } = 3;         // see 'kind' in the shader; 2 = no strokes that are fixed to the screen

    // The cells are a little larger than the stroke is wide; several points of the grid have to hit each of them.
    private float CellSize => StrokeSize.Y * 2.2f;
    private int GridWidth => (int)MathF.Ceiling(GBuffer.Width / CellSize * PointsPerCell);
    private int GridHeight => (int)MathF.Ceiling(GBuffer.Height / CellSize * PointsPerCell);
    public int Instances => GridWidth * GridHeight * Kinds;

    protected override void ApplyUniforms(ShaderProgram shader)
    {
        shader.SetTexture("gPosition", GBuffer.PositionTexture, 0);
        shader.SetTexture("gColor", GBuffer.ColorTexture, 1);
        shader.SetTexture("uImage", Image, 2);
        shader.SetTexture("uTensor", Tensor, 3);
        shader.SetMatrix4("uViewProjection", ViewProjection);
        shader.SetMatrix4("uInverseViewProjection", ViewProjection.Inverted());
        shader.SetMatrix4("uPreviousViewProjection", PreviousViewProjection);
        shader.SetVector2("uScreenSize", new Vector2(GBuffer.Width, GBuffer.Height));
        shader.SetFloat("uPixelSize", PixelSize);
        shader.SetInt("uGridWidth", GridWidth);
        shader.SetInt("uGridHeight", GridHeight);
        shader.SetFloat("uCellSize", CellSize);
        shader.SetVector2("uStrokeSize", StrokeSize);
        shader.SetFloat("uMinDetail", MinDetail);
        shader.SetFloat("uLayer", Layer);
        shader.SetInt("uCalm", Calm ? 1 : 0);
        shader.SetInt("uKinds", Kinds);
        int count = MovingObject.SetUniforms(shader, Objects);
        for (int i = 0; i < count; i++) shader.SetMatrix4($"uObject[{i}]", Objects[i].Box);
    }
}

internal sealed class WatercolorWashMaterial() : FullscreenMaterial("watercolor_wash.frag.glsl")
{
    public Texture Image { get; set; } = null!;
    public Texture Noise { get; set; } = null!;
    public float Levels { get; set; }

    protected override void ApplyUniforms(ShaderProgram shader)
    {
        shader.SetTexture("uImage", Image, 0);
        shader.SetTexture("uNoise", Noise, 1);
        shader.SetFloat("uLevels", Levels);
    }
}

internal sealed class WatercolorEdgesMaterial() : FullscreenMaterial("watercolor_edges.frag.glsl")
{
    public Texture Image { get; set; } = null!;
    public GBuffer GBuffer { get; set; } = null!;
    public float PixelSize { get; set; }

    protected override void ApplyUniforms(ShaderProgram shader)
    {
        shader.SetTexture("uImage", Image, 0);
        shader.SetTexture("gPosition", GBuffer.PositionTexture, 1);
        shader.SetTexture("gNormal", GBuffer.NormalTexture, 2);
        shader.SetTexture("gColor", GBuffer.ColorTexture, 3);
        shader.SetVector2("uTexelSize", TexelSize(Image));
        shader.SetFloat("uPixelSize", PixelSize);
    }
}

internal sealed class WatercolorMaterial() : FullscreenMaterial("watercolor.frag.glsl")
{
    public Texture Wash { get; set; } = null!;
    public Texture Edges { get; set; } = null!;
    public Texture WideEdges { get; set; } = null!;
    public Texture Noise { get; set; } = null!;
    public float Scale { get; set; }
    public float PaperAge { get; set; }

    protected override void ApplyUniforms(ShaderProgram shader)
    {
        shader.SetFloat("uPaperAge", PaperAge);
        shader.SetTexture("uWash", Wash, 0);
        shader.SetTexture("uEdges", Edges, 1);
        shader.SetTexture("uWideEdges", WideEdges, 2);
        shader.SetTexture("uNoise", Noise, 3);
        shader.SetVector2("uTexelSize", TexelSize(Wash));
        shader.SetFloat("uScale", Scale);
        shader.SetFloat("uAspectRatio", (float)Wash.Width / Wash.Height);
    }
}
