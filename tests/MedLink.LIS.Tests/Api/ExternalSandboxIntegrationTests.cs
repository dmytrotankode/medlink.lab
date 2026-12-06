// Інтеграція ЛІС ↔ емулятор зовнішніх сервісів (tools/MedLink.ExternalSandbox): обидва застосунки в WebApplicationFactory,
// ЛІС ходить справжніми HTTP-клієнтами за адресами з конфігурації, емулятор відповідає за протоколами сервісів і шле зворотні виклики в ЛІС.
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using MedLink.ExternalSandbox;
using MedLink.ExternalSandbox.Modules;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services.Cash.External;
using MedLink.LIS.Api.Services.Ehealth;
using MedLink.LIS.Api.Services.Integrations;
using MedLink.LIS.Api.Services.Notifications;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MedLink.LIS.Tests.Api;

/// <summary>Передає запити іменованого HttpClient у TestServer іншого застосунку (адреса з конфігурації, хост ігнорується).</summary>
internal sealed class ForwardingHandler : HttpMessageHandler
{
    private readonly Func<HttpMessageHandler> _target;
    public ForwardingHandler(Func<HttpMessageHandler> target) => _target = target;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => new HttpMessageInvoker(_target(), false).SendAsync(request, ct);
}

public sealed class SandboxFactory : WebApplicationFactory<SandboxProgram>
{
    public const string MerchantToken = "test-merchant-token";
    public const string CallbackSecret = "test-callback-secret";
    public const string PinCode = "1234";
    public const string ClinicToken = "test-clinic-token";
    public const string AccountingKey = "test-accounting-key";
    public const string MisSecret = "test-mis-secret";
    public const string PbxKey = "test-pbx-key";
    public const string TurboSmsToken = "test-turbosms-token";
    public const string ViberToken = "test-viber-token";
    public const string TelegramToken = "123456789:TEST-telegram-token";
    public const string TelegramSecret = "test-telegram-webhook-secret";
    public const string ImapPassword = "test-imap-password";

    public Func<HttpMessageHandler>? Lis { get; set; }
    public string? GatewayConnectionString { get; set; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        var settings = new Dictionary<string, string?>
        {
            ["Sandbox:StateFile"] = "", ["Sandbox:Worker"] = "true", ["Sandbox:TickMs"] = "100",
            ["Sandbox:Pay:MerchantToken"] = MerchantToken, ["Sandbox:Pay:CallbackSecret"] = CallbackSecret, ["Sandbox:Pay:TerminalApproveSeconds"] = "0",
            ["Sandbox:Prro:PinCode"] = PinCode,
            ["Sandbox:Ehealth:JobPendingPolls"] = "0",
            ["Sandbox:Insurance:ClientTokens:0"] = ClinicToken, ["Sandbox:Insurance:DecisionSeconds"] = "0", ["Sandbox:Insurance:RegistrySeconds"] = "0",
            ["Sandbox:Accounting:ApiKey"] = AccountingKey, ["Sandbox:Accounting:PostSeconds"] = "0",
            ["Sandbox:Mis:WebhookSecret"] = MisSecret, ["Sandbox:Mis:LisBaseUrl"] = "http://lis.test", ["Sandbox:Mis:LisHeaders:" + TestAuthHandler.Header] = LisApiFactory.AdminIdentityUserId,
            ["Sandbox:Mis:PatientId"] = "0b000000-0000-0000-0000-000000000004",
            ["Sandbox:Gateway:ConnectionString"] = GatewayConnectionString ?? "", ["Sandbox:Gateway:PollSeconds"] = "3600",
            ["Sandbox:Pbx:ApiKey"] = PbxKey, ["Sandbox:Pbx:RingSeconds"] = "1",
            ["Sandbox:Notify:TurboSmsToken"] = TurboSmsToken, ["Sandbox:Notify:ViberToken"] = ViberToken, ["Sandbox:Notify:TelegramToken"] = TelegramToken,
            ["Sandbox:Notify:TelegramWebhookSecret"] = TelegramSecret, ["Sandbox:Notify:LisBaseUrl"] = "http://lis.test", ["Sandbox:Notify:DeliverySeconds"] = "0",
            ["Sandbox:Notify:Imap:Enabled"] = "true", ["Sandbox:Notify:Imap:Port"] = "0", ["Sandbox:Notify:Imap:Password"] = ImapPassword,
            ["Logging:LogLevel:Default"] = "Warning"
        };
        foreach (var (k, v) in settings) builder.UseSetting(k, v);
        builder.ConfigureTestServices(s => s.AddHttpClient(Outbound.ClientName).ConfigurePrimaryHttpMessageHandler(() => new ForwardingHandler(() => Lis!())));
    }
}

public sealed class ExternalSandboxLisFactory : LisApiFactory
{
    public Func<HttpMessageHandler>? Sandbox { get; set; }
    public static readonly string PrroLicense = "test-license-" + Guid.NewGuid().ToString("N")[..8];

