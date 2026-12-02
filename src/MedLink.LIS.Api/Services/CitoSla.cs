// CITO SLA клініко-діагностичної лабораторії наживо (FR-REG-004): строк від замовлення до видачі — той самий, що й у звіті TAT
// (AnalyticsService.CitoSlaMinutes), але тепер він записаний у замовлення (LabOrder.SlaDueAt), видимий на worklist, у картці
// замовлення й на екрані «CITO наживо», а фоновий прохід один раз повідомляє завідувача про порушення (LabOrder.SlaBreachedAt).
// Патоморфологія має власний SlaDueAt (PathologyService) — її замовлення (PathologyKind != null) тут не чіпаються.
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Notifications;
using MedLink.LIS.Api.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public static class CitoSla
{
    public const string AuditEntity = "lab_order";
    public static int Minutes => AnalyticsService.CitoSlaMinutes;

    /// <summary>Замовлення КДЛ, до якого застосовується CITO SLA (не патоморфологія).</summary>
    public static bool Applies(LabOrder o) => o.IsUrgentCito && o.PathologyKind == null;

    /// <summary>Робота ще триває: замовлення не видане, не скасоване й не відхилене.</summary>
    public static bool IsOpen(LabOrder o) => o.ReleasedAt == null && o.Status != OrderStatuses.Released && !OrderStatuses.Terminal.Contains(o.Status);

    /// <summary>
    /// Встановлює або знімає строк CITO: нове CITO-замовлення — від часу замовлення; позначене CITO пізніше — від моменту позначення.
    /// Зняття CITO знімає строк і позначку порушення. Строк, що вже стоїть, не зсувається.
    /// </summary>
    public static void Apply(LabOrder o, DateTime startAt)
    {
        if (o.PathologyKind != null) return;
        if (o.IsUrgentCito) { if (o.SlaDueAt == null) { o.SlaDueAt = startAt.AddMinutes(Minutes); o.SlaMinutes = Minutes; } }
        else { o.SlaDueAt = null; o.SlaBreachedAt = null; o.SlaMinutes = null; }
    }

    /// <summary>
    /// Норматив із довідника lab_cito_sla_rule: правило відділення-замовника має пріоритет; інакше найсуворіше правило груп досліджень
    /// замовлення; інакше загальне (DEFAULT); якщо довідник порожній — 45 хв.
    /// </summary>
    public static int Resolve(IEnumerable<LabCitoSlaRule> rules, string? departmentId, IEnumerable<string?> categories)
    {
        var active = rules.Where(r => r.IsActive && r.Minutes > 0 && r.RecordState != RecordStates.Deleted).ToList();
        if (!string.IsNullOrEmpty(departmentId) && active.FirstOrDefault(r => r.Kind == CitoSlaRuleKinds.Department && r.DepartmentId == departmentId) is { } dep) return dep.Minutes;
        var cats = categories.Where(c => !string.IsNullOrEmpty(c)).Select(c => c!.ToUpperInvariant()).ToHashSet();
        var byCategory = active.Where(r => r.Kind == CitoSlaRuleKinds.Category && r.Category != null && cats.Contains(r.Category.ToUpperInvariant())).Select(r => r.Minutes).ToList();
        if (byCategory.Count > 0) return byCategory.Min();
        return active.FirstOrDefault(r => r.Kind == CitoSlaRuleKinds.Default)?.Minutes ?? Minutes;
    }

    public static async Task<int> MinutesAsync(LisDbContext db, LabOrder o, CancellationToken ct = default)
    {
        var rules = await db.CitoSlaRules.AsNoTracking().ToListAsync(ct);
        if (rules.Count == 0) return Minutes;
        var codes = o.Tests.Select(t => t.TestCode).Distinct().ToList();
        var categories = codes.Count == 0 ? new List<string>() : await db.Tests.AsNoTracking().Where(d => codes.Contains(d.Code)).Select(d => d.Category).Distinct().ToListAsync(ct);
        return Resolve(rules, o.DepartmentId, categories);
    }

    /// <summary>Строк CITO за нормативом довідника (після додавання тестів замовлення). Діє лише на щойно встановлений строк.</summary>
    public static async Task ApplyRulesAsync(LisDbContext db, LabOrder o, DateTime startAt, CancellationToken ct = default)
    {
        if (!Applies(o) || o.SlaDueAt == null) return;
        var minutes = await MinutesAsync(db, o, ct);
        o.SlaMinutes = minutes;
        o.SlaDueAt = startAt.AddMinutes(minutes);
    }

    /// <summary>Строк CITO для показу (null — SLA не застосовується).</summary>
    public static DateTime? DueAt(LabOrder? o) => o != null && Applies(o) ? o.SlaDueAt : null;

    /// <summary>Прострочено: робота триває, а строк минув.</summary>
    public static bool IsOverdue(LabOrder? o, DateTime now) => o != null && DueAt(o) is { } due && IsOpen(o) && now > due;
}

