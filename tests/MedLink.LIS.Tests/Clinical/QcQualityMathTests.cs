// FR-QC-011…015, FR-TL-003, FR-TL-006: додаткові й міжрівневі правила Вестгарда, EWMA, Sigma і підказка правил,
// невизначеність ISO/TS 20914, оцінка ЗОЯ (z-score, SDI, % проти TEa, тренд), Бланд-Альтман, Пассінг-Баблок.
using MedLink.LIS.Core.Clinical;

namespace MedLink.LIS.Tests.Clinical;

public class WestgardExtendedRulesTests
{
    private const double Mean = 100, Sd = 2;
    private static double Z(double z) => Mean + z * Sd;
    private static readonly string[] All = WestgardRules.All;

    [Fact]
    public void Rule_2of3_2s_two_of_last_three_beyond_2sd_same_side()
    {
        var r = WestgardEvaluator.EvaluateActive(new[] { Z(2.3), Z(0.5), Z(2.2) }, Mean, Sd, All);
        Assert.Contains("2of3_2s", r.ViolatedRules);
        Assert.DoesNotContain("2_2s", r.ViolatedRules); // не поспіль
        Assert.True(r.IsRejection);
        Assert.DoesNotContain("2of3_2s", WestgardEvaluator.EvaluateActive(new[] { Z(-2.3), Z(0.5), Z(2.2) }, Mean, Sd, All).ViolatedRules);
    }

    [Fact]
    public void Rule_3_1s_three_consecutive_beyond_1sd()
    {
        var r = WestgardEvaluator.EvaluateActive(new[] { Z(0), Z(1.2), Z(1.4), Z(1.1) }, Mean, Sd, All);
        Assert.Contains("3_1s", r.ViolatedRules);
        Assert.DoesNotContain("4_1s", r.ViolatedRules);
        Assert.True(r.IsRejection);
    }

    [Fact]
    public void Rule_7_T_monotonic_trend_is_warning()
    {
        var series = new[] { -1.2, -0.9, -0.5, -0.2, 0.1, 0.4, 0.8 }.Select(Z).ToArray();
        var r = WestgardEvaluator.EvaluateActive(series, Mean, Sd, All);
        Assert.Contains("7_T", r.ViolatedRules);
        Assert.False(r.IsRejection);
        Assert.True(r.IsWarning);
        Assert.Equal("WARNING", r.Status);
        // шість точок тренду — не 7_T
        Assert.DoesNotContain("7_T", WestgardEvaluator.EvaluateActive(series.Skip(1).ToArray(), Mean, Sd, All).ViolatedRules);
    }

    [Fact]
    public void Rules_8_x_and_12_x_same_side_of_mean()
    {
        var eight = Enumerable.Range(0, 8).Select(i => Z(0.3 + (i % 2) * 0.2)).ToArray();
        var r8 = WestgardEvaluator.EvaluateActive(eight, Mean, Sd, All);
        Assert.Contains("8_x", r8.ViolatedRules);
        Assert.DoesNotContain("10_x", r8.ViolatedRules);
        var twelve = Enumerable.Range(0, 12).Select(i => Z(-0.3 - (i % 2) * 0.2)).ToArray();
        var r12 = WestgardEvaluator.EvaluateActive(twelve, Mean, Sd, All);
        Assert.Contains("12_x", r12.ViolatedRules);
        Assert.Contains("10_x", r12.ViolatedRules);
        Assert.DoesNotContain("12_x", WestgardEvaluator.EvaluateActive(twelve.Take(11).ToArray(), Mean, Sd, All).ViolatedRules);
    }

    [Fact]
    public void Inactive_rules_are_not_reported_and_default_set_is_classic()
    {
        var series = Enumerable.Range(0, 8).Select(i => Z(0.3)).ToArray();
        Assert.Empty(WestgardEvaluator.EvaluateActive(series, Mean, Sd, null).ViolatedRules); // 8_x поза класичним набором
        var onlyR13 = WestgardEvaluator.EvaluateActive(new[] { Z(0), Z(2.5), Z(2.6) }, Mean, Sd, new[] { "1_3s" });
        Assert.Empty(onlyR13.ViolatedRules); // 1_2s і 2_2s не активні
        Assert.Equal("OK", onlyR13.Status);
    }

    [Fact]
    public void Inter_level_2_2s_and_R_4s()
    {
        var active = new[] { WestgardRules.R22sAcross, WestgardRules.R4sAcross };
        Assert.Equal(new[] { "2_2s_L" }, WestgardEvaluator.EvaluateAcrossLevels(2.4, new[] { 2.2 }, active));
        Assert.Equal(new[] { "R_4s_L" }, WestgardEvaluator.EvaluateAcrossLevels(2.4, new[] { -2.1 }, active));
        Assert.Empty(WestgardEvaluator.EvaluateAcrossLevels(2.4, new[] { 1.5 }, active));
        Assert.Empty(WestgardEvaluator.EvaluateAcrossLevels(2.4, new[] { 2.2 }, WestgardRules.Default)); // не активні
        Assert.True(WestgardRules.IsRejection("2_2s_L"));
        Assert.True(WestgardRules.IsRejection("R_4s_L"));
    }
}

