using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services.Ehealth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class EhealthSessionApiTests
{
    private const string Patient = "0b000000-0000-0000-0000-000000000006";
    private readonly LisApiFactory _f;
    public EhealthSessionApiTests(LisApiFactory f) => _f = f;

    private EhealthMockState Mock => _f.Services.GetRequiredService<EhealthMockState>();

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task<JsonNode> Problem(HttpResponseMessage r, HttpStatusCode expected)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == expected, $"Очікувано {(int)expected}, отримано {(int)r.StatusCode} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static string S(JsonNode? n) => n!.GetValue<string>();

    [Fact]
    public async Task Status_after_sign_in_shows_signed_in_and_logout_ends_the_session_per_tenant_and_user()
    {
        var doctor = _f.As(DemoDataSeeder.Doctor);
        var key = EhealthMockState.SessionKey(EhealthClient.SimulatedLegalEntityId(_f.TenantId), LisApiFactory.IdentityFor(DemoDataSeeder.Doctor));
        Mock.Sessions.TryRemove(key, out _);
        var before = await Json(await doctor.GetAsync("/api/v1/lab/ehealth/session"));
        Assert.Equal(("MOCK", true, "L0", "none", "ЄСОЗ: не підключено", true), (S(before["mode"]), before["simulated"]!.GetValue<bool>(), S(before["level"]), S(before["state"]), S(before["label"]), before["loginAvailable"]!.GetValue<bool>()));
        Assert.Equal(10, S(before["testCertificate"]!["drfo"]).Length);

        var link = await Json(await doctor.PostAsync("/api/v1/lab/ehealth/session/link", null));
        Assert.True(link["simulated"]!.GetValue<bool>());
        Assert.StartsWith("mock-", S(link["code"]));
        Assert.Equal("ehealth-invalid-code", S((await Problem(await doctor.PostAsJsonAsync("/api/v1/lab/ehealth/session/callback", new { code = "expired-code" }), (HttpStatusCode)422))["code"]));
        await Problem(await doctor.PostAsJsonAsync("/api/v1/lab/ehealth/session/callback", new { code = "" }), HttpStatusCode.BadRequest);

        var after = await Json(await doctor.PostAsJsonAsync("/api/v1/lab/ehealth/session/callback", new { code = S(link["code"]) }));
        Assert.Equal(("L2", "active", "ЄСОЗ: сесія активна"), (S(after["level"]), S(after["state"]), S(after["label"])));
        Assert.True(Mock.Sessions.ContainsKey(key));
        Assert.Equal("active", S((await Json(await doctor.GetAsync("/api/v1/lab/ehealth/session")))["state"]));
        Assert.Equal("active", S((await Json(await doctor.PostAsync("/api/v1/lab/ehealth/session/refresh", null)))["state"]));
        var log = (await Json(await doctor.GetAsync("/api/v1/lab/ehealth/exchange-log?take=200")))["items"]!.AsArray();
        Assert.Contains(log, l => S(l!["url"]) == "auth (обмін коду авторизації через проксі)");
        Assert.Contains(log, l => S(l!["url"]) == "/auth" && S(l["method"]) == "POST" && !S(l["requestJson"]).Contains(S(link["code"])));
        var audit = await Db(db => db.AuditLog.AsNoTracking().Where(a => a.EntityId == DemoDataSeeder.Doctor && (a.Action == "EHEALTH_LOGIN" || a.Action == "EHEALTH_LOGOUT")).Select(a => a.Action).ToListAsync());
        Assert.Contains("EHEALTH_LOGIN", audit);

        var tenantB = await _f.CreateTenantAsync();
        var b = await _f.AsAsync(tenantB);
        Assert.Equal("none", S((await Json(await b.GetAsync("/api/v1/lab/ehealth/session")))["state"]));
        var linkB = await Json(await b.PostAsync("/api/v1/lab/ehealth/session/link", null));
        Assert.Equal("active", S((await Json(await b.PostAsJsonAsync("/api/v1/lab/ehealth/session/callback", new { code = S(linkB["code"]) })))["state"]));
        Assert.True(Mock.Sessions.ContainsKey(EhealthMockState.SessionKey(EhealthClient.SimulatedLegalEntityId(tenantB.TenantId), tenantB.IdentityUserId)));
        Assert.DoesNotContain((await Json(await b.GetAsync("/api/v1/lab/ehealth/exchange-log?take=200")))["items"]!.AsArray(), l => S(l!["url"]).Contains(DemoDataSeeder.Doctor));

        Assert.Equal(HttpStatusCode.NoContent, (await doctor.DeleteAsync("/api/v1/lab/ehealth/session")).StatusCode);
        Assert.Equal("none", S((await Json(await doctor.GetAsync("/api/v1/lab/ehealth/session")))["state"]));
        Assert.Equal("ehealth-auth-required", S((await Problem(await doctor.PostAsync("/api/v1/lab/ehealth/session/refresh", null), HttpStatusCode.Unauthorized))["code"]));
        Assert.Contains("EHEALTH_LOGOUT", await Db(db => db.AuditLog.AsNoTracking().Where(a => a.EntityId == DemoDataSeeder.Doctor && a.Action == "EHEALTH_LOGOUT").Select(a => a.Action).ToListAsync()));
        Assert.Equal("active", S((await Json(await b.GetAsync("/api/v1/lab/ehealth/session")))["state"]));
    }

    [Fact]
    public async Task Session_operations_need_their_rights()
    {
        var tech = _f.As(DemoDataSeeder.Technician);
        var logisticsMan = _f.As(DemoDataSeeder.Courier);
        foreach (var c in new[] { tech, logisticsMan })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/lab/ehealth/session")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsync("/api/v1/lab/ehealth/session/link", null)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync("/api/v1/lab/ehealth/session/callback", new { code = "mock-1" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsync("/api/v1/lab/ehealth/session/refresh", null)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await c.DeleteAsync("/api/v1/lab/ehealth/session")).StatusCode);
        }
        var admin = _f.As(DemoDataSeeder.Admin);
        Assert.Equal("MOCK", S((await Json(await admin.GetAsync("/api/v1/lab/ehealth/session")))["mode"]));
        Assert.Equal("MOCK", S((await Json(await _f.As(DemoDataSeeder.Registrar).GetAsync("/api/v1/lab/ehealth/session")))["mode"]));
    }

    [Fact]
    public async Task Find_by_patient_tax_number_id_and_requisition_masks_the_tax_number_and_audits_the_search()
    {
        var number = "I-" + Guid.NewGuid().ToString("N")[..8];
        var sr = Mock.For(_f.TenantId).Register(number, Patient, "LAB-BIOCHEM", lastName: "Тестенко");
        sr.PatientIpn = "2900000" + Random.Shared.Next(100, 999);
        var searcher = _f.As(DemoDataSeeder.Technician);
        var res = await Json(await searcher.PostAsJsonAsync("/api/v1/lab/ehealth/service-requests/find", new { patientIpn = sr.PatientIpn }));
        Assert.Equal(("ipn", "MOCK"), (S(res["by"]), S(res["mode"])));
        var item = res["items"]!.AsArray().Single(x => S(x!["id"]) == sr.Id)!;
        Assert.Equal(("Тестенко", number, Patient), (S(item["identity"]!["lastName"]), S(item["requisition"]), S(item["patientId"])));
        Assert.Equal("id", S((await Json(await searcher.PostAsJsonAsync("/api/v1/lab/ehealth/service-requests/find", new { serviceRequestId = sr.Id })))["by"]));
        var byNumber = await Json(await searcher.PostAsJsonAsync("/api/v1/lab/ehealth/service-requests/find", new { requisition = number }));
        Assert.Equal(sr.Id, S(Assert.Single(byNumber["items"]!.AsArray())!["id"]));

        Assert.Equal("ehealth-lookup-invalid", S((await Problem(await searcher.PostAsJsonAsync("/api/v1/lab/ehealth/service-requests/find", new { patientIpn = "123" }), HttpStatusCode.BadRequest))["code"]));
        await Problem(await searcher.PostAsJsonAsync("/api/v1/lab/ehealth/service-requests/find", new { }), HttpStatusCode.BadRequest);

        var logs = await Db(db => db.EhealthExchangeLog.AsNoTracking().Where(x => x.Url.Contains("search_by_person")).ToListAsync());
        Assert.NotEmpty(logs);
        Assert.All(logs, l => { Assert.DoesNotContain(sr.PatientIpn, l.RequestJson ?? ""); Assert.DoesNotContain(sr.PatientIpn, l.Url); });
        var audit = await Db(db => db.AuditLog.AsNoTracking().Where(a => a.Action == "EHEALTH_REFERRAL_SEARCH_BY_IPN" && a.EntityId == DemoDataSeeder.Technician).ToListAsync());
        Assert.NotEmpty(audit);
        Assert.All(audit, a => Assert.DoesNotContain(sr.PatientIpn, (a.AfterJson ?? "") + (a.BeforeJson ?? "")));

        var tenantB = await _f.CreateTenantAsync();
        var b = await _f.AsAsync(tenantB);
        await Json(await b.PostAsJsonAsync("/api/v1/lab/ehealth/service-requests/find", new { requisition = number }));
        Assert.Single(await Db(db => db.EhealthExchangeLog.AsNoTracking().Where(x => x.Url.Contains(number)).ToListAsync()));
    }

    private async Task<T> Db<T>(Func<LisDbContext, Task<T>> f)
    {
        using var scope = _f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        using var tenantScope = TestTenantScope.Enter(db, _f.TenantId);
        return await f(db);
    }
}
