// =============================================================================
// Фонові задачі потоку МІС (ТЗ 21.3, 21.6, 21.7):
//  • синхронізація словника інтервенцій за розкладом lab_settings.intervention_sync_cron (FR-MIS-003);
//  • автопереназначення черг приладів без зв'язку, якщо lab_settings.auto_reroute_offline (FR-RTE-010);
//  • замовлення за розкладами планових призначень МІС (FR-MIS-028, FR-PKG-008).
// Прохід — по кожній організації окремо (TenantPass: збій однієї не зупиняє решту), інтервал Lab:Mis:JobIntervalSeconds (60 с).
// У середовищі Testing вимкнено, якщо не задано Lab:Mis:WorkerEnabled; тести викликають MisJobsEngine.RunAsync напряму.
// =============================================================================
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed record MisJobsResult(bool SyncRan, string? SyncError, int Rerouted, int OrdersCreated);

/// <summary>Мінімальний розбір cron з 5 полів (хв год день міс день_тижня): *, число, список через кому, діапазон a-b, крок */n або a-b/n.</summary>
public static class SimpleCron
{
    private static HashSet<int>? Field(string f, int min, int max)
    {
        if (f == "*") return null;
        var set = new HashSet<int>();
        foreach (var part in f.Split(','))
        {
            var step = 1;
            var range = part;
            var slash = part.IndexOf('/');
            if (slash >= 0) { step = int.Parse(part[(slash + 1)..]); range = part[..slash]; }
            int from = min, to = max;
            if (range != "*")
            {
                var dash = range.IndexOf('-');
                if (dash >= 0) { from = int.Parse(range[..dash]); to = int.Parse(range[(dash + 1)..]); }
                else { from = to = int.Parse(range); if (slash >= 0) to = max; }
            }
            if (step < 1 || from < min || to > max) throw new FormatException("cron: значення поза діапазоном");
            for (var v = from; v <= to; v += step) set.Add(v);
        }
        return set;
    }

    /// <summary>Останній момент спрацювання не пізніше <paramref name="now"/> (UTC, точність — хвилина) у межах 32 діб; null — вираз некоректний.</summary>
    public static DateTime? Previous(string? expr, DateTime now)
    {
        var p = (expr ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (p.Length != 5) return null;
        try
        {
            var mi = Field(p[0], 0, 59); var h = Field(p[1], 0, 23); var d = Field(p[2], 1, 31); var mo = Field(p[3], 1, 12); var dw = Field(p[4], 0, 7);
            if (dw != null && dw.Contains(7)) dw.Add(0);
            var t = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, DateTimeKind.Utc);
            for (var i = 0; i < 32 * 24 * 60; i++, t = t.AddMinutes(-1))
                if ((mi == null || mi.Contains(t.Minute)) && (h == null || h.Contains(t.Hour)) && (d == null || d.Contains(t.Day))
                    && (mo == null || mo.Contains(t.Month)) && (dw == null || dw.Contains((int)t.DayOfWeek)))
                    return t;
        }
        catch (FormatException) { }
        catch (OverflowException) { }
        return null;
    }
}

/// <summary>Прохід фонових задач МІС: по кожній організації (або лише вказаній) — у її контексті RLS.</summary>
public sealed class MisJobsEngine
{
    private readonly IServiceScopeFactory _scopes;
    private readonly IConfiguration _config;
    private readonly ILogger<MisJobsEngine> _log;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public MisJobsEngine(IServiceScopeFactory scopes, IConfiguration config, ILogger<MisJobsEngine> log) { _scopes = scopes; _config = config; _log = log; }

    public int LeadHours => _config.GetValue<int?>("Lab:Mis:ScheduleLeadHours") ?? 24;

