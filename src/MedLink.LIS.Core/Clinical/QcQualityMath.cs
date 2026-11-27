// =============================================================================
// MedLink LIS 4.0 — розширений ВКЯ і ЗОЯ (ISO 15189): EWMA, Sigma-метрика й підказка правил,
// невизначеність вимірювань (ISO/TS 20914), оцінка ЗОЯ (z-score, SDI, % проти TEa), Бланд-Альтман.
// Чисті функції без БД — покриваються юніт-тестами (FR-QC-011…015, FR-TL-003, FR-TL-006).
// =============================================================================
namespace MedLink.LIS.Core.Clinical;

// ------------------------------------------------------------------ EWMA (FR-QC-015)
public sealed class EwmaPoint
{
    public int Index { get; init; }
    public double Value { get; init; }
    public double Ewma { get; init; }
    public bool OutOfControl { get; init; }
}

public sealed class EwmaResult
{
    public double Lambda { get; init; }
    public double L { get; init; }
    public double Center { get; init; }
    public double Upper { get; init; }
    public double Lower { get; init; }
    public List<EwmaPoint> Points { get; init; } = new();
    /// <summary>Індекс (з 0) першої точки, на якій EWMA вийшла за межу; null — у межах.</summary>
    public int? FirstSignalIndex { get; init; }
}

public static class EwmaChart
{
    /// <summary>
    /// E_n = λ·x_n + (1−λ)·E_{n−1}, E_0 = mean; межі mean ± L·SD·√(λ/(2−λ)) (асимптотичні).
    /// </summary>
    public static EwmaResult Compute(IReadOnlyList<double> values, double mean, double sd, double lambda = 0.2, double l = 3.0)
    {
        if (sd <= 0) throw new ArgumentException("SD має бути > 0", nameof(sd));
        if (lambda <= 0 || lambda > 1) throw new ArgumentException("λ має бути в (0;1]", nameof(lambda));
        if (l <= 0) throw new ArgumentException("L має бути > 0", nameof(l));
        var half = l * sd * Math.Sqrt(lambda / (2 - lambda));
        var upper = mean + half;
        var lower = mean - half;
        var e = mean;
        int? first = null;
        var points = new List<EwmaPoint>(values.Count);
        for (var i = 0; i < values.Count; i++)
        {
            e = lambda * values[i] + (1 - lambda) * e;
            var ooc = e > upper || e < lower;
            if (ooc && first == null) first = i;
            points.Add(new EwmaPoint { Index = i, Value = values[i], Ewma = Math.Round(e, 4), OutOfControl = ooc });
        }
        return new EwmaResult { Lambda = lambda, L = l, Center = mean, Upper = Math.Round(upper, 4), Lower = Math.Round(lower, 4), Points = points, FirstSignalIndex = first };
    }
}

// ------------------------------------------------------------------ Sigma (FR-QC-011, FR-QC-012)
public sealed class SigmaRuleSuggestion
{
    public string[] Rules { get; init; } = Array.Empty<string>();
    /// <summary>Кількість вимірювань контролю на серію.</summary>
    public int MeasurementsPerRun { get; init; }
    public string Text { get; init; } = "";
    /// <summary>σ &lt; 3 — метод непридатний для рутинного контролю, пропонується CAPA.</summary>
    public bool ProposeCapa { get; init; }
}

public static class SigmaMetric
{
    /// <summary>σ = (TEa% − |bias%|) / CV%. null — CV ≤ 0.</summary>
    public static double? Compute(double teaPct, double biasPct, double cvPct) =>
        cvPct <= 0 ? null : Math.Round((teaPct - Math.Abs(biasPct)) / cvPct, 2);

    /// <summary>Клас якості: WORLD_CLASS (≥6), SIGMA_5 (5–6), SIGMA_4 (4–5), SIGMA_3 (3–4), UNACCEPTABLE (&lt;3).</summary>
    public static string Class(double sigma) => sigma >= 6 ? "WORLD_CLASS" : sigma >= 5 ? "SIGMA_5" : sigma >= 4 ? "SIGMA_4" : sigma >= 3 ? "SIGMA_3" : "UNACCEPTABLE";

