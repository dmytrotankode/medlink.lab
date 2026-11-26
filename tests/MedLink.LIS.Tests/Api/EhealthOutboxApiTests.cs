using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Ehealth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static MedLink.LIS.Tests.Api.EhealthKit;

namespace MedLink.LIS.Tests.Api;

[Collection("api")]
public class EhealthOutboxApiTests
{
    private readonly LisApiFactory _f;
    public EhealthOutboxApiTests(LisApiFactory f) => _f = f;

    private HttpClient Doctor => _f.As(DemoDataSeeder.Doctor);

    private async Task<(string OrderId, string RefId)> ReleasedEhealthOrderAsync()
    {
        var number = "E-" + Guid.NewGuid().ToString("N")[..8];
        var refId = await _f.NewMirrorReferralAsync(number);
        return (await _f.ReleasedOrderAsync(new { ehealthReferralNumber = number }), refId);
    }

    private async Task<JsonNode> StatusAsync(string orderId) => await Json(await Doctor.GetAsync($"/api/v1/lab/orders/{orderId}/ehealth/status"));

    [Fact]
    public async Task Complete_waits_for_registration_then_the_referral_is_completed_by_a_separate_task()
    {
        var doc = Doctor;
        var cert = await LoginAsync(doc);
        var (orderId, refId) = await ReleasedEhealthOrderAsync();
        var r0 = await _f.Db(db => db.Referrals.AsNoTracking().Include(x => x.Status).FirstAsync(x => x.Id == refId));
        Assert.Equal("active", r0.Status!.Code);
        Assert.Null(r0.CompleteDateInEhealth);
        Assert.DoesNotContain(_f.Mock().Calls, c => c.Contains($"{refId}/actions/complete"));

        var status = await StatusAsync(orderId);
        Assert.True(status["canSubmit"]!.GetValue<bool>());
        var prepared = await Json(await doc.PostAsync($"/api/v1/lab/orders/{orderId}/ehealth/prepare", null));
        Assert.Equal("READY_TO_SIGN", S(prepared["ehealthStatus"]));
        var package = prepared["submission"]!["package"]!;
        Assert.Equal("final", S(package["diagnostic_report"]!["status"]));
        Assert.Equal(refId, S(package["diagnostic_report"]!["based_on"]!["identifier"]!["value"]));
        Assert.Equal(EhealthClient.SimulatedLegalEntityId(_f.TenantId), S(package["diagnostic_report"]!["managing_organization"]!["identifier"]!["value"]));
        Assert.True(Uuid1.IsV1(S(package["diagnostic_report"]!["id"])));
        Assert.Single(package["observations"]!.AsArray());
        var signed = await Json(await _f.As(DemoDataSeeder.Admin).PostAsJsonAsync($"/api/v1/lab/orders/{orderId}/ehealth/mock-sign", new { kind = "submit" }));
        var queued = await Json(await doc.PostAsJsonAsync($"/api/v1/lab/orders/{orderId}/ehealth/submit", new { signedData = S(signed["signedData"]), signer = cert }));
        Assert.Equal("PROCESSING", S(queued["ehealthStatus"]));
        Assert.Contains(await _f.Db(db => db.Attachments.AsNoTracking().Where(a => a.OrderId == orderId).Select(a => new { a.FileName, a.Kind, a.VisibleToPatient }).ToListAsync()), x => x.FileName.EndsWith(".p7s") && x.Kind == SignedPackageKinds.Report && !x.VisibleToPatient);

        await _f.Pump();
        var done = await StatusAsync(orderId);
        Assert.Equal("COMPLETED", S(done["status"]));
        Assert.True(done["canAnnul"]!.GetValue<bool>());
        var r = await _f.Db(db => db.Referrals.AsNoTracking().Include(x => x.Status).Include(x => x.ProcessingStatus).FirstAsync(x => x.Id == refId));
        var reportId = await _f.Db(db => db.Orders.Where(o => o.Id == orderId).Select(o => o.DiagnosticReportId).FirstAsync());
        Assert.Equal(("completed", "completed", reportId, "DiagnosticReport"), (r.Status!.Code, r.ProcessingStatus!.Code, r.CompletedWithItemEntityId, r.CompletedWithItemEntityName));
        Assert.Equal("completed", _f.Mock().For(_f.TenantId).ServiceRequests[refId].Status);
        var calls = _f.Mock().Calls.ToList();
        var iPost = calls.FindIndex(c => c.StartsWith("POST") && c.EndsWith("/diagnostic_report_package"));
        var iDone = calls.FindIndex(c => c.StartsWith("PATCH") && c.Contains($"/service_requests/{refId}/actions/complete"));
        Assert.True(iPost >= 0 && iDone > iPost, string.Join(" | ", calls));
        var kinds = done["outbox"]!.AsArray().Select(t => S(t!["kind"]) + ":" + S(t["status"])).ToList();
        Assert.Contains("SUBMIT_DR:DONE", kinds);
        Assert.Contains("COMPLETE_SR:DONE", kinds);
        var log = (await Json(await doc.GetAsync("/api/v1/lab/ehealth/exchange-log?take=500")))["items"]!.AsArray();
        var post = log.First(l => S(l!["method"]) == "POST" && S(l["url"]).EndsWith("/diagnostic_report_package"))!;
        Assert.Contains("[base64:", S(post["requestJson"]));
        Assert.DoesNotContain(S(signed["signedData"])[..40], S(post["requestJson"]));
    }

