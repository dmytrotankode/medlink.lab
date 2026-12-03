// Аналіз зайнятості обладнання й інших ресурсів (FR-UTL-001…010, ТЗ розд. 39.1): завантаженість приладів, навантаження персоналу,
// пункти забору й електронна черга, прогноз потреби в реагентах, теплові карти «година × ресурс», рекомендації щодо розкладу змін
// і графіків ТО. Аналітика лише на наявних даних (результати й час аналізу, стадії проб, журнал аудиту, простої/ТО/lockout ВКЯ,
// електронна черга/забір, лоти й норми реагентів) — власних таблиць модуль не має. Параметри (робочі години, потужність приладу,
// норма хвилин на дію, межі зміни, пороги) беруться з lab_settings.working_hours або з параметрів запиту.
using System.Globalization;
using System.Text.RegularExpressions;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

/// <summary>Параметри запиту аналізу зайнятості (усі необов'язкові; порожні — типові значення).</summary>
public sealed class UtilizationFilter
{
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    /// <summary>Робочі години лабораторії (за Києвом): початок і кінець; типово — з lab_settings.working_hours, інакше 8–20.</summary>
    public int? DayStart { get; set; }
    public int? DayEnd { get; set; }
    /// <summary>Потужність приладу, показників на годину (типово 40).</summary>
    public double? Capacity { get; set; }
    /// <summary>Проста норма: хвилин на одну дію співробітника (типово 2,5).</summary>
    public double? MinutesPerAction { get; set; }
    /// <summary>Тривалість зміни, годин (типово 8) — для відсотка завантаження співробітника.</summary>
    public int? ShiftHours { get; set; }
    /// <summary>Межі «низького» і «високого» завантаження, % (типово 25 і 85).</summary>
    public int? LowPct { get; set; }
    public int? HighPct { get; set; }
    /// <summary>Година вважається піковою, якщо навантаження ≥ цього множника від середнього за робочі години (типово 1,5).</summary>
    public double? PeakFactor { get; set; }
    /// <summary>Початок денної, вечірньої й нічної зміни, година (типово 7, 15, 23).</summary>
    public int? DayFrom { get; set; }
    public int? EveningFrom { get; set; }
    public int? NightFrom { get; set; }
    /// <summary>Вікно обчислення темпу витрати реагентів, діб (типово 28), і горизонт прогнозу потреби, діб (типово 30).</summary>
    public int? WindowDays { get; set; }
    public int? HorizonDays { get; set; }
    /// <summary>Лише один прилад (id).</summary>
    public string? AnalyzerId { get; set; }
    /// <summary>Теплова карта: equipment | staff | collection-points | queue.</summary>
    public string? Kind { get; set; }
}

/// <summary>Застосовані (розв'язані) параметри аналізу.</summary>
public sealed record UtilParams(DateTime From, DateTime To, int DayStart, int DayEnd, double Capacity, double MinutesPerAction, int ShiftHours,
    int LowPct, int HighPct, double PeakFactor, int DayFrom, int EveningFrom, int NightFrom, int WindowDays, int HorizonDays, TimeZoneInfo Zone)
{
    public const int MaxPeriodDays = 92;

    /// <summary>Тривалість робочого дня лабораторії, годин (початок = кінець — цілодобово).</summary>
    public int WorkHoursPerDay { get { var h = ((DayEnd - DayStart) % 24 + 24) % 24; return h == 0 ? 24 : h; } }
    public bool IsWork(int hour) => WorkHoursPerDay == 24 || (((hour - DayStart) % 24 + 24) % 24) < WorkHoursPerDay;
    /// <summary>Календарних діб (за Києвом) у періоді.</summary>
    public int Days => Math.Max(1, (To.ToLab(Zone).Date - From.ToLab(Zone).Date).Days + 1);
    public double PeriodHours => Math.Max(1, (To - From).TotalHours);
    public double WorkHours => Days * WorkHoursPerDay;

    private static bool In(int h, int a, int b) => a < b ? h >= a && h < b : h >= a || h < b;
    public string ShiftOf(int hour) => In(hour, DayFrom, EveningFrom) ? UtilShifts.Day : In(hour, EveningFrom, NightFrom) ? UtilShifts.Evening : UtilShifts.Night;
    public int ShiftLength(string shift) => shift switch
    {
        UtilShifts.Day => ((EveningFrom - DayFrom) % 24 + 24) % 24,
        UtilShifts.Evening => ((NightFrom - EveningFrom) % 24 + 24) % 24,
        _ => ((DayFrom - NightFrom) % 24 + 24) % 24
    };
}

