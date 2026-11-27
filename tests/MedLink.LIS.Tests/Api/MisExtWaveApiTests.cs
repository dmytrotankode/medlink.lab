// Пакет 3.6 «МІС-розширення»: пошта направлень (РМК за листами IMAP, створення направлення з вкладення, відповідь з ЛІС), зіставлення лікарів і організацій ЄСОЗ
// з пам'яттю ручного вибору, створення персони в ЄСОЗ через MedLink (FR-TND-020, FR-TND-037), права, ізоляція організацій; прямі тести пунктів матриці покриття МІС (джерело каталогу MedLink — етап 4).
using System.Net;
using System.Net.Http.Json;
using System.Net.Mail;
using System.Text;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Notifications;
using MedLink.LIS.Core.Clinical;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MedLink.LIS.Tests.Api;

/// <summary>Скринька з листами в пам'яті (мережі IMAP немає) і журнал відправлених відповідей.</summary>
public sealed class MisExtFakeInbox : IMailInbox
{
    public List<ParsedMail> Mails { get; } = new();
    public bool IsConfigured => true;
    public Task<IReadOnlyList<ParsedMail>> FetchUnseenAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ParsedMail>>(Mails.ToList());
}

public sealed class MisExtRecordingSmtp : ISmtpTransport
{
    public List<MailMessage> Sent { get; } = new();
    public Task SendAsync(NotifyEmailOptions options, MailMessage message, CancellationToken ct)
    {
        Sent.Add(new MailMessage(message.From!, message.To[0]) { Subject = message.Subject, Body = message.Body });
        return Task.CompletedTask;
    }
}

public sealed class MisExtMailFactory : LisApiFactory
{
    public MisExtFakeInbox Inbox { get; } = new();
    public MisExtRecordingSmtp Smtp { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Notify:Email:Host", "smtp.test.local");
        builder.UseSetting("Notify:Email:From", "lab@test.local");
        builder.ConfigureTestServices(s =>
        {
            s.RemoveAll<IMailInbox>();
            s.AddSingleton<IMailInbox>(Inbox);
            s.RemoveAll<ISmtpTransport>();
            s.AddSingleton<ISmtpTransport>(Smtp);
        });
    }
}

/// <summary>Скринька закріплена за іншою організацією (Lab:Mail:Imap:TenantId): поточна організація її не бачить.</summary>
public sealed class MisExtForeignInboxFactory : LisApiFactory
{
    public MisExtFakeInbox Inbox { get; } = new();

    protected override IEnumerable<KeyValuePair<string, string?>> ExtraSettings => new Dictionary<string, string?> { ["Lab:Mail:Imap:TenantId"] = "00000000-0000-4000-8000-0000000000ff" };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(s => { s.RemoveAll<IMailInbox>(); s.AddSingleton<IMailInbox>(Inbox); });
    }
}

public class MisExtForeignInboxApiTests : IClassFixture<MisExtForeignInboxFactory>
{
    private readonly MisExtForeignInboxFactory _f;
    public MisExtForeignInboxApiTests(MisExtForeignInboxFactory f) => _f = f;

    [Fact]
    public async Task Mailbox_bound_to_another_tenant_is_not_polled_and_creates_no_cards()
    {
        _f.Inbox.Mails.Add(new ParsedMail("<foreign@clinic.test>", "doctor@clinic.test", null, "Чужа скринька", DateTime.UtcNow, "Текст", Array.Empty<ParsedMailAttachment>()));
        var reg = _f.As(DemoDataSeeder.Registrar);
        var poll = JsonNode.Parse(await (await reg.PostAsync("/api/v1/lab/mail/poll", null)).Content.ReadAsStringAsync())!;
        Assert.False(poll["configured"]!.GetValue<bool>());
        Assert.Equal(0, poll["created"]!.GetValue<int>());
        var list = JsonNode.Parse(await (await reg.GetAsync("/api/v1/lab/mail/cards")).Content.ReadAsStringAsync())!;
        Assert.False(list["configured"]!.GetValue<bool>());
        Assert.Empty(list["items"]!.AsArray());
    }
}

public class MisExtWaveApiTests : IClassFixture<MisExtMailFactory>
{
    private const string Patient = "0b000000-0000-0000-0000-000000000005";
    private readonly MisExtMailFactory _f;
    public MisExtWaveApiTests(MisExtMailFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }
    private static string S(JsonNode? n) => n!.GetValue<string>();

    private Task<T> Db<T>(Func<LisDbContext, Task<T>> f) => _f.InTenantAsync(f);

