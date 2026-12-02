// Аналіз зайнятості: теплові карти «година × ресурс» (FR-UTL-005), рекомендації щодо розкладу змін і графіків ТО (FR-UTL-006)
// та табличні подання для експорту CSV/XLSX (FR-UTL-009). Правила рекомендацій прості й прозорі: пікові години, простої, ТО у пік,
// lockout ВКЯ, перевантажена/недовантажена зміна, SLA черги, вичерпання реагентів.
using MedLink.LIS.Api.Infrastructure;

namespace MedLink.LIS.Api.Services;

public sealed class HeatRow
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public int[] Cells { get; set; } = new int[24];
    public int Total { get; set; }
    public int? PeakHour { get; set; }
}

public sealed class HeatResult
{
    public UtilParams Parameters { get; set; } = null!;
    /// <summary>equipment | staff | collection-points | queue.</summary>
    public string Kind { get; set; } = "";
    /// <summary>Що рахує клітинка: tests | actions | samples | tickets.</summary>
    public string Unit { get; set; } = "";
    public int[] Hours { get; set; } = Enumerable.Range(0, 24).ToArray();
    public List<HeatRow> Rows { get; set; } = new();
    public int[] ColumnTotals { get; set; } = new int[24];
    public int Max { get; set; }
    public int Days { get; set; }
    public List<int> WorkHours { get; set; } = new();
    public List<int> PeakHours { get; set; } = new();
}

public sealed class Recommendation
{
    /// <summary>Код правила (UTL-EQ-HIGH…): за ним веб-інтерфейс підбирає переклад.</summary>
    public string Code { get; set; } = "";
    /// <summary>CRITICAL | WARNING | INFO.</summary>
    public string Severity { get; set; } = "INFO";
    /// <summary>EQUIPMENT | STAFF | COLLECTION_POINT | QUEUE | REAGENT | SCHEDULE.</summary>
    public string ResourceType { get; set; } = "";
    public string? ResourceId { get; set; }
    public string ResourceName { get; set; } = "";
    public string Title { get; set; } = "";
    public string Detail { get; set; } = "";
    public Dictionary<string, object?> Params { get; set; } = new();
}

public sealed class RecommendationsResult
{
    public UtilParams Parameters { get; set; } = null!;
    public List<Recommendation> Items { get; set; } = new();
    public Dictionary<string, object?> Totals { get; set; } = new();
}

public sealed partial class UtilizationService
{
    public static readonly string[] HeatKinds = { "equipment", "staff", "collection-points", "queue" };

    // ------------------------------------------------------------------------------------------------- теплова карта
    public async Task<HeatResult> HeatmapAsync(UtilizationFilter f)
    {
        var kind = (f.Kind ?? "equipment").Trim().ToLowerInvariant();
        if (!HeatKinds.Contains(kind)) throw ValidationException.Field("kind", "Вид теплової карти: equipment, staff, collection-points або queue");
        var p = await ResolveAsync(f);
        var res = new HeatResult { Parameters = p, Kind = kind, Days = p.Days, WorkHours = Enumerable.Range(0, 24).Where(p.IsWork).ToList() };
        switch (kind)
        {
            case "equipment":
                res.Unit = "tests";
                res.Rows = (await EquipmentAsync(f, p)).Rows.Select(r => new HeatRow { Key = r.Id, Label = r.Name, Cells = r.Hourly }).ToList();
                break;
            case "staff":
                res.Unit = "actions";
                res.Rows = (await StaffAsync(f, p)).Employees.Take(25).Select(r => new HeatRow { Key = r.Id, Label = r.Name, Cells = r.Hourly }).ToList();
                break;
            case "collection-points":
                res.Unit = "samples";
                res.Rows = (await PointsAsync(f, p)).Points.Where(x => x.Collected > 0).Select(r => new HeatRow { Key = r.Id, Label = r.Name, Cells = r.Hourly }).ToList();
                break;
            default:
                res.Unit = "tickets";
                var pts = await PointsAsync(f, p);
                res.Rows = pts.QueueByService.Select((s, i) => new HeatRow { Key = (string)s["code"]!, Label = (string)s["name"]!, Cells = pts.QueueHourlyByService[i] }).ToList();
                break;
        }
        foreach (var r in res.Rows)
        {
            r.Total = r.Cells.Sum();
            r.PeakHour = PeakHour(r.Cells);
            for (var h = 0; h < 24; h++) res.ColumnTotals[h] += r.Cells[h];
        }
        res.Max = res.Rows.Count == 0 ? 0 : res.Rows.Max(r => r.Cells.Max());
        res.PeakHours = PeakHours(res.ColumnTotals, p);
        return res;
    }

