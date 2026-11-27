// Пакет 3.4: фоновий прохід автовідправки бланків контрагентам (FR-GAP-070.2) і розсилки звітів за розкладом (FR-RPT-014) —
// по кожній організації окремо у її контексті RLS (TenantPass: збій однієї організації не зупиняє решту).
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class ReportsWaveWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly IHostEnvironment _env;
    private readonly IConfiguration _config;
    private readonly ILogger<ReportsWaveWorker> _log;

    public ReportsWaveWorker(IServiceScopeFactory scopes, IHostEnvironment env, IConfiguration config, ILogger<ReportsWaveWorker> log)
    { _scopes = scopes; _env = env; _config = config; _log = log; }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!(_config.GetValue<bool?>("Lab:ReportsWave:WorkerEnabled") ?? !_env.IsEnvironment("Testing"))) return;
        try { await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken); } catch (OperationCanceledException) { return; }
        var interval = TimeSpan.FromSeconds(Math.Max(30, _config.GetValue<int?>("Lab:ReportsWave:IntervalSeconds") ?? 120));
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await RunAsync(stoppingToken); }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { _log.LogError(ex, "Помилка проходу автовідправки бланків і розсилок звітів"); }
            try { await Task.Delay(interval, stoppingToken); } catch (OperationCanceledException) { break; }
        }
    }

    /// <summary>Один прохід: автовідправка бланків і розсилки за розкладом. <paramref name="onlyTenantId"/> — лише одна організація (тести): помилка прокидається; null — усі, збій організації журналюється.</summary>
    public async Task<int> RunAsync(CancellationToken ct, string? onlyTenantId = null)
    {
        List<string> tenantIds;
        using (var scope = _scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            tenantIds = onlyTenantId != null ? new List<string> { onlyTenantId } : await db.RunAsTenantEnumerationAsync(() => db.Tenants.AsNoTracking().Select(x => x.Id).ToListAsync(ct), ct);
        }
        return await TenantPass.SumAsync(tenantIds, _log, "автовідправка бланків і розсилки звітів", async tenantId =>
        {
            using var scope = _scopes.CreateScope();
            var sp = scope.ServiceProvider;
            return await sp.GetRequiredService<LisDbContext>().RunAsTenantAsync(tenantId, async () =>
            {
                var n = await sp.GetRequiredService<ReportBatchService>().RunDeliveriesAsync(ct);
                n += await sp.GetRequiredService<ReportScheduleService>().RunDueAsync(ct);
                return n;
            }, ct);
        }, onlyTenantId == null, ct);
    }
}
