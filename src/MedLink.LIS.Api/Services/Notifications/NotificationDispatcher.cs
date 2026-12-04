using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Notifications;

public static class NotifyQueue
{
    public static string PreferredChannel(OrdPatient? patient) => !string.IsNullOrWhiteSpace(patient?.Email) ? NotifyChannels.Email : NotifyChannels.Sms;

    /// <summary>Вид згоди з картки пацієнта (lab_patient_consent.kind) для каналу сповіщення.</summary>
    public static string? ConsentKind(string channel) => channel switch
    {
        NotifyChannels.Email => "RESULTS_EMAIL",
        NotifyChannels.Sms => "RESULTS_SMS",
        NotifyChannels.Viber => "RESULTS_VIBER",
        _ => null
    };

    /// <summary>
    /// Згода пацієнта на канал: запис у картці згод (RESULTS_EMAIL / RESULTS_SMS / RESULTS_VIBER) вирішує — надана й не відкликана
    /// дозволяє, відкликана забороняє; без запису діє загальна підписка картки МІС (SubscribedToNotifications).
    /// </summary>
    public static async Task<bool> HasConsentAsync(LisDbContext db, OrdPatient patient, string channel, CancellationToken ct = default)
    {
        var kind = ConsentKind(channel);
        if (kind != null)
        {
            var consent = await db.PatientConsents.AsNoTracking().Where(c => c.PatientId == patient.Id && c.Kind == kind)
                .Select(c => new { c.IsGranted, c.RevokedAt }).FirstOrDefaultAsync(ct);
            if (consent != null) return consent.IsGranted && consent.RevokedAt == null;
        }
        return patient.SubscribedToNotifications;
    }

    /// <summary>Месенджери, які пацієнт сам підключив у кабінеті (Telegram, Viber): туди йде копія сповіщення про результат.</summary>
    public static Task<List<string>> MessengerChannelsAsync(LisDbContext db, string patientId) =>
        db.PatientMessengerLinks.AsNoTracking().Where(l => l.PatientId == patientId && l.RevokedAt == null).Select(l => l.Channel).Distinct().ToListAsync();

    public static async Task<LabPatientNotification?> EnqueueAsync(LisDbContext db, string patientId, string? orderId, string channel, string templateCode, string link, string idempotencyKey, DateTime? now = null)
    {
        var t = now ?? DateTime.UtcNow;
        if (db.Notifications.Local.Any(n => n.IdempotencyKey == idempotencyKey) || await db.Notifications.AsNoTracking().AnyAsync(n => n.IdempotencyKey == idempotencyKey)) return null;
        if (orderId != null)
        {
            var pendingStates = new[] { NotifyStatuses.Queued, NotifyStatuses.NotConfigured };
            var pending = await db.Notifications.Where(n => n.OrderId == orderId && n.Channel == channel && pendingStates.Contains(n.Status) && n.RecipientType == NotifyRecipients.Patient).ToListAsync();
            if (pending.Any(n => n.TemplateCode == templateCode || (templateCode == NotifyTemplates.ResultPartial && n.TemplateCode == NotifyTemplates.ResultReady))) return null;
            foreach (var n in pending.Where(n => templateCode == NotifyTemplates.ResultReady && n.TemplateCode == NotifyTemplates.ResultPartial))
            { n.Status = NotifyStatuses.Skipped; n.ReasonCode = NotifyReasons.Superseded; n.UpdatedAt = t; }
        }
        var row = new LabPatientNotification
        {
            PatientId = patientId, OrderId = orderId, Channel = channel, Payload = link, TemplateCode = templateCode, IdempotencyKey = idempotencyKey,
            Status = NotifyStatuses.Queued, NextAttemptAt = t, CreatedOn = t, UpdatedAt = t
        };
        db.Notifications.Add(row);
        return row;
    }

