using MedLink.LIS.Api.Services.Ehealth;
using MedLink.LIS.Api.Tenancy;
using static MedLink.LIS.Tests.Api.EhealthContractTests;

namespace MedLink.LIS.Tests.Api;

public class EhealthMockReplayTests
{
    private const string TenantA = "00000000-0000-4000-8000-0000000026a1";
    private const string TenantB = "00000000-0000-4000-8000-0000000026b1";
    private const string Patient = "0b000000-0000-0000-0000-000000000006";

    private static EhealthOptions Options(string mode, Action<EhealthOptions>? cfg = null)
    {
        var o = new EhealthOptions { Mode = mode, Http = new EhealthHttpOptions { MaxRetries = 2, RetryBaseDelayMs = 1, TimeoutSeconds = 5, SyncJobWaitSeconds = 3, SyncJobPollDelaysMs = new[] { 1 } } };
        cfg?.Invoke(o);
        return o;
    }

    private static (EhealthClient Client, EhealthMockState State, CapturingLog Log) Mock(Action<EhealthOptions>? cfg = null, ITenantContext? tenant = null, IEhealthTenantIdentity? identity = null)
    {
        var o = Options(EhealthModes.Mock, cfg);
        var state = new EhealthMockState { JobPendingPolls = o.Mock.JobPendingPolls };
        var log = new CapturingLog();
        var handler = new EhealthMockHandler(state, o);
        return (new EhealthClient(new StubFactory(handler, "https://ehealth-proxy.mock/"), o, log, new StaticEhealthTokenProvider(o), null, tenant ?? new TenantContext(), identity), state, log);
    }

    private static (EhealthClient Client, EhealthReplayState State, CapturingLog Log) Replay(ITenantContext? tenant = null)
    {
        var o = Options(EhealthModes.Replay);
        var state = new EhealthReplayState();
        var log = new CapturingLog();
        var handler = new EhealthReplayHandler(state, o);
        return (new EhealthClient(new StubFactory(handler, "https://ehealth-proxy.mock/"), o, log, new StaticEhealthTokenProvider(o), null, tenant ?? new TenantContext()), state, log);
    }

    [Fact]
    public async Task Mock_double_takes_the_tenant_as_client_and_refuses_calls_without_a_tenant()
    {
        var tenants = new TenantContext();
        var (c, state, log) = Mock(tenant: tenants);
        state.Register("REQ-1", Patient, "LAB-BIOCHEM");
        Assert.Equal(EhealthErrorKind.Config, (await Assert.ThrowsAsync<EhealthException>(() => c.SearchServiceRequestsAsync("REQ-1"))).Kind);
        Assert.Empty(state.Calls);

        using (tenants.RunAs(TenantA)) Assert.Single(await c.SearchServiceRequestsAsync("REQ-1"));
        using (tenants.RunAs(TenantB)) Assert.Single(await c.SearchServiceRequestsAsync("REQ-1"));
        var ids = state.Identities.ToArray();
        Assert.Equal($"GET /patients/service_requests | {EhealthClient.SimulatedLegalEntityId(TenantA)} | system", ids[0]);
        Assert.Equal($"GET /patients/service_requests | {EhealthClient.SimulatedLegalEntityId(TenantB)} | system", ids[1]);
        Assert.NotEqual(EhealthClient.SimulatedLegalEntityId(TenantA), EhealthClient.SimulatedLegalEntityId(TenantB));
        Assert.All(log.Entries, e => Assert.StartsWith("/patients/service_requests?requisition=REQ-1", e.Url));

        var (configured, cs, _) = Mock(identity: new FixedEhealthIdentity("client-cfg"));
        cs.Register("REQ-2");
        Assert.Single(await configured.SearchServiceRequestsAsync("REQ-2"));
        Assert.Equal("GET /patients/service_requests | client-cfg | system", Assert.Single(cs.Identities));
    }