    [Fact]
    public async Task Mail_poll_creates_card_with_attachment_idempotently_then_order_and_reply()
    {
        var pdf = System.Text.Encoding.ASCII.GetBytes("%PDF-1.4 направлення");
        _f.Inbox.Mails.Add(new ParsedMail("<msg-1@clinic.test>", "doctor@clinic.test", "Лікар Клініки", "Направлення на ЗАК", DateTime.UtcNow, "Прошу виконати аналіз",
            new[] { new ParsedMailAttachment("referral.pdf", "application/pdf", pdf) }));
        var reg = _f.As(DemoDataSeeder.Registrar);

        var first = await Json(await reg.PostAsync("/api/v1/lab/mail/poll", null));
        Assert.Equal(1, first["created"]!.GetValue<int>());
        var second = await Json(await reg.PostAsync("/api/v1/lab/mail/poll", null));
        Assert.Equal(0, second["created"]!.GetValue<int>()); // той самий Message-Id — без дубля

        var list = await Json(await reg.GetAsync("/api/v1/lab/mail/cards"));
        var item = list["items"]!.AsArray().First(c => S(c!["subject"]) == "Направлення на ЗАК")!;
        Assert.StartsWith("РМК-", S(item["number"]));
        var card = await Json(await reg.GetAsync($"/api/v1/lab/mail/cards/{S(item["id"])}"));
        var attId = S(card["attachments"]![0]!["id"]);
        var file = await reg.GetAsync($"/api/v1/lab/mail/cards/{S(item["id"])}/attachments/{attId}");
        Assert.Equal(pdf, await file.Content.ReadAsByteArrayAsync());

        // «Створити направлення» з вкладення: замовлення пов'язане з карткою, файл скопійовано у вкладення замовлення
        var made = await Json(await reg.PostAsJsonAsync($"/api/v1/lab/mail/cards/{S(item["id"])}/create-order", new
        {
            attachmentId = attId,
            referral = new { context = "AMBULATORY", source = "PARTNER", patientId = Patient, items = new[] { new { interventionCode = "DEMO-LAB-CBC", indicators = new[] { "WBC", "RBC", "HGB", "HCT", "PLT" } } } }
        }));
        var orderId = S(made["orderId"]);
        Assert.True(await Db(db => db.Attachments.AnyAsync(a => a.OrderId == orderId && a.Kind == "REFERRAL_SCAN")));
        Assert.Equal("PROCESSED", S((await Json(await reg.GetAsync($"/api/v1/lab/mail/cards/{S(item["id"])}")))["status"]));
        Assert.Equal(System.Net.HttpStatusCode.Conflict, (await reg.PostAsJsonAsync($"/api/v1/lab/mail/cards/{S(item["id"])}/create-order", new { attachmentId = attId, referral = new { } })).StatusCode);

        // Відповідь надсилається з ЛІС
        var reply = await Json(await reg.PostAsJsonAsync($"/api/v1/lab/mail/cards/{S(item["id"])}/reply", new { body = "Направлення прийнято" }));
        Assert.Equal("SENT", S(reply["status"]));
        Assert.Contains(_f.Smtp.Sent, m => m.To[0].Address == "doctor@clinic.test" && m.Body == "Направлення прийнято" && m.Subject.StartsWith("Re:"));
    }

    [Fact]
    public async Task Doctor_match_is_remembered_after_manual_choice()
    {
        var reg = _f.As(DemoDataSeeder.Registrar);
        const string remote = "ehealth-employee-unknown-1";
        var before = await Json(await reg.GetAsync($"/api/v1/lab/ehealth/party-map/resolve?kind=DOCTOR&ehealthId={remote}"));
        Assert.False(before["matched"]!.GetValue<bool>());

        await Json(await reg.PutAsJsonAsync("/api/v1/lab/ehealth/party-map", new { kind = "DOCTOR", ehealthId = remote, localId = DemoDataSeeder.Doctor }));
        var after = await Json(await reg.GetAsync($"/api/v1/lab/ehealth/party-map/resolve?kind=DOCTOR&ehealthId={remote}"));
        Assert.True(after["matched"]!.GetValue<bool>());
        Assert.Equal(DemoDataSeeder.Doctor, S(after["localId"]));
        Assert.Equal("MANUAL", S(after["matchedBy"]));

        // збіг ідентифікатора з довідником — автоматично
        var auto = await Json(await reg.GetAsync($"/api/v1/lab/ehealth/party-map/resolve?kind=DOCTOR&ehealthId={DemoDataSeeder.Technician}"));
        Assert.Equal("AUTO", S(auto["matchedBy"]));
        Assert.Equal(System.Net.HttpStatusCode.NotFound, (await reg.PutAsJsonAsync("/api/v1/lab/ehealth/party-map", new { kind = "DOCTOR", ehealthId = "x", localId = "no-such" })).StatusCode);
    }

