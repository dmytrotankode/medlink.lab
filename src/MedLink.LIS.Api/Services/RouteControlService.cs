// Контроль маршруту виконання (FR-ROU-013…020): прострочені етапи в реальному часі, ескалація (фоновий процес по організаціях),
// порушення маршруту (пропуск, порядок, не той прилад, відсутній допуск), журнал причин відхилень і реакцій.
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Notifications;
using MedLink.LIS.Api.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class RouteReasonRequest { public string? Reason { get; set; } }
public sealed class RouteResolveRequest { public string? Note { get; set; } }
public sealed class RouteReactionRequest
{
    public string StageCode { get; set; } = "";
    public string Trigger { get; set; } = "";
    public string Action { get; set; } = "";
    public string? AltAnalyzerId { get; set; }
    public string? Note { get; set; }
}

public static class RouteEscalationRoles
{
    public const string ShiftSenior = "SHIFT_SENIOR", SectionHead = "SECTION_HEAD";
    public static string For(int level) => level >= 2 ? SectionHead : ShiftSenior;
}

public sealed class RouteControlService
{
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;

    public RouteControlService(LisDbContext db, IAuditService audit, ICurrentEmployee current) { _db = db; _audit = audit; _current = current; }

    private static string? Trim(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    // ================================================================== реальний час

    /// <summary>Проби, у яких поточний етап прострочено (тривалість &gt; норма + очікування + допуск). Найбільше прострочення — першим.</summary>
    public async Task<object> MonitorAsync(string? sectionCode, string? routeId)
    {
        var overdue = await OverdueAsync(sectionCode, routeId);
        var employees = await _db.Employees.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.Caption ?? "");
        var open = await _db.RouteDeviations.AsNoTracking().Where(d => d.ResolvedAt == null && d.Kind == RouteDeviationKinds.Overdue).ToListAsync();
        var activeCases = (await RouteCaseLoader.LoadAsync(_db, null, null, true, sectionCode: sectionCode, routeId: routeId)).Count;
        return new
        {
            now = DateTime.UtcNow, activeSamples = activeCases, overdueCount = overdue.Count,
            critical = overdue.Count(o => o.Timing.OverMinutes >= o.Case.Route!.EscalationMinutes),
            items = overdue.Select(o =>
            {
                var dev = open.FirstOrDefault(d => d.SampleId == o.Case.SampleId && d.StageCode == o.Timing.Step.StageCode);
                return new
                {
                    barcode = o.Case.Barcode, orderNumber = o.Case.OrderNumber, isCito = o.Case.IsCito, section = o.Case.SectionCode,
                    routeCode = o.Case.Route!.Code, stageCode = o.Timing.Step.StageCode, stageName = o.Timing.Step.Name, enteredAt = o.Timing.EntryAt,
                    minutes = o.Timing.Minutes, limitMinutes = o.Timing.Step.LimitMinutes, overMinutes = o.Timing.OverMinutes,
                    executorName = o.Timing.ExecutorId != null ? employees.GetValueOrDefault(o.Timing.ExecutorId) : null,
                    deviationId = dev?.Id, escalationLevel = dev?.EscalationLevel ?? 0
                };
            })
        };
    }

    private sealed record OverdueItem(RouteCase Case, StepTiming Timing);

    private async Task<List<OverdueItem>> OverdueAsync(string? sectionCode, string? routeId)
    {
        var cases = await RouteCaseLoader.LoadAsync(_db, null, null, true, sectionCode: sectionCode, routeId: routeId);
        var now = DateTime.UtcNow;
        var list = new List<OverdueItem>();
        foreach (var c in cases)
            foreach (var t in RouteTiming.Compute(c, now).Where(t => t.State == StepState.Current && t.Overdue))
                list.Add(new OverdueItem(c, t));
        return list.OrderByDescending(o => o.Timing.OverMinutes).ToList();
    }

    // ================================================================== ескалація

