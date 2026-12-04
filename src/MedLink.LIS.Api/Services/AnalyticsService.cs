// Аналітика: TAT (медіана/P90 за етапами, профілями, CITO, SLA), обсяги, експорт XLSX
using System.Text.Json;
using System.Text.Json.Nodes;
using ClosedXML.Excel;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace MedLink.LIS.Api.Services;

public sealed class AnalyticsService
{
    private static readonly string[] ResultAuditEntities = { "lab_test_result", "lab_panic_call", "lab_unmatched_result", "lab_culture_order", "lab_isolate", "lab_susceptibility_result", "lab_order_attachment" };
    private const string TestAuditEntity = "lab_order_test";
    private static readonly string[] OrderAuditEntities = { "lab_order", "lab_order_sample", "lab_sample_stage_event", "lab_send_out", "lab_send_out_item", "ehe_incoming_medical_referral" };
    private static readonly string[] FreeTextKeys = { "reason", "comment", "note", "notes", "description" };
    private readonly LisDbContext _db;
    private readonly IRolePolicy _policy;
    public AnalyticsService(LisDbContext db, IRolePolicy policy) { _db = db; _policy = policy; }

    static AnalyticsService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    /// <summary>SLA CITO-замовлення (FR-REG-004): 45 хв від замовлення до видачі.</summary>
    public const int CitoSlaMinutes = 45;

    /// <summary>Скільки замовлень із найбільшим перевищенням SLA повертає аналітика TAT (повна кількість порушень — у slaViolations).</summary>
    public const int MaxSlaViolationRows = 200;

    private sealed record OrderTat(string OrderId, string OrderNumber, bool Cito, string? ProfileId, string? ProfileName, int SlaHours, TatBreakdown Tat)
    {
        /// <summary>Норма часу, хв: CITO — 45 хв, інакше строк профілю (turnaround_hours).</summary>
        public int SlaMinutes => Cito ? CitoSlaMinutes : SlaHours * 60;
    }

    private async Task<List<OrderTat>> CollectAsync(DateTime from, DateTime to, string? profileId, bool? cito)
    {
        // обсяг (десятки тисяч замовлень): лише проекції й агрегати в SQL, без сутностей тестів/результатів/пробірок
        var orderQ = _db.Orders.AsNoTracking()
            .Where(o => o.OrderDatetime >= from && o.OrderDatetime <= to && o.Status != OrderStatuses.Cancelled && (cito == null || o.IsUrgentCito == cito));
        if (profileId != null) orderQ = orderQ.Where(o => o.Tests.Any(t => t.Profile != null && (t.Profile.Id == profileId || t.Profile.Code == profileId)));
        var orders = await orderQ.Select(o => new { o.Id, o.OrderNumber, o.IsUrgentCito, o.OrderDatetime, o.ReleasedAt }).ToListAsync();
        // ідентифікатори — списком-параметром (= ANY): підзапит IN (SELECT …) на PostgreSQL повторював вибірку замовлень у кожному агрегаті
        var ids = orders.Select(o => o.Id).ToList();
        // тести з результатами — один прохід за парою (замовлення, профіль): з нього рахуються і час за етапами, і профіль замовлення
        var testPairs = await (from t in _db.OrderTests.AsNoTracking()
                               where ids.Contains(t.OrderId)
                               join r in _db.Results.AsNoTracking() on t.Id equals r.OrderTestId into rj
                               from r in rj.DefaultIfEmpty()
                               group new { t.AnalysisStartedAt, EnteredAt = r != null ? (DateTime?)r.EnteredAt : null, VerifiedAt = r != null ? r.VerifiedAt : null } by new { t.OrderId, t.ProfileId } into g
                               select new { g.Key.OrderId, g.Key.ProfileId, ResultedAt = g.Max(x => x.EnteredAt), VerifiedAt = g.Max(x => x.VerifiedAt), StartedAt = g.Min(x => x.AnalysisStartedAt) }).ToListAsync();
        var testAgg = testPairs.GroupBy(x => x.OrderId)
            .ToDictionary(g => g.Key, g => new { ResultedAt = g.Max(x => x.ResultedAt), VerifiedAt = g.Max(x => x.VerifiedAt), StartedAt = g.Min(x => x.StartedAt) });
        var sampleAgg = (await _db.Samples.AsNoTracking().Where(s => ids.Contains(s.OrderId))
                .GroupBy(s => s.OrderId).Select(g => new { OrderId = g.Key, CollectedAt = g.Min(s => s.CollectedAt), ReceivedAt = g.Min(s => s.ReceivedAt) })
                .ToListAsync()).ToDictionary(x => x.OrderId);
        var orderProfiles = testPairs.Where(x => x.ProfileId != null).ToLookup(x => x.OrderId, x => x.ProfileId!);
        var profiles = await _db.Profiles.AsNoTracking().Select(p => new { p.Id, p.Name, p.TurnaroundHours }).ToDictionaryAsync(p => p.Id);
        var list = new List<OrderTat>(orders.Count);
        foreach (var o in orders)
        {
            testAgg.TryGetValue(o.Id, out var ta);
            sampleAgg.TryGetValue(o.Id, out var sa);
            var main = orderProfiles[o.Id].Select(id => profiles.GetValueOrDefault(id)).Where(p => p != null).OrderBy(p => p!.TurnaroundHours).FirstOrDefault();
            var tat = TatCalculator.Compute(new TatTimestamps
            {
                OrderedAt = o.OrderDatetime,
                CollectedAt = sa?.CollectedAt,
                ReceivedAt = sa?.ReceivedAt,
                ResultedAt = ta?.ResultedAt,
                AnalysisStartedAt = ta?.StartedAt,
                VerifiedAt = ta?.VerifiedAt,
                ReleasedAt = o.ReleasedAt
            });
            list.Add(new OrderTat(o.Id, o.OrderNumber, o.IsUrgentCito, main?.Id, main?.Name, o.IsUrgentCito ? 1 : main?.TurnaroundHours ?? 24, tat));
        }
        return list;
    }