    [Fact]
    public async Task Person_is_created_in_ehealth_via_proxy_for_patient_without_person()
    {
        var doc = _f.As(DemoDataSeeder.Doctor);
        await EhealthKit.LoginAsync(doc);
        var first = await Json(await doc.PostAsJsonAsync("/api/v1/lab/ehealth/persons/ensure", new { patientId = Patient }));
        Assert.True(first["created"]!.GetValue<bool>());
        var personId = S(first["personId"]);
        var again = await Json(await doc.PostAsJsonAsync("/api/v1/lab/ehealth/persons/ensure", new { patientId = Patient }));
        Assert.False(again["created"]!.GetValue<bool>());
        Assert.Equal(personId, S(again["personId"]));
    }

    private static async Task Denied(HttpResponseMessage r, string operationName)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.StatusCode == HttpStatusCode.Forbidden, $"очікувано 403, отримано {(int)r.StatusCode}: {text}");
        Assert.Contains("«" + ApplicationOperations.GetDeclaredOperations().Single(o => o.OperationName == operationName).OperationCaption + "»", JsonNode.Parse(text)!["detail"]!.GetValue<string>());
    }

    [Fact]
    public async Task Mail_and_party_actions_are_guarded_by_their_own_operations()
    {
        // кур'єр не бачить пошту направлень і не зіставляє лікарів
        await Denied(await _f.As(DemoDataSeeder.Courier).GetAsync("/api/v1/lab/mail/cards"), nameof(ApplicationOperations.MailCardsRead));
        await Denied(await _f.As(DemoDataSeeder.Courier).PostAsync("/api/v1/lab/mail/poll", null), nameof(ApplicationOperations.MailCardsProcess));
        await Denied(await _f.As(DemoDataSeeder.Courier).PostAsJsonAsync("/api/v1/lab/mail/cards/x/reply", new { body = "x" }), nameof(ApplicationOperations.MailCardsReply));
        await Denied(await _f.As(DemoDataSeeder.Courier).PutAsJsonAsync("/api/v1/lab/ehealth/party-map", new { kind = "DOCTOR", ehealthId = "x", localId = "y" }), nameof(ApplicationOperations.EhealthPartyMapManage));
        await Denied(await _f.As(DemoDataSeeder.Courier).GetAsync("/api/v1/lab/ehealth/party-map"), nameof(ApplicationOperations.ReferralsRead));
        Assert.Equal(HttpStatusCode.OK, (await _f.As(DemoDataSeeder.Technician).GetAsync("/api/v1/lab/mail/cards")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _f.As(DemoDataSeeder.Doctor).GetAsync("/api/v1/lab/ehealth/party-map")).StatusCode);
        // медсестра пункту забору зіставляє лікарів, але пошти направлень не бачить
        await Denied(await _f.As(DemoDataSeeder.Nurse).GetAsync("/api/v1/lab/mail/cards"), nameof(ApplicationOperations.MailCardsRead));
        var party = await _f.As(DemoDataSeeder.Nurse).PutAsJsonAsync("/api/v1/lab/ehealth/party-map", new { kind = "DOCTOR", ehealthId = "ehealth-nurse-map-1", localId = DemoDataSeeder.Doctor });
        Assert.Equal(HttpStatusCode.OK, party.StatusCode);
    }

    [Fact]
    public async Task Party_map_validates_kind_and_deletes_and_lookup_returns_requester_block()
    {
        var reg = _f.As(DemoDataSeeder.Registrar);
        Assert.Equal(HttpStatusCode.BadRequest, (await reg.GetAsync("/api/v1/lab/ehealth/party-map/resolve?kind=PATIENT&ehealthId=1")).StatusCode);
        var saved = await Json(await reg.PutAsJsonAsync("/api/v1/lab/ehealth/party-map", new { kind = "ORGANIZATION", ehealthId = "ehealth-org-77", localId = await Db(db => db.Payers.Select(p => p.Id).FirstAsync()) }));
        Assert.Equal("MANUAL", S(saved["matchedBy"]));
        var list = await Json(await reg.GetAsync("/api/v1/lab/ehealth/party-map?kind=ORGANIZATION"));
        Assert.Contains(list.AsArray(), m => S(m!["ehealthId"]) == "ehealth-org-77");
        Assert.Equal(HttpStatusCode.NoContent, (await reg.DeleteAsync($"/api/v1/lab/ehealth/party-map/{S(saved["id"])}")).StatusCode);
        Assert.DoesNotContain((await Json(await reg.GetAsync("/api/v1/lab/ehealth/party-map?kind=ORGANIZATION"))).AsArray(), m => S(m!["ehealthId"]) == "ehealth-org-77");

        // блок requester у пошуку е-направлення: збережене зіставлення діє автоматично
        var referralId = await _f.NewMirrorReferralAsync("MX36-0001-AAAA");
        await Db(async db => { (await db.Referrals.FirstAsync(r => r.Id == referralId)).RequesterId = "ehealth-doctor-lookup"; await db.SaveChangesAsync(); return 0; });
        var before = await Json(await reg.GetAsync("/api/v1/lab/referrals/ehealth/lookup?number=MX36-0001-AAAA"));
        Assert.False(before["requester"]!["matched"]!.GetValue<bool>());
        await Json(await reg.PutAsJsonAsync("/api/v1/lab/ehealth/party-map", new { kind = "DOCTOR", ehealthId = "ehealth-doctor-lookup", localId = DemoDataSeeder.Doctor }));
        var after = await Json(await reg.GetAsync("/api/v1/lab/referrals/ehealth/lookup?number=MX36-0001-AAAA"));
        Assert.True(after["requester"]!["matched"]!.GetValue<bool>());
        Assert.Equal(DemoDataSeeder.Doctor, S(after["requester"]!["localId"]));
    }

    [Fact]
    public async Task Card_status_and_assignee_update_validates_status_and_numbers_cards_per_year()
    {
        _f.Inbox.Mails.Add(new ParsedMail("<msg-status@clinic.test>", "lab@clinic.test", null, "Статус картки", new DateTime(2026, 3, 5, 10, 0, 0, DateTimeKind.Utc), "Текст", Array.Empty<ParsedMailAttachment>()));
        var reg = _f.As(DemoDataSeeder.Registrar);
        await Json(await reg.PostAsync("/api/v1/lab/mail/poll", null));
        var item = (await Json(await reg.GetAsync("/api/v1/lab/mail/cards?search=Статус картки")))["items"]!.AsArray().Single()!;
        Assert.StartsWith("РМК-2026-", S(item["number"]));
        Assert.Equal(HttpStatusCode.BadRequest, (await reg.PutAsJsonAsync($"/api/v1/lab/mail/cards/{S(item["id"])}", new { status = "BOGUS" })).StatusCode);
        var upd = await Json(await reg.PutAsJsonAsync($"/api/v1/lab/mail/cards/{S(item["id"])}", new { status = "IN_PROGRESS", assigneeId = DemoDataSeeder.Registrar, note = "Беру в роботу" }));
        Assert.Equal("IN_PROGRESS", S(upd["status"]));
        Assert.Equal(DemoDataSeeder.Registrar, S(upd["assigneeId"]));
        Assert.Equal(HttpStatusCode.NotFound, (await reg.GetAsync($"/api/v1/lab/mail/cards/{S(item["id"])}/attachments/no-such")).StatusCode);
        Assert.True(await Db(db => db.AuditLog.AnyAsync(a => a.Entity == "lab_mail_card" && a.EntityId == S(item["id"]))));
    }

    [Fact]
    public async Task Reply_failure_is_recorded_and_card_stays_new()
    {
        _f.Inbox.Mails.Add(new ParsedMail("<msg-reply-fail@clinic.test>", "bad address", null, "Невдала відповідь", DateTime.UtcNow, "Текст", Array.Empty<ParsedMailAttachment>()));
        var reg = _f.As(DemoDataSeeder.Registrar);
        await Json(await reg.PostAsync("/api/v1/lab/mail/poll", null));
        var id = S((await Json(await reg.GetAsync("/api/v1/lab/mail/cards?search=Невдала відповідь")))["items"]!.AsArray().Single()!["id"]);
        Assert.Equal(HttpStatusCode.BadRequest, (await reg.PostAsJsonAsync($"/api/v1/lab/mail/cards/{id}/reply", new { body = "  " })).StatusCode);
        var reply = await Json(await reg.PostAsJsonAsync($"/api/v1/lab/mail/cards/{id}/reply", new { body = "Текст відповіді" }));
        Assert.Equal("FAILED", S(reply["status"]));
        Assert.Equal("NEW", S((await Json(await reg.GetAsync($"/api/v1/lab/mail/cards/{id}")))["status"]));
    }
}

