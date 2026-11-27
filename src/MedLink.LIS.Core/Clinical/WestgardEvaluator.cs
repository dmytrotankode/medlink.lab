// =============================================================================
// MedLink LIS 4.0 — правила Вестгарда для карт Леві-Дженнінгса
// =============================================================================
namespace MedLink.LIS.Core.Clinical;

public static class WestgardRules
{
    public const string R12s = "1_2s";
    public const string R13s = "1_3s";
    public const string R22s = "2_2s";
    public const string R4s = "R_4s";
    public const string R41s = "4_1s";
    public const string R10x = "10_x";

    // FR-QC-014: додаткові правила (за замовчуванням не активні — додаються до activeRules[] матеріалу)
    public const string R2of32s = "2of3_2s";
    public const string R31s = "3_1s";
    public const string R7T = "7_T";
    public const string R8x = "8_x";
    public const string R12x = "12_x";
    /// <summary>Міжрівнева оцінка в одній серії: два рівні одночасно за ±2SD з одного боку.</summary>
    public const string R22sAcross = "2_2s_L";
    /// <summary>Міжрівнева оцінка в одній серії: один рівень &gt; +2SD, інший &lt; −2SD.</summary>
    public const string R4sAcross = "R_4s_L";

    /// <summary>Класичний набір (типовий activeRules[] матеріалу, FR-QC-002).</summary>
    public static readonly string[] Default = { R12s, R13s, R22s, R4s, R41s, R10x };
    /// <summary>Усі правила, які підтримує оцінювач.</summary>
    public static readonly string[] All = { R12s, R13s, R22s, R4s, R41s, R10x, R2of32s, R31s, R7T, R8x, R12x, R22sAcross, R4sAcross };
    public static readonly string[] AcrossLevels = { R22sAcross, R4sAcross };

    public static readonly string[] RejectionRules = { R13s, R22s, R4s, R41s, R10x, R2of32s, R31s, R8x, R12x, R22sAcross, R4sAcross };
    public static bool IsRejection(string rule) => RejectionRules.Contains(rule);
    /// <summary>Правила-попередження (не блокують): 1_2s і тренд 7_T.</summary>
    public static bool IsWarningRule(string rule) => rule is R12s or R7T;
}

public sealed class WestgardResult
{
    public double ZScore { get; init; }
    public List<string> ViolatedRules { get; init; } = new();
    public bool IsWarning { get; init; }
    public bool IsRejection { get; init; }
    /// <summary>OK | WARNING | REJECTION</summary>
    public string Status => IsRejection ? "REJECTION" : IsWarning ? "WARNING" : "OK";
}

public static class WestgardEvaluator
{
    /// <summary>
    /// Оцінює останню точку серії. <paramref name="series"/> — хронологічно впорядковані значення
    /// одного матеріалу+тесту (вікно до 10 точок), останній елемент — поточний результат.
    /// z = (x − mean) / sd.
    /// </summary>
    public static WestgardResult Evaluate(IReadOnlyList<double> series, double mean, double sd)
    {
        if (series == null || series.Count == 0) throw new ArgumentException("Серія порожня", nameof(series));
        if (sd <= 0) throw new ArgumentException("SD має бути > 0", nameof(sd));

        var z = series.Select(v => (v - mean) / sd).ToList();
        var window = z.Count > 10 ? z.Skip(z.Count - 10).ToList() : z;
        var cur = window[^1];
        var rules = new List<string>();

        if (Math.Abs(cur) > 2) rules.Add(WestgardRules.R12s);
        if (Math.Abs(cur) > 3) rules.Add(WestgardRules.R13s);

        if (window.Count >= 2)
        {
            var prev = window[^2];
            if ((cur > 2 && prev > 2) || (cur < -2 && prev < -2)) rules.Add(WestgardRules.R22s);
            if (Math.Abs(cur - prev) > 4) rules.Add(WestgardRules.R4s);
        }
        if (window.Count >= 4)
        {
            var last4 = window.Skip(window.Count - 4).ToList();
            if (last4.All(v => v > 1) || last4.All(v => v < -1)) rules.Add(WestgardRules.R41s);
        }
        if (window.Count >= 10)
        {
            var last10 = window.Skip(window.Count - 10).ToList();
            if (last10.All(v => v > 0) || last10.All(v => v < 0)) rules.Add(WestgardRules.R10x);
        }

        var rejection = rules.Any(WestgardRules.IsRejection);
        return new WestgardResult
        {
            ZScore = Math.Round(cur, 3),
            ViolatedRules = rules,
            IsWarning = rules.Contains(WestgardRules.R12s) && !rejection,
            IsRejection = rejection
        };
    }

