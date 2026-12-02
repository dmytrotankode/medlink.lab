// Чисті розрахунки BI-аналітики лабораторії: TAT за етапами, правило першого ізоляту (CLSI M39), кумулятивна антибіотикограма,
// собівартість тесту з нормами витрат і контролем/калібруванням, фактичне списання проти нормативного, кластери резистентних ізолятів.
using MedLink.LIS.Core.Clinical;

namespace MedLink.LIS.Api.Services.Bi;

public sealed record StageStat(string Stage, double? MedianMin, double? P90Min, int N);

public static class KpiMath
{
    public static double? Median(IEnumerable<double> values) => Round(TatCalculator.Median(values));
    public static double? P90(IEnumerable<double> values) => Round(TatCalculator.P90(values));
    public static double? Pct(int part, int total) => total == 0 ? null : Math.Round(100.0 * part / total, 1);
    public static double? Round(double? v) => v.HasValue ? Math.Round(v.Value, 1) : null;

    /// <summary>Медіана і P90 кожного етапу TAT за набором замовлень (етапи без обох міток не враховуються).</summary>
    public static List<StageStat> Stages(IEnumerable<TatBreakdown> items)
    {
        var list = items.ToList();
        return TatCalculator.StageNames.Select(name =>
        {
            var vals = list.Select(b => b.Stages.FirstOrDefault(s => s.Name == name)?.Minutes).Where(m => m.HasValue).Select(m => m!.Value).ToList();
            return new StageStat(name, Median(vals), P90(vals), vals.Count);
        }).ToList();
    }

    /// <summary>Частка завершених замовлень, виконаних не довше нормативу (хв); null — завершених немає.</summary>
    public static double? InNormPct(IEnumerable<double?> totalMinutes, double normMinutes)
    {
        var done = totalMinutes.Where(t => t.HasValue).Select(t => t!.Value).ToList();
        return Pct(done.Count(t => t <= normMinutes), done.Count);
    }
}

public sealed record AntibiogramResult(string OrganismCode, string AntibioticCode, string Interpretation);

public sealed record AntibiogramCell(string OrganismCode, string AntibioticCode, int N, int S, int I, int R, double SPct, double IPct, double RPct, bool LowN);

public static class FirstIsolateRule
{
    /// <summary>
    /// CLSI M39: від кожного пацієнта враховується лише перший ізолят кожного виду за період аналізу — незалежно від локусу й профілю
    /// чутливості. Порядок — за часом взяття зразка, далі за ідентифікатором (детерміновано).
    /// </summary>
    public static List<T> Select<T>(IEnumerable<T> isolates, Func<T, string> patient, Func<T, string> species, Func<T, DateTime> at, Func<T, string> id) =>
        isolates.OrderBy(at).ThenBy(id, StringComparer.Ordinal).GroupBy(i => (patient(i), species(i))).Select(g => g.First()).ToList();
}

public static class AntibiogramCalculator
{
    public const int DefaultMinIsolates = 30;

    /// <summary>% чутливих за парою «мікроорганізм × антибіотик»: n — ізоляти з категорією S/I/R; менше minN — позначка lowN.</summary>
    public static List<AntibiogramCell> Cells(IEnumerable<AntibiogramResult> results, int minN = DefaultMinIsolates) =>
        results.Where(r => r.Interpretation is "S" or "I" or "R")
            .GroupBy(r => (r.OrganismCode, r.AntibioticCode))
            .Select(g =>
            {
                int n = g.Count(), s = g.Count(r => r.Interpretation == "S"), i = g.Count(r => r.Interpretation == "I"), rr = g.Count(r => r.Interpretation == "R");
                return new AntibiogramCell(g.Key.OrganismCode, g.Key.AntibioticCode, n, s, i, rr,
                    Math.Round(100.0 * s / n, 1), Math.Round(100.0 * i / n, 1), Math.Round(100.0 * rr / n, 1), n < minN);
            })
            .OrderBy(c => c.OrganismCode).ThenBy(c => c.AntibioticCode).ToList();
}

public sealed record CostNormLine(string ItemId, string Category, decimal QtyPerTest, decimal UnitValue);

public sealed record TestVolume(int PatientTests, int Reruns, int QcRuns, int Calibrations);

public sealed record TestCost(decimal ReagentPerTest, decimal ControlPerRun, decimal CalibratorPerRun, decimal RerunPct, decimal QcSharePerTest, decimal CostPerTest);

public static class TestCostCalculator
{
    public const string Control = "CONTROL", Calibrator = "CALIBRATOR";

    /// <summary>
    /// Норма з позицією-контролем — витрата на одну постановку ВКЯ, з калібратором — на одне калібрування; решта — на кожну постановку
    /// показника (пацієнтську, повторну, контрольну й калібрувальну).
    /// Собівартість = (реагенти + ресурси) × (1 + частка повторів) + (ВКЯ × (реагенти + контроль) + калібрування × (реагенти + калібратор)) / пацієнтські тести.
    /// </summary>
    public static TestCost Compute(IEnumerable<CostNormLine> norms, TestVolume v, decimal resourcePerTest = 0)
    {
        var list = norms.ToList();
        var reagent = list.Where(n => n.Category is not (Control or Calibrator)).Sum(n => n.QtyPerTest * n.UnitValue);
        var control = list.Where(n => n.Category == Control).Sum(n => n.QtyPerTest * n.UnitValue);
        var calibrator = list.Where(n => n.Category == Calibrator).Sum(n => n.QtyPerTest * n.UnitValue);
        var rerunPct = v.PatientTests == 0 ? 0m : (decimal)v.Reruns / v.PatientTests;
        var qcShare = v.PatientTests == 0 ? 0m : (v.QcRuns * (reagent + control) + v.Calibrations * (reagent + calibrator)) / v.PatientTests;
        var cost = (reagent + resourcePerTest) * (1 + rerunPct) + qcShare;
        return new TestCost(Math.Round(reagent, 4), Math.Round(control, 4), Math.Round(calibrator, 4), Math.Round(rerunPct * 100, 2), Math.Round(qcShare, 4), Math.Round(cost, 2));
    }

