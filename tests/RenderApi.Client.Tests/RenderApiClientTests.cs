using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;
using RenderApi.Core.Models;
using RenderApi.Core.Services;

namespace RenderApi.Client.Tests;

public class RenderApiClientTests
{
    private const string BaseUrl = "https://api.test";

    // ── Local rendering (default) ────────────────────────────────────────────

    [Fact]
    public async Task RenderAsync_Local_RendersDefaultAlternativeFromBundle()
    {
        var api = new FakeApi().WithBundle("tpl1", "Text",
            Alt("Default", 0, null, "Hello {{Name}}!"));
        var client = CreateClient(api);

        var result = await client.RenderAsync("tpl1", """{"Name":"Jane"}""");

        Assert.Equal("Hello Jane!", result);
        Assert.DoesNotContain(api.Requests, r => r.Method == HttpMethod.Post);
    }

    [Fact]
    public async Task RenderAsync_Local_FirstMatchingFilterWins()
    {
        var api = new FakeApi().WithBundle("tpl1", "Text",
            Alt("Default", 0, null, "Hi {{Name}}"),
            Alt("VIP", 1, ".Tier='VIP'", "Welcome back, {{Name}}"));
        var client = CreateClient(api);

        Assert.Equal("Welcome back, Jane", await client.RenderAsync("tpl1", """{"Name":"Jane","Tier":"VIP"}"""));
        Assert.Equal("Hi Joe", await client.RenderAsync("tpl1", """{"Name":"Joe","Tier":"Basic"}"""));
    }

    [Fact]
    public async Task RenderAsync_Local_ReusesCachedBundle()
    {
        var api = new FakeApi().WithBundle("tpl1", "Text", Alt("Default", 0, null, "x"));
        var client = CreateClient(api);

        await client.RenderAsync("tpl1", "{}");
        await client.RenderAsync("tpl1", "{}");

        Assert.Single(api.Requests, r => r.RequestUri!.AbsolutePath.EndsWith("/bundle"));
    }

    [Fact]
    public async Task RenderAsync_Local_MakesNoRequestsWhileTheCacheIsFresh()
    {
        var api = new FakeApi().WithBundle("tpl1", "Text", Alt("Default", 0, null, "Hi {{Name}}"));
        var client = CreateClient(api);   // CacheDuration: 5 minutes

        await client.RenderAsync("tpl1", """{"Name":"A"}""");
        var afterFirst = api.Requests.Count;
        Assert.Equal("Hi B", await client.RenderAsync("tpl1", """{"Name":"B"}"""));
        Assert.Equal("Hi C", await client.RenderAsync("tpl1", """{"Name":"C"}"""));

        Assert.Equal(afterFirst, api.Requests.Count);   // truly local: not even a freshness check
    }

    [Fact]
    public async Task RenderAsync_Local_AfterTheCachePeriod_ChecksForChangesWithoutRedownloading()
    {
        var api = new FakeApi().WithBundle("tpl1", "Text", Alt("Default", 0, null, "x"));
        var client = CreateClient(api, o => o.CacheDuration = TimeSpan.Zero);

        await client.RenderAsync("tpl1", "{}");
        await client.RenderAsync("tpl1", "{}");

        Assert.Single(api.Requests, r => r.RequestUri!.AbsolutePath.EndsWith("/bundle"));
        Assert.Contains(api.Requests, r => r.RequestUri!.AbsolutePath == "/api/templates/tpl1");
    }

    [Theory]
    [InlineData(false)]   // network failure
    [InlineData(true)]    // API answering 503
    public async Task RenderAsync_Local_KeepsRenderingTheLastGoodCopy_WhenTheApiIsUnreachable(bool serverError)
    {
        var api = new FakeApi().WithBundle("tpl1", "Text",
            Alt("Default", 0, null, "Hi {{Name}}"),
            Alt("VIP", 1, ".Tier @= 'VIPs'", "Welcome back, {{Name}}"));
        var client = CreateClient(api, o => o.CacheDuration = TimeSpan.Zero);
        Assert.Equal("Hi Jane", await client.RenderAsync("tpl1", """{"Name":"Jane","Tier":"x"}"""));

        if (serverError) api.FailWith = HttpStatusCode.ServiceUnavailable; else api.Down = true;

        Assert.Equal("Hi Joe", await client.RenderAsync("tpl1", """{"Name":"Joe","Tier":"x"}"""));
    }