    [Fact]
    public async Task Signer_mismatch_and_bad_signature_are_refused()
    {
        var doc = Doctor;
        var cert = await LoginAsync(doc);
        var (orderId, _) = await ReleasedEhealthOrderAsync();
        await Json(await doc.PostAsync($"/api/v1/lab/orders/{orderId}/ehealth/prepare", null));
        var signed = await Json(await _f.As(DemoDataSeeder.Admin).PostAsJsonAsync($"/api/v1/lab/orders/{orderId}/ehealth/mock-sign", new { kind = "submit" }));
        var other = JsonNode.Parse(cert.ToJsonString())!; other["drfo"] = "1111111111";
        Assert.Equal("signer-mismatch", S((await Problem(await doc.PostAsJsonAsync($"/api/v1/lab/orders/{orderId}/ehealth/submit", new { signedData = S(signed["signedData"]), signer = other }), 422))["code"]));
        var foreign = EhealthMockSigner.Sign(new UTF8Encoding(false).GetBytes("{\"other\":true}"));
        Assert.Equal("signature-invalid", S((await Problem(await doc.PostAsJsonAsync($"/api/v1/lab/orders/{orderId}/ehealth/submit", new { signedData = foreign, signer = cert }), 422))["code"]));
        await Problem(await doc.PostAsJsonAsync($"/api/v1/lab/orders/{orderId}/ehealth/submit", new { signer = cert }), 400);
        Assert.Equal("READY_TO_SIGN", S((await StatusAsync(orderId))["status"]));
    }

    [Fact]
    public async Task Missing_loinc_fails_the_package_check_with_the_indicator_named_in_real_modes()
    {
        var (orderId, _) = await ReleasedEhealthOrderAsync();
        var problems = await _f.Db(async db =>
        {
            var o = await db.Orders.Include(x => x.Tests).ThenInclude(t => t.Result).Include(x => x.Tests).ThenInclude(t => t.Test).FirstAsync(x => x.Id == orderId);
            o.Tests.Single(t => t.TestCode == "GLU").Test!.LoincCode = null;
            var options = new EhealthOptions { Mode = EhealthModes.MedLinkProxy, DefaultEmployeeId = "4f9a0000-0000-4000-8000-000000000002" };
            var conclusion = new ConclusionService(db, new AuditService(db, new CurrentEmployee()), new CurrentEmployee(), new ClinicSettings(db));
            var (pkg, list) = await new EhealthPackageBuilder(db, options, new EhealthIdentity(options), new FixedEhealthIdentity(null, "4f9a0000-0000-4000-8000-000000000001"), conclusion).BuildSubmitAsync(o, DemoDataSeeder.Doctor);
            Assert.Null(pkg);
            return list;
        });
        Assert.Contains("показник GLU не має коду LOINC", problems);
        var errors = EhealthPackageContract.Validate(JsonNode.Parse("""{"diagnostic_report":{"id":"x","status":"final"},"observations":[{"id":"y"}]}"""));
        Assert.Contains(errors, e => e.StartsWith("$.observations[0].code"));
        Assert.Contains(errors, e => e.StartsWith("$.diagnostic_report.id"));
    }

