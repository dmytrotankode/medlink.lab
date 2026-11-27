// Видача кодованого результату за кодом і одноразовим PIN (FR-GAP-004.5) і журнал доступу до результатів (FR-GAP-005, FR-GAP-004.6).
//   • PIN (6 цифр) генерується при реєстрації анонімного замовлення, показується один раз; у БД — SHA-256(id замовлення + PIN).
//   • Видача: код A-{рр}-{00000} + PIN → бланк зі значеннями; PIN після видачі недійсний; кожна спроба — у журналі доступу (ISSUE / ISSUE_DENIED / ISSUE_LOCKED).
//   • 5 невдалих спроб блокують видачу до втручання лікаря-лаборанта (новий PIN — POST /orders/{id}/anonymous-pin/reset, право ConfidentialResultsRead).
//   • Журнал доступу: хто, коли, з якого IP переглянув / надрукував / експортував / видав; фільтри й експорт XLSX/PDF для перевірок.
using System.Security.Cryptography;
using System.Text;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class PinIssueRequest
{
    public string Code { get; set; } = "";
    public string Pin { get; set; } = "";
}

public sealed class ConfidentialIssueService
{
    public const int MaxPinFailures = 5;
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly IRolePolicy _policy;
    private readonly ReportService _reports;
    private readonly ICurrentEmployee _current;

    public ConfidentialIssueService(LisDbContext db, IAuditService audit, IRolePolicy policy, ReportService reports, ICurrentEmployee current)
    { _db = db; _audit = audit; _policy = policy; _reports = reports; _current = current; }

    public static string PinHash(string orderId, string pin) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{orderId}:{pin.Trim()}"))).ToLowerInvariant();

    /// <summary>Видача за кодом і PIN. Повертає HTML бланка зі значеннями; невірний PIN — 409 PIN_INVALID (лічильник), 5-та невдала спроба — блокування.</summary>
    public sealed record PinFailure(string Code, string Message);

    /// <summary>Невдала спроба не кидає виняток: запит іде в транзакції, яку виняток відкотив би разом із лічильником спроб; контролер повертає 409 сам.</summary>
    public async Task<(string Html, string OrderId, string OrderNumber, PinFailure? Failure)> IssueAsync(PinIssueRequest req, string? host)
    {
        var code = (req.Code ?? "").Trim().ToUpperInvariant();
        if (code.Length == 0) throw ValidationException.Field("code", "Вкажіть код пацієнта");
        if (string.IsNullOrWhiteSpace(req.Pin)) throw ValidationException.Field("pin", "Вкажіть PIN");
        // код може мати кілька замовлень (перезабір успадковує код); PIN — свій у кожного; беремо незакриті видачею, від найновішого
        var candidates = await _db.Orders.Where(o => o.IsAnonymous && o.AnonymousCode == code && o.AnonymousPinHash != null).OrderByDescending(o => o.OrderDatetime).ToListAsync();
        if (candidates.Count == 0) throw new NotFoundException($"Кодоване замовлення з кодом {code} не знайдено");
        var match = candidates.FirstOrDefault(o => o.AnonymousPinHash == PinHash(o.Id, req.Pin));
        var target = match ?? candidates[0];
        if (target.AnonymousPinLockedAt != null)
        {
            await _audit.LogAccessAsync(ResultAccessActions.IssueLocked, "issue", target.Id, null, true, "Спроба видачі заблокованого результату");
            return ("", target.Id, target.OrderNumber, new PinFailure("PIN_LOCKED", $"Видачу результату за кодом {code} заблоковано після {MaxPinFailures} невдалих спроб. Зверніться до лікаря-лаборанта."));
        }
        if (match == null)
        {
            target.AnonymousPinFailures++;
            var locked = target.AnonymousPinFailures >= MaxPinFailures;
            if (locked) target.AnonymousPinLockedAt = DateTime.UtcNow;
            await _audit.LogAccessAsync(locked ? ResultAccessActions.IssueLocked : ResultAccessActions.IssueDenied, "issue", target.Id, null, true, $"Невірний PIN, спроба {target.AnonymousPinFailures} з {MaxPinFailures}");
            _audit.Log("ANONYMOUS_PIN_FAILED", "lab_order", target.Id, null, new { code, failures = target.AnonymousPinFailures, locked });
            await _db.SaveChangesAsync();
            return ("", target.Id, target.OrderNumber, new PinFailure(locked ? "PIN_LOCKED" : "PIN_INVALID", locked
                ? $"Невірний PIN. Видачу заблоковано після {MaxPinFailures} невдалих спроб — зверніться до лікаря-лаборанта."
                : $"Невірний PIN. Залишилось спроб: {MaxPinFailures - target.AnonymousPinFailures}."));
        }
        if (match.AnonymousIssuedAt != null)
            throw new ConflictException($"Результат за кодом {code} уже видано {match.AnonymousIssuedAt:dd.MM.yyyy HH:mm}; PIN одноразовий. Повторна видача — після нового PIN від лікаря-лаборанта.") { Code = "PIN_ALREADY_USED" };
        if (match.Status != OrderStatuses.Released)
            throw new ConflictException("Результати ще не готові до видачі") { Code = "NOT_READY" };
        var html = await _reports.IssuedByPinHtmlAsync(match.Id, host);
        match.AnonymousIssuedAt = DateTime.UtcNow;
        match.AnonymousPinFailures = 0;
        var codes = await _db.OrderTests.AsNoTracking().Where(t => t.OrderId == match.Id && t.Result != null).Select(t => t.TestCode).ToListAsync();
        await _audit.LogAccessAsync(ResultAccessActions.Issue, "issue", match.Id, codes, true, "Видано за кодом і PIN");
        _audit.Log("ANONYMOUS_ISSUED", "lab_order", match.Id, null, new { code, issuedAt = match.AnonymousIssuedAt, by = _current.EmployeeId });
        await _db.SaveChangesAsync();
        return (html, match.Id, match.OrderNumber, null);
    }

