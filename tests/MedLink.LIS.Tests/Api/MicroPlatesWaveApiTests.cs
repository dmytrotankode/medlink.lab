// Пакет 3.3 «Обладнання й склад», мікробіологія і ПЛР/ІФА: експертні правила EUCAST, внутрішньолікарняна ознака, бактеріологічна статистика,
// експорт WHONET із зіставленням кодів, імпорт з мікробіологічного приладу (FR-MIC-009…013, FR-TND-019); серії ПЛР/ІФА з контролями
// (FR-TL-031/032); генетика й вірусологія: каталог, вірусне навантаження, згода на генетичні дослідження (FR-TL-033).
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static MedLink.LIS.Tests.Api.LabFlow;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class MicroPlatesWaveApiTests
{
    private const string Base = "/api/v1/lab";
    private const string Plates = "/api/v1/lab/plate-assays";
    private const string Genetics = "/api/v1/lab/genetics-virology";
    private readonly LisApiFactory _f;
    public MicroPlatesWaveApiTests(LisApiFactory f) => _f = f;
    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Tech => _f.As(DemoDataSeeder.Technician);
    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);
    private static string S(JsonNode? n) => n!.GetValue<string>();
    private static Task Code(HttpResponseMessage r, HttpStatusCode status, string? code = null) => EquipmentStockWaveApiTests.Code(r, status, code);

    private async Task<(string CultureId, string IsolateId)> NewIsolate(string organismCode = "ECOL")
    {
        var o = await ReceivedOrder(_f, new[] { "URINE_CULTURE" });
        var c = await Json(await Tech.PostAsJsonAsync($"{Base}/microbiology/cultures", new { orderTestId = o.Test("URINE_CULTURE"), specimenLocus = "Сеча", cultureMedium = "CLED" }));
        var orgs = await Json(await Admin.GetAsync($"{Base}/dictionaries/organisms?pageSize=500"));
        var orgId = orgs["items"]!.AsArray().First(x => S(x!["code"]) == organismCode)!["id"]!.GetValue<int>();
        var withIso = await Json(await Tech.PostAsJsonAsync($"{Base}/microbiology/cultures/{S(c["id"])}/isolates", new { organismId = orgId, quantitativeCount = "10^5 КУО/мл" }));
        return (S(c["id"]), S(withIso["isolates"]![0]!["id"]));
    }

    private async Task<Dictionary<string, int>> Antibiotics()
    {
        var list = await Json(await Admin.GetAsync($"{Base}/dictionaries/antibiotics?pageSize=500"));
        return list["items"]!.AsArray().ToDictionary(a => S(a!["code"]), a => a!["id"]!.GetValue<int>());
    }

    [Fact]
    public async Task Starter_expert_rules_add_inferred_intrinsic_resistance_comment_and_doctor_can_cancel_with_reason()
    {
        await Code(await Tech.PostAsJsonAsync($"{Base}/microbiology/expert-rules/load-eucast-starter", new { }), HttpStatusCode.Forbidden);
        await Json(await Doctor.PostAsJsonAsync($"{Base}/microbiology/expert-rules/load-eucast-starter", new { }));
        await Json(await Doctor.PostAsJsonAsync($"{Base}/microbiology/expert-rules/load-eucast-starter", new { })); // повторно — без дублів
        var rules = await Json(await Admin.GetAsync($"{Base}/microbiology/expert-rules"));
        Assert.Equal(1, rules.AsArray().Count(r => S(r!["code"]) == "EUCAST-ESBL-01"));

        var (cultureId, isolateId) = await NewIsolate();
        var ab = await Antibiotics();
        async Task<JsonNode> Add(string code, double zone) => await Json(await Tech.PostAsJsonAsync($"{Base}/microbiology/isolates/{isolateId}/susceptibility", new { antibioticId = ab[code], zoneMm = zone }));
        await Add("CTX", 6);
        await Add("MEM", 40); // ESBL → коментар до цефалоспоринів
        var culture = await Json(await Tech.GetAsync($"{Base}/microbiology/cultures/{cultureId}"));
        var sus = culture["isolates"]![0]!["susceptibilities"]!.AsArray();
        var ctx = sus.First(s => S(s!["antibioticCode"]) == "CTX")!;
        Assert.Equal("EUCAST-ESBL-01", S(ctx["appliedRuleCode"]));
        Assert.Contains("ESBL", S(ctx["ruleComment"]));
        // природна стійкість: ванкоміцин виведено без тесту
        var van = sus.FirstOrDefault(s => S(s!["antibioticCode"]) == "VAN");
        Assert.NotNull(van);
        Assert.Equal("R", S(van!["interpretation"]));
        Assert.True(van["inferred"]!.GetValue<bool>());
        // скасування: причина обов'язкова, незастосоване правило — 409
        var id = S(ctx["id"]);
        await Code(await Doctor.PostAsJsonAsync($"{Base}/microbiology/susceptibility/{id}/cancel-rule", new { reason = "" }), HttpStatusCode.BadRequest);
        await Json(await Doctor.PostAsJsonAsync($"{Base}/microbiology/susceptibility/{id}/cancel-rule", new { reason = "Клінічно не підтверджено" }));
        var html = await (await Tech.GetAsync($"{Base}/microbiology/cultures/{cultureId}/report")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("Продуцент ESBL: застосування", html);
    }

    [Fact]
    public async Task Hospital_acquired_flag_is_auto_over_48h_and_doctor_can_override_and_statistics_aggregate_it()
    {
        var (cultureId, isolateId) = await NewIsolate();
        var ab = await Antibiotics();
        await Json(await Tech.PostAsJsonAsync($"{Base}/microbiology/isolates/{isolateId}/susceptibility", new { antibioticId = ab["MEM"], zoneMm = 40 }));
        var now = DateTime.UtcNow;
        var c = await Json(await Doctor.PutAsJsonAsync($"{Base}/microbiology/cultures/{cultureId}/infection", new { admissionAt = now.AddDays(-5), specimenTakenAt = now, infectionType = "Пневмонія" }));
        Assert.True(c["hospitalAcquired"]!.GetValue<bool>());
        Assert.True(c["hospitalAcquiredAuto"]!.GetValue<bool>());
        await Code(await Doctor.PutAsJsonAsync($"{Base}/microbiology/cultures/{cultureId}/infection", new { infectionLocusCode = "NO-SUCH" }), HttpStatusCode.BadRequest);

        var stats = await Json(await Admin.GetAsync($"{Base}/microbiology/statistics?from={now.AddDays(-1):yyyy-MM-dd}&to={now.AddDays(1):yyyy-MM-dd}"));
        Assert.True(stats["hospitalAcquired"]!["cultures"]!.GetValue<int>() >= 1);
        var ecol = stats["pathogens"]!.AsArray().First(p => S(p!["organismCode"]) == "ECOL")!;
        Assert.True(ecol["isolates"]!.GetValue<int>() >= 1);
        Assert.True(ecol["hospitalAcquired"]!.GetValue<int>() >= 1);
        var mem = stats["susceptibility"]!.AsArray().First(s => S(s!["organismCode"]) == "ECOL")!["antibiotics"]!.AsArray().First(a => S(a!["antibioticCode"]) == "MEM")!;
        Assert.True(mem["tested"]!.GetValue<int>() >= 1);
        Assert.True(mem["susceptiblePct"]!.GetValue<double>() > 0);
        Assert.NotEmpty(stats["wards"]!.AsArray());

        // лікар вручну змінює ознаку (внутрішньолікарняна → позалікарняна); автовизначення вимикається
        var manual = await Json(await Doctor.PutAsJsonAsync($"{Base}/microbiology/cultures/{cultureId}/infection", new { hospitalAcquired = false }));
        Assert.False(manual["hospitalAcquired"]!.GetValue<bool>());
        Assert.False(manual["hospitalAcquiredAuto"]!.GetValue<bool>());
        var reset = await Json(await Doctor.PutAsJsonAsync($"{Base}/microbiology/cultures/{cultureId}/infection", new { resetHospitalAcquired = true }));
        Assert.True(reset["hospitalAcquired"]!.GetValue<bool>());
        await Code(await Admin.GetAsync($"{Base}/microbiology/statistics?from=2026-02-01&to=2026-01-01"), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Whonet_export_pseudonymizes_patient_lists_unmapped_codes_and_uses_code_maps()
    {
        var (cultureId, isolateId) = await NewIsolate();
        var ab = await Antibiotics();
        await Json(await Tech.PostAsJsonAsync($"{Base}/microbiology/isolates/{isolateId}/susceptibility", new { antibioticId = ab["CIP"], zoneMm = 30 }));
        var q = $"from={DateTime.UtcNow.AddDays(-1):yyyy-MM-dd}&to={DateTime.UtcNow.AddDays(1):yyyy-MM-dd}";
        // стандартний довідник уже зіставляє ECOL → eco; прибираємо його, щоб перевірити список незіставлених кодів
        foreach (var m in (await Json(await Doctor.GetAsync($"{Base}/microbiology/code-maps?scope=WHONET&kind=ORGANISM"))).AsArray().Where(m => S(m!["lisCode"]) == "ECOL"))
            Assert.Equal(HttpStatusCode.NoContent, (await Doctor.DeleteAsync($"{Base}/microbiology/code-maps/{S(m!["id"])}")).StatusCode);
        await Code(await Tech.GetAsync($"{Base}/microbiology/whonet/preview?{q}"), HttpStatusCode.Forbidden);
        var before = await Json(await Doctor.GetAsync($"{Base}/microbiology/whonet/preview?{q}"));
        Assert.Contains("ECOL", before["unmapped"]!.ToJsonString());
        await Json(await Doctor.PostAsJsonAsync($"{Base}/microbiology/code-maps", new { kind = "ORGANISM", scope = "WHONET", lisCode = "ECOL", externalCode = "eco" }));
        await Json(await Doctor.PostAsJsonAsync($"{Base}/microbiology/code-maps", new { kind = "ANTIBIOTIC", scope = "WHONET", lisCode = "CIP", externalCode = "CIP", diskContent = "5" }));
        var after = await Json(await Doctor.GetAsync($"{Base}/microbiology/whonet/preview?{q}"));
        Assert.DoesNotContain("\"ECOL\"", after["unmapped"]!.ToJsonString().Replace("ORGANISM", ""));
        Assert.Contains("ORGANISM", await Doctor.GetStringAsync($"{Base}/microbiology/code-maps?scope=WHONET"));
        var file = await Doctor.GetAsync($"{Base}/microbiology/whonet/export?{q}&delimiter=SEMICOLON");
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        var text = await file.Content.ReadAsStringAsync();
        var header = text.TrimStart('﻿').Split('\n')[0];
        Assert.Contains("ORGANISM", header);
        Assert.Contains(";", header);
        Assert.Contains("eco", text);
        Assert.DoesNotContain("Тестенко", text); // ПІБ не вивантажується
    }

    [Fact]
    public async Task Instrument_import_by_profile_creates_isolate_with_mic_and_applies_breakpoints()
    {
        var o = await ReceivedOrder(_f, new[] { "URINE_CULTURE" });
        var c = await Json(await Tech.PostAsJsonAsync($"{Base}/microbiology/cultures", new { orderTestId = o.Test("URINE_CULTURE"), specimenLocus = "Сеча" }));
        var cultureId = S(c["id"]);
        await Code(await Tech.PostAsJsonAsync($"{Base}/microbiology/instrument-profiles", new { code = "VT", name = "VITEK", dataKind = "AST", format = "CSV" }), HttpStatusCode.Forbidden);
        var code = "VT" + Guid.NewGuid().ToString("N")[..4].ToUpper();
        await Json(await Doctor.PostAsJsonAsync($"{Base}/microbiology/instrument-profiles", new
        {
            code, name = "VITEK 2 (тест)", vendor = "VITEK2", dataKind = "AST", format = "CSV", delimiter = ";",
            columns = new Dictionary<string, string> { ["barcode"] = "SampleID", ["organism"] = "Organism", ["antibiotic"] = "Antibiotic", ["mic"] = "MIC" }
        }));
        var content = $"SampleID;Organism;Antibiotic;MIC\n{o.Barcodes[0]};ECOL;CIP;0.06\n{o.Barcodes[0]};ECOL;MEM;0.5\n";
        var res = await Json(await Tech.PostAsJsonAsync($"{Base}/microbiology/instrument-import", new { profileCode = code, content }));
        Assert.NotNull(res);
        var culture = await Json(await Tech.GetAsync($"{Base}/microbiology/cultures/{cultureId}"));
        var iso = culture["isolates"]!.AsArray();
        Assert.Single(iso);
        var sus = iso[0]!["susceptibilities"]!.AsArray();
        Assert.Equal("S", S(sus.First(s => S(s!["antibioticCode"]) == "CIP")!["interpretation"]));
        await Code(await Tech.PostAsJsonAsync($"{Base}/microbiology/instrument-import", new { profileCode = "NONE", content }), HttpStatusCode.BadRequest);
    }
    // ---------------------------------------------------------------- ПЛР/ІФА

    private async Task<string> PcrProtocol(string test, string code)
    {
        var p = await Json(await Doctor.PostAsJsonAsync($"{Plates}/protocols", new
        {
            code, name = "ПЛР тест", kind = "PCR", icTarget = "IC", icCtMin = 20.0, icCtMax = 32.0,
            targets = new[] { new { target = "FAM", testCode = test, ctCutoff = 38.0, slope = -3.3, intercept = 40.0, loq = 100.0, unit = "копій/мл" } }
        }));
        return S(p["code"]);
    }

    [Fact]
    public async Task Pcr_run_interprets_ct_with_internal_control_and_quantifies_and_invalid_controls_block_the_run()
    {
        var test = await NewCustomTest(_f);
        var code = "PCR" + Guid.NewGuid().ToString("N")[..5].ToUpper();
        await Code(await Tech.PostAsJsonAsync($"{Plates}/protocols", new { code, name = "x", kind = "PCR" }), HttpStatusCode.Forbidden);
        await Code(await Doctor.PostAsJsonAsync($"{Plates}/protocols", new { code, name = "x", kind = "PCR", targets = new[] { new { target = "FAM", testCode = test, ctCutoff = 38.0, slope = 1.0, intercept = 2.0 } } }), HttpStatusCode.BadRequest);
        await PcrProtocol(test, code);

        var o1 = await ReceivedOrder(_f, new[] { test });
        var o2 = await ReceivedOrder(_f, new[] { test });
        var o3 = await ReceivedOrder(_f, new[] { test });
        var csv = string.Join("\n", new[]
        {
            "Well;Sample;Target;Ct",
            "A1;NC;FAM;Undetermined", "A1;NC;IC;27.1",
            "A2;PC;FAM;25.0", "A2;PC;IC;27.5",
            $"A3;{o1.Barcodes[0]};FAM;26.0", $"A3;{o1.Barcodes[0]};IC;27.0",   // виявлено, кількісно
            $"A4;{o2.Barcodes[0]};FAM;Undetermined", $"A4;{o2.Barcodes[0]};IC;28.0", // не виявлено
            $"A5;{o3.Barcodes[0]};FAM;Undetermined", $"A5;{o3.Barcodes[0]};IC;Undetermined" // ВК не пройшов → недостовірно
        });
        var run = await Json(await Tech.PostAsJsonAsync($"{Plates}/runs", new { protocolCode = code, fileName = "run1.csv", content = csv }));
        Assert.True(run["isValid"]!.GetValue<bool>());
        var wells = run["wells"]!.AsArray();
        string Interp(string w) => S(wells.First(x => S(x!["well"]) == w && (x["target"] == null || S(x["target"]) == "FAM"))!["interpretation"]);
        Assert.Equal("DETECTED", Interp("A3"));
        Assert.Equal("NOT_DETECTED", Interp("A4"));
        Assert.Equal("INVALID", Interp("A5"));
        var a3 = wells.First(x => S(x!["well"]) == "A3")!;
        Assert.True(a3["quantity"]!.GetValue<double>() > 1000); // 10^((26-40)/-3.3)
        Assert.Single(run["retests"]!.AsArray());

        // перенесення: валідні результати лунок потрапляють у замовлення, недостовірний — ні
        var applied = await Json(await Tech.PostAsJsonAsync($"{Plates}/runs/{S(run["id"])}/apply", new { }));
        Assert.Equal(2, applied["applied"]!.GetValue<int>());
        var d1 = await Json(await Admin.GetAsync($"/api/v1/lab/orders/{o1.OrderId}"));
        Assert.Contains("\"numericValue\":", d1.ToJsonString().Replace(" ", ""));
        var d3 = await Json(await Admin.GetAsync($"/api/v1/lab/orders/{o3.OrderId}"));
        Assert.DoesNotContain("\"numericValue\":", d3.ToJsonString().Replace(" ", ""));
        // повторне перенесення не дублює
        Assert.Equal(0, (await Json(await Tech.PostAsJsonAsync($"{Plates}/runs/{S(run["id"])}/apply", new { })))["applied"]!.GetValue<int>());

        // позитивний контроль без ампліфікації → серія невалідна, результати не переносяться
        var bad = await Json(await Tech.PostAsJsonAsync($"{Plates}/runs", new { protocolCode = code, content = "Well;Sample;Target;Ct\nA1;NC;FAM;Undetermined\nA1;NC;IC;27\nA2;PC;FAM;Undetermined\nA2;PC;IC;27\nA3;" + o2.Barcodes[0] + ";FAM;Undetermined\nA3;" + o2.Barcodes[0] + ";IC;27" }));
        Assert.False(bad["isValid"]!.GetValue<bool>());
        Assert.Equal("INVALID", S(bad["status"]));
        await Code(await Tech.PostAsJsonAsync($"{Plates}/runs/{S(bad["id"])}/apply", new { }), HttpStatusCode.Conflict, "PLATE_RUN_INVALID");
    }

    [Fact]
    public async Task Elisa_run_computes_cutoff_sco_grey_zone_and_validates_controls()
    {
        var test = await NewCustomTest(_f);
        var code = "EL" + Guid.NewGuid().ToString("N")[..5].ToUpper();
        await Json(await Doctor.PostAsJsonAsync($"{Plates}/protocols", new
        {
            code, name = "ІФА тест", kind = "ELISA", testCode = test, cutoffFormula = "NC_MEAN_PLUS", cutoffK = 0.2, greyLow = 0.9, greyHigh = 1.1, ncMaxOd = 0.15, pcMinOd = 0.8, blankSubtract = true
        }));
        var oPos = await ReceivedOrder(_f, new[] { test });
        var oNeg = await ReceivedOrder(_f, new[] { test });
        var oGrey = await ReceivedOrder(_f, new[] { test });
        // бланк 0.05; NC 0.15,0.15 (після віднімання 0.10) → cut-off 0.10+0.2 = 0.30; PC 1.5
        var layout = new object[]
        {
            new { well = "A1", role = "BLANK" }, new { well = "B1", role = "NC" }, new { well = "C1", role = "NC" }, new { well = "D1", role = "PC" },
            new { well = "E1", role = "SAMPLE", barcode = oPos.Barcodes[0] }, new { well = "F1", role = "SAMPLE", barcode = oNeg.Barcodes[0] }, new { well = "G1", role = "SAMPLE", barcode = oGrey.Barcodes[0] }
        };
        var csv = "Well;OD\nA1;0.05\nB1;0.15\nC1;0.15\nD1;1.5\nE1;0.95\nF1;0.12\nG1;0.35";
        var run = await Json(await Tech.PostAsJsonAsync($"{Plates}/runs", new { protocolCode = code, content = csv, layout }));
        Assert.True(run["isValid"]!.GetValue<bool>(), run.ToJsonString());
        Assert.Equal(0.3, run["cutoff"]!.GetValue<double>(), 3);
        var wells = run["wells"]!.AsArray();
        var pos = wells.First(w => S(w!["well"]) == "E1")!;
        Assert.Equal("POSITIVE", S(pos["interpretation"]));
        Assert.Equal(3.0, pos["indexValue"]!.GetValue<double>(), 1); // (0.95-0.05)/0.30
        Assert.Equal("NEGATIVE", S(wells.First(w => S(w!["well"]) == "F1")!["interpretation"]));
        var grey = wells.First(w => S(w!["well"]) == "G1")!;
        Assert.Equal("GREY_ZONE", S(grey["interpretation"]));
        Assert.True(grey["retestRequired"]!.GetValue<bool>());
        var applied = await Json(await Tech.PostAsJsonAsync($"{Plates}/runs/{S(run["id"])}/apply", new { }));
        Assert.Equal(2, applied["applied"]!.GetValue<int>());

        // сітка 8×12 і невалідний негативний контроль
        var grid = "A;0.05;0.50;0.5;0.5;0.5;0.5;0.5;0.5;0.5;0.5;0.5;0.5\nB;0.60;0.5;0.5;0.5;0.5;0.5;0.5;0.5;0.5;0.5;0.5;0.5\nC;1.6;0.5;0.5;0.5;0.5;0.5;0.5;0.5;0.5;0.5;0.5;0.5";
        var bad = await Json(await Tech.PostAsJsonAsync($"{Plates}/runs", new
        {
            protocolCode = code, content = grid,
            layout = new object[] { new { well = "A1", role = "BLANK" }, new { well = "B1", role = "NC" }, new { well = "C1", role = "PC" }, new { well = "A2", role = "SAMPLE", barcode = oPos.Barcodes[0] } }
        }));
        Assert.False(bad["isValid"]!.GetValue<bool>());
        Assert.Contains("негативного контролю", S(bad["invalidReason"]));
        Assert.Equal("INVALID", S(bad["wells"]!.AsArray().First(w => S(w!["well"]) == "A2")!["interpretation"]));
        await Code(await Tech.PostAsJsonAsync($"{Plates}/runs", new { protocolCode = code, content = csv }), HttpStatusCode.BadRequest);
    }

    // ---------------------------------------------------------------- генетика й вірусологія

    private async Task Provision() => await Json(await Admin.PostAsync($"{Genetics}/provision", null));

    [Fact]
    [Trait("TZ", "FR-TL-033")]
    public async Task Provision_creates_sections_tests_panels_and_pcr_protocols_idempotently_with_confidential_genetics()
    {
        await Code(await Tech.PostAsync($"{Genetics}/provision", null), HttpStatusCode.Forbidden);
        var first = await Json(await Admin.PostAsync($"{Genetics}/provision", null));
        var second = await Json(await Admin.PostAsync($"{Genetics}/provision", null));
        Assert.Equal(0, second["tests"]!.GetValue<int>() + second["panels"]!.GetValue<int>() + second["protocols"]!.GetValue<int>() + second["sections"]!.GetValue<int>());
        Assert.True(first["tests"]!.GetValue<int>() >= 0);

        var catalog = await Json(await Tech.GetAsync($"{Genetics}/catalog"));
        Assert.All(catalog["sections"]!.AsArray(), x => Assert.True(x!["exists"]!.GetValue<bool>()));
        Assert.All(catalog["tests"]!.AsArray(), x => Assert.True(x!["exists"]!.GetValue<bool>()));
        Assert.All(catalog["panels"]!.AsArray(), x => Assert.True(x!["exists"]!.GetValue<bool>()));
        Assert.All(catalog["protocols"]!.AsArray(), x => Assert.True(x!["exists"]!.GetValue<bool>()));
        Assert.Equal(3, catalog["protocols"]!.AsArray().Count);

        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        using var tenant = TestTenantScope.Enter(db, _f.TenantId);
        var tests = await db.Tests.AsNoTracking().Where(t => t.Code.StartsWith("GV_")).ToDictionaryAsync(t => t.Code);
        Assert.True(tests["GV_F5_LEIDEN"].IsConfidential);
        Assert.True(tests["GV_HIV_VL"].IsConfidential);
        Assert.False(tests["GV_HBV_VL"].IsConfidential);
        Assert.Equal("МО/мл", tests["GV_HIV_VL"].Unit);
        Assert.Equal("log10 МО/мл", tests["GV_HIV_VL_LOG"].Unit);
        Assert.Contains("Не виявлено", tests["GV_SARS2_QL"].DropdownOptions);
        Assert.Equal("DROPDOWN", tests["GV_SARS2_QL"].ResultType);
        Assert.Equal(1, await db.Tests.CountAsync(t => t.Code == "GV_HIV_VL"));
        // критичне правило: шар норми з критичною межею для вірусного навантаження
        Assert.True(await db.ReferenceLayers.AnyAsync(l => l.TestCode == "GV_HIV_VL" && l.CritHigh != null));
    }

    [Fact]
    [Trait("TZ", "FR-TL-033")]
    public async Task Interpret_converts_to_iu_and_log10_handles_loq_qualitative_and_invalid_controls()
    {
        var q = await Json(await Tech.PostAsJsonAsync($"{Genetics}/interpret", new { testCode = "GV_HIV_VL", quantity = 20000.0, copiesPerIu = 2.0, loq = 20.0, detected = true, criticalLog10 = 6.0 }));
        Assert.Equal("QUANTIFIED", S(q["status"]));
        Assert.Equal(10000.0, q["iu"]!.GetValue<double>());
        Assert.Equal(4.0, q["log10"]!.GetValue<double>());
        Assert.False(q["critical"]!.GetValue<bool>());

        var high = await Json(await Tech.PostAsJsonAsync($"{Genetics}/interpret", new { quantity = 5_000_000.0, detected = true, criticalLog10 = 6.0 }));
        Assert.True(high["critical"]!.GetValue<bool>());
        Assert.Equal(6.7, high["log10"]!.GetValue<double>());

        var below = await Json(await Tech.PostAsJsonAsync($"{Genetics}/interpret", new { quantity = 10.0, loq = 20.0, detected = true }));
        Assert.Equal("DETECTED_BELOW_LOQ", S(below["status"]));
        Assert.Contains("менше 20", S(below["result"]));
        Assert.Null(below["log10"]);

        var nd = await Json(await Tech.PostAsJsonAsync($"{Genetics}/interpret", new { detected = false }));
        Assert.Equal("NOT_DETECTED", S(nd["status"]));
        Assert.Equal("Не виявлено", S(nd["result"]));
        var det = await Json(await Tech.PostAsJsonAsync($"{Genetics}/interpret", new { detected = true }));
        Assert.Equal("Виявлено", S(det["result"]));

        var invalid = await Json(await Tech.PostAsJsonAsync($"{Genetics}/interpret", new { quantity = 5000.0, controlsValid = false }));
        Assert.Equal("INVALID", S(invalid["status"]));
        Assert.True(invalid["requiresRetest"]!.GetValue<bool>());
        await Code(await Tech.PostAsJsonAsync($"{Genetics}/interpret", new { quantity = -1.0 }), HttpStatusCode.BadRequest);
    }

    [Fact]
    [Trait("TZ", "FR-TL-033")]
    public async Task Genetic_orders_require_patient_consent_and_viral_panel_does_not()
    {
        await Provision();
        var patient = await NewPatient(_f);
        var check = await Json(await Tech.PostAsJsonAsync($"{Genetics}/consent-check", new { patientId = patient, testCodes = new[] { "GV_F5_LEIDEN", "GV_HBV_VL" } }));
        Assert.True(check["required"]!.GetValue<bool>());
        Assert.False(check["allowed"]!.GetValue<bool>());
        Assert.Equal("GV_F5_LEIDEN", S(check["geneticTests"]![0]));

        var body = new { patientId = patient, doctorId = DemoDataSeeder.Doctor, departmentId = _f.DivisionId(DemoDataSeeder.DeptCode), profileIds = Array.Empty<string>(), testIds = new[] { "GV_F5_LEIDEN" } };
        var denied = await Admin.PostAsJsonAsync("/api/v1/lab/orders", body);
        await Code(denied, HttpStatusCode.Conflict, "GENETIC_CONSENT_REQUIRED");

        // вірусологічні (не генетичні) дослідження згоди не потребують
        var viral = await Admin.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = patient, doctorId = DemoDataSeeder.Doctor, departmentId = _f.DivisionId(DemoDataSeeder.DeptCode), profileIds = Array.Empty<string>(), testIds = new[] { "GV_HBV_VL" } });
        Assert.Equal(HttpStatusCode.Created, viral.StatusCode);

        var consent = await Json(await Admin.PutAsJsonAsync($"/api/v1/lab/patients/{patient}/consents", new { kind = "GENETIC_TESTING", isGranted = true, source = "PAPER", note = "Письмова згода на генетичні дослідження" }));
        Assert.True(consent["isGranted"]!.GetValue<bool>());
        Assert.True((await Json(await Tech.PostAsJsonAsync($"{Genetics}/consent-check", new { patientId = patient, testCodes = new[] { "GV_F5_LEIDEN" } })))["allowed"]!.GetValue<bool>());
        var ok = await Admin.PostAsJsonAsync("/api/v1/lab/orders", body);
        Assert.Equal(HttpStatusCode.Created, ok.StatusCode);

        // відкликання згоди знову блокує нові замовлення
        await Json(await Admin.PutAsJsonAsync($"/api/v1/lab/patients/{patient}/consents", new { kind = "GENETIC_TESTING", isGranted = false }));
        await Code(await Admin.PostAsJsonAsync("/api/v1/lab/orders", body), HttpStatusCode.Conflict, "GENETIC_CONSENT_REQUIRED");
    }

    [Fact]
    [Trait("TZ", "FR-TL-033")]
    public async Task Viral_load_pcr_run_with_provisioned_protocol_quantifies_in_iu_and_blocks_on_invalid_controls()
    {
        await Provision();
        var o1 = await ReceivedOrder(_f, new[] { "GV_HIV_VL" });
        var csv = string.Join("\n", new[]
        {
            "Well;Sample;Target;Ct",
            "A1;NC;FAM;Undetermined", "A1;NC;IC;27.1",
            "A2;PC;FAM;24.0", "A2;PC;IC;27.5",
            $"A3;{o1.Barcodes[0]};FAM;26.0", $"A3;{o1.Barcodes[0]};IC;27.0"
        });
        var run = await Json(await Tech.PostAsJsonAsync($"{Plates}/runs", new { protocolCode = "GV_PCR_VIRAL_LOAD", fileName = "vl.csv", content = csv }));
        Assert.True(run["isValid"]!.GetValue<bool>());
        var a3 = run["wells"]!.AsArray().First(x => S(x!["well"]) == "A3" && (x["target"] == null || S(x["target"]) == "FAM"))!;
        Assert.Equal("DETECTED", S(a3["interpretation"]));
        var iu = a3["quantity"]!.GetValue<double>();
        Assert.InRange(iu, 60_000, 75_000); // 10^((26-42)/-3.32) ≈ 66 000 МО/мл
        var interp = await Json(await Tech.PostAsJsonAsync($"{Genetics}/interpret", new { quantity = iu, loq = 20.0, detected = true, criticalLog10 = 6.0 }));
        Assert.Equal("QUANTIFIED", S(interp["status"]));
        Assert.InRange(interp["log10"]!.GetValue<double>(), 4.8, 4.9);

        var applied = await Json(await Tech.PostAsJsonAsync($"{Plates}/runs/{S(run["id"])}/apply", new { }));
        Assert.Equal(1, applied["applied"]!.GetValue<int>());

        // позитивний контроль не ампліфікувався → серія невалідна
        var bad = await Json(await Tech.PostAsJsonAsync($"{Plates}/runs", new { protocolCode = "GV_PCR_VIRAL_LOAD", content = "Well;Sample;Target;Ct\nA1;NC;FAM;Undetermined\nA1;NC;IC;27\nA2;PC;FAM;Undetermined\nA2;PC;IC;27" }));
        Assert.False(bad["isValid"]!.GetValue<bool>());
    }
}