    [Fact]
    public async Task Failed_task_is_retried_from_the_screen_and_transient_errors_back_off()
    {
        var doc = Doctor;
        var cert = await LoginAsync(doc);
        var (orderId, _) = await ReleasedEhealthOrderAsync();
        _f.Mock().QueueJobFailure("submit", 422, "Issued date must be in the past", new[] { "$.diagnostic_report.issued" });
        await _f.SignAndSubmitAsync(doc, orderId, cert);
        await _f.Pump();
        var st = await StatusAsync(orderId);
        Assert.Equal("REJECTED", S(st["status"]));
        var task = st["outbox"]!.AsArray().First(t => S(t!["kind"]) == "SUBMIT_DR")!;
        Assert.Equal(("FAILED", true), (S(task["status"]), task["canRetry"]!.GetValue<bool>()));
        Assert.Contains("Issued date must be in the past", S(task["lastError"]));

        var screen = await Json(await doc.GetAsync($"/api/v1/lab/ehealth/submissions?status=FAILED"));
        var row = screen["items"]!.AsArray().First(i => S(i!["orderId"]) == orderId)!;
        Assert.True(row["canRetry"]!.GetValue<bool>());
        var retried = await Json(await doc.PostAsync($"/api/v1/lab/ehealth/outbox/{S(row["id"])}/retry", null));
        Assert.Equal("NEW", S(retried["status"]));
        await _f.Pump();
        Assert.Equal("COMPLETED", S((await StatusAsync(orderId))["status"]));

        var (second, _) = await ReleasedEhealthOrderAsync();
        _f.Mock().QueueFailure("POST", "diagnostic_report_package", 503, "ЕСОЗ не відповідає", times: 2);
        await _f.SignAndSubmitAsync(doc, second, cert);
        await _f.Pump();
        var s2 = await StatusAsync(second);
        Assert.Equal("COMPLETED", S(s2["status"]));
        Assert.Equal(3, s2["outbox"]!.AsArray().First(t => S(t!["kind"]) == "SUBMIT_DR")!["attempts"]!.GetValue<int>());
        Assert.Equal(TimeSpan.FromSeconds(60), EhealthBackoff.RetryDelay(2, new EhealthOutboxOptions { BackoffJitter = 0 }));
        Assert.Equal(TimeSpan.FromSeconds(1800), EhealthBackoff.RetryDelay(20, new EhealthOutboxOptions { BackoffJitter = 0 }));
        Assert.Equal(TimeSpan.FromSeconds(2), EhealthBackoff.PollDelay(0, new EhealthOutboxOptions()));
        Assert.Equal(TimeSpan.FromSeconds(120), EhealthBackoff.PollDelay(9, new EhealthOutboxOptions()));

        var (third, _) = await ReleasedEhealthOrderAsync();
        _f.Mock().QueueFailure("POST", "diagnostic_report_package", 503, "ЕСОЗ не відповідає");
        await _f.SignAndSubmitAsync(doc, third, cert);
        var taskId = await _f.Db(db => db.EhealthOutbox.Where(x => x.OrderId == third).Select(x => x.Id).FirstAsync());
        var cancelled = await Json(await doc.PostAsync($"/api/v1/lab/ehealth/outbox/{taskId}/cancel", null));
        Assert.Equal(("DEAD", "CANCELLED_BY_USER"), (S(cancelled["status"]), S(cancelled["errorCode"])));
        Assert.Equal("SIGNED", S((await StatusAsync(third))["status"]));
        await Json(await doc.PostAsync($"/api/v1/lab/orders/{third}/ehealth/retry", null));
        Assert.Equal("NEW", await _f.Db(db => db.EhealthOutbox.Where(x => x.Id == taskId).Select(x => x.Status).FirstAsync()));
        await _f.Pump();
        Assert.Equal("COMPLETED", S((await StatusAsync(third))["status"]));
    }

