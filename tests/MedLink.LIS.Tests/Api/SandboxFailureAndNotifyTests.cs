// Пісочниця зовнішніх систем: сценарії відмов фінансових модулів і АТС (ПР-6) та модуль повідомлень і IMAP (ПР-7).
// ЛІС працює справжніми клієнтами (PosTerminalClient, PrroCheckboxClient, InsuranceExchangeService, AccountingExchangeService, DutyService,
// TurboSmsProvider, ViberBotProvider, TelegramBotProvider, ImapMailInbox, вебхуки ботів); дії «зовнішньої сторони» — кнопками пульту.
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using MedLink.ExternalSandbox;
using MedLink.ExternalSandbox.Modules;
using MedLink.ExternalSandbox.Modules.Notify;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Cash.External;
using MedLink.LIS.Api.Services.Integrations;
using MedLink.LIS.Api.Services.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MedLink.LIS.Tests.Api;

public class SandboxFailureAndNotifyTests : IClassFixture<ExternalSandboxFixture>
{
    private const string Base = "/api/v1/lab";
    private const string Patient = "0b000000-0000-0000-0000-000000000004";
    private readonly ExternalSandboxFixture _x;
    private ExternalSandboxLisFactory Lis => _x.Lis;
    private SandboxStore Store => _x.Sandbox.Services.GetRequiredService<SandboxStore>();
    private ScenarioEngine Engine => _x.Sandbox.Services.GetRequiredService<ScenarioEngine>();

