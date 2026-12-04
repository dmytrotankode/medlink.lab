using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Notifications;
using MedLink.LIS.Api.Services.Realtime;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

/// <summary>Сигнал «є новий результат»: прохід критичних результатів запускається одразу, не чекаючи інтервалу.</summary>
public static class CriticalAlertSignal
{
    private static readonly SemaphoreSlim Wake = new(0, 1);
    public static void Raise() { try { if (Wake.CurrentCount == 0) Wake.Release(); } catch (SemaphoreFullException) { } }
    public static Task<bool> WaitAsync(TimeSpan timeout, CancellationToken ct) => Wake.WaitAsync(timeout, ct);
}

public sealed record CriticalAlertRunResult(bool Enabled, int Detected, int DoctorNotifications, int Escalated, int Acknowledged, int Closed);

public sealed class CriticalAlertEngine
{
    /// <summary>Назва показника для тексту сповіщення (код показника співробітникам не показується).</summary>
    private static async Task<string> TestTitleAsync(LisDbContext db, string? orderTestId, string? code, CancellationToken ct)
    {
        var name = string.IsNullOrEmpty(orderTestId) ? null
            : await db.OrderTests.AsNoTracking().Where(t => t.Id == orderTestId).Select(t => t.TestName).FirstOrDefaultAsync(ct);
        return RegistrationJournalEngine.TestTitle(name, code);
    }

    public static readonly TimeSpan Lookback = TimeSpan.FromHours(24);
    public static string ScreenLink(string resultId) => $"/laboratory/validation?tab=panic&resultId={Uri.EscapeDataString(resultId)}";

    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _time;
    private readonly ILogger<CriticalAlertEngine> _log;
    private readonly IConfiguration _config;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private readonly IStaffAlertNotifier? _push;

    public CriticalAlertEngine(IServiceScopeFactory scopes, TimeProvider time, ILogger<CriticalAlertEngine> log, IConfiguration config, IStaffAlertNotifier? push = null) { _scopes = scopes; _time = time; _log = log; _config = config; _push = push; }

    private async Task FlushPushAsync(LisDbContext db, List<StaffAlertMessage> pushes)
    {
        if (_push == null) { pushes.Clear(); return; }
        foreach (var m in pushes) await _push.SendAsync(db.CurrentTenantId, m);
        pushes.Clear();
    }

    public DateTime Now => _time.GetUtcNow().UtcDateTime;

    public async Task<CriticalAlertRunResult> RunAsync(CancellationToken ct = default, string? onlyTenantId = null)
    {
        await _gate.WaitAsync(ct);
        try
        {
            List<string> tenantIds;
            using (var scope = _scopes.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                tenantIds = onlyTenantId != null ? new List<string> { onlyTenantId } : await db.RunAsTenantEnumerationAsync(() => db.Tenants.AsNoTracking().Select(x => x.Id).ToListAsync(ct), ct);
            }
            return await Tenancy.TenantPass.EachAsync(tenantIds, _log, "критичні результати", async tenantId =>
                {
                    using var scope = _scopes.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<LisDbContext>();
                    return await db.RunAsTenantAsync(tenantId, () => RunCoreAsync(db, ct), ct);
                },
                (total, r) => new CriticalAlertRunResult(total.Enabled || r.Enabled, total.Detected + r.Detected, total.DoctorNotifications + r.DoctorNotifications, total.Escalated + r.Escalated, total.Acknowledged + r.Acknowledged, total.Closed + r.Closed),
                new CriticalAlertRunResult(false, 0, 0, 0, 0, 0), onlyTenantId == null, ct);
        }
        finally { _gate.Release(); }
    }