    [Fact]
    public async Task Mock_double_keeps_user_sessions_per_tenant_and_user()
    {
        var tenants = new TenantContext();
        var (c, state, log) = Mock(o => o.Mock.RequireSession = true, tenants);
        state.Register("REQ-S");
        using var a = tenants.RunAs(TenantA);
        using (EhealthCallContext.Use("emp-1"))
        {
            var noToken = await Assert.ThrowsAsync<EhealthException>(() => c.SearchServiceRequestsAsync("REQ-S"));
            Assert.Equal(EhealthErrorKind.Auth, noToken.Kind);
            Assert.False(await c.HasAccessTokenAsync());
            var link = await c.GetAuthLinkAsync();
            Assert.Equal(EhealthClient.SimulatedLegalEntityId(TenantA), link.ClientId);
            Assert.Equal("http://localhost/ehealth/callback", link.RedirectUri);
            Assert.Equal(EhealthErrorKind.Auth, (await Assert.ThrowsAsync<EhealthException>(() => c.AuthByCodeAsync("wrong-code"))).Kind);
            await c.AuthByCodeAsync("mock-123456");
            Assert.True(await c.HasAccessTokenAsync());
            Assert.Single(await c.SearchServiceRequestsAsync("REQ-S"));
            await c.RefreshAccessTokenAsync();
            Assert.Contains(log.Entries, e => e.Url == "/auth" && e.Request!.Contains("[code:11]") && !e.Request.Contains("mock-123456"));
        }
        using (EhealthCallContext.Use("emp-2")) Assert.False(await c.HasAccessTokenAsync());
        using (tenants.RunAs(TenantB))
        using (EhealthCallContext.Use("emp-1"))
            Assert.Equal(EhealthErrorKind.Auth, (await Assert.ThrowsAsync<EhealthException>(() => c.SearchServiceRequestsAsync("REQ-S"))).Kind);
        using (EhealthCallContext.Use("emp-1"))
        {
            await c.LogoutAsync();
            Assert.False(await c.HasAccessTokenAsync());
            Assert.Equal(EhealthErrorKind.Auth, (await Assert.ThrowsAsync<EhealthException>(() => c.RefreshAccessTokenAsync())).Kind);
        }
        Assert.Empty((await c.GetDictionaryAsync("eHealth/specimen_types"))!["data"]!.AsArray());
    }

    [Fact]
    public async Task Injected_failure_fails_the_next_call_as_an_ehealth_error_and_reads_are_retried()
    {
        var tenants = new TenantContext();
        var (c, state, _) = Mock(tenant: tenants);
        using var a = tenants.RunAs(TenantA);
        var sr = state.Register("REQ-F", Patient, "LAB-BIOCHEM");

        state.QueueFailure("GET", "/patients/service_requests", 503, times: 2);
        Assert.Single(await c.SearchServiceRequestsAsync("REQ-F"));
        Assert.Equal(3, state.Calls.Count(x => x == "GET /patients/service_requests"));

        state.QueueFailure("PATCH", "/actions/use", 503);
        var transient = await Assert.ThrowsAsync<EhealthException>(() => c.UseServiceRequestAsync(sr.Id, "emp-1", "le-1"));
        Assert.Equal((EhealthErrorKind.Transient, 503), (transient.Kind, transient.StatusCode));
        Assert.Single(state.Calls.Where(x => x.EndsWith("/actions/use")));
        Assert.Null(sr.UsedByLegalEntity);

        state.QueueFailure("PATCH", "/actions/use", 403);
        var forbidden = await Assert.ThrowsAsync<EhealthException>(() => c.UseServiceRequestAsync(sr.Id, "emp-1", "le-1"));
        Assert.Equal(EhealthErrorKind.Permission, forbidden.Kind);
        Assert.Contains("Missing allowances", forbidden.Message);

        state.QueueJobFailure("complete", 422, "Completion rejected", new[] { "$.completed_with" });
        Assert.True((await c.WaitForJobAsync(await c.UseServiceRequestAsync(sr.Id, "emp-1", "le-1"))).IsProcessed);
        var failed = await c.WaitForJobAsync(await c.CompleteServiceRequestAsync(sr.Id, "encounter", "dr-1"));
        Assert.True(failed.IsFailed);
        Assert.Equal(422, failed.StatusCode);
        Assert.Contains("$.completed_with: invalid", failed.Invalid!);
        Assert.Equal("active", sr.Status);
    }

