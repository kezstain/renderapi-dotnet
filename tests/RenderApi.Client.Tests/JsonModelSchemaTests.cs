using System.Text.Json;
using RenderApi.Core.Services;
using Xunit;

namespace RenderApi.Client.Tests;

public class JsonModelSchemaTests
{
    private static JsonElement Schema(string model, string? title = null) =>
        JsonDocument.Parse(JsonModelSchema.Generate(model, title)).RootElement;

    [Fact]
    public void Every_property_of_the_model_is_required_with_its_type()
    {
        var schema = Schema("""{ "Name": "Jane", "Age": 42, "Score": 9.5, "Vip": true, "Notes": null }""", "Welcome");

        Assert.Equal(JsonModelSchema.Dialect, schema.GetProperty("$schema").GetString());
        Assert.Equal("Welcome", schema.GetProperty("title").GetString());
        Assert.Equal("object", schema.GetProperty("type").GetString());
        Assert.Equal(["Name", "Age", "Score", "Vip", "Notes"], schema.GetProperty("required").EnumerateArray().Select(e => e.GetString()));

        var props = schema.GetProperty("properties");
        Assert.Equal(["string", "null"], props.GetProperty("Name").GetProperty("type").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal("Jane", props.GetProperty("Name").GetProperty("examples")[0].GetString());
        Assert.Equal("integer", props.GetProperty("Age").GetProperty("type")[0].GetString());
        Assert.Equal("number", props.GetProperty("Score").GetProperty("type")[0].GetString());
        Assert.Equal("boolean", props.GetProperty("Vip").GetProperty("type")[0].GetString());
        Assert.False(props.GetProperty("Notes").TryGetProperty("type", out _));   // null in the model: anything
    }

    [Fact]
    public void Objects_and_lists_nest_like_the_model()
    {
        var schema = Schema("""{ "Customer": { "Email": "a@b.c" }, "Items": [ { "Sku": "X1", "Qty": 2 }, { "Sku": "Y" } ], "Tags": [] }""");
        var props = schema.GetProperty("properties");

        var customer = props.GetProperty("Customer");
        Assert.Equal("object", customer.GetProperty("type")[0].GetString());
        Assert.Equal("Email", customer.GetProperty("required")[0].GetString());

        var item = props.GetProperty("Items").GetProperty("items");   // from the first item
        Assert.Equal(["Sku", "Qty"], item.GetProperty("required").EnumerateArray().Select(e => e.GetString()));
        Assert.False(props.GetProperty("Tags").TryGetProperty("items", out _));
    }

    [Fact]
    public void Data_that_passes_the_strict_check_fits_the_schema_shape()
    {
        // The schema describes the strict check's rules: what the check wants is what the schema requires
        const string model = """{ "Order": { "Lines": [ { "Qty": 1 } ] } }""";
        var required = Schema(model).GetProperty("properties").GetProperty("Order").GetProperty("properties")
            .GetProperty("Lines").GetProperty("items").GetProperty("required")[0].GetString();

        Assert.Equal("Qty", required);
        Assert.Empty(JsonModelCheck.Check(model, """{ "Order": { "Lines": [ { "Qty": 3 } ] } }"""));
        Assert.NotEmpty(JsonModelCheck.Check(model, """{ "Order": { "Lines": [ { } ] } }"""));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    public void No_usable_model_gives_an_open_object(string? model)
    {
        var schema = Schema(model!);
        Assert.Equal("object", schema.GetProperty("type").GetString());
        Assert.False(schema.TryGetProperty("required", out _));
    }
}
