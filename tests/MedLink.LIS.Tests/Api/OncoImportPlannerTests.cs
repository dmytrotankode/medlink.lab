// Чисте (без БД) перетворення вивантаження Онкоцентру: коди показників, норми, прилади, спостереження LOINC, відхилені рядки.
using MedLink.LIS.Api.Services.Integ.Onco;

namespace MedLink.LIS.Tests.Api;

public class OncoImportPlannerTests
{
    [Fact]
    public void Same_attribute_code_with_different_unit_gets_a_suffixed_code_and_service_fields_are_skipped()
    {
        var s = OncoImportFixture.Sfx(); var b = OncoImportFixture.Base(s);
        var plan = OncoImportPlanner.Build(OncoImportFixture.Local(s), null);

        Assert.Contains($"ALT{s}", plan.Tests.Keys);
        Assert.Contains($"ALT{s}_{b + 102}", plan.Tests.Keys);
        Assert.Equal("mkat/L", plan.Tests[$"ALT{s}_{b + 102}"].Unit);
        Assert.Contains($"ONCO_A{b + 103}", plan.Tests.Keys);
        Assert.DoesNotContain("LIKAR", plan.Tests.Keys);
        Assert.Contains(plan.Rejects, r => r.Entity == "attribute" && r.Severity == "SKIP" && r.Key.StartsWith($"{b + 104}:"));
        Assert.Contains(plan.Rejects, r => r.Entity == "attribute" && r.Severity == "ERROR" && r.Reason.Contains("без назви"));
        var dd = plan.Tests[$"KOLIR{s}"];
        Assert.Equal("DROPDOWN", dd.ResultType);
        Assert.Equal(new[] { "солом'яний", "жовтий" }, dd.Options);
    }

    [Fact]
    public void Norm_profiles_become_baseline_and_demographic_layers_and_equal_rows_are_merged()
    {
        var s = OncoImportFixture.Sfx(); var b = OncoImportFixture.Base(s);
        var plan = OncoImportPlanner.Build(OncoImportFixture.Local(s), null);
        var alt = plan.Layers.Values.Where(l => l.TestCode == $"ALT{s}").ToList();

        Assert.Equal(3, alt.Count);   // 1001 і 1004 збігаються й зливаються; порожню норму 1005 відхилено
        var baseline = alt.Single(l => l.LayerType == "BASELINE");
        Assert.Equal(1, baseline.Merged);
        Assert.Equal((0.0, 40.0), (baseline.Low!.Value, baseline.High!.Value));
        Assert.Equal("ALT", baseline.AnalyzerCode);
        var male = alt.Single(l => l.Gender == "M");
        Assert.True(male.IsGender); Assert.False(male.IsAge); Assert.Equal(40, male.Priority);
        var age = alt.Single(l => l.IsAge);
        Assert.Equal((40.0, 49.0), (age.AgeFrom, age.AgeTo));
        Assert.Equal((0.0, 500.0), (age.CritLow!.Value, age.CritHigh!.Value));
    }

    [Fact]
    public void Bad_and_empty_norm_rows_are_rejected_with_a_reason_and_do_not_stop_the_rest()
    {
        var s = OncoImportFixture.Sfx(); var b = OncoImportFixture.Base(s);
        var plan = OncoImportPlanner.Build(OncoImportFixture.Local(s), null);

        Assert.Contains(plan.Rejects, r => r.Entity == "norm" && r.Key == "1008" && r.Severity == "ERROR" && r.Reason.Contains("більша"));
        Assert.Contains(plan.Rejects, r => r.Entity == "norm" && r.Key == "1005" && r.Reason.Contains("Порожня"));
        Assert.Contains(plan.Rejects, r => r.Entity == "norm" && r.Key == "1007");   // норма службового поля
        Assert.Contains(plan.Rejects, r => r.Entity == "service" && r.Reason.Contains("без назви"));
        Assert.Contains(plan.Layers.Values, l => l.TestCode == $"ONCO_A{b + 103}" && l.High == 1.0);
    }