[Collection("api")]
public class MisCoverageWaveApiTests
{
    private const string Patient = "0b000000-0000-0000-0000-000000000005";
    private readonly LisApiFactory _f;
    public MisCoverageWaveApiTests(LisApiFactory f) => _f = f;

    private static async Task<JsonNode> Json(HttpResponseMessage r)
    {
        var text = await r.Content.ReadAsStringAsync();
        Assert.True(r.IsSuccessStatusCode, $"{(int)r.StatusCode} {r.RequestMessage?.Method} {r.RequestMessage?.RequestUri}: {text}");
        return JsonNode.Parse(text)!;
    }
    private static string S(JsonNode? n) => n!.GetValue<string>();

    private Task<T> Db<T>(Func<LisDbContext, Task<T>> f) => _f.InTenantAsync(f);

    private Task<HttpResponseMessage> Refer(object body) => _f.As(DemoDataSeeder.Doctor).PostAsJsonAsync("/api/v1/lab/mis/referrals", body);
    private static readonly string[] Five = { "WBC", "RBC", "HGB", "HCT", "PLT" };
    private static object Cbc(params string[] ind) => new { interventionCode = "DEMO-LAB-CBC", indicators = ind.Length == 0 ? Five : ind };

    private async Task<JsonNode> NewReferral(string context = "AMBULATORY", object? package = null, params object[] items)
    {
        var body = new Dictionary<string, object?>
        {
            ["misReferralId"] = Guid.NewGuid().ToString(), ["context"] = context, ["source"] = context == "INPATIENT" ? null : "POLYCLINIC", ["patientId"] = Patient,
            ["doctorId"] = DemoDataSeeder.Doctor, ["items"] = items.Length == 0 ? new object[] { Cbc() } : items, ["package"] = package
        };
        if (context == "INPATIENT") { body["department"] = "Хірургія"; body["ward"] = "3"; body["bed"] = "2"; }
        return await Json(await Refer(body));
    }

