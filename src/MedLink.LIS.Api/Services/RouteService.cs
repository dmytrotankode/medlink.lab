// Технологічна карта (маршрут виконання послуги) — FR-ROU-001…012: довідник маршрутів з етапами, вибір маршруту для проби,
// фактичне виконання за стадіями проби й даними замовлення (вхід/вихід з етапу, виконавець, прилад, відхилення), реакції на ситуації.
// Розвиток шаблонів робочого процесу секцій (lab_workflow_template): стадії проби lab_sample_stage_event лишаються джерелом фактів.
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class RouteStepRequest
{
    public string StageCode { get; set; } = "";
    public string? Name { get; set; }
    public bool IsRequired { get; set; } = true;
    public string? DivisionId { get; set; }
    public string? RoleCode { get; set; }
    public string? CompetencyKind { get; set; }
    public string? CompetencyCode { get; set; }
    public string? AnalyzerId { get; set; }
    public List<string>? AltAnalyzerIds { get; set; }
    public int NormMinutes { get; set; }
    public int NormWaitMinutes { get; set; }
    public int ToleranceMinutes { get; set; }
    public List<RouteChecklistItem>? Checklist { get; set; }
    public List<RouteReaction>? Reactions { get; set; }
}

public sealed class RouteMapRequest
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? SectionCode { get; set; }
    public string? TestCode { get; set; }
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;
    public int EscalationMinutes { get; set; } = 30;
    public string? Note { get; set; }
    public List<RouteStepRequest> Steps { get; set; } = new();
}

/// <summary>Подія проби в маршруті: реальна (стадія проби) або похідна від даних проби/замовлення (реєстрація, забір, приймання, верифікація, видача).</summary>
public sealed record RouteEvent(string Code, DateTime At, string? ById, string? InstrumentId, bool Synthetic, string? Note);

/// <summary>Проба з маршрутом і подіями — вхід для контролю й аналітики.</summary>
public sealed class RouteCase
{
    public string SampleId { get; init; } = "";
    public string Barcode { get; init; } = "";
    public string OrderId { get; init; } = "";
    public string OrderNumber { get; init; } = "";
    public bool IsCito { get; init; }
    public string SampleStatus { get; init; } = "";
    public string OrderStatus { get; init; } = "";
    public bool IsHemolyzed { get; init; }
    public string? SectionId { get; init; }
    public string? SectionCode { get; init; }
    public List<string> TestCodes { get; init; } = new();
    public LabRouteMap? Route { get; set; }
    public List<LabRouteStep> Steps { get; set; } = new();
    public List<RouteEvent> Events { get; init; } = new();

    /// <summary>Проба ще в роботі: не відбракована, не утилізована, замовлення не завершене.</summary>
    public bool IsActive => SampleStatus is not (SampleStatuses.Rejected or SampleStatuses.Disposed or SampleStatuses.Stored)
        && OrderStatus is not (OrderStatuses.Completed or OrderStatuses.Released or OrderStatuses.Cancelled or OrderStatuses.Rejected);
}

public enum StepState { Done, Current, Pending, Skipped }

public sealed record StepTiming(LabRouteStep Step, StepState State, DateTime? EntryAt, DateTime? ExitAt, double? Minutes, string? ExecutorId, string? InstrumentId, bool Overdue, double OverMinutes);

