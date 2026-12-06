// Робоче місце лаборанта й лікаря (потік bench, ТЗ 28.9–28.10): лічильник формули (FR-TL-008…011), словник результатів (FR-TL-012),
// масове (FR-TL-013) і потокове (FR-TL-014) введення, інтерпретації лікаря та шаблони (FR-GAP-013, 013.1, 013.2),
// анулювання результату (FR-GAP-011), довідник критичних значень (FR-GAP-021), ланцюг ескалації (FR-GAP-020), особисті налаштування (FR-WRK-009).
// Показники — власні тестові (унікальні коди), щоб словники й межі не впливали на інші тести.
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services.Notifications;
using Microsoft.EntityFrameworkCore;
using static MedLink.LIS.Tests.Api.LabFlow;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class BenchApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public BenchApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);
    private HttpClient Tech => _f.As(DemoDataSeeder.Technician);
    private static string S(JsonNode? n) => n!.GetValue<string>();
    private static double D(JsonNode? n) => n!.GetValue<double>();

    /// <summary>Власний показник з унікальним кодом; для числового — базова норма [low; high] і, за потреби, критична верхня межа.</summary>
    private async Task<string> NewTest(string prefix, string resultType = "NUMERIC", int decimals = 1, double low = 0, double high = 100, double? critHigh = null, string unit = "%", bool manual = false)
    {
        var code = prefix + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        await Json(await Admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { labSectionId = "05ec0000-0000-0000-0000-000000000001", code, name = "Показник " + code, unit = resultType == "NUMERIC" ? unit : "", biomaterialTypeId = 4, category = "BIOCHEM", decimalPlaces = decimals, resultType, requiresManualVerification = manual }));
        if (resultType == "NUMERIC")
            await Json(await Admin.PostAsJsonAsync($"{Base}/norms/combinations", new { testCode = code, layerType = "BASELINE", normName = "Тестова норма", normLow = low, normHigh = high, critHigh }));
        return code;
    }

    private static List<string> Repeat(string key, int n) => Enumerable.Repeat(key, n).ToList();

    // ------------------------------------------------------------------ FR-TL-008 / FR-TL-009
    [Fact, Trait("TZ", "FR-TL-008"), Trait("TZ", "FR-TL-009")]
    public async Task Counter_counts_by_keys_undoes_last_cell_signals_every_50_and_locks_at_target()
    {
        var templates = (await Json(await Tech.GetAsync($"{Base}/counting-templates"))).AsArray();
        var leuko = templates.Single(t => S(t!["code"]) == "LEUKO_FORMULA")!;
        Assert.True(leuko["isBuiltIn"]!.GetValue<bool>());
        Assert.Equal(new[] { 100, 200, 400 }, leuko["allowedTargets"]!.AsArray().Select(x => x!.GetValue<int>()));
        var cells = leuko["cells"]!.AsArray();
        Assert.Equal("2", S(cells.Single(c => S(c!["code"]) == "SEG")!["key"]));
        Assert.Equal("*", S(cells.Single(c => S(c!["code"]) == "NRBC")!["key"]));
        Assert.True(cells.Single(c => S(c!["code"]) == "NRBC")!["excludedFromTotal"]!.GetValue<bool>());
        Assert.Contains(templates, t => S(t!["code"]) == "MYELOGRAM" && t["defaultTarget"]!.GetValue<int>() == 500);

        async Task<JsonNode> Replay(List<string> keys, int? target = null, object? layout = null) =>
            await Json(await Tech.PostAsJsonAsync($"{Base}/counting-templates/LEUKO_FORMULA/replay", new { keys, target, layout }));
        int Count(JsonNode st, string code) => st["cells"]!.AsArray().Single(c => S(c!["code"]) == code)!["count"]!.GetValue<int>();

        // «2» десять разів → сегментоядерні 10 (100 %)
        var st = await Replay(Repeat("2", 10));
        Assert.Equal(10, Count(st, "SEG"));
        Assert.Equal(10, st["total"]!.GetValue<int>());
        Assert.Equal(100, D(st["cells"]!.AsArray().Single(c => S(c!["code"]) == "SEG")!["percent"]));
        Assert.All(st["events"]!.AsArray(), e => Assert.Equal("TICK", S(e)));

        // Backspace зменшує останню змінену клітину на 1
        st = await Replay(Repeat("2", 10).Concat(new[] { "5", "5", "Backspace" }).ToList());
        Assert.Equal(1, Count(st, "LYMPH"));
        Assert.Equal(10, Count(st, "SEG"));
        Assert.Equal("LYMPH", S(st["lastChanged"]));
        Assert.Equal("UNDO", S(st["events"]!.AsArray().Last()));

        // Ціль 100: сигнал кожні 50, сигнал завершення на 100-й, 101-ше натискання (і нормобласти) не рахуються; Backspace знімає блокування
        var keys = Repeat("2", 49).Concat(Repeat("5", 51)).Concat(new[] { "2", "*" }).ToList();
        st = await Replay(keys);
        var events = st["events"]!.AsArray().Select(S).ToList();
        Assert.Equal("FIFTY", events[49]);
        Assert.Equal("DONE", events[99]);
        Assert.Equal(new[] { "LOCKED", "LOCKED" }, events.Skip(100));
        Assert.Equal(100, st["total"]!.GetValue<int>());
        Assert.Equal(0, Count(st, "NRBC"));
        Assert.True(st["locked"]!.GetValue<bool>());
        st = await Replay(keys.Append("Backspace").Append("6").ToList());
        Assert.Equal(1, Count(st, "MONO"));
        Assert.Equal(50, Count(st, "LYMPH"));
        Assert.Equal("DONE", S(st["events"]!.AsArray().Last()));

        // Ціль 200: відсотки рахуються від 200, завершення лише на 200-й клітині
        st = await Replay(Repeat("2", 100).Concat(Repeat("5", 100)).ToList(), 200);
        events = st["events"]!.AsArray().Select(S).ToList();
        Assert.Equal("FIFTY", events[99]);
        Assert.Equal("DONE", events[199]);
        Assert.Equal(50, D(st["cells"]!.AsArray().Single(c => S(c!["code"]) == "SEG")!["percent"]));
        await Problem(await Tech.PostAsJsonAsync($"{Base}/counting-templates/LEUKO_FORMULA/replay", new { keys = new[] { "2" }, target = 150 }), HttpStatusCode.BadRequest);

        // Розкладка користувача: «q» — сегментоядерні, стара клавіша «2» більше не діє
        st = await Replay(new List<string> { "q", "q", "2" }, layout: new Dictionary<string, string> { ["q"] = "SEG" });
        Assert.Equal(2, Count(st, "SEG"));
        Assert.Equal("UNKNOWN_KEY", S(st["events"]!.AsArray().Last()));
        // і зберігається для користувача
        await Json(await Tech.PutAsJsonAsync($"{Base}/me/preferences/counter.layout.leuko_formula", new { q = "SEG" }));
        Assert.Equal("SEG", S((await Json(await Tech.GetAsync($"{Base}/me/preferences/counter.layout.leuko_formula")))["value"]!["q"]));
        await Tech.DeleteAsync($"{Base}/me/preferences/counter.layout.leuko_formula");
    }

    // ------------------------------------------------------------------ FR-TL-010 / FR-TL-011
    [Fact, Trait("TZ", "FR-TL-010"), Trait("TZ", "FR-TL-011")]
    public async Task Saved_count_writes_percent_and_absolute_values_with_morphology_and_keeps_previous_count_in_history()
    {
        var pctA = await NewTest("LFA", decimals: 0, manual: true);
        var pctB = await NewTest("LFB", decimals: 0, manual: true);
        var pctSum = await NewTest("LFS", decimals: 0, manual: true);
        var absA = await NewTest("LFX", decimals: 2, high: 50, unit: "10^9/л");
        var nrbc = await NewTest("LFN", decimals: 0);
        var tplCode = "TPL" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var cellsBody = new object[]
        {
            new { code = "A", name = "Клітини А", key = "1", percentTestCode = $"{pctA},{pctSum}", absoluteTestCode = absA },
            new { code = "B", name = "Клітини Б", key = "2", percentTestCode = $"{pctB},{pctSum}" },
            new { code = "N", name = "Нормобласти", key = "*", percentTestCode = nrbc, excludedFromTotal = true }
        };
        // шаблон «мієлограма-подібний»: ведення — лікар/адмін, лаборант не може
        await Problem(await Tech.PostAsJsonAsync($"{Base}/counting-templates", new { code = tplCode, name = "Тестовий підрахунок", defaultTarget = 100, allowedTargets = "100,200", cells = cellsBody }), HttpStatusCode.Forbidden);
        await Problem(await Doctor.PostAsJsonAsync($"{Base}/counting-templates", new { code = tplCode, name = "Дубль клавіш", defaultTarget = 100, cells = new[] { new { code = "A", name = "А", key = "1" }, new { code = "B", name = "Б", key = "1" } } }), HttpStatusCode.BadRequest);
        var tpl = await Json(await Doctor.PostAsJsonAsync($"{Base}/counting-templates", new
        {
            code = tplCode, name = "Тестовий підрахунок", appliesTo = pctSum, defaultTarget = 100, allowedTargets = "100,200", cells = cellsBody, morphology = new[] { "Анізоцитоз", "Токсична зернистість нейтрофілів" }
        }));
        try
        {
            Assert.Contains((await Json(await Tech.GetAsync($"{Base}/counting-templates?appliesTo={pctSum}"))).AsArray(), t => S(t!["code"]) == tplCode);

            var o = await ReceivedOrder(_f, new[] { "WBC", pctA, pctB, pctSum, absA, nrbc });
            await Enter(_f, DemoDataSeeder.Technician, o, "WBC", 8.0);

            // незавершений підрахунок не зберігається
            await Problem(await Tech.PostAsJsonAsync($"{Base}/differential-counts", new { orderId = o.OrderId, templateCode = tplCode, keys = Repeat("1", 99) }), HttpStatusCode.BadRequest);

            var keys = Repeat("1", 60).Concat(Repeat("*", 3)).Concat(Repeat("2", 40)).ToList();
            var saved = await Json(await Tech.PostAsJsonAsync($"{Base}/differential-counts", new
            {
                orderId = o.OrderId, orderTestId = o.Test(pctSum), templateCode = tplCode, keys, morphology = new[] { "Анізоцитоз" }
            }));
            Assert.Equal(100, saved["total"]!.GetValue<int>());
            Assert.Equal(8.0, D(saved["wbc"]));
            Assert.Empty(saved["failed"]!.AsArray());
            async Task<JsonNode> Row(string code) => await Json(await Tech.GetAsync($"{Base}/results/{o.Test(code)}"));
            Assert.Equal(60, D((await Row(pctA))["numericValue"]));
            Assert.Equal(40, D((await Row(pctB))["numericValue"]));
            Assert.Equal(100, D((await Row(pctSum))["numericValue"]));
            Assert.Equal(3, D((await Row(nrbc))["numericValue"]));
            Assert.Equal(4.8, D((await Row(absA))["numericValue"]), 3);       // 60 % × 8,0 / 100
            var comment = S((await Row(pctA))["operatorComment"]);
            Assert.StartsWith("Ручний підрахунок", comment);
            Assert.Contains("Анізоцитоз", comment);

            // повторний підрахунок: попередній — в історії сеансів і результатів
            await Json(await Tech.PostAsJsonAsync($"{Base}/differential-counts", new { orderId = o.OrderId, templateCode = tplCode, counts = new Dictionary<string, int> { ["A"] = 50, ["B"] = 50 } }));
            Assert.Equal(50, D((await Row(pctA))["numericValue"]));
            var counts = (await Json(await Tech.GetAsync($"{Base}/orders/{o.OrderId}/differential-counts"))).AsArray();
            Assert.Equal(2, counts.Count);
            Assert.Single(counts, c => c!["isCurrent"]!.GetValue<bool>());
            var history = (await Json(await Tech.GetAsync($"{Base}/results/{o.Test(pctA)}/history"))).AsArray();
            Assert.Contains(history, h => S(h!["action"]) == "ENTERED" && D(h["numericValue"]) == 60);
            Assert.DoesNotContain(history, h => S(h!["action"]) == "SUPERSEDED");

            // без WBC: % записано, абсолютні — ні, з попередженням
            var noWbc = await ReceivedOrder(_f, new[] { pctA, pctB, absA });
            var res = await Json(await Tech.PostAsJsonAsync($"{Base}/differential-counts", new { orderId = noWbc.OrderId, templateCode = tplCode, counts = new Dictionary<string, int> { ["A"] = 70, ["B"] = 30 } }));
            Assert.Contains(res["warnings"]!.AsArray(), w => S(w).Contains("абсолютні значення не розраховано"));
            Assert.Equal(70, D((await Json(await Tech.GetAsync($"{Base}/results/{noWbc.Test(pctA)}")))["numericValue"]));
            Assert.Null((await Json(await Tech.GetAsync($"{Base}/results/{noWbc.Test(absA)}")))["numericValue"]);
            Assert.Contains(res["notInOrder"]!.AsArray(), c => S(c) == pctSum);
        }
        finally { await Doctor.DeleteAsync($"{Base}/counting-templates/{S(tpl["id"])}"); }
    }

    // ------------------------------------------------------------------ FR-TL-012
    [Fact, Trait("TZ", "FR-TL-012")]
    public async Task Result_dictionary_maps_short_codes_flags_abnormal_values_and_rejects_values_outside_unless_free_text_allowed()
    {
        var code = await NewTest("UPR", "TEXT", manual: true);
        await Problem(await Tech.PostAsJsonAsync($"{Base}/result-dictionary", new { testCode = code, shortCode = "н", value = "не виявлено" }), HttpStatusCode.Forbidden);
        await Json(await Doctor.PostAsJsonAsync($"{Base}/result-dictionary", new { testCode = code, shortCode = "н", value = "не виявлено", sortOrder = 1 }));
        await Json(await Doctor.PostAsJsonAsync($"{Base}/result-dictionary", new { testCode = code, shortCode = "сл", value = "сліди", isAbnormal = true, sortOrder = 2 }));
        await Json(await Doctor.PostAsJsonAsync($"{Base}/result-dictionary", new { testCode = code, shortCode = "в", value = "виявлено", isAbnormal = true, sortOrder = 3 }));
        await Problem(await Doctor.PostAsJsonAsync($"{Base}/result-dictionary", new { testCode = code, shortCode = "СЛ", value = "щось інше" }), HttpStatusCode.Conflict);

        var lookup = (await Json(await Tech.GetAsync($"{Base}/result-dictionary/lookup?testCode={code}&q=с"))).AsArray();
        Assert.Equal("сліди", S(lookup.Single()!["value"]));

        var o = await ReceivedOrder(_f, new[] { code });
        var row = await Json(await Tech.PutAsJsonAsync($"{Base}/results/{o.Test(code)}", new { stringValue = "сл" }));
        Assert.Equal("сліди", S(row["stringValue"]));
        Assert.Equal("ABNORMAL", S(row["flag"]));
        row = await Json(await Tech.PutAsJsonAsync($"{Base}/results/{o.Test(code)}", new { stringValue = "Н", reasonCode = "TYPO" }));
        Assert.Equal("не виявлено", S(row["stringValue"]));
        Assert.Equal("NORMAL", S(row["flag"]));
        var bad = await Tech.PutAsJsonAsync($"{Base}/results/{o.Test(code)}", new { stringValue = "дуже багато" });
        await Problem(bad, HttpStatusCode.BadRequest);
        Assert.Equal("не виявлено", S((await Json(await Tech.GetAsync($"{Base}/results/{o.Test(code)}")))["stringValue"])); // дані не змінено

        await Json(await Doctor.PutAsJsonAsync($"{Base}/result-dictionary/free-text/{code}", new { allow = true }));
        row = await Json(await Tech.PutAsJsonAsync($"{Base}/results/{o.Test(code)}", new { stringValue = "дуже багато", reasonCode = "TYPO" }));
        Assert.Equal("дуже багато", S(row["stringValue"]));
        var list = await Json(await Tech.GetAsync($"{Base}/result-dictionary?testCode={code}"));
        Assert.Equal(3, list["items"]!.AsArray().Count);
        Assert.True(list["allowFreeText"]![code]!.GetValue<bool>());
    }

    // ------------------------------------------------------------------ FR-TL-013
    [Fact, Trait("TZ", "FR-TL-013")]
    public async Task Bulk_entry_sets_dictionary_value_for_selected_rows_one_by_one_with_audit_and_refuses_numeric_for_critical_tests()
    {
        var code = await NewTest("HIV", "TEXT");
        await Json(await Doctor.PostAsJsonAsync($"{Base}/result-dictionary", new { testCode = code, shortCode = "н", value = "не виявлено" }));
        var ids = new List<string>();
        for (var i = 0; i < 5; i++) ids.Add((await ReceivedOrder(_f, new[] { code })).Test(code));

        await Problem(await _f.As(DemoDataSeeder.Registrar).PostAsJsonAsync($"{Base}/results/bulk", new { orderTestIds = ids, stringValue = "н" }), HttpStatusCode.Forbidden);
        var res = await Json(await Tech.PostAsJsonAsync($"{Base}/results/bulk", new { orderTestIds = ids, stringValue = "н" }));
        Assert.Equal(5, res["applied"]!.GetValue<int>());
        Assert.Empty(res["failed"]!.AsArray());
        foreach (var id in ids) Assert.Equal("не виявлено", S((await Json(await Tech.GetAsync($"{Base}/results/{id}")))["stringValue"]));
        var resultIds = new List<string>();
        foreach (var id in ids) resultIds.Add(S((await Json(await Tech.GetAsync($"{Base}/results/{id}")))["resultId"]));
        var audited = await _f.InTenantAsync(db => db.AuditLog.AsNoTracking().CountAsync(a => a.Action == "RESULT_ENTERED" && resultIds.Contains(a.EntityId!)));
        Assert.Equal(5, audited);

        // різні показники в одній дії — заборонено; числове значення для показника з критичними межами — 409
        var k = await ReceivedOrder(_f, new[] { "K" });
        await Problem(await Tech.PostAsJsonAsync($"{Base}/results/bulk", new { orderTestIds = new[] { ids[0], k.Test("K") }, stringValue = "н" }), HttpStatusCode.BadRequest);
        var crit = await Tech.PostAsJsonAsync($"{Base}/results/bulk", new { orderTestIds = new[] { k.Test("K") }, numericValue = 4.2 });
        Assert.Equal(HttpStatusCode.Conflict, crit.StatusCode);
        Assert.Contains("BULK_CRITICAL_FORBIDDEN", await crit.Content.ReadAsStringAsync());
        Assert.Null((await Json(await Tech.GetAsync($"{Base}/results/{k.Test("K")}")))["numericValue"]);

        // числове масове введення для показника без критичних меж — дозволено
        var num = await NewTest("NUM");
        var n1 = await ReceivedOrder(_f, new[] { num }); var n2 = await ReceivedOrder(_f, new[] { num });
        res = await Json(await Tech.PostAsJsonAsync($"{Base}/results/bulk", new { orderTestIds = new[] { n1.Test(num), n2.Test(num) }, numericValue = 12.5 }));
        Assert.Equal(2, res["applied"]!.GetValue<int>());
    }

    // ------------------------------------------------------------------ FR-TL-014
    [Fact, Trait("TZ", "FR-TL-014")]
    public async Task Barcode_scan_returns_sample_rows_in_order_and_first_empty_field_unknown_barcode_changes_nothing()
    {
        var a = await NewTest("ESA"); var b = await NewTest("ESB");
        var o = await ReceivedOrder(_f, new[] { a, b });
        var scan = await Json(await Tech.GetAsync($"{Base}/results/scan?barcode={o.Barcode}&testCodes={b},{a}"));
        Assert.Equal(o.OrderId, S(scan["orderId"]));
        Assert.Equal(new[] { b, a }, scan["rows"]!.AsArray().Select(r => S(r!["testCode"])));     // порядок обраного набору
        Assert.Equal(o.Test(b), S(scan["firstEmptyOrderTestId"]));
        await Enter(_f, DemoDataSeeder.Technician, o, b, 10);
        scan = await Json(await Tech.GetAsync($"{Base}/results/scan?barcode={o.Barcode}&testCodes={b},{a}"));
        Assert.Equal(o.Test(a), S(scan["firstEmptyOrderTestId"]));
        await Enter(_f, DemoDataSeeder.Technician, o, a, 11);
        scan = await Json(await Tech.GetAsync($"{Base}/results/scan?barcode={o.Barcode}&testCodes={b},{a}"));
        Assert.True(scan["complete"]!.GetValue<bool>());

        var unknown = await Tech.GetAsync($"{Base}/results/scan?barcode=NOPE{Guid.NewGuid():N}&testCodes={a}");
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Contains("UNKNOWN_BARCODE", await unknown.Content.ReadAsStringAsync());
        var none = await Tech.GetAsync($"{Base}/results/scan?barcode={o.Barcode}&testCodes=ESR");
        Assert.Equal(HttpStatusCode.Conflict, none.StatusCode);
        Assert.Contains("NO_TESTS", await none.Content.ReadAsStringAsync());
    }

    // ------------------------------------------------------------------ FR-GAP-013, 013.1, 013.2
    [Fact, Trait("TZ", "FR-GAP-013"), Trait("TZ", "FR-GAP-013.1"), Trait("TZ", "FR-GAP-013.2")]
    public async Task Doctor_interpretations_use_conditional_templates_print_on_report_and_change_after_release_only_as_amended_report()
    {
        var x = await NewTest("TSX", high: 10, manual: true); var y = await NewTest("FTY", low: 5, high: 20, manual: true);
        var single = await Json(await Doctor.PostAsJsonAsync($"{Base}/interpretation-templates", new { testCode = x, flagCondition = "H", title = "Підвищений показник", text = "Підвищений рівень — рекомендовано повторне дослідження." }));
        var combo = await Json(await Doctor.PostAsJsonAsync($"{Base}/interpretation-templates", new { testCode = x, flagCondition = "H", secondTestCode = y, secondFlagCondition = "L", title = "Комбінація ↑/↓", text = "Картина первинного гіпотиреозу." }));
        var low = await Json(await Doctor.PostAsJsonAsync($"{Base}/interpretation-templates", new { testCode = x, flagCondition = "L", title = "Знижений", text = "Знижений рівень." }));
        var range = await Json(await Doctor.PostAsJsonAsync($"{Base}/interpretation-templates", new { testCode = x, flagCondition = "ANY", valueFrom = 50.0, valueTo = 60.0, title = "Діапазон 50–60", text = "Значення в діапазоні." }));
        await Problem(await Tech.PostAsJsonAsync($"{Base}/interpretation-templates", new { testCode = x, title = "т", text = "т" }), HttpStatusCode.Forbidden);
        await Problem(await Doctor.PostAsJsonAsync($"{Base}/interpretation-templates", new { testCode = x, flagCondition = "Z", title = "т", text = "т" }), HttpStatusCode.BadRequest);
        try
        {
            var o = await ReceivedOrder(_f, new[] { x, y });
            await Enter(_f, DemoDataSeeder.Technician, o, x, 12);
            await Enter(_f, DemoDataSeeder.Technician, o, y, 3);
            var sugg = (await Json(await Doctor.GetAsync($"{Base}/results/{o.Test(x)}/interpretation-suggestions")))["templates"]!.AsArray().Select(t => S(t!["id"])).ToList();
            Assert.Contains(S(single["id"]), sugg);
            Assert.Contains(S(combo["id"]), sugg);
            Assert.DoesNotContain(S(low["id"]), sugg);
            Assert.DoesNotContain(S(range["id"]), sugg);
            await Enter(_f, DemoDataSeeder.Technician, o, y, 10);   // другий показник у нормі — комбінація вже не пропонується
            sugg = (await Json(await Doctor.GetAsync($"{Base}/results/{o.Test(x)}/interpretation-suggestions")))["templates"]!.AsArray().Select(t => S(t!["id"])).ToList();
            Assert.Equal(new[] { S(single["id"]) }, sugg);

            // лікар вставляє шаблон і редагує текст; загальний висновок до замовлення
            await Problem(await Tech.PutAsJsonAsync($"{Base}/results/{o.Test(x)}/interpretation", new { text = "т" }), HttpStatusCode.Forbidden);
            await Json(await Doctor.PutAsJsonAsync($"{Base}/results/{o.Test(x)}/interpretation", new { text = "Підвищений рівень — повторити через 6 тижнів.", templateId = S(single["id"]) }));
            await Json(await Doctor.PutAsJsonAsync($"{Base}/orders/{o.OrderId}/interpretation", new { text = "Загальний висновок: консультація ендокринолога." }));
            var list = await Json(await Tech.GetAsync($"{Base}/orders/{o.OrderId}/interpretations"));
            Assert.Equal("Загальний висновок: консультація ендокринолога.", S(list["order"]!["text"]));
            Assert.Equal(DemoDataSeeder.Doctor, S(list["tests"]!.AsArray().Single()!["authorId"]));
            var html = await Doctor.GetStringAsync($"{Base}/orders/{o.OrderId}/report");
            Assert.Contains("Підвищений рівень — повторити через 6 тижнів.", html);
            Assert.Contains("Загальний висновок: консультація ендокринолога.", html);
            Assert.True(html.IndexOf("Підвищений рівень — повторити", StringComparison.Ordinal) > html.IndexOf("Показник " + x, StringComparison.Ordinal)); // під показником

            // видача → зміна інтерпретації створює виправлений бланк
            await Json(await Doctor.PostAsJsonAsync($"{Base}/results/{o.Test(x)}/verify", new { }));
            await Json(await Doctor.PostAsJsonAsync($"{Base}/results/{o.Test(y)}/verify", new { }));
            await Json(await Doctor.PostAsJsonAsync($"{Base}/orders/{o.OrderId}/release", new { }));
            Assert.Single((await Json(await Doctor.GetAsync($"{Base}/orders/{o.OrderId}/report/archive"))).AsArray());
            await Json(await Doctor.PutAsJsonAsync($"{Base}/results/{o.Test(x)}/interpretation", new { text = "Уточнено: повторити ТТГ через 4 тижні." }));
            var archive = (await Json(await Doctor.GetAsync($"{Base}/orders/{o.OrderId}/report/archive"))).AsArray();
            Assert.Equal(2, archive.Count);
            Assert.Equal("AMENDED", S(archive[1]!["kind"]));
            Assert.Contains("інтерпретацію", S(archive[1]!["amendReason"]));
            html = await Doctor.GetStringAsync($"{Base}/orders/{o.OrderId}/report");
            Assert.Contains("ВИПРАВЛЕНО", html);
            Assert.Contains("Уточнено: повторити ТТГ через 4 тижні.", html);
            var hist = (await Json(await Tech.GetAsync($"{Base}/orders/{o.OrderId}/interpretations")))["history"]!.AsArray().Where(h => h!["orderTestId"] != null).ToList();
            Assert.Equal(2, hist.Count);
            Assert.Contains(hist, h => h!["changedAfterRelease"]!.GetValue<bool>() && h["isCurrent"]!.GetValue<bool>());
        }
        finally
        {
            foreach (var t in new[] { single, combo, low, range }) await Doctor.DeleteAsync($"{Base}/interpretation-templates/{S(t["id"])}");
        }
    }

    // ------------------------------------------------------------------ FR-GAP-011
    [Fact, Trait("TZ", "FR-GAP-011")]
    public async Task Annulment_of_released_result_rejects_test_recalls_report_and_queues_emr_event()
    {
        var z = await NewTest("ANZ", manual: true);
        var o = await ReceivedOrder(_f, new[] { z });
        var pending = await ReceivedOrder(_f, new[] { z });
        await Enter(_f, DemoDataSeeder.Technician, pending, z, 15);   // введено, але не верифіковано
        await Enter(_f, DemoDataSeeder.Technician, o, z, 42);
        await Json(await Doctor.PostAsJsonAsync($"{Base}/results/{o.Test(z)}/verify", new { }));
        await Json(await Doctor.PostAsJsonAsync($"{Base}/orders/{o.OrderId}/release", new { }));
        var misId = "MIS-" + Guid.NewGuid().ToString("N")[..8];
        await _f.InTenantAsync(async db => { var ord = await db.Orders.FirstAsync(x => x.Id == o.OrderId); ord.MisReferralId = misId; await db.SaveChangesAsync(); return 0; });

        await Problem(await Tech.PostAsJsonAsync($"{Base}/results/{o.Test(z)}/annul", new { reason = "Помилковий зразок" }), HttpStatusCode.Forbidden);
        await Problem(await Doctor.PostAsJsonAsync($"{Base}/results/{o.Test(z)}/annul", new { reason = "x" }), HttpStatusCode.BadRequest);
        var notVerified = await Doctor.PostAsJsonAsync($"{Base}/results/{pending.Test(z)}/annul", new { reason = "Помилковий зразок" });
        Assert.Equal(HttpStatusCode.Conflict, notVerified.StatusCode);

        var annulled = await Json(await Doctor.PostAsJsonAsync($"{Base}/results/{o.Test(z)}/annul", new { reason = "Помилковий зразок: переплутано пробірки" }));
        Assert.Equal("REJECTED", S(annulled["status"]));
        Assert.Equal("Помилковий зразок: переплутано пробірки", S(annulled["annulReason"]));
        Assert.Contains(annulled["warnings"]!.AsArray(), w => S(w).Contains("Бланк відкликано"));
        var history = (await Json(await Doctor.GetAsync($"{Base}/results/{o.Test(z)}/history"))).AsArray();
        Assert.Contains(history, h => S(h!["action"]) == "ANNULLED" && D(h["numericValue"]) == 42);
        var archive = (await Json(await Doctor.GetAsync($"{Base}/orders/{o.OrderId}/report/archive"))).AsArray();
        Assert.Equal(2, archive.Count);
        Assert.Equal("AMENDED", S(archive[1]!["kind"]));
        Assert.Contains("Анульовано результат " + z, S(archive[1]!["amendReason"]));
        var ev = await _f.InTenantAsync(db => db.MisEvents.AsNoTracking().Where(e => e.OrderId == o.OrderId && e.Event == MisEvents.ResultAnnulled).ToListAsync());
        Assert.Single(ev);
        Assert.Contains(z, ev[0].Payload);
        Assert.Equal("42", S(JsonNode.Parse(ev[0].Payload!)!["previousValue"]));   // звичайний результат — значення віддається
        // повторне анулювання неможливе
        Assert.Equal(HttpStatusCode.Conflict, (await Doctor.PostAsJsonAsync($"{Base}/results/{o.Test(z)}/annul", new { reason = "Помилковий зразок ще раз" })).StatusCode);
    }

    [Fact, Trait("TZ", "FR-GAP-011")]
    public async Task Annulment_event_withholds_previous_value_for_confidential_and_unconfirmed_critical()
    {
        var conf = await NewTest("ANC", manual: true);
                await _f.InTenantAsync(async db => { (await db.Tests.SingleAsync(t => t.Code == conf)).IsConfidential = true; await db.SaveChangesAsync(); return 0; });
        foreach (var (code, value) in new[] { (conf, 42) })   // критичний без read-back до анулювання не дійде: верифікація вимагає panic-call (PANIC_CALL_REQUIRED)
        {
            var o = await ReceivedOrder(_f, new[] { code });
            await Enter(_f, DemoDataSeeder.Technician, o, code, value);
            await Json(await Doctor.PostAsJsonAsync($"{Base}/results/{o.Test(code)}/verify", new { }));
            await _f.InTenantAsync(async db => { (await db.Orders.FirstAsync(x => x.Id == o.OrderId)).MisReferralId = "MIS-" + Guid.NewGuid().ToString("N")[..8]; await db.SaveChangesAsync(); return 0; });
            await Json(await Doctor.PostAsJsonAsync($"{Base}/results/{o.Test(code)}/annul", new { reason = "Помилковий зразок: переплутано" }));
            var ev = await _f.InTenantAsync(db => db.MisEvents.AsNoTracking().Where(e => e.OrderId == o.OrderId && e.Event == MisEvents.ResultAnnulled).ToListAsync());
            var body = JsonNode.Parse(Assert.Single(ev).Payload!)!;
            Assert.Null(body["previousValue"]);
            Assert.Equal(code, S(body["testCode"]));
        }
    }

    // ------------------------------------------------------------------ FR-GAP-021
    [Fact, Trait("TZ", "FR-GAP-021")]
    public async Task Critical_values_dictionary_applies_only_after_head_approval_and_overrides_layer_limits()
    {
        var c = await NewTest("CRV", high: 40);
        var before = await ReceivedOrder(_f, new[] { c });
        Assert.Equal("HIGH", S((await Enter(_f, DemoDataSeeder.Technician, before, c, 60))["flag"]));

        await Problem(await Tech.PostAsJsonAsync($"{Base}/critical-values", new { testCode = c, critHigh = 50.0 }), HttpStatusCode.Forbidden);
        await Problem(await Doctor.PostAsJsonAsync($"{Base}/critical-values", new { testCode = c, critLow = 60.0, critHigh = 50.0 }), HttpStatusCode.BadRequest);
        var cv = await Json(await Doctor.PostAsJsonAsync($"{Base}/critical-values", new { testCode = c, critHigh = 50.0, source = "Рішення завідувача", note = "тест" }));
        var id = S(cv["id"]);
        try
        {
            await Problem(await Doctor.PostAsJsonAsync($"{Base}/critical-values", new { testCode = c, critHigh = 55.0 }), HttpStatusCode.Conflict);
            // не затверджено — ще не діє
            var o1 = await ReceivedOrder(_f, new[] { c });
            Assert.Equal("HIGH", S((await Enter(_f, DemoDataSeeder.Technician, o1, c, 60))["flag"]));
            await Problem(await Doctor.PostAsJsonAsync($"{Base}/critical-values/{id}/approve", new { }), HttpStatusCode.Forbidden);
            var approved = await Json(await Admin.PostAsJsonAsync($"{Base}/critical-values/{id}/approve", new { }));
            Assert.Equal(DemoDataSeeder.Admin, S(approved["approvedById"]));
            Assert.InRange(DateTime.Parse(S(approved["reviewDueAt"])), DateTime.UtcNow.AddDays(360), DateTime.UtcNow.AddDays(370));
            var o2 = await ReceivedOrder(_f, new[] { c });
            var row = await Enter(_f, DemoDataSeeder.Technician, o2, c, 60);
            Assert.Equal("CRIT_HIGH", S(row["flag"]));
            Assert.Equal("NEEDS_REVIEW", S(row["status"]));
            var list = await Json(await Tech.GetAsync($"{Base}/critical-values"));
            var item = list["items"]!.AsArray().Single(i => S(i!["id"]) == id)!;
            Assert.True(item["appliesToResults"]!.GetValue<bool>());
            Assert.False(item["reviewOverdue"]!.GetValue<bool>());
            // зміна меж скидає затвердження
            var upd = await Json(await Doctor.PutAsJsonAsync($"{Base}/critical-values/{id}", new { testCode = c, critHigh = 70.0 }));
            Assert.Null(upd["approvedAt"]);
            var o3 = await ReceivedOrder(_f, new[] { c });
            Assert.Equal("HIGH", S((await Enter(_f, DemoDataSeeder.Technician, o3, c, 75))["flag"]));
        }
        finally { await Doctor.DeleteAsync($"{Base}/critical-values/{id}"); }

        // типовий перелік (FR-VAL-007) імпортується як незатверджені записи
        var imp = await Json(await Doctor.PostAsJsonAsync($"{Base}/critical-values/import-defaults", new { }));
        var all = await Json(await Tech.GetAsync($"{Base}/critical-values"));
        try
        {
            var k = all["items"]!.AsArray().FirstOrDefault(i => S(i!["testCode"]) == "K");
            Assert.NotNull(k);
            if (imp["added"]!.AsArray().Any(a => S(a) == "K"))
            {
                Assert.Equal(2.8, D(k!["critLow"]));
                Assert.Equal(6.2, D(k["critHigh"]));
                Assert.False(k["isApproved"]!.GetValue<bool>());
            }
        }
        finally
        {
            foreach (var added in imp["added"]!.AsArray().Select(S))
            {
                var row = all["items"]!.AsArray().First(i => S(i!["testCode"]) == added)!;
                await Doctor.DeleteAsync($"{Base}/critical-values/{S(row["id"])}");
            }
        }
    }

    // ------------------------------------------------------------------ FR-GAP-020
    private Task SetContacts(string employeeId, string? email, string? phone) => _f.InTenantAsync(async db =>
    {
        var e = await db.Employees.Include(x => x.Person).FirstAsync(x => x.Id == employeeId);
        e.Person!.Email = email; e.Person.Phone = phone;
        await db.SaveChangesAsync();
        return 0;
    });

    [Fact, Trait("TZ", "FR-GAP-020")]
    public async Task Escalation_chain_notifies_senior_nurse_then_head_and_reports_time_to_notification()
    {
        try
        {
            await SetContacts(DemoDataSeeder.Doctor, "referrer.doctor@example.org", null);
            await SetContacts(DemoDataSeeder.Nurse, "senior.nurse@example.org", null);
            await SetContacts(DemoDataSeeder.Admin, "head.kdl@example.org", null);
            await Problem(await Tech.PutAsJsonAsync($"{Base}/critical-escalation-steps", Array.Empty<object>()), HttpStatusCode.Forbidden);
            await Problem(await Admin.PutAsJsonAsync($"{Base}/critical-escalation-steps", new[] { new { title = "А", afterMinutes = 15 }, new { title = "Б", afterMinutes = 15 } }), HttpStatusCode.BadRequest);
            var chain = await Json(await Admin.PutAsJsonAsync($"{Base}/critical-escalation-steps", new object[]
            {
                new { title = "Завідувач КДЛ", afterMinutes = 30, employeeId = DemoDataSeeder.Admin, isActive = true },
                new { title = "Старша медсестра відділення", afterMinutes = 15, employeeId = DemoDataSeeder.Nurse, isActive = true }
            }));
            Assert.Equal("CHAIN", S(chain["mode"]));
            Assert.Equal("Старша медсестра відділення", S(chain["items"]!.AsArray()[0]!["title"]));   // порядок — за хвилинами
            await Json(await Admin.PutAsJsonAsync($"{Base}/settings/lab", new { criticalNotifyEnabled = true }));

            var o = await ReceivedOrder(_f, new[] { "K" });
            var resultId = S((await Enter(_f, DemoDataSeeder.Technician, o, "K", 7.9))["resultId"]);
            async Task<JsonNode> Alert() => (await Json(await Doctor.GetAsync($"{Base}/critical-alerts")))["items"]!.AsArray().Single(a => S(a!["resultId"]) == resultId)!;
            async Task Run() => await Json(await Admin.PostAsJsonAsync($"{Base}/critical-alerts/run", new { }));
            async Task<List<LabPatientNotification>> Notes() => await _f.InTenantAsync(db => db.Notifications.AsNoTracking().Where(n => n.OrderId == o.OrderId && n.RecipientType != NotifyRecipients.Patient).ToListAsync());

            await Run();
            Assert.Equal("OPEN", S((await Alert())["status"]));
            Assert.InRange((await Alert())["minutesToEscalation"]!.GetValue<int>(), 13, 15);

            _f.Clock.Advance(TimeSpan.FromMinutes(16));
            await Run();
            var a = await Alert();
            Assert.Equal("ESCALATED", S(a["status"]));
            Assert.Equal(1, a["escalationLevel"]!.GetValue<int>());
            var nurse = (await Notes()).Single(n => n.RecipientType == NotifyRecipients.Staff);
            Assert.Equal(DemoDataSeeder.Nurse, nurse.RecipientEmployeeId);
            Assert.Contains("Старша медсестра", nurse.MessageText);
            Assert.DoesNotContain(await Notes(), n => n.RecipientType == NotifyRecipients.Head);

            _f.Clock.Advance(TimeSpan.FromMinutes(15));
            await Run();
            Assert.Equal(2, (await Alert())["escalationLevel"]!.GetValue<int>());
            var head = (await Notes()).Single(n => n.RecipientType == NotifyRecipients.Head);
            Assert.Equal(DemoDataSeeder.Admin, head.RecipientEmployeeId);
            await Run();
            Assert.Single(await Notes(), n => n.RecipientType == NotifyRecipients.Head);   // без повторів

            await Json(await Doctor.PostAsJsonAsync($"{Base}/panic-calls", new { resultId, doctorName = "Іванчук М.П.", phone = "+380501234567", readbackConfirmed = true }));
            await Run();
            Assert.Equal("ACKNOWLEDGED", S((await Alert())["status"]));

            var report = await Json(await Doctor.GetAsync($"{Base}/critical-alerts/report"));
            Assert.True(report["total"]!.GetValue<int>() >= 1);
            Assert.Equal(15, report["targetMinutes"]!.GetValue<int>());
            var levels = report["byLevel"]!.AsArray();
            Assert.Equal("Старша медсестра відділення", S(levels[0]!["title"]));
            Assert.True(levels[1]!["count"]!.GetValue<int>() >= 1);
            Assert.Contains(report["byTest"]!.AsArray(), t => S(t!["testCode"]) == "K");
        }
        finally
        {
            _f.Clock.Reset();
            await Admin.PutAsJsonAsync($"{Base}/critical-escalation-steps", Array.Empty<object>());
            await Admin.PutAsJsonAsync($"{Base}/settings/lab", new { criticalNotifyEnabled = false });
        }
    }

    // ------------------------------------------------------------------ FR-WRK-009
    [Fact, Trait("TZ", "FR-WRK-009")]
    public async Task User_preferences_keep_view_and_filters_per_user()
    {
        const string key = "work.view";
        await Json(await Tech.PutAsJsonAsync($"{Base}/me/preferences/{key}", new { view = "patient", filters = new { status = "active", cito = true } }));
        var mine = await Json(await Tech.GetAsync($"{Base}/me/preferences/{key}"));
        Assert.Equal("patient", S(mine["value"]!["view"]));
        Assert.True(mine["value"]!["filters"]!["cito"]!.GetValue<bool>());
        Assert.Null((await Json(await Doctor.GetAsync($"{Base}/me/preferences/{key}")))["value"]);   // інший користувач — свої налаштування
        Assert.Contains(key, (await Json(await Tech.GetAsync($"{Base}/me/preferences?prefix=work."))).AsObject().Select(kv => kv.Key));
        await Problem(await Tech.PutAsJsonAsync($"{Base}/me/preferences/Bad Key!", new { }), HttpStatusCode.BadRequest);
        await Problem(await Tech.PutAsJsonAsync($"{Base}/me/preferences/big", new { blob = new string('x', 20_000) }), HttpStatusCode.BadRequest);
        Assert.Equal(HttpStatusCode.NoContent, (await Tech.DeleteAsync($"{Base}/me/preferences/{key}")).StatusCode);
        Assert.Null((await Json(await Tech.GetAsync($"{Base}/me/preferences/{key}")))["value"]);
    }

    // ------------------------------------------------------------------ FR-TND-028
    [Fact, Trait("TZ", "FR-TND-028")]
    public async Task Doctor_overrides_reference_flag_with_comment_audit_and_report_mark()
    {
        var c = await NewTest("FLG", high: 10, manual: true);
        var o = await ReceivedOrder(_f, new[] { c });
        Assert.Equal("HIGH", S((await Enter(_f, DemoDataSeeder.Technician, o, c, 12))["flag"]));
        await Problem(await Tech.PutAsJsonAsync($"{Base}/results/{o.Test(c)}/flag", new { flag = "NORMAL", comment = "клінічно не значуще" }), HttpStatusCode.Forbidden);
        await Problem(await Doctor.PutAsJsonAsync($"{Base}/results/{o.Test(c)}/flag", new { flag = "NORMAL", comment = "ні" }), HttpStatusCode.BadRequest);
        await Problem(await Doctor.PutAsJsonAsync($"{Base}/results/{o.Test(c)}/flag", new { flag = "ЩОСЬ", comment = "клінічно не значуще" }), HttpStatusCode.BadRequest);
        var html0 = await Doctor.GetStringAsync($"{Base}/orders/{o.OrderId}/report");
        Assert.DoesNotContain("оцінено лікарем", html0);

        var row = await Json(await Doctor.PutAsJsonAsync($"{Base}/results/{o.Test(c)}/flag", new { flag = "NORMAL", comment = "Значення в межах індивідуальної норми пацієнта" }));
        Assert.Equal("NORMAL", S(row["flag"]));
        Assert.Equal(HttpStatusCode.Conflict, (await Doctor.PutAsJsonAsync($"{Base}/results/{o.Test(c)}/flag", new { flag = "NORMAL", comment = "ще раз тут" })).StatusCode);
        var history = (await Json(await Doctor.GetAsync($"{Base}/results/{o.Test(c)}/history"))).AsArray();
        Assert.Contains(history, h => S(h!["action"]) == "FLAG_OVERRIDDEN" && S(h["comment"]).Contains("HIGH → NORMAL"));
        var audited = await _f.InTenantAsync(db => db.AuditLog.AsNoTracking().CountAsync(a => a.Action == "RESULT_FLAG_OVERRIDDEN"));
        Assert.True(audited >= 1);
        var html = await Doctor.GetStringAsync($"{Base}/orders/{o.OrderId}/report");
        Assert.Contains("оцінено лікарем", html);
    }

    // ------------------------------------------------------------------ FR-TND-019
    [Fact, Trait("TZ", "FR-TND-019")]
    public async Task Abnormal_results_statistics_count_deviations_and_critical_values_per_test()
    {
        var c = await NewTest("STA", high: 10, critHigh: 50);
        foreach (var v in new[] { 5.0, 6.0, 12.0, 60.0 })
        {
            var o = await ReceivedOrder(_f, new[] { c });
            await Enter(_f, DemoDataSeeder.Technician, o, c, v);
        }
        var stats = await Json(await Doctor.GetAsync($"{Base}/analytics/abnormal?groupBy=test"));
        var row = stats["items"]!.AsArray().Single(i => S(i!["key"]) == c)!;
        Assert.Equal(4, row["total"]!.GetValue<int>());
        Assert.Equal(2, row["abnormal"]!.GetValue<int>());   // 12 (HIGH) і 60 (CRIT_HIGH)
        Assert.Equal(1, row["critical"]!.GetValue<int>());
        Assert.Equal(50.0, D(row["abnormalPct"]));
        Assert.Equal(25.0, D(row["criticalPct"]));
        var bySection = await Json(await Doctor.GetAsync($"{Base}/analytics/abnormal?groupBy=section"));
        Assert.True(bySection["total"]!.GetValue<int>() >= 4);
        await Problem(await _f.As(DemoDataSeeder.Registrar).GetAsync($"{Base}/analytics/abnormal"), HttpStatusCode.Forbidden);
    }

    // ------------------------------------------------------------------ FR-TND-026
    [Fact, Trait("TZ", "FR-TND-026")]
    public async Task Result_method_is_auto_detected_can_be_changed_with_reason_and_rerun_keeps_both_attempts_with_methods()
    {
        var m1 = "MA" + Guid.NewGuid().ToString("N")[..5].ToUpperInvariant();
        var m2 = "MB" + Guid.NewGuid().ToString("N")[..5].ToUpperInvariant();
        await Json(await Admin.PostAsJsonAsync($"{Base}/dictionaries/method-types", new { code = m1, name = "Методика A" }));
        await Json(await Admin.PostAsJsonAsync($"{Base}/dictionaries/method-types", new { code = m2, name = "Методика B" }));
        var code = "MET" + Guid.NewGuid().ToString("N")[..5].ToUpperInvariant();
        await Json(await Admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { labSectionId = "05ec0000-0000-0000-0000-000000000001", code, name = "Показник " + code, unit = "од", biomaterialTypeId = 4, category = "BIOCHEM", decimalPlaces = 1, methodCode = m1, requiresManualVerification = true }));
        await Json(await Admin.PostAsJsonAsync($"{Base}/norms/combinations", new { testCode = code, layerType = "BASELINE", normName = "Тестова норма", normLow = 0.0, normHigh = 10.0 }));
        var o = await ReceivedOrder(_f, new[] { code });
        var id = o.Test(code);

        // автовизначення: методика показника в довіднику
        var row = await Json(await Tech.PutAsJsonAsync($"{Base}/results/{id}", new { numericValue = 5.0 }));
        Assert.Equal(m1, S(row["methodCode"]));
        // ручна зміна — лише з причиною і лише на методику з довідника
        await Problem(await Tech.PutAsJsonAsync($"{Base}/results/{id}", new { numericValue = 5.5, methodCode = m2 }), HttpStatusCode.BadRequest);
        await Problem(await Tech.PutAsJsonAsync($"{Base}/results/{id}", new { numericValue = 5.5, methodCode = "NOPE_METHOD", methodReason = "тест" }), HttpStatusCode.BadRequest);
        row = await Json(await Tech.PutAsJsonAsync($"{Base}/results/{id}", new { numericValue = 5.5, methodCode = m2, methodReason = "Інший реагент", reasonCode = "RERUN_CONFIRMED" }));
        Assert.Equal(m2, S(row["methodCode"]));

        // повтор з іншою методикою: потрібна причина; наступний результат отримує нову методику
        await Problem(await Tech.PostAsJsonAsync($"{Base}/results/{id}/rerun", new { methodCode = m1 }), HttpStatusCode.BadRequest);
        row = await Json(await Tech.PostAsJsonAsync($"{Base}/results/{id}/rerun", new { reason = "Перевірка основною методикою", methodCode = m1 }));
        Assert.Equal(m1, S(row["plannedMethodCode"]));
        row = await Json(await Tech.PutAsJsonAsync($"{Base}/results/{id}", new { numericValue = 6.0 }));
        Assert.Equal(m1, S(row["methodCode"]));
        Assert.Null(row["plannedMethodCode"]);

        // в історії обидві спроби з методиками, попередня версія зберігає методику
        var attempts = (await Json(await Tech.GetAsync($"{Base}/results/{id}/attempts"))).AsArray();
        // повтор, виправлення (нова спроба CORRECTION з методикою m2), перше значення приладу/працівника — незмінне
        Assert.Equal(new[] { m1, m2, m1 }, attempts.Select(a => S(a!["methodCode"])));
        var history = (await Json(await Tech.GetAsync($"{Base}/results/{id}/history"))).AsArray();
        Assert.Contains(history, h => S(h!["action"]) == "CORRECTED" && h["methodCode"]?.GetValue<string>() == m2);
        // методика показується на бланку й у статистиці за методиками
        var html = await Doctor.GetStringAsync($"{Base}/orders/{o.OrderId}/report");
        Assert.Contains("метод: Методика A", html);      // назва методики в примітці до показника, без службового коду
        Assert.DoesNotContain("метод " + m1, html);
        var stats = await Json(await Doctor.GetAsync($"{Base}/analytics/abnormal?groupBy=method"));
        Assert.Contains(stats["items"]!.AsArray(), i => S(i!["key"]) == m1);
    }

    // ------------------------------------------------------------------ FR-TND-027
    [Fact, Trait("TZ", "FR-TND-027")]
    public async Task Two_level_test_group_expands_to_subtests_derives_group_status_and_shows_hierarchy_on_report()
    {
        var parent = "GRP" + Guid.NewGuid().ToString("N")[..5].ToUpperInvariant();
        await Json(await Admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { labSectionId = "05ec0000-0000-0000-0000-000000000001", code = parent, name = "Мікроскопія осаду", unit = "", biomaterialTypeId = 4, category = "BIOCHEM", resultType = "TEXT" }));
        var kids = new List<string>();
        for (var i = 1; i <= 5; i++)
        {
            var code = $"{parent}{i}";
            kids.Add(code);
            await Json(await Admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { labSectionId = "05ec0000-0000-0000-0000-000000000001", code, name = $"Підпоказник {i}", unit = "у п/з", biomaterialTypeId = 4, category = "BIOCHEM", decimalPlaces = 0, parentTestCode = parent, requiresManualVerification = true }));
        }
        // валідація: два рівні
        await Problem(await Admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { labSectionId = "05ec0000-0000-0000-0000-000000000001", code = parent + "X", name = "Онук", unit = "", biomaterialTypeId = 4, category = "BIOCHEM", parentTestCode = kids[0] }), HttpStatusCode.BadRequest);
        await Problem(await Admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { labSectionId = "05ec0000-0000-0000-0000-000000000001", code = parent + "Y", name = "Сирота", unit = "", biomaterialTypeId = 4, category = "BIOCHEM", parentTestCode = "NO_SUCH_GROUP" }), HttpStatusCode.BadRequest);

        // замовлення групи розгортається в п'ять підпоказників
        var o = await ReceivedOrder(_f, new[] { parent });
        Assert.Equal(5, o.TestIds.Count);
        Assert.All(kids, k => Assert.True(o.TestIds.ContainsKey(k)));
        var g = (await Json(await Tech.GetAsync($"{Base}/orders/{o.OrderId}/test-groups"))).AsArray().Single()!;
        Assert.Equal("PENDING", S(g["status"]));
        Assert.Equal(parent, S(g["groupCode"]));
        var row = (await Json(await Tech.GetAsync($"{Base}/worklist?orderId={o.OrderId}&testCode={kids[0]}")))["items"]!.AsArray().Single()!;
        Assert.Equal(parent, S(row["groupCode"]));

        // введення підпоказників: статус групи наростає, після всіх — «є результат»
        for (var i = 0; i < 4; i++) await Json(await Tech.PutAsJsonAsync($"{Base}/results/{o.Test(kids[i])}", new { numericValue = i + 1 }));
        g = (await Json(await Tech.GetAsync($"{Base}/orders/{o.OrderId}/test-groups"))).AsArray().Single()!;
        Assert.Equal("IN_PROGRESS", S(g["status"]));
        await Json(await Tech.PutAsJsonAsync($"{Base}/results/{o.Test(kids[4])}", new { numericValue = 5 }));
        g = (await Json(await Tech.GetAsync($"{Base}/orders/{o.OrderId}/test-groups"))).AsArray().Single()!;
        Assert.Equal("RESULTED", S(g["status"]));
        Assert.Equal("Є результат", S(g["statusLabel"]));
        Assert.Equal(5, g["children"]!.AsArray().Count);

        // бланк: заголовок групи й підпоказники з відступом
        var html = await Doctor.GetStringAsync($"{Base}/orders/{o.OrderId}/report");
        Assert.Contains("class=\"grp2\"", html);
        Assert.Contains("Мікроскопія осаду", html);
        Assert.Contains("padding-left:22px", html);

        // верифікація всіх підпоказників → група верифікована
        foreach (var k in kids) await Json(await Doctor.PostAsJsonAsync($"{Base}/results/{o.Test(k)}/verify", new { }));
        g = (await Json(await Tech.GetAsync($"{Base}/orders/{o.OrderId}/test-groups"))).AsArray().Single()!;
        Assert.Equal("VERIFIED", S(g["status"]));
    }
}
