// Чергування відділень, дзвінок черговому (tel / АТС), журнал початку дзвінка, сповіщення в системі про критичні значення (FR-GAP-020).
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Realtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class DutyCallsApiTests
{
    private const string Base = "/api/v1/lab";
    private readonly LisApiFactory _f;
    public DutyCallsApiTests(LisApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static string S(JsonNode? n) => n!.GetValue<string>();
    private static string Tag() => Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    private static async Task<string> DepartmentAsync(HttpClient admin, string tag) =>
        S((await Json(await admin.PostAsJsonAsync($"{Base}/dictionaries/departments", new { code = "D" + tag[..4], name = "Відділення " + tag, isActive = true })))["id"]);

    private static async Task<JsonNode> DoctorAsync(HttpClient admin, string departmentId, string name, string phone, bool isDoctor = true) =>
        await Json(await admin.PostAsJsonAsync($"{Base}/dictionaries/employees", new { fullName = name, labRoles = new[] { "LAB_DOCTOR" }, departmentId, phone, isDoctor }));

    [Fact]
    public async Task Employee_has_doctor_flag_department_and_phone_and_current_duty_follows_the_schedule()
    {
        var tenant = await _f.CreateTenantAsync();
        var admin = await _f.AsAsync(tenant);
        var tag = Tag();
        var dept = await DepartmentAsync(admin, tag);
        var other = await DepartmentAsync(admin, Tag());
        var day = await DoctorAsync(admin, dept, "Черговий Денис " + tag, "+380501110001");
        var night = await DoctorAsync(admin, dept, "Черговий Назар " + tag, "+380501110002");
        var nurse = await DoctorAsync(admin, dept, "Сестра Олена " + tag, "+380501110003", isDoctor: false);
        Assert.True(day["isDoctor"]!.GetValue<bool>());
        Assert.False(nurse["isDoctor"]!.GetValue<bool>());
        Assert.Equal(dept, S(day["departmentId"]));

        // без графіка — лікар відділення (не чергування за розкладом), медсестра не пропонується
        var fallback = await Json(await admin.GetAsync($"{Base}/duty/current?departmentId={dept}"));
        Assert.False(fallback["onDuty"]!["scheduled"]!.GetValue<bool>());
        Assert.DoesNotContain(fallback["doctors"]!.AsArray(), d => S(d!["employeeId"]) == S(nurse["id"]));
        Assert.Equal(2, fallback["doctors"]!.AsArray().Count);

        var now = DateTime.UtcNow;
        await Json(await admin.PostAsJsonAsync($"{Base}/duty/shifts", new { departmentId = dept, employeeId = S(night["id"]), startsAt = now.AddHours(-2), endsAt = now.AddHours(10), shift = "NIGHT" }));
        await Json(await admin.PostAsJsonAsync($"{Base}/duty/shifts", new { departmentId = dept, employeeId = S(day["id"]), startsAt = now.AddHours(10), endsAt = now.AddHours(22), shift = "DAY" }));
        var current = await Json(await admin.GetAsync($"{Base}/duty/current?departmentId={dept}"));
        Assert.Equal(S(night["id"]), S(current["onDuty"]!["employeeId"]));
        Assert.Equal("+380501110002", S(current["onDuty"]!["phone"]));
        Assert.True(current["onDuty"]!["scheduled"]!.GetValue<bool>());
        Assert.Equal("NIGHT", S(current["onDuty"]!["shift"]));
        Assert.Null((await Json(await admin.GetAsync($"{Base}/duty/current?departmentId={other}")))["onDuty"]);

        var shifts = await Json(await admin.GetAsync($"{Base}/duty/shifts?departmentId={dept}&from={now.AddDays(-1):O}&to={now.AddDays(2):O}"));
        Assert.Equal(2, shifts["items"]!.AsArray().Count);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"{Base}/duty/shifts", new { departmentId = dept, employeeId = S(day["id"]), startsAt = now, endsAt = now.AddHours(-1) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"{Base}/duty/shifts", new { departmentId = dept, employeeId = S(day["id"]), startsAt = now, endsAt = now.AddHours(1), shift = "WEEK" })).StatusCode);
        var firstId = S(shifts["items"]![0]!["id"]);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"{Base}/duty/shifts/{firstId}")).StatusCode);
        Assert.Single((await Json(await admin.GetAsync($"{Base}/duty/shifts?departmentId={dept}&from={now.AddDays(-1):O}&to={now.AddDays(2):O}")))["items"]!.AsArray());
    }

    [Fact]
    public async Task Dial_records_start_time_and_method_and_falls_back_to_tel_when_the_pbx_is_not_configured()
    {
        var admin = _f.As(MedLink.LIS.Api.Data.Seed.DemoDataSeeder.Admin);
        var before = DateTime.UtcNow.AddSeconds(-2);
        var tel = await Json(await admin.PostAsJsonAsync($"{Base}/calls/dial", new { name = "Лікар Тест", phone = "+38 (050) 111-00-04", method = "TEL" }));
        Assert.Equal("TEL", S(tel["method"]));
        Assert.Equal("tel:+380501110004", S(tel["telUri"]));
        Assert.True(tel["startedAt"]!.GetValue<DateTime>() >= before);

        var pbx = await Json(await admin.PostAsJsonAsync($"{Base}/calls/dial", new { name = "Лікар Тест", phone = "+380501110004", method = "PBX" }));
        Assert.Equal("TEL", S(pbx["method"]));
        Assert.Contains("АТС не налаштовано", S(pbx["error"]));

        foreach (var bad in new[] { "", "12", "abc" })
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"{Base}/calls/dial", new { phone = bad })).StatusCode);
        var journal = await Json(await admin.GetAsync($"{Base}/calls/attempts?from={before:O}"));
        Assert.True(journal["items"]!.AsArray().Count >= 2);
    }

    [Fact]
    public async Task Panic_call_registered_after_dialing_keeps_the_call_start_and_the_quick_call_resolves_the_duty_doctor_by_result()
    {
        var tenant = await _f.CreateTenantAsync();
        var admin = await _f.AsAsync(tenant);
        var tag = Tag();
        var dept = await DepartmentAsync(admin, tag);
        var doctor = await DoctorAsync(admin, dept, "Черговий Лікар " + tag, "+380502220001");
        var now = DateTime.UtcNow;
        await Json(await admin.PostAsJsonAsync($"{Base}/duty/shifts", new { departmentId = dept, employeeId = S(doctor["id"]), startsAt = now.AddHours(-1), endsAt = now.AddHours(8) }));
        var (resultId, orderId) = await CriticalResultInDepartmentAsync(admin, tenant.TenantId, dept, tag);

        var duty = await Json(await admin.GetAsync($"{Base}/duty/current?resultId={resultId}"));
        Assert.Equal(dept, S(duty["departmentId"]));
        Assert.Equal(S(doctor["id"]), S(duty["onDuty"]!["employeeId"]));
        Assert.Equal(S(doctor["id"]), S((await Json(await admin.GetAsync($"{Base}/duty/current?orderId={orderId}")))["onDuty"]!["employeeId"]));

        var dial = await Json(await admin.PostAsJsonAsync($"{Base}/calls/dial", new { resultId, employeeId = S(doctor["id"]), name = S(doctor["fullName"]), phone = "+380502220001" }));
        Assert.Equal(orderId, S(dial["orderId"]));
        var call = await Json(await admin.PostAsJsonAsync($"{Base}/panic-calls", new { resultId, doctorName = S(doctor["fullName"]), phone = "+380502220001", readbackConfirmed = true }));
        Assert.Equal("TEL", S(call["callMethod"]));
        Assert.True(Math.Abs((dial["startedAt"]!.GetValue<DateTime>() - call["callStartedAt"]!.GetValue<DateTime>()).TotalMilliseconds) < 5);
        Assert.NotEmpty((await Json(await admin.GetAsync($"{Base}/calls/attempts?resultId={resultId}")))["items"]!.AsArray());
    }

    [Fact]
    public async Task Critical_value_and_escalation_are_pushed_in_system_to_the_doctor_on_duty_and_the_head()
    {
        var tenant = await _f.CreateTenantAsync();
        var admin = await _f.AsAsync(tenant);
        var tag = Tag();
        var dept = await DepartmentAsync(admin, tag);
        var onDuty = await DoctorAsync(admin, dept, "Черговий Push " + tag, "+380503330001");
        var now = DateTime.UtcNow;
        await Json(await admin.PostAsJsonAsync($"{Base}/duty/shifts", new { departmentId = dept, employeeId = S(onDuty["id"]), startsAt = now.AddHours(-1), endsAt = now.AddHours(8) }));
        await Json(await admin.PutAsJsonAsync($"{Base}/settings/lab", new { criticalNotifyEnabled = true, criticalEscalationMinutes = 30, criticalEscalationEmployeeId = tenant.EmployeeId }));
        var (resultId, orderId) = await CriticalResultInDepartmentAsync(admin, tenant.TenantId, dept, tag);

        var fake = new CapturingNotifier();
        var engine = new CriticalAlertEngine(_f.Services.GetRequiredService<IServiceScopeFactory>(), _f.Clock, NullLogger<CriticalAlertEngine>.Instance, _f.Services.GetRequiredService<IConfiguration>(), fake);
        try
        {
            await engine.RunAsync(default, tenant.TenantId);
            var critical = Assert.Single(fake.Sent, m => m.Message.ResultId == resultId);
            Assert.Equal(tenant.TenantId, critical.TenantId);
            Assert.Equal(StaffAlertKinds.Critical, critical.Message.Kind);
            Assert.Equal(orderId, critical.Message.OrderId);
            Assert.Contains(S(onDuty["id"]), critical.Message.Recipients);
            Assert.StartsWith("Критичне значення: ", critical.Message.Text);
            Assert.DoesNotContain(": CRP,", critical.Message.Text); // назва показника, не код

            fake.Sent.Clear();
            _f.Clock.Advance(TimeSpan.FromMinutes(31));
            await engine.RunAsync(default, tenant.TenantId);
            var escalation = Assert.Single(fake.Sent, m => m.Message.ResultId == resultId);
            Assert.Equal(StaffAlertKinds.Escalation, escalation.Message.Kind);
            Assert.Equal(new[] { tenant.EmployeeId }, escalation.Message.Recipients);
            // текст без даних пацієнта: лише номер замовлення і код показника
            Assert.DoesNotContain("Критична", escalation.Message.Text);
        }
        finally
        {
            _f.Clock.Reset();
        }
    }

    private sealed class CapturingNotifier : IStaffAlertNotifier
    {
        public List<(string TenantId, StaffAlertMessage Message)> Sent { get; } = new();
        public Task SendAsync(string tenantId, StaffAlertMessage message) { Sent.Add((tenantId, message)); return Task.CompletedTask; }
    }

    private async Task<(string ResultId, string OrderId)> CriticalResultInDepartmentAsync(HttpClient admin, string tenantId, string departmentId, string tag)
    {
        await Json(await admin.PostAsJsonAsync($"{Base}/payers", new { code = "PATIENT", name = "Пацієнт, " + tag, kind = "PATIENT", isActive = true }));
        var biomaterial = (await Json(await admin.GetAsync($"{Base}/dictionaries/biomaterials?pageSize=1")))["items"]![0]!;
        var tube = (await Json(await admin.GetAsync($"{Base}/dictionaries/tube-types?pageSize=1")))["items"]![0]!;
        await Json(await admin.PostAsJsonAsync($"{Base}/dictionaries/tests", new { code = "CRP", name = "С-реактивний білок " + tag, unit = "мг/л", decimalPlaces = 1, biomaterialTypeId = biomaterial["id"]!.ToString(), tubeTypeId = tube["id"]!.ToString(), isActive = true }));
        var patient = await Json(await admin.PostAsJsonAsync($"{Base}/patients", new { lastName = "Критична", firstName = "Пацієнтка " + tag, birthDate = "1968-02-03", gender = "F" }));
        var order = await Json(await admin.PostAsJsonAsync($"{Base}/orders", new { patientId = S(patient["id"]), departmentId, testIds = new[] { "CRP" } }));
        var barcode = S(order["samples"]![0]!["barcode"]);
        await Json(await admin.PostAsJsonAsync($"{Base}/samples/{barcode}/collect", new { checklist = new { idVerified = true }, volumeMl = 4.0 }));
        await Json(await admin.PostAsJsonAsync($"{Base}/samples/{barcode}/receive", new { }));
        var detail = await Json(await admin.GetAsync($"{Base}/orders/{S(order["id"])}"));
        var testId = S(detail["tests"]![0]!["id"]);
        await Json(await admin.PutAsJsonAsync($"{Base}/results/{testId}", new { numericValue = 250.0 }));
        var resultId = await _f.Db(async db =>
        {
            var r = await db.Results.SingleAsync(x => x.OrderTestId == testId);
            r.Flag = "CRIT_HIGH";
            await db.SaveChangesAsync();
            return r.Id;
        }, tenantId);
        return (resultId, S(order["id"]));
    }
}