    [Fact]
    public async Task Pending_job_is_read_again_until_it_finishes()
    {
        var tenants = new TenantContext();
        var (c, state, _) = Mock(o => o.Mock.JobPendingPolls = 2, tenants);
        using var a = tenants.RunAs(TenantA);
        var sr = state.Register("REQ-J", Patient, "LAB-BIOCHEM");
        var use = await c.UseServiceRequestAsync(sr.Id, "emp-1", "le-1");
        Assert.True(use.IsPending);
        Assert.False(string.IsNullOrEmpty(use.Id));
        var done = await c.WaitForJobAsync(use);
        Assert.True(done.IsProcessed);
        Assert.Equal(3, state.Calls.Count(x => x == $"GET /jobs/{use.Id}"));

        var complete = await c.CompleteServiceRequestAsync(sr.Id, "encounter", "dr-1");
        Assert.True((await c.GetJobAsync(complete.Id)).IsPending);
        Assert.Equal("active", sr.Status);
        Assert.True((await c.GetJobAsync(complete.Id)).IsPending);
        var processed = await c.GetJobAsync(complete.Id);
        Assert.True(processed.IsProcessed);
        Assert.Equal(sr.Id, processed.EntityId);
        Assert.Equal(("completed", 0m, "dr-1"), (sr.Status, sr.RemainingQuantity, sr.CompletedWithId));
        Assert.Equal(EhealthErrorKind.NotFound, (await Assert.ThrowsAsync<EhealthException>(() => c.GetJobAsync("no-such-job"))).Kind);
    }

    [Fact]
    public async Task Mock_double_checks_the_referral_rules()
    {
        var tenants = new TenantContext();
        var (c, state, _) = Mock(o => o.Mock.JobPendingPolls = 0, tenants);
        using var a = tenants.RunAs(TenantA);
        var withProgram = state.Register("REQ-P", Patient, "LAB-BIOCHEM", programId: "prog-1");
        var plain = state.Register("REQ-N", Patient, "LAB-BIOCHEM");
        state.ServiceRequests[plain.Id].PatientIpn = "2900000777";

        var noProgram = await Assert.ThrowsAsync<EhealthException>(() => c.UseServiceRequestAsync(withProgram.Id, "emp-1", "le-1"));
        Assert.Equal(EhealthErrorKind.Validation, noProgram.Kind);
        Assert.Contains("$.program: program is required for service request with program", noProgram.Invalid);
        Assert.True((await c.UseServiceRequestAsync(withProgram.Id, "emp-1", "le-1", "prog-1")).IsPending);
        Assert.Equal("in_progress", withProgram.ProgramProcessingStatus);
        Assert.Equal(EhealthErrorKind.Conflict, (await Assert.ThrowsAsync<EhealthException>(() => c.UseServiceRequestAsync(withProgram.Id, "emp-2", "le-2", "prog-1"))).Kind);
        Assert.Equal(EhealthErrorKind.Validation, (await Assert.ThrowsAsync<EhealthException>(() => c.CompleteServiceRequestAsync(withProgram.Id, "encounter", "dr-1"))).Kind);
        Assert.Equal(EhealthErrorKind.Conflict, (await Assert.ThrowsAsync<EhealthException>(() => c.ReleaseServiceRequestAsync(plain.Id))).Kind);
        Assert.True((await c.ReleaseServiceRequestAsync(withProgram.Id)).IsPending);
        Assert.Equal(("new", (string?)null), (withProgram.ProgramProcessingStatus, withProgram.UsedByLegalEntity));

        var details = await c.GetServiceRequestAsync(withProgram.Id);
        Assert.Equal(("REQ-P", "prog-1", 1m), (details!.Requisition, details.ProgramId, details.RemainingQuantity));
        Assert.Null(await c.GetServiceRequestAsync("no-such-sr"));
        Assert.Equal(EhealthErrorKind.NotFound, (await Assert.ThrowsAsync<EhealthException>(() => c.UseServiceRequestAsync("no-such-sr", "e", "l"))).Kind);

        IEhealthGateway gw = c;
        var byIpn = Assert.Single(await gw.FindServiceRequestsAsync(new EhealthReferralLookup(PatientIpn: "2900000777")));
        Assert.Equal("REQ-N", byIpn.Requisition);
        Assert.Equal(withProgram.Id, Assert.Single(await gw.FindServiceRequestsAsync(new EhealthReferralLookup(ServiceRequestId: withProgram.Id))).Id);
        Assert.Equal(EhealthErrorKind.Validation, (await Assert.ThrowsAsync<EhealthException>(() => gw.FindServiceRequestsAsync(new EhealthReferralLookup(PatientIpn: "29000")))).Kind);
        Assert.Equal(EhealthErrorKind.Validation, (await Assert.ThrowsAsync<EhealthException>(() => c.SearchServiceRequestsAsync(""))).Kind);
        Assert.Empty((await c.GetDictionaryAsync())!["data"]!.AsArray());
        Assert.Empty((await c.GetEquipmentsAsync())!["data"]!.AsArray());
        var info = gw.Describe();
        Assert.Equal(("MOCK", true, true), (info.Provider, info.Ready, info.Simulated));
    }

