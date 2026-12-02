using System.Net;
using System.Net.Mail;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Notifications;
using Microsoft.Extensions.Configuration;

namespace MedLink.LIS.Tests.Services;

/// <summary>
/// Доставка сповіщень без зовнішніх систем: SMTP — справжній клієнт проти SMTP-сервера в процесі тесту,
/// TurboSMS / Viber / Telegram — справжні HTTP-клієнти проти підставного обробника HTTP (лише в тестах).
/// </summary>
public class PostAnalyticsDeliveryTests
{
    private sealed class InProcessSmtpServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        public int Port { get; }
        public List<string> Messages { get; } = new();
        private readonly Task _loop;

        public InProcessSmtpServer()
        {
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _loop = Task.Run(AcceptAsync);
        }

        private async Task AcceptAsync()
        {
            try
            {
                while (true)
                {
                    using var client = await _listener.AcceptTcpClientAsync();
                    using var stream = client.GetStream();
                    using var reader = new StreamReader(stream, Encoding.ASCII);
                    using var writer = new StreamWriter(stream, Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true };
                    await writer.WriteLineAsync("220 test ESMTP");
                    while (await reader.ReadLineAsync() is { } line)
                    {
                        var cmd = line.ToUpperInvariant();
                        if (cmd.StartsWith("EHLO") || cmd.StartsWith("HELO")) await writer.WriteLineAsync("250 test");
                        else if (cmd.StartsWith("MAIL") || cmd.StartsWith("RCPT") || cmd.StartsWith("RSET") || cmd.StartsWith("NOOP")) await writer.WriteLineAsync("250 OK");
                        else if (cmd.StartsWith("DATA"))
                        {
                            await writer.WriteLineAsync("354 End data with <CR><LF>.<CR><LF>");
                            var data = new StringBuilder();
                            while (await reader.ReadLineAsync() is { } d && d != ".") data.AppendLine(d);
                            lock (Messages) Messages.Add(data.ToString());
                            await writer.WriteLineAsync("250 OK queued");
                        }
                        else if (cmd.StartsWith("QUIT")) { await writer.WriteLineAsync("221 bye"); break; }
                        else await writer.WriteLineAsync("250 OK");
                    }
                }
            }
            catch (ObjectDisposedException) { }
            catch (SocketException) { }
        }

