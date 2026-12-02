using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class RightsMapRolesTests
{
    private readonly LisApiFactory _f;
    public RightsMapRolesTests(LisApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task Refused(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == HttpStatusCode.Forbidden, $"Очікувано 403, отримано {(int)r.StatusCode} {r.RequestMessage?.RequestUri}: {text}");
    }

    private async Task<(string Id, HttpClient Client)> EmployeeAsync(HttpClient admin, string tenantId, string departmentId, bool active, params string[] roles)
    {
        var created = await Json(await admin.PostAsJsonAsync("/api/v1/lab/settings/users", new
        {
            fullName = "Рольовий Тест " + Guid.NewGuid().ToString("N")[..6], labRoles = roles, departmentId, phone = "+380671112233", isActive = active
        }));
        var id = created["id"]!.GetValue<string>();
        var identity = "test-user-" + Guid.NewGuid().ToString("N");
        using (var scope = _f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            using var tenantScope = TestTenantScope.Enter(db, tenantId);
            var employee = await db.Employees.FirstAsync(e => e.Id == id);
            var person = await db.Persons.FirstAsync(p => p.Id == employee.PersonId);
            person.UserId = identity;
            await db.SaveChangesAsync();
        }
        var client = _f.AsIdentity(identity);
        if (roles.Length > 0)
            await Json(await client.PostAsJsonAsync("/api/account/authenticate/", new { profileId = _f.ProfileId(LabRoles.Ordered(roles)[0]), userId = id }));
        return (id, client);
    }

    private Task<(string Id, HttpClient Client)> EmployeeAsync(params string[] roles) =>
        EmployeeAsync(_f.As(DemoDataSeeder.Admin), _f.TenantId, _f.DivisionId(DemoDataSeeder.DeptCode), true, roles);

    [Fact]
    public async Task New_roles_hold_their_rights_map_rights_and_are_refused_the_others()
    {
        var pathologist = (await EmployeeAsync(LabRoles.Pathologist)).Client;
        await Json(await pathologist.GetAsync("/api/v1/lab/pathology/cases"));
        await Refused(await pathologist.GetAsync("/api/v1/lab/worklist"));

        var histotechnician = (await EmployeeAsync(LabRoles.Histotechnician)).Client;
        await Json(await histotechnician.GetAsync("/api/v1/lab/pathology/incoming"));
        await Refused(await histotechnician.PostAsJsonAsync("/api/v1/lab/pathology/referrals", new { }));

        var seniorNurse = (await EmployeeAsync(LabRoles.SeniorNurse)).Client;
        await Json(await seniorNurse.GetAsync("/api/v1/lab/critical-alerts"));
        await Json(await seniorNurse.GetAsync("/api/v1/lab/orders"));
        await Refused(await seniorNurse.GetAsync("/api/v1/lab/calibrations"));

        var courier = (await EmployeeAsync(LabRoles.Courier)).Client;
        await Json(await courier.GetAsync("/api/v1/lab/logistics/containers"));
        await Refused(await courier.PostAsJsonAsync("/api/v1/lab/logistics/container-types", new { }));

        var logisticsMan = (await EmployeeAsync(LabRoles.LogisticsMan)).Client;
        await Json(await logisticsMan.GetAsync("/api/v1/lab/logistics/containers"));
        await Refused(await logisticsMan.PostAsJsonAsync("/api/v1/lab/logistics/container-types", new { }));
        Assert.NotEqual(HttpStatusCode.Forbidden, (await logisticsMan.PostAsJsonAsync("/api/v1/lab/logistics/containers", new { })).StatusCode);
        await Refused(await logisticsMan.GetAsync("/api/v1/lab/critical-alerts"));

        var pathologyRegistrar = (await EmployeeAsync(LabRoles.PathologyRegistrar)).Client;
        await Json(await pathologyRegistrar.GetAsync("/api/v1/lab/pathology/incoming"));
        await Refused(await pathologyRegistrar.GetAsync("/api/v1/lab/orders"));

        var financier = (await EmployeeAsync(LabRoles.Financier)).Client;
        Assert.NotEqual(HttpStatusCode.Forbidden, (await financier.DeleteAsync($"/api/v1/lab/price-lists/{Guid.NewGuid()}")).StatusCode);
        await Json(await financier.GetAsync("/api/v1/lab/orders"));
        await Refused(await financier.GetAsync("/api/v1/lab/worklist"));
    }

    [Fact]
    public async Task Lab_head_quality_manager_bacteriologist_and_auditor_hold_their_own_rights_and_are_refused_the_others()
    {
        var head = (await EmployeeAsync(LabRoles.LabHead)).Client;
        await Json(await head.GetAsync("/api/v1/lab/audit"));
        await Json(await head.GetAsync("/api/v1/lab/dispatch/board"));
        await Json(await head.GetAsync("/api/v1/lab/calibrations"));
        await Refused(await head.PutAsJsonAsync("/api/v1/lab/settings/lab", new { }));
        await Refused(await head.GetAsync("/api/v1/lab/pathology/cases"));

        var quality = (await EmployeeAsync(LabRoles.QualityManager)).Client;
        await Json(await quality.GetAsync("/api/v1/lab/calibrations"));
        await Json(await quality.GetAsync("/api/v1/lab/nonconformities"));
        await Json(await quality.GetAsync("/api/v1/lab/orders"));
        await Json(await quality.GetAsync("/api/v1/lab/audit")); // журнал аудиту — ReportsRead, зміст результатів вирізається
        await Refused(await quality.GetAsync("/api/v1/lab/dispatch/board"));
        await Refused(await quality.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = "0b000000-0000-0000-0000-000000000001", testIds = new[] { "GLU" } }));

        var bacteriologist = (await EmployeeAsync(LabRoles.Bacteriologist)).Client;
        await Json(await bacteriologist.GetAsync("/api/v1/lab/microbiology/cultures"));
        await Json(await bacteriologist.GetAsync("/api/v1/lab/orders"));
        await Json(await bacteriologist.GetAsync("/api/v1/lab/audit"));
        await Refused(await bacteriologist.GetAsync("/api/v1/lab/calibrations"));
        await Refused(await bacteriologist.GetAsync("/api/v1/lab/settings/users"));

        var auditor = (await EmployeeAsync(LabRoles.Auditor)).Client;
        await Json(await auditor.GetAsync("/api/v1/lab/audit"));
        await Json(await auditor.GetAsync("/api/v1/lab/orders"));
        await Json(await auditor.GetAsync("/api/v1/lab/dispatch/board"));
        await Refused(await auditor.PostAsJsonAsync("/api/v1/lab/orders", new { patientId = "0b000000-0000-0000-0000-000000000001", testIds = new[] { "GLU" } }));
        await Refused(await auditor.PutAsJsonAsync("/api/v1/lab/settings/lab", new { }));
        await Refused(await auditor.GetAsync("/api/v1/lab/settings/users"));

        // Роль лише читає: жодної операції запису (крім особистого прогресу довідки) і жодного адміністративного права.
        var security = MedLink.LIS.Api.Data.Seed.RightsSeedHelper.Security;
        var writes = security.OperationsOf(LabRoles.Auditor).Where(o => !o.EndsWith("Read", StringComparison.Ordinal) && !o.EndsWith("View", StringComparison.Ordinal)).ToList();
        Assert.Equal(new[] { "GuideProgressSave", "OrderPrintReport" }, writes.OrderBy(x => x));
        Assert.Contains(nameof(ApplicationOperations.ReportsRead), security.OperationsOf(LabRoles.Auditor));
        Assert.DoesNotContain(nameof(ApplicationOperations.LabSettingsUpdate), security.OperationsOf(LabRoles.LabHead));
        Assert.Contains(nameof(ApplicationOperations.ReportsRead), security.OperationsOf(LabRoles.LabHead));
        Assert.DoesNotContain(nameof(ApplicationOperations.OrderEnterResult), security.OperationsOf(LabRoles.QualityManager));
    }

    [Fact]
    public async Task Reading_employees_reagents_and_clients_needs_the_right_of_the_page()
    {
        var pathologist = (await EmployeeAsync(LabRoles.Pathologist)).Client;
        await Refused(await pathologist.GetAsync("/api/v1/lab/clients"));
        await Refused(await pathologist.GetAsync("/api/v1/lab/reagents/lots"));
        await Refused(await pathologist.GetAsync("/api/v1/lab/reagents/alerts"));
        await Refused(await pathologist.GetAsync("/api/v1/lab/settings/users"));

        var technician = (await EmployeeAsync(LabRoles.Technician)).Client;
        await Json(await technician.GetAsync("/api/v1/lab/reagents/lots"));
        await Json(await technician.GetAsync("/api/v1/lab/clients"));
        await Refused(await technician.GetAsync("/api/v1/lab/settings/users"));

        await Json(await _f.As(DemoDataSeeder.Doctor).GetAsync("/api/v1/lab/settings/users"));
        await Json(await _f.As(DemoDataSeeder.Registrar).GetAsync("/api/v1/lab/clients"));
        await Json(await _f.As(DemoDataSeeder.Admin).GetAsync("/api/v1/lab/settings/users"));
    }

    [Fact]
    public async Task An_employee_with_several_roles_holds_the_rights_of_each_role()
    {
        var (id, client) = await EmployeeAsync(LabRoles.Financier, LabRoles.Courier);
        var me = await Json(await client.GetAsync("/api/v1/lab/context/me"));
        Assert.Equal(new[] { LabRoles.Courier, LabRoles.Financier }, me["employee"]!["labRoles"]!.AsArray().Select(r => r!.GetValue<string>()));
        Assert.NotEqual(HttpStatusCode.Forbidden, (await client.DeleteAsync($"/api/v1/lab/price-lists/{Guid.NewGuid()}")).StatusCode);
        await Json(await client.GetAsync("/api/v1/lab/logistics/containers"));
        await Refused(await client.GetAsync("/api/v1/lab/worklist"));

        var admin = _f.As(DemoDataSeeder.Admin);
        Assert.Single((await Json(await admin.GetAsync($"/api/v1/lab/settings/users/{id}")))["positionTypeIds"]!.AsArray());
        var (twoCategoriesId, _) = await EmployeeAsync(LabRoles.SeniorNurse, LabRoles.Technician);
        var categories = (await Json(await admin.GetAsync($"/api/v1/lab/settings/users/{twoCategoriesId}")))["positionTypeIds"]!.AsArray().Select(c => c!.GetValue<string>()).ToList();
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        Assert.Equal(new[] { await db.EnumRecordIdAsync("OrgPositionType", "0003"), await db.EnumRecordIdAsync("OrgPositionType", "0005") }, categories);
    }

    [Fact]
    public async Task An_employee_without_a_role_has_no_lis_access()
    {
        var (id, client) = await EmployeeAsync();
        var r = await client.PostAsJsonAsync("/api/account/authenticate/", new { profileId = _f.ProfileId(LabRoles.Technician), userId = id });
        Assert.False(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync());
        var list = (await Json(await _f.As(DemoDataSeeder.Admin).GetAsync("/api/v1/lab/dictionaries/employees?pageSize=500")))["items"]!.AsArray();
        Assert.Empty(list.Single(e => e!["id"]!.GetValue<string>() == id)!["labRoles"]!.AsArray());
    }

    [Fact]
    public async Task The_courier_list_holds_the_active_couriers_of_the_tenant_for_any_of_the_five_form_rights()
    {
        var (activeId, _) = await EmployeeAsync(LabRoles.Courier);
        var (inactiveId, _) = await EmployeeAsync(_f.As(DemoDataSeeder.Admin), _f.TenantId, _f.DivisionId(DemoDataSeeder.DeptCode), false, LabRoles.Courier);
        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        var otherTenant = await Json(await adminB.PostAsJsonAsync("/api/v1/lab/settings/users", new { fullName = "Кур'єр Іншого Тенанта", labRoles = new[] { LabRoles.Courier }, phone = "+380671112244" }));

        var logisticsMan = (await EmployeeAsync(LabRoles.LogisticsMan)).Client;
        var list = (await Json(await logisticsMan.GetAsync("/api/v1/lab/logistics/couriers"))).AsArray();
        var active = list.Single(c => c!["id"]!.GetValue<string>() == activeId)!;
        Assert.Equal("+380671112233", active["phone"]!.GetValue<string>());
        Assert.DoesNotContain(list, c => c!["id"]!.GetValue<string>() == inactiveId);
        Assert.DoesNotContain(list, c => c!["id"]!.GetValue<string>() == otherTenant["id"]!.GetValue<string>());
        Assert.Contains((await Json(await adminB.GetAsync("/api/v1/lab/logistics/couriers"))).AsArray(), c => c!["id"]!.GetValue<string>() == otherTenant["id"]!.GetValue<string>());

        await Json(await _f.As(DemoDataSeeder.Technician).GetAsync("/api/v1/lab/logistics/couriers"));
        await Json(await _f.As(DemoDataSeeder.Nurse).GetAsync("/api/v1/lab/logistics/couriers"));
        await Refused(await _f.As(DemoDataSeeder.Doctor).GetAsync("/api/v1/lab/logistics/couriers"));
        await Refused(await (await EmployeeAsync(LabRoles.Financier)).Client.GetAsync("/api/v1/lab/logistics/couriers"));
    }
}
