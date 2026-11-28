using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Integ;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MedLink.LIS.Api.Services.Platform;

public static class PlatformRegistration
{
    /// <summary>
    /// Пакет 3.10 «Платформа»: моніторинг і метрики Prometheus, обслуговування БД, оновлення, ліцензування й облік, звернення до підтримки,
    /// боти підтримки, звірка парку приладів, міграція з TerraLab. Усе, що працює у фоні або змінює обробку запитів, вимкнене в конфігурації за замовчуванням:
    /// Monitoring:WorkerEnabled, Lab:PlatformWorker, Lab:License:Tracking, Monitoring:MetricsToken (порожньо — /metrics повертає 404).
    /// </summary>
    public static IServiceCollection AddPlatformServices(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(sp => MonitoringOptions.From(sp.GetRequiredService<IConfiguration>()));
        services.AddSingleton<ApiMetrics>();
        services.AddScoped<MonitoringService>();
        services.AddHostedService<MonitoringWorker>();
        services.AddSingleton<UsageTracker>();
        services.AddScoped<DbMaintenanceService>();
        services.AddScoped<SystemUpdateService>();
        services.AddScoped<SupportRequestService>();
        services.AddScoped<LicensingService>();
        services.AddHttpClient(SystemUpdateService.FeedClientName);
        services.AddHostedService<PlatformWorker>();
        services.AddHttpClient(TelegramSupportChannel.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(15));
        services.AddHttpClient(ViberSupportChannel.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(15));
        services.AddSingleton<ISupportChannel, TelegramSupportChannel>();
        services.AddSingleton<ISupportChannel, ViberSupportChannel>();
        services.AddScoped<TerraLabMigrationService>();
        services.AddScoped<SupportBotService>();
        services.AddScoped<FleetCheckService>();
        return services;
    }

    /// <summary>
    /// Метрики Prometheus (FR-GAP-074): лише з токеном Monitoring:MetricsToken (Authorization: Bearer токен або ?token=); без токена в конфігурації — 404.
    /// </summary>
    public static void MapPlatformEndpoints(WebApplication app)
    {
        app.MapGet("/metrics", async (HttpContext http, MonitoringOptions monitoring) =>
        {
            if (string.IsNullOrWhiteSpace(monitoring.MetricsToken)) return Results.NotFound();
            var header = http.Request.Headers.Authorization.ToString();
            var supplied = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header[7..].Trim() : http.Request.Query["token"].ToString();
            if (!System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(supplied), System.Text.Encoding.UTF8.GetBytes(monitoring.MetricsToken)))
                return Results.Unauthorized();
            var body = await PrometheusMetrics.RenderAsync(http.RequestServices, http.RequestAborted);
            return Results.Text(body, "text/plain; version=0.0.4; charset=utf-8");
        });
    }
}
