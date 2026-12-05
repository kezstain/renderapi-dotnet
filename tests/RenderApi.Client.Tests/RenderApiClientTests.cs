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
    public async Task WordTemplates_UploadTheDocx()
    {
        var api = new FakeApi()
            .WithResponse(HttpMethod.Post, "/api/templates/word", """{"id":"w1","pdfSource":"word"}""")
            .WithResponse(HttpMethod.Put, "/api/templates/w1/word", """{"id":"w1","pdfSource":"word"}""");
        var client = CreateClient(api);

        var created = await client.CreateWordTemplateAsync(new CreateWordTemplateRequest
        {
            Name = "Invoice", DocxBytes = [0x50, 0x4B, 0x03, 0x04], DocxFileName = "invoice.docx", Publish = true
        });
        await client.ReplaceTemplateWordAsync("w1", [0x50, 0x4B, 0x03, 0x04], "v2.docx", alternativeId: 3);

        Assert.Equal("word", created.PdfSource);
        Assert.Contains("name=docx", api.Bodies[0]);
        Assert.Contains("filename=invoice.docx", api.Bodies[0]);
        Assert.Contains("wordprocessingml", api.Bodies[0]);
        Assert.DoesNotContain("name=jsonModel", api.Bodies[0]);
        Assert.Contains("filename=v2.docx", api.Bodies[1]);
        Assert.Contains(api.Requests, r => r.RequestUri!.PathAndQuery == "/api/templates/w1/word?alternative=3");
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

    // ── Which alternative rendered (RenderOutput.Variant) ────────────────────

    [Fact]
    public async Task RenderWithVariantAsync_Local_ReportsTheChosenAlternativeAndItsVersion()
    {
        var vip = Alt("VIP", 1, ".Tier='VIP'", "Welcome back, {{Name}}");
        vip.VersionId = 12;
        var api = new FakeApi().WithBundle("tpl1", "Text", Alt("Default", 0, null, "Hi {{Name}}"), vip);
        var client = CreateClient(api);

        var output = await client.RenderWithVariantAsync("tpl1", """{"Name":"Jane","Tier":"VIP"}""");

        Assert.Equal("Welcome back, Jane", output.Value);
        Assert.Equal("VIP", output.Variant!.AlternativeName);
        Assert.False(output.Variant.IsDefault);
        Assert.Equal("12", output.Variant.Version);
    }

    [Fact]
    public async Task RenderWithVariantAsync_Local_Draft_ReportsDraft()
    {
        var api = new FakeApi().WithBundle("tpl1", "Text", Alt("Default", 0, null, "Hi"));
        var client = CreateClient(api, o => o.UseDraft = true);

        var output = await client.RenderWithVariantAsync("tpl1", "{}");

        Assert.True(output.Variant!.IsDefault);
        Assert.Equal("draft", output.Variant.Version);
    }

    [Fact]
    public async Task EvaluateWithVariantAsync_Local_NoMatch_ReportsTheDefault()
    {
        var api = new FakeApi().WithBundle("bool1", "Boolean",
            Alt("Everyone else", 0, null, null),
            Alt("Adults", 1, ".Age>=18", null));
        var client = CreateClient(api);

        var child = await client.EvaluateWithVariantAsync("bool1", """{"Age":12}""");
        var adult = await client.EvaluateWithVariantAsync("bool1", """{"Age":30}""");

        Assert.False(child.Value.Result);
        Assert.Equal("Everyone else", child.Variant!.AlternativeName);
        Assert.True(child.Variant.IsDefault);
        Assert.Equal("Adults", adult.Variant!.AlternativeName);
    }

    [Fact]
    public async Task RenderWithVariantAsync_Server_ReadsTheResponseHeaders()
    {
        var api = new FakeApi().OnRender("tpl1", HttpStatusCode.OK, "Hello", "text/plain",
            ("X-RenderApi-Alternative", "Premium%20Customer"),
            ("X-RenderApi-Alternative-Default", "false"),
            ("X-RenderApi-Version", "42"));
        var client = CreateClient(api, o => o.RenderLocally = false);

        var output = await client.RenderWithVariantAsync("tpl1", "{}");

        Assert.Equal("Hello", output.Value);
        Assert.Equal("Premium Customer", output.Variant!.AlternativeName);   // decoded
        Assert.False(output.Variant.IsDefault);
        Assert.Equal("42", output.Variant.Version);
    }

    [Fact]
    public async Task RenderWithVariantAsync_Server_WithoutHeaders_HasNoVariant()
    {
        var api = new FakeApi().OnRender("tpl1", HttpStatusCode.OK, "Hello", "text/plain");
        var client = CreateClient(api, o => o.RenderLocally = false);

        var output = await client.RenderWithVariantAsync("tpl1", "{}");

        Assert.Equal("Hello", output.Value);
        Assert.Null(output.Variant);
    }

    [Fact]
    public async Task RenderPdfWithVariantAsync_ReadsTheResponseHeaders()
    {
        var api = new FakeApi().OnRender("pdf1", HttpStatusCode.OK, "%PDF-1.7", "application/pdf",
            ("X-RenderApi-Alternative", "Default"),
            ("X-RenderApi-Alternative-Default", "true"),
            ("X-RenderApi-Version", "7"));
        var client = CreateClient(api);

        var output = await client.RenderPdfWithVariantAsync("pdf1", "{}", new PdfRenderOptions { VersionId = 7 });

        Assert.Equal("%PDF-1.7", Encoding.ASCII.GetString(output.Value));
        Assert.True(output.Variant!.IsDefault);
        Assert.Equal("7", output.Variant.Version);
        Assert.Equal("?version=7", api.Requests.Single().RequestUri!.Query);
    }

    [Fact]
    public async Task WithVariant_InterfaceDefaults_WrapThePlainMethods()
    {
        IRenderApiClient fake = new MinimalFake();

        var text = await fake.RenderWithVariantAsync("t", "{}");
        var decision = await fake.EvaluateWithVariantAsync("t", "{}");

        Assert.Equal("text", text.Value);
        Assert.Null(text.Variant);
        Assert.True(decision.Value.Result);
    }

    /// <summary>An implementation written before 1.6.0: only the members that have no default body.</summary>
    private sealed class MinimalFake : IRenderApiClient
    {
        public Task<string> RenderAsync(string templateId, string jsonData, CancellationToken ct = default) => Task.FromResult("text");
        public Task<byte[]> RenderPdfAsync(string templateId, string jsonData, CancellationToken ct = default) => Task.FromResult(Array.Empty<byte>());
        public Task<BooleanRenderResult> EvaluateAsync(string templateId, string jsonData, CancellationToken ct = default) =>
            Task.FromResult(new BooleanRenderResult { Result = true });
        public Task<List<TemplateApiListItem>> ListTemplatesAsync(CancellationToken ct = default) => throw new NotImplementedException();
        public Task<TemplateBundleResponse> GetTemplateBundleAsync(string templateId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<List<ModelApiListItem>> ListModelsAsync(CancellationToken ct = default) => throw new NotImplementedException();
        public Task<ModelApiDetail> GetModelAsync(string modelId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<List<SkinApiItem>> ListSkinsAsync(CancellationToken ct = default) => throw new NotImplementedException();
        public Task<List<PdfFormFieldApiItem>> GetPdfFormFieldsAsync(byte[] pdfBytes, string fileName = "form.pdf", CancellationToken ct = default) => throw new NotImplementedException();
        public Task<byte[]> RenderPdfExpressAsync(byte[] pdfBytes, string jsonModel, IEnumerable<PdfFieldMappingSnapshot>? mappings = null, string fileName = "form.pdf", CancellationToken ct = default) => throw new NotImplementedException();
        public Task<byte[]> RenderPdfExpressCombinedAsync(IEnumerable<ExpressRenderItem> items, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<EmbedSessionResponse> CreateEmbedSessionAsync(EmbedSessionRequest request, CancellationToken ct = default) => throw new NotImplementedException();
        public void InvalidateCache(string? templateId = null) { }
    }

    // ── A/B split (local, same rules as the server) ──────────────────────────

    [Fact]
    public async Task RenderAsync_Local_SplitsEveryoneTargetingDidntClaim()
    {
        var b = Alt("B", 2, null, "B for {{CustomerId}}");
        b.Share = 100;
        var api = new FakeApi().WithBundle("tpl1", "Text",
            Alt("Default", 0, null, "Default"),
            Alt("VIP", 1, ".Tier='VIP'", "VIP"),
            b);
        api.Bundle("tpl1").SplitBy = ".CustomerId";
        var client = CreateClient(api);

        Assert.Equal("VIP", await client.RenderAsync("tpl1", """{"Tier":"VIP","CustomerId":"c1"}"""));   // targeting first
        Assert.Equal("B for c1", await client.RenderAsync("tpl1", """{"CustomerId":"c1"}"""));         // then the split
        Assert.Equal("Default", await client.RenderAsync("tpl1", """{"Name":"no id"}"""));              // no id: default
    }

    [Fact]
    public async Task EvaluateAsync_Local_ShareIsAGradualRollout()
    {
        var rollout = Alt("New checkout", 1, null, null);
        rollout.Share = 30;
        var api = new FakeApi().WithBundle("bool1", "Boolean", Alt("Default", 0, null, null), rollout);
        api.Bundle("bool1").SplitBy = ".UserId";
        var client = CreateClient(api);

        var yes = 0;
        for (var i = 0; i < 2_000; i++)
            if ((await client.EvaluateAsync("bool1", $$"""{"UserId":"u{{i}}"}""")).Result) yes++;

        Assert.InRange(yes, 500, 700);   // about 30%
        Assert.False((await client.EvaluateAsync("bool1", "{}")).Result);   // nobody to split: false
    }

    // ── Template management: create / update (text, boolean, PDF designed in HTML) ──

    [Fact]
    public async Task CreateTemplateAsync_PostsTheRequestIncludingAZeroMargin()
    {
        var api = new FakeApi().WithResponse(HttpMethod.Post, "/api/templates",
            """{"id":"newHtml","name":"Invoice","outputType":"Pdf","pdfSource":"html","pageSetup":{"paper":"Letter","marginTop":0}}""");
        var client = CreateClient(api);

        var created = await client.CreateTemplateAsync(new CreateTemplateRequest
        {
            Name = "Invoice", Type = "pdf", Source = "html", Content = "<h1>{{InvoiceId}}</h1>",
            PageSetup = new TemplatePageSetup { Paper = "Letter", MarginTop = 0, Footer = "Page {page} of {pages}" }
        });

        Assert.Equal("html", created.PdfSource);
        Assert.Equal("Letter", created.PageSetup!.Paper);
        var body = JsonDocument.Parse(api.Bodies.Single()).RootElement;
        Assert.Equal("html", body.GetProperty("source").GetString());
        Assert.Equal(0, body.GetProperty("pageSetup").GetProperty("marginTop").GetDouble());   // sent, not dropped as a default
        Assert.Equal("Page {page} of {pages}", body.GetProperty("pageSetup").GetProperty("footer").GetString());
    }

    [Fact]
    public async Task UpdateTemplateAsync_PutsOnlyWhatChanges()
    {
        var api = new FakeApi().WithResponse(HttpMethod.Put, "/api/templates/tpl1", """{"id":"tpl1","name":"Invoice"}""");
        var client = CreateClient(api);

        await client.UpdateTemplateAsync("tpl1", new UpdateTemplateRequest { Content = "<p>new</p>" });

        var body = JsonDocument.Parse(api.Bodies.Single()).RootElement;
        Assert.Equal("<p>new</p>", body.GetProperty("content").GetString());
        Assert.False(body.TryGetProperty("pageSetup", out _));   // left out: the server keeps the stored setup
        Assert.False(body.TryGetProperty("name", out _));
    }

    [Fact]
    public async Task StrictPdfRenders_AskTheServerToCheckTheData()
    {
        var api = new FakeApi().WithResponse(HttpMethod.Post, "/api/templates/t1/render", "%PDF-1.7");
        await CreateClient(api).RenderPdfWithVariantAsync("t1", "{}", new PdfRenderOptions { Strict = true, VersionId = 7 });
        Assert.Equal("?version=7&strict=true", api.Requests.Single().RequestUri!.Query);
    }

    [Fact]
    public async Task HtmlPdfEmbedSessions_AskForAPdfDesignedInHtml()
    {
        var api = new FakeApi().WithResponse(HttpMethod.Post, "/api/embed-sessions",
            """{"embedUrl":"https://x/embed/ret_1","templateId":"t9","createdTemplate":true,"origin":"https://app.test"}""");

        await CreateClient(api).CreateEmbedSessionAsync(new EmbedSessionRequest
        {
            WidgetId = "wid_1", Actor = "jane", Name = "Quote", JsonModel = "{}", Type = EmbedTemplateType.HtmlPdf
        });

        var body = api.Bodies.Single();
        Assert.Contains("name=type", body);
        Assert.Contains("pdf", body);
        Assert.Contains("name=source", body);
        Assert.Contains("html", body);
    }

    [Fact]
    public async Task TemplateSchema_IsTheJsonSchemaText()
    {
        var api = new FakeApi().WithResponse(HttpMethod.Get, "/api/templates/t1/schema", """{"type":"object","required":["Name"]}""");
        var schema = await CreateClient(api).GetTemplateSchemaAsync("t1", draft: true);
        Assert.Equal("?draft=true", api.Requests.Single().RequestUri!.Query);
        Assert.Contains("\"required\"", schema);
    }

    // ── Usage per alternative ────────────────────────────────────────────────

    [Fact]
    public async Task TemplateUsage_AsksForTheRange_AndReadsEachAlternativesShare()
    {
        var api = new FakeApi().WithResponse(HttpMethod.Get, "/api/usage/templates",
            """{"from":"2026-11-01T00:00:00","to":"2026-11-30T00:00:00","templates":[{"id":"t1","name":"Welcome","outputType":"Text","renders":4,"alternatives":[{"name":"B","renders":3,"api":3,"client":0,"percent":75.0},{"name":"Default","renders":1,"api":0,"client":1,"percent":25.0}]}]}""");

        var report = await CreateClient(api).GetTemplateUsageAsync("t1", new DateTime(2026, 11, 1), new DateTime(2026, 11, 30));

        Assert.Equal("?templateId=t1&from=2026-11-01&to=2026-11-30", api.Requests.Single().RequestUri!.Query);
        var template = Assert.Single(report.Templates);
        Assert.Equal(["B", "Default"], template.Alternatives.Select(a => a.Name));
        Assert.Equal(75.0m, template.Alternatives[0].Percent);
        Assert.Equal(1, template.Alternatives[1].Client);
    }

    // ── Filter list management ───────────────────────────────────────────────

    [Fact]
    public async Task ChangingAFilterList_PostsTheChange_AndLocalRendersSeeItAtOnce()
    {
        var api = new FakeApi()
            .WithBundle("t1", "Text", Alt("Default", 0, null, "standard"), Alt("Vip", 1, ".Email @= 'VIP'", "vip"))
            .WithResponse(HttpMethod.Post, "/api/filterlists/l1/items", """{"id":"l1","name":"VIP","items":["ann@x.com"]}""");
        api.ListsJson = """[{"id":"l1","name":"VIP","items":[]}]""";
        var client = CreateClient(api);

        Assert.Equal("standard", await client.RenderAsync("t1", """{"Email":"ann@x.com"}"""));

        api.ListsJson = """[{"id":"l1","name":"VIP","items":["ann@x.com"]}]""";
        var saved = await client.ChangeFilterListItemsAsync("l1", new ChangeFilterListItemsRequest { Add = ["ann@x.com"] });

        Assert.Equal(["ann@x.com"], saved.Items);
        var body = JsonDocument.Parse(api.Bodies.Single()).RootElement;
        Assert.Equal("ann@x.com", body.GetProperty("add")[0].GetString());
        Assert.False(body.TryGetProperty("remove", out _));
        // The cached lists were dropped, so this render fetched them again rather than waiting 5 minutes
        Assert.Equal("vip", await client.RenderAsync("t1", """{"Email":"ann@x.com"}"""));
    }

    [Fact]
    public async Task FilterLists_AreListedWithTheirIds()
    {
        var api = new FakeApi { ListsJson = """[{"id":"l1","name":"VIP","items":["a"]}]""" };
        var lists = await CreateClient(api).ListFilterListsAsync();
        Assert.Equal("l1", lists.Single().Id);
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
        private readonly Dictionary<string, (HttpStatusCode Status, string Body, string ContentType, (string Name, string Value)[] Headers)> _renders = new();

        public List<HttpRequestMessage> Requests { get; } = new();

        /// <summary>Simulates the API being unreachable (network failure) or answering with an error.</summary>
        public bool Down { get; set; }
        public HttpStatusCode? FailWith { get; set; }
        public List<string> Bodies { get; } = new();

        /// <summary>What GET /api/filterlists answers.</summary>
        public string ListsJson { get; set; } = "[]";

        public TemplateBundleResponse Bundle(string id) => _bundles[id];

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

        public FakeApi OnRender(string id, HttpStatusCode status, string body, string contentType,
            params (string Name, string Value)[] headers)
        {
            _renders[id] = (status, body, contentType, headers);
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
            if (segments is ["api", "filterlists"] && request.Method == HttpMethod.Get)
                return Json(ListsJson);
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
            {
                var response = new HttpResponseMessage(render.Status)
                {
                    Content = new StringContent(render.Body, Encoding.UTF8, render.ContentType)
                };
                foreach (var (name, value) in render.Headers)
                    response.Headers.Add(name, value);
                return response;
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
    }
}
