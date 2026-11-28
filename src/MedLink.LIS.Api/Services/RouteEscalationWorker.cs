using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Services.Notifications;
using MedLink.LIS.Api.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

/// <summary>Фоновий прохід ескалації прострочених етапів маршрутів (FR-ROU-007): окремо по кожній організації, збій однієї не зупиняє решту.</summary>
public sealed class RouteEscalationWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly IHostEnvironment _env;
    private readonly IConfiguration _config;
    private readonly ILogger<RouteEscalationWorker> _log;

    public RouteEscalationWorker(IServiceScopeFactory scopes, IHostEnvironment env, IConfiguration config, ILogger<RouteEscalationWorker> log)
    { _scopes = scopes; _env = env; _config = config; _log = log; }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!(_config.GetValue<bool?>("Lab:RouteControl:WorkerEnabled") ?? !_env.IsEnvironment("Testing"))) return;
        try { await Task.Delay(TimeSpan.FromSeconds(25), stoppingToken); } catch (OperationCanceledException) { return; }
        var interval = TimeSpan.FromSeconds(Math.Max(15, _config.GetValue<int?>("Lab:RouteControlIntervalSeconds") ?? 60));
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await RunAsync(stoppingToken); }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { _log.LogError(ex, "Помилка проходу ескалації маршрутів"); }
            try { await Task.Delay(interval, stoppingToken); } catch (OperationCanceledException) { break; }
        }
    }

    /// <summary>Один прохід по всіх організаціях; повертає кількість змінених порушень.</summary>
    public async Task<int> RunAsync(CancellationToken ct)
    {
        List<string> tenantIds;
        using (var scope = _scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            tenantIds = await db.RunAsTenantEnumerationAsync(() => db.Tenants.AsNoTracking().Select(x => x.Id).ToListAsync(ct), ct);
        }
        return await TenantPass.SumAsync(tenantIds, _log, "ескалація маршрутів", async tenantId =>
        {
            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            return await db.RunAsTenantAsync(tenantId, () => scope.ServiceProvider.GetRequiredService<RouteControlService>().RunEscalationAsync(ct), ct);
        }, true, ct);
    }
}