public sealed record CitoSlaRunResult(int Breached, int Notifications);

/// <summary>Прохід CITO SLA: по кожній організації у її контексті RLS (TenantPass: збій однієї не зупиняє решту).</summary>
public sealed class CitoSlaEngine
{
    public static string ScreenLink(string orderId) => $"/laboratory/orders/{Uri.EscapeDataString(orderId)}";

    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _time;
    private readonly ILogger<CitoSlaEngine> _log;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public CitoSlaEngine(IServiceScopeFactory scopes, TimeProvider time, ILogger<CitoSlaEngine> log) { _scopes = scopes; _time = time; _log = log; }

    /// <param name="at">Момент проходу (типово — зараз; тести задають явно).</param>
    /// <param name="onlyTenantId">Лише одна організація (тести) — помилка прокидається; null — усі, збій організації журналюється.</param>
    public async Task<CitoSlaRunResult> RunAsync(DateTime? at = null, CancellationToken ct = default, string? onlyTenantId = null)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var now = at ?? _time.GetUtcNow().UtcDateTime;
            List<string> tenantIds;
            using (var scope = _scopes.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                tenantIds = onlyTenantId != null ? new List<string> { onlyTenantId } : await db.RunAsTenantEnumerationAsync(() => db.Tenants.AsNoTracking().Select(x => x.Id).ToListAsync(ct), ct);
            }
            return await TenantPass.EachAsync(tenantIds, _log, "CITO SLA", async tenantId =>
                {
                    using var scope = _scopes.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                    return await db.RunAsTenantAsync(tenantId, () => RunCoreAsync(db, now, ct), ct);
                },
                (a, b) => new CitoSlaRunResult(a.Breached + b.Breached, a.Notifications + b.Notifications),
                new CitoSlaRunResult(0, 0), onlyTenantId == null, ct);
        }
        finally { _gate.Release(); }
    }

    private static async Task<CitoSlaRunResult> RunCoreAsync(LisDbContext db, DateTime now, CancellationToken ct)
    {
        var due = await db.Orders.Include(o => o.Patient)
            .Where(o => o.IsUrgentCito && o.PathologyKind == null && o.SlaDueAt != null && o.SlaDueAt < now && o.SlaBreachedAt == null
                        && o.ReleasedAt == null && o.Status != OrderStatuses.Released && !OrderStatuses.Terminal.Contains(o.Status))
            .OrderBy(o => o.SlaDueAt).Take(200).ToListAsync(ct);
        if (due.Count == 0) return new CitoSlaRunResult(0, 0);
        var settings = await db.Settings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new LabSettings();
        var heads = await CriticalAlertEngine.HeadsAsync(db, settings, ct);
        var notifications = 0;
        foreach (var o in due)
        {
            var late = (int)Math.Round((now - o.SlaDueAt!.Value).TotalMinutes);
            var text = $"CITO: замовлення №{o.OrderNumber} ({ConfidentialPolicy.PrintedPatientName(o)}) не видано у строк {o.SlaMinutes ?? CitoSla.Minutes} хв — прострочено на {late} хв. Перевірте етап виконання.";
            var to = new List<string>();
            foreach (var h in heads)
            {
                var channels = await NotifyQueue.StaffChannelsAsync(db, h, ct);
                foreach (var ch in channels)
                    if (await NotifyQueue.EnqueueStaffAsync(db, NotifyRecipients.Head, h.Id, o.PatientId, o.Id, ch, NotifyTemplates.CitoSlaBreach, text, ScreenLink(o.Id), $"cito-sla:{o.Id}:{h.Id}:{ch}", now) != null)
                        notifications++;
                if (channels.Count > 0) to.Add(h.Id);
            }
            o.SlaBreachedAt = now;
            db.AuditLog.Add(new LabAuditLog
            {
                UserId = MedLinkEnums.EmptyGuid, UserName = "Система (CITO SLA)", Action = "CITO_SLA_BREACH", Entity = CitoSla.AuditEntity, EntityId = o.Id,
                AfterJson = System.Text.Json.JsonSerializer.Serialize(new { o.OrderNumber, o.SlaDueAt, lateMinutes = late, notified = to }),
                At = now, Comment = to.Count == 0 ? "Немає завідувача КДЛ із контактами — порушення зафіксовано лише в журналі" : null
            });
        }
        await db.SaveChangesAsync(ct);
        return new CitoSlaRunResult(due.Count, notifications);
    }
}

public sealed class CitoSlaWorker : BackgroundService
{
    private readonly CitoSlaEngine _engine;
    private readonly IHostEnvironment _env;
    private readonly IConfiguration _config;
    private readonly ILogger<CitoSlaWorker> _log;

