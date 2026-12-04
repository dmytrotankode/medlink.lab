using System.Net;
using System.Net.Http.Json;
using System.Net.Mail;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Notifications;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static MedLink.LIS.Tests.Api.EhealthKit;

namespace MedLink.LIS.Tests.Api;

public sealed class FakeSmtp : ISmtpTransport
{
    public List<MailMessage> Sent { get; } = new();
    /// <summary>HTML-частина й вбудовані зображення, зчитані в момент відправки (після неї лист звільняється разом із потоками).</summary>
    public Dictionary<MailMessage, CapturedHtml> Html { get; } = new(ReferenceEqualityComparer.Instance);

    public Task SendAsync(NotifyEmailOptions options, MailMessage message, CancellationToken ct)
    {
        Sent.Add(message);
        var view = message.AlternateViews.FirstOrDefault(v => v.ContentType.MediaType == "text/html");
        if (view != null)
        {
            view.ContentStream.Position = 0;
            var html = new StreamReader(view.ContentStream, System.Text.Encoding.UTF8).ReadToEnd();
            var images = view.LinkedResources.Select(r =>
            {
                r.ContentStream.Position = 0;
                using var ms = new MemoryStream(); r.ContentStream.CopyTo(ms);
                return new CapturedImage(r.ContentId, r.ContentType.MediaType, ms.ToArray());
            }).ToList();
            Html[message] = new CapturedHtml(html, images);
        }
        return Task.CompletedTask;
    }
}

public sealed record CapturedImage(string ContentId, string MediaType, byte[] Content);
public sealed record CapturedHtml(string Html, List<CapturedImage> Images);

public sealed record FakeCall(string Client, string Url, string Body, Dictionary<string, string> Headers);

public sealed class FakeHttpFactory : IHttpClientFactory
{
    public List<FakeCall> Calls { get; } = new();
    public Func<FakeCall, HttpStatusCode> Respond { get; set; } = _ => HttpStatusCode.OK;
    public HttpClient CreateClient(string name) => new(new Handler(this, name));

    private sealed class Handler : HttpMessageHandler
    {
        private readonly FakeHttpFactory _f; private readonly string _name;
        public Handler(FakeHttpFactory f, string name) { _f = f; _name = name; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(ct);
            var headers = request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase);
            var call = new FakeCall(_name, request.RequestUri!.ToString(), body, headers);
            _f.Calls.Add(call);
            return new HttpResponseMessage(_f.Respond(call)) { Content = new StringContent("{\"id\":\"gw-1\"}") };
        }
    }
}

public sealed class NotifyApiFactory : LisApiFactory
{
    public FakeSmtp Smtp { get; } = new();
    public FakeHttpFactory Http { get; } = new();

    protected override IEnumerable<KeyValuePair<string, string?>> ExtraSettings => new Dictionary<string, string?>
    {
        ["Lab:PublicBaseUrl"] = "https://lab.example.org",
        ["Notify:MaxAttempts"] = "3", ["Notify:BackoffBaseSeconds"] = "10",
        ["Notify:Email:Host"] = "smtp.test", ["Notify:Email:From"] = "lab@example.org",
        ["Notify:Sms:Url"] = "https://sms.test/send", ["Notify:Sms:ApiKey"] = "sms-key-secret"
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(s =>
        {
            s.AddSingleton<ISmtpTransport>(Smtp);
            s.AddSingleton<IHttpClientFactory>(Http);
        });
    }
}

public class NotificationDeliveryApiTests : IClassFixture<NotifyApiFactory>
{
    private const string Lab = "/api/v1/lab";
    private readonly NotifyApiFactory _f;
    public NotificationDeliveryApiTests(NotifyApiFactory f) => _f = f;

    private HttpClient Admin => _f.As(DemoDataSeeder.Admin);
    private NotificationDispatcher Dispatcher => _f.Services.GetRequiredService<NotificationDispatcher>();
    private Task<int> RunA() => Dispatcher.RunDueAsync(null, default, _f.TenantId);

