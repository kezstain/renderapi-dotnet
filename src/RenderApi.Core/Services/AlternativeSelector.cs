using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace RenderApi.Core.Services;

/// <summary>
/// Chooses which alternative of a template renders, the same way everywhere (the API, previews and
/// local rendering in the .NET client):
/// <list type="number">
/// <item><b>Targeting.</b> Alternatives with a filter are checked in order; the first that matches wins.</item>
/// <item><b>A/B split.</b> Otherwise, when the template splits by a field (e.g. <c>.CustomerId</c>), alternatives
/// with a <i>share</i> (a percentage) divide everyone else between them; the default gets what's left.
/// The same person always lands in the same bucket (<see cref="TrafficSplit"/>).</item>
/// <item><b>Default.</b> Otherwise — including data without the split field — the default alternative (sort order 0),
/// or null when there's no default (e.g. it isn't published).</item>
/// </list>
/// An alternative with a share is a test variant: its filter, if any, is ignored.
/// </summary>
public static class AlternativeSelector
{
    /// <summary>
    /// The alternative to render, or null when nothing matched and there's no default.
    /// </summary>
    /// <param name="alternatives">The template's alternatives (any order).</param>
    /// <param name="sortOrder">An alternative's sort order (0 = the default).</param>
    /// <param name="filter">An alternative's filter expression, or null.</param>
    /// <param name="share">An alternative's share of the split (1–100), or null.</param>
    /// <param name="data">The render data.</param>
    /// <param name="splitBy">The template's split field (e.g. <c>.CustomerId</c>), or null for no split.</param>
    /// <param name="salt">The template's id, so different templates split the same people differently.</param>
    /// <param name="isMatch">Whether a filter matches the data; return false for a filter that fails.</param>
    public static T? Select<T>(IEnumerable<T> alternatives,
        Func<T, int> sortOrder, Func<T, string?> filter, Func<T, int?> share,
        JsonElement data, string? splitBy, string salt, Func<T, string, bool> isMatch) where T : class
    {
        var ordered = alternatives.OrderBy(sortOrder).ToList();
        if (ordered.Count == 0) return null;

        bool IsVariant(T a) => sortOrder(a) != 0 && share(a) is > 0;

        // 1. Targeting: the first filtered alternative that matches
        foreach (var alt in ordered)
        {
            if (sortOrder(alt) == 0 || IsVariant(alt)) continue;
            var expression = filter(alt);
            if (!string.IsNullOrWhiteSpace(expression) && isMatch(alt, expression!))
                return alt;
        }

        // 2. The split, for everyone targeting didn't claim
        var variants = ordered.Where(IsVariant).ToList();
        if (variants.Count > 0 && !string.IsNullOrWhiteSpace(splitBy))
        {
            var key = TrafficSplit.KeyValue(data, splitBy!);
            if (key != null)
            {
                var bucket = TrafficSplit.Bucket(salt, key);
                var upTo = 0;
                foreach (var variant in variants)
                {
                    upTo += share(variant)!.Value;
                    if (bucket < upTo) return variant;
                }
            }
        }

        // 3. The default
        return ordered.FirstOrDefault(a => sortOrder(a) == 0);
    }
}

/// <summary>
/// The sticky part of an A/B split: which of 100 buckets a person falls in. Deterministic and
/// language-neutral (FNV-1a over UTF-8), so the server, the .NET client and any other
/// implementation agree.
/// </summary>
public static class TrafficSplit
{
    /// <summary>Shares are percentages: buckets 0–99.</summary>
    public const int Buckets = 100;

    /// <summary>Whether <paramref name="path"/> is a property path a template can split by.</summary>
    public static bool IsValidKeyPath(string? path) =>
        !string.IsNullOrWhiteSpace(path) && FilterExpressionEvaluator.IsValidPropertyPath(path!.Trim());

    /// <summary>
    /// The split field's value, trimmed and lower-cased (so <c>Jo@Example.com</c> and <c>jo@example.com</c>
    /// are the same person); null when it's missing, empty, null, an object or an array.
    /// </summary>
    public static string? KeyValue(JsonElement data, string path)
    {
        if (!FilterExpressionEvaluator.TryResolveElement(data, path.Trim(), out var element)) return null;
        var raw = element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null
        };
        raw = raw?.Trim();
        return string.IsNullOrEmpty(raw) ? null : raw!.ToLowerInvariant();
    }

    /// <summary>The bucket (0–99) for a person: FNV-1a 32-bit of the UTF-8 bytes of <c>salt + ":" + key</c>, modulo 100.</summary>
    public static int Bucket(string salt, string key)
    {
        unchecked
        {
            uint hash = 2166136261;
            foreach (var b in Encoding.UTF8.GetBytes(salt + ":" + key))
            {
                hash ^= b;
                hash *= 16777619;
            }
            return (int)(hash % Buckets);
        }
    }
}