    // ------------------------------------------------------------------------------------------------- рекомендації
    private static string Hh(int h) => $"{h:00}:00";
    private static string HhList(IEnumerable<int> hours) => string.Join(", ", hours.Select(Hh));

    private static int Sev(string s) => s == "CRITICAL" ? 0 : s == "WARNING" ? 1 : 2;

    public async Task<RecommendationsResult> RecommendationsAsync(UtilizationFilter f)
    {
        var p = await ResolveAsync(f);
        var eq = await EquipmentAsync(f, p);
        var staff = await StaffAsync(f, p);
        var pts = await PointsAsync(f, p);
        var rgt = await ReagentForecastAsync(f, p);
        var list = new List<Recommendation>();
        void Add(string code, string sev, string type, string? id, string name, string title, string detail, params (string K, object? V)[] prm) =>
            list.Add(new Recommendation { Code = code, Severity = sev, ResourceType = type, ResourceId = id, ResourceName = name, Title = title, Detail = detail, Params = prm.ToDictionary(x => x.K, x => x.V) });

        // --- обладнання
        foreach (var a in eq.Rows)
        {
            if (a.Tests > 0 && a.Level == UtilLevels.High)
                Add("UTL-EQ-HIGH", "WARNING", "EQUIPMENT", a.Id, a.Name, "Прилад перевантажений",
                    $"Завантаженість {a.UtilizationPct:0.#}% (межа {p.HighPct}%). Розподіліть частину показників на інший прилад або додайте зміну в години піку: {HhList(a.PeakHours)}.",
                    ("pct", a.UtilizationPct), ("limit", p.HighPct), ("hours", HhList(a.PeakHours)));
            else if (a.Level == UtilLevels.Low && a.ServiceStatus == "ACTIVE" && a.Tests == 0)
                Add("UTL-EQ-IDLE", "INFO", "EQUIPMENT", a.Id, a.Name, "Прилад не використовувався",
                    $"За період немає жодного результату з цього приладу. Перевірте підключення або розгляньте його виведення з обслуговування.", ("pct", a.UtilizationPct));
            else if (a.Level == UtilLevels.Low)
                Add("UTL-EQ-LOW", "INFO", "EQUIPMENT", a.Id, a.Name, "Прилад недовантажений",
                    $"Завантаженість {a.UtilizationPct:0.#}% (межа {p.LowPct}%). Розгляньте перенесення показників з інших приладів; найтихіша година для ТО — {Hh(a.QuietHour)}.",
                    ("pct", a.UtilizationPct), ("limit", p.LowPct), ("hour", Hh(a.QuietHour)));
            if (a.MaintenanceInPeak > 0 || a.PlansInPeak.Count > 0)
                Add("UTL-EQ-MAINT-PEAK", "WARNING", "EQUIPMENT", a.Id, a.Name, "ТО припадає на пікові години",
                    $"ТО/калібрування/ремонт у пікові години ({HhList(a.PeakHours)}): подій {a.MaintenanceInPeak}, планів {a.PlansInPeak.Count}. Перенесіть на {Hh(a.QuietHour)}.",
                    ("events", a.MaintenanceInPeak), ("plans", a.PlansInPeak.Count), ("hours", HhList(a.PeakHours)), ("hour", Hh(a.QuietHour)));
            if (a.LockoutCount >= 3 || a.LockoutHours >= 4)
                Add("UTL-EQ-LOCKOUT", "WARNING", "EQUIPMENT", a.Id, a.Name, "Часті блокування за ВКЯ",
                    $"Блокувань за ВКЯ: {a.LockoutCount}, разом {a.LockoutHours:0.#} год. Перегляньте причини (калібрування, реагенти, ТО) і заплануйте профілактику.", ("count", a.LockoutCount), ("hours", a.LockoutHours));
            if (a.AvailabilityPct < 90)
                Add("UTL-EQ-DOWNTIME", a.AvailabilityPct < 75 ? "CRITICAL" : "WARNING", "EQUIPMENT", a.Id, a.Name, "Низька доступність приладу",
                    $"Прилад був недоступний {a.UnavailableHours:0.#} год за період (доступність {a.AvailabilityPct:0.#}%): простої {a.DowntimeHours:0.#} год, ТО {a.MaintenanceHours:0.#} год, lockout {a.LockoutHours:0.#} год.",
                    ("pct", a.AvailabilityPct), ("hours", a.UnavailableHours));
        }
        // найкращі години для ТО: найменше сумарне навантаження приладів у робочі години
        var total = new int[24];
        foreach (var a in eq.Rows) for (var h = 0; h < 24; h++) total[h] += a.Hourly[h];
        if (total.Sum() > 0)
        {
            var best = Enumerable.Range(0, 24).Where(p.IsWork).OrderBy(h => total[h]).ThenBy(h => h).Take(3).OrderBy(h => h).ToList();
            Add("UTL-SCHEDULE-MAINT", "INFO", "SCHEDULE", null, "Графік ТО", "Найкращі години для планового ТО",
                $"Найменше навантаження приладів у робочі години — {HhList(best)}. Плануйте ТО й калібрування на цей час.", ("hours", HhList(best)));
        }

        // --- персонал
        foreach (var s in staff.Shifts)
        {
            string code = s.Code; double pct = s.LoadPct; int actions = s.Actions; int emps = s.Employees;
            string label = s.Label;
            if (actions > 0 && pct >= p.HighPct)
                Add("UTL-STAFF-SHIFT-HIGH", "WARNING", "STAFF", code, label + " зміна", "Зміна перевантажена",
                    $"Навантаження зміни {pct:0.#}% (межа {p.HighPct}%) за {emps} співробітників. Додайте співробітника або перенесіть частину дій на іншу зміну.", ("pct", pct), ("limit", p.HighPct), ("employees", emps));
            else if (actions > 0 && pct < p.LowPct)
                Add("UTL-STAFF-SHIFT-LOW", "INFO", "STAFF", code, label + " зміна", "Зміна недовантажена",
                    $"Навантаження зміни {pct:0.#}% (межа {p.LowPct}%). Розгляньте скорочення складу зміни або перенесення дій з пікових змін.", ("pct", pct), ("limit", p.LowPct), ("employees", emps));
        }
        var staffPeaks = PeakHours(staff.Hourly, p);
        if (staffPeaks.Count > 0)
            Add("UTL-STAFF-PEAK", "WARNING", "STAFF", null, "Персонал", "Пікові години навантаження персоналу",
                $"Найбільше дій припадає на {HhList(staffPeaks)}. Посильте склад у ці години (зсув початку зміни, перерви поза піком).", ("hours", HhList(staffPeaks)));
        foreach (var e in staff.Employees.Where(e => e.Level == UtilLevels.High).Take(5))
            Add("UTL-STAFF-EMP-HIGH", "INFO", "STAFF", e.Id, e.Name, "Високе навантаження співробітника",
                $"Оціночно {e.EstimatedMinutes:0} хв за {e.ActiveDays} діб — {e.LoadPct:0.#}% зміни (межа {p.HighPct}%).", ("pct", e.LoadPct), ("minutes", e.EstimatedMinutes));

        // --- пункти забору й черга
        foreach (var pt in pts.Points.Where(x => x.PeakHours.Count > 0 && x.Collected >= 10))
            Add("UTL-CP-PEAK", "INFO", "COLLECTION_POINT", pt.Id, pt.Name, "Пікові години пункту забору",
                $"Піки забору о {HhList(pt.PeakHours)} ({pt.Collected} проб за період). Посильте пункт у ці години й не призначайте в них ТО/інвентаризацію.", ("hours", HhList(pt.PeakHours)), ("samples", pt.Collected));
        var breachPct = (double)(pts.Totals["queueSlaBreachPct"] ?? 0d);
        if (breachPct >= 10 && (int)pts.Totals["queueIssued"]! >= 10)
        {
            var worst = pts.QueueByHour.Where(h => (int)h["slaBreaches"]! > 0).OrderByDescending(h => (int)h["slaBreaches"]!).Take(3).Select(h => (int)h["hour"]!).OrderBy(h => h).ToList();
            Add("UTL-QUEUE-SLA", breachPct >= 25 ? "CRITICAL" : "WARNING", "QUEUE", null, "Електронна черга", "Порушення SLA очікування в черзі",
                $"Перевищено норматив очікування в {breachPct:0.#}% талонів; найгірші години — {HhList(worst)}. Відкрийте додаткове вікно/кабінет у ці години.", ("pct", breachPct), ("hours", HhList(worst)));
        }

        // --- реагенти
        foreach (var r in rgt.Lots.Where(r => r.Severity != "OK").Take(12))
        {
            var name = r.AnalyzerName == null ? r.ReagentName : $"{r.ReagentName} ({r.AnalyzerName})";
            Add("UTL-RGT-RUNOUT", r.Severity, "REAGENT", r.AnalyzerId, name, "Реагент закінчується",
                r.DaysLeft is { } d ? $"Залишок {r.Remaining} од., темп {r.DailyRate:0.#} од./добу — вистачить на {d:0.#} діб (до {r.RunOutDate:dd.MM.yyyy}). Рекомендована заявка: {r.SuggestedOrder} од. на {rgt.HorizonDays} діб."
                               : $"Залишок {r.Remaining} од. Лот прострочений або вичерпаний.",
                ("remaining", r.Remaining), ("rate", r.DailyRate), ("days", r.DaysLeft), ("order", r.SuggestedOrder), ("horizon", rgt.HorizonDays));
        }
        foreach (var r in rgt.Lots.Where(r => r.WasteUnits > 0 && r.Severity == "OK").Take(5))
            Add("UTL-RGT-WASTE", "INFO", "REAGENT", r.AnalyzerId, r.ReagentName, "Реагент не буде використано до кінця терміну",
                $"За поточного темпу {r.WasteUnits} од. не встигнуть використати до {r.EarliestExpiry:dd.MM.yyyy}. Не закуповуйте більше, використайте лот першим (FEFO).", ("units", r.WasteUnits));

        list = list.OrderBy(x => Sev(x.Severity)).ThenBy(x => x.ResourceType).ThenBy(x => x.ResourceName).ToList();
        return new RecommendationsResult
        {
            Parameters = p, Items = list,
            Totals = new() { ["total"] = list.Count, ["critical"] = list.Count(x => x.Severity == "CRITICAL"), ["warning"] = list.Count(x => x.Severity == "WARNING"), ["info"] = list.Count(x => x.Severity == "INFO") }
        };
    }
}