    [Fact]
    public async Task Replay_serves_recorded_proxy_answers_without_network()
    {
        var tenants = new TenantContext();
        var (c, state, log) = Replay(tenants);
        Assert.Equal(EhealthErrorKind.Config, (await Assert.ThrowsAsync<EhealthException>(() => c.SearchServiceRequestsAsync("AX654654T"))).Kind);
        Assert.Empty(state.CallLog());

        using var a = tenants.RunAs(TenantA);
        var found = Assert.Single(await c.SearchServiceRequestsAsync("AX654654T"));
        Assert.Equal(("90a9e15b-b71b-4caf-8f2e-ff247e8a5600", "108252007", "LAB-BIOCHEM", Patient), (found.Id, found.Category, found.ServiceCode, found.PatientId));
        Assert.Empty(await c.SearchServiceRequestsAsync("NOT-FOUND"));
        var bad = await Assert.ThrowsAsync<EhealthException>(() => c.SearchServiceRequestsAsync("BAD"));
        Assert.Equal(EhealthErrorKind.Validation, bad.Kind);
        Assert.Contains("$.requisition: Invalid requisition format", bad.Invalid);
        var missing = await Assert.ThrowsAsync<EhealthException>(() => c.SearchServiceRequestsAsync("NO-FIXTURE"));
        Assert.Equal((EhealthErrorKind.Config, 501), (missing.Kind, missing.StatusCode));
        Assert.Contains("GET /patients/service_requests?requisition=AX654654T&status=active&page=1&page_size=50", state.CallLog());
        Assert.All(state.Identities, x => Assert.EndsWith($"| {EhealthClient.SimulatedLegalEntityId(TenantA)} | system", x));

        var first = await c.SubmitDiagnosticReportPackageAsync(Patient, "c2lnbmVk");
        Assert.Equal("NBXk9EyErUZv1RhXgyvgg", first.Id);
        Assert.True((await c.GetJobAsync(first.Id)).IsPending);
        Assert.True((await c.GetJobAsync(first.Id)).IsProcessed);
        var second = await c.SubmitDiagnosticReportPackageAsync(Patient, "c2lnbmVk");
        var rejected = await c.WaitForJobAsync(second);
        Assert.True(rejected.IsFailed);
        Assert.Equal(422, rejected.StatusCode);
        Assert.Contains("$.diagnostic_report.issued: Issued date must be in the past", rejected.Invalid!);
        Assert.Equal("Pk7sBn4TgQe9JuR5Mz0Lw", (await c.SubmitDiagnosticReportPackageAsync(Patient, "c2lnbmVk")).Id);
        Assert.Equal("Cn2vHd6WqXk8SyT4Ba9Ge", (await c.CancelDiagnosticReportPackageAsync(Patient, "c2lnbmVk")).Id);
        Assert.Null(await c.GetDiagnosticReportAsync(Patient, "dr-1"));
        Assert.Equal(EhealthErrorKind.NotFound, (await Assert.ThrowsAsync<EhealthException>(() => c.GetJobAsync("UNKNOWN"))).Kind);
        Assert.Equal("Ck3wPZ8hQTq6RjS2mNvXa1", (await c.CompleteServiceRequestAsync(found.Id, "diagnostic_report", "dr-1")).Id);
        Assert.All(log.Entries.Where(e => e.Request != null && e.Request.Contains("signed_data")), e => Assert.Contains("[base64:8]", e.Request));
    }

