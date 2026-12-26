using Engine.Deferred;
using Engine.Lighting;
using Engine.OpenGL;
using OpenTK.Mathematics;

namespace Engine.Materials.Deferred;

// Light pass for one spotlight: like the one of the point light, but drawn on a cone.
// The vertex shader is the same, it only places the light volume.
internal sealed class SpotLightPassMaterial : Material
{
    private static readonly ShaderSource Source =
        ShaderSource.FromEmbeddedResources(typeof(SpotLightPassMaterial),
            "point_light_pass.vert.glsl", "spot_light_pass.frag.glsl");

    public GBuffer? GBuffer { get; set; }
    public SpotLight? Light { get; set; }

    protected internal override ShaderSource ShaderSource => Source;

    protected internal override void ApplyUniforms(ShaderProgram shader)
    {
        GBuffer gBuffer = GBuffer ?? throw new InvalidOperationException("No G-buffer set.");
        SpotLight light = Light ?? throw new InvalidOperationException("No spotlight set.");

        shader.SetTexture("gColor", gBuffer.ColorTexture, 0);
        shader.SetTexture("gNormal", gBuffer.NormalTexture, 1);
        shader.SetTexture("gPosition", gBuffer.PositionTexture, 2);
        shader.SetTexture("gMaterial", gBuffer.MaterialTexture, 3);
        shader.SetVector2("uScreenSize", new Vector2(gBuffer.Width, gBuffer.Height));

        shader.SetVector3("uSpotLightPosition", light.Position);
        shader.SetVector3("uSpotLightDirection", light.Direction);
        shader.SetFloat("uSpotLightRange", light.Range);
        shader.SetVector3("uSpotLightDiffuseColor", light.DiffuseColor);

        // the shader compares cosines, so it does not have to calculate an angle for every pixel
        float outer = MathF.Cos(MathHelper.DegreesToRadians(light.AngleDegrees));
        float inner = MathF.Cos(MathHelper.DegreesToRadians(MathF.Min(light.InnerAngleDegrees, light.AngleDegrees)));
        shader.SetFloat("uSpotLightCosOuter", outer);
        shader.SetFloat("uSpotLightCosInner", MathF.Max(inner, outer + 0.0001f));   // smoothstep needs a difference
    }
}
