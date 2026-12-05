// Хвиля 0, робоче місце й реєстр: цитологічний протокол (C1), фільтри черги (C3), «Попередній» (A4), реєстр направлень (D1), звіт ВКЯ (E3), точність відсотків (E4).
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services;
using static MedLink.LIS.Tests.Api.LabFlow;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class Wave0WorkstationFixesApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public Wave0WorkstationFixesApiTests(LisApiFactory f) => _f = f;
    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Tech => _f.As(DemoDataSeeder.Technician);
    private static string S(JsonNode? n) => n!.GetValue<string>();

    private async Task<string> NewReportTest()
    {
        var code = "RPT" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        await Json(await Admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { labSectionId = "05ec0000-0000-0000-0000-000000000001", code, name = "Цитологічний протокол " + code, unit = "", biomaterialTypeId = 4, category = "CYTO", resultType = "REPORT", requiresManualVerification = true }));
        return code;
    }

    [Fact, Trait("TZ", "WAVE0-C1")]
    public async Task Cytology_report_saves_when_the_protocol_is_sent_as_a_json_object_or_as_a_string()
    {
        var code = await NewReportTest();
        var o = await ReceivedOrder(_f, new[] { code });
        var protocol = new { macroDescription = "Мазок на склі", microDescription = "Клітини плоского епітелію\nбез атипії", conclusion = "NILM\nЗапальний тип мазка", icd10Code = "", recommendation = "Контроль через 12 міс." };

        // SPA раніше надсилала об'єкт, а API чекало рядок: 400 «$.reportText: Некоректне значення»
        var saved = await Json(await Tech.PutAsJsonAsync($"{Base}/results/{o.Test(code)}", new { reportText = protocol, stringValue = "Висновок: NILM" }));
        var stored = JsonNode.Parse(S(saved["reportText"]))!;
        Assert.Equal("NILM\nЗапальний тип мазка", S(stored["conclusion"]));
        Assert.Equal("Клітини плоского епітелію\nбез атипії", S(stored["microDescription"]));

        // рядкове значення (старі клієнти, JSON.stringify) працює як і раніше
        var again = await Json(await Tech.PutAsJsonAsync($"{Base}/results/{o.Test(code)}", new { reportText = "{\"conclusion\":\"HSIL\"}", stringValue = "Висновок: HSIL" }));
        Assert.Equal("HSIL", S(JsonNode.Parse(S(again["reportText"]))!["conclusion"]));

        // рядок черги віддає протокол — діалог відкривається повторно з уже введеним текстом
        var rows = (await Json(await Tech.GetAsync($"{Base}/worklist?orderId={o.OrderId}")))["items"]!.AsArray();
        Assert.Equal("HSIL", S(JsonNode.Parse(S(Assert.Single(rows)!["reportText"]))!["conclusion"]));
    }

    [Fact, Trait("TZ", "WAVE0-C3")]
    public async Task Worklist_filters_by_service_and_any_deviation_and_several_statuses()
    {
        var a = await NewCustomTest(_f, manual: true);
        var b = await NewCustomTest(_f, manual: true);
        var oa = await ReceivedOrder(_f, new[] { a });
        var ob = await ReceivedOrder(_f, new[] { b });
        await Enter(_f, DemoDataSeeder.Technician, oa, a, 50);   // у нормі 0–100
        await Enter(_f, DemoDataSeeder.Technician, ob, b, 150);  // вище норми

        async Task<JsonArray> Rows(string query) => (await Json(await Tech.GetAsync($"{Base}/worklist?{query}")))["items"]!.AsArray();
        Assert.Empty(await Rows($"orderId={oa.OrderId}&flag=ANY_DEVIATION"));
        var dev = await Rows($"orderId={ob.OrderId}&flag=ANY_DEVIATION");
        Assert.Single(dev);
        Assert.Equal("HIGH", S(dev[0]!["flag"]));
        // кілька статусів одночасно
        Assert.Single(await Rows($"orderId={ob.OrderId}&status=PENDING,RESULTED,NEEDS_REVIEW,VERIFIED"));
        Assert.Empty(await Rows($"orderId={ob.OrderId}&status=PENDING,VERIFIED"));
    }

    [Fact, Trait("TZ", "WAVE0-C3")]
    public async Task Worklist_service_filter_returns_only_tests_ordered_in_that_service()
    {
        var any = (await Json(await Tech.GetAsync($"{Base}/worklist?pageSize=200")))["items"]!.AsArray().FirstOrDefault(r => r!["profileId"] != null);
        if (any != null)
        {
            var id = S(any["profileId"]);
            var rows = (await Json(await Tech.GetAsync($"{Base}/worklist?profileId={id}&pageSize=200")))["items"]!.AsArray();
            Assert.NotEmpty(rows);
            Assert.All(rows, r => Assert.Equal(id, S(r!["profileId"])));
            Assert.False(string.IsNullOrWhiteSpace(S(rows[0]!["profileName"])));
        }
        var none = (await Json(await Tech.GetAsync($"{Base}/worklist?profileId=no-such-service")))["items"]!.AsArray();
        Assert.Empty(none);
    }

    [Fact, Trait("TZ", "WAVE0-A4")]
    public async Task Previous_value_is_the_last_verified_result_with_its_date()
    {
        var code = await NewCustomTest(_f, manual: true);
        var patient = await NewPatient(_f);
        var first = await ReceivedOrder(_f, new[] { code }, patient);
        await Enter(_f, DemoDataSeeder.Technician, first, code, 40);
        var verified = await _f.As(DemoDataSeeder.Doctor).PostAsJsonAsync($"{Base}/results/{first.Test(code)}/verify", new { comment = "Перевірено" });
        Assert.True(verified.IsSuccessStatusCode, await verified.Content.ReadAsStringAsync());

        var second = await ReceivedOrder(_f, new[] { code }, patient);
        await Enter(_f, DemoDataSeeder.Technician, second, code, 45);
        var row = (await Json(await Tech.GetAsync($"{Base}/worklist?orderId={second.OrderId}")))["items"]!.AsArray().Single()!;
        Assert.Equal(40.0, row["previousValue"]!.GetValue<double>(), 3);
        Assert.NotNull(row["previousAt"]);

        // для першого результату попереднього верифікованого немає
        var firstRow = (await Json(await Tech.GetAsync($"{Base}/worklist?orderId={first.OrderId}")))["items"]!.AsArray().Single()!;
        Assert.Null(firstRow["previousValue"]);
    }

    [Fact, Trait("TZ", "WAVE0-D1")]
    public async Task Referral_register_returns_services_department_analyzer_and_filters_by_them()
    {
        var code = await NewCustomTest(_f, manual: true);
        var connector = await NewConnector(_f);
        var analyzerId = await NewAnalyzer(_f, connector.Id, ("T1", code, 1.0, 0.0));
        var o = await ReceivedOrder(_f, new[] { code });
        await Enter(_f, DemoDataSeeder.Technician, o, code, 10, analyzerId);

        var list = (await Json(await Admin.GetAsync($"{Base}/orders?search={S((await Json(await Admin.GetAsync($"{Base}/orders/{o.OrderId}")))["orderNumber"])}")))["items"]!.AsArray();
        var row = list.Single()!;
        Assert.False(string.IsNullOrWhiteSpace(S(row["departmentId"])));
        Assert.False(string.IsNullOrWhiteSpace(S(row["departmentName"])));      // «Відділення» раніше завжди порожнє
        Assert.Equal(code, S(row["tests"]![0]!["testCode"]));
        Assert.Contains("Тестовий показник", S(row["servicesText"]));           // «Дослідження» — назва, а не код
        Assert.Equal("Тестовий аналізатор", S(row["analyzersText"]));

        // фільтр за аналізатором
        var byAnalyzer = (await Json(await Admin.GetAsync($"{Base}/orders?analyzerId={analyzerId}")))["items"]!.AsArray();
        Assert.Contains(byAnalyzer, r => S(r!["id"]) == o.OrderId);
        Assert.All(byAnalyzer, r => Assert.Contains("Тестовий аналізатор", S(r!["analyzersText"])));
        Assert.Empty((await Json(await Admin.GetAsync($"{Base}/orders?analyzerId=no-such-analyzer")))["items"]!.AsArray());
        // фільтр за послугою, якої в замовленні немає
        Assert.Empty((await Json(await Admin.GetAsync($"{Base}/orders?profileId=no-such-service")))["items"]!.AsArray());
    }

    [Fact, Trait("TZ", "WAVE0-E3")]
    public async Task Qc_report_is_a_structured_summary_with_series_and_lockouts_for_the_table_view()
    {
        var report = await Json(await Admin.GetAsync($"{Base}/qc/report"));
        Assert.True(report["series"] is JsonArray);
        Assert.True(report["lockouts"] is JsonArray);
        Assert.NotNull(report["totalRuns"]);
        Assert.NotNull(report["from"]);
        Assert.NotNull(report["to"]);
    }

    [Theory, Trait("TZ", "WAVE0-E4")]
    [InlineData(15, 1000, 1.5)]   // ретикулоцити: 1,5 %, а не 2 %
    [InlineData(1, 200, 0.5)]
    [InlineData(3, 400, 0.75)]
    [InlineData(45, 100, 45)]
    [InlineData(7, 500, 1.4)]
    public void Formula_percent_keeps_the_precision_of_the_counted_target(int count, int target, double expected)
        => Assert.Equal(expected, CountingService.Percent(count, target), 6);

    [Theory, Trait("TZ", "WAVE0-E4")]
    [InlineData(100, 0)]
    [InlineData(200, 1)]
    [InlineData(400, 2)]
    [InlineData(500, 1)]
    [InlineData(1000, 1)]
    public void Percent_decimals_follow_the_step_of_one_cell(int target, int decimals) => Assert.Equal(decimals, CountingService.PercentDecimals(target));
}
