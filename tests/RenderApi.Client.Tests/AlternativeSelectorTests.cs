using System.Text.Json;
using RenderApi.Core.Services;

namespace RenderApi.Client.Tests;

/// <summary>Targeting first, then a sticky weighted split, then the default (<see cref="AlternativeSelector"/>).</summary>
public class AlternativeSelectorTests
{
    private sealed record Alt(string Name, int SortOrder, string? Filter = null, int? Share = null);

    private static readonly FilterExpressionEvaluator Evaluator = new();

    private static Alt? Select(IEnumerable<Alt> alts, string json, string? splitBy = ".CustomerId", string salt = "gfwmcbiv")
    {
        using var doc = JsonDocument.Parse(json);
        return AlternativeSelector.Select(alts, a => a.SortOrder, a => a.Filter, a => a.Share,
            doc.RootElement, splitBy, salt, (_, f) => Evaluator.IsMatch(doc.RootElement, f));
    }

    private static readonly Alt Default = new("Default", 0);

    // ── The bucket ───────────────────────────────────────────────────────────

    [Theory]   // reference values from an independent implementation (Python), so other languages can match
    [InlineData("gfwmcbiv", "jane@example.com", 81)]
    [InlineData("gfwmcbiv", "42", 38)]
    [InlineData("abc12345", "jane@example.com", 45)]
    [InlineData("gfwmcbiv", "zoë", 93)]
    public void Bucket_is_FNV1a_of_salt_colon_key_mod_100(string salt, string key, int expected) =>
        Assert.Equal(expected, TrafficSplit.Bucket(salt, key));

    [Fact]
    public void Buckets_spread_evenly()
    {
        var counts = new int[100];
        for (var i = 0; i < 100_000; i++) counts[TrafficSplit.Bucket("tpl", "customer-" + i)]++;
        Assert.All(counts, c => Assert.InRange(c, 850, 1150));   // 1,000 each ± 15%
    }

    [Theory]
    [InlineData("""{"CustomerId":"  Jo@Example.COM "}""", "jo@example.com")]
    [InlineData("""{"CustomerId":1234}""", "1234")]
    [InlineData("""{"CustomerId":""}""", null)]
    [InlineData("""{"CustomerId":null}""", null)]
    [InlineData("""{"CustomerId":{"a":1}}""", null)]
    [InlineData("""{"Other":1}""", null)]
    public void The_key_is_trimmed_and_lower_cased_and_must_be_a_value(string json, string? expected)
    {
        using var doc = JsonDocument.Parse(json);
        Assert.Equal(expected, TrafficSplit.KeyValue(doc.RootElement, ".CustomerId"));
    }

    [Fact]
    public void Nested_paths_work()
    {
        using var doc = JsonDocument.Parse("""{"Customer":{"Ids":[7]}}""");
        Assert.Equal("7", TrafficSplit.KeyValue(doc.RootElement, ".Customer.Ids[0]"));
        Assert.True(TrafficSplit.IsValidKeyPath(".Customer.Ids[0]"));
        Assert.False(TrafficSplit.IsValidKeyPath("CustomerId"));
        Assert.False(TrafficSplit.IsValidKeyPath(""));
    }

    // ── Choosing ─────────────────────────────────────────────────────────────

    [Fact]
    public void Targeting_wins_before_the_split()
    {
        Alt[] alts = [Default, new("VIP", 1, ".Tier='VIP'"), new("New copy", 2, Share: 100)];

        Assert.Equal("VIP", Select(alts, """{"CustomerId":"a","Tier":"VIP"}""")!.Name);
        Assert.Equal("New copy", Select(alts, """{"CustomerId":"a","Tier":"Basic"}""")!.Name);
    }

    [Fact]
    public void Without_the_split_field_everyone_gets_the_default()
    {
        Alt[] alts = [Default, new("New copy", 1, Share: 100)];

        Assert.Equal("Default", Select(alts, """{"Name":"Jo"}""")!.Name);
        Assert.Equal("Default", Select(alts, """{"CustomerId":"a"}""", splitBy: null)!.Name);
    }

    [Fact]
    public void Shares_divide_people_and_the_default_gets_the_rest()
    {
        Alt[] alts = [Default, new("B", 1, Share: 30), new("C", 2, Share: 20)];
        var seen = new Dictionary<string, int> { ["Default"] = 0, ["B"] = 0, ["C"] = 0 };

        for (var i = 0; i < 20_000; i++)
            seen[Select(alts, $$"""{"CustomerId":"c{{i}}"}""")!.Name]++;

        Assert.InRange(seen["B"], 5_400, 6_600);        // 30%
        Assert.InRange(seen["C"], 3_400, 4_600);        // 20%
        Assert.InRange(seen["Default"], 9_400, 10_600); // the remaining 50%
    }

    [Fact]
    public void The_same_person_always_gets_the_same_variant()
    {
        Alt[] alts = [Default, new("B", 1, Share: 50)];
        var first = Select(alts, """{"CustomerId":"jane@example.com"}""")!.Name;
        for (var i = 0; i < 10; i++)
            Assert.Equal(first, Select(alts, """{"CustomerId":"JANE@example.com"}""")!.Name);
    }

    [Fact]
    public void Raising_a_share_keeps_everyone_who_already_had_the_variant()
    {
        var at10 = new[] { Default, new Alt("B", 1, Share: 10) };
        var at50 = new[] { Default, new Alt("B", 1, Share: 50) };

        for (var i = 0; i < 5_000; i++)
        {
            var json = $$"""{"CustomerId":"c{{i}}"}""";
            if (Select(at10, json)!.Name == "B")
                Assert.Equal("B", Select(at50, json)!.Name);
        }
    }

    [Fact]
    public void Each_template_splits_people_differently()
    {
        Alt[] alts = [Default, new("B", 1, Share: 50)];
        var differ = Enumerable.Range(0, 2_000).Count(i =>
            Select(alts, $$"""{"CustomerId":"c{{i}}"}""", salt: "tplA")!.Name !=
            Select(alts, $$"""{"CustomerId":"c{{i}}"}""", salt: "tplB")!.Name);
        Assert.InRange(differ, 800, 1_200);   // about half, as if independent
    }

    [Fact]
    public void A_variant_ignores_any_filter_it_has()
    {
        Alt[] alts = [Default, new("B", 1, Filter: ".Never=1", Share: 100)];
        Assert.Equal("B", Select(alts, """{"CustomerId":"x"}""")!.Name);
    }

    [Fact]
    public void Shares_over_100_are_capped_by_order()
    {
        Alt[] alts = [Default, new("B", 1, Share: 80), new("C", 2, Share: 80)];
        var names = Enumerable.Range(0, 2_000).Select(i => Select(alts, $$"""{"CustomerId":"c{{i}}"}""")!.Name).ToList();
        Assert.DoesNotContain("Default", names);   // the first 100 buckets are taken
        Assert.Contains("C", names);
    }

    [Fact]
    public void No_alternatives_selects_nothing() => Assert.Null(Select([], "{}"));
}