    private async Task Reset(bool consent, string? email, string? phone)
    {
        _f.Smtp.Sent.Clear(); _f.Http.Calls.Clear(); _f.Http.Respond = _ => HttpStatusCode.OK;
        await _f.Db(async db =>
        {
            await db.Notifications.ExecuteDeleteAsync();
            await db.NotifyChannelSettings.ExecuteDeleteAsync();
            await db.PatientConsents.Where(c => c.PatientId == Patient).ExecuteDeleteAsync();
            var p = await db.Patients.FirstAsync(x => x.Id == Patient);
            p.SubscribedToNotifications = consent; p.Email = email; p.Phone = phone;
            await db.SaveChangesAsync();
            return 0;
        });
    }

    private Task<string> Enqueue(string channel, string key, string template = NotifyTemplates.ResultReady) => _f.Db(async db =>
    {
        var n = await NotifyQueue.EnqueueAsync(db, Patient, null, channel, template, $"/portal/{Patient}/orders/o1", key, DateTime.UtcNow.AddMinutes(-1));
        await db.SaveChangesAsync();
        return n!.Id;
    });

    private Task<LabPatientNotification> Row(string id) => _f.Db(db => db.Notifications.AsNoTracking().FirstAsync(n => n.Id == id));

    [Fact]
    public async Task Sent_by_email_with_link_only_and_masked_recipient_and_sms_through_the_gateway()
    {
        await Reset(true, "patient.one@example.org", "+38 (050) 111-22-33");
        var mailId = await Enqueue(NotifyChannels.Email, "k-email-" + Guid.NewGuid());
        var smsId = await Enqueue(NotifyChannels.Sms, "k-sms-" + Guid.NewGuid(), NotifyTemplates.ResultPartial);
        Assert.Equal(2, await RunA());

        var mail = await Row(mailId);
        Assert.Equal((NotifyStatuses.Sent, 1, "p***@example.org"), (mail.Status, mail.Attempts, mail.RecipientMasked));
        Assert.NotNull(mail.SentAt);
        var sent = Assert.Single(_f.Smtp.Sent);
        Assert.Equal("patient.one@example.org", sent.To[0].Address);
        Assert.Contains($"https://lab.example.org/portal/{Patient}/orders/o1", sent.Body);
        var access = System.Text.RegularExpressions.Regex.Match(sent.Body, $@"/portal/{Patient}/orders/o1\?access=([A-Za-z0-9%._~-]+)").Groups[1].Value;
        Assert.True(MedLink.LIS.Api.Infrastructure.PortalAccess.Validate(_f.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>(), Uri.UnescapeDataString(access), Patient, DateTime.UtcNow), sent.Body);
        Assert.False(MedLink.LIS.Api.Infrastructure.PortalAccess.Validate(_f.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>(), Uri.UnescapeDataString(access), Guid.NewGuid().ToString(), DateTime.UtcNow));

        var sms = await Row(smsId);
        Assert.Equal((NotifyStatuses.Sent, "gw-1"), (sms.Status, sms.ProviderMessageId));
        var call = Assert.Single(_f.Http.Calls);
        Assert.Equal("notify", call.Client);
        var body = JsonNode.Parse(call.Body)!;
        Assert.Equal("+380501112233", body["to"]!.GetValue<string>());
        Assert.Contains("готові нові результати", body["text"]!.GetValue<string>());
        Assert.Equal("Bearer sms-key-secret", call.Headers["Authorization"]);
        Assert.Equal(sms.Id, call.Headers["Idempotency-Key"]);

        await Reset(false, "patient.one@example.org", null);
        var noConsent = await Enqueue(NotifyChannels.Email, "k-nc-" + Guid.NewGuid());
        await RunA();
        Assert.Equal((NotifyStatuses.Skipped, NotifyReasons.NoConsent), ((await Row(noConsent)).Status, (await Row(noConsent)).ReasonCode));
        await Reset(true, null, null);
        var noContact = await Enqueue(NotifyChannels.Email, "k-ncon-" + Guid.NewGuid());
        await RunA();
        Assert.Equal(NotifyReasons.NoContact, (await Row(noContact)).ReasonCode);
        Assert.Empty(_f.Smtp.Sent);
    }

