using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace RenderApi.Core.Services;

/// <summary>
/// A template's JSON model (sample data) as a JSON Schema (draft 2020-12), so a program or an AI model can
/// produce data that fits first time — e.g. as the schema of an LLM's structured output. It describes the
/// same rules as <see cref="JsonModelCheck"/> (strict renders): every property of the model is required,
/// with the model's shape — objects where it has objects, lists of items like its first item, and strings,
/// numbers or booleans where it has those. Each value is also allowed to be null (strict counts null as
/// given), and extra properties are allowed. The model's values become <c>examples</c>.
/// </summary>
public static class JsonModelSchema
{
    public const string Dialect = "https://json-schema.org/draft/2020-12/schema";

    /// <summary>The schema for <paramref name="model"/>; a model that isn't an object gives an empty-object schema.</summary>
    public static string Generate(JsonElement model, string? title = null)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("$schema", Dialect);
            if (!string.IsNullOrWhiteSpace(title)) writer.WriteString("title", title);
            WriteBody(writer, model.ValueKind == JsonValueKind.Object ? model : default, nullable: false);
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>The schema for a JSON model given as text; empty or invalid JSON gives an empty-object schema.</summary>
    public static string Generate(string? modelJson, string? title = null)
    {
        if (string.IsNullOrWhiteSpace(modelJson)) return Generate(default(JsonElement), title);
        try
        {
            using var doc = JsonDocument.Parse(modelJson!);
            return Generate(doc.RootElement, title);
        }
        catch (JsonException)
        {
            return Generate(default(JsonElement), title);
        }
    }

    // A property's or list item's schema
    private static void WriteSchema(Utf8JsonWriter w, JsonElement value)
    {
        w.WriteStartObject();
        WriteBody(w, value, nullable: true);
        w.WriteEndObject();
    }

    // The keywords of one value's schema (inside an object already started)
    private static void WriteBody(Utf8JsonWriter w, JsonElement value, bool nullable)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                WriteType(w, "object", nullable);
                w.WriteStartObject("properties");
                var required = new List<string>();
                foreach (var p in value.EnumerateObject())
                {
                    w.WritePropertyName(p.Name);
                    WriteSchema(w, p.Value);
                    required.Add(p.Name);
                }
                w.WriteEndObject();
                w.WriteStartArray("required");
                foreach (var name in required) w.WriteStringValue(name);
                w.WriteEndArray();
                break;

            case JsonValueKind.Array:
                WriteType(w, "array", nullable);
                using (var items = value.EnumerateArray())
                {
                    if (items.MoveNext())
                    {
                        w.WritePropertyName("items");
                        WriteSchema(w, items.Current);
                    }
                }
                break;

            case JsonValueKind.String:
                WriteType(w, "string", nullable);
                WriteExample(w, value);
                break;

            case JsonValueKind.Number:
                WriteType(w, value.TryGetInt64(out _) ? "integer" : "number", nullable);
                WriteExample(w, value);
                break;

            case JsonValueKind.True:
            case JsonValueKind.False:
                WriteType(w, "boolean", nullable);
                break;

            case JsonValueKind.Undefined:   // no model: any object
                w.WriteString("type", "object");
                break;

            // null in the model: any value
        }
    }

    private static void WriteType(Utf8JsonWriter w, string type, bool nullable)
    {
        if (!nullable)
        {
            w.WriteString("type", type);
            return;
        }
        w.WriteStartArray("type");
        w.WriteStringValue(type);
        w.WriteStringValue("null");
        w.WriteEndArray();
    }

    private static void WriteExample(Utf8JsonWriter w, JsonElement value)
    {
        w.WriteStartArray("examples");
        value.WriteTo(w);
        w.WriteEndArray();
    }
}
