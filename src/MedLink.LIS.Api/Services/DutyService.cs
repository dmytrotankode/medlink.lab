// Чергування лікарів відділень і дзвінок черговому (FR-GAP-020): хто черговий у відділенні зараз, швидкий дзвінок із ЛІС
// (tel: на пристрої або набір через АТС), журнал початку дзвінків.
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Integrations;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class DutyShiftRequest
{
    public string DepartmentId { get; set; } = "";
    public string EmployeeId { get; set; } = "";
    public DateTime StartsAt { get; set; }
    public DateTime EndsAt { get; set; }
    public string? Shift { get; set; }
    public string? Note { get; set; }
}

public sealed class DialRequest
{
    public string? ResultId { get; set; }
    public string? OrderId { get; set; }
    public string? EmployeeId { get; set; }
    public string? Name { get; set; }
    public string Phone { get; set; } = "";
    /// <summary>TEL (за замовчуванням) | PBX</summary>
    public string? Method { get; set; }
}

public sealed class DutyService
{
    private readonly LisDbContext _db;
    private readonly ICurrentEmployee _current;
    private readonly IAuditService _audit;
    private readonly ExternalIntegrationsOptions _ext;
    private readonly IHttpClientFactory _http;
    private readonly TimeProvider _time;

    public DutyService(LisDbContext db, ICurrentEmployee current, IAuditService audit, ExternalIntegrationsOptions ext, IHttpClientFactory http, TimeProvider time)
    { _db = db; _current = current; _audit = audit; _ext = ext; _http = http; _time = time; }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    private static object Person(OrgEmployee e, LabDutyShift? s, bool scheduled) => new
    {
        employeeId = e.Id, fullName = e.Caption, phone = e.Person?.Phone, position = e.LabSettings?.PositionName, departmentId = e.DepartmentId,
        shift = s?.Shift, startsAt = s?.StartsAt, endsAt = s?.EndsAt, scheduled
    };

    /// <summary>Черговий лікар відділення: зміна, що містить «зараз»; якщо графіка немає — лікар відділення (scheduled=false).</summary>
    public async Task<object> CurrentAsync(string? departmentId, string? orderId, string? resultId)
    {
        if (string.IsNullOrEmpty(orderId) && !string.IsNullOrEmpty(resultId))
            orderId = await _db.Results.AsNoTracking().Where(r => r.Id == resultId).Select(r => r.OrderTest!.OrderId).FirstOrDefaultAsync();
        if (string.IsNullOrEmpty(departmentId) && !string.IsNullOrEmpty(orderId))
            departmentId = await _db.Orders.AsNoTracking().Where(o => o.Id == orderId).Select(o => o.DepartmentId).FirstOrDefaultAsync();
        if (string.IsNullOrEmpty(departmentId)) return new { orderId, departmentId = (string?)null, departmentName = (string?)null, onDuty = (object?)null, doctors = new List<object>() };
        var deptName = await _db.Divisions.AsNoTracking().Where(d => d.Id == departmentId).Select(d => d.Name).FirstOrDefaultAsync();
        var now = Now;
        var shift = await _db.DutyShifts.AsNoTracking().Include(s => s.Employee!.Person).Include(s => s.Employee!.LabSettings)
            .Where(s => s.DepartmentId == departmentId && s.RecordState != RecordStates.Deleted && s.StartsAt <= now && s.EndsAt > now)
            .OrderBy(s => s.StartsAt).FirstOrDefaultAsync();
        var doctors = await DoctorsAsync(departmentId);
        object? onDuty = shift?.Employee != null ? Person(shift.Employee, shift, true)
            : doctors.FirstOrDefault() is { } first ? Person(first, null, false) : null;
        return new { orderId, departmentId, departmentName = deptName, onDuty, doctors = doctors.Select(d => Person(d, null, false)).ToList() };
    }

    /// <summary>Id чергового лікаря відділення на момент now (зміна з графіка; без графіка — перший лікар відділення).</summary>
    public static async Task<string?> OnDutyEmployeeIdAsync(LisDbContext db, string? departmentId, DateTime now)
    {
        if (string.IsNullOrEmpty(departmentId)) return null;
        var id = await db.DutyShifts.AsNoTracking().Where(s => s.DepartmentId == departmentId && s.RecordState != RecordStates.Deleted && s.StartsAt <= now && s.EndsAt > now)
            .OrderBy(s => s.StartsAt).Select(s => s.EmployeeId).FirstOrDefaultAsync();
        if (id != null) return id;
        return await db.Employees.AsNoTracking().Where(e => e.DepartmentId == departmentId && e.RecordState != RecordStates.Deleted && e.LabSettings != null && e.LabSettings.IsDoctor && e.LabSettings.IsActive)
            .OrderBy(e => e.Caption).Select(e => e.Id).FirstOrDefaultAsync();
    }

