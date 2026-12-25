using System.ComponentModel;
using System.Text.Json.Serialization;
using OpenTK.Mathematics;

namespace Engine.AI;

// The content of a scene file (*.scene.json) as plain data, without OpenGL: SceneFile reads, checks and
// writes it, SceneBuilder makes a Scene out of it. The JSON schema is generated from these classes, the
// descriptions end up in it (as help in the editor and for AI agents).
// Everything optional is null if it is not in the file, so that saving does not add anything.
public sealed class SceneData
{
    [JsonPropertyName("$schema"), Description("The schema of this file, for help in the editor.")]
    public string? Schema { get; set; }

    [Description("HDR panorama (.hdr) that lights the scene and is drawn as sky.")]
    public string? Environment { get; set; }

    public CameraData? Camera { get; set; }
    public RenderingData? Rendering { get; set; }
    public DirectionalLightData? DirectionalLight { get; set; }
    public List<PointLightData>? PointLights { get; set; }

    [Description("Own meshes by name. Nodes can also use \"cube\", \"sphere\", \"plane\" or an .obj file directly.")]
    public Dictionary<string, MeshData>? Meshes { get; set; }

    [Description("Materials by name.")]
    public Dictionary<string, MaterialData>? Materials { get; set; }

    [Description("The objects of the scene.")]
    public List<NodeData>? Nodes { get; set; }
}

public sealed record CameraData
{
    [Description("Default: [0, 2, 6]")]
    public Vector3? Position { get; set; }

    [Description("The point the camera looks at. Default: [0, 1, 0]")]
    public Vector3? Target { get; set; }

    [Description("Vertical field of view, 1 to 179. Default: 55")]
    public float? FieldOfViewDegrees { get; set; }
}

public enum ToneMappingData { Off, Reinhard, Exposure, Aces }

public sealed record RenderingData
{
    [Description("Brightness factor. Default: 1")]
    public float? Exposure { get; set; }

    [Description("Glow of bright areas, 0 = off. Default: 0.06")]
    public float? BloomIntensity { get; set; }

    [Description("Default: Aces")]
    public ToneMappingData? ToneMapping { get; set; }

    [Description("Shadows of the directional light. Default: true")]
    public bool? Shadows { get; set; }
}

public sealed record DirectionalLightData
{
    [Description("Direction from the scene towards the light. Default: the brightest point (sun) of the environment")]
    public Vector3? DirectionToLight { get; set; }

    [Description("Color and brightness, may be greater than 1. Default: [1, 1, 1]")]
    public Vector3? Color { get; set; }
}

public sealed record PointLightData
{
    public required Vector3 Position { get; set; }

    [Description("Color and brightness, may be greater than 1. Default: [10, 10, 10]")]
    public Vector3? Color { get; set; }

    [Description("Distance at which the light ends. Default: 4")]
    public float? Radius { get; set; }
}

public enum MeshTypeData { Cube, Sphere, Plane }

public sealed record MeshData
{
    [Description("Cube: edge length 1. Sphere: radius 1. Plane: horizontal, facing up. All around the origin.")]
    public required MeshTypeData Type { get; set; }

    [Description("Only for Plane: edge length. Default: 1")]
    public float? Size { get; set; }

    [Description("Only for Plane: how often the texture is repeated. Default: 1")]
    public float? TextureRepeat { get; set; }
}

public sealed record MaterialData
{
    [Description("The material is in its own file (*.material.json) with the same properties. Nothing else may be set here.")]
    public string? File { get; set; }

    [Description("Plain color as in an image editor (sRGB), each value 0 to 1. Default: [0.8, 0.8, 0.8]")]
    public Vector3? Color { get; set; }

    [Description("Color from an image file, instead of color.")]
    public string? ColorTexture { get; set; }

    [Description("Normal map in tangent space.")]
    public string? NormalMap { get; set; }

    [Description("0 = non-metal, 1 = metal. Default: 0")]
    public float? Metalness { get; set; }

    [Description("0 = smooth like a mirror, 1 = rough. Default: 0.5")]
    public float? Roughness { get; set; }

    [Description("Unity mask map (red = metalness, green = ambient occlusion, alpha = smoothness), instead of metalness and roughness.")]
    public string? MaskMap { get; set; }

    [Description("Only with maskMap: strength of the ambient occlusion, 0 to 1. Default: 1")]
    public float? OcclusionStrength { get; set; }

    [Description("Color of the light the surface emits itself. It glows, but does not light other objects.")]
    public Vector3? EmissionColor { get; set; }

    [Description("Brightness factor of emissionColor, may be greater than 1. Default: 1")]
    public float? EmissionStrength { get; set; }

    [Description("Image that says where the surface emits (white) and where not (black).")]
    public string? EmissionMap { get; set; }
}

public sealed record NodeData
{
    [Description("Unique name of the object.")]
    public required string Name { get; set; }

    [Description("\"cube\", \"sphere\", \"plane\", an .obj file or a name from meshes. Without mesh the node only groups its children.")]
    public string? Mesh { get; set; }

    [Description("A name from materials. Needed if there is a mesh.")]
    public string? Material { get; set; }

    [Description("Relative to the parent, y is up. Default: [0, 0, 0]")]
    public Vector3? Position { get; set; }

    [Description("Rotation around x, y and z in degrees. Default: [0, 0, 0]")]
    public Vector3? RotationDegrees { get; set; }

    [Description("Default: [1, 1, 1]")]
    public Vector3? Scale { get; set; }

    [Description("Default: true")]
    public bool? CastShadows { get; set; }

    [Description("Default: true")]
    public bool? ReceiveShadows { get; set; }

    [Description("Nodes that move together with this one.")]
    public List<NodeData>? Children { get; set; }
}