public static class RouteTiming
{
    /// <summary>
    /// Хронометраж етапів: вхід у етап — перша подія з кодом етапу; вихід — вхід у наступний (за порядком маршруту) етап, що має подію.
    /// Поточний етап — найдальший виконаний, якщо наступних подій немає; його тривалість — від входу до «зараз». Прострочення — тривалість &gt; норма + очікування + допуск.
    /// Фінальний етап маршруту норм не має. Пропущений — обов'язковий етап без події, за яким уже є подія наступного етапу.
    /// </summary>
    public static List<StepTiming> Compute(RouteCase c, DateTime now)
    {
        var steps = c.Steps.OrderBy(s => s.Seq).ToList();
        var entries = steps.Select(s => c.Events.Where(e => e.Code == s.StageCode).OrderBy(e => e.At).FirstOrDefault()).ToList();
        var lastDone = entries.FindLastIndex(e => e != null);
        var result = new List<StepTiming>();
        for (var i = 0; i < steps.Count; i++)
        {
            var s = steps[i];
            var ev = entries[i];
            if (ev == null)
            {
                result.Add(new StepTiming(s, i < lastDone && s.IsRequired ? StepState.Skipped : StepState.Pending, null, null, null, null, null, false, 0));
                continue;
            }
            var next = entries.Skip(i + 1).FirstOrDefault(e => e != null && e.At >= ev.At);
            var isLast = i == steps.Count - 1;
            var isCurrent = next == null && i == lastDone;
            DateTime? exit = next?.At;
            double? minutes = isLast ? null : exit != null ? (exit.Value - ev.At).TotalMinutes : isCurrent && c.IsActive ? Math.Max(0, (now - ev.At).TotalMinutes) : null;
            var limit = s.LimitMinutes;
            var over = !isLast && limit > 0 && minutes.HasValue ? Math.Max(0, minutes.Value - limit) : 0;
            result.Add(new StepTiming(s, isCurrent && !isLast ? StepState.Current : StepState.Done, ev.At, exit, minutes.HasValue ? Math.Round(minutes.Value, 1) : null, ev.ById, ev.InstrumentId, over > 0, Math.Round(over, 1)));
        }
        return result;
    }

    /// <summary>Порушення порядку: подія етапу з більшим номером у маршруті раніше за подію етапу з меншим номером.</summary>
    public static int OrderViolations(RouteCase c)
    {
        var steps = c.Steps.OrderBy(s => s.Seq).ToList();
        var at = steps.Select(s => c.Events.Where(e => e.Code == s.StageCode).Select(e => (DateTime?)e.At).Min()).ToList();
        var n = 0;
        for (var i = 1; i < at.Count; i++)
            if (at[i] != null && at.Take(i).Any(p => p != null && p > at[i])) n++;
        return n;
    }
}

public static class RouteCaseLoader
{
    public static readonly string[] BuiltInStages = { "REGISTERED", "COLLECTED", "IN_TRANSIT", "RECEIVED", "VERIFIED", "RELEASED" };

    public static async Task<(List<LabRouteMap> Routes, List<LabRouteStep> Steps)> RoutesAsync(LisDbContext db, bool includeInactive = false)
    {
        var rq = db.RouteMaps.AsNoTracking().AsQueryable();
        if (!includeInactive) rq = rq.Where(r => r.IsActive);
        var routes = await rq.OrderBy(r => r.Code).ToListAsync();
        var ids = routes.Select(r => r.Id).ToList();
        var steps = await db.RouteSteps.AsNoTracking().Where(s => ids.Contains(s.RouteId)).OrderBy(s => s.Seq).ToListAsync();
        return (routes, steps);
    }

    /// <summary>Маршрут проби: збіг показника й підрозділу (3) &gt; підрозділ (2) &gt; загальний (1); за рівних — позначений за замовчуванням, потім за кодом.</summary>
    public static LabRouteMap? Pick(List<LabRouteMap> routes, string? sectionCode, List<string> testCodes)
    {
        int Score(LabRouteMap r)
        {
            if (r.SectionCode != null && !string.Equals(r.SectionCode, sectionCode, StringComparison.OrdinalIgnoreCase)) return 0;
            if (r.TestCode != null) return testCodes.Contains(r.TestCode) ? 3 : 0;
            return r.SectionCode != null ? 2 : 1;
        }
        return routes.Select(r => (r, s: Score(r))).Where(x => x.s > 0).OrderByDescending(x => x.s).ThenByDescending(x => x.r.IsDefault).ThenBy(x => x.r.Code).Select(x => x.r).FirstOrDefault();
    }

