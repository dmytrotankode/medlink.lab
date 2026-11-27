using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Notifications;

public static class NotifyQueue
{
    public static string PreferredChannel(OrdPatient? patient) => !string.IsNullOrWhiteSpace(patient?.Email) ? NotifyChannels.Email : NotifyChannels.Sms;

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
                await DeliverAsync(db, row, now, ct);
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

    private async Task DeliverAsync(LisDbContext db, LabPatientNotification row, DateTime now, CancellationToken ct)
    {
        if (NotifyRecipients.IsStaff(row.RecipientType)) { await DeliverStaffAsync(db, row, now, ct); return; }
        var patient = await db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == row.PatientId, ct);
        if (patient == null) { Skip(row, NotifyReasons.PatientMissing); return; }
        if (!patient.SubscribedToNotifications) { Skip(row, NotifyReasons.NoConsent); return; }
        if (!_providers.TryGetValue(row.Channel, out var provider)) { Skip(row, NotifyReasons.Unsupported); return; }
        var raw = row.Channel == NotifyChannels.Email ? patient.Email?.Trim() : patient.Phone;
        var recipient = row.Channel == NotifyChannels.Email ? raw : (string.IsNullOrWhiteSpace(raw) ? null : NotifyMask.NormalizePhone(raw));
        if (string.IsNullOrWhiteSpace(recipient)) { Skip(row, NotifyReasons.NoContact); return; }
        row.RecipientMasked = NotifyMask.Recipient(row.Channel, recipient);

        var path = row.Payload;
        if (!path.StartsWith("http", StringComparison.OrdinalIgnoreCase) && Infrastructure.PortalAccess.PatientFromPortalPath(path) is { } portalPatient && !path.Contains(Infrastructure.PortalAccess.QueryParam + "="))
            path = Infrastructure.PortalAccess.WithToken(_config, path, portalPatient, now);
        var link = path.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? path : (_config["Lab:PublicBaseUrl"] ?? "").TrimEnd('/') + path;
        var (subject, body) = row.TemplateCode == null
            ? ("Повідомлення лабораторії", row.Payload)
            : NotifyTemplates.Render(row.TemplateCode, row.Channel, link);
        var result = await provider.SendAsync(new NotifyMessage(row.Id, row.Channel, recipient, subject, body), ct);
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
        var raw = row.Channel == NotifyChannels.Email ? rawEmail?.Trim() : rawPhone;
        var recipient = row.Channel == NotifyChannels.Email ? raw : (string.IsNullOrWhiteSpace(raw) ? null : NotifyMask.NormalizePhone(raw));
        if (string.IsNullOrWhiteSpace(recipient) || recipient == "+") { Skip(row, NotifyReasons.NoContact); return; }
        row.RecipientMasked = NotifyMask.Recipient(row.Channel, recipient);
        var link = row.Payload.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? row.Payload : (_config["Lab:PublicBaseUrl"] ?? "").TrimEnd('/') + row.Payload;
        var (subject, body) = NotifyTemplates.RenderStaff(row.TemplateCode, row.Channel, row.MessageText ?? "Повідомлення лабораторії.", link);
        var result = await provider.SendAsync(new NotifyMessage(row.Id, row.Channel, recipient, subject, body), ct);
        row.Attempts++;
        if (result.Ok)
        {
            row.Status = NotifyStatuses.Sent; row.SentAt = now; row.LastError = null; row.ReasonCode = null; row.ProviderMessageId = result.ProviderMessageId; row.NextAttemptAt = null;
            return;
        }
        Fail(row, result.Transient, result.Error ?? "Помилка відправки", now);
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
