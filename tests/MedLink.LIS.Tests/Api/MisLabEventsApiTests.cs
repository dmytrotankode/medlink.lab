// Події ЛІС → МІС для лабораторних замовлень (FR-MIS-040…045): значення результатів (RESULT_VALUES / RESULT_CORRECTED), критичне значення
// з дзвінком, SAMPLE_REJECTED, COLLECTED, IN_PROGRESS, DICTIONARY_CHANGED, підтверджений повтор замовлення. Усе вимкнено за замовчуванням:
// клас Off перевіряє, що без Lab:MedLink:Enabled нових подій немає; клас On — стенд із Lab:MedLink:Enabled і Lab:MedLink:ResultValues:Enabled.
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using static MedLink.LIS.Tests.Api.LabFlow;

namespace MedLink.LIS.Tests.Api;

/// <summary>Спільні помічники: замовлення «з направлення МІС» (MisReferralId виставляється одразу після створення), введення, події.</summary>
internal static class MisLabKit
{
    public const string Lab = "/api/v1/lab";
    public static readonly string[] Five = { "WBC", "RBC", "HGB", "HCT", "PLT" };

    public static async Task<FlowOrder> MisOrder(LisApiFactory f, string[] tests, string context = "AMBULATORY", bool collect = true)
    {
        var admin = f.As(DemoDataSeeder.Admin);
        var patientId = await NewPatient(f, "МІСподії");
        var o = await Json(await admin.PostAsJsonAsync($"{Lab}/orders", new
        {
            patientId, doctorId = DemoDataSeeder.Doctor, departmentId = f.DivisionId(DemoDataSeeder.DeptCode), profileIds = Array.Empty<string>(), testIds = tests
        }));
        var id = o["id"]!.GetValue<string>();
        await f.InTenantAsync(async db =>
        {
            var order = await db.Orders.SingleAsync(x => x.Id == id);
            order.MisReferralId = Guid.NewGuid().ToString(); order.MisReferralNumber = "E28-" + id[..6]; order.ReferralContext = context;
            await db.SaveChangesAsync();
            return 0;
        });
        var barcodes = o["samples"]!.AsArray().Select(s => s!["barcode"]!.GetValue<string>()).ToList();
        if (collect)
            foreach (var b in barcodes)
            {
                await Json(await admin.PostAsJsonAsync($"{Lab}/samples/{b}/collect", new { volumeMl = 4.0 }));
                await Json(await admin.PostAsJsonAsync($"{Lab}/samples/{b}/receive", new { }));
            }
        var detail = await Json(await admin.GetAsync($"{Lab}/orders/{id}"));
        var map = detail["tests"]!.AsArray().ToDictionary(t => t!["testCode"]!.GetValue<string>(), t => t!["id"]!.GetValue<string>());
        return new FlowOrder(id, patientId, barcodes, map);
    }

    /// <summary>Вводить значення й, якщо автоверифікація не спрацювала, верифікує лікарем.</summary>
    public static async Task<string> EnterVerified(LisApiFactory f, FlowOrder o, string code, double value)
    {
        var row = await Enter(f, DemoDataSeeder.Technician, o, code, value);
        var status = row["status"]!.GetValue<string>();
        if (status is not ("AUTO_VERIFIED" or "VERIFIED"))
            status = (await Json(await f.As(DemoDataSeeder.Doctor).PostAsJsonAsync($"{Lab}/results/{o.Test(code)}/verify", new { comment = "перевірено" })))["status"]!.GetValue<string>();
        return status;
    }

    public static Task<List<JsonNode>> Events(LisApiFactory f, string orderId, params string[] names) => f.InTenantAsync(async db =>
        (await db.MisEvents.AsNoTracking().Where(e => e.OrderId == orderId && names.Contains(e.Event)).OrderBy(e => e.At).ThenBy(e => e.Id).ToListAsync())
        .Select(e => JsonNode.Parse(e.Payload ?? "{}")!).ToList());

