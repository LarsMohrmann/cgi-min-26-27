using Engine.Deferred;
using Engine.Geometry;
using Engine.Geometry.Loaders;
using Engine.Gltf;
using Engine.Lighting;
using Engine.Materials.Deferred;
using Engine.OpenGL;
using Engine.Physics;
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
    public required IReadOnlyList<SpotLight> SpotLights { get; init; }
    public required bool Shadows { get; init; }

    // The nodes with their data from the file
    public required IReadOnlyDictionary<SceneNode, NodeData> Nodes { get; init; }

    // The shapes of all nodes that take part in the physics
    public required IReadOnlyDictionary<SceneNode, Collider> Colliders { get; init; }

    // The lights of nodes; they are also in PointLights.
    public required IReadOnlyDictionary<SceneNode, PointLight> NodeLights { get; init; }

    // Calculates the world matrices and moves the lights to their nodes. Call it after nodes were moved.
    public void Update()
    {
        Scene.Update();
        foreach ((SceneNode node, PointLight light) in NodeLights) light.Position = node.WorldPosition;
    }
}

// Makes a Scene out of a scene file. All meshes, textures and environments are kept: building the scene
// again after a small change only loads files that are new or have changed (hot reload).
public sealed class SceneBuilder : IDisposable
{
    public static readonly Vector3 DefaultCameraPosition = new(0, 2, 6);
    public static readonly Vector3 DefaultCameraTarget = new(0, 1, 0);

    // key: what it was made from, e.g. file name and time of the last change
    private readonly Dictionary<string, IDisposable> _resources = new();

    // the triangles of model files, for the physics
    private readonly Dictionary<string, Vector3[]> _triangles = new();

