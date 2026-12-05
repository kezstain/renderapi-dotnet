using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace RenderApi.Core.Services;

/// <summary>
/// Strict mode: checks render data against a template's JSON model, so a missing or misspelt field fails
/// the render with its name instead of rendering empty. Every property the model has must be in the data
/// (names are case-sensitive, as templates look them up), with the same shape: an object where the model
/// has an object, a list where it has a list (each item checked against the model's first item). A null
/// value counts as given — it's deliberately empty. Extra data the model doesn't have is allowed (filters
/// may use it); it's only mentioned to suggest the right name for a missing field.
/// </summary>
public static class JsonModelCheck
{
    /// <summary>The most problems reported; a render with more is wrong in the same way many times.</summary>
    public const int MaxProblems = 20;

    /// <summary>The problems found, each starting with the field's path (<c>Items[2].Qty: …</c>); empty when the data fits.</summary>
    public static List<string> Check(JsonElement model, JsonElement data)
    {
        var problems = new List<string>();
        if (model.ValueKind != JsonValueKind.Object) return problems;   // nothing to check against
        if (data.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            if (model.EnumerateObject().Any())
                problems.Add("data: missing — send a JSON object shaped like the template's JSON model.");
            return problems;
        }
        CheckValue(model, data, "", problems);
        return problems;
    }

    /// <summary>Parses both and checks; an unreadable model checks nothing, unreadable data is one problem.</summary>
    public static List<string> Check(string? modelJson, string? dataJson)
    {
        JsonDocument? model = null, data = null;
        try
        {
            try { model = JsonDocument.Parse(string.IsNullOrWhiteSpace(modelJson) ? "{}" : modelJson!); }
            catch (JsonException) { return new List<string>(); }
            try { data = JsonDocument.Parse(string.IsNullOrWhiteSpace(dataJson) ? "null" : dataJson!); }
            catch (JsonException) { return new List<string> { "data: not valid JSON." }; }
            return Check(model.RootElement, data.RootElement);
        }
        finally
        {
            model?.Dispose();
            data?.Dispose();
        }
    }

    private static void CheckValue(JsonElement model, JsonElement data, string path, List<string> problems)
    {
        if (problems.Count >= MaxProblems || data.ValueKind == JsonValueKind.Null) return;

        switch (model.ValueKind)
        {
            case JsonValueKind.Object:
                if (data.ValueKind != JsonValueKind.Object)
                {
                    Add(problems, path, $"should be an object, not {Kind(data)}.");
                    return;
                }
                var given = data.EnumerateObject().Select(p => p.Name).ToList();
                var expected = model.EnumerateObject().Select(p => p.Name).ToList();
                var unknown = given.Where(n => !expected.Contains(n, StringComparer.Ordinal)).ToList();
                foreach (var property in model.EnumerateObject())
                {
                    if (problems.Count >= MaxProblems) return;
                    var childPath = path.Length == 0 ? property.Name : path + "." + property.Name;
                    if (data.TryGetProperty(property.Name, out var value))
                        CheckValue(property.Value, value, childPath, problems);
                    else
                        Add(problems, childPath, Suggest(property.Name, unknown) is { } close
                            ? $"missing — the data has '{close}'{(string.Equals(close, property.Name, StringComparison.OrdinalIgnoreCase) ? " (names are case-sensitive)" : "")}."
                            : "missing.");
                }
                return;

            case JsonValueKind.Array:
                if (data.ValueKind != JsonValueKind.Array)
                {
                    Add(problems, path, $"should be a list, not {Kind(data)}.");
                    return;
                }
                var itemModel = model.EnumerateArray().FirstOrDefault();
                if (itemModel.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null) return;
                var i = 0;
                foreach (var item in data.EnumerateArray())
                {
                    if (problems.Count >= MaxProblems) return;
                    CheckValue(itemModel, item, $"{path}[{i++}]", problems);
                }
                return;

            default:
                // A value: any value will do (numbers, text and true / false all render), but not a structure
                if (data.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                    Add(problems, path, $"should be a value, not {Kind(data)}.");
                return;
        }
    }

    private static void Add(List<string> problems, string path, string problem)
    {
        if (problems.Count < MaxProblems) problems.Add($"{(path.Length == 0 ? "data" : path)}: {problem}");
    }

    private static string Kind(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => "an object",
        JsonValueKind.Array => "a list",
        JsonValueKind.String => "text",
        JsonValueKind.Number => "a number",
        _ => "true / false"
    };

    /// <summary>A name in the data close enough to the missing one to be a slip: other case, or a typo or two.</summary>
    internal static string? Suggest(string missing, IEnumerable<string> candidates) =>
        candidates
            .Select(c => (Name: c, Distance: string.Equals(c, missing, StringComparison.OrdinalIgnoreCase) ? 0 : Distance(c.ToLowerInvariant(), missing.ToLowerInvariant())))
            .Where(c => c.Distance == 0 || (missing.Length > 3 && c.Distance <= (missing.Length > 8 ? 2 : 1)))
            .OrderBy(c => c.Distance)
            .Select(c => c.Name)
            .FirstOrDefault();

    // Optimal string alignment distance: insertions, deletions, substitutions and swapped neighbours
    private static int Distance(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (var j = 0; j <= b.Length; j++) d[0, j] = j;
        for (var i = 1; i <= a.Length; i++)
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                    d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
            }
        return d[a.Length, b.Length];
    }
}
