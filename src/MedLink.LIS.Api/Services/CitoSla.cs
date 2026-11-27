// CITO SLA клініко-діагностичної лабораторії наживо (FR-REG-004): строк від замовлення до видачі — той самий, що й у звіті TAT
// (AnalyticsService.CitoSlaMinutes), але тепер він записаний у замовлення (LabOrder.SlaDueAt), видимий на worklist, у картці
// замовлення й на екрані «CITO наживо», а фоновий прохід один раз повідомляє завідувача про порушення (LabOrder.SlaBreachedAt).
// Патоморфологія має власний SlaDueAt (PathologyService) — її замовлення (PathologyKind != null) тут не чіпаються.
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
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
        if (o.IsUrgentCito) o.SlaDueAt ??= startAt.AddMinutes(Minutes);
        else { o.SlaDueAt = null; o.SlaBreachedAt = null; }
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
            var text = $"CITO: замовлення №{o.OrderNumber} ({ConfidentialPolicy.PrintedPatientName(o)}) не видано у строк {CitoSla.Minutes} хв — прострочено на {late} хв. Перевірте етап виконання.";
            var to = new List<string>();
            foreach (var h in heads)
            {
                var channels = NotifyQueue.StaffChannels(h.Person);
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
    public CitoSlaService(LisDbContext db, TimeProvider time) { _db = db; _time = time; }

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
                dueAt = o.SlaDueAt, remainingMinutes = remaining, overdue = remaining < 0, breachedAt = o.SlaBreachedAt,
                tests = active.Count, resulted = active.Count(t => t.Status is OrderTestStatuses.Resulted or OrderTestStatuses.NeedsReview || OrderTestStatuses.VerifiedAny.Contains(t.Status)),
                verified = active.Count(t => OrderTestStatuses.VerifiedAny.Contains(t.Status))
            };
        }).ToList();
        return new { slaMinutes = CitoSla.Minutes, now, open = items.Count, overdue = items.Count(i => i.overdue), items };
    }
}