    public SandboxFailureAndNotifyTests(ExternalSandboxFixture x) => _x = x;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }

    private static string S(JsonNode? n) => n!.GetValue<string>();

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

    private Task<T> Until<T>(Func<T> probe, Func<T, bool> done, string what) => Eventually(() => Task.FromResult(probe()), done, what);

    private Task<T> InTenant<T>(Func<IServiceProvider, LisDbContext, Task<T>> body) => Task.Run(async () =>
    {
        using var scope = Lis.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        using var tenant = TestTenantScope.Enter(db, Lis.TenantId);
        return await body(scope.ServiceProvider, db);
    });

    /// <summary>Кнопка пульту пісочниці (форма POST; пульт без ключа оператора в тестах).</summary>
    private async Task Operator(string path, Dictionary<string, string>? form = null)
    {
        var r = await _x.Sandbox.CreateClient().PostAsync(path, new FormUrlEncodedContent(form ?? new Dictionary<string, string>()));
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {path}: {await r.Content.ReadAsStringAsync()}");
    }

    private T Locked<T>(Func<SandboxState, T> read) { lock (Store.Gate) return read(Store.State); }

    private async Task<HttpClient> AdminWithFinanceAsync()
    {
        var admin = Lis.As(DemoDataSeeder.Admin);
        await Json(await admin.PutAsJsonAsync($"{Base}/settings/lab", new { modules = new Dictionary<string, bool> { ["finance"] = true } }));
        return admin;
    }

    // ---------------- ПР-6: фінансові модулі й АТС ----------------

    [Fact]
    public async Task Pos_terminal_offline_busy_refund_rejection_and_operator_duplicate_callback_reach_the_lis_client()
    {

        await Operator("/sandbox/pay/terminals/T-0001/offline");
        var offline = await InTenant((sp, _) => sp.GetRequiredService<PosTerminalClient>().PurchaseAsync("KT1", 12m, "SBX-OFFLINE"));
        Assert.False(offline.Approved);
        Assert.Contains("503", offline.Error);

        await Operator("/sandbox/pay/terminals/T-0001/busy");
        var busy = await InTenant((sp, _) => sp.GetRequiredService<PosTerminalClient>().PurchaseAsync("KT1", 12m, "SBX-BUSY"));
        Assert.False(busy.Approved);
        Assert.Contains("зайнятий", busy.Error);
        await Operator("/sandbox/pay/terminals/T-0001/online");
        Assert.Equal("online", Locked(s => PayModule.TerminalState(s, "T-0001")));

        // повернення платежу з копійками .77 банк відхиляє
        var paid77 = await InTenant((sp, _) => sp.GetRequiredService<PosTerminalClient>().PurchaseAsync("KT1", 10.77m, "SBX-77"));
        Assert.True(paid77.Approved, paid77.Error);
        var refund77 = await InTenant((sp, _) => sp.GetRequiredService<PosTerminalClient>().RefundAsync("KT1", 10.77m, "SBX-77-R", paid77.Rrn));
        Assert.False(refund77.Approved);
        Assert.Contains("картку закрито", refund77.Error);

        // разове правило «відмова» на повернення
        var paid = await InTenant((sp, _) => sp.GetRequiredService<PosTerminalClient>().PurchaseAsync("KT1", 30m, "SBX-REFUND"));
        Assert.True(paid.Approved, paid.Error);
        Engine.AddRule("pay", "payments.cancel", ScenarioOutcomes.Reject, 1, message: "Повернення заборонено банком-емітентом");
        var refused = await InTenant((sp, _) => sp.GetRequiredService<PosTerminalClient>().RefundAsync("KT1", 5m, "SBX-REFUND-R", paid.Rrn));
        Assert.False(refused.Approved);
        Assert.Contains("Повернення заборонено", refused.Error);
        var allowed = await InTenant((sp, _) => sp.GetRequiredService<PosTerminalClient>().RefundAsync("KT1", 5m, "SBX-REFUND-R2", paid.Rrn));
        Assert.True(allowed.Approved, allowed.Error);

        // callback: перший доставлено, оператор шле дублікат — ЛІС приймає обидва, оплата не змінюється
        await Eventually(() => InTenant((_, db) => db.IntegrationExchanges.AsNoTracking().CountAsync(x => x.Operation == ExchangeOperations.PaymentCallback && x.ExternalId == paid.PaymentId)), n => n >= 1, "callback не надійшов");
        var before = await InTenant((_, db) => db.IntegrationExchanges.AsNoTracking().CountAsync(x => x.Operation == ExchangeOperations.PaymentCallback && x.ExternalId == paid.PaymentId));
        await Operator($"/sandbox/pay/payments/{paid.PaymentId}/callback/2");
        await Eventually(() => InTenant((_, db) => db.IntegrationExchanges.AsNoTracking().CountAsync(x => x.Operation == ExchangeOperations.PaymentCallback && x.ExternalId == paid.PaymentId)), n => n >= before + 2, "дублікат callback не надійшов");
        Assert.Equal(1, await InTenant((_, db) => db.IntegrationExchanges.AsNoTracking().CountAsync(x => x.Operation == ExchangeOperations.PosPurchase && x.ExternalId == paid.PaymentId && x.Status == ExchangeStatuses.Done)));
        Assert.Equal("HTTP 200", Locked(s => s.Payments[paid.PaymentId!].CallbackNote));
    }

    [Fact]
    public async Task Prro_dps_outage_leaves_the_receipt_pending_until_recovery_and_a_shift_over_24_hours_refuses_sales()
    {
        const string register = "KP-SBX";
        var client = (IServiceProvider sp) => sp.GetRequiredService<PrroCheckboxClient>();
        var warmup = await InTenant((sp, _) => client(sp).FiscalizeAsync(new PrroSale(register, "SALE", 10m, "CASH", "ORD-SBX-0", "Q-SBX-0", Guid.NewGuid().ToString())));
        Assert.Equal(FiscalReceiptStatuses.Fiscalized, warmup.Status);

        await Operator("/sandbox/prro/dps/offline");
        var sale = new PrroSale(register, "SALE", 55m, "CASH", "ORD-SBX-1", "Q-SBX-1", Guid.NewGuid().ToString());
        var pending = await InTenant((sp, _) => client(sp).FiscalizeAsync(sale));
        Assert.Equal(FiscalReceiptStatuses.Pending, pending.Status);
        Assert.Null(pending.FiscalCode);
        var z = await InTenant((sp, _) => client(sp).CloseShiftAsync(register));
        Assert.Contains("ДПС недоступна", z.Error);

        await Operator("/sandbox/prro/dps/online");
        await Until(() => Locked(s => s.PrroReceipts[pending.ReceiptId!]), rc => PrroModule.Fiscalized(rc), "офлайн-чек не передано в ДПС");
        var done = await InTenant((sp, _) => client(sp).FiscalizeAsync(sale));
        Assert.Equal(FiscalReceiptStatuses.Fiscalized, done.Status);
        Assert.False(string.IsNullOrEmpty(done.FiscalCode));
        Assert.True(Locked(s => s.PrroReceipts[pending.ReceiptId!].Offline));

        // зміна понад 24 год: чек не приймається, доки зміну не закрито Z-звітом
        var shiftId = Locked(s => s.PrroShifts.Values.Single(x => x.ClosedAt == null && x.LicenseKey == ExternalSandboxLisFactory.PrroLicense).Id);
        await Operator($"/sandbox/prro/shifts/{shiftId}/age");
        var refused = await InTenant((sp, _) => client(sp).FiscalizeAsync(new PrroSale(register, "SALE", 20m, "CASH", "ORD-SBX-2", "Q-SBX-2", Guid.NewGuid().ToString())));
        Assert.Equal(FiscalReceiptStatuses.Failed, refused.Status);
        Assert.Contains("понад 24 год", refused.Error);
        var closed = await InTenant((sp, _) => client(sp).CloseShiftAsync(register));
        Assert.Null(closed.Error);
        await Until(() => Locked(s => s.PrroShifts[shiftId]), sh => PrroModule.StatusOf(sh) == "CLOSED", "зміну не закрито");
        var next = await InTenant((sp, _) => client(sp).FiscalizeAsync(new PrroSale(register, "SALE", 20m, "CASH", "ORD-SBX-3", "Q-SBX-3", Guid.NewGuid().ToString())));
        Assert.Equal(FiscalReceiptStatuses.Fiscalized, next.Status);
    }

    [Fact]
    public async Task Insurer_operator_approves_only_part_of_the_services_and_the_lis_takes_the_approved_amount()
    {
        var admin = await AdminWithFinanceAsync();
        const string patient = "0b000000-0000-0000-0000-000000000002";
        var insurance = (await Json(await admin.GetAsync($"{Base}/patients/{patient}/insurances"))).AsArray().First(i => S(i!["policyNumber"]) == "IN-2026-55410")!;
        var payerId = await InTenant((_, db) => db.Payers.AsNoTracking().Where(p => p.Code == "INGO-BASIC").Select(p => p.Id).SingleAsync());
        Engine.SetMode("insurance", ScenarioModes.Manual);
        try
        {
            var pa = await Json(await admin.PostAsJsonAsync($"{Base}/preauths", new { payerId, patientId = patient, patientInsuranceId = S(insurance["id"]), testIds = new[] { "GLU", "CREAT" } }));
            var sent = await Json(await admin.PostAsync($"{Base}/preauths/{S(pa["id"])}/send-to-insurer", null));
            var guaranteeId = S(sent["exchange"]!["externalId"]);
            var services = Locked(s => s.Guarantees[guaranteeId].Services.Select(x => x.Amount).ToList());
            Assert.Equal(2, services.Count);

            await Operator($"/sandbox/insurance/guarantees/{guaranteeId}/services", new() { ["service"] = "0", ["reason"] = "Друга послуга не входить до програми" });
            var synced = await Json(await admin.PostAsync($"{Base}/preauths/{S(pa["id"])}/sync-insurer", null));
            Assert.Equal("APPROVED", S(synced["preauth"]!["status"]));
            Assert.Equal(services[0], synced["exchange"]!["amount"]!.GetValue<decimal>());
            var g = Locked(s => s.Guarantees[guaranteeId]);
            Assert.Equal(new bool?[] { true, false }, g.Services.Select(x => x.Approved).ToArray());
            Assert.Equal("PARTIALLY_APPROVED", g.ReasonCode);
        }
        finally { Engine.SetMode("insurance", ScenarioModes.Auto); }
    }

    [Fact]
    public async Task Accounting_refuses_the_package_with_unknown_counterparty_and_the_lis_marks_the_export_failed()
    {
        var admin = await AdminWithFinanceAsync();
        var register = await Json(await admin.PostAsJsonAsync($"{Base}/cash/registers", new { code = "KB-SBX", name = "Каса бухгалтерії (сценарій)", fiscalMode = "NONE" }));
        await Json(await admin.PostAsJsonAsync($"{Base}/cash/registers/{S(register["id"])}/shifts", new { openingCash = 0 }));
        var order = await Json(await admin.PostAsJsonAsync($"{Base}/orders", new { patientId = "0b000000-0000-0000-0000-000000000005", testIds = new[] { "GLU" } }));
        await Json(await admin.PostAsJsonAsync($"{Base}/orders/{S(order["id"])}/payments", new { amount = 40, method = "CASH", registerId = S(register["id"]) }));
        var exp = await Json(await admin.PostAsJsonAsync($"{Base}/finance/exports", new { from = DateTime.UtcNow.AddDays(-1), to = DateTime.UtcNow.AddMinutes(1) }));
        var exportId = S(exp["id"]);

        Engine.AddRule("accounting", "post", ScenarioOutcomes.Reject, 1);
        var sent = await Json(await admin.PostAsync($"{Base}/finance/exports/{exportId}/send", null));
        var packageId = S(sent["exchange"]!["externalId"]);
        var failed = await Eventually(async () => await Json(await admin.PostAsync($"{Base}/finance/exports/{exportId}/sync", null)), r => S(r["exchange"]!["status"]) == "FAILED", "бухгалтерія не відхилила пакет");
        Assert.Contains("Контрагента не знайдено", S(failed["exchange"]!["resultText"]));
        Assert.Equal("REJECTED", Locked(s => s.Packages[packageId].Status));
    }

    [Fact]
    public async Task Accounting_operator_returns_a_posted_package_and_the_posting_is_reversed()
    {
        var c = _x.Sandbox.CreateClient();
        c.DefaultRequestHeaders.Add("X-Api-Key", SandboxFactory.AccountingKey);
        var xml = """<Message xmlns="urn:test"><Header><Number>SBX-RET-1</Number></Header><Body><Document type="РеалізаціяПослуг" number="R-1" amount="120.00"><Counterparty code="PATIENT"/></Document></Body></Message>""";
        var created = await Json(await c.PostAsync("/accounting/api/v1/packages", new StringContent(xml, Encoding.UTF8, "application/xml")));
        var id = S(created["packageId"]);
        var posted = await Eventually(async () => await Json(await c.GetAsync($"/accounting/api/v1/packages/{id}")), p => S(p["status"]) == "POSTED", "пакет не проведено");
        var journal = S(posted["journalNumber"]);

        await Operator($"/sandbox/accounting/packages/{id}/return", new() { ["reason"] = "суми не збігаються з випискою" });
        var back = await Json(await c.GetAsync($"/accounting/api/v1/packages/{id}"));
        Assert.Equal("REJECTED", S(back["status"]));
        Assert.Null(back["journalNumber"]);
        Assert.Contains(journal, back["errors"]!.AsArray().Select(e => e!.GetValue<string>()).Single());

        var unknown = """<Message xmlns="urn:test"><Header><Number>SBX-RET-2</Number></Header><Body><Document type="РеалізаціяПослуг" number="R-2" amount="80.00"><Counterparty code="UNKNOWN-777"/></Document></Body></Message>""";
        var second = await Json(await c.PostAsync("/accounting/api/v1/packages", new StringContent(unknown, Encoding.UTF8, "application/xml")));
        var refused = await Eventually(async () => await Json(await c.GetAsync($"/accounting/api/v1/packages/{S(second["packageId"])}")), p => S(p["status"]) != "RECEIVED", "пакет не оброблено");
        Assert.Equal("REJECTED", S(refused["status"]));
        Assert.Contains("UNKNOWN-777", refused["errors"]!.ToJsonString());
    }

    [Fact]
    public async Task Insurer_operator_disputes_a_registry_line_and_the_act_excludes_it()
    {
        var c = _x.Sandbox.CreateClient();
        c.DefaultRequestHeaders.Add("Client-Token", SandboxFactory.ClinicToken);
        Engine.SetMode("insurance", ScenarioModes.Manual);
        try
        {
            var reg = await Json(await c.PostAsJsonAsync("/insurance/v1/registries", new
            {
                number = "REG-SBX-" + Guid.NewGuid().ToString("N")[..6],
                lines = new[] { new { lineId = "1", serviceCode = "GLU", amount = 120m }, new { lineId = "2", serviceCode = "CREAT", amount = 150m } }
            }));
            var id = S(reg["registryId"]);
            await Task.Delay(300);
            Assert.Equal("RECEIVED", Locked(s => s.Registries[id].Status));
            await Operator($"/sandbox/insurance/registries/{id}/lines/2/dispute", new() { ["reason"] = "Немає призначення лікаря" });
            await Operator($"/sandbox/insurance/registries/{id}/process");
            var act = await Json(await c.GetAsync($"/insurance/v1/registries/{id}/act"));
            Assert.Equal(120m, act["acceptedAmount"]!.GetValue<decimal>());
            var disputed = act["disputedLines"]!.AsArray().Single()!;
            Assert.Equal("2", S(disputed["lineId"]));
            Assert.Equal("Немає призначення лікаря", S(disputed["reasonText"]));
            Assert.Equal("PARTIALLY_ACCEPTED", Locked(s => s.Registries[id].Status));
        }
        finally { Engine.SetMode("insurance", ScenarioModes.Auto); }
    }

    [Fact]
    public async Task Pbx_call_rings_until_the_doctor_answers_and_the_lis_reads_the_final_status()
    {
        var admin = Lis.As(DemoDataSeeder.Admin);
        Engine.SetMode("pbx", ScenarioModes.Manual);
        try
        {
            var call = await Json(await admin.PostAsJsonAsync($"{Base}/calls/dial", new { phone = "+380 67 123 45 67", name = "Черговий лікар", method = "PBX" }));
            Assert.Equal("PBX", S(call["method"]));
            Assert.Equal("ringing", S(call["pbxStatus"]));
            var id = S(call["id"]);
            var ringing = await Json(await admin.GetAsync($"{Base}/calls/{id}/status"));
            Assert.False(ringing["final"]!.GetValue<bool>());
            Assert.Equal("ringing", S(ringing["call"]!["pbxStatus"]));

            await Operator($"/sandbox/pbx/calls/{S(call["pbxCallId"])}/busy");
            var busy = await Json(await admin.GetAsync($"{Base}/calls/{id}/status"));
            Assert.True(busy["final"]!.GetValue<bool>());
            Assert.Equal("busy", S(busy["call"]!["pbxStatus"]));
            Assert.Null(busy["pbxError"]);
        }
        finally { Engine.SetMode("pbx", ScenarioModes.Auto); }

        var auto = await Json(await admin.PostAsJsonAsync($"{Base}/calls/dial", new { phone = "+380671234568", method = "PBX" }));
        var answered = await Eventually(async () => await Json(await admin.GetAsync($"{Base}/calls/{S(auto["id"])}/status")), r => r["final"]!.GetValue<bool>(), "дзвінок не завершився");
        Assert.Equal("answered", S(answered["call"]!["pbxStatus"]));
        var tel = await Json(await admin.PostAsJsonAsync($"{Base}/calls/dial", new { phone = "+380671234569" }));
        Assert.True((await Json(await admin.GetAsync($"{Base}/calls/{S(tel["id"])}/status")))["final"]!.GetValue<bool>());
    }

    // ---------------- ПР-7: повідомлення та IMAP ----------------

    private INotifyChannelProvider Provider(string channel) => Lis.Services.GetServices<INotifyChannelProvider>().Single(p => p.Channel == channel);

    private static NotifyMessage Msg(string channel, string to, string text) => new(Guid.NewGuid().ToString(), channel, to, "", text);

    [Fact]
    public async Task TurboSms_provider_sends_through_the_sandbox_which_delivers_rejects_and_fails_like_the_gateway()
    {
        var sms = Provider(NotifyChannels.Sms);
        Assert.True(sms.IsConfigured);
        var ok = await sms.SendAsync(Msg(NotifyChannels.Sms, "+380 67 555 12 34", "Результати аналізів готові"));
        Assert.True(ok.Ok, ok.Error);
        var delivered = await Until(() => Locked(s => s.PhoneMessages.Single(m => m.Id == ok.ProviderMessageId)), m => m.Status != "ACCEPTED", "SMS не доставлено");
        Assert.Equal("DELIVERED", delivered.Status);
        Assert.Equal("380675551234", delivered.To);
        Assert.Equal("MedLink", delivered.Sender);

        var c = _x.Sandbox.CreateClient();
        c.DefaultRequestHeaders.Authorization = new("Bearer", SandboxFactory.TurboSmsToken);
        var status = await Json(await c.PostAsJsonAsync("/notify/turbosms/message/status.json", new { messages = new[] { ok.ProviderMessageId } }));
        Assert.Equal("Delivered", S(status["response_result"]![0]!["status"]));

        var stop = await sms.SendAsync(Msg(NotifyChannels.Sms, "+380671111111", "Тест"));
        Assert.False(stop.Ok);
        Assert.False(stop.Transient);
        Assert.Contains("RECIPIENT_IN_STOPLIST", stop.Error);

        var ghost = await sms.SendAsync(Msg(NotifyChannels.Sms, "+380670000000", "Тест"));
        Assert.True(ghost.Ok, ghost.Error);
        Assert.Equal("UNDELIVERED", (await Until(() => Locked(s => s.PhoneMessages.Single(m => m.Id == ghost.ProviderMessageId)), m => m.Status != "ACCEPTED", "статус не змінився")).Status);

        Engine.AddRule("notify", "turbosms.send", ScenarioOutcomes.Down, 1);
        var down = await sms.SendAsync(Msg(NotifyChannels.Sms, "+380675551235", "Тест"));
        Assert.False(down.Ok);
        Assert.True(down.Transient);
    }

    [Fact]
    public async Task Patient_links_telegram_through_the_sandbox_bot_receives_messages_and_stop_revokes_the_link()
    {
        var config = Lis.Services.GetRequiredService<IConfiguration>();
        var link = $"https://t.me/medlink_lab_sandbox_bot?start={MessengerLinkToken.Create(config, Patient)}";
        await Operator("/sandbox/notify/connect", new() { ["channel"] = "TELEGRAM", ["code"] = link, ["name"] = "Олена" });
        var chat = Locked(s => s.BotChats.Values.Single(c => c.Channel == "TELEGRAM" && c.Name == "Олена"));
        Assert.Contains("ЛІС прийняла", chat.LastWebhook);
        var linked = await InTenant((_, db) => db.PatientMessengerLinks.AsNoTracking().SingleAsync(l => l.PatientId == Patient && l.Channel == NotifyChannels.Telegram && l.RevokedAt == null));
        Assert.Equal(chat.Id, linked.ExternalId);
        Assert.Contains(Locked(s => s.PhoneMessages.ToList()), m => m.Channel == "TELEGRAM" && m.Direction == "OUT" && m.To == chat.Id);

        var tg = Provider(NotifyChannels.Telegram);
        var sent = await tg.SendAsync(Msg(NotifyChannels.Telegram, chat.Id, "Ваші результати готові"));
        Assert.True(sent.Ok, sent.Error);
        Assert.Equal("DELIVERED", (await Until(() => Locked(s => s.PhoneMessages.Single(m => m.Id == sent.ProviderMessageId)), m => m.Status != "ACCEPTED", "не доставлено")).Status);
        var unknown = await tg.SendAsync(Msg(NotifyChannels.Telegram, "424242", "Тест"));
        Assert.False(unknown.Ok);
        Assert.Contains("chat not found", unknown.Error);

        await Operator($"/sandbox/notify/chats/TELEGRAM/{chat.Id}/stop");
        Assert.NotNull((await InTenant((_, db) => db.PatientMessengerLinks.AsNoTracking().SingleAsync(l => l.Id == linked.Id))).RevokedAt);
        var blocked = await tg.SendAsync(Msg(NotifyChannels.Telegram, chat.Id, "Тест"));
        Assert.False(blocked.Ok);
        Assert.Contains("blocked", blocked.Error);

        var entries = await _x.Sandbox.Services.GetRequiredService<SandboxJournal>().QueryAsync(new JournalQuery { Module = "notify", Take = 50 });
        Assert.Contains(entries, e => e.Operation == "telegram.send" && e.Path!.Contains("/bot***/"));
        Assert.DoesNotContain(entries, e => (e.Path ?? "").Contains(SandboxFactory.TelegramToken));
        Assert.Contains(entries, e => e.Operation == "telegram.webhook" && e.Direction == "OUT");
    }

    [Fact]
    public async Task Patient_opens_the_viber_bot_with_a_signed_webhook_gets_the_welcome_and_the_bot_messages()
    {
        var config = Lis.Services.GetRequiredService<IConfiguration>();
        const string patient = "0b000000-0000-0000-0000-000000000005";
        await Operator("/sandbox/notify/connect", new() { ["channel"] = "VIBER", ["code"] = MessengerLinkToken.Create(config, patient), ["name"] = "Ігор" });
        var chat = Locked(s => s.BotChats.Values.Single(c => c.Channel == "VIBER" && c.Name == "Ігор"));
        var linked = await InTenant((_, db) => db.PatientMessengerLinks.AsNoTracking().SingleAsync(l => l.PatientId == patient && l.Channel == NotifyChannels.Viber && l.RevokedAt == null));
        Assert.Equal(chat.Id, linked.ExternalId);
        Assert.Contains(Locked(s => s.PhoneMessages.ToList()), m => m.Channel == "VIBER" && m.Direction == "OUT" && m.To == chat.Id && m.Status == "DELIVERED");

        var viber = Provider(NotifyChannels.Viber);
        var sent = await viber.SendAsync(Msg(NotifyChannels.Viber, chat.Id, "Ваші результати готові"));
        Assert.True(sent.Ok, sent.Error);
        var stranger = await viber.SendAsync(Msg(NotifyChannels.Viber, "nobody==", "Тест"));
        Assert.False(stranger.Ok);
        Assert.Contains("receiverNotRegistered", stranger.Error);

        await Operator($"/sandbox/notify/chats/VIBER/{Uri.EscapeDataString(chat.Id)}/stop");
        Assert.NotNull((await InTenant((_, db) => db.PatientMessengerLinks.AsNoTracking().SingleAsync(l => l.Id == linked.Id))).RevokedAt);
    }

    [Fact]
    public async Task Lis_imap_inbox_reads_the_sandbox_mailbox_and_marks_letters_seen()
    {
        var imap = _x.Sandbox.Services.GetRequiredService<ImapServer>();
        Assert.True(imap.BoundPort > 0);
        var subject = "Направлення " + Guid.NewGuid().ToString("N")[..6];
        NotifySystem.AddMail(Store, "partner@example.com", "Лабораторія-партнер", subject, "Прошу виконати дослідження", "направлення.pdf", "application/pdf", Encoding.ASCII.GetBytes("%PDF-1.4 sandbox"));
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Lab:Mail:Imap:Host"] = "127.0.0.1", ["Lab:Mail:Imap:Port"] = imap.BoundPort.ToString(), ["Lab:Mail:Imap:UseSsl"] = "false",
            ["Lab:Mail:Imap:User"] = "lab@medlink.test", ["Lab:Mail:Imap:Password"] = SandboxFactory.ImapPassword
        }).Build();
        var inbox = new ImapMailInbox(config);
        var mails = await inbox.FetchUnseenAsync();
        var mail = Assert.Single(mails, m => m.Subject == subject);
        Assert.Equal("partner@example.com", mail.FromAddress);
        Assert.Equal("Лабораторія-партнер", mail.FromName);
        Assert.Contains("Прошу виконати", mail.Body);
        var att = Assert.Single(mail.Attachments);
        Assert.Equal("направлення.pdf", att.FileName);
        Assert.Equal("%PDF-1.4 sandbox", Encoding.ASCII.GetString(att.Content));
        Assert.True(Locked(s => s.Mailbox.Single(m => m.Subject == subject).Seen));
        Assert.DoesNotContain(await inbox.FetchUnseenAsync(), m => m.Subject == subject);

        var wrong = new ImapMailInbox(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Lab:Mail:Imap:Host"] = "127.0.0.1", ["Lab:Mail:Imap:Port"] = imap.BoundPort.ToString(), ["Lab:Mail:Imap:UseSsl"] = "false",
            ["Lab:Mail:Imap:User"] = "lab@medlink.test", ["Lab:Mail:Imap:Password"] = "wrong"
        }).Build());
        await Assert.ThrowsAnyAsync<Exception>(() => wrong.FetchUnseenAsync());
    }

    [Fact]
    public void Imap_tokenizer_and_sequence_sets_follow_the_protocol()
    {
        Assert.Equal(new[] { "A1", "LOGIN", "lab@medlink.test", "pa ss\"x" }, ImapSession.Tokenize("A1 LOGIN lab@medlink.test \"pa ss\\\"x\""));
        Assert.Equal(new[] { "A2", "UID", "FETCH", "1:3", "(UID BODY.PEEK[])" }, ImapSession.Tokenize("A2 UID FETCH 1:3 (UID BODY.PEEK[])"));
        var list = Enumerable.Range(1, 5).Select(i => (i, new MailRec { Uid = i * 10 })).ToList();
        Assert.Equal(new long[] { 20, 30, 50 }, ImapSession.Select(list, "20:30,50", uid: true).Select(x => x.M.Uid));
        Assert.Equal(new[] { 4, 5 }, ImapSession.Select(list, "4:*", uid: false).Select(x => x.Seq));
        var mime = ImapSession.Mime(new MailRec { Uid = 1, MessageId = "m1@test", From = "a@b.c", Subject = "Тема", Text = "Текст", Date = DateTime.UtcNow });
        Assert.Contains("Subject: =?UTF-8?B?", mime);
        Assert.Contains("Content-Transfer-Encoding: base64", mime);
    }
}
