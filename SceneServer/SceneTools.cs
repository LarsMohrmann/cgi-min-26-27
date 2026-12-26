using System.Collections.Concurrent;
using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Engine.AI;
using Engine.Geometry.Loaders;
using Engine.Gltf;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using OpenTK.Mathematics;

namespace SceneServer;

// The tools of the server. The AI sees their names, the descriptions and the parameters, nothing else:
// the descriptions are its documentation. Every error is a text that says how to do it right.
[McpServerToolType]
internal sealed class SceneTools(SceneFolder folder, RenderThread renderThread)
{
    private const string PatchHelp = "Only the given properties change; null removes a property (back to the default). ";

    [McpServerTool(Name = "list_assets", ReadOnly = true), Description("Lists the scenes and the files that can be used in them, meshes with their size.")]
    public Task<string> ListAssets() => Run(() => Task.FromResult($"""
        {folder.ListScenes()}
        Environments: {string.Join(", ", folder.Files(".hdr"))}
        Meshes: cube (edge length 1), sphere (radius 1), plane (horizontal), all around the origin, and:
        {string.Join("\n", folder.Files(".obj", ".glb", ".gltf").Select(MeshInfo))}
        Material files: {string.Join(", ", folder.Files(".material.json"))}
        Images: {string.Join(", ", folder.Files(".png", ".jpg", ".jpeg", ".tga", ".bmp"))}
        The names are relative to the asset folder; in a scene they have to be relative to the scene file.
        """));

    [McpServerTool(Name = "get_format", ReadOnly = true), Description("The JSON schema of scenes: all properties of nodes, materials, lights, camera and rendering with explanations and defaults.")]
    public Task<string> GetFormat() => Run(() => Task.FromResult(SceneFile.Schema()));

