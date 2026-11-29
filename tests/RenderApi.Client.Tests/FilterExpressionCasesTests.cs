using System.Text.Json;
using RenderApi.Core.Services;

namespace RenderApi.Client.Tests;

/// <summary>
/// The shared filter expression cases (tests/filter-expression-cases.json), which the JavaScript
/// evaluator (js/filter-expression.js) is tested against too — so the two can't drift.
/// </summary>
public class FilterExpressionCasesTests
{
    private static readonly JsonElement Shared =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "filter-expression-cases.json"))).RootElement;

    private static readonly FilterExpressionEvaluator Evaluator = new();

    /// <summary>Lists the way the client and the API build them: names and items ignore case.</summary>
    private static Dictionary<string, HashSet<string>> Lists() =>
        Shared.GetProperty("lists").EnumerateObject().ToDictionary(
            l => l.Name,
            l => new HashSet<string>(l.Value.EnumerateArray().Select(i => i.GetString()!), StringComparer.OrdinalIgnoreCase),
            StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void Shared_cases_match()
    {
        var data = Shared.GetProperty("data");
        var lists = Lists();
        var failures = Shared.GetProperty("cases").EnumerateArray()
            .Where(c => Evaluator.IsMatch(data, c.GetProperty("expr").GetString()!, lists) != c.GetProperty("expected").GetBoolean())
            .Select(c => $"{c.GetProperty("expr").GetString()} → expected {c.GetProperty("expected").GetBoolean()}")
            .ToList();
        Assert.Empty(failures);
    }

    [Fact]
    public void Valid_shared_cases_validate()
    {
        var failures = Shared.GetProperty("cases").EnumerateArray()
            .Select(c => c.GetProperty("expr").GetString()!)
            .Where(e => Evaluator.Validate(e) != null)
            .Select(e => $"{e}: {Evaluator.Validate(e)}")
            .ToList();
        Assert.Empty(failures);
    }

    [Fact]
    public void Invalid_shared_cases_do_not_validate()
    {
        var accepted = Shared.GetProperty("invalid").EnumerateArray()
            .Select(e => e.GetString()!)
            .Where(e => Evaluator.Validate(e) == null)
            .ToList();
        Assert.Empty(accepted);
    }

    [Theory]
    [InlineData(".A = -5", true)]
    [InlineData(".B = 7", true)]
    [InlineData(".C = 1000", true)]
    [InlineData(".D = -5", true)]
    [InlineData(".E > 1", true)]   // not a number: compared as text ("ABC" > "1")
    public void Numbers_read_leniently(string expression, bool expected)
    {
        // The same as the JavaScript tests' "numbers read leniently, like .NET"
        var data = JsonDocument.Parse("""{ "A": "(5)", "B": " 7 ", "C": "1e3", "D": "5-", "E": "abc" }""").RootElement;
        Assert.Equal(expected, Evaluator.IsMatch(data, expression));
    }
}