    [Fact]
    public async Task Registered_report_is_annulled_and_a_corrected_copy_can_be_prepared()
    {
        var doc = Doctor;
        var cert = await LoginAsync(doc);
        var (orderId, _) = await ReleasedEhealthOrderAsync();
        await _f.SignAndSubmitAsync(doc, orderId, cert);
        await _f.Pump();
        var oldReport = await _f.Db(db => db.Orders.Where(o => o.Id == orderId).Select(o => o.DiagnosticReportId).FirstAsync());
        await Problem(await doc.PostAsJsonAsync($"/api/v1/lab/orders/{orderId}/ehealth/annul/prepare", new { }), 400);
        var cancel = await Json(await doc.PostAsJsonAsync($"/api/v1/lab/orders/{orderId}/ehealth/annul/prepare", new { reason = "Помилка в результаті" }));
        Assert.Equal("entered_in_error", S(cancel["package"]!["diagnostic_report"]!["status"]));
        var signed = await Json(await _f.As(DemoDataSeeder.Admin).PostAsJsonAsync($"/api/v1/lab/orders/{orderId}/ehealth/mock-sign", new { kind = "annul", reason = "Помилка в результаті" }));
        var annul = await Json(await doc.PostAsJsonAsync($"/api/v1/lab/orders/{orderId}/ehealth/annul", new { signedData = S(signed["signedData"]), signer = cert, reason = "Помилка в результаті" }));
        Assert.Equal("ANNUL", S(annul["submission"]!["kind"]));
        await _f.Pump();
        var st = await StatusAsync(orderId);
        Assert.Equal("ANNULLED", S(st["status"]));
        Assert.True(st["canSubmit"]!.GetValue<bool>());
        Assert.Contains(st["submissions"]!.AsArray(), s => S(s!["kind"]) == "SUBMIT" && S(s["status"]) == "ANNULLED");
        var newReport = await _f.Db(db => db.Orders.Where(o => o.Id == orderId).Select(o => o.DiagnosticReportId).FirstAsync());
        Assert.NotEqual(oldReport, newReport);
        Assert.Contains(await _f.Db(db => db.Attachments.AsNoTracking().Where(a => a.OrderId == orderId).Select(a => a.Kind).ToListAsync()), k => k == SignedPackageKinds.Cancel);
        var again = await Json(await doc.PostAsync($"/api/v1/lab/orders/{orderId}/ehealth/prepare", null));
        Assert.NotEqual(S(cancel["package"]!["diagnostic_report"]!["id"]), S(again["submission"]!["package"]!["diagnostic_report"]!["id"]));
    }

