using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Engine.Deferred;
using Engine.Lighting;
using Engine.Materials;
using Engine.Materials.Deferred;
using Engine.OpenGL;
using Engine.Scenes;
using Engine.UI;
using OpenTK.Mathematics;

namespace Engine.AI;

// Describes the current state of a scene as JSON text: what a screenshot shows as pixels, an AI agent
// can read here as names and numbers. "screen" connects both: the pixel of the screenshot
// (origin top left) at which the center of a node is.
public sealed class SceneDump
{
    // Writes umlauts and signs like + as they are instead of \uXXXX.
    private static readonly JsonSerializerOptions Compact = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public required Scene Scene { get; init; }
    public required Camera Camera { get; init; }

    // The nodes inside the view frustum in this frame (filled by Scene.CollectVisible).
    public required RenderList RenderList { get; init; }

    // Size of the image in pixels
    public required int Width { get; init; }
    public required int Height { get; init; }

    // The moment in seconds after the start
    public double? Time { get; init; }

    public string? Environment { get; init; }
    public DirectionalLight? DirectionalLight { get; init; }
    public IReadOnlyList<PointLight> PointLights { get; init; } = [];
    public DeferredRendering? Rendering { get; init; }

    public string ToJson()
    {
        // a canvas with the size of the image: one canvas unit is one pixel
        var pixels = new Canvas(Width, Height);
        var inFrustum = new HashSet<SceneNode>(RenderList.Opaque.Concat(RenderList.Transparent));

        var root = new JsonObject
        {
            ["image"] = new JsonObject { ["width"] = Width, ["height"] = Height },
            ["camera"] = new JsonObject
            {
                ["position"] = Vector(Camera.Position),
                ["target"] = Vector(Camera.Target),
                ["fieldOfViewDegrees"] = Number(Camera.FieldOfViewDegrees)
            },
            ["environment"] = Environment
        };

        if (Time is double time) root["timeSeconds"] = Number((float)time);
        if (Rendering is not null)
            root["rendering"] = new JsonObject
            {
                ["exposure"] = Number(Rendering.Exposure),
                ["bloomIntensity"] = Number(Rendering.BloomIntensity),
                ["toneMapping"] = Rendering.ToneMapping ? Rendering.ToneMappingOperator.ToString() : "Off",
                ["gammaCorrection"] = Rendering.GammaCorrection,
                ["fxaa"] = Rendering.Fxaa
            };

        if (DirectionalLight is not null)
            root["directionalLight"] = new JsonObject
            {
                ["directionToLight"] = Vector(DirectionalLight.Direction),
                ["color"] = Vector(DirectionalLight.DiffuseColor),
                ["ambientColor"] = Vector(DirectionalLight.AmbientColor)
            };

        root["pointLights"] = new JsonArray(PointLights.Select(light => (JsonNode)new JsonObject
        {
            ["position"] = Vector(light.Position),
            ["color"] = Vector(light.DiffuseColor),
            ["radius"] = Number(light.Radius)
        }).ToArray());

        root["nodes"] = new JsonArray(Scene.Root.Children.Select(n => (JsonNode)Node(n, pixels, inFrustum)).ToArray());

        root["statistics"] = new JsonObject
        {
            ["nodes"] = Scene.AllNodes().Count(),
            ["drawableNodes"] = Scene.AllNodes().Count(n => n.IsDrawable),
            ["nodesInFrustum"] = inFrustum.Count,
            ["trianglesInFrustum"] = inFrustum.Sum(n => n.Mesh!.IndexCount / 3)
        };

        return Format(root, "");
    }

