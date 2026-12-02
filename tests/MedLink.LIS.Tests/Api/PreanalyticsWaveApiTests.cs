// Преаналітика-хвиля (пакет 3.5): пункти забору, резервні штрихкоди й простій ЛІС, офлайн-синхронізація, робочі штативи,
// PWA кур'єра, сповіщення клініки про критичні значення, політика зберігання й акти утилізації
// (FR-PRE-001, FR-TL-023/024, FR-TND-006/025, FR-GAP-050/071, FR-REF-004)
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static MedLink.LIS.Tests.Api.LabFlow;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class PreanalyticsWaveApiTests
{
    private const string Api = "/api/v1/lab/";
    private readonly LisApiFactory _f;
    public PreanalyticsWaveApiTests(LisApiFactory f) => _f = f;

    private static string S(JsonNode? n) => n!.ToString();
    private static string Uniq() => Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    // ---------- FR-PRE-001: профіль пункту забору ----------
    [Fact]
    public async Task Collection_point_profile_is_saved_read_and_guarded()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var point = _f.DivisionId(DemoDataSeeder.CollectionPointCode);
        var list = await Json(await admin.GetAsync(Api + "collection-points"));
        Assert.Contains(list.AsArray(), p => S(p!["divisionId"]) == point);
        var saved = await Json(await admin.PutAsJsonAsync(Api + $"collection-points/{point}", new { address = "вул. Тестова, 1", workSchedule = "Пн–Пт 08:00–12:00", responsibleNurseId = DemoDataSeeder.Nurse, notes = "Профіль тесту" }));
        Assert.Equal("вул. Тестова, 1", S(saved["address"]));
        Assert.Equal(DemoDataSeeder.Nurse, S(saved["responsibleNurseId"]));
        Assert.True(saved["hasProfile"]!.GetValue<bool>());
        var read = await Json(await _f.As(DemoDataSeeder.Registrar).GetAsync(Api + $"collection-points/{point}")); // читання доступне реєстратору
        Assert.Equal("Пн–Пт 08:00–12:00", S(read["workSchedule"]));
        await Problem(await admin.PutAsJsonAsync(Api + $"collection-points/{point}", new { responsibleNurseId = "no-such-employee" }), HttpStatusCode.BadRequest);
        await Problem(await _f.As(DemoDataSeeder.Nurse).PutAsJsonAsync(Api + $"collection-points/{point}", new { notes = "x" }), HttpStatusCode.Forbidden);
        // не пункт забору — 409
        await Problem(await admin.PutAsJsonAsync(Api + $"collection-points/{_f.DivisionId(DemoDataSeeder.DeptCode)}", new { notes = "x" }), HttpStatusCode.Conflict);
        await Problem(await admin.GetAsync(Api + "collection-points/unknown-division"), HttpStatusCode.NotFound);
    }

    // ---------- Права: нові дії недоступні сторонім ролям ----------
    [Fact]
    public async Task Wave_actions_are_denied_without_the_operation_right()
    {
        var doctor = _f.As(DemoDataSeeder.Doctor);
        await Problem(await doctor.PostAsJsonAsync(Api + "downtime/reserve-ranges", new { divisionId = _f.DivisionId(DemoDataSeeder.CollectionPointCode), count = 5 }), HttpStatusCode.Forbidden);
        await Problem(await _f.As(DemoDataSeeder.Registrar).PostAsJsonAsync(Api + "downtime/incidents", new { startedAt = DateTime.UtcNow.AddHours(-1) }), HttpStatusCode.Forbidden);
        await Problem(await _f.As(DemoDataSeeder.Courier).PostAsJsonAsync(Api + "work-racks", new { code = "X" + Uniq(), name = "x" }), HttpStatusCode.Forbidden);
        await Problem(await _f.As(DemoDataSeeder.Registrar).PostAsJsonAsync(Api + "biobank/retention-policies", new { retentionDays = 5 }), HttpStatusCode.Forbidden);
    }

    // ---------- FR-TL-022/023/024 + FR-TND-006: простій, резервні штрихкоди, офлайн-синхронізація, звірка ----------
    [Fact]
    public async Task Downtime_reserve_range_backdated_registration_idempotent_offline_sync_and_reconciliation()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        // СОП і форми простою (FR-TL-022)
        var overview = await Json(await admin.GetAsync(Api + "downtime"));
        Assert.NotNull(overview);
        foreach (var kind in new[] { "referral", "registration-journal", "results-journal" })
        {
            var r = await admin.GetAsync(Api + "downtime/forms/" + kind);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            Assert.Contains("<html", await r.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        }
        await Problem(await admin.GetAsync(Api + "downtime/forms/unknown"), HttpStatusCode.NotFound);

        // видача діапазону пункту забору (FR-TL-023)
        var point = _f.DivisionId(DemoDataSeeder.CollectionPointCode);
        var range = await Json(await admin.PostAsJsonAsync(Api + "downtime/reserve-ranges", new { divisionId = point, count = 10, prefix = "Z" + Guid.NewGuid().ToString("N")[..2].ToUpperInvariant(), issuedTo = "Тест" }));
        var first = range["first"]!.GetValue<string>();
        var prefix = range["prefix"]!.GetValue<string>();
        var digits = range["digits"]!.GetValue<int>();
        var from = range["rangeFrom"]!.GetValue<long>();
        string Code(int i) => prefix + (from + i).ToString(new string('0', digits));
        Assert.Equal(first, Code(0));
        var labels = await admin.GetAsync(Api + $"downtime/reserve-ranges/{range["id"]!.GetValue<string>()}/labels");
        Assert.Equal(HttpStatusCode.OK, labels.StatusCode);

        // реєстрація заднім числом: кількість штрихкодів має збігатися з планом пробірок
        var patient = await NewPatient(_f);
        var collectedAt = DateTime.UtcNow.AddHours(-3);
        object Req(string pid, params string[] barcodes) => new
        {
            patientId = pid, doctorId = DemoDataSeeder.Doctor, departmentId = point, testIds = new[] { "GLU" },
            backdated = new { collectedAt, reserveBarcodes = barcodes, reason = "Простій ЛІС" }
        };
        await Problem(await admin.PostAsJsonAsync(Api + "orders", Req(patient, "BAD", "BAD2", "BAD3", "BAD4")), HttpStatusCode.BadRequest);
        var order = await Json(await admin.PostAsJsonAsync(Api + "orders", Req(patient, Code(0))));
        Assert.True(order["isBackdated"]!.GetValue<bool>());
        Assert.Equal(Code(0), order["samples"]![0]!["barcode"]!.GetValue<string>());
        Assert.True(order["samples"]![0]!["isReserveBarcode"]!.GetValue<bool>());
        Assert.Equal("COLLECTED", order["samples"]![0]!["status"]!.GetValue<string>().ToUpperInvariant());
        // повторне використання того самого штрихкоду — 409
        await Problem(await admin.PostAsJsonAsync(Api + "orders", Req(await NewPatient(_f), Code(0))), HttpStatusCode.Conflict);
        // стороння роль без права на введення заднім числом
        await Problem(await _f.As(DemoDataSeeder.Courier).PostAsJsonAsync(Api + "orders", Req(patient, Code(1))), HttpStatusCode.Forbidden);

        // офлайн-синхронізація: ідемпотентність за client_id, конфлікт штрихкода на екран звірки
        var clientOk = Guid.NewGuid().ToString("N");
        var clientBad = Guid.NewGuid().ToString("N");
        var batch = new
        {
            deviceId = "pwa-test",
            items = new object[]
            {
                new { clientId = clientOk, order = Req(await NewPatient(_f), Code(2)) },
                new { clientId = clientBad, order = Req(await NewPatient(_f), Code(0)) }
            }
        };
        var sync = await Json(await admin.PostAsJsonAsync(Api + "downtime/offline-sync", batch));
        Assert.Equal(1, sync["accepted"]!.GetValue<int>());
        Assert.Equal(1, sync["conflicts"]!.GetValue<int>());
        var conflict = sync["results"]!.AsArray().Single(r => r!["clientId"]!.GetValue<string>() == clientBad)!;
        Assert.Equal("BARCODE_IN_USE", conflict["conflictCode"]!.GetValue<string>());
        var again = await Json(await admin.PostAsJsonAsync(Api + "downtime/offline-sync", batch));
        Assert.Equal(0, again["accepted"]!.GetValue<int>());
        Assert.Equal(2, again["duplicates"]!.GetValue<int>());

        var open = await Json(await admin.GetAsync(Api + "downtime/offline-sync?unresolvedOnly=true"));
        var row = open.AsArray().Single(r => r!["clientId"]!.GetValue<string>() == clientBad)!;
        Assert.NotNull(row["payload"]);
        // розв'язання: повтор із вільним штрихком реєструє замовлення
        var fixedOrder = Req(await NewPatient(_f), Code(3));
        var resolved = await Json(await admin.PostAsJsonAsync(Api + $"downtime/offline-sync/{row["id"]!.GetValue<string>()}/resolve", new { action = "RETRY", order = fixedOrder, note = "Виправлено" }));
        Assert.Equal("OK", resolved["outcome"]!["result"]!.GetValue<string>());
        var summary = await Json(await admin.GetAsync(Api + "downtime/offline-sync/summary"));
        Assert.True(summary["ok"]!.GetValue<int>() >= 2);
        // закриття без пояснення неможливе
        var dismissRow = await Json(await admin.PostAsJsonAsync(Api + "downtime/offline-sync", new { items = new object[] { new { clientId = Guid.NewGuid().ToString("N"), order = Req(await NewPatient(_f), Code(0)) } } }));
        var dismissId = (await Json(await admin.GetAsync(Api + "downtime/offline-sync?unresolvedOnly=true"))).AsArray().First()!["id"]!.GetValue<string>();
        await Problem(await admin.PostAsJsonAsync(Api + $"downtime/offline-sync/{dismissId}/resolve", new { action = "DISMISS" }), HttpStatusCode.BadRequest);
        await Json(await admin.PostAsJsonAsync(Api + $"downtime/offline-sync/{dismissId}/resolve", new { action = "DISMISS", note = "Дублікат паперового бланка" }));
        Assert.NotNull(dismissRow);

        // інцидент простою й екран «Після простою» (FR-TL-024)
        var incident = await Json(await admin.PostAsJsonAsync(Api + "downtime/incidents", new { startedAt = collectedAt.AddHours(-1), endedAt = DateTime.UtcNow, reason = "Збій мережі" }));
        var id = incident["id"]!.GetValue<string>();
        var rec = await Json(await admin.GetAsync(Api + $"downtime/incidents/{id}/reconciliation"));
        Assert.Contains(rec["backdatedOrders"]!.AsArray(), o => o!["orderNumber"]!.GetValue<string>() == order["orderNumber"]!.GetValue<string>());
        var done = await Json(await admin.PostAsJsonAsync(Api + $"downtime/incidents/{id}/reconcile", new { note = "Усі записи звірено" }));
        Assert.Equal("RECONCILED", done["status"]!.GetValue<string>());
        Assert.NotNull(done["nonconformityId"]);
    }

    // ---------- FR-TND-025: робочі штативи ----------
    [Fact]
    public async Task Work_racks_auto_and_manual_positions_lookup_map_and_release()
    {
        var tech = _f.As(DemoDataSeeder.Technician);
        var code = "WR-" + Guid.NewGuid().ToString("N")[..6];
        var rack = await Json(await tech.PostAsJsonAsync(Api + "work-racks", new { code, name = "Штатив відділення", kind = "DEPARTMENT", positionsCount = 3 }));
        var id = rack["id"]!.GetValue<string>();
        await Problem(await tech.PostAsJsonAsync(Api + "work-racks", new { code, name = "дубль" }), HttpStatusCode.Conflict);
        await Problem(await tech.PostAsJsonAsync(Api + "work-racks", new { code = code + "X", name = "x", positionsCount = 0 }), HttpStatusCode.BadRequest);
        await Problem(await _f.As(DemoDataSeeder.Nurse).PostAsJsonAsync(Api + "work-racks", new { code = code + "N", name = "x" }), HttpStatusCode.Forbidden);

        var s1 = await ReceivedOrder(_f, new[] { "GLU" });
        var s2 = await ReceivedOrder(_f, new[] { "GLU" });
        var s3 = await ReceivedOrder(_f, new[] { "GLU" });
        var s4 = await ReceivedOrder(_f, new[] { "GLU" });
        var p1 = await Json(await tech.PostAsJsonAsync(Api + $"work-racks/{id}/place", new { barcode = s1.Barcode }));
        Assert.Equal(1, p1["position"]!.GetValue<int>());
        var p3 = await Json(await tech.PostAsJsonAsync(Api + $"work-racks/{id}/place", new { barcode = s3.Barcode, position = 3 }));
        Assert.Equal(3, p3["position"]!.GetValue<int>());
        var p2 = await Json(await tech.PostAsJsonAsync(Api + $"work-racks/{id}/place", new { barcode = s2.Barcode }));
        Assert.Equal(2, p2["position"]!.GetValue<int>()); // наступна вільна
        // повна позиція, повторне розміщення, штатив заповнений
        await Problem(await tech.PostAsJsonAsync(Api + $"work-racks/{id}/place", new { barcode = s4.Barcode, position = 2 }), HttpStatusCode.Conflict);
        await Problem(await tech.PostAsJsonAsync(Api + $"work-racks/{id}/place", new { barcode = s1.Barcode }), HttpStatusCode.Conflict);
        await Problem(await tech.PostAsJsonAsync(Api + $"work-racks/{id}/place", new { barcode = s4.Barcode }), HttpStatusCode.Conflict);
        await Problem(await tech.PostAsJsonAsync(Api + $"work-racks/{id}/place", new { barcode = s4.Barcode, position = 9 }), HttpStatusCode.BadRequest);

        var byPos = await Json(await tech.GetAsync(Api + $"work-racks/lookup?rackId={id}&position=2"));
        Assert.Equal(s2.Barcode, byPos["barcode"]!.GetValue<string>());
        var byCode = await Json(await tech.GetAsync(Api + $"work-racks/lookup?barcode={s3.Barcode}"));
        Assert.Equal(3, byCode["position"]!.GetValue<int>());
        var map = await tech.GetAsync(Api + $"work-racks/{id}/map");
        var html = await map.Content.ReadAsStringAsync();
        Assert.Contains(s1.Barcode, html);
        Assert.Contains(s3.Barcode, html);

        // звільнення позиції і повторне використання
        await Json(await tech.PostAsJsonAsync(Api + $"work-racks/{id}/release?position=2", new { }));
        var again = await Json(await tech.PostAsJsonAsync(Api + $"work-racks/{id}/place", new { barcode = s4.Barcode }));
        Assert.Equal(2, again["position"]!.GetValue<int>());
        await Json(await tech.PostAsJsonAsync(Api + $"work-racks/{id}/release", new { }));
        var detail = await Json(await tech.GetAsync(Api + $"work-racks/{id}"));
        Assert.Empty(detail["positions"]!.AsArray());
        Assert.Equal("FREE", detail["rack"]!["status"]!.GetValue<string>());
    }

    // ---------- FR-GAP-071: PWA кур'єра — події ідемпотентні, відхилені фіксуються ----------
    [Fact]
    public async Task Courier_sync_is_idempotent_and_rejects_unknown_codes()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var settings = Api + "settings/lab";
        var before = await Json(await admin.GetAsync(settings));
        await Json(await admin.PutAsJsonAsync(settings, new { modules = new Dictionary<string, bool> { ["preanalytics"] = true } }));
        try { await CourierBody(); }
        finally
        {
            await Json(await admin.PutAsJsonAsync(settings, new
            {
                identificationScheme = "TUBE_UNIQUE", preprintedBarcodes = before["preprintedBarcodes"]!.GetValue<bool>(), acceptLongBarcodes = before["acceptLongBarcodes"]!.GetValue<bool>(),
                courierMaxTransitMinutes = before["courierMaxTransitMinutes"]!.GetValue<int>(), modules = new Dictionary<string, bool> { ["preanalytics"] = before["modulePreanalytics"]!.GetValue<bool>() }
            }));
        }
    }

    private async Task CourierBody()
    {
        var courier = _f.As(DemoDataSeeder.Admin); // у демо-даних «Кур'єр» має профіль логіста без права CourierSync
        var ev = new { clientEventId = Guid.NewGuid().ToString("N"), code = "NO-SUCH-" + Guid.NewGuid().ToString("N")[..6], action = "PICKUP", latitude = 50.45, longitude = 30.52, scannedAt = DateTime.UtcNow };
        var first = await Json(await courier.PostAsJsonAsync(Api + "courier/scans", new { deviceId = "pwa", events = new[] { ev } }));
        Assert.Equal(1, first["rejected"]!.GetValue<int>());
        var second = await Json(await courier.PostAsJsonAsync(Api + "courier/scans", new { deviceId = "pwa", events = new[] { ev } }));
        Assert.Equal(1, second["duplicates"]!.GetValue<int>());
        var bad = await Json(await courier.PostAsJsonAsync(Api + "courier/scans", new { events = new[] { new { clientEventId = Guid.NewGuid().ToString("N"), code = "X", action = "PICKUP", latitude = 123.0, longitude = 30.0 } } }));
        Assert.Equal(1, bad["rejected"]!.GetValue<int>());
    }

    // ---------- FR-TND-006 / FR-GAP-071: service worker і маніфест ----------
    [Fact]
    public async Task Pwa_service_worker_and_manifest_are_served_from_the_root()
    {
        var client = _f.As(DemoDataSeeder.Admin);
        var sw = await client.GetAsync("/pwa-sw.js");
        Assert.Equal(HttpStatusCode.OK, sw.StatusCode);
        Assert.Contains("javascript", sw.Content.Headers.ContentType!.MediaType);
        var js = await sw.Content.ReadAsStringAsync();
        Assert.Contains("lis-shell", js);
        Assert.Contains("fetch", js);
        Assert.Contains("/api/", js); // API не кешується
        var manifest = await Json(await client.GetAsync("/pwa.webmanifest"));
        Assert.Equal("standalone", manifest["display"]!.GetValue<string>());
        Assert.Contains("downtime", manifest["start_url"]!.GetValue<string>());
    }

    // ---------- FR-REF-004: сповіщення клініки-направника про критичне значення ----------
    [Fact]
    public async Task Critical_result_queues_notifications_to_the_referring_clinic_contacts()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var settingsBefore = await Json(await admin.GetAsync(Api + "settings/lab"));
        await Json(await admin.PutAsJsonAsync(Api + "settings/lab", new { criticalNotifyEnabled = true, criticalEscalationMinutes = 30 }));
        try
        {
            var code = "CLN" + Guid.NewGuid().ToString("N")[..5].ToUpperInvariant();
            var payer = await Json(await admin.PostAsJsonAsync(Api + "payers", new { code, name = "Клініка-направник " + code, kind = "CLINIC", email = "clinic@example.org", phone = "+380501112233", coveragePct = 100 }));
            var o = await Json(await admin.PostAsJsonAsync(Api + "orders", new
            {
                patientId = await NewPatient(_f), doctorId = DemoDataSeeder.Doctor, departmentId = _f.DivisionId(DemoDataSeeder.DeptCode), payerId = payer["id"]!.GetValue<string>(), testIds = new[] { "K" }
            }));
            var orderId = o["id"]!.GetValue<string>();
            foreach (var s in o["samples"]!.AsArray())
            {
                var b = s!["barcode"]!.GetValue<string>();
                await Json(await admin.PostAsJsonAsync(Api + $"samples/{b}/collect", new { volumeMl = 4.0 }));
                await Json(await admin.PostAsJsonAsync(Api + $"samples/{b}/receive", new { }));
            }
            var detail = await Json(await admin.GetAsync(Api + $"orders/{orderId}"));
            var testId = detail["tests"]!.AsArray().Single(t => t!["testCode"]!.GetValue<string>() == "K")!["id"]!.GetValue<string>();
            var row = await Json(await _f.As(DemoDataSeeder.Technician).PutAsJsonAsync(Api + $"results/{testId}", new { numericValue = 7.9 }));
            Assert.Equal("CRIT_HIGH", row["flag"]!.GetValue<string>());

            await Json(await admin.PostAsJsonAsync(Api + "critical-alerts/run", new { }));
            var rows = await _f.Db(db => db.Notifications.AsNoTracking().Where(n => n.OrderId == orderId && n.RecipientType == NotifyRecipients.Clinic).ToListAsync());
            Assert.Contains(rows, n => n.Channel == NotifyChannels.Email && n.RecipientPayerId == payer["id"]!.GetValue<string>());
            Assert.Contains(rows, n => n.Channel == NotifyChannels.Sms);
            Assert.All(rows, n => Assert.DoesNotContain("7.9", n.MessageText)); // без значень результатів
            // повторний прохід не дублює
            await Json(await admin.PostAsJsonAsync(Api + "critical-alerts/run", new { }));
            Assert.Equal(rows.Count, await _f.Db(db => db.Notifications.CountAsync(n => n.OrderId == orderId && n.RecipientType == NotifyRecipients.Clinic)));
        }
        finally
        {
            await Json(await admin.PutAsJsonAsync(Api + "settings/lab", new
            {
                criticalNotifyEnabled = settingsBefore["criticalNotifyEnabled"]?.GetValue<bool>() ?? false,
                criticalEscalationMinutes = settingsBefore["criticalEscalationMinutes"]?.GetValue<int>() ?? 30
            }));
        }
    }

    // ------------------------------------------------------------------ FR-GAP-050
    [Fact]
    public async Task Retention_policy_sets_expiry_and_disposal_list_and_act_dispose_expired_samples()
    {
        var admin = _f.As(DemoDataSeeder.Admin); var tech = _f.As(DemoDataSeeder.Technician);
        await Problem(await _f.As(DemoDataSeeder.Doctor).PostAsJsonAsync($"{Api}biobank/retention-policies", new { retentionDays = 5 }), HttpStatusCode.Forbidden);
        await Problem(await admin.PostAsJsonAsync($"{Api}biobank/retention-policies", new { retentionDays = 0 }), HttpStatusCode.BadRequest);
        // загальна політика: 3 доби, -20 °C
        var policy = await Json(await admin.PostAsJsonAsync($"{Api}biobank/retention-policies", new { retentionDays = 3, storageTemperature = "−20 °C" }));
        try
        {
            await Problem(await admin.PostAsJsonAsync($"{Api}biobank/retention-policies", new { retentionDays = 9 }), HttpStatusCode.Conflict);
            var rack = await Json(await tech.PostAsJsonAsync($"{Api}biobank/racks", new { code = "R-" + Uniq(), name = "Штатив політики", temperatureCelsius = -20, rowsCount = 4, colsCount = 4 }));
            var order = await ReceivedOrder(_f, new[] { "GLU" });
            var placed = await Json(await tech.PostAsJsonAsync($"{Api}biobank/cells/place", new { rackId = S(rack["id"]), row = "A", col = 1, barcode = order.Barcode }));
            // для сироватки діє специфічна політика зі стандартного довідника, тож береться її строк, а не загальні 3 доби
            var days = placed["retentionDays"]!.GetValue<int>();
            Assert.True(days >= 3);
            Assert.False(string.IsNullOrEmpty(S(placed["storageTemperature"])));
            var expiry = placed["expiryAt"]!.GetValue<DateTime>();
            Assert.InRange((expiry - DateTime.UtcNow).TotalDays, days - 0.1, days + 0.1);
            var later = DateTime.UtcNow.AddDays(days + 1);

            // зараз у списку «до утилізації» зразка ще немає, через 4 доби — є
            var today = await Json(await admin.GetAsync($"{Api}biobank/disposal-due"));
            Assert.DoesNotContain(today["items"]!.AsArray(), i => S(i!["barcode"]) == order.Barcode);
            var due = await Json(await admin.GetAsync($"{Api}biobank/disposal-due?date={later:yyyy-MM-dd}"));
            var row = due["items"]!.AsArray().Single(i => S(i!["barcode"]) == order.Barcode)!;
            Assert.Equal(days, row["retentionDays"]!.GetValue<int>());

            // акт утилізації: без простроченого — 409; зі строком — списує і друкується
            await Problem(await tech.PostAsJsonAsync($"{Api}biobank/disposal-acts", new { cellIds = new[] { S(row["cellId"]) } }), HttpStatusCode.Conflict);
            await Problem(await _f.As(DemoDataSeeder.Registrar).PostAsJsonAsync($"{Api}biobank/disposal-acts", new { asOf = later }), HttpStatusCode.Forbidden);
            var act = await Json(await tech.PostAsJsonAsync($"{Api}biobank/disposal-acts", new { cellIds = new[] { S(row["cellId"]) }, asOf = later, method = "Автоклавування" }));
            Assert.Equal(1, act["itemsCount"]!.GetValue<int>());
            Assert.StartsWith("АУ-", S(act["number"]));
            var sample = await Json(await tech.GetAsync($"{Api}samples/{order.Barcode}"));
            Assert.Equal("DISPOSED", S(sample["status"]));
            var html = await (await tech.GetAsync($"{Api}biobank/disposal-acts/{S(act["id"])}/html")).Content.ReadAsStringAsync();
            Assert.Contains(S(act["number"]), html);
            Assert.Contains(order.Barcode, html);
            Assert.Contains((await Json(await tech.GetAsync($"{Api}biobank/disposal-acts"))).AsArray(), a => S(a!["number"]) == S(act["number"]));
            Assert.DoesNotContain((await Json(await admin.GetAsync($"{Api}biobank/disposal-due?date={later:yyyy-MM-dd}")))["items"]!.AsArray(), i => S(i!["barcode"]) == order.Barcode);
        }
        finally { await admin.DeleteAsync($"{Api}biobank/retention-policies/{S(policy["id"])}"); }
    }
}