    /// <summary>Проби з подіями й маршрутом. Фільтри: штрихкод; активні (у роботі); період за датою замовлення.</summary>
    public static async Task<List<RouteCase>> LoadAsync(LisDbContext db, DateTime? from, DateTime? to, bool onlyActive, string? barcode = null, string? sectionCode = null, string? routeId = null, int limit = 3000)
    {
        var (routes, allSteps) = await RoutesAsync(db);
        var q = from s in db.Samples.AsNoTracking() join o in db.Orders.AsNoTracking() on s.OrderId equals o.Id select new { s, o };
        if (barcode != null) q = q.Where(x => x.s.Barcode == barcode);
        else if (onlyActive)
        {
            var since = DateTime.UtcNow.AddDays(-14);
            q = q.Where(x => x.o.OrderDatetime >= since && (x.s.Status == SampleStatuses.Collected || x.s.Status == SampleStatuses.InTransit || x.s.Status == SampleStatuses.Received || x.s.Status == SampleStatuses.Processing));
        }
        else
        {
            if (from != null) q = q.Where(x => x.o.OrderDatetime >= from);
            if (to != null) q = q.Where(x => x.o.OrderDatetime < to);
        }
        var rows = await q.OrderByDescending(x => x.o.OrderDatetime).Take(limit).ToListAsync();
        if (rows.Count == 0) return new();
        var sampleIds = rows.Select(r => r.s.Id).ToList();
        var events = (await db.StageEvents.AsNoTracking().Where(e => sampleIds.Contains(e.SampleId)).ToListAsync()).ToLookup(e => e.SampleId);
        var oTests = await db.OrderTests.AsNoTracking().Where(t => t.SampleId != null && sampleIds.Contains(t.SampleId)).Select(t => new { t.Id, t.SampleId, t.TestId, t.TestCode }).ToListAsync();
        var testIds = oTests.Select(t => t.TestId).Distinct().ToList();
        var testSection = await db.Tests.AsNoTracking().Where(t => testIds.Contains(t.Id)).Select(t => new { t.Id, t.LabSectionId }).ToDictionaryAsync(t => t.Id, t => t.LabSectionId);
        var sections = await db.Sections.AsNoTracking().Select(s => new { s.Id, s.Code }).ToDictionaryAsync(s => s.Id, s => s.Code);
        var otIds = oTests.Select(t => t.Id).ToList();
        var verified = (await db.Results.AsNoTracking().Where(r => otIds.Contains(r.OrderTestId) && r.VerifiedAt != null).Select(r => new { r.OrderTestId, r.VerifiedAt, r.VerifiedById }).ToListAsync())
            .GroupBy(r => r.OrderTestId).ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.VerifiedAt).First());

        var result = new List<RouteCase>();
        foreach (var x in rows)
        {
            var s = x.s; var o = x.o;
            var tests = oTests.Where(t => t.SampleId == s.Id).ToList();
            var sectionId = s.LabSectionId ?? tests.Select(t => testSection.GetValueOrDefault(t.TestId)).FirstOrDefault(v => v != null);
            var secCode = sectionId != null ? sections.GetValueOrDefault(sectionId) : null;
            var codes = tests.Select(t => t.TestCode).Distinct().ToList();
            var c = new RouteCase
            {
                SampleId = s.Id, Barcode = s.Barcode, OrderId = o.Id, OrderNumber = o.OrderNumber, IsCito = o.IsUrgentCito, SampleStatus = s.Status, OrderStatus = o.Status,
                IsHemolyzed = s.IsHemolyzed, SectionId = sectionId, SectionCode = secCode, TestCodes = codes
            };
            var real = events[s.Id].OrderBy(e => e.At).ToList();
            c.Events.AddRange(real.Select(e => new RouteEvent(e.StageCode, e.At, e.ById, e.InstrumentId, false, e.Note)));
            void Synth(string code, DateTime? at, string? by) { if (at != null && !real.Any(e => e.StageCode == code)) c.Events.Add(new RouteEvent(code, at.Value, by, null, true, null)); }
            Synth("REGISTERED", o.OrderDatetime, o.CreatedById);
            Synth("COLLECTED", s.CollectedAt, s.CollectedById);
            Synth("RECEIVED", s.ReceivedAt, s.ReceivedById);
            var ver = tests.Select(t => verified.GetValueOrDefault(t.Id)).Where(v => v != null).OrderByDescending(v => v!.VerifiedAt).FirstOrDefault();
            Synth("VERIFIED", ver?.VerifiedAt, ver?.VerifiedById);
            Synth("RELEASED", o.ReleasedAt, null);
            c.Events.Sort((a, b) => a.At.CompareTo(b.At));
            c.Route = Pick(routes, secCode, codes);
            if (c.Route == null) continue;
            if (routeId != null && c.Route.Id != routeId) continue;
            if (sectionCode != null && !string.Equals(secCode, sectionCode, StringComparison.OrdinalIgnoreCase)) continue;
            c.Steps = allSteps.Where(st => st.RouteId == c.Route.Id).OrderBy(st => st.Seq).ToList();
            result.Add(c);
        }
        return result;
    }
}