    public static string ClassLabel(string cls) => cls switch
    {
        "WORLD_CLASS" => "≥ 6 — світовий клас",
        "SIGMA_5" => "5–6 — відмінно",
        "SIGMA_4" => "4–5 — добре",
        "SIGMA_3" => "3–4 — задовільно (посилений контроль)",
        "UNACCEPTABLE" => "< 3 — неприйнятно",
        _ => cls
    };

    /// <summary>Westgard Sigma Rules (FR-QC-012).</summary>
    public static SigmaRuleSuggestion SuggestRules(double sigma)
    {
        if (sigma >= 6) return new SigmaRuleSuggestion { Rules = new[] { WestgardRules.R13s }, MeasurementsPerRun = 2, Text = "σ ≥ 6: достатньо 1_3s, 2 вимірювання на серію" };
        if (sigma >= 5) return new SigmaRuleSuggestion { Rules = new[] { WestgardRules.R13s, WestgardRules.R22s, WestgardRules.R4s }, MeasurementsPerRun = 2, Text = "5 ≤ σ < 6: 1_3s/2_2s/R_4s, 2 вимірювання на серію" };
        if (sigma >= 4) return new SigmaRuleSuggestion { Rules = new[] { WestgardRules.R13s, WestgardRules.R22s, WestgardRules.R4s, WestgardRules.R41s }, MeasurementsPerRun = 4, Text = "4 ≤ σ < 5: 1_3s/2_2s/R_4s/4_1s, 4 вимірювання (2 рівні × 2)" };
        var full = new[] { WestgardRules.R13s, WestgardRules.R22s, WestgardRules.R4s, WestgardRules.R41s, WestgardRules.R10x };
        if (sigma >= 3) return new SigmaRuleSuggestion { Rules = full, MeasurementsPerRun = 6, Text = "σ < 4: повний набір 1_3s/2_2s/R_4s/4_1s/10_x (або 8_x), 6 вимірювань, частіший контроль" };
        return new SigmaRuleSuggestion { Rules = full, MeasurementsPerRun = 6, ProposeCapa = true, Text = "σ < 3: метод непридатний для рутинного контролю — повний набір правил, 6 вимірювань і запис CAPA" };
    }
}

// ------------------------------------------------------------------ Невизначеність (FR-QC-013)
public sealed class UncertaintyBudget
{
    public double URwPct { get; init; }
    public double? UCalPct { get; init; }
    public double? UBiasPct { get; init; }
    public double UcPct { get; init; }
    public double K { get; init; }
    public double UPct { get; init; }
}

public static class MeasurementUncertainty
{
    /// <summary>u_c = √(u_Rw² + u_cal² [+ u_bias²]); U = k·u_c (k = 2 ≈ 95 %). Усі складові — відносні, %.</summary>
    public static UncertaintyBudget Compute(double uRwPct, double? uCalPct, double? uBiasPct, double k = 2.0)
    {
        if (uRwPct < 0) throw new ArgumentException("u_Rw не може бути від'ємною", nameof(uRwPct));
        var sum = uRwPct * uRwPct + (uCalPct ?? 0) * (uCalPct ?? 0) + (uBiasPct ?? 0) * (uBiasPct ?? 0);
        var uc = Math.Sqrt(sum);
        return new UncertaintyBudget
        {
            URwPct = Math.Round(uRwPct, 2), UCalPct = uCalPct.HasValue ? Math.Round(uCalPct.Value, 2) : null, UBiasPct = uBiasPct.HasValue ? Math.Round(uBiasPct.Value, 2) : null,
            UcPct = Math.Round(uc, 2), K = k, UPct = Math.Round(k * uc, 1)
        };
    }

    /// <summary>Стандартна невизначеність калібратора: розширена U сертифіката, поділена на його k.</summary>
    public static double CalibratorStandard(double expandedPct, double k) => k <= 0 ? throw new ArgumentException("k має бути > 0", nameof(k)) : expandedPct / k;

    /// <summary>RMS зміщень (наприклад, % відхилень ЗОЯ): √(Σb²/n).</summary>
    public static double? Rms(IEnumerable<double> biases)
    {
        var list = biases.ToList();
        return list.Count == 0 ? null : Math.Sqrt(list.Sum(b => b * b) / list.Count);
    }
}