    /// <summary>Нормативна витрата позиції за період за обсягами виконання.</summary>
    public static decimal NormativeQty(CostNormLine n, TestVolume v) => n.Category switch
    {
        Control => n.QtyPerTest * v.QcRuns,
        Calibrator => n.QtyPerTest * v.Calibrations,
        _ => n.QtyPerTest * (v.PatientTests + v.Reruns + v.QcRuns + v.Calibrations)
    };
}

public sealed record ItemVariance(string ItemId, decimal NormativeQty, decimal ActualQty, decimal UnitValue)
{
    public decimal DeltaQty => ActualQty - NormativeQty;
    public decimal NormativeValue => Math.Round(NormativeQty * UnitValue, 2);
    public decimal ActualValue => Math.Round(ActualQty * UnitValue, 2);
    public decimal DeltaValue => Math.Round(DeltaQty * UnitValue, 2);
    public decimal? DeltaPct => NormativeQty == 0 ? null : Math.Round(DeltaQty / NormativeQty * 100, 1);
}

public static class ConsumptionVariance
{
    /// <summary>Невраховані втрати, грн: фактичне списання мінус нормативне за всіма позиціями з нормами (перевитрата додатна, економія від'ємна).</summary>
    public static decimal UnaccountedLoss(IEnumerable<ItemVariance> items) => Math.Round(items.Sum(i => i.DeltaQty * i.UnitValue), 2);
}

public sealed record EpiIsolate(string IsolateId, string PatientId, string OrganismCode, string Organism, string Phenotype, string Ward, DateTime At);

public sealed record EpiRule(string Phenotype, int MinIsolates, int WindowDays);

public sealed record EpiCluster(string Phenotype, string OrganismCode, string Organism, string Ward, DateTime WindowStart, DateTime WindowEnd, List<string> IsolateIds, int Patients);

public sealed record EpiExistingSignal(string Id, string Phenotype, string OrganismCode, string Ward, bool Open, IReadOnlyCollection<string> IsolateIds);

public sealed record EpiAction(EpiCluster Cluster, string? MergeIntoSignalId, List<string> NewIsolateIds);

public static class EpiClusterDetector
{
    /// <summary>
    /// Кластер: не менше N пацієнтів з ізолятом одного виду й одного фенотипу резистентності в одному відділенні за K днів.
    /// Від пацієнта береться перший такий ізолят; вікна не перекриваються (жадібно від найранішого ізоляту).
    /// </summary>
    public static List<EpiCluster> Detect(IEnumerable<EpiIsolate> isolates, IEnumerable<EpiRule> rules)
    {
        var byPhenotype = rules.Where(r => r.MinIsolates > 0 && r.WindowDays > 0).ToDictionary(r => r.Phenotype, StringComparer.OrdinalIgnoreCase);
        var result = new List<EpiCluster>();
        foreach (var g in isolates.Where(i => byPhenotype.ContainsKey(i.Phenotype)).GroupBy(i => (Phenotype: i.Phenotype.ToUpperInvariant(), i.OrganismCode, i.Ward)))
        {
            var rule = byPhenotype[g.Key.Phenotype];
            var seq = g.OrderBy(i => i.At).ThenBy(i => i.IsolateId, StringComparer.Ordinal).GroupBy(i => i.PatientId).Select(p => p.First())
                .OrderBy(i => i.At).ThenBy(i => i.IsolateId, StringComparer.Ordinal).ToList();
            var s = 0;
            while (s < seq.Count)
            {
                var e = s;
                while (e + 1 < seq.Count && seq[e + 1].At - seq[s].At <= TimeSpan.FromDays(rule.WindowDays)) e++;
                var count = e - s + 1;
                if (count >= rule.MinIsolates)
                {
                    var part = seq.GetRange(s, count);
                    result.Add(new EpiCluster(g.Key.Phenotype, g.Key.OrganismCode, part[0].Organism, g.Key.Ward, part[0].At, part[^1].At, part.Select(i => i.IsolateId).ToList(), count));
                    s = e + 1;
                }
                else s++;
            }
        }
        return result.OrderBy(c => c.WindowStart).ToList();
    }

    /// <summary>
    /// Без дублів: кластер, усі ізоляти якого вже є в сигналах того ж ключа, — пропускається; кластер, що перетинається з відкритим сигналом, —
    /// доповнює його новими ізолятами; інакше — новий сигнал.
    /// </summary>
    public static List<EpiAction> Reconcile(IEnumerable<EpiCluster> clusters, IEnumerable<EpiExistingSignal> existing)
    {
        var signals = existing.ToList();
        var actions = new List<EpiAction>();
        foreach (var c in clusters)
        {
            var same = signals.Where(x => string.Equals(x.Phenotype, c.Phenotype, StringComparison.OrdinalIgnoreCase) && x.OrganismCode == c.OrganismCode && x.Ward == c.Ward).ToList();
            var covered = same.SelectMany(x => x.IsolateIds).ToHashSet();
            var fresh = c.IsolateIds.Where(id => !covered.Contains(id)).ToList();
            if (fresh.Count == 0) continue;
            var open = same.FirstOrDefault(x => x.Open && x.IsolateIds.Any(c.IsolateIds.Contains));
            actions.Add(new EpiAction(c, open?.Id, fresh));
        }
        return actions;
    }
}
