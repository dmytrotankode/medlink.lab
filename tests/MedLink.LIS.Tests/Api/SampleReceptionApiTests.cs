// Забір і прийом проби наживо (сцена «collect» ролика ХОКЛ, 04.12.2026): кожна дія з часом і виконавцем.
// Медсестра (PHLEBOTOMIST) фіксує забір з часом за чек-листом, лаборант (LAB_TECHNICIAN) приймає пробу на сторінці «Прийом проб»;
// проба і замовлення віддають ПІБ виконавців, список «Прийнято сьогодні» — прийняті від моменту, найсвіжіші першими.
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class SampleReceptionApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public SampleReceptionApiTests(LisApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static string S(JsonNode? n) => n!.GetValue<string>();
    private static string Tag() => Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    private async Task<string> CaptionAsync(string employeeId)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        string caption = "";
        await db.RunAsTenantAsync(_f.TenantId, async () => { caption = await db.Employees.AsNoTracking().Where(e => e.Id == employeeId).Select(e => e.Caption ?? "").FirstAsync(); });
        return caption;
    }

    private static async Task<(string OrderId, string Barcode)> OrderAsync(HttpClient reg, string tag)
    {
        var patient = S((await Json(await reg.PostAsJsonAsync($"{Base}/patients", new { lastName = "Прийомна", firstName = "Пацієнтка " + tag, birthDate = "1979-03-14", gender = "F" })))["id"]);
        var order = await Json(await reg.PostAsJsonAsync($"{Base}/orders", new { patientId = patient, testIds = new[] { "GLU" }, isUrgentCito = true }));
        return (S(order["id"]), S(order["samples"]![0]!["barcode"]));
    }

    [Fact]
    public async Task Collect_and_receive_carry_time_and_executor_names_and_the_reception_list_shows_received_tubes_newest_first()
    {
        var reg = _f.As(DemoDataSeeder.Registrar);
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var tech = _f.As(DemoDataSeeder.Technician);
        var nurseName = await CaptionAsync(DemoDataSeeder.Nurse);
        var techName = await CaptionAsync(DemoDataSeeder.Technician);
        Assert.False(string.IsNullOrWhiteSpace(nurseName));
        Assert.False(string.IsNullOrWhiteSpace(techName));
        var tag = Tag();
        var since = DateTime.UtcNow.AddSeconds(-5);

        var (orderId, first) = await OrderAsync(reg, tag);
        var (_, second) = await OrderAsync(reg, tag + "B");
        var (_, notReceived) = await OrderAsync(reg, tag + "C");

        // забір з часом із чек-листа (медсестра підтверджує трохи пізніше, ніж узяла кров)
        var drawnAt = DateTime.UtcNow.AddMinutes(-7);
        var collected = await Json(await nurse.PostAsJsonAsync($"{Base}/samples/{first}/collect", new { checklist = new { idVerified = true, fasting = true, orderOfDraw = true, mixing = true }, volumeMl = 3.0, collectedAt = drawnAt }));
        Assert.Equal("COLLECTED", S(collected["status"]));
        Assert.Equal(nurseName, S(collected["collectedByName"]));
        Assert.True(Math.Abs((collected["collectedAt"]!.GetValue<DateTime>().ToUniversalTime() - drawnAt).TotalSeconds) < 2);
        Assert.Null(collected["receivedByName"]);
        foreach (var bc in new[] { second, notReceived })
            await Json(await nurse.PostAsJsonAsync($"{Base}/samples/{bc}/collect", new { checklist = new { idVerified = true } }));

        // медсестра забору не приймає пробу в лабораторії (право SampleReceive — лаборант)
        Assert.Equal(HttpStatusCode.Forbidden, (await nurse.PostAsJsonAsync($"{Base}/samples/{first}/receive", new { })).StatusCode);

        // лаборант: скан → замовлення за штрихкодом з пацієнтом і виконавцем забору → прийом
        var byBarcode = await Json(await tech.GetAsync($"{Base}/orders/by-barcode/{first}"));
        Assert.Equal(orderId, S(byBarcode["id"]));
        var sampleInOrder = byBarcode["samples"]!.AsArray().First(s => S(s!["barcode"]) == first)!;
        Assert.Equal(nurseName, S(sampleInOrder["collectedByName"]));

        var received = await Json(await tech.PostAsJsonAsync($"{Base}/samples/{first}/receive", new { }));
        Assert.Equal("RECEIVED", S(received["status"]));
        Assert.Equal(DemoDataSeeder.Technician, S(received["receivedById"]));
        Assert.Equal(techName, S(received["receivedByName"]));
        Assert.Equal(nurseName, S(received["collectedByName"]));
        await Json(await tech.PostAsJsonAsync($"{Base}/samples/{second}/receive", new { }));

        var one = await Json(await tech.GetAsync($"{Base}/samples/{first}"));
        Assert.Equal(techName, S(one["receivedByName"]));

        // «Прийнято сьогодні»: лише прийняті від моменту, найсвіжіші першими, з виконавцем
        var list = (await Json(await tech.GetAsync($"{Base}/samples?receivedFrom={Uri.EscapeDataString(since.ToString("o"))}&pageSize=500")))["items"]!.AsArray();
        var barcodes = list.Select(s => S(s!["barcode"])).ToList();
        Assert.Contains(first, barcodes);
        Assert.Contains(second, barcodes);
        Assert.DoesNotContain(notReceived, barcodes);
        Assert.True(barcodes.IndexOf(second) < barcodes.IndexOf(first), "найсвіжіший прийом першим");
        Assert.All(list, s => Assert.NotNull(s!["receivedAt"]));
        Assert.Equal(techName, S(list.First(s => S(s!["barcode"]) == first)!["receivedByName"]));
    }

    // ---- SPA: сторінка «Прийом проб», кроки проби, час забору в чек-листі — стабільні data-testid для ролика
    private static string Root() =>
        typeof(SampleReceptionApiTests).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .Cast<System.Reflection.AssemblyMetadataAttribute>().First(a => a.Key == "LabRoot").Value!;

    private static string Web(params string[] parts) => File.ReadAllText(Path.Combine(new[] { Root(), "src", "MedLink.LIS.Web", "src" }.Concat(parts).ToArray()));

    [Fact]
    public void Reception_page_is_a_technician_menu_item_with_scan_accept_and_route_steps()
    {
        Assert.Contains("lab('reception', 'lab-reception'", Web("router", "laboratoryRoutes.js"));
        Assert.Contains("'lab-reception': ['SampleReceive', 'OrderReceive']", Web("utils", "menuAccess.js"));
        Assert.Contains("{ name: 'reception',", Web("components", "baseElements", "menuDrawer.vue"));

        var page = Web("pages", "laboratory", "SampleReception.vue");
        foreach (var id in new[] { "receptionPage", "receptionScan", "receptionCard", "receptionStatus", "receptionPatient", "receptionOrder", "receptionAccept", "receptionAnalyzer", "receptionRoute", "receptionTable", "receptionTabReceived" })
            Assert.Contains($"data-testid=\"{id}\"", page);
        Assert.Contains("@keyup.enter=\"scan\"", page);
        Assert.Contains("receivedFrom:", page);
        Assert.Contains("receivedByName", page);
        Assert.Contains("can('SampleReceive')", page);
        Assert.Contains("can('OrderReroute')", page);
        Assert.Contains("<receive-sample-dialog", page);
        Assert.Contains("<sample-steps", page);

        var steps = Web("components", "samples", "SampleSteps.vue");
        Assert.Contains("'sampleStep-' + s.code", steps);
        Assert.Contains("collectedByName", steps);
        Assert.Contains("receivedByName", steps);
    }

    [Fact]
    public void Collection_point_shows_steps_with_executor_and_the_checklist_has_volume_and_time()
    {
        var page = Web("pages", "laboratory", "PhlebotomyStation.vue");
        Assert.Contains("data-testid=\"sampleStatus\"", page);
        Assert.Contains("<sample-steps", page);
        Assert.Contains("collectedByName", page);
        Assert.DoesNotContain("[sample.status]", page); // сирий код статусу не показується

        var dialog = Web("components", "samples", "CollectSampleDialog.vue");
        foreach (var id in new[] { "chk-id", "chk-fasting", "chk-order", "chk-mixing", "collectVolume", "collectTime", "collectConfirm" })
            Assert.Contains($"data-testid=\"{id}\"", dialog);
        Assert.Contains("collectedAt: this.collectedAt", dialog);
    }
}
