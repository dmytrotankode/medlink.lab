using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services.Cash;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

// Каса ЛІС: ручне підтвердження картки, решта з готівки, повернення на картку, X/Z-звіт зміни, демо-дані каси й черги, автозіставлення послуг е-направлення.
[Collection("api")]
public class CashDeskApiTests
{
    internal const string Base = "/api/v1/lab";
    internal const string PatientCash = "0b000000-0000-0000-0000-000000000004";
    private readonly LisApiFactory _f;
    public CashDeskApiTests(LisApiFactory f) => _f = f;

    internal static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    internal static async Task<JsonNode> Problem(HttpResponseMessage r, HttpStatusCode status, string? code = null)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == status, $"{(int)status} expected, {(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        var node = JsonNode.Parse(text)!;
        if (code != null) Assert.Equal(code, node["code"]!.GetValue<string>());
        return node;
    }

    internal static string S(JsonNode? n) => n!.GetValue<string>();
    internal static decimal D(JsonNode? n) => n!.GetValue<decimal>();
    internal static string Uniq() => Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    internal static async Task WithFinance(LisApiFactory f, Func<Task> body)
    {
        var admin = f.As(DemoDataSeeder.Admin);
        var before = (await Json(await admin.GetAsync($"{Base}/settings/lab")))["moduleFinance"]!.GetValue<bool>();
        await Json(await admin.PutAsJsonAsync($"{Base}/settings/lab", new { modules = new Dictionary<string, bool> { ["finance"] = true } }));
        try { await body(); } finally { await Json(await admin.PutAsJsonAsync($"{Base}/settings/lab", new { modules = new Dictionary<string, bool> { ["finance"] = before } })); }
    }

    [Fact]
    public async Task Card_needs_terminal_auth_code_cash_gives_change_refund_goes_back_to_card_and_shift_report_lists_operations()
    {
        await WithFinance(_f, async () =>
        {
            var admin = _f.As(DemoDataSeeder.Admin);
            var reg = _f.As(DemoDataSeeder.Registrar);
            Assert.False((await Json(await reg.GetAsync($"{Base}/cash/payment-terminal")))["configured"]!.GetValue<bool>());
            var register = await Json(await admin.PostAsJsonAsync($"{Base}/cash/registers", new { code = "C" + Uniq(), name = "Каса тесту", fiscalMode = "NONE" }));
            var registerId = S(register["id"]);
            var shift = await Json(await reg.PostAsJsonAsync($"{Base}/cash/registers/{registerId}/shifts", new { openingCash = 100 }));
            var shiftId = S(shift["id"]);
            var order = await Json(await reg.PostAsJsonAsync($"{Base}/orders", new { patientId = PatientCash, testIds = new[] { "GLU", "CHOL" } }));
            var orderId = S(order["id"]);
            var due = D((await Json(await reg.GetAsync($"{Base}/orders/{orderId}/billing")))["due"]);
            Assert.True(due > 40);

            // картка через касу без коду авторизації з чека термінала — не проводиться
            await Problem(await reg.PostAsJsonAsync($"{Base}/orders/{orderId}/payments", new { amount = 20, method = "CARD", registerId }), HttpStatusCode.BadRequest);
            await Problem(await reg.PostAsJsonAsync($"{Base}/orders/{orderId}/payments", new { amount = 20, method = "CARD", registerId, terminalAuthCode = "123456", cardMask = "<b>" }), HttpStatusCode.BadRequest);
            Assert.Equal(0m, D((await Json(await reg.GetAsync($"{Base}/orders/{orderId}/billing")))["paidAmount"]));
            var card = await Json(await reg.PostAsJsonAsync($"{Base}/orders/{orderId}/payments", new { amount = 20, method = "CARD", registerId, terminalAuthCode = "123456", terminalRrn = "601234567890", cardMask = "4441 **** **** 1234" }));
            var cardPay = card["payments"]!.AsArray().Last()!;
            Assert.Equal("123456", S(cardPay["terminalAuthCode"]));
            Assert.Equal("4441 **** **** 1234", S(cardPay["cardMask"]));

            // готівка: отримано менше за суму — помилка; більше — решта
            await Problem(await reg.PostAsJsonAsync($"{Base}/orders/{orderId}/payments", new { amount = 10, method = "CASH", registerId, cashReceived = 5 }), HttpStatusCode.BadRequest);
            var rest = due - 20;
            var cash = await Json(await reg.PostAsJsonAsync($"{Base}/orders/{orderId}/payments", new { amount = rest, method = "CASH", registerId, cashReceived = rest + 50 }));
            Assert.Equal(0m, D(cash["due"]));
            var cashPay = cash["payments"]!.AsArray().Last()!;
            Assert.Equal(rest + 50, D(cashPay["cashReceived"]));
            Assert.Equal(50m, D(cashPay["change"]));

            // повернення: спосіб CASH | CARD; на картку — з кодом авторизації термінала
            await Problem(await reg.PostAsJsonAsync($"{Base}/orders/{orderId}/payments", new { amount = 5, method = "REFUND", registerId, refundMethod = "BITCOIN" }), HttpStatusCode.BadRequest);
            await Problem(await reg.PostAsJsonAsync($"{Base}/orders/{orderId}/payments", new { amount = 5, method = "REFUND", registerId, refundMethod = "CARD" }), HttpStatusCode.BadRequest);
            await Json(await reg.PostAsJsonAsync($"{Base}/orders/{orderId}/payments", new { amount = 5, method = "REFUND", registerId, refundMethod = "CARD", terminalAuthCode = "654321", terminalRrn = "601234567890" }));
            var receipts = (await Json(await reg.GetAsync($"{Base}/cash/fiscal-receipts?shiftId={shiftId}"))).AsArray();
            Assert.Contains(receipts, r => S(r!["kind"]) == "REFUND" && S(r["method"]) == "CARD");

            var x = await Json(await reg.GetAsync($"{Base}/cash/shifts/{shiftId}/report"));
            Assert.Equal("X", S(x["kind"]));
            Assert.Equal(3, x["operations"]!.AsArray().Count);
            Assert.Equal(20m, D(x["salesCard"]));
            Assert.Equal(rest, D(x["salesCash"]));
            Assert.Equal(5m, D(x["refundsTotal"]));
            Assert.Equal(100m + rest, D(x["expectedCash"])); // повернення на картку не зменшує готівку в касі
            var op = x["operations"]!.AsArray().First(o => S(o!["method"]) == "CARD")!;
            Assert.Equal("123456", S(op["terminalAuthCode"]));
            Assert.False(string.IsNullOrEmpty(S(op["orderNumber"])));
            Assert.False(string.IsNullOrEmpty(S(op["cashierName"])));

            await Json(await reg.PostAsJsonAsync($"{Base}/cash/shifts/{shiftId}/close", new { actualCash = 100 + rest }));
            var z = await Json(await reg.GetAsync($"{Base}/cash/shifts/{shiftId}/report"));
            Assert.Equal("Z", S(z["kind"]));
            Assert.Equal(1, z["zReportNumber"]!.GetValue<int>());
        });
    }

    [Fact]
    public async Task Demo_seed_fills_discounts_queue_and_cash_and_maps_ereferral_services()
    {
        Assert.True(await _f.Db(db => db.SeedMarkers.AsNoTracking().AnyAsync(m => m.Code == SeedService.MarkerCode(DemoCashQueueSeeder.Marker))));
        var discounts = await _f.Db(db => db.Discounts.AsNoTracking().Select(d => d.Code).ToListAsync());
        Assert.Contains("PENS", discounts); Assert.Contains("HEALTH10", discounts); Assert.Contains("CHECKUP", discounts);
        Assert.True(await _f.Db(db => db.QueueTickets.AsNoTracking().CountAsync()) >= 5);
        Assert.True(await _f.Db(db => db.QueueRooms.AsNoTracking().CountAsync()) >= 3);

        var admin = _f.As(DemoDataSeeder.Admin);
        var res = await Json(await admin.PostAsync($"{Base}/intervention-map/auto", null));
        Assert.NotNull(res["mapped"]);
        Assert.NotNull(res["unmatched"]);
        // після автозіставлення кожна активна інтервенція з лабораторного каталогу або співставлена, або в переліку unmatched
        var again = await Json(await admin.PostAsync($"{Base}/intervention-map/auto", null));
        Assert.Equal(0, again["mapped"]!.GetValue<int>());
        Assert.Equal(0, again["addedInterventions"]!.GetValue<int>());
        Assert.True(await _f.Db(db => db.InterventionMaps.AsNoTracking().AnyAsync(m => m.IsActive && m.Note != null && m.Note.StartsWith("Автозіставлення"))));
        await Problem(await _f.As(DemoDataSeeder.Courier).PostAsync($"{Base}/intervention-map/auto", null), HttpStatusCode.Forbidden);
    }
}