/// <summary>Табличні подання результатів для експорту (CSV/XLSX/PDF… через ReportFormats).</summary>
public static class UtilizationTables
{
    private static Dictionary<string, object?> D(params (string K, object? V)[] kv) => kv.ToDictionary(x => x.K, x => x.V);
    private static string Period(UtilParams p) => $"{p.From.ToLab(p.Zone):dd.MM.yyyy}–{p.To.ToLab(p.Zone):dd.MM.yyyy}";
    private static string Hh(int? h) => h == null ? "" : $"{h:00}:00";

    public static ReportTable Equipment(EquipmentResult r) => new()
    {
        Type = "utilization-equipment", Title = $"Завантаженість приладів, {Period(r.Parameters)}",
        Columns = new()
        {
            new("code", "Код"), new("name", "Прилад"), new("status", "Статус"), new("tests", "Показників", true), new("perHour", "Показників/год", true), new("activeHours", "Годин роботи", true),
            new("utilizationPct", "Завантаженість, %", true), new("level", "Рівень"), new("avgAnalysis", "Середній час аналізу, хв", true), new("peakHour", "Пікова година"),
            new("downtimeHours", "Простої, год", true), new("maintenanceHours", "ТО, год", true), new("lockoutHours", "Блокування ВКЯ, год", true), new("availabilityPct", "Доступність, %", true)
        },
        Rows = r.Rows.Select(a => D(("code", a.Code), ("name", a.Name), ("status", a.ServiceStatus), ("tests", a.Tests), ("perHour", a.TestsPerWorkHour), ("activeHours", a.ActiveHours), ("utilizationPct", a.UtilizationPct),
            ("level", UtilLevels.Label(a.Level)), ("avgAnalysis", a.AvgAnalysisMinutes), ("peakHour", Hh(a.PeakHour)), ("downtimeHours", a.DowntimeHours), ("maintenanceHours", a.MaintenanceHours),
            ("lockoutHours", a.LockoutHours), ("availabilityPct", a.AvailabilityPct))).ToList(),
        Note = $"Потужність {r.Parameters.Capacity:0.#} показників/год, робочі години {r.Parameters.DayStart:00}:00–{r.Parameters.DayEnd:00}:00."
    };