    /// <summary>
    /// FR-QC-014: оцінка останньої точки з урахуванням активного набору правил матеріалу (activeRules[]).
    /// Вікно — до 12 точок; поза активним набором правила не повідомляються. null/порожній набір — класичні 6 правил.
    /// Попередження — 1_2s або 7_T без бракування.
    /// </summary>
    public static WestgardResult EvaluateActive(IReadOnlyList<double> series, double mean, double sd, IEnumerable<string>? activeRules)
    {
        if (series == null || series.Count == 0) throw new ArgumentException("Серія порожня", nameof(series));
        if (sd <= 0) throw new ArgumentException("SD має бути > 0", nameof(sd));
        var active = new HashSet<string>(activeRules?.Where(r => !string.IsNullOrWhiteSpace(r)) is { } a && a.Any() ? a : WestgardRules.Default);

        var z = series.Select(v => (v - mean) / sd).ToList();
        var window = z.Count > 12 ? z.Skip(z.Count - 12).ToList() : z;
        var cur = window[^1];
        var rules = new List<string>();
        void Add(string rule) { if (active.Contains(rule) && !rules.Contains(rule)) rules.Add(rule); }
        List<double> Last(int n) => window.Skip(Math.Max(0, window.Count - n)).ToList();

        if (Math.Abs(cur) > 2) Add(WestgardRules.R12s);
        if (Math.Abs(cur) > 3) Add(WestgardRules.R13s);
        if (window.Count >= 2)
        {
            var prev = window[^2];
            if ((cur > 2 && prev > 2) || (cur < -2 && prev < -2)) Add(WestgardRules.R22s);
            if (Math.Abs(cur - prev) > 4) Add(WestgardRules.R4s);
        }
        if (window.Count >= 3)
        {
            // 2 з 3 останніх за ±2SD з одного боку, поточна точка — одна з них
            var l3 = Last(3);
            if ((cur > 2 && l3.Count(v => v > 2) >= 2) || (cur < -2 && l3.Count(v => v < -2) >= 2)) Add(WestgardRules.R2of32s);
            if (l3.All(v => v > 1) || l3.All(v => v < -1)) Add(WestgardRules.R31s);
        }
        if (window.Count >= 4)
        {
            var l4 = Last(4);
            if (l4.All(v => v > 1) || l4.All(v => v < -1)) Add(WestgardRules.R41s);
        }
        if (window.Count >= 7)
        {
            // 7_T: 7 точок поспіль монотонно зростають або спадають (6 однонаправлених різниць)
            var l7 = Last(7);
            var diffs = l7.Zip(l7.Skip(1), (p, c) => c - p).ToList();
            if (diffs.All(d => d > 0) || diffs.All(d => d < 0)) Add(WestgardRules.R7T);
        }
        foreach (var (n, rule) in new[] { (8, WestgardRules.R8x), (10, WestgardRules.R10x), (12, WestgardRules.R12x) })
        {
            if (window.Count < n) continue;
            var ln = Last(n);
            if (ln.All(v => v > 0) || ln.All(v => v < 0)) Add(rule);
        }

        var rejection = rules.Any(WestgardRules.IsRejection);
        return new WestgardResult
        {
            ZScore = Math.Round(cur, 3),
            ViolatedRules = rules,
            IsWarning = !rejection && rules.Any(WestgardRules.IsWarningRule),
            IsRejection = rejection
        };
    }

    /// <summary>
    /// FR-QC-014, міжрівнева оцінка: z поточної точки й z інших рівнів того самого показника в тій самій серії.
    /// 2_2s_L — поточний і хоча б один інший рівень за ±2SD з одного боку; R_4s_L — поточний і інший рівень за ±2SD з різних боків.
    /// </summary>
    public static List<string> EvaluateAcrossLevels(double currentZ, IEnumerable<double> otherLevelsZ, IEnumerable<string>? activeRules)
    {
        var active = new HashSet<string>(activeRules ?? Array.Empty<string>());
        var rules = new List<string>();
        var others = otherLevelsZ.ToList();
        if (active.Contains(WestgardRules.R22sAcross) && others.Any(o => (currentZ > 2 && o > 2) || (currentZ < -2 && o < -2))) rules.Add(WestgardRules.R22sAcross);
        if (active.Contains(WestgardRules.R4sAcross) && others.Any(o => (currentZ > 2 && o < -2) || (currentZ < -2 && o > 2))) rules.Add(WestgardRules.R4sAcross);
        return rules;
    }

    /// <summary>Пояснення правила українською (для протоколу розблокування).</summary>
    public static string Describe(string rule) => rule switch
    {
        WestgardRules.R12s => "1(2s): одне значення за межами ±2SD — попередження",
        WestgardRules.R13s => "1(3s): одне значення за межами ±3SD — випадкова помилка",
        WestgardRules.R22s => "2(2s): два поспіль значення за межами ±2SD з одного боку — систематична помилка",
        WestgardRules.R4s => "R(4s): різниця двох поспіль значень перевищує 4SD — випадкова помилка",
        WestgardRules.R41s => "4(1s): чотири поспіль значення за межами ±1SD з одного боку — зсув",
        WestgardRules.R10x => "10(x): десять поспіль значень по один бік від середнього — зсув середнього",
        WestgardRules.R2of32s => "2 з 3 (2s): два з трьох останніх значень за ±2SD з одного боку — систематична помилка",
        WestgardRules.R31s => "3(1s): три поспіль значення за ±1SD з одного боку — зсув",
        WestgardRules.R7T => "7(T): сім поспіль значень монотонно зростають або спадають — тренд (попередження)",
        WestgardRules.R8x => "8(x): вісім поспіль значень по один бік від середнього — зсув середнього",
        WestgardRules.R12x => "12(x): дванадцять поспіль значень по один бік від середнього — зсув середнього",
        WestgardRules.R22sAcross => "2(2s) між рівнями: два рівні контролю в одній серії за ±2SD з одного боку — систематична помилка",
        WestgardRules.R4sAcross => "R(4s) між рівнями: один рівень > +2SD, інший < −2SD в одній серії — випадкова помилка",
        _ => rule
    };
}