// ------------------------------------------------------------------ точки розширення: тестові реалізації термінала й ПРРО

public sealed class FakePaymentTerminal : IPaymentTerminal
{
    public string Code => "FAKEPOS";
    public string Caption => "Тестовий термінал";
    public bool IsConfigured => true;
    public ConcurrentQueue<string> Calls { get; } = new();
    private readonly ConcurrentDictionary<string, decimal> _pending = new();

    public Task<PaymentTerminalResult> InitiateAsync(PaymentTerminalRequest request, CancellationToken ct = default)
    {
        Calls.Enqueue($"INIT {request.RegisterCode} {request.Amount} {request.Currency} {request.OrderNumber}");
        if (request.Amount == 13m) return Task.FromResult(new PaymentTerminalResult(PaymentTerminalStatuses.Declined, "T-13", Error: "Недостатньо коштів"));
        var id = "T-" + Guid.NewGuid().ToString("N")[..6];
        _pending[id] = request.Amount;
        return Task.FromResult(new PaymentTerminalResult(PaymentTerminalStatuses.Pending, id));
    }

    public Task<PaymentTerminalResult> GetStatusAsync(string transactionId, CancellationToken ct = default)
    {
        Calls.Enqueue("STATUS " + transactionId);
        return Task.FromResult(_pending.ContainsKey(transactionId)
            ? new PaymentTerminalResult(PaymentTerminalStatuses.Approved, transactionId, "AU7788", "RRN" + transactionId, "5168 **** **** 0001", "TERM-1")
            : new PaymentTerminalResult(PaymentTerminalStatuses.Error, transactionId, Error: "Невідома транзакція"));
    }