    [Fact]
    public async Task RenderAsync_Local_ReportsRealErrors_EvenWithACachedCopy()
    {
        var api = new FakeApi().WithBundle("tpl1", "Text", Alt("Default", 0, null, "x"));
        var client = CreateClient(api, o => o.CacheDuration = TimeSpan.Zero);
        await client.RenderAsync("tpl1", "{}");

        api.FailWith = HttpStatusCode.NotFound;   // deleted: an answer, not an outage

        await Assert.ThrowsAsync<RenderApiClientException>(() => client.RenderAsync("tpl1", "{}"));
    }

    [Fact]
    public async Task EvaluateAsync_Local_ReturnsMatchedRule()
    {
        var api = new FakeApi().WithBundle("bool1", "Boolean",
            Alt("Default", 0, null, null),
            Alt("Adults", 1, ".Age>=18", null));
        var client = CreateClient(api);

        var adult = await client.EvaluateAsync("bool1", """{"Age":30}""");
        var child = await client.EvaluateAsync("bool1", """{"Age":12}""");

        Assert.True(adult.Result);
        Assert.Equal("Adults", adult.MatchedRule);
        Assert.False(child.Result);
        Assert.Null(child.MatchedRule);
    }

    // ── Server-side rendering (RenderLocally = false) ───────────────────────

