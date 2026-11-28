// Звернення до служби підтримки (FR-TND-036): форма з темою, описом, критичністю і службовими даними (версія, браузер, останні помилки).
// Звернення зберігається з номером і статусом, видиме автору й адміністратору, відправляється службі підтримки електронною поштою
// (Lab:Support:Email + налаштований канал Notify:Email). Регламент і канали — docs/SUPPORT_REGULATION.md.
using System.Text;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Notifications;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Platform;

public sealed class SupportRequestInput
{
    public string? Subject { get; set; }
    public string? Description { get; set; }
    public string? Severity { get; set; }
    public string? Browser { get; set; }
    public string? RecentErrors { get; set; }
    public string? Phone { get; set; }
    public string? ContactEmail { get; set; }
    public string? Page { get; set; }
}

public sealed class SupportStatusInput
{
    public string? Status { get; set; }
    public string? Note { get; set; }
}

public sealed class SupportRequestService
{
    public const string NumeratorCode = "lab_support_request_number";
    public const string DefaultMask = "SUP-{yy}-{00000}";
    public const int UrgentResponseHours = 2, PlannedResponseWorkdays = 5;

    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly IConfiguration _config;
    private readonly IEnumerable<INotifyChannelProvider> _providers;

    public SupportRequestService(LisDbContext db, IAuditService audit, ICurrentEmployee current, IConfiguration config, IEnumerable<INotifyChannelProvider> providers)
    {
        _db = db; _audit = audit; _current = current; _config = config; _providers = providers;
    }

    private bool IsAdmin => _current.LabRoles.Contains(LabRoles.Admin);

    /// <summary>Регламент і канали зв'язку (значення каналів — з Lab:Support:*; порожні не показуються).</summary>
    public object Info()
    {
        string? C(string k) => _config["Lab:Support:" + k] is { Length: > 0 } v ? v : null;
        return new
        {
            regulation = new
            {
                plannedResponse = $"{PlannedResponseWorkdays} робочих днів",
                urgentResponse = $"{UrgentResponseHours} години (за договором — телефоном)",
                plannedWorkdays = PlannedResponseWorkdays, urgentHours = UrgentResponseHours,
                document = "docs/SUPPORT_REGULATION.md"
            },
            channels = new { phone = C("Phone"), urgentPhone = C("UrgentPhone"), email = C("Email"), viber = C("Viber"), telegram = C("Telegram"), hours = C("Hours") },
            version = AppVersion.Current(_config)
        };
    }

    public async Task<object> CreateAsync(SupportRequestInput req, CancellationToken ct = default)
    {
        var subject = (req.Subject ?? "").Trim();
        var description = (req.Description ?? "").Trim();
        if (subject.Length < 3) throw ValidationException.Field("subject", "Вкажіть тему звернення (щонайменше 3 символи)");
        if (subject.Length > 300) throw ValidationException.Field("subject", "Тема — до 300 символів");
        if (description.Length < 10) throw ValidationException.Field("description", "Опишіть проблему (щонайменше 10 символів)");
        if (description.Length > 4000) throw ValidationException.Field("description", "Опис — до 4000 символів");
        var severity = string.IsNullOrWhiteSpace(req.Severity) ? SupportSeverities.Planned : req.Severity.Trim().ToUpperInvariant();
        if (!SupportSeverities.All.Contains(severity)) throw ValidationException.Field("severity", "Критичність: PLANNED (планове) або URGENT (екстрене)");
        if (!string.IsNullOrWhiteSpace(req.ContactEmail) && !System.Text.RegularExpressions.Regex.IsMatch(req.ContactEmail.Trim(), @"^[^@\s]+@[^@\s]+\.[^@\s]+$")) throw ValidationException.Field("contactEmail", "Некоректна адреса електронної пошти");

        var now = DateTime.UtcNow;
        var row = new LabSupportRequest
        {
            Number = await NextNumberAsync(now), Subject = subject, Description = description, Severity = severity,
            AppVersion = AppVersion.Current(_config), Browser = Cut(req.Browser, 300), RecentErrors = Cut(req.RecentErrors, 4000),
            Phone = Cut(req.Phone, 64), ContactEmail = Cut(req.ContactEmail, 256), AuthorId = _current.EmployeeId, AuthorName = _current.FullName,
            ResponseDueAt = severity == SupportSeverities.Urgent ? now.AddHours(UrgentResponseHours) : (await WorkCalendar.LoadAsync(_db)).AddWorkdays(now, PlannedResponseWorkdays)
        };
        _db.SupportRequests.Add(row);
        await Deliver(row, req.Page, ct);
        _audit.Log("SUPPORT_CREATE", "lab_support_request", row.Id, null, new { row.Number, row.Severity, row.Subject, row.DeliveryStatus });
        await _db.SaveChangesAsync(ct);
        return Map(row);
    }