    /// <summary>
    /// Прохід ескалації: для кожного простроченого поточного етапу — відкрите порушення OVERDUE; рівень 1 (старший зміни) одразу після прострочення,
    /// рівень 2 (завідувач підрозділу), коли прострочення сягнуло EscalationMinutes маршруту. Запис у журнал аудиту як системна подія.
    /// Повертає кількість змінених порушень. Викликається фоновим процесом (TenantLoop + транзакція організації) і вручну.
    /// </summary>
    public async Task<int> RunEscalationAsync(CancellationToken ct = default)
    {
        var overdue = await OverdueAsync(null, null);
        var now = DateTime.UtcNow;
        var open = await _db.RouteDeviations.Where(d => d.ResolvedAt == null && d.Kind == RouteDeviationKinds.Overdue).ToListAsync(ct);
        var changed = 0;
        foreach (var o in overdue)
        {
            var dev = open.FirstOrDefault(d => d.SampleId == o.Case.SampleId && d.StageCode == o.Timing.Step.StageCode);
            if (dev == null)
            {
                dev = new LabRouteDeviation
                {
                    SampleId = o.Case.SampleId, Barcode = o.Case.Barcode, OrderId = o.Case.OrderId, RouteId = o.Case.Route!.Id, StageCode = o.Timing.Step.StageCode,
                    Kind = RouteDeviationKinds.Overdue, DetectedAt = now, ExecutorId = o.Timing.ExecutorId, AnalyzerId = o.Timing.InstrumentId
                };
                _db.RouteDeviations.Add(dev); open.Add(dev);
            }
            dev.MinutesOver = (int)Math.Round(o.Timing.OverMinutes);
            var level = o.Timing.OverMinutes >= Math.Max(1, o.Case.Route!.EscalationMinutes) ? 2 : 1;
            if (level > dev.EscalationLevel)
            {
                dev.EscalationLevel = level; dev.EscalatedAt = now; dev.EscalatedToRole = RouteEscalationRoles.For(level);
                _db.AuditLog.Add(new LabAuditLog
                {
                    UserId = MedLinkEnums.EmptyGuid, UserName = "Система (маршрути)", Action = "ROUTE_ESCALATE", Entity = "lab_route_deviation", EntityId = dev.Id, At = now,
                    AfterJson = JsonSerializer.Serialize(new { o.Case.Barcode, stage = dev.StageCode, level, role = dev.EscalatedToRole, overMinutes = dev.MinutesOver }),
                    Comment = $"Етап {dev.StageCode} проби {o.Case.Barcode} прострочено на {dev.MinutesOver} хв"
                });
                changed++;
            }
        }
        // етапи, що вже не поточні (проба пішла далі), закриваються автоматично
        var stillOverdue = overdue.Select(o => (o.Case.SampleId, o.Timing.Step.StageCode)).ToHashSet();
        foreach (var d in open.Where(d => !stillOverdue.Contains((d.SampleId, d.StageCode)) && d.ResolvedAt == null && _db.Entry(d).State != EntityState.Added))
        {
            d.ResolvedAt = now; d.ResolutionNote ??= "Етап завершено"; changed++;
        }
        if (changed > 0 || _db.ChangeTracker.HasChanges()) await _db.SaveChangesAsync(ct);
        return changed;
    }

    // ================================================================== порушення маршруту при фіксації етапу

