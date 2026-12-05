using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Options;
using RenderApi.Core.Models;
using RenderApi.Core.Services;

namespace RenderApi.Client;

internal sealed class RenderApiClient : IRenderApiClient
{
    private readonly IHttpClientFactory _httpFactory;
    private readonly RenderApiClientOptions _options;
    private readonly IRenderService _renderService;
    private readonly IFilterExpressionEvaluator _filterEvaluator;
    private readonly UsageCollector _usageCollector;
    private readonly TemplateCache _cache = new();

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    /// <summary>
    /// For request bodies with optional parts: leaves out unset values — a ready-made PDF item's
    /// empty <see cref="CombinedRenderItem.Data"/> can't be serialized at all.
    /// </summary>
    private static readonly JsonSerializerOptions RequestJsonOpts = new(JsonOpts)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault
    };

    public RenderApiClient(
        IHttpClientFactory httpFactory,
        IOptions<RenderApiClientOptions> options,
        IRenderService renderService,
        IFilterExpressionEvaluator filterEvaluator,
        UsageCollector usageCollector)
    {
        _httpFactory = httpFactory;
        _options = options.Value;
        _renderService = renderService;
        _filterEvaluator = filterEvaluator;
        _usageCollector = usageCollector;
    }

    public async Task<string> RenderAsync(string templateId, string jsonData, CancellationToken ct = default) =>
        (await RenderWithVariantAsync(templateId, jsonData, ct)).Value;

    public async Task<RenderOutput<string>> RenderWithVariantAsync(string templateId, string jsonData, CancellationToken ct = default)
    {
        if (!_options.RenderLocally)
        {
            using var response = await PostRenderAsync(templateId, jsonData, ct);
            return new RenderOutput<string>(await response.Content.ReadAsStringAsync(ct), ReadVariant(response));
        }

        var bundle = await GetOrFetchBundleAsync(templateId, ct);
        var filterLists = await GetOrFetchFilterListsAsync(ct);
        var listsLookup = BuildListsLookup(filterLists);

        var alt = SelectAlternative(bundle, jsonData, listsLookup);
        if (alt == null || string.IsNullOrWhiteSpace(alt.Content))
            throw new RenderApiClientException($"No matching alternative with content found for template '{templateId}'.");

        _usageCollector.Record(templateId, alt.Name, bundle.OutputType);

        var text = string.IsNullOrEmpty(alt.SkinContent)
            ? _renderService.RenderText(alt.Content, jsonData)
            : _renderService.RenderWithSkin(alt.Content, alt.SkinContent, jsonData);
        return new RenderOutput<string>(text, LocalVariant(alt));
    }

    public async Task<byte[]> RenderPdfAsync(string templateId, string jsonData, CancellationToken ct = default) =>
        (await RenderPdfCoreAsync(templateId, jsonData, null, ct)).Value;

    public async Task<byte[]> RenderPdfAsync(string templateId, string jsonData, PdfWatermark watermark, CancellationToken ct = default) =>
        (await RenderPdfCoreAsync(templateId, jsonData, watermark ?? throw new ArgumentNullException(nameof(watermark)), ct)).Value;

    public async Task<byte[]> RenderPdfAsync(string templateId, string jsonData, PdfRenderOptions options, CancellationToken ct = default)
    {
        if (options == null) throw new ArgumentNullException(nameof(options));
        return (await RenderPdfCoreAsync(templateId, jsonData, options.Watermark, ct, options.VersionId)).Value;
    }

    public Task<RenderOutput<byte[]>> RenderPdfWithVariantAsync(string templateId, string jsonData, PdfRenderOptions? options = null,
        CancellationToken ct = default) =>
        RenderPdfCoreAsync(templateId, jsonData, options?.Watermark, ct, options?.VersionId, options?.Strict ?? false);

    private async Task<RenderOutput<byte[]>> RenderPdfCoreAsync(string templateId, string jsonData, PdfWatermark? watermark, CancellationToken ct,
        int? versionId = null, bool strict = false)
    {
        // PDFs always render on the server.
        var query = WatermarkQuery(watermark);
        if (versionId is int v)
            query += (query.Length == 0 ? "?" : "&") + "version=" + v.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (strict)
            query += (query.Length == 0 ? "?" : "&") + "strict=true";

        using var http = CreateClient();
        using var content = new StringContent(jsonData, System.Text.Encoding.UTF8, "application/json");
        using var response = await http.PostAsync(
            $"{_options.BaseUrl}/api/templates/{Uri.EscapeDataString(templateId)}/render{query}", content, ct);

        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(ct);
            throw new RenderApiClientException(
                $"PDF render API call failed ({(int)response.StatusCode}): {errorBody}", (int)response.StatusCode);
        }

        return new RenderOutput<byte[]>(await response.Content.ReadAsByteArrayAsync(ct), ReadVariant(response));
    }

    public async Task<BooleanRenderResult> EvaluateAsync(string templateId, string jsonData, CancellationToken ct = default) =>
        (await EvaluateWithVariantAsync(templateId, jsonData, ct)).Value;

    public async Task<RenderOutput<BooleanRenderResult>> EvaluateWithVariantAsync(string templateId, string jsonData, CancellationToken ct = default)
    {
        if (!_options.RenderLocally)
        {
            using var response = await PostRenderAsync(templateId, jsonData, ct);
            var json = await response.Content.ReadAsStringAsync(ct);
            var parsed = JsonSerializer.Deserialize<BooleanRenderResult>(json, JsonOpts)
                ?? throw new RenderApiClientException("Empty boolean render response.");
            return new RenderOutput<BooleanRenderResult>(parsed, ReadVariant(response));
        }

        var bundle = await GetOrFetchBundleAsync(templateId, ct);
        var filterLists = await GetOrFetchFilterListsAsync(ct);
        var listsLookup = BuildListsLookup(filterLists);

        // A decision without a published default answers false, so no first-alternative fallback here
        var chosen = SelectAlternative(bundle, jsonData, listsLookup, fallbackToFirst: false);
        if (chosen != null && chosen.SortOrder != 0)
        {
            _usageCollector.Record(templateId, chosen.Name, bundle.OutputType);
            return new RenderOutput<BooleanRenderResult>(
                new BooleanRenderResult { Result = true, MatchedRule = chosen.Name }, LocalVariant(chosen));
        }

        _usageCollector.Record(templateId, "Default", bundle.OutputType);
        return new RenderOutput<BooleanRenderResult>(
            new BooleanRenderResult { Result = false, MatchedRule = null },
            chosen == null ? null : LocalVariant(chosen));
    }

    // ── Which alternative rendered ───────────────────────────────────────────

    private const string AlternativeHeader = "X-RenderApi-Alternative";
    private const string DefaultHeader = "X-RenderApi-Alternative-Default";
    private const string VersionHeader = "X-RenderApi-Version";

    /// <summary>The variant from a render response's headers; null from a server that doesn't send them.</summary>
    private static RenderVariant? ReadVariant(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues(AlternativeHeader, out var names)) return null;
        var variant = new RenderVariant { AlternativeName = Uri.UnescapeDataString(names.First()) };
        if (response.Headers.TryGetValues(DefaultHeader, out var isDefault))
            variant.IsDefault = string.Equals(isDefault.First(), "true", StringComparison.OrdinalIgnoreCase);
        if (response.Headers.TryGetValues(VersionHeader, out var version))
            variant.Version = version.First();
        return variant;
    }

    /// <summary>The variant of a local render, from the cached bundle.</summary>
    private RenderVariant LocalVariant(TemplateBundleAlternative alt) => new()
    {
        AlternativeName = alt.Name,
        IsDefault = alt.IsDefault || alt.SortOrder == 0,
        Version = _options.UseDraft ? "draft" : alt.VersionId?.ToString(System.Globalization.CultureInfo.InvariantCulture)
    };

    public async Task<List<TemplateApiListItem>> ListTemplatesAsync(CancellationToken ct = default)
    {
        using var client = CreateClient();
        var response = await client.GetAsync($"{_options.BaseUrl}/api/templates", ct);
        await EnsureSuccessAsync(response);

        var json = await response.Content.ReadAsStringAsync(ct);
        return JsonSerializer.Deserialize<List<TemplateApiListItem>>(json, JsonOpts)
            ?? new List<TemplateApiListItem>();
    }

    public async Task<TemplateBundleResponse> GetTemplateBundleAsync(string templateId, CancellationToken ct = default)
    {
        return await GetOrFetchBundleAsync(templateId, ct);
    }

    public async Task<List<ModelApiListItem>> ListModelsAsync(CancellationToken ct = default)
    {
        using var client = CreateClient();
        var response = await client.GetAsync($"{_options.BaseUrl}/api/models", ct);
        await EnsureSuccessAsync(response);
        var json = await response.Content.ReadAsStringAsync(ct);
        return JsonSerializer.Deserialize<List<ModelApiListItem>>(json, JsonOpts) ?? new List<ModelApiListItem>();
    }

    public Task<List<SkinApiItem>> ListSkinsAsync(CancellationToken ct = default) => ListSkinsAsync(false, ct);

    public async Task<List<SkinApiItem>> ListSkinsAsync(bool includeUnpublished, CancellationToken ct = default) =>
        await SendAsync<List<SkinApiItem>>(HttpMethod.Get,
            includeUnpublished ? "/api/skins?includeUnpublished=true" : "/api/skins", null, ct) ?? new List<SkinApiItem>();

    public async Task<SkinApiDetail> GetSkinAsync(string skinId, CancellationToken ct = default) =>
        (await SendAsync<SkinApiDetail>(HttpMethod.Get, $"/api/skins/{Uri.EscapeDataString(skinId)}", null, ct))!;

    public async Task<TemplateApiDetail> CreateTemplateAsync(CreateTemplateRequest request, CancellationToken ct = default) =>
        (await SendAsync<TemplateApiDetail>(HttpMethod.Post, "/api/templates", request ?? throw new ArgumentNullException(nameof(request)), ct))!;

    public async Task<TemplateApiDetail> UpdateTemplateAsync(string templateId, UpdateTemplateRequest request, CancellationToken ct = default) =>
        (await SendAsync<TemplateApiDetail>(HttpMethod.Put, $"/api/templates/{Uri.EscapeDataString(templateId)}",
            request ?? throw new ArgumentNullException(nameof(request)), ct))!;

    public async Task<SkinApiDetail> CreateSkinAsync(CreateSkinRequest request, CancellationToken ct = default) =>
        (await SendAsync<SkinApiDetail>(HttpMethod.Post, "/api/skins", request, ct))!;

    public async Task<SkinApiDetail> UpdateSkinAsync(string skinId, UpdateSkinRequest request, CancellationToken ct = default) =>
        (await SendAsync<SkinApiDetail>(HttpMethod.Put, $"/api/skins/{Uri.EscapeDataString(skinId)}", request, ct))!;

    public async Task<SkinApiDetail> PublishSkinAsync(string skinId, CancellationToken ct = default) =>
        (await SendAsync<SkinApiDetail>(HttpMethod.Post, $"/api/skins/{Uri.EscapeDataString(skinId)}/publish", null, ct))!;

    public async Task<SkinApiDetail> UnpublishSkinAsync(string skinId, bool force = false, CancellationToken ct = default) =>
        (await SendAsync<SkinApiDetail>(HttpMethod.Post,
            $"/api/skins/{Uri.EscapeDataString(skinId)}/unpublish{(force ? "?force=true" : "")}", null, ct))!;

    public async Task<SkinApiDetail> RevertSkinAsync(string skinId, int versionId, CancellationToken ct = default) =>
        (await SendAsync<SkinApiDetail>(HttpMethod.Post, $"/api/skins/{Uri.EscapeDataString(skinId)}/revert",
            new { versionId }, ct))!;

    public Task DeleteSkinAsync(string skinId, CancellationToken ct = default) =>
        SendAsync<object>(HttpMethod.Delete, $"/api/skins/{Uri.EscapeDataString(skinId)}", null, ct);

    public async Task<TemplateApiDetail> AssignSkinAsync(string templateId, AssignSkinRequest request, CancellationToken ct = default) =>
        (await SendAsync<TemplateApiDetail>(HttpMethod.Put, $"/api/templates/{Uri.EscapeDataString(templateId)}/skin",
            new { skinId = request.SkinId ?? "", request.AlternativeId, request.AllAlternatives }, ct))!;

    public async Task<TemplateApiDetail> GetTemplateAsync(string templateId, CancellationToken ct = default) =>
        (await SendAsync<TemplateApiDetail>(HttpMethod.Get, $"/api/templates/{Uri.EscapeDataString(templateId)}", null, ct))!;

    public async Task<List<TemplateApiVersion>> ListTemplateVersionsAsync(string templateId, CancellationToken ct = default) =>
        await SendAsync<List<TemplateApiVersion>>(HttpMethod.Get, $"/api/templates/{Uri.EscapeDataString(templateId)}/versions", null, ct)
        ?? new List<TemplateApiVersion>();

    public async Task<string> GetTemplateSchemaAsync(string templateId, bool draft = false, int? versionId = null, CancellationToken ct = default) =>
        (await SendAsync<JsonElement>(HttpMethod.Get,
            $"/api/templates/{Uri.EscapeDataString(templateId)}/schema{(draft ? "?draft=true" : Query(("version", versionId)))}", null, ct)).GetRawText();

    public async Task<TemplateLayoutResponse> GetTemplateLayoutAsync(string templateId, int? alternativeId = null, int? versionId = null,
        CancellationToken ct = default) =>
        (await SendAsync<TemplateLayoutResponse>(HttpMethod.Get,
            $"/api/templates/{Uri.EscapeDataString(templateId)}/layout{Query(("alternative", alternativeId), ("version", versionId))}", null, ct))!;

    public async Task<TemplateLayoutResponse> SetTemplateLayoutAsync(string templateId, TemplateLayout layout, int? alternativeId = null,
        CancellationToken ct = default) =>
        (await SendAsync<TemplateLayoutResponse>(HttpMethod.Put,
            $"/api/templates/{Uri.EscapeDataString(templateId)}/layout{Query(("alternative", alternativeId))}",
            layout ?? throw new ArgumentNullException(nameof(layout)), ct, JsonOpts))!;

    public async Task<TemplateLayoutResponse> CreatePdfTemplateAsync(CreatePdfTemplateRequest request, CancellationToken ct = default)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(request.Name), "name");
        form.Add(PdfPart(request.PdfBytes), "pdf", request.PdfFileName);
        if (request.JsonModel != null) form.Add(new StringContent(request.JsonModel), "jsonModel");
        if (request.Layout != null) form.Add(new StringContent(JsonSerializer.Serialize(request.Layout, JsonOpts)), "layout");
        if (request.Publish) form.Add(new StringContent("true"), "publish");
        return (await SendContentAsync<TemplateLayoutResponse>(HttpMethod.Post, "/api/templates/pdf", form, ct))!;
    }

    public async Task<TemplateLayoutResponse> ReplaceTemplatePdfAsync(string templateId, byte[] pdfBytes, string fileName = "template.pdf",
        int? alternativeId = null, CancellationToken ct = default)
    {
        using var form = new MultipartFormDataContent();
        form.Add(PdfPart(pdfBytes ?? throw new ArgumentNullException(nameof(pdfBytes))), "pdf", fileName);
        return (await SendContentAsync<TemplateLayoutResponse>(HttpMethod.Put,
            $"/api/templates/{Uri.EscapeDataString(templateId)}/pdf{Query(("alternative", alternativeId))}", form, ct))!;
    }

    public async Task<TemplateApiDetail> CreateWordTemplateAsync(CreateWordTemplateRequest request, CancellationToken ct = default)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(request.Name), "name");
        form.Add(DocxPart(request.DocxBytes), "docx", request.DocxFileName);
        if (request.JsonModel != null) form.Add(new StringContent(request.JsonModel), "jsonModel");
        if (request.Publish) form.Add(new StringContent("true"), "publish");
        return (await SendContentAsync<TemplateApiDetail>(HttpMethod.Post, "/api/templates/word", form, ct))!;
    }

    public async Task<TemplateApiDetail> ReplaceTemplateWordAsync(string templateId, byte[] docxBytes, string fileName = "template.docx",
        int? alternativeId = null, CancellationToken ct = default)
    {
        using var form = new MultipartFormDataContent();
        form.Add(DocxPart(docxBytes ?? throw new ArgumentNullException(nameof(docxBytes))), "docx", fileName);
        return (await SendContentAsync<TemplateApiDetail>(HttpMethod.Put,
            $"/api/templates/{Uri.EscapeDataString(templateId)}/word{Query(("alternative", alternativeId))}", form, ct))!;
    }

    private static ByteArrayContent DocxPart(byte[] docxBytes)
    {
        var part = new ByteArrayContent(docxBytes ?? throw new ArgumentNullException(nameof(docxBytes)));
        part.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.wordprocessingml.document");
        return part;
    }

    public async Task<TemplateApiDetail> PublishTemplateAsync(string templateId, CancellationToken ct = default) =>
        (await SendAsync<TemplateApiDetail>(HttpMethod.Post, $"/api/templates/{Uri.EscapeDataString(templateId)}/publish", null, ct))!;

    public async Task<TemplateApiDetail> UnpublishTemplateAsync(string templateId, CancellationToken ct = default) =>
        (await SendAsync<TemplateApiDetail>(HttpMethod.Post, $"/api/templates/{Uri.EscapeDataString(templateId)}/unpublish", null, ct))!;

    public Task DeleteTemplateAsync(string templateId, CancellationToken ct = default) =>
        SendAsync<object>(HttpMethod.Delete, $"/api/templates/{Uri.EscapeDataString(templateId)}", null, ct);

    public async Task<TemplateUsageReport> GetTemplateUsageAsync(string? templateId = null, DateTime? from = null, DateTime? to = null, CancellationToken ct = default)
    {
        var query = new List<string>();
        if (!string.IsNullOrWhiteSpace(templateId)) query.Add("templateId=" + Uri.EscapeDataString(templateId));
        if (from is { } f) query.Add("from=" + f.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        if (to is { } t) query.Add("to=" + t.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        var path = "/api/usage/templates" + (query.Count > 0 ? "?" + string.Join("&", query) : "");
        return (await SendAsync<TemplateUsageReport>(HttpMethod.Get, path, null, ct))!;
    }

    public async Task<List<FilterListApiItem>> ListFilterListsAsync(CancellationToken ct = default) =>
        await SendAsync<List<FilterListApiItem>>(HttpMethod.Get, "/api/filterlists", null, ct) ?? new List<FilterListApiItem>();

    public async Task<FilterListApiItem> GetFilterListAsync(string listId, CancellationToken ct = default) =>
        (await SendAsync<FilterListApiItem>(HttpMethod.Get, $"/api/filterlists/{Uri.EscapeDataString(listId)}", null, ct))!;

    // Changing a list drops the cached lists, so this client's local renders see the change at once

    public async Task<FilterListApiItem> CreateFilterListAsync(CreateFilterListRequest request, CancellationToken ct = default) =>
        ListsChanged((await SendAsync<FilterListApiItem>(HttpMethod.Post, "/api/filterlists",
            request ?? throw new ArgumentNullException(nameof(request)), ct))!);

    public async Task<FilterListApiItem> UpdateFilterListAsync(string listId, UpdateFilterListRequest request, CancellationToken ct = default) =>
        ListsChanged((await SendAsync<FilterListApiItem>(HttpMethod.Put, $"/api/filterlists/{Uri.EscapeDataString(listId)}",
            request ?? throw new ArgumentNullException(nameof(request)), ct))!);

    public async Task<FilterListApiItem> ChangeFilterListItemsAsync(string listId, ChangeFilterListItemsRequest request, CancellationToken ct = default) =>
        ListsChanged((await SendAsync<FilterListApiItem>(HttpMethod.Post, $"/api/filterlists/{Uri.EscapeDataString(listId)}/items",
            request ?? throw new ArgumentNullException(nameof(request)), ct))!);

    public async Task DeleteFilterListAsync(string listId, CancellationToken ct = default)
    {
        await SendAsync<object>(HttpMethod.Delete, $"/api/filterlists/{Uri.EscapeDataString(listId)}", null, ct);
        _cache.InvalidateFilterLists();
    }

    private T ListsChanged<T>(T result)
    {
        _cache.InvalidateFilterLists();
        return result;
    }

    private static ByteArrayContent PdfPart(byte[] pdfBytes)
    {
        var part = new ByteArrayContent(pdfBytes);
        part.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        return part;
    }

    /// <summary>"?a=1&amp;b=2" from the parameters that have a value ("" when none do).</summary>
    private static string Query(params (string Name, int? Value)[] parameters)
    {
        var parts = parameters.Where(p => p.Value.HasValue)
            .Select(p => p.Name + "=" + p.Value!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList();
        return parts.Count == 0 ? "" : "?" + string.Join("&", parts);
    }

    /// <summary>
    /// A JSON request (body optional) whose JSON response is read as <typeparamref name="T"/> (null for no content).
    /// <paramref name="bodyOptions"/>: how to write the body (default: leave out unset values).
    /// </summary>
    private Task<T?> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct,
        JsonSerializerOptions? bodyOptions = null) =>
        SendContentAsync<T>(method, path,
            body == null ? null : new StringContent(JsonSerializer.Serialize(body, bodyOptions ?? RequestJsonOpts),
                System.Text.Encoding.UTF8, "application/json"), ct);

    /// <summary>A request with <paramref name="content"/> (JSON, multipart or none) whose JSON response is read as <typeparamref name="T"/>.</summary>
    private async Task<T?> SendContentAsync<T>(HttpMethod method, string path, HttpContent? content, CancellationToken ct)
    {
        using var client = CreateClient();
        using var message = new HttpRequestMessage(method, $"{_options.BaseUrl}{path}");
        message.Content = content;
        var response = await client.SendAsync(message, ct);
        await EnsureSuccessAsync(response);
        if (response.StatusCode == System.Net.HttpStatusCode.NoContent) return default;
        var json = await response.Content.ReadAsStringAsync(ct);
        return json.Length == 0 ? default : JsonSerializer.Deserialize<T>(json, JsonOpts);
    }

    public async Task<List<PdfFormFieldApiItem>> GetPdfFormFieldsAsync(
        byte[] pdfBytes, string fileName = "form.pdf", CancellationToken ct = default)
    {
        using var form = new MultipartFormDataContent();
        var pdfContent = new ByteArrayContent(pdfBytes);
        pdfContent.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(pdfContent, "pdf", fileName);

        using var client = CreateClient();
        var response = await client.PostAsync($"{_options.BaseUrl}/api/render/express-fields", form, ct);
        await EnsureSuccessAsync(response);
        var json = await response.Content.ReadAsStringAsync(ct);
        return JsonSerializer.Deserialize<List<PdfFormFieldApiItem>>(json, JsonOpts) ?? new List<PdfFormFieldApiItem>();
    }

    public async Task<ModelApiDetail> GetModelAsync(string modelId, CancellationToken ct = default)
    {
        using var client = CreateClient();
        var response = await client.GetAsync($"{_options.BaseUrl}/api/models/{Uri.EscapeDataString(modelId)}", ct);
        await EnsureSuccessAsync(response);
        var json = await response.Content.ReadAsStringAsync(ct);
        return JsonSerializer.Deserialize<ModelApiDetail>(json, JsonOpts)
            ?? throw new RenderApiClientException("Empty model response.");
    }

    public Task<byte[]> RenderPdfExpressAsync(
        byte[] pdfBytes,
        string jsonModel,
        IEnumerable<PdfFieldMappingSnapshot>? mappings = null,
        string fileName = "form.pdf",
        CancellationToken ct = default) =>
        RenderPdfExpressCoreAsync(pdfBytes, jsonModel, null, mappings, fileName, ct);

    public Task<byte[]> RenderPdfExpressAsync(
        byte[] pdfBytes,
        string jsonModel,
        PdfWatermark watermark,
        IEnumerable<PdfFieldMappingSnapshot>? mappings = null,
        string fileName = "form.pdf",
        CancellationToken ct = default) =>
        RenderPdfExpressCoreAsync(pdfBytes, jsonModel, watermark ?? throw new ArgumentNullException(nameof(watermark)),
            mappings, fileName, ct);

    private async Task<byte[]> RenderPdfExpressCoreAsync(
        byte[] pdfBytes,
        string jsonModel,
        PdfWatermark? watermark,
        IEnumerable<PdfFieldMappingSnapshot>? mappings,
        string fileName,
        CancellationToken ct)
    {
        using var form = new MultipartFormDataContent();
        AppendExpressItem(form, pdfBytes, jsonModel, mappings, fileName,
            pdfFieldName: "pdf", modelFieldName: "model", mappingsFieldName: "mappings");
        AppendWatermark(form, watermark);

        using var client = CreateClient();
        var response = await client.PostAsync($"{_options.BaseUrl}/api/render/express", form, ct);
        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(ct);
            throw new RenderApiClientException(
                $"Express render failed ({(int)response.StatusCode}): {errorBody}",
                (int)response.StatusCode);
        }
        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    public Task<byte[]> RenderPdfExpressCombinedAsync(
        IEnumerable<ExpressRenderItem> items,
        CancellationToken ct = default) =>
        RenderPdfExpressCombinedCoreAsync(items, null, ct);

    public Task<byte[]> RenderPdfExpressCombinedAsync(
        IEnumerable<ExpressRenderItem> items,
        PdfWatermark watermark,
        CancellationToken ct = default) =>
        RenderPdfExpressCombinedCoreAsync(items, watermark ?? throw new ArgumentNullException(nameof(watermark)), ct);

    private async Task<byte[]> RenderPdfExpressCombinedCoreAsync(
        IEnumerable<ExpressRenderItem> items,
        PdfWatermark? watermark,
        CancellationToken ct)
    {
        var itemList = items?.ToList() ?? new List<ExpressRenderItem>();
        if (itemList.Count == 0)
            throw new RenderApiClientException("RenderPdfExpressCombinedAsync requires at least one item.");

        using var form = new MultipartFormDataContent();
        foreach (var item in itemList)
        {
            AppendExpressItem(form, item.PdfBytes, item.JsonModel, item.Mappings, item.FileName,
                pdfFieldName: "pdfs", modelFieldName: "models", mappingsFieldName: "mappings");
            // A slot per item, like mappings, so positions line up
            form.Add(new StringContent(item.Pages ?? string.Empty), "pages");
        }
        AppendWatermark(form, watermark);

        using var client = CreateClient();
        var response = await client.PostAsync($"{_options.BaseUrl}/api/render/express-combined", form, ct);
        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(ct);
            throw new RenderApiClientException(
                $"Express combined render failed ({(int)response.StatusCode}): {errorBody}",
                (int)response.StatusCode);
        }
        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    public async Task<byte[]> RenderPdfCombinedAsync(CombinedRenderRequest request, CancellationToken ct = default)
    {
        if (request?.Items == null || request.Items.Count == 0)
            throw new RenderApiClientException("RenderPdfCombinedAsync requires at least one item.");

        var json = JsonSerializer.Serialize(request, RequestJsonOpts);
        using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        using var client = CreateClient();
        using var response = await client.PostAsync($"{_options.BaseUrl}/api/templates/render-combined", content, ct);
        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(ct);
            throw new RenderApiClientException(
                $"Combined render failed ({(int)response.StatusCode}): {errorBody}",
                (int)response.StatusCode);
        }
        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    public async Task<EmbedSessionResponse> CreateEmbedSessionAsync(EmbedSessionRequest request, CancellationToken ct = default)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(request.WidgetId), "widgetId");
        form.Add(new StringContent(request.Actor), "actor");
        form.Add(new StringContent(request.AllowPublish ? "publish" : "edit"), "permission");
        if (request.Origin != null) form.Add(new StringContent(request.Origin), "origin");
        if (request.TemplateId != null) form.Add(new StringContent(request.TemplateId), "templateId");
        if (request.Name != null) form.Add(new StringContent(request.Name), "name");
        if (request.JsonModel != null) form.Add(new StringContent(request.JsonModel), "jsonModel");
        if (request.Type == EmbedTemplateType.Text && request.TemplateId == null)
            form.Add(new StringContent("text"), "type");
        if (request.Type == EmbedTemplateType.HtmlPdf && request.TemplateId == null)
        {
            form.Add(new StringContent("pdf"), "type");
            form.Add(new StringContent("html"), "source");
        }
        if (request.Content != null) form.Add(new StringContent(request.Content), "content");
        if (request.SkinId != null) form.Add(new StringContent(request.SkinId), "skinId");
        if (request.Skins != null) form.Add(new StringContent(request.Skins.Value.ToString().ToLowerInvariant()), "skins");
        if (request.PdfBytes != null)
        {
            var pdfContent = new ByteArrayContent(request.PdfBytes);
            pdfContent.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(pdfContent, "pdf", request.PdfFileName);
        }

        using var client = CreateClient();
        var response = await client.PostAsync($"{_options.BaseUrl}/api/embed-sessions", form, ct);
        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(ct);
            throw new RenderApiClientException(
                $"Embed session failed ({(int)response.StatusCode}): {errorBody}",
                (int)response.StatusCode);
        }

        var json = await response.Content.ReadAsStringAsync(ct);
        return JsonSerializer.Deserialize<EmbedSessionResponse>(json, JsonOpts)
               ?? throw new RenderApiClientException("Empty embed session response.");
    }

    public void InvalidateCache(string? templateId = null)
    {
        _cache.Invalidate(templateId);
    }

    // ── Private helpers ──────────────────────────────────────────────────────

    /// <summary>The render endpoint's watermark query string ("" for none).</summary>
    private static string WatermarkQuery(PdfWatermark? watermark)
    {
        if (watermark == null) return "";
        var q = "?watermark=" + Uri.EscapeDataString(watermark.Text);
        if (watermark.Color != null) q += "&watermarkColor=" + Uri.EscapeDataString(watermark.Color);
        if (watermark.Opacity is { } o)
            q += "&watermarkOpacity=" + o.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return q;
    }

    /// <summary>The express endpoints' watermark form fields (single fields, not per item).</summary>
    private static void AppendWatermark(MultipartFormDataContent form, PdfWatermark? watermark)
    {
        if (watermark == null) return;
        form.Add(new StringContent(watermark.Text), "watermark");
        if (watermark.Color != null) form.Add(new StringContent(watermark.Color), "watermarkColor");
        if (watermark.Opacity is { } o)
            form.Add(new StringContent(o.ToString(System.Globalization.CultureInfo.InvariantCulture)), "watermarkOpacity");
    }

    /// <summary>Server-side render (POST /api/templates/{id}/render); throws on a non-success status.</summary>
    private async Task<HttpResponseMessage> PostRenderAsync(string templateId, string jsonData, CancellationToken ct)
    {
        using var client = CreateClient();
        var draftParam = _options.UseDraft ? "?draft=true" : "";
        var content = new StringContent(jsonData, System.Text.Encoding.UTF8, "application/json");
        var response = await client.PostAsync(
            $"{_options.BaseUrl}/api/templates/{Uri.EscapeDataString(templateId)}/render{draftParam}", content, ct);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            response.Dispose();
            throw new RenderApiClientException(
                $"Render API call failed ({(int)response.StatusCode}): {body}", (int)response.StatusCode);
        }
        return response;
    }

    /// <summary>
    /// Appends one PDF+model(+mappings) tuple to a multipart form. For combined renders the
    /// API expects each repeated field under the same name (pdfs/models/mappings).
    /// </summary>
    private static void AppendExpressItem(
        MultipartFormDataContent form,
        byte[] pdfBytes,
        string jsonModel,
        IEnumerable<PdfFieldMappingSnapshot>? mappings,
        string fileName,
        string pdfFieldName,
        string modelFieldName,
        string mappingsFieldName)
    {
        var pdfContent = new ByteArrayContent(pdfBytes);
        pdfContent.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(pdfContent, pdfFieldName, fileName);

        form.Add(new StringContent(jsonModel, System.Text.Encoding.UTF8, "application/json"), modelFieldName);

        // Always send a slot for mappings — even if null/empty — so positional alignment with
        // pdfs/models is preserved when callers omit mappings on some items.
        var mappingsJson = mappings == null
            ? string.Empty
            : JsonSerializer.Serialize(mappings, JsonOpts);
        form.Add(new StringContent(mappingsJson, System.Text.Encoding.UTF8, "application/json"), mappingsFieldName);
    }

    /// <summary>
    /// A template's bundle: from the cache with no network call while it's younger than
    /// <see cref="RenderApiClientOptions.CacheDuration"/>; after that a cheap "has it changed?"
    /// check, downloading again only when it has. If the API can't be reached, the last good
    /// bundle keeps rendering (checked again after another cache period).
    /// </summary>
    private async Task<TemplateBundleResponse> GetOrFetchBundleAsync(string templateId, CancellationToken ct)
    {
        var fresh = _cache.GetTemplate(templateId, _options.CacheDuration);
        if (fresh != null) return fresh;

        var stale = _cache.GetTemplateAnyAge(templateId);
        if (stale != null)
        {
            var (detail, reachable) = await FetchTemplateDetailAsync(templateId, ct);
            if (!reachable || (detail != null && detail.UpdatedAt <= stale.UpdatedAt))
            {
                _cache.ExtendTemplate(templateId);
                return stale;
            }
        }

        try
        {
            var bundle = await FetchBundleAsync(templateId, ct);
            _cache.SetTemplate(templateId, bundle);
            return bundle;
        }
        catch (Exception ex) when (stale != null && IsUnreachable(ex, ct))
        {
            _cache.ExtendTemplate(templateId);
            return stale;
        }
    }

    /// <summary>A network failure or timeout — not an answer from the API, and not the caller cancelling.</summary>
    private static bool IsUnreachable(Exception ex, CancellationToken ct) =>
        ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested);

    /// <summary>The template's metadata for the freshness check. Reachable is false for network errors
    /// and 5xx (keep the cached copy); a 4xx is an answer (re-fetch, which reports the real error).</summary>
    private async Task<(TemplateApiListItem? Detail, bool Reachable)> FetchTemplateDetailAsync(string templateId, CancellationToken ct)
    {
        try
        {
            using var client = CreateClient();
            var response = await client.GetAsync($"{_options.BaseUrl}/api/templates/{templateId}", ct);
            if ((int)response.StatusCode >= 500) return (null, false);
            if (!response.IsSuccessStatusCode) return (null, true);

            var json = await response.Content.ReadAsStringAsync(ct);
            return (JsonSerializer.Deserialize<TemplateApiListItem>(json, JsonOpts), true);
        }
        catch (Exception ex) when (IsUnreachable(ex, ct))
        {
            return (null, false);
        }
    }

    private async Task<TemplateBundleResponse> FetchBundleAsync(string templateId, CancellationToken ct)
    {
        using var client = CreateClient();
        var draftParam = _options.UseDraft ? "?draft=true" : "";
        var response = await client.GetAsync(
            $"{_options.BaseUrl}/api/templates/{templateId}/bundle{draftParam}", ct);
        await EnsureSuccessAsync(response);

        var json = await response.Content.ReadAsStringAsync(ct);
        return JsonSerializer.Deserialize<TemplateBundleResponse>(json, JsonOpts)
            ?? throw new RenderApiClientException("Failed to deserialize template bundle.");
    }

    private async Task<List<FilterListApiItem>> GetOrFetchFilterListsAsync(CancellationToken ct)
    {
        var cached = _cache.GetFilterLists(_options.CacheDuration);
        if (cached != null)
            return cached;

        HttpResponseMessage response;
        using var client = CreateClient();
        try
        {
            response = await client.GetAsync($"{_options.BaseUrl}/api/filterlists", ct);
        }
        catch (Exception ex) when (IsUnreachable(ex, ct) && _cache.GetFilterListsAnyAge() is { } last)
        {
            _cache.SetFilterLists(last);   // keep using them; try again after another cache period
            return last;
        }
        if ((int)response.StatusCode >= 500 && _cache.GetFilterListsAnyAge() is { } previous)
        {
            _cache.SetFilterLists(previous);
            return previous;
        }
        await EnsureSuccessAsync(response);

        var json = await response.Content.ReadAsStringAsync(ct);
        var lists = JsonSerializer.Deserialize<List<FilterListApiItem>>(json, JsonOpts)
            ?? new List<FilterListApiItem>();

        _cache.SetFilterLists(lists);
        return lists;
    }

    /// <summary>
    /// The alternative to render, exactly as the server chooses (<see cref="AlternativeSelector"/>):
    /// targeting by filter, then the template's A/B split, then the default. Without a published
    /// default, the first alternative (as earlier versions of this client did) when
    /// <paramref name="fallbackToFirst"/>.
    /// </summary>
    private TemplateBundleAlternative? SelectAlternative(
        TemplateBundleResponse bundle,
        string jsonData,
        Dictionary<string, HashSet<string>>? listsLookup,
        bool fallbackToFirst = true)
    {
        using var doc = JsonDocument.Parse(jsonData);
        var data = doc.RootElement;

        return AlternativeSelector.Select(bundle.Alternatives, a => a.SortOrder, a => a.Filter, a => a.Share,
                   data, bundle.SplitBy, bundle.Id, (_, filter) =>
                   {
                       try { return _filterEvaluator.IsMatch(data, filter, listsLookup); }
                       catch { return false; }   // skip alternatives with invalid filter expressions
                   })
               ?? (fallbackToFirst ? bundle.Alternatives.OrderBy(a => a.SortOrder).FirstOrDefault() : null);
    }

    private static Dictionary<string, HashSet<string>>? BuildListsLookup(List<FilterListApiItem> filterLists)
    {
        if (filterLists.Count == 0)
            return null;

        var lookup = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var list in filterLists)
        {
            lookup[list.Name] = new HashSet<string>(list.Items, StringComparer.OrdinalIgnoreCase);
        }
        return lookup;
    }

    private HttpClient CreateClient()
    {
        var client = _httpFactory.CreateClient("RenderApiClient");
        client.DefaultRequestHeaders.Add("X-Api-Key", _options.ApiKey);
        return client;
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync();
            throw new RenderApiClientException(
                $"API request failed with status {(int)response.StatusCode}: {body}",
                (int)response.StatusCode);
        }
    }
}
