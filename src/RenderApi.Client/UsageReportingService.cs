using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RenderApi.Core.Models;

namespace RenderApi.Client;

/// <summary>
/// Background service that periodically harvests accumulated usage data from
/// <see cref="UsageCollector"/> and POSTs it to the RenderApi server.
/// </summary>
internal sealed class UsageReportingService : IHostedService, IDisposable
{
    private readonly UsageCollector _collector;
    private readonly IHttpClientFactory _httpFactory;
    private readonly RenderApiClientOptions _options;
    private readonly ILogger<UsageReportingService> _logger;
    private Timer? _timer;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public UsageReportingService(
        UsageCollector collector,
        IHttpClientFactory httpFactory,
        IOptions<RenderApiClientOptions> options,
        ILogger<UsageReportingService> logger)
    {
        _collector = collector;
        _httpFactory = httpFactory;
        _options = options.Value;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation(
            "UsageReportingService started — reporting every {Interval}",
            _options.UsageReportInterval);

        _timer = new Timer(FlushCallback, null, _options.UsageReportInterval, _options.UsageReportInterval);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _timer?.Change(Timeout.Infinite, 0);

        // Final flush on shutdown
        _ = FlushAsync();
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        _timer?.Dispose();
    }

    private void FlushCallback(object? state)
    {
        _ = FlushAsync();
    }

    private async Task FlushAsync()
    {
        List<UsageReportEntry>? entries = null;
        try
        {
            entries = _collector.Harvest();
            if (entries.Count == 0)
                return;

            var request = new UsageReportRequest { Entries = entries };
            var json = JsonSerializer.Serialize(request, JsonOpts);

            using var client = _httpFactory.CreateClient("RenderApiClient");
            client.DefaultRequestHeaders.Add("X-Api-Key", _options.ApiKey);

            var content = new StringContent(json, Encoding.UTF8, "application/json");
            var response = await client.PostAsync($"{_options.BaseUrl}/api/usage", content);

            if (response.IsSuccessStatusCode)
            {
                _logger.LogDebug("Usage report sent: {Count} entries", entries.Count);
            }
            else
            {
                _logger.LogWarning(
                    "Usage report failed with status {StatusCode} — merging {Count} entries back",
                    (int)response.StatusCode, entries.Count);
                _collector.Merge(entries);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Usage report send failed — merging {Count} entries back",
                entries?.Count ?? 0);
            if (entries != null && entries.Count > 0)
                _collector.Merge(entries);
        }
    }
}
