using Engine.Deferred;
using Engine.OpenGL;
using OpenTK.Mathematics;

namespace Engine.Materials.Deferred;

// The last pass of the deferred rendering: brings the HDR values of the light buffer (plus bloom)
// onto the screen (tone mapping and gamma correction), drawn on a fullscreen quad.
internal sealed class ToneMappingMaterial : Material
{
    private static readonly ShaderSource Source =
        ShaderSource.FromEmbeddedResources(typeof(ToneMappingMaterial),
            "fullscreen.vert.glsl", "tone_mapping.frag.glsl");

    public LightBuffer? LightBuffer { get; set; }
    public GBuffer? GBuffer { get; set; }
    public Texture? BloomTexture { get; set; }
    public float BloomIntensity { get; set; }
    public Vector3 BackgroundColor { get; set; }
    public bool UseBackgroundColor { get; set; } = true;
    public float Exposure { get; set; } = 1.0f;
    public ToneMappingOperator Operator { get; set; } = ToneMappingOperator.Exposure;
    public bool ToneMapping { get; set; } = true;
    public bool GammaCorrection { get; set; } = true;

    protected internal override ShaderSource ShaderSource => Source;

    protected internal override void ApplyUniforms(ShaderProgram shader)
    {
        LightBuffer lightBuffer = LightBuffer ?? throw new InvalidOperationException("No light buffer set.");
        GBuffer gBuffer = GBuffer ?? throw new InvalidOperationException("No G-buffer set.");
        Texture bloom = BloomTexture ?? throw new InvalidOperationException("No bloom texture set.");

        shader.SetTexture("uHdrTexture", lightBuffer.HdrTexture, 0);
        shader.SetTexture("gColor", gBuffer.ColorTexture, 1);
        shader.SetTexture("uBloomTexture", bloom, 2);
        shader.SetFloat("uBloomIntensity", BloomIntensity);
        shader.SetVector3("uBackgroundColor", BackgroundColor);
        shader.SetFloat("uUseBackgroundColor", UseBackgroundColor ? 1.0f : 0.0f);
        shader.SetFloat("uExposure", Exposure);
        shader.SetInt("uOperator", (int)Operator);
        shader.SetFloat("uToneMapping", ToneMapping ? 1.0f : 0.0f);
        shader.SetFloat("uGammaCorrection", GammaCorrection ? 1.0f : 0.0f);
    }
}