    public async Task<object> TatAsync(DateTime? from, DateTime? to, string? profileId, bool? cito)
    {
        var f = from ?? DateTime.UtcNow.AddDays(-30); var t = to ?? DateTime.UtcNow;
        // S1: дата без часу в «to» — кінець дня включно (інакше період from=to=дата порожній і показувалось «—»).
        // U3: дата й час в UTC («…Z», напр. ковзне вікно віджета «TAT за 24 год») — точна межа, навіть якщо це рівно північ.
        if (to.HasValue && to.Value.Kind != DateTimeKind.Utc && t.TimeOfDay == TimeSpan.Zero) t = t.Date.AddDays(1).AddTicks(-1);
        var data = await CollectAsync(f, t, profileId, cito);
        var analyticsVals = data.Where(d => d.Tat.AnalyticsMinutes.HasValue).Select(d => d.Tat.AnalyticsMinutes!.Value).ToList();
        var totals = data.Where(d => d.Tat.TotalMinutes.HasValue).Select(d => d.Tat.TotalMinutes!.Value).ToList();
        var stages = TatCalculator.StageNames.Select(name =>
        {
            var vals = data.Select(d => d.Tat.Stages.First(s => s.Name == name).Minutes).Where(m => m.HasValue).Select(m => m!.Value).ToList();
            return new { name, medianMin = Round(TatCalculator.Median(vals)), p90Min = Round(TatCalculator.P90(vals)), n = vals.Count };
        }).ToList();
        var byProfile = data.Where(d => d.ProfileName != null).GroupBy(d => new { d.ProfileId, d.ProfileName, d.SlaHours, d.SlaMinutes }).Select(g =>
        {
            var vals = g.Where(d => d.Tat.TotalMinutes.HasValue).Select(d => d.Tat.TotalMinutes!.Value).ToList();
            return new { profileId = g.Key.ProfileId, profileName = g.Key.ProfileName, slaHours = g.Key.SlaHours, slaMinutes = g.Key.SlaMinutes, n = g.Count(), completed = vals.Count, medianMin = Round(TatCalculator.Median(vals)), p90Min = Round(TatCalculator.P90(vals)), slaViolations = vals.Count(v => v > g.Key.SlaMinutes) };
        }).OrderBy(x => x.profileName).ToList();
        var allViolations = data.Where(d => d.Tat.TotalMinutes.HasValue && d.Tat.TotalMinutes > d.SlaMinutes).ToList();
        // у відповідь — найбільші перевищення (повний перелік — тисячі рядків); кількість порушень — повна
        var violations = allViolations.OrderByDescending(d => d.Tat.TotalMinutes!.Value - d.SlaMinutes).Take(MaxSlaViolationRows)
            .Select(d => new { d.OrderId, d.OrderNumber, d.Cito, d.ProfileName, slaHours = d.SlaHours, slaMinutes = d.SlaMinutes, totalMin = d.Tat.TotalMinutes, overMin = Math.Round(d.Tat.TotalMinutes!.Value - d.SlaMinutes) }).ToList();
        var citoVals = data.Where(d => d.Cito && d.Tat.TotalMinutes.HasValue).Select(d => d.Tat.TotalMinutes!.Value).ToList();
        var routineVals = data.Where(d => !d.Cito && d.Tat.TotalMinutes.HasValue).Select(d => d.Tat.TotalMinutes!.Value).ToList();
        // FR-TAT-006: плитки дашборду і нормативи етапів (waterfall)
        var norms = await TatNormsAsync();
        double? InSla(bool cito)
        {
            var done = data.Where(d => d.Cito == cito && d.Tat.TotalMinutes.HasValue).ToList();
            return done.Count == 0 ? null : Math.Round(done.Count(d => d.Tat.TotalMinutes <= d.SlaMinutes) * 100.0 / done.Count, 1);
        }
        // пробірки періоду — один агрегат (усього й браковані)
        var sampleCounts = await _db.Samples.AsNoTracking().Where(x => x.Order!.OrderDatetime >= f && x.Order.OrderDatetime <= t && x.Order.Status != OrderStatuses.Cancelled)
            .GroupBy(x => x.Status == SampleStatuses.Rejected).Select(g => new { Rejected = g.Key, N = g.Count() }).ToListAsync();
        var samplesTotal = sampleCounts.Sum(x => x.N);
        var samplesRejected = sampleCounts.Where(x => x.Rejected).Sum(x => x.N);
        var resultedInPeriod = await _db.Results.AsNoTracking().CountAsync(r => r.EnteredAt >= f && r.EnteredAt <= t);
        var shifts = Math.Max(1.0, (t - f).TotalHours / TatShiftHours);
        var tiles = new
        {
            citoMedianMin = Round(TatCalculator.Median(citoVals)), citoInSlaPct = InSla(true), citoCompleted = citoVals.Count,
            routineMedianMin = Round(TatCalculator.Median(routineVals)), routineInSlaPct = InSla(false), routineCompleted = routineVals.Count,
            samples = samplesTotal, rejectedSamples = samplesRejected,
            rejectPct = samplesTotal == 0 ? (double?)null : Math.Round(samplesRejected * 100.0 / samplesTotal, 1),
            testsResulted = resultedInPeriod, shiftHours = TatShiftHours, testsPerShift = Math.Round(resultedInPeriod / shifts, 1)
        };
        return new
        {
            from = f, to = t, orders = data.Count, completed = totals.Count, medianMin = Round(TatCalculator.Median(totals)), p90Min = Round(TatCalculator.P90(totals)),
            analytics = new { stage = "started→resulted", n = analyticsVals.Count, medianMin = Round(TatCalculator.Median(analyticsVals)), p90Min = Round(TatCalculator.P90(analyticsVals)) },
            cito = new { n = citoVals.Count, medianMin = Round(TatCalculator.Median(citoVals)), p90Min = Round(TatCalculator.P90(citoVals)) },
            routine = new { n = routineVals.Count, medianMin = Round(TatCalculator.Median(routineVals)), p90Min = Round(TatCalculator.P90(routineVals)) },
            stages, byProfile, slaViolations = allViolations.Count, slaViolationOrders = violations,
            tiles, norms,
            waterfall = TatCalculator.StageNames.Select(name =>
            {
                var median = stages.First(s => s.name == name).medianMin;
                var norm = norms.GetValueOrDefault(name);
                return new { stage = name, label = TatStageLabels.GetValueOrDefault(name) ?? name, medianMin = median, normMin = norm, overNorm = norm != null && median != null && median > norm };
            })
        };
    }

