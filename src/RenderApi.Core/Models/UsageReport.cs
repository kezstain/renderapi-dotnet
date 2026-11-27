using System;
using System.Collections.Generic;

namespace RenderApi.Core.Models;

/// <summary>
/// A single usage entry representing aggregated render counts for a template + alternative
/// over a specific time period.
/// </summary>
public class UsageReportEntry
{
    /// <summary>Sqid-encoded template ID.</summary>
    public string TemplateId { get; set; } = string.Empty;

    /// <summary>Name of the alternative that was selected.</summary>
    public string AlternativeName { get; set; } = string.Empty;

    /// <summary>Whether the render was performed via API or Client library.</summary>
    public RenderSource Source { get; set; }

    /// <summary>Output type: Text, Pdf, or Boolean.</summary>
    public string OutputType { get; set; } = string.Empty;

    /// <summary>Number of renders in this period.</summary>
    public int Count { get; set; }

    /// <summary>Start of the aggregation window (UTC).</summary>
    public DateTime PeriodStart { get; set; }

    /// <summary>End of the aggregation window (UTC).</summary>
    public DateTime PeriodEnd { get; set; }
}

/// <summary>
/// Batch of usage entries sent by the client library to the API.
/// </summary>
public class UsageReportRequest
{
    public List<UsageReportEntry> Entries { get; set; } = new();
}