    protected override IEnumerable<KeyValuePair<string, string?>> ExtraSettings => new Dictionary<string, string?>
    {
        ["Lab:Cash:Pos:Provider"] = "ACQUIRING",
        ["Lab:Cash:Pos:BaseUrl"] = "http://sandbox.test/pay",
        ["Lab:Cash:Pos:ApiKey"] = SandboxFactory.MerchantToken,
        ["Lab:Cash:Pos:CallbackSecret"] = SandboxFactory.CallbackSecret,
        ["Lab:Cash:Pos:CallbackBaseUrl"] = "http://lis.test",
        ["Lab:Cash:Pos:Registers:KT1"] = "T-0001",
        ["Lab:Cash:Pos:StatusPollSeconds"] = "0",
        ["Lab:Cash:Pos:MaxWaitSeconds"] = "10",
        ["Lab:Integrations:Insurance:Insurers:INGO-BASIC:BaseUrl"] = "http://sandbox.test/insurance",
        ["Lab:Integrations:Insurance:Insurers:INGO-BASIC:ClientToken"] = SandboxFactory.ClinicToken,
        ["Lab:Integrations:Accounting:BaseUrl"] = "http://sandbox.test/accounting",
        ["Lab:Integrations:Accounting:ApiKey"] = SandboxFactory.AccountingKey,
        ["Lab:Integrations:Accounting:Format"] = "XML",
        ["Lab:Integrations:Accounting:OrganizationEdrpou"] = "38800112",
        ["Lab:Cash:Fiscal:Provider"] = "CHECKBOX",
        ["Lab:Cash:Fiscal:BaseUrl"] = "http://sandbox.test/prro",
        ["Lab:Cash:Fiscal:LicenseKey"] = PrroLicense,
        ["Lab:Cash:Fiscal:CashierPinCode"] = SandboxFactory.PinCode,
        ["Lab:Cash:Fiscal:PollDelayMs"] = "100",
        ["Lab:StandConsole:Enabled"] = "true",
        ["Lab:StandConsole:SandboxUrl"] = "http://sandbox.test",
        // події ЛІС → МІС ідуть у приймач МІС стенду (воркер у Testing вимкнено — тести запускають прохід доставки самі)
        ["MisDelivery:Mode"] = "Webhook",
        ["MisDelivery:Url"] = "http://sandbox.test/mis/events",
        ["MisDelivery:Secret"] = SandboxFactory.MisSecret,
        ["MisDelivery:AllowHttp"] = "true",
        ["MisDelivery:AllowInternal"] = "true",
        ["MisDelivery:BackoffBaseSeconds"] = "1",
        // АТС і повідомлення пацієнтам — модулі /pbx і /notify пісочниці (справжні клієнти ЛІС: DutyService, TurboSMS, Viber, Telegram)
        ["Lab:Integrations:Pbx:BaseUrl"] = "http://sandbox.test/pbx/api/v1",
        ["Lab:Integrations:Pbx:ApiKey"] = SandboxFactory.PbxKey,
        ["Lab:Integrations:Pbx:Extension"] = "101",
        ["Notify:Sms:Provider"] = "TurboSms", ["Notify:Sms:Url"] = "http://sandbox.test/notify/turbosms",
        ["Notify:Sms:ApiKey"] = SandboxFactory.TurboSmsToken, ["Notify:Sms:Sender"] = "MedLink",
        ["Notify:Viber:Provider"] = "ViberBot", ["Notify:Viber:Url"] = "http://sandbox.test/notify/viber/pa",
        ["Notify:Viber:ApiKey"] = SandboxFactory.ViberToken, ["Notify:Viber:Sender"] = "MedLink Lab",
        ["Notify:Telegram:Provider"] = "TelegramBot", ["Notify:Telegram:Url"] = "http://sandbox.test/notify/telegram",
        ["Notify:Telegram:ApiKey"] = SandboxFactory.TelegramToken, ["Notify:Telegram:WebhookSecret"] = SandboxFactory.TelegramSecret,
        ["Notify:Telegram:BotUsername"] = "medlink_lab_sandbox_bot"
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(s =>
        {
            s.AddHttpClient(ExternalHttp.ClientName).ConfigurePrimaryHttpMessageHandler(() => new ForwardingHandler(() => Sandbox!()));
            s.AddHttpClient(MisDeliveryEngine.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => new ForwardingHandler(() => Sandbox!()));
            s.AddHttpClient(HttpChannelProviderBase.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => new ForwardingHandler(() => Sandbox!()));
        });
    }
}

/// <summary>Пара ЛІС + емулятор і окрема база з чергою ehe_outbox (контракт розд. 19) для шлюзу MedLink.</summary>
public sealed class ExternalSandboxFixture : IDisposable
{
    public ExternalSandboxLisFactory Lis { get; } = new();
    public SandboxFactory Sandbox { get; } = new();
    public string GatewayDb { get; }

    public ExternalSandboxFixture()
    {
        GatewayDb = CreateGatewayDatabase(Lis.OwnerConnectionString);
        Sandbox.GatewayConnectionString = GatewayDb;
        Sandbox.Lis = () => Lis.Server.CreateHandler();
        Lis.Sandbox = () => Sandbox.Server.CreateHandler();
        _ = Lis.Server;
        _ = Sandbox.Server;
    }

    private static string CreateGatewayDatabase(string ownerConnectionString)
    {
        var name = "medlink_gw_test_" + Guid.NewGuid().ToString("N");
        using (var c = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(ownerConnectionString) { Database = "postgres", Pooling = false }.ConnectionString))
        {
            c.Open();
            using var cmd = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", c);
            cmd.ExecuteNonQuery();
        }
        var cs = new NpgsqlConnectionStringBuilder(ownerConnectionString) { Database = name }.ConnectionString;
        using var conn = new NpgsqlConnection(cs);
        conn.Open();
        using var ddl = new NpgsqlCommand("""
            CREATE TABLE ehe_outbox (
              id varchar(64) PRIMARY KEY, tenant_id uuid NOT NULL, kind varchar(16) NOT NULL, entity_id varchar(64), order_id varchar(64), idempotency_key varchar(200),
              payload text NOT NULL, status varchar(16) NOT NULL, attempts integer NOT NULL DEFAULT 0, poll_attempts integer NOT NULL DEFAULT 0, next_attempt_at timestamp,
              locked_by varchar(64), locked_until timestamp, job_id varchar(128), error_code varchar(32), last_error varchar(1024), done_at timestamp,
              created_on timestamp NOT NULL DEFAULT now(), updated_at timestamp NOT NULL DEFAULT now())
            """, conn);
        ddl.ExecuteNonQuery();
        return cs;
    }

    public void Dispose()
    {
        Sandbox.Dispose();
        Lis.Dispose();
        TestDatabase.Drop(GatewayDb);
    }
}