// ------------------------------------------------------------------ ЗОЯ (FR-TL-003)
public static class EqaEvaluations
{
    public const string Satisfactory = "SATISFACTORY", Questionable = "QUESTIONABLE", Unsatisfactory = "UNSATISFACTORY", Pending = "PENDING";
    public static readonly string[] All = { Satisfactory, Questionable, Unsatisfactory, Pending };
    public static string Label(string s) => s switch
    {
        Satisfactory => "Задовільно", Questionable => "Сумнівно", Unsatisfactory => "Незадовільно", Pending => "Очікує звіту провайдера", _ => s
    };
}

public sealed class EqaEvaluationInput
{
    public double? Measured { get; init; }
    public double? AssignedValue { get; init; }
    public double? SigmaPt { get; init; }
    public double? LowerLimit { get; init; }
    public double? UpperLimit { get; init; }
    public double? PeerMean { get; init; }
    public double? PeerSd { get; init; }
    public double? TeaPct { get; init; }
    /// <summary>Власна оцінка провайдера (SATISFACTORY | QUESTIONABLE | UNSATISFACTORY) — має пріоритет.</summary>
    public string? ProviderEvaluation { get; init; }
}

public sealed class EqaEvaluationResult
{
    public double? ZScore { get; init; }
    public double? Sdi { get; init; }
    public double? DeviationPct { get; init; }
    /// <summary>|% відхилення| ≤ TEa; null — TEa не задано.</summary>
    public bool? WithinTea { get; init; }
    public string Evaluation { get; init; } = EqaEvaluations.Pending;
    /// <summary>Хто визначив оцінку: PROVIDER | Z_SCORE | LIMITS | NONE.</summary>
    public string Basis { get; init; } = "NONE";
}

public static class EqaEvaluator
{
    /// <summary>
    /// z = (x − X)/σpt (|z| ≤ 2 — задовільно, 2 &lt; |z| &lt; 3 — сумнівно, |z| ≥ 3 — незадовільно); SDI = (x − mean_peer)/SD_peer;
    /// % = (x − X)/X·100 проти TEa. Оцінка провайдера має пріоритет; без σpt — межі прийнятності; без звіту — PENDING.
    /// </summary>
    public static EqaEvaluationResult Evaluate(EqaEvaluationInput i)
    {
        double? z = null, sdi = null, dev = null;
        if (i.Measured is { } x)
        {
            if (i.AssignedValue is { } av && i.SigmaPt is > 0) z = Math.Round((x - av) / i.SigmaPt.Value, 2);
            if (i.PeerMean is { } pm && i.PeerSd is > 0) sdi = Math.Round((x - pm) / i.PeerSd.Value, 2);
            if (i.AssignedValue is { } a2 && Math.Abs(a2) > 1e-12) dev = Math.Round((x - a2) / Math.Abs(a2) * 100, 2);
        }
        bool? withinTea = dev.HasValue && i.TeaPct is > 0 ? Math.Abs(dev.Value) <= i.TeaPct.Value : null;

        var provider = i.ProviderEvaluation?.Trim().ToUpperInvariant();
        if (!string.IsNullOrEmpty(provider) && provider != EqaEvaluations.Pending && EqaEvaluations.All.Contains(provider))
            return new EqaEvaluationResult { ZScore = z, Sdi = sdi, DeviationPct = dev, WithinTea = withinTea, Evaluation = provider, Basis = "PROVIDER" };
        if (i.Measured == null) return new EqaEvaluationResult { Evaluation = EqaEvaluations.Pending };
        if (z.HasValue)
        {
            var az = Math.Abs(z.Value);
            var ev = az <= 2 ? EqaEvaluations.Satisfactory : az < 3 ? EqaEvaluations.Questionable : EqaEvaluations.Unsatisfactory;
            return new EqaEvaluationResult { ZScore = z, Sdi = sdi, DeviationPct = dev, WithinTea = withinTea, Evaluation = ev, Basis = "Z_SCORE" };
        }
        if (i.LowerLimit.HasValue || i.UpperLimit.HasValue)
        {
            var ok = (!i.LowerLimit.HasValue || i.Measured >= i.LowerLimit) && (!i.UpperLimit.HasValue || i.Measured <= i.UpperLimit);
            return new EqaEvaluationResult { ZScore = z, Sdi = sdi, DeviationPct = dev, WithinTea = withinTea, Evaluation = ok ? EqaEvaluations.Satisfactory : EqaEvaluations.Unsatisfactory, Basis = "LIMITS" };
        }
        return new EqaEvaluationResult { ZScore = z, Sdi = sdi, DeviationPct = dev, WithinTea = withinTea, Evaluation = EqaEvaluations.Pending };
    }

