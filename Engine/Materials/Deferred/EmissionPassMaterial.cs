using Engine.Deferred;
using Engine.OpenGL;

namespace Engine.Materials.Deferred;

// Adds the emission of the G-buffer to the light buffer (fullscreen quad, additive blending).
internal sealed class EmissionPassMaterial : Material
{
    private static readonly ShaderSource Source =
        ShaderSource.FromEmbeddedResources(typeof(EmissionPassMaterial), "fullscreen.vert.glsl", "emission_pass.frag.glsl");

    public GBuffer? GBuffer { get; set; }

    protected internal override ShaderSource ShaderSource => Source;

    protected internal override void ApplyUniforms(ShaderProgram shader)
    {
        GBuffer gBuffer = GBuffer ?? throw new InvalidOperationException("No G-buffer set.");
        shader.SetTexture("gColor", gBuffer.ColorTexture, 0);
        shader.SetTexture("gEmission", gBuffer.EmissionTexture, 1);
    }
}
