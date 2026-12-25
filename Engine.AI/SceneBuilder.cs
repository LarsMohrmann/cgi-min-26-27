using Engine.Deferred;
using Engine.Geometry;
using Engine.Geometry.Loaders;
using Engine.Lighting;
using Engine.Materials.Deferred;
using Engine.OpenGL;
using Engine.Scenes;
using OpenTK.Mathematics;

namespace Engine.AI;

// A scene made from a scene file, ready to be drawn. The meshes and textures belong to the SceneBuilder.
public sealed class BuiltScene
{
    public required SceneFile File { get; init; }
    public required Scene Scene { get; init; }
    public required EnvironmentMap? Environment { get; init; }
    public required DirectionalLight DirectionalLight { get; init; }
    public required IReadOnlyList<PointLight> PointLights { get; init; }
    public required bool Shadows { get; init; }
}

// Makes a Scene out of a scene file. All meshes, textures and environments are kept: building the scene
// again after a small change only loads files that are new or have changed (hot reload).
public sealed class SceneBuilder : IDisposable
{
    internal static readonly Vector3 DefaultCameraPosition = new(0, 2, 6);
    internal static readonly Vector3 DefaultCameraTarget = new(0, 1, 0);

    // key: what it was made from, e.g. file name and time of the last change
    private readonly Dictionary<string, IDisposable> _resources = new();

    public BuiltScene Build(SceneFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        SceneData data = file.Data;

        var materials = file.Materials.ToDictionary(m => m.Key, m => BuildMaterial(file, m.Value));
        var scene = new Scene();
        foreach (NodeData node in data.Nodes ?? []) scene.Add(BuildNode(file, node, materials));
        scene.Update();

        EnvironmentMap? environment = data.Environment is null ? null
            : FromFile(file.FullPath(data.Environment), path => EnvironmentMap.FromHdrFile(path));

        // without a directional light in the file: a black one, the engine always has one
        DirectionalLightData sun = data.DirectionalLight ?? new DirectionalLightData { Color = Vector3.Zero };
        var directionalLight = new DirectionalLight
        {
            Direction = sun.DirectionToLight ?? environment?.SunDirection ?? new Vector3(1, 1, 1),
            DiffuseColor = sun.Color ?? Vector3.One,
            AmbientColor = Vector3.Zero
        };

        return new BuiltScene
        {
            File = file,
            Scene = scene,
            Environment = environment,
            DirectionalLight = directionalLight,
            PointLights = (data.PointLights ?? []).Select(light => new PointLight
            {
                Position = light.Position,
                DiffuseColor = light.Color ?? new Vector3(10),
                Radius = light.Radius ?? 4
            }).ToList(),
            Shadows = (data.Rendering?.Shadows ?? true) && directionalLight.DiffuseColor != Vector3.Zero
        };
    }

    public static void ApplyCamera(CameraData? data, Camera camera)
    {
        camera.LookAt(data?.Position ?? DefaultCameraPosition, data?.Target ?? DefaultCameraTarget);
        camera.FieldOfViewDegrees = data?.FieldOfViewDegrees ?? 55;
    }

    public static void ApplyRendering(RenderingData? data, DeferredRendering rendering)
    {
        ToneMappingData toneMapping = data?.ToneMapping ?? ToneMappingData.Aces;
        rendering.Exposure = data?.Exposure ?? 1;
        rendering.BloomIntensity = data?.BloomIntensity ?? 0.06f;
        rendering.ToneMapping = toneMapping != ToneMappingData.Off;
        if (rendering.ToneMapping) rendering.ToneMappingOperator = Enum.Parse<ToneMappingOperator>(toneMapping.ToString());
    }

    private SceneNode BuildNode(SceneFile file, NodeData data, Dictionary<string, GBufferMaterial> materials)
    {
        Vector3 radians = (data.RotationDegrees ?? Vector3.Zero) * (MathF.PI / 180.0f);
        var node = new SceneNode(data.Name)
        {
            Mesh = data.Mesh is null ? null : BuildMesh(file, data.Mesh),
            Material = data.Material is null ? null : materials[data.Material],
            Position = data.Position ?? Vector3.Zero,
            Rotation = Quaternion.FromEulerAngles(radians),
            Scale = data.Scale ?? Vector3.One,
            CastShadows = data.CastShadows ?? true,
            ReceiveShadows = data.ReceiveShadows ?? true
        };
        foreach (NodeData child in data.Children ?? []) node.AddChild(BuildNode(file, child, materials));
        return node;
    }

    private Mesh BuildMesh(SceneFile file, string name)
    {
        if (file.Data.Meshes?.GetValueOrDefault(name) is MeshData own) return Primitive(own, name);
        if (SceneFile.IsBuiltIn(name)) return Primitive(new MeshData { Type = Enum.Parse<MeshTypeData>(name, ignoreCase: true) }, name);
        return FromFile(file.FullPath(name), path => new Mesh(ObjLoader.Load(path)) { Name = name });
    }

    private Mesh Primitive(MeshData data, string name) => Get($"{name} {data}", () => new Mesh(data.Type switch
    {
        MeshTypeData.Cube => Primitives.CreateCube(1.0f),
        MeshTypeData.Sphere => Primitives.CreateSphere(1.0f, 48, 96),
        _ => Primitives.CreatePlane(data.Size ?? 1, data.TextureRepeat ?? 1)
    }) { Name = name });

    private GBufferMaterial BuildMaterial(SceneFile file, MaterialData data)
    {
        Texture? Image(string? name) => name is null ? null : FromFile(file.FullPath(name), Texture.FromFile);

        return new GBufferMaterial(Image(data.ColorTexture) ?? Plain(data.Color ?? new Vector3(0.8f)),
                                   Image(data.NormalMap) ?? Plain(new Vector3(128, 128, 255) / 255))
        {
            Metalness = data.Metalness ?? 0,
            Roughness = data.Roughness ?? 0.5f,
            MaskMap = Image(data.MaskMap),
            OcclusionStrength = data.OcclusionStrength ?? 1,
            EmissionColor = data.EmissionColor ?? Vector3.Zero,
            EmissionStrength = data.EmissionStrength ?? 1,
            EmissionMap = Image(data.EmissionMap)
        };
    }

    // A texture with a single pixel; 0..1 becomes 0..255
    private Texture Plain(Vector3 color)
    {
        static byte Byte(float value) => (byte)MathF.Round(value * 255);
        (byte r, byte g, byte b) = (Byte(color.X), Byte(color.Y), Byte(color.Z));
        return Get($"color {r} {g} {b}", () => Texture.FromColor(r, g, b));
    }

    private T FromFile<T>(string path, Func<string, T> load) where T : IDisposable =>
        Get($"{path} {File.GetLastWriteTimeUtc(path).Ticks}", () => load(path));

    private T Get<T>(string key, Func<T> create) where T : IDisposable
    {
        key = typeof(T).Name + " " + key;
        if (!_resources.TryGetValue(key, out IDisposable? resource))
            _resources.Add(key, resource = create());
        return (T)resource;
    }

    public void Dispose()
    {
        foreach (IDisposable resource in _resources.Values) resource.Dispose();
        _resources.Clear();
    }
}
