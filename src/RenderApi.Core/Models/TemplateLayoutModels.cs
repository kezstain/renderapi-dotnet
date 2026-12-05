using System;
using System.Collections.Generic;

namespace RenderApi.Core.Models;

// Everything is in PDF points (1/72 inch) on a 0-based page, from the page's top-left corner
// with y growing downward — the same frame as express-render mappings.

/// <summary>Where a PDF template's data goes: form fields, boxes drawn on the page, repeating sections.</summary>
public class TemplateLayout
{
    /// <summary>Form fields of the PDF filled from a JSON path. Unlisted fields still fill by matching their name to a top-level JSON key.</summary>
    public List<LayoutField> Fields { get; set; } = new List<LayoutField>();

    /// <summary>Text or images drawn in a box on a page (for PDFs without form fields, or extra values).</summary>
    public List<LayoutBox> Boxes { get; set; } = new List<LayoutBox>();

    /// <summary>Line items: one row per element of a JSON array.</summary>
    public List<LayoutSection> Sections { get; set; } = new List<LayoutSection>();
}

/// <summary>A PDF form field filled from a JSON path.</summary>
public class LayoutField
{
    /// <summary>The PDF form field's name (as listed by the layout's <c>formFields</c>).</summary>
    public string Name { get; set; } = "";

    /// <summary>JSON path of the value, e.g. "Customer.Name" or "Items[0].Qty".</summary>
    public string Path { get; set; } = "";

    /// <summary>Points; 0 = automatic.</summary>
    public float FontSize { get; set; }

    /// <summary>left, center or right.</summary>
    public string Align { get; set; } = "left";
}

/// <summary>
/// A value drawn in a box on a page: text, or an image when the value is a base64 image
/// (a data URI such as a signature), fitted to the box.
/// </summary>
public class LayoutBox
{
    /// <summary>JSON path of the value.</summary>
    public string Path { get; set; } = "";

    /// <summary>0-based page.</summary>
    public int Page { get; set; }

    /// <summary>Left edge, points from the page's left.</summary>
    public float X { get; set; }

    /// <summary>Top edge, points from the page's top.</summary>
    public float Y { get; set; }

    /// <summary>Width in points.</summary>
    public float Width { get; set; }

    /// <summary>Height in points.</summary>
    public float Height { get; set; }

    /// <summary>Points; 0 = fit to the box height.</summary>
    public float FontSize { get; set; }

    /// <summary>left, center or right.</summary>
    public string Align { get; set; } = "left";

    /// <summary>Draw on every page of the output (including pages a flowing section adds), at the same place.</summary>
    public bool EveryPage { get; set; }
}

/// <summary>Line items: one row per element of a JSON array.</summary>
public class LayoutSection
{
    /// <summary>JSON path of the array, e.g. "Order.Items".</summary>
    public string Path { get; set; } = "";

    /// <summary>
    /// "region": rows are drawn inside the box (from its top, one row height apart) and stop at
    /// its bottom. "slice": the box's top edge is an insertion line and its height is one row —
    /// rows are inserted there and everything below is pushed down, continuing onto new pages.
    /// </summary>
    public string Mode { get; set; } = "region";

    /// <summary>0-based page.</summary>
    public int Page { get; set; }

    /// <summary>Left edge, points.</summary>
    public float X { get; set; }

    /// <summary>Top edge, points.</summary>
    public float Y { get; set; }

    /// <summary>Width in points.</summary>
    public float Width { get; set; }

    /// <summary>Height in points.</summary>
    public float Height { get; set; }

    /// <summary>Region mode: points between rows (0 = 18). Ignored for slice (the box height is the row).</summary>
    public float RowHeight { get; set; }

    /// <summary>Items side by side per row: the box's width splits into this many cells. Default 1.</summary>
    public int ItemsPerRow { get; set; } = 1;

    /// <summary>Most rows to draw; 0 = no limit (rendering stops at 1,000 regardless).</summary>
    public int MaxRows { get; set; }

    /// <summary>Slice: repeat the part of the page above the insertion line on continuation pages.</summary>
    public bool RepeatHeader { get; set; }

    /// <summary>Slice, optional: y (points, same page) where content that follows the rows (totals) ends.</summary>
    public float? FooterEnd { get; set; }

    /// <summary>Slice, optional: y (points, same page) below which content stays at the bottom of every page.</summary>
    public float? BottomBand { get; set; }