public sealed class RouteService
{
    private static readonly string[] CompetencyKinds = { "TEST", "ANALYZER", "SECTION", "PROCEDURE" };
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;

    public RouteService(LisDbContext db, IAuditService audit) { _db = db; _audit = audit; }

    private static string? Trim(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    // ================================================================== довідник маршрутів

    public async Task<List<object>> ListAsync()
    {
        var (routes, steps) = await RouteCaseLoader.RoutesAsync(_db, includeInactive: true);
        return routes.Select(r =>
        {
            var st = steps.Where(s => s.RouteId == r.Id).ToList();
            return (object)new { r.Id, r.Code, r.Name, r.SectionCode, r.TestCode, r.IsDefault, r.IsActive, r.EscalationMinutes, stepsCount = st.Count, totalNormMinutes = st.Sum(s => s.NormMinutes + s.NormWaitMinutes) };
        }).ToList();
    }

    public async Task<object> GetAsync(string id)
    {
        var r = await _db.RouteMaps.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Маршрут", id);
        var steps = await _db.RouteSteps.AsNoTracking().Where(s => s.RouteId == id).OrderBy(s => s.Seq).ToListAsync();
        var analyzers = await _db.Analyzers.AsNoTracking().Select(a => new { a.Id, a.Name }).ToDictionaryAsync(a => a.Id, a => a.Name);
        var divisions = await _db.Divisions.AsNoTracking().Select(d => new { d.Id, d.Name }).ToDictionaryAsync(d => d.Id, d => d.Name);
        return new
        {
            r.Id, r.Code, r.Name, r.SectionCode, r.TestCode, r.IsDefault, r.IsActive, r.EscalationMinutes, r.Note,
            steps = steps.Select(s => new
            {
                s.Id, s.Seq, s.StageCode, s.Name, s.IsRequired, s.DivisionId, divisionName = s.DivisionId != null ? divisions.GetValueOrDefault(s.DivisionId) : null,
                s.RoleCode, s.CompetencyKind, s.CompetencyCode, s.AnalyzerId, analyzerName = s.AnalyzerId != null ? analyzers.GetValueOrDefault(s.AnalyzerId) : null,
                altAnalyzerIds = SplitIds(s.AltAnalyzerIds), s.NormMinutes, s.NormWaitMinutes, s.ToleranceMinutes, limitMinutes = s.LimitMinutes, checklist = s.Checklist, reactions = s.Reactions
            })
        };
    }

    private static List<string> SplitIds(string? s) => string.IsNullOrWhiteSpace(s) ? new() : s.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    /// <summary>Допоміжні списки екрана налаштування: коди етапів із шаблонів стадій, вбудовані етапи, тригери й дії реакцій.</summary>
    public async Task<object> OptionsAsync()
    {
        var templates = await _db.WorkflowTemplates.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.Code).ToListAsync();
        var sections = await _db.Sections.AsNoTracking().Where(s => s.IsActive).OrderBy(s => s.Code).Select(s => new { s.Code, s.Name }).ToListAsync();
        return new
        {
            builtInStages = RouteCaseLoader.BuiltInStages,
            templateStages = templates.Select(t => new { template = t.Code, stages = t.Stages.Select(s => new { s.Code, s.Name }) }),
            sections, triggers = RouteReactionTriggers.All, actions = RouteReactionActions.All, deviationKinds = RouteDeviationKinds.All,
            competencyKinds = CompetencyKinds
        };
    }