    public static ReportTable Staff(StaffResult r) => new()
    {
        Type = "utilization-staff", Title = $"Навантаження персоналу, {Period(r.Parameters)}",
        Columns = new()
        {
            new("name", "Співробітник"), new("role", "Роль"), new("actions", "Дій", true), new("minutes", "Оціночно, хв", true), new("activeDays", "Робочих днів", true),
            new("avgPerDay", "Дій на день", true), new("loadPct", "Завантаженість, %", true), new("peakHour", "Пікова година"),
            new("day", "Денна зміна, дій", true), new("evening", "Вечірня зміна, дій", true), new("night", "Нічна зміна, дій", true)
        },
        Rows = r.Employees.Select(e => D(("name", e.Name), ("role", e.RoleLabel), ("actions", e.Actions), ("minutes", e.EstimatedMinutes), ("activeDays", e.ActiveDays), ("avgPerDay", e.AvgActionsPerActiveDay),
            ("loadPct", e.LoadPct), ("peakHour", Hh(e.PeakHour)), ("day", e.Shifts.GetValueOrDefault(UtilShifts.Day)), ("evening", e.Shifts.GetValueOrDefault(UtilShifts.Evening)), ("night", e.Shifts.GetValueOrDefault(UtilShifts.Night)))).ToList(),
        Note = $"Норма {r.Parameters.MinutesPerAction:0.#} хв на дію, зміна {r.Parameters.ShiftHours} год."
    };

