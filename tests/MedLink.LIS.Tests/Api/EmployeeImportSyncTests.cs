using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Mis;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace MedLink.LIS.Tests.Api;

[Collection("global-admin")]
public class EmployeeImportSyncTests
{
    private readonly GlobalAdminApiFactory _f;
    public EmployeeImportSyncTests(GlobalAdminApiFactory factory) => _f = factory;

    [Fact]
    public async Task Sync_creates_approved_people_without_a_role_and_restores_the_same_row()
    {
        var organizationId = Guid.NewGuid().ToString();
        var organization = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        var ownerEmployeeId = organization.OwnerEmployee!.Id;
        var withoutUser = Guid.NewGuid().ToString();
        var withUser = Guid.NewGuid().ToString();
        var userId = Guid.NewGuid().ToString();
        var phoneId = Guid.NewGuid().ToString();
        var kept = Employee(withoutUser, "Без облікового запису", null, "eh-empty", phoneId);
        var linked = Employee(withUser, "З обліковим записом", userId, "eh-kept", Guid.NewGuid().ToString());
        var before = _f.Identity.Last;

        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        var current = new CurrentEmployee();
        var author = Guid.NewGuid().ToString();
        current.Set(new OrgEmployee { Id = author, Caption = "Автор синхронізації" }, author, null);
        await new OrganizationImportService(db, current).UpsertAsync(organization);
        var service = new EmployeeImportService(db, _f.Directory, _f.Identity, current, scope.ServiceProvider.GetRequiredService<OrgDictionaryService>(),
            scope.ServiceProvider.GetRequiredService<MisRoleCatalog>(), new EmployeeProfileReader(db), NullLogger<EmployeeImportService>.Instance);

        await service.SyncAsync(organizationId, new[] { kept, linked }, ownerEmployeeId);
        Assert.Same(before, _f.Identity.Last);
        var created = await db.RunAsTenantAsync(organizationId, () => db.Employees.AsNoTracking().Include(e => e.Person).SingleAsync(e => e.Id == withoutUser));
        Assert.True(string.IsNullOrEmpty(created.Person!.UserId));
        Assert.Equal(author, created.CreatedBy);
        Assert.Equal(0, await db.RunAsTenantAsync(organizationId, () => db.EmployeeSettings.CountAsync(s => s.EmployeeId == withoutUser)));
        var linkedPerson = await db.RunAsTenantAsync(organizationId, () => db.Persons.AsNoTracking().SingleAsync(p => p.Id == linked.Person.Id));
        Assert.Equal(userId, linkedPerson.UserId);
        Assert.Equal(1, await db.RunAsTenantAsync(organizationId, () => db.Employees.CountAsync(e => e.Id == withoutUser)));

        kept.Employee.Caption = "Нове ім'я";
        kept.Person.UserId = null;
        linked.Person.UserId = "";
        await service.SyncAsync(organizationId, new[] { kept, linked }, ownerEmployeeId);
        Assert.Same(before, _f.Identity.Last);
        var renamed = await db.RunAsTenantAsync(organizationId, () => db.Employees.AsNoTracking().Include(e => e.Person).SingleAsync(e => e.Id == withoutUser));
        Assert.Equal(created.Person.Id, renamed.Person!.Id);
        Assert.Equal("Нове ім'я", renamed.Caption);
        Assert.Equal(author, renamed.CreatedBy);
        Assert.True(string.IsNullOrEmpty(renamed.Person.UserId));
        var stillLinked = await db.RunAsTenantAsync(organizationId, () => db.Persons.AsNoTracking().SingleAsync(p => p.Id == linked.Person.Id));
        Assert.Equal(userId, stillLinked.UserId);
        Assert.Equal(RecordStates.Active, (await db.RunAsTenantAsync(organizationId, () => db.EhdPhones.AsNoTracking().SingleAsync(p => p.Id == phoneId))).RecordState);

        kept.Phones.Clear();
        await service.SyncAsync(organizationId, new[] { linked }, ownerEmployeeId);
        var missing = await db.RunAsTenantAsync(organizationId, () => db.Employees.AsNoTracking().SingleAsync(e => e.Id == withoutUser));
        Assert.Equal(RecordStates.Deleted, missing.RecordState);
        Assert.Equal(withoutUser, missing.Id);
        Assert.Equal(RecordStates.Active, (await db.RunAsTenantAsync(organizationId, () => db.Employees.AsNoTracking().SingleAsync(e => e.Id == ownerEmployeeId))).RecordState);
        Assert.Equal(RecordStates.Deleted, (await db.RunAsTenantAsync(organizationId, () => db.EhdPhones.AsNoTracking().SingleAsync(p => p.Id == phoneId))).RecordState);

        await service.SyncAsync(organizationId, new[] { kept, linked }, ownerEmployeeId);
        var restored = await db.RunAsTenantAsync(organizationId, () => db.Employees.AsNoTracking().SingleAsync(e => e.Id == withoutUser));
        Assert.Equal(RecordStates.Active, restored.RecordState);
        Assert.Equal(withoutUser, restored.Id);
        Assert.Same(before, _f.Identity.Last);
    }

