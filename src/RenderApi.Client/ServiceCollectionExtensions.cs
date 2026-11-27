using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RenderApi.Core.Services;

namespace RenderApi.Client;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddRenderApiClient(
        this IServiceCollection services,
        Action<RenderApiClientOptions> configure)
    {
        services.Configure(configure);
        RegisterServices(services);
        return services;
    }

    public static IServiceCollection AddRenderApiClient(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<RenderApiClientOptions>(configuration);
        RegisterServices(services);
        return services;
    }

    private static void RegisterServices(IServiceCollection services)
    {
        // Certificates are validated normally; AcceptAnyServerCertificate is a local-dev opt-in.
        services.AddHttpClient("RenderApiClient")
            .ConfigurePrimaryHttpMessageHandler(sp =>
            {
                var handler = new HttpClientHandler();
                if (sp.GetRequiredService<IOptions<RenderApiClientOptions>>().Value.AcceptAnyServerCertificate)
                    handler.ServerCertificateCustomValidationCallback =
                        HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
                return handler;
            });

        services.AddSingleton<IRenderService, RenderService>();
        services.AddSingleton<IFilterExpressionEvaluator, FilterExpressionEvaluator>();
        services.AddSingleton<UsageCollector>();
        services.AddSingleton<IRenderApiClient, RenderApiClient>();

        // Conditionally register the usage reporting background service
        services.AddHostedService<UsageReportingServiceRegistrar>();
    }
}

/// <summary>
/// Wrapper that starts the real <see cref="UsageReportingService"/> only when
/// <see cref="RenderApiClientOptions.EnableUsageReporting"/> is true.
/// This avoids starting a timer and HTTP client when usage reporting is disabled.
/// </summary>
internal sealed class UsageReportingServiceRegistrar : Microsoft.Extensions.Hosting.IHostedService
{
    private readonly UsageReportingService? _inner;

    public UsageReportingServiceRegistrar(IServiceProvider sp)
    {
        var options = sp.GetRequiredService<IOptions<RenderApiClientOptions>>().Value;
        if (options.EnableUsageReporting)
        {
            _inner = ActivatorUtilities.CreateInstance<UsageReportingService>(sp);
        }
    }

    public Task StartAsync(CancellationToken ct) => _inner?.StartAsync(ct) ?? Task.CompletedTask;
    public Task StopAsync(CancellationToken ct) => _inner?.StopAsync(ct) ?? Task.CompletedTask;
}
