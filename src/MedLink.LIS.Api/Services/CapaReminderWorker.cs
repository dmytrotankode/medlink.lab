// Якість (пакет 3.1): нагадування відповідальним про строки коригувальних дій CAPA (FR-GAP-034.5) — фоновий прохід по кожній організації (TenantPass).
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class CapaReminderWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly IHostEnvironment _env;
    private readonly IConfiguration _config;
    private readonly ILogger<CapaReminderWorker> _log;

    public CapaReminderWorker(IServiceScopeFactory scopes, IHostEnvironment env, IConfiguration config, ILogger<CapaReminderWorker> log)
    { _scopes = scopes; _env = env; _config = config; _log = log; }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!(_config.GetValue<bool?>("Lab:CapaReminders:WorkerEnabled") ?? !_env.IsEnvironment("Testing"))) return;
        try { await Task.Delay(TimeSpan.FromSeconds(40), stoppingToken); } catch (OperationCanceledException) { return; }
        var interval = TimeSpan.FromMinutes(Math.Max(5, _config.GetValue<int?>("Lab:CapaReminders:IntervalMinutes") ?? 60));
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await RunAsync(stoppingToken); }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { _log.LogError(ex, "Помилка проходу нагадувань CAPA"); }
            try { await Task.Delay(interval, stoppingToken); } catch (OperationCanceledException) { break; }
        }
    }

    /// <summary>Один прохід по всіх організаціях; збій однієї не зупиняє решту.</summary>
    public async Task<int> RunAsync(CancellationToken ct)
    {
        List<string> tenantIds;
        using (var scope = _scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            tenantIds = await db.RunAsTenantEnumerationAsync(() => db.Tenants.AsNoTracking().Select(x => x.Id).ToListAsync(ct), ct);
        }
        return await TenantPass.SumAsync(tenantIds, _log, "нагадування CAPA", async tenantId =>
        {
            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            return await db.RunAsTenantAsync(tenantId, () => scope.ServiceProvider.GetRequiredService<NonconformityService>().SendRemindersAsync(), ct);
        }, true, ct);
    }
}