    // ---- FR-MIS-011, 012, 031, 032: вибір показників (чиста логіка)
    private static LabTestDefinition T(string code, string? formula = null) => new() { Code = code, Name = code, Formula = formula };

    [Fact]
    public void Indicator_selection_modes_required_minimum_and_dependent_components()
    {
        var hgb = new ServiceIndicator(T("HGB"), true, true, 1);
        var rbc = new ServiceIndicator(T("RBC"), false, true, 2);
        var mch = new ServiceIndicator(T("MCH", "HGB / RBC * 10"), false, false, 3);
        var defs = new List<ServiceIndicator> { hgb, rbc, mch };

        // FR-MIS-011: FIXED — виконується весь склад послуги, вибір лікаря не потрібен
        var fixedMap = new LabInterventionMap { IndicatorSelectionMode = SelectionModes.Fixed };
        Assert.Equal(3, MisReferralService.Validate(fixedMap, defs, Array.Empty<string>(), "X").Selected.Count);

        // FR-MIS-031: SELECTABLE — мінімум один показник
        var selectable = new LabInterventionMap { IndicatorSelectionMode = SelectionModes.Selectable, MinSelected = 1 };
        Assert.Equal("no-indicators-selected", Assert.ThrowsAny<LisException>(() => MisReferralService.Validate(selectable, defs, Array.Empty<string>(), "X")).Code);

        // FR-MIS-012: обов'язковий показник не можна зняти; невідомий — відхиляється
        Assert.Equal("required-indicator-missing", Assert.ThrowsAny<LisException>(() => MisReferralService.Validate(selectable, defs, new[] { "RBC" }, "X")).Code);
        Assert.Equal("unknown-indicator", Assert.ThrowsAny<LisException>(() => MisReferralService.Validate(selectable, defs, new[] { "HGB", "TSH" }, "X")).Code);

        // FR-MIS-032: розрахунковий показник додає складові з формули
        var (selected, auto) = MisReferralService.Validate(selectable, defs, new[] { "HGB", "MCH" }, "X");
        Assert.Contains("RBC", auto);
        Assert.Equal(new[] { "HGB", "RBC", "MCH" }, selected.Select(s => s.Test.Code).ToArray());
    }