public class QcQualityMathTests
{
    [Fact]
    public void Ewma_detects_one_sd_shift_before_10_x()
    {
        // 10 точок навколо цілі, з 11-ї — зсув близько +1 SD
        var z = new List<double> { 0.3, -0.4, 0.2, -0.1, 0.5, -0.6, 0.1, -0.2, 0.4, -0.3, 1.2, 1.5, 0.9, 1.6, 1.4, 1.3, 1.5, 0.8, 1.1, 1.2 };
        const double mean = 100, sd = 2;
        var values = z.Select(v => mean + v * sd).ToList();
        var e = EwmaChart.Compute(values, mean, sd);
        Assert.NotNull(e.FirstSignalIndex);
        Assert.Equal(Math.Round(mean + 3 * sd * Math.Sqrt(0.2 / 1.8), 4), e.Upper);
        int? tenX = null;
        for (var i = 0; i < values.Count && tenX == null; i++)
            if (WestgardEvaluator.Evaluate(values.Take(i + 1).ToList(), mean, sd).ViolatedRules.Contains("10_x")) tenX = i;
        Assert.NotNull(tenX);
        Assert.True(e.FirstSignalIndex < tenX, $"EWMA {e.FirstSignalIndex} має спрацювати раніше 10_x {tenX}");
        Assert.True(e.FirstSignalIndex >= 10);
    }

    [Fact]
    public void Sigma_metric_class_and_rule_suggestion()
    {
        var s = SigmaMetric.Compute(teaPct: 10, biasPct: 2, cvPct: 2);
        Assert.Equal(4.0, s);
        Assert.Equal("SIGMA_4", SigmaMetric.Class(s!.Value));
        Assert.Equal(4.0, SigmaMetric.Compute(10, -2, 2)); // модуль bias
        Assert.Null(SigmaMetric.Compute(10, 2, 0));

        var hint = SigmaMetric.SuggestRules(4.5);
        Assert.Equal(new[] { "1_3s", "2_2s", "R_4s", "4_1s" }, hint.Rules);
        Assert.Equal(4, hint.MeasurementsPerRun);
        Assert.Equal(new[] { "1_3s" }, SigmaMetric.SuggestRules(6.2).Rules);
        Assert.Equal(new[] { "1_3s", "2_2s", "R_4s" }, SigmaMetric.SuggestRules(5.1).Rules);
        Assert.Equal(6, SigmaMetric.SuggestRules(3.5).MeasurementsPerRun);
        Assert.False(SigmaMetric.SuggestRules(3.5).ProposeCapa);
        Assert.True(SigmaMetric.SuggestRules(2.4).ProposeCapa);
        Assert.Equal("UNACCEPTABLE", SigmaMetric.Class(2.4));
        Assert.Equal("WORLD_CLASS", SigmaMetric.Class(6));
    }

    [Fact]
    public void Uncertainty_top_down_budget()
    {
        var b = MeasurementUncertainty.Compute(3, 1, null);
        Assert.Equal(3.16, b.UcPct);
        Assert.Equal(6.3, b.UPct);
        var noCal = MeasurementUncertainty.Compute(3, null, null);
        Assert.Equal(3.0, noCal.UcPct);
        Assert.Equal(6.0, noCal.UPct);
        Assert.Equal(1.0, MeasurementUncertainty.CalibratorStandard(2, 2));
        Assert.Equal(5.0, MeasurementUncertainty.Rms(new[] { 3.0, -4.0, 5.0, -7.0710678 })!.Value, 3);
        Assert.Equal(Math.Round(Math.Sqrt(9 + 1 + 4), 2), MeasurementUncertainty.Compute(3, 1, 2).UcPct);
    }