    /// <param name="at">Момент проходу (типово — зараз; тести задають явно).</param>
    /// <param name="ct">Скасування.</param>
    /// <param name="onlyTenantId">Лише одна організація (тести, запуск на вимогу) — помилка прокидається; null — усі, збій організації журналюється.</param>
    public async Task<MisJobsResult> RunAsync(DateTime? at = null, CancellationToken ct = default, string? onlyTenantId = null)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var now = at ?? DateTime.UtcNow;
            List<string> tenantIds;
            using (var scope = _scopes.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                tenantIds = onlyTenantId != null ? new List<string> { onlyTenantId } : await db.RunAsTenantEnumerationAsync(() => db.Tenants.AsNoTracking().Select(x => x.Id).ToListAsync(ct), ct);
            }
            return await TenantPass.EachAsync(tenantIds, _log, "фонові задачі МІС", tenantId => RunTenantAsync(tenantId, now, ct),
                (a, b) => new MisJobsResult(a.SyncRan || b.SyncRan, a.SyncError ?? b.SyncError, a.Rerouted + b.Rerouted, a.OrdersCreated + b.OrdersCreated),
                new MisJobsResult(false, null, 0, 0), onlyTenantId == null, ct);
        }
        finally { _gate.Release(); }
    }

    private async Task<MisJobsResult> RunTenantAsync(string tenantId, DateTime now, CancellationToken ct)
    {
        var syncRan = false; string? syncError = null; var rerouted = 0; var created = 0;

        // 1. Словник інтервенцій за розкладом (FR-MIS-003)
        using (var scope = _scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            var catalog = scope.ServiceProvider.GetRequiredService<MisCatalogService>();
            await db.RunAsTenantAsync(tenantId, async () =>
            {
                var settings = await db.Settings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new LabSettings();
                var due = SimpleCron.Previous(settings.InterventionSyncCron, now);
                if (due == null) return;
                var last = await catalog.LastSyncAsync();
                if (last != null && last >= due) return;
                syncRan = true;
                if (await catalog.SyncCoreAsync("SCHEDULE") is MisCatalogService.InterventionSyncFailure f)
                {
                    syncError = f.Error;
                    _log.LogWarning("Синхронізація словника інтервенцій за розкладом (організація {TenantId}): {Error}", tenantId, f.Error);
                }
            }, ct);
        }

        // 2. Автопереназначення черг приладів без зв'язку (FR-RTE-010)
        using (var scope = _scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            var routing = scope.ServiceProvider.GetRequiredService<RoutingService>();
            await db.RunAsTenantAsync(tenantId, async () =>
            {
                var (moved, _, enabled) = await routing.AutoRerouteOfflineAsync(force: false);
                if (enabled) await db.SaveChangesAsync(ct);
                rerouted = moved;
            }, ct);
        }

        // 3. Замовлення за розкладами призначень МІС (FR-MIS-028, FR-PKG-008)
        using (var scope = _scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            var referrals = scope.ServiceProvider.GetRequiredService<MisReferralService>();
            created = await db.RunAsTenantAsync(tenantId, () => referrals.GenerateDueAsync(now, LeadHours), ct);
        }
        return new MisJobsResult(syncRan, syncError, rerouted, created);
    }
}

public sealed class MisJobsWorker : BackgroundService
{
    private readonly MisJobsEngine _engine;
    private readonly IConfiguration _config;
    private readonly IHostEnvironment _env;
    private readonly ILogger<MisJobsWorker> _log;

    public MisJobsWorker(MisJobsEngine engine, IConfiguration config, IHostEnvironment env, ILogger<MisJobsWorker> log)
    { _engine = engine; _config = config; _env = env; _log = log; }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!(_config.GetValue<bool?>("Lab:Mis:WorkerEnabled") ?? !_env.IsEnvironment("Testing"))) return;
        try { await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken); } catch (OperationCanceledException) { return; }
        var interval = TimeSpan.FromSeconds(Math.Max(15, _config.GetValue<int?>("Lab:Mis:JobIntervalSeconds") ?? 60));
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await _engine.RunAsync(null, stoppingToken); }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { _log.LogError(ex, "Помилка проходу фонових задач МІС"); }
            try { await Task.Delay(interval, stoppingToken); } catch (OperationCanceledException) { break; }
        }
    }
}