    [Fact]
    public async Task Email_follows_patient_card_consent_results_email()
    {
        // загальної підписки немає — вирішує згода RESULTS_EMAIL з картки пацієнта
        await Reset(false, "patient.one@example.org", null);
        await Json(await Admin.PutAsJsonAsync($"{Lab}/patients/{Patient}/consents", new { kind = "RESULTS_EMAIL", isGranted = true }));
        var granted = await Enqueue(NotifyChannels.Email, "k-consent-" + Guid.NewGuid());
        await RunA();
        Assert.Equal(NotifyStatuses.Sent, (await Row(granted)).Status);
        Assert.Single(_f.Smtp.Sent);

        // згоду відкликано — лист пропущено, навіть якщо в картці МІС стоїть підписка
        await Reset(true, "patient.one@example.org", null);
        await Json(await Admin.PutAsJsonAsync($"{Lab}/patients/{Patient}/consents", new { kind = "RESULTS_EMAIL", isGranted = false }));
        var revoked = await Enqueue(NotifyChannels.Email, "k-revoked-" + Guid.NewGuid());
        await RunA();
        var row = await Row(revoked);
        Assert.Equal((NotifyStatuses.Skipped, NotifyReasons.NoConsent), (row.Status, row.ReasonCode));
        Assert.Empty(_f.Smtp.Sent);

        // згоди немає зовсім — «Пропущено»
        await Reset(false, "patient.one@example.org", null);
        var none = await Enqueue(NotifyChannels.Email, "k-none-" + Guid.NewGuid());
        await RunA();
        Assert.Equal((NotifyStatuses.Skipped, NotifyReasons.NoConsent), ((await Row(none)).Status, (await Row(none)).ReasonCode));
    }

