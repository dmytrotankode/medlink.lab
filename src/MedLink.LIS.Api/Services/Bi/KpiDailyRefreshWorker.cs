// Фонова актуалізація добових агрегатів lab_kpi_daily (FR-PERF-028): при старті й далі за розкладом по кожній організації
// перебудовує попередню й поточну добу; порожню таблицю заповнює за 90 діб. GET kpi/trends лише читає агрегати.
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Bi;

public sealed class KpiDailyRefreshWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly IHostEnvironment _env;
    private readonly IConfiguration _config;
    private readonly ILogger<KpiDailyRefreshWorker> _log;

    public KpiDailyRefreshWorker(IServiceScopeFactory scopes, IHostEnvironment env, IConfiguration config, ILogger<KpiDailyRefreshWorker> log)
    { _scopes = scopes; _env = env; _config = config; _log = log; }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!(_config.GetValue<bool?>("Lab:KpiDaily:WorkerEnabled") ?? !_env.IsEnvironment("Testing"))) return;
        var startup = TimeSpan.FromSeconds(Math.Max(0, _config.GetValue<int?>("Lab:KpiDaily:StartupDelaySeconds") ?? 20));
        var interval = TimeSpan.FromMinutes(Math.Max(1, _config.GetValue<int?>("Lab:KpiDaily:IntervalMinutes") ?? 15));
        try { await Task.Delay(startup, stoppingToken); } catch (OperationCanceledException) { return; }
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await RunAsync(stoppingToken); }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { _log.LogError(ex, "Помилка актуалізації добових агрегатів показників"); }
            try { await Task.Delay(interval, stoppingToken); } catch (OperationCanceledException) { break; }
        }
    }

    /// <summary>Один прохід по всіх організаціях; збій однієї не зупиняє решту. Повертає кількість записаних рядків.</summary>
    public async Task<int> RunAsync(CancellationToken ct, bool isolateFailures = true)
    {
        List<string> tenantIds;
        using (var scope = _scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            tenantIds = await db.RunAsTenantEnumerationAsync(() => db.Tenants.AsNoTracking().Select(x => x.Id).ToListAsync(ct), ct);
        }
        return await TenantPass.SumAsync(tenantIds, _log, "добові агрегати показників", tenantId => RefreshTenantAsync(tenantId, ct), isolateFailures, ct);
    }

    /// <summary>Актуалізація однієї організації: кожна доба — окрема коротка транзакція з контекстом організації (RLS).</summary>
    public async Task<int> RefreshTenantAsync(string tenantId, CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        var svc = scope.ServiceProvider.GetRequiredService<KpiDailyService>();
        var window = await db.RunAsTenantAsync(tenantId, () => svc.RefreshWindowAsync(), ct);
        if (window == null) return 0;
        var written = 0;
        for (var day = window.Value.From; day <= window.Value.To; day = day.AddDays(1))
        {
            ct.ThrowIfCancellationRequested();
            var d = day;
            written += await db.RunAsTenantAsync(tenantId, () => svc.RebuildAsync(d, d), ct);
        }
        return written;
    }
}
