using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Mis;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

[Collection("global-admin")]
public class OrganizationImportTests
{
    private readonly GlobalAdminApiFactory _f;
    public OrganizationImportTests(GlobalAdminApiFactory f) => _f = f;

    [Fact]
    public async Task Second_call_updates_the_name_and_a_missing_department_returns()
    {
        var organizationId = Guid.NewGuid().ToString();
        var departments = new[] { Guid.NewGuid().ToString(), Guid.NewGuid().ToString(), Guid.NewGuid().ToString() };
        var typeId = Guid.NewGuid().ToString();
        var ownerId = Guid.NewGuid().ToString();
        var personId = Guid.NewGuid().ToString();
        var employeeId = Guid.NewGuid().ToString();
        var partyId = Guid.NewGuid().ToString();
        var ehdEmployeeId = Guid.NewGuid().ToString();
        var author = Guid.NewGuid().ToString();
        var bundle = Bundle(organizationId, departments, typeId, ownerId, personId, employeeId, partyId, ehdEmployeeId);
        var removed = bundle.Departments[2];

        using (var scope = _f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            var current = new CurrentEmployee();
            current.Set(new OrgEmployee { Id = author, Caption = "Автор імпорту" }, author, null);
            var service = new OrganizationImportService(db, current);
            var created = await service.UpsertAsync(bundle);
            Assert.Equal(organizationId, created.OrganizationId);
            Assert.Equal(3, created.DepartmentCount);
            Assert.Equal(ownerId, created.OwnerId);

            bundle.Organization.Caption = "Оновлена клініка";
            bundle.Departments[0].Code = "D1";
            bundle.Departments.RemoveAt(2);
            var other = Guid.NewGuid().ToString();
            var again = new CurrentEmployee();
            again.Set(new OrgEmployee { Id = other, Caption = "Інший автор" }, other, null);
            await new OrganizationImportService(db, again).UpsertAsync(bundle);
        }

        using var read = _f.Services.CreateScope();
        var database = read.ServiceProvider.GetRequiredService<LisDbContext>();
        var storedDepartments = await database.RunAsTenantAsync(organizationId, () => database.MisDepartments.AsNoTracking().Where(d => d.OrganizationId == organizationId).Select(d => d.Id).ToListAsync());
        Assert.Equal(3, storedDepartments.Count);
        Assert.All(departments, id => Assert.Contains(id, storedDepartments));
        var tenant = await database.RunAsTenantAsync(organizationId, () => database.Tenants.AsNoTracking().SingleAsync(t => t.Id == organizationId));
        Assert.Equal(organizationId, tenant.Id);
        Assert.Equal(TenantTypes.Laboratory, tenant.Type);
        var owner = await database.RunAsTenantAsync(organizationId, () => database.EhdPersons.AsNoTracking().SingleAsync(p => p.Id == ownerId));
        Assert.Equal(organizationId, owner.OrganizationId);
        var employee = await database.RunAsTenantAsync(organizationId, () => database.Employees.AsNoTracking().SingleAsync(e => e.Id == employeeId));
        Assert.Equal(employeeId, employee.Id);
        Assert.Equal(organizationId, employee.TenantId);
        Assert.Equal(organizationId, employee.OrganizationId);
        var ehd = await database.RunAsTenantAsync(organizationId, () => database.EhdEmployees.AsNoTracking().SingleAsync(e => e.Id == ehdEmployeeId));
        Assert.Equal(employeeId, ehd.EmployeeId);
        Assert.Equal(partyId, ehd.PartyId);
        var settings = await database.RunAsTenantAsync(organizationId, () => database.TenantSettings.AsNoTracking().SingleAsync());
        Assert.Equal("client-id-1", settings.EhealthClientId);
        Assert.Equal("legal-1", settings.EhealthLegalEntityId);
        var type = await database.EnumRecords.AsNoTracking().SingleAsync(r => r.Id == typeId);
        Assert.Equal("ZX9", type.Code);
        var organization = await database.MisOrganizations.AsNoTracking().SingleAsync(o => o.Id == organizationId);
        Assert.Equal("Оновлена клініка", organization.Caption);
        Assert.Equal(author, organization.CreatedBy);
        Assert.Null(organization.ParentId);
        var divisionRows = await database.RunAsTenantAsync(organizationId, () => database.Divisions.AsNoTracking()
            .Where(d => departments.Contains(d.Id))
            .Select(d => new { d.Id, d.RecordState, d.IsActive, d.Code })
            .ToListAsync());
        Assert.Equal(3, divisionRows.Count);
        Assert.Equal(RecordStates.Active, divisionRows.Single(d => d.Id == departments[0]).RecordState);
        Assert.True(divisionRows.Single(d => d.Id == departments[0]).IsActive);
        Assert.Equal("D0", divisionRows.Single(d => d.Id == departments[0]).Code);
        Assert.Equal(RecordStates.Active, divisionRows.Single(d => d.Id == departments[1]).RecordState);
        Assert.Equal(RecordStates.Deleted, divisionRows.Single(d => d.Id == departments[2]).RecordState);
        Assert.False(divisionRows.Single(d => d.Id == departments[2]).IsActive);
        var departmentRows = await database.RunAsTenantAsync(organizationId, () => database.MisDepartments.AsNoTracking()
            .Where(d => d.OrganizationId == organizationId)
            .Select(d => new { d.Id, d.RecordState })
            .ToListAsync());
        Assert.Equal(RecordStates.Deleted, departmentRows.Single(d => d.Id == departments[2]).RecordState);
        Assert.Equal(RecordStates.Active, departmentRows.Single(d => d.Id == departments[0]).RecordState);
        Assert.Equal(RecordStates.Active, departmentRows.Single(d => d.Id == departments[1]).RecordState);
        var secretColumns = await database.Database.SqlQueryRaw<int>(
            "SELECT count(*)::int AS \"Value\" FROM information_schema.columns WHERE column_name = 'security_client_secret'").ToListAsync();
        Assert.Equal(0, secretColumns[0]);

        bundle.Departments.Add(removed);
        using (var scope = _f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            var current = new CurrentEmployee();
            current.Set(new OrgEmployee { Id = author, Caption = "Автор імпорту" }, author, null);
            await new OrganizationImportService(db, current).UpsertAsync(bundle);
        }
        using (var returned = _f.Services.CreateScope())
        {
            var db = returned.ServiceProvider.GetRequiredService<LisDbContext>();
            var back = await db.RunAsTenantAsync(organizationId, () => db.MisDepartments.AsNoTracking().SingleAsync(d => d.Id == departments[2]));
            Assert.Equal(RecordStates.Active, back.RecordState);
            var division = await db.RunAsTenantAsync(organizationId, () => db.Divisions.AsNoTracking().SingleAsync(d => d.Id == departments[2]));
            Assert.Equal(RecordStates.Active, division.RecordState);
            Assert.True(division.IsActive);
            Assert.Equal(departments[2], division.Id);
        }

        using (var scope = _f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            var keep = await db.MisOrganizations.AsNoTracking().Where(o => o.Id != organizationId && o.RecordState == RecordStates.Active).Select(o => o.Id).ToListAsync();
            var current = new CurrentEmployee();
            current.Set(new OrgEmployee { Id = author, Caption = "Автор імпорту" }, author, null);
            await new OrganizationImportService(db, current).DeactivateMissingAsync(keep);
        }
        using var after = _f.Services.CreateScope();
        var afterDb = after.ServiceProvider.GetRequiredService<LisDbContext>();
        var deactivated = await afterDb.MisOrganizations.AsNoTracking().SingleAsync(o => o.Id == organizationId);
        Assert.Equal(RecordStates.Deleted, deactivated.RecordState);
        Assert.NotNull(await afterDb.RunAsTenantAsync(organizationId, () => afterDb.Tenants.AsNoTracking().SingleOrDefaultAsync(t => t.Id == organizationId)));
    }

