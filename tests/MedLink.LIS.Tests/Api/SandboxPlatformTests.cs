// Стенди зовнішніх систем (tools/MedLink.ExternalSandbox): рушій сценаріїв, журнал обміну в окремій базі PostgreSQL,
// пульт оператора за префіксом зворотного проксі (/lab-v2/sandbox/), доступ МІС до ЛІС сервісним акаунтом і каталог організації.
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using MedLink.ExternalSandbox;
using MedLink.ExternalSandbox.Modules;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace MedLink.LIS.Tests.Api;

public class SandboxScenarioEngineTests
{
    private static ScenarioEngine Engine() => new(new SandboxStore(new SandboxOptions { StateFile = "" }, null!, NullLogger<SandboxStore>.Instance));

    [Fact]
    public void Without_rules_and_modes_every_operation_takes_the_happy_path()
    {
        var d = Engine().Resolve("pay", "payments.create");
        Assert.Equal(ScenarioOutcomes.Ok, d.Outcome);
        Assert.Equal("", d.Label);
        Assert.Null(PendingScenario.Of(d));
    }

    [Fact]
    public void Next_n_rule_applies_to_its_operation_only_and_is_consumed()
    {
        var e = Engine();
        e.AddRule("pay", "payments.create", ScenarioOutcomes.Reject, 2, http: 422, message: "Банк відмовив");
        Assert.Equal(ScenarioOutcomes.Ok, e.Resolve("pay", "payments.status").Outcome);
        Assert.Equal(ScenarioOutcomes.Ok, e.Resolve("prro", "payments.create").Outcome);
        Assert.Equal(ScenarioOutcomes.Reject, e.Resolve("pay", "payments.create", consume: false).Outcome);
        var first = e.Resolve("pay", "payments.create");
        Assert.Equal(("Банк відмовив", 422), (first.Message, first.Http));
        Assert.Equal(ScenarioOutcomes.Reject, e.Resolve("pay", "payments.create").Outcome);
        Assert.Equal(ScenarioOutcomes.Ok, e.Resolve("pay", "payments.create").Outcome);
        Assert.Empty(e.Rules("pay"));
    }

    [Fact]
    public void Sticky_wildcard_rule_holds_until_removed_and_overrides_the_mode()
    {
        var e = Engine();
        e.SetMode("mis", ScenarioModes.Slow, delayMs: 1500);
        var rule = e.AddRule("mis", "*", ScenarioOutcomes.Error, null, http: 503);
        for (var i = 0; i < 5; i++) Assert.Equal(ScenarioOutcomes.Error, e.Resolve("mis", "events").Outcome);
        Assert.Equal(5, Assert.Single(e.Rules("mis")).Applied);
        Assert.True(e.RemoveRule(rule.Id));
        var slow = e.Resolve("mis", "events");
        Assert.Equal((ScenarioOutcomes.Slow, 1500), (slow.Outcome, slow.DelayMs));
        e.Reset("mis");
        Assert.Equal(ScenarioModes.Auto, e.ModeOf("mis").Mode);
    }

    [Fact]
    public void Modes_map_to_outcomes_and_manual_mode_holds_async_decisions()
    {
        var e = Engine();
        e.SetMode("ehealth", ScenarioModes.Down);
        Assert.Equal(ScenarioOutcomes.Down, e.Resolve("ehealth", "jobs.poll").Outcome);
        e.SetMode("ehealth", ScenarioModes.Timeout);
        Assert.True(PendingScenario.Of(e.Resolve("ehealth", "job"))!.Hold);
        e.SetMode("ehealth", ScenarioModes.Manual);
        var manual = e.Resolve("ehealth", "job");
        Assert.True(manual.Manual);
        Assert.True(PendingScenario.Of(manual)!.Hold);
        e.Random = new Random(7);
        e.SetMode("ehealth", ScenarioModes.Flaky, flakyPercent: 100);
        Assert.Equal((ScenarioOutcomes.Error, 503), (e.Resolve("ehealth", "x").Outcome, e.Resolve("ehealth", "x").Http));
        e.SetMode("ehealth", ScenarioModes.Flaky, flakyPercent: 0);
        Assert.Equal(ScenarioOutcomes.Ok, e.Resolve("ehealth", "x").Outcome);
        Assert.Throws<ArgumentException>(() => e.SetMode("ehealth", "nonsense"));
        Assert.Throws<ArgumentException>(() => e.AddRule("ehealth", "*", "nonsense", 1));
    }

    [Fact]
    public void Scenario_header_of_a_single_request_is_parsed()
    {
        Assert.Equal((ScenarioOutcomes.Error, (int?)503), (ScenarioEngine.FromHeader("error:503")!.Outcome, ScenarioEngine.FromHeader("error:503")!.Http));
        Assert.Equal(2000, ScenarioEngine.FromHeader("slow:2000")!.DelayMs);
        Assert.Equal(ScenarioOutcomes.Reject, ScenarioEngine.FromHeader(" Reject ")!.Outcome);
        Assert.Null(ScenarioEngine.FromHeader("bogus"));
        Assert.Null(ScenarioEngine.FromHeader(null));
    }
}