    public static async Task<LabPatientNotification?> EnqueueStaffAsync(LisDbContext db, string recipientType, string employeeId, string patientId, string? orderId,
        string channel, string templateCode, string text, string link, string idempotencyKey, DateTime now)
    {
        if (db.Notifications.Local.Any(n => n.IdempotencyKey == idempotencyKey) || await db.Notifications.AsNoTracking().AnyAsync(n => n.IdempotencyKey == idempotencyKey)) return null;
        var row = new LabPatientNotification
        {
            PatientId = patientId, OrderId = orderId, Channel = channel, Payload = link, TemplateCode = templateCode, IdempotencyKey = idempotencyKey,
            RecipientType = recipientType, RecipientEmployeeId = employeeId, MessageText = text.Length > 1000 ? text[..1000] : text,
            Status = NotifyStatuses.Queued, NextAttemptAt = now, CreatedOn = now, UpdatedAt = now
        };
        db.Notifications.Add(row);
        return row;
    }

    /// <summary>Сповіщення клініці-направнику (FR-REF-004): контакти беруться з картки платника, id платника — у recipient_payer_id.</summary>
    public static async Task<LabPatientNotification?> EnqueueClinicAsync(LisDbContext db, string payerId, string patientId, string? orderId,
        string channel, string templateCode, string text, string idempotencyKey, DateTime now)
    {
        var row = await EnqueueStaffAsync(db, NotifyRecipients.Clinic, null!, patientId, orderId, channel, templateCode, text, "", idempotencyKey, now);
        if (row != null) row.RecipientPayerId = payerId;
        return row;
    }

    /// <summary>Канали співробітника: e-mail і SMS з картки + месенджери, які він підключив (Telegram / Viber).</summary>
    public static async Task<List<string>> StaffChannelsAsync(LisDbContext db, OrgEmployee? employee, CancellationToken ct = default)
    {
        if (employee == null) return new List<string>();
        var list = StaffChannels(employee.Person);
        var messengers = await db.EmployeeMessengerLinks.AsNoTracking().Where(l => l.EmployeeId == employee.Id && l.RevokedAt == null).Select(l => l.Channel).Distinct().ToListAsync(ct);
        list.AddRange(messengers.Where(m => !list.Contains(m)).OrderBy(m => m));
        return list;
    }

    public static List<string> StaffChannels(CmnPerson? person)
    {
        var list = new List<string>();
        if (!string.IsNullOrWhiteSpace(person?.Email)) list.Add(NotifyChannels.Email);
        if (!string.IsNullOrWhiteSpace(person?.Phone) && NotifyMask.NormalizePhone(person.Phone).Length > 1) list.Add(NotifyChannels.Sms);
        return list;
    }
}

public sealed class NotificationDispatcher
{
    private readonly IServiceScopeFactory _scopes;
    private readonly NotifyOptions _options;
    private readonly Dictionary<string, INotifyChannelProvider> _providers;
    private readonly IConfiguration _config;
    private readonly ILogger<NotificationDispatcher> _log;
    public string WorkerId { get; } = $"{Environment.MachineName}:{Environment.ProcessId}:{Guid.NewGuid().ToString("N")[..6]}";

    public NotificationDispatcher(IServiceScopeFactory scopes, NotifyOptions options, IEnumerable<INotifyChannelProvider> providers, IConfiguration config, ILogger<NotificationDispatcher> log)
    {
        _scopes = scopes; _options = options; _config = config; _log = log;
        _providers = providers.ToDictionary(p => p.Channel, StringComparer.OrdinalIgnoreCase);
    }

    public async Task<Dictionary<string, (bool Configured, bool Enabled)>> ChannelStateAsync(LisDbContext db, CancellationToken ct = default)
    {
        var off = await db.NotifyChannelSettings.AsNoTracking().Where(c => !c.IsEnabled).Select(c => c.Channel).ToListAsync(ct);
        return NotifyChannels.All.ToDictionary(c => c, c => (_providers.TryGetValue(c, out var p) && p.IsConfigured, !off.Contains(c)));
    }

    public async Task<int> RunDueAsync(DateTime? now = null, CancellationToken ct = default, string? onlyTenantId = null)
    {
        var t = now ?? DateTime.UtcNow;
        List<string> tenantIds;
        using (var scope = _scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            tenantIds = onlyTenantId != null ? new List<string> { onlyTenantId } : await db.RunAsTenantEnumerationAsync(() => db.Tenants.AsNoTracking().Select(x => x.Id).ToListAsync(ct), ct);
        }
        return await Tenancy.TenantPass.SumAsync(tenantIds, _log, "сповіщення пацієнтам", tenantId => RunTenantAsync(tenantId, t, ct), onlyTenantId == null, ct);
    }