    [Fact]
    public async Task Retry_transient_with_backoff_then_failed_and_manual_retry_by_role()
    {
        await Reset(true, null, "+380501112233");
        _f.Http.Respond = _ => HttpStatusCode.ServiceUnavailable;
        var id = await Enqueue(NotifyChannels.Sms, "k-retry-" + Guid.NewGuid());
        await RunA();
        var r1 = await Row(id);
        Assert.Equal((NotifyStatuses.Queued, 1), (r1.Status, r1.Attempts));
        Assert.True(r1.NextAttemptAt > DateTime.UtcNow.AddSeconds(5));
        await Dispatcher.RunDueAsync(DateTime.UtcNow.AddMinutes(1), default, _f.TenantId);
        await Dispatcher.RunDueAsync(DateTime.UtcNow.AddMinutes(5), default, _f.TenantId);
        var failed = await Row(id);
        Assert.Equal((NotifyStatuses.Failed, 3), (failed.Status, failed.Attempts));
        Assert.Equal("Шлюз повернув помилку 503", failed.LastError);

        var list = await Json(await _f.As(DemoDataSeeder.Registrar).GetAsync($"{Lab}/notifications?status=FAILED"));
        Assert.True(list["items"]!.AsArray().Single(i => S(i!["id"]) == id)!["canRetry"]!.GetValue<bool>());
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Technician).PostAsync($"{Lab}/notifications/{id}/retry", null)).StatusCode);
        Assert.Equal(NotifyStatuses.Queued, S((await Json(await _f.As(DemoDataSeeder.Doctor).PostAsync($"{Lab}/notifications/{id}/retry", null)))["status"]));
        _f.Http.Respond = _ => HttpStatusCode.OK;
        var run = await Json(await Admin.PostAsync($"{Lab}/notifications/run", null));
        Assert.Equal(1, run["notifications"]!.GetValue<int>());
        Assert.Equal(NotifyStatuses.Sent, (await Row(id)).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await Admin.PostAsync($"{Lab}/notifications/{id}/retry", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Doctor).PostAsync($"{Lab}/notifications/run", null)).StatusCode);
        Assert.True(await _f.Db(db => db.AuditLog.AnyAsync(a => a.Action == "NOTIFY_RETRY" && a.EntityId == id)));
    }

    [Fact]
    public async Task Channel_switched_off_is_not_configured_then_sends_when_back_on_and_channels_hide_secrets()
    {
        await Reset(true, "patient.one@example.org", null);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Doctor).PutAsJsonAsync($"{Lab}/notifications/channels/EMAIL", new { enabled = false })).StatusCode);
        await Json(await Admin.PutAsJsonAsync($"{Lab}/notifications/channels/EMAIL", new { enabled = false }));
        var id = await Enqueue(NotifyChannels.Email, "k-off-" + Guid.NewGuid());
        await RunA();
        var off = await Row(id);
        Assert.Equal((NotifyStatuses.NotConfigured, NotifyReasons.ChannelOff), (off.Status, off.ReasonCode));
        var channels = await Admin.GetStringAsync($"{Lab}/notifications/channels");
        Assert.DoesNotContain("sms-key-secret", channels);
        var arr = JsonNode.Parse(channels)!.AsArray();
        Assert.Equal("OFF", S(arr.Single(c => S(c!["channel"]) == "EMAIL")!["state"]));
        Assert.Equal("READY", S(arr.Single(c => S(c!["channel"]) == "SMS")!["state"]));
        Assert.Equal("NOT_CONFIGURED", S(arr.Single(c => S(c!["channel"]) == "VIBER")!["state"]));
        Assert.Equal(HttpStatusCode.NotFound, (await Admin.PutAsJsonAsync($"{Lab}/notifications/channels/FAX", new { enabled = true })).StatusCode);
        await Json(await Admin.PutAsJsonAsync($"{Lab}/notifications/channels/EMAIL", new { enabled = true }));
        await RunA();
        Assert.Equal(NotifyStatuses.Sent, (await Row(id)).Status);
        var summary = await Json(await Admin.GetAsync($"{Lab}/notifications/summary"));
        Assert.Equal(1, summary["byStatus"]!.AsArray().Single(s => S(s!["status"]) == "SENT")!["count"]!.GetValue<int>());
    }

    [Fact]
    public async Task Release_queues_one_result_ready_notice_and_tenants_are_isolated()
    {
        await Reset(true, "patient.one@example.org", null);
        var orderId = await _f.ReleasedOrderAsync(new { });
        var rows = await _f.Db(db => db.Notifications.AsNoTracking().Where(n => n.OrderId == orderId && n.TemplateCode == NotifyTemplates.ResultReady).ToListAsync());
        var ready = Assert.Single(rows);
        Assert.Equal(($"result-ready:{orderId}", NotifyChannels.Email, NotifyRecipients.Patient), (ready.IdempotencyKey, ready.Channel, ready.RecipientType));
        Assert.Null(await _f.Db(async db => await NotifyQueue.EnqueueAsync(db, Patient, orderId, NotifyChannels.Email, NotifyTemplates.ResultReady, "/x", $"result-ready:{orderId}")));
        var list = await Json(await Admin.GetAsync($"{Lab}/notifications?search={Uri.EscapeDataString(Patient)}"));
        Assert.Contains(list["items"]!.AsArray(), i => S(i!["id"]) == ready.Id && S(i["templateCode"]) == NotifyTemplates.ResultReady);
        Assert.Equal(HttpStatusCode.Forbidden, (await _f.As(DemoDataSeeder.Courier).GetAsync($"{Lab}/notifications")).StatusCode);

        var tenantB = await _f.CreateTenantAsync();
        var adminB = await _f.AsAsync(tenantB);
        Assert.Empty((await Json(await adminB.GetAsync($"{Lab}/notifications")))["items"]!.AsArray());
        Assert.Equal(0, (await Json(await adminB.GetAsync($"{Lab}/notifications/summary")))["total"]!.GetValue<int>());
        Assert.Equal(HttpStatusCode.NotFound, (await adminB.PostAsync($"{Lab}/notifications/{ready.Id}/retry", null)).StatusCode);
        Assert.Equal(0, (await Json(await adminB.PostAsync($"{Lab}/notifications/run", null)))["notifications"]!.GetValue<int>());
        Assert.Equal(NotifyStatuses.Queued, (await Row(ready.Id)).Status);
        await Json(await adminB.PutAsJsonAsync($"{Lab}/notifications/channels/EMAIL", new { enabled = false }));
        Assert.Equal("READY", S((await Json(await Admin.GetAsync($"{Lab}/notifications/channels"))).AsArray().Single(c => S(c!["channel"]) == "EMAIL")!["state"]));
        await RunA();
        Assert.Equal(NotifyStatuses.Sent, (await Row(ready.Id)).Status);
    }

    [Fact]
    public async Task Critical_result_notifies_the_doctor_and_escalation_notice_goes_to_the_head_by_the_queue()
    {
        await Reset(true, null, null);
        var admin = Admin;
        await _f.Db(async db =>
        {
            foreach (var (id, email, phone) in new[] { (DemoDataSeeder.Doctor, "referrer.doctor@example.org", "+38 (050) 765-43-21"), (DemoDataSeeder.Admin, "head.kdl@example.org", (string?)null) })
            {
                var e = await db.Employees.Include(x => x.Person).FirstAsync(x => x.Id == id);
                e.Person!.Email = email; e.Person.Phone = phone;
            }
            return await db.SaveChangesAsync();
        });
        try
        {
            await Json(await admin.PutAsJsonAsync($"{Lab}/settings/lab", new { criticalNotifyEnabled = true, criticalEscalationMinutes = 30, criticalEscalationEmployeeId = DemoDataSeeder.Admin }));
            var reg = _f.As(DemoDataSeeder.Registrar); var tech = _f.As(DemoDataSeeder.Technician);
            var o = await Json(await reg.PostAsJsonAsync($"{Lab}/orders", new { patientId = Patient, doctorId = DemoDataSeeder.Doctor, testIds = new[] { "GLU" } }));
            var orderId = S(o["id"]);
            var barcode = S(o["samples"]![0]!["barcode"]);
            await Json(await tech.PostAsJsonAsync($"{Lab}/samples/{barcode}/collect", new { volumeMl = 4.0 }));
            await Json(await tech.PostAsJsonAsync($"{Lab}/samples/{barcode}/receive", new { }));
            var testId = S(o["tests"]![0]!["id"]);
            await Json(await tech.PutAsJsonAsync($"{Lab}/results/{testId}", new { numericValue = 31.0 }));
            var resultId = await _f.Db(async db => { var r = await db.Results.SingleAsync(x => x.OrderTestId == testId); r.Flag = "CRIT_HIGH"; await db.SaveChangesAsync(); return r.Id; });

            var run = await Json(await admin.PostAsJsonAsync($"{Lab}/critical-alerts/run", new { }));
            Assert.Equal(2, run["doctorNotifications"]!.GetValue<int>());
            var toDoctor = await _f.Db(db => db.Notifications.AsNoTracking().Where(n => n.OrderId == orderId && n.RecipientType == NotifyRecipients.Doctor).ToListAsync());
            Assert.Equal(new[] { NotifyChannels.Email, NotifyChannels.Sms }, toDoctor.Select(n => n.Channel).OrderBy(c => c).ToArray());
            Assert.All(toDoctor, n =>
            {
                Assert.Equal((DemoDataSeeder.Doctor, NotifyTemplates.CriticalResult), (n.RecipientEmployeeId, n.TemplateCode));
                Assert.StartsWith("/critical-ack/", n.Payload);
                Assert.DoesNotContain("31", n.MessageText);
            });
            var alert = (await Json(await admin.GetAsync($"{Lab}/critical-alerts")))["items"]!.AsArray().Single(a => S(a!["resultId"]) == resultId)!;
            Assert.Equal("EMAIL,SMS", S(alert["doctorChannels"]));

            _f.Clock.Advance(TimeSpan.FromMinutes(31));
            var esc = await Json(await admin.PostAsJsonAsync($"{Lab}/critical-alerts/run", new { }));
            Assert.True(esc["escalated"]!.GetValue<int>() >= 1);
            var head = await _f.Db(db => db.Notifications.AsNoTracking().SingleAsync(n => n.OrderId == orderId && n.RecipientType == NotifyRecipients.Head));
            Assert.Equal((DemoDataSeeder.Admin, NotifyChannels.Email, NotifyTemplates.CriticalEscalation), (head.RecipientEmployeeId, head.Channel, head.TemplateCode));
            Assert.Contains("30 хв", head.MessageText);
            await Json(await admin.PostAsJsonAsync($"{Lab}/critical-alerts/run", new { }));
            Assert.Equal(1, await _f.Db(db => db.Notifications.CountAsync(n => n.OrderId == orderId && n.RecipientType == NotifyRecipients.Head)));
            var actions = await _f.Db(db => db.AuditLog.AsNoTracking().Where(a => a.Entity == "lab_critical_alert" && a.EntityId == S(alert["id"])).Select(a => a.Action + "|" + a.Comment).ToListAsync());
            Assert.Contains(actions, a => a.StartsWith("CRITICAL_NOTIFY_DOCTOR|"));
            Assert.Contains(actions, a => a.StartsWith("CRITICAL_ESCALATE|Ескалація: "));

            _f.Smtp.Sent.Clear(); _f.Http.Calls.Clear();
            await Dispatcher.RunDueAsync(_f.Clock.GetUtcNow().UtcDateTime, default, _f.TenantId);
            Assert.Contains(_f.Smtp.Sent, m => m.To[0].Address == "head.kdl@example.org" && m.Subject.StartsWith("Ескалація"));
            Assert.Contains(_f.Smtp.Sent, m => m.To[0].Address == "referrer.doctor@example.org" && m.Body.Contains("https://lab.example.org/critical-ack/" + S(alert["id"]) + "?t="));
            Assert.Contains(_f.Http.Calls, c => JsonNode.Parse(c.Body)!["to"]!.GetValue<string>() == "+380507654321");
            Assert.Equal(NotifyStatuses.Sent, (await Row(head.Id)).Status);

            // лікар підтверджує прочитання за посиланням із листа: без входу, з підписаним кодом; підроблений код — 404
            var doctorMail = _f.Smtp.Sent.First(m => m.To[0].Address == "referrer.doctor@example.org");
            var ackPath = System.Text.RegularExpressions.Regex.Match(doctorMail.Body, @"/critical-ack/[^\s]+").Value;
            var anon = _f.CreateClient();
            Assert.Equal(HttpStatusCode.NotFound, (await anon.PostAsync($"{Lab}/critical-ack/{S(alert["id"])}?t=forged", null)).StatusCode);
            var info = await Json(await anon.GetAsync(Lab + ackPath));
            Assert.False(info["acknowledged"]!.GetValue<bool>());
            var acked = await Json(await anon.PostAsync(Lab + ackPath, null));
            Assert.True(acked["acknowledged"]!.GetValue<bool>());
            Assert.Equal("LINK", S(acked["ackSource"]));
            var journal = (await Json(await admin.GetAsync($"{Lab}/critical-alerts")))["items"]!.AsArray().Single(a => S(a!["resultId"]) == resultId)!;
            Assert.Equal(("ACKNOWLEDGED", "LINK"), (S(journal["status"]), S(journal["ackSource"])));
            Assert.NotNull(journal["doctorSentAt"]);
            Assert.NotNull(journal["minutesToNotify"]);
            var report = await Json(await admin.GetAsync($"{Lab}/critical-alerts/report"));
            Assert.True(report["notified"]!.GetValue<int>() >= 1);

            var portal = await Json(await admin.GetAsync($"{Lab}/portal/{Patient}/notifications"));
            Assert.DoesNotContain(portal.AsArray(), n => S(n!["recipientType"]) != NotifyRecipients.Patient);
        }
        finally
        {
            _f.Clock.Reset();
            await admin.PutAsJsonAsync($"{Lab}/settings/lab", new { criticalNotifyEnabled = false, criticalEscalationEmployeeId = "" });
        }
    }
}
