// Пакет 3.2 «ВКЯ розширений» (ISO 15189 §7.3.7): розширені й міжрівневі правила Вестгарда, TEa, Sigma, невизначеність, EWMA/Z-карта,
// R-карти, ретроспектива з look-back, реєстр ризиків, мітки подій, зміна лоту, підписи документів якості (FR-QC-004, 007, 009…016, FR-GAP-042),
// ЗОЯ і зіставність (FR-TL-001…007), верифікація/валідація методик (FR-GAP-033).
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class QcWaveApiTests
{
    private const string Qc = "/api/v1/lab/qc";
    private const string Eqa = "/api/v1/lab/eqa";
    private readonly LisApiFactory _f;
    public QcWaveApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);
    private HttpClient Tech => _f.As(DemoDataSeeder.Technician);

    private static Task<JsonNode> Json(HttpResponseMessage r) => LabFlow.Json(r);
    private static string S(JsonNode? n) => n!.GetValue<string>();
    private static double D(JsonNode? n) => n!.GetValue<double>();

    private static async Task Problem(HttpResponseMessage r, HttpStatusCode status, string? code = null)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == status, $"очікувано {(int)status}, отримано {(int)r.StatusCode}: {text}");
        if (code != null) Assert.Contains($"\"code\":\"{code}\"", text.Replace(" ", ""));
    }

    /// <summary>Окремий аналізатор для тесту: блокування не зачіпають інші тести.</summary>
    private async Task<string> NewAnalyzer(params (string AnalyzerCode, string TestCode, double Factor, double Offset)[] map)
    {
        var (connectorId, _, _) = await LabFlow.NewConnector(_f);
        return await LabFlow.NewAnalyzer(_f, connectorId, map);
    }

    private static string Code(string prefix) => prefix + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    private async Task<string> Material(string analyzerId, string testCode, double mean, double sd, string[]? rules = null, string level = "LEVEL_2_NORMAL",
        DateTime? expiry = null, DateTime? openedAt = null, int openStabilityDays = 30)
    {
        var m = await Json(await Admin.PostAsJsonAsync($"{Qc}/materials", new
        {
            analyzerId, name = "Контроль " + testCode, level, lotNumber = Code("LOT-"), expiryDate = expiry ?? DateTime.UtcNow.AddMonths(6), openedAt, openStabilityDays,
            activeRules = rules, targets = new[] { new { testCode, targetMean = mean, targetSd = sd, unit = "од" } }
        }));
        return S(m["id"]);
    }

    private async Task<JsonNode> AddQc(string materialId, string testCode, double value, DateTime? at = null) =>
        await Json(await Admin.PostAsJsonAsync($"{Qc}/results", new { qcMaterialId = materialId, testCode, measuredValue = value, runAt = at }));

    /// <summary>20 точок із заданими mean і вибірковим SD (симетрично ±a), по одній на день.</summary>
    private async Task Series(string materialId, string testCode, double mean, double sd, int n = 20, int startDaysAgo = 25)
    {
        var a = sd / Math.Sqrt(n / (n - 1.0));
        for (var i = 0; i < n; i++)
            await AddQc(materialId, testCode, mean + (i % 2 == 0 ? a : -a), DateTime.UtcNow.Date.AddDays(-startDaysAgo + i).AddHours(8));
    }

    private static JsonNode Result(JsonNode round, string sampleCode, string testCode) =>
        round["samples"]!.AsArray().Single(s => S(s!["sampleCode"]) == sampleCode)!["results"]!.AsArray().Single(r => S(r!["testCode"]) == testCode)!;

    // ================================================================== FR-QC-004, FR-QC-007, FR-GAP-042

    [Fact]
    public async Task Repeated_violation_is_appended_to_single_lockout_and_protocol_is_signed()
    {
        var analyzerId = await NewAnalyzer();
        var test = Code("LK");
        // прострочений матеріал, відкритий понад стабільність — попередження в картці й на точках (FR-QC-007)
        var materialId = await Material(analyzerId, test, 10, 1, expiry: DateTime.UtcNow.AddDays(-2), openedAt: DateTime.UtcNow.AddDays(-40), openStabilityDays: 30);
        var card = await Json(await Admin.GetAsync($"{Qc}/materials/{materialId}"));
        Assert.Equal(2, card["warnings"]!.AsArray().Count);

        var first = await AddQc(materialId, test, 14.0);
        var second = await AddQc(materialId, test, 14.5);
        Assert.True(second["lockoutEnforced"]!.GetValue<bool>());
        Assert.Equal(S(first["lockoutId"]), S(second["lockoutId"])); // один активний lockout на пару
        var lockouts = (await Json(await Admin.GetAsync($"{Qc}/lockouts?active=true&analyzerId={analyzerId}"))).AsArray().Where(l => S(l!["testCode"]) == test).ToList();
        var lockout = Assert.Single(lockouts)!;
        var violations = lockout["violations"]!.AsArray();
        Assert.Equal(2, violations.Count); // повторне порушення дописано у violations[]
        Assert.Equal(S(second["id"]), S(violations[1]!["qcResultId"]));
        Assert.Contains("1_3s", violations[1]!["rules"]!.AsArray().Select(x => S(x)));

        var lj = await Json(await Admin.GetAsync($"{Qc}/levey-jennings?analyzerId={analyzerId}&testCode={test}&days=5"));
        Assert.Equal("LOCKOUT", S(lj["currentStatus"]));
        Assert.Equal(2, lj["materialWarnings"]!.AsArray().Count);
        Assert.All(lj["points"]!.AsArray(), p => Assert.NotEmpty(p!["materialWarnings"]!.AsArray()));

        // розблокування: протокол із підписом (ПІБ, посада, час, хеш) — FR-GAP-042
        var resolved = await Json(await Doctor.PostAsJsonAsync($"{Qc}/lockouts/{S(lockout["id"])}/resolve", new { cause = "Контрольний матеріал", action = "Замінено флакон контролю, повтор у межах" }));
        Assert.Contains("Повторних порушень під час блокування: 1", S(resolved["protocolText"]));
        Assert.Contains("Виконав:", S(resolved["protocolText"]));
        var sigs = (await Json(await Admin.GetAsync($"{Qc}/signatures?documentType=LOCKOUT_PROTOCOL&documentId={S(lockout["id"])}"))).AsArray();
        var sig = Assert.Single(sigs)!;
        Assert.Equal(DemoDataSeeder.Doctor, S(sig["employeeId"]));
        Assert.False(string.IsNullOrEmpty(S(sig["fullName"])));
        Assert.False(string.IsNullOrEmpty(S(sig["position"])));
        Assert.Equal(64, S(sig["contentHash"]).Length);

        // нове порушення після розблокування — новий lockout
        var third = await AddQc(materialId, test, 15.0);
        Assert.NotEqual(S(first["lockoutId"]), S(third["lockoutId"]));
        await Doctor.PostAsJsonAsync($"{Qc}/lockouts/{S(third["lockoutId"])}/resolve", new { cause = "Інше", action = "Перевірено, повтор у межах норми" });
    }

    [Fact]
    public async Task Staff_signs_quality_documents_with_name_position_and_hash()
    {
        var docId = Guid.NewGuid().ToString();
        var sig = await Json(await Tech.PostAsJsonAsync($"{Qc}/signatures", new { documentType = "JOURNAL", documentId = docId, meaning = "PERFORMED", comment = "Журнал температур, зміна 1" }));
        Assert.Equal(DemoDataSeeder.Technician, S(sig["employeeId"]));
        Assert.False(string.IsNullOrEmpty(S(sig["position"])));
        Assert.NotNull(sig["signedAt"]);
        // повторний підпис тим самим значенням не дублюється; інше значення — окремий підпис
        await Json(await Tech.PostAsJsonAsync($"{Qc}/signatures", new { documentType = "JOURNAL", documentId = docId, meaning = "PERFORMED" }));
        await Json(await Doctor.PostAsJsonAsync($"{Qc}/signatures", new { documentType = "JOURNAL", documentId = docId, meaning = "APPROVED" }));
        var list = (await Json(await Admin.GetAsync($"{Qc}/signatures?documentType=JOURNAL&documentId={docId}"))).AsArray();
        Assert.Equal(2, list.Count);
        await Problem(await Tech.PostAsJsonAsync($"{Qc}/signatures", new { documentType = "UNKNOWN", documentId = docId }), HttpStatusCode.BadRequest);
        await Problem(await Tech.PostAsJsonAsync($"{Qc}/signatures", new { documentType = "JOURNAL", documentId = docId, meaning = "WHATEVER" }), HttpStatusCode.BadRequest);
        await Problem(await _f.As(DemoDataSeeder.Registrar).PostAsJsonAsync($"{Qc}/signatures", new { documentType = "JOURNAL", documentId = docId }), HttpStatusCode.Forbidden);
    }

    // ================================================================== FR-QC-009

    [Fact]
    public async Task Qc_report_aggregates_levels_rules_and_lockout_time()
    {
        var analyzerId = await NewAnalyzer();
        var test = Code("RP");
        var l1 = await Material(analyzerId, test, 5, 0.5, level: "LEVEL_1_LOW");
        var l3 = await Material(analyzerId, test, 20, 1, level: "LEVEL_3_HIGH");
        var t0 = DateTime.UtcNow.AddHours(-5);
        foreach (var (v, i) in new[] { 5.1, 4.9, 6.2, 5.0 }.Select((v, i) => (v, i))) await AddQc(l1, test, v, t0.AddMinutes(i)); // 6.2 → 1_2s
        foreach (var (v, i) in new[] { 20.5, 19.5, 24.0 }.Select((v, i) => (v, i))) await AddQc(l3, test, v, t0.AddMinutes(10 + i)); // 24 → 1_3s, lockout

        var report = await Json(await Admin.GetAsync($"{Qc}/report?analyzerId={analyzerId}&from={DateTime.UtcNow.AddDays(-1):yyyy-MM-ddTHH:mm:ss}&to={DateTime.UtcNow.AddMinutes(1):yyyy-MM-ddTHH:mm:ss}"));
        Assert.Equal(7, report["totalRuns"]!.GetValue<int>());
        Assert.Equal(1, report["totalWarnings"]!.GetValue<int>());
        Assert.Equal(1, report["totalRejections"]!.GetValue<int>());
        var series = report["series"]!.AsArray();
        var low = series.Single(s => S(s!["level"]) == "LEVEL_1_LOW")!;
        Assert.Equal(4, low["n"]!.GetValue<int>());
        Assert.Equal(5.3, D(low["mean"]), 3);
        Assert.Equal(1, low["rules"]!["1_2s"]!.GetValue<int>());
        var high = series.Single(s => S(s!["level"]) == "LEVEL_3_HIGH")!;
        Assert.Equal(1, high["rejections"]!.GetValue<int>());
        Assert.Equal(1, high["rules"]!["1_3s"]!.GetValue<int>());
        var lockout = Assert.Single(report["lockouts"]!.AsArray())!;
        Assert.Equal(test, S(lockout["testCode"]));
        Assert.Null(lockout["durationMin"]); // звіт feedback: тривалість блокування — по кожному lockout (активний — null)
        await Doctor.PostAsJsonAsync($"{Qc}/lockouts/{S(lockout["id"])}/resolve", new { cause = "Реагент", action = "Замінено реагент, контроль повторено" });
    }

    // ================================================================== FR-QC-014

    [Fact]
    public async Task Extended_and_inter_level_rules_follow_material_active_rules()
    {
        var analyzerId = await NewAnalyzer();
        var test = Code("XR");
        await Problem(await Admin.PostAsJsonAsync($"{Qc}/materials", new
        {
            analyzerId, name = "x", lotNumber = Code("L"), expiryDate = DateTime.UtcNow.AddMonths(1), activeRules = new[] { "1_3s", "9_x" },
            targets = new[] { new { testCode = test, targetMean = 10.0, targetSd = 1.0 } }
        }), HttpStatusCode.BadRequest);

        // 7_T: тренд — попередження без блокування, правило у violatedRules[] і на точці карти
        var trend = await Material(analyzerId, test, 10, 1, new[] { "1_2s", "1_3s", "7_T" }, "LEVEL_2_NORMAL");
        JsonNode last = null!;
        var t0 = DateTime.UtcNow.AddDays(-2);
        foreach (var (v, i) in new[] { 8.8, 9.1, 9.5, 9.8, 10.1, 10.4, 10.8 }.Select((v, i) => (v, i))) last = await AddQc(trend, test, v, t0.AddHours(i));
        Assert.Contains("7_T", last["violatedRules"]!.AsArray().Select(x => S(x)));
        Assert.True(last["isWarning"]!.GetValue<bool>());
        Assert.False(last["lockoutEnforced"]!.GetValue<bool>());
        var lj = await Json(await Admin.GetAsync($"{Qc}/levey-jennings?materialId={trend}&testCode={test}&days=5"));
        Assert.Equal("WARNING", S(lj["currentStatus"]));
        Assert.Contains("7_T", lj["activeRules"]!.AsArray().Select(x => S(x)));
        Assert.Contains("7_T", lj["points"]!.AsArray().Last()!["rules"]!.AsArray().Select(x => S(x)));

        // міжрівневе 2_2s: рівні 1 і 3 в одній серії обидва > +2SD → бракування й lockout
        var test2 = Code("XL");
        var rules = new[] { "1_2s", "1_3s", "2_2s", "R_4s", "2_2s_L", "R_4s_L" };
        var lvl1 = await Material(analyzerId, test2, 5, 0.5, rules, "LEVEL_1_LOW");
        var lvl3 = await Material(analyzerId, test2, 20, 1, rules, "LEVEL_3_HIGH");
        var a = await AddQc(lvl1, test2, 6.2, DateTime.UtcNow.AddMinutes(-10)); // z = +2.4, лише 1_2s
        Assert.False(a["isRejection"]!.GetValue<bool>());
        var b = await AddQc(lvl3, test2, 22.3, DateTime.UtcNow.AddMinutes(-5)); // z = +2.3 → 2_2s_L
        Assert.Contains("2_2s_L", b["violatedRules"]!.AsArray().Select(x => S(x)));
        Assert.True(b["lockoutEnforced"]!.GetValue<bool>());
        await Doctor.PostAsJsonAsync($"{Qc}/lockouts/{S(b["lockoutId"])}/resolve", new { cause = "Калібрування", action = "Повторне калібрування, контроль у межах" });

        // міжрівневе R_4s: рівень 1 < −2SD, рівень 3 > +2SD
        var c = await AddQc(lvl1, test2, 3.9, DateTime.UtcNow.AddMinutes(-2)); // z = −2.2
        var d = await AddQc(lvl3, test2, 22.2, DateTime.UtcNow.AddMinutes(-1)); // z = +2.2
        Assert.Contains("R_4s_L", d["violatedRules"]!.AsArray().Select(x => S(x)));
        Assert.True(d["lockoutEnforced"]!.GetValue<bool>());
        await Doctor.PostAsJsonAsync($"{Qc}/lockouts/{S(d["lockoutId"])}/resolve", new { cause = "Інше", action = "Перевірено прилад, контроль у межах" });
        Assert.NotNull(c);
    }

    // ================================================================== FR-QC-010…012

    [Fact]
    public async Task Tea_versions_sigma_metric_rule_suggestion_and_apply_with_audit()
    {
        var analyzerId = await NewAnalyzer();
        var test = await LabFlow.NewCustomTest(_f);
        var materialId = await Material(analyzerId, test, 100, 2, new[] { "1_3s" });
        await Series(materialId, test, 102, 2.04);

        // за коротший період (5 точок) — «недостатньо даних»
        var shortPeriod = Row(await Json(await Admin.GetAsync($"{Qc}/sigma?analyzerId={analyzerId}&testCode={test}&from={DateTime.UtcNow.Date.AddDays(-10):yyyy-MM-dd}")));
        Assert.Equal("INSUFFICIENT_DATA", S(shortPeriod["status"]));
        Assert.Contains("5 з 20", S(shortPeriod["statusText"]));
        Assert.Equal("NO_TEA", S(Row(await Sigma())["status"]));

        // TEa: лікар-лаборант без права адміністратора довідника — так само може; лаборант — ні
        await Problem(await Tech.PostAsJsonAsync($"{Qc}/tea", new { testCode = test, teaPct = 10, source = "CLIA_2024" }), HttpStatusCode.Forbidden);
        await Problem(await Admin.PostAsJsonAsync($"{Qc}/tea", new { testCode = test, teaPct = 10, source = "INVENTED" }), HttpStatusCode.BadRequest);
        await Problem(await Admin.PostAsJsonAsync($"{Qc}/tea", new { testCode = "NO_SUCH_TEST_X", teaPct = 10, source = "OWN" }), HttpStatusCode.BadRequest);
        var tea = await Json(await Admin.PostAsJsonAsync($"{Qc}/tea", new { testCode = test, teaPct = 10, source = "CLIA_2024", validFrom = DateTime.UtcNow.AddDays(-60) }));
        Assert.True(tea["isCurrent"]!.GetValue<bool>());

        var row = Row(await Sigma());
        Assert.Equal("OK", S(row["status"]));
        Assert.Equal(2.0, D(row["cvPct"]), 2);
        Assert.Equal(2.0, D(row["biasPct"]), 2);
        Assert.Equal(4.0, D(row["sigma"]), 2);
        Assert.Equal("SIGMA_4", S(row["sigmaClass"]));
        Assert.Equal(0.2, D(row["chartX"]), 3);
        Assert.Equal(0.2, D(row["chartY"]), 3);
        Assert.Equal(new[] { "1_3s", "2_2s", "R_4s", "4_1s" }, row["suggestion"]!["rules"]!.AsArray().Select(x => S(x)));
        Assert.Equal(4, row["suggestion"]!["measurementsPerRun"]!.GetValue<int>());
        Assert.Equal("CLIA_2024", S(row["teaSource"]));
        Assert.Contains("ВКЯ", S(row["biasLabel"]));
        // джерело bias — ЗОЯ: без оцінених раундів «немає даних», підпис змінюється
        var eqaRow = Row(await Sigma("EQA"));
        Assert.Equal("NO_BIAS", S(eqaRow["status"]));
        Assert.Contains("ЗОЯ", S(eqaRow["biasLabel"]));

        // нова версія TEa: стара — в історії, розрахунок бере чинну
        await Json(await Admin.PostAsJsonAsync($"{Qc}/tea", new { testCode = test, teaPct = 12, source = "OWN", comment = "Власна вимога" }));
        var history = (await Json(await Admin.GetAsync($"{Qc}/tea?testCode={test}&history=true"))).AsArray();
        Assert.Equal(2, history.Count);
        Assert.Single(history, h => h!["isCurrent"]!.GetValue<bool>());
        Assert.Single((await Json(await Admin.GetAsync($"{Qc}/tea?testCode={test}"))).AsArray());
        Assert.Equal(5.0, D(Row(await Sigma())["sigma"]), 2);

        // правила змінюються лише дією користувача: «Застосувати» за σ = 4,5 → activeRules + аудит
        Assert.Equal(new[] { "1_3s" }, (await Json(await Admin.GetAsync($"{Qc}/materials/{materialId}")))["activeRules"]!.AsArray().Select(x => S(x)));
        await Problem(await Tech.PostAsJsonAsync($"{Qc}/materials/{materialId}/apply-rules", new { sigma = 4.5 }), HttpStatusCode.Forbidden);
        var applied = await Json(await Doctor.PostAsJsonAsync($"{Qc}/materials/{materialId}/apply-rules", new { sigma = 4.5 }));
        Assert.Equal(new[] { "1_3s" }, applied["before"]!.AsArray().Select(x => S(x)));
        Assert.Equal(new[] { "1_2s", "1_3s", "2_2s", "R_4s", "4_1s" }, applied["after"]!.AsArray().Select(x => S(x)));
        Assert.Equal(new[] { "1_2s", "1_3s", "2_2s", "R_4s", "4_1s" }, (await Json(await Admin.GetAsync($"{Qc}/materials/{materialId}")))["activeRules"]!.AsArray().Select(x => S(x)));
        var audit = await Json(await Admin.GetAsync($"/api/v1/lab/audit?entity=lab_qc_material&entityId={materialId}&pageSize=50"));
        Assert.Contains("QC_RULES_APPLY", audit.ToJsonString());

        // σ < 3 — CAPA; для σ ≥ 3 — 400
        await Problem(await Doctor.PostAsJsonAsync($"{Qc}/sigma/capa", new { analyzerId, testCode = test, sigma = 3.5 }), HttpStatusCode.BadRequest);
        var capa = await Json(await Doctor.PostAsJsonAsync($"{Qc}/sigma/capa", new { analyzerId, testCode = test, sigma = 2.4 }));
        Assert.StartsWith("NC-", S(capa["number"]));
        var again = await Json(await Doctor.PostAsJsonAsync($"{Qc}/sigma/capa", new { analyzerId, testCode = test, sigma = 2.4 }));
        Assert.Equal(S(capa["nonconformityId"]), S(again["nonconformityId"])); // без дубля

        // експорт XLSX
        var xlsx = await Admin.GetAsync($"{Qc}/sigma?analyzerId={analyzerId}&testCode={test}&format=xlsx");
        Assert.Equal(HttpStatusCode.OK, xlsx.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", xlsx.Content.Headers.ContentType!.MediaType);

        async Task<JsonNode> Sigma(string bias = "QC") => await Json(await Admin.GetAsync($"{Qc}/sigma?analyzerId={analyzerId}&testCode={test}&biasSource={bias}"));
        static JsonNode Row(JsonNode s) => Assert.Single(s["rows"]!.AsArray())!;
    }

    // ================================================================== FR-QC-013

    [Fact]
    public async Task Measurement_uncertainty_budget_report_and_signature()
    {
        var analyzerId = await NewAnalyzer();
        var test = await LabFlow.NewCustomTest(_f);
        var materialId = await Material(analyzerId, test, 100, 3, new[] { "1_3s" });
        await Series(materialId, test, 100, 3.0);

        var noCal = Assert.Single((await Json(await Admin.GetAsync($"{Qc}/uncertainty?analyzerId={analyzerId}&testCode={test}")))["rows"]!.AsArray())!;
        Assert.Equal(3.0, D(noCal["uRwPct"]), 2);
        Assert.Null(noCal["uCalPct"]);
        Assert.Contains("без u_cal", S(noCal["uCalSource"]));
        Assert.Equal(6.0, D(noCal["uPct"]), 1);

        await Problem(await Tech.PostAsJsonAsync($"{Qc}/calibrator-uncertainty", new { analyzerId, testCode = test, calibratorLot = "C1", expandedUncertaintyPct = 2, coverageK = 2 }), HttpStatusCode.Forbidden);
        await Json(await Doctor.PostAsJsonAsync($"{Qc}/calibrator-uncertainty", new { analyzerId, testCode = test, calibratorLot = "CAL-77", calibratorName = "Calibrator X", expandedUncertaintyPct = 2.0, coverageK = 2.0, validFrom = DateTime.UtcNow.AddMonths(-7) }));
        await Json(await Admin.PostAsJsonAsync($"{Qc}/tea", new { testCode = test, teaPct = 10, source = "EFLM_BV_DESIRABLE", validFrom = DateTime.UtcNow.AddMonths(-7) }));

        var row = Assert.Single((await Json(await Admin.GetAsync($"{Qc}/uncertainty?analyzerId={analyzerId}&testCode={test}")))["rows"]!.AsArray())!;
        Assert.Equal(1.0, D(row["uCalPct"]), 3);
        Assert.Equal(3.16, D(row["ucPct"]), 2);
        Assert.Equal(6.3, D(row["uPct"]), 1);
        Assert.Equal(6.3, D(row["uUnits"]), 2); // на рівні 100 од
        Assert.Equal(5.0, D(row["mauPct"]), 2); // TEa/2
        Assert.Equal("EXCEEDS", S(row["verdict"]));
        Assert.Equal(20, row["n"]!.GetValue<int>());

        var report = await Json(await Doctor.PostAsJsonAsync($"{Qc}/uncertainty/reports", new { analyzerId, testCode = test, mauPct = 8.0 }));
        var reportId = S(report["reportId"]);
        Assert.Equal("MEETS", S(report["rows"]!.AsArray()[0]!["verdict"]));
        var stored = await Json(await Admin.GetAsync($"{Qc}/uncertainty/reports/{reportId}"));
        Assert.Single(stored["signatures"]!.AsArray());
        Assert.Contains("CAL-77", stored.ToJsonString());
        var pdf = await Admin.GetAsync($"{Qc}/uncertainty/reports/{reportId}?format=pdf");
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
        Assert.True((await pdf.Content.ReadAsByteArrayAsync()).Length > 500);
        var xlsx = await Admin.GetAsync($"{Qc}/uncertainty/reports/{reportId}?format=xlsx");
        Assert.Equal(HttpStatusCode.OK, xlsx.StatusCode);
    }

    // ================================================================== FR-QC-015

    [Fact]
    public async Task Ewma_and_z_chart_over_levels()
    {
        var analyzerId = await NewAnalyzer();
        var test = Code("EW");
        var rules = new[] { "1_3s", "10_x" };
        var l2 = await Material(analyzerId, test, 100, 2, rules, "LEVEL_2_NORMAL");
        var z = new[] { 0.3, -0.4, 0.2, -0.1, 0.5, -0.6, 0.1, -0.2, 0.4, -0.3, 1.2, 1.5, 0.9, 1.6, 1.4, 1.3, 1.5, 0.8, 1.1, 1.2 };
        var t0 = DateTime.UtcNow.AddDays(-25);
        for (var i = 0; i < z.Length; i++) await AddQc(l2, test, 100 + z[i] * 2, t0.AddDays(i));
        var e = await Json(await Admin.GetAsync($"{Qc}/ewma?materialId={l2}&testCode={test}&days=60"));
        Assert.Equal(16, e["signal"]!["index"]!.GetValue<int>());
        Assert.Equal(102.0, D(e["upper"]), 3);
        var points = e["points"]!.AsArray();
        var tenX = points.Select((p, i) => (p, i)).First(x => x.p!["rules"]!.AsArray().Any(r => S(r) == "10_x")).i;
        Assert.True(16 < tenX);
        await Problem(await Admin.GetAsync($"{Qc}/ewma?materialId={l2}&testCode={test}&lambda=0"), HttpStatusCode.BadRequest);

        var l1 = await Material(analyzerId, test, 50, 1, rules, "LEVEL_1_LOW");
        var l3 = await Material(analyzerId, test, 200, 4, rules, "LEVEL_3_HIGH");
        await AddQc(l1, test, 51, DateTime.UtcNow.AddHours(-2));
        await AddQc(l3, test, 196, DateTime.UtcNow.AddHours(-1));
        var zc = await Json(await Admin.GetAsync($"{Qc}/z-chart?analyzerId={analyzerId}&testCode={test}&days=60"));
        var series = zc["series"]!.AsArray();
        Assert.Equal(3, series.Count);
        Assert.Equal(1.0, D(series.Single(s => S(s!["level"]) == "LEVEL_1_LOW")!["points"]!.AsArray()[0]!["z"]), 3);
        Assert.Equal(-1.0, D(series.Single(s => S(s!["level"]) == "LEVEL_3_HIGH")!["points"]!.AsArray()[0]!["z"]), 3);
        var lockouts = (await Json(await Admin.GetAsync($"{Qc}/lockouts?active=true&analyzerId={analyzerId}"))).AsArray();
        foreach (var l in lockouts) await Doctor.PostAsJsonAsync($"{Qc}/lockouts/{S(l!["id"])}/resolve", new { cause = "Інше", action = "Виявлено зсув, перекалібровано" });
    }

    // ================================================================== FR-QC-016

    [Fact]
    public async Task Chart_event_marks_lot_change_accept_targets_and_cumulative_stats()
    {
        var analyzerId = await NewAnalyzer();
        var test = "GLU"; // калібрування вимагає показник із довідника
        var oldLot = await Material(analyzerId, test, 10, 0.5, new[] { "1_3s" });
        await AddQc(oldLot, test, 10.1, DateTime.UtcNow.AddDays(-12));

        // мітки: калібрування (з виконавцем), ручна подія «ремонт», подія іншого модуля (точка інтеграції)
        await Json(await Doctor.PostAsJsonAsync("/api/v1/lab/calibrations", new { analyzerId, testCode = test, calibratorName = "Cal", calibratorLot = "CL-1", performedAt = DateTime.UtcNow.AddDays(-11), validDays = 30 }));
        await Problem(await Tech.PostAsJsonAsync($"{Qc}/events", new { analyzerId, eventType = "REPAIR", description = "" }), HttpStatusCode.BadRequest);
        var ev = await Json(await Tech.PostAsJsonAsync($"{Qc}/events", new { analyzerId, eventType = "REPAIR", description = "Заміна дозатора", occurredAt = DateTime.UtcNow.AddDays(-10) }));

        // зміна лоту: новий матеріал із тимчасовими цілями
        await Problem(await Tech.PostAsJsonAsync($"{Qc}/materials/{oldLot}/lot-change", new { newLotNumber = "N1", expiryDate = DateTime.UtcNow.AddMonths(8) }), HttpStatusCode.Forbidden);
        var newLot = await Json(await Doctor.PostAsJsonAsync($"{Qc}/materials/{oldLot}/lot-change", new
        {
            newLotNumber = Code("NEW-"), expiryDate = DateTime.UtcNow.AddMonths(8), targets = new[] { new { testCode = test, targetMean = 11.0, targetSd = 0.6 } }
        }));
        var newId = S(newLot["id"]);
        Assert.Equal(oldLot, S(newLot["previousMaterialId"]));
        Assert.True(newLot["targets"]!.AsArray()[0]!["isProvisional"]!.GetValue<bool>());

        var lj = await Json(await Admin.GetAsync($"{Qc}/levey-jennings?materialId={oldLot}&testCode={test}&days=30"));
        var types = lj["events"]!.AsArray().Select(e => S(e!["eventType"])).ToList();
        Assert.Contains("CALIBRATION", types);
        Assert.Contains("REPAIR", types);
        Assert.Contains("CONTROL_LOT_CHANGE", types);
        var cal = lj["events"]!.AsArray().First(e => S(e!["eventType"]) == "CALIBRATION")!;
        Assert.False(string.IsNullOrEmpty(cal["performedBy"]?.GetValue<string>()));
        await Problem(await Tech.DeleteAsync($"{Qc}/events/{S(ev["id"])}"), HttpStatusCode.NoContent);

        // «Прийняти як цілі» — лише після ≥ 20 вимірювань за ≥ 10 серій
        await Problem(await Doctor.PostAsJsonAsync($"{Qc}/materials/{newId}/accept-targets", new { }), HttpStatusCode.Conflict, "QC_LOT_NOT_READY");
        var t0 = DateTime.UtcNow.Date.AddDays(-10);
        for (var i = 0; i < 20; i++)
        {
            await AddQc(newId, test, i % 2 == 0 ? 10.6 : 10.4, t0.AddDays(i / 2).AddHours(8 + i % 2));
            if (i % 2 == 0) await AddQc(oldLot, test, 10.0, t0.AddDays(i / 2).AddHours(9));
        }
        var stats = await Json(await Admin.GetAsync($"{Qc}/materials/{newId}/lot-stats"));
        var st = stats["tests"]!.AsArray()[0]!;
        Assert.Equal(20, st["n"]!.GetValue<int>());
        Assert.Equal(10, st["runs"]!.GetValue<int>());
        Assert.True(st["canAccept"]!.GetValue<bool>());
        Assert.Equal(10, st["parallelPrevious"]!["n"]!.GetValue<int>());

        var accepted = await Json(await Doctor.PostAsJsonAsync($"{Qc}/materials/{newId}/accept-targets", new { deactivatePrevious = true }));
        Assert.Equal("APPROVED", S(accepted["signature"]!["meaning"]));
        var material = await Json(await Admin.GetAsync($"{Qc}/materials/{newId}"));
        var target = material["targets"]!.AsArray()[0]!;
        Assert.Equal(10.5, D(target["targetMean"]), 3);
        Assert.False(target["isProvisional"]!.GetValue<bool>());
        Assert.False((await Json(await Admin.GetAsync($"{Qc}/materials/{oldLot}")))["isActive"]!.GetValue<bool>());
        var audit = await Json(await Admin.GetAsync($"/api/v1/lab/audit?entity=lab_qc_material&entityId={newId}&pageSize=50"));
        Assert.Contains("QC_TARGETS_ACCEPT", audit.ToJsonString());

        // накопичувальна статистика: за весь час, за кожен лот, щомісячний CV
        var cum = await Json(await Admin.GetAsync($"{Qc}/cumulative?analyzerId={analyzerId}&testCode={test}"));
        var level = Assert.Single(cum["levels"]!.AsArray())!;
        Assert.Equal(31, level["allTime"]!["n"]!.GetValue<int>());
        Assert.Equal(2, level["lots"]!.AsArray().Count);
        Assert.NotEmpty(level["monthly"]!.AsArray());
    }

    // ================================================================== FR-TND-031

    [Fact]
    public async Task Range_chart_retrospective_look_back_and_risk_register()
    {
        var analyzerId = await NewAnalyzer();
        var test = await LabFlow.NewCustomTest(_f);
        var materialId = await Material(analyzerId, test, 10, 1, new[] { "1_2s", "1_3s", "2_2s", "R_4s", "4_1s", "10_x" });
        var t0 = DateTime.UtcNow.Date.AddDays(-8).AddHours(8);
        foreach (var (v, i) in new[] { 10.0, 12.0, 11.0, 13.0, 12.0 }.Select((v, i) => (v, i))) await AddQc(materialId, test, v - 1, t0.AddDays(i)); // 9,11,10,12,11 (z до +2: 1_2s на 12)

        var mr = await Json(await Admin.GetAsync($"{Qc}/range-chart?materialId={materialId}&testCode={test}&days=30"));
        Assert.Equal("MR", S(mr["kind"]));
        Assert.Equal(1.5, D(mr["rBar"]), 3);
        Assert.Equal(Math.Round(3.267 * 1.5, 4), D(mr["ucl"]), 3);
        Assert.Equal(4, mr["points"]!.AsArray().Count);
        var r = await Json(await Admin.GetAsync($"{Qc}/range-chart?materialId={materialId}&testCode={test}&days=30&subgroupSize=2"));
        Assert.Equal("R", S(r["kind"]));
        Assert.Equal(2, r["points"]!.AsArray().Count);
        Assert.Equal(2.0, D(r["rBar"]), 3); // |9−11|=2, |10−12|=2
        await Problem(await Admin.GetAsync($"{Qc}/range-chart?materialId={materialId}&testCode={test}&subgroupSize=11"), HttpStatusCode.BadRequest);

        // порушення 1_3s і пацієнтські результати в серії порушення (look-back)
        var order = await LabFlow.ReceivedOrder(_f, new[] { test });
        await LabFlow.Enter(_f, DemoDataSeeder.Technician, order, test, 55.0, analyzerId);
        var bad = await AddQc(materialId, test, 14.5, DateTime.UtcNow.AddMinutes(-1));
        Assert.True(bad["isRejection"]!.GetValue<bool>());
        var retro = await Json(await Admin.GetAsync($"{Qc}/retrospective?analyzerId={analyzerId}&testCode={test}"));
        Assert.Equal(6, retro["totalQcPoints"]!.GetValue<int>());
        Assert.Equal(1, retro["rejections"]!.GetValue<int>());
        Assert.Contains(retro["ruleFrequency"]!.AsArray(), x => S(x!["rule"]) == "1_3s" && x["count"]!.GetValue<int>() == 1);
        Assert.True(retro["runsWithDeviation"]!.GetValue<int>() >= 1);
        var lb = Assert.Single(retro["lookBack"]!.AsArray())!;
        Assert.Equal(S(bad["id"]), S(lb["qcResultId"]));
        Assert.Equal(1, lb["patientResults"]!.GetValue<int>());
        Assert.Equal(1, retro["patientResultsInViolatedRuns"]!.GetValue<int>());
        await Doctor.PostAsJsonAsync($"{Qc}/lockouts/{S(bad["lockoutId"])}/resolve", new { cause = "Інше", action = "Перевірено прилад, контроль у межах" });

        // реєстр ризиків
        await Problem(await Tech.PostAsJsonAsync($"{Qc}/risks", new { testCode = test, risk = "Дрейф калібрування", probability = 3, severity = 4 }), HttpStatusCode.Forbidden);
        await Problem(await Doctor.PostAsJsonAsync($"{Qc}/risks", new { testCode = test, risk = "x", probability = 6, severity = 1 }), HttpStatusCode.BadRequest);
        var risk = await Json(await Doctor.PostAsJsonAsync($"{Qc}/risks", new { testCode = test, analyzerId, risk = "Дрейф калібрування", probability = 3, severity = 5, consequences = "Хибно підвищені результати", measures = "Контроль двічі на зміну" }));
        Assert.Equal(15, risk["score"]!.GetValue<int>());
        Assert.Equal("HIGH", S(risk["level"]));
        var upd = await Json(await Doctor.PutAsJsonAsync($"{Qc}/risks/{S(risk["id"])}", new { testCode = test, analyzerId, risk = "Дрейф калібрування", probability = 2, severity = 5, status = "MITIGATED" }));
        Assert.Equal("MEDIUM", S(upd["level"]));
        Assert.Single((await Json(await Admin.GetAsync($"{Qc}/risks?testCode={test}&status=MITIGATED"))).AsArray());
        await Problem(await Doctor.DeleteAsync($"{Qc}/risks/{S(risk["id"])}"), HttpStatusCode.NoContent);
    }

    // ================================================================== ЗОЯ, зіставність, верифікація методик (FR-TL-001…007, FR-GAP-033)

    [Fact]
    public async Task Eqa_program_round_connector_sample_evaluation_capa_close_and_annual_report()
    {
        var (connectorId, apiKey, _) = await LabFlow.NewConnector(_f);
        var a1 = await LabFlow.NewAnalyzer(_f, connectorId, ("EQGLU", "GLU", 1, 0), ("EQCRE", "CREAT", 1, 0));
        var a2 = await LabFlow.NewAnalyzer(_f, connectorId, ("EQURE", "UREA", 1, 0));

        // FR-TL-001: аналіт без показника ЛІС не зберігається
        await Problem(await Doctor.PostAsJsonAsync($"{Eqa}/programs", new { provider = "Labquality", name = "Біохімія", analytes = new[] { new { testCode = "", analyzerId = a1 } } }), HttpStatusCode.BadRequest);
        await Problem(await Doctor.PostAsJsonAsync($"{Eqa}/programs", new { provider = "Labquality", name = "Біохімія", analytes = new[] { new { testCode = "NO_SUCH_TEST", analyzerId = a1 } } }), HttpStatusCode.BadRequest);
        await Problem(await Tech.PostAsJsonAsync($"{Eqa}/programs", new { provider = "Labquality", name = "Біохімія" }), HttpStatusCode.Forbidden);
        var program = await Json(await Doctor.PostAsJsonAsync($"{Eqa}/programs", new
        {
            provider = "Labquality", name = "Клінічна хімія " + Code(""), participantId = "LQ-1234", contractNumber = "Д-17/2026", roundsPerYear = 4, contactPerson = "Координатор ЗОЯ",
            capaOnRepeatedQuestionable = true,
            analytes = new object[]
            {
                new { testCode = "GLU", analyzerId = a1, providerAnalyteCode = "GLUC", providerUnit = "mmol/L", conversionFactor = 1.0 },
                new { testCode = "CREAT", analyzerId = a1, providerAnalyteCode = "CREA", providerUnit = "mg/dL", conversionFactor = 88.4 },
                new { testCode = "UREA", analyzerId = a2, providerAnalyteCode = "UREA", providerUnit = "mmol/L" }
            }
        }));
        var programId = S(program["id"]);
        Assert.Equal(3, program["analytes"]!.AsArray().Count);
        await Problem(await Doctor.PostAsJsonAsync($"{Eqa}/programs/{programId}/analytes", new { testCode = "GLU", analyzerId = a1 }), HttpStatusCode.BadRequest); // дубль

        // сертифікат участі (файл)
        await Problem(await Doctor.PutAsJsonAsync($"{Eqa}/programs/{programId}/certificate", new { fileName = "cert.pdf", contentType = "application/pdf", contentBase64 = Convert.ToBase64String("%PDF-1.4 test"u8.ToArray()) }), HttpStatusCode.NoContent);
        var cert = await Admin.GetAsync($"{Eqa}/programs/{programId}/certificate");
        Assert.Equal("application/pdf", cert.Content.Headers.ContentType!.MediaType);

        // FR-TL-002: раунд і службові зразки з власним нумератором
        var round = await Json(await Doctor.PostAsJsonAsync($"{Eqa}/rounds", new { programId, roundNumber = "2026-1", dueAt = DateTime.UtcNow.AddDays(2), sampleCodes = new[] { "S-01", "S-02" } }));
        var roundId = S(round["id"]);
        Assert.Equal("OPEN", S(round["status"]));
        Assert.True(round["reminder"]!.GetValue<bool>());
        var s01 = round["samples"]!.AsArray().Single(s => S(s!["sampleCode"]) == "S-01")!;
        Assert.StartsWith("EQA-", S(s01["barcode"]));
        Assert.Equal(3, s01["results"]!.AsArray().Count);
        Assert.Contains((await Json(await Admin.GetAsync($"{Eqa}/reminders")))["dueSoon"]!.AsArray(), r => S(r!["id"]) == roundId);

        // результат із приладу через коннектор за штрихкодом зразка ЗОЯ (без замовлення пацієнта)
        var con = LabFlow.ConnectorClient(_f, apiKey);
        var accepted = await Json(await con.PostAsJsonAsync("/api/v1/lab/connector/results", new
        {
            analyzerId = a1, receivedAt = DateTime.UtcNow, results = new[] { new { barcode = S(s01["barcode"]), analyzerCode = "EQGLU", value = "5.6" } }
        }));
        Assert.Equal(1, accepted["matched"]!.GetValue<int>());
        Assert.Empty(accepted["unmatched"]!.AsArray());
        round = await Json(await Admin.GetAsync($"{Eqa}/rounds/{roundId}"));
        Assert.Equal(5.6, D(Result(round, "S-01", "GLU")["measuredValue"]));
        Assert.Equal("CONNECTOR", S(Result(round, "S-01", "GLU")["valueSource"]));
        Assert.Equal(0, (await Json(await Admin.GetAsync($"/api/v1/lab/orders?search={S(s01["barcode"])}&pageSize=5")))["total"]?.GetValue<int>() ?? 0);

        // ручне внесення, подання провайдеру
        round = await Json(await Tech.PutAsJsonAsync($"{Eqa}/results/{S(Result(round, "S-01", "CREAT")["id"])}", new { measuredValue = 83.0 }));
        round = await Json(await Tech.PutAsJsonAsync($"{Eqa}/results/{S(Result(round, "S-01", "UREA")["id"])}", new { measuredValue = 6.0 }));
        round = await Json(await Tech.PostAsync($"{Eqa}/rounds/{roundId}/submit", null));
        Assert.Equal("SUBMITTED", S(round["status"]));
        Assert.NotNull(round["submittedAt"]);
        await Problem(await Tech.PutAsJsonAsync($"{Eqa}/results/{S(Result(round, "S-01", "UREA")["id"])}", new { measuredValue = 6.1 }), HttpStatusCode.Conflict);

        // FR-TL-003/004: оцінка; без звіту провайдера — «очікує»
        await Problem(await Tech.PostAsJsonAsync($"{Eqa}/rounds/{roundId}/evaluation", new { items = new[] { new { sampleCode = "S-01", analyte = "GLU", assignedValue = 5.0, sigmaPt = 0.25 } } }), HttpStatusCode.Forbidden);
        round = await Json(await Doctor.PostAsJsonAsync($"{Eqa}/rounds/{roundId}/evaluation", new
        {
            inProviderUnits = true,
            items = new object[]
            {
                new { sampleCode = "S-01", analyte = "GLUC", assignedValue = 5.0, sigmaPt = 0.25, peerMean = 5.2, peerSd = 0.2, participants = 120 },
                new { sampleCode = "S-01", analyte = "CREAT", assignedValue = 100 / 88.4, sigmaPt = 5 / 88.4 }, // мг/дл → мкмоль/л × 88,4
                new { sampleCode = "S-01", analyte = "UREA", assignedValue = 7.0, sigmaPt = 0.2, providerEvaluation = "SATISFACTORY" }
            }
        }));
        Assert.Equal("EVALUATED", S(round["status"]));
        var glu = Result(round, "S-01", "GLU");
        Assert.Equal(2.4, D(glu["zScore"]), 2);
        Assert.Equal("QUESTIONABLE", S(glu["evaluation"]));
        Assert.Equal(2.0, D(glu["sdi"]), 2);
        Assert.Equal(12.0, D(glu["deviationPct"]), 2);
        var creat = Result(round, "S-01", "CREAT");
        Assert.Equal(100.0, D(creat["assignedValue"]), 3);
        Assert.Equal(-3.4, D(creat["zScore"]), 2);
        Assert.Equal("UNSATISFACTORY", S(creat["evaluation"]));
        Assert.NotNull(creat["nonconformityId"]);
        Assert.Equal("SATISFACTORY", S(Result(round, "S-01", "UREA")["evaluation"]));
        Assert.Equal("PROVIDER", S(Result(round, "S-01", "UREA")["evaluationBasis"]));
        Assert.Equal("PENDING", S(Result(round, "S-02", "GLU")["evaluation"]));
        var nc = Assert.Single(round["nonconformities"]!.AsArray())!;
        Assert.Equal("OPEN", S(nc["status"]));
        var ncList = await Json(await Admin.GetAsync($"/api/v1/lab/nonconformities?source=EQA&pageSize=500"));
        Assert.Contains(ncList["items"]!.AsArray(), n => S(n!["id"]) == S(nc["id"]) && S(n!["testCode"]) == "CREAT");

        // закрити з відкритою CAPA — 409 EQA_CAPA_OPEN; з обґрунтуванням лікаря — можна
        await Problem(await Doctor.PostAsJsonAsync($"{Eqa}/rounds/{roundId}/close", new { }), HttpStatusCode.Conflict, "EQA_CAPA_OPEN");
        await Problem(await Tech.PostAsJsonAsync($"{Eqa}/rounds/{roundId}/close", new { justification = "x" }), HttpStatusCode.Forbidden);
        round = await Json(await Doctor.PostAsJsonAsync($"{Eqa}/rounds/{roundId}/close", new { justification = "Помилка транскрипції одиниць у бланку провайдера, повтор зразка в межах" }));
        Assert.Equal("CLOSED", S(round["status"]));
        Assert.Contains("транскрипції", S(round["noActionJustification"]));
        Assert.Equal(2, round["signatures"]!.AsArray().Count); // подано (виконав) і закрито (затвердив)

        // другий раунд: імпорт CSV звіту провайдера, повторний сумнівний → тренд і CAPA (налаштування програми)
        var r2 = await Json(await Doctor.PostAsJsonAsync($"{Eqa}/rounds", new { programId, roundNumber = "2026-2", dueAt = DateTime.UtcNow.AddDays(20), sampleCodes = new[] { "S-11" } }));
        var r2Id = S(r2["id"]);
        r2 = await Json(await Tech.PutAsJsonAsync($"{Eqa}/results/{S(Result(r2, "S-11", "GLU")["id"])}", new { measuredValue = 5.55 }));
        await Json(await Tech.PostAsync($"{Eqa}/rounds/{r2Id}/submit", null));
        r2 = await Json(await Doctor.PostAsJsonAsync($"{Eqa}/rounds/{r2Id}/evaluation/import", new { csv = "sampleCode;analyte;assigned;sigmaPt;participants\nS-11;GLU;5,0;0,25;98\n" }));
        var glu2 = Result(r2, "S-11", "GLU");
        Assert.Equal(2.2, D(glu2["zScore"]), 2);
        Assert.Equal("QUESTIONABLE", S(glu2["evaluation"]));
        Assert.NotNull(glu2["nonconformityId"]);
        var gluAnalyte = r2["analytes"]!.AsArray().Single(a => S(a!["testCode"]) == "GLU")!;
        Assert.Contains("Систематичний зсув", S(gluAnalyte["trend"]));
        var history = await Json(await Admin.GetAsync($"{Eqa}/analytes/{S(gluAnalyte["id"])}/history"));
        Assert.Equal(2, history["points"]!.AsArray().Count);
        await Problem(await Doctor.PostAsJsonAsync($"{Eqa}/rounds/{r2Id}/evaluation/import", new { csv = "foo;bar\n1;2" }), HttpStatusCode.BadRequest);

        // прострочений раунд без позначки «подано» — червоний
        var r3 = await Json(await Doctor.PostAsJsonAsync($"{Eqa}/rounds", new { programId, roundNumber = "2026-3", receivedAt = DateTime.UtcNow.AddDays(-20), dueAt = DateTime.UtcNow.AddDays(-1), sampleCodes = new[] { "S-21" } }));
        Assert.True(r3["overdue"]!.GetValue<bool>());
        Assert.Contains((await Json(await Admin.GetAsync($"{Eqa}/reminders")))["overdue"]!.AsArray(), r => S(r!["id"]) == S(r3["id"]));

        // FR-TL-007: річний звіт — частка задовільних по аналітах, z-score за раундами, показники без оцінки, CAPA
        var qcOnlyTest = Code("NA");
        await Json(await Admin.PostAsJsonAsync($"{Qc}/materials", new
        {
            analyzerId = a1, name = "Контроль без ЗОЯ", lotNumber = Code("L"), expiryDate = DateTime.UtcNow.AddMonths(3), targets = new[] { new { testCode = qcOnlyTest, targetMean = 1.0, targetSd = 0.1 } }
        }));
        var report = await Json(await Doctor.GetAsync($"{Eqa}/annual-report?year={DateTime.UtcNow.Year}"));
        Assert.NotNull(report["reportRunId"]);
        var gluRow = report["analytes"]!.AsArray().Single(a => S(a!["testCode"]) == "GLU" && a!["analyzerId"]?.GetValue<string>() == a1)!;
        Assert.Equal(2, gluRow["evaluated"]!.GetValue<int>());
        Assert.Equal(0.0, D(gluRow["satisfactoryPct"]));
        Assert.Equal(2, gluRow["zScores"]!.AsArray().Count);
        Assert.Contains(report["notAssessed"]!.AsArray(), c => S(c) == qcOnlyTest);
        Assert.Contains(report["capa"]!.AsArray(), c => S(c!["id"]) == S(nc["id"]));
        var xlsx = await Doctor.GetAsync($"{Eqa}/annual-report?year={DateTime.UtcNow.Year}&format=xlsx");
        Assert.Equal(HttpStatusCode.OK, xlsx.StatusCode);
        var pdf = await Doctor.GetAsync($"{Eqa}/annual-report?year={DateTime.UtcNow.Year}&format=pdf");
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task Alternative_assessment_with_tea_half_criterion_and_capa()
    {
        var test = await LabFlow.NewCustomTest(_f);
        await Json(await Admin.PostAsJsonAsync($"{Qc}/tea", new { testCode = test, teaPct = 10, source = "OWN", validFrom = DateTime.UtcNow.AddDays(-30) }));
        var ok = await Json(await Doctor.PostAsJsonAsync($"{Eqa}/alternatives", new
        {
            testCode = test, assessmentType = "SAMPLE_EXCHANGE", planFrequency = "раз на 6 місяців", partner = "Лабораторія-партнер",
            samples = new[] { S5("A1", 10, 10.2), S5("A2", 20, 20.5), S5("A3", 30, 29.4), S5("A4", 40, 40.8), S5("A5", 50, 49.0) }
        }));
        Assert.Equal(5.0, D(ok["criterionPct"]));
        Assert.Equal("ACCEPTABLE", S(ok["conclusion"]));
        Assert.Null(ok["nonconformityId"]);
        Assert.All(ok["samples"]!.AsArray(), s => Assert.True(s!["withinCriterion"]!.GetValue<bool>()));

        var bad = await Json(await Doctor.PostAsJsonAsync($"{Eqa}/alternatives", new
        {
            testCode = test, assessmentType = "ARCHIVED_RETEST", samples = new[] { S5("B1", 10, 10.1), S5("B2", 20, 21.6) }
        }));
        Assert.Equal("NOT_ACCEPTABLE", S(bad["conclusion"]));
        Assert.NotNull(bad["nonconformityId"]);
        Assert.False(bad["samples"]!.AsArray()[1]!["withinCriterion"]!.GetValue<bool>());
        Assert.Equal(2, (await Json(await Admin.GetAsync($"{Eqa}/alternatives?testCode={test}"))).AsArray().Count);
        await Problem(await Doctor.PostAsJsonAsync($"{Eqa}/alternatives", new { testCode = test, assessmentType = "TELEPATHY" }), HttpStatusCode.BadRequest);
        await Problem(await Tech.PostAsJsonAsync($"{Eqa}/alternatives", new { testCode = test, assessmentType = "SAMPLE_EXCHANGE" }), HttpStatusCode.Forbidden);

        static object S5(string code, double reference, double our) => new { code, referenceValue = reference, ourValue = our };
    }

    [Fact]
    public async Task Comparability_between_analyzers_bland_altman_tea_half_and_capa()
    {
        var (connectorId, _, _) = await LabFlow.NewConnector(_f);
        var test = await LabFlow.NewCustomTest(_f);
        var a1 = await LabFlow.NewAnalyzer(_f, connectorId, ("CMP1", test, 1, 0));
        var a2 = await LabFlow.NewAnalyzer(_f, connectorId, ("CMP2", test, 1, 0));
        await Json(await Admin.PostAsJsonAsync($"{Qc}/tea", new { testCode = test, teaPct = 10, source = "OWN", validFrom = DateTime.UtcNow.AddDays(-30) }));

        await Problem(await Doctor.PostAsJsonAsync($"{Qc}/comparability", new { testCode = test, referenceAnalyzerId = a1, analyzerIds = new[] { a1 } }), HttpStatusCode.BadRequest);
        var study = await Json(await Doctor.PostAsJsonAsync($"{Qc}/comparability", new { testCode = test, referenceAnalyzerId = a1, analyzerIds = new[] { a2 }, kind = "PERIODIC" }));
        var id = S(study["id"]);
        Assert.Equal(5, study["plannedSamples"]!.GetValue<int>());
        Assert.Equal(5.0, D(study["criterionPct"]));
        Assert.Contains("TEa/2", S(study["criterionSource"]));

        // результат пацієнтського зразка з приладу 1 підтягується за штрихкодом
        var order = await LabFlow.ReceivedOrder(_f, new[] { test });
        await LabFlow.Enter(_f, DemoDataSeeder.Technician, order, test, 42.0, a1);
        var pulled = await Json(await Doctor.PostAsJsonAsync($"{Qc}/comparability/{id}/pull", new { barcodes = new[] { order.Barcodes[0], "NO-SUCH-BC" } }));
        Assert.Equal(1, pulled["pulled"]!.AsArray()[0]!["found"]!.GetValue<int>());
        Assert.Equal(0, pulled["pulled"]!.AsArray()[1]!["found"]!.GetValue<int>());
        var bc = order.Barcodes[0];
        await Json(await Doctor.PostAsJsonAsync($"{Qc}/comparability/{id}/values", new { sampleLabel = bc, analyzerId = a2, value = 43.0 }));
        foreach (var (label, x, y) in new[] { ("P2", 10.0, 10.3), ("P3", 20.0, 20.4), ("P4", 30.0, 30.6), ("P5", 50.0, 53.0) })
        {
            await Json(await Doctor.PostAsJsonAsync($"{Qc}/comparability/{id}/values", new { sampleLabel = label, analyzerId = a1, value = x }));
            study = await Json(await Doctor.PostAsJsonAsync($"{Qc}/comparability/{id}/values", new { sampleLabel = label, analyzerId = a2, value = y }));
        }
        await Problem(await Doctor.PostAsJsonAsync($"{Qc}/comparability/{id}/values", new { sampleLabel = "P9", analyzerId = "foreign", value = 1.0 }), HttpStatusCode.BadRequest);

        var samples = study["samples"]!.AsArray();
        Assert.Equal(5, samples.Count);
        var fromLis = samples.Single(s => S(s!["sampleLabel"]) == bc)!;
        Assert.Equal(42.0, D(fromLis["referenceValue"]));
        var p5 = samples.Single(s => S(s!["sampleLabel"]) == "P5")!["values"]!.AsArray()[0]!;
        Assert.Equal(6.0, D(p5["diffPct"]), 2);
        Assert.True(p5["exceeds"]!.GetValue<bool>()); // > TEa/2 підсвічено
        var ba = study["comparisons"]!.AsArray()[0]!["blandAltman"]!;
        Assert.Equal(5, ba["n"]!.GetValue<int>());
        Assert.True(D(ba["upperLoa"]) > D(ba["meanDiff"]));
        Assert.Equal("NOT_ACCEPTABLE", S(study["suggestedConclusion"]));

        var concluded = await Json(await Doctor.PostAsJsonAsync($"{Qc}/comparability/{id}/conclude", new { comment = "Розбіжність на високих концентраціях" }));
        Assert.Equal("NOT_ACCEPTABLE", S(concluded["status"]));
        Assert.NotNull(concluded["nonconformityId"]);
        Assert.Single(concluded["signatures"]!.AsArray());
        await Problem(await Doctor.PostAsJsonAsync($"{Qc}/comparability/{id}/values", new { sampleLabel = "P2", analyzerId = a2, value = 10.0 }), HttpStatusCode.Conflict);
        await Problem(await Tech.PostAsJsonAsync($"{Qc}/comparability", new { testCode = test, referenceAnalyzerId = a1, analyzerIds = new[] { a2 } }), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Method_verification_record_blocks_acceptance_until_criteria_met()
    {
        var test = await LabFlow.NewCustomTest(_f);
        var analyzerId = _f.AnalyzerId(DemoDataSeeder.MindrayCode);
        await Problem(await Doctor.PostAsJsonAsync($"{Qc}/method-validations", new { kind = "VERIFICATION", subject = "NEW_REAGENT_LOT", testCode = test }), HttpStatusCode.BadRequest);
        await Problem(await Tech.PostAsJsonAsync($"{Qc}/method-validations", new { kind = "VERIFICATION", subject = "NEW_METHOD", testCode = test }), HttpStatusCode.Forbidden);

        var created = await Json(await Doctor.PostAsJsonAsync($"{Qc}/method-validations", new
        {
            kind = "VERIFICATION", subject = "NEW_METHOD", testCode = test, analyzerId, methodName = "Ензиматичний метод",
            parameters = new object[]
            {
                new { parameter = "REPEATABILITY_CV", label = "Повторюваність, CV %", measured = 2.5, acceptance = 3.0, unit = "%", comparison = "LE" },
                new { parameter = "BIAS", label = "Зміщення, %", measured = 4.0, acceptance = 3.0, unit = "%", comparison = "LE" },
                new { parameter = "LINEARITY", label = "Лінійність, r", measured = 0.998, acceptance = 0.995, comparison = "GE" }
            }
        }));
        var v = created["validation"]!;
        var id = S(v["id"]);
        Assert.Equal("IN_PROGRESS", S(v["status"]));
        var ps = v["parameters"]!.AsArray();
        Assert.True(ps[0]!["passed"]!.GetValue<bool>());
        Assert.False(ps[1]!["passed"]!.GetValue<bool>());
        Assert.True(ps[2]!["passed"]!.GetValue<bool>());

        await Problem(await Doctor.PostAsJsonAsync($"{Qc}/method-validations/{id}/complete", new { decision = "ACCEPTED" }), HttpStatusCode.Conflict, "MV_CRITERIA_FAILED");
        var status = await Json(await Admin.GetAsync($"{Qc}/method-validations/status?testCode={test}&analyzerId={analyzerId}"));
        Assert.False(status["validated"]!.GetValue<bool>());
        Assert.Equal(id, S(status["inProgressId"]));

        await Json(await Doctor.PutAsJsonAsync($"{Qc}/method-validations/{id}", new
        {
            kind = "VERIFICATION", subject = "NEW_METHOD", testCode = test, analyzerId,
            parameters = new object[]
            {
                new { parameter = "REPEATABILITY_CV", measured = 2.5, acceptance = 3.0, comparison = "LE" },
                new { parameter = "BIAS", measured = 2.1, acceptance = 3.0, comparison = "LE" }
            }
        }));
        var done = await Json(await Doctor.PostAsJsonAsync($"{Qc}/method-validations/{id}/complete", new { conclusion = "Методику верифіковано, допущено до роботи" }));
        Assert.Equal("ACCEPTED", S(done["validation"]!["status"]));
        Assert.Equal("APPROVED", S(Assert.Single(done["signatures"]!.AsArray())!["meaning"]));
        status = await Json(await Admin.GetAsync($"{Qc}/method-validations/status?testCode={test}&analyzerId={analyzerId}"));
        Assert.True(status["validated"]!.GetValue<bool>());
        await Problem(await Doctor.PutAsJsonAsync($"{Qc}/method-validations/{id}", new { kind = "VERIFICATION", subject = "NEW_METHOD", testCode = test }), HttpStatusCode.Conflict);
        Assert.Single((await Json(await Admin.GetAsync($"{Qc}/method-validations?testCode={test}"))).AsArray());
    }
}