    private async Task<int> RunTenantAsync(string tenantId, DateTime t, CancellationToken ct)
    {
        List<string> ids;
        using (var scope = _scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
            ids = await db.RunAsTenantAsync(tenantId, async () =>
            {
                await db.Notifications.Where(n => n.Status == NotifyStatuses.Sending && n.LockedUntil < t)
                    .ExecuteUpdateAsync(s => s.SetProperty(n => n.Status, NotifyStatuses.Queued).SetProperty(n => n.LockedBy, (string?)null).SetProperty(n => n.LockedUntil, (DateTime?)null)
                        .SetProperty(n => n.NextAttemptAt, (DateTime?)t).SetProperty(n => n.LastError, "Відновлено після збою: відправка не завершилась").SetProperty(n => n.UpdatedAt, (DateTime?)t), ct);
                var state = await ChannelStateAsync(db, ct);
                var ready = state.Where(kv => kv.Value.Configured && kv.Value.Enabled).Select(kv => kv.Key).ToList();
                var off = state.Where(kv => kv.Value.Configured && !kv.Value.Enabled).Select(kv => kv.Key).ToList();
                await db.Notifications.Where(n => n.Status == NotifyStatuses.Queued && !ready.Contains(n.Channel) && off.Contains(n.Channel))
                    .ExecuteUpdateAsync(s => s.SetProperty(n => n.Status, NotifyStatuses.NotConfigured).SetProperty(n => n.ReasonCode, NotifyReasons.ChannelOff).SetProperty(n => n.UpdatedAt, (DateTime?)t), ct);
                await db.Notifications.Where(n => n.Status == NotifyStatuses.Queued && !ready.Contains(n.Channel) && !off.Contains(n.Channel))
                    .ExecuteUpdateAsync(s => s.SetProperty(n => n.Status, NotifyStatuses.NotConfigured).SetProperty(n => n.ReasonCode, NotifyReasons.NotConfigured).SetProperty(n => n.UpdatedAt, (DateTime?)t), ct);
                await db.Notifications.Where(n => n.Status == NotifyStatuses.NotConfigured && ready.Contains(n.Channel))
                    .ExecuteUpdateAsync(s => s.SetProperty(n => n.Status, NotifyStatuses.Queued).SetProperty(n => n.ReasonCode, (string?)null).SetProperty(n => n.NextAttemptAt, (DateTime?)t).SetProperty(n => n.UpdatedAt, (DateTime?)t), ct);
                return await db.Notifications.AsNoTracking()
                    .Where(n => n.Status == NotifyStatuses.Queued && ready.Contains(n.Channel) && (n.NextAttemptAt == null || n.NextAttemptAt <= t))
                    .OrderBy(n => n.CreatedOn).Take(100).Select(n => n.Id).ToListAsync(ct);
            }, ct);
        }
        var done = 0;
        foreach (var id in ids)
        {
            ct.ThrowIfCancellationRequested();
            if (await ProcessOneAsync(tenantId, id, t, ct)) done++;
        }
        return done;
    }

    private async Task<bool> ProcessOneAsync(string tenantId, string id, DateTime now, CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
        var until = now.AddMinutes(Math.Max(1, _options.SendingTimeoutMinutes));
        return await db.RunAsTenantAsync(tenantId, async () =>
        {
            var claimed = await db.Notifications.Where(n => n.Id == id && n.Status == NotifyStatuses.Queued && (n.NextAttemptAt == null || n.NextAttemptAt <= now))
                .ExecuteUpdateAsync(s => s.SetProperty(n => n.Status, NotifyStatuses.Sending).SetProperty(n => n.LockedBy, (string?)WorkerId).SetProperty(n => n.LockedUntil, (DateTime?)until).SetProperty(n => n.UpdatedAt, (DateTime?)now), ct);
            if (claimed != 1) return false;
            var row = await db.Notifications.FirstAsync(n => n.Id == id, ct);
            try
            {
                await DeliverAsync(scope.ServiceProvider, db, row, now, ct);
            }
            catch (OperationCanceledException) { row.Status = NotifyStatuses.Queued; }
            catch (Exception ex)
            {
                _log.LogError(ex, "Непередбачена помилка відправки сповіщення {Id}", id);
                Fail(row, true, "Внутрішня помилка: " + (ex.Message.Length > 300 ? ex.Message[..300] : ex.Message), now);
            }
            row.LockedBy = null; row.LockedUntil = null; row.UpdatedAt = now;
            await db.SaveChangesAsync(CancellationToken.None);
            return true;
        }, CancellationToken.None);
    }