    [Fact]
    public async Task Sign_queue_batches_and_sign_sessions_queue_the_signed_packages()
    {
        var doc = Doctor;
        var cert = await LoginAsync(doc);
        var (a, _) = await ReleasedEhealthOrderAsync();
        var (b, _) = await ReleasedEhealthOrderAsync();
        var queue = await Json(await doc.GetAsync("/api/v1/lab/ehealth/sign-queue"));
        Assert.True(queue["serverSideSigning"]!.GetValue<bool>());
        Assert.Contains(queue["items"]!.AsArray(), i => S(i!["orderId"]) == a);
        Assert.Equal(System.Net.HttpStatusCode.NotFound, (await doc.PostAsJsonAsync("/api/v1/lab/ehealth/sign-queue/sign", new { orderIds = new[] { a } })).StatusCode);
        Assert.Equal(1, (await Json(await doc.PostAsJsonAsync("/api/v1/lab/ehealth/sign-queue/prepare", new { orderIds = new[] { a } })))["ok"]!.GetValue<int>());
        var signedA = await Json(await _f.As(DemoDataSeeder.Admin).PostAsJsonAsync($"/api/v1/lab/orders/{a}/ehealth/mock-sign", new { kind = "submit" }));
        Assert.Equal(1, (await Json(await doc.PostAsJsonAsync("/api/v1/lab/ehealth/sign-queue/submit", new { items = new[] { new { orderId = a, signedData = S(signedA["signedData"]), signer = cert } } })))["ok"]!.GetValue<int>());

        var signers = await Json(await doc.GetAsync("/api/v1/lab/ehealth/signers"));
        Assert.Equal(new[] { "WORKSTATION", "CLOUD", "DIIA" }, signers["items"]!.AsArray().Select(i => S(i!["keySource"])).ToArray());
        var session = await Json(await doc.PostAsJsonAsync("/api/v1/lab/ehealth/sign-sessions", new { orderIds = new[] { b }, keySource = "DIIA" }));
        Assert.Equal(("AWAITING_USER", "QR"), (S(session["state"]), S(session["userAction"]!["kind"])));
        var sid = S(session["id"]);
        await Problem(await _f.As(DemoDataSeeder.Admin).GetAsync($"/api/v1/lab/ehealth/sign-sessions/{sid}"), 403);
        Assert.Equal("AWAITING_USER", S((await Json(await doc.GetAsync($"/api/v1/lab/ehealth/sign-sessions/{sid}")))["state"]));
        var finished = await Json(await doc.GetAsync($"/api/v1/lab/ehealth/sign-sessions/{sid}"));
        Assert.Equal(("COMPLETED", 1), (S(finished["state"]), finished["ok"]!.GetValue<int>()));
        Assert.Equal("PROCESSING", S((await StatusAsync(b))["status"]));
        await _f.Pump();
        Assert.Equal("COMPLETED", S((await StatusAsync(a))["status"]));
        Assert.Equal("COMPLETED", S((await StatusAsync(b))["status"]));

        var (c, _) = await ReleasedEhealthOrderAsync();
        var rejected = await Json(await doc.PostAsJsonAsync("/api/v1/lab/ehealth/sign-sessions", new { orderIds = new[] { c }, keySource = "CLOUD" }));
        _f.Services.GetRequiredService<EhealthMockSignSessions>().Reject(await _f.Db(db => db.EhealthSignSessions.Where(x => x.Id == S(rejected["id"])).Select(x => x.ProviderSessionId!).FirstAsync()));
        var failed = await Json(await doc.GetAsync($"/api/v1/lab/ehealth/sign-sessions/{S(rejected["id"])}"));
        Assert.Equal(("FAILED", "Користувач відхилив підпис"), (S(failed["state"]), S(failed["error"])));
        Assert.Equal("READY_TO_SIGN", S((await StatusAsync(c))["status"]));
        var direct = await Json(await doc.PostAsJsonAsync("/api/v1/lab/ehealth/sign-sessions", new { orderIds = new[] { c }, keySource = "WORKSTATION" }));
        Assert.Equal("COMPLETED", S(direct["state"]));
    }

