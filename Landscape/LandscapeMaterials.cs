using Engine.Deferred;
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

// Trees, bushes and stones. For the geometry pass.
internal sealed class PlantMaterial(Vector3 leafColor) : Material
{
    private static readonly ShaderSource Source =
        ShaderSource.FromEmbeddedResources(typeof(PlantMaterial), "plant.vert.glsl", "plant.frag.glsl");

    protected override ShaderSource ShaderSource => Source;

    protected override void ApplyUniforms(ShaderProgram shader) => shader.SetVector3("uLeafColor", leafColor);
}

// Grass and flowers. For the geometry pass.
internal sealed class GrassMaterial : Material
{
    protected override ShaderSource ShaderSource { get; } =
        ShaderSource.FromEmbeddedResources(typeof(GrassMaterial), "grass.vert.glsl", "grass.frag.glsl");

    public float Time { get; set; }

    protected override void ApplyUniforms(ShaderProgram shader) => shader.SetFloat("uTime", Time);
}

// People, clothes and the campfire: one color for every part, see Part. For the geometry pass.
internal sealed class FigureMaterial(Vector3[] colors) : Material
{
    private static readonly ShaderSource Source =
        ShaderSource.FromEmbeddedResources(typeof(FigureMaterial), "figure.vert.glsl", "figure.frag.glsl");

    protected override ShaderSource ShaderSource => Source;

    public float Glow { get; init; }

    protected override void ApplyUniforms(ShaderProgram shader)
    {
        for (int i = 0; i < colors.Length; i++) shader.SetVector3($"uColors[{i}]", colors[i]);
        shader.SetFloat("uGlow", Glow);
    }
}

// Huts with everything in them. For the geometry pass.
internal sealed class HutMaterial : Material
{
    private static readonly ShaderSource Source =
        ShaderSource.FromEmbeddedResources(typeof(HutMaterial), "hut.vert.glsl", "hut.frag.glsl");

    protected override ShaderSource ShaderSource => Source;

    protected override void ApplyUniforms(ShaderProgram shader) { }
}

// The light of the fire in a hut, for DeferredRendering.DrawFullscreen (additive).
internal sealed class HutLightMaterial : Material
{
    protected override ShaderSource ShaderSource { get; } =
        ShaderSource.FromEmbeddedResources(typeof(HutLightMaterial), "clouds.vert.glsl", "hutlight.frag.glsl");

    public GBuffer GBuffer { get; set; } = null!;
    public HutShape Hut { get; set; } = null!;
    public Matrix4 WorldToHut { get; set; }
    public Vector3 Color { get; set; }                          // linear HDR

    protected override void ApplyUniforms(ShaderProgram shader)
    {
        shader.SetTexture("gColor", GBuffer.ColorTexture, 0);
        shader.SetTexture("gPosition", GBuffer.PositionTexture, 1);
        shader.SetTexture("gNormal", GBuffer.NormalTexture, 2);
        shader.SetMatrix4("uWorldToHut", WorldToHut);
        shader.SetVector3("uLight", Hut.Light);
        shader.SetVector3("uLightColor", Color);
        shader.SetVector3("uRoom", new Vector3(Hut.HalfWidth, Hut.RidgeHeight, Hut.HalfLength));
        shader.SetFloat("uWallThickness", HutShape.WallThickness);
        for (int i = 0; i < Hut.Openings.Length; i++)
        {
            shader.SetVector3($"uOpeningCenter[{i}]", Hut.Openings[i].Center);
            shader.SetVector3($"uOpeningSize[{i}]", Hut.Openings[i].HalfSize);
        }
    }
}

// Clouds in the sky, for DeferredRendering.DrawFullscreen. volumetric: with real thickness, but slower
internal sealed class CloudMaterial(bool volumetric) : Material
{
    protected override ShaderSource ShaderSource { get; } =
        ShaderSource.FromEmbeddedResources(typeof(CloudMaterial), "clouds.vert.glsl", volumetric ? "clouds.frag.glsl" : "flatclouds.frag.glsl");

    public Texture ColorTexture { get; set; } = null!;          // of the G-buffer: where is the sky?
    public Texture PositionTexture { get; set; } = null!;
    public Matrix4 InverseViewProjection { get; set; }          // screen position -> world position
    public float Time { get; set; }
    public bool ShadowsOnGround { get; set; }                   // false: the clouds, true: their shadows
    public Vector3 SunDirection { get; set; }
    public Vector3 LitColor { get; set; }                       // linear HDR
    public Vector3 ShadowColor { get; set; }

    // only for the flat clouds
    public float Cover { get; set; }                            // 0 = some clouds, 0.35 = no gap between them
    public Vector4 Horizon { get; set; }                        // color of the sky at the horizon, w = how much of it
    public Lightning Lightning { get; set; }

    protected override void ApplyUniforms(ShaderProgram shader)
    {
        if (!volumetric)
        {
            shader.SetFloat("uCover", Cover);
            shader.SetVector4("uHorizon", Horizon);
            shader.SetVector4("uFlash", new Vector4(Lightning.Direction, Lightning.Strength));
        }
        shader.SetTexture("gColor", ColorTexture, 0);
        shader.SetMatrix4("uInverseViewProjection", InverseViewProjection);
        shader.SetTexture("gPosition", PositionTexture, 1);
        shader.SetFloat("uShadowsOnGround", ShadowsOnGround ? 1 : 0);
        shader.SetFloat("uTime", Time);
        shader.SetVector3("uSunDirection", SunDirection.Normalized());
        shader.SetVector3("uLitColor", LitColor);
        shader.SetVector3("uShadowColor", ShadowColor);
    }
}

// A flash of lightning in the sky, for DeferredRendering.DrawFullscreen (additive)
internal sealed class LightningMaterial : Material
{
    protected override ShaderSource ShaderSource { get; } =
        ShaderSource.FromEmbeddedResources(typeof(LightningMaterial), "clouds.vert.glsl", "lightning.frag.glsl");

    public Texture ColorTexture { get; set; } = null!;          // of the G-buffer: where is the sky?
    public Matrix4 InverseViewProjection { get; set; }
    public Lightning Lightning { get; set; }

    protected override void ApplyUniforms(ShaderProgram shader)
    {
        shader.SetTexture("gColor", ColorTexture, 0);
        shader.SetMatrix4("uInverseViewProjection", InverseViewProjection);
        shader.SetFloat("uAngle", Lightning.Angle);
        shader.SetFloat("uStrength", Lightning.Strength);
        shader.SetFloat("uSeed", Lightning.Seed % 100);
    }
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