    // ---- FR-MIS-035, FR-SVA-012, FR-SVA-015: зміна складу позиції
    [Fact]
    public async Task Indicator_change_requires_reason_for_addition_and_is_blocked_after_analysis_started()
    {
        var created = await NewReferral();
        var orderId = S(created["orderId"]);
        var itemId = S(created["items"]!.AsArray()[0]!["itemId"]);
        var tech = _f.As(DemoDataSeeder.Technician);
        string Url() => $"/api/v1/lab/mis/referrals/{orderId}/items/{itemId}/indicators";

        // дозамовлення без причини — відмова; з причиною — новий тест і подія ITEM_INDICATORS_CHANGED
        var withExtra = new[] { "WBC", "RBC", "HGB", "HCT", "PLT", "NEUT_ABS" };
        var noReason = await tech.PutAsJsonAsync(Url(), new { indicators = withExtra, selectedBy = "LAB_DOCTOR" });
        Assert.True((int)noReason.StatusCode is 400 or 422, await noReason.Content.ReadAsStringAsync());
        await Json(await tech.PutAsJsonAsync(Url(), new { indicators = withExtra, selectedBy = "LAB_DOCTOR", reason = "Підозра на нейтропенію" }));
        Assert.True(await Db(db => db.OrderTests.AnyAsync(t => t.OrderId == orderId && t.TestCode == "NEUT_ABS" && t.Status != OrderTestStatuses.Rejected)));
        Assert.True(await Db(db => db.MisEvents.AnyAsync(e => e.OrderId == orderId && e.Event == MisEvents.ItemIndicatorsChanged)));
        Assert.True(await Db(db => db.AuditLog.AnyAsync(a => a.Entity == "lab_order_item" && a.EntityId == itemId)));

        // обов'язковий показник не знімається (замок)
        var noHgb = await tech.PutAsJsonAsync(Url(), new { indicators = new[] { "WBC", "RBC", "HCT", "PLT" }, selectedBy = "LAB_DOCTOR", reason = "x" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noHgb.StatusCode);

        // зняття до початку аналізу: «Знято лікарем»
        await Json(await tech.PutAsJsonAsync(Url(), new { indicators = Five, selectedBy = "LAB_DOCTOR", reason = "Знято" }));
        Assert.Equal("Знято лікарем", await Db(db => db.OrderTests.Where(t => t.OrderId == orderId && t.TestCode == "NEUT_ABS").Select(t => t.RejectReason).FirstAsync()));

        // повторне дозамовлення створює новий тест; коли він уже в аналізі — зняти не можна
        await Json(await tech.PutAsJsonAsync(Url(), new { indicators = withExtra, selectedBy = "LAB_DOCTOR", reason = "Повторно" }));
        await Db(async db => { (await db.OrderTests.FirstAsync(t => t.OrderId == orderId && t.TestCode == "NEUT_ABS" && t.Status != OrderTestStatuses.Rejected)).Status = OrderTestStatuses.InAnalysis; await db.SaveChangesAsync(); return 0; });
        var late = await tech.PutAsJsonAsync(Url(), new { indicators = Five, selectedBy = "LAB_DOCTOR", reason = "Пізно" });
        Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);
    }

    // ---- FR-MIS-033: живий підсумок вікна — показники, пробірки, вартість
    [Fact]
    public async Task Selection_preview_summary_has_count_tubes_and_price_fields()
    {
        var ok = await Json(await _f.As(DemoDataSeeder.Doctor).PostAsJsonAsync("/api/v1/lab/mis/catalog/selection-preview", new { interventionCode = "DEMO-LAB-CBC", indicators = Five }));
        var summary = ok["summary"]!;
        Assert.Equal(5, summary["count"]!.GetValue<int>());
        Assert.True(summary["newTubes"]!.GetValue<int>() >= 1);
        Assert.True(summary.AsObject().ContainsKey("price"));
    }

    // ---- FR-PKG-002, FR-PKG-006: пакет
    [Fact]
    public async Task Package_changed_by_doctor_is_stored_and_unavailable_part_goes_to_send_out_while_rest_is_accepted()
    {
        var created = await NewReferral("INPATIENT", new { code = "PKG-T-1", name = "Пакет тест", changedByDoctor = true }, Cbc(), new { interventionCode = "DEMO-LAB-TM", indicators = new[] { "CA125" } });
        var orderId = S(created["orderId"]);
        Assert.True(await Db(db => db.Orders.Where(o => o.Id == orderId).Select(o => o.PackageChangedByDoctor).FirstAsync()));

        var tests = created["items"]!.AsArray().SelectMany(i => i!["tests"]!.AsArray()).Select(t => t!).ToList();
        Assert.Equal(RoutingStatuses.NoEquipment, S(tests.First(t => S(t["code"]) == "CA125")["routingStatus"]));
        Assert.All(tests.Where(t => S(t["code"]) != "CA125"), t => Assert.Equal(RoutingStatuses.Proposed, S(t["routingStatus"])));

        var tech = _f.As(DemoDataSeeder.Technician);
        await Json(await tech.PostAsJsonAsync($"/api/v1/lab/distribution/{orderId}/confirm", new { noEquipment = new[] { new { orderTestId = S(tests.First(t => S(t["code"]) == "CA125")["orderTestId"]), action = "SENDOUT" } } }));
        var received = await Db(db => db.MisEvents.Where(e => e.OrderId == orderId && e.Event == MisEvents.Received).Select(e => e.Payload).FirstAsync());
        Assert.Contains("noEquipment", received);
    }

