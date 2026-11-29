using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class GlobalAdminSchemaTests
{
    private readonly LisApiFactory _f;
    public GlobalAdminSchemaTests(LisApiFactory f) => _f = f;

    [Fact]
    public async Task Organization_department_and_owner_are_saved_without_a_client_secret()
    {
        var organizationId = Guid.NewGuid().ToString();
        var departmentId = Guid.NewGuid().ToString();
        var ownerId = Guid.NewGuid().ToString();
        var profileId = Guid.NewGuid().ToString();

        using (var scope = _f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            Assert.DoesNotContain(db.Model.GetEntityTypes().SelectMany(type => type.GetProperties()), property =>
                property.Name.Contains("SecurityClientSecret", StringComparison.OrdinalIgnoreCase));
            await db.RunAsTenantAsync(organizationId, async () =>
            {
                db.MisOrganizations.Add(new OrgOrganization { Id = organizationId, Caption = "Клініка схеми", RecordState = RecordStates.Active });
                db.MisDepartments.Add(new OrgDepartment { Id = departmentId, OrganizationId = organizationId, Caption = "Лабораторія", FullName = "Лабораторія", RecordState = RecordStates.Active });
                db.EhdPersons.Add(new EhdPerson
                {
                    Id = ownerId, OrganizationId = organizationId, FirstName = "Олена", LastName = "Власник",
                    Discriminator = "EhealthOrganizationOwner", RecordState = RecordStates.Active
                });
                db.EhdOrganizations.Add(new EhdOrganization
                {
                    Id = profileId, OrganizationId = organizationId, OwnerId = ownerId, Edrpou = "99887766",
                    SecurityClientId = "client-only", Status = 2, RecordState = RecordStates.Active
                });
                await db.SaveChangesAsync();
            });
        }

        using var read = _f.Services.CreateScope();
        var database = read.ServiceProvider.GetRequiredService<LisDbContext>();
        var organization = await database.MisOrganizations.AsNoTracking().SingleAsync(o => o.Id == organizationId);
        Assert.Equal("Клініка схеми", organization.Caption);
        var department = await database.RunAsTenantAsync(organizationId, () => database.MisDepartments.AsNoTracking().SingleAsync(d => d.Id == departmentId));
        Assert.Equal(organizationId, department.OrganizationId);
        var profile = await database.RunAsTenantAsync(organizationId, () => database.EhdOrganizations.AsNoTracking().Include(o => o.Owner).SingleAsync(o => o.Id == profileId));
        Assert.Equal(ownerId, profile.OwnerId);
        Assert.Equal(ownerId, profile.Owner!.Id);
        Assert.Equal("client-only", profile.SecurityClientId);

        var secretColumns = await database.Database.SqlQueryRaw<int>(
            "SELECT count(*)::int AS \"Value\" FROM information_schema.columns WHERE column_name = 'security_client_secret'").ToListAsync();
        Assert.Equal(0, secretColumns[0]);

        var admin = await database.RunAsTenantAsync(_f.TenantId, () => database.Employees.AsNoTracking().SingleAsync(e => e.Id == DemoDataSeeder.Admin));
        Assert.False(string.IsNullOrEmpty(admin.OrganizationId));
        Assert.Equal(admin.TenantId, admin.OrganizationId);
    }
}