    public CitoSlaWorker(CitoSlaEngine engine, IHostEnvironment env, IConfiguration config, ILogger<CitoSlaWorker> log)
    { _engine = engine; _env = env; _config = config; _log = log; }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!(_config.GetValue<bool?>("Lab:CitoSla:WorkerEnabled") ?? !_env.IsEnvironment("Testing"))) return;
        try { await Task.Delay(TimeSpan.FromSeconds(25), stoppingToken); } catch (OperationCanceledException) { return; }
        var interval = TimeSpan.FromSeconds(Math.Max(15, _config.GetValue<int?>("Lab:CitoSla:IntervalSeconds") ?? 60));
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await _engine.RunAsync(null, stoppingToken); }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { _log.LogError(ex, "Помилка проходу CITO SLA"); }
            try { await Task.Delay(interval, stoppingToken); } catch (OperationCanceledException) { break; }
        }
    }
}

/// <summary>Екран «CITO наживо»: відкриті CITO-замовлення КДЛ зі строком, залишком часу й поступом показників.</summary>
public sealed class CitoSlaService
{
    private readonly LisDbContext _db;
    private readonly TimeProvider _time;
    private readonly IAuditService _audit;
    public CitoSlaService(LisDbContext db, TimeProvider time, IAuditService audit) { _db = db; _time = time; _audit = audit; }

    /// <summary>Довідник нормативів CITO: загальний, за відділеннями-замовниками, за групами досліджень.</summary>
    public async Task<object> RulesAsync()
    {
        var rules = await _db.CitoSlaRules.AsNoTracking().Where(r => r.RecordState != RecordStates.Deleted).ToListAsync();
        var depIds = rules.Where(r => r.DepartmentId != null).Select(r => r.DepartmentId!).Distinct().ToList();
        var deps = await _db.Divisions.AsNoTracking().Where(d => depIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id, d => d.Name);
        var categories = await _db.Tests.AsNoTracking().Where(d => d.IsActive).Select(d => d.Category).Distinct().OrderBy(c => c).ToListAsync();
        return new
        {
            defaultMinutes = CitoSla.Resolve(rules, null, Array.Empty<string>()), builtInMinutes = CitoSla.Minutes, categories,
            departments = await _db.Divisions.AsNoTracking().Where(d => d.IsActive).OrderBy(d => d.Name).Select(d => new { d.Id, d.Name }).ToListAsync(),
            items = rules.OrderBy(r => Array.IndexOf(CitoSlaRuleKinds.All, r.Kind)).ThenBy(r => r.Category).ThenBy(r => r.DepartmentId).Select(r => new
            {
                r.Id, r.Kind, r.DepartmentId, departmentName = r.DepartmentId == null ? null : deps.GetValueOrDefault(r.DepartmentId), r.Category, r.Minutes, r.IsActive, r.Note
            })
        };
    }

    /// <summary>Замінити довідник нормативів: [{kind, departmentId?, category?, minutes, isActive, note?}]. Нові строки діють для нових CITO-замовлень.</summary>
    public async Task<object> SaveRulesAsync(List<CitoSlaRuleRequest> items)
    {
        items ??= new();
        var clean = new List<LabCitoSlaRule>();
        foreach (var (r, i) in items.Select((r, i) => (r, i)))
        {
            var kind = (r.Kind ?? "").Trim().ToUpperInvariant();
            if (!CitoSlaRuleKinds.All.Contains(kind)) throw ValidationException.Field($"items[{i}].kind", Localization.ApiText.Text("CitoSla.Rule.KindInvalid"));
            if (r.Minutes is < 5 or > 1440) throw ValidationException.Field($"items[{i}].minutes", Localization.ApiText.Text("CitoSla.Rule.MinutesRange"));
            var dep = kind == CitoSlaRuleKinds.Department ? (r.DepartmentId ?? "").Trim() : null;
            var cat = kind == CitoSlaRuleKinds.Category ? (r.Category ?? "").Trim().ToUpperInvariant() : null;
            if (kind == CitoSlaRuleKinds.Department && string.IsNullOrEmpty(dep)) throw ValidationException.Field($"items[{i}].departmentId", Localization.ApiText.Text("CitoSla.Rule.DepartmentRequired"));
            if (kind == CitoSlaRuleKinds.Category && string.IsNullOrEmpty(cat)) throw ValidationException.Field($"items[{i}].category", Localization.ApiText.Text("CitoSla.Rule.CategoryRequired"));
            if (clean.Any(c => c.Kind == kind && c.DepartmentId == dep && c.Category == cat)) throw ValidationException.Field($"items[{i}]", Localization.ApiText.Text("CitoSla.Rule.Duplicate"));
            clean.Add(new LabCitoSlaRule { Kind = kind, DepartmentId = dep, Category = cat, Minutes = r.Minutes, IsActive = r.IsActive, Note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim() });
        }
        var old = await _db.CitoSlaRules.ToListAsync();
        var before = old.Select(o => new { o.Kind, o.DepartmentId, o.Category, o.Minutes, o.IsActive }).ToList();
        _db.CitoSlaRules.RemoveRange(old);
        _db.CitoSlaRules.AddRange(clean);
        _audit.Log("CITO_SLA_RULES", "lab_cito_sla_rule", null, before, clean.Select(o => new { o.Kind, o.DepartmentId, o.Category, o.Minutes, o.IsActive }));
        await _db.SaveChangesAsync();
        return await RulesAsync();
    }

