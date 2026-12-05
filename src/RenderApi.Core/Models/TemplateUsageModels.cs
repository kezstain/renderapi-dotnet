using System;
using System.Collections.Generic;

namespace RenderApi.Core.Models;

/// <summary>
/// Response of <c>GET /api/usage/templates</c>: how many times each template, and each of its
/// alternatives, was rendered over a date range — what an A/B test needs to see how traffic split.
/// </summary>
public class TemplateUsageReport
{
    /// <summary>First day counted (UTC date).</summary>
    public DateTime From { get; set; }

    /// <summary>Last day counted, inclusive (UTC date).</summary>
    public DateTime To { get; set; }

    /// <summary>Templates with at least one render in the range, most rendered first.</summary>
    public List<TemplateUsageItem> Templates { get; set; } = new();
}

/// <summary>One template's renders over the range.</summary>
public class TemplateUsageItem
{
    /// <summary>The template id.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>The template's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Output type: Text, Pdf or Boolean.</summary>
    public string OutputType { get; set; } = string.Empty;

    /// <summary>Renders of every alternative.</summary>
    public int Renders { get; set; }

    /// <summary>Renders per alternative, most rendered first.</summary>
    public List<AlternativeUsageItem> Alternatives { get; set; } = new();
}

/// <summary>One alternative's renders over the range.</summary>
public class AlternativeUsageItem
{
    /// <summary>The alternative's name, as the <c>X-RenderApi-Alternative</c> header gave it.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Renders of this alternative (each render counts 1, whatever its plan weight).</summary>
    public int Renders { get; set; }

    /// <summary>Of those, rendered by the API.</summary>
    public int Api { get; set; }

    /// <summary>Of those, rendered locally by the .NET client (reported by it when usage reporting is on).</summary>
    public int Client { get; set; }

    /// <summary>This alternative's share of the template's renders, in percent (one decimal).</summary>
    public decimal Percent { get; set; }
}
