using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;
using OpenTK.Mathematics;

namespace Engine.AI;

// How scene files are written as JSON: names in camelCase, vectors as [x, y, z], strict about
// unknown properties (a typo must be an error and not be ignored silently).
internal static class SceneJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,      // umlauts stay readable
        Converters = { new Vector3Converter(), new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    // Indented JSON, but everything short (vectors, small objects) stays on one line.
    public static string Format(JsonNode? node, string indent = "")
    {
        string line = OneLine(node);
        if (line.Length + indent.Length <= 110 || node is not (JsonObject or JsonArray)) return line;

        string inner = indent + "  ";
        if (node is JsonArray array)
            return "[\n" + string.Join(",\n", array.Select(item => inner + Format(item, inner))) + "\n" + indent + "]";
        return "{\n" + string.Join(",\n", node.AsObject().Select(p => $"{inner}{Quote(p.Key)}: {Format(p.Value, inner)}")) + "\n" + indent + "}";
    }

    private static string OneLine(JsonNode? node) => node switch
    {
        JsonArray array => "[" + string.Join(", ", array.Select(OneLine)) + "]",
        JsonObject { Count: 0 } => "{}",
        JsonObject o => "{ " + string.Join(", ", o.Select(p => $"{Quote(p.Key)}: {OneLine(p.Value)}")) + " }",
        null => "null",
        _ => node.ToJsonString(Options)
    };

    private static string Quote(string text) => JsonSerializer.Serialize(text, Options);

    // The JSON schema (json-schema.org) of a data class, with the texts of the Description attributes.
    public static JsonNode Schema(Type type)
    {
        JsonNode schema = Options.GetJsonSchemaAsNode(type, new JsonSchemaExporterOptions
        {
            TreatNullObliviousAsNonNullable = true,
            TransformSchemaNode = (context, node) =>
            {
                if (context.TypeInfo.Type == typeof(Vector3) || context.TypeInfo.Type == typeof(Vector3?))
                    node = new JsonObject
                    {
                        ["type"] = "array", ["items"] = new JsonObject { ["type"] = "number" }, ["minItems"] = 3, ["maxItems"] = 3
                    };
                object[]? texts = context.PropertyInfo?.AttributeProvider?.GetCustomAttributes(typeof(DescriptionAttribute), false);
                if (texts is [DescriptionAttribute text] && node is JsonObject o) o["description"] = text.Description;
                return node;
            }
        });
        schema["$schema"] = "https://json-schema.org/draft/2020-12/schema";
        return schema;
    }

    // Says in simple words what is wrong; the original messages talk about .NET types.
    public static string Explain(JsonException exception, bool withLine = true)
    {
        string message = Regex.Replace(exception.Message, @"\s*Path: .*$", "", RegexOptions.Singleline);

        if (Regex.Match(message, @"JSON property '(.+)' could not be mapped .* type '([\w.]+)'") is { Success: true } unknown)
            message = $"Unknown property '{unknown.Groups[1].Value}'. Allowed: {string.Join(", ", PropertyNames(unknown.Groups[2].Value))}.";
        else if (message.StartsWith("The input does not contain any JSON", StringComparison.Ordinal))
            message = "The file is empty.";
        else if (Regex.Match(message, @"^Duplicate property '(.+?)'") is { Success: true } twice)
            message = $"The property '{twice.Groups[1].Value}' is there twice.";
        else if (message.Contains("allow setting null values"))
            message = "Must not be null.";
        else if (Regex.Match(message, @"missing required properties including: (.+)$") is { Success: true } missing)
            message = $"Missing: {missing.Groups[1].Value}";
        else if (Regex.Match(message, @"could not be converted to (.+?)\.?$") is { Success: true } wrong)
            message = "Expected " + Expected(wrong.Groups[1].Value) + ".";

        string line = withLine && exception.LineNumber is long number ? $"line {number + 1}" : "";
        string path = exception.Path is null or "$" ? "" : exception.Path.Replace("$.", "");
        string where = string.Join(", ", new[] { line, path }.Where(s => s != ""));
        return where == "" ? message : $"{where}: {message}";
    }

    private static IEnumerable<string> PropertyNames(string typeName) =>
        typeof(SceneJson).Assembly.GetType(typeName)?.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(p => p.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? JsonNamingPolicy.CamelCase.ConvertName(p.Name)) ?? [];

    private static string Expected(string typeName)
    {
        foreach (Type type in typeof(SceneData).Assembly.GetTypes())
            if (type.IsEnum && typeName.Contains(type.FullName!)) return "one of: " + string.Join(", ", Enum.GetNames(type));
        if (typeName.Contains("System.Collections.Generic.List")) return "a list [ ... ]";
        if (typeName.Contains("System.Collections.Generic.Dictionary")) return "an object { \"name\": ... }";
        if (typeName.Contains("Single")) return "a number";
        if (typeName.Contains("Boolean")) return "true or false";
        if (typeName.Contains("String")) return "a text in quotes";
        return "an object { ... }";
    }

    private sealed class Vector3Converter : JsonConverter<Vector3>
    {
        public override Vector3 Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            var values = new List<float>();
            bool valid = reader.TokenType == JsonTokenType.StartArray;
            while (valid && reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                valid = reader.TokenType == JsonTokenType.Number;
                if (valid) values.Add(reader.GetSingle());
            }
            if (!valid || values.Count != 3 || !values.TrueForAll(float.IsFinite))
                throw new JsonException("Expected three numbers [x, y, z].");
            return new Vector3(values[0], values[1], values[2]);
        }

        public override void Write(Utf8JsonWriter writer, Vector3 value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            writer.WriteNumberValue(value.X);
            writer.WriteNumberValue(value.Y);
            writer.WriteNumberValue(value.Z);
            writer.WriteEndArray();
        }
    }
}
