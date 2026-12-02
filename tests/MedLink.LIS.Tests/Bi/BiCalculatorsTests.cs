// Розрахунки BI-аналітики: TAT за етапами, правило першого ізоляту, кумулятивна антибіотикограма, собівартість і невраховані втрати, кластери резистентних ізолятів.
using MedLink.LIS.Api.Services.Bi;
using MedLink.LIS.Core.Clinical;
using Xunit;

namespace MedLink.LIS.Tests.Bi;

public class BiCalculatorsTests
{
    private static readonly DateTime T0 = new(2026, 11, 1, 8, 0, 0, DateTimeKind.Utc);

    private static TatBreakdown Tat(int collected, int received, int resulted, int verified, int? released = null) => TatCalculator.Compute(new TatTimestamps
    {
        OrderedAt = T0, CollectedAt = T0.AddMinutes(collected), ReceivedAt = T0.AddMinutes(received), ResultedAt = T0.AddMinutes(resulted),
        VerifiedAt = T0.AddMinutes(verified), ReleasedAt = released.HasValue ? T0.AddMinutes(released.Value) : null
    });

    [Fact]
    public void Tat_stages_median_and_in_norm_share()
    {
        var items = new[] { Tat(10, 20, 50, 55, 60), Tat(5, 25, 45, 50), Tat(15, 45, 95, 110, 120) };
        var stages = KpiMath.Stages(items);

        Assert.Equal(TatCalculator.StageNames, stages.Select(s => s.Stage).ToArray());
        Assert.Equal(10, stages[0].MedianMin);
        Assert.Equal(20, stages[1].MedianMin);
        Assert.Equal(30, stages[2].MedianMin);
        Assert.Equal(5, stages[3].MedianMin);
        Assert.Equal(2, stages[4].N); // етап видачі є лише у двох замовлень

        Assert.Equal(66.7, KpiMath.InNormPct(items.Select(i => i.TotalMinutes), 60));
        Assert.Null(KpiMath.InNormPct(new double?[] { null }, 45));
        Assert.Null(KpiMath.Pct(0, 0));
    }

    private sealed record Iso(string Id, string Patient, string Species, DateTime At);

    [Fact]
    public void First_isolate_rule_keeps_one_isolate_per_patient_and_species()
    {
        var list = new[]
        {
            new Iso("c", "P1", "ECOL", T0.AddDays(5)), new Iso("a", "P1", "ECOL", T0.AddDays(1)), new Iso("b", "P1", "KPNE", T0.AddDays(2)),
            new Iso("d", "P2", "ECOL", T0.AddDays(3)), new Iso("e", "P2", "ECOL", T0.AddDays(3))
        };
        var first = FirstIsolateRule.Select(list, i => i.Patient, i => i.Species, i => i.At, i => i.Id);

        Assert.Equal(new[] { "a", "b", "d" }, first.Select(i => i.Id).OrderBy(x => x).ToArray());
    }

    [Fact]
    public void Antibiogram_cells_count_percent_susceptible_and_mark_low_n()
    {
        var results = Enumerable.Range(0, 30).Select(i => new AntibiogramResult("ECOL", "CIP", i < 20 ? "S" : i < 23 ? "I" : "R"))
            .Concat(new[] { new AntibiogramResult("ECOL", "MEM", "S"), new AntibiogramResult("ECOL", "MEM", "R"), new AntibiogramResult("ECOL", "MEM", "NT") })
            .ToList();
        var cells = AntibiogramCalculator.Cells(results);

        var cip = cells.Single(c => c.AntibioticCode == "CIP");
        Assert.Equal(30, cip.N);
        Assert.Equal(66.7, cip.SPct);
        Assert.Equal(10, cip.IPct);
        Assert.Equal(23.3, cip.RPct);
        Assert.False(cip.LowN);

        var mem = cells.Single(c => c.AntibioticCode == "MEM");
        Assert.Equal(2, mem.N); // результати без категорії S/I/R не враховуються
        Assert.Equal(50, mem.SPct);
        Assert.True(mem.LowN);
    }

