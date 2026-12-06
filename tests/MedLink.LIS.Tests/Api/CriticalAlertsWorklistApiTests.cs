using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class CriticalAlertsWorklistApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public CriticalAlertsWorklistApiTests(LisApiFactory f) => _f = f;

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
    private static string Tag() => Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    private static async Task<string> TenantLabAsync(HttpClient admin, string tag)
    {
        await Json(await admin.PostAsJsonAsync($"{Base}/payers", new { code = "PATIENT", name = "Пацієнт, " + tag, kind = "PATIENT", isActive = true }));
        var biomaterial = (await Json(await admin.GetAsync($"{Base}/dictionaries/biomaterials?pageSize=1")))["items"]![0]!;
        var tube = (await Json(await admin.GetAsync($"{Base}/dictionaries/tube-types?pageSize=1")))["items"]![0]!;
        await Json(await admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { code = "CRP", name = "С-реактивний білок " + tag, unit = "мг/л", decimalPlaces = 1, biomaterialTypeId = biomaterial["id"]!.GetValue<int>(), tubeTypeId = tube["id"]!.GetValue<int>(), category = "BIOCHEM" }));
        var patient = await Json(await admin.PostAsJsonAsync($"{Base}/patients", new { lastName = "Критична", firstName = "Пацієнтка " + tag, birthDate = "1968-02-03", gender = "F" }));
        return S(patient["id"]);
    }

    private sealed record Ordered(string OrderId, string TestId, string Barcode);

    private static async Task<Ordered> OrderAsync(HttpClient admin, string patientId, string? doctorId = null, bool collect = true, bool receive = true)
    {
        var order = await Json(await admin.PostAsJsonAsync($"{Base}/orders", new { patientId, doctorId, testIds = new[] { "CRP" } }));
        var barcode = S(order["samples"]![0]!["barcode"]);
        if (collect) await Json(await admin.PostAsJsonAsync($"{Base}/samples/{barcode}/collect", new { checklist = new { idVerified = true }, volumeMl = 4.0 }));
        if (receive) await Json(await admin.PostAsJsonAsync($"{Base}/samples/{barcode}/receive", new { }));
        var detail = await Json(await admin.GetAsync($"{Base}/orders/{S(order["id"])}"));
        return new Ordered(S(order["id"]), S(detail["tests"]![0]!["id"]), barcode);
    }

    private async Task<string> CriticalResultAsync(HttpClient admin, string tenantId, string testId)
    {
        await Json(await admin.PutAsJsonAsync($"{Base}/results/{testId}", new { numericValue = 250.0 }));
        return await _f.Db(async db =>
        {
            var r = await db.Results.SingleAsync(x => x.OrderTestId == testId);
            r.Flag = "CRIT_HIGH";
            await db.SaveChangesAsync();
            return r.Id;
        }, tenantId);
    }

    private static async Task<JsonNode> Alerts(HttpClient c, string? status = null) =>
        await Json(await c.GetAsync($"{Base}/critical-alerts" + (status == null ? "" : "?status=" + status)));

    private static JsonNode AlertOf(JsonNode list, string resultId) => list["items"]!.AsArray().Single(a => S(a!["resultId"]) == resultId)!;

    private static Task<JsonNode> Run(HttpClient c) => c.PostAsJsonAsync($"{Base}/critical-alerts/run", new { }).ContinueWith(t => Json(t.Result)).Unwrap();

    [Fact]
    public async Task Escalation_after_N_minutes_without_a_call_then_acknowledgement_and_closing_in_each_tenant()
    {
        var tenantA = await _f.CreateTenantAsync();
        var tenantB = await _f.CreateTenantAsync();
        var adminA = await _f.AsAsync(tenantA);
        var adminB = await _f.AsAsync(tenantB);
        var patientA = await TenantLabAsync(adminA, "A" + Tag());
        var patientB = await TenantLabAsync(adminB, "B" + Tag());
        try
        {
            await Problem(await adminA.PutAsJsonAsync($"{Base}/settings/lab", new { criticalEscalationMinutes = 0 }), HttpStatusCode.BadRequest);
            await Problem(await adminA.PutAsJsonAsync($"{Base}/settings/lab", new { criticalEscalationMinutes = 1441 }), HttpStatusCode.BadRequest);
            await Problem(await adminA.PutAsJsonAsync($"{Base}/settings/lab", new { criticalEscalationEmployeeId = Guid.NewGuid().ToString() }), HttpStatusCode.BadRequest);
            await Problem(await adminA.PutAsJsonAsync($"{Base}/settings/lab", new { criticalEscalationEmployeeId = tenantB.EmployeeId }), HttpStatusCode.BadRequest);
            var saved = await Json(await adminA.PutAsJsonAsync($"{Base}/settings/lab", new { criticalNotifyEnabled = true, criticalEscalationMinutes = 30, criticalEscalationEmployeeId = tenantA.EmployeeId }));
            Assert.True(saved["criticalNotifyEnabled"]!.GetValue<bool>());
            Assert.Equal(30, saved["criticalEscalationMinutes"]!.GetValue<int>());
            Assert.Equal(tenantA.EmployeeId, S(saved["criticalEscalationEmployeeId"]));
            Assert.Null((await Json(await adminA.PutAsJsonAsync($"{Base}/settings/lab", new { criticalEscalationEmployeeId = "" })))["criticalEscalationEmployeeId"]);

            var withDoctor = await OrderAsync(adminA, patientA, tenantA.EmployeeId);
            var noDoctor = await OrderAsync(adminA, patientA);
            var old = await OrderAsync(adminA, patientA);
            var r1 = await CriticalResultAsync(adminA, tenantA.TenantId, withDoctor.TestId);
            var r2 = await CriticalResultAsync(adminA, tenantA.TenantId, noDoctor.TestId);
            var r3 = await CriticalResultAsync(adminA, tenantA.TenantId, old.TestId);
            await _f.Db(async db =>
            {
                var r = await db.Results.SingleAsync(x => x.Id == r3);
                r.EnteredAt = DateTime.UtcNow.AddHours(-25);
                await db.SaveChangesAsync();
                return 0;
            }, tenantA.TenantId);
            var rb = await CriticalResultAsync(adminB, tenantB.TenantId, (await OrderAsync(adminB, patientB)).TestId);

            var run = await Run(adminA);
            Assert.True(run["enabled"]!.GetValue<bool>());
            Assert.Equal(2, run["detected"]!.GetValue<int>());
            var list = await Alerts(adminA);
            Assert.True(list["enabled"]!.GetValue<bool>());
            Assert.Equal(30, list["escalationMinutes"]!.GetValue<int>());
            Assert.Equal(2, list["items"]!.AsArray().Count);
            var a1 = AlertOf(list, r1);
            Assert.Equal("OPEN", S(a1["status"]));
            Assert.Equal("Лікаря сповіщено, чекаємо дзвінка", S(a1["statusLabel"]));
            Assert.Equal(tenantA.EmployeeId, S(a1["doctorEmployeeId"]));
            Assert.Equal("CRP", S(a1["testCode"]));
            Assert.Equal("CRIT_HIGH", S(a1["flag"]));
            Assert.InRange(a1["minutesToEscalation"]!.GetValue<int>(), 28, 30);
            Assert.False(string.IsNullOrEmpty(S(a1["orderNumber"])));
            var a2 = AlertOf(list, r2);
            Assert.Null(a2["doctorEmployeeId"]);
            Assert.Contains("Лікаря-направника в картках співробітників немає", S(a2["note"]));

            Assert.Equal(0, (await Run(adminA))["detected"]!.GetValue<int>());
            _f.Clock.Advance(TimeSpan.FromMinutes(29));
            Assert.Equal(0, (await Run(adminA))["escalated"]!.GetValue<int>());
            Assert.Equal("OPEN", S(AlertOf(await Alerts(adminA), r1)["status"]));
            _f.Clock.Advance(TimeSpan.FromMinutes(2));
            Assert.Equal(2, (await Run(adminA))["escalated"]!.GetValue<int>());
            var escalated = AlertOf(await Alerts(adminA, "ESCALATED"), r1);
            Assert.Equal("Ескальовано завідувачу", S(escalated["statusLabel"]));
            Assert.NotNull(escalated["escalatedAt"]);
            Assert.Null(escalated["minutesToEscalation"]);
            Assert.Equal(0, (await Run(adminA))["escalated"]!.GetValue<int>());

            await Json(await adminA.PostAsJsonAsync($"{Base}/panic-calls", new { resultId = r1, doctorName = "Іванчук М.П.", phone = "+380501234567", readbackConfirmed = true }));
            await Json(await adminA.PutAsJsonAsync($"{Base}/results/{noDoctor.TestId}", new { numericValue = 2.0, reasonCode = "RERUN_CONFIRMED" }));
            var settled = await Run(adminA);
            Assert.Equal(1, settled["acknowledged"]!.GetValue<int>());
            Assert.Equal(1, settled["closed"]!.GetValue<int>());
            var all = await Alerts(adminA);
            var ack = AlertOf(all, r1);
            Assert.Equal("ACKNOWLEDGED", S(ack["status"]));
            Assert.NotNull(ack["acknowledgedAt"]);
            Assert.NotNull(ack["panicCallId"]);
            Assert.NotNull(ack["minutesToAck"]);
            var closed = AlertOf(all, r2);
            Assert.Equal("CLOSED", S(closed["status"]));
            Assert.Equal("Результат виправлено — значення вже не критичне", S(closed["note"]));
            Assert.Empty((await Alerts(adminA, "OPEN,ESCALATED"))["items"]!.AsArray());

            var actions = await _f.Db(db => db.AuditLog.AsNoTracking().Where(a => a.Entity == "lab_critical_alert").Select(a => a.Action).ToListAsync(), tenantA.TenantId);
            Assert.Contains("CRITICAL_DETECTED", actions);
            Assert.Contains("CRITICAL_ESCALATE", actions);
            Assert.Contains("CRITICAL_ACK", actions);
            Assert.Contains("CRITICAL_CLOSE", actions);

            var offB = await Run(adminB);
            Assert.False(offB["enabled"]!.GetValue<bool>());
            Assert.Equal(0, offB["detected"]!.GetValue<int>());
            var listB = await Alerts(adminB);
            Assert.False(listB["enabled"]!.GetValue<bool>());
            Assert.Empty(listB["items"]!.AsArray());
            await Json(await adminB.PutAsJsonAsync($"{Base}/settings/lab", new { criticalNotifyEnabled = true }));
            Assert.Equal(1, (await Run(adminB))["detected"]!.GetValue<int>());
            Assert.Equal(rb, S((await Alerts(adminB))["items"]![0]!["resultId"]));
            Assert.Equal(2, await _f.Db(db => db.CriticalAlerts.AsNoTracking().CountAsync(), tenantA.TenantId));
            Assert.Equal(1, await _f.Db(db => db.CriticalAlerts.AsNoTracking().CountAsync(), tenantB.TenantId));
            Assert.Equal(0, await _f.Db(db => db.AuditLog.AsNoTracking().CountAsync(a => a.Entity == "lab_critical_alert" && a.Action == "CRITICAL_ESCALATE"), tenantB.TenantId));
        }
        finally
        {
            _f.Clock.Reset();
        }
    }

    [Fact]
    public async Task Critical_alert_journal_is_for_lab_staff_and_running_now_is_for_the_admin_and_the_doctor()
    {
        foreach (var denied in new[] { DemoDataSeeder.Registrar, DemoDataSeeder.Courier, DemoDataSeeder.Nurse })
        {
            await Problem(await _f.As(denied).GetAsync($"{Base}/critical-alerts"), HttpStatusCode.Forbidden);
            await Problem(await _f.As(denied).PostAsJsonAsync($"{Base}/critical-alerts/run", new { }), HttpStatusCode.Forbidden);
        }
        foreach (var staff in new[] { DemoDataSeeder.Doctor, DemoDataSeeder.Technician })
            await Json(await _f.As(staff).GetAsync($"{Base}/critical-alerts"));
        await Problem(await _f.As(DemoDataSeeder.Technician).PostAsJsonAsync($"{Base}/critical-alerts/run", new { }), HttpStatusCode.Forbidden);
        Assert.False((await Run(_f.As(DemoDataSeeder.Doctor)))["enabled"]!.GetValue<bool>());
        var run = await Run(_f.As(DemoDataSeeder.Admin));
        Assert.False(run["enabled"]!.GetValue<bool>());
        await Problem(await _f.As(DemoDataSeeder.Technician).PutAsJsonAsync($"{Base}/settings/lab", new { criticalNotifyEnabled = true }), HttpStatusCode.Forbidden);
        Assert.False(new LabSettings().CriticalNotifyEnabled);
        Assert.Equal(30, new LabSettings().CriticalEscalationMinutes);
    }

    [Fact]
    public async Task Panic_counter_counts_only_recent_results_without_call_and_matches_pending_list()
    {
        var tenant = await _f.CreateTenantAsync();
        var admin = await _f.AsAsync(tenant);
        var patient = await TenantLabAsync(admin, "W" + Tag());
        var fresh = await CriticalResultAsync(admin, tenant.TenantId, (await OrderAsync(admin, patient)).TestId);
        var old = await CriticalResultAsync(admin, tenant.TenantId, (await OrderAsync(admin, patient)).TestId);
        await _f.Db(async db =>
        {
            var r = await db.Results.SingleAsync(x => x.Id == old);
            r.EnteredAt = DateTime.UtcNow.AddHours(-100);
            await db.SaveChangesAsync();
            return 0;
        }, tenant.TenantId);
        var summary = await Json(await admin.GetAsync($"{Base}/worklist/summary"));
        var pending = await Json(await admin.GetAsync($"{Base}/panic/pending"));
        Assert.Equal(1, summary["panic"]!.GetValue<int>());
        Assert.Equal(1, pending.AsArray().Count);
        Assert.NotEqual(fresh, old);
    }

    [Fact]
    public async Task Panic_call_phone_is_validated_on_create_and_update()
    {
        var tenant = await _f.CreateTenantAsync();
        var admin = await _f.AsAsync(tenant);
        var patient = await TenantLabAsync(admin, "P" + Tag());
        var resultId = await CriticalResultAsync(admin, tenant.TenantId, (await OrderAsync(admin, patient)).TestId);
        foreach (var bad in new[] { "дзвінок", "12345", "+38050123456789012", "050-12a-4567" })
            await Problem(await admin.PostAsJsonAsync($"{Base}/panic-calls", new { resultId, doctorName = "Лікар", phone = bad }), HttpStatusCode.BadRequest);
        var call = await Json(await admin.PostAsJsonAsync($"{Base}/panic-calls", new { resultId, doctorName = "Лікар", phone = "+38 (050) 765-43-21", readbackConfirmed = true }));
        var id = S(call["id"]);
        await Problem(await admin.PutAsJsonAsync($"{Base}/panic-calls/{id}", new { resultId, doctorName = "Лікар", phone = "123" }), HttpStatusCode.BadRequest);
        Assert.Equal("050 1234567", S((await Json(await admin.PutAsJsonAsync($"{Base}/panic-calls/{id}", new { resultId, doctorName = "Лікар", phone = "050 1234567", readbackConfirmed = true })))["phone"]));
        Assert.Equal("050 1234567", await _f.Db(db => db.PanicCalls.AsNoTracking().Where(p => p.Id == id).Select(p => p.Phone).SingleAsync(), tenant.TenantId));
    }

    [Fact]
    public async Task Worklist_hides_orders_not_received_and_filters_by_referral_source_in_each_tenant()
    {
        var tenantA = await _f.CreateTenantAsync();
        var tenantB = await _f.CreateTenantAsync();
        var adminA = await _f.AsAsync(tenantA);
        var adminB = await _f.AsAsync(tenantB);
        var patientA = await TenantLabAsync(adminA, "A" + Tag());
        var patientB = await TenantLabAsync(adminB, "B" + Tag());

        var created = await OrderAsync(adminA, patientA, collect: false, receive: false);
        var collected = await OrderAsync(adminA, patientA, receive: false);
        var received = await OrderAsync(adminA, patientA);
        await OrderAsync(adminB, patientB);

        async Task<List<string>> Ids(HttpClient c, string query) =>
            (await Json(await c.GetAsync($"{Base}/worklist?pageSize=200{query}")))["items"]!.AsArray().Select(r => S(r!["orderTestId"])).ToList();

        var normal = await Ids(adminA, "");
        Assert.Equal(new[] { received.TestId }, normal);
        var all = await Ids(adminA, "&includeNotReceived=true");
        Assert.Equal(3, all.Count);
        Assert.Contains(created.TestId, all);
        Assert.Contains(collected.TestId, all);
        Assert.Equal(new[] { created.TestId }, await Ids(adminA, "&orderId=" + created.OrderId));
        Assert.Equal(new[] { collected.TestId }, await Ids(adminA, "&orderId=" + collected.OrderId));
        await Json(await adminA.PostAsJsonAsync($"{Base}/samples/{collected.Barcode}/receive", new { }));
        Assert.Contains(collected.TestId, await Ids(adminA, ""));
        Assert.Single(await Ids(adminB, "&includeNotReceived=true"));

        var inpatient = await OrderAsync(adminA, patientA);
        var polyclinic = await OrderAsync(adminA, patientA);
        var partner = await OrderAsync(adminA, patientA);
        var ehealth = await OrderAsync(adminA, patientA);
        await _f.Db(async db =>
        {
            async Task Set(string orderId, string type, string? context)
            {
                var o = await db.Orders.SingleAsync(x => x.Id == orderId);
                o.ReferralType = type; o.ReferralContext = context;
            }
            await Set(inpatient.OrderId, "INTERNAL", "INPATIENT");
            await Set(polyclinic.OrderId, "INTERNAL", "AMBULATORY");
            await Set(partner.OrderId, "EXTERNAL_CLINIC", null);
            await Set(ehealth.OrderId, "EHEALTH", null);
            await db.SaveChangesAsync();
            return 0;
        }, tenantA.TenantId);

        Assert.Equal(new[] { inpatient.TestId }, await Ids(adminA, "&source=INPATIENT"));
        Assert.Equal(new[] { polyclinic.TestId }, await Ids(adminA, "&source=polyclinic"));
        Assert.Equal(new[] { partner.TestId }, await Ids(adminA, "&source=PARTNER"));
        Assert.Equal(new[] { ehealth.TestId }, await Ids(adminA, "&source=EHEALTH"));
        var other = await Ids(adminA, "&source=OTHER");
        Assert.Equal(2, other.Count);
        Assert.Contains(received.TestId, other);
        Assert.Contains(collected.TestId, other);
        Assert.Equal(3, (await Ids(adminA, "&source=OTHER&includeNotReceived=true")).Count);
        Assert.Empty(await Ids(adminB, "&source=INPATIENT"));
        Assert.Single(await Ids(adminB, "&source=OTHER"));

        var noEquipment = await OrderAsync(adminA, patientA, collect: false, receive: false);
        await _f.Db(async db =>
        {
            var t = await db.OrderTests.SingleAsync(x => x.Id == noEquipment.TestId);
            t.RoutingStatus = "NO_EQUIPMENT"; t.AssignedAnalyzerId = null;
            var routed = await db.OrderTests.SingleAsync(x => x.Id == received.TestId);
            routed.RoutingStatus = "ROUTED";
            await db.SaveChangesAsync();
            return 0;
        }, tenantA.TenantId);
        var expected = await _f.Db(db => db.OrderTests.AsNoTracking().Where(x => x.RoutingStatus == "NO_EQUIPMENT" && x.AssignedAnalyzerId == null).Select(x => x.Id).ToListAsync(), tenantA.TenantId);
        Assert.DoesNotContain(noEquipment.TestId, await Ids(adminA, ""));
        var listed = await Ids(adminA, "&noEquipment=true");
        Assert.Contains(noEquipment.TestId, listed);
        Assert.DoesNotContain(received.TestId, listed);
        Assert.Equal(expected.OrderBy(x => x), listed.OrderBy(x => x));
        Assert.All(await Ids(adminB, "&noEquipment=true"), id => Assert.DoesNotContain(id, listed));
        Assert.DoesNotContain(noEquipment.TestId, await Ids(adminB, "&noEquipment=true&includeNotReceived=true"));
    }
}
