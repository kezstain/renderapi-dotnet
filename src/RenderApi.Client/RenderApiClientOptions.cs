namespace RenderApi.Client;

/// <summary>Settings for <see cref="IRenderApiClient"/>.</summary>
public class RenderApiClientOptions
{
    /// <summary>The Render API host, e.g. <c>https://renderapi.com</c> (no trailing slash).</summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>Your API key (sent as the <c>X-Api-Key</c> header). Keep it server-side.</summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>How long a downloaded template bundle is reused before checking for changes. Default: 5 minutes.</summary>
    public TimeSpan CacheDuration { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Render draft content instead of the published version.</summary>
    public bool UseDraft { get; set; }

    /// <summary>
    /// Where text and boolean templates are rendered. <c>true</c> (default): locally, from a
    /// cached template bundle — no API call per render, and local renders don't count towards
    /// your plan's render allowance (each bundle download counts a tenth of a render; the bundle is
    /// downloaded again only after the template changes). <c>false</c>: every render calls the API
    /// (<c>POST /api/templates/{id}/render</c>), so the result always reflects the latest
    /// published content. PDFs are always rendered by the API.
    /// </summary>
    public bool RenderLocally { get; set; } = true;

    /// <summary>
    /// When true, the client library collects render counts and periodically
    /// sends usage reports to the API (POST /api/usage). Default: false.
    /// Only local renders are reported — API renders are counted by the server.
    /// </summary>
    public bool EnableUsageReporting { get; set; }

    /// <summary>
    /// How often accumulated usage data is flushed to the API.
    /// Default: 5 minutes. Only relevant when <see cref="EnableUsageReporting"/> is true.
    /// </summary>
    public TimeSpan UsageReportInterval { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Skip HTTPS certificate validation. Local development only (e.g. a self-signed
    /// <c>https://localhost</c> certificate) — never enable this in production.
    /// </summary>
    public bool AcceptAnyServerCertificate { get; set; }
}
