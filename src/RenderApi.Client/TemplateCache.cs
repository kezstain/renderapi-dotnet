using System.Collections.Concurrent;
using RenderApi.Core.Models;

namespace RenderApi.Client;

internal sealed class TemplateCache
{
    private readonly ConcurrentDictionary<string, CacheEntry<TemplateBundleResponse>> _templates = new();
    private readonly ConcurrentDictionary<string, CacheEntry<List<FilterListApiItem>>> _filterLists = new();

    public TemplateBundleResponse? GetTemplate(string templateId, TimeSpan ttl)
    {
        if (_templates.TryGetValue(templateId, out var entry) && !entry.IsExpired(ttl))
            return entry.Value;
        return null;
    }

    /// <summary>The last bundle fetched, however old — the fallback when the API can't be reached.</summary>
    public TemplateBundleResponse? GetTemplateAnyAge(string templateId) =>
        _templates.TryGetValue(templateId, out var entry) ? entry.Value : null;

    public void SetTemplate(string templateId, TemplateBundleResponse bundle)
    {
        _templates[templateId] = new CacheEntry<TemplateBundleResponse>(bundle);
    }

    public void ExtendTemplate(string templateId)
    {
        if (_templates.TryGetValue(templateId, out var entry))
            entry.Touch();
    }

    public List<FilterListApiItem>? GetFilterLists(TimeSpan ttl)
    {
        if (_filterLists.TryGetValue("_all", out var entry) && !entry.IsExpired(ttl))
            return entry.Value;
        return null;
    }

    /// <summary>The last filter lists fetched, however old — the fallback when the API can't be reached.</summary>
    public List<FilterListApiItem>? GetFilterListsAnyAge() =>
        _filterLists.TryGetValue("_all", out var entry) ? entry.Value : null;

    public void SetFilterLists(List<FilterListApiItem> lists)
    {
        _filterLists["_all"] = new CacheEntry<List<FilterListApiItem>>(lists);
    }

    public void InvalidateFilterLists() => _filterLists.Clear();

    public void Invalidate(string? templateId = null)
    {
        if (templateId != null)
        {
            _templates.TryRemove(templateId, out _);
        }
        else
        {
            _templates.Clear();
            _filterLists.Clear();
        }
    }

    private sealed class CacheEntry<T>
    {
        public T Value { get; }
        private DateTime _fetchedAt;

        public CacheEntry(T value)
        {
            Value = value;
            _fetchedAt = DateTime.UtcNow;
        }

        public bool IsExpired(TimeSpan ttl) => DateTime.UtcNow - _fetchedAt > ttl;

        public void Touch() => _fetchedAt = DateTime.UtcNow;
    }
}
