using MedLink.LIS.Core.Clinical;

namespace MedLink.LIS.Tests.Clinical;

/// <summary>Фіксовані правила Ф1–Ф13 і ефективний режим автоверифікації (рішення 1 наради з ХОКЛ 04.12.2026).</summary>
public class VerificationClassifierTests
{
    private static VerificationInput Clean() => new() { Flag = ResultFlags.Normal, Source = ResultSources.Instrument };

    [Fact]
    public void Instrument_normal_without_flags_is_clean()
    {
        var c = VerificationClassifier.Classify(Clean());
        Assert.True(c.IsClean);
        Assert.Equal(VerifyGroupKinds.Clean, c.Kind);
    }

    public static IEnumerable<object[]> Rules() => new[]
    {
        new object[] { "F1", VerifyGroupKinds.Confirm, new VerificationInput { Source = ResultSources.Manual } },
        new object[] { "F2", VerifyGroupKinds.Single, new VerificationInput { Source = ResultSources.Instrument, IsCorrected = true } },
        new object[] { "F2", VerifyGroupKinds.Single, new VerificationInput { Source = ResultSources.Linked } },
        new object[] { "F3", VerifyGroupKinds.Single, new VerificationInput { Source = ResultSources.Instrument, IsReport = true } },
        new object[] { "F4", VerifyGroupKinds.Single, new VerificationInput { Source = ResultSources.Instrument, Flag = ResultFlags.CritHigh } },
        new object[] { "F5", VerifyGroupKinds.Single, new VerificationInput { Source = ResultSources.Instrument, AnalyzerFlags = "H*" } },
        new object[] { "F6", VerifyGroupKinds.Single, new VerificationInput { Source = ResultSources.Instrument, SampleQualityDefect = "гемоліз" } },
        new object[] { "F7", VerifyGroupKinds.Single, new VerificationInput { Source = ResultSources.Instrument, HasActiveLockout = true } },
        new object[] { "F7", VerifyGroupKinds.Single, new VerificationInput { Source = ResultSources.Instrument, QcOrCalibrationProblem = "Калібрування прострочене" } },
        new object[] { "F8", VerifyGroupKinds.Single, new VerificationInput { Source = ResultSources.Instrument, DeltaAlert = true } },
        new object[] { "F8", VerifyGroupKinds.Single, new VerificationInput { Source = ResultSources.Instrument, OutOfLinearity = true } },
        new object[] { "F9", VerifyGroupKinds.Single, new VerificationInput { Source = ResultSources.Calculated, CalculatedInputsUnverified = true } },
        new object[] { "F10", VerifyGroupKinds.Single, new VerificationInput { Source = ResultSources.Instrument, AttemptsDivergent = true } },
        new object[] { "F11", VerifyGroupKinds.Single, new VerificationInput { Source = ResultSources.Instrument, RequiresManualVerification = true } },
        new object[] { "F12", VerifyGroupKinds.Confirm, new VerificationInput { Source = ResultSources.Instrument, ReflexParentUnverified = true } },
        new object[] { "F13", VerifyGroupKinds.Confirm, new VerificationInput { Source = ResultSources.Instrument, Flag = ResultFlags.High } },
    };

    [Theory]
    [MemberData(nameof(Rules))]
    public void Each_fixed_rule_gives_attention_and_forbids_auto_verification(string rule, string kind, VerificationInput input)
    {
        var c = VerificationClassifier.Classify(input);
        Assert.False(c.IsClean);
        Assert.Contains(c.Hits, h => h.Rule == rule);
        Assert.Equal(kind, c.Kind);
        Assert.False(VerificationPolicy.MayAutoVerify(AutoverifyModes.Full, c.IsClean));
        Assert.Equal(PrecheckStatuses.Attention, VerificationPolicy.PrecheckStatus(AutoverifyModes.Precheck, c.IsClean));
    }

    [Fact]
    public void Group_settings_single_turn_manual_and_abnormal_into_single_only()
    {
        Assert.Equal(VerifyGroupKinds.Single, VerificationClassifier.Classify(new VerificationInput { Source = ResultSources.Manual }, manualInGroup: GroupPolicies.Single).Kind);
        Assert.Equal(VerifyGroupKinds.Single, VerificationClassifier.Classify(new VerificationInput { Source = ResultSources.Instrument, Flag = ResultFlags.Low }, abnormalInGroup: GroupPolicies.Single).Kind);
    }

    [Fact]
    public void Critical_is_not_double_counted_as_abnormal()
    {
        var c = VerificationClassifier.Classify(new VerificationInput { Source = ResultSources.Instrument, Flag = ResultFlags.CritLow });
        Assert.True(c.IsCritical);
        Assert.DoesNotContain(c.Hits, h => h.Rule == "F13");
    }

    [Theory]
    [InlineData("OFF", false, "OFF")]
    [InlineData("PRECHECK", false, "PRECHECK")]
    [InlineData("FULL", false, "FULL")]
    [InlineData("FULL", true, "PRECHECK")]
    [InlineData("OFF", true, "OFF")]
    [InlineData(null, false, "PRECHECK")]
    [InlineData("rules?", false, "PRECHECK")]
    public void Effective_mode_respects_suspension(string? lab, bool suspended, string expected) =>
        Assert.Equal(expected, VerificationPolicy.EffectiveMode(lab, suspended));

    [Fact]
    public void Off_mode_writes_no_mark_and_precheck_never_auto_verifies()
    {
        Assert.Null(VerificationPolicy.PrecheckStatus(AutoverifyModes.Off, true));
        Assert.Equal(PrecheckStatuses.Ok, VerificationPolicy.PrecheckStatus(AutoverifyModes.Precheck, true));
        Assert.False(VerificationPolicy.MayAutoVerify(AutoverifyModes.Precheck, true));
        Assert.False(VerificationPolicy.MayAutoVerify(AutoverifyModes.Off, true));
        Assert.True(VerificationPolicy.MayAutoVerify(AutoverifyModes.Full, true));
    }
}