    [Fact]
    public async Task Replay_maps_search_by_patient_ipn_auth_and_specimen_answers()
    {
        var tenants = new TenantContext();
        var (c, state, log) = Replay(tenants);
        using var a = tenants.RunAs(TenantA);
        IEhealthGateway gw = c;
        var sr = Assert.Single(await gw.FindServiceRequestsAsync(new EhealthReferralLookup(PatientIpn: "2900000456")));
        Assert.Equal(("IPN-REPLAY-1", "Реплеєнко", Patient), (sr.Requisition, sr.IdentityLastName, sr.PatientId));
        Assert.DoesNotContain(state.CallLog(), x => x.Contains("2900000456"));
        Assert.DoesNotContain(log.Entries, e => (e.Request ?? "").Contains("2900000456") || e.Url.Contains("2900000456"));

        var sp = await gw.GetSpecimenAsync(Patient, "5ec1a000-0000-1000-8000-000000000001");
        Assert.Equal(("available", "SP-5EC1A000"), (sp!.Status, sp.AccessionIdentifier));
        Assert.NotNull(sp.ReceivedTime);
        Assert.Null(await gw.GetSpecimenAsync(Patient, "5ec1a000-0000-1000-8000-000000000099"));
        var res = await gw.SubmitSpecimenAsync(Patient, "5ec1a000-0000-1000-8000-000000000099", "c2lnbmVk", checkExisting: true);
        Assert.Equal(EhealthSubmitOutcome.Accepted, res.Outcome);
        Assert.Equal("Sp4cXm7RtYq2Wn8Lk1Vb", res.Job!.Id);
        Assert.True((await gw.GetJobAsync(res.Job.Id)).IsProcessed);
        Assert.Equal(EhealthSubmitOutcome.AlreadyRegistered, (await gw.SubmitSpecimenAsync(Patient, "5ec1a000-0000-1000-8000-000000000001", "c2lnbmVk", checkExisting: true)).Outcome);

        var link = await c.GetAuthLinkAsync();
        Assert.Equal("6f1b2a80-3c4d-4e5f-8a9b-0c1d2e3f4a5b", link.ClientId);
        await c.AuthByCodeAsync("mock-replay-1");
        Assert.Equal(EhealthErrorKind.Auth, (await Assert.ThrowsAsync<EhealthException>(() => c.AuthByCodeAsync("expired"))).Kind);
        Assert.True(await c.HasAccessTokenAsync());
        await c.RefreshAccessTokenAsync();
        await c.LogoutAsync();
        Assert.Equal("REPLAY", gw.Describe().Provider);
    }
}
