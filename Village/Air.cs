using Engine.Materials;
using Engine.OpenGL;
using Landscape;
using OpenTK.Mathematics;

namespace Village;

// The air at one time of day, see air.frag.glsl. All colors are linear HDR. Sun: where one sees it. SunInImage: only if
// that is not the place where the image of the sky has its sun; then that one is hidden and a new one is drawn.
internal sealed record Air(Vector3 Sun, Vector4 SkyColor, Vector3 HazeColor, Vector3 GlowColor, float Density, float Bloom, Vector3 SunInImage = default);

// The times of day of Landscape, but day, afternoon and evening are warmer and softer here. Night and storm are the same, without Air.
internal static class VillageMoods
{
    // The sun moves from the east to the south and shines on the houses of the market square. In the evening it stands above the
    // forest at the other bank. There its light is steeper than it looks, otherwise the whole village would be in the shadow.
    private static readonly Vector3 DaySun = new(0.80f, 0.42f, 0.30f), AfternoonSun = new(0.50f, 0.34f, 0.72f), EveningSun = new(-0.53f, 0.20f, 0.82f);
    private static readonly Vector3 SunInDayImage = new(-0.53f, 0.64f, 0.55f);

    // both in the order of TimeOfDay
    public static readonly LandscapeWindow.Mood[] Moods =
    [
        LandscapeWindow.Moods[0] with
        {
            SunDirection = DaySun, SunColor = new(4.6f, 3.3f, 2.0f),
            CloudLit = new(1.70f, 1.40f, 1.08f), CloudShadow = new(0.52f, 0.48f, 0.60f), Horizon = new(1.15f, 0.92f, 0.70f, 0.65f)
        },
        LandscapeWindow.Moods[1] with
        {
            SunDirection = AfternoonSun, SunColor = new(5.0f, 2.8f, 1.2f), CloudLit = new(1.75f, 1.08f, 0.60f), CloudShadow = new(0.55f, 0.40f, 0.46f), Horizon = new(1.35f, 0.78f, 0.38f, 0.85f)
        },
        LandscapeWindow.Moods[2] with { SunDirection = new(-0.10f, 0.40f, 0.85f), SunColor = new(2.7f, 1.3f, 0.6f), CloudLit = new(1.05f, 0.42f, 0.16f), CloudShadow = new(0.12f, 0.08f, 0.11f) },
        LandscapeWindow.Moods[3],
        LandscapeWindow.Moods[4]
    ];

    // Behind some windows there is light, in the evening and at night
    public static readonly Vector3[] WindowLights = [Vector3.Zero, Vector3.Zero, new(1.7f, 0.52f, 0.08f), new(0.85f, 0.25f, 0.035f), Vector3.Zero];

    // and lanterns, torches and fires burn (color of the light one meter away from a lantern)
    public static readonly Vector3[] FireColors = [Vector3.Zero, Vector3.Zero, new(2.4f, 0.95f, 0.26f), new(1.5f, 0.56f, 0.14f), Vector3.Zero];

    // In a room the hearth and the lanterns always burn. Outside it is much brighter by day, and as with a camera the eyes get used to
    // the dark room (RoomExposure: factor)
    public static readonly Vector3[] RoomFireColors = [new(5.5f, 2.6f, 0.95f), new(5.5f, 2.6f, 0.95f), new(5.5f, 2.5f, 0.85f), new(4.2f, 1.8f, 0.55f), new(4.2f, 1.8f, 0.55f)];
    public static readonly float[] RoomExposures = [2.2f, 2.2f, 1.7f, 1.3f, 1.4f];

    // The sky behind the colored windows of the church
    public static readonly Vector3[] GlassLights = [new(0.62f, 0.56f, 0.48f), new(0.66f, 0.52f, 0.38f), new(0.34f, 0.25f, 0.23f), new(0.05f, 0.07f, 0.12f), new(0.08f, 0.1f, 0.14f)];

    // Trees only move at night and in the storm
    public static readonly float[] Winds = [0, 0, 0, 1, 2.2f];

    // On the tables of the market: 2 = many, 1 = few, 0 = nothing
    public static readonly int[] Goods = [2, 2, 1, 0, 0];

    public static readonly Air?[] Airs =
    [
        new(DaySun, new(0.30f, 0.52f, 0.85f, 0.55f), new(0.62f, 0.68f, 0.80f), new(1.45f, 1.02f, 0.58f), 0.0008f, 0.07f, SunInDayImage),
        new(AfternoonSun, new(0.34f, 0.48f, 0.72f, 0.55f), new(0.72f, 0.60f, 0.56f), new(1.60f, 0.92f, 0.38f), 0.0010f, 0.08f, SunInDayImage),
        new(EveningSun, new(0.065f, 0.115f, 0.18f, 0.85f), new(0.20f, 0.17f, 0.20f), new(0.95f, 0.40f, 0.13f), 0.0011f, 0.07f),
        null,
        null
    ];
}

// The river mirrors the light buffer. Light that surfaces emit themselves is only added to it by ToneMapToScreen, and the mirror image is never
// shown on the screen. So this adds it there (DrawFullscreen with additive: true).
internal sealed class WindowLightMaterial : Material
{
    protected override ShaderSource ShaderSource { get; } =
        ShaderSource.FromEmbeddedResources(typeof(WindowLightMaterial), "air.vert.glsl", "window_light.frag.glsl");

    public Texture EmissionTexture { get; set; } = null!;       // of the G-buffer

    protected override void ApplyUniforms(ShaderProgram shader) => shader.SetTexture("gEmission", EmissionTexture, 0);
}

// For DeferredRendering.DrawFullscreen, once before the clouds and once after them
internal sealed class AirMaterial : Material
{
    protected override ShaderSource ShaderSource { get; } =
        ShaderSource.FromEmbeddedResources(typeof(AirMaterial), "air.vert.glsl", "air.frag.glsl");

    public Air Air { get; set; } = null!;
    public bool IsBehindClouds { get; set; }
    public Texture ColorTexture { get; set; } = null!;          // of the G-buffer
    public Texture PositionTexture { get; set; } = null!;
    public Matrix4 InverseViewProjection { get; set; }

    protected override void ApplyUniforms(ShaderProgram shader)
    {
        shader.SetTexture("gColor", ColorTexture, 0);
        shader.SetTexture("gPosition", PositionTexture, 1);
        shader.SetMatrix4("uInverseViewProjection", InverseViewProjection);
        shader.SetVector3("uSunDirection", Air.Sun.Normalized());
        shader.SetVector3("uSunInImage", Air.SunInImage == Vector3.Zero ? Vector3.Zero : Air.SunInImage.Normalized());
        shader.SetFloat("uIsBehindClouds", IsBehindClouds ? 1 : 0);
        shader.SetVector4("uSkyColor", Air.SkyColor);
        shader.SetVector3("uHazeColor", Air.HazeColor);
        shader.SetVector3("uGlowColor", Air.GlowColor);
        shader.SetFloat("uDensity", Air.Density);
    }
}
