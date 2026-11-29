using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Services.Ehealth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class EhealthCatalogSchemaTests
{
    private readonly LisApiFactory _f;
    public EhealthCatalogSchemaTests(LisApiFactory f) => _f = f;

    [Fact]
    public async Task Active_speciality_is_saved_and_an_employee_is_visible_only_in_its_organization()
    {
        var tenant = await _f.CreateTenantAsync();
        var other = await _f.CreateTenantAsync();
        var specialityId = Guid.NewGuid().ToString();
        var rowId = Guid.NewGuid().ToString();

        using (var scope = _f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            await db.RunAsTenantAsync(tenant.TenantId, async () =>
            {
                db.Specialities.Add(new CdnSpeciality { Id = specialityId, Caption = "Тестова спеціальність", RecordState = RecordStates.Active });
                db.EhdEmployees.Add(new EhdEmployee
                {
                    Id = rowId, EmployeeId = tenant.EmployeeId, OrganizationId = tenant.TenantId, PartyId = Guid.NewGuid().ToString(),
                    EmployeeTypeCode = "SPECIALIST", Status = (int)EhealthEmployeeStatus.APPROVED, RecordState = RecordStates.Active
                });
                await db.SaveChangesAsync();
            });
        }

        using var read = _f.Services.CreateScope();
        var database = read.ServiceProvider.GetRequiredService<LisDbContext>();
        var speciality = await database.RunAsTenantAsync(other.TenantId, () => database.Specialities.AsNoTracking().SingleAsync(s => s.Id == specialityId));
        Assert.Equal(RecordStates.Active, speciality.RecordState);
        Assert.False(await database.RunAsTenantAsync(other.TenantId, () => database.EhdEmployees.AsNoTracking().AnyAsync(e => e.Id == rowId)));
        Assert.True(await database.RunAsTenantAsync(tenant.TenantId, () => database.EhdEmployees.AsNoTracking().AnyAsync(e => e.Id == rowId && e.OrganizationId == tenant.TenantId)));
    }
}