    private async Task<List<OrgEmployee>> DoctorsAsync(string departmentId) =>
        await _db.Employees.AsNoTracking().Include(e => e.Person).Include(e => e.LabSettings)
            .Where(e => e.DepartmentId == departmentId && e.RecordState != RecordStates.Deleted && e.LabSettings != null && e.LabSettings.IsDoctor && e.LabSettings.IsActive)
            .OrderBy(e => e.Caption).ToListAsync();

    public async Task<object> ShiftsAsync(string? departmentId, DateTime? from, DateTime? to)
    {
        var f = from ?? Now.Date;
        var t = to ?? f.AddDays(7);
        var q = _db.DutyShifts.AsNoTracking().Include(s => s.Employee!.Person).Where(s => s.RecordState != RecordStates.Deleted && s.EndsAt > f && s.StartsAt < t);
        if (!string.IsNullOrEmpty(departmentId)) q = q.Where(s => s.DepartmentId == departmentId);
        var rows = await q.OrderBy(s => s.StartsAt).Take(1000).ToListAsync();
        var deptIds = rows.Select(r => r.DepartmentId).Distinct().ToList();
        var names = await _db.Divisions.AsNoTracking().Where(d => deptIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id, d => d.Name);
        return new
        {
            from = f, to = t,
            items = rows.Select(s => new { s.Id, s.DepartmentId, departmentName = names.GetValueOrDefault(s.DepartmentId), s.EmployeeId, employeeName = s.Employee?.Caption, phone = s.Employee?.Person?.Phone, s.Shift, s.StartsAt, s.EndsAt, s.Note })
        };
    }