    // ---- FR-SVA-006: ручний метод — прилад типу MANUAL
    [Fact]
    public async Task Confirmation_can_route_test_without_equipment_to_manual_workplace()
    {
        var created = await NewReferral("INPATIENT", null, new { interventionCode = "DEMO-LAB-TM", indicators = new[] { "CA125" } });
        var orderId = S(created["orderId"]);
        var ca = created["items"]!.AsArray().SelectMany(i => i!["tests"]!.AsArray()).First(t => S(t!["code"]) == "CA125")!;
        await Json(await _f.As(DemoDataSeeder.Technician).PostAsJsonAsync($"/api/v1/lab/distribution/{orderId}/confirm", new { noEquipment = new[] { new { orderTestId = S(ca["orderTestId"]), action = "MANUAL" } } }));
        var t = await Db(db => db.OrderTests.Where(x => x.Id == S(ca["orderTestId"])).Select(x => new { x.RoutingStatus, x.RoutedBy }).FirstAsync());
        Assert.Equal(RoutingStatuses.Manual, t.RoutingStatus);
        Assert.Equal("MANUAL", t.RoutedBy);
    }

    // ---- FR-RTE-009, FR-SVA-007: вимкнення показника на приладі переназначає чергу, зміна пишеться в аудит
    [Fact]
    public async Task Disabling_indicator_on_analyzer_reroutes_pending_tests_and_is_audited()
    {
        var created = await NewReferral("AMBULATORY", null, Cbc());
        var orderId = S(created["orderId"]);
        var from = await Db(db => db.OrderTests.Where(t => t.OrderId == orderId && t.TestCode == "PLT").Select(t => t.AssignedAnalyzerId).FirstAsync());
        Assert.NotNull(from);
        var before = DateTime.UtcNow.AddSeconds(-1);
        var admin = _f.As(DemoDataSeeder.Admin);
        var res = await Json(await admin.PutAsJsonAsync("/api/v1/lab/analyzer-services/DEMO-LAB-CBC", new { @params = new[] { new { analyzerId = from, testCode = "PLT", isEnabled = false } } }));
        Assert.NotNull(res["rerouted"]);
        var now = await Db(db => db.OrderTests.Where(t => t.OrderId == orderId && t.TestCode == "PLT").Select(t => t.AssignedAnalyzerId).FirstAsync());
        Assert.NotEqual(from, now);
        Assert.True(await Db(db => db.RoutingLog.AnyAsync(l => l.OrderId == orderId && l.FromAnalyzerId == from)));
        Assert.True(await Db(db => db.AuditLog.AnyAsync(a => a.At >= before && a.Entity.StartsWith("lab_analyzer"))));
        // повернути стан
        await Json(await admin.PutAsJsonAsync("/api/v1/lab/analyzer-services/DEMO-LAB-CBC", new { @params = new[] { new { analyzerId = from, testCode = "PLT", isEnabled = true } } }));
    }

    // ---- FR-RTE-011: rerun лишається в черзі того самого приладу
    [Fact]
    public async Task Rerun_test_stays_in_queue_of_the_same_analyzer()
    {
        var created = await NewReferral("AMBULATORY", null, Cbc());
        var orderId = S(created["orderId"]);
        var tech = _f.As(DemoDataSeeder.Technician);
        await Json(await tech.PostAsJsonAsync($"/api/v1/lab/distribution/{orderId}/confirm", new { }));
        var test = await Db(db => db.OrderTests.Where(t => t.OrderId == orderId && t.TestCode == "WBC").Select(t => new { t.Id, t.AssignedAnalyzerId }).FirstAsync());
        await Db(async db => { (await db.OrderTests.FirstAsync(t => t.Id == test.Id)).Status = OrderTestStatuses.Rerun; await db.SaveChangesAsync(); return 0; });
        var queue = await Json(await tech.GetAsync($"/api/v1/lab/analyzers/{test.AssignedAnalyzerId}/queue"));
        Assert.Contains(test.Id, queue.ToJsonString());
        Assert.Equal(test.AssignedAnalyzerId, await Db(db => db.OrderTests.Where(t => t.Id == test.Id).Select(t => t.AssignedAnalyzerId).FirstAsync()));
    }