    /// <summary>
    /// Перевірка фіксації етапу за маршрутом проби (викликається з AddStageAsync до збереження): пропущені обов'язкові етапи, порушення порядку,
    /// не той прилад, відсутній допуск виконавця; прострочення попереднього етапу з причиною (reason — з note/data.deviationReason запиту).
    /// Порушення лише фіксуються — фіксацію етапу вони не блокують.
    /// </summary>
    public async Task OnStageRecordedAsync(LabOrderSample sample, LabSampleStageEvent ev, string? reason)
    {
        var case1 = (await RouteCaseLoader.LoadAsync(_db, null, null, false, barcode: sample.Barcode)).FirstOrDefault();
        if (case1?.Route == null) return;
        // подія ще не збережена: додаємо її до випадку, якщо стадії немає серед завантажених
        if (!case1.Events.Any(e => e.Code == ev.StageCode && !e.Synthetic && e.At == ev.At)) { case1.Events.Add(new RouteEvent(ev.StageCode, ev.At, ev.ById, ev.InstrumentId, false, ev.Note)); case1.Events.Sort((a, b) => a.At.CompareTo(b.At)); }
        var step = case1.Steps.FirstOrDefault(s => s.StageCode == ev.StageCode);
        if (step == null) return;
        var now = ev.At;

        async Task AddAsync(string kind, string stage, string? why, int over = 0, bool resolved = false)
        {
            var exists = _db.RouteDeviations.Local.Any(d => d.SampleId == sample.Id && d.StageCode == stage && d.Kind == kind && d.ResolvedAt == null)
                         || await _db.RouteDeviations.AnyAsync(d => d.SampleId == sample.Id && d.StageCode == stage && d.Kind == kind && d.ResolvedAt == null);
            if (exists) return;
            _db.RouteDeviations.Add(new LabRouteDeviation
            {
                SampleId = sample.Id, Barcode = sample.Barcode, OrderId = sample.OrderId, RouteId = case1.Route!.Id, StageCode = stage, Kind = kind, DetectedAt = now, MinutesOver = over,
                Reason = Trim(why), ExecutorId = ev.ById, AnalyzerId = ev.InstrumentId, ResolvedAt = resolved ? now : null, ResolutionNote = resolved ? "Зафіксовано при завершенні етапу" : null
            });
        }

        var done = case1.Steps.Where(s => s.Seq != step.Seq && case1.Events.Any(e => e.Code == s.StageCode && e.At <= ev.At)).ToList();
        // порушення порядку: уже виконано етап із більшим номером
        if (done.Any(s => s.Seq > step.Seq) && !case1.Events.Any(e => e.Code == ev.StageCode && e.At < ev.At))
            await AddAsync(RouteDeviationKinds.Order, step.StageCode, reason ?? "Етап виконано після наступних етапів маршруту");
        // пропущені обов'язкові етапи між попереднім виконаним і цим
        var prevSeq = done.Where(s => s.Seq < step.Seq).Select(s => s.Seq).DefaultIfEmpty(0).Max();
        foreach (var skipped in case1.Steps.Where(s => s.Seq > prevSeq && s.Seq < step.Seq && s.IsRequired && !done.Contains(s)))
            await AddAsync(RouteDeviationKinds.Skipped, skipped.StageCode, reason ?? $"Пропущено обов'язковий етап {skipped.StageCode}");
        // прострочення попереднього етапу (за маршрутом — найближчий виконаний із меншим номером)
        var prev = case1.Steps.Where(s => s.Seq < step.Seq).OrderByDescending(s => s.Seq).FirstOrDefault(s => case1.Events.Any(e => e.Code == s.StageCode));
        if (prev != null && prev.LimitMinutes > 0)
        {
            var entry = case1.Events.Where(e => e.Code == prev.StageCode).Min(e => e.At);
            var minutes = (ev.At - entry).TotalMinutes;
            if (minutes > prev.LimitMinutes)
            {
                var open = await _db.RouteDeviations.FirstOrDefaultAsync(d => d.SampleId == sample.Id && d.StageCode == prev.StageCode && d.Kind == RouteDeviationKinds.Overdue && d.ResolvedAt == null);
                if (open != null) { open.MinutesOver = (int)Math.Round(minutes - prev.LimitMinutes); open.ResolvedAt = now; open.ResolutionNote = "Етап завершено з простроченням"; open.Reason ??= Trim(reason); }
                else await AddAsync(RouteDeviationKinds.Overdue, prev.StageCode, reason, (int)Math.Round(minutes - prev.LimitMinutes), resolved: true);
            }
            else
            {
                var open = await _db.RouteDeviations.FirstOrDefaultAsync(d => d.SampleId == sample.Id && d.StageCode == prev.StageCode && d.Kind == RouteDeviationKinds.Overdue && d.ResolvedAt == null);
                if (open != null) { open.ResolvedAt = now; open.ResolutionNote = "Етап завершено"; }
            }
        }
        // не той прилад
        if (!string.IsNullOrWhiteSpace(ev.InstrumentId) && step.AnalyzerId != null)
        {
            var allowed = new[] { step.AnalyzerId }.Concat((step.AltAnalyzerIds ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).ToList();
            if (!allowed.Contains(ev.InstrumentId)) await AddAsync(RouteDeviationKinds.WrongAnalyzer, step.StageCode, reason ?? "Етап виконано на приладі, якого немає в маршруті");
        }
        // допуск виконавця (FR-GAP-040): вимога етапу
        if (step.CompetencyKind != null && step.CompetencyCode != null && !string.IsNullOrWhiteSpace(ev.ById))
        {
            var comp = await _db.Competencies.AsNoTracking().FirstOrDefaultAsync(c => c.EmployeeId == ev.ById && c.Kind == step.CompetencyKind && c.TargetCode == step.CompetencyCode && c.RecordState != RecordStates.Deleted);
            if (comp == null || !comp.IsActive || (comp.ValidUntil != null && comp.ValidUntil < now))
                await AddAsync(RouteDeviationKinds.NoCompetency, step.StageCode, reason ?? "У виконавця немає чинного допуску для етапу");
        }
    }

    // ================================================================== журнал порушень

    public async Task<List<object>> DeviationsAsync(string? status, string? kind, DateTime? from, DateTime? to)
    {
        var q = _db.RouteDeviations.AsNoTracking().AsQueryable();
        if (string.Equals(status, "open", StringComparison.OrdinalIgnoreCase)) q = q.Where(d => d.ResolvedAt == null);
        else if (string.Equals(status, "resolved", StringComparison.OrdinalIgnoreCase)) q = q.Where(d => d.ResolvedAt != null);
        if (!string.IsNullOrWhiteSpace(kind)) { var k = kind.Trim().ToUpperInvariant(); q = q.Where(d => d.Kind == k); }
        if (from != null) q = q.Where(d => d.DetectedAt >= from);
        if (to != null) q = q.Where(d => d.DetectedAt < to.Value.Date.AddDays(1));
        var rows = await q.OrderByDescending(d => d.DetectedAt).Take(500).ToListAsync();
        var routes = await _db.RouteMaps.AsNoTracking().Select(r => new { r.Id, r.Code }).ToDictionaryAsync(r => r.Id, r => r.Code);
        var employees = await _db.Employees.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.Caption ?? "");
        return rows.Select(d => Map(d, routes, employees)).ToList();
    }

