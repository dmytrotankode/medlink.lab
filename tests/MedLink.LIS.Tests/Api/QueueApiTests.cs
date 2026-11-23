using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class QueueApiTests
{
    private const string Api = "/api/v1/lab/";
    private readonly LisApiFactory _f;
    public QueueApiTests(LisApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private HttpClient Nurse => _f.As(DemoDataSeeder.Nurse);
    private string Public => Api + $"queue/public/{_f.TenantId}/";
    private static string S(JsonNode? n) => n!.GetValue<string>();

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task<JsonNode> Problem(HttpResponseMessage r, HttpStatusCode status)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == status, $"{(int)status} expected, {(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task SetQueueModule(HttpClient admin, bool on) =>
        await Json(await admin.PutAsJsonAsync(Api + "settings/lab", new { modules = new Dictionary<string, bool> { ["queue"] = on } }));

    private async Task WithQueue(Func<Task> body)
    {
        await SetQueueModule(Admin, true);
        try { await body(); }
        finally { await SetQueueModule(Admin, false); }
    }

    private static string UniqueCode() => "Q" + (char)('A' + Random.Shared.Next(26)) + (char)('A' + Random.Shared.Next(26));

    private static async Task<(string Service, string RoomId)> NewServiceAndRoom(HttpClient admin, int sla = 15)
    {
        string code;
        HttpResponseMessage r;
        do
        {
            code = UniqueCode();
            r = await admin.PostAsJsonAsync(Api + "queue/services", new { code, name = "Забір крові " + code, kind = "BLOOD", slaMinutes = sla });
        } while (r.StatusCode == HttpStatusCode.BadRequest);
        await Json(r);
        var room = await Json(await admin.PostAsJsonAsync(Api + "queue/rooms", new { code = "R" + code, name = "Кабінет " + code, serviceCodes = new[] { code } }));
        return (code, S(room["id"]));
    }

    private async Task<JsonNode> OrderAsync()
    {
        var patient = await Json(await Admin.PostAsJsonAsync(Api + "patients", new { lastName = "Чергова", firstName = "Олена " + Guid.NewGuid().ToString("N")[..6], birthDate = "1984-03-02", gender = "F" }));
        return await Json(await _f.As(DemoDataSeeder.Registrar).PostAsJsonAsync(Api + "orders",
            new { patientId = S(patient["id"]), doctorId = DemoDataSeeder.Doctor, departmentId = _f.DivisionId(DemoDataSeeder.CollectionPointCode), profileIds = new[] { "PROF_BIOCHEM_BASE" } }));
    }

    [Fact]
    public void Queue_and_portals_are_optional_modules_off_by_default_and_in_hoco()
    {
        var s = new LabSettings();
        Assert.All(LabModules.Optional, m => Assert.False(LabModules.IsEnabled(s, m)));
        var hoco = new LabSettings { ModuleQueue = true, ModuleDoctorPortal = true, ModuleClinicPortal = true };
        ClinicProfiles.HocoProfile.Apply(hoco);
        Assert.All(LabModules.Optional, m => Assert.False(LabModules.IsEnabled(hoco, m)));
    }

    [Fact]
    public async Task Disabled_queue_module_returns_404_for_desk_kiosk_board_and_unknown_links()
    {
        var anon = _f.CreateClient();
        foreach (var r in new[]
                 {
                     await anon.GetAsync(Public + "board"), await anon.GetAsync(Public + "services"), await Nurse.GetAsync(Api + "queue/tickets"),
                     await anon.GetAsync(Api + $"queue/public/{Guid.NewGuid()}/board")
                 })
        {
            var problem = await Problem(r, HttpStatusCode.NotFound);
            Assert.Equal("MODULE_DISABLED", problem["code"]?.GetValue<string>());
        }
        await Problem(await anon.GetAsync(Api + "queue/public/tickets/" + Guid.NewGuid().ToString("N")), HttpStatusCode.NotFound);
        await Problem(await anon.GetAsync(Api + "queue/public/not-a-tenant/board"), HttpStatusCode.NotFound);
        var ctx = await Json(await Nurse.GetAsync(Api + "context/me"));
        Assert.DoesNotContain("\"queue\":true", ctx.ToJsonString());
    }

    [Fact]
    public async Task Kiosk_ticket_board_without_names_call_next_by_priority_no_show_return_and_done()
    {
        await WithQueue(async () =>
        {
            var (svc, roomId) = await NewServiceAndRoom(Admin);
            var kiosk = _f.CreateClient();
            var services = (await Json(await kiosk.GetAsync(Public + "services"))).AsArray();
            Assert.Contains(services, x => S(x!["code"]) == svc);

            await Problem(await kiosk.PostAsJsonAsync(Public + "tickets", new { service = svc, priority = "CITO" }), HttpStatusCode.BadRequest);
            var normal = await Json(await kiosk.PostAsJsonAsync(Public + "tickets", new { service = svc }));
            var child = await Json(await kiosk.PostAsJsonAsync(Public + "tickets", new { service = svc, priority = "CHILD" }));
            var benefit = await Json(await kiosk.PostAsJsonAsync(Public + "tickets", new { service = svc, priority = "BENEFIT" }));
            Assert.Equal($"{svc}-001", S(normal["number"]));
            Assert.Equal(0, child["ahead"]!.GetValue<int>());
            Assert.Equal(0, benefit["ahead"]!.GetValue<int>());
            Assert.Null(normal["checkInCode"]);
            Assert.StartsWith("<svg", S(normal["qrSvg"]));
            Assert.Equal("/queue/ticket/" + S(normal["accessCode"]), S(normal["statusPath"]));
            var cito = await Json(await Nurse.PostAsJsonAsync(Api + "queue/tickets", new { service = svc, priority = "CITO" }));
            Assert.Equal("DESK", S((await Json(await Nurse.GetAsync(Api + $"queue/tickets?number={S(cito["number"])}"))).AsArray()[0]!["source"]));

            var order = new List<string>();
            for (var i = 0; i < 4; i++)
            {
                var called = await Json(await Nurse.PostAsJsonAsync(Api + "queue/call-next", new { roomId }));
                Assert.Equal("CALLED", S(called["status"]));
                order.Add(S(called["number"]));
                if (i == 0)
                {
                    var board = await Json(await kiosk.GetAsync(Public + "board"));
                    Assert.Contains(board["calls"]!.AsArray(), c => S(c!["number"]) == S(cito["number"]) && S(c["room"]) == "Кабінет " + svc);
                    Assert.DoesNotContain("patient", board.ToJsonString(), StringComparison.OrdinalIgnoreCase);
                    var room = await Json(await kiosk.GetAsync(Public + $"rooms/{roomId}"));
                    Assert.Equal(S(cito["number"]), S(room["current"]!["number"]));
                    var id = S(called["id"]);
                    Assert.Equal("NO_SHOW", S((await Json(await Nurse.PostAsync(Api + $"queue/tickets/{id}/no-show", null)))["status"]));
                    Assert.Equal("WAITING", S((await Json(await Nurse.PostAsync(Api + $"queue/tickets/{id}/return", null)))["status"]));
                    var again = await Json(await Nurse.PostAsJsonAsync(Api + "queue/call-next", new { roomId }));
                    Assert.Equal(S(cito["number"]), S(again["number"]));
                    Assert.Equal(2, again["callCount"]!.GetValue<int>());
                    Assert.Equal(3, (await Json(await Nurse.PostAsync(Api + $"queue/tickets/{id}/recall", null)))["callCount"]!.GetValue<int>());
                    await Json(await Nurse.PostAsync(Api + $"queue/tickets/{id}/start", null));
                    Assert.Equal("DONE", S((await Json(await Nurse.PostAsync(Api + $"queue/tickets/{id}/done", null)))["status"]));
                    await Problem(await Nurse.PostAsync(Api + $"queue/tickets/{id}/done", null), HttpStatusCode.Conflict);
                }
                else await Json(await Nurse.PostAsync(Api + $"queue/tickets/{S(called["id"])}/done", null));
            }
            Assert.Equal(new[] { S(cito["number"]), S(benefit["number"]), S(child["number"]), S(normal["number"]) }, order);

            var empty = await Problem(await Nurse.PostAsJsonAsync(Api + "queue/call-next", new { roomId }), HttpStatusCode.Conflict);
            Assert.Equal("QUEUE_EMPTY", empty["code"]?.GetValue<string>());

            var byQr = await Json(await kiosk.GetAsync(Api + $"queue/public/tickets/{S(normal["accessCode"])}"));
            Assert.Equal("DONE", S(byQr["status"]));
            Assert.Equal(S(normal["number"]), S(byQr["number"]));

            var cancelled = await Json(await kiosk.PostAsJsonAsync(Public + "tickets", new { service = svc }));
            Assert.Equal("CANCELLED", S((await Json(await Nurse.PostAsync(Api + $"queue/tickets/{S(cancelled["id"])}/cancel", null)))["status"]));
            await Problem(await Nurse.PostAsync(Api + $"queue/tickets/{S(cancelled["id"])}/cancel", null), HttpStatusCode.Conflict);
        });
    }

    [Fact]
    public async Task Rights_allow_desk_roles_and_admin_setup_and_refuse_the_others()
    {
        await WithQueue(async () =>
        {
            var (svc, roomId) = await NewServiceAndRoom(Admin);
            var technician = _f.As(DemoDataSeeder.Technician);
            var courier = _f.As(DemoDataSeeder.Courier);
            var registrar = _f.As(DemoDataSeeder.Registrar);
            var doctor = _f.As(DemoDataSeeder.Doctor);
            var issued = await Json(await registrar.PostAsJsonAsync(Api + "queue/tickets", new { service = svc }));
            Assert.Equal("WAITING", S(issued["status"]));
            await Problem(await technician.PostAsJsonAsync(Api + "queue/call-next", new { roomId }), HttpStatusCode.Forbidden);
            await Problem(await technician.GetAsync(Api + "queue/tickets"), HttpStatusCode.Forbidden);
            await Problem(await courier.PostAsJsonAsync(Api + "queue/tickets", new { service = svc }), HttpStatusCode.Forbidden);
            await Problem(await doctor.PostAsync(Api + $"queue/tickets/{S(issued["id"])}/cancel", null), HttpStatusCode.Forbidden);
            await Problem(await Nurse.PostAsJsonAsync(Api + "queue/services", new { code = "ZZ", name = "x" }), HttpStatusCode.Forbidden);
            await Problem(await registrar.PutAsJsonAsync(Api + $"queue/rooms/{roomId}", new { name = "x" }), HttpStatusCode.Forbidden);
            await Problem(await courier.GetAsync(Api + "queue/report"), HttpStatusCode.Forbidden);
            Assert.NotEmpty((await Json(await doctor.GetAsync(Api + "queue/services"))).AsArray());
            Assert.NotNull((await Json(await doctor.GetAsync(Api + "queue/report")))["byService"]);
            var renamed = await Json(await Admin.PutAsJsonAsync(Api + $"queue/rooms/{roomId}", new { name = "Вікно " + svc }));
            Assert.Equal("Вікно " + svc, S(renamed["name"]));
            await Problem(await Admin.PutAsJsonAsync(Api + $"queue/rooms/{roomId}", new { serviceCodes = new[] { "NOPE" } }), HttpStatusCode.BadRequest);
            await Problem(await Admin.PostAsJsonAsync(Api + "queue/services", new { code = svc, name = "дубль" }), HttpStatusCode.BadRequest);
            await Problem(await Admin.PutAsJsonAsync(Api + "queue/services/" + Guid.NewGuid(), new { name = "x" }), HttpStatusCode.NotFound);
            var called = await Json(await registrar.PostAsJsonAsync(Api + "queue/call-next", new { roomId }));
            Assert.Equal(S(issued["number"]), S(called["number"]));
            Assert.Equal("Вікно " + svc, S(called["roomName"]));
        });
    }

    [Fact]
    public async Task Two_desks_calling_at_once_never_get_the_same_ticket()
    {
        await WithQueue(async () =>
        {
            var (svc, roomId) = await NewServiceAndRoom(Admin);
            var room2 = S((await Json(await Admin.PostAsJsonAsync(Api + "queue/rooms", new { code = "R2" + svc, name = "Вікно " + svc, serviceCodes = new[] { svc } })))["id"]);
            for (var i = 0; i < 6; i++) await Json(await _f.CreateClient().PostAsJsonAsync(Public + "tickets", new { service = svc }));
            var tasks = Enumerable.Range(0, 6).Select(i => _f.As(DemoDataSeeder.Nurse).PostAsJsonAsync(Api + "queue/call-next", new { roomId = i % 2 == 0 ? roomId : room2 })).ToList();
            var responses = await Task.WhenAll(tasks);
            var numbers = new List<string>();
            foreach (var r in responses)
                if (r.IsSuccessStatusCode) numbers.Add(S((await Json(r))["number"]));
            Assert.Equal(numbers.Count, numbers.Distinct().Count());
            Assert.True(numbers.Count >= 1);
        });
    }

    [Fact]
    public async Task Appointment_check_in_link_to_order_search_and_sla_report()
    {
        await WithQueue(async () =>
        {
            var (svc, roomId) = await NewServiceAndRoom(Admin, sla: 1);
            var reg = _f.As(DemoDataSeeder.Registrar);
            var booked = await Json(await reg.PostAsJsonAsync(Api + "queue/tickets", new { service = svc, appointmentAt = DateTime.UtcNow.AddMinutes(5) }));
            Assert.Equal("BOOKED", S(booked["status"]));
            Assert.Equal("APPOINTMENT", S(booked["priority"]));
            var code = S(booked["checkInCode"]);
            Assert.Equal(6, code.Length);
            var normal = await Json(await _f.CreateClient().PostAsJsonAsync(Public + "tickets", new { service = svc }));
            await Problem(await _f.CreateClient().PostAsJsonAsync(Public + "check-in", new { code = "000000x" }), HttpStatusCode.NotFound);
            var checkedIn = await Json(await _f.CreateClient().PostAsJsonAsync(Public + "check-in", new { code }));
            Assert.Equal("WAITING", S(checkedIn["status"]));
            Assert.Null(checkedIn["checkInCode"]);
            var first = await Json(await Nurse.PostAsJsonAsync(Api + "queue/call-next", new { roomId }));
            Assert.Equal(S(booked["number"]), S(first["number"]));

            var o = await OrderAsync();
            var orderId = S(o["id"]);
            var orderNumber = S(o["orderNumber"]);
            var found = (await Json(await Nurse.GetAsync(Api + $"queue/tickets?number={S(normal["number"])}"))).AsArray();
            Assert.Single(found);
            var linked = await Json(await Nurse.PostAsJsonAsync(Api + $"queue/tickets/{S(found[0]!["id"])}/link-order", new { order = orderNumber }));
            Assert.Equal(orderId, S(linked["orderId"]));
            Assert.Equal(orderNumber, S(linked["orderNumber"]));
            Assert.Equal(S(o["patientId"]), S(linked["patientId"]));
            var byBarcode = await Json(await Nurse.PostAsJsonAsync(Api + $"queue/tickets/{S(first["id"])}/link-order", new { order = S(o["samples"]![0]!["barcode"]) }));
            Assert.Equal(orderId, S(byBarcode["orderId"]));
            await Problem(await Nurse.PostAsJsonAsync(Api + $"queue/tickets/{S(found[0]!["id"])}/link-order", new { order = "NO-SUCH" }), HttpStatusCode.NotFound);

            var report = await Json(await Admin.GetAsync(Api + "queue/report"));
            var row = report["byService"]!.AsArray().First(r => S(r!["key"]) == svc)!;
            Assert.Equal(2, row["issued"]!.GetValue<int>());
            Assert.Equal(1, row["slaMinutes"]!.GetValue<int>());
            Assert.NotNull(row["avgWaitMinutes"]);
            Assert.Contains(report["byPriority"]!.AsArray(), r => S(r!["key"]) == "APPOINTMENT");
        });
    }

    [Fact]
    public async Task Each_tenant_has_its_own_queue_numbers_links_and_desk()
    {
        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        var publicB = Api + $"queue/public/{tenantB.TenantId}/";
        await WithQueue(async () =>
        {
            var (svcA, roomA) = await NewServiceAndRoom(Admin);
            var anon = _f.CreateClient();
            await Problem(await anon.GetAsync(publicB + "board"), HttpStatusCode.NotFound);
            await Problem(await adminB.GetAsync(Api + "queue/services"), HttpStatusCode.NotFound);

            await SetQueueModule(adminB, true);
            var serviceB = await Json(await adminB.PostAsJsonAsync(Api + "queue/services", new { code = svcA, name = "Забір крові Б", kind = "BLOOD", slaMinutes = 10 }));
            var roomB = S((await Json(await adminB.PostAsJsonAsync(Api + "queue/rooms", new { code = "R" + svcA, name = "Кабінет Б", serviceCodes = new[] { svcA } })))["id"]);
            Assert.DoesNotContain((await Json(await adminB.GetAsync(Api + "queue/services"))).AsArray(), s => S(s!["id"]) != S(serviceB["id"]) && S(s["code"]) == svcA);
            Assert.DoesNotContain((await Json(await adminB.GetAsync(Api + "queue/rooms"))).AsArray(), r => S(r!["id"]) == roomA);

            var ticketA = await Json(await anon.PostAsJsonAsync(Public + "tickets", new { service = svcA }));
            var ticketB = await Json(await anon.PostAsJsonAsync(publicB + "tickets", new { service = svcA }));
            Assert.Equal($"{svcA}-001", S(ticketA["number"]));
            Assert.Equal($"{svcA}-001", S(ticketB["number"]));
            Assert.Equal("Забір крові Б", S(ticketB["serviceName"]));

            Assert.Empty((await Json(await adminB.GetAsync(Api + $"queue/tickets?number={S(ticketA["number"])}"))).AsArray().Where(t => S(t!["id"]) == S(ticketA["id"])));
            await Problem(await adminB.PostAsync(Api + $"queue/tickets/{S(ticketA["id"])}/cancel", null), HttpStatusCode.NotFound);
            await Problem(await adminB.PostAsJsonAsync(Api + "queue/call-next", new { roomId = roomA }), HttpStatusCode.NotFound);
            await Problem(await anon.GetAsync(publicB + $"rooms/{roomA}"), HttpStatusCode.NotFound);
            var o = await OrderAsync();
            await Problem(await adminB.PostAsJsonAsync(Api + $"queue/tickets/{S(ticketB["id"])}/link-order", new { order = S(o["orderNumber"]) }), HttpStatusCode.NotFound);

            var calledB = await Json(await adminB.PostAsJsonAsync(Api + "queue/call-next", new { roomId = roomB }));
            Assert.Equal(S(ticketB["id"]), S(calledB["id"]));
            var boardA = await Json(await anon.GetAsync(Public + "board"));
            Assert.DoesNotContain(boardA["calls"]!.AsArray(), c => S(c!["room"]) == "Кабінет Б");
            var boardB = await Json(await anon.GetAsync(publicB + "board"));
            Assert.Contains(boardB["calls"]!.AsArray(), c => S(c!["room"]) == "Кабінет Б");

            var statusA = await Json(await anon.GetAsync(Api + $"queue/public/tickets/{S(ticketA["accessCode"])}"));
            Assert.Equal("WAITING", S(statusA["status"]));
            var statusB = await Json(await anon.GetAsync(Api + $"queue/public/tickets/{S(ticketB["accessCode"])}"));
            Assert.Equal("CALLED", S(statusB["status"]));
            Assert.Equal("Кабінет Б", S(statusB["roomName"]));

            await SetQueueModule(adminB, false);
            await Problem(await anon.GetAsync(Api + $"queue/public/tickets/{S(ticketB["accessCode"])}"), HttpStatusCode.NotFound);
            Assert.Equal("WAITING", S((await Json(await anon.GetAsync(Api + $"queue/public/tickets/{S(ticketA["accessCode"])}")))["status"]));

            Assert.Equal(1, await _f.Db(db => db.QueueTickets.AsNoTracking().CountAsync(), tenantB.TenantId));
            Assert.Equal(1, await _f.Db(db => db.QueueServices.AsNoTracking().CountAsync(), tenantB.TenantId));
        });
    }
}
