using System.Collections.Concurrent;
using RenderApi.Core.Models;

namespace RenderApi.Client;

/// <summary>
/// Thread-safe in-memory counter that accumulates render usage events.
/// Periodically harvested by <see cref="UsageReportingService"/>.
/// </summary>
internal sealed class UsageCollector
{
    private ConcurrentDictionary<UsageKey, int> _counters = new();
    private DateTime _periodStart = DateTime.UtcNow;

    /// <summary>Record a single render event (thread-safe, lock-free).</summary>
    public void Record(string templateId, string alternativeName, string outputType)
    {
        var key = new UsageKey(templateId, alternativeName, outputType);
        _counters.AddOrUpdate(key, 1, (_, count) => count + 1);
    }

    /// <summary>
    /// Atomically swap the counter dictionary and return accumulated entries with period timestamps.
    /// If the POST fails, callers can call <see cref="Merge"/> to re-add entries for the next cycle.
    /// </summary>
    public List<UsageReportEntry> Harvest()
    {
        var snapshot = Interlocked.Exchange(ref _counters, new ConcurrentDictionary<UsageKey, int>());
        var periodEnd = DateTime.UtcNow;
        var periodStart = _periodStart;
        _periodStart = periodEnd;

        if (snapshot.IsEmpty)
            return new List<UsageReportEntry>();

        return snapshot.Select(kvp => new UsageReportEntry
        {
            TemplateId = kvp.Key.TemplateId,
            AlternativeName = kvp.Key.AlternativeName,
            Source = RenderSource.Client,
            OutputType = kvp.Key.OutputType,
            Count = kvp.Value,
            PeriodStart = periodStart,
            PeriodEnd = periodEnd
        }).ToList();
    }

    /// <summary>
    /// Merge entries back into the collector (e.g. after a failed POST).
    /// Counts are added to any existing counters for the same key.
    /// </summary>
    public void Merge(List<UsageReportEntry> entries)
    {
        foreach (var entry in entries)
        {
            var key = new UsageKey(entry.TemplateId, entry.AlternativeName, entry.OutputType);
            _counters.AddOrUpdate(key, entry.Count, (_, existing) => existing + entry.Count);
        }
    }

    private readonly record struct UsageKey(
        string TemplateId,
        string AlternativeName,
        string OutputType);
}