    public async Task<object> SaveAsync(string? id, RouteMapRequest req)
    {
        LabRouteMap? r = null;
        if (id != null) r = await _db.RouteMaps.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Маршрут", id);
        var code = (req.Code ?? "").Trim().ToUpperInvariant();
        if (code.Length == 0) throw ValidationException.Field("code", "Вкажіть код маршруту");
        if (string.IsNullOrWhiteSpace(req.Name)) throw ValidationException.Field("name", "Назва обов'язкова");
        if (req.EscalationMinutes < 0) throw ValidationException.Field("escalationMinutes", "Хвилини ескалації не можуть бути від'ємними");
        if (req.Steps.Count == 0) throw ValidationException.Field("steps", "Маршрут має містити хоча б один етап");
        if (await _db.RouteMaps.AnyAsync(x => x.Code == code && x.Id != (id ?? ""))) throw new ConflictException("Маршрут із таким кодом уже є") { Code = "ROUTE_CODE_EXISTS" };
        var sectionCode = Trim(req.SectionCode);
        if (sectionCode != null && !await _db.Sections.AnyAsync(s => s.Code == sectionCode)) throw ValidationException.Field("sectionCode", "Підрозділ не знайдено");
        var testCode = Trim(req.TestCode);
        if (testCode != null && !await _db.Tests.AnyAsync(t => t.Code == testCode)) throw ValidationException.Field("testCode", "Показник не знайдено");

        var seen = new HashSet<string>();
        var steps = new List<LabRouteStep>();
        var seq = 0;
        foreach (var s in req.Steps)
        {
            var stage = (s.StageCode ?? "").Trim().ToUpperInvariant();
            if (stage.Length == 0) throw ValidationException.Field("steps", "Кожен етап має код");
            if (!seen.Add(stage)) throw ValidationException.Field("steps", "Код етапу в маршруті не повторюється");
            if (s.NormMinutes < 0 || s.NormWaitMinutes < 0 || s.ToleranceMinutes < 0) throw ValidationException.Field("steps", "Нормативи часу не можуть бути від'ємними");
            var ck = (s.CompetencyKind ?? "").Trim().ToUpperInvariant();
            if (ck.Length > 0 && (!CompetencyKinds.Contains(ck) || string.IsNullOrWhiteSpace(s.CompetencyCode))) throw ValidationException.Field("steps", "Допуск етапу: вид TEST, ANALYZER, SECTION або PROCEDURE і код");
            if (!string.IsNullOrWhiteSpace(s.AnalyzerId) && !await _db.Analyzers.AnyAsync(a => a.Id == s.AnalyzerId)) throw NotFoundException.For("Аналізатор", s.AnalyzerId);
            var alts = (s.AltAnalyzerIds ?? new()).Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim()).Distinct().ToList();
            foreach (var a in alts) if (!await _db.Analyzers.AnyAsync(x => x.Id == a)) throw NotFoundException.For("Аналізатор", a);
            if (!string.IsNullOrWhiteSpace(s.DivisionId) && !await _db.Divisions.AnyAsync(d => d.Id == s.DivisionId)) throw ValidationException.Field("steps", "Підрозділ етапу не знайдено");
            var reactions = (s.Reactions ?? new()).Select(x => new RouteReaction { Trigger = (x.Trigger ?? "").Trim().ToUpperInvariant(), Action = (x.Action ?? "").Trim().ToUpperInvariant(), AltAnalyzerId = Trim(x.AltAnalyzerId), Note = Trim(x.Note) }).ToList();
            foreach (var x in reactions)
            {
                if (!RouteReactionTriggers.All.Contains(x.Trigger)) throw ValidationException.Field("steps", "Тригер реакції: HEMOLYSIS, ANALYZER_DOWN, CITO або OVERDUE");
                if (!RouteReactionActions.All.Contains(x.Action)) throw ValidationException.Field("steps", "Дія реакції: RECOLLECT, ALT_ANALYZER, SEND_OUT, PRIORITY або ESCALATE");
            }
            var checklist = (s.Checklist ?? new()).Where(c => !string.IsNullOrWhiteSpace(c.Text)).Select(c => new RouteChecklistItem { Text = c.Text.Trim(), Required = c.Required }).ToList();
            var step = new LabRouteStep
            {
                Seq = ++seq, StageCode = stage, Name = Trim(s.Name) ?? stage, IsRequired = s.IsRequired, DivisionId = Trim(s.DivisionId), RoleCode = Trim(s.RoleCode),
                CompetencyKind = ck.Length == 0 ? null : ck, CompetencyCode = ck.Length == 0 ? null : Trim(s.CompetencyCode), AnalyzerId = Trim(s.AnalyzerId),
                AltAnalyzerIds = alts.Count == 0 ? null : string.Join(",", alts), NormMinutes = s.NormMinutes, NormWaitMinutes = s.NormWaitMinutes, ToleranceMinutes = s.ToleranceMinutes
            };
            step.Checklist = checklist; step.Reactions = reactions;
            steps.Add(step);
        }

