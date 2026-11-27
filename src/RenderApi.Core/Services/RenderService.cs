using System;
using System.Collections.Generic;
using System.Linq;
using HandlebarsDotNet;
using System.Text.Json;

namespace RenderApi.Core.Services;

/// <summary>
/// Renders Handlebars templates using Handlebars.Net.
/// Registered as a singleton — the IHandlebars environment is thread-safe
/// and caches compiled templates internally.
/// </summary>
public class RenderService : IRenderService
{
    private readonly IHandlebars _hbs;

    public RenderService()
    {
        _hbs = Handlebars.Create(new HandlebarsConfiguration
        {
            // Missing bindings render as empty string rather than throwing
            ThrowOnUnresolvedBindingExpression = false
        });
    }

    /// <inheritdoc />
    public string RenderText(string templateContent, string jsonData)
    {
        var data     = ParseJson(jsonData);
        var compiled = _hbs.Compile(templateContent);
        return compiled(data);
    }

    /// <inheritdoc />
    public string RenderWithSkin(string templateContent, string skinContent, string jsonData)
    {
        // 1. Render the inner template with the original JSON data
        var innerHtml = RenderText(templateContent, jsonData);

        // 2. Parse the JSON data into a dictionary so we can augment it
        var data = ParseJson(jsonData);

        // 3. Add "body" key with the rendered inner content
        if (data is Dictionary<string, object?> dict)
        {
            dict["body"] = innerHtml;
        }
        else
        {
            // Fallback: wrap in a new dictionary
            data = new Dictionary<string, object?> { ["body"] = innerHtml };
        }

        // 4. Compile and render the skin template with the augmented data
        var skinCompiled = _hbs.Compile(skinContent);
        return skinCompiled(data);
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Parses a JSON string into a <see cref="Dictionary{TKey,TValue}"/> tree
    /// that Handlebars.Net can traverse with dot and block notation.
    /// Returns an empty dictionary if the input is null/whitespace/invalid.
    /// </summary>
    private static object ParseJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return new Dictionary<string, object?>();

        try
        {
            using var doc = JsonDocument.Parse(json);
            return ConvertElement(doc.RootElement) ?? new Dictionary<string, object?>();
        }
        catch (JsonException)
        {
            return new Dictionary<string, object?>();
        }
    }

    /// <summary>
    /// Recursively converts a <see cref="JsonElement"/> to plain CLR objects:
    /// Object → Dictionary, Array → List, String → string,
    /// Number → long or double, Boolean → bool, Null → null.
    /// </summary>
    private static object? ConvertElement(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject()
            .ToDictionary(p => p.Name, p => ConvertElement(p.Value)),

        JsonValueKind.Array => element.EnumerateArray()
            .Select(ConvertElement)
            .ToList(),

        JsonValueKind.String  => element.GetString(),

        JsonValueKind.Number  => element.TryGetInt64(out var l)
            ? (object?)l
            : element.GetDouble(),

        JsonValueKind.True  => (object?)true,
        JsonValueKind.False => (object?)false,

        _ => null
    };
}