    /// <summary>
    /// Звернення з боту підтримки (FR-TND-043): без співробітника-автора (AuthorId = «канал:чат»), те саме нумерування, строки реакції й доставка пошти.
    /// Викликається з вебхука в контексті організації.
    /// </summary>
    public async Task<LabSupportRequest> CreateFromChannelAsync(string channel, string authorKey, string? authorName, string text, bool urgent, CancellationToken ct = default)
    {
        var description = text.Trim();
        if (description.Length > 4000) description = description[..4000];
        if (description.Length < 10) description = (description + " (звернення через бот підтримки)").Trim();
        var subject = string.Join(' ', description.Split(new[] { (char)10, (char)13 }, StringSplitOptions.RemoveEmptyEntries));
        if (subject.Length > 80) subject = subject[..80].TrimEnd() + "…";
        var severity = urgent ? SupportSeverities.Urgent : SupportSeverities.Planned;
        var now = DateTime.UtcNow;
        var row = new LabSupportRequest
        {
            Number = await NextNumberAsync(now), Subject = subject.Length < 3 ? "Звернення через бот" : subject, Description = description, Severity = severity,
            AppVersion = AppVersion.Current(_config), Browser = "Бот: " + channel, Phone = null, AuthorId = Cut(authorKey, 64) ?? "bot", AuthorName = Cut(authorName, 256) ?? "Користувач месенджера",
            ResponseDueAt = urgent ? now.AddHours(UrgentResponseHours) : (await WorkCalendar.LoadAsync(_db)).AddWorkdays(now, PlannedResponseWorkdays)
        };
        _db.SupportRequests.Add(row);
        await Deliver(row, "bot:" + channel, ct);
        _audit.Log("SUPPORT_CREATE", "lab_support_request", row.Id, null, new { row.Number, row.Severity, row.Subject, row.DeliveryStatus, channel });
        await _db.SaveChangesAsync(ct);
        return row;
    }

    private async Task Deliver(LabSupportRequest row, string? page, CancellationToken ct)
    {
        var to = _config["Lab:Support:Email"];
        var provider = _providers.FirstOrDefault(p => p.Channel == NotifyChannels.Email);
        if (string.IsNullOrWhiteSpace(to) || provider is not { IsConfigured: true }) { row.DeliveryStatus = "NOT_CONFIGURED"; return; }
        var body = new StringBuilder()
            .AppendLine($"Звернення {row.Number} ({(row.Severity == SupportSeverities.Urgent ? "ЕКСТРЕНЕ" : "планове")})")
            .AppendLine($"Автор: {row.AuthorName} ({row.ContactEmail ?? "e-mail не вказано"}, {row.Phone ?? "телефон не вказано"})")
            .AppendLine($"Версія ЛІС: {row.AppVersion}; браузер: {row.Browser ?? "—"}; сторінка: {page ?? "—"}")
            .AppendLine($"Строк реакції за регламентом: {row.ResponseDueAt:yyyy-MM-dd HH:mm} UTC").AppendLine()
            .AppendLine(row.Description);
        if (!string.IsNullOrWhiteSpace(row.RecentErrors)) body.AppendLine().AppendLine("Останні помилки:").AppendLine(row.RecentErrors);
        try
        {
            var r = await provider.SendAsync(new NotifyMessage(row.Id, NotifyChannels.Email, to, $"[{row.Number}] {row.Subject}", body.ToString()), ct);
            row.DeliveryStatus = r.Ok ? "SENT" : "FAILED";
            row.DeliveryError = r.Ok ? null : Cut(r.Error, 500);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            row.DeliveryStatus = "FAILED";
            row.DeliveryError = Cut(ex.Message, 500);
        }
    }