    public static Task<int> Count(LisApiFactory f, string orderId, string name) => f.InTenantAsync(db => db.MisEvents.CountAsync(e => e.OrderId == orderId && e.Event == name));

    public static object Referral(string patientId, string context = "AMBULATORY", object? extra = null) => new
    {
        misReferralId = Guid.NewGuid().ToString(), referralNumber = "E28-" + Guid.NewGuid().ToString("N")[..6], context, source = "POLYCLINIC", patientId, doctorId = DemoDataSeeder.Doctor,
        department = "Терапія E28", ward = "3", bed = "12", items = new object[] { new { interventionCode = "A34011", indicators = Five } }
    };

    public sealed class OkHandler : HttpMessageHandler
    {
        public List<(Dictionary<string, string> Headers, string Body)> Requests { get; } = new();
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add((request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value)), await request.Content!.ReadAsStringAsync(ct)));
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    public sealed class Factory : IHttpClientFactory
    {
        private readonly HttpMessageHandler _handler;
        public Factory(HttpMessageHandler handler) => _handler = handler;
        public HttpClient CreateClient(string name) => new(_handler, false);
    }
}

/// <summary>Стенд із увімкненими подіями: міст (без підключення до бази МІС), значення результатів, режим BLOCK для дублікатів.</summary>
public sealed class MisLabEventsFactory : LisApiFactory
{
    protected override IEnumerable<KeyValuePair<string, string?>> ExtraSettings => new Dictionary<string, string?>
    {
        ["Lab:MedLink:Enabled"] = "true", ["Lab:MedLink:ResultValues:Enabled"] = "true", ["Lab:Mis:DuplicateMode"] = "BLOCK"
    };
}

public class MisLabEventsApiTests : IClassFixture<MisLabEventsFactory>
{
    private const string Lab = MisLabKit.Lab;
    private readonly MisLabEventsFactory _f;
    public MisLabEventsApiTests(MisLabEventsFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);

    [Fact]
    public async Task Partial_release_sends_values_of_ready_tests_and_the_last_one_is_final_each_test_once()
    {
        var o = await MisLabKit.MisOrder(_f, new[] { "GLU", "K" });
        Assert.Equal(1, await MisLabKit.Count(_f, o.OrderId, MisEvents.Collected));
        await MisLabKit.EnterVerified(_f, o, "GLU", 5.0);

        var first = Assert.Single(await MisLabKit.Events(_f, o.OrderId, MisEvents.ResultValues));
        Assert.Equal("1", (string)first["schemaVersion"]!);
        Assert.Equal("PARTIAL", (string)first["kind"]!);
        Assert.False((bool)first["isFinal"]!);
        Assert.Equal(1, (int)first["pendingTests"]!);
        Assert.Equal(1, (int)first["reportVersion"]!);
        Assert.Equal(o.OrderId, (string)first["orderId"]!);
        Assert.False(string.IsNullOrEmpty((string)first["misReferralId"]!));
        var glu = Assert.Single(first["results"]!.AsArray())!;
        Assert.Equal("GLU", (string)glu["code"]!);
        Assert.Equal("5.00", (string)glu["value"]!);
        Assert.Equal(5.0, (double)glu["valueNumeric"]!);
        Assert.False(string.IsNullOrEmpty((string)glu["unit"]!));
        Assert.NotNull(glu["reference"]);
        Assert.False((bool)glu["isCritical"]!);
        Assert.NotNull(glu["releasedAt"]);
        Assert.NotNull(glu["verifiedAt"]);
        Assert.Equal(0, (int)first["withheld"]!["confidential"]!);

        await MisLabKit.EnterVerified(_f, o, "K", 4.2);
        var events = await MisLabKit.Events(_f, o.OrderId, MisEvents.ResultValues);
        Assert.Equal(2, events.Count);
        Assert.Equal("FINAL", (string)events[1]["kind"]!);
        Assert.True((bool)events[1]["isFinal"]!);
        Assert.Equal("K", (string)Assert.Single(events[1]["results"]!.AsArray())!["code"]!);

        // видача замовлення не дублює вже передані показники; наявна подія COMPLETED лишається
        await Json(await Doctor.PostAsJsonAsync($"{Lab}/orders/{o.OrderId}/release", new { }));
        Assert.Equal(2, await MisLabKit.Count(_f, o.OrderId, MisEvents.ResultValues));
        Assert.Equal(0, await MisLabKit.Count(_f, o.OrderId, MisEvents.ResultCorrected));
        Assert.Equal(1, await MisLabKit.Count(_f, o.OrderId, MisEvents.Completed));
        Assert.Equal(1, await MisLabKit.Count(_f, o.OrderId, MisEvents.InProgress));
    }