    private static double? Round(double? v) => v.HasValue ? Math.Round(v.Value, 1) : null;

    private sealed record FlagCount(string? Key, DateTime? Day, string Flag, int Count);

    /// <summary>Легкий рядок тесту для обсягів: лише поля, потрібні для групування й лічильників.</summary>
    private sealed record VolumeRow(string OrderId, string TestCode, string? ProfileName, string? DepartmentId, DateTime OrderedAt, bool Cito, string Status,
        bool HasResult, string? AnalyzerName, string? VerifiedById, bool IsAutoVerified, string? Flag);

    private IQueryable<VolumeRow> VolumeRows(DateTime f, DateTime t) => _db.OrderTests.AsNoTracking()
        .Where(x => x.Order!.OrderDatetime >= f && x.Order.OrderDatetime <= t && x.Order.Status != OrderStatuses.Cancelled)
        .Select(x => new VolumeRow(x.OrderId, x.TestCode, x.Profile != null ? x.Profile.Name : null, x.Order!.DepartmentId, x.Order.OrderDatetime, x.Order.IsUrgentCito, x.Status,
            x.Result != null, x.Result != null && x.Result.Analyzer != null ? x.Result.Analyzer.Name : null, x.Result != null ? x.Result.VerifiedById : null,
            x.Result != null && x.Result.IsAutoVerified, x.Result != null ? x.Result.Flag : null));

    /// <summary>Тривалість зміни для плитки «досліджень за зміну», год.</summary>
    public const double TatShiftHours = 12;

    /// <summary>Типові нормативи етапів (хв): забір ≤ 15, логістика ≤ 45, бракераж + аналіз ≤ 45 (15 + 30), верифікація ≤ 30; видача — без нормативу.</summary>
    public static readonly IReadOnlyDictionary<string, int?> DefaultTatNorms = new Dictionary<string, int?>
    {
        ["order→collected"] = 15, ["collected→received"] = 45, ["received→resulted"] = 45, ["resulted→verified"] = 30, ["verified→released"] = null
    };

    public static readonly IReadOnlyDictionary<string, string> TatStageLabels = new Dictionary<string, string>
    {
        ["order→collected"] = "Забір", ["collected→received"] = "Логістика", ["received→resulted"] = "Бракераж і аналіз", ["resulted→verified"] = "Верифікація", ["verified→released"] = "Видача"
    };

    /// <summary>Нормативи етапів TAT лабораторії (lab_settings.tat_stage_norms_json), відсутні — типові.</summary>
    public async Task<Dictionary<string, int?>> TatNormsAsync()
    {
        var json = await _db.Settings.AsNoTracking().Select(x => x.TatStageNormsJson).FirstOrDefaultAsync();
        var custom = string.IsNullOrWhiteSpace(json) ? new Dictionary<string, int?>() : System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, int?>>(json) ?? new();
        return DefaultTatNorms.ToDictionary(kv => kv.Key, kv => custom.TryGetValue(kv.Key, out var v) ? v : kv.Value);
    }

    /// <summary>Зміна нормативів етапів (хвилини 1…1440; null — без нормативу). Невідомий етап — 400.</summary>
    public async Task<Dictionary<string, int?>> SaveTatNormsAsync(Dictionary<string, int?> norms)
    {
        _policy.Require(nameof(Data.Helpers.ApplicationOperations.LabSettingsUpdate));
        foreach (var kv in norms ?? new())
        {
            if (!DefaultTatNorms.ContainsKey(kv.Key)) throw ValidationException.Field("norms", $"Невідомий етап «{kv.Key}». Етапи: {string.Join(", ", DefaultTatNorms.Keys)}");
            if (kv.Value is < 1 or > 1440) throw ValidationException.Field("norms", $"Норматив етапу «{TatStageLabels[kv.Key]}» — від 1 до 1440 хв");
        }
        var settings = await _db.Settings.FirstOrDefaultAsync() ?? throw new ConflictException("Налаштування лабораторії не створено");
        var merged = (await TatNormsAsync());
        foreach (var kv in norms ?? new()) merged[kv.Key] = kv.Value;
        settings.TatStageNormsJson = System.Text.Json.JsonSerializer.Serialize(merged);
        await _db.SaveChangesAsync();
        return merged;
    }

