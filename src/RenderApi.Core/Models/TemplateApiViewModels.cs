using System;
using System.Collections.Generic;

namespace RenderApi.Core.Models;

/// <summary>Summary item returned when listing templates.</summary>
public class TemplateApiListItem
{
    /// <summary>Encoded template ID (e.g. "gfwmcbiv"). Use this in render and bundle URLs.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Human-readable template name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Output type: "Text", "Pdf", or "Boolean".</summary>
    public string OutputType { get; set; } = string.Empty;

    /// <summary>True if the template has been published at least once.</summary>
    public bool IsPublished { get; set; }

    /// <summary>True if draft content differs from the published version.</summary>
    public bool HasDraftChanges { get; set; }

    /// <summary>True when the template is locked: nothing can change it (portal, widgets or API) until it's unlocked.</summary>
    public bool IsLocked { get; set; }

    /// <summary>When it was locked (UTC), or null.</summary>
    public DateTime? LockedAt { get; set; }

    /// <summary>Who locked it: a portal user's email, or "API key: name".</summary>
    public string? LockedBy { get; set; }

    /// <summary>When the template was last published (null if never published).</summary>
    public DateTime? PublishedAt { get; set; }

    /// <summary>When the template was created.</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>When the template was last modified.</summary>
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Detailed template information including alternatives.</summary>
public class TemplateApiDetail
{
    /// <summary>Encoded template ID.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Human-readable template name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Output type: "Text", "Pdf", or "Boolean".</summary>
    public string OutputType { get; set; } = string.Empty;

    /// <summary>True if the template has been published.</summary>
    public bool IsPublished { get; set; }

    /// <summary>True if draft differs from published.</summary>
    public bool HasDraftChanges { get; set; }

    /// <summary>True when the template is locked: nothing can change it (portal, widgets or API) until it's unlocked.</summary>
    public bool IsLocked { get; set; }

    /// <summary>When it was locked (UTC), or null.</summary>
    public DateTime? LockedAt { get; set; }

    /// <summary>Who locked it: a portal user's email, or "API key: name".</summary>
    public string? LockedBy { get; set; }

    /// <summary>Last publish timestamp.</summary>
    public DateTime? PublishedAt { get; set; }

    /// <summary>
    /// The live version's ID, or null when the template isn't published. Pass it as
    /// <c>version</c> to render exactly this version later, even after the template is published again.
    /// </summary>
    public int? PublishedVersionId { get; set; }

    /// <summary>Creation timestamp.</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>Last modification timestamp.</summary>
    public DateTime UpdatedAt { get; set; }

    /// <summary>All alternatives for this template, with their filter expressions and status.</summary>
    /// <summary>A/B split (draft): the field that identifies a person, e.g. ".CustomerId"; null for no split.</summary>
    public string? SplitBy { get; set; }

    /// <summary>PDF templates: "upload" (from a PDF file), "html" (designed in HTML) or "word" (a Word document with merge fields); null for text and boolean templates.</summary>
    public string? PdfSource { get; set; }

    /// <summary>PDF templates designed in HTML: the draft's page setup (paper, margins, header, footer).</summary>
    public TemplatePageSetup? PageSetup { get; set; }

    public List<TemplateApiAlternative> Alternatives { get; set; } = new List<TemplateApiAlternative>();
}

/// <summary>An alternative (variant) within a template.</summary>
public class TemplateApiAlternative
{
    /// <summary>Alternative ID.</summary>
    public int Id { get; set; }

    /// <summary>Alternative name (e.g. "Default", "Premium Users", "Express Delivery").</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Filter expression evaluated against JSON data (e.g. ".Role='Admin'"). Null for the default alternative.</summary>
    public string? Filter { get; set; }

    /// <summary>A/B share (draft, 1–100%): a variant splitting everyone no filter matched, instead of a filter.</summary>
    public int? Share { get; set; }

    /// <summary>Evaluation order. Lower = evaluated first. 0 = default fallback.</summary>
    public int SortOrder { get; set; }

    /// <summary>True if this is the default fallback alternative (SortOrder 0).</summary>
    public bool IsDefault { get; set; }