    [McpServerTool(Name = "open_scene", Destructive = false), Description("Opens a scene; all other tools work on it. Returns its content.")]
    public Task<string> OpenScene(
        [Description("File name, e.g. my.scene.json")] string file,
        [Description("true = create a new, empty scene. An existing file is never overwritten.")] bool create = false) => Run(() =>
    {
        string path = folder.Resolve(file);
        lock (folder.Lock)
        {
            if (create && File.Exists(path)) throw new ArgumentException($"{file} already exists. Open it without create or choose another name.");
            if (!create && !File.Exists(path)) throw new ArgumentException($"{file} does not exist. {folder.ListScenes()}. With create = true a new scene is made.");
            if (create)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                SceneFile.Save(path, new SceneData(), folder.Root);
            }
            SceneFile scene = SceneFile.Load(path, folder.Root);
            folder.ScenePath = path;
            return Task.FromResult(scene.ToText());
        }
    });

    [McpServerTool(Name = "get_scene", ReadOnly = true), Description("The current content of the open scene file.")]
    public Task<string> GetScene() => Run(() => Task.FromResult(Load().ToText()));

    [McpServerTool(Name = "set_scene"), Description("Changes environment, camera, rendering, directionalLight, pointLights, spotLights, gravity or meshes. " + PatchHelp + "Lists like pointLights are replaced completely.")]
    public Task<string> SetScene([Description("e.g. { \"environment\": \"sky.hdr\", \"camera\": { \"position\": [0, 2, 6] } }")] JsonObject changes) => Edit(scene =>
    {
        foreach (string list in new[] { "nodes", "materials" })
            if (changes.ContainsKey(list)) throw new ArgumentException($"Use set_node, set_material and the remove tools for {list}.");
        Merge(scene, changes);
        return new JsonObject(changes.Select(c => KeyValuePair.Create(c.Key, scene[c.Key]?.DeepClone())));
    });

    [McpServerTool(Name = "set_material"), Description("Creates a material or changes an existing one. " + PatchHelp)]
    public Task<string> SetMaterial(
        [Description("Name of the material")] string name,
        [Description("e.g. { \"color\": [1, 0.76, 0.33], \"metalness\": 1, \"roughness\": 0.2 }")] JsonObject changes) => Edit(scene =>
    {
        JsonObject materials = ObjectIn(scene, "materials");
        JsonObject material = ObjectIn(materials, name);
        Merge(material, changes);
        return new JsonObject { [name] = material.DeepClone() };
    });

    [McpServerTool(Name = "set_node"), Description("Creates an object of the scene or changes an existing one: mesh, material, position, rotationDegrees, scale, spin, move, light, body (physics). " + PatchHelp + "The material has to exist.")]
    public Task<string> SetNode(
        [Description("Unique name of the node")] string name,
        [Description("e.g. { \"mesh\": \"sphere\", \"material\": \"gold\", \"position\": [0, 1, 0] }")] JsonObject changes,
        [Description("Only for a new node: name of the node it moves together with")] string? parent = null) => Edit(scene =>
    {
        JsonArray nodes = ArrayIn(scene, "nodes");
        JsonObject? node = Find(nodes, name);
        if (node is not null && parent is not null)
            throw new ArgumentException($"'{name}' already exists; the parent can only be set for a new node.");
        if (node is null)
        {
            JsonArray list = parent is null ? nodes : ArrayIn(FindOrThrow(nodes, parent), "children");
            node = new JsonObject { ["name"] = name };
            list.Add(node);
        }
        Merge(node, changes);
        return node.DeepClone();
    });

    [McpServerTool(Name = "remove_node"), Description("Removes an object and its children from the scene.")]
    public Task<string> RemoveNode([Description("Name of the node")] string name) => Edit(scene =>
    {
        JsonObject node = FindOrThrow(ArrayIn(scene, "nodes"), name);
        ((JsonArray)node.Parent!).Remove(node);
        return new JsonObject { ["removed"] = name };
    });

    [McpServerTool(Name = "remove_material"), Description("Removes a material that no node uses any more.")]
    public Task<string> RemoveMaterial([Description("Name of the material")] string name) => Edit(scene =>
    {
        JsonObject materials = ObjectIn(scene, "materials");
        if (!materials.Remove(name)) throw new ArgumentException($"There is no material '{name}'. Materials: {string.Join(", ", materials.Select(m => m.Key))}");
        return new JsonObject { ["removed"] = name };
    });

    [McpServerTool(Name = "screenshot", ReadOnly = true), Description("Draws the open scene and returns the image. The camera can be moved for this image only, to look at the scene from another side.")]
    public Task<ImageContentBlock> TakeScreenshot(
        [Description("final (default), or a debug view: color, normal, position, material (red = metalness, green = roughness, blue = occlusion), emission")] string view = "final",
        [Description("Width in pixels, 64 to 2048")] int width = 1280,
        [Description("Height in pixels, 64 to 2048")] int height = 720,
        [Description("The moment in seconds after the start, 0 to 120: spin, move and the physics have run until then")] double time = 0,
        [Description("[x, y, z], default: the camera of the scene")] float[]? cameraPosition = null,
        [Description("[x, y, z] the camera looks at, default: the camera of the scene")] float[]? cameraTarget = null) => Run(async () =>
    {
        int index = Array.IndexOf(SceneRenderer.Views, view);
        if (index < 0) throw new ArgumentException($"Unknown view '{view}'. Possible: {string.Join(", ", SceneRenderer.Views)}.");
        CheckSize(width, height);
        CheckTime(time);
        SceneFile scene = Load();
        (Vector3? position, Vector3? target) = CameraFor(scene, cameraPosition, cameraTarget);
        return ImageContentBlock.FromBytes(await renderThread.Screenshot(scene, width, height, index, time, position, target), "image/jpeg");
    });

    [McpServerTool(Name = "dump_scene", ReadOnly = true), Description("Describes the drawn scene as JSON: world positions, worldBounds (min[1] is the height of the lowest point), whether a node is in the view (inFrustum, it can still be hidden) and its pixel in a screenshot of the same size and camera (screen).")]
    public Task<string> DumpScene(int width = 1280, int height = 720, double time = 0, float[]? cameraPosition = null, float[]? cameraTarget = null) => Run(async () =>
    {
        CheckSize(width, height);
        CheckTime(time);
        SceneFile scene = Load();
        (Vector3? position, Vector3? target) = CameraFor(scene, cameraPosition, cameraTarget);
        return await renderThread.Dump(scene, width, height, time, position, target);
    });

    [McpServerTool(Name = "simulate", ReadOnly = true), Description("Runs spin, move and the physics from the start and returns the world position of every moving node over time. Use it to check whether something falls, rolls and stops as planned. The scene file does not change.")]
    public Task<string> Simulate(
        [Description("How long, up to 120")] double seconds = 5,
        [Description("Seconds between two positions; at most 100 positions")] double interval = 0.5) => Run(async () =>
    {
        CheckTime(seconds);
        if (!(interval > 0) || seconds / interval > 100) throw new ArgumentException("interval has to be greater than 0 and at least seconds / 100.");
        double[] times = Enumerable.Range(0, (int)Math.Floor(seconds / interval + 1e-6) + 1).Select(i => Math.Round(i * interval, 4)).ToArray();
        Dictionary<string, List<Vector3>> positions = await renderThread.Simulate(Load(), times);

        var text = new StringBuilder("time in s: " + string.Join("  ", times.Select(t => t.ToString(CultureInfo.InvariantCulture))) + "\n");
        foreach ((string name, List<Vector3> path) in positions.Where(p => p.Value.Exists(v => Vector3.Distance(v, p.Value[0]) > 0.001f)))
            text.Append(CultureInfo.InvariantCulture, $"{name}: {string.Join("  ", path.Select(v => FormattableString.Invariant($"[{v.X:0.##}, {v.Y:0.##}, {v.Z:0.##}]")))}\n");
        text.Append("not moved: " + string.Join(", ", positions.Where(p => p.Value.TrueForAll(v => Vector3.Distance(v, p.Value[0]) <= 0.001f)).Select(p => p.Key)));
        return text.ToString();
    });

    private static readonly ConcurrentDictionary<string, string> MeshInfos = new();

    // The size decides about scale and position, and nobody can see it from the file name.
    private string MeshInfo(string name)
    {
        string path = Path.Combine(folder.Root, name);
        return MeshInfos.GetOrAdd($"{path} {File.GetLastWriteTimeUtc(path).Ticks}", _ =>
        {
            try
            {
                GltfModel? model = Path.GetExtension(path) == ".obj" ? null : GltfModel.Load(path);
                Box3 box = model?.Bounds ?? ObjLoader.Load(path).Bounds;
                string extra = model is null ? "" : $", with own materials: {string.Join(", ", model.Parts.Select(p => p.Name))}{string.Concat(model.Warnings.Distinct().Select(w => " - " + w))}";
                Vector3 size = box.Size;
                return FormattableString.Invariant($"  {name}: size [{size.X:0.##}, {size.Y:0.##}, {size.Z:0.##}], lowest point y = {box.Min.Y:0.##}") + extra;
            }
            catch (Exception exception)
            {
                return $"  {name}: cannot be used, {exception.Message}";
            }
        });
    }

    // ----- helpers ------------------------------------------------------------------------------------

    // Errors have to reach the AI as text. The SDK only passes on the message of an McpException.
    private static async Task<T> Run<T>(Func<Task<T>> tool)
    {
        try
        {
            return await tool();
        }
        catch (Exception exception) when (exception is not (McpException or OperationCanceledException))
        {
            throw new McpException(exception.Message, exception);
        }
    }

    // Changes and saves the scene; the result says what the changed part looks like now.
    private Task<string> Edit(Func<JsonObject, JsonNode> change) => Run(() =>
    {
        lock (folder.Lock)
        {
            JsonNode? result = null;
            SceneFile.Edit(folder.ScenePath, scene => result = change(scene), folder.Root);
            return Task.FromResult("Saved: " + result!.ToJsonString());
        }
    });

    private SceneFile Load()
    {
        lock (folder.Lock) return SceneFile.Load(folder.ScenePath, folder.Root);
    }

    // JSON merge patch (RFC 7396): objects are merged, null removes, everything else is replaced.
    private static void Merge(JsonObject target, JsonObject changes)
    {
        foreach ((string key, JsonNode? value) in changes)
        {
            if (value is null) target.Remove(key);
            else if (value is JsonObject inner)
            {
                if (target[key] is not JsonObject existing) target[key] = existing = new JsonObject();
                Merge(existing, inner);
            }
            else target[key] = value.DeepClone();
        }
    }

    // The object or list with this name; it is created if it does not exist yet.
    private static JsonObject ObjectIn(JsonObject parent, string key)
    {
        if (parent[key] is not JsonObject child) parent[key] = child = new JsonObject();
        return child;
    }

    private static JsonArray ArrayIn(JsonObject parent, string key)
    {
        if (parent[key] is not JsonArray child) parent[key] = child = new JsonArray();
        return child;
    }

    private static JsonObject? Find(JsonArray nodes, string name) => All(nodes).FirstOrDefault(n => (string?)n["name"] == name);

    private static JsonObject FindOrThrow(JsonArray nodes, string name) => Find(nodes, name)
        ?? throw new ArgumentException($"There is no node '{name}'. Nodes: {string.Join(", ", All(nodes).Select(n => (string?)n["name"]))}");

    private static IEnumerable<JsonObject> All(JsonArray nodes)
    {
        foreach (JsonObject node in nodes.OfType<JsonObject>())
        {
            yield return node;
            if (node["children"] is not JsonArray children) continue;
            foreach (JsonObject child in All(children)) yield return child;
        }
    }

    private static void CheckSize(int width, int height)
    {
        if (width is < 64 or > 2048 || height is < 64 or > 2048) throw new ArgumentException("Width and height have to be from 64 to 2048.");
    }

    private static void CheckTime(double seconds)
    {
        if (!(seconds >= 0 && seconds <= 120)) throw new ArgumentException("The time has to be from 0 to 120 seconds.");
    }

    private static (Vector3?, Vector3?) CameraFor(SceneFile scene, float[]? position, float[]? target)
    {
        Vector3? p = Vector(position, "cameraPosition"), t = Vector(target, "cameraTarget");
        CameraData camera = scene.Data.Camera ?? new CameraData();
        if ((p ?? camera.Position ?? SceneBuilder.DefaultCameraPosition) == (t ?? camera.Target ?? SceneBuilder.DefaultCameraTarget))
            throw new ArgumentException("cameraPosition and cameraTarget are the same point.");
        return (p, t);
    }

    private static Vector3? Vector(float[]? values, string name) => values switch
    {
        null => null,
        [float x, float y, float z] when float.IsFinite(x) && float.IsFinite(y) && float.IsFinite(z) => new Vector3(x, y, z),
        _ => throw new ArgumentException($"{name}: expected three numbers [x, y, z].")
    };
}