    /// <summary>
    /// FR-TND-019: статистика патологічних результатів — частка відхилень і критичних значень за показником, підрозділом або днем;
    /// groupBy=test|section|day|method|payer (контрагент/платник направлення). Лише результати з числовим або текстовим значенням за період.
    /// </summary>
    public async Task<object> AbnormalStatsAsync(DateTime? from, DateTime? to, string groupBy)
    {
        var f = from ?? DateTime.UtcNow.AddDays(-30); var t = to ?? DateTime.UtcNow;
        if (to.HasValue && t.TimeOfDay == TimeSpan.Zero) t = t.Date.AddDays(1).AddTicks(-1);
        // агрегати в SQL: (ключ, прапорець) → кількість
        var src = _db.OrderTests.AsNoTracking()
            .Where(x => x.Result != null && x.Result.EnteredAt >= f && x.Result.EnteredAt <= t && x.Status != OrderTestStatuses.Rejected && x.RecordState != RecordStates.Deleted);
        var mode = groupBy.ToLowerInvariant();
        var counts = mode switch
        {
            "payer" => await src.GroupBy(x => new { K = x.Order!.PayerId, x.Result!.Flag }).Select(g => new FlagCount(g.Key.K, null, g.Key.Flag, g.Count())).ToListAsync(),
            "section" => await src.GroupBy(x => new { K = x.Test!.LabSection!.Name, x.Result!.Flag }).Select(g => new FlagCount(g.Key.K, null, g.Key.Flag, g.Count())).ToListAsync(),
            "day" => await src.GroupBy(x => new { D = x.Result!.EnteredAt.Date, x.Result.Flag }).Select(g => new FlagCount(null, g.Key.D, g.Key.Flag, g.Count())).ToListAsync(),
            "method" => await src.GroupBy(x => new { K = x.Result!.MethodCode ?? x.Test!.MethodCode, x.Result.Flag }).Select(g => new FlagCount(g.Key.K, null, g.Key.Flag, g.Count())).ToListAsync(),
            _ => await src.GroupBy(x => new { K = x.TestCode, x.Result!.Flag }).Select(g => new FlagCount(g.Key.K, null, g.Key.Flag, g.Count())).ToListAsync()
        };
        var payers = mode == "payer" ? await _db.Payers.AsNoTracking().Select(p => new { p.Id, p.Name }).ToDictionaryAsync(p => p.Id, p => p.Name) : new Dictionary<string, string>();
        string Key(FlagCount x) => mode switch
        {
            "payer" => x.Key != null && payers.TryGetValue(x.Key, out var pn) ? pn : "Без контрагента (пацієнти)",
            "section" => x.Key ?? "Без підрозділу",
            "day" => x.Day!.Value.ToString("yyyy-MM-dd"),
            "method" => x.Key ?? "Не вказано",
            _ => x.Key ?? ""
        };
        bool Abn(string? fl) => fl is "LOW" or "HIGH" or "CRIT_LOW" or "CRIT_HIGH" or "ABNORMAL";
        bool Crit(string? fl) => fl is "CRIT_LOW" or "CRIT_HIGH";
        var rows = counts.GroupBy(Key).Select(g =>
        {
            var total = g.Sum(x => x.Count); var abnormal = g.Where(x => Abn(x.Flag)).Sum(x => x.Count); var critical = g.Where(x => Crit(x.Flag)).Sum(x => x.Count);
            return new { key = g.Key, total, abnormal, critical, abnormalPct = Math.Round(abnormal * 100.0 / total, 1), criticalPct = Math.Round(critical * 100.0 / total, 1) };
        }).OrderByDescending(r => r.abnormal).ThenBy(r => r.key).ToList();
        return new { from = f, to = t, groupBy, total = rows.Sum(r => r.total), abnormal = rows.Sum(r => r.abnormal), critical = rows.Sum(r => r.critical), items = rows };
    }

    /// <summary>
    /// Зведення по філіях/відділеннях організації (FR-GAP-075): кожна філія — відділення (tn_division) тієї ж організації; дані інших організацій
    /// недоступні за RLS, а обмеження відділень профілю працюють через фільтр замовлень. Рядки: замовлення, показники, результати, видані, CITO, виторг.
    /// </summary>
    public async Task<object> BranchesAsync(DateTime? from, DateTime? to)
    {
        var f = from ?? DateTime.UtcNow.AddDays(-30); var t = to ?? DateTime.UtcNow;
        if (to.HasValue && t.TimeOfDay == TimeSpan.Zero) t = t.Date.AddDays(1).AddTicks(-1);
        var divisions = await _db.Divisions.AsNoTracking().ToDictionaryAsync(d => d.Id, d => new { d.Name, d.Code, d.IsActive });
        var orders = await _db.Orders.AsNoTracking().Where(o => o.OrderDatetime >= f && o.OrderDatetime <= t && o.Status != OrderStatuses.Cancelled)
            .Select(o => new { o.Id, o.DepartmentId, o.IsUrgentCito, o.TotalPrice, o.ReleasedAt }).ToListAsync();
        var orderIds = orders.Select(o => o.Id).ToList();
        var tests = (await _db.OrderTests.AsNoTracking().Where(x => orderIds.Contains(x.OrderId)).Select(x => new { x.OrderId, HasResult = x.Result != null }).ToListAsync())
            .GroupBy(x => x.OrderId).ToDictionary(g => g.Key, g => new { Count = g.Count(), Resulted = g.Count(x => x.HasResult) });
        var rows = orders.GroupBy(o => o.DepartmentId ?? "").Select(g =>
        {
            divisions.TryGetValue(g.Key, out var d);
            return new
            {
                divisionId = g.Key == "" ? null : g.Key,
                name = d?.Name ?? "Без відділення",
                code = d?.Code,
                orders = g.Count(),
                tests = g.Sum(o => tests.TryGetValue(o.Id, out var x) ? x.Count : 0),
                resulted = g.Sum(o => tests.TryGetValue(o.Id, out var x) ? x.Resulted : 0),
                released = g.Count(o => o.ReleasedAt != null),
                cito = g.Count(o => o.IsUrgentCito),
                revenue = g.Sum(o => o.TotalPrice)
            };
        }).OrderByDescending(r => r.orders).ToList();
        // відділення без замовлень за період теж показуємо (нулі) — щоб бачити всі філії організації
        var withZero = rows.Concat(divisions.Where(d => d.Value.IsActive && rows.All(r => r.divisionId != d.Key))
            .Select(d => new { divisionId = (string?)d.Key, name = d.Value.Name, code = (string?)d.Value.Code, orders = 0, tests = 0, resulted = 0, released = 0, cito = 0, revenue = 0m })).ToList();
        return new
        {
            from = f, to = t,
            rows = withZero,
            totals = new { orders = rows.Sum(r => r.orders), tests = rows.Sum(r => r.tests), resulted = rows.Sum(r => r.resulted), released = rows.Sum(r => r.released), cito = rows.Sum(r => r.cito), revenue = rows.Sum(r => r.revenue) }
        };
    }