public static class UtilShifts
{
    public const string Day = "DAY", Evening = "EVENING", Night = "NIGHT";
    public static readonly string[] All = { Day, Evening, Night };
    public static string Label(string s) => s switch { Day => "Денна", Evening => "Вечірня", _ => "Нічна" };
}

public static class UtilLevels
{
    public const string Low = "LOW", Normal = "NORMAL", High = "HIGH";
    public static string Label(string s) => s switch { Low => "Низьке", High => "Високе", _ => "Помірне" };
}

public sealed class EquipmentRow
{
    public string Id { get; set; } = "";
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string ServiceStatus { get; set; } = "";
    public int Tests { get; set; }
    public double TestsPerWorkHour { get; set; }
    /// <summary>Годин, у яких був хоч один результат (години роботи приладу).</summary>
    public int ActiveHours { get; set; }
    public double WorkHours { get; set; }
    public double UtilizationPct { get; set; }
    public string Level { get; set; } = UtilLevels.Normal;
    public double? AvgAnalysisMinutes { get; set; }
    public int? PeakHour { get; set; }
    public List<int> PeakHours { get; set; } = new();
    public int QuietHour { get; set; }
    public int[] Hourly { get; set; } = new int[24];
    public double DowntimeHours { get; set; }
    public int DowntimeCount { get; set; }
    public double LockoutHours { get; set; }
    public int LockoutCount { get; set; }
    public double MaintenanceHours { get; set; }
    public int MaintenanceCount { get; set; }
    /// <summary>Об'єднання простоїв, ТО й lockout ВКЯ (години, без подвійного рахунку).</summary>
    public double UnavailableHours { get; set; }
    public double AvailabilityPct { get; set; }
    /// <summary>Події ТО/калібрування/ремонту, що почалися в пікову годину приладу.</summary>
    public int MaintenanceInPeak { get; set; }
    /// <summary>Плани ТО, термін яких припадає на пікову годину приладу: [{ id, name, dueTime }].</summary>
    public List<object> PlansInPeak { get; set; } = new();
}

public sealed class EquipmentResult
{
    public UtilParams Parameters { get; set; } = null!;
    public List<EquipmentRow> Rows { get; set; } = new();
    public Dictionary<string, object?> Totals { get; set; } = new();
}

