using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services.Ehealth;
using Microsoft.Extensions.DependencyInjection;
using static MedLink.LIS.Tests.Api.EhealthKit;

namespace MedLink.LIS.Tests.Api;

public class EhealthReplayApiTests : IClassFixture<EhealthReplayApiFactory>
{
    private readonly EhealthReplayApiFactory _f;
    public EhealthReplayApiTests(EhealthReplayApiFactory f) => _f = f;

    private List<string> Calls() => _f.Services.GetRequiredService<EhealthReplayState>().CallLog().ToList();

    [Fact]
    public async Task Replay_full_cycle_then_rejected_job_and_new_package()
    {
        Assert.Equal("REPLAY", _f.Services.GetRequiredService<EhealthOptions>().ModeName);
        var doc = _f.As(DemoDataSeeder.Doctor);
        var reg = _f.As(DemoDataSeeder.Registrar);
        var found = await Json(await reg.GetAsync($"/api/v1/lab/referrals/ehealth/lookup?number=AX654654T&patientId={Patient}"));
        Assert.Equal(("ESOZ", true), (S(found["source"]), found["canUse"]!.GetValue<bool>()));
        Assert.Equal(System.Net.HttpStatusCode.NotFound, (await reg.GetAsync("/api/v1/lab/referrals/ehealth/lookup?number=NOT-FOUND")).StatusCode);
        Assert.True((int)(await reg.GetAsync("/api/v1/lab/referrals/ehealth/lookup?number=BAD")).StatusCode >= 400);
        Assert.Equal("REPLAY", S((await Json(await doc.GetAsync("/api/v1/lab/ehealth/exchange-log?take=50")))["mode"]));

        var cert = await LoginAsync(doc);
        var order1 = await _f.ReleasedOrderAsync(new { ehealthReferralNumber = "AX654654T" });
        await _f.SignAndSubmitAsync(doc, order1, cert);
        await _f.Pump();
        Assert.Equal("COMPLETED", S((await Json(await doc.GetAsync($"/api/v1/lab/orders/{order1}/ehealth/status")))["status"]));
        var calls = Calls();
        var iPost = calls.FindIndex(x => x.StartsWith($"POST /patients/{Patient}/diagnostic_report_package"));
        var iJob1 = calls.FindIndex(x => x == "GET /jobs/NBXk9EyErUZv1RhXgyvgg");
        var iDone = calls.FindIndex(x => x == "PATCH /patients/service_requests/90a9e15b-b71b-4caf-8f2e-ff247e8a5600/actions/complete");
        var iJob2 = calls.FindIndex(x => x == "GET /jobs/Ck3wPZ8hQTq6RjS2mNvXa1");
        Assert.True(iPost >= 0 && iJob1 > iPost && iDone > iJob1 && iJob2 > iDone, string.Join(" | ", calls));
        Assert.Equal(2, calls.Count(x => x == "GET /jobs/NBXk9EyErUZv1RhXgyvgg"));

        var order2 = await _f.ReleasedOrderAsync(new { ehealthReferralNumber = "AX654655T" });
        await _f.SignAndSubmitAsync(doc, order2, cert);
        await _f.Pump();
        var st = await Json(await doc.GetAsync($"/api/v1/lab/orders/{order2}/ehealth/status"));
        Assert.Equal("REJECTED", S(st["status"]));
        var task = st["outbox"]![0]!;
        Assert.Equal(("FAILED", true), (S(task["status"]), task["canRetry"]!.GetValue<bool>()));
        Assert.Contains("Issued date must be in the past", S(task["lastError"]));
        Assert.DoesNotContain(Calls(), x => x.EndsWith("/service_requests/5b3f1c7e-0d84-4f0e-9a52-1c2d9d6f7a10/actions/complete"));

        await _f.SignAndSubmitAsync(doc, order2, cert);
        await _f.Pump();
        Assert.Equal("COMPLETED", S((await Json(await doc.GetAsync($"/api/v1/lab/orders/{order2}/ehealth/status")))["status"]));
        Assert.Contains("GET /jobs/Fq3rYt8LmZp2VxA6Hc1Wd", Calls());
        Assert.Contains("GET /jobs/Pk7sBn4TgQe9JuR5Mz0Lw", Calls());
        Assert.Contains("PATCH /patients/service_requests/5b3f1c7e-0d84-4f0e-9a52-1c2d9d6f7a10/actions/complete", Calls());
        Assert.All(_f.Services.GetRequiredService<EhealthReplayState>().Identities, x => Assert.Contains($"| {EhealthClient.SimulatedLegalEntityId(_f.TenantId)} |", x));
    }
}
