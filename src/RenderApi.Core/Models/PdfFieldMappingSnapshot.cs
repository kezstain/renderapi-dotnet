using System.Collections.Generic;

namespace RenderApi.Core.Models;

/// <summary>
/// Lightweight DTO for serializing PDF field mappings.
/// Shared between Web (publishing snapshots) and Client (local rendering).
/// </summary>
public class PdfFieldMappingSnapshot
{
    public string FieldName { get; set; } = string.Empty;
    public string FieldType { get; set; } = "Text";
    public int Page { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Width { get; set; }
    public float Height { get; set; }
    public string? JsonPropertyPath { get; set; }
    public float FontSize { get; set; }
    public string Alignment { get; set; } = "Left";
}

/// <summary>
/// A custom field dragged onto the PDF canvas by the user. Coordinates are percentages
/// of the total overlay (x/width = % of page width, y/height = % of stacked page height).
/// </summary>
public class PdfOverlayRegion
{
    public string Field { get; set; } = string.Empty;
    public float X { get; set; }
    public float Y { get; set; }
    public float Width { get; set; }
    public float Height { get; set; }
    public float FontSize { get; set; }
    public string Alignment { get; set; } = "Left";

    /// <summary>
    /// Stamp this field on every page of the output (including pages added by slice-mode
    /// repeats) at the same position relative to the page. Y is taken relative to the page
    /// the field was placed on.
    /// </summary>
    public bool RepeatOnEveryPage { get; set; }
}

/// <summary>
/// A repeating line-item section drawn onto the PDF canvas, bound to a JSON array.
/// Coordinates use the same percentage frame as <see cref="PdfOverlayRegion"/>.
/// Mode "Region": rows are stamped inside the rectangle and stop at its bottom edge.
/// Mode "Slice": the rectangle's top edge is an insertion line — one row of column
/// values per item is inserted there (the rectangle's height is the row height;
/// nothing from the page is cloned), and everything below the line is pushed down,
/// paginating onto continuation pages.
/// </summary>
public class PdfRepeatRegion
{
    /// <summary>Dot path to the JSON array, nesting allowed (e.g. "Order.Items").</summary>
    public string ArrayPath { get; set; } = string.Empty;

    /// <summary>"Region" (fixed rectangle) or "Slice" (insert rows at a line, flowing).</summary>
    public string Mode { get; set; } = "Region";

    public float X { get; set; }
    public float Y { get; set; }
    public float Width { get; set; }
    public float Height { get; set; }

    /// <summary>Row height in PDF points. Ignored in Slice mode (the rectangle's height is one row).</summary>
    public float RowHeightPt { get; set; }

    /// <summary>Slice mode: repeat the header band (and its field values) on continuation pages. Off by default.</summary>
    public bool RepeatHeader { get; set; }

    /// <summary>
    /// Slice mode: where the flowing footer ends, as % of total stacked height (same frame
    /// as <see cref="Y"/>). Content between the insertion line and this line (totals etc.)
    /// flows down after the last row. 0 = the flowing footer extends to the page-bottom band.
    /// </summary>
    public float FooterEndY { get; set; }

    /// <summary>
    /// Slice mode: where the page-bottom band starts, as % of total stacked height. Content
    /// below this line (legal lines, page footers) stays anchored at its original position
    /// on every page, and rows may flow into the whitespace above it. 0 = no bottom band.
    /// </summary>
    public float BottomBandY { get; set; }

    /// <summary>Safety cap on rendered rows. 0 = no explicit cap. With multiple
    /// columns across, this caps rows of items (ColumnCount items per row).</summary>
    public int MaxRows { get; set; }

    /// <summary>
    /// Items laid out side by side per row. The section's width divides into this many
    /// equal cells; items fill left-to-right, then move down one row height. Columns are
    /// defined relative to the first (leftmost) cell and repeat per cell. 1 = one item
    /// per row (default).
    /// </summary>
    public int ColumnCount { get; set; } = 1;

    /// <summary>
    /// Editor behaviour: when true (default), dropped columns are pinned to the top of the
    /// row at full row height (their Y/Height stay 0). When false, columns are freely
    /// placed/sized within the row. The renderer always honours each column's Y/Height.
    /// </summary>
    public bool SnapColumns { get; set; } = true;

    public List<PdfRepeatColumn> Columns { get; set; } = [];
}

/// <summary>A column inside a repeat region, bound to a property of each array item.</summary>
public class PdfRepeatColumn
{
    /// <summary>Dot path within each array item, nesting allowed (e.g. "Product.Name"). Empty = the item itself (primitive arrays).</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>Left edge as % of page width (same frame as overlay X).</summary>
    public float X { get; set; }

    /// <summary>Width as % of page width.</summary>
    public float Width { get; set; }

    /// <summary>Offset from the row's top edge in PDF points. 0 = top of the row.</summary>
    public float Y { get; set; }

    /// <summary>Height in PDF points. 0 = the remaining row height below <see cref="Y"/>.</summary>
    public float Height { get; set; }

    public float FontSize { get; set; }
    public string Alignment { get; set; } = "Left";
}