    private static MisOrganizationBundle Bundle(string organizationId, string[] departments, string typeId, string ownerId, string personId, string employeeId, string partyId, string ehdEmployeeId) => new()
    {
        Organization = new MisOrganizationRow { Id = organizationId, Caption = "Імпортована клініка", FullName = "Імпортована клініка повна", ParentId = Guid.NewGuid().ToString() },
        Departments = departments.Select((id, index) => new MisDepartmentRow
        {
            Id = id,
            Caption = "Підрозділ " + (index + 1),
            FullName = "Підрозділ повний " + (index + 1),
            Code = "D" + index,
            Location = "вул. Тестова " + index,
            OrganizationId = organizationId,
            DepartmentTypeId = index == 0 ? typeId : null,
            DepartmentType = index == 0 ? new MisEnumRow { Id = typeId, Caption = "Новий тип", Code = "ZX9", EnumType = "DepartmentType" } : null
        }).ToList(),
        EhealthOrganization = new MisEhealthOrganizationRow
        {
            Id = Guid.NewGuid().ToString(), OrganizationId = organizationId, OwnerId = ownerId, Edrpou = "55667788",
            EhealthId = "legal-1", SecurityClientId = "client-id-1", Status = 2
        },
        Owner = new MisEhdPersonRow { Id = ownerId, FirstName = "Марко", LastName = "Власник", OrganizationId = organizationId, Discriminator = "EhealthOrganizationOwner" },
        OwnerPerson = new MisCmnPersonRow { Id = personId, LastName = "Власник", Name = "Марко", Caption = "Власник Марко" },
        OwnerEmployee = new MisOrgEmployeeRow { Id = employeeId, PersonId = personId, Caption = "Власник Марко", DepartmentId = departments[0] },
        OwnerEhdEmployee = new MisEhdEmployeeRow
        {
            Id = ehdEmployeeId, EmployeeId = employeeId, PartyId = partyId, EmployeeTypeCode = "OWNER", EhealthId = "owner-ehealth",
            OrganizationId = organizationId, Status = 1
        },
        OwnerParty = new MisEhdPersonRow { Id = partyId, FirstName = "Марко", LastName = "Власник", OrganizationId = organizationId, Discriminator = "EhealthEmployeeParty" },
        Divisions = new List<MisDivisionRow>
        {
            new() { Id = Guid.NewGuid().ToString(), DepartmentId = departments[0], OrganizationId = organizationId, Discriminator = "EhealthDivision", Name = "Підрозділ 1" }
        }
    };
}