public class MisLisClientTests
{
    private sealed class FakeLis : HttpMessageHandler
    {
        public string CurrentToken = "t1";
        public int Logins;
        public List<(string Path, string? Auth)> Calls { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            var path = r.RequestUri!.AbsolutePath;
            var auth = r.Headers.Authorization?.ToString();
            Calls.Add((path, auth));
            HttpResponseMessage Json(HttpStatusCode c, string j) => new(c) { Content = new StringContent(j, Encoding.UTF8, "application/json") };
            if (path.EndsWith("/api/stand/login"))
            {
                Logins++;
                return Task.FromResult(Json(HttpStatusCode.OK, $$"""{"access_token":"{{CurrentToken}}","token_type":"Bearer","expires_at":{{DateTimeOffset.UtcNow.AddHours(12).ToUnixTimeSeconds()}},"sub":"svc"}"""));
            }
            if (auth != "Bearer " + CurrentToken) return Task.FromResult(Json(HttpStatusCode.Unauthorized, """{"title":"Не авторизовано"}"""));
            if (path.EndsWith("/api/account/try-authenticate/")) return Task.FromResult(Json(HttpStatusCode.OK, "{}"));
            if (path.EndsWith("/mis/referrals")) return Task.FromResult(Json(HttpStatusCode.Created, """{"orderId":"ord-1","orderNumber":"2612-000001"}"""));
            if (path.EndsWith("/mis/catalog"))
                return Task.FromResult(Json(HttpStatusCode.OK, """
                    {"catalogVersion":"v1","services":[
                      {"interventionCode":"A1","name":"ЗАК","mode":"FIXED","orderable":true,"indicators":[{"code":"WBC","name":"Лейкоцити"},{"code":"HGB","name":"Гемоглобін"}]},
                      {"interventionCode":"B2","name":"Біохімія","mode":"SELECTABLE","minSelected":2,"orderable":true,"indicators":[
                         {"code":"GLU","name":"Глюкоза","isRequired":true},{"code":"ALT","name":"АЛТ"},{"code":"LDL","name":"ЛПНЩ","isDefault":true,"dependsOn":["CHOL"]},{"code":"CHOL","name":"Холестерин"}]},
                      {"interventionCode":"P1","name":"Гістологія","isPathology":true,"indicators":[]},
                      {"interventionCode":"N1","name":"Не замовляється","orderable":false,"indicators":[]}]}
                    """));
            return Task.FromResult(Json(HttpStatusCode.OK, "[]"));
        }
    }

    private sealed class Factory : IHttpClientFactory
    {
        private readonly HttpMessageHandler _h;
        public Factory(HttpMessageHandler h) => _h = h;
        public HttpClient CreateClient(string name) => new(_h, false);
    }

    private static (MisReferralSender Sender, SandboxStore Store, FakeLis Lis) Create()
    {
        var o = new SandboxOptions { StateFile = "" };
        o.Mis.LisBaseUrl = "http://lis.test/lab-v2";
        o.Mis.PatientId = "pat-1";
        o.Mis.LisAuth = new MisLisAuthOptions { Mode = MisAuthModes.StandLogin, EmployeeId = "emp-mis-service" };
        var lis = new FakeLis();
        var store = new SandboxStore(o, null!, NullLogger<SandboxStore>.Instance);
        return (new MisReferralSender(o, store, new Factory(lis)), store, lis);
    }

    [Fact]
    public async Task Mis_signs_in_with_its_service_account_reuses_the_token_and_signs_in_again_when_the_lis_rejects_it()
    {
        var (sender, store, lis) = Create();

        var first = await sender.SendAsync(0, CancellationToken.None);
        Assert.Null(first.Error);
        Assert.Equal(new[] { "/lab-v2/api/stand/login", "/lab-v2/api/account/try-authenticate/", "/lab-v2/api/v1/lab/mis/referrals" }, lis.Calls.Select(c => c.Path));
        Assert.Equal("Bearer t1", lis.Calls.Last().Auth);

        lis.Calls.Clear();
        Assert.Null((await sender.SendAsync(0, CancellationToken.None)).Error);
        Assert.Equal("/lab-v2/api/v1/lab/mis/referrals", Assert.Single(lis.Calls).Path); // токен з кешу

        lis.CurrentToken = "t2"; // ЛІС відкликала сесію: 401 → новий вхід і повтор
        lis.Calls.Clear();
        var third = await sender.SendAsync(0, CancellationToken.None);
        Assert.Null(third.Error);
        Assert.Equal(2, lis.Logins);
        Assert.Equal("Bearer t2", lis.Calls.Last().Auth);
        Assert.Equal(MisAuthModes.StandLogin, sender.Client.Status(sender.Client.Org(null)).Mode);
        Assert.DoesNotContain("t2", System.Text.Json.JsonSerializer.Serialize(store.State));
    }

