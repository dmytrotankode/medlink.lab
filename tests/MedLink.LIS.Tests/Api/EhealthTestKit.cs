using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Ehealth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

public sealed class EhealthReplayApiFactory : LisApiFactory
{
    protected override IEnumerable<KeyValuePair<string, string?>> ExtraSettings => new Dictionary<string, string?> { ["Ehealth:Mode"] = "Replay", ["Ehealth:Outbox:BackoffJitter"] = "0" };
}

public sealed class FixedEhealthIdentity : IEhealthTenantIdentity
{
    private readonly string? _clientId, _legalEntityId;
    public FixedEhealthIdentity(string? clientId, string? legalEntityId = null) { _clientId = clientId; _legalEntityId = legalEntityId; }
    public string? ClientId(string? tenantId) => _clientId ?? _legalEntityId;
    public string? LegalEntityId(string? tenantId) => _legalEntityId;
}

public static class EhealthKit
{
    public const string Patient = "0b000000-0000-0000-0000-000000000006";

    public static EhealthMockState Mock(this LisApiFactory f) => f.Services.GetRequiredService<EhealthMockState>();

    public static string S(JsonNode? n) => n!.GetValue<string>();

    public static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    public static async Task<JsonNode> Problem(HttpResponseMessage r, int expected)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True((int)r.StatusCode == expected, $"Очікувано {expected}, отримано {(int)r.StatusCode} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    public static async Task<T> Db<T>(this LisApiFactory f, Func<LisDbContext, Task<T>> fn, string? tenantId = null)
    {
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        return await db.RunAsTenantAsync(tenantId ?? f.TenantId, () => fn(db));
    }

    public static async Task<int> Pump(this LisApiFactory f, string? tenantId = null, int maxRounds = 30)
    {
        var engine = f.Services.GetRequiredService<EhealthOutboxEngine>();
        var t = DateTime.UtcNow;
        var worked = 0;
        for (var i = 0; i < maxRounds; i++)
        {
            t = t.AddMinutes(10);
            if (await engine.RunDueAsync(t, default, tenantId ?? f.TenantId) > 0) worked++;
            if (!await f.Db(db => db.EhealthOutbox.AnyAsync(x => x.Status == EhealthOutboxStatuses.New || x.Status == EhealthOutboxStatuses.WaitingJob), tenantId)) break;
        }
        return worked;
    }

    public static async Task<JsonNode> LoginAsync(HttpClient doc)
    {
        var link = await Json(await doc.PostAsync("/api/v1/lab/ehealth/session/link", null));
        var s = await Json(await doc.PostAsJsonAsync("/api/v1/lab/ehealth/session/callback", new { code = S(link["code"]) }));
        Assert.Equal("L2", S(s["level"]));
        return s["testCertificate"]!;
    }

    public static async Task<string> NewMirrorReferralAsync(this LisApiFactory f, string number, string? ehealthId = null)
        => await f.Db(async db =>
        {
            var r = new EheIncomingMedicalReferral
            {
                RefNumber = number, Caption = "Біохімічний аналіз крові", TenantId = f.TenantId, PatientCardId = Patient, EhealthId = ehealthId,
                ServiceCatalogServiceId = await db.ServiceCatalog.Where(s => s.Code == "LAB-BIOCHEM").Select(s => s.Id).FirstAsync(),
                MedicalReferralCategoryId = await db.ReferralCategoryIdAsync(MedLinkDefaults.ReferralCategoryLaboratoryCode), StatusId = await db.EnumRecordIdAsync("MedicalReferralStatus", "active"),
                ProcessingStatusInEhealthId = await db.EnumRecordIdAsync("MedicalReferralProcessingStatusInEhealth", "new"), PriorityId = MedLinkEnums.EmptyGuid, ExpirationDate = DateTime.UtcNow.AddDays(30)
            };
            db.Referrals.Add(r);
            await db.SaveChangesAsync();
            return r.Id;
        });

    public static async Task<string> ReleasedOrderAsync(this LisApiFactory f, object referral, string testId = "GLU")
    {
        var reg = f.As(DemoDataSeeder.Registrar); var tech = f.As(DemoDataSeeder.Technician); var doctor = f.As(DemoDataSeeder.Doctor);
        var body = JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(referral))!.AsObject();
        body["patientId"] = Patient; body["testIds"] = new JsonArray(testId);
        var o = await Json(await reg.PostAsJsonAsync("/api/v1/lab/orders", body));
        var orderId = S(o["id"]);
        var barcode = S(o["samples"]![0]!["barcode"]);
        await Json(await tech.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/collect", new { volumeMl = 4.0 }));
        await Json(await tech.PostAsJsonAsync($"/api/v1/lab/samples/{barcode}/receive", new { }));
        var tid = S(o["tests"]![0]!["id"]);
        var row = await Json(await tech.PutAsJsonAsync($"/api/v1/lab/results/{tid}", new { numericValue = 5.0 }));
        if (S(row["status"]) != "AUTO_VERIFIED") await Json(await doctor.PostAsJsonAsync($"/api/v1/lab/results/{tid}/verify", new { }));
        await Json(await doctor.PostAsJsonAsync($"/api/v1/lab/orders/{orderId}/release", new { }));
        return orderId;
    }

    public static async Task<JsonNode> SignAndSubmitAsync(this LisApiFactory f, HttpClient doc, string orderId, JsonNode cert)
    {
        await Json(await doc.PostAsync($"/api/v1/lab/orders/{orderId}/ehealth/prepare", null));
        var signed = await Json(await f.As(DemoDataSeeder.Admin).PostAsJsonAsync($"/api/v1/lab/orders/{orderId}/ehealth/mock-sign", new { kind = "submit" }));
        return await Json(await doc.PostAsJsonAsync($"/api/v1/lab/orders/{orderId}/ehealth/submit", new { signedData = S(signed["signedData"]), signer = cert }));
    }
}
