using Engine.Deferred;
using Engine.Lighting;
using Engine.OpenGL;
using OpenTK.Mathematics;

namespace Engine.Materials.Deferred;

// Light pass for the directional light: drawn on a fullscreen quad, it reads the G-buffer at every
// pixel of the screen with the Cook-Torrance BRDF (PBR). The light itself comes from the renderer (OpenGlRenderer.DirectionalLight).
internal sealed class DirectionalLightPassMaterial : Material
{
    private static readonly ShaderSource Source =
        ShaderSource.FromEmbeddedResources(typeof(DirectionalLightPassMaterial),
            "fullscreen.vert.glsl", "directional_light_pass.frag.glsl");

    public GBuffer? GBuffer { get; set; }

    // null = no shadows; ShadowTexture must still be a valid texture array (a dummy without shadows)
    public CascadedShadowMap? Shadows { get; set; }
    public CascadedShadowMap? ShadowTexture { get; set; }
    public Vector3 CameraForward { get; set; } = -Vector3.UnitZ;

    protected internal override ShaderSource ShaderSource => Source;

    protected internal override void ApplyUniforms(ShaderProgram shader)
    {
        GBuffer gBuffer = GBuffer ?? throw new InvalidOperationException("No G-buffer set.");
        // all G-buffer textures are passed to the shader
        shader.SetTexture("gColor", gBuffer.ColorTexture, 0);
        shader.SetTexture("gNormal", gBuffer.NormalTexture, 1);
        shader.SetTexture("gPosition", gBuffer.PositionTexture, 2);
        shader.SetTexture("gMaterial", gBuffer.MaterialTexture, 3);

        CascadedShadowMap texture = ShadowTexture ?? throw new InvalidOperationException("No shadow texture set.");
        shader.SetTextureArray("uShadowMap", (Shadows ?? texture).TextureHandle, 4);
        shader.SetInt("uCascadeCount", Shadows?.CascadeCount ?? 0);
        if (Shadows is null) return;

        for (int i = 0; i < Shadows.CascadeCount; i++)
        {
            shader.SetMatrix4($"uCascadeViewProjection[{i}]", Shadows.GetViewProjection(i));
            shader.SetFloat($"uCascadeSplits[{i}]", Shadows.SplitDistances[i]);
            shader.SetFloat($"uCascadeTexelSize[{i}]", Shadows.GetTexelSize(i));
        }
        shader.SetFloat("uShadowTexelSize", 1.0f / Shadows.Resolution);
        shader.SetFloat("uNormalOffset", Shadows.NormalOffset);
        shader.SetVector3("uCameraForward", CameraForward);
    }
}