    /// <summary>Розблокування / новий PIN (лікар-лаборант з правом ConfidentialResultsRead): лічильник скидається, старий PIN недійсний.</summary>
    public async Task<object> ResetPinAsync(string orderId, string? reason)
    {
        _policy.Require(nameof(ApplicationOperations.ConfidentialResultsRead));
        var o = await _db.Orders.FirstOrDefaultAsync(x => x.Id == orderId || x.OrderNumber == orderId) ?? throw NotFoundException.For("Замовлення", orderId);
        if (!o.IsAnonymous) throw new ConflictException("PIN видачі є лише в анонімного (кодованого) замовлення");
        var pin = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var before = new { o.AnonymousPinFailures, o.AnonymousPinLockedAt, o.AnonymousIssuedAt };
        o.AnonymousPinHash = PinHash(o.Id, pin); o.AnonymousPinFailures = 0; o.AnonymousPinLockedAt = null; o.AnonymousIssuedAt = null;
        await _audit.LogAccessAsync(ResultAccessActions.Unlock, "issue", o.Id, null, true, reason ?? "Новий PIN видачі");
        _audit.Log("ANONYMOUS_PIN_RESET", "lab_order", o.Id, before, new { o.AnonymousCode }, reason);
        await _db.SaveChangesAsync();
        return new { orderId = o.Id, o.OrderNumber, anonymousCode = o.AnonymousCode, pin };
    }

    // ------------------------------------------------------------------ журнал доступу (FR-GAP-005, 004.6)

    public sealed class AccessFilter
    {
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public string? OrderId { get; set; }
        public string? PatientId { get; set; }
        public string? EmployeeId { get; set; }
        /// <summary>Коди дій через кому: VIEW, PRINT, EXPORT, ISSUE, ISSUE_DENIED…</summary>
        public string? Action { get; set; }
        public bool ConfidentialOnly { get; set; }
    }