    public Task<PaymentTerminalResult> RefundAsync(PaymentTerminalRefundRequest request, CancellationToken ct = default)
    {
        Calls.Enqueue($"REFUND {request.Amount} {request.OriginalRrn}");
        return Task.FromResult(new PaymentTerminalResult(PaymentTerminalStatuses.Approved, "R-1", "RF0001", "RRN-REFUND", "5168 **** **** 0001", "TERM-1"));
    }
}

public sealed class FakeFiscalRegistrar : IFiscalRegistrar
{
    public string Code => "FAKEPRRO";
    public string Caption => "Тестовий ПРРО";
    public bool IsConfigured => true;
    public ConcurrentQueue<string> Calls { get; } = new();
    private int _n;

    public Task<FiscalShiftResult> OpenShiftAsync(FiscalShiftRequest request, CancellationToken ct = default)
    {
        Calls.Enqueue($"OPEN {request.RegisterCode} {request.ShiftNumber}");
        return Task.FromResult(new FiscalShiftResult(FiscalShiftStatuses.Opened, "PRRO-SHIFT-" + request.ShiftNumber));
    }

    public Task<FiscalResult> FiscalizeAsync(FiscalRequest request, CancellationToken ct = default)
    {
        Calls.Enqueue($"FISCAL {request.Kind} {request.Method} {request.Amount}");
        return Task.FromResult(new FiscalResult(FiscalReceiptStatuses.Fiscalized, "FN-" + Interlocked.Increment(ref _n), ExternalId: Guid.NewGuid().ToString("N")));
    }

    public Task<FiscalResult> GetReceiptStatusAsync(string externalId, FiscalRequest request, CancellationToken ct = default) =>
        Task.FromResult(new FiscalResult(FiscalReceiptStatuses.Fiscalized, "FN-R", ExternalId: externalId));

    public Task<FiscalShiftResult> CloseShiftAsync(FiscalShiftRequest request, CancellationToken ct = default)
    {
        Calls.Enqueue($"CLOSE {request.ExternalShiftId}");
        return Task.FromResult(new FiscalShiftResult(FiscalShiftStatuses.Closed, request.ExternalShiftId, "Z-7", Report: JsonSerializer.SerializeToElement(new { zNumber = 7, total = 1 })));
    }
}

public sealed class CashProvidersApiFactory : LisApiFactory
{
    public FakePaymentTerminal Terminal { get; } = new();
    public FakeFiscalRegistrar Fiscal { get; } = new();

    protected override IEnumerable<KeyValuePair<string, string?>> ExtraSettings => new Dictionary<string, string?>
    {
        ["Lab:Cash:Pos:Provider"] = "FAKEPOS",
        ["Lab:Cash:Pos:StatusPollSeconds"] = "0",
        ["Lab:Cash:Pos:MaxWaitSeconds"] = "5",
        ["Lab:Cash:Fiscal:Provider"] = "FAKEPRRO"
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IPaymentTerminal>(Terminal);
            services.AddSingleton<IFiscalRegistrar>(Fiscal);
        });
    }
}

public sealed class CashProvidersApiTests : IClassFixture<CashProvidersApiFactory>
{
    private const string Base = CashDeskApiTests.Base;
    private readonly CashProvidersApiFactory _f;
    public CashProvidersApiTests(CashProvidersApiFactory f) => _f = f;

