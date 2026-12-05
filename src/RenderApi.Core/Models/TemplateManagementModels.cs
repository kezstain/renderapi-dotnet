using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RenderApi.Core.Models;

/// <summary>
/// Create a template through the template management API (<c>POST /api/templates</c>): text (plain text
/// or HTML), boolean, or a PDF designed in HTML. PDF templates from a file use <c>POST /api/templates/pdf</c>.
/// </summary>
public class CreateTemplateRequest
{
    /// <summary>Template name (≤ 100 characters).</summary>
    public string Name { get; set; } = "";

    /// <summary>"text" (plain text or HTML), "boolean", or "pdf" with <see cref="Source"/> "html".</summary>
    public string Type { get; set; } = "text";

    /// <summary>For "pdf": "html" to design it in HTML. (A PDF from a file is created with <c>POST /api/templates/pdf</c>.)</summary>
    public string? Source { get; set; }

    /// <summary>A sample of the JSON you'll render with — shown in the portal editor and used to test. Optional.</summary>
    public JsonElement? JsonModel { get; set; }

    /// <summary>Text and HTML PDF: the default content (Handlebars), e.g. "Hello {{FirstName}}" or the page's HTML and CSS.</summary>
    public string? Content { get; set; }

    /// <summary>Text and HTML PDF: a published skin id (from <c>GET /api/skins</c>) to wrap the content in — a letterhead for a PDF.</summary>
    public string? SkinId { get; set; }

    /// <summary>Text and HTML PDF: extra alternatives, checked in order before the default. Each needs a filter, or a share to be an A/B variant.</summary>
    public List<AlternativeRequest>? Alternatives { get; set; }

    /// <summary>Boolean: the rules, checked in order; the template answers true with the first that matches.</summary>
    public List<RuleRequest>? Rules { get; set; }

    /// <summary>
    /// A/B split: the field in the render data that identifies a person (e.g. ".CustomerId"). Needed when
    /// an alternative or rule has a share: shares divide everyone no filter matched, the same person always
    /// getting the same one; the default gets the rest.
    /// </summary>
    public string? SplitBy { get; set; }

    /// <summary>HTML PDF: paper, orientation, margins, header and footer. Left out: A4 portrait, 15 mm margins, none.</summary>
    public TemplatePageSetup? PageSetup { get; set; }

    /// <summary>Publish straight away (otherwise it's a draft — render with <c>?draft=true</c> to check it first).</summary>
    public bool Publish { get; set; }
}

/// <summary>Change a template (<c>PUT /api/templates/{id}</c>). Leave a property out (null) to keep what's there.</summary>
public class UpdateTemplateRequest
{
    public string? Name { get; set; }
    public JsonElement? JsonModel { get; set; }

    /// <summary>Text and HTML PDF: the default alternative's content.</summary>
    public string? Content { get; set; }

    /// <summary>Text and HTML PDF: skin for the default alternative; "" removes it.</summary>
    public string? SkinId { get; set; }

    /// <summary>
    /// Text and HTML PDF: replaces all non-default alternatives ([] removes them). One named like an existing
    /// alternative updates it in place, keeping its published versions (and its content / skin when left out).
    /// </summary>
    public List<AlternativeRequest>? Alternatives { get; set; }

    /// <summary>Boolean: replaces all rules (one named like an existing rule updates it in place).</summary>
    public List<RuleRequest>? Rules { get; set; }

    /// <summary>A/B split field (e.g. ".CustomerId"); "" removes it.</summary>
    public string? SplitBy { get; set; }

    /// <summary>HTML PDF: the whole page setup, replacing the draft's.</summary>
    public TemplatePageSetup? PageSetup { get; set; }
}

/// <summary>An alternative of a text or HTML PDF template.</summary>
public class AlternativeRequest
{
    public string Name { get; set; } = "";

    /// <summary>When this alternative is used, e.g. ".Country = 'AU' &amp; .Total > 100". Leave out with a share.</summary>
    public string? Filter { get; set; }

    /// <summary>A/B variant instead of a filter: the percentage (1–100) of everyone no filter matched, split by the template's splitBy.</summary>
    public int? Share { get; set; }

    /// <summary>Its content (Handlebars); null = unchanged for an existing alternative of this name, else a copy of the default content.</summary>
    public string? Content { get; set; }

    public string? SkinId { get; set; }
}

/// <summary>A rule of a boolean template.</summary>
public class RuleRequest
{
    public string Name { get; set; } = "";

    /// <summary>When the rule answers true. Leave out with a share.</summary>
    public string? Filter { get; set; }

    /// <summary>Gradual rollout instead of a filter: true for this percentage (1–100) of everyone, split by splitBy.</summary>
    public int? Share { get; set; }
}

/// <summary>
/// How a PDF template designed in HTML is laid out on pages. Sent whole: properties left out take their
/// defaults (A4, portrait, 15 mm margins, no header or footer).
/// </summary>
public class TemplatePageSetup
{
    /// <summary>"A4" (default), "Letter", "Legal", "A3" or "A5".</summary>
    public string Paper { get; set; } = "A4";

    public bool Landscape { get; set; }

    /// <summary>Margins in millimetres, 0–100 each. Always sent, so 0 isn't mistaken for "left out".</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)] public double MarginTop { get; set; } = 15;
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)] public double MarginRight { get; set; } = 15;
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)] public double MarginBottom { get; set; } = 15;
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)] public double MarginLeft { get; set; } = 15;

    /// <summary>
    /// Plain text across the top / bottom of every page (≤ 200 characters): <c>{page}</c> and <c>{pages}</c>
    /// number the pages and <c>{{Field}}</c> fills values from the render data. Null for none.
    /// </summary>
    public string? Header { get; set; }
    public string? Footer { get; set; }
}
