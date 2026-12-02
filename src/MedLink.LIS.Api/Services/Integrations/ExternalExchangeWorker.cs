using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Integrations;

/// <summary>Фоновий обробник обміну із зовнішніми сервісами: рішення страхових, акти за реєстрами, проведення пакетів у бухгалтерії — по кожній організації.</summary>
public sealed class ExternalExchangeWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ExternalIntegrationsOptions _o;
    private readonly IHostEnvironment _env;
    private readonly ILogger<ExternalExchangeWorker> _log;

    public ExternalExchangeWorker(IServiceScopeFactory scopes, ExternalIntegrationsOptions o, IHostEnvironment env, ILogger<ExternalExchangeWorker> log)
    { _scopes = scopes; _o = o; _env = env; _log = log; }

    public static async Task<int> RunOnceAsync(IServiceScopeFactory scopes, CancellationToken ct)
    {
        List<string> tenants;
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            tenants = await db.RunAsTenantEnumerationAsync(() => db.Tenants.AsNoTracking().Select(t => t.Id).ToListAsync(ct), ct);
        }
        var done = 0;
        foreach (var tenantId in tenants)
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            var insurance = scope.ServiceProvider.GetRequiredService<InsuranceExchangeService>();
            var accounting = scope.ServiceProvider.GetRequiredService<AccountingExchangeService>();
            done += await db.RunAsTenantAsync(tenantId, async () => await insurance.SyncDueAsync(DateTime.UtcNow, ct) + await accounting.SyncDueAsync(DateTime.UtcNow, ct), ct);
        }
        return done;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!(_o.WorkerEnabled ?? !_env.IsEnvironment("Testing"))) return;
        if (!_o.Insurance.IsConfigured && !_o.Accounting.IsConfigured) return;
        try { await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken); } catch (OperationCanceledException) { return; }
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await RunOnceAsync(_scopes, stoppingToken); }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { _log.LogError(ex, "Помилка проходу обміну із зовнішніми сервісами"); }
            try { await Task.Delay(TimeSpan.FromSeconds(Math.Max(5, _o.PollIntervalSeconds)), stoppingToken); } catch (OperationCanceledException) { break; }
        }
    }
}