    public BuiltScene Build(SceneFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        SceneData data = file.Data;

        var materials = file.Materials.ToDictionary(m => m.Key, m => BuildMaterial(file, m.Value));
        var scene = new Scene();
        var nodes = new Dictionary<SceneNode, NodeData>();
        foreach (NodeData node in data.Nodes ?? []) scene.Add(BuildNode(file, node, materials, nodes));

        EnvironmentMap? environment = data.Environment is null ? null
            : FromFile(file.FullPath(data.Environment), path => EnvironmentMap.FromHdrFile(path));

        // without a directional light in the file: a black one, the engine always has one
        DirectionalLightData sun = data.DirectionalLight ?? new DirectionalLightData { Color = Vector3.Zero };
        var directionalLight = new DirectionalLight
        {
            Direction = sun.DirectionToLight ?? (environment is null ? new Vector3(1, 1, 1) : RaisedSun(environment.SunDirection)),
            DiffuseColor = sun.Color ?? Vector3.One,
            AmbientColor = Vector3.Zero
        };

        Dictionary<SceneNode, PointLight> nodeLights = nodes.Where(n => n.Value.Light is not null).ToDictionary(n => n.Key, n => new PointLight
        {
            DiffuseColor = n.Value.Light!.Color ?? new Vector3(10),
            Radius = n.Value.Light.Radius ?? 4
        });

        var built = new BuiltScene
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
            }).Concat(nodeLights.Values).ToList(),
            SpotLights = (data.SpotLights ?? []).Select(light => new SpotLight
            {
                Position = light.Position,
                Direction = light.Direction ?? -Vector3.UnitY,
                DiffuseColor = light.Color ?? new Vector3(10),
                Range = light.Range ?? 10,
                AngleDegrees = light.AngleDegrees ?? 30,
                InnerAngleDegrees = light.InnerAngleDegrees ?? (light.AngleDegrees ?? 30) * 2 / 3
            }).ToList(),
            Shadows = (data.Rendering?.Shadows ?? true) && directionalLight.DiffuseColor != Vector3.Zero,
            Nodes = nodes,
            Colliders = nodes.Where(n => n.Value.Body is not null).ToDictionary(n => n.Key, n => BuildCollider(file, n.Value)),
            NodeLights = nodeLights
        };
        built.Update();
        return built;
    }

    // The sun of a sunset is almost at the horizon: its shadows would be very long and faint. As in the example,
    // the direction is kept, but the sun is raised to about 40 degrees.
    private static Vector3 RaisedSun(Vector3 sun)
    {
        var horizontal = new Vector3(sun.X, 0, sun.Z);
        return sun.Y >= 0.65f || horizontal == Vector3.Zero ? sun : horizontal.Normalized() * 0.76f + Vector3.UnitY * 0.65f;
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

    private SceneNode BuildNode(SceneFile file, NodeData data, Dictionary<string, GBufferMaterial> materials,
                                Dictionary<SceneNode, NodeData> nodes)
    {
        Vector3 radians = (data.RotationDegrees ?? Vector3.Zero) * (MathF.PI / 180.0f);
        GBufferMaterial? material = data.Material is null ? null : materials[data.Material];
        SceneNode node = SceneFile.IsGltf(data.Mesh) && file.MeshType(data.Mesh) is null
            ? FromFile(file.FullPath(data.Mesh!), path => GltfModel.Load(path).Upload()).CreateNode(data.Name, material)
            : new SceneNode(data.Name, data.Mesh is null ? null : BuildMesh(file, data.Mesh), material);
        node.Position = data.Position ?? Vector3.Zero;
        node.Rotation = Quaternion.FromEulerAngles(radians);
        node.Scale = data.Scale ?? Vector3.One;
        // a glTF model can consist of several parts, which are children here
        foreach (SceneNode part in node.Children.Prepend(node))
        {
            part.CastShadows = data.CastShadows ?? true;
            part.ReceiveShadows = data.ReceiveShadows ?? true;
        }
        foreach (NodeData child in data.Children ?? []) node.AddChild(BuildNode(file, child, materials, nodes));
        nodes.Add(node, data);
        return node;
    }

    private Mesh BuildMesh(SceneFile file, string name)
    {
        if (file.Data.Meshes?.GetValueOrDefault(name) is MeshData own) return Primitive(own, name);
        if (SceneFile.IsBuiltIn(name)) return Primitive(new MeshData { Type = Enum.Parse<MeshTypeData>(name, ignoreCase: true) }, name);
        return FromFile(file.FullPath(name), path => new Mesh(ObjLoader.Load(path)) { Name = name });
    }

    // The shape for the physics, in the size of the node
    private Collider BuildCollider(SceneFile file, NodeData node)
    {
        Vector3 scale = node.Scale ?? Vector3.One;
        Vector3 size = Vector3.ComponentMax(scale, -scale);     // absolute values
        switch (file.MeshType(node.Mesh))
        {
            case MeshTypeData.Cube:
                return new Collider.Box(size);
            case MeshTypeData.Sphere:
                return new Collider.Sphere(size.X);
            case MeshTypeData.Plane:
                // a thick box below the surface, so that fast objects do not fall through
                float edge = file.Data.Meshes?.GetValueOrDefault(node.Mesh!)?.Size ?? 1;
                return new Collider.Box(new Vector3(edge * size.X, 1, edge * size.Z)) { Offset = new Vector3(0, -0.5f, 0) };
        }

        string path = file.FullPath(node.Mesh!);
        string key = $"{path} {File.GetLastWriteTimeUtc(path).Ticks}";
        if (!_triangles.TryGetValue(key, out Vector3[]? points))
        {
            IEnumerable<Geometry.MeshData> meshes = SceneFile.IsGltf(path)
                ? GltfModel.Load(path).Parts.Select(part => part.Mesh)
                : [ObjLoader.Load(path)];
            _triangles[key] = points = meshes.SelectMany(mesh => mesh.Indices.Select(i => mesh.Vertices[i].Position)).ToArray();
        }
        Vector3[] scaled = points.Select(p => p * scale).ToArray();
        if (node.Body!.Type == BodyTypeData.Dynamic) return new Collider.ConvexHull(scaled);
        // mirrored by a negative scale: turn the triangles around, otherwise they would face inwards
        if (scale.X * scale.Y * scale.Z < 0)
            for (int i = 0; i < scaled.Length; i += 3) (scaled[i], scaled[i + 1]) = (scaled[i + 1], scaled[i]);
        return new Collider.Triangles(scaled);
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