    /// <summary>True if this alternative has been published.</summary>
    public bool IsPublished { get; set; }

    /// <summary>Text templates: the encoded ID of the skin the draft wraps its output in, or null.</summary>
    public string? SkinId { get; set; }
}

/// <summary>Result of rendering a Boolean template.</summary>
public class BooleanRenderResult
{
    /// <summary>True if any filter rule matched the input data.</summary>
    public bool Result { get; set; }

    /// <summary>Name of the matching alternative/rule, or null if no match.</summary>
    public string? MatchedRule { get; set; }
}

/// <summary>
/// Which alternative a render used and the version it came from — the API's
/// <c>X-RenderApi-Alternative</c>, <c>X-RenderApi-Alternative-Default</c> and
/// <c>X-RenderApi-Version</c> response headers, or the cached bundle for a local render. Log it to
/// know which variant someone was shown (for example as an exposure in an experiment platform).
/// </summary>
public class RenderVariant
{
    /// <summary>The alternative's name, e.g. "Premium Customer".</summary>
    public string AlternativeName { get; set; } = string.Empty;

    /// <summary>True when no filter matched and the default alternative rendered.</summary>
    public bool IsDefault { get; set; }

    /// <summary>The published version id rendered, <c>"draft"</c> for draft content, or null when not known.</summary>
    public string? Version { get; set; }
}

/// <summary>A render's output together with the alternative that produced it.</summary>
/// <typeparam name="T">The output: <see cref="string"/> text, <see cref="byte"/>[] PDF bytes or a <see cref="BooleanRenderResult"/>.</typeparam>
public class RenderOutput<T>
{
    /// <summary>Wraps an output and the variant that produced it.</summary>
    public RenderOutput(T value, RenderVariant? variant)
    {
        Value = value;
        Variant = variant;
    }

    /// <summary>The rendered output.</summary>
    public T Value { get; }

    /// <summary>Which alternative rendered, or null when it can't be told (a test fake, or a server older than this client).</summary>
    public RenderVariant? Variant { get; }
}

/// <summary>Full template bundle for local rendering via the NuGet client.</summary>
public class TemplateBundleResponse
{
    /// <summary>Encoded template ID.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Template name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Output type: "Text", "Pdf", or "Boolean".</summary>
    public string OutputType { get; set; } = string.Empty;

    /// <summary>Last modification timestamp — use for cache invalidation.</summary>
    public DateTime UpdatedAt { get; set; }

    /// <summary>A/B split: the field that identifies a person (e.g. <c>.CustomerId</c>); null for no split.</summary>
    public string? SplitBy { get; set; }

    /// <summary>All alternatives with their content, skins, and PDF data.</summary>
    public List<TemplateBundleAlternative> Alternatives { get; set; } = new List<TemplateBundleAlternative>();
}

/// <summary>A single alternative within a template bundle, including all content needed for local rendering.</summary>
public class TemplateBundleAlternative
{
    /// <summary>Alternative ID.</summary>
    public int Id { get; set; }

    /// <summary>Alternative name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Filter expression (null for default).</summary>
    public string? Filter { get; set; }

    /// <summary>Evaluation order.</summary>
    public int SortOrder { get; set; }

    /// <summary>True if this is the default fallback.</summary>
    public bool IsDefault { get; set; }

    /// <summary>The published template version this alternative's content comes from; null in a draft bundle.</summary>
    public int? VersionId { get; set; }

    /// <summary>A/B share (1–100%): an A/B variant splitting everyone targeting didn't claim, instead of a filter.</summary>
    public int? Share { get; set; }

    /// <summary>Handlebars template content (Text templates).</summary>
    public string? Content { get; set; }

    /// <summary>Resolved skin HTML wrapper (Text templates with a skin assigned).</summary>
    public string? SkinContent { get; set; }

    // ── PDF-specific fields ──────────────────────────────────────────────────

    /// <summary>Base64-encoded PDF file bytes (PDF templates only).</summary>
    public string? PdfFileBase64 { get; set; }

    /// <summary>Original PDF filename (PDF templates only).</summary>
    public string? PdfFileName { get; set; }