public class ExternalSandboxIntegrationTests : IClassFixture<ExternalSandboxFixture>
{
    private const string Base = "/api/v1/lab";
    private readonly ExternalSandboxFixture _x;
    private ExternalSandboxLisFactory Lis => _x.Lis;
    public ExternalSandboxIntegrationTests(ExternalSandboxFixture x) => _x = x;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static async Task Problem(HttpResponseMessage r, HttpStatusCode status, string? code = null)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == status, $"{(int)status} expected, {(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        if (code != null) Assert.Equal(code, JsonNode.Parse(text)!["code"]!.GetValue<string>());
    }

    private static string S(JsonNode? n) => n!.GetValue<string>();
    private static decimal D(JsonNode? n) => n!.GetValue<decimal>();

    private static async Task<T> Eventually<T>(Func<Task<T>> probe, Func<T, bool> done, string what)
    {
        var until = DateTime.UtcNow.AddSeconds(15);
        while (true)
        {
            var v = await probe();
            if (done(v)) return v;
            if (DateTime.UtcNow > until) throw new TimeoutException(what);
            await Task.Delay(100);
        }
    }

    private async Task<HttpClient> AdminWithFinanceAsync()
    {
        var admin = Lis.As(DemoDataSeeder.Admin);
        await Json(await admin.PutAsJsonAsync($"{Base}/settings/lab", new { modules = new Dictionary<string, bool> { ["finance"] = true } }));
        return admin;
    }

    private Task<T> InTenant<T>(Func<IServiceProvider, LisDbContext, Task<T>> body) => Task.Run(async () =>
    {
        using var scope = Lis.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        using var tenant = TestTenantScope.Enter(db, Lis.TenantId);
        return await body(scope.ServiceProvider, db);
    });

    [Fact]
    public async Task Status_shows_configured_services_without_technical_keys()
    {
        var status = await Json(await Lis.As(DemoDataSeeder.Admin).GetAsync($"{Base}/integrations/status"));
        Assert.True(status["payment"]!["configured"]!.GetValue<bool>());
        Assert.Contains("KT1", status["payment"]!["terminalRegisters"]!.AsArray().Select(S));
        Assert.True(status["prro"]!["configured"]!.GetValue<bool>());
        Assert.Contains("INGO-BASIC", status["insurance"]!["payers"]!.AsArray().Select(S));
        Assert.True(status["accounting"]!["configured"]!.GetValue<bool>());
        var text = status.ToJsonString();
        Assert.DoesNotContain(SandboxFactory.MerchantToken, text);
        Assert.DoesNotContain(SandboxFactory.ClinicToken, text);
        Assert.DoesNotContain("sandbox.test", text);
    }

    [Fact]
    public async Task Card_payment_through_the_cash_desk_goes_to_the_terminal_is_confirmed_by_a_signed_callback_and_decline_is_not_registered()
    {
        var admin = await AdminWithFinanceAsync();
        var register = await Json(await admin.PostAsJsonAsync($"{Base}/cash/registers", new { code = "KT1", name = "Каса з терміналом", fiscalMode = "NONE" }));
        var registerId = S(register["id"]);
        var order = await Json(await admin.PostAsJsonAsync($"{Base}/orders", new { patientId = "0b000000-0000-0000-0000-000000000004", testIds = new[] { "GLU", "CHOL" } }));
        var orderId = S(order["id"]);

        await Problem(await admin.PostAsJsonAsync($"{Base}/orders/{orderId}/payments", new { registerId, amount = 20, method = "CARD" }), HttpStatusCode.Conflict, "NO_OPEN_SHIFT");
        await Json(await admin.PostAsJsonAsync($"{Base}/cash/registers/{registerId}/shifts", new { openingCash = 0 }));

        var bill = await Json(await admin.PostAsJsonAsync($"{Base}/orders/{orderId}/payments", new { registerId, amount = 20, method = "CARD" }));
        Assert.Equal(20m, D(bill["paidAmount"]));
        var payment = await InTenant((_, db) => db.Payments.AsNoTracking().SingleAsync(p => p.OrderId == orderId));
        Assert.Equal("CARD", payment.Method);
        Assert.Equal(registerId, payment.RegisterId);
        Assert.False(string.IsNullOrEmpty(payment.TerminalAuthCode));
        Assert.False(string.IsNullOrEmpty(payment.TerminalRrn));

        var purchase = await InTenant((_, db) => db.IntegrationExchanges.AsNoTracking().SingleAsync(x => x.Operation == ExchangeOperations.PosPurchase && x.Status == ExchangeStatuses.Done));
        Assert.Equal(20m, purchase.Amount);
        var callback = await Eventually(() => InTenant((_, db) => db.IntegrationExchanges.AsNoTracking().FirstOrDefaultAsync(x => x.Operation == ExchangeOperations.PaymentCallback && x.ExternalId == purchase.ExternalId)),
            c => c != null, "callback еквайра не надійшов");
        Assert.Equal("success", callback!.ResultCode);
        Assert.Equal(purchase.ExternalRef, callback.ExternalRef);

        var declinedResponse = await admin.PostAsJsonAsync($"{Base}/orders/{orderId}/payments", new { registerId, amount = 10.13m, method = "CARD" });
        var declinedText = await declinedResponse.Content.ReadAsStringAsync();
        await Problem(declinedResponse, HttpStatusCode.Conflict, "TERMINAL_DECLINED");
        Assert.Equal(1, await InTenant((_, db) => db.Payments.AsNoTracking().CountAsync(p => p.OrderId == orderId)));
        var purchases = await InTenant((_, db) => db.IntegrationExchanges.AsNoTracking().Where(x => x.Operation == ExchangeOperations.PosPurchase).ToListAsync());
        Assert.True(purchases.Any(x => x.Status == ExchangeStatuses.Failed && x.ResultCode == "59"),
            declinedText + " :: " + string.Join("; ", purchases.Select(x => $"{x.Status}/{x.ResultCode}/{x.Amount}/{x.ResultText}")));

        var refund = await InTenant((sp, _) => sp.GetRequiredService<PosTerminalClient>().RefundAsync("KT1", 5m, "повернення", purchase.ExternalRef));
        Assert.True(refund.Approved, refund.Error);

        var unsigned = new StringContent("""{"paymentId":"pay_x","status":"success"}""", Encoding.UTF8, "application/json");
        await Problem(await Lis.CreateClient().PostAsync($"{Base}/integrations/callbacks/payments/{Lis.TenantId}", unsigned), HttpStatusCode.Unauthorized);
        await Problem(await admin.PostAsJsonAsync($"{Base}/orders/{orderId}/payments", new { registerId = "NO-SUCH", amount = 1, method = "CARD" }), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Prro_fiscalizes_sale_and_return_idempotently_and_closes_the_shift_with_z_report()
    {
        var sale = new PrroSale("KP1", "SALE", 125.50m, "CASH", "ORD-PRRO-1", "Q-2026-00001", Guid.NewGuid().ToString());
        var first = await InTenant((sp, _) => sp.GetRequiredService<PrroCheckboxClient>().FiscalizeAsync(sale));
        Assert.Equal("FISCALIZED", first.Status);
        Assert.False(string.IsNullOrEmpty(first.FiscalCode));
        Assert.Contains(first.FiscalCode!, first.CheckUrl);
        var again = await InTenant((sp, _) => sp.GetRequiredService<PrroCheckboxClient>().FiscalizeAsync(sale));
        Assert.Equal(first.FiscalCode, again.FiscalCode);

        var retPaymentId = Guid.NewGuid().ToString();
        var ret = await InTenant((sp, _) => sp.GetRequiredService<PrroCheckboxClient>().FiscalizeAsync(new PrroSale("KP1", "REFUND", 25.50m, "CARD", "ORD-PRRO-1", "Q-2026-00002", retPaymentId)));
        Assert.Equal("FISCALIZED", ret.Status);

        var z = await InTenant((sp, _) => sp.GetRequiredService<PrroCheckboxClient>().CloseShiftAsync("KP1"));
        Assert.Null(z.Error);
        Assert.False(string.IsNullOrEmpty(z.FiscalCode));
        Assert.Equal(125.50m, z.SellSum);
        Assert.Equal(25.50m, z.ReturnSum);
        Assert.Equal(2, z.Receipts);
        Assert.Equal(3, await InTenant((_, db) => db.IntegrationExchanges.AsNoTracking().CountAsync(x => x.System == ExchangeSystems.Prro && x.Status == ExchangeStatuses.Done && (x.EntityId == sale.PaymentId || x.EntityId == retPaymentId))));
    }

    [Fact]
    public async Task Cash_register_with_checkbox_prro_opens_fiscal_shift_fiscalizes_payment_and_closes_with_z_report()
    {
        var admin = await AdminWithFinanceAsync();
        var adapters = await Json(await admin.GetAsync($"{Base}/cash/adapters"));
        Assert.Contains(adapters.AsArray(), a => S(a!["code"]) == "CHECKBOX" && a["configured"]!.GetValue<bool>());
        var register = await Json(await admin.PostAsJsonAsync($"{Base}/cash/registers", new { code = "KP2", name = "Каса з ПРРО", fiscalMode = "PRRO", fiscalNumber = "4000123456", adapterCode = "CHECKBOX" }));
        var registerId = S(register["id"]);
        var shift = await Json(await admin.PostAsJsonAsync($"{Base}/cash/registers/{registerId}/shifts", new { openingCash = 0 }));
        Assert.Equal("OPENED", S(shift["fiscalShiftStatus"]));
        var order = await Json(await admin.PostAsJsonAsync($"{Base}/orders", new { patientId = "0b000000-0000-0000-0000-000000000004", testIds = new[] { "GLU" } }));
        var orderId = S(order["id"]);
        await Json(await admin.PostAsJsonAsync($"{Base}/orders/{orderId}/payments", new { registerId, amount = 15, method = "CASH" }));
        var receipt = await InTenant((_, db) => db.FiscalReceipts.AsNoTracking().Join(db.Payments.Where(p => p.OrderId == orderId), r => r.PaymentId, p => p.Id, (r, _) => r).SingleAsync());
        Assert.Equal("FISCALIZED", receipt.Status);
        Assert.False(string.IsNullOrEmpty(receipt.FiscalNumber));
        Assert.Equal("CHECKBOX", receipt.AdapterCode);
        var closed = await Json(await admin.PostAsJsonAsync($"{Base}/cash/shifts/{S(shift["id"])}/close", new { actualCash = 15 }));
        Assert.Equal("CLOSED", S(closed["fiscalShiftStatus"]));
        Assert.False(string.IsNullOrEmpty(S(closed["fiscalShiftReport"])));
    }

    private static EhealthClient Ehealth(HttpMessageHandler sandbox)
    {
        var o = new EhealthOptions
        {
            Mode = EhealthModes.MedLinkProxy,
            Proxy = new EhealthProxyOptions { BaseUrl = "http://sandbox.test/ehealth/", ServiceUserId = "4f9a0000-0000-4000-8000-000000000002", Operations = new EhealthOperationFlags { SearchRead = true, Use = true, Complete = true, SubmitDr = true, CancelDr = true, Specimen = true } },
            Http = new EhealthHttpOptions { MaxRetries = 1, RetryBaseDelayMs = 1, TimeoutSeconds = 10, SyncJobWaitSeconds = 5, SyncJobPollDelaysMs = new[] { 50 } }
        };
        return new EhealthClient(new EhealthContractTests.StubFactory(sandbox, "http://sandbox.test/ehealth/"), o, new EhealthContractTests.CapturingLog(), new StaticEhealthTokenProvider(o), null, null, new FixedEhealthIdentity("lis-client"));
    }

    private static string SignedPackage(string reportId, string serviceRequestId, string status = "final")
    {
        var package = new JsonObject
        {
            ["diagnostic_report"] = new JsonObject
            {
                ["id"] = reportId, ["status"] = status, ["issued"] = DateTime.UtcNow.AddMinutes(-5).ToString("o"),
                ["based_on"] = new JsonObject { ["identifier"] = new JsonObject { ["type"] = new JsonObject { ["coding"] = new JsonArray(new JsonObject { ["system"] = "eHealth/resources", ["code"] = "service_request" }) }, ["value"] = serviceRequestId } },
                ["code"] = new JsonObject { ["identifier"] = new JsonObject { ["type"] = new JsonObject { ["coding"] = new JsonArray(new JsonObject { ["system"] = "eHealth/resources", ["code"] = "service" }) }, ["value"] = "LAB-CBC" } },
                ["category"] = new JsonArray(new JsonObject { ["coding"] = new JsonArray(new JsonObject { ["system"] = "eHealth/diagnostic_report_categories", ["code"] = "laboratory" }) }),
                ["recorded_by"] = new JsonObject { ["identifier"] = new JsonObject { ["value"] = "4f9a0000-0000-4000-8000-000000000002" } }
            },
            ["observations"] = new JsonArray(new JsonObject
            {
                ["id"] = Guid.NewGuid().ToString(), ["status"] = "valid",
                ["code"] = new JsonObject { ["coding"] = new JsonArray(new JsonObject { ["system"] = "eHealth/LOINC/observation_codes", ["code"] = "718-7" }) },
                ["value_quantity"] = new JsonObject { ["value"] = 135, ["unit"] = "g/L" }
            })
        };
        return EhealthMockSigner.Sign(Encoding.UTF8.GetBytes(package.ToJsonString()));
    }

    [Fact]
    public async Task Ehealth_proxy_contract_referral_use_signed_package_job_and_completion()
    {
        var c = Ehealth(_x.Sandbox.Server.CreateHandler());
        var sr = Assert.Single(await c.SearchServiceRequestsAsync("0003-2026-D2X7"));
        Assert.Equal("LAB-CBC", sr.ServiceCode);
        Assert.True((await c.WaitForJobAsync(await c.UseServiceRequestAsync(sr.Id, "4f9a0000-0000-4000-8000-000000000002", "le-0001"))).IsProcessed);

        var reportId = Guid.NewGuid().ToString();
        var submitted = await c.WaitForJobAsync(await c.SubmitDiagnosticReportPackageAsync(sr.PatientId!, SignedPackage(reportId, sr.Id)));
        Assert.True(submitted.IsProcessed);
        Assert.Equal("final", (await c.GetDiagnosticReportAsync(sr.PatientId!, reportId))!.Status);

        var dup = await Assert.ThrowsAsync<EhealthException>(() => c.SubmitDiagnosticReportPackageAsync(sr.PatientId!, SignedPackage(reportId, sr.Id)));
        Assert.Equal(EhealthErrorKind.Conflict, dup.Kind);
        var invalid = await Assert.ThrowsAsync<EhealthException>(() => c.SubmitDiagnosticReportPackageAsync(sr.PatientId!, Convert.ToBase64String(Encoding.UTF8.GetBytes("not a cms"))));
        Assert.Equal(EhealthErrorKind.Validation, invalid.Kind);

        Assert.True((await c.WaitForJobAsync(await c.CompleteServiceRequestAsync(sr.Id, "diagnostic_report", reportId))).IsProcessed);
        Assert.Equal("completed", (await c.GetServiceRequestAsync(sr.Id))!.Status);
    }

    private async Task<string> OutboxAsync(string kind, JsonObject payload)
    {
        var id = Guid.NewGuid().ToString();
        await using var conn = new NpgsqlConnection(_x.GatewayDb);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("INSERT INTO ehe_outbox (id, tenant_id, kind, payload, status) VALUES (@id, @t, @k, @p, 'NEW')", conn);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("t", Guid.Parse(Lis.TenantId));
        cmd.Parameters.AddWithValue("k", kind);
        cmd.Parameters.AddWithValue("p", payload.ToJsonString());
        await cmd.ExecuteNonQueryAsync();
        return id;
    }

    private async Task<(string Status, string? ErrorCode, string? Error, string? JobId)> OutboxRowAsync(string id)
    {
        await using var conn = new NpgsqlConnection(_x.GatewayDb);
        await conn.OpenAsync();
        await using (var due = new NpgsqlCommand("UPDATE ehe_outbox SET next_attempt_at = NULL WHERE id = @id", conn)) { due.Parameters.AddWithValue("id", id); await due.ExecuteNonQueryAsync(); }
        await _x.Sandbox.Services.GetRequiredService<EheOutboxGateway>().RunOnceAsync(CancellationToken.None);
        await using var q = new NpgsqlCommand("SELECT status, error_code, last_error, job_id FROM ehe_outbox WHERE id = @id", conn);
        q.Parameters.AddWithValue("id", id);
        await using var rd = await q.ExecuteReaderAsync();
        await rd.ReadAsync();
        return (rd.GetString(0), rd.IsDBNull(1) ? null : rd.GetString(1), rd.IsDBNull(2) ? null : rd.GetString(2), rd.IsDBNull(3) ? null : rd.GetString(3));
    }

    [Fact]
    public async Task Medlink_gateway_processes_ehe_outbox_rows_by_the_contract()
    {
        var c = Ehealth(_x.Sandbox.Server.CreateHandler());
        var sr = Assert.Single(await c.SearchServiceRequestsAsync("0002-2026-K4P9"));
        var reportId = Guid.NewGuid().ToString();
        var common = new JsonObject { ["patientId"] = sr.PatientId, ["legalEntityId"] = "le-0001", ["userId"] = DemoDataSeeder.Pathologist };

        var submit = await OutboxAsync("SUBMIT_DR", new JsonObject { ["patientId"] = sr.PatientId, ["legalEntityId"] = "le-0001", ["userId"] = DemoDataSeeder.Pathologist, ["reportId"] = reportId, ["serviceRequestId"] = sr.Id, ["signedData"] = SignedPackage(reportId, sr.Id) });
        var row = await Eventually(() => OutboxRowAsync(submit), r => r.Status is "DONE" or "FAILED" or "DEAD", "SUBMIT_DR не оброблено");
        Assert.Equal("DONE", row.Status);
        Assert.NotNull(row.JobId);

        var complete = await OutboxAsync("COMPLETE_SR", new JsonObject { ["patientId"] = sr.PatientId, ["legalEntityId"] = "le-0001", ["userId"] = DemoDataSeeder.Pathologist, ["reportId"] = reportId, ["serviceRequestId"] = sr.Id });
        Assert.Equal("DONE", (await Eventually(() => OutboxRowAsync(complete), r => r.Status is "DONE" or "FAILED" or "DEAD", "COMPLETE_SR не оброблено")).Status);
        Assert.Equal("completed", (await c.GetServiceRequestAsync(sr.Id))!.Status);

        var duplicate = await OutboxAsync("SUBMIT_DR", new JsonObject { ["patientId"] = sr.PatientId, ["legalEntityId"] = "le-0001", ["userId"] = DemoDataSeeder.Pathologist, ["reportId"] = reportId, ["signedData"] = SignedPackage(reportId, sr.Id) });
        var conflict = await Eventually(() => OutboxRowAsync(duplicate), r => r.Status != "NEW", "дубль не оброблено");
        Assert.Equal(("FAILED", "CONFLICT"), (conflict.Status, conflict.ErrorCode));
        Assert.False(string.IsNullOrEmpty(conflict.Error));

        var noEntity = await OutboxAsync("SUBMIT_DR", new JsonObject { ["patientId"] = sr.PatientId, ["userId"] = DemoDataSeeder.Pathologist, ["signedData"] = SignedPackage(Guid.NewGuid().ToString(), sr.Id) });
        Assert.Equal(("FAILED", "CONFIG"), await Eventually(async () => { var r = await OutboxRowAsync(noEntity); return (r.Status, r.ErrorCode); }, r => r.Status != "NEW", "CONFIG"));
        var noUser = await OutboxAsync("CREATE_SPEC", new JsonObject { ["patientId"] = sr.PatientId, ["legalEntityId"] = "le-0001" });
        Assert.Equal(("FAILED", "AUTH"), await Eventually(async () => { var r = await OutboxRowAsync(noUser); return (r.Status, r.ErrorCode); }, r => r.Status != "NEW", "AUTH"));
        var broken = await OutboxAsync("SUBMIT_DR", new JsonObject { ["patientId"] = sr.PatientId, ["legalEntityId"] = "le-0001", ["userId"] = DemoDataSeeder.Pathologist, ["signedData"] = "AAAA" });
        Assert.Equal(("FAILED", "VALIDATION"), await Eventually(async () => { var r = await OutboxRowAsync(broken); return (r.Status, r.ErrorCode); }, r => r.Status != "NEW", "VALIDATION"));
        _ = common;
    }

    [Fact]
    public async Task Insurer_checks_policy_approves_guarantee_letter_and_returns_act_for_the_registry()
    {
        var admin = await AdminWithFinanceAsync();
        const string patient = "0b000000-0000-0000-0000-000000000002";
        var insurance = (await Json(await admin.GetAsync($"{Base}/patients/{patient}/insurances"))).AsArray().First(i => S(i!["policyNumber"]) == "IN-2026-55410")!;
        var insuranceId = S(insurance["id"]);

        var check = await Json(await admin.PostAsync($"{Base}/patients/{patient}/insurances/{insuranceId}/check", null));
        Assert.Equal("VALID", S(check["status"]));
        Assert.Equal("Чинний", S(check["statusLabel"]));
        Assert.Equal(150m, D(check["franchiseAmount"]));
        Assert.Contains((await Json(await admin.GetAsync($"{Base}/patients/{patient}/insurances/checks"))).AsArray(), x => S(x!["insuranceId"]) == insuranceId);

        var payerId = await InTenant((_, db) => db.Payers.AsNoTracking().Where(p => p.Code == "INGO-BASIC").Select(p => p.Id).SingleAsync());
        var pa = await Json(await admin.PostAsJsonAsync($"{Base}/preauths", new { payerId, patientId = patient, patientInsuranceId = insuranceId, testIds = new[] { "GLU", "CREAT" } }));
        var preauthId = S(pa["id"]);
        var sent = await Json(await admin.PostAsync($"{Base}/preauths/{preauthId}/send-to-insurer", null));
        Assert.Equal("PENDING", S(sent["exchange"]!["status"]));
        var guaranteeId = S(sent["exchange"]!["externalId"]);
        Assert.Equal("REQUESTED", S((await Json(await admin.PostAsync($"{Base}/preauths/{preauthId}/sync-insurer", null)))["preauth"]!["status"]));

        await Json(await _x.Sandbox.CreateClient().PostAsJsonAsync($"/insurance/v1/guarantees/{guaranteeId}/decision", new { decision = "APPROVED" }));
        var synced = await Json(await admin.PostAsync($"{Base}/preauths/{preauthId}/sync-insurer", null));
        Assert.Equal("APPROVED", S(synced["preauth"]!["status"]));
        var letter = S(synced["preauth"]!["authorizationNumber"]);
        Assert.StartsWith("ГЛ-", letter);
        Assert.Equal("DONE", S(synced["exchange"]!["status"]));

        var rejectedPa = await Json(await admin.PostAsJsonAsync($"{Base}/preauths", new { payerId, patientId = patient, testIds = new[] { "GLU" } }));
        var rejectedSent = await Json(await admin.PostAsync($"{Base}/preauths/{S(rejectedPa["id"])}/send-to-insurer", null));
        await Json(await _x.Sandbox.CreateClient().PostAsJsonAsync($"/insurance/v1/guarantees/{S(rejectedSent["exchange"]!["externalId"])}/decision", new { decision = "REJECTED", reasonText = "Послуга не входить до програми" }));
        var rj = await Json(await admin.PostAsync($"{Base}/preauths/{S(rejectedPa["id"])}/sync-insurer", null));
        Assert.Equal("REJECTED", S(rj["preauth"]!["status"]));
        Assert.Equal("Послуга не входить до програми", S(rj["preauth"]!["rejectReason"]));

        var order = await Json(await admin.PostAsJsonAsync($"{Base}/orders", new { patientId = patient, payerId = "INGO-BASIC", authorizationNumber = letter, profileIds = new[] { "PROF_URINE" } }));
        var invoice = await Json(await admin.PostAsync($"{Base}/orders/{S(order["id"])}/invoice", null));
        var invoiceId = S(invoice["id"]);
        var registry = await Json(await admin.PostAsync($"{Base}/invoices/{invoiceId}/registry", null));
        Assert.Equal("PENDING", S(registry["exchange"]!["status"]));
        var act = await Eventually(async () => await Json(await admin.PostAsync($"{Base}/invoices/{invoiceId}/registry/sync", null)), r => S(r["exchange"]!["status"]) == "DONE", "акт страхової не отримано");
        Assert.StartsWith("АКТ-", S(act["exchange"]!["externalRef"]));
        Assert.Equal(D(invoice["amount"]), D(act["exchange"]!["amount"]));

        var exchange = (await Json(await admin.GetAsync($"{Base}/integrations/exchange?system=INSURANCE"))).AsArray();
        Assert.Contains(exchange, x => S(x!["operation"]) == "REGISTRY" && S(x["status"]) == "DONE");
        Assert.DoesNotContain(SandboxFactory.ClinicToken, exchange.ToJsonString());
    }

    [Fact]
    public async Task Accounting_package_is_sent_posted_and_confirms_the_finance_export()
    {
        var admin = await AdminWithFinanceAsync();
        var register = await Json(await admin.PostAsJsonAsync($"{Base}/cash/registers", new { code = "KB1", name = "Каса бухгалтерії", fiscalMode = "NONE" }));
        await Json(await admin.PostAsJsonAsync($"{Base}/cash/registers/{S(register["id"])}/shifts", new { openingCash = 0 }));
        var order = await Json(await admin.PostAsJsonAsync($"{Base}/orders", new { patientId = "0b000000-0000-0000-0000-000000000005", testIds = new[] { "GLU" } }));
        await Json(await admin.PostAsJsonAsync($"{Base}/orders/{S(order["id"])}/payments", new { amount = 40, method = "CASH", registerId = S(register["id"]) }));
        var exp = await Json(await admin.PostAsJsonAsync($"{Base}/finance/exports", new { from = DateTime.UtcNow.AddDays(-1), to = DateTime.UtcNow.AddMinutes(1) }));
        var exportId = S(exp["id"]);

        var xml = await admin.GetStringAsync($"{Base}/finance/exports/{exportId}/file");
        Assert.Contains("urn:medlink:lis:accounting-exchange:1.0", xml);
        Assert.Contains(S(exp["number"]), xml);
        var csv = await admin.GetStringAsync($"{Base}/finance/exports/{exportId}/file?format=CSV");
        Assert.StartsWith("doc_type;number;date;amount;counterparty;method", csv.TrimStart('﻿'));

        var sent = await Json(await admin.PostAsync($"{Base}/finance/exports/{exportId}/send", null));
        Assert.Equal("PENDING", S(sent["exchange"]!["status"]));
        var packageId = S(sent["exchange"]!["externalId"]);
        var list = (await Json(await admin.GetAsync($"{Base}/finance/exports"))).AsArray();
        var row = list.First(e => S(e!["id"]) == exportId)!;
        Assert.Equal("SENT", S(row["status"]));
        Assert.Equal(packageId, S(row["externalRef"]));
        await Problem(await admin.PostAsync($"{Base}/finance/exports/{exportId}/send", null), HttpStatusCode.Conflict);

        var synced = await Eventually(async () => await Json(await admin.PostAsync($"{Base}/finance/exports/{exportId}/sync", null)), r => S(r["exchange"]!["status"]) == "DONE", "пакет не проведено");
        Assert.StartsWith("ЖО-", S(synced["exchange"]!["externalRef"]));
        Assert.Equal("CONFIRMED", S((await Json(await admin.GetAsync($"{Base}/finance/exports"))).AsArray().First(e => S(e!["id"]) == exportId)!["status"]));
    }

    [Fact]
    public async Task Mis_receiver_checks_the_lis_webhook_signature_and_sends_referrals_into_the_lis()
    {
        var sandbox = _x.Sandbox.CreateClient();
        const string body = """{"event":"order.released","orderId":"ord-1","misReferralId":"mis-1"}""";
        var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        HttpRequestMessage Event(string signature) => new(HttpMethod.Post, "/mis/events")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
            Headers = { { "X-MedLink-Timestamp", ts }, { "X-MedLink-Signature", signature }, { "X-MedLink-Event-Id", "evt-" + ts } }
        };
        await Json(await sandbox.SendAsync(Event(MisSignature.Sign(SandboxFactory.MisSecret, ts, body))));
        await Problem(await sandbox.SendAsync(Event(MisSignature.Sign("wrong-secret", ts, body))), HttpStatusCode.Unauthorized);
        var events = (await Json(await sandbox.GetAsync("/mis/events"))).AsArray();
        Assert.Contains(events, e => e!["eventId"]!.GetValue<string>() == "evt-" + ts && e["signatureValid"]!.GetValue<bool>());

        _ = Lis.As(DemoDataSeeder.Admin);
        var sent = await _x.Sandbox.Services.GetRequiredService<MisReferralSender>().SendAsync(0, CancellationToken.None);
        Assert.NotEqual(0, sent.Status);
        Assert.True(sent.Status is not (401 or 403 or 404) and < 500, $"{sent.Status}: {sent.Error}");
    }

    /// <summary>Додає шаблон направлення пісочниці МІС і повертає його номер (налаштування пісочниці — singleton).</summary>
    private int SandboxTemplate(string name, string code, params string[] indicators)
    {
        var templates = _x.Sandbox.Services.GetRequiredService<SandboxOptions>().Mis.Templates;
        lock (templates)
        {
            templates.Add(new MisReferralTemplate { Name = name, Items = { new MisReferralTemplateItem { InterventionCode = code, Indicators = indicators.ToList() } } });
            return templates.Count - 1;
        }
    }

    [Fact]
    public async Task Stand_console_mis_referral_goes_through_the_mis_sandbox_into_the_lis_api_and_returns_the_referral_number()
    {
        var template = SandboxTemplate("ЗАК (тест пульта)", "A34011", "WBC", "RBC", "HGB", "HCT", "PLT");
        var r = await Json(await Lis.As(DemoDataSeeder.Admin).PostAsJsonAsync($"{Base}/stand-console/events/mis-referral", new { template }));
        Assert.Equal("sandbox", S(r["source"]));
        var number = S(r["referralNumber"]);
        Assert.StartsWith("НП-", number);
        Assert.False(string.IsNullOrEmpty(S(r["orderNumber"])));

        // направлення справді прийшло через вхідний API ЛІС (як від МІС) і видно в журналі пісочниці
        var referral = await Json(await Lis.As(DemoDataSeeder.Admin).GetAsync($"{Base}/mis/referrals/{Uri.EscapeDataString(number)}"));
        Assert.Equal(S(r["orderId"]), S(referral["orderId"]));
        Assert.Equal(number, S(referral["referralNumber"]));
        var sent = _x.Sandbox.Services.GetRequiredService<SandboxStore>().State.MisSent.Last(m => m.Number == number);
        Assert.Null(sent.Error);
        Assert.Equal(201, sent.Status);
    }

    [Fact]
    public async Task Stand_console_mis_referral_without_template_sends_the_cito_panel_with_codes_of_the_tenant_catalog()
    {
        // S2: без номера шаблону пульт сам складає CITO-направлення (гази крові, електроліти, ЗАК) з кодів співставлень організації,
        // а не з кодів шаблонів пісочниці (DEMO-LAB-*), яких в організації може не бути
        var r = await Json(await Lis.As(DemoDataSeeder.Admin).PostAsJsonAsync($"{Base}/stand-console/events/mis-referral", new { }));
        Assert.Equal("sandbox", S(r["source"]));
        var number = S(r["referralNumber"]);
        var sent = _x.Sandbox.Services.GetRequiredService<SandboxStore>().State.MisSent.Last(m => m.Number == number);
        Assert.Null(sent.Error);
        var referral = await Json(await Lis.As(DemoDataSeeder.Admin).GetAsync($"{Base}/mis/referrals/{Uri.EscapeDataString(number)}"));
        Assert.Equal(S(r["orderId"]), S(referral["orderId"]));
        var orderId = S(r["orderId"]);
        var codes = await Lis.InTenantAsync(db => db.OrderItems.AsNoTracking().Where(i => i.OrderId == orderId).Select(i => i.InterventionCode).ToListAsync());
        Assert.NotEmpty(codes);
        Assert.DoesNotContain(codes, c => c.StartsWith("DEMO-"));
        Assert.True(await Lis.InTenantAsync(db => db.Orders.AsNoTracking().Where(o => o.Id == orderId).Select(o => o.IsUrgentCito).SingleAsync()));
    }

    [Fact]
    public async Task Stand_console_mis_referral_rejected_by_the_lis_returns_409_with_the_reason_instead_of_a_bare_gateway_error()
    {
        var template = SandboxTemplate("Невідома послуга (тест пульта)", "NO-SUCH-IV-" + Guid.NewGuid().ToString("N")[..6]);
        var resp = await Lis.As(DemoDataSeeder.Admin).PostAsJsonAsync($"{Base}/stand-console/events/mis-referral", new { template });
        await Problem(resp, HttpStatusCode.Conflict, "stand-mis-referral-rejected");
        var detail = JsonNode.Parse(await resp.Content.ReadAsStringAsync())!["detail"]!.GetValue<string>();
        Assert.Contains("МІС не передала направлення", detail);
        Assert.Contains("NO-SUCH-IV", detail);
        Assert.DoesNotContain("502", detail);

        var last = _x.Sandbox.Services.GetRequiredService<SandboxStore>().State.MisSent.Last();
        Assert.Equal(MisSendFailures.LisRejected, last.Failure);
        Assert.Equal(409, MisModule.StatusFor(last));
    }

    [Fact]
    public async Task Ehealth_job_rejected_by_the_operator_scenario_fails_the_gateway_row_and_the_report_is_not_registered()
    {
        var engine = _x.Sandbox.Services.GetRequiredService<ScenarioEngine>();
        engine.AddRule("ehealth", "job", ScenarioOutcomes.Reject, 1, message: "Підпис пакета не відповідає реєстру лікарів");
        var c = Ehealth(_x.Sandbox.Server.CreateHandler());
        var sr = Assert.Single(await c.SearchServiceRequestsAsync("4H7M-2P9K-X1E3-8T5A"));
        var reportId = Guid.NewGuid().ToString();
        var submit = await OutboxAsync("SUBMIT_DR", new JsonObject { ["patientId"] = sr.PatientId, ["legalEntityId"] = "le-0001", ["userId"] = DemoDataSeeder.Pathologist, ["reportId"] = reportId, ["serviceRequestId"] = sr.Id, ["signedData"] = SignedPackage(reportId, sr.Id) });
        var row = await Eventually(() => OutboxRowAsync(submit), r => r.Status is "DONE" or "FAILED" or "DEAD", "SUBMIT_DR не оброблено");
        Assert.Equal(("FAILED", "JOB_FAILED"), (row.Status, row.ErrorCode));
        Assert.Contains("Підпис пакета не відповідає реєстру лікарів", row.Error);
        Assert.False(_x.Sandbox.Services.GetRequiredService<SandboxStore>().State.EhReports.ContainsKey(reportId));
        Assert.Empty(engine.Rules("ehealth"));
    }

    private async Task<LabMisEventLog?> MisEventAsync(string orderId, string ev) =>
        await Lis.InTenantAsync(db => db.MisEvents.AsNoTracking().Where(e => e.OrderId == orderId && e.Event == ev).OrderByDescending(e => e.At).FirstOrDefaultAsync());

    [Fact]
    public async Task Mis_doctor_orders_from_the_catalog_the_lis_events_survive_a_receiver_outage_and_the_doctor_cancels()
    {
        var sender = _x.Sandbox.Services.GetRequiredService<MisReferralSender>();
        var engine = _x.Sandbox.Services.GetRequiredService<ScenarioEngine>();
        var catalog = await Json(await _x.Sandbox.CreateClient().GetAsync("/mis/catalog?refresh=true"));
        var codes = catalog["services"]!.AsArray().Select(s => S(s!["code"])).ToList();
        Assert.NotEmpty(codes);
        var code = codes.Contains("A34011") ? "A34011" : codes[0];

        // CITO: замовлення розподіляється одразу, ЛІС ставить у чергу подію RECEIVED незалежно від налаштування підтвердження розподілу
        var rec = await sender.SendAsync(null, CancellationToken.None, new MisSendRequest { ServiceCodes = new() { code }, Priority = "CITO", Initiator = "operator" });
        Assert.True(rec.Error == null, rec.Error);
        Assert.NotNull(rec.OrderId);
        var referral = await Json(await Lis.As(DemoDataSeeder.Admin).GetAsync($"{Base}/mis/referrals/{Uri.EscapeDataString(rec.Number)}"));
        Assert.Equal(rec.OrderId, S(referral["orderId"]));

        // потік «денного режисера»: випадкові послуги каталогу з типовими показниками ЛІС приймає
        var flow = await sender.ProduceAsync(4, "auto", CancellationToken.None);
        Assert.True(flow.All(f => f.Error == null), string.Join("; ", flow.Where(f => f.Error != null).Select(f => $"{string.Join(",", f.Services)}: {f.Error}")));

        // приймач МІС недоступний: ЛІС лишає подію в черзі на повтор; після відновлення — доставлено з підтвердженням МІС
        var delivery = Lis.Services.GetRequiredService<MisDeliveryEngine>();
        engine.SetMode("mis", ScenarioModes.Down);
        try { await delivery.RunDueAsync(null, CancellationToken.None, Lis.TenantId); }
        finally { engine.Reset("mis"); }
        var queued = await MisEventAsync(rec.OrderId!, "RECEIVED");
        Assert.NotNull(queued);
        Assert.Equal((MisDeliveryStatuses.Queued, (int?)503), (queued!.Status, queued.HttpStatus));
        await delivery.RunDueAsync(DateTime.UtcNow.AddSeconds(5), CancellationToken.None, Lis.TenantId);
        Assert.Equal(MisDeliveryStatuses.Delivered, (await MisEventAsync(rec.OrderId!, "RECEIVED"))!.Status);
        var store = _x.Sandbox.Services.GetRequiredService<SandboxStore>();
        Assert.Contains(store.State.MisEvents, e => e.OrderId == rec.OrderId && e.AckId != null && e.HttpStatus == 200);
        var attempts = await _x.Sandbox.Services.GetRequiredService<SandboxJournal>().QueryAsync(new JournalQuery { Module = "mis", Text = queued.Id, Take = 10 });
        Assert.Contains(attempts, a => a.Status == 503 && a.Operation == "events" && a.Scenario!.Contains("недоступний")); // спроба під час збою видна в журналі
        Assert.Contains(attempts, a => a.Status == 200);
        Assert.Equal("RECEIVED", rec.LastEvent);

        // лікар скасував призначення в МІС
        var cancelled = await sender.CancelAsync(rec.MisReferralId, "Лікар відмінив призначення", CancellationToken.None);
        Assert.True(cancelled!.CancelledAt != null, cancelled.CancelError);
        Assert.Equal(OrderStatuses.Cancelled, await Lis.InTenantAsync(db => db.Orders.AsNoTracking().Where(o => o.Id == rec.OrderId).Select(o => o.Status).SingleAsync()));
        Assert.NotNull(await MisEventAsync(rec.OrderId!, "CANCELLED"));
    }

    [Fact]
    public async Task Mis_prescription_sheet_creates_a_schedule_per_inpatient_and_a_row_can_be_cancelled()
    {
        var sender = _x.Sandbox.Services.GetRequiredService<MisReferralSender>();
        var catalog = await Json(await _x.Sandbox.CreateClient().GetAsync("/mis/catalog"));
        var codes = catalog["services"]!.AsArray().Select(s => S(s!["code"])).ToList();
        var code = codes.Contains("A34011") ? "A34011" : codes[0];

        var sheet = await sender.SendSheetAsync(new MisSheetRequest { Patients = 2, Days = 2, Hour = 7, Department = "Кардіологічне відділення", ServiceCodes = new() { code } }, CancellationToken.None);
        var rows = _x.Sandbox.Services.GetRequiredService<SandboxStore>().State.MisSent.Where(m => m.SheetId == sheet.Id).ToList();
        Assert.True(sheet.Accepted == 2, string.Join("; ", rows.Select(r => r.Error)));
        Assert.All(rows, r => Assert.Equal(("SHEET", "INPATIENT"), (r.Kind, r.Context)));
        Assert.Equal(2, rows.Select(r => r.PatientId).Distinct().Count());

        var schedule = await Json(await Lis.As(DemoDataSeeder.Admin).GetAsync($"{Base}/mis/schedules/{rows[0].MisReferralId}"));
        Assert.Equal(2, schedule["count"]!.GetValue<int>());
        Assert.Equal(24, schedule["intervalHours"]!.GetValue<int>());
        var firstAt = DateTime.Parse(S(schedule["firstAt"]), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal);
        Assert.Equal(7, SandboxClock.ToKyiv(firstAt).Hour);
        Assert.Equal(rows[0].ScheduleId, S(schedule["scheduleId"]));

        var cancelled = await sender.CancelAsync(rows[0].MisReferralId, null, CancellationToken.None);
        Assert.True(cancelled!.CancelledAt != null, cancelled.CancelError);
        Assert.Equal(MisScheduleStatuses.Cancelled, S((await Json(await Lis.As(DemoDataSeeder.Admin).GetAsync($"{Base}/mis/schedules/{rows[0].MisReferralId}")))["status"]));
    }

    [Fact]
    public async Task Mis_receiver_rejection_scenario_makes_the_lis_mark_the_delivery_failed_without_retries()
    {
        var sender = _x.Sandbox.Services.GetRequiredService<MisReferralSender>();
        var engine = _x.Sandbox.Services.GetRequiredService<ScenarioEngine>();
        var catalog = await Json(await _x.Sandbox.CreateClient().GetAsync("/mis/catalog"));
        var code = S(catalog["services"]!.AsArray()[0]!["code"]);
        var rec = await sender.SendAsync(null, CancellationToken.None, new MisSendRequest { ServiceCodes = new() { code }, Priority = "CITO" });
        Assert.True(rec.Error == null, rec.Error);
        var delivery = Lis.Services.GetRequiredService<MisDeliveryEngine>();
        engine.AddRule("mis", "events", ScenarioOutcomes.Reject, null, http: 422, message: "Пацієнта не знайдено в МІС");
        try { await delivery.RunDueAsync(null, CancellationToken.None, Lis.TenantId); }
        finally { engine.Reset("mis"); }
        var ev = await MisEventAsync(rec.OrderId!, "RECEIVED");
        Assert.Equal((MisDeliveryStatuses.Failed, (int?)422), (ev!.Status, ev.HttpStatus));
        Assert.Contains(_x.Sandbox.Services.GetRequiredService<SandboxStore>().State.MisEvents, e => e.OrderId == rec.OrderId && e.HttpStatus == 422 && e.AckId == null);
    }
}
