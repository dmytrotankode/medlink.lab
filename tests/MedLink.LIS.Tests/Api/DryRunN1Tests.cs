// Сухий прогін 03.12 (N1): підстановка відділення й лікаря в направлення (П4), отримувачі сповіщень про критичні значення (П6),
// тип посади при створенні співробітника, ремонт лікарів відділень ХОКЛ, вебхуки демо-даних у пісочницю МІС (П12).
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed.Hokl;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Fhir;
using MedLink.LIS.Api.Services.Notifications;
using MedLink.LIS.Api.Services.Realtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class DryRunN1Tests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public DryRunN1Tests(LisApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static string S(JsonNode? n) => n!.GetValue<string>();
    private static string Tag() => Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    private static async Task<string> DepartmentAsync(HttpClient admin, string tag) =>
        S((await Json(await admin.PostAsJsonAsync($"{Base}/dictionaries/departments", new { code = "D" + tag[..4], name = "Відділення " + tag, labKind = "CLINICAL", isActive = true })))["id"]);

    private static async Task<JsonNode> EmployeeAsync(HttpClient admin, string departmentId, string name, string role, bool? isDoctor, string? phone = "+380501119900", string[]? positionTypeIds = null)
    {
        var body = new Dictionary<string, object?> { ["fullName"] = name, ["labRoles"] = new[] { role }, ["departmentId"] = departmentId, ["phone"] = phone };
        if (isDoctor != null) body["isDoctor"] = isDoctor;
        if (positionTypeIds != null) body["positionTypeIds"] = positionTypeIds;
        return await Json(await admin.PostAsJsonAsync($"{Base}/dictionaries/employees", body));
    }

    /// <summary>Показник CRP у довіднику нової організації (довідник показників порожній).</summary>
    private static async Task CrpTestAsync(HttpClient admin, string tag)
    {
        var biomaterial = (await Json(await admin.GetAsync($"{Base}/dictionaries/biomaterials?pageSize=1")))["items"]![0]!;
        var tube = (await Json(await admin.GetAsync($"{Base}/dictionaries/tube-types?pageSize=1")))["items"]![0]!;
        await Json(await admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { code = "CRP", name = "С-реактивний білок " + tag, unit = "мг/л", decimalPlaces = 1, biomaterialTypeId = biomaterial["id"]!.ToString(), tubeTypeId = tube["id"]!.ToString(), isActive = true }));
    }

    private async Task<T> Db<T>(string tenantId, Func<LisDbContext, Task<T>> fn)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId, () => fn(db));
    }

    [Fact]
    public async Task Referral_defaults_doctor_is_himself_lab_registrar_gets_last_referring_department_and_its_doctor_on_duty()
    {
        var tenant = await _f.CreateTenantAsync();
        var admin = await _f.AsAsync(tenant);
        var tag = Tag();
        var dept = await DepartmentAsync(admin, tag);
        var doctorA = await EmployeeAsync(admin, dept, "Лікар Андрій " + tag, LabRoles.Doctor, true);
        var doctorB = await EmployeeAsync(admin, dept, "Лікар Богдана " + tag, LabRoles.Doctor, true);
        // реєстратор працює в лабораторії (не відділення-направник)
        var registrar = S((await EmployeeAsync(admin, tenant.DepartmentId, "Реєстратор Віра " + tag, LabRoles.Registrar, false))["id"]);
        var now = DateTime.UtcNow;

        // лікар — сам і своє відділення
        var self = await Db(tenant.TenantId, db => ReferralDefaults.ForAsync(db, S(doctorA["id"]), now));
        Assert.Equal((ReferralDefaults.Self, dept, S(doctorA["id"])), (self.Source, self.DepartmentId, self.DoctorId));

        // реєстратор лабораторії без направлень — лабораторія не підставляється
        var none = await Db(tenant.TenantId, db => ReferralDefaults.ForAsync(db, registrar, now));
        Assert.Equal(ReferralDefaults.None, none.Source);
        Assert.Null(none.DepartmentId);

        // після направлення з відділення — це відділення; двоє лікарів без графіка — лікаря не вгадуємо
        await Json(await admin.PostAsJsonAsync($"{Base}/payers", new { code = "PATIENT", name = "Пацієнт, " + tag, kind = "PATIENT", isActive = true }));
        var patient = await Json(await admin.PostAsJsonAsync($"{Base}/patients", new { lastName = "Направлена", firstName = "Олена " + tag, birthDate = "1970-01-02", gender = "F" }));
        await CrpTestAsync(admin, tag);
        var order = await Json(await admin.PostAsJsonAsync($"{Base}/orders", new { patientId = S(patient["id"]), departmentId = dept, testIds = new[] { "CRP" } }));
        await Db(tenant.TenantId, async db =>
        {
            var o = await db.Orders.SingleAsync(x => x.Id == S(order["id"]));
            o.CreatedBy = registrar;
            return await db.SaveChangesAsync();
        });
        var last = await Db(tenant.TenantId, db => ReferralDefaults.ForAsync(db, registrar, now.AddMinutes(1)));
        Assert.Equal((ReferralDefaults.LastOrder, dept), (last.Source, last.DepartmentId));
        Assert.Null(last.DoctorId);

        // черговий лікар відділення за графіком
        await Json(await admin.PostAsJsonAsync($"{Base}/duty/shifts", new { departmentId = dept, employeeId = S(doctorB["id"]), startsAt = now.AddHours(-1), endsAt = now.AddHours(8) }));
        var duty = await Db(tenant.TenantId, db => ReferralDefaults.ForAsync(db, registrar, now.AddMinutes(1)));
        Assert.Equal((S(doctorB["id"]), true), (duty.DoctorId, duty.DoctorOnDuty));

        // співробітник клінічного відділення (медсестра) — своє відділення
        var nurse = S((await EmployeeAsync(admin, dept, "Сестра Галина " + tag, LabRoles.Registrar, false))["id"]);
        var own = await Db(tenant.TenantId, db => ReferralDefaults.ForAsync(db, nurse, now.AddMinutes(1)));
        Assert.Equal((ReferralDefaults.EmployeeDepartment, dept, S(doctorB["id"])), (own.Source, own.DepartmentId, own.DoctorId));

        // ендпоїнт для поточного співробітника: адміністратор у лабораторії без направлень
        var me = await Json(await admin.GetAsync($"{Base}/context/referral-defaults"));
        Assert.Equal(ReferralDefaults.None, S(me["source"]));
    }

    [Fact]
    public async Task Critical_value_without_ordering_doctor_goes_to_the_department_doctor_on_duty_and_the_lab_head_sees_it()
    {
        var tenant = await _f.CreateTenantAsync();
        var admin = await _f.AsAsync(tenant);
        var tag = Tag();
        var dept = await DepartmentAsync(admin, tag);
        var onDuty = await EmployeeAsync(admin, dept, "Черговий Критичний " + tag, LabRoles.Doctor, true, "+380503337001");
        var now = DateTime.UtcNow;
        await Json(await admin.PostAsJsonAsync($"{Base}/duty/shifts", new { departmentId = dept, employeeId = S(onDuty["id"]), startsAt = now.AddHours(-1), endsAt = now.AddHours(8) }));
        await Json(await admin.PutAsJsonAsync($"{Base}/settings/lab", new { criticalNotifyEnabled = true, criticalEscalationMinutes = 30, criticalEscalationEmployeeId = tenant.EmployeeId }));

        await Json(await admin.PostAsJsonAsync($"{Base}/payers", new { code = "PATIENT", name = "Пацієнт, " + tag, kind = "PATIENT", isActive = true }));
        await CrpTestAsync(admin, tag);
        var patient = await Json(await admin.PostAsJsonAsync($"{Base}/patients", new { lastName = "Критична", firstName = "Пацієнтка " + tag, birthDate = "1968-02-03", gender = "F" }));
        var order = await Json(await admin.PostAsJsonAsync($"{Base}/orders", new { patientId = S(patient["id"]), departmentId = dept, testIds = new[] { "CRP" } }));
        var orderId = S(order["id"]);
        var barcode = S(order["samples"]![0]!["barcode"]);
        await Json(await admin.PostAsJsonAsync($"{Base}/samples/{barcode}/collect", new { checklist = new { idVerified = true }, volumeMl = 4.0 }));
        await Json(await admin.PostAsJsonAsync($"{Base}/samples/{barcode}/receive", new { }));
        var testId = S((await Json(await admin.GetAsync($"{Base}/orders/{orderId}")))["tests"]![0]!["id"]);
        await Json(await admin.PutAsJsonAsync($"{Base}/results/{testId}", new { numericValue = 250.0 }));
        var resultId = await Db(tenant.TenantId, async db =>
        {
            var r = await db.Results.SingleAsync(x => x.OrderTestId == testId);
            r.Flag = "CRIT_HIGH";
            await db.SaveChangesAsync();
            return r.Id;
        });
        Assert.Null(await Db(tenant.TenantId, db => db.Orders.Where(o => o.Id == orderId).Select(o => o.DoctorId).SingleAsync()));

        var fake = new CapturingNotifier();
        var engine = new CriticalAlertEngine(_f.Services.GetRequiredService<IServiceScopeFactory>(), _f.Clock, NullLogger<CriticalAlertEngine>.Instance, _f.Services.GetRequiredService<IConfiguration>(), fake);
        await engine.RunAsync(default, tenant.TenantId);

        // у системі: черговий лікар відділення і (без чергового лабораторії) завідувач
        var push = Assert.Single(fake.Sent, m => m.Message.ResultId == resultId);
        Assert.Contains(S(onDuty["id"]), push.Message.Recipients);
        Assert.Contains(tenant.EmployeeId, push.Message.Recipients);

        // SMS черговому лікарю відділення замість «лікаря-направника немає»
        var alert = (await Json(await admin.GetAsync($"{Base}/critical-alerts")))["items"]!.AsArray().Single(a => S(a!["resultId"]) == resultId)!;
        Assert.Equal(S(onDuty["id"]), S(alert["doctorEmployeeId"]));
        var queued = await Db(tenant.TenantId, db => db.Notifications.AsNoTracking().Where(n => n.OrderId == orderId && n.RecipientType == NotifyRecipients.Doctor).ToListAsync());
        Assert.Contains(queued, n => n.Channel == NotifyChannels.Sms);
        Assert.Empty(await Db(tenant.TenantId, db => CriticalAlertEngine.LabOnDutyAsync(db, testId, now, default)));
    }

    private sealed class CapturingNotifier : IStaffAlertNotifier
    {
        public List<(string TenantId, StaffAlertMessage Message)> Sent { get; } = new();
        public Task SendAsync(string tenantId, StaffAlertMessage message) { Sent.Add((tenantId, message)); return Task.CompletedTask; }
    }

    [Fact]
    public async Task New_employee_keeps_explicit_position_types_and_the_doctor_position_makes_him_a_doctor()
    {
        var tenant = await _f.CreateTenantAsync();
        var admin = await _f.AsAsync(tenant);
        var tag = Tag();
        var dept = await DepartmentAsync(admin, tag);
        var doctorPosition = await Db(tenant.TenantId, db => db.EnumRecordIdAsync("OrgPositionType", "0002"));

        var withPosition = await EmployeeAsync(admin, dept, "Олійник Сергій " + tag, LabRoles.Registrar, null, positionTypeIds: new[] { doctorPosition });
        Assert.Equal(new[] { doctorPosition }, withPosition["positionTypeIds"]!.AsArray().Select(S).ToArray());
        Assert.True(withPosition["isDoctor"]!.GetValue<bool>());

        // явна ознака важить більше за посаду; без посади — тип посади за роллю, не лікар
        Assert.False((await EmployeeAsync(admin, dept, "Сестра Посадова " + tag, LabRoles.Registrar, false, positionTypeIds: new[] { doctorPosition }))["isDoctor"]!.GetValue<bool>());
        var byRole = await EmployeeAsync(admin, dept, "Реєстратор Рольовий " + tag, LabRoles.Registrar, null);
        Assert.False(byRole["isDoctor"]!.GetValue<bool>());
        Assert.DoesNotContain(doctorPosition, byRole["positionTypeIds"]!.AsArray().Select(S));
    }

    [Fact]
    public async Task Hokl_repair_marks_clinical_doctors_by_position_and_gives_them_a_demo_email()
    {
        Assert.Equal("o.oliinyk@example.ua", HoklDutySeeder.DemoEmail("Олійник", "Олег"));
        Assert.Equal("r.andrushchenko@example.ua", HoklDutySeeder.DemoEmail("Андрущенко", "Роман"));

        var tenant = await _f.CreateTenantAsync();
        var admin = await _f.AsAsync(tenant);
        var tag = Tag();
        var dept = await DepartmentAsync(admin, tag);
        var doctor = S((await EmployeeAsync(admin, dept, "Олійник Олег " + tag, LabRoles.Doctor, false))["id"]);
        var nurse = S((await EmployeeAsync(admin, dept, "Сестра Ніна " + tag, LabRoles.Registrar, false))["id"]);
        var labDoctor = S((await EmployeeAsync(admin, tenant.DepartmentId, "Лаборант Лікарський " + tag, LabRoles.Doctor, false))["id"]);

        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        var changed = await db.RunAsTenantAsync(tenant.TenantId, () => new HoklDutySeeder(db).RepairClinicalDoctorsAsync());
        Assert.True(changed > 0);
        var rows = await db.RunAsTenantAsync(tenant.TenantId, () => db.Employees.AsNoTracking().Include(e => e.LabSettings).Include(e => e.Person)
            .Where(e => e.Id == doctor || e.Id == nurse || e.Id == labDoctor).ToListAsync());
        var d = rows.Single(e => e.Id == doctor);
        Assert.True(d.LabSettings!.IsDoctor);
        Assert.EndsWith("@example.ua", d.Person!.Email);
        Assert.False(rows.Single(e => e.Id == nurse).LabSettings!.IsDoctor);
        Assert.False(rows.Single(e => e.Id == labDoctor).LabSettings!.IsDoctor); // лабораторія — не клінічне відділення
        Assert.Equal(0, await db.RunAsTenantAsync(tenant.TenantId, () => new HoklDutySeeder(db).RepairClinicalDoctorsAsync()));
    }

    [Fact]
    public async Task Demo_integrations_point_to_the_sandbox_hooks_which_alone_are_trusted_on_localhost()
    {
        IConfiguration Cfg(bool console) => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Lab:StandConsole:Enabled"] = console ? "true" : "false", ["Lab:StandConsole:SandboxUrl"] = "http://127.0.0.1:5195"
        }).Build();
        Assert.Null(IntegrationHttp.SandboxBase(Cfg(false)));
        var sandbox = IntegrationHttp.SandboxBase(Cfg(true))!;
        var http = new IntegrationHttp(Cfg(true), new FhirOptions());
        Assert.Null(await http.ValidateAsync("http://127.0.0.1:5195/mis/hooks/mis-events"));
        Assert.NotNull(await http.ValidateAsync("http://127.0.0.1:5195/mis/events"));
        Assert.NotNull(await http.ValidateAsync("http://127.0.0.1:5055/mis/hooks/x"));
        Assert.NotNull(await http.ValidateAsync("http://user:p@127.0.0.1:5195/mis/hooks/x"));
        Assert.NotNull(await new IntegrationHttp(Cfg(false), new FhirOptions()).ValidateAsync("http://127.0.0.1:5195/mis/hooks/mis-events"));

        var tenant = await _f.CreateTenantAsync();
        var (webhookId, subId, otherId) = await Db(tenant.TenantId, async db =>
        {
            var w = new LabWebhookSubscription { Name = "МІС " + Tag(), Url = "https://mis.clinic.example.ua/hooks/lis", EventsJson = "[\"COMPLETED\"]", Secret = "s", IsActive = false, LastError = "Не вдалося визначити IP-адресу хоста вебхука" };
            var o = new LabWebhookSubscription { Name = "Справжній " + Tag(), Url = "https://mis.hospital.ua/hooks", EventsJson = "[\"COMPLETED\"]", Secret = "s", IsActive = true };
            var client = new LabFhirClient { Name = "МІС " + Tag(), Scope = FhirClientScopes.Own };
            db.FhirClients.Add(client);
            var s = new LabFhirSubscription { ClientId = client.Id, Criteria = "DiagnosticReport", Endpoint = "https://fhir.ehr.example.ua/fhir/notify", HeadersJson = "[]", Status = FhirSubscriptionStatuses.Off };
            db.WebhookSubscriptions.AddRange(w, o);
            db.FhirSubscriptions.Add(s);
            await db.SaveChangesAsync();
            Assert.Equal(2, await DemoIntegrationsSeeder.PointToSandboxAsync(db, sandbox));
            return (w.Id, s.Id, o.Id);
        });
        await Db(tenant.TenantId, async db =>
        {
            var w = await db.WebhookSubscriptions.AsNoTracking().SingleAsync(x => x.Id == webhookId);
            Assert.Equal("http://127.0.0.1:5195/mis/hooks/mis-clinic-lis", w.Url);
            Assert.Null(w.LastError);
            Assert.False(w.IsActive);
            Assert.Equal("http://127.0.0.1:5195/mis/hooks/fhir-ehr-notify", (await db.FhirSubscriptions.AsNoTracking().SingleAsync(x => x.Id == subId)).Endpoint);
            Assert.Equal("https://mis.hospital.ua/hooks", (await db.WebhookSubscriptions.AsNoTracking().SingleAsync(x => x.Id == otherId)).Url);
            Assert.Equal(0, await DemoIntegrationsSeeder.PointToSandboxAsync(db, sandbox));
            Assert.Null(await http.ValidateAsync(w.Url));
            return 0;
        });
    }
}

/// <summary>Приймач подій пісочниці МІС для демо-підписок ЛІС: будь-яка подія — 200.</summary>
public class SandboxHooksTests : IClassFixture<SandboxFactory>
{
    private readonly SandboxFactory _sb;
    public SandboxHooksTests(SandboxFactory sb) => _sb = sb;

    [Fact]
    public async Task Sandbox_accepts_any_lis_event_on_mis_hooks()
    {
        var c = _sb.CreateClient();
        using var req = new HttpRequestMessage(HttpMethod.Post, "/mis/hooks/mis-clinic-lis") { Content = new StringContent("{\"event\":\"test\"}", System.Text.Encoding.UTF8, "application/json") };
        req.Headers.Add("X-MedLink-Event", "webhook.test");
        var r = await c.SendAsync(req);
        var json = JsonNode.Parse(await r.Content.ReadAsStringAsync())!;
        Assert.True(r.IsSuccessStatusCode);
        Assert.True(json["received"]!.GetValue<bool>());
        Assert.Equal("mis-clinic-lis", json["hook"]!.GetValue<string>());
        Assert.Equal("webhook.test", json["event"]!.GetValue<string>());
    }
}