    [Fact]
    public async Task Reopen_without_changes_sends_nothing_and_a_new_value_sends_the_correction_with_values()
    {
        var o = await MisLabKit.MisOrder(_f, new[] { "GLU" });
        await MisLabKit.EnterVerified(_f, o, "GLU", 5.0);
        await Json(await Doctor.PostAsJsonAsync($"{Lab}/orders/{o.OrderId}/release", new { }));
        Assert.Equal(1, await MisLabKit.Count(_f, o.OrderId, MisEvents.ResultValues));

        await Json(await Admin.PostAsJsonAsync($"{Lab}/orders/{o.OrderId}/reopen", new { reason = "Повторна перевірка" }));
        await Json(await Doctor.PostAsJsonAsync($"{Lab}/orders/{o.OrderId}/release", new { }));
        Assert.Equal(1, await MisLabKit.Count(_f, o.OrderId, MisEvents.ResultValues));
        Assert.Equal(0, await MisLabKit.Count(_f, o.OrderId, MisEvents.ResultCorrected)); // той самий стан показника вже передано

        await Json(await Admin.PostAsJsonAsync($"{Lab}/orders/{o.OrderId}/reopen", new { reason = "Помилка введення" }));
        await Json(await Admin.PostAsJsonAsync($"{Lab}/results/{o.Test("GLU")}/reopen", new { reason = "Помилка введення значення" }));
        await MisLabKit.EnterVerified(_f, o, "GLU", 5.5);
        var corrected = Assert.Single(await MisLabKit.Events(_f, o.OrderId, MisEvents.ResultCorrected));
        Assert.Equal("CORRECTION", (string)corrected["kind"]!);
        Assert.Equal(1, (int)corrected["correctionNo"]!);
        Assert.False(string.IsNullOrEmpty((string)corrected["reason"]!));
        var item = Assert.Single(corrected["results"]!.AsArray())!;
        Assert.Equal("5.50", (string)item["value"]!);
        Assert.Equal(1, await MisLabKit.Count(_f, o.OrderId, MisEvents.ResultValues));
    }

