// Пакет 3.9 «Довідники-службові»: кошик і відновлення (FR-TND-003), експорт таблиць XLSX/CSV (FR-TND-007), нумератори з перевіркою маски
// й кольори статусів (FR-TND-013), каталог 69 типів приладів (FR-DIC-005), майстер першого запуску (FR-ADM-007). Тести хвилі, адаптовані до фабрики feedback.
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using ClosedXML.Excel;
using MedLink.LIS.Api.Data.Seed;
using static MedLink.LIS.Tests.Api.LabFlow;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class DictionaryToolsWaveApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public DictionaryToolsWaveApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);
    private HttpClient Tech => _f.As(DemoDataSeeder.Technician);
    private static string S(JsonNode? n) => n!.GetValue<string>();

    private async Task<(string Id, string Code)> NewUnit()
    {
        var code = "BIN" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var r = await Json(await Admin.PostAsJsonAsync($"{Base}/dictionaries/units", new { code, name = "кошик-" + code, dimension = "OTHER", systemKind = "OTHER" }));
        return (r["id"]!.ToString(), code);
    }

    private async Task<JsonArray> Bin(string entity, string? search = null) =>
        (await Json(await Admin.GetAsync($"{Base}/admin/recycle-bin?entity={entity}" + (search == null ? "" : "&search=" + Uri.EscapeDataString(search)))))["items"]!.AsArray();

    private async Task<List<string>> ListedCodes(string dictionary) =>
        (await Json(await Admin.GetAsync($"{Base}/dictionaries/{dictionary}?pageSize=500")))["items"]!.AsArray().Select(x => S(x!["code"])).ToList();

    [Fact]
    public async Task Deleting_a_dictionary_entry_moves_it_to_the_bin_and_restore_brings_it_back_with_audit()
    {
        var (id, code) = await NewUnit();
        var deleted = await Json(await Admin.DeleteAsync($"{Base}/dictionaries/units/{id}"));
        Assert.True(deleted["deleted"]!.GetValue<bool>());
        Assert.True(deleted["recycleBin"]!.GetValue<bool>());

        // зник зі списку й з картки, але є в кошику
        Assert.DoesNotContain(code, await ListedCodes("units"));
        Assert.Equal(HttpStatusCode.NotFound, (await Admin.GetAsync($"{Base}/dictionaries/units/{id}")).StatusCode);
        var inBin = (await Bin("units")).Single(x => S(x!["code"]) == code)!;
        Assert.Equal(id, inBin["id"]!.ToString());
        Assert.Equal("units", S(inBin["entity"]));
        Assert.Single(await Bin("units", code.ToLowerInvariant()));
        var kinds = (await Json(await Admin.GetAsync($"{Base}/admin/recycle-bin/kinds"))).AsArray();
        Assert.True(kinds.Single(k => S(k!["entity"]) == "units")!["deleted"]!.GetValue<int>() >= 1);
        Assert.Contains(kinds, k => S(k!["entity"]) == "biomaterials");

        var restored = await Json(await Admin.PostAsync($"{Base}/admin/recycle-bin/units/{id}/restore", null));
        Assert.True(restored["restored"]!.GetValue<bool>());
        Assert.Contains(code, await ListedCodes("units"));
        Assert.DoesNotContain(await Bin("units"), x => S(x!["code"]) == code);
        Assert.Equal(HttpStatusCode.OK, (await Admin.GetAsync($"{Base}/dictionaries/units/{id}")).StatusCode);
        var audit = (await Json(await Admin.GetAsync($"{Base}/audit?action=RESTORE&pageSize=50"))).ToJsonString();
        Assert.Contains("lab_unit", audit);
        Assert.Equal(HttpStatusCode.NotFound, (await Admin.PostAsync($"{Base}/admin/recycle-bin/units/{id}/restore", null)).StatusCode);
    }

    [Fact]
    public async Task Bin_is_for_the_admin_only_unknown_kind_is_rejected_and_purge_is_permanent_and_never_touches_active_records()
    {
        var (id, code) = await NewUnit();
        await Json(await Admin.DeleteAsync($"{Base}/dictionaries/units/{id}"));
        foreach (var c in new[] { Doctor, Tech })
        {
            await Problem(await c.GetAsync($"{Base}/admin/recycle-bin/kinds"), HttpStatusCode.Forbidden);
            await Problem(await c.GetAsync($"{Base}/admin/recycle-bin?entity=units"), HttpStatusCode.Forbidden);
            await Problem(await c.PostAsync($"{Base}/admin/recycle-bin/units/{id}/restore", null), HttpStatusCode.Forbidden);
            await Problem(await c.DeleteAsync($"{Base}/admin/recycle-bin/units/{id}"), HttpStatusCode.Forbidden);
        }
        await Problem(await Admin.GetAsync($"{Base}/admin/recycle-bin?entity=nonsense"), HttpStatusCode.BadRequest);

        // активний запис остаточно видалити не можна — лише з кошика
        var (activeId, _) = await NewUnit();
        await Problem(await Admin.DeleteAsync($"{Base}/admin/recycle-bin/units/{activeId}"), HttpStatusCode.NotFound);
        Assert.Equal(HttpStatusCode.OK, (await Admin.GetAsync($"{Base}/dictionaries/units/{activeId}")).StatusCode);

        var purged = await Json(await Admin.DeleteAsync($"{Base}/admin/recycle-bin/units/{id}"));
        Assert.True(purged["purged"]!.GetValue<bool>());
        Assert.DoesNotContain(await Bin("units"), x => S(x!["code"]) == code);
        Assert.Equal(HttpStatusCode.NotFound, (await Admin.PostAsync($"{Base}/admin/recycle-bin/units/{id}/restore", null)).StatusCode);
        Assert.Contains("lab_unit", (await Json(await Admin.GetAsync($"{Base}/audit?action=PURGE&pageSize=50"))).ToJsonString());
    }

    [Fact]
    public async Task Shared_and_adapter_dictionaries_go_to_the_bin_too_and_come_back()
    {
        var code = "BINBM" + Guid.NewGuid().ToString("N")[..5].ToUpperInvariant();
        var created = await Json(await Admin.PostAsJsonAsync($"{Base}/dictionaries/biomaterials", new { code, name = "Біоматеріал кошика", stabilityHours = 12 }));
        var id = created["id"]!.ToString();
        Assert.True((await Json(await Admin.DeleteAsync($"{Base}/dictionaries/biomaterials/{id}")))["deleted"]!.GetValue<bool>());
        Assert.Equal(HttpStatusCode.NotFound, (await Admin.GetAsync($"{Base}/dictionaries/biomaterials/{id}")).StatusCode);
        Assert.Single((await Bin("biomaterials")).Where(x => S(x!["code"]) == code));
        await Json(await Admin.PostAsync($"{Base}/admin/recycle-bin/biomaterials/{id}/restore", null));
        Assert.Contains(code, await ListedCodes("biomaterials"));
        // видалити остаточно — щоб не лишати зайвого в спільному довіднику
        await Json(await Admin.DeleteAsync($"{Base}/dictionaries/biomaterials/{id}"));
        await Json(await Admin.DeleteAsync($"{Base}/admin/recycle-bin/biomaterials/{id}"));
    }

    [Fact]
    public async Task Table_export_gives_typed_xlsx_cells_and_a_safe_csv()
    {
        var body = new
        {
            title = "Тест експорту", format = "xlsx",
            columns = new object[] { new { key = "name", title = "Назва" }, new { key = "qty", title = "Кількість", type = "number" }, new { key = "day", title = "Дата", type = "date" }, new { key = "ok", title = "Так/ні" } },
            rows = new object[]
            {
                new { name = "=SUM(A1)", qty = 12.5, day = "2026-11-27", ok = true },
                new { name = "Звичайний; з крапкою з комою", qty = "7,25", day = "2026-11-28T10:30:00Z", ok = false }
            }
        };
        var r = await Admin.PostAsJsonAsync($"{Base}/export/table", body);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", r.Content.Headers.ContentType!.MediaType);
        Assert.EndsWith(".xlsx", r.Content.Headers.ContentDisposition!.FileNameStar ?? r.Content.Headers.ContentDisposition.FileName);
        using (var wb = new XLWorkbook(new MemoryStream(await r.Content.ReadAsByteArrayAsync())))
        {
            var ws = wb.Worksheet(1);
            Assert.Equal("Кількість", ws.Cell(1, 2).GetString());
            Assert.Equal(XLDataType.Number, ws.Cell(2, 2).DataType);
            Assert.Equal(12.5, ws.Cell(2, 2).GetDouble());
            Assert.Equal(XLDataType.Number, ws.Cell(3, 2).DataType);
            Assert.Equal(7.25, ws.Cell(3, 2).GetDouble());
            Assert.Equal(XLDataType.DateTime, ws.Cell(2, 3).DataType);
            Assert.Equal(XLDataType.Boolean, ws.Cell(2, 4).DataType);
            Assert.Equal("=SUM(A1)", ws.Cell(2, 1).GetString());
            Assert.False(ws.Cell(2, 1).HasFormula);
        }

        var csv = await Admin.PostAsJsonAsync($"{Base}/export/table", new { body.title, format = "csv", body.columns, body.rows });
        Assert.Equal("text/csv", csv.Content.Headers.ContentType!.MediaType);
        var bytes = await csv.Content.ReadAsByteArrayAsync();
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        Assert.StartsWith("Назва;Кількість;Дата;Так/ні\r\n", text);
        Assert.Contains("'=SUM(A1);12.5;2026-11-27;true", text);
        Assert.Contains("\"Звичайний; з крапкою з комою\";7.25;2026-11-28 10:30;false", text);

        // порожній набір колонок і невідомий формат — 400; доступно будь-якому співробітнику
        await Problem(await Admin.PostAsJsonAsync($"{Base}/export/table", new { title = "x", format = "xlsx", columns = Array.Empty<object>(), rows = Array.Empty<object>() }), HttpStatusCode.BadRequest);
        await Problem(await Admin.PostAsJsonAsync($"{Base}/export/table", new { title = "x", format = "pdf", body.columns, body.rows }), HttpStatusCode.BadRequest);
        Assert.Equal(HttpStatusCode.OK, (await Tech.PostAsJsonAsync($"{Base}/export/table", new { title = "x", format = "csv", body.columns, body.rows })).StatusCode);
    }

    [Fact]
    public async Task Numerators_overview_shows_the_standard_ones_with_examples_and_masks_are_validated()
    {
        var list = (await Json(await Admin.GetAsync($"{Base}/settings/numerators/overview"))).AsArray();
        foreach (var code in new[] { "lab_order_number", "lab_manifest_number", "lab_batch_code", "lab_anonymous_code" })
        {
            var n = list.Single(x => S(x!["code"]) == code)!;
            Assert.True(n["standard"]!.GetValue<bool>());
            Assert.False(string.IsNullOrWhiteSpace(S(n["nextExample"])));
            Assert.False(string.IsNullOrWhiteSpace(S(n["mask"])));
        }

        var preview = await Json(await Admin.GetAsync($"{Base}/settings/numerators/preview?mask={Uri.EscapeDataString("TST-{yyyy}-{0000}")}"));
        Assert.Equal($"TST-{DateTime.UtcNow:yyyy}-0001", S(preview["example"]));
        Assert.Equal($"TST-{DateTime.UtcNow:yyyy}-0002", S(preview["next"]));
        foreach (var bad in new[] { "ABC", "{0}", "{000}-{000}", "{000}-{zz}", "{000}{", new string('X', 70) + "{000}" })
            await Problem(await Admin.GetAsync($"{Base}/settings/numerators/preview?mask={Uri.EscapeDataString(bad)}"), HttpStatusCode.BadRequest);

        // PUT нумератора використовує ту саму перевірку; чинна маска не змінюється при відмові
        var before = S(list.Single(x => S(x!["code"]) == "lab_batch_code")!["mask"]);
        await Problem(await Admin.PutAsJsonAsync($"{Base}/settings/numerators/lab_batch_code", new { mask = "NOCOUNTER" }), HttpStatusCode.BadRequest);
        try
        {
            await Json(await Admin.PutAsJsonAsync($"{Base}/settings/numerators/lab_batch_code", new { mask = "PKG-{yyMMdd}-{0000}" }));
            var after = (await Json(await Admin.GetAsync($"{Base}/settings/numerators/overview"))).AsArray().Single(x => S(x!["code"]) == "lab_batch_code")!;
            Assert.Equal("PKG-{yyMMdd}-{0000}", S(after["mask"]));
            Assert.StartsWith("PKG-", S(after["nextExample"]));
        }
        finally { await Admin.PutAsJsonAsync($"{Base}/settings/numerators/lab_batch_code", new { mask = before }); }
        Assert.Equal(before, S((await Json(await Admin.GetAsync($"{Base}/settings/numerators/overview"))).AsArray().Single(x => S(x!["code"]) == "lab_batch_code")!["mask"]));
        await Problem(await Tech.PutAsJsonAsync($"{Base}/settings/numerators/lab_batch_code", new { mask = "X-{000}" }), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Status_colors_are_saved_in_tenant_settings_validated_and_reset_to_defaults()
    {
        var start = await Json(await Tech.GetAsync($"{Base}/settings/status-colors"));
        var items = start["items"]!.AsArray();
        Assert.Contains(items, i => S(i!["code"]) == "NEW" && S(i["group"]) == "ORDER");
        Assert.Contains(items, i => S(i!["code"]) == "CRITICAL" && S(i["group"]) == "FLAG");
        try
        {
            var saved = await Json(await Admin.PutAsJsonAsync($"{Base}/settings/status-colors", new { colors = new Dictionary<string, string?> { ["new"] = "#112233", ["CRITICAL"] = "#AA0000" } }));
            var n = saved["items"]!.AsArray().Single(i => S(i!["code"]) == "NEW")!;
            Assert.Equal("#112233", S(n["color"]));
            Assert.True(n["custom"]!.GetValue<bool>());
            var c = (await Json(await Tech.GetAsync($"{Base}/settings/status-colors")))["items"]!.AsArray().Single(i => S(i!["code"]) == "CRITICAL")!;
            Assert.Equal("#aa0000", S(c["color"]));
            Assert.NotEqual("#aa0000", S(c["defaultColor"]));
            await Problem(await Admin.PutAsJsonAsync($"{Base}/settings/status-colors", new { colors = new Dictionary<string, string?> { ["NEW"] = "red" } }), HttpStatusCode.BadRequest);
            await Problem(await Admin.PutAsJsonAsync($"{Base}/settings/status-colors", new { colors = new Dictionary<string, string?> { ["NOPE"] = "#123456" } }), HttpStatusCode.BadRequest);
            await Problem(await Tech.PutAsJsonAsync($"{Base}/settings/status-colors", new { colors = new Dictionary<string, string?> { ["NEW"] = "#123456" } }), HttpStatusCode.Forbidden);
            // кольору за замовчуванням або порожнього значення достатньо, щоб прибрати власний
            var reset = await Json(await Admin.PutAsJsonAsync($"{Base}/settings/status-colors", new { colors = new Dictionary<string, string?> { ["NEW"] = null, ["CRITICAL"] = S(c["defaultColor"]) } }));
            Assert.All(reset["items"]!.AsArray(), i => Assert.False(i!["custom"]!.GetValue<bool>()));
        }
        finally { await Admin.PutAsJsonAsync($"{Base}/settings/status-colors", new { colors = new Dictionary<string, string?> { ["NEW"] = null, ["CRITICAL"] = null } }); }
    }

    [Fact]
    public async Task Analyzer_type_catalog_has_the_69_source_system_types_with_working_parsers()
    {
        var types = (await Json(await Admin.GetAsync($"{Base}/dictionaries/analyzer-types?pageSize=500")))["items"]!.AsArray();
        var codes = types.Select(t => S(t!["code"])).ToHashSet();
        foreach (var code in new[] { "DOCUREADER", "URISED", "ERBAEC90", "HumaCombilyzer", "MINDRAYBS430" }) Assert.Contains(code, codes);
        Assert.True(types.Count >= 69, $"типів приладів: {types.Count}");
        var ids = types.Select(t => t!["id"]!.GetValue<int>()).ToHashSet();
        Assert.Superset(Enumerable.Range(1, 69).ToHashSet(), ids);
        Assert.All(new[] { "HL7_URISED", "HL7_ERBAEC90", "TEXT_COMBILYZER" }, k => Assert.True(MedLink.LIS.Core.Protocols.Parsers.ParserFactory.IsKnown(k), k));
        Assert.Equal("HL7_ERBAEC90", S(types.Single(t => S(t!["code"]) == "ERBAEC90")!["parserKind"]));
    }

    [Fact]
    public async Task First_run_wizard_reports_steps_and_loads_the_template_into_an_empty_organization_idempotently()
    {
        // організація стенда вже налаштована: довідники є, замовлення є
        var main = await Json(await Admin.GetAsync($"{Base}/setup/first-run"));
        Assert.True(main["steps"]!.AsArray().Single(s => S(s!["code"]) == "dictionaries")!["done"]!.GetValue<bool>());
        Assert.True(main["counts"]!["analyzerTypes"]!.GetValue<int>() >= 69);
        Assert.Equal(3, main["total"]!.GetValue<int>());
        await Problem(await Doctor.GetAsync($"{Base}/setup/first-run"), HttpStatusCode.Forbidden);
        await Problem(await Tech.PostAsync($"{Base}/setup/first-run/dictionaries", null), HttpStatusCode.Forbidden);

        // нова організація: довідників немає, перший крок «Реквізити» ще не виконано
        var tenantB = await _f.CreateTenantAsync();
        var b = await _f.AsAsync(tenantB);
        var empty = await Json(await b.GetAsync($"{Base}/setup/first-run"));
        Assert.False(empty["steps"]!.AsArray().Single(s => S(s!["code"]) == "dictionaries")!["done"]!.GetValue<bool>());
        Assert.True(empty["isFirstRun"]!.GetValue<bool>());
        Assert.Equal(0, empty["counts"]!["tests"]!.GetValue<int>());

        var first = await Json(await b.PostAsync($"{Base}/setup/first-run/dictionaries", null));
        Assert.True(first["copied"]!["tests"]!.GetValue<int>() > 0);
        Assert.True(first["copied"]!["sections"]!.GetValue<int>() > 0);
        Assert.True(first["status"]!["steps"]!.AsArray().Single(s => S(s!["code"]) == "dictionaries")!["done"]!.GetValue<bool>());
        var tests = first["status"]!["counts"]!["tests"]!.GetValue<int>();

        // повторний виклик нічого не дублює
        var second = await Json(await b.PostAsync($"{Base}/setup/first-run/dictionaries", null));
        Assert.Equal(0, second["copied"]!.AsObject().Count);
        Assert.Equal(tests, second["status"]!["counts"]!["tests"]!.GetValue<int>());
        Assert.Contains("tests", second["skipped"]!.AsArray().Select(x => S(x)));
    }
}