    // ---- FR-SVA-005: lockout ВКЯ виключає прилад із кандидатів
    [Fact]
    public async Task Qc_lockout_makes_analyzer_unavailable_candidate()
    {
        var first = await Json(await _f.As(DemoDataSeeder.Technician).PostAsJsonAsync("/api/v1/lab/routing/preview", new { testCodes = new[] { "HGB" } }));
        var bc780 = S(first["tests"]![0]!["analyzerId"]);
        var lockId = await Db(async db =>
        {
            var l = new LabAnalyzerLockout { AnalyzerId = bc780, TestCode = "HGB", Reason = "ВКЯ поза межами" };
            db.Lockouts.Add(l); await db.SaveChangesAsync(); return l.Id;
        });
        try
        {
            var prev = await Json(await _f.As(DemoDataSeeder.Technician).PostAsJsonAsync("/api/v1/lab/routing/preview", new { testCodes = new[] { "HGB" } }));
            var cand = prev["tests"]![0]!["candidates"]!.AsArray().First(c => S(c!["analyzerId"]) == bc780)!;
            Assert.False(cand["available"]!.GetValue<bool>());
            Assert.Equal("lockout ВКЯ", S(cand["reason"]));
        }
        finally
        {
            await Db(async db => { (await db.Lockouts.FirstAsync(l => l.Id == lockId)).ResolvedAt = DateTime.UtcNow; await db.SaveChangesAsync(); return 0; });
        }
    }

    // ---- FR-SVA-009: експорт/імпорт матриці CSV із переглядом
    [Fact]
    public async Task Matrix_csv_export_import_dry_run_shows_changes_without_applying()
    {
        var admin = _f.As(DemoDataSeeder.Admin);
        var csv = (await (await admin.GetAsync("/api/v1/lab/analyzer-services/export")).Content.ReadAsStringAsync()).TrimStart('﻿');
        var lines = csv.Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList();
        Assert.StartsWith("profileCode;profileName;analyzerCode;analyzerName;priority;isEnabled", lines[0]);
        var idx = lines.Count - 1;
        var cols = lines[idx].Split(';');
        var oldPrio = cols[4];
        cols[4] = "9";
        var changed = string.Join("\n", lines.Take(idx).Append(string.Join(';', cols))) + "\n";

        async Task<JsonNode> Import(string body, bool dry) => await Json(await admin.PostAsync($"/api/v1/lab/analyzer-services/import?dryRun={dry.ToString().ToLower()}", new StringContent(body, Encoding.UTF8, "text/csv")));
        var dryRun = await Import(changed, true);
        Assert.Equal(1, dryRun["changes"]!.AsArray().Count);
        Assert.False(dryRun["applied"]!.GetValue<bool>());
        Assert.Equal(oldPrio, (await (await admin.GetAsync("/api/v1/lab/analyzer-services/export")).Content.ReadAsStringAsync()).TrimStart('﻿').Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries)[idx].Split(';')[4]);

        var applied = await Import(changed, false);
        Assert.True(applied["applied"]!.GetValue<bool>());
        cols[4] = oldPrio;
        await Import(string.Join("\n", lines.Take(idx).Append(string.Join(';', cols))) + "\n", false);
    }

    // ---- FR-MIS-027: критичне значення стаціонарного пацієнта — подія й черга відділення
    [Fact]
    public async Task Critical_inpatient_result_is_queued_for_department_and_event_is_emitted_once()
    {
        var created = await NewReferral("INPATIENT");
        var orderId = S(created["orderId"]);
        var hgb = await Db(db => db.OrderTests.Where(t => t.OrderId == orderId && t.TestCode == "HGB").Select(t => t.Id).FirstAsync());
        await Db(async db =>
        {
            var test = await db.OrderTests.Include(t => t.Order).FirstAsync(t => t.Id == hgb);
            db.Results.Add(new LabTestResult { OrderTestId = hgb, NumericValue = 48, Unit = "г/л", Flag = ResultFlags.CritLow, EnteredAt = DateTime.UtcNow });
            MisReferralService.EmitCritical(db, test.Order!, test, ResultFlags.CritLow);
            MisReferralService.EmitCritical(db, test.Order!, test, ResultFlags.CritLow);
            await db.SaveChangesAsync();
            return 0;
        });
        Assert.Equal(1, await Db(db => db.MisEvents.CountAsync(e => e.OrderId == orderId && e.Event == MisEvents.CriticalResult)));

        var queue = await Json(await _f.As(DemoDataSeeder.Doctor).GetAsync("/api/v1/lab/mis/department-criticals?department=Хірургія"));
        var item = queue["items"]!.AsArray().First(i => S(i!["orderId"]) == orderId)!;
        Assert.Equal("HGB", S(item["testCode"]));
        Assert.False(item["acknowledged"]!.GetValue<bool>());
        Assert.True(queue["unacknowledged"]!.GetValue<int>() >= 1);
    }
}