    [Fact]
    public async Task Critical_result_emits_detected_and_called_events_and_values_go_only_after_the_call_with_readback()
    {
        var o = await MisLabKit.MisOrder(_f, new[] { "K", "GLU" });
        var k = await Enter(_f, DemoDataSeeder.Technician, o, "K", 7.5);
        Assert.Equal("NEEDS_REVIEW", k["status"]!.GetValue<string>());
        var detected = Assert.Single(await MisLabKit.Events(_f, o.OrderId, MisEvents.CriticalResult));
        Assert.Equal("DETECTED", (string)detected["phase"]!);
        Assert.Equal("K", (string)detected["testCode"]!);
        Assert.Null(detected["value"]); // у DETECTED значення немає

        var resultId = k["resultId"]!.GetValue<string>();
        var tech = _f.As(DemoDataSeeder.Technician);
        var call = await Json(await tech.PostAsJsonAsync($"{Lab}/panic-calls", new { resultId, doctorName = "Лікар Іваненко", phone = "+380501112233", readbackConfirmed = false }));
        Assert.Single(await MisLabKit.Events(_f, o.OrderId, MisEvents.CriticalResult)); // дзвінок без read-back події не створює
        Assert.Equal(0, await MisLabKit.Count(_f, o.OrderId, MisEvents.ResultValues));

        var callId = call["id"]!.GetValue<string>();
        await Json(await tech.PutAsJsonAsync($"{Lab}/panic-calls/{callId}", new { resultId, doctorName = "Лікар Іваненко", phone = "+380501112233", readbackConfirmed = true }));
        await Json(await tech.PutAsJsonAsync($"{Lab}/panic-calls/{callId}", new { resultId, doctorName = "Лікар Іваненко", phone = "+380501112233", readbackConfirmed = true }));
        var events = await MisLabKit.Events(_f, o.OrderId, MisEvents.CriticalResult);
        Assert.Equal(2, events.Count);
        var called = events[1];
        Assert.Equal("CALLED", (string)called["phase"]!);
        Assert.True((bool)called["call"]!["readBack"]!);
        Assert.Equal("Лікар Іваненко", (string)called["call"]!["notifiedPerson"]!);
        Assert.Equal("7.50", (string)called["value"]!);
        Assert.Equal(callId, (string)called["panicCallId"]!);

        await Json(await Doctor.PostAsJsonAsync($"{Lab}/results/{o.Test("K")}/verify", new { comment = "гіперкаліємія, лікаря повідомлено" }));
        var values = Assert.Single(await MisLabKit.Events(_f, o.OrderId, MisEvents.ResultValues));
        var kv = Assert.Single(values["results"]!.AsArray())!;
        Assert.True((bool)kv["isCritical"]!);
        Assert.True((bool)kv["critical"]!["readBack"]!);
        Assert.NotNull(kv["critical"]!["calledAt"]);
    }

    [Fact]
    public async Task Critical_value_without_a_confirmed_call_is_never_put_into_the_values_event()
    {
        var o = await MisLabKit.MisOrder(_f, new[] { "K" });
        var k = await Enter(_f, DemoDataSeeder.Technician, o, "K", 7.5);
        var resultId = k["resultId"]!.GetValue<string>();
        var call = await Json(await _f.As(DemoDataSeeder.Technician).PostAsJsonAsync($"{Lab}/panic-calls", new { resultId, doctorName = "Лікар", phone = "+380501112233", readbackConfirmed = true }));
        await Json(await Doctor.PostAsJsonAsync($"{Lab}/results/{o.Test("K")}/verify", new { comment = "підтверджено" }));
        Assert.Equal(1, await MisLabKit.Count(_f, o.OrderId, MisEvents.ResultValues));

        // дзвінок видалено, подію й видачу скинуто: повторна спроба передати значення не проходить
        var callId = call["id"]!.GetValue<string>();
        await _f.InTenantAsync(async db =>
        {
            db.PanicCalls.RemoveRange(await db.PanicCalls.Where(p => p.Id == callId).ToListAsync());
            db.MisEvents.RemoveRange(await db.MisEvents.Where(e => e.OrderId == o.OrderId && e.Event == MisEvents.ResultValues).ToListAsync());
            var test = await db.OrderTests.SingleAsync(t => t.Id == o.Test("K"));
            test.ReleasedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            var order = await db.Orders.SingleAsync(x => x.Id == o.OrderId);
            await MisLabEvents.EmitResultValuesAsync(db, order, new[] { test }, "TEST");
            await db.SaveChangesAsync();
            return 0;
        });
        Assert.Equal(0, await MisLabKit.Count(_f, o.OrderId, MisEvents.ResultValues));
    }

