using Engine.OpenGL;
using OpenTK.Mathematics;

namespace Engine.Materials.Deferred;

// The post processing steps of the deferred rendering, each drawn on a fullscreen quad.

// Bloom, step 1: keeps only the colors above a brightness threshold.
internal sealed class BloomBrightPassMaterial : Material
{
    private static readonly ShaderSource Source =
        ShaderSource.FromEmbeddedResources(typeof(BloomBrightPassMaterial), "fullscreen.vert.glsl", "bloom_bright.frag.glsl");

    public Texture? HdrTexture { get; set; }
    public float Threshold { get; set; } = 1.0f;

    protected internal override ShaderSource ShaderSource => Source;

    protected internal override void ApplyUniforms(ShaderProgram shader)
    {
        shader.SetTexture("uHdrTexture", HdrTexture ?? throw new InvalidOperationException("No texture set."), 0);
        shader.SetFloat("uThreshold", Threshold);
    }
}

// Bloom, step 2: makes the image smaller (13 samples, optional Karis average).
internal sealed class BloomDownsampleMaterial : Material
{
    private static readonly ShaderSource Source =
        ShaderSource.FromEmbeddedResources(typeof(BloomDownsampleMaterial), "fullscreen.vert.glsl", "bloom_downsample.frag.glsl");

    public Texture? Texture { get; set; }
    public bool KarisAverage { get; set; }

    protected internal override ShaderSource ShaderSource => Source;

    protected internal override void ApplyUniforms(ShaderProgram shader)
    {
        Texture texture = Texture ?? throw new InvalidOperationException("No texture set.");
        shader.SetTexture("uTexture", texture, 0);
        shader.SetVector2("uTexelSize", new Vector2(1.0f / texture.Width, 1.0f / texture.Height));
        shader.SetFloat("uKarisAverage", KarisAverage ? 1.0f : 0.0f);
    }
}

// Bloom, step 3: enlarges the image with a tent filter (added to the next larger step).
internal sealed class BloomUpsampleMaterial : Material
{
    private static readonly ShaderSource Source =
        ShaderSource.FromEmbeddedResources(typeof(BloomUpsampleMaterial), "fullscreen.vert.glsl", "bloom_upsample.frag.glsl");

    public Texture? Texture { get; set; }

    protected internal override ShaderSource ShaderSource => Source;

    protected internal override void ApplyUniforms(ShaderProgram shader)
    {
        Texture texture = Texture ?? throw new InvalidOperationException("No texture set.");
        shader.SetTexture("uTexture", texture, 0);
        shader.SetVector2("uTexelSize", new Vector2(1.0f / texture.Width, 1.0f / texture.Height));
    }
}

// Anti-aliasing on the finished image.
internal sealed class FxaaMaterial : Material
{
    private static readonly ShaderSource Source =
        ShaderSource.FromEmbeddedResources(typeof(FxaaMaterial), "fullscreen.vert.glsl", "fxaa.frag.glsl");

    public Texture? Texture { get; set; }

    protected internal override ShaderSource ShaderSource => Source;

    protected internal override void ApplyUniforms(ShaderProgram shader)
    {
        Texture texture = Texture ?? throw new InvalidOperationException("No texture set.");
        shader.SetTexture("uTexture", texture, 0);
        shader.SetVector2("uTexelSize", new Vector2(1.0f / texture.Width, 1.0f / texture.Height));
    }
}