    /// <summary>The values drawn in each row.</summary>
    public List<LayoutColumn> Columns { get; set; } = new List<LayoutColumn>();
}

/// <summary>A value drawn in each row of a section.</summary>
public class LayoutColumn
{
    /// <summary>Path inside each array element, e.g. "Name" or "Product.Sku"; "" = the element itself.</summary>
    public string Path { get; set; } = "";

    /// <summary>Left edge on the page, in points (absolute, not relative to the section).</summary>
    public float X { get; set; }

    /// <summary>Width in points.</summary>
    public float Width { get; set; }

    /// <summary>Offset below the row's top, points (0 = top of the row).</summary>
    public float Y { get; set; }

    /// <summary>Points; 0 = the rest of the row height.</summary>
    public float Height { get; set; }

    /// <summary>Points; 0 = automatic.</summary>
    public float FontSize { get; set; }

    /// <summary>left, center or right.</summary>
    public string Align { get; set; } = "left";
}

/// <summary>
/// A PDF template's layout in points, with what it can be placed on — from
/// <c>GET /api/templates/{id}/layout</c> and the PDF template management endpoints.
/// </summary>
public class TemplateLayoutResponse
{
    /// <summary>Encoded template ID.</summary>
    public string TemplateId { get; set; } = "";

    /// <summary>The alternative this layout belongs to.</summary>
    public int AlternativeId { get; set; }

    /// <summary>The published version shown, or null for the draft.</summary>
    public int? VersionId { get; set; }

    /// <summary>Page sizes in points, in order (page 0 first).</summary>
    public List<LayoutPage> Pages { get; set; } = new List<LayoutPage>();

    /// <summary>The PDF's own form fields — fill them by name through <c>layout.fields</c>.</summary>
    public List<LayoutFormField> FormFields { get; set; } = new List<LayoutFormField>();

    /// <summary>Where the data goes.</summary>
    public TemplateLayout Layout { get; set; } = new TemplateLayout();
}

/// <summary>A page's size in points.</summary>
public class LayoutPage
{
    /// <summary>0-based page.</summary>
    public int Page { get; set; }

    /// <summary>Width in points.</summary>
    public float Width { get; set; }

    /// <summary>Height in points.</summary>
    public float Height { get; set; }
}

/// <summary>A form field in the PDF, with where it sits.</summary>
public class LayoutFormField
{
    /// <summary>The field's name.</summary>
    public string Name { get; set; } = "";

    /// <summary>Text, Checkbox, Radio, Combo, List, Signature or Unknown.</summary>
    public string Type { get; set; } = "";

    /// <summary>0-based page.</summary>
    public int Page { get; set; }

    /// <summary>Left edge, points.</summary>
    public float X { get; set; }

    /// <summary>Top edge, points.</summary>
    public float Y { get; set; }

    /// <summary>Width in points.</summary>
    public float Width { get; set; }

    /// <summary>Height in points.</summary>
    public float Height { get; set; }
}

/// <summary>A published version of a template, from <c>GET /api/templates/{id}/versions</c>.</summary>
public class TemplateApiVersion
{
    /// <summary>Version ID — pass as <c>version</c> to render or lay out exactly this version.</summary>
    public int Id { get; set; }

    /// <summary>When it was published (UTC).</summary>
    public DateTime? PublishedAt { get; set; }

    /// <summary>Who published it: a portal user's email or "API key: name"; null if unknown.</summary>
    public string? PublishedBy { get; set; }

    /// <summary>True for the version that renders now.</summary>
    public bool IsLive { get; set; }
}

/// <summary>Options for <c>RenderPdfAsync</c>.</summary>
public class PdfRenderOptions
{
    /// <summary>Render this published version instead of the live one (from <c>ListTemplateVersionsAsync</c> or <c>TemplateApiDetail.PublishedVersionId</c>).</summary>
    public int? VersionId { get; set; }

    /// <summary>Text drawn diagonally across every page.</summary>
    public PdfWatermark? Watermark { get; set; }

    /// <summary>
    /// Refuse data that's missing fields of the template's JSON model instead of rendering them empty: the
    /// render throws a <c>RenderApiClientException</c> (status 400) whose message lists each field. Recommended for data an AI model writes.
    /// </summary>
    public bool Strict { get; set; }
}
