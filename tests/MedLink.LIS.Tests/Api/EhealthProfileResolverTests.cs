using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Ehealth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SecurityProfile = Core.Security.Models.Profile;
using SecurityUserProfile = Core.Security.Models.UserProfile;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class EhealthProfileResolverTests
{
    private readonly LisApiFactory _f;
    public EhealthProfileResolverTests(LisApiFactory f) => _f = f;

    [Fact]
    public async Task Specialist_profile_returns_the_role_and_speciality_only_inside_its_organization()
    {
        var tenant = await _f.CreateTenantAsync();
        var other = await _f.CreateTenantAsync();
        var profileId = Guid.NewGuid();
        var typeId = Guid.Parse(DeterministicGuid.For("EhealthRoles:eHealth_Specialist"));
        var rowId = Guid.NewGuid().ToString();
        var ehealthEmployeeId = Guid.NewGuid().ToString();

        using (var scope = _f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            await db.RunAsTenantAsync(tenant.TenantId, async () =>
            {
                db.SecurityProfiles!.Add(new SecurityProfile { Id = profileId, Caption = "Спеціаліст ЄСОЗ", IsActive = true, TypeId = typeId });
                db.UserProfiles!.Add(new SecurityUserProfile { Id = Guid.NewGuid(), UserId = Guid.Parse(tenant.EmployeeId), ProfileId = profileId });
                db.EhdEmployees.Add(new EhdEmployee
                {
                    Id = rowId, EmployeeId = tenant.EmployeeId, OrganizationId = tenant.TenantId, PartyId = Guid.NewGuid().ToString(),
                    EmployeeTypeCode = "SPECIALIST", EhealthId = ehealthEmployeeId, Status = (int)EhealthEmployeeStatus.APPROVED,
                    RecordState = RecordStates.Active
                });
                db.EhdSpecialities.Add(new EhdSpeciality
                {
                    EntityId = rowId, OrganizationId = tenant.TenantId, SpecialityCode = "BIOLOGY", SpecialityOfficio = true, RecordState = RecordStates.Active
                });
                await db.SaveChangesAsync();
            });
        }

        using var read = _f.Services.CreateScope();
        var database = read.ServiceProvider.GetRequiredService<LisDbContext>();
        var resolver = read.ServiceProvider.GetRequiredService<LaboratoryEhealthProfileResolver>();
        var own = await database.RunAsTenantAsync(tenant.TenantId, () => resolver.ResolveAsync(tenant.EmployeeId, profileId, typeId));
        Assert.Equal("SPECIALIST", own.RoleName);
        Assert.Equal("OUTPATIENT", own.OwnerType);
        Assert.Equal("BIOLOGY", own.SpecialityCode);
        Assert.Equal(Guid.Parse(ehealthEmployeeId), own.EhealthEmployeeId);
        Assert.False(own.IsReorganized);

        var foreign = await database.RunAsTenantAsync(other.TenantId, () => resolver.ResolveAsync(tenant.EmployeeId, profileId, typeId));
        Assert.Null(foreign.EhealthEmployeeId);
        Assert.Null(foreign.SpecialityCode);
        Assert.False(await database.RunAsTenantAsync(other.TenantId, () => database.EhdEmployees.AsNoTracking().AnyAsync(e => e.Id == rowId)));

        var labType = await database.SecurityProfiles!.AsNoTracking().Where(p => p.Id == tenant.ProfileId).Select(p => p.TypeId).SingleAsync();
        var plain = await database.RunAsTenantAsync(tenant.TenantId, () => resolver.ResolveAsync(tenant.EmployeeId, tenant.ProfileId, labType));
        Assert.False(string.IsNullOrWhiteSpace(plain.RoleName));
    }
}
