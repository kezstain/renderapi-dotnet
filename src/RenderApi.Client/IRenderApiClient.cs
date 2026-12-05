using RenderApi.Core.Models;

namespace RenderApi.Client;

/// <summary>Client for the Render API. Register with <c>services.AddRenderApiClient(...)</c>.</summary>
public interface IRenderApiClient
{
    /// <summary>
    /// Render a text/email template. Rendered locally from a cached bundle by default, or by the
    /// API when <see cref="RenderApiClientOptions.RenderLocally"/> is false.
    /// </summary>
    Task<string> RenderAsync(string templateId, string jsonData, CancellationToken ct = default);

    /// <summary>Render a PDF template (always by the API).</summary>
    Task<byte[]> RenderPdfAsync(string templateId, string jsonData, CancellationToken ct = default);

    /// <summary>Render a PDF template with a <paramref name="watermark"/> (e.g. "DRAFT") drawn across every page.</summary>
    /// <remarks>Interface default only keeps implementations written before 1.3.0 compiling; the real client overrides it.</remarks>
    Task<byte[]> RenderPdfAsync(string templateId, string jsonData, PdfWatermark watermark, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement RenderPdfAsync with a watermark.");

    /// <summary>
    /// Evaluate a boolean template. Evaluated locally from a cached bundle by default, or by the
    /// API when <see cref="RenderApiClientOptions.RenderLocally"/> is false.
    /// </summary>
    Task<BooleanRenderResult> EvaluateAsync(string templateId, string jsonData, CancellationToken ct = default);

    /// <summary>List the templates your API key can access.</summary>
    Task<List<TemplateApiListItem>> ListTemplatesAsync(CancellationToken ct = default);

    // Which alternative rendered (1.6.0). Like RenderAsync / RenderPdfAsync / EvaluateAsync, plus
    // RenderOutput.Variant: the alternative the filters picked and the version it came from. Log it
    // to record which variant someone saw. The default bodies keep your own implementations (test
    // fakes) compiling: they return the plain result with a null Variant; the real client overrides them.

    /// <summary>Render a text/email template and say which alternative rendered (locally or by the API, as <see cref="RenderAsync"/>).</summary>
    async Task<RenderOutput<string>> RenderWithVariantAsync(string templateId, string jsonData, CancellationToken ct = default) =>
        new(await RenderAsync(templateId, jsonData, ct), null);

    /// <summary>Render a PDF template, with optional <paramref name="options"/>, and say which alternative rendered.</summary>
    async Task<RenderOutput<byte[]>> RenderPdfWithVariantAsync(string templateId, string jsonData, PdfRenderOptions? options = null,
        CancellationToken ct = default) =>
        new(options == null
            ? await RenderPdfAsync(templateId, jsonData, ct)
            : await RenderPdfAsync(templateId, jsonData, options, ct), null);

    /// <summary>Evaluate a boolean template and say which alternative (rule, or the default) decided it.</summary>
    async Task<RenderOutput<BooleanRenderResult>> EvaluateWithVariantAsync(string templateId, string jsonData, CancellationToken ct = default) =>
        new(await EvaluateAsync(templateId, jsonData, ct), null);

    /// <summary>Get a template's full bundle (content, skins, alternatives), using the cache.</summary>
    Task<TemplateBundleResponse> GetTemplateBundleAsync(string templateId, CancellationToken ct = default);

    /// <summary>List the company's shared JSON models.</summary>
    Task<List<ModelApiListItem>> ListModelsAsync(CancellationToken ct = default);

    /// <summary>Get a shared JSON model with its named examples (test cases).</summary>
    Task<ModelApiDetail> GetModelAsync(string modelId, CancellationToken ct = default);

    /// <summary>List the company's published skins (wrappers for text templates) with their HTML.</summary>
    Task<List<SkinApiItem>> ListSkinsAsync(CancellationToken ct = default);

    // ── Skin management (1.4.0+) ─────────────────────────────────────────────
    // These need an API key with "Allow template management". They have default bodies only
    // so that your own implementations of this interface (test fakes) still compile.

    /// <summary>List skins; <paramref name="includeUnpublished"/> adds unpublished ones (management keys only).</summary>
    Task<List<SkinApiItem>> ListSkinsAsync(bool includeUnpublished, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement ListSkinsAsync(includeUnpublished).");

    /// <summary>Get a skin: draft and live HTML, published versions and the templates using it.</summary>
    Task<SkinApiDetail> GetSkinAsync(string skinId, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement GetSkinAsync.");

    /// <summary>Create a skin. Its content must contain <c>{{{body}}}</c>; set <see cref="CreateSkinRequest.Publish"/> so templates can use it.</summary>
    Task<SkinApiDetail> CreateSkinAsync(CreateSkinRequest request, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement CreateSkinAsync.");

    /// <summary>Change a skin's name and / or draft HTML (publish to make it live).</summary>
    Task<SkinApiDetail> UpdateSkinAsync(string skinId, UpdateSkinRequest request, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement UpdateSkinAsync.");

    /// <summary>Publish a skin's draft: every template using it renders with it from now on.</summary>
    Task<SkinApiDetail> PublishSkinAsync(string skinId, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement PublishSkinAsync.");

    /// <summary>Take a skin offline. Refused (409) while published templates use it, unless <paramref name="force"/>.</summary>
    Task<SkinApiDetail> UnpublishSkinAsync(string skinId, bool force = false, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement UnpublishSkinAsync.");

    /// <summary>Make an earlier published version live again (needs a plan with version history).</summary>
    Task<SkinApiDetail> RevertSkinAsync(string skinId, int versionId, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement RevertSkinAsync.");

    /// <summary>Move a skin to the recycle bin. Refused (409) while any template uses it.</summary>
    Task DeleteSkinAsync(string skinId, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement DeleteSkinAsync.");

    /// <summary>Set or remove the skin of a text template's alternatives (the draft — publish the template to make it live).</summary>
    Task<TemplateApiDetail> AssignSkinAsync(string templateId, AssignSkinRequest request, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement AssignSkinAsync.");

    // ── Templates and versions (1.5.0+) ──────────────────────────────────────
    // Default bodies only so your own implementations of this interface (test fakes) still compile.

    /// <summary>Get a template's details: status, lock, alternatives and the live version's id.</summary>
    Task<TemplateApiDetail> GetTemplateAsync(string templateId, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement GetTemplateAsync.");

    /// <summary>A template's published versions, newest first; render one with <see cref="PdfRenderOptions.VersionId"/>.</summary>
    Task<List<TemplateApiVersion>> ListTemplateVersionsAsync(string templateId, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement ListTemplateVersionsAsync.");

    /// <summary>
    /// The template's JSON model as a JSON Schema (draft 2020-12, as text): the data a render expects, with
    /// every field required — e.g. the structured-output schema for an AI model that writes the data.
    /// <paramref name="draft"/>: the draft's model; <paramref name="versionId"/>: a published version's.
    /// <c>RenderApi.Core.Services.JsonModelSchema</c> makes the same schema from any JSON model.
    /// </summary>
    Task<string> GetTemplateSchemaAsync(string templateId, bool draft = false, int? versionId = null, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement GetTemplateSchemaAsync.");

    /// <summary>
    /// Render a PDF template with options: a pinned <see cref="PdfRenderOptions.VersionId"/> (what was
    /// published then, even after later publishes) and / or a <see cref="PdfRenderOptions.Watermark"/>.
    /// </summary>
    Task<byte[]> RenderPdfAsync(string templateId, string jsonData, PdfRenderOptions options, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement RenderPdfAsync with options.");

    // ── PDF template management (1.5.0+, keys with "Allow template management") ──

    /// <summary>
    /// A PDF template's layout in points: page sizes, the PDF's form fields, and where values go.
    /// The draft by default; <paramref name="versionId"/> for a published version's.
    /// </summary>
    Task<TemplateLayoutResponse> GetTemplateLayoutAsync(string templateId, int? alternativeId = null, int? versionId = null,
        CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement GetTemplateLayoutAsync.");

    /// <summary>Replace a PDF template's draft layout (publish to make it live).</summary>
    Task<TemplateLayoutResponse> SetTemplateLayoutAsync(string templateId, TemplateLayout layout, int? alternativeId = null,
        CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement SetTemplateLayoutAsync.");

    /// <summary>Create a PDF template from a PDF, optionally with a layout, and optionally publish it.</summary>
    Task<TemplateLayoutResponse> CreatePdfTemplateAsync(CreatePdfTemplateRequest request, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement CreatePdfTemplateAsync.");

    /// <summary>Replace a PDF template's draft file; its form fields are read again and the layout is kept.</summary>
    Task<TemplateLayoutResponse> ReplaceTemplatePdfAsync(string templateId, byte[] pdfBytes, string fileName = "template.pdf",
        int? alternativeId = null, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement ReplaceTemplatePdfAsync.");

    /// <summary>
    /// Create a PDF template designed in Word: a .docx with merge fields (<c>Customer.Name</c>, a
    /// <c>TableStart:Items</c> … <c>TableEnd:Items</c> row per item). Without a JSON model, one is built from
    /// the fields. Renders fill the fields and return a PDF.
    /// </summary>
    Task<TemplateApiDetail> CreateWordTemplateAsync(CreateWordTemplateRequest request, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement CreateWordTemplateAsync.");

    /// <summary>Replace a Word template's draft .docx (publish to make it live).</summary>
    Task<TemplateApiDetail> ReplaceTemplateWordAsync(string templateId, byte[] docxBytes, string fileName = "template.docx",
        int? alternativeId = null, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement ReplaceTemplateWordAsync.");

    /// <summary>
    /// Create a text, boolean, or PDF-designed-in-HTML template (<c>Type = "pdf", Source = "html"</c>), with
    /// its alternatives or rules, A/B split and, for HTML PDFs, page setup. Needs a key with template
    /// management. (A PDF from a file: <see cref="CreatePdfTemplateAsync"/>.)
    /// </summary>
    Task<TemplateApiDetail> CreateTemplateAsync(CreateTemplateRequest request, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement CreateTemplateAsync.");

    /// <summary>Change a template's draft: properties left null keep what's there (publish to make it live).</summary>
    Task<TemplateApiDetail> UpdateTemplateAsync(string templateId, UpdateTemplateRequest request, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement UpdateTemplateAsync.");

    /// <summary>Publish a template's draft. The returned detail's <see cref="TemplateApiDetail.PublishedVersionId"/> is the new version.</summary>
    Task<TemplateApiDetail> PublishTemplateAsync(string templateId, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement PublishTemplateAsync.");

    /// <summary>Unpublish a template: renders without draft or a version answer 422 until it's published again.</summary>
    Task<TemplateApiDetail> UnpublishTemplateAsync(string templateId, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement UnpublishTemplateAsync.");

    /// <summary>Move a template to the recycle bin.</summary>
    Task DeleteTemplateAsync(string templateId, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement DeleteTemplateAsync.");

    /// <summary>
    /// Renders per template and alternative between two UTC dates (inclusive; default the last 30 days, at
    /// most 366): how an A/B test's traffic split. Starter, Growth and Business plans.
    /// </summary>
    Task<TemplateUsageReport> GetTemplateUsageAsync(string? templateId = null, DateTime? from = null, DateTime? to = null, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement GetTemplateUsageAsync.");

    /// <summary>The company's filter lists with their ids and values.</summary>
    Task<List<FilterListApiItem>> ListFilterListsAsync(CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement ListFilterListsAsync.");

    /// <summary>One filter list.</summary>
    Task<FilterListApiItem> GetFilterListAsync(string listId, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement GetFilterListAsync.");

    /// <summary>Create a filter list (needs a key with template management, not scoped to templates).</summary>
    Task<FilterListApiItem> CreateFilterListAsync(CreateFilterListRequest request, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement CreateFilterListAsync.");

    /// <summary>Rename a filter list and / or replace all its values. Live at once — lists aren't versioned.</summary>
    Task<FilterListApiItem> UpdateFilterListAsync(string listId, UpdateFilterListRequest request, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement UpdateFilterListAsync.");

    /// <summary>Add and / or remove some of a filter list's values (ignoring case). Live at once.</summary>
    Task<FilterListApiItem> ChangeFilterListItemsAsync(string listId, ChangeFilterListItemsRequest request, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement ChangeFilterListItemsAsync.");

    /// <summary>Move a filter list to the recycle bin. Refused (409) while a template's filter uses it.</summary>
    Task DeleteFilterListAsync(string listId, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement DeleteFilterListAsync.");

    /// <summary>List a PDF's form fields — the JSON property paths a render would fill. Doesn't count as a render.</summary>
    Task<List<PdfFormFieldApiItem>> GetPdfFormFieldsAsync(byte[] pdfBytes, string fileName = "form.pdf", CancellationToken ct = default);

    /// <summary>
    /// Render a PDF inline without storing it as a template. AcroForm fields are auto-filled
    /// by name; supply <paramref name="mappings"/> to handle flat PDFs or to override positions.
    /// </summary>
    Task<byte[]> RenderPdfExpressAsync(
        byte[] pdfBytes,
        string jsonModel,
        IEnumerable<PdfFieldMappingSnapshot>? mappings = null,
        string fileName = "form.pdf",
        CancellationToken ct = default);

    /// <summary>
    /// Render multiple PDFs inline and return them as one document. Each item carries its own
    /// PDF bytes + data model + optional mappings and <see cref="ExpressRenderItem.Pages"/>;
    /// <see cref="ExpressRenderItem.AsIs"/> includes a PDF without filling it (not counted as a render).
    /// </summary>
    Task<byte[]> RenderPdfExpressCombinedAsync(
        IEnumerable<ExpressRenderItem> items,
        CancellationToken ct = default);

    /// <summary>Express render (see the overload without a watermark) with a watermark on every page.</summary>
    Task<byte[]> RenderPdfExpressAsync(
        byte[] pdfBytes,
        string jsonModel,
        PdfWatermark watermark,
        IEnumerable<PdfFieldMappingSnapshot>? mappings = null,
        string fileName = "form.pdf",
        CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement RenderPdfExpressAsync with a watermark.");

    /// <summary>Combined express render (see the overload without a watermark) with a watermark on every page.</summary>
    Task<byte[]> RenderPdfExpressCombinedAsync(
        IEnumerable<ExpressRenderItem> items,
        PdfWatermark watermark,
        CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement RenderPdfExpressCombinedAsync with a watermark.");

    /// <summary>
    /// Render PDF templates and ready-made PDFs into one document, in order (always by the API).
    /// Items can pick pages, and template items can carry <see cref="PdfAttachment"/>s placed
    /// before, after or inside the rendered template. Each template counts as one render.
    /// </summary>
    /// <remarks>
    /// Has a default body only so that your own implementations of this interface (test fakes)
    /// written before 1.1.0 still compile; the real client overrides it.
    /// </remarks>
    Task<byte[]> RenderPdfCombinedAsync(CombinedRenderRequest request, CancellationToken ct = default) =>
        throw new NotSupportedException($"{GetType().Name} doesn't implement RenderPdfCombinedAsync.");

    /// <summary>
    /// Open an embed-widget editor session (PDF or HTML / text). Server-side only (it uses your API key):
    /// pass the returned <see cref="EmbedSessionResponse.EmbedUrl"/> to your page for its iframe.
    /// The URL works once and expires after 5 minutes.
    /// </summary>
    Task<EmbedSessionResponse> CreateEmbedSessionAsync(EmbedSessionRequest request, CancellationToken ct = default);

    void InvalidateCache(string? templateId = null);
}

/// <summary>The kind of template an embed-widget create session makes.</summary>
public enum EmbedTemplateType
{
    /// <summary>A PDF template (send <see cref="EmbedSessionRequest.PdfBytes"/>).</summary>
    Pdf,
    /// <summary>An HTML / text template (emails, notifications).</summary>
    Text,
    /// <summary>A PDF designed in HTML and CSS (no PDF file): edited in the code editor with a page setup and PDF preview.</summary>
    HtmlPdf
}

/// <summary>How the widget's HTML / text editor handles skins (the wrapper around the content).</summary>
public enum EmbedSkinMode
{
    /// <summary>No skin shown or chosen.</summary>
    None,
    /// <summary>The preview shows the template's skin; it can't be changed.</summary>
    Preview,
    /// <summary>Users pick from the company's published skins.</summary>
    Pick
}

/// <summary>
/// A request for an embed-widget editor session. Set <see cref="TemplateId"/> to edit an
/// existing template (the widget opens the matching editor), or <see cref="Name"/> +
/// <see cref="JsonModel"/> + either <see cref="PdfBytes"/> (PDF) or <see cref="Type"/> =
/// <see cref="EmbedTemplateType.Text"/> to create one.
/// </summary>
public sealed record EmbedSessionRequest
{
    /// <summary>The widget's public id (wid_…) from the portal's Widgets page.</summary>
    public required string WidgetId { get; init; }

    /// <summary>Your user's name or email — recorded in the audit log.</summary>
    public required string Actor { get; init; }

    /// <summary>True lets the user publish; false (default) saves drafts only.</summary>
    public bool AllowPublish { get; init; }

    /// <summary>The page origin hosting the iframe. Required when the widget allows several.</summary>
    public string? Origin { get; init; }

    /// <summary>Edit sessions: the template to open.</summary>
    public string? TemplateId { get; init; }

    /// <summary>Create sessions: the new template's name.</summary>
    public string? Name { get; init; }

    /// <summary>Create sessions: a sample of the JSON object you'll render with.</summary>
    public string? JsonModel { get; init; }

    /// <summary>Create sessions: the kind of template to make (default PDF).</summary>
    public EmbedTemplateType Type { get; init; } = EmbedTemplateType.Pdf;

    /// <summary>Create PDF sessions: the PDF (max 10 MB).</summary>
    public byte[]? PdfBytes { get; init; }

    public string PdfFileName { get; init; } = "template.pdf";

    /// <summary>Create text sessions: the starting content (optional).</summary>
    public string? Content { get; init; }

    /// <summary>Create text sessions: a published skin's id to wrap the content in (optional).</summary>
    public string? SkinId { get; init; }

    /// <summary>Text sessions: the skin control, up to the widget's setting (null = the widget's setting).</summary>
    public EmbedSkinMode? Skins { get; init; }
}

/// <summary>A new PDF template designed in Word: the .docx, a name, and optionally a sample model and publishing.</summary>
public sealed record CreateWordTemplateRequest
{
    /// <summary>Template name (≤ 100 characters).</summary>
    public required string Name { get; init; }

    /// <summary>The Word document (.docx, max 10 MB).</summary>
    public required byte[] DocxBytes { get; init; }

    public string DocxFileName { get; init; } = "template.docx";

    /// <summary>A sample of the JSON object you'll render with (optional: built from the merge fields when left out).</summary>
    public string? JsonModel { get; init; }

    /// <summary>Publish straight away.</summary>
    public bool Publish { get; init; }
}

/// <summary>A new PDF template: the PDF, a name, and optionally a sample model, a layout and publishing.</summary>
public sealed record CreatePdfTemplateRequest
{
    /// <summary>Template name (≤ 100 characters).</summary>
    public required string Name { get; init; }

    /// <summary>The PDF (max 10 MB).</summary>
    public required byte[] PdfBytes { get; init; }

    public string PdfFileName { get; init; } = "template.pdf";

    /// <summary>A sample of the JSON object you'll render with (optional).</summary>
    public string? JsonModel { get; init; }

    /// <summary>Where values go (optional — read the page sizes and form fields from the response first, then set it).</summary>
    public TemplateLayout? Layout { get; init; }

    /// <summary>Publish straight away.</summary>
    public bool Publish { get; init; }
}

/// <summary>
/// One entry in a combined express render — a single PDF + its data model. An empty
/// <see cref="JsonModel"/> includes the PDF as it is (see <see cref="AsIs"/>).
/// </summary>
public sealed record ExpressRenderItem(
    byte[] PdfBytes,
    string JsonModel,
    IEnumerable<PdfFieldMappingSnapshot>? Mappings = null,
    string FileName = "form.pdf")
{
    /// <summary>Which pages of this item's output to include, 1-based: "1-3,5", "4-" (to the end). Null = all.</summary>
    public string? Pages { get; init; }

    /// <summary>A ready-made PDF included as it is — not filled and not counted as a render.</summary>
    public static ExpressRenderItem AsIs(byte[] pdfBytes, string? pages = null, string fileName = "document.pdf") =>
        new(pdfBytes, string.Empty, null, fileName) { Pages = pages };
}