    [Fact]
    public async Task Configured_terminal_and_fiscal_registrar_are_called_through_the_extension_points()
    {
        await CashDeskApiTests.WithFinance(_f, async () =>
        {
            var admin = _f.As(DemoDataSeeder.Admin);
            var reg = _f.As(DemoDataSeeder.Registrar);
            var adapters = (await CashDeskApiTests.Json(await reg.GetAsync($"{Base}/cash/adapters"))).AsArray();
            Assert.Contains(adapters, a => CashDeskApiTests.S(a!["code"]) == "FAKEPRRO" && a["configured"]!.GetValue<bool>());
            var terminal = await CashDeskApiTests.Json(await reg.GetAsync($"{Base}/cash/payment-terminal"));
            Assert.True(terminal["configured"]!.GetValue<bool>());

            var code = "P" + CashDeskApiTests.Uniq();
            var register = await CashDeskApiTests.Json(await admin.PostAsJsonAsync($"{Base}/cash/registers", new { code, name = "Каса з ПРРО", fiscalMode = "PRRO", fiscalNumber = "4000999000", adapterCode = "FAKEPRRO" }));
            var registerId = CashDeskApiTests.S(register["id"]);
            var shift = await CashDeskApiTests.Json(await reg.PostAsJsonAsync($"{Base}/cash/registers/{registerId}/shifts", new { openingCash = 0 }));
            var shiftId = CashDeskApiTests.S(shift["id"]);
            Assert.Equal("OPENED", CashDeskApiTests.S(shift["fiscalShiftStatus"]));
            Assert.Equal("PRRO-SHIFT-" + CashDeskApiTests.S(shift["number"]), await _f.Db(db => db.CashShifts.AsNoTracking().Where(s => s.Id == shiftId).Select(s => s.FiscalShiftRef).SingleAsync()));

            var order = await CashDeskApiTests.Json(await reg.PostAsJsonAsync($"{Base}/orders", new { patientId = CashDeskApiTests.PatientCash, testIds = new[] { "GLU", "CHOL" } }));
            var orderId = CashDeskApiTests.S(order["id"]);

            // відмова банку — оплату не проведено
            await CashDeskApiTests.Problem(await reg.PostAsJsonAsync($"{Base}/orders/{orderId}/payments", new { amount = 13, method = "CARD", registerId }), HttpStatusCode.Conflict, "TERMINAL_DECLINED");
            Assert.Equal(0m, CashDeskApiTests.D((await CashDeskApiTests.Json(await reg.GetAsync($"{Base}/orders/{orderId}/billing")))["paidAmount"]));

            // оплата карткою без ручного коду: ініціювання → опитування стану → схвалено; чек фіскалізовано через ПРРО
            var bill = await CashDeskApiTests.Json(await reg.PostAsJsonAsync($"{Base}/orders/{orderId}/payments", new { amount = 30, method = "CARD", registerId }));
            Assert.Equal(30m, CashDeskApiTests.D(bill["paidAmount"]));
            var pay = bill["payments"]!.AsArray().Last()!;
            Assert.Equal("AU7788", CashDeskApiTests.S(pay["terminalAuthCode"]));
            Assert.StartsWith("RRN", CashDeskApiTests.S(pay["terminalRrn"]));
            Assert.Contains(_f.Terminal.Calls, c => c.StartsWith("STATUS "));
            var receipt = (await CashDeskApiTests.Json(await reg.GetAsync($"{Base}/cash/fiscal-receipts?shiftId={shiftId}"))).AsArray().Single()!;
            Assert.Equal("FISCALIZED", CashDeskApiTests.S(receipt["status"]));
            Assert.StartsWith("FN-", CashDeskApiTests.S(receipt["fiscalNumber"]));

            // повернення на картку: через термінал з RRN оплати, фіскальний чек повернення
            await CashDeskApiTests.Json(await reg.PostAsJsonAsync($"{Base}/orders/{orderId}/payments", new { amount = 10, method = "REFUND", refundMethod = "CARD", registerId, terminalRrn = CashDeskApiTests.S(pay["terminalRrn"]) }));
            Assert.Contains(_f.Terminal.Calls, c => c == "REFUND 10 " + CashDeskApiTests.S(pay["terminalRrn"]));
            Assert.Contains(_f.Fiscal.Calls, c => c == "FISCAL REFUND CARD 10");

            var z = await CashDeskApiTests.Json(await reg.PostAsJsonAsync($"{Base}/cash/shifts/{shiftId}/close", new { actualCash = 0 }));
            Assert.Equal("CLOSED", CashDeskApiTests.S(z["fiscalShiftStatus"]));
            Assert.Equal("Z-7", CashDeskApiTests.S(z["fiscalShiftReport"]));
            Assert.Contains(_f.Fiscal.Calls, c => c == "CLOSE PRRO-SHIFT-" + CashDeskApiTests.S(shift["number"]));
            Assert.Equal(7, (await CashDeskApiTests.Json(await reg.GetAsync($"{Base}/cash/shifts/{shiftId}/z-report")))["fiscalZReport"]!["zNumber"]!.GetValue<int>());
        });
    }
}
