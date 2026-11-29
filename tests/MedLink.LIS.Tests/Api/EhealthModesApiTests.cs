using System.Net.Http.Json;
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
        Assert.Equal(refId, mock.For(_f.TenantId).ServiceRequests[refId].Id);
        Assert.Contains($"GET /patients/service_requests | {EhealthClient.SimulatedLegalEntityId(_f.TenantId)} | {LisApiFactory.IdentityFor(DemoDataSeeder.Registrar)}", mock.Identities);

        var tenantB = await _f.CreateTenantAsync();
        var numberB = "T26B-" + Guid.NewGuid().ToString("N")[..8];
        using (var scope = _f.Services.CreateScope())
        using (scope.ServiceProvider.GetRequiredService<ITenantContext>().RunAs(tenantB.TenantId))
        {
            var client = scope.ServiceProvider.GetRequiredService<IEhealthClient>();
            Assert.Empty(await client.SearchServiceRequestsAsync(numberB));
            Assert.Empty(await client.SearchServiceRequestsAsync(numberA, status: ""));
        }
        Assert.False(mock.For(tenantB.TenantId).ServiceRequests.ContainsKey(refId));
        Assert.True(mock.For(_f.TenantId).ServiceRequests.ContainsKey(refId));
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

    [Fact]
    public async Task Each_tenant_holds_its_own_ehealth_identity_and_tenant_b_finds_nothing_of_tenant_a_in_the_double()
    {
        var numberA = "T26I-" + Guid.NewGuid().ToString("N")[..8];
        var refId = await NewReferralAsync(numberA);
        var mock = _f.Services.GetRequiredService<EhealthMockState>();
        Assert.True((await Json(await _f.As(DemoDataSeeder.Registrar).GetAsync($"/api/v1/lab/referrals/ehealth/lookup?number={numberA}&patientId={Patient}")))["canUse"]!.GetValue<bool>());

        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        var clientB = Guid.NewGuid().ToString();
        var legalB = Guid.NewGuid().ToString();
        var saved = await Json(await adminB.PutAsJsonAsync("/api/v1/lab/settings/lab", new { ehealthClientId = clientB, ehealthLegalEntityId = legalB }));
        Assert.Equal((clientB, legalB), (S(saved["ehealthClientId"]), S(saved["ehealthLegalEntityId"])));
        var readB = await Json(await adminB.GetAsync("/api/v1/lab/settings/lab"));
        Assert.Equal((clientB, legalB), (S(readB["ehealthClientId"]), S(readB["ehealthLegalEntityId"])));
        var readA = await Json(await _f.As(DemoDataSeeder.Admin).GetAsync("/api/v1/lab/settings/lab"));
        Assert.Null(readA["ehealthClientId"]);
        Assert.Null(readA["ehealthLegalEntityId"]);

        using (var scope = _f.Services.CreateScope())
        using (scope.ServiceProvider.GetRequiredService<ITenantContext>().RunAs(tenantB.TenantId))
        {
            var identity = scope.ServiceProvider.GetRequiredService<IEhealthTenantIdentity>();
            Assert.Equal((clientB, legalB), (identity.ClientId(tenantB.TenantId), identity.LegalEntityId(tenantB.TenantId)));
            Assert.NotEqual(clientB, identity.ClientId(_f.TenantId));
            var client = scope.ServiceProvider.GetRequiredService<IEhealthClient>();
            Assert.Empty(await client.SearchServiceRequestsAsync(numberA, status: ""));
        }
        Assert.Contains($"GET /patients/service_requests | {clientB} | system", mock.Identities);
        Assert.False(mock.For(tenantB.TenantId).ServiceRequests.ContainsKey(refId));
        Assert.Equal(numberA, mock.For(_f.TenantId).ServiceRequests[refId].Requisition);

        using (var scope = _f.Services.CreateScope())
        using (scope.ServiceProvider.GetRequiredService<ITenantContext>().RunAs(_f.TenantId))
            Assert.Equal(EhealthClient.SimulatedLegalEntityId(_f.TenantId), scope.ServiceProvider.GetRequiredService<IEhealthTenantIdentity>().ClientId(_f.TenantId));

        var cleared = await Json(await adminB.PutAsJsonAsync("/api/v1/lab/settings/lab", new { ehealthClientId = "", ehealthLegalEntityId = "" }));
        Assert.Null(cleared["ehealthClientId"]);
        Assert.Null(cleared["ehealthLegalEntityId"]);
    }
}