    public static ReportTable Points(PointsResult r) => new()
    {
        Type = "utilization-collection-points", Title = $"Пункти забору й черга, {Period(r.Parameters)}",
        Columns = new()
        {
            new("name", "Пункт забору"), new("collected", "Проб зібрано", true), new("perHour", "Проб/год", true), new("peakHour", "Пікова година"), new("rejected", "Браковано", true), new("transit", "Забір → отримання, хв", true)
        },
        Rows = r.Points.Select(x => D(("name", x.Name), ("collected", x.Collected), ("perHour", x.PerWorkHour), ("peakHour", Hh(x.PeakHour)), ("rejected", x.Rejected), ("transit", x.AvgTransitMinutes))).ToList(),
        Note = $"Талонів черги: {r.Totals["queueIssued"]}, порушень SLA: {r.Totals["queueSlaBreaches"]}."
    };

    public static ReportTable Reagents(ReagentForecastResult r) => new()
    {
        Type = "utilization-reagents", Title = $"Прогноз потреби в реагентах (горизонт {r.HorizonDays} діб)",
        Columns = new()
        {
            new("reagent", "Реагент"), new("analyzer", "Прилад"), new("test", "Показник"), new("remaining", "Залишок, од.", true), new("rate", "Темп, од./добу", true), new("daysLeft", "Вистачить, діб", true),
            new("runOut", "Дата вичерпання"), new("expiry", "Найближчий строк"), new("waste", "Не встигнуть, од.", true), new("order", "Рекомендована заявка, од.", true), new("severity", "Стан")
        },
        Rows = r.Lots.Select(x => D(("reagent", x.ReagentName), ("analyzer", x.AnalyzerName), ("test", x.TestCode), ("remaining", x.Remaining), ("rate", x.DailyRate), ("daysLeft", x.DaysLeft), ("runOut", x.RunOutDate?.ToString("dd.MM.yyyy")),
            ("expiry", x.EarliestExpiry.ToString("dd.MM.yyyy")), ("waste", x.WasteUnits), ("order", x.SuggestedOrder), ("severity", x.Severity == "CRITICAL" ? "Критично" : x.Severity == "WARNING" ? "Увага" : "Норма"))).ToList(),
        Note = $"Вікно темпу витрати: {r.WindowDays} діб."
    };

    public static ReportTable Recommendations(RecommendationsResult r) => new()
    {
        Type = "utilization-recommendations", Title = $"Рекомендації щодо розкладу змін і ТО, {Period(r.Parameters)}",
        Columns = new() { new("severity", "Важливість"), new("code", "Код"), new("resource", "Ресурс"), new("title", "Рекомендація"), new("detail", "Деталі") },
        Rows = r.Items.Select(x => D(("severity", x.Severity == "CRITICAL" ? "Критично" : x.Severity == "WARNING" ? "Увага" : "Інформація"), ("code", x.Code), ("resource", x.ResourceName), ("title", x.Title), ("detail", x.Detail))).ToList()
    };

    public static ReportTable Heatmap(HeatResult r)
    {
        var cols = new List<ReportColumn> { new("resource", "Ресурс") };
        cols.AddRange(Enumerable.Range(0, 24).Select(h => new ReportColumn("h" + h, $"{h:00}:00", true)));
        cols.Add(new("total", "Разом", true));
        return new()
        {
            Type = "utilization-heatmap-" + r.Kind, Title = $"Теплова карта «година × ресурс» ({r.Kind}), {Period(r.Parameters)}", Columns = cols,
            Rows = r.Rows.Select(x => { var d = D(("resource", x.Label), ("total", x.Total)); for (var h = 0; h < 24; h++) d["h" + h] = x.Cells[h]; return d; }).ToList()
        };
    }
}