    /// <summary>Групи обсягів, що рахуються в SQL (ключ групи — стовпець замовлення, тесту чи результату); «employee» потребує зіставлення з довідником співробітників — окремо.</summary>
    private static readonly HashSet<string> SqlVolumeGroups = new() { "analyzer", "day", "test", "department", "profile" };

    private async Task<object> VolumeSqlAsync(DateTime f, DateTime t, string groupBy)
    {
        var kind = SqlVolumeGroups.Contains(groupBy) ? groupBy : "profile";
        var period = _db.OrderTests.AsNoTracking().Where(x => x.Order!.OrderDatetime >= f && x.Order.OrderDatetime <= t && x.Order.Status != OrderStatuses.Cancelled);
        // ключ групи — окремий рядок (день — дата замовлення): група й лічильники рахуються на боці БД, у пам'ять потрапляють лише згруповані рядки
        var src = kind switch
        {
            "analyzer" => period.Select(x => new { Key = x.Result != null && x.Result.Analyzer != null ? x.Result.Analyzer.Name : "Ручне введення", Day = default(DateTime), x.OrderId, x.Status, HasResult = x.Result != null, Auto = x.Result != null && x.Result.IsAutoVerified, Flag = x.Result != null ? x.Result.Flag : null, Cito = x.Order!.IsUrgentCito }),
            "day" => period.Select(x => new { Key = "", Day = x.Order!.OrderDatetime.Date, x.OrderId, x.Status, HasResult = x.Result != null, Auto = x.Result != null && x.Result.IsAutoVerified, Flag = x.Result != null ? x.Result.Flag : null, Cito = x.Order.IsUrgentCito }),
            "test" => period.Select(x => new { Key = x.TestCode, Day = default(DateTime), x.OrderId, x.Status, HasResult = x.Result != null, Auto = x.Result != null && x.Result.IsAutoVerified, Flag = x.Result != null ? x.Result.Flag : null, Cito = x.Order!.IsUrgentCito }),
            "department" => period.Select(x => new { Key = x.Order!.DepartmentId ?? "—", Day = default(DateTime), x.OrderId, x.Status, HasResult = x.Result != null, Auto = x.Result != null && x.Result.IsAutoVerified, Flag = x.Result != null ? x.Result.Flag : null, Cito = x.Order.IsUrgentCito }),
            _ => period.Select(x => new { Key = x.Profile != null ? x.Profile.Name : "Окремі тести", Day = default(DateTime), x.OrderId, x.Status, HasResult = x.Result != null, Auto = x.Result != null && x.Result.IsAutoVerified, Flag = x.Result != null ? x.Result.Flag : null, Cito = x.Order!.IsUrgentCito })
        };
        var cells = await src.GroupBy(x => new { x.Key, x.Day, x.Status, x.HasResult, x.Auto, x.Flag, x.Cito })
            .Select(g => new { g.Key.Key, g.Key.Day, g.Key.Status, g.Key.HasResult, g.Key.Auto, g.Key.Flag, g.Key.Cito, N = g.Count() }).ToListAsync();
        // замовлення з тестами за період — за таблицею замовлень (EXISTS за індексом), без повторного з'єднання тест↔замовлення↔результат
        var ordersWithTests = _db.Orders.AsNoTracking().Where(o => o.OrderDatetime >= f && o.OrderDatetime <= t && o.Status != OrderStatuses.Cancelled && o.Tests.Any());
        Dictionary<(string Key, DateTime Day), int> orderCounts;
        int totalOrders;
        if (kind is "day" or "department")
        {
            // ключ — поле замовлення: кількість різних замовлень у групі = кількість замовлень із цим ключем
            var perKey = kind == "day"
                ? await ordersWithTests.GroupBy(o => o.OrderDatetime.Date).Select(g => new { Key = "", Day = g.Key, N = g.Count() }).ToListAsync()
                : await ordersWithTests.GroupBy(o => o.DepartmentId ?? "—").Select(g => new { Key = g.Key, Day = default(DateTime), N = g.Count() }).ToListAsync();
            orderCounts = perKey.ToDictionary(x => (x.Key, x.Day), x => x.N);
            totalOrders = perKey.Sum(x => x.N);
        }
        else
        {
            orderCounts = (await src.GroupBy(x => new { x.Key, x.Day }).Select(g => new { g.Key.Key, g.Key.Day, N = g.Select(x => x.OrderId).Distinct().Count() }).ToListAsync())
                .ToDictionary(x => (x.Key, x.Day), x => x.N);
            totalOrders = await ordersWithTests.CountAsync();
        }
        var canReadResults = DtoMapper.CanReadResults(_policy);
        var rows = cells.GroupBy(c => (c.Key, c.Day)).Select(g =>
        {
            var row = new Dictionary<string, object>
            {
                ["key"] = kind == "day" ? g.Key.Day.ToString("yyyy-MM-dd") : g.Key.Key, ["tests"] = g.Sum(x => x.N), ["orders"] = orderCounts.GetValueOrDefault(g.Key), ["resulted"] = g.Where(x => x.HasResult).Sum(x => x.N),
                ["verified"] = g.Where(x => OrderTestStatuses.VerifiedAny.Contains(x.Status)).Sum(x => x.N), ["autoVerified"] = g.Where(x => x.Auto).Sum(x => x.N)
            };
            if (canReadResults)
            {
                row["critical"] = g.Where(x => x.HasResult && ResultFlags.IsCritical(x.Flag!)).Sum(x => x.N);
                row["abnormal"] = g.Where(x => x.HasResult && ResultFlags.IsAbnormal(x.Flag!)).Sum(x => x.N);
            }
            row["cito"] = g.Where(x => x.Cito).Sum(x => x.N);
            row["revenue"] = 0m;
            return row;
        }).ToList();
        // дні — за календарем, решта груп — за спаданням кількості тестів
        rows = kind == "day" ? rows.OrderBy(r => (string)r["key"], StringComparer.Ordinal).ToList() : rows.OrderByDescending(r => (int)r["tests"]).ToList();
        var revenue = await _db.Orders.AsNoTracking().Where(o => o.OrderDatetime >= f && o.OrderDatetime <= t && o.Status != OrderStatuses.Cancelled).SumAsync(o => o.TotalPrice);
        return new { from = f, to = t, groupBy, totalTests = cells.Sum(c => c.N), totalOrders, totalRevenue = revenue, rows };
    }