        object? before = null;
        if (r == null) { r = new LabRouteMap(); _db.RouteMaps.Add(r); }
        else
        {
            before = new { r.Code, r.Name, r.SectionCode, r.TestCode };
            _db.RouteSteps.RemoveRange(await _db.RouteSteps.Where(s => s.RouteId == r.Id).ToListAsync());
            await _db.SaveChangesAsync();
        }
        r.Code = code; r.Name = req.Name.Trim(); r.SectionCode = sectionCode; r.TestCode = testCode; r.IsDefault = req.IsDefault; r.IsActive = req.IsActive;
        r.EscalationMinutes = req.EscalationMinutes; r.Note = Trim(req.Note);
        if (r.IsDefault)
            foreach (var other in await _db.RouteMaps.Where(x => x.IsDefault && x.Id != r.Id && x.SectionCode == r.SectionCode && x.TestCode == r.TestCode).ToListAsync()) other.IsDefault = false;
        foreach (var st in steps) { st.RouteId = r.Id; _db.RouteSteps.Add(st); }
        _audit.Log(id == null ? "CREATE" : "UPDATE", "lab_route_map", r.Id, before, new { code, r.Name, steps = steps.Select(s => s.StageCode) });
        await _db.SaveChangesAsync();
        return await GetAsync(r.Id);
    }

    public async Task DeleteAsync(string id)
    {
        var r = await _db.RouteMaps.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Маршрут", id);
        _db.RouteSteps.RemoveRange(await _db.RouteSteps.Where(s => s.RouteId == id).ToListAsync());
        _db.RouteMaps.Remove(r);
        _audit.Log("DELETE", "lab_route_map", id, new { r.Code, r.Name }, null);
        await _db.SaveChangesAsync();
    }

    // ================================================================== фактичне виконання

    /// <summary>Виконання маршруту пробою: етапи з нормами й фактом, відхилення, чек-листи, реакції, що спрацювали.</summary>
    public async Task<object> ExecutionAsync(string barcode)
    {
        var code = barcode.Trim();
        var c = (await RouteCaseLoader.LoadAsync(_db, null, null, false, barcode: code)).FirstOrDefault();
        if (c == null)
        {
            if (!await _db.Samples.AnyAsync(s => s.Barcode == code)) throw NotFoundException.For("Проба", code);
            return new { barcode = code, route = (object?)null, steps = Array.Empty<object>(), message = "Для проби не налаштовано маршрут виконання" };
        }
        var now = DateTime.UtcNow;
        var timing = RouteTiming.Compute(c, now);
        var employees = await _db.Employees.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.Caption ?? "");
        var analyzers = await _db.Analyzers.AsNoTracking().ToDictionaryAsync(a => a.Id);
        var deviations = await _db.RouteDeviations.AsNoTracking().Where(d => d.SampleId == c.SampleId).OrderBy(d => d.DetectedAt).ToListAsync();
        var firstCode = c.Events.Count > 0 ? c.Events[0].At : (DateTime?)null;
        var lastEvent = c.Events.Count > 0 ? c.Events[^1].At : (DateTime?)null;
        var currentIdx = timing.FindIndex(t => t.State == StepState.Current);

        bool AnalyzerDown(string? id) => id != null && analyzers.TryGetValue(id, out var a) && (!a.IsActive || a.ServiceStatus != AnalyzerServiceStatuses.Active || a.OfflineSince != null);
        var suggestions = new List<object>();
        foreach (var t in timing.Where((t, i) => t.State is StepState.Current or StepState.Pending && (currentIdx < 0 || i >= currentIdx)))
            foreach (var rx in t.Step.Reactions)
            {
                var fired = rx.Trigger switch
                {
                    RouteReactionTriggers.Hemolysis => c.IsHemolyzed,
                    RouteReactionTriggers.AnalyzerDown => AnalyzerDown(t.Step.AnalyzerId),
                    RouteReactionTriggers.Cito => c.IsCito,
                    RouteReactionTriggers.Overdue => t.Overdue,
                    _ => false
                };
                if (!fired) continue;
                var alt = rx.Action == RouteReactionActions.AltAnalyzer
                    ? (new[] { rx.AltAnalyzerId }.Concat(SplitIds(t.Step.AltAnalyzerIds)).FirstOrDefault(a => a != null && !AnalyzerDown(a) && analyzers.ContainsKey(a)))
                    : null;
                suggestions.Add(new { stageCode = t.Step.StageCode, trigger = rx.Trigger, action = rx.Action, altAnalyzerId = alt, altAnalyzerName = alt != null ? analyzers[alt].Name : null, rx.Note });
            }

        return new
        {
            barcode = c.Barcode, sampleId = c.SampleId, orderId = c.OrderId, orderNumber = c.OrderNumber, isCito = c.IsCito, sampleStatus = c.SampleStatus, section = c.SectionCode,
            route = new { c.Route!.Id, c.Route.Code, c.Route.Name, c.Route.EscalationMinutes },
            totalMinutes = firstCode != null && lastEvent != null ? Math.Round((lastEvent.Value - firstCode.Value).TotalMinutes, 1) : (double?)null,
            orderViolations = RouteTiming.OrderViolations(c),
            steps = timing.Select(t => new
            {
                t.Step.Seq, t.Step.StageCode, t.Step.Name, t.Step.IsRequired, state = t.State.ToString().ToUpperInvariant(), entryAt = t.EntryAt, exitAt = t.ExitAt, minutes = t.Minutes,
                normMinutes = t.Step.NormMinutes, normWaitMinutes = t.Step.NormWaitMinutes, toleranceMinutes = t.Step.ToleranceMinutes, limitMinutes = t.Step.LimitMinutes, t.Overdue, overMinutes = t.OverMinutes,
                executorId = t.ExecutorId, executorName = t.ExecutorId != null ? employees.GetValueOrDefault(t.ExecutorId) : null,
                instrumentId = t.InstrumentId, instrumentName = t.InstrumentId != null && analyzers.TryGetValue(t.InstrumentId, out var ia) ? ia.Name : null,
                plannedAnalyzerId = t.Step.AnalyzerId, plannedAnalyzerName = t.Step.AnalyzerId != null && analyzers.TryGetValue(t.Step.AnalyzerId, out var pa) ? pa.Name : null,
                roleCode = t.Step.RoleCode, checklist = t.Step.Checklist, reactions = t.Step.Reactions,
                deviations = deviations.Where(d => d.StageCode == t.Step.StageCode).Select(d => new { d.Id, d.Kind, d.Reason, d.MinutesOver, d.EscalationLevel, resolved = d.ResolvedAt != null })
            }),
            suggestions,
            deviations = deviations.Select(d => new { d.Id, d.StageCode, d.Kind, d.DetectedAt, d.MinutesOver, d.Reason, d.EscalationLevel, d.ResolvedAt })
        };
    }
}
