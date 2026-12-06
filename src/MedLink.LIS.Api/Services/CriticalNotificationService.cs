// Критичні значення (рішення 2 наради з ХОКЛ 04.12.2026): налаштування сповіщення, запис сповіщення будь-яким дозволеним способом,
// журнал критичних значень. Верифікація критичного не блокується (AFTER_WITHIN_N); пацієнт бачить значення лише після запису сповіщення.
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class CriticalNotificationService
{
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly ProgressiveReleaseService _release;

    public CriticalNotificationService(LisDbContext db, IAuditService audit, ICurrentEmployee current, ProgressiveReleaseService release)
    { _db = db; _audit = audit; _current = current; _release = release; }

    // ------------------------------------------------------------------ settings
    public static CriticalSettingsDto ToDto(LabSettings s) => new()
    {
        NotifyMode = CriticalNotifyModes.Normalize(s.CriticalNotifyMode), NotifyMinutes = s.CriticalEscalationMinutes, Methods = CriticalNoticeMethods.Parse(s.CriticalMethods),
        NotifyEnabled = s.CriticalNotifyEnabled, ReadbackRequired = s.CriticalReadbackRequired, PhoneRequired = s.CriticalPhoneRequired, RequireDoctorComment = s.CriticalRequireDoctorComment
    };

    public async Task<CriticalSettingsDto> GetSettingsAsync() => ToDto(await _db.LabSettingsAsync() ?? new LabSettings());

    public async Task<CriticalSettingsDto> UpdateSettingsAsync(CriticalSettingsDto req)
    {
        var mode = CriticalNotifyModes.All.FirstOrDefault(m => string.Equals(m, req.NotifyMode?.Trim(), StringComparison.OrdinalIgnoreCase))
                   ?? throw ValidationException.Field("notifyMode", "Режим сповіщення: BEFORE_VERIFY, AFTER_WITHIN_N або OPTIONAL");
        if (req.NotifyMinutes is < 5 or > 240) throw ValidationException.Field("notifyMinutes", "Строк запису сповіщення: від 5 до 240 хв");
        var methods = (req.Methods ?? new List<string>()).Select(CriticalNoticeMethods.Normalize).Where(m => m != null).Cast<string>().Distinct().ToList();
        if (methods.Count == 0) throw ValidationException.Field("methods", "Оберіть хоча б один спосіб сповіщення");
        var s = await _db.Settings.FirstOrDefaultAsync();
        if (s == null) { s = new LabSettings(); _db.Settings.Add(s); }
        var before = ToDto(s);
        var modeChanged = before.NotifyMode != mode;
        if (modeChanged && string.IsNullOrWhiteSpace(req.Reason)) throw ValidationException.Field("reason", "Вкажіть причину зміни режиму сповіщення");
        s.CriticalNotifyMode = mode;
        s.CriticalEscalationMinutes = req.NotifyMinutes;
        s.CriticalMethods = string.Join(",", CriticalNoticeMethods.All.Where(methods.Contains));
        s.CriticalNotifyEnabled = req.NotifyEnabled;
        s.CriticalReadbackRequired = req.ReadbackRequired;
        s.CriticalPhoneRequired = req.PhoneRequired;
        s.CriticalRequireDoctorComment = req.RequireDoctorComment;
        var after = ToDto(s);
        _audit.Log("CRITICAL_SETTINGS_CHANGED", "lab_settings", s.Id, before, after, req.Reason?.Trim());
        await _db.SaveChangesAsync();
        return after;
    }

    // ------------------------------------------------------------------ notice
    /// <summary>Запис сповіщення (одним записом можна закрити кілька критичних показників направлення).</summary>
    public async Task<object> RecordAsync(CriticalNoticeRequest req)
    {
        var ids = (req.ResultIds ?? new List<string>()).Concat(string.IsNullOrWhiteSpace(req.ResultId) ? Array.Empty<string>() : new[] { req.ResultId! })
            .Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();
        if (ids.Count == 0) throw ValidationException.Field("resultIds", "Оберіть критичний результат");
        var settings = await _db.LabSettingsAsync() ?? new LabSettings();
        var allowed = CriticalNoticeMethods.Parse(settings.CriticalMethods);
        var method = CriticalNoticeMethods.Normalize(req.Method) ?? throw ValidationException.Field("method", "Вкажіть спосіб сповіщення");
        if (!allowed.Contains(method))
            throw new LisException(422, "Спосіб не дозволено", "Цей спосіб сповіщення вимкнено в налаштуваннях лабораторії", new Dictionary<string, string[]> { ["method"] = new[] { "Спосіб не дозволено" } }) { Code = "METHOD_NOT_ALLOWED" };
        if (string.IsNullOrWhiteSpace(req.RecipientName)) throw ValidationException.Field("recipientName", "Вкажіть, кому повідомлено");
        var phone = req.Phone?.Trim() ?? "";
        if (method == CriticalNoticeMethods.Phone && settings.CriticalPhoneRequired && phone.Length == 0) throw ValidationException.Field("phone", "Вкажіть телефон");
        if (phone.Length > 0)
        {
            var digits = phone.Count(char.IsDigit);
            if (!System.Text.RegularExpressions.Regex.IsMatch(phone, @"^\+?[\d\s().\-]+$") || digits < 3 || digits > 15)
                throw ValidationException.Field("phone", "Вкажіть коректний телефон: цифри, +, пробіли, дужки, дефіс");
        }
        if (method == CriticalNoticeMethods.Phone && settings.CriticalReadbackRequired && !req.Readback)
            throw ValidationException.Field("readback", "Для телефону лікар має повторити значення (read-back)");
        var role = CriticalRecipientRoles.All.FirstOrDefault(r => string.Equals(r, req.RecipientRole?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? CriticalRecipientRoles.OrderingDoctor;

        var results = await _db.Results.Include(r => r.OrderTest).ThenInclude(t => t!.Order).ThenInclude(o => o!.Patient)
            .Where(r => ids.Contains(r.Id)).ToListAsync();
        if (results.Count != ids.Count) throw NotFoundException.For("Результат", string.Join(",", ids.Except(results.Select(r => r.Id))));
        var now = DateTime.UtcNow;
        var notifiedAt = (req.NotifiedAt?.ToUniversalTime()) ?? now;
        if (notifiedAt > now.AddMinutes(1)) throw ValidationException.Field("notifiedAt", "Час сповіщення не може бути в майбутньому");
        var alerts = await _db.CriticalAlerts.Where(a => ids.Contains(a.ResultId)).ToListAsync();
        var minutes = settings.CriticalEscalationMinutes;
        var calls = new List<LabPanicCall>();
        foreach (var r in results)
        {
            var alert = alerts.Where(a => a.ResultId == r.Id).OrderBy(a => a.DetectedAt).FirstOrDefault();
            var detectedAt = alert?.DetectedAt ?? r.EnteredAt;
            if (notifiedAt < detectedAt.AddMinutes(-1)) throw ValidationException.Field("notifiedAt", "Час сповіщення не може бути раніше за появу критичного значення");
            var late = notifiedAt > CriticalNoticePolicy.DueAt(detectedAt, minutes);
            var call = new LabPanicCall
            {
                ResultId = r.Id, OrderId = r.OrderTest!.OrderId, PatientName = r.OrderTest.Order?.Patient?.Caption ?? "",
                TestCode = r.OrderTest.TestCode, Value = (DtoMapper.FormatValue(r.NumericValue, r.StringValue, 2) + " " + r.Unit).Trim(),
                DoctorNotifiedName = req.RecipientName!.Trim(), Phone = phone, Department = req.Department, ReadbackConfirmed = method == CriticalNoticeMethods.Phone && req.Readback,
                NotifiedById = _current.EmployeeId, NotifiedAt = notifiedAt, Comments = req.Comment,
                Method = method, RecipientEmployeeId = req.RecipientEmployeeId, RecipientRole = role, RecordedAt = now, AlertId = alert?.Id, IsLate = late
            };
            if (call.Value.Length > 64) call.Value = call.Value[..64];
            _db.PanicCalls.Add(call);
            calls.Add(call);
            foreach (var a in alerts.Where(a => a.ResultId == r.Id && (a.Status == CriticalAlertStatuses.Open || a.Status == CriticalAlertStatuses.Escalated)))
            {
                a.Status = CriticalAlertStatuses.Acknowledged; a.AcknowledgedAt = notifiedAt; a.PanicCallId = call.Id; a.AckSource = CriticalAckSources.Call;
                a.AckById = _current.EmployeeId; a.NotifiedLate = late; a.ModifiedOn = now;
            }
            _audit.Log("CRITICAL_NOTICE_RECORDED", "lab_panic_call", call.Id, null,
                new { r.OrderTest.TestCode, method, recipient = call.DoctorNotifiedName, role, notifiedAt, readback = call.ReadbackConfirmed, isLate = late, alertId = alert?.Id });
            await MisLabEvents.EmitCriticalCalledAsync(_db, call);
        }
        await _db.SaveChangesAsync();

        // Кабінет пацієнта: верифіковане критичне значення відкривається після запису сповіщення (МІС отримав його ще при верифікації)
        var testIds = results.Select(r => r.OrderTestId).ToList();
        var waiting = await _db.OrderTests.Include(t => t.Result).Include(t => t.Test).Include(t => t.Order).ThenInclude(o => o!.Patient)
            .Where(t => testIds.Contains(t.Id) && t.ReleasedAt == null && (t.Status == OrderTestStatuses.Verified || t.Status == OrderTestStatuses.AutoVerified)).ToListAsync();
        foreach (var t in waiting) await _release.ReleaseVerifiedTestAsync(t, t.Order!, misAlreadySent: true);
        if (waiting.Count > 0) await _db.SaveChangesAsync();
        CriticalAlertSignal.Raise();
        return new
        {
            notices = calls.Select(c => new { c.Id, c.ResultId, c.Method, recipientName = c.DoctorNotifiedName, c.RecipientRole, c.NotifiedAt, c.RecordedAt, c.IsLate, c.ReadbackConfirmed }),
            alerts = alerts.Select(a => new { a.Id, a.ResultId, a.Status, a.NotifiedLate })
        };
    }

    // ------------------------------------------------------------------ journal
    public sealed record JournalRow(string ResultId, string? AlertId, DateTime? ResultAt, string PatientName, string? Department, string TestName, string Value, string? Unit,
        string? CriticalLimit, string? VerifiedBy, string? RecipientName, string? Method, DateTime? NotifiedAt, int? MinutesToNotify, bool Readback, string? NotifiedBy,
        bool Late, bool Escalated, string? AckByName);

    public async Task<(List<JournalRow> Rows, object Summary)> JournalAsync(DateTime? from, DateTime? to, string? testCode, bool lateOnly)
    {
        var start = from ?? new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var end = (to ?? DateTime.UtcNow.Date).Date.AddDays(1);
        var settings = await _db.LabSettingsAsync() ?? new LabSettings();
        var q = _db.Results.AsNoTracking().Where(r => (r.Flag == ResultFlags.CritHigh || r.Flag == ResultFlags.CritLow) && r.EnteredAt >= start && r.EnteredAt < end
                                                       && r.OrderTest!.Status != OrderTestStatuses.Rejected);
        if (!string.IsNullOrWhiteSpace(testCode)) { var c = testCode.Trim(); q = q.Where(r => r.OrderTest!.TestCode == c || r.OrderTest.TestName.Contains(c)); }
        var raw = await q.OrderByDescending(r => r.EnteredAt).Take(2000).Select(r => new
        {
            r.Id, r.EnteredAt, r.NumericValue, r.StringValue, r.Unit, r.Flag, r.CritLow, r.CritHigh, r.VerifiedById,
            Patient = r.OrderTest!.Order!.Patient!.Caption, r.OrderTest.Order.RequestingDepartmentName, r.OrderTest.TestName, r.OrderTest.TestCode
        }).ToListAsync();
        var ids = raw.Select(r => r.Id).ToList();
        var calls = await _db.PanicCalls.AsNoTracking().Where(p => ids.Contains(p.ResultId) && p.RecordState != RecordStates.Deleted).ToListAsync();
        var alerts = await _db.CriticalAlerts.AsNoTracking().Where(a => ids.Contains(a.ResultId)).ToListAsync();
        var people = calls.Select(c => c.NotifiedById).Concat(raw.Select(r => r.VerifiedById)).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
        var names = await _db.Employees.AsNoTracking().Where(e => people.Contains(e.Id)).Select(e => new { e.Id, e.Caption }).ToDictionaryAsync(e => e.Id, e => e.Caption);
        var now = DateTime.UtcNow;
        var rows = new List<JournalRow>();
        foreach (var r in raw)
        {
            var call = calls.Where(c => c.ResultId == r.Id).OrderBy(c => c.NotifiedAt).FirstOrDefault();
            var alert = alerts.Where(a => a.ResultId == r.Id).OrderBy(a => a.DetectedAt).FirstOrDefault();
            var detected = alert?.DetectedAt ?? r.EnteredAt;
            var late = call != null ? call.IsLate || call.NotifiedAt > CriticalNoticePolicy.DueAt(detected, settings.CriticalEscalationMinutes)
                : now > CriticalNoticePolicy.DueAt(detected, settings.CriticalEscalationMinutes);
            if (lateOnly && !late) continue;
            var limit = r.Flag == ResultFlags.CritLow ? (r.CritLow.HasValue ? "< " + DtoMapper.FormatValue(r.CritLow, null, 2) : null) : (r.CritHigh.HasValue ? "> " + DtoMapper.FormatValue(r.CritHigh, null, 2) : null);
            rows.Add(new JournalRow(r.Id, alert?.Id, r.EnteredAt, r.Patient ?? "", r.RequestingDepartmentName, string.IsNullOrWhiteSpace(r.TestName) ? r.TestCode : r.TestName,
                DtoMapper.FormatValue(r.NumericValue, r.StringValue, 2), r.Unit, limit, r.VerifiedById != null && names.TryGetValue(r.VerifiedById, out var vb) ? vb : null,
                call?.DoctorNotifiedName, call == null ? null : call.Method ?? CriticalNoticeMethods.Phone, call?.NotifiedAt,
                call == null ? null : Math.Max(0, (int)Math.Round((call.NotifiedAt - r.EnteredAt).TotalMinutes)),
                call?.ReadbackConfirmed ?? false, call != null && names.TryGetValue(call.NotifiedById, out var nb) ? nb : null, late, (alert?.EscalationLevel ?? 0) > 0 || alert?.EscalatedAt != null, alert?.AckByName));
        }
        var notified = rows.Where(r => r.MinutesToNotify.HasValue).Select(r => r.MinutesToNotify!.Value).OrderBy(x => x).ToList();
        var onTime = rows.Count(r => r.NotifiedAt != null && !r.Late);
        var summary = new
        {
            total = rows.Count, notified = notified.Count, onTime, onTimePercent = rows.Count == 0 ? 0 : (int)Math.Round(100.0 * onTime / rows.Count),
            medianMinutes = notified.Count == 0 ? (int?)null : notified[notified.Count / 2], escalated = rows.Count(r => r.Escalated), late = rows.Count(r => r.Late)
        };
        return (rows, summary);
    }

    public static readonly string[] JournalHeaders =
    {
        "Дата й час результату", "Пацієнт", "Відділення", "Показник", "Значення", "Одиниці", "Критична межа", "Верифікував", "Кому повідомлено", "Спосіб",
        "Час сповіщення", "Хв від результату", "Read-back", "Хто повідомив", "Із запізненням", "Ескалація"
    };

    public static string MethodLabel(string? m) => m switch
    {
        CriticalNoticeMethods.Phone => "Телефон", CriticalNoticeMethods.InPerson => "Особисто", CriticalNoticeMethods.Mis => "МІС", CriticalNoticeMethods.Lis => "У ЛІС",
        CriticalNoticeMethods.Sms => "SMS", CriticalNoticeMethods.Messenger => "Telegram / Viber", CriticalNoticeMethods.Other => "Інше", _ => m ?? ""
    };

    public static byte[] JournalXlsx(IEnumerable<JournalRow> rows) => DictionaryToolsService.Xlsx("Критичні значення", JournalHeaders, rows.Select(r => (IReadOnlyList<object?>)new object?[]
    {
        r.ResultAt?.ToLocalTime().ToString("dd.MM.yyyy HH:mm"), r.PatientName, r.Department, r.TestName, r.Value, r.Unit, r.CriticalLimit, r.VerifiedBy, r.RecipientName, MethodLabel(r.Method),
        r.NotifiedAt?.ToLocalTime().ToString("dd.MM.yyyy HH:mm"), r.MinutesToNotify, r.Method == CriticalNoticeMethods.Phone ? (r.Readback ? "так" : "ні") : "", r.NotifiedBy,
        r.Late ? "так" : "", r.Escalated ? "так" : ""
    }));
}
