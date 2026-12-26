using System.Text.Json;
using System.Text.Json.Nodes;
using OpenTK.Mathematics;

namespace Engine.AI;

// Everything that is wrong with a scene file, one entry per problem. Files are all files that were
// looked at: a change of one of them can solve the problem.
public sealed class SceneFileException(IReadOnlyList<string> errors, IReadOnlySet<string> files)
    : Exception(string.Join(Environment.NewLine, errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
    public IReadOnlySet<string> Files { get; } = files;
}

// Reads, checks and writes scene files. No OpenGL is needed, so a file can be checked quickly.
// All file names in a scene are relative to the folder of the scene file.
public sealed class SceneFile
{
    private readonly HashSet<string> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _errors = new();
    private readonly string _folder;
    private readonly string? _allowedFolder;

    private SceneFile(string path, SceneData? data, string? allowedFolder)
    {
        _allowedFolder = allowedFolder;
        Path = System.IO.Path.GetFullPath(path);
        _folder = System.IO.Path.GetDirectoryName(Path)!;
        _files.Add(Path);
        Data = data ?? Read<SceneData>(Path) ?? new SceneData();
        // a file that cannot be read would only lead to misleading follow-up errors
        if (_errors.Count == 0) Check();
        if (_errors.Count > 0) throw new SceneFileException(_errors, _files);
    }

    public string Path { get; }
    public SceneData Data { get; }

    // The materials by name; materials in their own file are already loaded.
    public Dictionary<string, MaterialData> Materials { get; } = new();

    // All files the scene consists of (scene, materials, textures, meshes, environment).
    public IReadOnlySet<string> Files => _files;

    // Throws a SceneFileException with all problems of the file. With allowedFolder, the scene must not use
    // files outside of this folder (for programs that work on behalf of somebody else).
    public static SceneFile Load(string path, string? allowedFolder = null) => new(path, null, allowedFolder);

    // Checks the data and only then writes it, so that a file never becomes broken.
    // Comments in an existing file are lost.
    public static SceneFile Save(string path, SceneData data, string? allowedFolder = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        var file = new SceneFile(path, data, allowedFolder);
        File.WriteAllText(file.Path, file.ToText() + "\n");
        return file;
    }

    // Changes a scene file: the change gets the content as JSON, the result is checked and only written
    // if it is correct. The file is read again every time, so changes made in an editor are not lost.
    public static SceneFile Edit(string path, Action<JsonObject> change, string? allowedFolder = null)
    {
        ArgumentNullException.ThrowIfNull(change);
        JsonObject json = ToJson(Load(path, allowedFolder).Data);
        change(json);
        try
        {
            return Save(path, json.Deserialize<SceneData>(SceneJson.Options)!, allowedFolder);
        }
        catch (JsonException exception)
        {
            // a line number would be meaningless here, there is no text with lines
            throw new SceneFileException([SceneJson.Explain(exception, withLine: false)], new HashSet<string>());
        }
    }

    public static JsonObject ToJson(SceneData data) => JsonSerializer.SerializeToNode(data, SceneJson.Options)!.AsObject();

    // The content of the file as formatted text
    public string ToText() => SceneJson.Format(ToJson(Data));

    // The JSON schema: editors like VS Code use it for completion and to mark errors while typing.
    public static string Schema() => SceneJson.Format(SceneJson.Schema(typeof(SceneData))) + "\n";

    public string FullPath(string file) => System.IO.Path.GetFullPath(System.IO.Path.Combine(_folder, file));

    public static bool IsInside(string file, string folder)
    {
        string relative = System.IO.Path.GetRelativePath(folder, file);
        return relative != ".." && !relative.StartsWith(".." + System.IO.Path.DirectorySeparatorChar) && !System.IO.Path.IsPathRooted(relative);
    }

    private T? Read<T>(string path) where T : class
    {
        string name = System.IO.Path.GetFileName(path);
        try
        {
            using FileStream stream = File.OpenRead(path);
            if (JsonSerializer.Deserialize<T>(stream, SceneJson.Options) is T data) return data;
            _errors.Add($"{name}: The file only contains null.");
        }
        catch (JsonException exception)
        {
            _errors.Add($"{name}, {SceneJson.Explain(exception)}");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _errors.Add($"{name}: {exception.Message}");
        }
        return null;
    }

    // ----- rules the JSON format itself does not know ------------------------------------------------

    private void Check()
    {
        CheckFile("environment", Data.Environment, ".hdr");

        CameraData camera = Data.Camera ?? new CameraData();
        CheckRange("camera.fieldOfViewDegrees", camera.FieldOfViewDegrees, 1, 179);
        if ((camera.Position ?? SceneBuilder.DefaultCameraPosition) == (camera.Target ?? SceneBuilder.DefaultCameraTarget))
            _errors.Add("camera: position and target are the same point.");

        CheckRange("rendering.exposure", Data.Rendering?.Exposure, 0, 1000);
        CheckRange("rendering.bloomIntensity", Data.Rendering?.BloomIntensity, 0, 1);

        if (Data.DirectionalLight?.DirectionToLight == Vector3.Zero)
            _errors.Add("directionalLight.directionToLight: must not be [0, 0, 0].");
        CheckColor("directionalLight.color", Data.DirectionalLight?.Color, 1e6f);

        for (int i = 0; i < (Data.PointLights?.Count ?? 0); i++)
        {
            string where = $"pointLights[{i}]";
            if (Data.PointLights![i] is not PointLightData light) { _errors.Add($"{where}: must not be null."); continue; }
            CheckColor($"{where}.color", light.Color, 1e6f);
            CheckRange($"{where}.radius", light.Radius, 0.001f, 1e6f);
        }

        for (int i = 0; i < (Data.SpotLights?.Count ?? 0); i++)
        {
            string where = $"spotLights[{i}]";
            if (Data.SpotLights![i] is not SpotLightData light) { _errors.Add($"{where}: must not be null."); continue; }
            if (light.Direction is Vector3 direction && direction.LengthSquared < 1e-8f) _errors.Add($"{where}.direction: must not be [0, 0, 0].");
            CheckColor($"{where}.color", light.Color, 1e6f);
            CheckRange($"{where}.range", light.Range, 0.001f, 1e6f);
            CheckRange($"{where}.angleDegrees", light.AngleDegrees, 1, 80);
            CheckRange($"{where}.innerAngleDegrees", light.InnerAngleDegrees, 0, 80);
        }

        foreach ((string name, MeshData? mesh) in Data.Meshes ?? [])
        {
            string where = $"meshes.{name}";
            if (mesh is null) { _errors.Add($"{where}: must not be null."); continue; }
            if (IsBuiltIn(name)) _errors.Add($"{where}: this name is already used for a built-in mesh.");
            if (mesh.Type != MeshTypeData.Plane && (mesh.Size ?? mesh.TextureRepeat) is not null)
                _errors.Add($"{where}: size and textureRepeat are only possible for Plane, use the scale of the node.");
            CheckRange($"{where}.size", mesh.Size, 0.001f, 1e6f);
            CheckRange($"{where}.textureRepeat", mesh.TextureRepeat, 0.001f, 1e6f);
        }

        foreach ((string name, MaterialData? material) in Data.Materials ?? [])
            CheckMaterial($"materials.{name}", name, material);

        if (Data.Gravity?.Length > 1000) _errors.Add("gravity: more than 1000 m/s² is not possible.");
        CheckNodes("nodes", Data.Nodes, new HashSet<string>(), isChild: false);
    }

    private void CheckMaterial(string where, string name, MaterialData? material)
    {
        if (material is null) { _errors.Add($"{where}: must not be null."); return; }
        if (material.File is not null)
        {
            if (material != new MaterialData { File = material.File })
                _errors.Add($"{where}: with file, no other property is allowed. Change the values in {material.File}.");
            if (!CheckFile($"{where}.file", material.File, ".json")) return;

            where = material.File;
            material = Read<MaterialData>(FullPath(material.File));
            if (material is null) return;
            if (material.File is not null) { _errors.Add($"{where}: a material file must not refer to another file."); return; }
        }

        Materials[name] = material;
        CheckColor($"{where}.color", material.Color, 1);
        if (material.Color is not null && material.ColorTexture is not null)
            _errors.Add($"{where}: use either color or colorTexture, not both.");
        if (material.MaskMap is not null && (material.Metalness ?? material.Roughness) is not null)
            _errors.Add($"{where}: with maskMap, metalness and roughness come from the image; remove them or the maskMap.");
        if (material.OcclusionStrength is not null && material.MaskMap is null)
            _errors.Add($"{where}: occlusionStrength only has an effect together with maskMap.");
        if ((material.EmissionMap is not null || material.EmissionStrength is not null) && material.EmissionColor is null)
            _errors.Add($"{where}: emissionMap and emissionStrength only have an effect together with emissionColor.");
        CheckRange($"{where}.metalness", material.Metalness, 0, 1);
        CheckRange($"{where}.roughness", material.Roughness, 0, 1);
        CheckRange($"{where}.occlusionStrength", material.OcclusionStrength, 0, 1);
        CheckColor($"{where}.emissionColor", material.EmissionColor, 1e6f);
        CheckRange($"{where}.emissionStrength", material.EmissionStrength, 0, 1e6f);
        CheckFile($"{where}.colorTexture", material.ColorTexture, ".png", ".jpg", ".jpeg", ".tga", ".bmp");
        CheckFile($"{where}.normalMap", material.NormalMap, ".png", ".jpg", ".jpeg", ".tga", ".bmp");
        CheckFile($"{where}.maskMap", material.MaskMap, ".png", ".tga");      // needs an alpha channel
        CheckFile($"{where}.emissionMap", material.EmissionMap, ".png", ".jpg", ".jpeg", ".tga", ".bmp");
    }

    private void CheckNodes(string list, List<NodeData>? nodes, HashSet<string> names, bool isChild)
    {
        for (int i = 0; i < (nodes?.Count ?? 0); i++)
        {
            if (nodes![i] is not NodeData node) { _errors.Add($"{list}[{i}]: must not be null."); continue; }
            string where = $"{list}[{i}] ({node.Name})";
            if (string.IsNullOrWhiteSpace(node.Name)) _errors.Add($"{where}: the name must not be empty.");
            else if (!names.Add(node.Name)) _errors.Add($"{where}: there is already a node with this name.");

            // a glTF model has its own materials
            if (node.Mesh is null != node.Material is null && !(node.Material is null && IsGltf(node.Mesh)))
                _errors.Add($"{where}: mesh and material belong together, {(node.Mesh is null ? "mesh" : "material")} is missing.");
            if (node.Mesh is string mesh && !IsBuiltIn(mesh) && Data.Meshes?.ContainsKey(mesh) != true)
            {
                if (mesh.Contains('.')) CheckFile($"{where}.mesh", mesh, ".obj", ".glb", ".gltf");
                else _errors.Add($"{where}: unknown mesh '{mesh}'. Possible: cube, sphere, plane, a file (.obj, .glb, .gltf){Names(Data.Meshes?.Keys)}.");
            }
            if (node.Material is string material && Data.Materials?.ContainsKey(material) != true)
                _errors.Add($"{where}: unknown material '{material}'{Names(Data.Materials?.Keys)}.");
            if (node.Scale is Vector3 s && (s.X == 0 || s.Y == 0 || s.Z == 0))
                _errors.Add($"{where}: no value of scale may be 0.");
            CheckBehavior(where, node, isChild);
            CheckNodes($"{list}[{i}].children", node.Children, names, isChild: true);
        }
    }

    private void CheckBehavior(string where, NodeData node, bool isChild)
    {
        CheckColor($"{where}.light.color", node.Light?.Color, 1e6f);
        CheckRange($"{where}.light.radius", node.Light?.Radius, 0.001f, 1e6f);

        if (node.Move is MoveData move)
        {
            CheckRange($"{where}.move.speed", move.Speed, 0.001f, 1000);
            Vector3 start = node.Position ?? Vector3.Zero;
            if (move.Points.TrueForAll(p => p == start)) _errors.Add($"{where}.move: points needs at least one point that is not the position of the node.");
        }

        if (node.Body is not BodyData body) return;
        bool dynamic = body.Type == BodyTypeData.Dynamic;
        CheckRange($"{where}.body.mass", body.Mass, 0.001f, 1e6f);
        CheckRange($"{where}.body.friction", body.Friction, 0, 10);
        CheckRange($"{where}.body.bounciness", body.Bounciness, 0, 1);
        if (body.Velocity?.Length > 1000) _errors.Add($"{where}.body.velocity: more than 1000 m/s is not possible.");
        if (node.Mesh is null) _errors.Add($"{where}: a body needs a mesh, its shape is taken from it.");
        if (isChild) _errors.Add($"{where}: a child cannot have a body, only nodes directly in nodes.");
        if (!dynamic && (body.Mass is not null || body.Velocity is not null))
            _errors.Add($"{where}: mass and velocity are only possible for a Dynamic body.");
        if (dynamic && (node.Spin is not null || node.Move is not null))
            _errors.Add($"{where}: a Dynamic body is moved by the physics, spin and move are only possible for Fixed.");

        MeshTypeData? type = MeshType(node.Mesh);
        if (dynamic && type == MeshTypeData.Plane) _errors.Add($"{where}: a plane can only be Fixed, use a flat cube.");
        if (type == MeshTypeData.Sphere && node.Scale is Vector3 s && (MathF.Abs(s.X) != MathF.Abs(s.Y) || MathF.Abs(s.X) != MathF.Abs(s.Z)))
            _errors.Add($"{where}: the physics knows only round spheres, all three values of scale have to be the same.");
    }

    internal static bool IsGltf(string? mesh) => System.IO.Path.GetExtension(mesh)?.ToLowerInvariant() is ".glb" or ".gltf";

    // null for a model file
    internal MeshTypeData? MeshType(string? mesh) => mesh is null ? null
        : Data.Meshes?.GetValueOrDefault(mesh)?.Type ?? (IsBuiltIn(mesh) ? Enum.Parse<MeshTypeData>(mesh, ignoreCase: true) : null);

    internal static bool IsBuiltIn(string mesh) => mesh is "cube" or "sphere" or "plane";

    private static string Names(IEnumerable<string>? names) =>
        names?.Any() == true ? $", defined in this file: {string.Join(", ", names)}" : "";

    private bool CheckFile(string where, string? file, params string[] extensions)
    {
        if (file is null) return false;
        if (!extensions.Contains(System.IO.Path.GetExtension(file).ToLowerInvariant()))
        {
            _errors.Add($"{where}: '{file}' is not a supported file. Possible: {string.Join(", ", extensions)}.");
            return false;
        }
        if (_allowedFolder is not null && !IsInside(FullPath(file), _allowedFolder))
        {
            _errors.Add($"{where}: '{file}' is outside of the allowed folder.");
            return false;
        }
        _files.Add(FullPath(file));
        if (File.Exists(FullPath(file))) return true;
        _errors.Add($"{where}: the file '{file}' does not exist in {_folder}.");
        return false;
    }

    private void CheckRange(string where, float? value, float min, float max)
    {
        if (value is float v && !(v >= min && v <= max))
            _errors.Add(FormattableString.Invariant($"{where}: {v} is outside of {min} to {max}."));
    }

    private void CheckColor(string where, Vector3? color, float max)
    {
        if (color is Vector3 c && !(MathF.Min(c.X, MathF.Min(c.Y, c.Z)) >= 0 && MathF.Max(c.X, MathF.Max(c.Y, c.Z)) <= max))
            _errors.Add(FormattableString.Invariant($"{where}: every value has to be from 0 to {max}."));
    }
}
