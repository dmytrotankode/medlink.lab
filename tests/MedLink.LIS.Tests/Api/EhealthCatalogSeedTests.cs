using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class EhealthCatalogSeedTests
{
    private readonly LisApiFactory _f;
    public EhealthCatalogSeedTests(LisApiFactory f) => _f = f;

    [Fact]
    public async Task Roles_and_specialities_match_the_evomis_sql_and_a_second_seed_does_not_duplicate_rows()
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        var seed = scope.ServiceProvider.GetRequiredService<SeedService>();
        await db.RunAsTenantAsync(_f.TenantId, async () =>
        {
            var laborant = await db.Specialities.AsNoTracking().SingleAsync(s => s.Id == "e5739740-54a0-4cc5-acd8-2f709ada8912");
            Assert.Equal(("Лаборант", RecordStates.Active), (laborant.Caption, laborant.RecordState));

            var specialistId = DeterministicGuid.For("EhealthRoles:eHealth_Specialist");
            var specialist = await db.EnumRecords.AsNoTracking().SingleAsync(r => r.Id == specialistId && r.EnumType == "EhealthRoles");
            var specialistSetting = await db.ApplicationSettings.AsNoTracking().SingleAsync(s => s.Id == specialistId && s.Name == "EhealthRoles:eHealth_Specialist");
            Assert.Equal((2, "SPECIALIST", true), (specialist.ValueType, specialistSetting.Value, specialistSetting.IsEnabled));

            var doctorId = DeterministicGuid.For("EhealthRoles:eHealth_FamilyDoctor");
            var doctor = await db.EnumRecords.AsNoTracking().SingleAsync(r => r.Id == doctorId && r.Code == "eHealth_FamilyDoctor");
            var doctorSetting = await db.ApplicationSettings.AsNoTracking().SingleAsync(s => s.Id == doctorId);
            Assert.Equal((1, "DOCTOR"), (doctor.ValueType, doctorSetting.Value));

            var assistantPrimary = await db.EnumRecords.AsNoTracking().SingleAsync(r => r.Id == DeterministicGuid.For("EhealthRoles:eHealth_Assistant_PrimaryCare"));
            var medAdmin = await db.EnumRecords.AsNoTracking().SingleAsync(r => r.Id == DeterministicGuid.For("EhealthRoles:eHealth_MedAdmin"));
            var coordinator = await db.EnumRecords.AsNoTracking().SingleAsync(r => r.Id == DeterministicGuid.For("EhealthRoles:eHealth_MedCoordinator"));
            Assert.Equal((1, 1, 2), (assistantPrimary.ValueType, medAdmin.ValueType, coordinator.ValueType));

            var specialities = await db.Specialities.CountAsync();
            var roles = await db.EnumRecords.CountAsync(r => r.EnumType == "EhealthRoles");
            await seed.SeedEhealthCatalogAsync();
            Assert.Equal(specialities, await db.Specialities.CountAsync());
            Assert.Equal(roles, await db.EnumRecords.CountAsync(r => r.EnumType == "EhealthRoles"));
            Assert.Equal(1, await db.Specialities.CountAsync(s => s.Id == laborant.Id));
            Assert.Equal(1, await db.ApplicationSettings.CountAsync(s => s.Id == specialistId));
        });
    }
}
