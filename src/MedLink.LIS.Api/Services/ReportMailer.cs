// Відправка листів із вкладеннями (бланки, звіти за розкладом) через той самий SMTP-транспорт, що й сповіщення пацієнтам.
using System.Net.Mail;
using System.Text;
using MedLink.LIS.Api.Services.Notifications;

namespace MedLink.LIS.Api.Services;

public sealed record MailAttachment(string FileName, byte[] Content, string ContentType);

public sealed record MailResult(bool Ok, bool Transient, string? Error, bool NotConfigured = false);

public sealed class ReportMailer
{
    private readonly NotifyOptions _options;
    private readonly ISmtpTransport _transport;
    public ReportMailer(NotifyOptions options, ISmtpTransport transport) { _options = options; _transport = transport; }

    public bool IsConfigured => _options.Email.IsConfigured;

    public static string Mask(string email)
    {
        var i = email.IndexOf('@');
        return i <= 1 ? "***" + (i < 0 ? "" : email[i..]) : email[0] + "***" + email[i..];
    }

    public async Task<MailResult> SendAsync(IEnumerable<string> to, string subject, string body, IEnumerable<MailAttachment>? attachments, CancellationToken ct = default)
    {
        if (!IsConfigured) return new MailResult(false, false, "Канал електронної пошти не налаштовано", NotConfigured: true);
        try
        {
            using var mail = new MailMessage
            {
                From = new MailAddress(_options.Email.From!, _options.Email.FromName ?? "", Encoding.UTF8),
                Subject = subject, SubjectEncoding = Encoding.UTF8, Body = body, BodyEncoding = Encoding.UTF8, IsBodyHtml = false
            };
            var any = false;
            foreach (var a in to.Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)) { mail.To.Add(new MailAddress(a)); any = true; }
            if (!any) return new MailResult(false, false, "Не вказано адресу одержувача");
            var streams = new List<MemoryStream>();
            try
            {
                foreach (var a in attachments ?? Array.Empty<MailAttachment>())
                {
                    var ms = new MemoryStream(a.Content); streams.Add(ms);
                    mail.Attachments.Add(new Attachment(ms, a.FileName, a.ContentType));
                }
                await _transport.SendAsync(_options.Email, mail, ct);
            }
            finally { foreach (var s in streams) s.Dispose(); }
            return new MailResult(true, false, null);
        }
        catch (FormatException) { return new MailResult(false, false, "Некоректна адреса електронної пошти"); }
        catch (OperationCanceledException) { throw; }
        catch (SmtpException ex)
        {
            var permanent = ex.StatusCode is SmtpStatusCode.MailboxUnavailable or SmtpStatusCode.MailboxNameNotAllowed or SmtpStatusCode.ClientNotPermitted;
            return new MailResult(false, !permanent, Short("Помилка пошти: " + ex.Message));
        }
        catch (Exception ex) { return new MailResult(false, true, Short("Помилка відправки пошти: " + ex.Message)); }
    }

    private static string Short(string s) => s.Length > 300 ? s[..300] : s;
}
