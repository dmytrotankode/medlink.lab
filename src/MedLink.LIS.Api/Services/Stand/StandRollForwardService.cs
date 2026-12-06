// =============================================================================
// Прокрутка стенду вперед (план стенду §3.2): щоночі — без скидання — закрити вчора, дозаповнити пропущені доби історії, освіжити «часові бомби»,
// перевірити й відремонтувати інваріанти «на ранок», перебудувати добові агрегати. Лише для стенду (Lab:StandConsole:Enabled).
//  • Нічна задача: POST stand-console/automation/roll-forward (ключ X-MedLink-Stand-Key) — усі організації Lab:StandConsole:RollForward:Tenants,
//    кожна у власній області сервісів, кожен крок — у власній транзакції (помилка кроку не скасовує інші й потрапляє у звіт).
//  • Кнопка пульта: POST stand-console/roll-forward — лише поточна організація.
//  • Заморозка (запис відео) → 409 STAND_FROZEN; паралельний прогін, скидання або підготовка → 409 STAND_RUN_IN_PROGRESS.
//  • Сухий режим (dryRun): лише звіт, без змін (крім рядка журналу прогону).
// Журнал прогонів — lab_stand_run (рядок на організацію, спільний run_id).
// =============================================================================
using System.Diagnostics;
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed.Hokl;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Stand;

public sealed record StandTenantReport(string TenantId, string? TenantName, string Profile, string? RunId, string Status, bool DryRun, DateTime StartedAt, DateTime? FinishedAt,
    int OrdersAdded, int DaysFilled, int Repaired, IReadOnlyList<string> Red, IReadOnlyList<StandInvariantResult> Invariants, string? Error);

public sealed record StandRunReport(string? RunId, bool DryRun, StandFreezeDto Freeze, IReadOnlyList<StandTenantReport> Tenants);

public sealed record StandRunDto(string RunId, string Trigger, string Status, string Profile, bool DryRun, DateTime BusinessDay, DateTime StartedAt, DateTime? FinishedAt,
    int OrdersAdded, int DaysFilled, int Repaired, string? RedInvariants, string? Error);

public sealed class StandRollForwardService
{
    public const string NotConfiguredCode = "STAND_TENANT_NOT_CONFIGURED";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IServiceScopeFactory _scopes;
    private readonly IConfiguration _cfg;
    private readonly TimeProvider _time;
    private readonly ILogger<StandRollForwardService> _log;

    public StandRollForwardService(IServiceScopeFactory scopes, IConfiguration cfg, TimeProvider time, ILogger<StandRollForwardService> log)
    {
        _scopes = scopes; _cfg = cfg; _time = time; _log = log;
    }

    private StandOptions Options => StandOptions.From(_cfg);
    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    /// <summary>Організація пульта: з переліку стенду, або демо-організація ХОКЛ; інакше 409.</summary>
    public StandTenant TenantFor(string tenantId)
    {
        var t = Options.TenantOf(tenantId);
        if (t != null) return t;
        if (HoklDemoSeeder.Enabled(_cfg) && string.Equals(HoklDemoSeeder.TenantIdOf(_cfg), tenantId, StringComparison.OrdinalIgnoreCase))
            return new StandTenant(tenantId, StandProfiles.Hokl, Math.Clamp(_cfg.GetValue<int?>("Lab:Hokl:OrdersPerDay") ?? 450, 1, 5000));
        throw new LisException(409, "Організація не входить до стенду", "Прокрутка вперед доступна лише організаціям переліку Lab:StandConsole:RollForward:Tenants") { Code = NotConfiguredCode };
    }

    // ------------------------------------------------------------------ нічна задача (усі організації)

