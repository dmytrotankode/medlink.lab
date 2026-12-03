// =============================================================================
// Багаторічна історія показників ХОКЛ у вигляді денних агрегатів (lab_kpi_daily): сирі замовлення зберігаються лише за Lab:Hokl:Days діб,
// старші періоди (до Lab:Hokl:KpiYears років) — добові агрегати без замовлень. Модель: зростання навантаження (≈ +12 % на рік),
// сезонність (зимовий пік респіраторних: більше аналізів і CITO, довший час виконання), поступове скорочення часу виконання,
// зменшення браку, повільна зміна резистентності окремих пар «збудник × антибіотик», зростання цін. Рівні на межі з сирою історією
// узгоджені з генератором замовлень (HoklHistoryGenerator).
// Ідемпотентно: перед записом видаляються агрегати діб, старших за першу добу сирих замовлень.
// =============================================================================
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Bi;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed.Hokl;

public sealed class HoklKpiHistory
{
    private const int GrowthPerYearPct = 12;
    private readonly LisDbContext _db;
    private readonly int _years, _perDay;
    private readonly Random _r;
    private readonly DateTime _now;
    private readonly TimeZoneInfo _tz = LabClock.Zone(null);

    public HoklKpiHistory(LisDbContext db, int years, int perDay, int seed, DateTime now)
    {
        _db = db; _years = Math.Clamp(years, 1, 5); _perDay = perDay; _r = new Random(seed ^ 0x4b50); _now = now;
    }

