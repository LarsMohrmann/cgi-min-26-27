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
public readonly record struct MovingObject(Matrix4 World, Vector3 Center, Vector3 HalfSize);

internal sealed class PaintingNoiseMaterial() : FullscreenMaterial("painting_noise.frag.glsl")
{
    public const int MaxObjects = 16;       // as in the shader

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

        int count = Math.Min(Objects.Count, MaxObjects);
        shader.SetInt("uObjectCount", count);
        for (int i = 0; i < count; i++)
        {
            MovingObject o = Objects[i];
            Matrix4 box = Matrix4.CreateScale(o.HalfSize) * Matrix4.CreateTranslation(o.Center) * o.World;
            shader.SetMatrix4($"uObjectInverse[{i}]", box.Inverted());
            shader.SetVector3($"uObjectSize[{i}]", o.HalfSize);
        }
    }
}

internal sealed class StructureTensorMaterial() : FullscreenMaterial("structure_tensor.frag.glsl")
{
    public Texture Image { get; set; } = null!;
    public Texture Noise { get; set; } = null!;
    public GBuffer GBuffer { get; set; } = null!;

    protected override void ApplyUniforms(ShaderProgram shader)
    {
        shader.SetTexture("uImage", Image, 0);
        shader.SetTexture("uNoise", Noise, 1);
        shader.SetTexture("gPosition", GBuffer.PositionTexture, 2);
        shader.SetTexture("gNormal", GBuffer.NormalTexture, 3);
        shader.SetTexture("gColor", GBuffer.ColorTexture, 4);
        shader.SetVector2("uTexelSize", TexelSize(Image) * 2);      // drawn in half the size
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

    protected override void ApplyUniforms(ShaderProgram shader)
    {
        shader.SetTexture("uStrokes", Strokes, 0);
        shader.SetVector2("uTexelSize", TexelSize(Strokes));
        shader.SetFloat("uScale", Scale);
        shader.SetFloat("uRelief", Relief);
        shader.SetFloat("uCanvas", Canvas);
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

    protected override void ApplyUniforms(ShaderProgram shader)
    {
        shader.SetTexture("uWash", Wash, 0);
        shader.SetTexture("uEdges", Edges, 1);
        shader.SetTexture("uWideEdges", WideEdges, 2);
        shader.SetTexture("uNoise", Noise, 3);
        shader.SetVector2("uTexelSize", TexelSize(Wash));
        shader.SetFloat("uScale", Scale);
        shader.SetFloat("uAspectRatio", (float)Wash.Width / Wash.Height);
    }
}
