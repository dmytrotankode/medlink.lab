// Аналіз маршрутів виконання (FR-ROU-021…028): вузькі місця, порівняння маршрутів і підрозділів, сценарій «що буде, якщо»
// (другий прилад / подовжена зміна — просте моделювання на історичних даних), журнал подій у CSV для process mining.
using System.Globalization;
using System.Text;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class RouteAnalyticsService
{
    private readonly LisDbContext _db;
    public RouteAnalyticsService(LisDbContext db) => _db = db;

    private static double R(double v) => Math.Round(v, 1);
    private static (DateTime From, DateTime To) Period(DateTime? from, DateTime? to)
    {
        var end = to == null ? DateTime.UtcNow : to.Value.TimeOfDay == TimeSpan.Zero ? to.Value.Date.AddDays(1) : to.Value;
        var start = from ?? end.AddDays(-30);
        if (end < start) throw ValidationException.Field("to", "Кінець періоду раніше за початок");
        return (start, end);
    }

    /// <summary>Завершені проходження етапів (є вихід) за період — вхід для статистики.</summary>
    private sealed record Pass(RouteCase Case, StepTiming Timing);

    private async Task<(List<RouteCase> Cases, List<Pass> Passes, DateTime From, DateTime To)> LoadAsync(DateTime? from, DateTime? to, string? routeId, string? sectionCode)
    {
        var (f, t) = Period(from, to);
        var cases = await RouteCaseLoader.LoadAsync(_db, f, t, false, sectionCode: sectionCode, routeId: routeId);
        var now = DateTime.UtcNow;
        var passes = new List<Pass>();
        foreach (var c in cases)
            foreach (var s in RouteTiming.Compute(c, now))
                if (s.State == StepState.Done && s.Minutes.HasValue) passes.Add(new Pass(c, s));
        return (cases, passes, f, t);
    }

    // ================================================================== вузькі місця

    public async Task<object> BottlenecksAsync(DateTime? from, DateTime? to, string? routeId, string? sectionCode)
    {
        var (cases, passes, f, t) = await LoadAsync(from, to, routeId, sectionCode);
        var routes = cases.Where(c => c.Route != null).Select(c => c.Route!).DistinctBy(r => r.Id).ToDictionary(r => r.Id);
        var rows = passes.GroupBy(p => (RouteId: p.Case.Route!.Id, p.Timing.Step.StageCode)).Select(g =>
        {
            var step = g.First().Timing.Step;
            var mins = g.Select(p => p.Timing.Minutes!.Value).ToList();
            var limit = step.LimitMinutes;
            var overdue = g.Count(p => p.Timing.Overdue);
            var overTotal = g.Sum(p => p.Timing.OverMinutes);
            var p90 = TatCalculator.P90(mins) ?? 0;
            var ratio = limit > 0 ? p90 / limit : 0;
            var pct = g.Count() == 0 ? 0 : overdue * 100.0 / g.Count();
            var rec = limit == 0 ? "NO_NORM" : pct >= 30 ? "ADD_CAPACITY" : pct >= 10 ? "REVIEW_SCHEDULE" : (TatCalculator.Median(mins) ?? 0) < limit * 0.3 && step.NormMinutes > 0 ? "REVIEW_NORM" : "OK";
            return new
            {
                routeId = g.Key.RouteId, routeCode = routes.GetValueOrDefault(g.Key.RouteId)?.Code, stageCode = step.StageCode, stageName = step.Name, seq = step.Seq,
                n = mins.Count, avgMinutes = R(mins.Average()), medianMinutes = R(TatCalculator.Median(mins) ?? 0), p90Minutes = R(p90), limitMinutes = limit,
                overdueCount = overdue, overduePct = R(pct), overMinutesTotal = R(overTotal), p90ToLimit = Math.Round(ratio, 2), recommendation = rec
            };
        }).OrderByDescending(r => r.overMinutesTotal).ThenByDescending(r => r.p90ToLimit).ToList();
        return new { from = f, to = t, cases = cases.Count, steps = rows, top = rows.Where(r => r.overdueCount > 0).Take(3) };
    }

    // ================================================================== порівняння

    public async Task<object> CompareAsync(DateTime? from, DateTime? to)
    {
        var (cases, passes, f, t) = await LoadAsync(from, to, null, null);
        var deviations = await _db.RouteDeviations.AsNoTracking().Where(d => d.DetectedAt >= f && d.DetectedAt < t).ToListAsync();
        var sampleDev = deviations.GroupBy(d => d.SampleId).ToDictionary(g => g.Key, g => g.Count());
        var sections = await _db.Sections.AsNoTracking().Select(s => new { s.Code, s.Name }).ToDictionaryAsync(s => s.Code, s => s.Name);

        object Group(IGrouping<string, RouteCase> g, string? name)
        {
            var totals = g.Where(c => c.Events.Count >= 2).Select(c => (c.Events[^1].At - c.Events[0].At).TotalMinutes).ToList();
            var overdueCases = passes.Where(p => p.Timing.Overdue && g.Contains(p.Case)).Select(p => p.Case.SampleId).Distinct().Count();
            return new
            {
                key = g.Key, name, cases = g.Count(), withTotal = totals.Count, avgTotalMinutes = totals.Count == 0 ? (double?)null : R(totals.Average()),
                medianTotalMinutes = TatCalculator.Median(totals) is { } m ? R(m) : (double?)null, p90TotalMinutes = TatCalculator.P90(totals) is { } p ? R(p) : (double?)null,
                overdueCases, overduePct = g.Count() == 0 ? 0 : R(overdueCases * 100.0 / g.Count()), cito = g.Count(c => c.IsCito),
                orderViolations = g.Sum(RouteTiming.OrderViolations), deviations = g.Sum(c => sampleDev.GetValueOrDefault(c.SampleId))
            };
        }
        var byRoute = cases.Where(c => c.Route != null).GroupBy(c => c.Route!.Code).Select(g => Group(g, g.First().Route!.Name)).ToList();
        var bySection = cases.GroupBy(c => c.SectionCode ?? "—").Select(g => Group(g, sections.GetValueOrDefault(g.Key))).ToList();
        return new { from = f, to = t, cases = cases.Count, routes = byRoute, sections = bySection };
    }

    // ================================================================== «що буде, якщо»

    /// <summary>
    /// Моделювання на історії: на етапі stageCode ємність зростає в k разів (другий прилад: k = 2; подовжена зміна: k = (база + додаткові години) / база).
    /// Наближення черги: завантаження ρ = Σ(обслуговування) / (робочий час періоду × кількість приладів), після зміни ρ' = ρ / k;
    /// очікування кожного випадку масштабується множником (ρ'/(1−ρ')) / (ρ/(1−ρ)); обслуговування (норма етапу) не змінюється.
    /// </summary>
    public async Task<object> WhatIfAsync(DateTime? from, DateTime? to, string? routeId, string? stageCode, double? capacityFactor, double? extraShiftHours, double? baseShiftHours)
    {
        var stage = (stageCode ?? "").Trim().ToUpperInvariant();
        if (stage.Length == 0) throw ValidationException.Field("stageCode", "Вкажіть етап для моделювання");
        var baseHours = baseShiftHours is > 0 ? baseShiftHours.Value : 8;
        double k;
        string scenario;
        if (extraShiftHours is > 0) { k = (baseHours + extraShiftHours.Value) / baseHours; scenario = "SHIFT"; }
        else { k = capacityFactor ?? 2; scenario = "CAPACITY"; }
        if (k <= 1) throw ValidationException.Field("capacityFactor", "Коефіцієнт ємності має бути більшим за 1");
        if (k > 10) throw ValidationException.Field("capacityFactor", "Коефіцієнт ємності — до 10");

        var (cases, passes, f, t) = await LoadAsync(from, to, routeId, null);
        var stagePasses = passes.Where(p => p.Timing.Step.StageCode == stage).ToList();
        if (stagePasses.Count == 0) return new { from = f, to = t, stageCode = stage, scenario, capacityFactor = Math.Round(k, 2), n = 0, message = "За період немає завершених проходжень цього етапу" };

        var step = stagePasses[0].Timing.Step;
        var days = Math.Max(1.0, (t - f).TotalDays);
        var machines = Math.Max(1, stagePasses.Select(p => p.Timing.InstrumentId).Where(i => !string.IsNullOrEmpty(i)).Distinct().Count());
        double Service(StepTiming s) => step.NormMinutes > 0 ? Math.Min(s.Minutes!.Value, step.NormMinutes) : Math.Min(s.Minutes!.Value, Math.Max(1, step.NormWaitMinutes + 1));
        var busy = stagePasses.Sum(p => Service(p.Timing));
        var rho = Math.Clamp(busy / (days * baseHours * 60 * machines), 0.05, 0.95);
        var rhoNew = Math.Clamp(rho / k, 0.01, 0.95);
        var factor = (rhoNew / (1 - rhoNew)) / (rho / (1 - rho));

        var limit = step.LimitMinutes;
        var before = stagePasses.Select(p => p.Timing.Minutes!.Value).ToList();
        var after = stagePasses.Select(p => { var s = Service(p.Timing); var wait = Math.Max(0, p.Timing.Minutes!.Value - s); return s + wait * factor; }).ToList();
        int Overdue(List<double> xs) => limit <= 0 ? 0 : xs.Count(x => x > limit);
        var avgBefore = before.Average(); var avgAfter = after.Average();
        var routeCases = cases.Count(c => c.Steps.Any(s => s.StageCode == stage));
        return new
        {
            from = f, to = t, stageCode = stage, stageName = step.Name, scenario, capacityFactor = Math.Round(k, 2), n = before.Count, machines, baseShiftHours = baseHours,
            utilizationBefore = Math.Round(rho, 2), utilizationAfter = Math.Round(rhoNew, 2), waitFactor = Math.Round(factor, 3), limitMinutes = limit,
            before = new { avgMinutes = R(avgBefore), p90Minutes = R(TatCalculator.P90(before) ?? 0), overdueCount = Overdue(before), overduePct = R(Overdue(before) * 100.0 / before.Count) },
            after = new { avgMinutes = R(avgAfter), p90Minutes = R(TatCalculator.P90(after) ?? 0), overdueCount = Overdue(after), overduePct = R(Overdue(after) * 100.0 / after.Count) },
            savedMinutesPerCase = R(avgBefore - avgAfter), savedMinutesTotal = R((avgBefore - avgAfter) * before.Count), casesThroughStage = routeCases,
            assumptions = "Модель черги: ρ = Σ обслуговування / (дні × години зміни × кількість приладів); очікування масштабується множником (ρ'/(1-ρ'))/(ρ/(1-ρ)); обслуговування — норма етапу."
        };
    }

    // ================================================================== журнал подій для process mining

    public async Task<byte[]> EventLogCsvAsync(DateTime? from, DateTime? to, string? routeId, string? sectionCode)
    {
        var (f, t) = Period(from, to);
        var cases = await RouteCaseLoader.LoadAsync(_db, f, t, false, sectionCode: sectionCode, routeId: routeId, limit: 20000);
        var employees = await _db.Employees.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.Caption ?? "");
        var analyzers = await _db.Analyzers.AsNoTracking().Select(a => new { a.Id, a.Name }).ToDictionaryAsync(a => a.Id, a => a.Name);
        var deviations = (await _db.RouteDeviations.AsNoTracking().Where(d => d.DetectedAt >= f.AddDays(-30) && d.DetectedAt < t.AddDays(30)).ToListAsync())
            .GroupBy(d => (d.SampleId, d.StageCode)).ToDictionary(g => g.Key, g => string.Join("|", g.Select(d => d.Kind).Distinct()));
        var sb = new StringBuilder();
        sb.Append("case_id,activity,timestamp,resource,instrument,route,section,order_number,is_cito,source,deviation\r\n");
        foreach (var c in cases.OrderBy(c => c.Events.Count > 0 ? c.Events[0].At : DateTime.MaxValue))
            foreach (var e in c.Events)
            {
                var step = c.Steps.FirstOrDefault(s => s.StageCode == e.Code);
                var resource = e.ById != null ? (employees.GetValueOrDefault(e.ById) is { Length: > 0 } n ? n : e.ById) : "";
                var instrument = e.InstrumentId != null ? analyzers.GetValueOrDefault(e.InstrumentId) ?? e.InstrumentId : "";
                var cells = new[]
                {
                    c.Barcode, step?.Name ?? e.Code, e.At.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture), resource, instrument, c.Route?.Code ?? "", c.SectionCode ?? "",
                    c.OrderNumber, c.IsCito ? "true" : "false", e.Synthetic ? "order" : "stage", deviations.GetValueOrDefault((c.SampleId, e.Code)) ?? ""
                };
                sb.Append(string.Join(",", cells.Select(Csv))).Append("\r\n");
            }
        return new UTF8Encoding(true).GetBytes(sb.ToString());
    }

    /// <summary>Значення CSV у лапках; початок із =, +, @ екранується апострофом (захист від формул у Excel).</summary>
    private static string Csv(string v) => $"\"{(v.Length > 0 && "=+@".Contains(v[0]) ? "'" + v : v).Replace("\"", "\"\"")}\"";
}
