using Engine.Materials;
using Engine.OpenGL;
using OpenTK.Mathematics;

namespace Landscape;

// Grass, rock, gravel and snow, mixed by height and slope (see terrain.frag.glsl). For the geometry pass.
internal sealed class TerrainMaterial : Material
{
    protected override ShaderSource ShaderSource { get; } =
        ShaderSource.FromEmbeddedResources(typeof(TerrainMaterial), "terrain.vert.glsl", "terrain.frag.glsl");

    // For the mirror image: leaves out what is under water. There the camera looks up from below.
    public bool OnlyAboveWater { get; set; }

    protected override void ApplyUniforms(ShaderProgram shader) => shader.SetFloat("uLowest", OnlyAboveWater ? -0.05f : -1000);
}

// The lake: dark water with small waves that shows the mirror image. For the geometry pass.
internal sealed class WaterMaterial : Material
{
    protected override ShaderSource ShaderSource { get; } =
        ShaderSource.FromEmbeddedResources(typeof(WaterMaterial), "terrain.vert.glsl", "water.frag.glsl");

    public float Time { get; set; }
    public Texture MirrorImage { get; set; } = null!;           // linear HDR
    public Matrix4 MirrorViewProjection { get; set; }           // of the camera that has drawn it

    protected override void ApplyUniforms(ShaderProgram shader)
    {
        shader.SetFloat("uTime", Time);
        shader.SetTexture("uMirrorImage", MirrorImage, 0);
        shader.SetMatrix4("uMirrorViewProjection", MirrorViewProjection);
    }
}