    /// <summary>Журнал прострочень CITO за період (за строком): видано пізніше нормативу або не видано після строку.</summary>
    public async Task<object> BreachesAsync(DateTime? from, DateTime? to)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var f = (from ?? now.Date.AddDays(-30)).Date;
        var t = (to ?? now.Date).Date.AddDays(1);
        var rows = await _db.Orders.AsNoTracking().Include(o => o.Patient).Include(o => o.Department)
            .Where(o => o.IsUrgentCito && o.PathologyKind == null && o.SlaDueAt != null && o.SlaDueAt >= f && o.SlaDueAt < t && !OrderStatuses.Terminal.Contains(o.Status))
            .OrderByDescending(o => o.SlaDueAt).Take(2000).ToListAsync();
        var late = rows.Select(o =>
        {
            var end = o.ReleasedAt ?? (CitoSla.IsOpen(o) ? now : (DateTime?)null);
            var lateMinutes = end == null ? 0 : (int)Math.Round((end.Value - o.SlaDueAt!.Value).TotalMinutes);
            return (o, end, lateMinutes);
        }).ToList();
        var breached = late.Where(x => x.lateMinutes > 0 || x.o.SlaBreachedAt != null).ToList();
        return new
        {
            from = f, to = t.AddDays(-1), total = rows.Count, breached = breached.Count,
            withinPct = rows.Count == 0 ? (double?)null : Math.Round((rows.Count - breached.Count) * 100.0 / rows.Count, 1),
            items = breached.Select(x => new
            {
                orderId = x.o.Id, x.o.OrderNumber, patientName = ConfidentialPolicy.PrintedPatientName(x.o), departmentName = x.o.Department?.Name,
                slaMinutes = x.o.SlaMinutes ?? CitoSla.Minutes, orderedAt = x.o.OrderDatetime, dueAt = x.o.SlaDueAt, releasedAt = x.o.ReleasedAt,
                open = x.o.ReleasedAt == null, lateMinutes = Math.Max(0, x.lateMinutes), notifiedAt = x.o.SlaBreachedAt
            })
        };
    }

    public async Task<object> LiveAsync()
    {
        var now = _time.GetUtcNow().UtcDateTime;
        var rows = await _db.Orders.AsNoTracking().Include(o => o.Patient).Include(o => o.Tests)
            .Where(o => o.IsUrgentCito && o.PathologyKind == null && o.SlaDueAt != null
                        && o.ReleasedAt == null && o.Status != OrderStatuses.Released && !OrderStatuses.Terminal.Contains(o.Status))
            .OrderBy(o => o.SlaDueAt).Take(300).ToListAsync();
        var items = rows.Select(o =>
        {
            var active = o.Tests.Where(t => t.Status != OrderTestStatuses.Rejected).ToList();
            var remaining = (int)Math.Floor((o.SlaDueAt!.Value - now).TotalMinutes);
            return new
            {
                orderId = o.Id, o.OrderNumber, patientName = o.Patient?.Caption, o.Status, statusLabel = UkLabels.Status(LisEntities.Order, o.Status), o.OrderDatetime,
                dueAt = o.SlaDueAt, slaMinutes = o.SlaMinutes ?? CitoSla.Minutes, remainingMinutes = remaining, overdue = remaining < 0, breachedAt = o.SlaBreachedAt,
                tests = active.Count, resulted = active.Count(t => t.Status is OrderTestStatuses.Resulted or OrderTestStatuses.NeedsReview || OrderTestStatuses.VerifiedAny.Contains(t.Status)),
                verified = active.Count(t => OrderTestStatuses.VerifiedAny.Contains(t.Status))
            };
        }).ToList();
        return new { slaMinutes = CitoSla.Minutes, now, open = items.Count, overdue = items.Count(i => i.overdue), items };
    }
}

public sealed class CitoSlaRuleRequest
{
    public string? Kind { get; set; }
    public string? DepartmentId { get; set; }
    public string? Category { get; set; }
    public int Minutes { get; set; }
    public bool IsActive { get; set; } = true;
    public string? Note { get; set; }
}