    [Fact]
    public void Test_cost_includes_reruns_qc_and_calibration()
    {
        var norms = new[]
        {
            new CostNormLine("R", "REAGENT", 1, 2m), new CostNormLine("Q", TestCostCalculator.Control, 0.5m, 10m), new CostNormLine("C", TestCostCalculator.Calibrator, 1, 20m)
        };
        var v = new TestVolume(PatientTests: 100, Reruns: 5, QcRuns: 10, Calibrations: 2);
        var cost = TestCostCalculator.Compute(norms, v, resourcePerTest: 3m);

        Assert.Equal(2m, cost.ReagentPerTest);
        Assert.Equal(5m, cost.ControlPerRun);
        Assert.Equal(20m, cost.CalibratorPerRun);
        Assert.Equal(5m, cost.RerunPct);
        Assert.Equal(1.14m, cost.QcSharePerTest); // (10×(2+5) + 2×(2+20)) / 100
        Assert.Equal(6.39m, cost.CostPerTest);    // (2+3)×1.05 + 1.14

        Assert.Equal(117m, TestCostCalculator.NormativeQty(norms[0], v));
        Assert.Equal(5m, TestCostCalculator.NormativeQty(norms[1], v));
        Assert.Equal(2m, TestCostCalculator.NormativeQty(norms[2], v));
        Assert.Equal(2m, TestCostCalculator.Compute(norms, new TestVolume(0, 0, 0, 0)).CostPerTest);
    }

    [Fact]
    public void Unaccounted_loss_is_actual_minus_normative_write_off()
    {
        var items = new[] { new ItemVariance("R", 100, 105, 2m), new ItemVariance("Q", 10, 9, 10m) };

        Assert.Equal(5m, items[0].DeltaPct);
        Assert.Equal(10m, items[0].DeltaValue);
        Assert.Equal(0m, ConsumptionVariance.UnaccountedLoss(items));
        Assert.Equal(10m, ConsumptionVariance.UnaccountedLoss(items.Take(1)));
        Assert.Null(new ItemVariance("Z", 0, 3, 1m).DeltaPct);
    }

    private static EpiIsolate E(string id, string patient, int day, string phenotype = "CRE", string ward = "ВАІТ", string org = "KPNE") =>
        new(id, patient, org, "Klebsiella pneumoniae", phenotype, ward, T0.AddDays(day));

    private static readonly EpiRule[] Rules = { new("CRE", 3, 14), new("MRSA", 3, 14) };

    [Fact]
    public void Cluster_needs_n_patients_in_same_ward_within_window()
    {
        var isolates = new[]
        {
            E("1", "P1", 0), E("2", "P2", 5), E("3", "P3", 13), E("4", "P1", 6),
            E("5", "P4", 1, ward: "Хірургія"), E("6", "P5", 2, ward: "Хірургія"),
            E("7", "P6", 0, phenotype: "ESBL"), E("8", "P7", 1, phenotype: "ESBL"), E("9", "P8", 2, phenotype: "ESBL"),
            E("10", "P9", 40), E("11", "P10", 50), E("12", "P11", 60)
        };
        var c = Assert.Single(EpiClusterDetector.Detect(isolates, Rules));

        Assert.Equal("ВАІТ", c.Ward);
        Assert.Equal(new[] { "1", "2", "3" }, c.IsolateIds);
        Assert.Equal(3, c.Patients); // повторний ізолят пацієнта P1 не рахується
    }

    [Fact]
    public void Reconcile_does_not_duplicate_and_extends_open_signal()
    {
        var clusters = EpiClusterDetector.Detect(new[] { E("1", "P1", 0), E("2", "P2", 3), E("3", "P3", 6), E("4", "P4", 8) }, Rules);
        Assert.Single(clusters);

        Assert.Null(Assert.Single(EpiClusterDetector.Reconcile(clusters, Array.Empty<EpiExistingSignal>())).MergeIntoSignalId);

        var same = new EpiExistingSignal("S1", "CRE", "KPNE", "ВАІТ", true, new[] { "1", "2", "3", "4" });
        Assert.Empty(EpiClusterDetector.Reconcile(clusters, new[] { same }));
        Assert.Empty(EpiClusterDetector.Reconcile(clusters, new[] { same with { Open = false } })); // закритий сигнал не відкривається вдруге

        var partial = new EpiExistingSignal("S2", "CRE", "KPNE", "ВАІТ", true, new[] { "1", "2", "3" });
        var merge = Assert.Single(EpiClusterDetector.Reconcile(clusters, new[] { partial }));
        Assert.Equal("S2", merge.MergeIntoSignalId);
        Assert.Equal(new[] { "4" }, merge.NewIsolateIds);
    }
}