    private static async Task QueueClinicAsync(LisDbContext db, string? payerId, string orderId, string patientId, string orderNumber, string resultId, string? panicPhone, DateTime now, LabCriticalAlert alert, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(payerId)) return;
        var payer = await db.Payers.AsNoTracking().FirstOrDefaultAsync(p => p.Id == payerId && p.Kind == PayerKinds.Clinic, ct);
        if (payer == null) return;
        var channels = new List<string>();
        if (!string.IsNullOrWhiteSpace(payer.Email)) channels.Add(NotifyChannels.Email);
        if (!string.IsNullOrWhiteSpace(payer.Phone) && NotifyMask.NormalizePhone(payer.Phone).Length > 1) channels.Add(NotifyChannels.Sms);
        if (channels.Count == 0) return;
        var text = $"Лабораторія: критичний результат у направленні №{orderNumber}. Потрібен зв'язок із лабораторією{(string.IsNullOrWhiteSpace(panicPhone) ? "" : " за тел. " + panicPhone)}.";
        foreach (var ch in channels)
            await NotifyQueue.EnqueueClinicAsync(db, payer.Id, patientId, orderId, ch, NotifyTemplates.CriticalResult, text, $"crit:{resultId}:clinic:{ch}", now);
        var audit = $"Сповіщення клініці {payer.Name}: {string.Join(",", channels)}";
        alert.Note = string.IsNullOrEmpty(alert.Note) ? audit : alert.Note + "; " + audit;
    }

    private async Task<CriticalAlertRunResult> RunCoreAsync(LisDbContext db, CancellationToken ct)
    {
        var now = Now;
        var settings = await db.Settings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new LabSettings();
        if (!settings.CriticalNotifyEnabled) return new CriticalAlertRunResult(false, 0, 0, 0, 0, 0);
        var minutes = Math.Clamp(settings.CriticalEscalationMinutes, 1, 1440);
        // Ланцюг ескалації (FR-GAP-020): ланки за зростанням хвилин; порожньо — одна ланка «завідувач КДЛ» через critical_escalation_minutes
        var steps = await db.CriticalEscalationSteps.AsNoTracking().Where(st => st.IsActive && st.RecordState != RecordStates.Deleted).OrderBy(st => st.AfterMinutes).ToListAsync(ct);
        var firstDelay = steps.Count > 0 ? steps[0].AfterMinutes : minutes;
        int detected = 0, doctorQueued = 0, escalated = 0, acknowledged = 0, closed = 0;
        var pushes = new List<StaffAlertMessage>();

        var since = now - Lookback;
        var fresh = await db.Results.AsNoTracking()
            .Where(r => (r.Flag == ResultFlags.CritHigh || r.Flag == ResultFlags.CritLow) && r.EnteredAt >= since
                        && r.OrderTest!.Status != OrderTestStatuses.Rejected && r.OrderTest.Order!.Status != OrderStatuses.Cancelled
                        && !db.CriticalAlerts.Any(a => a.ResultId == r.Id))
            .Select(r => new { r.Id, r.OrderTestId, r.Flag, r.EnteredAt, r.VerifiedAt, r.OrderTest!.TestCode, r.OrderTest.OrderId, r.OrderTest.Order!.PatientId, r.OrderTest.Order.OrderNumber, r.OrderTest.Order.DoctorId, r.OrderTest.Order.ReferrerDoctorName, r.OrderTest.Order.PayerId })
            .Take(200).ToListAsync(ct);
        foreach (var r in fresh)
        {
            var call = await db.PanicCalls.AsNoTracking().Where(p => p.ResultId == r.Id && p.RecordState != RecordStates.Deleted).OrderBy(p => p.NotifiedAt).FirstOrDefaultAsync(ct);
            var alert = new LabCriticalAlert
            {
                ResultId = r.Id, OrderTestId = r.OrderTestId, OrderId = r.OrderId, PatientId = r.PatientId, TestCode = r.TestCode, Flag = r.Flag,
                DetectedAt = now, EscalateAt = now.AddMinutes(firstDelay), CreatedOn = now, Status = CriticalAlertStatuses.Open, ResultAt = r.VerifiedAt ?? r.EnteredAt
            };
            db.CriticalAlerts.Add(alert);
            detected++;
            if (call != null)
            {
                alert.Status = CriticalAlertStatuses.Acknowledged; alert.AcknowledgedAt = call.NotifiedAt; alert.PanicCallId = call.Id; alert.AckSource = CriticalAckSources.Call;
                alert.Note = "Дзвінок лікарю зафіксовано до автоматичного сповіщення";
                Audit(db, "CRITICAL_ACK", alert, now, alert.Note);
                acknowledged++;
                continue;
            }
            // Отримувачі (П6 сухого прогону 03.12): лікар-направник; якщо його немає — черговий лікар відділення за графіком (lab_duty_shift);
            // у системі — ще й черговий лікар лабораторії, що виконала дослідження (він телефонує у відділення), а без чергового лабораторії — завідувач.
            var orderDepartment = await db.Orders.AsNoTracking().Where(o => o.Id == r.OrderId).Select(o => o.DepartmentId).FirstOrDefaultAsync(ct);
            var onDuty = await DutyService.OnDutyEmployeeIdAsync(db, orderDepartment, now);
            var labStaff = await LabOnDutyAsync(db, r.OrderTestId, now, ct);
            if (labStaff.Count == 0) labStaff = (await HeadsAsync(db, settings, ct)).Select(h => h.Id).ToList();
            pushes.Add(new StaffAlertMessage(StaffAlertKinds.Critical, alert.Id, r.OrderId, r.OrderNumber, r.Id, r.TestCode,
                $"Критичне значення: {await TestTitleAsync(db, r.OrderTestId, r.TestCode, ct)}, замовлення №{r.OrderNumber}. Зв'яжіться з лікарем відділення.",
                new[] { r.DoctorId, onDuty }.Concat(labStaff).Where(x => !string.IsNullOrEmpty(x)).Cast<string>().Distinct().ToList()));
            // FR-REF-004: клініка-направник (платник CLINIC) отримує сповіщення про критичне значення в чергу SMS/e-mail за контактами з картки платника
            await QueueClinicAsync(db, r.PayerId, r.OrderId, r.PatientId, r.OrderNumber, r.Id, settings.PanicPhone, now, alert, ct);
            var doctorId = r.DoctorId ?? onDuty;
            var doctor = doctorId == null ? null : await db.Employees.AsNoTracking().Include(e => e.Person).FirstOrDefaultAsync(e => e.Id == doctorId && e.RecordState != RecordStates.Deleted, ct);
            var byDuty = doctor != null && r.DoctorId == null;
            alert.DoctorEmployeeId = doctor?.Id;
            alert.DoctorName = doctor?.Caption ?? r.ReferrerDoctorName;
            var channels = await NotifyQueue.StaffChannelsAsync(db, doctor, ct);
            if (doctor == null || channels.Count == 0)
            {
                alert.Note = doctor == null ? "Лікаря-направника в картках співробітників немає, чергового лікаря відділення теж — сповіщення не надіслано, чекаємо дзвінка"
                    : byDuty ? Localization.ApiText.Text("CriticalAlert.Note.DutyNoContacts")
                    : "У лікаря-направника немає e-mail і телефону — сповіщення не надіслано, чекаємо дзвінка";
                Audit(db, "CRITICAL_DETECTED", alert, now, alert.Note);
                continue;
            }
            var text = $"Лабораторія: критичний результат у направленні №{r.OrderNumber}. Потрібен зв'язок із лабораторією{(string.IsNullOrWhiteSpace(settings.PanicPhone) ? "" : " за тел. " + settings.PanicPhone)}.";
            foreach (var ch in channels)
                if (await NotifyQueue.EnqueueStaffAsync(db, NotifyRecipients.Doctor, doctor.Id, r.PatientId, r.OrderId, ch, NotifyTemplates.CriticalResult, text, CriticalAckLink.Path(_config, alert.Id), $"crit:{r.Id}:doctor:{ch}", now) != null)
                    doctorQueued++;
            alert.DoctorNotifiedAt = now; alert.DoctorChannels = string.Join(",", channels);
            Audit(db, "CRITICAL_NOTIFY_DOCTOR", alert, now, byDuty ? Localization.ApiText.Format("CriticalAlert.Audit.DutyNotified", alert.DoctorName, alert.DoctorChannels) : $"Сповіщення лікарю {alert.DoctorName}: {alert.DoctorChannels}");
        }
        if (detected > 0) await db.SaveChangesAsync(ct);
        await FlushPushAsync(db, pushes);

        var waiting = await db.CriticalAlerts.Where(a => a.Status == CriticalAlertStatuses.Open || a.Status == CriticalAlertStatuses.Escalated).ToListAsync(ct);
        foreach (var a in waiting)
        {
            var call = await db.PanicCalls.AsNoTracking().Where(p => p.ResultId == a.ResultId && p.RecordState != RecordStates.Deleted).OrderBy(p => p.NotifiedAt).FirstOrDefaultAsync(ct);
            if (call != null)
            {
                a.Status = CriticalAlertStatuses.Acknowledged; a.AcknowledgedAt = call.NotifiedAt; a.PanicCallId = call.Id; a.AckSource = CriticalAckSources.Call; a.ModifiedOn = now;
                Audit(db, "CRITICAL_ACK", a, now, $"Дзвінок лікарю зафіксовано через {Math.Max(0, (int)(call.NotifiedAt - a.DetectedAt).TotalMinutes)} хв");
                acknowledged++;
                continue;
            }
            var state = await db.Results.AsNoTracking().Where(r => r.Id == a.ResultId).Select(r => new { r.Flag, r.OrderTest!.Status }).FirstOrDefaultAsync(ct);
            if (state == null || state.Status == OrderTestStatuses.Rejected || !ResultFlags.IsCritical(state.Flag))
            {
                a.Status = CriticalAlertStatuses.Closed; a.ModifiedOn = now;
                a.Note = state == null ? "Результат видалено" : state.Status == OrderTestStatuses.Rejected ? "Результат відхилено" : "Результат виправлено — значення вже не критичне";
                Audit(db, "CRITICAL_CLOSE", a, now, a.Note);
                closed++;
                continue;
            }
            if (steps.Count > 0)
            {
                if (a.EscalationLevel < steps.Count && a.EscalateAt <= now && await EscalateStepAsync(db, a, steps, now, pushes, ct)) escalated++;
                continue;
            }
            if (a.Status == CriticalAlertStatuses.Open && a.EscalateAt <= now)
            {
                a.EscalationLevel = 1;
                var heads = await HeadsAsync(db, settings, ct);
                var order = await db.Orders.AsNoTracking().Where(o => o.Id == a.OrderId).Select(o => new { o.OrderNumber }).FirstOrDefaultAsync(ct);
                var text = $"Ескалація: критичний результат у направленні №{order?.OrderNumber} без зафіксованого дзвінка лікарю понад {minutes} хв. Перевірте повідомлення лікаря.";
                var to = new List<string>();
                foreach (var h in heads)
                {
                    var channels = await NotifyQueue.StaffChannelsAsync(db, h, ct);
                    foreach (var ch in channels)
                        await NotifyQueue.EnqueueStaffAsync(db, NotifyRecipients.Head, h.Id, a.PatientId, a.OrderId, ch, NotifyTemplates.CriticalEscalation, text, ScreenLink(a.ResultId), $"crit:{a.ResultId}:head:{h.Id}:{ch}", now);
                    if (channels.Count > 0) to.Add(h.Id);
                }
                pushes.Add(new StaffAlertMessage(StaffAlertKinds.Escalation, a.Id, a.OrderId, order?.OrderNumber, a.ResultId, a.TestCode,
                    $"Ескалація: критичне значення {await TestTitleAsync(db, a.OrderTestId, a.TestCode, ct)}, замовлення №{order?.OrderNumber}, дзвінок лікарю не зафіксовано понад {minutes} хв.", heads.Select(h => h.Id).ToList()));
                a.Status = CriticalAlertStatuses.Escalated; a.EscalatedAt = now; a.ModifiedOn = now;
                a.EscalatedToIds = to.Count == 0 ? null : string.Join(",", to);
                if (to.Count == 0) a.Note = "Немає завідувача КДЛ із контактами — ескалацію зафіксовано лише в журналі";
                Audit(db, "CRITICAL_ESCALATE", a, now, to.Count == 0 ? a.Note : $"Ескалація: {string.Join(", ", heads.Where(h => to.Contains(h.Id)).Select(h => h.Caption))}");
                escalated++;
            }
        }
        await db.SaveChangesAsync(ct);
        await FlushPushAsync(db, pushes);
        if (detected + escalated > 0) _log.LogInformation("Критичні результати: нових {Detected}, сповіщень лікарю {Doctor}, ескалацій {Escalated}", detected, doctorQueued, escalated);
        return new CriticalAlertRunResult(true, detected, doctorQueued, escalated, acknowledged, closed);
    }

    /// <summary>Наступна ланка ланцюга: сповіщення співробітнику ланки (або всім адміністраторам), рівень +1, строк наступної ланки.</summary>
    private static async Task<bool> EscalateStepAsync(LisDbContext db, LabCriticalAlert a, List<LabCriticalEscalationStep> steps, DateTime now, List<StaffAlertMessage> pushes, CancellationToken ct)
    {
        var step = steps[a.EscalationLevel];
        var isLast = a.EscalationLevel == steps.Count - 1;
        var people = step.EmployeeId != null
            ? await db.Employees.AsNoTracking().Include(e => e.Person).Where(e => e.Id == step.EmployeeId && e.RecordState != RecordStates.Deleted).ToListAsync(ct)
            : await HeadsAsync(db, new LabSettings(), ct);
        var order = await db.Orders.AsNoTracking().Where(o => o.Id == a.OrderId).Select(o => new { o.OrderNumber }).FirstOrDefaultAsync(ct);
        var text = $"Ескалація ({step.Title}): критичний результат у направленні №{order?.OrderNumber} без зафіксованого дзвінка лікарю понад {step.AfterMinutes} хв. Перевірте повідомлення лікаря.";
        var to = new List<string>();
        foreach (var h in people)
        {
            var channels = await NotifyQueue.StaffChannelsAsync(db, h, ct);
            foreach (var ch in channels)
                await NotifyQueue.EnqueueStaffAsync(db, isLast ? NotifyRecipients.Head : NotifyRecipients.Staff, h.Id, a.PatientId, a.OrderId, ch, NotifyTemplates.CriticalEscalation, text,
                    ScreenLink(a.ResultId), $"crit:{a.ResultId}:esc{step.StepNo}:{h.Id}:{ch}", now);
            if (channels.Count > 0) to.Add(h.Id);
        }
        pushes.Add(new StaffAlertMessage(StaffAlertKinds.Escalation, a.Id, a.OrderId, order?.OrderNumber, a.ResultId, a.TestCode,
            $"Ескалація ({step.Title}): критичне значення {await TestTitleAsync(db, a.OrderTestId, a.TestCode, ct)}, замовлення №{order?.OrderNumber}, дзвінок лікарю не зафіксовано понад {step.AfterMinutes} хв.", people.Select(p => p.Id).ToList()));
        a.EscalationLevel++;
        a.Status = CriticalAlertStatuses.Escalated; a.EscalatedAt = now; a.ModifiedOn = now;
        if (!isLast) a.EscalateAt = a.DetectedAt.AddMinutes(steps[a.EscalationLevel].AfterMinutes);
        var all = (a.EscalatedToIds ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Concat(to).Distinct().ToList();
        a.EscalatedToIds = all.Count == 0 ? null : string.Join(",", all);
        if (to.Count == 0) a.Note = $"Ланка «{step.Title}»: немає співробітника з контактами — ескалацію зафіксовано лише в журналі";
        Audit(db, "CRITICAL_ESCALATE", a, now, $"Ланка {step.StepNo} «{step.Title}» (через {step.AfterMinutes} хв): " +
            (to.Count == 0 ? "немає контактів" : string.Join(", ", people.Where(h => to.Contains(h.Id)).Select(h => h.Caption))));
        return true;
    }

    /// <summary>
    /// Черговий лікар лабораторного підрозділу, де виконано дослідження (підрозділ приладу, інакше секції проби), за графіком lab_duty_shift.
    /// Порожньо — підрозділ невідомий або в ньому зараз ніхто не чергує.
    /// </summary>
    internal static async Task<List<string>> LabOnDutyAsync(LisDbContext db, string orderTestId, DateTime now, CancellationToken ct)
    {
        var t = await db.OrderTests.AsNoTracking().Where(x => x.Id == orderTestId)
            .Select(x => new { Analyzer = x.AssignedAnalyzer != null ? x.AssignedAnalyzer.DepartmentId : null, Section = x.Sample != null && x.Sample.LabSection != null ? x.Sample.LabSection.DepartmentId : null })
            .FirstOrDefaultAsync(ct);
        var labDept = t?.Analyzer ?? t?.Section;
        if (string.IsNullOrEmpty(labDept)) return new List<string>();
        return await db.DutyShifts.AsNoTracking()
            .Where(s => s.DepartmentId == labDept && s.RecordState != RecordStates.Deleted && s.StartsAt <= now && s.EndsAt > now && s.Employee!.RecordState != RecordStates.Deleted)
            .Select(s => s.EmployeeId).Distinct().ToListAsync(ct);
    }

    internal static async Task<List<OrgEmployee>> HeadsAsync(LisDbContext db, LabSettings s, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(s.CriticalEscalationEmployeeId))
        {
            var head = await db.Employees.AsNoTracking().Include(e => e.Person).FirstOrDefaultAsync(e => e.Id == s.CriticalEscalationEmployeeId && e.RecordState != RecordStates.Deleted, ct);
            if (head != null) return new List<OrgEmployee> { head };
        }
        return await db.Employees.AsNoTracking().Include(e => e.Person).Include(e => e.LabSettings)
            .Where(e => e.RecordState != RecordStates.Deleted && e.LabSettings != null && e.LabSettings.LabRoles.Contains(LabRoles.Admin) && e.LabSettings.IsActive)
            .OrderBy(e => e.Caption).ToListAsync(ct);
    }

    private static void Audit(LisDbContext db, string action, LabCriticalAlert a, DateTime now, string? comment) =>
        db.AuditLog.Add(new LabAuditLog
        {
            UserId = MedLinkEnums.EmptyGuid, UserName = "Система (критичні результати)", Action = action, Entity = "lab_critical_alert", EntityId = a.Id,
            AfterJson = System.Text.Json.JsonSerializer.Serialize(new { a.ResultId, a.OrderId, a.TestCode, a.Status, a.DoctorEmployeeId, a.DoctorChannels, a.EscalatedToIds }),
            At = now, Comment = comment
        });
}