    [Fact]
    public async Task Sync_stores_every_mis_role_and_soft_deletes_the_removed_one()
    {
        var organizationId = Guid.NewGuid().ToString();
        var organization = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        var ownerEmployeeId = organization.OwnerEmployee!.Id;
        var employeeId = Guid.NewGuid().ToString();
        var bundle = Employee(employeeId, "Дві ролі", null, "eh-two-roles", Guid.NewGuid().ToString());
        bundle.Roles = new List<MisRoleRow>
        {
            new() { Id = Guid.NewGuid().ToString(), Caption = "Лікар", Code = "SPECIALIST", EhealthType = "DOCTOR" },
            new() { Id = Guid.NewGuid().ToString(), Caption = "Асистент", Code = "ASSISTANT", EhealthType = "ASSISTANT" }
        };

        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        var current = new CurrentEmployee();
        var author = Guid.NewGuid().ToString();
        current.Set(new OrgEmployee { Id = author, Caption = "Автор синхронізації" }, author, null);
        await new OrganizationImportService(db, current).UpsertAsync(organization);
        var service = new EmployeeImportService(db, _f.Directory, _f.Identity, current, scope.ServiceProvider.GetRequiredService<OrgDictionaryService>(),
            scope.ServiceProvider.GetRequiredService<MisRoleCatalog>(), new EmployeeProfileReader(db), NullLogger<EmployeeImportService>.Instance);

        await service.SyncAsync(organizationId, new[] { bundle }, ownerEmployeeId);

        var stored = await db.RunAsTenantAsync(organizationId, () => db.EhdEmployeeProfiles.AsNoTracking()
            .Where(p => p.EmployeeId == employeeId && p.RecordState == RecordStates.Active)
            .OrderBy(p => p.Code).ToListAsync());
        Assert.Equal(new[] { "ASSISTANT", "SPECIALIST" }, stored.Select(p => p.Code).ToArray());
        Assert.Equal("DOCTOR", stored.Single(p => p.Code == "SPECIALIST").EhealthType);
        Assert.All(stored, row => Assert.Equal(organizationId, row.OrganizationId));

        bundle.Roles = new List<MisRoleRow> { new() { Id = stored[1].Id, Caption = "Лікар", Code = "SPECIALIST", EhealthType = "DOCTOR" } };
        await service.SyncAsync(organizationId, new[] { bundle }, ownerEmployeeId);

        var after = await db.RunAsTenantAsync(organizationId, () => db.EhdEmployeeProfiles.AsNoTracking()
            .Where(p => p.EmployeeId == employeeId).ToListAsync());
        Assert.Equal(RecordStates.Active, after.Single(p => p.Code == "SPECIALIST").RecordState);
        Assert.Equal(RecordStates.Deleted, after.Single(p => p.Code == "ASSISTANT").RecordState);
    }

    [Fact]
    public async Task Sync_soft_deletes_profiles_of_a_removed_employee()
    {
        var organizationId = Guid.NewGuid().ToString();
        var organization = GlobalAdminOrganizationApiTests.OrganizationBundle(organizationId);
        var ownerEmployeeId = organization.OwnerEmployee!.Id;
        var employeeId = Guid.NewGuid().ToString();
        var bundle = Employee(employeeId, "Працівник", null, "eh-profile-removed", Guid.NewGuid().ToString());
        bundle.Roles = new List<MisRoleRow> { new() { Id = Guid.NewGuid().ToString(), Caption = "Лікар", Code = "SPECIALIST", EhealthType = "SPECIALIST" } };

        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        var current = new CurrentEmployee();
        var author = Guid.NewGuid().ToString();
        current.Set(new OrgEmployee { Id = author, Caption = "Автор синхронізації" }, author, null);
        await new OrganizationImportService(db, current).UpsertAsync(organization);
        var service = new EmployeeImportService(db, _f.Directory, _f.Identity, current, scope.ServiceProvider.GetRequiredService<OrgDictionaryService>(),
            scope.ServiceProvider.GetRequiredService<MisRoleCatalog>(), new EmployeeProfileReader(db), NullLogger<EmployeeImportService>.Instance);

        await service.SyncAsync(organizationId, new[] { bundle }, ownerEmployeeId);
        await service.SyncAsync(organizationId, Array.Empty<MisEmployeeBundle>(), ownerEmployeeId);

        var stored = await db.RunAsTenantAsync(organizationId, () => db.EhdEmployeeProfiles.AsNoTracking()
            .Where(p => p.EmployeeId == employeeId).ToListAsync());
        Assert.Equal(RecordStates.Deleted, Assert.Single(stored).RecordState);
    }

    private static MisEmployeeBundle Employee(string employeeId, string caption, string? userId, string ehealthId, string phoneId)
    {
        var personId = Guid.NewGuid().ToString();
        var partyId = Guid.NewGuid().ToString();
        return new MisEmployeeBundle
        {
            Person = new MisCmnPersonRow { Id = personId, LastName = caption, Name = "Тест", Caption = caption, UserId = userId },
            Employee = new MisOrgEmployeeRow { Id = employeeId, PersonId = personId, Caption = caption },
            EhdEmployee = new MisEhdEmployeeRow { Id = Guid.NewGuid().ToString(), EmployeeId = employeeId, PartyId = partyId, EhealthId = ehealthId, EmployeeTypeCode = "SPECIALIST", Status = 1 },
            Party = new MisEhdPersonRow { Id = partyId, FirstName = "Тест", LastName = caption, Discriminator = "EhealthEmployeeParty" },
            Phones = new List<MisPhoneRow> { new() { Id = phoneId, Number = "+380501112233", EntityId = partyId } }
        };
    }
}
