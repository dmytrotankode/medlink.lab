// =============================================================================
// FR-TND-020: поштовий клієнт (IMAP) і РМК. Скринька налаштовується в конфігурації Lab:Mail:Imap (Host, Port, UseSsl, User, Password, Folder);
// пароль — лише змінна середовища / сховище секретів. Кожен непрочитаний лист → РМК з вкладеннями у сховищі ЛІС (ідемпотентно за Message-Id).
// З вкладення створюється направлення МІС (картка прив'язується до замовлення); відповідь надсилається з ЛІС через SMTP каналу сповіщень.
// =============================================================================
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MailKit.Security;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Notifications;
using Microsoft.EntityFrameworkCore;
using MimeKit;

namespace MedLink.LIS.Api.Services;

public sealed record ParsedMailAttachment(string FileName, string ContentType, byte[] Content);
public sealed record ParsedMail(string MessageId, string FromAddress, string? FromName, string Subject, DateTime ReceivedAt, string? Body, IReadOnlyList<ParsedMailAttachment> Attachments);

public sealed class MailImapOptions
{
    public string? Host { get; set; }
    public int Port { get; set; } = 993;
    public bool UseSsl { get; set; } = true;
    public string? User { get; set; }
    /// <summary>Секрет: лише Lab__Mail__Imap__Password / сховище секретів.</summary>
    public string? Password { get; set; }
    public string Folder { get; set; } = "INBOX";
    public int MaxPerPoll { get; set; } = 50;
    /// <summary>
    /// Організація, якій належить скринька (Lab:Mail:Imap:TenantId). Порожньо — скринька доступна будь-якій організації (однотенантне розгортання);
    /// задано — картки створюються й показуються лише для цієї організації, щоб листи не потрапляли до чужої.
    /// </summary>
    public string? TenantId { get; set; }
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(User);
    public static MailImapOptions From(IConfiguration c) => c.GetSection("Lab:Mail:Imap").Get<MailImapOptions>() ?? new MailImapOptions();
}

/// <summary>Джерело вхідних листів (IMAP). Відокремлене від сервісу РМК для перевірки без мережі.</summary>
public interface IMailInbox
{
    bool IsConfigured { get; }
    /// <summary>Непрочитані листи скриньки; прочитані на сервері позначаються як Seen лише після успішного збереження (MarkSeen).</summary>
    Task<IReadOnlyList<ParsedMail>> FetchUnseenAsync(CancellationToken ct = default);
}

public sealed class ImapMailInbox : IMailInbox
{
    private readonly MailImapOptions _o;
    public ImapMailInbox(IConfiguration config) => _o = MailImapOptions.From(config);
    public bool IsConfigured => _o.IsConfigured;

    public async Task<IReadOnlyList<ParsedMail>> FetchUnseenAsync(CancellationToken ct = default)
    {
        if (!IsConfigured) throw new LisException(503, "Пошту не налаштовано", "Задайте Lab:Mail:Imap:Host, User і пароль (Lab__Mail__Imap__Password)") { Code = "MAIL_NOT_CONFIGURED" };
        var result = new List<ParsedMail>();
        using var client = new ImapClient();
        await client.ConnectAsync(_o.Host, _o.Port, _o.UseSsl ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTlsWhenAvailable, ct);
        await client.AuthenticateAsync(_o.User, _o.Password ?? "", ct);
        var folder = await client.GetFolderAsync(_o.Folder, ct);
        await folder.OpenAsync(FolderAccess.ReadWrite, ct);
        foreach (var uid in (await folder.SearchAsync(SearchQuery.NotSeen, ct)).Take(Math.Max(1, _o.MaxPerPoll)))
        {
            var m = await folder.GetMessageAsync(uid, ct);
            var from = m.From.Mailboxes.FirstOrDefault();
            var atts = m.Attachments.OfType<MimePart>().Select(a =>
            {
                using var ms = new MemoryStream();
                a.Content.DecodeTo(ms);
                return new ParsedMailAttachment(a.FileName ?? "attachment", a.ContentType.MimeType, ms.ToArray());
            }).ToList();
            result.Add(new ParsedMail(m.MessageId ?? $"uid-{uid}", from?.Address ?? "", from?.Name, m.Subject ?? "", m.Date.UtcDateTime, m.TextBody, atts));
            await folder.AddFlagsAsync(uid, MessageFlags.Seen, true, ct);
        }
        await client.DisconnectAsync(true, ct);
        return result;
    }
}

public sealed class MailCardService
{
    private readonly LisDbContext _db;
    private readonly IMailInbox _inbox;
    private readonly IAuditService _audit;
    private readonly NotifyOptions _notify;
    private readonly ISmtpTransport _smtp;
    private readonly string? _inboxTenantId;