    [Fact]
    public async Task Confidential_tests_and_anonymous_orders_are_not_in_the_values_event_and_unverified_results_are_not_either()
    {
        await _f.InTenantAsync(async db => { (await db.Tests.SingleAsync(t => t.Code == "GLU")).IsConfidential = true; await db.SaveChangesAsync(); return 0; });
        try
        {
            var o = await MisLabKit.MisOrder(_f, new[] { "GLU", "K" });
            await Enter(_f, DemoDataSeeder.Technician, o, "K", 7.5); // не верифіковано (чекає дзвінка) — у подію не потрапляє
            await MisLabKit.EnterVerified(_f, o, "GLU", 5.0);
            Assert.Equal(0, await MisLabKit.Count(_f, o.OrderId, MisEvents.ResultValues));

            var o2 = await MisLabKit.MisOrder(_f, new[] { "GLU", "ALT" });
            await MisLabKit.EnterVerified(_f, o2, "ALT", 25.0);
            await MisLabKit.EnterVerified(_f, o2, "GLU", 5.0);
            var events = await MisLabKit.Events(_f, o2.OrderId, MisEvents.ResultValues);
            var ev = Assert.Single(events);
            Assert.Equal("ALT", (string)Assert.Single(ev["results"]!.AsArray())!["code"]!);
            Assert.DoesNotContain("GLU", ev.ToJsonString());
        }
        finally { await _f.InTenantAsync(async db => { (await db.Tests.SingleAsync(t => t.Code == "GLU")).IsConfidential = false; await db.SaveChangesAsync(); return 0; }); }

        var anon = await MisLabKit.MisOrder(_f, new[] { "K" });
        await _f.InTenantAsync(async db => { (await db.Orders.SingleAsync(x => x.Id == anon.OrderId)).IsAnonymous = true; await db.SaveChangesAsync(); return 0; });
        await MisLabKit.EnterVerified(_f, anon, "K", 4.2);
        Assert.Equal(0, await MisLabKit.Count(_f, anon.OrderId, MisEvents.ResultValues));
    }

    [Fact]
    public async Task Rejected_sample_emits_sample_rejected_with_reason_and_recollection()
    {
        var o = await MisLabKit.MisOrder(_f, new[] { "GLU", "K" }, collect: false);
        var barcode = o.Barcode;
        await Json(await Admin.PostAsJsonAsync($"{Lab}/samples/{barcode}/collect", new { volumeMl = 4.0 }));
        var rej = await Json(await Admin.PostAsJsonAsync($"{Lab}/samples/{barcode}/reject", new { reason = "Гемоліз зразка", createRepeatOrder = true }));
        var ev = Assert.Single(await MisLabKit.Events(_f, o.OrderId, MisEvents.SampleRejected));
        Assert.Equal(barcode, (string)ev["barcode"]!);
        Assert.Contains("Гемоліз", (string)ev["reason"]!);
        Assert.True((bool)ev["recollectionRequired"]!);
        Assert.Equal(rej["repeatOrderId"]!.GetValue<string>(), (string)ev["repeatOrderId"]!);
        Assert.NotEmpty(ev["tests"]!.AsArray());
        Assert.NotNull(ev["rejectedAt"]);
    }

    [Fact]
    public async Task Dictionary_change_emits_one_event_per_dictionary_with_codes_and_field_names_but_no_values()
    {
        var code = await _f.InTenantAsync(async db =>
        {
            var t = await db.Tests.FirstAsync(x => x.Code == "K");
            t.ShortName = "K+e28"; t.Name = t.Name + " ";
            await db.SaveChangesAsync();
            return t.Code;
        });
        var events = await _f.InTenantAsync(async db => (await db.MisEvents.AsNoTracking().Where(e => e.Event == MisEvents.DictionaryChanged && e.OrderId == null).ToListAsync()).Select(e => e.Payload!).ToList());
        var mine = events.Select(p => JsonNode.Parse(p)!).Where(p => (string)p["dictionary"]! == "TEST" && p["items"]!.AsArray().Any(i => (string)i!["code"]! == code)).ToList();
        Assert.NotEmpty(mine);
        var item = mine.Last()["items"]!.AsArray().First(i => (string)i!["code"]! == code)!;
        Assert.Equal("UPDATED", (string)item["op"]!);
        Assert.Contains("Name", item["fields"]!.AsArray().Select(f => (string)f!));
        Assert.DoesNotContain("e28", mine.Last().ToJsonString()); // значень полів (нового ShortName) у події немає, лише назви полів
    }