        public void Dispose() { _listener.Stop(); try { _loop.Wait(2000); } catch (AggregateException) { } }
    }

    private sealed class StubHttp : IHttpClientFactory
    {
        public List<(string Url, string Body, Dictionary<string, string> Headers)> Calls { get; } = new();
        public Func<string, (HttpStatusCode, string)> Respond { get; set; } = _ => (HttpStatusCode.OK, "{}");
        public HttpClient CreateClient(string name) => new(new Handler(this));

        private sealed class Handler : HttpMessageHandler
        {
            private readonly StubHttp _s;
            public Handler(StubHttp s) => _s = s;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                var body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(ct);
                var url = request.RequestUri!.ToString();
                _s.Calls.Add((url, body, request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase)));
                var (status, json) = _s.Respond(url);
                return new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            }
        }
    }

    private static IConfiguration Config(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(v => v.Key, v => (string?)v.Value)).Build();

    [Fact]
    public async Task Smtp_letter_with_report_pdf_reaches_an_in_process_smtp_server()
    {
        using var server = new InProcessSmtpServer();
        var options = new NotifyOptions { Email = new NotifyEmailOptions { Host = "127.0.0.1", Port = server.Port, UseSsl = false, From = "lab@example.org", FromName = "Лабораторія", TimeoutSeconds = 10 } };
        var provider = new SmtpEmailProvider(options, new SystemSmtpTransport());
        Assert.True(provider.IsConfigured);
        var pdf = Encoding.ASCII.GetBytes("%PDF-1.7 test report");
        var result = await provider.SendAsync(new NotifyMessage("m-1", NotifyChannels.Email, "patient@example.org", "Результати готові", "Посилання: https://lab.example.org/portal",
            new[] { new MailAttachment("results-L-1.pdf", pdf, "application/pdf") }));

        Assert.True(result.Ok, result.Error);
        var message = Assert.Single(server.Messages);
        Assert.Contains("patient@example.org", message);
        Assert.Contains("X-MedLink-Message-Id: m-1", message);
        Assert.Contains("application/pdf", message);
        Assert.Contains("results-L-1.pdf", message);
        Assert.Contains(Convert.ToBase64String(pdf), message.Replace("\r", "").Replace("\n", ""));
    }

    [Fact]
    public async Task Unconfigured_email_is_permanent_without_any_config_key_in_the_error()
    {
        var provider = new SmtpEmailProvider(new NotifyOptions(), new SystemSmtpTransport());
        Assert.False(provider.IsConfigured);
        var r = await provider.SendAsync(new NotifyMessage("m", NotifyChannels.Email, "a@b.c", "s", "b"));
        Assert.False(r.Ok);
        Assert.False(r.Transient);
        Assert.DoesNotContain("Notify:", r.Error);
    }

    [Fact]
    public async Task TurboSms_posts_sms_with_bearer_digits_and_reads_message_id()
    {
        var http = new StubHttp { Respond = _ => (HttpStatusCode.OK, "{\"response_code\":800,\"response_status\":\"SUCCESS_MESSAGE_ACCEPTED\",\"response_result\":[{\"phone\":\"380501112233\",\"response_code\":0,\"message_id\":\"ts-42\",\"response_status\":\"OK\"}]}") };
        var o = new NotifyHttpChannelOptions { Provider = "TurboSms", ApiKey = "turbo-token", Sender = "LAB" };
        var provider = NotifyProviderFactory.Create(NotifyChannels.Sms, o, http);
        Assert.IsType<TurboSmsProvider>(provider);
        var r = await provider.SendAsync(new NotifyMessage("m", NotifyChannels.Sms, "+38 (050) 111-22-33", "", "Код 123456"));

        Assert.True(r.Ok, r.Error);
        Assert.Equal("ts-42", r.ProviderMessageId);
        var call = Assert.Single(http.Calls);
        Assert.Equal("https://api.turbosms.ua/message/send.json", call.Url);
        Assert.Equal("Bearer turbo-token", call.Headers["Authorization"]);
        var body = JsonNode.Parse(call.Body)!;
        Assert.Equal("380501112233", body["recipients"]![0]!.GetValue<string>());
        Assert.Equal("LAB", body["sms"]!["sender"]!.GetValue<string>());

        http.Respond = _ => (HttpStatusCode.OK, "{\"response_code\":103,\"response_status\":\"REQUIRED_TOKEN\"}");
        var rejected = await provider.SendAsync(new NotifyMessage("m2", NotifyChannels.Sms, "+380501112233", "", "x"));
        Assert.False(rejected.Ok);
        Assert.False(rejected.Transient);
        Assert.Contains("REQUIRED_TOKEN", rejected.Error);

        http.Respond = _ => (HttpStatusCode.ServiceUnavailable, "");
        Assert.True((await provider.SendAsync(new NotifyMessage("m3", NotifyChannels.Sms, "+380501112233", "", "x"))).Transient);
    }

    [Fact]
    public async Task Telegram_and_viber_bots_send_to_the_linked_chat()
    {
        var http = new StubHttp { Respond = url => url.Contains("telegram") ? (HttpStatusCode.OK, "{\"ok\":true,\"result\":{\"message_id\":7}}") : (HttpStatusCode.OK, "{\"status\":0,\"message_token\":555}") };
        var telegram = NotifyProviderFactory.Create(NotifyChannels.Telegram, new NotifyHttpChannelOptions { ApiKey = "123:ABC" }, http);
        Assert.Equal(NotifyRecipientKind.MessengerLink, telegram.RecipientKind);
        var t = await telegram.SendAsync(new NotifyMessage("m", NotifyChannels.Telegram, "99887766", "", "Результати готові"));
        Assert.True(t.Ok, t.Error);
        Assert.Equal("7", t.ProviderMessageId);
        Assert.Equal("https://api.telegram.org/bot123:ABC/sendMessage", http.Calls[0].Url);
        Assert.Equal("99887766", JsonNode.Parse(http.Calls[0].Body)!["chat_id"]!.GetValue<string>());

        var viber = NotifyProviderFactory.Create(NotifyChannels.Viber, new NotifyHttpChannelOptions { ApiKey = "viber-token", Sender = "Лабораторія" }, http);
        var v = await viber.SendAsync(new NotifyMessage("m", NotifyChannels.Viber, "user-1==", "", "Результати готові"));
        Assert.True(v.Ok, v.Error);
        Assert.Equal("https://chatapi.viber.com/pa/send_message", http.Calls[1].Url);
        Assert.Equal("viber-token", http.Calls[1].Headers["X-Viber-Auth-Token"]);

        http.Respond = _ => (HttpStatusCode.OK, "{\"ok\":false,\"description\":\"Forbidden: bot was blocked by the user\"}");
        var blocked = await telegram.SendAsync(new NotifyMessage("m", NotifyChannels.Telegram, "1", "", "x"));
        Assert.False(blocked.Ok);
        Assert.Contains("blocked", blocked.Error);
    }

    [Fact]
    public void Channel_without_key_is_not_configured_and_gateway_needs_url()
    {
        var http = new StubHttp();
        Assert.False(NotifyProviderFactory.Create(NotifyChannels.Sms, new NotifyHttpChannelOptions(), http).IsConfigured);
        Assert.False(NotifyProviderFactory.Create(NotifyChannels.Telegram, new NotifyHttpChannelOptions(), http).IsConfigured);
        Assert.False(NotifyProviderFactory.Create(NotifyChannels.Sms, new NotifyHttpChannelOptions { Provider = "Unknown", ApiKey = "k" }, http).IsConfigured);
        var gateway = NotifyProviderFactory.Create(NotifyChannels.Sms, new NotifyHttpChannelOptions { Url = "https://sms.test/send" }, http);
        Assert.IsType<HttpNotifyProvider>(gateway);
        Assert.True(gateway.IsConfigured);
    }

    [Fact]
    public void Viber_webhook_signature_is_hmac_sha256_of_the_body()
    {
        const string body = "{\"event\":\"message\"}";
        using var h = new System.Security.Cryptography.HMACSHA256(Encoding.UTF8.GetBytes("viber-token"));
        var sig = Convert.ToHexString(h.ComputeHash(Encoding.UTF8.GetBytes(body))).ToLowerInvariant();
        Assert.True(ViberBotProvider.ValidSignature("viber-token", body, sig));
        Assert.False(ViberBotProvider.ValidSignature("viber-token", body + " ", sig));
        Assert.False(ViberBotProvider.ValidSignature("other", body, sig));
        Assert.False(ViberBotProvider.ValidSignature("viber-token", body, null));
    }

    [Fact]
    public void Every_template_has_email_and_text_defaults_with_required_placeholders()
    {
        foreach (var code in NotifyTemplates.Defaults.Select(d => d.Code).Distinct())
        {
            var email = NotifyTemplates.Default(code, NotifyTemplateKinds.Email);
            var text = NotifyTemplates.Default(code, NotifyTemplateKinds.Text);
            Assert.NotNull(email); Assert.NotNull(text);
            Assert.False(string.IsNullOrWhiteSpace(email!.Subject));
        }
        Assert.Contains("{code}", NotifyTemplates.Default(NotifyTemplates.PortalCode, NotifyTemplateKinds.Text)!.Body);
        Assert.Contains("{link}", NotifyTemplates.Default(NotifyTemplates.CriticalResult, NotifyTemplateKinds.Email)!.Body);
        Assert.True(NotifyTemplates.Default(NotifyTemplates.ResultReady, NotifyTemplateKinds.Email)!.AttachReport);
        Assert.Equal("Код: 123456.", NotifyTemplates.Fill("Код: {code}.", code: "123456"));
        Assert.Equal("A https://x", NotifyTemplates.Fill("{text} {link}", "https://x", "A"));
    }

    [Fact]
    public void Portal_contact_is_parsed_and_matched_by_email_case_or_last_nine_phone_digits()
    {
        var email = PortalLoginService.ParseContact("  Patient.One@Example.org ")!;
        Assert.Equal((NotifyChannels.Email, "patient.one@example.org"), (email.Channel, email.Normalized));
        Assert.True(PortalLoginService.Matches(email, "PATIENT.ONE@example.org", null));
        Assert.False(PortalLoginService.Matches(email, "other@example.org", "+380501112233"));

        var phone = PortalLoginService.ParseContact("050 111-22-33")!;
        Assert.Equal(NotifyChannels.Sms, phone.Channel);
        Assert.True(PortalLoginService.Matches(phone, null, "+38 (050) 111-22-33"));
        Assert.Equal(phone.Hash, PortalLoginService.ParseContact("+380501112233")!.Hash);
        Assert.False(PortalLoginService.Matches(phone, null, "+380501112234"));

        Assert.Null(PortalLoginService.ParseContact(""));
        Assert.Null(PortalLoginService.ParseContact("12345"));
        Assert.Null(PortalLoginService.ParseContact("abc"));
        Assert.Null(PortalLoginService.ParseContact("@example.org"));
    }

    [Fact]
    public void Messenger_link_codes_are_signed_and_separate_for_patients_and_employees()
    {
        var config = Config(("Lab:VerifySecret", "unit-secret"));
        var patient = Guid.NewGuid().ToString();
        var employee = Guid.NewGuid().ToString();
        var p = MessengerLinkToken.Create(config, patient);
        var e = MessengerLinkToken.CreateEmployee(config, employee);
        Assert.True(p.Length <= 64 && e.Length <= 64);
        Assert.Equal(patient, MessengerLinkToken.PatientId(config, p));
        Assert.Equal(employee, MessengerLinkToken.EmployeeId(config, e));
        Assert.Null(MessengerLinkToken.PatientId(config, e));
        Assert.Null(MessengerLinkToken.EmployeeId(config, p));
        Assert.Null(MessengerLinkToken.PatientId(config, p[..^1] + (p[^1] == 'A' ? 'B' : 'A')));
        Assert.Null(MessengerLinkToken.PatientId(Config(("Lab:VerifySecret", "other")), p));
    }

    [Fact]
    public void Critical_ack_link_is_signed_per_alert()
    {
        var config = Config(("Lab:VerifySecret", "unit-secret"));
        var id = Guid.NewGuid().ToString();
        var path = CriticalAckLink.Path(config, id);
        Assert.StartsWith($"/critical-ack/{id}?t=", path);
        var token = path[(path.IndexOf("?t=", StringComparison.Ordinal) + 3)..];
        Assert.True(CriticalAckLink.Valid(config, id, token));
        Assert.False(CriticalAckLink.Valid(config, Guid.NewGuid().ToString(), token));
        Assert.False(CriticalAckLink.Valid(config, id, "forged"));
        Assert.False(CriticalAckLink.Valid(config, id, null));
    }

    [Fact]
    public void Cito_norm_prefers_department_then_strictest_test_group_then_default()
    {
        var rules = new List<LabCitoSlaRule>
        {
            new() { Kind = CitoSlaRuleKinds.Default, Minutes = 60 },
            new() { Kind = CitoSlaRuleKinds.Category, Category = "BIOCHEM", Minutes = 40 },
            new() { Kind = CitoSlaRuleKinds.Category, Category = "HEMATOLOGY", Minutes = 30 },
            new() { Kind = CitoSlaRuleKinds.Category, Category = "COAG", Minutes = 20, IsActive = false },
            new() { Kind = CitoSlaRuleKinds.Department, DepartmentId = "icu", Minutes = 25 }
        };
        Assert.Equal(25, CitoSla.Resolve(rules, "icu", new[] { "BIOCHEM" }));
        Assert.Equal(30, CitoSla.Resolve(rules, "ward", new[] { "BIOCHEM", "hematology" }));
        Assert.Equal(60, CitoSla.Resolve(rules, null, new[] { "COAG" }));
        Assert.Equal(CitoSla.Minutes, CitoSla.Resolve(Array.Empty<LabCitoSlaRule>(), "icu", new[] { "BIOCHEM" }));
    }

    [Fact]
    public void Cito_apply_sets_and_clears_the_norm()
    {
        var o = new LabOrder { IsUrgentCito = true };
        var at = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
        CitoSla.Apply(o, at);
        Assert.Equal((at.AddMinutes(CitoSla.Minutes), (int?)CitoSla.Minutes), (o.SlaDueAt, o.SlaMinutes));
        o.IsUrgentCito = false;
        CitoSla.Apply(o, at);
        Assert.Equal((null, null), (o.SlaDueAt, o.SlaMinutes));
    }
}
