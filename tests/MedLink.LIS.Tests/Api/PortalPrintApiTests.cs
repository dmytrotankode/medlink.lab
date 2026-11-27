using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using static MedLink.LIS.Tests.Api.LabFlow;

// Пакет 2.7 (кабінет пацієнта й друковані форми): динаміка показника з правилами відображення (FR-PORT-003…005),
// поетапна картина за підрозділами (FR-PORT-024), обіцяний термін і TAT за виробничим календарем (FR-GAP-053),
// єдина шапка лабораторії на друкованих формах (FR-PRN-005).

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class PortalPrintApiTests
{
    private const string Lab = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public PortalPrintApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);

    private static string S(JsonNode? n) => n!.GetValue<string>();

    /// <summary>Результат введено й видано: за потреби лікар верифікує, далі видача замовлення.</summary>
    private async Task EnterReleased(FlowOrder o, string code, double value)
    {
        var r = await Enter(_f, DemoDataSeeder.Technician, o, code, value);
        if (r["releasedAt"] != null) return;
        await Doctor.PostAsJsonAsync($"{Lab}/results/{o.Test(code)}/verify", new { comment = "Перевірено" });
        var order = await Json(await Admin.GetAsync($"{Lab}/orders/{o.OrderId}"));
        if (order["tests"]!.AsArray().Any(t => S(t!["id"]) == o.Test(code) && t["releasedAt"] == null))
            await Doctor.PostAsJsonAsync($"{Lab}/orders/{o.OrderId}/release", new { });
    }

    // ------------------------------------------------------------------ FR-PORT-003/004/005
    [Fact]
    public async Task Portal_trend_view_applies_chart_rules_corridor_and_lab_colors()
    {
        var patient = await NewPatient(_f, "Тренд");
        string View(string code) => $"{Lab}/portal/{patient}/trend/{code}/view";
        Assert.Equal("NONE", S((await Json(await Admin.GetAsync(View("GLU"))))["mode"]));

        await EnterReleased(await ReceivedOrder(_f, new[] { "GLU" }, patient), "GLU", 5.0);
        var one = await Json(await Admin.GetAsync(View("GLU")));
        Assert.Equal("SINGLE", S(one["mode"]));
        Assert.False(one["showChart"]!.GetValue<bool>());

        await EnterReleased(await ReceivedOrder(_f, new[] { "GLU" }, patient), "GLU", 6.0);
        var two = await Json(await Admin.GetAsync(View("GLU")));
        Assert.Equal("COMPARISON", S(two["mode"]));
        Assert.Equal(20.0, two["deltaPercent"]!.GetValue<double>(), 1);
        Assert.StartsWith("↑ вище попереднього на 20", S(two["comparison"]));

        await EnterReleased(await ReceivedOrder(_f, new[] { "GLU" }, patient), "GLU", 15.0);   // поза нормою
        var three = await Json(await Admin.GetAsync(View("GLU")));
        Assert.Equal("CHART", S(three["mode"]));
        Assert.True(three["showChart"]!.GetValue<bool>());
        var points = three["points"]!.AsArray();
        Assert.Equal(3, points.Count);
        Assert.Equal("green", S(points[0]!["color"]));
        Assert.NotEqual("green", S(points[2]!["color"]));
        Assert.All(points, p => { Assert.NotNull(p!["normLow"]); Assert.NotNull(p["normHigh"]); });   // межі кожної точки з її результату
    }

    [Fact]
    public void Trend_points_are_green_yellow_red_by_flag_and_corridor_change_is_reported()
    {
        Assert.Equal("green", PortalTrend.Color("NORMAL"));
        Assert.Equal("yellow", PortalTrend.Color("HIGH"));
        Assert.Equal("red", PortalTrend.Color("CRIT_HIGH"));
        var t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var json = System.Text.Json.JsonSerializer.SerializeToNode(PortalTrend.Build("X", new[]
        {
            new TrendPointInput(t0, 10, null, 5, 9, "HIGH", "u", "A"), new TrendPointInput(t0.AddDays(1), 8, null, 5, 11, "NORMAL", "u", "B"), new TrendPointInput(t0.AddDays(2), 4, null, 5, 11, "LOW", "u", "C")
        }))!;
        Assert.True(json["corridorChanges"]!.GetValue<bool>());
        Assert.Equal("CHART", S(json["mode"]));
        Assert.Equal(9.0, json["points"]![0]!["normHigh"]!.GetValue<double>());
        Assert.Equal(11.0, json["points"]![1]!["normHigh"]!.GetValue<double>());
    }

    // ------------------------------------------------------------------ FR-PORT-024
    [Fact]
    public async Task Portal_order_shows_sections_still_working_until_everything_is_released()
    {
        var o = await ReceivedOrder(_f, new[] { "GLU", "TSH" });
        await EnterReleased(o, "GLU", 5.0);
        var partial = await Json(await Admin.GetAsync($"{Lab}/portal/{o.PatientId}/orders/{o.OrderId}"));
        var sections = partial["sections"]!.AsArray();
        Assert.NotEmpty(sections);
        Assert.Equal(2, sections.Sum(s => s!["total"]!.GetValue<int>()));
        Assert.Equal(1, sections.Sum(s => s!["released"]!.GetValue<int>()));
        Assert.Contains(sections, s => s!["stillWorking"]!.GetValue<bool>());
        Assert.NotEmpty(partial["workingSections"]!.AsArray());
        Assert.Contains(partial["pendingTests"]!.AsArray(), t => S(t!["testCode"]) == "TSH");

        await EnterReleased(o, "TSH", 2.0);
        var done = await Json(await Admin.GetAsync($"{Lab}/portal/{o.PatientId}/orders/{o.OrderId}"));
        Assert.Empty(done["workingSections"]!.AsArray());
        Assert.All(done["sections"]!.AsArray(), x => Assert.Equal("DONE", S(x!["stage"])));
    }

    // ------------------------------------------------------------------ FR-GAP-053
    [Fact]
    public async Task Working_time_skips_weekends_and_cito_promise_is_calendar_time()
    {
        var calendar = await _f.InTenantAsync(db => WorkCalendar.LoadAsync(db));
        var kyiv = LabClock.Zone(null);
        // пʼятниця 20.11.2026 12:00 за Києвом (10:00 UTC) + 24 робочі години → понеділок 12:00 за Києвом
        var friday = new DateTime(2026, 11, 20, 10, 0, 0, DateTimeKind.Utc);
        Assert.Equal(new DateTime(2026, 11, 23, 10, 0, 0, DateTimeKind.Utc), calendar.AddWorkingTime(friday, TimeSpan.FromHours(24), kyiv));
        Assert.Equal(new DateTime(2026, 11, 20, 14, 0, 0, DateTimeKind.Utc), calendar.AddWorkingTime(friday, TimeSpan.FromHours(4), kyiv));
        Assert.Equal(0, calendar.WorkingMinutesBetween(new DateTime(2026, 11, 21, 8, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 22, 20, 0, 0, DateTimeKind.Utc), kyiv));
        Assert.Equal(120, calendar.WorkingMinutesBetween(friday, friday.AddHours(2), kyiv), 0.5);

        // замовлення, зареєстроване в пʼятницю: обіцяний термін — понеділок; CITO — до 2 год календарного часу
        var o = await ReceivedOrder(_f, new[] { "GLU" }, orderedAt: friday);
        var promised = (await Json(await Admin.GetAsync($"{Lab}/portal/{o.PatientId}/orders/{o.OrderId}")))["promisedReadyAt"]!.GetValue<DateTime>();
        Assert.Equal(DayOfWeek.Monday, promised.ToUniversalTime().DayOfWeek);
        var cito = await ReceivedOrder(_f, new[] { "GLU" }, cito: true, orderedAt: friday);
        var citoPromised = (await Json(await Admin.GetAsync($"{Lab}/portal/{cito.PatientId}/orders/{cito.OrderId}")))["promisedReadyAt"]!.GetValue<DateTime>();
        Assert.True((citoPromised.ToUniversalTime() - friday).TotalHours <= 2.01);

        // квитанція пацієнту з орієнтовною готовністю; TAT «у нормативі» рахується за виробничим календарем
        var receipt = await (await Admin.GetAsync($"{Lab}/orders/{o.OrderId}/receipt")).Content.ReadAsStringAsync();
        Assert.Contains("Орієнтовна готовність результатів", receipt);
        var tat = await Json(await Admin.GetAsync($"{Lab}/reports/tat"));
        Assert.Contains("виробничим календарем", S(tat["note"]));
    }

    // ------------------------------------------------------------------ FR-PRN-005
    [Fact]
    public async Task Printed_forms_share_the_laboratory_header_template()
    {
        var (connId, _, _) = await NewConnector(_f);
        var analyzer = await NewAnalyzer(_f, connId);
        var lockout = await Json(await Admin.PostAsJsonAsync($"{Lab}/qc/lockouts", new { analyzerId = analyzer, reason = "Тестове блокування" }));
        var id = S(lockout["id"]);
        await Problem(await Admin.GetAsync($"{Lab}/qc/lockouts/{id}/protocol"), HttpStatusCode.Conflict);   // ще не розблоковано
        await Json(await Admin.PostAsJsonAsync($"{Lab}/qc/lockouts/{id}/resolve", new { cause = "Калібрування", action = "Повторна калібровка" }));
        var protocol = await (await Admin.GetAsync($"{Lab}/qc/lockouts/{id}/protocol")).Content.ReadAsStringAsync();
        Assert.Contains(PrintedForms.HeaderMarker, protocol);
        Assert.Contains("Повторна калібровка", protocol);

        // супровідний лист маніфесту — та сама шапка
        var patient = await NewPatient(_f, "Маніфест");
        var order = await Json(await _f.As(DemoDataSeeder.Registrar).PostAsJsonAsync($"{Lab}/orders",
            new { patientId = patient, doctorId = DemoDataSeeder.Doctor, departmentId = _f.DivisionId(DemoDataSeeder.CollectionPointCode), profileIds = new[] { "PROF_BIOCHEM_BASE" } }));
        var barcode = S(order["samples"]![0]!["barcode"]);
        await Json(await _f.As(DemoDataSeeder.Nurse).PostAsJsonAsync($"{Lab}/samples/{barcode}/collect", new { checklist = new { idVerified = true }, volumeMl = 4.0 }));
        var manifest = await Json(await _f.As(DemoDataSeeder.Courier).PostAsJsonAsync($"{Lab}/logistics/manifests", new
        {
            originDepartmentId = _f.DivisionId(DemoDataSeeder.CollectionPointCode), destinationDepartmentId = _f.DivisionId(DemoDataSeeder.DeptCode), courierName = "Кур'єр", temperatureDispatch = 4.0, barcodes = new[] { barcode }
        }));
        var print = await (await Admin.GetAsync($"{Lab}/logistics/manifests/{S(manifest["id"])}/print")).Content.ReadAsStringAsync();
        Assert.Contains(PrintedForms.HeaderMarker, print);
        Assert.Contains(barcode, print);
        Assert.Contains(S(manifest["manifestNumber"]), print);
    }
}
