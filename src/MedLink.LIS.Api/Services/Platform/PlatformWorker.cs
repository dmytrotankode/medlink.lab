// Фоновий обробник платформи (Lab:PlatformWorker=true, увімкнено в appsettings.json): запис версії при старті (журнал оновлень, FR-TND-021), копія за розкладом (FR-TND-005),
// скидання лічильників використання в БД (FR-TND-038). У середовищі Testing вимкнений (тести викликають служби напряму).
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Tenancy;

namespace MedLink.LIS.Api.Services.Platform;

public sealed class PlatformWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly IHostEnvironment _env;
    private readonly IConfiguration _config;
    private readonly ILogger<PlatformWorker> _log;

    public PlatformWorker(IServiceScopeFactory scopes, IHostEnvironment env, IConfiguration config, ILogger<PlatformWorker> log)
    {
        _scopes = scopes; _env = env; _config = config; _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // вмикається Lab:PlatformWorker=true (так в appsettings.json; у тестах вимкнено): копії за розкладом, запис версії при старті, скидання лічильників використання
        if (_config.GetValue<bool?>("Lab:PlatformWorker") != true) return;
        try { await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken); } catch (OperationCanceledException) { return; }
        var first = true;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var startup = first;
                first = false;
                await PlatformTenantLoop.ForEachTenantAsync(_scopes, _log, "платформа", async ct =>
                {
                    using var scope = _scopes.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                    await db.RunInTenantAsync(async () =>
                    {
                        if (startup) await scope.ServiceProvider.GetRequiredService<SystemUpdateService>().RecordStartupAsync(null, ct);
                        await scope.ServiceProvider.GetRequiredService<DbMaintenanceService>().RunScheduledAsync(ct);
                        await scope.ServiceProvider.GetRequiredService<LicensingService>().FlushAsync(ct);
                    }, ct);
                    return 0;
                }, stoppingToken);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { _log.LogError(ex, "Помилка проходу платформного обробника"); }
            try { await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken); } catch (OperationCanceledException) { break; }
        }
    }
}
