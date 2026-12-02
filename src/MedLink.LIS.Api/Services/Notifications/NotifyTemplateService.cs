// Шаблони сповіщень лабораторії: вбудовані тексти (NotifyTemplates.Defaults) і зміни лабораторії в lab_notify_template.
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Localization;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Notifications;

public sealed record ResolvedNotifyTemplate(string? Subject, string Body, bool AttachReport);

public sealed class NotifyTemplateRequest
{
    public string? Subject { get; set; }
    public string Body { get; set; } = "";
    public bool AttachReport { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class NotifyTemplateService
{
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    public NotifyTemplateService(LisDbContext db, IAuditService audit) { _db = db; _audit = audit; }

    /// <summary>Текст для коду й каналу: активний запис лабораторії, інакше вбудований.</summary>
    public static async Task<ResolvedNotifyTemplate> ResolveAsync(LisDbContext db, string? code, string channel, CancellationToken ct = default)
    {
        var kind = NotifyChannels.TemplateKind(channel);
        var def = NotifyTemplates.Default(code, kind);
        if (code != null)
        {
            var row = await db.NotifyTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Code == code && t.Kind == kind && t.IsActive && t.RecordState != RecordStates.Deleted, ct);
            if (row != null && !string.IsNullOrWhiteSpace(row.Body))
                return new ResolvedNotifyTemplate(row.Subject ?? def?.Subject, row.Body, row.AttachReport && NotifyTemplates.SupportsAttachment(code));
        }
        def ??= NotifyTemplates.Default(NotifyTemplates.ResultReady, kind)!;
        return new ResolvedNotifyTemplate(def.Subject, def.Body, def.AttachReport);
    }

    private static string[] Placeholders(NotifyTemplateDefault d) =>
        new[] { "{link}", "{text}", "{code}" }.Where(p => d.Body.Contains(p, StringComparison.Ordinal)).ToArray();

    public async Task<object> ListAsync()
    {
        var rows = await _db.NotifyTemplates.AsNoTracking().Where(t => t.RecordState != RecordStates.Deleted).ToListAsync();
        // форма відповіді за контрактом: {items:[...]}
        var items = NotifyTemplates.Defaults.Select(d =>
        {
            var row = rows.FirstOrDefault(r => r.Code == d.Code && r.Kind == d.Kind);
            return new
            {
                code = d.Code, label = NotifyTemplates.Label(d.Code), kind = d.Kind, kindLabel = NotifyTemplateKinds.Label(d.Kind),
                recipient = d.Staff ? "STAFF" : "PATIENT",
                subject = row?.Subject ?? d.Subject, body = row?.Body ?? d.Body,
                attachReport = row?.AttachReport ?? d.AttachReport, isActive = row?.IsActive ?? true,
                supportsAttachment = d.Kind == NotifyTemplateKinds.Email && NotifyTemplates.SupportsAttachment(d.Code),
                isCustom = row != null, placeholders = Placeholders(d), modifiedOn = row?.ModifiedOn ?? row?.CreatedOn
            };
        }).ToList();
        return new { items };
    }

    private static NotifyTemplateDefault Find(string code, string kind) =>
        NotifyTemplates.Default((code ?? "").Trim().ToUpperInvariant(), (kind ?? "").Trim().ToUpperInvariant()) ?? throw new NotFoundException(ApiText.Text("NotifyTemplate.NotFound"));

    public async Task<object> SaveAsync(string code, string kind, NotifyTemplateRequest req)
    {
        var d = Find(code, kind);
        var body = (req.Body ?? "").Trim();
        if (body.Length == 0) throw ValidationException.Field("body", ApiText.Text("NotifyTemplate.BodyRequired"));
        if (body.Length > 4000) throw ValidationException.Field("body", ApiText.Text("NotifyTemplate.BodyTooLong"));
        foreach (var p in Placeholders(d))
            if (!body.Contains(p, StringComparison.Ordinal)) throw ValidationException.Field("body", ApiText.Format("NotifyTemplate.PlaceholderRequired", p));
        var subject = req.Subject?.Trim();
        if (d.Kind == NotifyTemplateKinds.Email && string.IsNullOrWhiteSpace(subject)) throw ValidationException.Field("subject", ApiText.Text("NotifyTemplate.SubjectRequired"));
        if (d.Kind != NotifyTemplateKinds.Email) subject = null;
        if (subject?.Length > 256) throw ValidationException.Field("subject", ApiText.Text("NotifyTemplate.SubjectTooLong"));
        var row = await _db.NotifyTemplates.FirstOrDefaultAsync(t => t.Code == d.Code && t.Kind == d.Kind);
        var before = row == null ? null : new { row.Subject, row.Body, row.AttachReport, row.IsActive };
        if (row == null) _db.NotifyTemplates.Add(row = new LabNotifyTemplate { Code = d.Code, Kind = d.Kind });
        row.Subject = subject; row.Body = body; row.IsActive = req.IsActive; row.RecordState = RecordStates.Active;
        row.AttachReport = req.AttachReport && d.Kind == NotifyTemplateKinds.Email && NotifyTemplates.SupportsAttachment(d.Code);
        _audit.Log("NOTIFY_TEMPLATE", "lab_notify_template", row.Id, before, new { d.Code, d.Kind, row.Subject, row.AttachReport, row.IsActive });
        await _db.SaveChangesAsync();
        return new { code = d.Code, kind = d.Kind, row.Subject, row.Body, row.AttachReport, row.IsActive };
    }

    /// <summary>Повернути вбудований текст: запис лабораторії видаляється.</summary>
    public async Task<object> ResetAsync(string code, string kind)
    {
        var d = Find(code, kind);
        var row = await _db.NotifyTemplates.FirstOrDefaultAsync(t => t.Code == d.Code && t.Kind == d.Kind);
        if (row != null)
        {
            _db.NotifyTemplates.Remove(row);
            _audit.Log("NOTIFY_TEMPLATE_RESET", "lab_notify_template", row.Id, new { row.Subject, row.Body, row.AttachReport }, new { d.Code, d.Kind });
            await _db.SaveChangesAsync();
        }
        return new { code = d.Code, kind = d.Kind, subject = d.Subject, body = d.Body, attachReport = d.AttachReport };
    }
}