    [Fact]
    public async Task RenderAsync_Server_PostsToRenderEndpoint()
    {
        var api = new FakeApi().OnRender("tpl1", HttpStatusCode.OK, "Hello from the API", "text/plain");
        var client = CreateClient(api, o => o.RenderLocally = false);

        var result = await client.RenderAsync("tpl1", """{"Name":"Jane"}""");

        Assert.Equal("Hello from the API", result);
        var request = Assert.Single(api.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("/api/templates/tpl1/render", request.RequestUri!.AbsolutePath);
        Assert.Equal("key-123", request.Headers.GetValues("X-Api-Key").Single());
        Assert.Equal("""{"Name":"Jane"}""", api.Bodies[0]);
    }

    [Fact]
    public async Task RenderAsync_Server_UseDraftAddsQuery()
    {
        var api = new FakeApi().OnRender("tpl1", HttpStatusCode.OK, "draft", "text/plain");
        var client = CreateClient(api, o => { o.RenderLocally = false; o.UseDraft = true; });

        await client.RenderAsync("tpl1", "{}");

        Assert.Equal("?draft=true", api.Requests.Single().RequestUri!.Query);
    }

    [Fact]
    public async Task EvaluateAsync_Server_ParsesResult()
    {
        var api = new FakeApi().OnRender("bool1", HttpStatusCode.OK,
            """{"result":true,"matchedRule":"Adults"}""", "application/json");
        var client = CreateClient(api, o => o.RenderLocally = false);

        var result = await client.EvaluateAsync("bool1", """{"Age":30}""");

        Assert.True(result.Result);
        Assert.Equal("Adults", result.MatchedRule);
        Assert.DoesNotContain(api.Requests, r => r.RequestUri!.AbsolutePath.EndsWith("/bundle"));
    }

    [Fact]
    public async Task RenderAsync_Server_ErrorThrowsWithStatusCode()
    {
        var api = new FakeApi().OnRender("tpl1", (HttpStatusCode)422,
            """{"message":"no published content"}""", "application/json");
        var client = CreateClient(api, o => o.RenderLocally = false);

        var ex = await Assert.ThrowsAsync<RenderApiClientException>(() => client.RenderAsync("tpl1", "{}"));

        Assert.Equal(422, ex.StatusCode);
        Assert.Contains("no published content", ex.Message);
    }

    [Fact]
    public async Task RenderPdfAsync_AlwaysUsesApi()
    {
        var api = new FakeApi().OnRender("pdf1", HttpStatusCode.OK, "%PDF-1.7", "application/pdf");
        var client = CreateClient(api); // RenderLocally defaults to true

        var bytes = await client.RenderPdfAsync("pdf1", "{}");

        Assert.Equal("%PDF-1.7", Encoding.ASCII.GetString(bytes));
        Assert.Equal(HttpMethod.Post, api.Requests.Single().Method);
    }

    [Fact]
    public async Task RenderPdfCombinedAsync_SendsTemplatesReadyMadePdfsAndAttachments()
    {
        var api = new FakeApi().WithResponse(HttpMethod.Post, "/api/templates/render-combined", "{}");
        var client = CreateClient(api);

        await client.RenderPdfCombinedAsync(new CombinedRenderRequest
        {
            Items =
            [
                new CombinedRenderItem { Pdf = [1, 2, 3], Pages = "1" },
                new CombinedRenderItem
                {
                    TemplateId = "t1",
                    Data = JsonDocument.Parse("""{"Name":"Jane"}""").RootElement,
                    Attachments = [new PdfAttachment { Pdf = [4, 5], AfterPage = 2 }]
                }
            ]
        });

        using var body = JsonDocument.Parse(api.Bodies.Single());
        var items = body.RootElement.GetProperty("items");
        Assert.Equal("AQID", items[0].GetProperty("pdf").GetString());   // base64
        Assert.Equal("1", items[0].GetProperty("pages").GetString());
        Assert.False(items[0].TryGetProperty("data", out _));             // unset, not an error
        Assert.Equal("Jane", items[1].GetProperty("data").GetProperty("Name").GetString());
        Assert.Equal(2, items[1].GetProperty("attachments")[0].GetProperty("afterPage").GetInt32());
    }

    [Fact]
    public async Task RenderPdfCombinedAsync_SendsSharedDataOnce()
    {
        var api = new FakeApi().WithResponse(HttpMethod.Post, "/api/templates/render-combined", "{}");
        var client = CreateClient(api);

        await client.RenderPdfCombinedAsync(new CombinedRenderRequest
        {
            Data = JsonDocument.Parse("""{"Name":"Jane"}""").RootElement,
            Items = [new CombinedRenderItem { TemplateId = "a" }, new CombinedRenderItem { TemplateId = "b" }]
        });

        using var body = JsonDocument.Parse(api.Bodies.Single());
        Assert.Equal("Jane", body.RootElement.GetProperty("data").GetProperty("Name").GetString());
        Assert.False(body.RootElement.GetProperty("items")[0].TryGetProperty("data", out _));
    }

    [Fact]
    public async Task RenderPdfCombinedAsync_LeavesOutUnsetSharedData()
    {
        var api = new FakeApi().WithResponse(HttpMethod.Post, "/api/templates/render-combined", "{}");
        var client = CreateClient(api);

        await client.RenderPdfCombinedAsync(new CombinedRenderRequest { Items = [new CombinedRenderItem { TemplateId = "a" }] });

        using var body = JsonDocument.Parse(api.Bodies.Single());
        Assert.False(body.RootElement.TryGetProperty("data", out _));
    }

    [Fact]
    public async Task RenderPdfAsync_WithWatermark_SendsItInTheQuery()
    {
        var api = new FakeApi().OnRender("pdf1", HttpStatusCode.OK, "%PDF-1.7", "application/pdf");
        var client = CreateClient(api);

        await client.RenderPdfAsync("pdf1", "{}", new PdfWatermark { Text = "DRAFT COPY", Color = "#CC0000", Opacity = 0.35 });

        var query = api.Requests.Single().RequestUri!.Query;
        Assert.Contains("watermark=DRAFT%20COPY", query);
        Assert.Contains("watermarkColor=%23CC0000", query);
        Assert.Contains("watermarkOpacity=0.35", query);
    }

    [Fact]
    public async Task RenderPdfExpressCombinedAsync_WithWatermark_SendsSingleFields()
    {
        var api = new FakeApi().WithResponse(HttpMethod.Post, "/api/render/express-combined", "{}");
        var client = CreateClient(api);

        await client.RenderPdfExpressCombinedAsync([new ExpressRenderItem([1], """{"A":1}""")],
            new PdfWatermark { Text = "COPY" });

        var body = api.Bodies.Single();
        Assert.Contains("name=watermark", body);
        Assert.Contains("COPY", body);
        Assert.DoesNotContain("name=watermarkColor", body);
    }

    [Fact]
    public async Task RenderPdfCombinedAsync_SendsWatermarksOnRequestAndItem()
    {
        var api = new FakeApi().WithResponse(HttpMethod.Post, "/api/templates/render-combined", "{}");
        var client = CreateClient(api);

        await client.RenderPdfCombinedAsync(new CombinedRenderRequest
        {
            Watermark = new PdfWatermark { Text = "CONFIDENTIAL" },
            Items = [new CombinedRenderItem { TemplateId = "a", Watermark = new PdfWatermark { Text = "COPY", Opacity = 0.5 } }]
        });

        using var body = JsonDocument.Parse(api.Bodies.Single());
        Assert.Equal("CONFIDENTIAL", body.RootElement.GetProperty("watermark").GetProperty("text").GetString());
        var item = body.RootElement.GetProperty("items")[0].GetProperty("watermark");
        Assert.Equal("COPY", item.GetProperty("text").GetString());
        Assert.Equal(0.5, item.GetProperty("opacity").GetDouble());
    }

    [Fact]
    public async Task RenderPdfExpressCombinedAsync_SendsAPagesSlotPerItem()
    {
        var api = new FakeApi().WithResponse(HttpMethod.Post, "/api/render/express-combined", "{}");
        var client = CreateClient(api);

        await client.RenderPdfExpressCombinedAsync(
        [
            ExpressRenderItem.AsIs([1], pages: "2-3"),
            new ExpressRenderItem([2], """{"A":1}""")
        ]);

        var body = api.Bodies.Single();
        Assert.Equal(2, body.Split("name=pages").Length - 1);
        Assert.Contains("2-3", body);
    }

    // ── Shared models ────────────────────────────────────────────────────────

    [Fact]
    public async Task GetModelAsync_ReturnsExamplesInOrder()
    {
        var api = new FakeApi().WithModel("m1", "Order",
            ("Standard", """{"Total":"9.00"}"""), ("Express", """{"Total":"45.00"}"""));
        var client = CreateClient(api);

        var model = await client.GetModelAsync("m1");

        Assert.Equal("Order", model.Name);
        Assert.Equal(["Standard", "Express"], model.Examples.Select(x => x.Name));
        Assert.Equal("/api/models/m1", api.Requests.Single().RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task GetModelAsync_UnknownIdThrows404()
    {
        var client = CreateClient(new FakeApi());

        var ex = await Assert.ThrowsAsync<RenderApiClientException>(() => client.GetModelAsync("nope"));

        Assert.Equal(404, ex.StatusCode);
    }

    [Fact]
    public async Task ListSkinsAsync_ReadsPublishedSkins()
    {
        var api = new FakeApi().WithResponse(HttpMethod.Get, "/api/skins",
            """[{"id":"s1","name":"Brand","content":"<div>{{{body}}}</div>"}]""");
        var client = CreateClient(api);

        var skin = Assert.Single(await client.ListSkinsAsync());

        Assert.Equal("Brand", skin.Name);
        Assert.Contains("{{{body}}}", skin.Content);
    }

    [Fact]
    public async Task CreateSkinAsync_PostsTheSkinAndReadsTheDetail()
    {
        var api = new FakeApi().WithResponse(HttpMethod.Post, "/api/skins",
            """{"id":"s1","name":"Brand","draftContent":"<div>{{{body}}}</div>","isPublished":true,"versions":[{"id":7,"isLive":true}],"usedBy":[]}""");
        var client = CreateClient(api);

        var skin = await client.CreateSkinAsync(new CreateSkinRequest { Name = "Brand", Content = "<div>{{{body}}}</div>", Publish = true });

        Assert.Equal("s1", skin.Id);
        Assert.True(skin.IsPublished);
        Assert.Equal(7, Assert.Single(skin.Versions).Id);
        using var body = JsonDocument.Parse(api.Bodies.Single());
        Assert.Equal("Brand", body.RootElement.GetProperty("name").GetString());
        Assert.True(body.RootElement.GetProperty("publish").GetBoolean());
    }

    [Fact]
    public async Task UpdateSkinAsync_SendsOnlyWhatChanges()
    {
        var api = new FakeApi().WithResponse(HttpMethod.Put, "/api/skins/s1", """{"id":"s1","name":"New"}""");
        var client = CreateClient(api);

        await client.UpdateSkinAsync("s1", new UpdateSkinRequest { Name = "New" });

        Assert.Equal("""{"name":"New"}""", api.Bodies.Single());
    }

    [Fact]
    public async Task UnpublishSkinAsync_Force_AddsTheQuery()
    {
        var api = new FakeApi().WithResponse(HttpMethod.Post, "/api/skins/s1/unpublish", """{"id":"s1"}""");
        var client = CreateClient(api);

        await client.UnpublishSkinAsync("s1", force: true);

        Assert.Equal("?force=true", api.Requests.Single().RequestUri!.Query);
    }

    [Fact]
    public async Task DeleteSkinAsync_AcceptsNoContent()
    {
        var api = new FakeApi().WithNoContent(HttpMethod.Delete, "/api/skins/s1");
        var client = CreateClient(api);

        await client.DeleteSkinAsync("s1");

        Assert.Equal(HttpMethod.Delete, api.Requests.Single().Method);
    }

    [Fact]
    public async Task DeleteSkinAsync_InUse_ThrowsWithTheStatus()
    {
        var api = new FakeApi { FailWith = HttpStatusCode.Conflict };
        var client = CreateClient(api);

        var ex = await Assert.ThrowsAsync<RenderApiClientException>(() => client.DeleteSkinAsync("s1"));
        Assert.Equal(409, ex.StatusCode);
    }

    [Fact]
    public async Task AssignSkinAsync_NullSkinRemovesIt()
    {
        var api = new FakeApi().WithResponse(HttpMethod.Put, "/api/templates/t1/skin",
            """{"id":"t1","alternatives":[{"id":1,"isDefault":true,"skinId":null}]}""");
        var client = CreateClient(api);

        var detail = await client.AssignSkinAsync("t1", new AssignSkinRequest { SkinId = null, AllAlternatives = true });

        Assert.Null(Assert.Single(detail.Alternatives).SkinId);
        using var body = JsonDocument.Parse(api.Bodies.Single());
        Assert.Equal("", body.RootElement.GetProperty("skinId").GetString());
        Assert.True(body.RootElement.GetProperty("allAlternatives").GetBoolean());
        Assert.False(body.RootElement.TryGetProperty("alternativeId", out _));
    }

    [Fact]
    public async Task ListSkinsAsync_IncludeUnpublished_AsksForThem()
    {
        var api = new FakeApi().WithResponse(HttpMethod.Get, "/api/skins",
            """[{"id":"s1","name":"Draft one","content":"","isPublished":false}]""");
        var client = CreateClient(api);

        var skin = Assert.Single(await client.ListSkinsAsync(includeUnpublished: true));

        Assert.False(skin.IsPublished);
        Assert.Equal("?includeUnpublished=true", api.Requests.Single().RequestUri!.Query);
    }

    [Fact]
    public async Task GetPdfFormFieldsAsync_UploadsPdfAndReadsFields()
    {
        var api = new FakeApi().WithResponse(HttpMethod.Post, "/api/render/express-fields",
            """[{"name":"Customer.Name","type":"Text","page":0}]""");
        var client = CreateClient(api);

        var field = Assert.Single(await client.GetPdfFormFieldsAsync([0x25, 0x50, 0x44, 0x46], "a.pdf"));

        Assert.Equal("Customer.Name", field.Name);
        Assert.Contains("filename=a.pdf", api.Bodies.Single());
    }

    // ── Templates and versions ───────────────────────────────────────────────

    [Fact]
    public async Task RenderPdfAsync_WithAVersion_PinsIt()
    {
        var api = new FakeApi().WithResponse(HttpMethod.Post, "/api/templates/t1/render", "{}");
        var client = CreateClient(api);

        await client.RenderPdfAsync("t1", "{}", new PdfRenderOptions { VersionId = 42 });

        Assert.Equal("?version=42", api.Requests.Single().RequestUri!.Query);
    }

    [Fact]
    public async Task RenderPdfAsync_WithAVersionAndAWatermark_SendsBoth()
    {
        var api = new FakeApi().WithResponse(HttpMethod.Post, "/api/templates/t1/render", "{}");
        var client = CreateClient(api);

        await client.RenderPdfAsync("t1", "{}", new PdfRenderOptions { VersionId = 7, Watermark = new PdfWatermark { Text = "COPY" } });

        Assert.Equal("?watermark=COPY&version=7", api.Requests.Single().RequestUri!.Query);
    }

    [Fact]
    public async Task RenderPdfAsync_Failure_CarriesTheStatus()
    {
        var api = new FakeApi { FailWith = HttpStatusCode.BadRequest };
        var client = CreateClient(api);

        var ex = await Assert.ThrowsAsync<RenderApiClientException>(() =>
            client.RenderPdfAsync("t1", "{}", new PdfRenderOptions { VersionId = 1 }));
        Assert.Equal(400, ex.StatusCode);
    }

    [Fact]
    public async Task ListTemplateVersionsAsync_ReadsThem()
    {
        var api = new FakeApi().WithResponse(HttpMethod.Get, "/api/templates/t1/versions",
            """[{"id":9,"publishedAt":"2026-11-29T01:00:00Z","publishedBy":"API key: Signing","isLive":true},{"id":4,"isLive":false}]""");
        var client = CreateClient(api);

        var versions = await client.ListTemplateVersionsAsync("t1");

        Assert.Equal([9, 4], versions.Select(v => v.Id));
        Assert.True(versions[0].IsLive);
        Assert.Equal("API key: Signing", versions[0].PublishedBy);
    }

    [Fact]
    public async Task GetTemplateLayoutAsync_ForAVersion_AsksForIt()
    {
        var api = new FakeApi().WithResponse(HttpMethod.Get, "/api/templates/t1/layout",
            """{"templateId":"t1","alternativeId":3,"versionId":9,"pages":[{"page":0,"width":595,"height":842}],"formFields":[{"name":"Agree","type":"Checkbox","page":0,"x":50,"y":700,"width":12,"height":12}],"layout":{"boxes":[{"path":"Sign.Customer","page":0,"x":300,"y":720,"width":200,"height":50}]}}""");
        var client = CreateClient(api);

        var layout = await client.GetTemplateLayoutAsync("t1", versionId: 9);

        Assert.Equal("?version=9", api.Requests.Single().RequestUri!.Query);
        Assert.Equal(9, layout.VersionId);
        Assert.Equal("Checkbox", Assert.Single(layout.FormFields).Type);
        Assert.Equal("Sign.Customer", Assert.Single(layout.Layout.Boxes).Path);
        Assert.Equal(842, Assert.Single(layout.Pages).Height);
    }

    [Fact]
    public async Task SetTemplateLayoutAsync_SendsZeroesToo()
    {
        var api = new FakeApi().WithResponse(HttpMethod.Put, "/api/templates/t1/layout", """{"templateId":"t1"}""");
        var client = CreateClient(api);

        await client.SetTemplateLayoutAsync("t1", new TemplateLayout
        {
            Boxes = [new LayoutBox { Path = "Name", Page = 0, X = 0, Y = 10, Width = 100, Height = 20 }]
        });

        // Page 0 and x 0 are real positions, not "unset": they must reach the API
        using var body = JsonDocument.Parse(api.Bodies.Single());
        var box = body.RootElement.GetProperty("boxes")[0];
        Assert.Equal(0, box.GetProperty("page").GetInt32());
        Assert.Equal(0, box.GetProperty("x").GetSingle());
    }

    [Fact]
    public async Task CreatePdfTemplateAsync_UploadsTheParts()
    {
        var api = new FakeApi().WithResponse(HttpMethod.Post, "/api/templates/pdf", """{"templateId":"t9","alternativeId":1}""");
        var client = CreateClient(api);

        var created = await client.CreatePdfTemplateAsync(new CreatePdfTemplateRequest
        {
            Name = "Lease", PdfBytes = [0x25, 0x50, 0x44, 0x46], PdfFileName = "lease.pdf", JsonModel = """{"Name":"Jane"}""",
            Layout = new TemplateLayout { Fields = [new LayoutField { Name = "Tenant", Path = "Name" }] }, Publish = true
        });

        Assert.Equal("t9", created.TemplateId);
        var body = api.Bodies.Single();
        Assert.Contains("name=name", body);
        Assert.Contains("filename=lease.pdf", body);
        Assert.Contains("name=publish", body);
        Assert.Contains("\"path\":\"Name\"", body);
    }

    [Fact]
    public async Task PublishTemplateAsync_ReturnsTheNewVersion()
    {
        var api = new FakeApi().WithResponse(HttpMethod.Post, "/api/templates/t1/publish",
            """{"id":"t1","isPublished":true,"publishedVersionId":12}""");
        var client = CreateClient(api);

        var detail = await client.PublishTemplateAsync("t1");

        Assert.Equal(12, detail.PublishedVersionId);
    }

    [Fact]
    public async Task DeleteTemplateAsync_AcceptsNoContent()
    {
        var api = new FakeApi().WithNoContent(HttpMethod.Delete, "/api/templates/t1");
        var client = CreateClient(api);

        await client.DeleteTemplateAsync("t1");

        Assert.Equal(HttpMethod.Delete, api.Requests.Single().Method);
    }

    [Fact]
    public async Task RenderPdfCombinedAsync_SendsAnItemsVersion()
    {
        var api = new FakeApi().WithResponse(HttpMethod.Post, "/api/templates/render-combined", "{}");
        var client = CreateClient(api);

        await client.RenderPdfCombinedAsync(new CombinedRenderRequest
        {
            Items = [new CombinedRenderItem { TemplateId = "t1", Version = 5 }]
        });

        using var body = JsonDocument.Parse(api.Bodies.Single());
        Assert.Equal(5, body.RootElement.GetProperty("items")[0].GetProperty("version").GetInt32());
    }

    // ── Registration ─────────────────────────────────────────────────────────

    [Fact]
    public void AddRenderApiClient_ValidatesCertificatesByDefault()
    {
        Assert.Null(PrimaryHandler(_ => { }).ServerCertificateCustomValidationCallback);
    }

    [Fact]
    public void AddRenderApiClient_AcceptAnyServerCertificate_IsOptIn()
    {
        Assert.NotNull(PrimaryHandler(o => o.AcceptAnyServerCertificate = true).ServerCertificateCustomValidationCallback);
    }

    [Fact]
    public void RenderLocally_DefaultsToTrue()
    {
        Assert.True(new RenderApiClientOptions().RenderLocally);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static TemplateBundleAlternative Alt(string name, int sortOrder, string? filter, string? content) => new()
    {
        Name = name, SortOrder = sortOrder, Filter = filter, Content = content, IsDefault = sortOrder == 0
    };

    private static RenderApiClient CreateClient(FakeApi api, Action<RenderApiClientOptions>? configure = null)
    {
        var options = new RenderApiClientOptions { BaseUrl = BaseUrl, ApiKey = "key-123" };
        configure?.Invoke(options);
        return new RenderApiClient(
            new FakeHttpClientFactory(api),
            Options.Create(options),
            new RenderService(),
            new FilterExpressionEvaluator(),
            new UsageCollector());
    }

    private static HttpClientHandler PrimaryHandler(Action<RenderApiClientOptions> configure)
    {
        var services = new ServiceCollection();
        services.AddRenderApiClient(o => { o.BaseUrl = BaseUrl; configure(o); });
        using var provider = services.BuildServiceProvider();
        HttpMessageHandler handler = provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler("RenderApiClient");
        while (handler is DelegatingHandler delegating)
            handler = delegating.InnerHandler!;
        return Assert.IsType<HttpClientHandler>(handler);
    }

    private sealed class FakeHttpClientFactory(FakeApi api) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(api, disposeHandler: false);
    }

    /// <summary>Records requests and answers bundle / filter-list / render calls.</summary>
    private sealed class FakeApi : HttpMessageHandler
    {
        private readonly Dictionary<string, TemplateBundleResponse> _bundles = new();
        private readonly Dictionary<string, (HttpStatusCode Status, string Body, string ContentType)> _renders = new();

        public List<HttpRequestMessage> Requests { get; } = new();

        /// <summary>Simulates the API being unreachable (network failure) or answering with an error.</summary>
        public bool Down { get; set; }
        public HttpStatusCode? FailWith { get; set; }
        public List<string> Bodies { get; } = new();

        public FakeApi WithBundle(string id, string outputType, params TemplateBundleAlternative[] alternatives)
        {
            _bundles[id] = new TemplateBundleResponse
            {
                Id = id, Name = id, OutputType = outputType, UpdatedAt = DateTime.UtcNow,
                Alternatives = alternatives.ToList()
            };
            return this;
        }

        private readonly Dictionary<string, ModelApiDetail> _models = new();
        private readonly Dictionary<(HttpMethod, string), string> _fixed = new();

        public FakeApi WithResponse(HttpMethod method, string path, string json)
        {
            _fixed[(method, path)] = json;
            return this;
        }

        private readonly HashSet<(HttpMethod, string)> _noContent = new();

        public FakeApi WithNoContent(HttpMethod method, string path)
        {
            _noContent.Add((method, path));
            return this;
        }

        public FakeApi WithModel(string id, string name, params (string Name, string Json)[] examples)
        {
            _models[id] = new ModelApiDetail
            {
                Id = id, Name = name, Json = "{}",
                Examples = examples.Select(x => new ModelApiExample { Name = x.Name, Json = x.Json }).ToList()
            };
            return this;
        }

        public FakeApi OnRender(string id, HttpStatusCode status, string body, string contentType)
        {
            _renders[id] = (status, body, contentType);
            return this;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            if (Down) throw new HttpRequestException("No route to host");
            if (FailWith is { } status) return new HttpResponseMessage(status);
            if (request.Content != null)
                Bodies.Add(await request.Content.ReadAsStringAsync(ct));

            if (_noContent.Contains((request.Method, request.RequestUri!.AbsolutePath)))
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            if (_fixed.TryGetValue((request.Method, request.RequestUri!.AbsolutePath), out var fixedJson))
                return Json(fixedJson);
            var segments = request.RequestUri!.AbsolutePath.Trim('/').Split('/');
            // api/filterlists
            if (segments is ["api", "filterlists"])
                return Json("[]");
            // api/templates/{id}/bundle
            if (segments is ["api", "templates", var bundleId, "bundle"] && _bundles.TryGetValue(bundleId, out var bundle))
                return Json(JsonSerializer.Serialize(bundle));
            // api/templates/{id} (cache freshness check)
            if (segments is ["api", "templates", var detailId] && _bundles.TryGetValue(detailId, out var detail))
                return Json(JsonSerializer.Serialize(new { id = detail.Id, updatedAt = detail.UpdatedAt }));
            // api/models/{id}
            if (segments is ["api", "models", var modelId] && _models.TryGetValue(modelId, out var model))
                return Json(JsonSerializer.Serialize(model));
            // api/templates/{id}/render
            if (request.Method == HttpMethod.Post && segments is ["api", "templates", var renderId, "render"]
                && _renders.TryGetValue(renderId, out var render))
                return new HttpResponseMessage(render.Status)
                {
                    Content = new StringContent(render.Body, Encoding.UTF8, render.ContentType)
                };

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
    }
}