    public async Task<ReportTable> AccessReportAsync(AccessFilter f)
    {
        _policy.Require(nameof(ApplicationOperations.ResultAccessLogRead));
        var from = f.From ?? DateTime.UtcNow.Date.AddDays(-30);
        var to = f.To.HasValue ? (f.To.Value.TimeOfDay == TimeSpan.Zero ? f.To.Value.Date.AddDays(1) : f.To.Value) : DateTime.UtcNow.AddMinutes(1);
        var q = _db.ResultAccessLog.AsNoTracking().Where(a => a.At >= from && a.At < to);
        if (!string.IsNullOrWhiteSpace(f.OrderId)) { var id = f.OrderId.Trim(); q = q.Where(a => a.OrderId == id || a.OrderNumber == id); }
        if (!string.IsNullOrWhiteSpace(f.PatientId)) q = q.Where(a => a.PatientId == f.PatientId);
        if (!string.IsNullOrWhiteSpace(f.EmployeeId)) q = q.Where(a => a.EmployeeId == f.EmployeeId);
        if (!string.IsNullOrWhiteSpace(f.Action))
        {
            var acts = f.Action.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => x.ToUpperInvariant()).ToList();
            q = q.Where(a => acts.Contains(a.Action));
        }
        if (f.ConfidentialOnly) q = q.Where(a => a.IsConfidential);
        var rows = await q.OrderByDescending(a => a.At).Take(5000).ToListAsync();
        var patientIds = rows.Where(r => r.PatientId != null && r.AnonymousCode == null).Select(r => r.PatientId!).Distinct().ToList();
        var patients = await _db.Patients.AsNoTracking().Where(p => patientIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Caption ?? "");
        var zone = LabClock.Zone(await _db.Tenants.AsNoTracking().Where(t => t.Id == _db.CurrentTenantId).Select(t => t.TimeZone).FirstOrDefaultAsync());
        return new ReportTable
        {
            Type = f.ConfidentialOnly ? "confidential-access" : "result-access",
            Title = (f.ConfidentialOnly ? "Доступ до конфіденційних результатів" : "Журнал доступу до результатів") + $" · {from:dd.MM.yyyy}–{to.AddTicks(-1):dd.MM.yyyy}",
            Columns = new()
            {
                new("at", "Дата й час"), new("employee", "Співробітник"), new("action", "Дія"), new("channel", "Канал"), new("order", "Замовлення"),
                new("patient", "Пацієнт"), new("tests", "Показники"), new("confidential", "Конфіденційне"), new("ip", "IP"), new("comment", "Примітка")
            },
            Rows = rows.Select(r => new Dictionary<string, object?>
            {
                ["at"] = r.At.ToLab(zone).ToString("dd.MM.yyyy HH:mm:ss"), ["employee"] = r.EmployeeName ?? r.EmployeeId ?? "—", ["action"] = ResultAccessActions.Label(r.Action), ["actionCode"] = r.Action,
                ["channel"] = r.Channel, ["order"] = r.OrderNumber, ["orderId"] = r.OrderId,
                // анонімний пацієнт — лише кодом (навіть у журналі для перевірок)
                ["patient"] = r.AnonymousCode != null ? $"Анонімно {r.AnonymousCode}" : r.PatientId != null ? patients.GetValueOrDefault(r.PatientId, r.PatientId) : null,
                ["tests"] = r.TestCodes, ["confidential"] = r.IsConfidential ? "так" : "", ["ip"] = r.Ip, ["comment"] = r.Comment
            }).ToList(),
            Note = $"Записів: {rows.Count}{(rows.Count == 5000 ? " (показано перші 5000 — звузьте період)" : "")}. Журнал не редагується; формування звіту теж фіксується."
        };
    }

    public async Task LogAccessReportRunAsync(AccessFilter f, string format, int rows)
    {
        _db.ReportRuns.Add(new LabReportRun { ReportType = f.ConfidentialOnly ? "confidential-access" : "result-access", ParamsJson = System.Text.Json.JsonSerializer.Serialize(f), RunBy = _current.EmployeeId, Format = format, Rows = rows });
        if (format != "json") await _audit.LogAccessAsync(ResultAccessActions.Export, "access-log", null, null, f.ConfidentialOnly, $"Експорт журналу доступу ({format})");
        await _db.SaveChangesAsync();
    }
}