    private JsonObject Node(SceneNode node, Canvas pixels, HashSet<SceneNode> inFrustum)
    {
        Vector3 degrees = node.Rotation.ToEulerAngles() * (180.0f / MathF.PI);
        var json = new JsonObject
        {
            ["name"] = node.Name,
            ["position"] = Vector(node.Position),
            ["rotationDegrees"] = Vector(degrees),
            ["scale"] = Vector(node.Scale)
        };
        // only different from the position if the parent is moved, rotated or scaled
        if (node.Parent != Scene.Root) json["worldPosition"] = Vector(node.WorldPosition);

        if (node.IsDrawable)
        {
            json["mesh"] = new JsonObject { ["name"] = node.Mesh!.Name, ["triangles"] = node.Mesh.IndexCount / 3 };
            json["material"] = Material(node.Material!);
            json["worldBoundingRadius"] = Number(node.WorldBoundingRadius);
            // in the frustum does not mean visible: other objects can be in front of it
            json["inFrustum"] = inFrustum.Contains(node);
            json["castShadows"] = node.CastShadows;
            json["receiveShadows"] = node.ReceiveShadows;
        }
        if (pixels.WorldToCanvas(node.WorldPosition, Camera) is Vector2 screen)
            json["screen"] = new JsonArray(MathF.Round(screen.X), MathF.Round(screen.Y));
        if (node.Children.Count > 0)
            json["children"] = new JsonArray(node.Children.Select(n => (JsonNode)Node(n, pixels, inFrustum)).ToArray());
        return json;
    }

    private static JsonObject Material(Material material)
    {
        var json = new JsonObject { ["type"] = material.GetType().Name };
        if (material.IsTransparent) json["blendMode"] = material.BlendMode.ToString();
        if (material is not GBufferMaterial surface) return json;

        json["color"] = Name(surface.ColorTexture);
        json["normalMap"] = Name(surface.NormalMap);
        // with a mask map, metalness and roughness come from the texture
        if (surface.MaskMap is not null)
        {
            json["maskMap"] = Name(surface.MaskMap);
            json["occlusionStrength"] = Number(surface.OcclusionStrength);
        }
        else
        {
            json["metalness"] = Number(surface.Metalness);
            json["roughness"] = Number(surface.Roughness);
        }
        if (surface.EmissionColor != Vector3.Zero)
        {
            json["emissionColor"] = Vector(surface.EmissionColor);
            json["emissionStrength"] = Number(surface.EmissionStrength);
            if (surface.EmissionMap is not null) json["emissionMap"] = Name(surface.EmissionMap);
        }
        return json;
    }

    private static string Name(Texture texture) => texture.Name ?? $"unnamed ({texture.Width} x {texture.Height})";

    private static JsonArray Vector(Vector3 v) => new(Number(v.X), Number(v.Y), Number(v.Z));

    // Rounded, so that the text stays short; small values keep their first digits (a scale of 0.0004
    // must not become 0). JSON knows no NaN and no infinity: they become text, so that a broken value
    // is visible in the dump instead of stopping it.
    private static JsonNode Number(float value)
    {
        if (!float.IsFinite(value)) return JsonValue.Create(value.ToString(CultureInfo.InvariantCulture));
        float size = MathF.Abs(value);
        if (size < 0.000001f) return JsonValue.Create(0);
        string text = value.ToString(size < 0.01f ? "G3" : "0.###", CultureInfo.InvariantCulture);
        return JsonValue.Create(double.Parse(text, CultureInfo.InvariantCulture));
    }

    // Indented JSON, but everything short (vectors, small objects) stays on one line.
    private static string Format(JsonNode? node, string indent)
    {
        string line = node?.ToJsonString(Compact) ?? "null";
        if (line.Length <= 100 || node is not (JsonObject or JsonArray)) return line;

        string inner = indent + "  ";
        if (node is JsonArray array)
            return "[\n" + string.Join(",\n", array.Select(item => inner + Format(item, inner))) + "\n" + indent + "]";
        return "{\n" + string.Join(",\n", node.AsObject().Select(property =>
            inner + JsonSerializer.Serialize(property.Key, Compact) + ": " + Format(property.Value, inner))) + "\n" + indent + "}";
    }
}