public sealed partial class UtilizationService
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly Regex HoursRx = new(@"(\d{1,2})(?::\d{2})?\s*[-–—]\s*(\d{1,2})(?::\d{2})?", RegexOptions.Compiled);
    private readonly LisDbContext _db;

    private readonly IServiceScopeFactory? _scopes;
    private readonly UtilizationResultCache? _cache;
    private readonly IConfiguration? _config;

    public UtilizationService(LisDbContext db, IServiceScopeFactory? scopes = null, UtilizationResultCache? cache = null, IConfiguration? config = null)
    {
        _db = db; _scopes = scopes; _cache = cache; _config = config;
    }

    /// <summary>Період: «До» без часу — кінець цього дня включно (так надсилає вебінтерфейс).</summary>
    private static (DateTime From, DateTime To) PeriodOf(DateTime? from, DateTime? to)
    {
        var f = from ?? DateTime.UtcNow.AddDays(-30);
        var t = to ?? DateTime.UtcNow;
        if (to.HasValue && t.TimeOfDay == TimeSpan.Zero) t = t.Date.AddDays(1).AddTicks(-1);
        if (f.Kind == DateTimeKind.Unspecified) f = DateTime.SpecifyKind(f, DateTimeKind.Utc);
        if (t.Kind == DateTimeKind.Unspecified) t = DateTime.SpecifyKind(t, DateTimeKind.Utc);
        return (f, t);
    }

    internal static double Pct(double part, double whole) => whole <= 0 ? 0 : Math.Round(part * 100.0 / whole, 1);
    internal static double R1(double v) => Math.Round(v, 1);

    // ------------------------------------------------------------------------------------------------- параметри
    public async Task<UtilParams> ResolveAsync(UtilizationFilter f)
    {
        // дати з рядка запиту можуть мати Kind=Local (суфікс Z перетворюється моделлю): у БД лежить UTC
        static DateTime? Utc(DateTime? d) => d == null ? null : d.Value.Kind == DateTimeKind.Local ? d.Value.ToUniversalTime() : DateTime.SpecifyKind(d.Value, DateTimeKind.Utc);
        var (from, to) = PeriodOf(Utc(f.From) ?? DateTime.UtcNow.Date.AddDays(-13), Utc(f.To));
        var zone = LabClock.Zone(await _db.Tenants.AsNoTracking().Where(t => t.Id == _db.CurrentTenantId).Select(t => t.TimeZone).FirstOrDefaultAsync());
        if (to < from) throw ValidationException.Field("to", "Кінець періоду раніше за початок");
        if ((to - from).TotalDays > UtilParams.MaxPeriodDays) throw ValidationException.Field("to", "Період аналізу зайнятості не може перевищувати 92 доби");

        int dayStart = 8, dayEnd = 20;
        var wh = (await _db.Settings.AsNoTracking().Select(s => s.WorkingHours).FirstOrDefaultAsync()) ?? "";
        var m = HoursRx.Match(wh);
        if (m.Success && int.TryParse(m.Groups[1].Value, out var a) && int.TryParse(m.Groups[2].Value, out var b) && a is >= 0 and <= 23 && b is >= 0 and <= 24) { dayStart = a; dayEnd = b % 24; }
        if (f.DayStart is >= 0 and <= 23) dayStart = f.DayStart.Value;
        if (f.DayEnd is >= 0 and <= 24) dayEnd = f.DayEnd.Value % 24;

        int dayFrom = f.DayFrom is >= 0 and <= 23 ? f.DayFrom.Value : 7, eveningFrom = f.EveningFrom is >= 0 and <= 23 ? f.EveningFrom.Value : 15, nightFrom = f.NightFrom is >= 0 and <= 23 ? f.NightFrom.Value : 23;
        if (dayFrom == eveningFrom || eveningFrom == nightFrom || dayFrom == nightFrom) throw ValidationException.Field("dayFrom", "Початки змін мають бути різними годинами доби");

        var low = f.LowPct is >= 0 and <= 100 ? f.LowPct.Value : 25;
        var high = f.HighPct is > 0 and <= 300 ? f.HighPct.Value : 85;
        if (low >= high) throw ValidationException.Field("lowPct", "Нижня межа завантаження має бути меншою за верхню");
        return new UtilParams(from, to, dayStart, dayEnd, f.Capacity is > 0 ? f.Capacity.Value : 40, f.MinutesPerAction is > 0 ? f.MinutesPerAction.Value : 2.5,
            f.ShiftHours is > 0 and <= 24 ? f.ShiftHours.Value : 8, low, high, f.PeakFactor is >= 1 ? f.PeakFactor.Value : 1.5, dayFrom, eveningFrom, nightFrom,
            f.WindowDays is > 0 and <= 365 ? f.WindowDays.Value : 28, f.HorizonDays is > 0 and <= 365 ? f.HorizonDays.Value : 30, zone);
    }

    // ------------------------------------------------------------------------------------------------- допоміжне
    internal static List<int> PeakHours(int[] hourly, UtilParams p)
    {
        var work = Enumerable.Range(0, 24).Where(p.IsWork).ToList();
        if (work.Count == 0) return new();
        var mean = work.Average(h => (double)hourly[h]);
        return mean <= 0 ? new() : work.Where(h => hourly[h] > 0 && hourly[h] >= p.PeakFactor * mean).OrderBy(h => h).ToList();
    }

    internal static int QuietHour(int[] hourly, UtilParams p)
    {
        var work = Enumerable.Range(0, 24).Where(p.IsWork).ToList();
        if (work.Count == 0) work = Enumerable.Range(0, 24).ToList();
        return work.OrderBy(h => hourly[h]).ThenBy(h => h).First();
    }

    internal static int? PeakHour(int[] hourly) => hourly.Max() <= 0 ? null : Array.IndexOf(hourly, hourly.Max());

    private static List<(DateTime S, DateTime E)> Clip(IEnumerable<(DateTime S, DateTime? E)> src, DateTime from, DateTime to)
    {
        var end = DateTime.UtcNow < to ? DateTime.UtcNow : to;
        var list = new List<(DateTime, DateTime)>();
        foreach (var (s, e) in src)
        {
            var a = s < from ? from : s;
            var b = (e ?? end) > to ? to : (e ?? end);
            if (b > a) list.Add((a, b));
        }
        return list;
    }

    private static List<(DateTime S, DateTime E)> Merge(IEnumerable<(DateTime S, DateTime E)> src)
    {
        var res = new List<(DateTime S, DateTime E)>();
        foreach (var x in src.OrderBy(x => x.S))
        {
            if (res.Count > 0 && x.S <= res[^1].E) res[^1] = (res[^1].S, x.E > res[^1].E ? x.E : res[^1].E);
            else res.Add(x);
        }
        return res;
    }

    private static double Hours(IEnumerable<(DateTime S, DateTime E)> merged) => merged.Sum(x => (x.E - x.S).TotalHours);

    private static string LevelOf(double pct, UtilParams p) => pct >= p.HighPct ? UtilLevels.High : pct < p.LowPct ? UtilLevels.Low : UtilLevels.Normal;

    // ------------------------------------------------------------------------------------------------- обладнання (FR-UTL-001)
    private async Task<EquipmentResult> EquipmentCoreAsync(UtilizationFilter f, UtilParams? resolved)
    {
        var p = resolved ?? await ResolveAsync(f);
        var aq = _db.Analyzers.AsNoTracking().Where(a => a.IsActive);
        if (!string.IsNullOrWhiteSpace(f.AnalyzerId)) aq = aq.Where(a => a.Id == f.AnalyzerId);
        var analyzers = await aq.OrderBy(a => a.Name).ToListAsync();
        var ids = analyzers.Select(a => a.Id).ToList();

        var results = (await _db.Results.AsNoTracking()
            .Where(r => r.AnalyzerId != null && ids.Contains(r.AnalyzerId) && r.AnnulledAt == null && (r.MeasuredAt ?? r.EnteredAt) >= p.From && (r.MeasuredAt ?? r.EnteredAt) <= p.To)
            .Select(r => new { r.AnalyzerId, At = r.MeasuredAt ?? r.EnteredAt, Start = r.OrderTest != null ? r.OrderTest.AnalysisStartedAt : null })
            .ToListAsync()).GroupBy(r => r.AnalyzerId!).ToDictionary(g => g.Key, g => g.ToList());
        var downtimes = (await _db.EquipmentDowntimes.AsNoTracking().Where(d => ids.Contains(d.AnalyzerId) && d.StartedAt <= p.To && (d.EndedAt == null || d.EndedAt >= p.From)).ToListAsync())
            .GroupBy(d => d.AnalyzerId).ToDictionary(g => g.Key, g => g.ToList());
        var lockouts = (await _db.Lockouts.AsNoTracking().Where(l => ids.Contains(l.AnalyzerId) && l.StartedAt <= p.To && (l.ResolvedAt == null || l.ResolvedAt >= p.From)).ToListAsync())
            .GroupBy(l => l.AnalyzerId).ToDictionary(g => g.Key, g => g.ToList());
        var kinds = EquipmentEventKinds.Maintenance.Append(EquipmentEventKinds.Calibration).Append(EquipmentEventKinds.Repair).ToArray();
        var events = (await _db.EquipmentEvents.AsNoTracking().Where(e => ids.Contains(e.AnalyzerId) && kinds.Contains(e.Kind) && e.StartedAt >= p.From && e.StartedAt <= p.To).ToListAsync())
            .GroupBy(e => e.AnalyzerId).ToDictionary(g => g.Key, g => g.ToList());
        var plans = await _db.EquipmentPlans.AsNoTracking().Where(x => x.IsActive).ToListAsync();

        var rows = new List<EquipmentRow>();
        foreach (var a in analyzers)
        {
            var rs = results.GetValueOrDefault(a.Id) ?? new();
            var hourly = new int[24];
            var active = new HashSet<DateTime>();
            var durations = new List<double>();
            foreach (var r in rs)
            {
                var l = r.At.ToLab(p.Zone);
                hourly[l.Hour]++;
                active.Add(l.Date.AddHours(l.Hour));
                if (r.Start is { } st && r.At > st && (r.At - st).TotalHours < 24) durations.Add((r.At - st).TotalMinutes);
            }
            var peaks = PeakHours(hourly, p);
            var dt = Clip(downtimes.GetValueOrDefault(a.Id)?.Select(d => (d.StartedAt, d.EndedAt)) ?? Enumerable.Empty<(DateTime, DateTime?)>(), p.From, p.To);
            var lo = Clip(lockouts.GetValueOrDefault(a.Id)?.Select(l => (l.StartedAt, l.ResolvedAt)) ?? Enumerable.Empty<(DateTime, DateTime?)>(), p.From, p.To);
            var evs = events.GetValueOrDefault(a.Id) ?? new();
            var mt = Clip(evs.Where(e => e.EndedAt != null).Select(e => (e.StartedAt, e.EndedAt)), p.From, p.To);
            var unavailable = Hours(Merge(dt.Concat(lo).Concat(mt)));
            var myPlans = plans.Where(x => x.AnalyzerId == a.Id || (x.AnalyzerId == null && x.AnalyzerTypeId == a.AnalyzerTypeId)).ToList();
            var plansInPeak = myPlans.Where(x => int.TryParse(x.DueTime.Split(':')[0], out var hh) && peaks.Contains(hh))
                .Select(x => (object)new { id = x.Id, name = x.Name, dueTime = x.DueTime }).ToList();
            var capacity = p.Capacity * p.WorkHours;
            var pct = Pct(rs.Count, capacity);
            rows.Add(new EquipmentRow
            {
                Id = a.Id, Code = a.Code, Name = a.Name, ServiceStatus = a.ServiceStatus, Tests = rs.Count, TestsPerWorkHour = R1(rs.Count / p.WorkHours), ActiveHours = active.Count, WorkHours = p.WorkHours,
                UtilizationPct = pct, Level = LevelOf(pct, p), AvgAnalysisMinutes = durations.Count == 0 ? null : R1(durations.Average()), PeakHour = PeakHour(hourly), PeakHours = peaks,
                QuietHour = QuietHour(hourly, p), Hourly = hourly,
                DowntimeHours = R1(Hours(Merge(dt))), DowntimeCount = downtimes.GetValueOrDefault(a.Id)?.Count ?? 0, LockoutHours = R1(Hours(Merge(lo))), LockoutCount = lockouts.GetValueOrDefault(a.Id)?.Count ?? 0,
                MaintenanceHours = R1(Hours(Merge(mt))), MaintenanceCount = evs.Count, UnavailableHours = R1(unavailable), AvailabilityPct = Math.Max(0, Math.Round(100 - unavailable * 100 / p.PeriodHours, 1)),
                MaintenanceInPeak = evs.Count(e => peaks.Contains(e.StartedAt.ToLab(p.Zone).Hour)), PlansInPeak = plansInPeak
            });
        }
        var tests = rows.Sum(r => r.Tests);
        return new EquipmentResult
        {
            Parameters = p, Rows = rows,
            Totals = new()
            {
                ["analyzers"] = rows.Count, ["tests"] = tests, ["avgUtilizationPct"] = rows.Count == 0 ? 0 : R1(rows.Average(r => r.UtilizationPct)),
                ["downtimeHours"] = R1(rows.Sum(r => r.DowntimeHours)), ["lockoutHours"] = R1(rows.Sum(r => r.LockoutHours)), ["maintenanceHours"] = R1(rows.Sum(r => r.MaintenanceHours)),
                ["highLoad"] = rows.Count(r => r.Level == UtilLevels.High), ["lowLoad"] = rows.Count(r => r.Level == UtilLevels.Low),
                ["avgAvailabilityPct"] = rows.Count == 0 ? 100 : R1(rows.Average(r => r.AvailabilityPct))
            }
        };
    }
}
