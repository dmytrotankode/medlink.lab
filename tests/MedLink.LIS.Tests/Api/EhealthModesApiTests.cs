using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Ehealth;
using MedLink.LIS.Api.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class EhealthModesApiTests
{
    private const string Patient = "0b000000-0000-0000-0000-000000000006";
    private readonly LisApiFactory _f;
    public EhealthModesApiTests(LisApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static string S(JsonNode? n) => n!.GetValue<string>();

    private Task<string> NewReferralAsync(string number) => Db(async db =>
    {
        var r = new EheIncomingMedicalReferral
        {
            RefNumber = number, Caption = "Біохімічний аналіз крові", TenantId = _f.TenantId, PatientCardId = Patient,
            ServiceCatalogServiceId = await db.ServiceCatalog.Where(s => s.Code == "LAB-BIOCHEM").Select(s => s.Id).FirstAsync(),
            MedicalReferralCategoryId = await db.ReferralCategoryIdAsync(MedLinkDefaults.ReferralCategoryLaboratoryCode), StatusId = await db.EnumRecordIdAsync("MedicalReferralStatus", "active"),
            ProcessingStatusInEhealthId = await db.EnumRecordIdAsync("MedicalReferralProcessingStatusInEhealth", "new"), PriorityId = MedLinkEnums.EmptyGuid, ExpirationDate = DateTime.UtcNow.AddDays(30)
        };
        db.Referrals.Add(r);
        await db.SaveChangesAsync();
        return r.Id;
    });

    private async Task<T> Db<T>(Func<LisDbContext, Task<T>> f)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        using var tenantScope = TestTenantScope.Enter(db, _f.TenantId);
        return await f(db);
    }

    [Fact]
    public void Gateway_port_and_client_are_the_same_scoped_instance_and_ready_in_mock()
    {
        using var scope = _f.Services.CreateScope();
        var gw = scope.ServiceProvider.GetRequiredService<IEhealthGateway>();
        Assert.Same(gw, scope.ServiceProvider.GetRequiredService<IEhealthClient>());
        Assert.IsType<EhealthClient>(gw);
        var info = gw.Describe();
        Assert.Equal(("MOCK", true, true), (info.Provider, info.Ready, info.Simulated));
        Assert.Equal(EhealthModes.Mock, _f.Services.GetRequiredService<EhealthOptions>().EffectiveMode);
    }

    [Fact]
    public async Task Exchange_log_shows_the_mode_and_each_tenant_sees_only_its_own_calls_under_its_own_client_id()
    {
        var numberA = "T26A-" + Guid.NewGuid().ToString("N")[..8];
        var refId = await NewReferralAsync(numberA);
        var mock = _f.Services.GetRequiredService<EhealthMockState>();
        var lookup = await Json(await _f.As(DemoDataSeeder.Registrar).GetAsync($"/api/v1/lab/referrals/ehealth/lookup?number={numberA}&patientId={Patient}"));
        Assert.True(lookup["canUse"]!.GetValue<bool>());
        Assert.Equal(refId, mock.ServiceRequests[refId].Id);
        Assert.Contains($"GET /patients/service_requests | {EhealthClient.SimulatedLegalEntityId(_f.TenantId)} | {DemoDataSeeder.Registrar}", mock.Identities);

        var tenantB = await _f.CreateTenantAsync();
        var numberB = "T26B-" + Guid.NewGuid().ToString("N")[..8];
        using (var scope = _f.Services.CreateScope())
        using (scope.ServiceProvider.GetRequiredService<ITenantContext>().RunAs(tenantB.TenantId))
        {
            var client = scope.ServiceProvider.GetRequiredService<IEhealthClient>();
            Assert.Empty(await client.SearchServiceRequestsAsync(numberB));
            var shared = Assert.Single(await client.SearchServiceRequestsAsync(numberA, status: ""));
            Assert.Equal((refId, Patient), (shared.Id, shared.PatientId));
        }
        Assert.Contains($"GET /patients/service_requests | {EhealthClient.SimulatedLegalEntityId(tenantB.TenantId)} | system", mock.Identities);

        var logA = await Json(await _f.As(DemoDataSeeder.Doctor).GetAsync("/api/v1/lab/ehealth/exchange-log?take=1000"));
        Assert.Equal("MOCK", S(logA["mode"]));
        var itemsA = logA["items"]!.AsArray();
        var entryA = itemsA.First(l => S(l!["url"]).Contains(numberA))!;
        Assert.Equal(($"/patients/service_requests?requisition={numberA}&page=1&page_size=50", "GET", "MOCK", 200), (S(entryA["url"]), S(entryA["method"]), S(entryA["mode"]), entryA["statusCode"]!.GetValue<int>()));
        Assert.DoesNotContain(itemsA, l => S(l!["url"]).Contains(numberB));

        var logB = await Json(await (await _f.AsAsync(tenantB)).GetAsync("/api/v1/lab/ehealth/exchange-log?take=1000"));
        var itemsB = logB["items"]!.AsArray();
        Assert.Equal(2, itemsB.Count);
        Assert.Contains(itemsB, l => S(l!["url"]) == $"/patients/service_requests?requisition={numberB}&status=active&page=1&page_size=50");
        Assert.Contains(itemsB, l => S(l!["url"]) == $"/patients/service_requests?requisition={numberA}&page=1&page_size=50");
        Assert.Single(itemsA, l => S(l!["url"]).Contains(numberA));
    }
}