    [Fact]
    public void Eqa_z_score_sdi_deviation_and_priority_of_provider_evaluation()
    {
        var r = EqaEvaluator.Evaluate(new EqaEvaluationInput { Measured = 5.6, AssignedValue = 5.0, SigmaPt = 0.25, PeerMean = 5.2, PeerSd = 0.2, TeaPct = 8 });
        Assert.Equal(2.4, r.ZScore);
        Assert.Equal("QUESTIONABLE", r.Evaluation);
        Assert.Equal(2.0, r.Sdi);
        Assert.Equal(12.0, r.DeviationPct);
        Assert.False(r.WithinTea);
        Assert.Equal("UNSATISFACTORY", EqaEvaluator.Evaluate(new EqaEvaluationInput { Measured = 4.15, AssignedValue = 5.0, SigmaPt = 0.25 }).Evaluation);
        Assert.Equal("SATISFACTORY", EqaEvaluator.Evaluate(new EqaEvaluationInput { Measured = 5.1, AssignedValue = 5.0, SigmaPt = 0.25 }).Evaluation);
        // оцінка провайдера має пріоритет
        var p = EqaEvaluator.Evaluate(new EqaEvaluationInput { Measured = 5.6, AssignedValue = 5.0, SigmaPt = 0.25, ProviderEvaluation = "satisfactory" });
        Assert.Equal("SATISFACTORY", p.Evaluation);
        Assert.Equal("PROVIDER", p.Basis);
        // межі прийнятності без σpt
        Assert.Equal("UNSATISFACTORY", EqaEvaluator.Evaluate(new EqaEvaluationInput { Measured = 6.0, AssignedValue = 5.0, LowerLimit = 4.5, UpperLimit = 5.5 }).Evaluation);
        // без звіту провайдера — «очікує»
        Assert.Equal("PENDING", EqaEvaluator.Evaluate(new EqaEvaluationInput { Measured = 5.6 }).Evaluation);
    }

    [Fact]
    public void Eqa_trend_two_questionable_in_a_row_or_two_of_three_same_side()
    {
        Assert.NotNull(EqaEvaluator.Trend(new List<(double?, string)> { (0.5, "SATISFACTORY"), (2.3, "QUESTIONABLE"), (-2.2, "QUESTIONABLE") }));
        Assert.NotNull(EqaEvaluator.Trend(new List<(double?, string)> { (2.1, "QUESTIONABLE"), (0.4, "SATISFACTORY"), (3.2, "UNSATISFACTORY") }));
        Assert.Null(EqaEvaluator.Trend(new List<(double?, string)> { (2.1, "QUESTIONABLE"), (0.4, "SATISFACTORY"), (-2.4, "QUESTIONABLE") }));
    }

    [Fact]
    public void Bland_Altman_and_Passing_Bablok()
    {
        var pairs = new List<(double, double)> { (5.0, 5.1), (6.0, 6.2), (7.0, 7.0), (8.0, 8.3), (9.0, 9.1) };
        var ba = Comparability.BlandAltman(pairs);
        Assert.Equal(5, ba.N);
        Assert.Equal(0.14, ba.MeanDiff, 3);
        Assert.True(ba.LowerLoa < ba.MeanDiff && ba.UpperLoa > ba.MeanDiff);
        Assert.Equal(Math.Round(ba.MeanDiff + 1.96 * ba.SdDiff, 4), ba.UpperLoa, 2);
        Assert.Equal(4.0, Comparability.DiffPct(5.0, 5.2));

        var line = Enumerable.Range(1, 25).Select(i => (X: (double)i, Y: 2.0 * i + 1)).ToList();
        var pb = PassingBablok.Compute(line)!;
        Assert.Equal(2.0, pb.Slope, 6);
        Assert.Equal(1.0, pb.Intercept, 6);
        Assert.True(pb.SlopeLow <= 2.0 && pb.SlopeHigh >= 2.0);
    }
}

public class RangeChartTests
{
    [Fact]
    public void Moving_range_chart_has_known_limits()
    {
        var c = RangeChart.Compute(new[] { 10.0, 12, 11, 13, 12 }, 1);
        Assert.Equal(new[] { 2.0, 1, 2, 1 }, c.Points.Select(p => p.Range));
        Assert.Equal(1.5, c.RBar);
        Assert.Equal(Math.Round(3.267 * 1.5, 4), c.Ucl);
        Assert.Equal(0, c.Lcl);
        Assert.Empty(c.Points.Where(p => p.OutOfControl));
        // розмах 6 за межами UCL
        var out6 = RangeChart.Compute(new[] { 10.0, 10.2, 10.1, 10.0, 10.1, 10.2, 10.0, 10.1, 10.2, 10.1, 10.0, 10.1, 16.0 }, 1);
        Assert.Contains(out6.Points, p => p.OutOfControl && p.Range > 5);
    }

    [Fact]
    public void Range_chart_for_subgroups_uses_D3_D4()
    {
        var c = RangeChart.Compute(new[] { 10.0, 12, 11, 13, 12, 14 }, 3);
        Assert.Equal(2, c.Points.Count);
        Assert.Equal(2.0, c.RBar);
        Assert.Equal(Math.Round(2.574 * 2, 4), c.Ucl);
        Assert.Equal(0, c.Lcl);
        var n7 = RangeChart.Compute(Enumerable.Range(0, 14).Select(i => i % 7 * 1.0).ToList(), 7);
        Assert.Equal(Math.Round(0.076 * 6, 4), n7.Lcl);
        Assert.Throws<ArgumentException>(() => RangeChart.Compute(new[] { 1.0, 2 }, 11));
    }
}