    [Fact]
    public async Task Without_service_employee_the_sender_explains_the_missing_setting_and_does_not_call_the_lis_api()
    {
        var (sender, _, lis) = Create();
        sender.Client.Org(null).Auth.EmployeeId = null;
        var rec = await sender.SendAsync(0, CancellationToken.None);
        Assert.Contains("службового співробітника", rec.Error);
        Assert.Equal(409, MisModule.StatusFor(rec));
        Assert.Empty(lis.Calls);
    }

    [Fact]
    public async Task Referral_from_the_catalog_uses_orderable_services_with_their_default_indicators()
    {
        var (sender, _, lis) = Create();
        var (items, error) = await sender.Client.CatalogAsync(sender.Client.Org(null), null, CancellationToken.None);
        Assert.Null(error);
        Assert.Equal(new[] { "A1", "B2" }, items.Select(i => i.Code));
        Assert.Equal(new[] { "WBC", "HGB" }, items[0].DefaultIndicators());
        Assert.Equal(new[] { "GLU", "LDL", "CHOL" }, items[1].DefaultIndicators());

        var rec = await sender.SendAsync(null, CancellationToken.None, new MisSendRequest { ServiceCodes = new() { "B2" }, Initiator = "operator" });
        Assert.Null(rec.Error);
        Assert.Equal(new[] { "B2" }, rec.Services);
        Assert.Equal("Біохімія", rec.Template);
        Assert.Equal("operator", rec.Source);

        var random = await sender.ProduceAsync(3, "auto", CancellationToken.None);
        Assert.All(random, r => Assert.Null(r.Error));
        Assert.All(random, r => Assert.All(r.Services, s => Assert.Contains(s, new[] { "A1", "B2" })));
        Assert.Contains(random, r => r.Department != null);
    }
}

/// <summary>Стенди за префіксом /lab-v2 з ключем оператора (як за nginx на стенді).</summary>
public sealed class PlatformSandboxFactory : WebApplicationFactory<SandboxProgram>
{
    public const string OperatorKey = "test-operator-key";
    public string? DatabaseConnectionString { get; init; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        var settings = new Dictionary<string, string?>
        {
            ["Sandbox:StateFile"] = "", ["Sandbox:Worker"] = "false", ["Sandbox:PathBase"] = "/lab-v2", ["Sandbox:OperatorKey"] = OperatorKey,
            ["Sandbox:TimeoutHoldSeconds"] = "0", ["Sandbox:Database:ConnectionString"] = DatabaseConnectionString ?? "", ["Logging:LogLevel:Default"] = "Warning"
        };
        foreach (var (k, v) in settings) builder.UseSetting(k, v);
    }
}

public class SandboxPlatformHostTests : IClassFixture<PlatformSandboxFactory>
{
    private readonly PlatformSandboxFactory _f;
    public SandboxPlatformHostTests(PlatformSandboxFactory f) => _f = f;

    private HttpClient Operator()
    {
        var c = _f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        c.DefaultRequestHeaders.Add(SandboxConsole.OperatorHeader, PlatformSandboxFactory.OperatorKey);
        return c;
    }

    private static HttpRequestMessage PbxRead(string? scenario = null)
    {
        var m = new HttpRequestMessage(HttpMethod.Get, "/lab-v2/pbx/api/v1/calls/no-such-call");
        m.Headers.Add("X-Api-Key", "any-key");
        m.Headers.Add("X-Request-Id", "corr-" + Guid.NewGuid().ToString("N")[..8]);
        if (scenario != null) m.Headers.Add(ScenarioEngine.HeaderName, scenario);
        return m;
    }

    [Fact]
    public async Task Console_behind_the_proxy_prefix_builds_links_from_the_prefix_and_requires_the_operator_key()
    {
        var anonymous = _f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var denied = await anonymous.GetAsync("/lab-v2/sandbox/");
        Assert.Equal(HttpStatusCode.Redirect, denied.StatusCode);
        Assert.Equal("/lab-v2/sandbox/login", denied.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/lab-v2/sandbox/api/scenarios")).StatusCode);

        var html = await Operator().GetStringAsync("/lab-v2/sandbox/");
        Assert.Contains("href=\"/lab-v2/sandbox/journal\"", html);
        Assert.Contains("href=\"/lab-v2/sandbox/mis\"", html);
        Assert.DoesNotContain("href=\"/sandbox/", html);

        foreach (var m in _f.Services.GetRequiredService<ModuleRegistry>().All)
        {
            var page = await Operator().GetAsync("/lab-v2/sandbox/" + m.Code);
            Assert.True(page.StatusCode == HttpStatusCode.OK, $"{m.Code}: {(int)page.StatusCode} {await page.Content.ReadAsStringAsync()}");
        }
        var mis = await Operator().GetStringAsync("/lab-v2/sandbox/mis");
        Assert.Contains("Надіслати направлення", mis);
        Assert.Contains("Лист призначень", mis);
        Assert.Contains("action=\"/lab-v2/sandbox/mis/send\"", mis);
    }

    [Fact]
    public async Task Next_request_rule_header_scenario_and_timeout_are_applied_and_journaled_with_correlation()
    {
        var op = Operator();
        var api = _f.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await api.SendAsync(PbxRead())).StatusCode);