    /// <summary>PDF бланка для листа: остання збережена версія з архіву, інакше сформований підсумковий бланк. Лише для повністю опублікованих замовлень.</summary>
    private async Task<IReadOnlyList<MailAttachment>?> ReportAttachmentAsync(IServiceProvider services, LisDbContext db, string orderId, CancellationToken ct)
    {
        try
        {
            var order = await db.Orders.AsNoTracking().Include(o => o.Tests).FirstOrDefaultAsync(o => o.Id == orderId && !o.IsAnonymous, ct);
            if (order == null || !ResultPublicationService.IsPublished(order)) return null;
            var archived = await db.ReportArchive.AsNoTracking().Where(a => a.OrderId == orderId && a.Pdf != null).OrderByDescending(a => a.VersionNo)
                .Select(a => new { a.VersionNo, a.Pdf }).FirstOrDefaultAsync(ct);
            var pdf = archived?.Pdf ?? await services.GetRequiredService<ReportService>().PdfAsync(orderId, null, "final");
            if (pdf == null) return null;
            var name = archived != null && archived.VersionNo > 1 ? $"results-{order.OrderNumber}-v{archived.VersionNo}.pdf" : $"results-{order.OrderNumber}.pdf";
            return new[] { new MailAttachment(name, pdf, "application/pdf") };
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Report PDF for e-mail was not built (order {OrderId}); sending the link only", orderId);
            return null;
        }
    }

    private async Task DeliverAsync(IServiceProvider services, LisDbContext db, LabPatientNotification row, DateTime now, CancellationToken ct)
    {
        if (NotifyRecipients.IsStaff(row.RecipientType)) { await DeliverStaffAsync(db, row, now, ct); return; }
        var patient = await db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == row.PatientId, ct);
        if (patient == null) { Skip(row, NotifyReasons.PatientMissing); return; }
        if (!await NotifyQueue.HasConsentAsync(db, patient, row.Channel, ct)) { Skip(row, NotifyReasons.NoConsent); return; }
        if (!_providers.TryGetValue(row.Channel, out var provider)) { Skip(row, NotifyReasons.Unsupported); return; }
        string? recipient;
        if (provider.RecipientKind == NotifyRecipientKind.MessengerLink)
        {
            recipient = await db.PatientMessengerLinks.AsNoTracking().Where(l => l.PatientId == patient.Id && l.Channel == row.Channel && l.RevokedAt == null)
                .OrderByDescending(l => l.LinkedAt).Select(l => l.ExternalId).FirstOrDefaultAsync(ct);
            if (string.IsNullOrWhiteSpace(recipient)) { Skip(row, NotifyReasons.NoMessengerLink); return; }
        }
        else
        {
            var raw = provider.RecipientKind == NotifyRecipientKind.Email ? patient.Email?.Trim() : patient.Phone;
            recipient = provider.RecipientKind == NotifyRecipientKind.Email ? raw : (string.IsNullOrWhiteSpace(raw) ? null : NotifyMask.NormalizePhone(raw));
        }
        if (string.IsNullOrWhiteSpace(recipient) || recipient == "+") { Skip(row, NotifyReasons.NoContact); return; }
        row.RecipientMasked = NotifyMask.Recipient(row.Channel, recipient);

