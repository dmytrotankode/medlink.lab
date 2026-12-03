// Дефект П8 (сухий прогін 03.12, агент K2): повільні звіти лабораторії. Звіти «Критичні значення», «Навантаження: секції та послуги»
// і «Термінові (CITO)» тепер агрегуються одним проходом (плоска проєкція до групування), а звіти з повним графом замовлення
// завантажуються окремими запитами без декартового добутку. Тест фіксує, що значення рядків і підсумків не змінилися.
// Дані — в окремій давній добі, щоб інші тести не впливали на підсумки періоду.
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using static MedLink.LIS.Tests.Api.LabFlow;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class SlowScreensReportsTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public SlowScreensReportsTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private static int I(JsonNode? n) => n!.GetValue<int>();
    private static double D(JsonNode? n) => n!.GetValue<double>();
    private static string S(JsonNode? n) => n!.GetValue<string>();

    [Fact, Trait("TZ", "FR-TND-008")]
    public async Task Critical_workload_cito_and_sources_reports_keep_their_values_after_single_pass_aggregation()
    {
        var code = "KTW" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        await Json(await Admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { labSectionId = "05ec0000-0000-0000-0000-000000000001", code, name = "Показник " + code, unit = "ммоль/л", biomaterialTypeId = 4, category = "BIOCHEM", decimalPlaces = 1, resultType = "NUMERIC" }));
        await Json(await Admin.PostAsJsonAsync($"{Base}/norms/combinations", new { testCode = code, layerType = "BASELINE", normName = "Тестова норма", normLow = 0.0, normHigh = 10.0, critHigh = 50.0 }));

        // окрема доба в минулому: у звітах за неї лише наші направлення
        var day = new DateTime(2016, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(Random.Shared.Next(0, 1400));
        var at = day.AddHours(9);
        var orders = new List<FlowOrder>();
        foreach (var (value, isCito) in new (double?, bool)[] { (5, false), (12, false), (60, true), (70, false), (null, false) })
        {
            var o = await ReceivedOrder(_f, new[] { code }, cito: isCito, orderedAt: at);
            if (value.HasValue) await Enter(_f, DemoDataSeeder.Technician, o, code, value.Value);
            orders.Add(o);
        }
        var period = $"from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}T23:59:59";

        // статуси показників — для очікуваної кількості верифікованих (авто- і ручна верифікація залежать від правил, не від звіту)
        var statuses = new List<string>();
        foreach (var o in orders)
            statuses.AddRange((await Json(await Admin.GetAsync($"{Base}/orders/{o.OrderId}")))["tests"]!.AsArray().Select(t => S(t!["status"])));
        var verified = statuses.Count(s => s is "VERIFIED" or "AUTO_VERIFIED");

        // «Критичні значення»: 5 (норма), 12 (HIGH), 60 і 70 (CRIT_HIGH); показник без результату не рахується
        var critical = await Json(await Admin.GetAsync($"{Base}/reports/critical?{period}"));
        var row = critical["rows"]!.AsArray().Single(r => S(r!["code"]) == code)!;
        Assert.Equal(4, I(row["results"]));
        Assert.Equal(3, I(row["abnormal"]));
        Assert.Equal(2, I(row["critical"]));
        Assert.Equal(50.0, D(row["criticalPct"]));
        Assert.Equal(2, I(row["called"]) + I(row["noCall"]));
        var total = critical["totalRow"]!;
        Assert.Equal(4, I(total["results"]));
        Assert.Equal(3, I(total["abnormal"]));
        Assert.Equal(2, I(total["critical"]));
        Assert.Equal(50.0, D(total["criticalPct"]));

        // «Навантаження: секції та послуги»: показник без профілю — рядок «Окремі показники»
        var workload = await Json(await Admin.GetAsync($"{Base}/reports/workload?{period}"));
        var w = workload["rows"]!.AsArray().Single(r => S(r!["service"]) == "Окремі показники")!;
        Assert.Equal(5, I(w["orders"]));
        Assert.Equal(5, I(w["tests"]));
        Assert.Equal(4, I(w["results"]));
        Assert.Equal(verified, I(w["verified"]));
        Assert.Equal(1, I(w["cito"]));
        Assert.Equal(0, I(w["rejected"]));
        Assert.Equal(5, I(workload["totalRow"]!["orders"]));
        Assert.Equal(1, I(workload["totalRow"]!["cito"]));

        // «Термінові (CITO) за місяцями»: показники місяця і показники в термінових направленнях
        var cito = await Json(await Admin.GetAsync($"{Base}/reports/cito?{period}"));
        var c = cito["rows"]!.AsArray().Single()!;
        Assert.Equal(5, I(c["orders"]));
        Assert.Equal(1, I(c["cito"]));
        Assert.Equal(20.0, D(c["citoPct"]));
        Assert.Equal(5, I(c["tests"]));
        Assert.Equal(1, I(c["citoTests"]));

        // «Відділення-замовники» (потік K3): показники одним GROUP BY за відділенням — ті самі підсумки, що й підрахунок на кожне замовлення
        var departments = await Json(await Admin.GetAsync($"{Base}/reports/departments?{period}"));
        var dt = departments["totalRow"]!;
        Assert.Equal(5, I(dt["orders"]));
        Assert.Equal(5, I(dt["tests"]));
        Assert.Equal(4, I(dt["results"]));
        Assert.Equal(1, I(dt["cito"]));
        Assert.Equal(0, I(dt["rejected"]));
        Assert.Equal(5, departments["rows"]!.AsArray().Sum(r => I(r!["tests"])));
        Assert.Equal(4, departments["rows"]!.AsArray().Sum(r => I(r!["results"])));

        // «Направлення за джерелами» — повний граф (замовлення, послуги, проби) окремими запитами: ті самі направлення й показники
        var sources = await Json(await Admin.GetAsync($"{Base}/reports/sources?{period}"));
        var src = sources["rows"]!.AsArray().Single()!;
        Assert.Equal(5, I(src["referrals"]));
        Assert.Equal(5, I(src["ordered"]));
        Assert.Equal(5, I(src["services"]));
    }
}
