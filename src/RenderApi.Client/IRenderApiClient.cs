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

    /// <summary>
    /// Evaluate a boolean template. Evaluated locally from a cached bundle by default, or by the
    /// API when <see cref="RenderApiClientOptions.RenderLocally"/> is false.
    /// </summary>
    Task<BooleanRenderResult> EvaluateAsync(string templateId, string jsonData, CancellationToken ct = default);

    /// <summary>List the templates your API key can access.</summary>
    Task<List<TemplateApiListItem>> ListTemplatesAsync(CancellationToken ct = default);

    /// <summary>Get a template's full bundle (content, skins, alternatives), using the cache.</summary>
    Task<TemplateBundleResponse> GetTemplateBundleAsync(string templateId, CancellationToken ct = default);

    /// <summary>List the company's shared JSON models.</summary>
    Task<List<ModelApiListItem>> ListModelsAsync(CancellationToken ct = default);

    /// <summary>Get a shared JSON model with its named examples (test cases).</summary>
    Task<ModelApiDetail> GetModelAsync(string modelId, CancellationToken ct = default);

    /// <summary>List the company's published skins (wrappers for text templates) with their HTML.</summary>
    Task<List<SkinApiItem>> ListSkinsAsync(CancellationToken ct = default);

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
    /// Render multiple PDFs inline and return them concatenated into a single document.
    /// Each item carries its own PDF bytes + data model + optional mappings.
    /// </summary>
    Task<byte[]> RenderPdfExpressCombinedAsync(
        IEnumerable<ExpressRenderItem> items,
        CancellationToken ct = default);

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
    Text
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

/// <summary>One entry in a combined express render — a single PDF + its data model.</summary>
public sealed record ExpressRenderItem(
    byte[] PdfBytes,
    string JsonModel,
    IEnumerable<PdfFieldMappingSnapshot>? Mappings = null,
    string FileName = "form.pdf");