    [Fact]
    public async Task Events_are_delivered_through_the_signed_outbox_with_event_id_as_idempotency_key()
    {
        var o = await MisLabKit.MisOrder(_f, new[] { "GLU" });
        await MisLabKit.EnterVerified(_f, o, "GLU", 5.0);
        var handler = new MisLabKit.OkHandler();
        var engine = new MisDeliveryEngine(_f.Services.GetRequiredService<IServiceScopeFactory>(),
            new MisDeliveryOptions { Mode = "Webhook", Url = "http://mis.test/lab-events", AllowHttp = true, AllowInternal = true, Secret = "e28-secret" }, new MisLabKit.Factory(handler), NullLogger<MisDeliveryEngine>.Instance);
        var sent = new List<(Dictionary<string, string> Headers, string Body)>();
        for (var pass = 0; pass < 40 && sent.Count == 0; pass++) // за прохід доставляється до 100 подій найстарішими вперед
        {
            await engine.RunDueAsync(DateTime.UtcNow.AddMinutes(1 + pass), default, _f.TenantId);
            sent = handler.Requests.Where(r => r.Headers["X-MedLink-Event"] == MisEvents.ResultValues && r.Body.Contains(o.OrderId)).ToList();
        }
        var (headers, body) = Assert.Single(sent);
        var json = JsonNode.Parse(body)!;
        Assert.Equal((string)json["id"]!, headers["Idempotency-Key"]);
        Assert.Equal(MisSignature.Sign("e28-secret", headers["X-MedLink-Timestamp"], body), headers["X-MedLink-Signature"]);
        Assert.Equal("GLU", (string)json["payload"]!["results"]![0]!["code"]!);
    }

    [Fact]
    public async Task Confirmed_repeat_passes_the_24h_check_with_audit_and_unconfirmed_repeat_is_blocked_in_block_mode()
    {
        var patient = await NewPatient(_f, "МІСповтор");
        await Json(await Doctor.PostAsJsonAsync($"{Lab}/mis/referrals", MisLabKit.Referral(patient)));
        var blocked = await Doctor.PostAsJsonAsync($"{Lab}/mis/referrals", MisLabKit.Referral(patient));
        await Problem(blocked, HttpStatusCode.Conflict);
        Assert.Contains("duplicate-order-24h", await blocked.Content.ReadAsStringAsync());

        var reminder = Guid.NewGuid().ToString();
        var second = (JsonObject)JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(MisLabKit.Referral(patient)))!;
        second["duplicateConfirmed"] = true; second["duplicateReason"] = "Місячне нагадування МІС"; second["duplicateReminderId"] = reminder;
        var accepted = await Json(await Doctor.PostAsJsonAsync($"{Lab}/mis/referrals", second));
        Assert.True(accepted["duplicateConfirmation"]!["confirmed"]!.GetValue<bool>());
        Assert.Equal(reminder, accepted["duplicateConfirmation"]!["reminderId"]!.GetValue<string>());
        Assert.NotEmpty(accepted["duplicates"]!.AsArray());
        var audit = await _f.InTenantAsync(db => db.AuditLog.AsNoTracking().Where(a => a.Action == "MIS_DUPLICATE_CONFIRMED").Select(a => a.AfterJson).ToListAsync());
        Assert.Contains(audit, a => a!.Contains(reminder));
    }
}