public sealed class CriticalAlertWorker : BackgroundService
{
    private readonly CriticalAlertEngine _engine;
    private readonly IHostEnvironment _env;
    private readonly IConfiguration _config;
    private readonly ILogger<CriticalAlertWorker> _log;

    public CriticalAlertWorker(CriticalAlertEngine engine, IHostEnvironment env, IConfiguration config, ILogger<CriticalAlertWorker> log)
    { _engine = engine; _env = env; _config = config; _log = log; }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!(_config.GetValue<bool?>("Notify:WorkerEnabled") ?? !_env.IsEnvironment("Testing"))) return;
        try { await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken); } catch (OperationCanceledException) { return; }
        var interval = TimeSpan.FromSeconds(Math.Max(10, _config.GetValue<int?>("Lab:CriticalAlertIntervalSeconds") ?? 60));
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await _engine.RunAsync(stoppingToken); }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { _log.LogError(ex, "Помилка проходу сповіщень про критичні результати"); }
            try
            {
                // новий критичний результат (CriticalAlertSignal) запускає прохід одразу; мінімальна пауза — 3 с
                await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
                await CriticalAlertSignal.WaitAsync(interval, stoppingToken);
            }
            catch (OperationCanceledException) { break; }
        }
    }
}

public sealed class CriticalAlertService
{
    private readonly LisDbContext _db;
    private readonly CriticalAlertEngine _engine;
    public CriticalAlertService(LisDbContext db, CriticalAlertEngine engine) { _db = db; _engine = engine; }