    /// <summary>AcroForm field mappings: JSON property path to PDF field (PDF templates only).</summary>
    public List<PdfFieldMappingSnapshot>? FieldMappings { get; set; }
}

/// <summary>Request body for combined PDF rendering — templates and ready-made PDFs, in order.</summary>
public class CombinedRenderRequest
{
    /// <summary>
    /// Items in output order. Each is a template to render (<see cref="CombinedRenderItem.TemplateId"/>), a
    /// ready-made PDF included as it is (<see cref="CombinedRenderItem.Pdf"/>), or pictures made into pages
    /// (<see cref="CombinedRenderItem.Images"/>). At least one must be a template or pictures.
    /// </summary>
    public List<CombinedRenderItem> Items { get; set; } = new List<CombinedRenderItem>();

    /// <summary>
    /// Optional shared data model for every template item. An item's own <see cref="CombinedRenderItem.Data"/>
    /// is used instead — or, when both are JSON objects, its top-level properties replace the shared ones.
    /// </summary>
    public System.Text.Json.JsonElement Data { get; set; }

    /// <summary>Optional watermark drawn on every page of the combined PDF.</summary>
    public PdfWatermark? Watermark { get; set; }
}

/// <summary>One part of a combined render: a template + data model, or a ready-made PDF.</summary>
public class CombinedRenderItem
{
    /// <summary>Encoded template ID (e.g. "gfwmcbiv") of a PDF template. Leave empty for a ready-made PDF item.</summary>
    public string TemplateId { get; set; } = string.Empty;

    /// <summary>
    /// JSON data model for this template. Leave unset to use the request's shared
    /// <see cref="CombinedRenderRequest.Data"/>; set both (objects) to override some of its fields.
    /// </summary>
    public System.Text.Json.JsonElement Data { get; set; }

    /// <summary>If true, render this template's draft instead of its published version.</summary>
    public bool Draft { get; set; }

    /// <summary>
    /// Render this published version (an ID from <c>GET /api/templates/{id}/versions</c>) instead of
    /// the live one. Can't be combined with <see cref="Draft"/>.
    /// </summary>
    public int? Version { get; set; }

    /// <summary>
    /// A ready-made PDF to include as it is, instead of a template (base64 in JSON). Not filled
    /// and not counted as a render. Max 10 MB.
    /// </summary>
    public byte[]? Pdf { get; set; }

    /// <summary>
    /// Which pages of this item to include, 1-based: "1-3,5", "4-" (to the end). Empty = all.
    /// For a template, the pages of its rendered output.
    /// </summary>
    public string? Pages { get; set; }

    /// <summary>
    /// Pictures to make into pages, one per page, instead of a template or PDF: each a PNG or JPEG as base64
    /// or a <c>data:image/png;base64,…</c> URI (max 10 MB each, 100 per item). Laid out by <see cref="ImageLayout"/>.
    /// </summary>
    public List<string>? Images { get; set; }

    /// <summary>How <see cref="Images"/> are laid out (default: each page the picture's own size).</summary>
    public ImageLayout? ImageLayout { get; set; }

    /// <summary>Template items only: ready-made PDFs or pictures to add before, after or inside the rendered template.</summary>
    public List<PdfAttachment>? Attachments { get; set; }

    /// <summary>Optional watermark on this item's pages only (its attachments included).</summary>
    public PdfWatermark? Watermark { get; set; }
}

/// <summary>
/// A ready-made PDF added to a rendered template — before it, after it (the default), or
/// inserted after one of its pages. Not filled and not counted as a render.
/// </summary>
public class PdfAttachment
{
    /// <summary>The PDF (base64 in JSON). Max 10 MB. Or send <see cref="Images"/> instead.</summary>
    public byte[]? Pdf { get; set; }

    /// <summary>Pictures to add as pages instead of a PDF (PNG or JPEG, base64 or data: URIs), laid out by <see cref="ImageLayout"/>.</summary>
    public List<string>? Images { get; set; }

    /// <summary>How <see cref="Images"/> are laid out (default: each page the picture's own size).</summary>
    public ImageLayout? ImageLayout { get; set; }

    /// <summary>Which of its pages to include, 1-based: "1-3,5", "4-" (to the end). Empty = all.</summary>
    public string? Pages { get; set; }