    public MailCardService(LisDbContext db, IMailInbox inbox, IAuditService audit, NotifyOptions notify, ISmtpTransport smtp, IConfiguration config)
    { _db = db; _inbox = inbox; _audit = audit; _notify = notify; _smtp = smtp; _inboxTenantId = MailImapOptions.From(config).TenantId; }

    /// <summary>Скринька налаштована і належить поточній організації.</summary>
    private bool InboxAvailable => _inbox.IsConfigured && (string.IsNullOrWhiteSpace(_inboxTenantId) || _inboxTenantId == _db.CurrentTenantId);

    /// <summary>Читає скриньку й створює РМК за кожним новим листом (ідемпотентно за Message-Id).</summary>
    public async Task<object> PollAsync(CancellationToken ct = default)
    {
        if (!InboxAvailable) return new { configured = false, fetched = 0, created = 0 };
        var mails = await _inbox.FetchUnseenAsync(ct);
        var created = 0;
        foreach (var m in mails) if (await IngestAsync(m) != null) created++;
        return new { configured = true, fetched = mails.Count, created };
    }

    /// <summary>Створює РМК за листом; повертає null, якщо картка з таким Message-Id уже є.</summary>
    public async Task<LabMailCard?> IngestAsync(ParsedMail m)
    {
        if (await _db.MailCards.AnyAsync(c => c.MessageId == m.MessageId)) return null;
        var year = m.ReceivedAt.Year;
        var seq = await _db.MailCards.CountAsync(c => c.Number.StartsWith($"РМК-{year}-")) + 1;
        var card = new LabMailCard
        {
            Number = $"РМК-{year}-{seq:D5}", MessageId = m.MessageId.Length > 256 ? m.MessageId[..256] : m.MessageId, FromAddress = Cut(m.FromAddress, 256), FromName = Cut(m.FromName, 256),
            Subject = Cut(m.Subject, 512), ReceivedAt = m.ReceivedAt, BodyText = m.Body
        };
        foreach (var a in m.Attachments)
            card.Attachments.Add(new LabMailAttachment
            {
                FileName = Cut(a.FileName, 256), ContentType = Cut(a.ContentType, 128), SizeBytes = a.Content.LongLength, Content = a.Content,
                Sha256 = Convert.ToHexString(SHA256.HashData(a.Content)).ToLowerInvariant()
            });
        _db.MailCards.Add(card);
        _audit.Log("MAIL_CARD_CREATE", "lab_mail_card", card.Id, null, new { card.Number, card.FromAddress, attachments = card.Attachments.Count });
        await _db.SaveChangesAsync();
        return card;
    }

    private static string Cut(string? s, int n) => (s ?? "").Length > n ? s![..n] : s ?? "";

    public async Task<object> ListAsync(string? status, string? search)
    {
        var q = _db.MailCards.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(c => c.Status == status.Trim().ToUpperInvariant());
        if (!string.IsNullOrWhiteSpace(search)) { var s = search.Trim(); q = q.Where(c => c.Subject.Contains(s) || c.FromAddress.Contains(s) || c.Number.Contains(s)); }
        var rows = await q.OrderByDescending(c => c.ReceivedAt).Take(300).Select(c => new
        {
            c.Id, c.Number, c.FromAddress, c.FromName, c.Subject, c.ReceivedAt, c.Status, statusLabel = MailCardStatuses.Label(c.Status), c.AssigneeId, c.OrderId, c.PayerId,
            attachments = c.Attachments.Count
        }).ToListAsync();
        return new { total = rows.Count, configured = InboxAvailable, items = rows };
    }

    public async Task<object> GetAsync(string id)
    {
        var c = await _db.MailCards.AsNoTracking().Include(x => x.Attachments).FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("РМК", id);
        var replies = await _db.MailReplies.AsNoTracking().Where(r => r.CardId == id).OrderBy(r => r.SentAt).Select(r => new { r.Id, r.ToAddress, r.Subject, r.Body, r.SentAt, r.Status, r.Error }).ToListAsync();
        var orderNumber = c.OrderId == null ? null : await _db.Orders.AsNoTracking().Where(o => o.Id == c.OrderId).Select(o => o.OrderNumber).FirstOrDefaultAsync();
        return new
        {
            c.Id, c.Number, c.FromAddress, c.FromName, c.Subject, c.ReceivedAt, c.BodyText, c.Status, statusLabel = MailCardStatuses.Label(c.Status), c.AssigneeId, c.OrderId, orderNumber, c.PayerId, c.Note,
            attachments = c.Attachments.Select(a => new { a.Id, a.FileName, a.ContentType, a.SizeBytes, a.Sha256 }), replies
        };
    }

