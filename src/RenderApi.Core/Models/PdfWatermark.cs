namespace RenderApi.Core.Models;

/// <summary>
/// A watermark you ask for on a rendered PDF — e.g. "DRAFT", "COPY", "CONFIDENTIAL" — drawn
/// diagonally across every page, sized to fit. Free; doesn't change what counts as a render.
/// </summary>
public class PdfWatermark
{
    /// <summary>The text: 1–50 characters of Latin-1 — letters (accents included), digits, punctuation; no € or long dashes.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>Colour as hex, "#RRGGBB" (default "#808080", grey).</summary>
    public string? Color { get; set; }

    /// <summary>Opacity from 0.05 (faint) to 1 (solid); default 0.2.</summary>
    public double? Opacity { get; set; }
}