    private static double Gauss(Random r) { var u1 = 1 - r.NextDouble(); var u2 = r.NextDouble(); return Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2); }

    private static double Phi(double x) => 0.5 * (1 + Erf(x / Math.Sqrt(2)));

    private static double Erf(double x)
    {
        var t = 1.0 / (1.0 + 0.3275911 * Math.Abs(x));
        var y = 1 - (((((1.061405429 * t - 1.453152027) * t) + 1.421413741) * t - 0.284496736) * t + 0.254829592) * t * Math.Exp(-x * x);
        return x >= 0 ? y : -y;
    }

    /// <summary>Сезонний множник навантаження: пік наприкінці січня (грип, ГРВІ), літній спад.</summary>
    public static double Season(DateTime d)
    {
        var doy = d.DayOfYear;
        var wave = Math.Cos(2 * Math.PI * (doy - 25) / 365.0);
        var flu = Math.Exp(-Math.Pow((doy - 38) / 22.0, 2));
        return 1 + 0.07 * wave + 0.10 * flu;
    }

    /// <summary>Сезонний множник частки респіраторних і CITO-звернень.</summary>
    private static double RespSeason(DateTime d) => 1 + 0.45 * (Season(d) - 1) / 0.17;

    public async Task<int> RunAsync()
    {
        var todayLocal = _now.ToLab(_tz).Date;
        var firstRaw = await _db.Orders.AsNoTracking().Where(o => o.LabDepartment == null).Select(o => (DateTime?)o.OrderDatetime).MinAsync();
        var rawStart = firstRaw.HasValue ? firstRaw.Value.ToLab(_tz).Date.AddDays(1) : todayLocal.AddDays(1); // перша повна доба сирих даних
        var start = todayLocal.AddYears(-_years).AddDays(1);
        if (start >= rawStart) return 0;

        var tests = await _db.Tests.AsNoTracking().ToDictionaryAsync(t => t.Code, StringComparer.OrdinalIgnoreCase);
        var sections = await _db.Sections.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name);
        var panels = HoklData.Panels.Where(p => p.Tests.Any(tests.ContainsKey)).ToList();
        var seasonNow = Enumerable.Range(1, 90).Average(i => Season(todayLocal.AddDays(-i)));
        var wards = HoklData.Departments.Select(d => (d.Name, d.Weight, d.CitoShare)).ToList();
        wards.Add(("Приймання проб від районних лікарень", HoklData.Departments.Sum(d => d.Weight) * 0.14, 0.03));
        var wSum = wards.Sum(w => w.Weight);

        await _db.KpiDaily.Where(k => k.Day < rawStart).ExecuteDeleteAsync();
        var detect = _db.ChangeTracker.AutoDetectChangesEnabled;
        _db.ChangeTracker.AutoDetectChangesEnabled = false;
        var buffer = new List<LabKpiDaily>(6000);
        var total = 0;
        try
        {
            for (var day = start; day < rawStart; day = day.AddDays(1))
            {
                var t = Math.Clamp(1 - (todayLocal - day).TotalDays / (365.0 * _years), 0, 1); // 0 — початок історії, 1 — сьогодні
                var yearsBack = (todayLocal - day).TotalDays / 365.0;
                var weekend = day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
                var season = Season(day) / seasonNow;
                var growth = Math.Pow(1 - GrowthPerYearPct / 100.0, yearsBack);
                var dayOrders = _perDay * (weekend ? 0.55 : 1.08) * growth * season * (0.92 + 0.16 * _r.NextDouble());
                // вплив сезону на швидкість: у пік навантаження час виконання довший
                var improve = 1 + 0.10 * yearsBack; // 3 роки тому — на ≈ 30 % повільніше, ніж зараз
                var congestion = 1 + 0.5 * (season - 1);
                var speed = improve * congestion * (1 + 0.04 * Gauss(_r));
                var rows = new List<LabKpiDaily>();
                void Add(string metric, string dim, string dim2, int cnt, double sum)
                {
                    if (cnt == 0 && sum == 0) return;
                    rows.Add(new LabKpiDaily { Day = day, Metric = metric, Dim = dim, Dim2 = dim2, Cnt = cnt, SumValue = Math.Round(sum, 2) });
                }

                var testsPerOrder = 0.0;
                var citoTotal = 0;
                var orders = 0;
                foreach (var d in wards)
                {
                    var n = (int)Math.Round(dayOrders * d.Weight / wSum * (0.9 + 0.2 * _r.NextDouble()));
                    if (n == 0) continue;
                    var citoShare = Math.Min(0.6, d.CitoShare * RespSeason(day) * (1 + 0.1 * (1 - t) * Gauss(_r)));
                    var c = Math.Clamp((int)Math.Round(n * citoShare + Gauss(_r) * Math.Sqrt(n * citoShare * (1 - citoShare))), 0, n);
                    var jitter = 0.95 + 0.1 * _r.NextDouble();
                    var tc = Math.Round(c * 10.0 * jitter);
                    var tr = Math.Round((n - c) * 7.2 * jitter);
                    var tn = tc + tr;
                    Add(KpiMetrics.Orders, d.Name, "1", c, tc);
                    Add(KpiMetrics.Orders, d.Name, "0", n - c, tr);
                    testsPerOrder += tn; citoTotal += c; orders += n;
                }
                if (orders == 0) continue;
                var routineOrders = orders - citoTotal;

                // час виконання: логнормальні розподіли CITO і планових; частка завершених ≈ 96 %
                var done = 0.96 - 0.02 * (speed - 1);
                foreach (var (cito, count, median, sigma) in new[] { ("1", citoTotal, 30.0 * Math.Pow(speed, 0.5), 0.28), ("0", routineOrders, 160.0 * Math.Pow(speed, 0.7), 0.35) })
                {
                    var nDone = (int)Math.Round(count * done);
                    if (nDone == 0) continue;
                    var mu = Math.Log(median);
                    var prev = 0.0;
                    for (var b = 0; b < KpiMetrics.HistBuckets; b++)
                    {
                        var hi = b == KpiMetrics.HistBuckets - 1 ? double.PositiveInfinity : (b + 1) * KpiMetrics.HistWidthMin;
                        var cdf = double.IsPositiveInfinity(hi) ? 1.0 : Phi((Math.Log(hi) - mu) / sigma);
                        var cnt = Math.Max(0, (int)Math.Round((cdf - prev) * nDone + Gauss(_r) * Math.Sqrt(Math.Max(0, (cdf - prev) * nDone)) * 0.5));
                        prev = cdf;
                        Add(KpiMetrics.Hist, KpiMetrics.Bucket(b), cito, cnt, 0);
                    }
                    var limit = cito == "1" ? KpiMetrics.CitoNormMin : 270.0;
                    var inNorm = (int)Math.Round(nDone * Phi((Math.Log(limit) - mu) / sigma));
                    var sum = nDone * Math.Exp(mu + sigma * sigma / 2);
                    Add(KpiMetrics.Tat, "", cito, nDone, sum);
                    Add(KpiMetrics.TatInNorm, "", cito, inNorm, 0);
                }

                // воронка і час між етапами
                var rel = Math.Round(orders * (0.93 + 0.03 * t - 0.02 * (season - 1)));
                Add(KpiMetrics.Funnel, "ORDERED", "", orders, 0);
                Add(KpiMetrics.Funnel, "COLLECTED", "", (int)Math.Round(orders * 0.985), 0);
                Add(KpiMetrics.Funnel, "RECEIVED", "", (int)Math.Round(orders * (0.972 + 0.004 * t)), 0);
                Add(KpiMetrics.Funnel, "RESULTED", "", (int)Math.Round(orders * (0.955 + 0.008 * t)), 0);
                Add(KpiMetrics.Funnel, "RELEASED", "", (int)rel, 0);
                double[] stageMean = { 58 * Math.Pow(speed, 0.8), 40 * Math.Pow(speed, 0.6), 106 * speed, 45 * Math.Pow(speed, 0.9) };
                double[] stageN = { orders * 0.985, orders * 0.972, orders * 0.955, rel };
                for (var i = 0; i < 4; i++)
                    Add(KpiMetrics.Stage, KpiMetrics.Transitions[i], "", (int)Math.Round(stageN[i]), stageN[i] * stageMean[i] * (0.97 + 0.06 * _r.NextDouble()));

                // пробірки, брак за причинами, повтори
                var samples = (int)Math.Round(orders * 1.72);
                var rejectPct = (0.016 + 0.010 * (1 - t)) * (1 + 0.12 * (season - 1)) * (0.9 + 0.2 * _r.NextDouble());
                var rejected = (int)Math.Round(samples * rejectPct);
                Add(KpiMetrics.Samples, "", "", samples, 0);
                var wr = HoklData.RejectWeights.Select((w, i) => w * (HoklData.RejectCodes[i] == "HEMOLYSIS" ? 1 + 0.35 * (1 - t) : 1) * (0.85 + 0.3 * _r.NextDouble())).ToArray();
                var wrSum = wr.Sum();
                for (var i = 0; i < HoklData.RejectCodes.Length; i++)
                    Add(KpiMetrics.Reject, HoklData.RejectText[HoklData.RejectCodes[i]], "", (int)Math.Round(rejected * wr[i] / wrSum), 0);
                var results = (int)Math.Round(testsPerOrder * 0.97);
                Add(KpiMetrics.Results, "", "", results, 0);
                var rerunRate = 0.017 * (1 + 0.35 * (1 - t));
                var rerunCodes = panels.SelectMany(p => p.Tests).Where(tests.ContainsKey).Distinct().ToList();
                foreach (var code in rerunCodes)
                {
                    var bias = 0.4 + StableHash(code) % 100 / 40.0;
                    Add(KpiMetrics.Rerun, code, "", (int)Math.Round(results / (double)rerunCodes.Count * rerunRate * bias * (0.7 + 0.6 * _r.NextDouble())), 0);
                }

                // економіка за групами досліджень: кількість і виручка за прайсом показників (ціни зростають ≈ 8 % на рік)
                var priceFactor = Math.Pow(1 / 1.08, yearsBack);
                var perGroup = new Dictionary<string, (int N, double Rev)>();
                var weightsP = panels.Select(p => (Panel: p, W: (p.Code is "CBC" or "BIO" ? 2.2 : p.Code is "CRP" or "URINE" or "ELEC" ? 1.3 : 0.8) * RespFactor(p.Code, day))).ToList();
                var testWeight = weightsP.Sum(x => x.W * x.Panel.Tests.Count(tests.ContainsKey));
                foreach (var (p, w) in weightsP)
                {
                    var runs = testsPerOrder * w / testWeight;
                    foreach (var code in p.Tests.Where(tests.ContainsKey))
                    {
                        var def = tests[code];
                        var group = def.LabSectionId != null && sections.TryGetValue(def.LabSectionId, out var name) ? name : KpiDailyService.NoGroup;
                        perGroup.TryGetValue(group, out var v);
                        perGroup[group] = (v.N + (int)Math.Round(runs), v.Rev + runs * (double)def.Price * priceFactor);
                    }
                }
                foreach (var kv in perGroup) Add(KpiMetrics.Econ, kv.Key, "", kv.Value.N, kv.Value.Rev * (0.95 + 0.1 * _r.NextDouble()));

                // чутливість ізолятів
                var isolates = Math.Max(0, (int)Math.Round(orders * 0.011 * (1 + 0.25 * (season - 1)) + Gauss(_r) * 1.2));
                var ast = new Dictionary<(string, string), (int N, int S)>();
                for (var k = 0; k < isolates; k++)
                {
                    var org = Pick(HoklData.Organisms, o => o.Weight);
                    foreach (var (ab, pr) in org.R)
                    {
                        var slope = Slope(org.Organism, ab);
                        var p = Math.Clamp(pr * (1 + slope * (t - 1) * _years / 3.0), 0.0, 0.98);
                        var rnd = _r.NextDouble();
                        var s = rnd >= p + 0.04 ? 1 : 0;
                        ast.TryGetValue((org.Organism, ab), out var v);
                        ast[(org.Organism, ab)] = (v.N + 1, v.S + s);
                    }
                }
                foreach (var kv in ast) Add(KpiMetrics.Ast, kv.Key.Item1, kv.Key.Item2, kv.Value.N, kv.Value.S);

                buffer.AddRange(rows);
                if (buffer.Count >= 5000) { total += await FlushAsync(buffer); }
            }
            total += await FlushAsync(buffer);
        }
        finally { _db.ChangeTracker.AutoDetectChangesEnabled = detect; _db.ChangeTracker.Clear(); }
        return total;
    }

    /// <summary>Респіраторні показники (загальний аналіз крові, CRP) частіші взимку.</summary>
    private static double RespFactor(string panel, DateTime day) => panel is "CBC" or "CRP" ? 1 + 0.6 * (RespSeason(day) - 1) : 1;

    /// <summary>Річний нахил резистентності пари «збудник × антибіотик»: &gt; 0 — зростає до сьогодні (чутливість падає).</summary>
    private static double Slope(string organism, string antibiotic) => (organism, antibiotic) switch
    {
        ("KPNE", "MEM") or ("KPNE", "IPM") => 0.55,
        ("ABAU", "MEM") or ("ABAU", "IPM") => 0.25,
        ("ECOL", "CTX") or ("ECOL", "CAZ") => 0.30,
        ("ECOL", "CIP") => 0.18,
        ("PAER", "MEM") => 0.20,
        ("SAUR", "FOX") => -0.30,
        ("KPNE", "AMK") => 0.35,
        _ => (StableHash(organism + antibiotic) % 21 - 10) / 100.0
    };

    private static int StableHash(string s) { var h = 17; foreach (var ch in s) h = unchecked(h * 31 + ch); return Math.Abs(h == int.MinValue ? 0 : h); }

    private T Pick<T>(IReadOnlyList<T> items, Func<T, double> weight)
    {
        var sum = 0.0; foreach (var x in items) sum += weight(x);
        var t = _r.NextDouble() * sum;
        foreach (var x in items) { t -= weight(x); if (t <= 0) return x; }
        return items[^1];
    }

    private async Task<int> FlushAsync(List<LabKpiDaily> buffer)
    {
        if (buffer.Count == 0) return 0;
        if (_db.Database.IsNpgsql())
        {
            // PostgreSQL: один INSERT … SELECT FROM unnest на пакет (≈ 5 тис. рядків) замість сутностей у трекері — 3 роки агрегатів (≈ 200 тис. рядків)
            // записувались через EF кілька хвилин; службові колонки — як у StampAudit для системної дії (нульовий GUID), організація — поточна
            const string sql = """
                INSERT INTO lab_kpi_daily (id, tenant_id, day, metric, dim, dim2, cnt, sum_value, created_on, created_by, modified_by, record_state)
                SELECT gen_random_uuid(), @tenant::uuid, r.d, r.m, r.a, r.b, r.c, r.s, @now, @author::uuid, @author::uuid, @state
                FROM unnest(@days, @metrics, @dims, @dims2, @cnts, @sums) AS r(d, m, a, b, c, s)
                """;
            await _db.Database.ExecuteSqlRawAsync(sql,
                new Npgsql.NpgsqlParameter("tenant", _db.CurrentTenantId),
                new Npgsql.NpgsqlParameter("now", NpgsqlTypes.NpgsqlDbType.Timestamp) { Value = DateTime.UtcNow },
                new Npgsql.NpgsqlParameter("author", MedLinkEnums.EmptyGuid),
                new Npgsql.NpgsqlParameter("state", RecordStates.Active),
                new Npgsql.NpgsqlParameter("days", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Timestamp) { Value = buffer.Select(x => x.Day).ToArray() },
                new Npgsql.NpgsqlParameter("metrics", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Text) { Value = buffer.Select(x => x.Metric).ToArray() },
                new Npgsql.NpgsqlParameter("dims", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Text) { Value = buffer.Select(x => x.Dim).ToArray() },
                new Npgsql.NpgsqlParameter("dims2", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Text) { Value = buffer.Select(x => x.Dim2).ToArray() },
                new Npgsql.NpgsqlParameter("cnts", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Integer) { Value = buffer.Select(x => x.Cnt).ToArray() },
                new Npgsql.NpgsqlParameter("sums", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Double) { Value = buffer.Select(x => x.SumValue).ToArray() });
            var written = buffer.Count;
            buffer.Clear();
            return written;
        }
        _db.KpiDaily.AddRange(buffer);
        _db.ChangeTracker.DetectChanges();
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        var n = buffer.Count;
        buffer.Clear();
        return n;
    }
}
