using Engine.Lighting;
using Engine.Materials;
using Engine.OpenGL;
using OpenTK.Mathematics;

namespace Village;

// All materials are for the geometry pass of the deferred rendering.
internal sealed class GroundMaterial(Texture pavingColor, Texture pavingSurface) : Material
{
    protected override ShaderSource ShaderSource { get; } =
        ShaderSource.FromEmbeddedResources(typeof(GroundMaterial), "village.vert.glsl", "ground.frag.glsl");

    // For the mirror image: leaves out what is under water. There the camera looks up from below.
    public bool OnlyAboveWater { get; set; }

    protected override void ApplyUniforms(ShaderProgram shader)
    {
        shader.SetFloat("uLowest", OnlyAboveWater ? -0.05f : -1000);
        for (int i = 0; i < Layout.Beds.Length; i++) shader.SetVector3($"uBeds[{i}]", new Vector3(Layout.ToWorld(Layout.Beds[i].Center)) { Z = Layout.Beds[i].Radius });
        shader.SetTexture("uPavingColor", pavingColor, 0);
        shader.SetTexture("uPavingSurface", pavingSurface, 1);
    }
}

// Everything that was built by people: all of it takes its color and surface from the trim sheet.
internal sealed class HouseMaterial(Texture color, Texture surface, Vector3 plasterColor) : Material
{
    private static readonly ShaderSource Source =
        ShaderSource.FromEmbeddedResources(typeof(HouseMaterial), "house.vert.glsl", "house.frag.glsl");

    protected override ShaderSource ShaderSource => Source;

    public Vector3 WindowLight { get; set; }        // linear HDR color, only for windows with light
    public bool IsInside { get; init; }

    // What lies in a room of this house only gets the light of the sky that comes in through its windows and its door
    public OpenHouse? House { get; set; }
    public Vector3 GlassLight { get; set; }         // of the sky behind colored panes
    public float DoorLight { get; set; } = 1;       // 0 = the door is closed

    protected override void ApplyUniforms(ShaderProgram shader)
    {
        shader.SetTexture("uColorTexture", color, 0);
        shader.SetTexture("uSurfaceTexture", surface, 1);
        shader.SetVector3("uPlasterColor", plasterColor);
        shader.SetVector3("uWindowLight", WindowLight);
        shader.SetVector3("uGlassLight", GlassLight);
        shader.SetInt("uOpeningCount", House?.Openings.Length ?? 0);
        if (House is null) return;
        shader.SetMatrix4("uToHouse", House.ToHouse);
        shader.SetVector2("uHouseSize", House.Building.Size / 2);
        shader.SetInt("uRoomCount", House.Rooms.Length);
        for (int i = 0; i < House.Rooms.Length; i++)
        {
            shader.SetVector4($"uRoomLow[{i}]", new Vector4(House.Rooms[i].Low, House.Rooms[i].Light));
            shader.SetVector3($"uRoomHigh[{i}]", House.Rooms[i].High);
        }
        for (int i = 0; i < House.Openings.Length; i++)
        {
            Opening opening = House.Openings[i];
            shader.SetVector4($"uOpenings[{i}]", new Vector4(opening.Middle, opening.Area * (opening.IsDoor ? DoorLight : 1)));
            shader.SetFloat($"uOpeningLight[{i}]", House.LightOf(opening));
        }
    }
}

internal sealed class TreeMaterial(Species species) : Material
{
    private static readonly ShaderSource Source =
        ShaderSource.FromEmbeddedResources(typeof(TreeMaterial), "tree.vert.glsl", "tree.frag.glsl");

    protected override ShaderSource ShaderSource => Source;

    public DirectionalLight Sun { get; set; } = new();      // it shines through the leaves
    public float Time { get; set; }
    public float Wind { get; set; } = 1;

    protected override void ApplyUniforms(ShaderProgram shader)
    {
        shader.SetVector3("uLeafColor", species.LeafColor);
        shader.SetVector3("uBarkColor", species.BarkColor);
        shader.SetFloat("uColorful", species.Colorful);
        shader.SetFloat("uTime", Time);
        shader.SetFloat("uWind", Wind * species.Sway);
        shader.SetVector3("uSunDirection", Sun.Direction.Normalized());
        shader.SetVector3("uSunColor", Sun.DiffuseColor);
    }
}

internal sealed class RiverMaterial : Material
{
    protected override ShaderSource ShaderSource { get; } =
        ShaderSource.FromEmbeddedResources(typeof(RiverMaterial), "village.vert.glsl", "river.frag.glsl");

    public float Time { get; set; }
    public Texture MirrorImage { get; set; } = null!;           // linear HDR
    public Matrix4 MirrorViewProjection { get; set; }           // of the camera that has drawn it

    protected override void ApplyUniforms(ShaderProgram shader)
    {
        shader.SetFloat("uTime", Time);
        shader.SetFloat("uFlowSpeed", Layout.FlowSpeed);
        shader.SetTexture("uMirrorImage", MirrorImage, 0);
        shader.SetMatrix4("uMirrorViewProjection", MirrorViewProjection);
    }
}
