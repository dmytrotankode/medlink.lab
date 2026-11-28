using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using static MedLink.LIS.Tests.Api.LabFlow;

// Етап A інтеграції застосунку пацієнта (PIS): адитивні поля /portal/{pid}/orders (stage, часи, hasCritical, версія/виправлення бланка, анульовані показники),
// фільтри і курсор списку (?envelope=1), report.pdf?version=N, однаковий набір результатів у /history і /trend.

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class PatientPortalStageApiTests
{
    private const string Lab = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public PatientPortalStageApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);
    private IConfiguration Config => _f.Services.GetRequiredService<IConfiguration>();
    private static string S(JsonNode? n) => n!.GetValue<string>();

    /// <summary>Введено, верифіковано й видано замовлення (лікар верифікує, далі видача).</summary>
    private async Task<JsonNode> Release(FlowOrder o, string code, double value)
    {
        var r = await Enter(_f, DemoDataSeeder.Technician, o, code, value);
        if (r["releasedAt"] == null) await Doctor.PostAsJsonAsync($"{Lab}/results/{o.Test(code)}/verify", new { comment = "Перевірено" });
        var order = await Json(await Admin.GetAsync($"{Lab}/orders/{o.OrderId}"));
        if (S(order["status"]) != "RELEASED") await Doctor.PostAsJsonAsync($"{Lab}/orders/{o.OrderId}/release", new { });
        return r;
    }

    private async Task<JsonNode> PortalOrder(string patient, string orderId) => await Json(await Admin.GetAsync($"{Lab}/portal/{patient}/orders/{orderId}"));

    private async Task<JsonArray> PortalList(string patient, string query = "") => (await Json(await Admin.GetAsync($"{Lab}/portal/{patient}/orders{query}"))).AsArray();

    [Fact]
    public async Task Stage_and_times_follow_the_order_lifecycle_and_status_stays_unchanged()
    {
        var code = await NewCustomTest(_f);
        var patient = await NewPatient(_f, "Етап");
        var created = await Json(await Admin.PostAsJsonAsync($"{Lab}/orders", new
        {
            patientId = patient, doctorId = DemoDataSeeder.Doctor, departmentId = _f.DivisionId(DemoDataSeeder.DeptCode), testIds = new[] { code }
        }));
        var orderId = S(created["id"]);
        var ordered = await PortalOrder(patient, orderId);
        Assert.Equal("ORDERED", S(ordered["stage"]));
        Assert.Equal("REGISTERED", S(ordered["status"]));
        Assert.Null(ordered["collectedAt"]);
        Assert.Null(ordered["publishedAt"]);
        Assert.Null(ordered["reportUrl"]);
        Assert.False(ordered["hasCritical"]!.GetValue<bool>());
        Assert.Equal(0, ordered["correctionCount"]!.GetValue<int>());
        Assert.NotNull(ordered["statusChangedAt"]);

        var barcode = S(created["samples"]!.AsArray()[0]!["barcode"]);
        await Json(await Admin.PostAsJsonAsync($"{Lab}/samples/{barcode}/collect", new { volumeMl = 4.0 }));
        var collected = await PortalOrder(patient, orderId);
        Assert.Equal("COLLECTED", S(collected["stage"]));
        Assert.NotNull(collected["collectedAt"]);
        Assert.True(collected["statusChangedAt"]!.GetValue<DateTime>() >= ordered["statusChangedAt"]!.GetValue<DateTime>());

        await Json(await Admin.PostAsJsonAsync($"{Lab}/samples/{barcode}/receive", new { }));
        Assert.Equal("IN_PROGRESS", S((await PortalOrder(patient, orderId))["stage"]));

        var detail = await Json(await Admin.GetAsync($"{Lab}/orders/{orderId}"));
        var flow = new FlowOrder(orderId, patient, new List<string> { barcode }, detail["tests"]!.AsArray().ToDictionary(t => S(t!["testCode"]), t => S(t!["id"])));
        await Release(flow, code, 5.0);

        var ready = await PortalOrder(patient, orderId);
        Assert.Equal("READY", S(ready["stage"]));
        Assert.Equal("RELEASED", S(ready["status"]));
        Assert.NotNull(ready["publishedAt"]);
        Assert.NotNull(ready["completedAt"]);
        Assert.NotNull(ready["collectedAt"]);
        Assert.Equal(1, ready["reportVersion"]!.GetValue<int>());
        Assert.Null(ready["correctedAt"]);
        Assert.Contains($"/portal/{patient}/orders/{orderId}/report.pdf", S(ready["reportUrl"]));
        Assert.Equal(orderId, S(ready["id"]));   // id і orderNumber стабільні
        Assert.False(string.IsNullOrEmpty(S(ready["orderNumber"])));
        Assert.Equal(S(created["orderNumber"]), S(ready["orderNumber"]));
    }

    [Fact]
    public async Task Annulment_is_visible_as_correction_without_values_and_old_report_version_stays_available()
    {
        var code = await NewCustomTest(_f);
        var keep = await NewCustomTest(_f);   // другий показник лишається, щоб поточний бланк можна було сформувати
        var patient = await NewPatient(_f, "Анул");
        var o = await ReceivedOrder(_f, new[] { code, keep }, patient);
        await Enter(_f, DemoDataSeeder.Technician, o, keep, 7);
        await Release(o, code, 31415.9);
        var before = await PortalOrder(patient, o.OrderId);
        Assert.Equal(0, before["correctionCount"]!.GetValue<int>());

        await Json(await Doctor.PostAsJsonAsync($"{Lab}/results/{o.Test(code)}/annul", new { reason = "Помилковий зразок: переплутано пробірки" }));
        var after = await PortalOrder(patient, o.OrderId);
        Assert.Equal("READY", S(after["stage"]));
        Assert.Equal(2, after["reportVersion"]!.GetValue<int>());
        Assert.Equal(1, after["correctionCount"]!.GetValue<int>());
        Assert.NotNull(after["correctedAt"]);
        Assert.True(after["statusChangedAt"]!.GetValue<DateTime>() >= before["statusChangedAt"]!.GetValue<DateTime>());
        var annulled = Assert.Single(after["annulledTests"]!.AsArray())!.AsObject();
        Assert.Equal(code, S(annulled["testCode"]));
        Assert.NotNull(annulled["annulledAt"]);
        Assert.DoesNotContain(annulled, kv => kv.Key.Contains("value", StringComparison.OrdinalIgnoreCase) || kv.Key == "flag");
        Assert.DoesNotContain("31415", annulled.ToJsonString());   // унікальне значення: "42" збігалося з фрагментом часу/id
        Assert.DoesNotContain(after["tests"]!.AsArray(), t => S(t!["testCode"]) == code);   // анульований показник зник, значення пацієнту не віддається

        foreach (var v in new[] { 1, 2 })
        {
            var pdf = await Admin.GetAsync($"{Lab}/portal/{patient}/orders/{o.OrderId}/report.pdf?version={v}");
            Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
            Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
            Assert.Equal(v.ToString(), pdf.Headers.GetValues("X-Report-Version").Single());
        }
        Assert.Equal(HttpStatusCode.NotFound, (await Admin.GetAsync($"{Lab}/portal/{patient}/orders/{o.OrderId}/report.pdf?version=9")).StatusCode);
        var current = await Admin.GetAsync($"{Lab}/portal/{patient}/orders/{o.OrderId}/report.pdf");
        Assert.Equal(HttpStatusCode.OK, current.StatusCode);
        Assert.Equal("2", current.Headers.GetValues("X-Report-Version").Single());
        // чужий пацієнт не бачить версію
        var other = await NewPatient(_f, "Інший");
        Assert.Equal(HttpStatusCode.NotFound, (await Admin.GetAsync($"{Lab}/portal/{other}/orders/{o.OrderId}/report.pdf?version=1")).StatusCode);
    }

    [Fact]
    public async Task Critical_flag_is_only_a_flag_and_the_value_stays_hidden_until_the_call()
    {
        var code = await NewCustomTest(_f);
        var patient = await NewPatient(_f, "Крит");
        var o = await ReceivedOrder(_f, new[] { code }, patient);
        var row = await Release(o, code, 77);   // Release сам вносить значення (повторне внесення дало б 409)
        var resultId = S(row["resultId"]);
        var orderTestId = o.Test(code);
        await _f.InTenantAsync(async db =>
        {
            db.CriticalAlerts.Add(new LabCriticalAlert { ResultId = resultId, OrderTestId = orderTestId, OrderId = o.OrderId, PatientId = patient, TestCode = code, Flag = "CRIT_HIGH", EscalateAt = DateTime.UtcNow.AddMinutes(30) });
            await db.SaveChangesAsync();
            return 0;
        });
        var portal = await PortalOrder(patient, o.OrderId);
        Assert.True(portal["hasCritical"]!.GetValue<bool>());
        Assert.DoesNotContain("criticalValue", portal.ToJsonString(), StringComparison.OrdinalIgnoreCase);
        Assert.True((await PortalList(patient)).Single(x => S(x!["id"]) == o.OrderId)!["hasCritical"]!.GetValue<bool>());
        // чужому пацієнту прапорець не показується
        Assert.Empty(await PortalList(await NewPatient(_f, "Чужий")));
    }

    [Fact]
    public async Task List_keeps_old_array_format_and_supports_filters_updatedSince_and_cursor_with_envelope()
    {
        var code = await NewCustomTest(_f);
        var patient = await NewPatient(_f, "Список");
        var a = await ReceivedOrder(_f, new[] { code }, patient, orderedAt: DateTime.UtcNow.AddDays(-3));
        var b = await ReceivedOrder(_f, new[] { code }, patient, orderedAt: DateTime.UtcNow.AddDays(-2));
        var c = await ReceivedOrder(_f, new[] { code }, patient, orderedAt: DateTime.UtcNow.AddDays(-1));
        await Release(a, code, 5);

        var plain = await PortalList(patient);   // без параметрів — масив, як і раніше
        Assert.Equal(3, plain.Count);
        Assert.Equal(new[] { c.OrderId, b.OrderId, a.OrderId }, plain.Select(x => S(x!["id"])).ToArray());
        Assert.All(plain, x => { Assert.NotNull(x!["status"]); Assert.NotNull(x["stage"]); Assert.NotNull(x["labStatus"]); });

        var env = await Json(await Admin.GetAsync($"{Lab}/portal/{patient}/orders?envelope=1&limit=2"));
        Assert.Equal(2, env["items"]!.AsArray().Count);
        Assert.True(env["hasMore"]!.GetValue<bool>());
        Assert.NotNull(env["serverTime"]);
        var cursor = S(env["nextCursor"]);
        var page2 = await Json(await Admin.GetAsync($"{Lab}/portal/{patient}/orders?envelope=1&limit=2&cursor={Uri.EscapeDataString(cursor)}"));
        Assert.Equal(new[] { a.OrderId }, page2["items"]!.AsArray().Select(x => S(x!["id"])).ToArray());
        Assert.False(page2["hasMore"]!.GetValue<bool>());
        Assert.Null(page2["nextCursor"]);
        await Problem(await Admin.GetAsync($"{Lab}/portal/{patient}/orders?envelope=1&cursor=%21%21"), HttpStatusCode.BadRequest);

        var ready = await PortalList(patient, "?status=READY");
        Assert.Equal(new[] { a.OrderId }, ready.Select(x => S(x!["id"])).ToArray());
        Assert.Equal(2, (await PortalList(patient, "?status=IN_PROGRESS")).Count);
        Assert.Equal(2, (await PortalList(patient, $"?from={Uri.EscapeDataString(DateTime.UtcNow.AddDays(-2.5).ToString("o"))}")).Count);
        Assert.Equal(1, (await PortalList(patient, $"?to={Uri.EscapeDataString(DateTime.UtcNow.AddDays(-2.5).ToString("o"))}")).Count);

        var changed = plain.Single(x => S(x!["id"]) == b.OrderId)!["statusChangedAt"]!.GetValue<DateTime>();
        string Since(DateTime d) => "?updatedSince=" + Uri.EscapeDataString(d.ToUniversalTime().ToString("o"));
        Assert.Equal(3, (await PortalList(patient, Since(new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc)))).Count);
        Assert.DoesNotContain(await PortalList(patient, Since(changed)), x => S(x!["id"]) == b.OrderId);   // суворо пізніше
        Assert.Contains(await PortalList(patient, Since(changed.AddSeconds(-1))), x => S(x!["id"]) == b.OrderId);
        Assert.Empty(await PortalList(patient, Since(DateTime.UtcNow.AddYears(5))));
    }

    [Fact]
    public async Task Cancelled_orders_are_hidden_by_default_and_shown_only_on_explicit_status_filter()
    {
        var code = await NewCustomTest(_f);
        var patient = await NewPatient(_f, "Скас");
        var created = await Json(await Admin.PostAsJsonAsync($"{Lab}/orders", new
        {
            patientId = patient, doctorId = DemoDataSeeder.Doctor, departmentId = _f.DivisionId(DemoDataSeeder.DeptCode), testIds = new[] { code }
        }));
        await Json(await Admin.PostAsJsonAsync($"{Lab}/orders/{S(created["id"])}/cancel", new { reason = "Помилково створено" }));
        Assert.Empty(await PortalList(patient));
        var cancelled = Assert.Single(await PortalList(patient, "?status=CANCELLED"))!;
        Assert.Equal("CANCELLED", S(cancelled["stage"]));
    }

    [Fact]
    public async Task Portal_link_token_is_carried_into_report_url_and_anonymous_orders_are_not_listed()
    {
        var code = await NewCustomTest(_f);
        var patient = await NewPatient(_f, "Токен");
        var o = await ReceivedOrder(_f, new[] { code }, patient);
        await Release(o, code, 5);
        var token = PortalAccess.CreateToken(Config, patient, DateTime.UtcNow);
        var anon = _f.CreateClient();
        var order = await Json(await anon.GetAsync($"{Lab}/portal/{patient}/orders/{o.OrderId}?access={Uri.EscapeDataString(token)}"));
        Assert.Contains("access=", S(order["reportUrl"]));
        var pdf = await anon.GetAsync(S(order["reportUrl"]) + "&version=1");
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        await _f.InTenantAsync(async db => { var ord = await db.Orders.FirstAsync(x => x.Id == o.OrderId); ord.IsAnonymous = true; await db.SaveChangesAsync(); return 0; });
        Assert.Empty(await PortalList(patient));
        Assert.Equal(HttpStatusCode.NotFound, (await Admin.GetAsync($"{Lab}/portal/{patient}/orders/{o.OrderId}")).StatusCode);
    }

    [Fact]
    public async Task History_trend_and_orders_use_the_same_released_set_and_trend_point_has_method_and_analyzer_fields()
    {
        var c1 = await NewCustomTest(_f);
        var c2 = await NewCustomTest(_f, manual: true);   // лише ручна верифікація — після внесення лишається закритим
        var patient = await NewPatient(_f, "Історія");
        var o = await ReceivedOrder(_f, new[] { c1, c2 }, patient);
        var r1 = await Enter(_f, DemoDataSeeder.Technician, o, c1, 5);
        if (r1["releasedAt"] == null) await Doctor.PostAsJsonAsync($"{Lab}/results/{o.Test(c1)}/verify", new { comment = "Перевірено" });
        await Enter(_f, DemoDataSeeder.Technician, o, c2, 6);   // другий — не відкритий

        var portal = await PortalOrder(patient, o.OrderId);
        Assert.NotEqual("RELEASED", S(portal["status"]));
        Assert.Equal(1, portal["progress"]!["releasedTests"]!.GetValue<int>());

        var history = await Json(await Admin.GetAsync($"{Lab}/portal/{patient}/history"));
        var codes = history["tests"]!.AsArray().Select(t => S(t!["testCode"])).ToArray();
        Assert.Equal(new[] { c1 }, codes);   // як у /trend: лише відкриті тести, навіть якщо замовлення ще не видано
        Assert.Contains(history["orders"]!.AsArray(), x => S(x!["id"]) == o.OrderId);
        var t1 = (await Json(await Admin.GetAsync($"{Lab}/portal/{patient}/trend/{c1}"))).AsArray();
        Assert.Single(t1);
        Assert.True(t1[0]!.AsObject().ContainsKey("method") && t1[0]!.AsObject().ContainsKey("performer") && t1[0]!.AsObject().ContainsKey("analyzer"));
        Assert.Empty((await Json(await Admin.GetAsync($"{Lab}/portal/{patient}/trend/{c2}"))).AsArray());
        var view = await Json(await Admin.GetAsync($"{Lab}/portal/{patient}/trend/{c1}/view"));
        Assert.True(view["points"]![0]!.AsObject().ContainsKey("method"));
    }
}
