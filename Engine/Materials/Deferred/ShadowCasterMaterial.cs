using Engine.OpenGL;
using OpenTK.Mathematics;

namespace Engine.Materials.Deferred;

// Draws an object into a shadow map: only the depth seen from the light, no color.
internal sealed class ShadowCasterMaterial : Material
{
    private static readonly ShaderSource Source =
        ShaderSource.FromEmbeddedResources(typeof(ShadowCasterMaterial), "shadow_caster.vert.glsl", "shadow_caster.frag.glsl");

    public Matrix4 LightViewProjection { get; set; } = Matrix4.Identity;

    protected internal override ShaderSource ShaderSource => Source;

    protected internal override void ApplyUniforms(ShaderProgram shader)
    {
        shader.SetMatrix4("uLightViewProjection", LightViewProjection);
    }
}
