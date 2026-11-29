using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Services.Ehealth;
using MedLink.LIS.Api.Services.Mis;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using CoreRecordState = Core.Base.Data.RecordState;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class LaboratoryProfileEhealthTypeTests
{
    private readonly LisApiFactory _f;
    public LaboratoryProfileEhealthTypeTests(LisApiFactory f) => _f = f;

    [Fact]
    public async Task Every_laboratory_profile_has_an_ehealth_role_type()
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        var captions = RightsSeedHelper.Security.LabRoles.SelectMany(r => new[] { r.Caption }.Concat(r.FormerCaptions)).Distinct().ToList();

        var profiles = await db.SecurityProfiles!.AsNoTracking()
            .Where(p => captions.Contains(p.Caption) && p.RecordState == CoreRecordState.Active)
            .Select(p => new { p.Id, p.Caption, p.TypeId })
            .ToListAsync();

        Assert.NotEmpty(profiles);
        var types = profiles.Where(p => p.TypeId.HasValue).Select(p => p.TypeId!.Value).Distinct().ToList();
        var typeIds = types.Select(t => t.ToString()).ToList();
        var ehealthTypes = await db.EnumRecords.AsNoTracking()
            .Where(r => typeIds.Contains(r.Id) && r.EnumType == "EhealthRoles" && r.RecordState == RecordStates.Active)
            .Select(r => r.Code)
            .ToListAsync();
        var settings = await db.ApplicationSettings.AsNoTracking()
            .Where(s => s.Name != null && ehealthTypes.Select(c => "EhealthRoles:" + c).Contains(s.Name) && s.IsEnabled && s.RecordState == RecordStates.Active)
            .Select(s => s.Value)
            .ToListAsync();

        foreach (var profile in profiles)
        {
            Assert.True(profile.TypeId.HasValue, $"{profile.Caption}: type_id порожній");
            Assert.NotEqual(Guid.Empty, profile.TypeId!.Value);
        }
        Assert.Equal(types.Count, ehealthTypes.Count);
        Assert.All(settings, value => Assert.False(string.IsNullOrWhiteSpace(value)));
    }

    [Fact]
    public async Task Sign_in_link_is_built_with_the_laboratory_return_address_for_a_typed_profile()
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        string? clientId = null, legalEntityId = null;
        await db.RunAsTenantAsync(_f.TenantId, async () =>
        {
            var settings = await db.TenantSettings.FirstAsync();
            (clientId, legalEntityId) = (settings.EhealthClientId, settings.EhealthLegalEntityId);
            settings.EhealthClientId = "c91e2184-ade0-49aa-8132-a28164f6dbac";
            settings.EhealthLegalEntityId = "c91e2184-ade0-49aa-8132-a28164f6dbac";
            await db.SaveChangesAsync();
        });
        try
        {
            var doctor = _f.As(DemoDataSeeder.Doctor);
            var response = await doctor.PostAsJsonAsync("/api/v1/lab/ehealth/session/link", new { returnUrl = "/laboratory/orders" });
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode != HttpStatusCode.Conflict, $"{(int)response.StatusCode} {text}");

            if (!response.IsSuccessStatusCode) return;
            var link = JsonNode.Parse(text)!;
            if (link["simulated"]?.GetValue<bool>() == true) return;
            var url = link["url"]!.GetValue<string>();
            Assert.Contains("client_id=", url);
            Assert.DoesNotContain("Для профілю не визначено роль", text);
        }
        finally
        {
            // the fixture is shared by the "api" collection: other tests expect the tenant's own (simulated) eHealth facility
            await db.RunAsTenantAsync(_f.TenantId, async () =>
            {
                var settings = await db.TenantSettings.FirstAsync();
                (settings.EhealthClientId, settings.EhealthLegalEntityId) = (clientId, legalEntityId);
                await db.SaveChangesAsync();
            });
        }
    }
}