    private static object Map(LabRouteDeviation d, Dictionary<string, string> routes, Dictionary<string, string> employees) => new
    {
        d.Id, d.SampleId, d.Barcode, d.OrderId, d.RouteId, routeCode = routes.GetValueOrDefault(d.RouteId), d.StageCode, d.Kind, d.DetectedAt, d.MinutesOver, d.Reason,
        d.ExecutorId, executorName = d.ExecutorId != null ? employees.GetValueOrDefault(d.ExecutorId) : null, d.AnalyzerId, d.EscalationLevel, d.EscalatedAt, d.EscalatedToRole,
        isOpen = d.ResolvedAt == null, d.ResolvedAt, d.ResolutionNote
    };

    private async Task<object> OneAsync(LabRouteDeviation d) => Map(d,
        await _db.RouteMaps.AsNoTracking().Select(r => new { r.Id, r.Code }).ToDictionaryAsync(r => r.Id, r => r.Code),
        await _db.Employees.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.Caption ?? ""));

    private async Task<LabRouteDeviation> LoadAsync(string id) => await _db.RouteDeviations.FirstOrDefaultAsync(d => d.Id == id) ?? throw NotFoundException.For("Порушення маршруту", id);

    public async Task<object> SetReasonAsync(string id, RouteReasonRequest req)
    {
        var d = await LoadAsync(id);
        var reason = Trim(req.Reason) ?? throw ValidationException.Field("reason", "Вкажіть причину відхилення");
        if (reason.Length > 512) throw ValidationException.Field("reason", "Причина — до 512 символів");
        var before = d.Reason;
        d.Reason = reason;
        _audit.Log("ROUTE_REASON", "lab_route_deviation", d.Id, new { reason = before }, new { reason });
        await _db.SaveChangesAsync();
        return await OneAsync(d);
    }

    public async Task<object> ResolveAsync(string id, RouteResolveRequest req)
    {
        var d = await LoadAsync(id);
        if (d.ResolvedAt != null) throw new ConflictException("Порушення вже закрито") { Code = "ROUTE_DEVIATION_RESOLVED" };
        d.ResolvedAt = DateTime.UtcNow; d.ResolvedById = _current.EmployeeId; d.ResolutionNote = Trim(req.Note);
        _audit.Log("ROUTE_RESOLVE", "lab_route_deviation", d.Id, null, new { d.Kind, d.StageCode, d.ResolutionNote });
        await _db.SaveChangesAsync();
        return await OneAsync(d);
    }

    /// <summary>Ручна ескалація на наступний рівень (до завідувача).</summary>
    public async Task<object> EscalateAsync(string id)
    {
        var d = await LoadAsync(id);
        if (d.ResolvedAt != null) throw new ConflictException("Порушення вже закрито") { Code = "ROUTE_DEVIATION_RESOLVED" };
        if (d.EscalationLevel >= 2) throw new ConflictException("Досягнуто найвищого рівня ескалації") { Code = "ROUTE_ESCALATION_MAX" };
        d.EscalationLevel++; d.EscalatedAt = DateTime.UtcNow; d.EscalatedToRole = RouteEscalationRoles.For(d.EscalationLevel);
        _audit.Log("ROUTE_ESCALATE", "lab_route_deviation", d.Id, null, new { d.Kind, d.StageCode, d.EscalationLevel, d.EscalatedToRole });
        await _db.SaveChangesAsync();
        return await OneAsync(d);
    }

    /// <summary>Фіксація обраної реакції етапу в журналі порушень (гемоліз → повторний забір; прилад на ТО → інший прилад; CITO → пріоритет).</summary>
    public async Task<object> RecordReactionAsync(string barcode, RouteReactionRequest req)
    {
        var sample = await _db.Samples.FirstOrDefaultAsync(s => s.Barcode == barcode.Trim()) ?? throw NotFoundException.For("Проба", barcode);
        var c = (await RouteCaseLoader.LoadAsync(_db, null, null, false, barcode: sample.Barcode)).FirstOrDefault();
        if (c?.Route == null) throw new ConflictException("Для проби не налаштовано маршрут виконання") { Code = "ROUTE_NOT_CONFIGURED" };
        var stage = (req.StageCode ?? "").Trim().ToUpperInvariant();
        var step = c.Steps.FirstOrDefault(s => s.StageCode == stage) ?? throw ValidationException.Field("stageCode", "Етапу немає в маршруті проби");
        var trigger = (req.Trigger ?? "").Trim().ToUpperInvariant();
        var action = (req.Action ?? "").Trim().ToUpperInvariant();
        if (!RouteReactionTriggers.All.Contains(trigger)) throw ValidationException.Field("trigger", "Тригер реакції: HEMOLYSIS, ANALYZER_DOWN, CITO або OVERDUE");
        if (!RouteReactionActions.All.Contains(action)) throw ValidationException.Field("action", "Дія реакції: RECOLLECT, ALT_ANALYZER, SEND_OUT, PRIORITY або ESCALATE");
        var alt = Trim(req.AltAnalyzerId);
        if (alt != null && !await _db.Analyzers.AnyAsync(a => a.Id == alt)) throw NotFoundException.For("Аналізатор", alt);
        var d = new LabRouteDeviation
        {
            SampleId = sample.Id, Barcode = sample.Barcode, OrderId = sample.OrderId, RouteId = c.Route.Id, StageCode = stage, Kind = RouteDeviationKinds.Reaction, DetectedAt = DateTime.UtcNow,
            Reason = Trim($"{trigger} → {action}{(alt != null ? " (" + alt + ")" : "")}{(Trim(req.Note) != null ? ": " + req.Note!.Trim() : "")}"), ExecutorId = _current.EmployeeId, AnalyzerId = alt,
            ResolvedAt = DateTime.UtcNow, ResolvedById = _current.EmployeeId, ResolutionNote = "Реакцію зафіксовано"
        };
        if (d.Reason!.Length > 512) d.Reason = d.Reason[..512];
        _db.RouteDeviations.Add(d);
        _audit.Log("ROUTE_REACTION", "lab_route_deviation", d.Id, null, new { sample.Barcode, stage, trigger, action, alt });
        await _db.SaveChangesAsync();
        return new { d.Id, d.Kind, d.StageCode, d.Reason };
    }
}