        var path = row.Payload;
        if (!path.StartsWith("http", StringComparison.OrdinalIgnoreCase) && Infrastructure.PortalAccess.PatientFromPortalPath(path) is { } portalPatient && !path.Contains(Infrastructure.PortalAccess.QueryParam + "="))
            path = Infrastructure.PortalAccess.WithToken(_config, path, portalPatient, now);
        var link = path.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? path : (_config["Lab:PublicBaseUrl"] ?? "").TrimEnd('/') + path;
        string subject, body;
        IReadOnlyList<MailAttachment>? attachments = null;
        HtmlMailContent? html = null;
        if (row.TemplateCode == null) { subject = "Повідомлення лабораторії"; body = row.Payload; }
        else
        {
            var tpl = await NotifyTemplateService.ResolveAsync(db, row.TemplateCode, row.Channel, ct);
            subject = tpl.Subject ?? ""; body = NotifyTemplates.Fill(tpl.Body, link);
            if (tpl.AttachReport && row.Channel == NotifyChannels.Email && row.OrderId != null)
                attachments = await ReportAttachmentAsync(services, db, row.OrderId, ct);
            if (row.Channel == NotifyChannels.Email)
                html = NotifyEmailHtml.Patient(EmailBrand.From(await db.LabSettingsAsync()), row.TemplateCode, tpl.Body, subject, body, link, attachments is { Count: > 0 });
        }
        var result = await provider.SendAsync(new NotifyMessage(row.Id, row.Channel, recipient, subject, body, attachments, html), ct);
        row.Attempts++;
        if (result.Ok)
        {
            row.Status = NotifyStatuses.Sent; row.SentAt = now; row.LastError = null; row.ReasonCode = null; row.ProviderMessageId = result.ProviderMessageId; row.NextAttemptAt = null;
            return;
        }
        Fail(row, result.Transient, result.Error ?? "Помилка відправки", now);
    }

    private async Task DeliverStaffAsync(LisDbContext db, LabPatientNotification row, DateTime now, CancellationToken ct)
    {
        string? rawEmail, rawPhone;
        if (row.RecipientType == NotifyRecipients.Clinic)
        {
            // клініка-направник (FR-REF-004): контакти з картки платника
            var payer = row.RecipientPayerId == null ? null : await db.Payers.AsNoTracking().FirstOrDefaultAsync(p => p.Id == row.RecipientPayerId, ct);
            if (payer == null) { Skip(row, NotifyReasons.EmployeeMissing); return; }
            rawEmail = payer.Email; rawPhone = payer.Phone;
        }
        else
        {
            var employee = row.RecipientEmployeeId == null ? null : await db.Employees.AsNoTracking().Include(e => e.Person).FirstOrDefaultAsync(e => e.Id == row.RecipientEmployeeId, ct);
            if (employee == null) { Skip(row, NotifyReasons.EmployeeMissing); return; }
            rawEmail = employee.Person?.Email; rawPhone = employee.Person?.Phone;
        }
        if (!_providers.TryGetValue(row.Channel, out var provider)) { Skip(row, NotifyReasons.Unsupported); return; }
        string? recipient;
        if (provider.RecipientKind == NotifyRecipientKind.MessengerLink)
        {
            if (row.RecipientEmployeeId == null) { Skip(row, NotifyReasons.Unsupported); return; }
            recipient = await db.EmployeeMessengerLinks.AsNoTracking().Where(l => l.EmployeeId == row.RecipientEmployeeId && l.Channel == row.Channel && l.RevokedAt == null)
                .OrderByDescending(l => l.LinkedAt).Select(l => l.ExternalId).FirstOrDefaultAsync(ct);
            if (string.IsNullOrWhiteSpace(recipient)) { Skip(row, NotifyReasons.NoMessengerLink); return; }
        }
        else
        {
            var raw = row.Channel == NotifyChannels.Email ? rawEmail?.Trim() : rawPhone;
            recipient = row.Channel == NotifyChannels.Email ? raw : (string.IsNullOrWhiteSpace(raw) ? null : NotifyMask.NormalizePhone(raw));
        }
        if (string.IsNullOrWhiteSpace(recipient) || recipient == "+") { Skip(row, NotifyReasons.NoContact); return; }
        row.RecipientMasked = NotifyMask.Recipient(row.Channel, recipient);
        var link = row.Payload.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? row.Payload : (_config["Lab:PublicBaseUrl"] ?? "").TrimEnd('/') + row.Payload;
        var text = row.MessageText ?? "Повідомлення лабораторії.";
        var tpl = NotifyTemplates.Default(row.TemplateCode, NotifyChannels.TemplateKind(row.Channel)) is { Staff: true }
            ? await NotifyTemplateService.ResolveAsync(db, row.TemplateCode, row.Channel, ct)
            : await NotifyTemplateService.ResolveAsync(db, NotifyTemplates.CriticalResult, row.Channel, ct);
        var subject = tpl.Subject ?? "";
        // клініці-направнику посилання не надсилається (немає доступу до ЛІС) — лише текст
        var body = row.RecipientType == NotifyRecipients.Clinic ? text : NotifyTemplates.Fill(tpl.Body, link, text);
        HtmlMailContent? html = null;
        if (row.Channel == NotifyChannels.Email)
        {
            var brand = EmailBrand.From(await db.LabSettingsAsync());
            var card = row.TemplateCode == NotifyTemplates.CriticalEscalation && row.RecipientType != NotifyRecipients.Clinic ? await EscalationCardAsync(db, row, ct) : null;
            html = card != null
                ? NotifyEmailHtml.Escalation(brand, subject, card.Value.Card, PublicUrl(CitoSlaEngine.ScreenLink(card.Value.OrderId)), link)
                : NotifyEmailHtml.Staff(brand, row.TemplateCode, subject, text, row.RecipientType == NotifyRecipients.Clinic || string.IsNullOrWhiteSpace(row.Payload) ? null : link);
        }
        var result = await provider.SendAsync(new NotifyMessage(row.Id, row.Channel, recipient, subject, body, null, html), ct);
        row.Attempts++;
        if (result.Ok)
        {
            row.Status = NotifyStatuses.Sent; row.SentAt = now; row.LastError = null; row.ReasonCode = null; row.ProviderMessageId = result.ProviderMessageId; row.NextAttemptAt = null;
            return;
        }
        Fail(row, result.Transient, result.Error ?? "Помилка відправки", now);
    }

    private string PublicUrl(string path) => path.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? path : (_config["Lab:PublicBaseUrl"] ?? "").TrimEnd('/') + path;

    /// <summary>
    /// Картка листа ескалації: критичне сповіщення за ключем «crit:{resultId}:head|esc{N}:…». Анонімний пацієнт — кодом, інакше прізвище та ініціали;
    /// значення конфіденційного показника (або будь-якого показника анонімного замовлення) — «конфіденційно», без інтервалу.
    /// </summary>
    private static async Task<(EscalationMailCard Card, string OrderId)?> EscalationCardAsync(LisDbContext db, LabPatientNotification row, CancellationToken ct)
    {
        var parts = (row.IdempotencyKey ?? "").Split(':');
        if (parts.Length < 3 || parts[0] != "crit") return null;
        var resultId = parts[1];
        var alert = await db.CriticalAlerts.AsNoTracking().FirstOrDefaultAsync(a => a.ResultId == resultId, ct);
        if (alert == null) return null;
        var test = await db.OrderTests.AsNoTracking().Include(t => t.Test).Include(t => t.Profile).Include(t => t.Order).ThenInclude(o => o!.Patient)
            .FirstOrDefaultAsync(t => t.Id == alert.OrderTestId, ct);
        var result = await db.Results.AsNoTracking().FirstOrDefaultAsync(r => r.Id == resultId, ct);
        if (test?.Order == null || result == null) return null;
        var order = test.Order;

        string patient;
        if (order.IsAnonymous) patient = ConfidentialPolicy.AnonymousCaption(order);
        else
        {
            var p = order.Patient;
            static string Initial(string? s) => string.IsNullOrWhiteSpace(s) ? "" : char.ToUpperInvariant(s.Trim()[0]) + ".";
            patient = p == null ? "" : !string.IsNullOrWhiteSpace(p.LastName)
                ? $"{p.LastName!.Trim()} {Initial(p.Name)}{Initial(p.MiddleName)}".Trim()
                : p.Caption ?? "";
        }

        string value; string? reference = null;
        if (ConfidentialPolicy.IsConfidential(test, order)) value = ConfidentialPolicy.Masked;
        else
        {
            var v = DtoMapper.FormatValue(result.NumericValue, result.StringValue, test.Test?.DecimalPlaces ?? 2);
            if (result.NumericValue.HasValue) v = v.Replace('.', ',');
            var unit = string.IsNullOrWhiteSpace(result.Unit) ? test.Test?.Unit : result.Unit;
            var direction = result.Flag == MedLink.LIS.Core.Clinical.ResultFlags.CritHigh ? "критично високе" : result.Flag == MedLink.LIS.Core.Clinical.ResultFlags.CritLow ? "критично низьке" : null;
            value = string.Join(" ", new[] { v, unit }.Where(x => !string.IsNullOrWhiteSpace(x))) + (direction != null ? $" ({direction})" : "");
            reference = !string.IsNullOrWhiteSpace(result.ReferenceDisplay) ? result.ReferenceDisplay
                : result.NormLow.HasValue || result.NormHigh.HasValue
                    ? $"{result.NormLow?.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',') ?? "…"} – {result.NormHigh?.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',') ?? "…"}"
                    : null;
            if (reference != null && !string.IsNullOrWhiteSpace(unit) && !reference.Contains(unit!, StringComparison.Ordinal)) reference += " " + unit;
        }

        var zoneId = await db.Tenants.AsNoTracking().Where(t => t.Id == db.CurrentTenantId).Select(t => t.TimeZone).FirstOrDefaultAsync(ct);
        var detected = alert.DetectedAt.ToLab(zoneId).ToString("dd.MM.yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture);

        string step;
        if (parts[2].StartsWith("esc", StringComparison.Ordinal) && int.TryParse(parts[2][3..], out var stepNo))
        {
            var steps = await db.CriticalEscalationSteps.AsNoTracking().Where(s => s.IsActive).OrderBy(s => s.StepNo).Select(s => new { s.StepNo, s.Title, s.AfterMinutes }).ToListAsync(ct);
            var s = steps.FirstOrDefault(x => x.StepNo == stepNo);
            step = s == null ? NotifyRecipients.Label(row.RecipientType)
                : $"{s.Title}, ланка {steps.IndexOf(s) + 1} з {steps.Count}: без дзвінка лікарю понад {s.AfterMinutes} хв";
        }
        else
        {
            var minutes = (await db.LabSettingsAsync())?.CriticalEscalationMinutes ?? 30;
            step = $"{NotifyRecipients.Label(NotifyRecipients.Head)}: без дзвінка лікарю понад {minutes} хв";
        }
        var indicator = string.IsNullOrWhiteSpace(test.TestName) ? test.Test?.Name ?? "" : test.TestName;
        return (new EscalationMailCard(order.OrderNumber, patient, indicator, value, reference, detected, step), order.Id);
    }

    private void Fail(LabPatientNotification row, bool transient, string error, DateTime now)
    {
        if (row.Attempts < 1) row.Attempts = 1;
        row.LastError = error;
        if (transient && row.Attempts < Math.Max(1, _options.MaxAttempts))
        {
            row.Status = NotifyStatuses.Queued;
            row.NextAttemptAt = now + _options.RetryDelay(row.Attempts);
        }
        else { row.Status = NotifyStatuses.Failed; row.NextAttemptAt = null; }
    }

    private static void Skip(LabPatientNotification row, string reason)
    {
        row.Status = NotifyStatuses.Skipped; row.ReasonCode = reason; row.LastError = NotifyReasons.Label(reason); row.NextAttemptAt = null;
    }
}

public sealed class NotificationWorker : BackgroundService
{
    private readonly NotificationDispatcher _dispatcher;
    private readonly NotifyOptions _options;
    private readonly IHostEnvironment _env;
    private readonly ILogger<NotificationWorker> _log;

    public NotificationWorker(NotificationDispatcher dispatcher, NotifyOptions options, IHostEnvironment env, ILogger<NotificationWorker> log)
    { _dispatcher = dispatcher; _options = options; _env = env; _log = log; }

    public static bool IsEnabled(NotifyOptions o, IHostEnvironment env) => o.WorkerEnabled ?? !env.IsEnvironment("Testing");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!IsEnabled(_options, _env)) return;
        try { await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); } catch (OperationCanceledException) { return; }
        var interval = TimeSpan.FromSeconds(Math.Max(1, _options.PollIntervalSeconds));
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await _dispatcher.RunDueAsync(null, stoppingToken); }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { _log.LogError(ex, "Помилка проходу відправника сповіщень"); }
            try { await Task.Delay(interval, stoppingToken); } catch (OperationCanceledException) { break; }
        }
    }
}