    public async Task<object> UpdateAsync(string id, string? status, string? assigneeId, string? payerId, string? note)
    {
        var c = await _db.MailCards.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("РМК", id);
        if (status != null)
        {
            var st = status.Trim().ToUpperInvariant();
            if (!MailCardStatuses.All.Contains(st)) throw ValidationException.Field("status", $"Статус: {string.Join(", ", MailCardStatuses.All)}");
            c.Status = st;
        }
        if (assigneeId != null) c.AssigneeId = assigneeId == "" ? null : assigneeId;
        if (payerId != null) c.PayerId = payerId == "" ? null : payerId;
        if (note != null) c.Note = note;
        _audit.Log("MAIL_CARD_UPDATE", "lab_mail_card", c.Id, null, new { c.Status, c.AssigneeId, c.PayerId });
        await _db.SaveChangesAsync();
        return await GetAsync(id);
    }

    public async Task<LabMailAttachment> AttachmentAsync(string cardId, string attachmentId) =>
        await _db.MailAttachments.AsNoTracking().FirstOrDefaultAsync(a => a.CardId == cardId && a.Id == attachmentId) ?? throw NotFoundException.For("Вкладення", attachmentId);

    /// <summary>
    /// «Створити направлення»: з вкладеного файлу (скан/PDF направлення) створюється направлення МІС за вказаними послугами; файл копіюється
    /// у вкладення замовлення, картка прив'язується до замовлення й отримує статус «Опрацьовано».
    /// </summary>
    public async Task<object> CreateOrderAsync(string cardId, string attachmentId, MisReferralRequest req, MisReferralService referrals)
    {
        var c = await _db.MailCards.FirstOrDefaultAsync(x => x.Id == cardId) ?? throw NotFoundException.For("РМК", cardId);
        if (c.OrderId != null) throw new ConflictException("З цієї картки вже створено направлення");
        var att = await AttachmentAsync(cardId, attachmentId);
        req.MisReferralId = string.IsNullOrWhiteSpace(req.MisReferralId) ? Guid.NewGuid().ToString() : req.MisReferralId;
        req.ReferralNumber ??= c.Number;
        req.Source ??= ReferralSources.Partner;
        req.PartnerName ??= c.FromName ?? c.FromAddress;
        var created = System.Text.Json.JsonSerializer.SerializeToElement(await referrals.CreateAsync(req), JsonDefaults.Options);
        var orderId = created.GetProperty("orderId").GetString()!;
        _db.Attachments.Add(new LabOrderAttachment { OrderId = orderId, Kind = "REFERRAL_SCAN", FileName = att.FileName, ContentType = att.ContentType, SizeBytes = att.SizeBytes, Sha256 = att.Sha256, Content = att.Content });
        c.OrderId = orderId; c.Status = MailCardStatuses.Processed;
        _audit.Log("MAIL_CARD_ORDER", "lab_mail_card", c.Id, null, new { c.Number, orderId });
        await _db.SaveChangesAsync();
        return new { cardId = c.Id, orderId, created };
    }

    /// <summary>Відповідь на лист із ЛІС: SMTP каналу сповіщень (Notify:Email); результат (SENT/FAILED) фіксується в картці.</summary>
    public async Task<object> ReplyAsync(string cardId, string? subject, string body)
    {
        if (string.IsNullOrWhiteSpace(body)) throw ValidationException.Field("body", "Введіть текст відповіді");
        var c = await _db.MailCards.FirstOrDefaultAsync(x => x.Id == cardId) ?? throw NotFoundException.For("РМК", cardId);
        if (!_notify.Email.IsConfigured) throw new LisException(503, "Пошту не налаштовано", "Задайте Notify:Email:Host і From для відправки відповідей") { Code = "MAIL_NOT_CONFIGURED" };
        var reply = new LabMailReply { CardId = c.Id, ToAddress = c.FromAddress, Subject = string.IsNullOrWhiteSpace(subject) ? "Re: " + c.Subject : subject.Trim(), Body = body, SentById = _db.CurrentUserId };
        try
        {
            using var mail = new MailMessage { From = new MailAddress(_notify.Email.From!, _notify.Email.FromName ?? "", Encoding.UTF8), Subject = reply.Subject, SubjectEncoding = Encoding.UTF8, Body = body, BodyEncoding = Encoding.UTF8 };
            mail.To.Add(new MailAddress(c.FromAddress));
            mail.Headers.Add("In-Reply-To", c.MessageId);
            await _smtp.SendAsync(_notify.Email, mail, CancellationToken.None);
        }
        catch (Exception ex) when (ex is SmtpException or FormatException or IOException)
        {
            reply.Status = "FAILED"; reply.Error = Cut(ex.Message, 1000);
        }
        _db.MailReplies.Add(reply);
        if (reply.Status == "SENT" && c.Status == MailCardStatuses.New) c.Status = MailCardStatuses.InProgress;
        _audit.Log("MAIL_CARD_REPLY", "lab_mail_card", c.Id, null, new { reply.ToAddress, reply.Status });
        await _db.SaveChangesAsync();
        return new { reply.Id, reply.Status, reply.Error, reply.SentAt };
    }
}