        var rule = await op.PostAsJsonAsync("/lab-v2/sandbox/api/pbx/next", new { op = "calls.read", outcome = "error", http = 503, count = 1 });
        Assert.True(rule.IsSuccessStatusCode, await rule.Content.ReadAsStringAsync());
        var failing = PbxRead();
        var corr = failing.Headers.GetValues("X-Request-Id").Single();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await api.SendAsync(failing)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await api.SendAsync(PbxRead())).StatusCode); // правило разове

        Assert.Equal((HttpStatusCode)422, (await api.SendAsync(PbxRead("reject"))).StatusCode);
        Assert.Equal(HttpStatusCode.GatewayTimeout, (await api.SendAsync(PbxRead("timeout"))).StatusCode);

        await Json(await op.PostAsJsonAsync("/lab-v2/sandbox/api/pbx/mode", new { mode = "down" }));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await api.SendAsync(PbxRead())).StatusCode);
        await Json(await op.PostAsync("/lab-v2/sandbox/api/pbx/reset", null));
        Assert.Equal(HttpStatusCode.NotFound, (await api.SendAsync(PbxRead())).StatusCode);

        var journal = (await Json(await op.GetAsync("/lab-v2/sandbox/api/journal?module=pbx&corr=" + corr))).AsArray();
        var entry = Assert.Single(journal)!;
        Assert.Equal(503, entry["status"]!.GetValue<int>());
        Assert.Equal("calls.read", entry["operation"]!.GetValue<string>());
        Assert.Contains("Помилка сервісу", entry["scenario"]!.GetValue<string>());
        Assert.Equal("IN", entry["direction"]!.GetValue<string>());
    }

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode}: {text}");
        return JsonNode.Parse(text)!;
    }
}

public class SandboxDatabaseTests
{
    [Fact]
    public async Task Journal_and_state_live_in_a_separate_postgres_database_created_on_start()
    {
        var cs = TestDatabase.Owner("medlink_sbx_test_" + Guid.NewGuid().ToString("N")[..12]);
        try
        {
            using (var f = new PlatformSandboxFactory { DatabaseConnectionString = cs })
            {
                var db = f.Services.GetRequiredService<SandboxDatabase>();
                Assert.True(db.Enabled, db.LastError);
                var api = f.CreateClient();
                var m = new HttpRequestMessage(HttpMethod.Get, "/lab-v2/pbx/api/v1/calls/x");
                m.Headers.Add("X-Api-Key", "k");
                m.Headers.Add("X-Request-Id", "pg-corr-1");
                await api.SendAsync(m);
                f.Services.GetRequiredService<ScenarioEngine>().AddRule("pay", "*", ScenarioOutcomes.Down, 3);
                f.Services.GetRequiredService<SandboxStore>().Flush();
                var journal = f.Services.GetRequiredService<SandboxJournal>();
                await journal.FlushAsync();
                Assert.True(journal.Persistent);
                var found = await journal.QueryAsync(new JournalQuery { Correlation = "pg-corr-1", Take = 10 });
                Assert.Equal(404, Assert.Single(found).Status);
            }

            await using var conn = new NpgsqlConnection(cs);
            await conn.OpenAsync();
            await using (var q = new NpgsqlCommand("SELECT count(*) FROM sbx_exchange WHERE correlation_id = 'pg-corr-1' AND module = 'pbx'", conn))
                Assert.Equal(1L, (long)(await q.ExecuteScalarAsync())!);
            await using (var s = new NpgsqlCommand("SELECT data::text FROM sbx_state WHERE id = 'main'", conn))
                Assert.Contains("\"pay\"", (string)(await s.ExecuteScalarAsync())!);

            // стан переживає перезапуск: правила сценаріїв відновлюються з бази
            using var again = new PlatformSandboxFactory { DatabaseConnectionString = cs };
            Assert.Contains(again.Services.GetRequiredService<ScenarioEngine>().Rules("pay"), r => r.Outcome == ScenarioOutcomes.Down && r.Remaining == 3);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            TestDatabase.Drop(cs);
        }
    }
}