    public async Task<object> SaveShiftAsync(DutyShiftRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.DepartmentId) || !await _db.Divisions.AnyAsync(d => d.Id == req.DepartmentId)) throw ValidationException.Field("departmentId", "Відділення не знайдено");
        if (string.IsNullOrWhiteSpace(req.EmployeeId) || !await _db.Employees.AnyAsync(e => e.Id == req.EmployeeId && e.RecordState != RecordStates.Deleted)) throw ValidationException.Field("employeeId", "Співробітника не знайдено");
        if (req.EndsAt <= req.StartsAt) throw ValidationException.Field("endsAt", "Кінець чергування має бути пізніше початку");
        var shift = string.IsNullOrWhiteSpace(req.Shift) ? DutyShifts.Day : req.Shift.Trim().ToUpperInvariant();
        if (!DutyShifts.All.Contains(shift)) throw ValidationException.Field("shift", $"Зміна має бути однією з: {string.Join(", ", DutyShifts.All)}");
        var s = new LabDutyShift { DepartmentId = req.DepartmentId, EmployeeId = req.EmployeeId, StartsAt = req.StartsAt, EndsAt = req.EndsAt, Shift = shift, Note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim() };
        _db.DutyShifts.Add(s);
        _audit.Log("CREATE", "lab_duty_shift", s.Id, null, new { s.DepartmentId, s.EmployeeId, s.Shift, s.StartsAt, s.EndsAt });
        await _db.SaveChangesAsync();
        return new { s.Id, s.DepartmentId, s.EmployeeId, s.Shift, s.StartsAt, s.EndsAt, s.Note };
    }

    public async Task DeleteShiftAsync(string id)
    {
        var s = await _db.DutyShifts.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Чергування", id);
        s.RecordState = RecordStates.Deleted;
        _audit.Log("DELETE", "lab_duty_shift", s.Id, new { s.DepartmentId, s.EmployeeId, s.StartsAt, s.EndsAt }, null);
        await _db.SaveChangesAsync();
    }

    /// <summary>Початок дзвінка: запис у журнал (час, номер, спосіб), для PBX — виклик АТС. Збій АТС не блокує дзвінок: помилка лишається в журналі, лікар набирає з пристрою.</summary>
    public async Task<object> DialAsync(DialRequest req, CancellationToken ct = default)
    {
        var phone = (req.Phone ?? "").Trim();
        if (phone.Count(char.IsDigit) < 3 || !System.Text.RegularExpressions.Regex.IsMatch(phone, @"^\+?[\d\s().\-]+$"))
            throw ValidationException.Field("phone", "Вкажіть коректний телефон: цифри, +, пробіли, дужки, дефіс");
        var method = string.Equals(req.Method, CallMethods.Pbx, StringComparison.OrdinalIgnoreCase) ? CallMethods.Pbx : CallMethods.Tel;
        var orderId = req.OrderId;
        if (!string.IsNullOrEmpty(req.ResultId))
        {
            var o = await _db.Results.AsNoTracking().Where(r => r.Id == req.ResultId).Select(r => r.OrderTest!.OrderId).FirstOrDefaultAsync()
                    ?? throw NotFoundException.For("Результат", req.ResultId);
            orderId ??= o;
        }
        var name = !string.IsNullOrWhiteSpace(req.Name) ? req.Name.Trim()
            : string.IsNullOrEmpty(req.EmployeeId) ? "" : await _db.Employees.AsNoTracking().Where(e => e.Id == req.EmployeeId).Select(e => e.Caption).FirstOrDefaultAsync() ?? "";
        var attempt = new LabCallAttempt
        {
            ResultId = req.ResultId, OrderId = orderId, CalleeEmployeeId = req.EmployeeId, CalleeName = name, Phone = phone, Method = method, StartedAt = Now, StartedById = _current.EmployeeId
        };
        if (method == CallMethods.Pbx)
        {
            var pbx = _ext.Pbx;
            if (!pbx.IsConfigured) { attempt.Method = CallMethods.Tel; attempt.Error = "АТС не налаштовано — набір з пристрою"; }
            else
            {
                try
                {
                    var r = await ExternalHttp.SendAsync(_http, PbxSystem, HttpMethod.Post, ExternalHttp.Url(pbx.BaseUrl!, "calls"), h => h.TryAddWithoutValidation("X-Api-Key", pbx.ApiKey),
                        new { from = pbx.Extension ?? "100", to = phone, reference = orderId }, 10, ct);
                    if (r.Status is < 200 or >= 300) throw ExternalHttp.Fail(PbxSystem, r);
                    attempt.PbxCallId = ExternalHttp.Str(r.Json?["id"]); attempt.PbxStatus = ExternalHttp.Str(r.Json?["status"]);
                }
                catch (ExternalServiceException ex) { attempt.Error = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message; attempt.PbxStatus = "failed"; }
            }
        }
        _db.CallAttempts.Add(attempt);
        _audit.Log("CALL_START", "lab_call_attempt", attempt.Id, null, new { attempt.OrderId, attempt.ResultId, attempt.Phone, attempt.Method, attempt.PbxCallId });
        await _db.SaveChangesAsync();
        return Dto(attempt);
    }

    private const string PbxSystem = "АТС";

    /// <summary>Кінцеві стани дзвінка АТС (далі опитувати не треба).</summary>
    public static bool PbxFinal(string? status) => status is "answered" or "busy" or "no_answer" or "failed" or "completed";

    /// <summary>
    /// Стан дзвінка через АТС: поки дзвінок не завершено (ringing), ЛІС дочитує його в АТС (GET calls/{id}) і зберігає
    /// answered | busy | no_answer | failed. Збій АТС не змінює запис — у відповіді лише pbxError.
    /// </summary>
    public async Task<object> CallStatusAsync(string id, CancellationToken ct = default)
    {
        var a = await _db.CallAttempts.FirstOrDefaultAsync(c => c.Id == id && c.RecordState != RecordStates.Deleted, ct) ?? throw NotFoundException.For("Дзвінок", id);
        string? pbxError = null;
        var pbx = _ext.Pbx;
        if (a.Method == CallMethods.Pbx && !string.IsNullOrEmpty(a.PbxCallId) && !PbxFinal(a.PbxStatus) && pbx.IsConfigured)
        {
            try
            {
                var r = await ExternalHttp.SendAsync(_http, PbxSystem, HttpMethod.Get, ExternalHttp.Url(pbx.BaseUrl!, "calls/" + Uri.EscapeDataString(a.PbxCallId)),
                    h => h.TryAddWithoutValidation("X-Api-Key", pbx.ApiKey), null, 10, ct);
                if (r.Status is < 200 or >= 300) throw ExternalHttp.Fail(PbxSystem, r);
                var status = ExternalHttp.Str(r.Json?["status"]);
                if (!string.IsNullOrWhiteSpace(status) && status != a.PbxStatus)
                {
                    a.PbxStatus = status.Length > 32 ? status[..32] : status;
                    await _db.SaveChangesAsync(ct);
                }
            }
            catch (ExternalServiceException ex) { pbxError = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message; }
        }
        return new { call = Dto(a), final = a.Method != CallMethods.Pbx || PbxFinal(a.PbxStatus), pbxError };
    }

    public async Task<object> AttemptsAsync(string? orderId, string? resultId, DateTime? from, DateTime? to)
    {
        var q = _db.CallAttempts.AsNoTracking().Where(c => c.RecordState != RecordStates.Deleted);
        if (!string.IsNullOrEmpty(orderId)) q = q.Where(c => c.OrderId == orderId);
        if (!string.IsNullOrEmpty(resultId)) q = q.Where(c => c.ResultId == resultId);
        if (from != null) q = q.Where(c => c.StartedAt >= from);
        if (to != null) q = q.Where(c => c.StartedAt <= to);
        var rows = await q.OrderByDescending(c => c.StartedAt).Take(500).ToListAsync();
        return new { items = rows.Select(Dto).ToList() };
    }

    private static object Dto(LabCallAttempt a) => new
    {
        a.Id, a.ResultId, a.OrderId, a.CalleeEmployeeId, a.CalleeName, a.Phone, a.Method, a.StartedAt, a.PbxCallId, a.PbxStatus, a.Error,
        telUri = "tel:" + new string(a.Phone.Where(c => char.IsDigit(c) || c == '+').ToArray())
    };
}