    private async Task<string> NextNumberAsync(DateTime at)
    {
        var numerator = await _db.Numerators.AsNoTracking().FirstOrDefaultAsync(x => x.Code == NumeratorCode);
        var template = numerator ?? new LabNumerator { Code = NumeratorCode, Name = NumeratorCode, Mask = DefaultMask, ResetByPeriod = true };
        var value = await NumeratorService.NextSequenceAsync(_db, NumeratorCode, NumeratorService.ScopeKey(template, at));
        return NumeratorService.ApplyMask(template.Mask, at, value);
    }

    public async Task<PagedResult<object>> ListAsync(string? status, PagingQuery paging)
    {
        var q = _db.SupportRequests.AsNoTracking().AsQueryable();
        if (!IsAdmin) { var me = _current.EmployeeId; q = q.Where(r => r.AuthorId == me); }
        if (!string.IsNullOrWhiteSpace(status)) { var s = status.ToUpperInvariant(); q = q.Where(r => r.Status == s); }
        var total = await q.CountAsync();
        var rows = await q.OrderByDescending(r => r.CreatedOn).Skip((paging.SafePage - 1) * paging.SafePageSize).Take(paging.SafePageSize).ToListAsync();
        return new PagedResult<object> { Items = rows.Select(Map).ToList(), Total = total, Page = paging.SafePage, PageSize = paging.SafePageSize };
    }

    public async Task<object> GetAsync(string id)
    {
        var row = await _db.SupportRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id) ?? throw NotFoundException.For("Звернення", id);
        if (!IsAdmin && row.AuthorId != _current.EmployeeId) throw new NotFoundException($"Звернення з ідентифікатором '{id}' не знайдено"); // чуже звернення не розкриваємо
        return Map(row);
    }

    public async Task<object> SetStatusAsync(string id, SupportStatusInput req)
    {
        var row = await _db.SupportRequests.FirstOrDefaultAsync(r => r.Id == id) ?? throw NotFoundException.For("Звернення", id);
        var status = (req.Status ?? "").Trim().ToUpperInvariant();
        if (!SupportStatuses.All.Contains(status)) throw ValidationException.Field("status", "Стан: NEW, IN_PROGRESS, RESOLVED або CLOSED");
        var before = new { row.Status, row.SupportNote };
        row.Status = status;
        if (req.Note != null) row.SupportNote = Cut(req.Note, 4000);
        if (status != SupportStatuses.New && row.RespondedAt == null) row.RespondedAt = DateTime.UtcNow;
        row.ClosedAt = status is SupportStatuses.Resolved or SupportStatuses.Closed ? DateTime.UtcNow : null;
        _audit.Log("SUPPORT_STATUS", "lab_support_request", id, before, new { row.Status, row.SupportNote });
        await _db.SaveChangesAsync();
        return Map(row);
    }

    public static object Map(LabSupportRequest r) => new
    {
        id = r.Id, number = r.Number, subject = r.Subject, description = r.Description, severity = r.Severity, status = r.Status,
        appVersion = r.AppVersion, browser = r.Browser, recentErrors = r.RecentErrors, phone = r.Phone, contactEmail = r.ContactEmail,
        authorId = r.AuthorId, authorName = r.AuthorName, createdAt = r.CreatedOn, responseDueAt = r.ResponseDueAt, respondedAt = r.RespondedAt, closedAt = r.ClosedAt,
        isOverdue = r.RespondedAt == null && r.ResponseDueAt < DateTime.UtcNow, deliveryStatus = r.DeliveryStatus, deliveryError = r.DeliveryError, supportNote = r.SupportNote
    };

    private static string? Cut(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim().Length > max ? s.Trim()[..max] : s.Trim();
}