    public async Task<StandRunReport> RollForwardAllAsync(bool dryRun, string? onlyTenantId, CancellationToken ct = default)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        var freeze = await scope.ServiceProvider.GetRequiredService<StandFreezeService>().GetAsync(ct);
        if (freeze.Active) throw StandFreezeService.Frozen(freeze);
        await using var gate = await StandRunLock.AcquireOrThrowAsync(db, ct);
        var runId = Guid.NewGuid().ToString();
        var reports = new List<StandTenantReport>();
        foreach (var tenant in Options.Tenants.Where(t => onlyTenantId == null || string.Equals(t.TenantId, onlyTenantId, StringComparison.OrdinalIgnoreCase)))
        {
            ct.ThrowIfCancellationRequested();
            using var tenantScope = _scopes.CreateScope();
            var tdb = tenantScope.ServiceProvider.GetRequiredService<LisDbContext>();
            using (tdb.Tenant.RunAs(tenant.TenantId))
            using (tdb.Division.RunAs(null))
                reports.Add(await RunTenantAsync(tdb, tenantScope.ServiceProvider, tenant, runId, StandRunTriggers.Automation, dryRun, repair: true));
        }
        return new StandRunReport(runId, dryRun, freeze, reports);
    }

    public async Task<StandRunReport> FreshnessAllAsync(CancellationToken ct = default)
    {
        using var scope = _scopes.CreateScope();
        var freeze = await scope.ServiceProvider.GetRequiredService<StandFreezeService>().GetAsync(ct);
        var reports = new List<StandTenantReport>();
        foreach (var tenant in Options.Tenants)
        {
            using var tenantScope = _scopes.CreateScope();
            var tdb = tenantScope.ServiceProvider.GetRequiredService<LisDbContext>();
            using (tdb.Tenant.RunAs(tenant.TenantId))
            using (tdb.Division.RunAs(null))
                reports.Add(await FreshnessAsync(tdb, tenantScope.ServiceProvider, tenant));
        }
        return new StandRunReport(null, true, freeze, reports);
    }

    // ------------------------------------------------------------------ пульт (поточна організація)

    public async Task<StandRunReport> RollForwardCurrentAsync(LisDbContext db, IServiceProvider services, bool dryRun, CancellationToken ct = default)
    {
        var tenant = TenantFor(db.CurrentTenantId);
        var freeze = await services.GetRequiredService<StandFreezeService>().GetAsync(ct);
        if (freeze.Active) throw StandFreezeService.Frozen(freeze);
        await using var gate = await StandRunLock.AcquireOrThrowAsync(db, ct);
        var runId = Guid.NewGuid().ToString();
        var report = await RunTenantAsync(db, services, tenant, runId, StandRunTriggers.Console, dryRun, repair: true);
        return new StandRunReport(runId, dryRun, freeze, new[] { report });
    }

    public async Task<StandTenantReport> FreshnessAsync(LisDbContext db, IServiceProvider services, StandTenant tenant) =>
        await RunTenantAsync(db, services, tenant, null, null, dryRun: true, repair: false);

    public async Task<StandRunDto?> LastRunAsync(LisDbContext db) =>
        await db.StandRuns.AsNoTracking().OrderByDescending(r => r.StartedAt).Select(r => new StandRunDto(r.RunId, r.Trigger, r.Status, r.Profile, r.DryRun, r.BusinessDay, r.StartedAt, r.FinishedAt,
            r.OrdersAdded, r.DaysFilled, r.Repaired, r.RedInvariants, r.Error)).FirstOrDefaultAsync();

    // ------------------------------------------------------------------ прогін однієї організації

    /// <summary>
    /// Перевірка (і за repair — ремонт) інваріантів організації. runId == null — лише перевірка без запису в журнал (звіт свіжості).
    /// Контекст тенанта має бути встановлений (db.Tenant); кожен крок — RunInTenantAsync + вкладена транзакція.
    /// </summary>
    private async Task<StandTenantReport> RunTenantAsync(LisDbContext db, IServiceProvider services, StandTenant tenant, string? runId, string? trigger, bool dryRun, bool repair)
    {
        var started = Now;
        var options = Options;
        var current = services.GetRequiredService<ICurrentEmployee>();
        string? tenantName = null;
        string? runRowId = null;
        string robotId;
        try
        {
            tenantName = await db.RunInTenantAsync(() => db.Tenants.AsNoTracking().Where(t => t.Id == tenant.TenantId).Select(t => t.Name).FirstOrDefaultAsync());
            // звіт свіжості й dry-run нічого не створюють: робот з'являється з першим справжнім прогоном
            robotId = !repair || dryRun ? StandRobot.EmployeeId(tenant.TenantId) : await db.RunInTenantAsync(async () =>
            {
                await using var tx = await db.BeginNestedAsync();
                var id = await StandRobot.ActAsync(db, current);
                await tx.CommitAsync();
                return id;
            });
            if (runId != null)
                runRowId = await db.RunInTenantAsync(async () =>
                {
                    var row = new LabStandRun
                    {
                        RunId = runId, Trigger = trigger ?? StandRunTriggers.Console, Status = StandRunStatuses.Running, Profile = tenant.Profile, DryRun = dryRun,
                        BusinessDay = DateTime.SpecifyKind(started.ToLab(StandOptions.Zone).Date, DateTimeKind.Utc), StartedAt = started
                    };
                    db.StandRuns.Add(row);
                    await db.SaveChangesAsync();
                    db.ChangeTracker.Clear();
                    return row.Id;
                });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogError(ex, "Стенд: прогін організації {Tenant} не розпочато", tenant.TenantId);
            return new StandTenantReport(tenant.TenantId, tenantName, tenant.Profile, runId, StandRunStatuses.Failed, dryRun, started, Now, 0, 0, 0, Array.Empty<string>(), Array.Empty<StandInvariantResult>(), ex.Message);
        }

        var ctx = new StandRunContext { Db = db, Services = services, Tenant = tenant, Options = options, Now = started, RobotId = robotId, DryRun = dryRun || !repair };
        var results = new List<StandInvariantResult>();
        var repaired = 0;
        foreach (var inv in StandInvariants.All)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                if (!await db.RunInTenantAsync(() => inv.AppliesAsync(ctx))) continue;
                var check = await db.RunInTenantAsync(() => inv.CheckAsync(ctx));
                var canRepair = inv.Repairable(ctx);
                if (check.Ok || !canRepair || ctx.DryRun)
                {
                    results.Add(new StandInvariantResult(inv.Code, inv.Title, check.Ok, check.Actual, check.Expected, canRepair, false, 0, check.Note, null, sw.ElapsedMilliseconds));
                    continue;
                }
                int changes;
                string? error = null;
                try
                {
                    changes = inv.OwnTransactions ? await inv.RepairAsync(ctx) : await ctx.InTxAsync(() => inv.RepairAsync(ctx));
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    changes = 0;
                    error = ex.Message;
                    db.ChangeTracker.Clear();
                    _log.LogWarning(ex, "Стенд: ремонт інваріанта {Code} організації {Tenant} не вдався", inv.Code, tenant.TenantId);
                    await db.RunInTenantAsync(() => StandRobot.ActAsync(db, current));
                }
                db.ChangeTracker.Clear();
                var after = await db.RunInTenantAsync(() => inv.CheckAsync(ctx));
                if (changes > 0) repaired++;
                results.Add(new StandInvariantResult(inv.Code, inv.Title, after.Ok, after.Actual, after.Expected, true, true, changes, after.Note ?? check.Actual, error, sw.ElapsedMilliseconds));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                db.ChangeTracker.Clear();
                _log.LogWarning(ex, "Стенд: перевірка інваріанта {Code} організації {Tenant} не вдалася", inv.Code, tenant.TenantId);
                results.Add(new StandInvariantResult(inv.Code, inv.Title, false, "—", "—", false, false, 0, null, ex.Message, sw.ElapsedMilliseconds));
            }
        }

        var red = results.Where(r => !r.Ok && r.Repairable).Select(r => r.Code).ToList();
        var errors = results.Where(r => r.Error != null).Select(r => $"{r.Code}: {r.Error}").ToList();
        var status = runId == null || dryRun ? StandRunStatuses.DryRun : red.Count == 0 && errors.Count == 0 ? StandRunStatuses.Done : StandRunStatuses.Partial;
        var finished = Now;
        if (runRowId != null)
        {
            try
            {
                await db.RunInTenantAsync(async () =>
                {
                    var row = await db.StandRuns.FirstAsync(r => r.Id == runRowId);
                    row.Status = status; row.FinishedAt = finished; row.OrdersAdded = ctx.OrdersAdded; row.DaysFilled = ctx.DaysFilled; row.Repaired = repaired;
                    row.RedInvariants = red.Count == 0 ? null : Trim(string.Join(",", red), 1024);
                    row.Error = errors.Count == 0 ? null : Trim(string.Join("; ", errors), 2048);
                    row.ReportJson = JsonSerializer.Serialize(results, Json);
                    await db.SaveChangesAsync();
                });
                db.ChangeTracker.Clear();
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { _log.LogError(ex, "Стенд: журнал прогону не записано"); }
            _log.LogInformation("Стенд: прокрутка {Tenant} ({Profile}) — {Status}, замовлень +{Orders}, діб {Days}, ремонтів {Repaired}, червоні: {Red}, {Ms} мс",
                tenant.TenantId, tenant.Profile, status, ctx.OrdersAdded, ctx.DaysFilled, repaired, red.Count == 0 ? "—" : string.Join(",", red), (finished - started).TotalMilliseconds);
        }
        return new StandTenantReport(tenant.TenantId, tenantName, tenant.Profile, runId, status, dryRun || runId == null, started, finished, ctx.OrdersAdded, ctx.DaysFilled, repaired, red, results,
            errors.Count == 0 ? null : string.Join("; ", errors));
    }

    private static string Trim(string s, int max) => s.Length <= max ? s : s[..max];
}