    public async Task<object> VolumeAsync(DateTime? from, DateTime? to, string groupBy)
    {
        var f = from ?? DateTime.UtcNow.AddDays(-30); var t = to ?? DateTime.UtcNow;
        if (SqlVolumeGroups.Contains(groupBy.ToLowerInvariant()) || !string.Equals(groupBy, "employee", StringComparison.OrdinalIgnoreCase)) return await VolumeSqlAsync(f, t, groupBy.ToLowerInvariant());
        var tests = await VolumeRows(f, t).ToListAsync();
        var employees = await _db.Employees.AsNoTracking().Select(e => new { e.Id, e.Caption }).ToDictionaryAsync(e => e.Id, e => e.Caption ?? "");
        IEnumerable<IGrouping<string, VolumeRow>> groups = groupBy.ToLowerInvariant() switch
        {
            "analyzer" => tests.GroupBy(x => x.AnalyzerName ?? "Ручне введення"),
            "employee" => tests.GroupBy(x => x.VerifiedById != null && employees.TryGetValue(x.VerifiedById, out var n) ? n : x.IsAutoVerified ? "Автоверифікація" : "—"),
            "day" => tests.GroupBy(x => x.OrderedAt.ToString("yyyy-MM-dd")),
            "test" => tests.GroupBy(x => x.TestCode),
            "department" => tests.GroupBy(x => x.DepartmentId ?? "—"),
            _ => tests.GroupBy(x => x.ProfileName ?? "Окремі тести")
        };
        var canReadResults = DtoMapper.CanReadResults(_policy);
        var rows = groups.OrderByDescending(g => g.Count()).Select(g =>
        {
            var row = new Dictionary<string, object>
            {
                ["key"] = g.Key, ["tests"] = g.Count(), ["orders"] = g.Select(x => x.OrderId).Distinct().Count(), ["resulted"] = g.Count(x => x.HasResult),
                ["verified"] = g.Count(x => OrderTestStatuses.VerifiedAny.Contains(x.Status)), ["autoVerified"] = g.Count(x => x.IsAutoVerified)
            };
            if (canReadResults)
            {
                row["critical"] = g.Count(x => x.HasResult && ResultFlags.IsCritical(x.Flag!));
                row["abnormal"] = g.Count(x => x.HasResult && ResultFlags.IsAbnormal(x.Flag!));
            }
            row["cito"] = g.Count(x => x.Cito);
            row["revenue"] = 0m;
            return row;
        }).ToList();
        var revenue = await _db.Orders.AsNoTracking().Where(o => o.OrderDatetime >= f && o.OrderDatetime <= t && o.Status != OrderStatuses.Cancelled).SumAsync(o => o.TotalPrice);
        return new { from = f, to = t, groupBy, totalTests = tests.Count, totalOrders = tests.Select(x => x.OrderId).Distinct().Count(), totalRevenue = revenue, rows };
    }

