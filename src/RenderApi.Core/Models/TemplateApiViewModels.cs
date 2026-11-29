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
    /// Items in output order. Each is either a template to render (<see cref="CombinedRenderItem.TemplateId"/>)
    /// or a ready-made PDF included as it is (<see cref="CombinedRenderItem.Pdf"/>). At least one must be a template.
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

    /// <summary>Template items only: ready-made PDFs to add before, after or inside the rendered template.</summary>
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
    /// <summary>The PDF (base64 in JSON). Max 10 MB.</summary>
    public byte[]? Pdf { get; set; }

    /// <summary>Which of its pages to include, 1-based: "1-3,5", "4-" (to the end). Empty = all.</summary>
    public string? Pages { get; set; }

    /// <summary>"before" or "after" (default) the rendered template. Ignored when <see cref="AfterPage"/> is set.</summary>
    public string? Position { get; set; }

    /// <summary>Insert after this page of the rendered template (after any page selection); 0 = before page 1.</summary>
    public int? AfterPage { get; set; }
}

/// <summary>A named filter list used in alternative filter expressions.</summary>
public class FilterListApiItem
{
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