    public async Task<object> ListAsync(string? status, DateTime? from, DateTime? to)
    {
        var q = _db.CriticalAlerts.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status))
        {
            var st = status.ToUpperInvariant().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            q = q.Where(a => st.Contains(a.Status));
        }
        if (from != null) q = q.Where(a => a.DetectedAt >= from);
        if (to != null) q = q.Where(a => a.DetectedAt < to.Value.Date.AddDays(1));
        var rows = await q.OrderByDescending(a => a.DetectedAt).Take(500).ToListAsync();
        var settings = await _db.Settings.AsNoTracking().FirstOrDefaultAsync() ?? new LabSettings();
        var now = _engine.Now;
        var empIds = rows.SelectMany(r => (r.EscalatedToIds ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)).Distinct().ToList();
        var names = await _db.Employees.AsNoTracking().Where(e => empIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Caption ?? "");
        var orderIds = rows.Select(r => r.OrderId).Distinct().ToList();
        var numbers = await _db.Orders.AsNoTracking().Where(o => orderIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.OrderNumber);
        var sent = await DoctorSentAsync(orderIds);
        return new
        {
            enabled = settings.CriticalNotifyEnabled, escalationMinutes = settings.CriticalEscalationMinutes, now,
            items = rows.Select(a => new
            {
                a.Id, a.ResultId, a.OrderTestId, a.OrderId, orderNumber = numbers.GetValueOrDefault(a.OrderId), a.PatientId, a.TestCode, a.Flag,
                a.Status, statusLabel = CriticalAlertStatuses.Label(a.Status), a.DetectedAt, a.DoctorEmployeeId, a.DoctorName, a.DoctorNotifiedAt, a.DoctorChannels,
                a.EscalateAt, a.EscalatedAt, a.EscalationLevel, escalatedTo = (a.EscalatedToIds ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(id => names.GetValueOrDefault(id) ?? id).ToList(),
                a.AcknowledgedAt, a.PanicCallId, a.Note,
                minutesToEscalation = a.Status == CriticalAlertStatuses.Open ? (int?)Math.Floor((a.EscalateAt - now).TotalMinutes) : null,
                minutesToAck = a.AcknowledgedAt != null ? (int?)Math.Max(0, (int)(a.AcknowledgedAt.Value - a.DetectedAt).TotalMinutes) : null,
                a.ResultAt, doctorSentAt = sent.GetValueOrDefault(a.ResultId), minutesToNotify = MinutesToNotify(a, sent),
                a.AckSource, a.AckByName
            })
        };
    }

    /// <summary>Перший фактично надісланий (SENT) лист / SMS / повідомлення лікарю за кожним критичним результатом.</summary>
    private async Task<Dictionary<string, DateTime>> DoctorSentAsync(List<string> orderIds)
    {
        var rows = await _db.Notifications.AsNoTracking()
            .Where(n => n.OrderId != null && orderIds.Contains(n.OrderId) && n.RecipientType == NotifyRecipients.Doctor && n.SentAt != null && n.IdempotencyKey.StartsWith("crit:"))
            .Select(n => new { n.IdempotencyKey, n.SentAt }).ToListAsync();
        return rows.Select(n => (Key: n.IdempotencyKey.Split(':') is { Length: >= 3 } p ? p[1] : "", n.SentAt))
            .Where(x => x.Key.Length > 0).GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.Min(x => x.SentAt!.Value));
    }

    /// <summary>Хвилини від результату до першого надісланого повідомлення лікарю (null — ще не надіслано).</summary>
    private static int? MinutesToNotify(LabCriticalAlert a, Dictionary<string, DateTime> sent) =>
        sent.TryGetValue(a.ResultId, out var at) ? Math.Max(0, (int)Math.Round((at - (a.ResultAt ?? a.DetectedAt)).TotalMinutes)) : null;

    public async Task<CriticalAlertRunResult> RunNowAsync() => await _engine.RunAsync(default, _db.CurrentTenantId);

    /// <summary>
    /// Звіт «результат → повідомлено» (FR-GAP-020, FR-RPT-009): кількість критичних, медіана і P90 хвилин до зафіксованого дзвінка,
    /// частка вчасних (до першої ланки ескалації), ескалації за ланками, незакриті.
    /// </summary>
    public async Task<object> ReportAsync(DateTime? from, DateTime? to)
    {
        var f = from ?? _engine.Now.Date.AddDays(-30);
        var t = (to ?? _engine.Now.Date).Date.AddDays(1);
        var rows = await _db.CriticalAlerts.AsNoTracking().Where(a => a.DetectedAt >= f && a.DetectedAt < t).ToListAsync();
        var settings = await _db.Settings.AsNoTracking().FirstOrDefaultAsync() ?? new LabSettings();
        var steps = await _db.CriticalEscalationSteps.AsNoTracking().Where(s => s.IsActive && s.RecordState != RecordStates.Deleted).OrderBy(s => s.AfterMinutes).ToListAsync();
        var targetMin = steps.Count > 0 ? steps[0].AfterMinutes : settings.CriticalEscalationMinutes;
        var ack = rows.Where(a => a.AcknowledgedAt != null).Select(a => Math.Max(0, (a.AcknowledgedAt!.Value - a.DetectedAt).TotalMinutes)).ToList();
        var sent = await DoctorSentAsync(rows.Select(a => a.OrderId).Distinct().ToList());
        var toNotify = rows.Select(a => MinutesToNotify(a, sent)).Where(m => m != null).Select(m => (double)m!.Value).ToList();
        static double? Round(double? v) => v == null ? null : Math.Round(v.Value, 1);
        return new
        {
            from = f, to = t.AddDays(-1), total = rows.Count, acknowledged = ack.Count, targetMinutes = targetMin,
            medianMinutesToAck = Round(TatCalculator.Median(ack)), p90MinutesToAck = Round(TatCalculator.P90(ack)),
            withinTargetPct = ack.Count == 0 ? (double?)null : Math.Round(ack.Count(m => m <= targetMin) * 100.0 / ack.Count, 1),
            notified = toNotify.Count, medianMinutesToNotify = Round(TatCalculator.Median(toNotify)), p90MinutesToNotify = Round(TatCalculator.P90(toNotify)),
            ackBySource = rows.Where(a => a.AckSource != null).GroupBy(a => a.AckSource!).ToDictionary(g => g.Key, g => g.Count()),
            escalated = rows.Count(a => a.EscalatedAt != null),
            byLevel = Enumerable.Range(1, Math.Max(1, steps.Count)).Select(level => new
            {
                level, title = steps.Count >= level ? steps[level - 1].Title : "Завідувач КДЛ", count = rows.Count(a => a.EscalationLevel >= level)
            }).ToList(),
            open = rows.Count(a => a.Status is CriticalAlertStatuses.Open or CriticalAlertStatuses.Escalated),
            byTest = rows.GroupBy(a => a.TestCode).Select(g => new
            {
                testCode = g.Key, total = g.Count(), escalated = g.Count(a => a.EscalatedAt != null),
                medianMinutesToAck = Round(TatCalculator.Median(g.Where(a => a.AcknowledgedAt != null).Select(a => Math.Max(0, (a.AcknowledgedAt!.Value - a.DetectedAt).TotalMinutes))))
            }).OrderByDescending(x => x.total).ToList()
        };
    }
}