    public async Task<byte[]> ExportXlsxAsync(string report, DateTime? from, DateTime? to)
    {
        var f = from ?? DateTime.UtcNow.AddDays(-30); var t = to ?? DateTime.UtcNow;
        using var wb = new XLWorkbook();
        switch (report.ToLowerInvariant())
        {
            case "tat":
            {
                var data = await CollectAsync(f, t, null, null);
                var ws = wb.AddWorksheet("TAT");
                var headers = new[] { "Замовлення", "CITO", "Профіль", "SLA, год" }.Concat(TatCalculator.StageNames).Concat(new[] { "Всього, хв", "Порушення SLA" }).ToArray();
                for (var i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
                var row = 2;
                foreach (var d in data)
                {
                    var c = 1;
                    ws.Cell(row, c++).Value = d.OrderNumber; ws.Cell(row, c++).Value = d.Cito ? "Так" : ""; ws.Cell(row, c++).Value = d.ProfileName ?? ""; ws.Cell(row, c++).Value = d.SlaHours;
                    foreach (var s in d.Tat.Stages) { if (s.Minutes.HasValue) ws.Cell(row, c).Value = s.Minutes.Value; c++; }
                    if (d.Tat.TotalMinutes.HasValue) ws.Cell(row, c).Value = d.Tat.TotalMinutes.Value; c++;
                    ws.Cell(row, c).Value = d.Tat.TotalMinutes > d.SlaMinutes ? "Так" : "";
                    row++;
                }
                break;
            }
            case "volume":
            {
                var ws = wb.AddWorksheet("Обсяги");
                var tests = await VolumeRows(f, t).ToListAsync();
                var canReadResults = DtoMapper.CanReadResults(_policy);
                var headers = canReadResults
                    ? new[] { "Профіль", "Тест", "Кількість", "З результатом", "Верифіковано", "Автоверифіковано", "Критичних", "CITO" }
                    : new[] { "Профіль", "Тест", "Кількість", "З результатом", "Верифіковано", "Автоверифіковано", "CITO" };
                for (var i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
                var row = 2;
                foreach (var g in tests.GroupBy(x => new { profile = x.ProfileName ?? "Окремі тести", x.TestCode }).OrderBy(g => g.Key.profile).ThenBy(g => g.Key.TestCode))
                {
                    var c = 1;
                    ws.Cell(row, c++).Value = g.Key.profile; ws.Cell(row, c++).Value = g.Key.TestCode; ws.Cell(row, c++).Value = g.Count(); ws.Cell(row, c++).Value = g.Count(x => x.HasResult);
                    ws.Cell(row, c++).Value = g.Count(x => OrderTestStatuses.VerifiedAny.Contains(x.Status)); ws.Cell(row, c++).Value = g.Count(x => x.IsAutoVerified);
                    if (canReadResults) ws.Cell(row, c++).Value = g.Count(x => x.HasResult && ResultFlags.IsCritical(x.Flag!));
                    ws.Cell(row, c).Value = g.Count(x => x.Cito);
                    row++;
                }
                break;
            }
            case "qc":
            {
                var ws = wb.AddWorksheet("ВКЯ");
                var results = await _db.QcResults.AsNoTracking().Include(r => r.Material).ThenInclude(m => m!.Analyzer).Where(r => r.RunAt >= f && r.RunAt <= t).OrderBy(r => r.RunAt).ToListAsync();
                var headers = new[] { "Дата", "Аналізатор", "Матеріал", "Лот", "Тест", "Значення", "Ціль", "SD", "z", "Правила", "Lockout" };
                for (var i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
                var row = 2;
                foreach (var r in results)
                {
                    ws.Cell(row, 1).Value = r.RunAt; ws.Cell(row, 2).Value = r.Material?.Analyzer?.Name ?? ""; ws.Cell(row, 3).Value = r.Material?.Name ?? ""; ws.Cell(row, 4).Value = r.Material?.LotNumber ?? "";
                    ws.Cell(row, 5).Value = r.TestCode; ws.Cell(row, 6).Value = r.MeasuredValue; ws.Cell(row, 7).Value = r.TargetMean; ws.Cell(row, 8).Value = r.TargetSd; ws.Cell(row, 9).Value = r.ZScore;
                    ws.Cell(row, 10).Value = string.Join(",", r.ViolatedRules); ws.Cell(row, 11).Value = r.LockoutEnforced ? "Так" : "";
                    row++;
                }
                break;
            }
            default:
            {
                var ws = wb.AddWorksheet("Замовлення");
                var orders = await _db.Orders.AsNoTracking()
                    .Where(o => o.OrderDatetime >= f && o.OrderDatetime <= t).OrderBy(o => o.OrderDatetime)
                    .Select(o => new
                    {
                        o.OrderNumber, o.OrderDatetime, o.Status, o.IsUrgentCito, o.TotalPrice, Tests = o.Tests.Count,
                        Patient = o.Patient == null ? null : new { o.Patient.Caption, Gender = o.Patient.Sex == "male" ? "M" : o.Patient.Sex == "female" ? "F" : "U", o.Patient.Birthday },
                        Department = o.Department == null ? null : new { o.Department.Name }
                    }).ToListAsync();
                var headers = new[] { "Номер", "Дата", "Пацієнт", "Стать", "Дата народження", "Підрозділ", "Статус", "CITO", "Тестів", "Сума" };
                for (var i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
                var row = 2;
                foreach (var o in orders)
                {
                    ws.Cell(row, 1).Value = o.OrderNumber; ws.Cell(row, 2).Value = o.OrderDatetime; ws.Cell(row, 3).Value = o.Patient?.Caption ?? ""; ws.Cell(row, 4).Value = o.Patient?.Gender ?? "";
                    if (o.Patient?.Birthday != null) ws.Cell(row, 5).Value = o.Patient.Birthday.Value;
                    ws.Cell(row, 6).Value = o.Department?.Name ?? ""; ws.Cell(row, 7).Value = o.Status; ws.Cell(row, 8).Value = o.IsUrgentCito ? "Так" : ""; ws.Cell(row, 9).Value = o.Tests; ws.Cell(row, 10).Value = o.TotalPrice;
                    row++;
                }
                break;
            }
        }
        foreach (var ws in wb.Worksheets) { ws.Row(1).Style.Font.Bold = true; ws.SheetView.FreezeRows(1); }
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public async Task<byte[]> ExportCsvAsync(string report, DateTime? from, DateTime? to)
    {
        var rows = await ExportRowsAsync(report, from, to);
        var csv = string.Join("\r\n", rows.Select(row => string.Join(",", row.Select(EscapeCsv))));
        return new System.Text.UTF8Encoding(true).GetBytes(csv);
    }

    public async Task<byte[]> ExportPdfAsync(string report, DateTime? from, DateTime? to)
    {
        var rows = await ExportRowsAsync(report, from, to);
        var columnCount = Math.Max(1, rows.Max(row => row.Length));
        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(12);
                page.DefaultTextStyle(style => style.FontSize(8).FontFamily("Lato"));
                page.Header().PaddingBottom(8).Text($"Звіт лабораторії: {report.ToUpperInvariant()}").FontSize(14).Bold();
                page.Content().Table(table =>
                {
                    table.ColumnsDefinition(columns =>
                    {
                        for (var i = 0; i < columnCount; i++) columns.RelativeColumn();
                    });
                    table.Header(header =>
                    {
                        foreach (var value in rows[0])
                            header.Cell().Background("#eef3f9").Border(0.5f).BorderColor("#bbb").Padding(3).Text(value).Bold();
                    });
                    foreach (var row in rows.Skip(1))
                    {
                        for (var i = 0; i < columnCount; i++)
                            table.Cell().Border(0.5f).BorderColor("#bbb").Padding(3).Text(i < row.Length ? row[i] : "");
                    }
                });
                page.Footer().AlignCenter().Text(text =>
                {
                    text.Span("Сторінка ");
                    text.CurrentPageNumber();
                    text.Span(" з ");
                    text.TotalPages();
                });
            });
        });
        return document.GeneratePdf();
    }

    private async Task<List<string[]>> ExportRowsAsync(string report, DateTime? from, DateTime? to)
    {
        using var stream = new MemoryStream(await ExportXlsxAsync(report, from, to));
        using var workbook = new XLWorkbook(stream);
        var worksheet = workbook.Worksheet(1);
        var lastColumn = worksheet.LastColumnUsed()?.ColumnNumber() ?? 1;
        return worksheet.RowsUsed().Select(row => Enumerable.Range(1, lastColumn)
            .Select(column => row.Cell(column).GetFormattedString()).ToArray()).ToList();
    }

    private static string EscapeCsv(string value) => $"\"{value.Replace("\"", "\"\"")}\"";

    public async Task<PagedResult<LabAuditLog>> AuditAsync(string? entity, string? entityId, string? userId, string? action, DateTime? from, DateTime? to, PagingQuery paging)
    {
        var q = _db.AuditLog.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(entity)) q = q.Where(a => a.Entity == entity);
        if (!string.IsNullOrWhiteSpace(entityId)) q = q.Where(a => a.EntityId == entityId);
        if (!string.IsNullOrWhiteSpace(userId)) q = q.Where(a => a.UserId == userId);
        if (!string.IsNullOrWhiteSpace(action)) q = q.Where(a => a.Action == action);
        if (from.HasValue) q = q.Where(a => a.At >= from.Value);
        if (to.HasValue) q = q.Where(a => a.At <= to.Value);
        var page = await q.OrderByDescending(a => a.At).ToPagedAsync(paging);
        if (!DtoMapper.CanReadResults(_policy))
            foreach (var a in page.Items) HideResultContent(a);
        return page;
    }

    private static void HideResultContent(LabAuditLog a)
    {
        if (ResultAuditEntities.Contains(a.Entity))
        {
            a.BeforeJson = null; a.AfterJson = null; a.Comment = null;
        }
        else if (a.Entity == TestAuditEntity)
        {
            a.BeforeJson = StatusOnly(a.BeforeJson); a.AfterJson = StatusOnly(a.AfterJson); a.Comment = null;
        }
        else if (OrderAuditEntities.Contains(a.Entity))
        {
            a.BeforeJson = WithoutFreeText(a.BeforeJson); a.AfterJson = WithoutFreeText(a.AfterJson); a.Comment = null;
        }
    }

    private static JsonNode? ParseOrNull(string json)
    {
        try { return JsonNode.Parse(json); }
        catch (JsonException) { return null; }
    }

    private static string? StatusOnly(string? json)
    {
        if (string.IsNullOrEmpty(json) || ParseOrNull(json) is not JsonObject source) return null;
        var kept = new JsonObject();
        foreach (var (key, value) in source.Where(p => string.Equals(p.Key, "status", StringComparison.OrdinalIgnoreCase)).ToList())
            kept[key] = value?.DeepClone();
        return kept.Count == 0 ? null : kept.ToJsonString();
    }

    private static string? WithoutFreeText(string? json)
    {
        if (string.IsNullOrEmpty(json)) return json;
        var node = ParseOrNull(json);
        if (node == null) return null;
        RemoveFreeText(node);
        return node.ToJsonString();
    }

    private static void RemoveFreeText(JsonNode? node)
    {
        if (node is JsonObject o)
        {
            foreach (var key in o.Select(p => p.Key).Where(k => FreeTextKeys.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList()) o.Remove(key);
            foreach (var (_, value) in o) RemoveFreeText(value);
        }
        else if (node is JsonArray arr)
            foreach (var item in arr) RemoveFreeText(item);
    }
}
