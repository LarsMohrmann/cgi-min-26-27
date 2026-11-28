using Engine.Deferred;
using Engine.Lighting;
using Engine.OpenGL;
using OpenTK.Mathematics;

namespace Engine.Materials.Deferred;

// Light pass for the environment (image based lighting): drawn on a fullscreen quad, it reads the
// G-buffer and the maps of an EnvironmentMap. Pixels without geometry get the sky.
internal sealed class EnvironmentLightPassMaterial : Material
{
    private static readonly ShaderSource Source =
        ShaderSource.FromEmbeddedResources(typeof(EnvironmentLightPassMaterial),
            "fullscreen.vert.glsl", "environment_light_pass.frag.glsl");

    public GBuffer? GBuffer { get; set; }
    public EnvironmentMap? Environment { get; set; }
    public Matrix4 InverseViewProjection { get; set; } = Matrix4.Identity;

    protected internal override ShaderSource ShaderSource => Source;

    protected internal override void ApplyUniforms(ShaderProgram shader)
    {
        GBuffer gBuffer = GBuffer ?? throw new InvalidOperationException("No G-buffer set.");
        EnvironmentMap environment = Environment ?? throw new InvalidOperationException("No environment map set.");

        shader.SetTexture("gColor", gBuffer.ColorTexture, 0);
        shader.SetTexture("gNormal", gBuffer.NormalTexture, 1);
        shader.SetTexture("gPosition", gBuffer.PositionTexture, 2);
        shader.SetTexture("gMaterial", gBuffer.MaterialTexture, 3);
        shader.SetCubeTexture("uSky", environment.Sky, 4);
        shader.SetCubeTexture("uIrradianceMap", environment.Irradiance, 5);
        shader.SetCubeTexture("uSpecularMap", environment.Specular, 6);
        shader.SetTexture("uBrdfLookup", environment.BrdfLookup, 7);
        shader.SetFloat("uSpecularMaxLod", environment.Specular.MipLevels - 1);
        shader.SetFloat("uIntensity", environment.Intensity);
        shader.SetMatrix4("uInverseViewProjection", InverseViewProjection);
    }
}
