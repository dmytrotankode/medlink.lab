// Холодовий ланцюг на рівні пробірки (FR-LOG-002) і CITO SLA КДЛ наживо (FR-REG-004) поверх логістики й замовлень лінії feedback.
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class ColdChainSlaApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public ColdChainSlaApiTests(LisApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task Problem(HttpResponseMessage r, HttpStatusCode status)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == status, $"{(int)status} expected, {(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
    }

    private static string S(JsonNode? n) => n!.GetValue<string>();
    private static bool B(JsonNode? n) => n!.GetValue<bool>();
    private static string Tag() => Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    private static async Task<string> PatientAsync(HttpClient c, string tag) =>
        S((await Json(await c.PostAsJsonAsync($"{Base}/patients", new { lastName = "Холодова", firstName = "Пацієнтка " + tag, birthDate = "1984-05-06", gender = "F" })))["id"]);

    /// <summary>Замовлення з однією пробіркою: створено й забрано (пробірка готова до маніфесту).</summary>
    private static async Task<(string OrderId, string Barcode)> CollectedOrderAsync(HttpClient reg, HttpClient nurse, string patientId, bool cito = false, params string[] codes)
    {
        var order = await Json(await reg.PostAsJsonAsync($"{Base}/orders", new { patientId, testIds = codes, isUrgentCito = cito }));
        var barcode = S(order["samples"]![0]!["barcode"]);
        await Json(await nurse.PostAsJsonAsync($"{Base}/samples/{barcode}/collect", new { checklist = new { idVerified = true }, volumeMl = 4.0 }));
        return (S(order["id"]), barcode);
    }

    private async Task<JsonNode> ManifestReceiveAsync(string barcode, double dispatch, double receipt)
    {
        var courier = _f.As(DemoDataSeeder.Courier);
        var tech = _f.As(DemoDataSeeder.Technician);
        var manifest = await Json(await courier.PostAsJsonAsync($"{Base}/logistics/manifests", new
        {
            originDepartmentId = _f.DivisionId(DemoDataSeeder.CollectionPointCode), destinationDepartmentId = _f.DivisionId(DemoDataSeeder.DeptCode),
            courierName = "Холодний кур'єр", temperatureDispatch = dispatch, barcodes = new[] { barcode }
        }));
        return await Json(await tech.PostAsJsonAsync($"{Base}/logistics/manifests/{manifest["id"]}/receive", new { temperatureReceipt = receipt, receivedBarcodes = new[] { barcode } }));
    }

    private static JsonNode SampleOf(JsonNode order, string barcode) => order["samples"]!.AsArray().First(s => S(s!["barcode"]) == barcode)!;

    // ---- FR-LOG-002: порушення з маніфесту позначає пробірку, видно в пробі й рядку worklist; прийом і автоверифікацію не блокує
    [Fact]
    public async Task Manifest_out_of_corridor_marks_each_received_tube_and_warns_on_the_worklist_without_blocking_autoverification()
    {
        var reg = _f.As(DemoDataSeeder.Registrar);
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var tech = _f.As(DemoDataSeeder.Technician);
        var tag = Tag();
        var patient = await PatientAsync(reg, tag);

        var (orderId, barcode) = await CollectedOrderAsync(reg, nurse, patient, false, "GLU");
        var manifest = await ManifestReceiveAsync(barcode, 5.0, 12.0);
        Assert.True(B(manifest["isColdChainViolated"]));

        var order = await Json(await tech.GetAsync($"{Base}/orders/{orderId}"));
        var sample = SampleOf(order, barcode);
        Assert.True(B(sample["isColdChainViolated"]));
        Assert.Equal(12.0, sample["receiptTemperatureC"]!.GetValue<double>());
        Assert.Contains(S(manifest["manifestNumber"]), S(sample["coldChainNote"]));
        Assert.Contains(sample["sampleWarnings"]!.AsArray(), w => S(w).StartsWith(SampleColdChain.Warning));

        var testId = S(order["tests"]![0]!["id"]);
        var rows = await Json(await tech.GetAsync($"{Base}/worklist?orderId={orderId}"));
        var row = rows["items"]!.AsArray().First(r => S(r!["orderTestId"]) == testId)!;
        Assert.True(B(row["isColdChainViolated"]));
        Assert.Contains(row["sampleWarnings"]!.AsArray(), w => S(w).StartsWith(SampleColdChain.Warning));

        // рішення лінії feedback: порушення лише попереджає, нормальний результат автоверифікується
        var glu = await Json(await tech.PutAsJsonAsync($"{Base}/results/{testId}", new { numericValue = 5.2 }));
        Assert.Equal("AUTO_VERIFIED", S(glu["status"]));

        // маніфест у коридорі: температура прийому записана в пробірку, позначки немає
        var (orderOk, barcodeOk) = await CollectedOrderAsync(reg, nurse, patient, false, "GLU");
        Assert.False(B((await ManifestReceiveAsync(barcodeOk, 4.0, 6.0))["isColdChainViolated"]));
        var ok = SampleOf(await Json(await tech.GetAsync($"{Base}/orders/{orderOk}")), barcodeOk);
        Assert.False(B(ok["isColdChainViolated"]));
        Assert.Equal(6.0, ok["receiptTemperatureC"]!.GetValue<double>());
        Assert.Empty(ok["sampleWarnings"]!.AsArray());
    }

    // ---- FR-LOG-002: ручна позначка при прийомі — з поясненням; зняття — з причиною (аудит зберігає попередній стан)
    [Fact]
    public async Task Manual_cold_chain_mark_needs_a_note_and_removal_needs_a_reason()
    {
        var reg = _f.As(DemoDataSeeder.Registrar);
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var tech = _f.As(DemoDataSeeder.Technician);
        var admin = _f.As(DemoDataSeeder.Admin);
        var patient = await PatientAsync(reg, Tag());
        var (orderId, barcode) = await CollectedOrderAsync(reg, nurse, patient, false, "GLU");

        await Problem(await tech.PostAsJsonAsync($"{Base}/samples/{barcode}/receive", new { isColdChainViolated = true, temperatureC = 15.5 }), HttpStatusCode.BadRequest);
        var received = await Json(await tech.PostAsJsonAsync($"{Base}/samples/{barcode}/receive", new { isColdChainViolated = true, temperatureC = 15.5, coldChainNote = "Термоконтейнер без акумуляторів холоду" }));
        Assert.True(B(received["isColdChainViolated"]));
        Assert.Equal(15.5, received["receiptTemperatureC"]!.GetValue<double>());
        Assert.Equal("Термоконтейнер без акумуляторів холоду", S(received["coldChainNote"]));

        await Problem(await admin.PutAsJsonAsync($"{Base}/samples/{barcode}", new { isColdChainViolated = false }), HttpStatusCode.BadRequest);
        var cleared = await Json(await admin.PutAsJsonAsync($"{Base}/samples/{barcode}", new { isColdChainViolated = false, coldChainNote = "Логер підтвердив 4–6 °C, термометр прийому несправний" }));
        Assert.False(B(cleared["isColdChainViolated"]));
        Assert.Null(cleared["coldChainNote"]);
        Assert.Equal(15.5, cleared["receiptTemperatureC"]!.GetValue<double>());

        var audit = await _f.InTenantAsync(db => db.AuditLog.AsNoTracking().Where(a => a.Entity == "lab_order_sample" && a.Action == "UPDATE" && a.EntityId == S(received["id"])).ToListAsync());
        Assert.Contains(audit, a => (System.Text.Json.Nodes.JsonNode.Parse(a.BeforeJson ?? "{}")?["coldChainNote"]?.GetValue<string>() ?? "").Contains("Термоконтейнер"));
        Assert.NotNull(orderId);
    }

    // ---- FR-REG-004: строк CITO записано в замовлення; позначка CITO пізніше — строк від моменту позначення; зняття — строк знято
    [Fact]
    public async Task Cito_order_gets_a_due_time_from_the_order_and_toggling_cito_sets_or_clears_it()
    {
        var reg = _f.As(DemoDataSeeder.Registrar);
        var patient = await PatientAsync(reg, Tag());

        var cito = await Json(await reg.PostAsJsonAsync($"{Base}/orders", new { patientId = patient, testIds = new[] { "GLU" }, isUrgentCito = true }));
        var due = cito["citoDueAt"]!.GetValue<DateTime>();
        var at = cito["orderDatetime"]!.GetValue<DateTime>();
        Assert.Equal(CitoSla.Minutes, (int)Math.Round((due - at).TotalMinutes));
        Assert.False(B(cito["citoOverdue"]));

        var routine = await Json(await reg.PostAsJsonAsync($"{Base}/orders", new { patientId = patient, testIds = new[] { "GLU" } }));
        Assert.Null(routine["citoDueAt"]);
        var before = DateTime.UtcNow;
        var marked = await Json(await reg.PutAsJsonAsync($"{Base}/orders/{S(routine["id"])}", new { isUrgentCito = true }));
        var markedDue = marked["citoDueAt"]!.GetValue<DateTime>();
        Assert.InRange(markedDue, before.AddMinutes(CitoSla.Minutes - 1), DateTime.UtcNow.AddMinutes(CitoSla.Minutes + 1));
        var unmarked = await Json(await reg.PutAsJsonAsync($"{Base}/orders/{S(routine["id"])}", new { isUrgentCito = false }));
        Assert.Null(unmarked["citoDueAt"]);
    }

    // ---- FR-REG-004: прострочене CITO видно наживо; фоновий прохід один раз фіксує порушення; видане замовлення зі списку зникає
    [Fact]
    public async Task Overdue_cito_is_live_on_the_card_worklist_and_cito_screen_and_the_pass_records_the_breach_once()
    {
        var reg = _f.As(DemoDataSeeder.Registrar);
        var nurse = _f.As(DemoDataSeeder.Nurse);
        var tech = _f.As(DemoDataSeeder.Technician);
        var patient = await PatientAsync(reg, Tag());
        var (orderId, _) = await CollectedOrderAsync(reg, nurse, patient, true, "GLU", "CREAT");
        await _f.InTenantAsync(async db =>
        {
            var o = await db.Orders.SingleAsync(x => x.Id == orderId);
            o.SlaDueAt = DateTime.UtcNow.AddMinutes(-10);
            await db.SaveChangesAsync();
            return 0;
        });

        var card = await Json(await tech.GetAsync($"{Base}/orders/{orderId}"));
        Assert.True(B(card["citoOverdue"]));
        Assert.Null(card["citoBreachedAt"]);
        var rows = await Json(await tech.GetAsync($"{Base}/worklist?orderId={orderId}"));
        Assert.Contains(rows["items"]!.AsArray(), r => S(r!["orderId"]) == orderId && B(r["citoOverdue"]) && r["citoDueAt"] != null);

        var live = await Json(await tech.GetAsync($"{Base}/cito/sla"));
        Assert.Equal(CitoSla.Minutes, live["slaMinutes"]!.GetValue<int>());
        var item = live["items"]!.AsArray().First(i => S(i!["orderId"]) == orderId)!;
        Assert.True(B(item["overdue"]));
        Assert.True(item["remainingMinutes"]!.GetValue<int>() < 0);
        Assert.Equal(2, item["tests"]!.GetValue<int>());

        var engine = _f.Services.GetRequiredService<CitoSlaEngine>();
        var first = await engine.RunAsync(null, default, _f.TenantId);
        Assert.True(first.Breached >= 1);
        var breachedAt = await _f.InTenantAsync(db => db.Orders.AsNoTracking().Where(o => o.Id == orderId).Select(o => o.SlaBreachedAt).SingleAsync());
        Assert.NotNull(breachedAt);
        await engine.RunAsync(null, default, _f.TenantId);
        var audits = await _f.InTenantAsync(db => db.AuditLog.AsNoTracking().CountAsync(a => a.Action == "CITO_SLA_BREACH" && a.EntityId == orderId));
        Assert.Equal(1, audits);
        Assert.NotNull((await Json(await tech.GetAsync($"{Base}/orders/{orderId}")))["citoBreachedAt"]);

        // видане (скасоване) замовлення більше не в роботі — зі списку CITO зникає
        await _f.InTenantAsync(async db =>
        {
            var o = await db.Orders.SingleAsync(x => x.Id == orderId);
            o.Status = "CANCELLED";
            await db.SaveChangesAsync();
            return 0;
        });
        var after = await Json(await tech.GetAsync($"{Base}/cito/sla"));
        Assert.DoesNotContain(after["items"]!.AsArray(), i => S(i!["orderId"]) == orderId);
        Assert.False(B((await Json(await tech.GetAsync($"{Base}/orders/{orderId}")))["citoOverdue"]));
    }

    // ---- Прохід CITO SLA іде по організаціях: замовлення іншої організації не видно й не позначається
    [Fact]
    public async Task Cito_screen_and_pass_stay_within_the_tenant()
    {
        var other = await _f.CreateTenantAsync();
        var otherClient = await _f.AsAsync(other);
        var mine = await Json(await _f.As(DemoDataSeeder.Technician).GetAsync($"{Base}/cito/sla"));
        var theirs = await Json(await otherClient.GetAsync($"{Base}/cito/sla"));
        var mineIds = mine["items"]!.AsArray().Select(i => S(i!["orderId"])).ToHashSet();
        Assert.DoesNotContain(theirs["items"]!.AsArray(), i => mineIds.Contains(S(i!["orderId"])));
        var res = await _f.Services.GetRequiredService<CitoSlaEngine>().RunAsync(null, default, other.TenantId);
        Assert.Equal(0, res.Breached);
    }
}
