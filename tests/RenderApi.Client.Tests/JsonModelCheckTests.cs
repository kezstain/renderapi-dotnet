using RenderApi.Core.Services;

namespace RenderApi.Client.Tests;

/// <summary>Strict mode: data checked against a template's JSON model.</summary>
public class JsonModelCheckTests
{
    private const string Model = """
        { "CustomerName": "Ann", "Email": "ann@example.com",
          "Address": { "Line1": "1 High St", "Postcode": "AB1 2CD" },
          "Items": [ { "Name": "Widget", "Qty": 2 } ] }
        """;

    [Fact]
    public void Data_that_fits_passes_and_extra_fields_and_nulls_are_allowed()
    {
        Assert.Empty(JsonModelCheck.Check(Model, """
            { "CustomerName": "Bo", "Email": null, "Tier": "Gold",
              "Address": { "Line1": "2 Low Rd", "Postcode": "XY9" },
              "Items": [ { "Name": "Bolt", "Qty": 1 }, { "Name": "Nut", "Qty": "3", "Note": "spare" } ] }
            """));
    }

    [Fact]
    public void Missing_fields_are_named_by_path_including_list_items()
    {
        var problems = JsonModelCheck.Check(Model, """
            { "CustomerName": "Bo", "Email": "b@x.com", "Address": { "Line1": "2 Low Rd" },
              "Items": [ { "Name": "Bolt", "Qty": 1 }, { "Name": "Nut" } ] }
            """);
        Assert.Equal(["Address.Postcode: missing.", "Items[1].Qty: missing."], problems);
    }

    [Fact]
    public void A_misspelt_or_wrongly_cased_field_is_pointed_out()
    {
        var problems = JsonModelCheck.Check(Model, """
            { "customerName": "Bo", "Emial": "b@x.com", "Address": { "Line1": "x", "Postcode": "y" }, "Items": [] }
            """);
        Assert.Equal(
        [
            "CustomerName: missing — the data has 'customerName' (names are case-sensitive).",
            "Email: missing — the data has 'Emial'."
        ], problems);
    }

    [Fact]
    public void Wrong_shapes_are_reported()
    {
        var problems = JsonModelCheck.Check(Model, """
            { "CustomerName": { "First": "Bo" }, "Email": "b@x.com", "Address": "2 Low Rd", "Items": { "Name": "Bolt" } }
            """);
        Assert.Equal(
        [
            "CustomerName: should be a value, not an object.",
            "Address: should be an object, not text.",
            "Items: should be a list, not an object."
        ], problems);
    }

    [Fact]
    public void No_data_or_bad_json_is_one_problem_and_an_empty_model_checks_nothing()
    {
        Assert.Equal(["data: missing — send a JSON object shaped like the template's JSON model."], JsonModelCheck.Check(Model, null));
        Assert.Equal(["data: not valid JSON."], JsonModelCheck.Check(Model, "{ nope"));
        Assert.Empty(JsonModelCheck.Check("{}", null));
        Assert.Empty(JsonModelCheck.Check("not json", """{ "x": 1 }"""));
    }

    [Fact]
    public void Problems_stop_at_the_cap()
    {
        var items = string.Join(",", Enumerable.Range(0, 50).Select(_ => "{}"));
        var problems = JsonModelCheck.Check(Model, $$"""{ "CustomerName": "a", "Email": "b", "Address": { "Line1": "c", "Postcode": "d" }, "Items": [{{items}}] }""");
        Assert.Equal(JsonModelCheck.MaxProblems, problems.Count);
    }
}