    /// <summary>
    /// Тренд за раундами (хронологічно, останній — поточний): два сумнівні результати поспіль
    /// або 2 з 3 останніх раундів за |z| &gt; 2 з одного боку — попередження «систематичний зсув».
    /// </summary>
    public static string? Trend(IReadOnlyList<(double? Z, string Evaluation)> rounds)
    {
        if (rounds.Count >= 2 && rounds[^1].Evaluation == EqaEvaluations.Questionable && rounds[^2].Evaluation == EqaEvaluations.Questionable)
            return "Систематичний зсув: два сумнівні результати поспіль";
        var last3 = rounds.Skip(Math.Max(0, rounds.Count - 3)).Where(r => r.Z.HasValue).Select(r => r.Z!.Value).ToList();
        if (last3.Count(z => z > 2) >= 2 || last3.Count(z => z < -2) >= 2)
            return "Систематичний зсув: 2 з 3 останніх раундів за ±2 z з одного боку";
        return null;
    }
}

// ------------------------------------------------------------------ Зіставність (FR-TL-006)
public sealed class BlandAltmanResult
{
    public int N { get; init; }
    public double MeanDiff { get; init; }
    public double SdDiff { get; init; }
    public double LowerLoa { get; init; }
    public double UpperLoa { get; init; }
    public double MeanDiffPct { get; init; }
}

public static class Comparability
{
    /// <summary>Різниці d = y − x; межі узгодженості mean_d ± 1,96·SD_d; середній % різниці відносно x.</summary>
    public static BlandAltmanResult BlandAltman(IReadOnlyList<(double X, double Y)> pairs)
    {
        if (pairs.Count == 0) return new BlandAltmanResult();
        var d = pairs.Select(p => p.Y - p.X).ToList();
        var mean = d.Average();
        var sd = d.Count > 1 ? Math.Sqrt(d.Sum(v => (v - mean) * (v - mean)) / (d.Count - 1)) : 0;
        var pct = pairs.Where(p => Math.Abs(p.X) > 1e-12).Select(p => (p.Y - p.X) / Math.Abs(p.X) * 100).DefaultIfEmpty(0).Average();
        return new BlandAltmanResult
        {
            N = d.Count, MeanDiff = Math.Round(mean, 4), SdDiff = Math.Round(sd, 4),
            LowerLoa = Math.Round(mean - 1.96 * sd, 4), UpperLoa = Math.Round(mean + 1.96 * sd, 4), MeanDiffPct = Math.Round(pct, 2)
        };
    }

    public static double? DiffPct(double reference, double value) => Math.Abs(reference) < 1e-12 ? null : Math.Round((value - reference) / Math.Abs(reference) * 100, 2);
}

// ------------------------------------------------------------------ Пассінг-Баблок (FR-TL-006, n ≥ 20)
public sealed class PassingBablokResult
{
    public int N { get; init; }
    public double Slope { get; init; }
    public double SlopeLow { get; init; }
    public double SlopeHigh { get; init; }
    public double Intercept { get; init; }
    public double InterceptLow { get; init; }
    public double InterceptHigh { get; init; }
}