/// <summary>Усе вимкнено за замовчуванням: без Lab:MedLink:Enabled нових подій немає, існуючі працюють як раніше; перевірка 24 год лише попереджає.</summary>
[Collection("api")]
public class MisLabEventsDisabledByDefaultApiTests
{
    private const string Lab = MisLabKit.Lab;
    private readonly LisApiFactory _f;
    public MisLabEventsDisabledByDefaultApiTests(LisApiFactory f) => _f = f;

    [Fact]
    public async Task Without_the_flags_no_new_events_are_created_but_existing_ones_still_are()
    {
        var o = await MisLabKit.MisOrder(_f, new[] { "GLU", "K" }, collect: false);
        var admin = _f.As(DemoDataSeeder.Admin);
        await Json(await admin.PostAsJsonAsync($"{Lab}/samples/{o.Barcode}/collect", new { volumeMl = 4.0 }));
        await Json(await admin.PostAsJsonAsync($"{Lab}/samples/{o.Barcode}/receive", new { }));
        await MisLabKit.EnterVerified(_f, o, "GLU", 5.0);
        var k = await Enter(_f, DemoDataSeeder.Technician, o, "K", 7.5); // критичне в амбулаторному контурі
        await Json(await _f.As(DemoDataSeeder.Technician).PostAsJsonAsync($"{Lab}/panic-calls", new { resultId = k["resultId"]!.GetValue<string>(), doctorName = "Лікар", phone = "+380501112233", readbackConfirmed = true }));
        await Json(await _f.As(DemoDataSeeder.Doctor).PostAsJsonAsync($"{Lab}/results/{o.Test("K")}/verify", new { comment = "підтверджено" }));
        await Json(await _f.As(DemoDataSeeder.Doctor).PostAsJsonAsync($"{Lab}/orders/{o.OrderId}/release", new { }));
        foreach (var name in new[] { MisEvents.ResultValues, MisEvents.ResultCorrected, MisEvents.CriticalResult, MisEvents.InProgress, MisEvents.Collected, MisEvents.SampleRejected })
            Assert.Equal(0, await MisLabKit.Count(_f, o.OrderId, name));
        Assert.Equal(1, await MisLabKit.Count(_f, o.OrderId, MisEvents.Completed)); // наявна подія — як раніше

        var changed = await _f.InTenantAsync(async db =>
        {
            var before = await db.MisEvents.CountAsync(e => e.Event == MisEvents.DictionaryChanged);
            var t = await db.Tests.FirstAsync(); t.Name += " "; await db.SaveChangesAsync();
            return before == await db.MisEvents.CountAsync(e => e.Event == MisEvents.DictionaryChanged);
        });
        Assert.True(changed);
    }

    [Fact]
    public async Task Repeat_within_24h_only_warns_by_default_and_a_confirmed_repeat_is_audited()
    {
        var doctor = _f.As(DemoDataSeeder.Doctor);
        var patient = await NewPatient(_f, "МІСповтор");
        await Json(await doctor.PostAsJsonAsync($"{Lab}/mis/referrals", MisLabKit.Referral(patient)));
        var second = await Json(await doctor.PostAsJsonAsync($"{Lab}/mis/referrals", MisLabKit.Referral(patient)));
        Assert.NotEmpty(second["duplicates"]!.AsArray());
        Assert.Null(second["duplicateConfirmation"]);

        var reminder = Guid.NewGuid().ToString();
        var third = (JsonObject)JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(MisLabKit.Referral(patient)))!;
        third["duplicateConfirmed"] = true; third["duplicateReminderId"] = reminder;
        var accepted = await Json(await doctor.PostAsJsonAsync($"{Lab}/mis/referrals", third));
        Assert.True(accepted["duplicateConfirmation"]!["confirmed"]!.GetValue<bool>());
        Assert.Contains(await _f.InTenantAsync(db => db.AuditLog.AsNoTracking().Where(a => a.Action == "MIS_DUPLICATE_CONFIRMED").Select(a => a.AfterJson).ToListAsync()), a => a!.Contains(reminder));
    }
}
