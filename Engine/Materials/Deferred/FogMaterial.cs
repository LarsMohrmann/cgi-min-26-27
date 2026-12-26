using Engine.Deferred;
using Engine.OpenGL;
using OpenTK.Mathematics;

namespace Engine.Materials.Deferred;

// Fog in the distance, drawn on a fullscreen quad after the light passes.
internal sealed class FogMaterial : Material
{
    private static readonly ShaderSource Source =
        ShaderSource.FromEmbeddedResources(typeof(FogMaterial), "fullscreen.vert.glsl", "fog.frag.glsl");

    public GBuffer? GBuffer { get; set; }
    public Vector3 Color { get; set; }
    public float Density { get; set; }

    protected internal override ShaderSource ShaderSource => Source;

    protected internal override void ApplyUniforms(ShaderProgram shader)
    {
        GBuffer gBuffer = GBuffer ?? throw new InvalidOperationException("No G-buffer set.");
        shader.SetTexture("gPosition", gBuffer.PositionTexture, 0);
        shader.SetTexture("gColor", gBuffer.ColorTexture, 1);
        shader.SetVector3("uFogColor", Color);
        shader.SetFloat("uFogDensity", Density);
    }
}