public static class PassingBablok
{
    /// <summary>Регресія Пассінга-Баблока (1983) з 95 % ДІ нахилу й перетину; null — менше 3 пар або немає нахилів.</summary>
    public static PassingBablokResult? Compute(IReadOnlyList<(double X, double Y)> pairs)
    {
        var n = pairs.Count;
        if (n < 3) return null;
        var s = new List<double>();
        for (var i = 0; i < n; i++)
            for (var j = i + 1; j < n; j++)
            {
                var dx = pairs[j].X - pairs[i].X;
                var dy = pairs[j].Y - pairs[i].Y;
                if (Math.Abs(dx) < 1e-12) continue; // однакові x (вертикальний нахил) — пара не враховується
                var slope = dy / dx;
                if (Math.Abs(slope + 1) < 1e-12) continue;
                s.Add(slope);
            }
        if (s.Count == 0) return null;
        s.Sort();
        var nn = s.Count;
        var k = s.Count(v => v < -1);
        double At(int oneBased) => s[Math.Clamp(oneBased - 1, 0, nn - 1)];
        var b = nn % 2 == 1 ? At((nn + 1) / 2 + k) : 0.5 * (At(nn / 2 + k) + At(nn / 2 + 1 + k));
        var c = 1.96 * Math.Sqrt(n * (n - 1.0) * (2 * n + 5) / 18.0);
        var m1 = (int)Math.Round((nn - c) / 2);
        var m2 = nn - m1 + 1;
        var bLow = At(m1 + k);
        var bHigh = At(m2 + k);
        static double Median(IEnumerable<double> v) { var l = v.OrderBy(x => x).ToList(); var m = l.Count / 2; return l.Count % 2 == 1 ? l[m] : 0.5 * (l[m - 1] + l[m]); }
        var a = Median(pairs.Select(p => p.Y - b * p.X));
        var aLow = Median(pairs.Select(p => p.Y - bHigh * p.X));
        var aHigh = Median(pairs.Select(p => p.Y - bLow * p.X));
        return new PassingBablokResult
        {
            N = n, Slope = Math.Round(b, 4), SlopeLow = Math.Round(bLow, 4), SlopeHigh = Math.Round(bHigh, 4),
            Intercept = Math.Round(a, 4), InterceptLow = Math.Round(aLow, 4), InterceptHigh = Math.Round(aHigh, 4)
        };
    }
}

// ------------------------------------------------------------------ R-карти (FR-TND-031)
public sealed class RangeChartPoint
{
    public int Index { get; init; }
    public double Range { get; init; }
    public bool OutOfControl { get; init; }
}

public sealed class RangeChartResult
{
    /// <summary>Розмір підгрупи: 1 — карта ковзних розмахів MR (|x_i − x_{i−1}|), 2…10 — R-карта.</summary>
    public int SubgroupSize { get; init; }
    public double D3 { get; init; }
    public double D4 { get; init; }
    public double RBar { get; init; }
    public double Ucl { get; init; }
    public double Lcl { get; init; }
    public List<RangeChartPoint> Points { get; init; } = new();
}

public static class RangeChart
{
    /// <summary>Коефіцієнти D3 і D4 для підгруп n = 2…10 (стандартні таблиці SPC).</summary>
    private static readonly Dictionary<int, (double D3, double D4)> Factors = new()
    {
        [2] = (0, 3.267), [3] = (0, 2.574), [4] = (0, 2.282), [5] = (0, 2.114), [6] = (0, 2.004),
        [7] = (0.076, 1.924), [8] = (0.136, 1.864), [9] = (0.184, 1.816), [10] = (0.223, 1.777)
    };

    public static (double D3, double D4) FactorsFor(int n) => n <= 1 ? Factors[2] : Factors.TryGetValue(n, out var f) ? f : throw new ArgumentException("Розмір підгрупи — від 1 до 10", nameof(n));

    /// <summary>
    /// n = 1 → MR-карта за послідовними вимірюваннями (розмах двох сусідніх, D3/D4 для n = 2);
    /// n ≥ 2 → R-карта за послідовними підгрупами по n вимірювань. UCL = D4·R̄, LCL = D3·R̄.
    /// </summary>
    public static RangeChartResult Compute(IReadOnlyList<double> values, int subgroupSize)
    {
        var ranges = new List<double>();
        if (subgroupSize <= 1) for (var i = 1; i < values.Count; i++) ranges.Add(Math.Abs(values[i] - values[i - 1]));
        else for (var i = 0; i + subgroupSize <= values.Count; i += subgroupSize) { var g = values.Skip(i).Take(subgroupSize).ToList(); ranges.Add(g.Max() - g.Min()); }
        var (d3, d4) = FactorsFor(subgroupSize);
        var rbar = ranges.Count == 0 ? 0 : ranges.Average();
        var ucl = d4 * rbar;
        var lcl = d3 * rbar;
        return new RangeChartResult
        {
            SubgroupSize = Math.Max(1, subgroupSize), D3 = d3, D4 = d4, RBar = Math.Round(rbar, 4), Ucl = Math.Round(ucl, 4), Lcl = Math.Round(lcl, 4),
            Points = ranges.Select((r, i) => new RangeChartPoint { Index = i, Range = Math.Round(r, 4), OutOfControl = r > ucl + 1e-12 || r < lcl - 1e-12 }).ToList()
        };
    }
}