    /// <summary>"before" or "after" (default) the rendered template. Ignored when <see cref="AfterPage"/> is set.</summary>
    public string? Position { get; set; }

    /// <summary>Insert after this page of the rendered template (after any page selection); 0 = before page 1.</summary>
    public int? AfterPage { get; set; }
}

/// <summary>How pictures become PDF pages (one picture per page).</summary>
public class ImageLayout
{
    /// <summary>"fit" (default: each page is the picture's size), or a paper size — A4, Letter, Legal, A3, A5 — with the picture scaled down to fit and centred.</summary>
    public string? Paper { get; set; }

    /// <summary>On paper: true for landscape, false for portrait; unset follows each picture's shape.</summary>
    public bool? Landscape { get; set; }

    /// <summary>Space around each picture in mm (0–50). Default: 10 on paper, 0 for "fit".</summary>
    public double? Margin { get; set; }
}

/// <summary>A named filter list used in alternative filter expressions.</summary>
public class FilterListApiItem
{
    /// <summary>Encoded list ID, for <c>GET / PUT / DELETE /api/filterlists/{id}</c>.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>List name (referenced in filters as @ListName).</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>List values.</summary>
    public List<string> Items { get; set; } = new List<string>();

    /// <summary>Last modification timestamp.</summary>
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Returned by POST /api/templates/{id}/lock and /unlock.</summary>
public class TemplateLockResponse
{
    /// <summary>Encoded template ID.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>True when the template is locked: nothing can change it (portal, widgets or API) until it's unlocked.</summary>
    public bool IsLocked { get; set; }

    /// <summary>When it was locked (UTC), or null.</summary>
    public DateTime? LockedAt { get; set; }

    /// <summary>Who locked it: a portal user's email, or "API key: name".</summary>
    public string? LockedBy { get; set; }
}

/// <summary>A shared JSON data model, as listed by GET /api/models.</summary>
public class ModelApiListItem
{
    /// <summary>Encoded model ID.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Model name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>How many named examples (test cases) the model has.</summary>
    public int ExampleCount { get; set; }

    /// <summary>How many templates are linked to the model.</summary>
    public int TemplateCount { get; set; }

    /// <summary>Last modification timestamp (UTC).</summary>
    public DateTime UpdatedAt { get; set; }
}

/// <summary>A shared JSON data model with its examples, from GET /api/models/{id}.</summary>
public class ModelApiDetail
{
    /// <summary>Encoded model ID.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Model name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The model's JSON (the data shape templates linked to it render with).</summary>
    public string Json { get; set; } = "{}";

    /// <summary>Last modification timestamp (UTC).</summary>
    public DateTime UpdatedAt { get; set; }

    /// <summary>Named sample payloads (test cases), in the model's order.</summary>
    public List<ModelApiExample> Examples { get; set; } = new List<ModelApiExample>();
}

/// <summary>One named example (test case) of a shared model.</summary>
public class ModelApiExample
{
    /// <summary>Example name, e.g. "Express order".</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The sample JSON payload.</summary>
    public string Json { get; set; } = "{}";
}

/// <summary>A published skin (wrapper for text templates), from GET /api/skins.</summary>
public class SkinApiItem
{
    /// <summary>Encoded skin ID (pass as <c>skinId</c> when creating a text template via an embed session).</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Skin name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The published skin HTML; the template's output replaces its <c>{{{body}}}</c> placeholder.</summary>
    public string Content { get; set; } = string.Empty;

    /// <summary>Last modification timestamp (UTC).</summary>
    public DateTime UpdatedAt { get; set; }

    /// <summary>True when a version is live. Always true unless listed with <c>?includeUnpublished=true</c>.</summary>
    public bool IsPublished { get; set; } = true;
}

/// <summary>A form field found in an uploaded PDF, from POST /api/render/express-fields.</summary>
public class PdfFormFieldApiItem
{
    /// <summary>The field's name — a JSON property path with the same name fills it.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Field type, e.g. "Text" or "CheckBox".</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>Zero-based page the field is on.</summary>
    public int Page { get; set; }
}