    [Fact]
    public async Task Specimen_is_registered_and_linked_into_the_report_package()
    {
        var doc = Doctor;
        var cert = await LoginAsync(doc);
        var (orderId, _) = await ReleasedEhealthOrderAsync();
        var prepared = await Json(await doc.PostAsync($"/api/v1/lab/orders/{orderId}/ehealth/specimens/prepare", null));
        var item = prepared["items"]!.AsArray().Single()!;
        Assert.Equal("READY_TO_SIGN", S(item["status"]));
        var sampleId = S(item["sampleId"]);
        var specimenId = S(item["specimenId"]);
        var signed = await Json(await _f.As(DemoDataSeeder.Admin).PostAsJsonAsync($"/api/v1/lab/orders/{orderId}/ehealth/mock-sign", new { kind = "specimen", sampleId }));
        var submitted = await Json(await doc.PostAsJsonAsync($"/api/v1/lab/orders/{orderId}/ehealth/specimens/submit", new { items = new[] { new { sampleId, signedData = S(signed["signedData"]), signer = cert } } }));
        Assert.True(submitted["results"]![0]!["ok"]!.GetValue<bool>());
        await _f.Pump();
        Assert.Equal("REGISTERED", await _f.Db(db => db.EhealthSpecimens.Where(x => x.EhealthId == specimenId).Select(x => x.Status).FirstAsync()));
        Assert.True(_f.Mock().For(_f.TenantId).Specimens[specimenId].Registered);
        var again = await Json(await doc.PostAsync($"/api/v1/lab/orders/{orderId}/ehealth/specimens/prepare", null));
        Assert.Equal("REGISTERED", S(again["items"]![0]!["status"]));
        var pkg = await Json(await doc.PostAsync($"/api/v1/lab/orders/{orderId}/ehealth/prepare", null));
        Assert.Equal(specimenId, S(pkg["submission"]!["package"]!["diagnostic_report"]!["specimens"]![0]!["identifier"]!["value"]));
        Assert.Equal(specimenId, S(pkg["submission"]!["package"]!["observations"]![0]!["specimen"]!["identifier"]!["value"]));
    }

    [Fact]
    public async Task Sending_operations_need_their_rights_and_stay_in_the_tenant()
    {
        var doc = Doctor;
        var cert = await LoginAsync(doc);
        var (orderId, _) = await ReleasedEhealthOrderAsync();
        await _f.SignAndSubmitAsync(doc, orderId, cert);
        foreach (var who in new[] { DemoDataSeeder.Technician, DemoDataSeeder.Registrar })
        {
            var c = _f.As(who);
            await Problem(await c.PostAsync($"/api/v1/lab/orders/{orderId}/ehealth/prepare", null), 403);
            await Problem(await c.PostAsJsonAsync($"/api/v1/lab/orders/{orderId}/ehealth/submit", new { }), 403);
            await Problem(await c.GetAsync("/api/v1/lab/ehealth/submissions"), 403);
            await Problem(await c.PostAsync("/api/v1/lab/ehealth/outbox/run", null), 403);
        }
        await Problem(await _f.As(DemoDataSeeder.Technician).GetAsync($"/api/v1/lab/orders/{orderId}/ehealth/status"), 403);
        Assert.Equal(orderId, S((await Json(await _f.As(DemoDataSeeder.Registrar).GetAsync($"/api/v1/lab/orders/{orderId}/ehealth/status")))["orderId"]));

        var tenantB = await _f.CreateTenantAsync();
        var b = await _f.AsAsync(tenantB);
        await Problem(await b.GetAsync($"/api/v1/lab/orders/{orderId}/ehealth/status"), 404);
        Assert.DoesNotContain((await Json(await b.GetAsync("/api/v1/lab/ehealth/submissions")))["items"]!.AsArray(), i => S(i!["orderId"]) == orderId);
        var taskId = await _f.Db(db => db.EhealthOutbox.Where(x => x.OrderId == orderId).Select(x => x.Id).FirstAsync());
        await Problem(await b.PostAsync($"/api/v1/lab/ehealth/outbox/{taskId}/cancel", null), 404);
        Assert.Equal(0, (await Json(await b.PostAsync("/api/v1/lab/ehealth/outbox/run", null)))["processed"]!.GetValue<int>());
        Assert.Equal("NEW", await _f.Db(db => db.EhealthOutbox.Where(x => x.Id == taskId).Select(x => x.Status).FirstAsync()));
        Assert.Equal(0, await _f.Services.GetRequiredService<EhealthOutboxEngine>().RunDueAsync(DateTime.UtcNow.AddHours(1), default, tenantB.TenantId));
        Assert.True((await Json(await doc.PostAsync("/api/v1/lab/ehealth/outbox/run", null)))["processed"]!.GetValue<int>() >= 1);
    }
}