    [Fact]
    public void Analyzers_are_mapped_by_method_name_and_codes_go_to_the_matching_analyzer_only()
    {
        var s = OncoImportFixture.Sfx(); var b = OncoImportFixture.Base(s);
        var plan = OncoImportPlanner.Build(OncoImportFixture.Local(s), null);

        var com = plan.Analyzers.Single(a => a.Name.StartsWith("Respons"));
        Assert.Equal(("COM", "COM3", 19200), (com.Mode, com.ComPort, com.BaudRate));
        var tcp = plan.Analyzers.Single(a => a.Mode == "TCP");
        Assert.Equal(("127.0.0.1", 7118, "HL7"), (tcp.Host, tcp.TcpPort, tcp.Protocol));
        var p = Assert.Single(plan.Params);
        Assert.Equal((com.Code, "ALT", $"ALT{s}"), (p.AnalyzerCode, p.ParamCode, p.TestCode));
        Assert.Contains(plan.Warnings, w => w.Contains($"Невідомий прилад {s}"));
        Assert.Equal(1, plan.Counters["params.no_analyzer_for_method"]);
    }

    [Fact]
    public void Local_service_without_code_gets_a_stable_code_and_items_keep_order()
    {
        var s = OncoImportFixture.Sfx(); var b = OncoImportFixture.Base(s);
        var plan = OncoImportPlanner.Build(OncoImportFixture.Local(s), null);

        var p = plan.Profiles[$"ONCO_S{b + 1}"];
        Assert.Equal($"Біохімія печінки {s}", p.Name);
        Assert.Equal(new[] { $"ALT{s}", $"ALT{s}_{b + 102}", $"ONCO_A{b + 103}" }, p.Items.Select(i => i.TestCode));
        Assert.Contains($"SVC_{s}", plan.Profiles.Keys);
        Assert.DoesNotContain($"ONCO_S{b + 3}", plan.Profiles.Keys);
    }

    [Fact]
    public void Ehealth_services_are_merged_by_code_and_loinc_is_linked_unambiguously()
    {
        var s = OncoImportFixture.Sfx(); var b = OncoImportFixture.Base(s);
        var plan = OncoImportPlanner.Build(null, OncoImportFixture.Ehealth(s));

        Assert.Equal(2, plan.Profiles.Count);   // дубль service_code об'єднано
        var a = plan.Profiles[$"A{s}1"];
        Assert.Equal($"A{s}1", a.EhealthCode);
        Assert.Equal("11111111-1111-4111-8111-111111111111", Assert.Single(a.EhealthIds));
        Assert.Equal("2885-2", plan.Tests[$"TP{s}"].LoincCode);

        var prof = plan.Profiles[$"B{s}2"];
        Assert.Equal(2, prof.Items.Count);
        var igg = plan.Tests[$"{s}-1".ToUpperInvariant()];
        Assert.Equal(("DROPDOWN", $"{s}-1"), (igg.ResultType, igg.LoincCode));
        Assert.Equal("NUMERIC", plan.Tests[$"{s}-2"].ResultType);
    }

    [Fact]
    public void Observation_tests_can_be_switched_off()
    {
        var s = OncoImportFixture.Sfx(); var b = OncoImportFixture.Base(s);
        var plan = OncoImportPlanner.Build(null, OncoImportFixture.Ehealth(s), observationTests: false);

        Assert.Empty(plan.Profiles[$"B{s}2"].Items);
        Assert.Equal(2, plan.Counters["observations.not_imported_option_off"]);
    }

    [Theory]
    [InlineData("255", "#FF0000")]
    [InlineData("16711680", "#0000FF")]
    [InlineData("-16777190", "#4274A7")]
    [InlineData(null, "#4274A7")]
    public void Delphi_colors_are_converted_to_hex(string? raw, string expected) => Assert.Equal(expected, OncoImportPlanner.DelphiColor(raw));

    [Fact]
    public void Folding_treats_cyrillic_lookalikes_as_latin()
    {
        Assert.Equal(OncoImportPlanner.Fold("MINDRAY СХ6010"), OncoImportPlanner.Fold("Mindray CX 6010"));
        Assert.Equal(OncoImportPlanner.Fold("г/л"), OncoImportPlanner.Fold("g/L"));
    }

    [Fact]
    public void Garbage_input_is_rejected_with_a_clear_message()
    {
        Assert.Throws<MedLink.LIS.Api.Infrastructure.ValidationException>(() => OncoPackage.Parse("local", "[1,2]"u8.ToArray()));
        Assert.Throws<MedLink.LIS.Api.Infrastructure.ValidationException>(() => OncoPackage.Parse("local", "{\"foo\":1}"u8.ToArray()));
        Assert.Throws<MedLink.LIS.Api.Infrastructure.ValidationException>(() => OncoPackage.Parse("local", "не json"u8.ToArray()));
    }
}
