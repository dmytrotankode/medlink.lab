// =============================================================================
// Робоче місце лаборанта й лікаря — довідники та службові дії:
//   • словник результатів якісних/текстових показників (FR-TL-012);
//   • довідник критичних (панічних) значень із затвердженням завідувачем і датою перегляду (FR-GAP-021);
//   • ланцюг ескалації критичного результату (FR-GAP-020);
//   • особисті налаштування користувача: розріз і фільтри, розкладка лічильника (FR-WRK-009, FR-TL-008, FR-WS-015);
//   • анулювання виданого результату з відкликанням бланка і подією для ЕМК (FR-GAP-011).
// =============================================================================
using System.Text.Json;
using System.Text.RegularExpressions;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class ResultDictionaryItemRequest
{
    public string TestCode { get; set; } = "";
    public string ShortCode { get; set; } = "";
    public string Value { get; set; } = "";
    public bool IsAbnormal { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class CriticalValueRequest
{
    public string TestCode { get; set; } = "";
    public double? CritLow { get; set; }
    public double? CritHigh { get; set; }
    public string? Unit { get; set; }
    public string? Note { get; set; }
    public string? Source { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class EscalationStepRequest
{
    public string Title { get; set; } = "";
    public int AfterMinutes { get; set; }
    public string? EmployeeId { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class AnnulRequest
{
    public string Reason { get; set; } = "";
}

public sealed class FlagOverrideRequest
{
    public string Flag { get; set; } = "";
    public string Comment { get; set; } = "";
}

// ------------------------------------------------------------------ словник результатів (FR-TL-012)
public sealed class ResultDictionaryService
{
    private readonly LisDbContext _db;
    private readonly IRolePolicy _policy;
    private readonly IAuditService _audit;
    public ResultDictionaryService(LisDbContext db, IRolePolicy policy, IAuditService audit) { _db = db; _policy = policy; _audit = audit; }

    public async Task<object> ListAsync(string? testCode, bool includeInactive)
    {
        var q = _db.ResultDictionary.AsNoTracking().Where(i => i.RecordState != RecordStates.Deleted);
        if (!includeInactive) q = q.Where(i => i.IsActive);
        if (!string.IsNullOrWhiteSpace(testCode)) { var c = testCode.Trim().ToUpperInvariant(); q = q.Where(i => i.TestCode == c); }
        var items = await q.OrderBy(i => i.TestCode).ThenBy(i => i.SortOrder).ThenBy(i => i.ShortCode).ToListAsync();
        var codes = items.Select(i => i.TestCode).Distinct().ToList();
        var free = await _db.Tests.AsNoTracking().Where(t => codes.Contains(t.Code)).ToDictionaryAsync(t => t.Code, t => t.AllowFreeText);
        return new { items, allowFreeText = free };
    }

    /// <summary>Автодоповнення за кодом: спочатку точний збіг короткого коду, далі — початок коду або значення.</summary>
    public async Task<List<LabResultDictionaryItem>> LookupAsync(string testCode, string? q)
    {
        var c = (testCode ?? "").Trim().ToUpperInvariant();
        var items = await _db.ResultDictionary.AsNoTracking().Where(i => i.TestCode == c && i.IsActive && i.RecordState != RecordStates.Deleted).OrderBy(i => i.SortOrder).ToListAsync();
        var s = (q ?? "").Trim();
        if (s.Length == 0) return items;
        return items.Where(i => i.ShortCode.StartsWith(s, StringComparison.OrdinalIgnoreCase) || i.Value.StartsWith(s, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(i => string.Equals(i.ShortCode, s, StringComparison.OrdinalIgnoreCase)).ThenBy(i => i.SortOrder).ToList();
    }

    public async Task<LabResultDictionaryItem> CreateAsync(ResultDictionaryItemRequest req)
    {
        _policy.Require(nameof(ApplicationOperations.ResultDictionaryManage));
        var e = new LabResultDictionaryItem();
        await ApplyAsync(e, req);
        _db.ResultDictionary.Add(e);
        _audit.Log("CREATE", "lab_result_dictionary_item", e.Id, null, req);
        await _db.SaveChangesAsync();
        return e;
    }

    public async Task<LabResultDictionaryItem> UpdateAsync(string id, ResultDictionaryItemRequest req)
    {
        _policy.Require(nameof(ApplicationOperations.ResultDictionaryManage));
        var e = await _db.ResultDictionary.FirstOrDefaultAsync(i => i.Id == id && i.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Значення словника", id);
        var before = new { e.TestCode, e.ShortCode, e.Value, e.IsAbnormal, e.IsActive };
        await ApplyAsync(e, req);
        e.ModifiedOn = DateTime.UtcNow;
        _audit.Log("UPDATE", "lab_result_dictionary_item", e.Id, before, req);
        await _db.SaveChangesAsync();
        return e;
    }

    public async Task DeleteAsync(string id)
    {
        _policy.Require(nameof(ApplicationOperations.ResultDictionaryManage));
        var e = await _db.ResultDictionary.FirstOrDefaultAsync(i => i.Id == id && i.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Значення словника", id);
        e.RecordState = RecordStates.Deleted; e.IsActive = false; e.ModifiedOn = DateTime.UtcNow;
        _audit.Log("DELETE", "lab_result_dictionary_item", e.Id, new { e.TestCode, e.ShortCode, e.Value }, null);
        await _db.SaveChangesAsync();
    }

    /// <summary>Дозволити/заборонити значення поза словником для показника.</summary>
    public async Task<object> SetFreeTextAsync(string testCode, bool allow)
    {
        _policy.Require(nameof(ApplicationOperations.ResultDictionaryManage));
        var c = (testCode ?? "").Trim().ToUpperInvariant();
        var t = await _db.Tests.FirstOrDefaultAsync(x => x.Code == c) ?? throw NotFoundException.For("Показник", c);
        var before = t.AllowFreeText;
        t.AllowFreeText = allow;
        _audit.Log("UPDATE", "lab_test_definition", t.Id, new { allowFreeText = before }, new { allowFreeText = allow });
        await _db.SaveChangesAsync();
        return new { testCode = c, allowFreeText = allow };
    }

    private async Task ApplyAsync(LabResultDictionaryItem e, ResultDictionaryItemRequest req)
    {
        var code = (req.TestCode ?? "").Trim().ToUpperInvariant();
        var def = await _db.Tests.AsNoTracking().FirstOrDefaultAsync(t => t.Code == code) ?? throw ValidationException.Field("testCode", "Показник не знайдено в довіднику");
        if (def.ResultType is "CALCULATED" or "REPORT") throw ValidationException.Field("testCode", "Словник результатів — лише для якісних, напівкількісних і текстових показників");
        var shortCode = (req.ShortCode ?? "").Trim();
        var value = (req.Value ?? "").Trim();
        if (shortCode.Length is 0 or > 16) throw ValidationException.Field("shortCode", "Короткий код — від 1 до 16 символів");
        if (value.Length is 0 or > 256) throw ValidationException.Field("value", "Значення — від 1 до 256 символів");
        var others = await _db.ResultDictionary.AsNoTracking().Where(i => i.TestCode == code && i.Id != e.Id && i.RecordState != RecordStates.Deleted).ToListAsync();
        if (others.Any(o => string.Equals(o.ShortCode, shortCode, StringComparison.OrdinalIgnoreCase))) throw new ConflictException($"Код «{shortCode}» уже є у словнику показника {code}");
        if (others.Any(o => string.Equals(o.Value, value, StringComparison.OrdinalIgnoreCase))) throw new ConflictException($"Значення «{value}» уже є у словнику показника {code}");
        e.TestCode = code; e.ShortCode = shortCode; e.Value = value; e.IsAbnormal = req.IsAbnormal; e.SortOrder = req.SortOrder; e.IsActive = req.IsActive;
    }
}

// ------------------------------------------------------------------ довідник критичних значень (FR-GAP-021) і ланцюг ескалації (FR-GAP-020)
public sealed class CriticalValueService
{
    /// <summary>Типові панічні межі (міжнародні переліки; FR-VAL-007): імпортуються в довідник як незатверджені записи.</summary>
    public static readonly IReadOnlyList<(string Code, double? Low, double? High, string Unit)> Defaults = new List<(string, double?, double?, string)>
    {
        ("K", 2.8, 6.2, "ммоль/л"), ("GLU", 2.5, 25, "ммоль/л"), ("HGB", 70, 200, "г/л"), ("TROP", null, 0.1, "нг/мл"), ("PLT", 50, 1000, "10^9/л"),
        ("NA", 120, 160, "ммоль/л"), ("ICA", 0.75, 1.6, "ммоль/л"), ("INR", null, 5, "")
    };

    private readonly LisDbContext _db;
    private readonly IRolePolicy _policy;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    public CriticalValueService(LisDbContext db, IRolePolicy policy, IAuditService audit, ICurrentEmployee current) { _db = db; _policy = policy; _audit = audit; _current = current; }

    public async Task<object> ListAsync(bool includeInactive)
    {
        var q = _db.CriticalValues.AsNoTracking().Where(v => v.RecordState != RecordStates.Deleted);
        if (!includeInactive) q = q.Where(v => v.IsActive);
        var rows = await q.OrderBy(v => v.TestCode).ToListAsync();
        var ids = rows.Select(r => r.ApprovedById).Where(i => i != null).Distinct().ToList();
        var names = await _db.Employees.AsNoTracking().Where(e => ids.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Caption ?? "");
        var codes = rows.Select(r => r.TestCode).ToList();
        var testNames = await _db.Tests.AsNoTracking().Where(t => codes.Contains(t.Code)).ToDictionaryAsync(t => t.Code, t => t.Name);
        var now = DateTime.UtcNow;
        return new
        {
            items = rows.Select(v => new
            {
                v.Id, v.TestCode, testName = testNames.GetValueOrDefault(v.TestCode), v.CritLow, v.CritHigh, v.Unit, v.Note, v.Source, v.IsActive,
                v.ApprovedById, approvedBy = v.ApprovedById == null ? null : names.GetValueOrDefault(v.ApprovedById), v.ApprovedAt, v.ReviewDueAt,
                isApproved = v.ApprovedAt != null, reviewOverdue = v.ReviewDueAt != null && v.ReviewDueAt < now, appliesToResults = v.IsActive && v.ApprovedAt != null
            }),
            pendingApproval = rows.Count(r => r.IsActive && r.ApprovedAt == null),
            reviewOverdue = rows.Count(r => r.IsActive && r.ReviewDueAt != null && r.ReviewDueAt < now)
        };
    }

    public async Task<LabCriticalValue> CreateAsync(CriticalValueRequest req)
    {
        _policy.Require(nameof(ApplicationOperations.CriticalValueManage));
        var e = new LabCriticalValue();
        await ApplyAsync(e, req);
        _db.CriticalValues.Add(e);
        _audit.Log("CREATE", "lab_critical_value", e.Id, null, req);
        await _db.SaveChangesAsync();
        return e;
    }

    /// <summary>Зміна меж скидає затвердження — до повторного затвердження діють межі шарів норм.</summary>
    public async Task<LabCriticalValue> UpdateAsync(string id, CriticalValueRequest req)
    {
        _policy.Require(nameof(ApplicationOperations.CriticalValueManage));
        var e = await _db.CriticalValues.FirstOrDefaultAsync(v => v.Id == id && v.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Критичне значення", id);
        var before = new { e.TestCode, e.CritLow, e.CritHigh, e.IsActive, e.ApprovedAt };
        var limitsChanged = e.CritLow != req.CritLow || e.CritHigh != req.CritHigh || !string.Equals(e.TestCode, (req.TestCode ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
        await ApplyAsync(e, req);
        if (limitsChanged) { e.ApprovedAt = null; e.ApprovedById = null; }
        e.ModifiedOn = DateTime.UtcNow;
        _audit.Log("UPDATE", "lab_critical_value", e.Id, before, new { req.TestCode, req.CritLow, req.CritHigh, req.IsActive, approvalReset = limitsChanged });
        await _db.SaveChangesAsync();
        return e;
    }

    public async Task<LabCriticalValue> ApproveAsync(string id, DateTime? reviewDueAt)
    {
        _policy.Require(nameof(ApplicationOperations.CriticalValueApprove));
        var e = await _db.CriticalValues.FirstOrDefaultAsync(v => v.Id == id && v.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Критичне значення", id);
        var now = DateTime.UtcNow;
        if (reviewDueAt != null && reviewDueAt <= now) throw ValidationException.Field("reviewDueAt", "Дата наступного перегляду має бути в майбутньому");
        e.ApprovedAt = now; e.ApprovedById = _current.EmployeeId; e.ReviewDueAt = reviewDueAt ?? now.AddYears(1); e.ModifiedOn = now;
        _audit.Log("CRITICAL_VALUE_APPROVED", "lab_critical_value", e.Id, null, new { e.TestCode, e.CritLow, e.CritHigh, e.ReviewDueAt });
        await _db.SaveChangesAsync();
        return e;
    }

    public async Task DeleteAsync(string id)
    {
        _policy.Require(nameof(ApplicationOperations.CriticalValueManage));
        var e = await _db.CriticalValues.FirstOrDefaultAsync(v => v.Id == id && v.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Критичне значення", id);
        e.RecordState = RecordStates.Deleted; e.IsActive = false; e.ModifiedOn = DateTime.UtcNow;
        _audit.Log("DELETE", "lab_critical_value", e.Id, new { e.TestCode, e.CritLow, e.CritHigh }, null);
        await _db.SaveChangesAsync();
    }

    /// <summary>Імпорт типового переліку (FR-VAL-007) для показників, що є в довіднику й ще не мають запису; записи потребують затвердження.</summary>
    public async Task<object> ImportDefaultsAsync()
    {
        _policy.Require(nameof(ApplicationOperations.CriticalValueManage));
        var codes = Defaults.Select(d => d.Code).ToList();
        var known = await _db.Tests.AsNoTracking().Where(t => codes.Contains(t.Code)).Select(t => t.Code).ToListAsync();
        var existing = await _db.CriticalValues.AsNoTracking().Where(v => codes.Contains(v.TestCode) && v.RecordState != RecordStates.Deleted).Select(v => v.TestCode).ToListAsync();
        var added = new List<string>();
        foreach (var d in Defaults.Where(d => known.Contains(d.Code) && !existing.Contains(d.Code)))
        {
            var e = new LabCriticalValue { TestCode = d.Code, CritLow = d.Low, CritHigh = d.High, Unit = d.Unit, Source = "Типовий міжнародний перелік панічних значень (FR-VAL-007)" };
            _db.CriticalValues.Add(e);
            added.Add(d.Code);
        }
        _audit.Log("CRITICAL_VALUES_IMPORTED", "lab_critical_value", null, null, new { added });
        await _db.SaveChangesAsync();
        return new { added, skipped = codes.Except(added).ToList() };
    }

    private async Task ApplyAsync(LabCriticalValue e, CriticalValueRequest req)
    {
        var code = (req.TestCode ?? "").Trim().ToUpperInvariant();
        var def = await _db.Tests.AsNoTracking().FirstOrDefaultAsync(t => t.Code == code) ?? throw ValidationException.Field("testCode", "Показник не знайдено в довіднику");
        if (req.CritLow == null && req.CritHigh == null) throw ValidationException.Field("critHigh", "Вкажіть хоча б одну критичну межу");
        if (req.CritLow != null && req.CritHigh != null && req.CritLow >= req.CritHigh) throw ValidationException.Field("critLow", "Нижня критична межа має бути менша за верхню");
        if (req.IsActive && await _db.CriticalValues.AnyAsync(v => v.Id != e.Id && v.TestCode == code && v.IsActive && v.RecordState != RecordStates.Deleted))
            throw new ConflictException($"Для показника {code} уже є активний запис критичних значень");
        e.TestCode = code; e.CritLow = req.CritLow; e.CritHigh = req.CritHigh; e.Unit = string.IsNullOrWhiteSpace(req.Unit) ? def.Unit : req.Unit.Trim();
        e.Note = req.Note?.Trim(); e.Source = req.Source?.Trim(); e.IsActive = req.IsActive;
    }

    // ------------------------------------------------------------------ ланцюг ескалації
    public async Task<object> StepsAsync()
    {
        var steps = await _db.CriticalEscalationSteps.AsNoTracking().Where(s => s.RecordState != RecordStates.Deleted).OrderBy(s => s.StepNo).ToListAsync();
        var ids = steps.Select(s => s.EmployeeId).Where(i => i != null).Distinct().ToList();
        var names = await _db.Employees.AsNoTracking().Where(e => ids.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Caption ?? "");
        return new
        {
            items = steps.Select(s => new { s.Id, s.StepNo, s.Title, s.AfterMinutes, s.EmployeeId, employee = s.EmployeeId == null ? "Усі адміністратори лабораторії" : names.GetValueOrDefault(s.EmployeeId), s.IsActive }),
            mode = steps.Any(s => s.IsActive) ? "CHAIN" : "SINGLE"
        };
    }

    /// <summary>Замінює ланцюг повністю (порядок — за зростанням хвилин). Порожній список — одна ланка з налаштувань лабораторії.</summary>
    public async Task<object> SaveStepsAsync(List<EscalationStepRequest> req)
    {
        _policy.Require(nameof(ApplicationOperations.CriticalEscalationManage));
        req ??= new();
        if (req.Count > 5) throw ValidationException.Field("steps", "Ланцюг ескалації — не більше 5 ланок");
        var active = req.Where(s => s.IsActive).ToList();
        foreach (var s in req)
        {
            if (string.IsNullOrWhiteSpace(s.Title)) throw ValidationException.Field("title", "Вкажіть назву ланки (напр. «Старша медсестра відділення»)");
            if (s.AfterMinutes is < 1 or > 1440) throw ValidationException.Field("afterMinutes", "Хвилин до ланки: від 1 до 1440");
            if (s.EmployeeId != null && !await _db.Employees.AnyAsync(e => e.Id == s.EmployeeId && e.RecordState != RecordStates.Deleted))
                throw ValidationException.Field("employeeId", "Співробітника не знайдено");
        }
        if (active.Select(s => s.AfterMinutes).Distinct().Count() != active.Count) throw ValidationException.Field("afterMinutes", "Ланки мають спрацьовувати в різний час");
        var old = await _db.CriticalEscalationSteps.Where(s => s.RecordState != RecordStates.Deleted).ToListAsync();
        foreach (var o in old) { o.RecordState = RecordStates.Deleted; o.IsActive = false; o.ModifiedOn = DateTime.UtcNow; }
        var n = 0;
        foreach (var s in req.OrderBy(s => s.AfterMinutes))
            _db.CriticalEscalationSteps.Add(new LabCriticalEscalationStep { StepNo = ++n, Title = s.Title.Trim(), AfterMinutes = s.AfterMinutes, EmployeeId = s.EmployeeId, IsActive = s.IsActive });
        _audit.Log("CRITICAL_ESCALATION_CHAIN", "lab_critical_escalation_step", null, old.Select(o => new { o.StepNo, o.Title, o.AfterMinutes, o.EmployeeId }), req);
        await _db.SaveChangesAsync();
        return await StepsAsync();
    }
}

// ------------------------------------------------------------------ особисті налаштування (FR-WRK-009)
public sealed class UserPreferenceService
{
    public const int MaxBytes = 16 * 1024;
    private static readonly Regex KeyRx = new("^[a-z0-9._-]{1,64}$", RegexOptions.Compiled);
    private readonly LisDbContext _db;
    private readonly ICurrentEmployee _current;
    public UserPreferenceService(LisDbContext db, ICurrentEmployee current) { _db = db; _current = current; }

    private string Me => string.IsNullOrEmpty(_current.EmployeeId) ? throw new ForbiddenException("Налаштування доступні лише співробітнику") : _current.EmployeeId;

    private static string Key(string key)
    {
        var k = (key ?? "").Trim().ToLowerInvariant();
        if (!KeyRx.IsMatch(k)) throw ValidationException.Field("key", "Ключ налаштування: латиниця в нижньому регістрі, цифри, «.», «_», «-», до 64 символів");
        return k;
    }

    public async Task<Dictionary<string, JsonElement>> ListAsync(string? prefix)
    {
        var me = Me;
        var q = _db.UserPreferences.AsNoTracking().Where(p => p.EmployeeId == me);
        if (!string.IsNullOrWhiteSpace(prefix)) { var pr = prefix.Trim().ToLowerInvariant(); q = q.Where(p => p.PrefKey.StartsWith(pr)); }
        var rows = await q.ToListAsync();
        return rows.ToDictionary(r => r.PrefKey, r => JsonDocument.Parse(r.ValueJson).RootElement.Clone());
    }

    public async Task<object> GetAsync(string key)
    {
        var k = Key(key); var me = Me;
        var row = await _db.UserPreferences.AsNoTracking().FirstOrDefaultAsync(p => p.EmployeeId == me && p.PrefKey == k);
        return new { key = k, value = row == null ? (JsonElement?)null : JsonDocument.Parse(row.ValueJson).RootElement.Clone(), updatedOn = row?.ModifiedOn ?? row?.CreatedOn };
    }

    /// <summary>Допустимі значення відомих налаштувань інтерфейсу (FR-TND-011/012); інші ключі — довільний JSON.</summary>
    internal static readonly Dictionary<string, string[]> KnownEnums = new()
    {
        ["ui.locale"] = new[] { "uk", "en" },
        ["ui.reportlang"] = new[] { "uk", "en", "both" },
        ["ui.density"] = new[] { "compact", "normal", "comfortable" },
        ["ui.fontsize"] = new[] { "small", "medium", "large" },
        ["ui.theme"] = new[] { "light", "dark", "contrast" },
    };

    private static void ValidateKnown(string k, JsonElement value)
    {
        if (KnownEnums.TryGetValue(k, out var allowed))
        {
            if (value.ValueKind != JsonValueKind.String || !allowed.Contains(value.GetString()))
                throw ValidationException.Field("value", $"Значення налаштування «{k}»: {string.Join(", ", allowed)}");
        }
        else if (k == "ui.startpage")
        {
            if (value.ValueKind != JsonValueKind.String || !Regex.IsMatch(value.GetString() ?? "", "^[a-z0-9/_-]{1,64}$"))
                throw ValidationException.Field("value", "Початкова сторінка: назва маршруту (латиниця, цифри, «-», «/»), до 64 символів");
        }
    }

    public async Task<object> SetAsync(string key, JsonElement value)
    {
        var k = Key(key); var me = Me;
        ValidateKnown(k, value);
        var json = value.GetRawText();
        if (System.Text.Encoding.UTF8.GetByteCount(json) > MaxBytes) throw ValidationException.Field("value", $"Значення налаштування — до {MaxBytes / 1024} КБ");
        var row = await _db.UserPreferences.FirstOrDefaultAsync(p => p.EmployeeId == me && p.PrefKey == k);
        if (row == null) _db.UserPreferences.Add(row = new LabUserPreference { EmployeeId = me, PrefKey = k, ValueJson = json, CreatedBy = me });
        else { row.ValueJson = json; row.ModifiedOn = DateTime.UtcNow; row.ModifiedBy = me; }
        await _db.SaveChangesAsync();
        return new { key = k, value };
    }

    public async Task DeleteAsync(string key)
    {
        var k = Key(key); var me = Me;
        await _db.UserPreferences.Where(p => p.EmployeeId == me && p.PrefKey == k).ExecuteDeleteAsync();
    }
}

// ------------------------------------------------------------------ анулювання результату (FR-GAP-011)
public sealed class ResultAnnulService
{
    private readonly LisDbContext _db;
    private readonly IRolePolicy _policy;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly ResultPipelineService _pipeline;
    private readonly ReportService _reports;
    private readonly OrderStateService _state;

    public ResultAnnulService(LisDbContext db, IRolePolicy policy, IAuditService audit, ICurrentEmployee current, ResultPipelineService pipeline, ReportService reports, OrderStateService state)
    { _db = db; _policy = policy; _audit = audit; _current = current; _pipeline = pipeline; _reports = reports; _state = state; }

    /// <summary>
    /// Анулювання верифікованого (виданого) результату через помилковий зразок: тест → REJECTED з причиною, результат лишається в історії
    /// (ANNULLED), пацієнт його не бачить; якщо замовлення видано — оригінал бланка в архіві, створюється виправлений бланк без анульованого
    /// показника (відкликання); для замовлень МІС — подія RESULT_ANNULLED у чергу доставки в ЕМК.
    /// </summary>
    public async Task<WorklistRowDto> AnnulAsync(string orderTestId, AnnulRequest req)
    {
        _policy.Require(nameof(ApplicationOperations.ResultAnnul));
        var reason = (req?.Reason ?? "").Trim();
        if (reason.Length < 5) throw ValidationException.Field("reason", "Вкажіть причину анулювання (напр. «Помилковий зразок: перепутано пробірки»)");
        if (reason.Length > 480) throw ValidationException.Field("reason", "Причина — до 480 символів");
        var test = await _pipeline.LoadAsync(orderTestId);
        var result = test.Result ?? throw new ConflictException($"Тест {test.TestCode} не має результату — анулювати нічого") { Code = "NO_RESULT" };
        if (!OrderTestStatuses.VerifiedAny.Contains(test.Status))
            throw new ConflictException($"Анулюється лише верифікований результат. Результат {test.TestCode} ще не верифіковано — відхиліть або виправте його") { Code = "NOT_VERIFIED" };
        var order = test.Order!;
        var released = order.Status == OrderStatuses.Released;
        // оригінал виданого бланка зберігаємо до зміни
        if (released && !await _db.ReportArchive.AnyAsync(a => a.OrderId == order.Id)) await _reports.ArchiveAsync(order.Id, null);

        var now = DateTime.UtcNow;
        var before = test.Status;
        test.Status = OrderTestStatuses.Rejected;
        test.RejectReason = "Анульовано: " + reason;
        test.ReleasedAt = null;
        result.AnnulledAt = now; result.AnnulledById = _current.EmployeeId; result.AnnulReason = reason;
        _db.ResultHistory.Add(new LabResultHistory
        {
            OrderTestId = test.Id, ResultId = result.Id, Version = result.Version, Action = "ANNULLED", NumericValue = result.NumericValue, StringValue = result.StringValue,
            Flag = result.Flag, ActorId = _current.EmployeeId, At = now, Comment = reason
        });
        // previousValue не віддаємо для конфіденційних тестів і для критичних значень без read-back (та сама політика, що для RESULT_VALUES/CRITICAL_RESULT)
        var withhold = ConfidentialPolicy.IsConfidential(test, order)
            || (ResultFlags.IsCritical(result.Flag) && !await _db.PanicCalls.AsNoTracking().AnyAsync(p => p.ResultId == result.Id && p.RecordState != RecordStates.Deleted && p.ReadbackConfirmed));
        var previousValue = withhold ? null : result.NumericValue?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? result.StringValue;
        MisReferralService.EmitFor(_db, order, MisEvents.ResultAnnulled, new
        {
            order.OrderNumber, orderTestId = test.Id, test.TestCode, test.TestName, reason, annulledAt = now, previousValue
        });
        _audit.Log("RESULT_ANNULLED", "lab_test_result", result.Id, new { status = before, result.NumericValue, result.StringValue, result.Flag }, new { test.Status, order.OrderNumber, released }, reason);
        await _db.SaveChangesAsync();
        var row = await _pipeline.RowAsync(test.Id);
        if (released)
        {
            var archive = await _reports.ArchiveAsync(order.Id, null, $"Анульовано результат {test.TestCode}: {reason}");
            row.Warnings.Add($"Бланк відкликано: створено виправлений бланк версії {archive.VersionNo} без анульованого показника");
        }
        if (order.MisReferralId != null) row.Warnings.Add("Подію анулювання поставлено в чергу для ЕМК (МІС)");
        if (order.EhealthStatus is EhealthSubmitStatuses.Registered or EhealthSubmitStatuses.Completed)
            row.Warnings.Add("Звіт уже зареєстровано в ЕСОЗ — анулюйте його в розділі ЕСОЗ картки направлення");
        return row;
    }
}

// ------------------------------------------------------------------ ручна валідація референтного прапорця (FR-TND-028)
public sealed class FlagOverrideService
{
    private static readonly string[] Allowed = { ResultFlags.Normal, ResultFlags.Low, ResultFlags.High, ResultFlags.CritLow, ResultFlags.CritHigh, ResultFlags.Abnormal };
    private readonly LisDbContext _db;
    private readonly IRolePolicy _policy;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly ResultPipelineService _pipeline;
    private readonly ReportService _reports;

    public FlagOverrideService(LisDbContext db, IRolePolicy policy, IAuditService audit, ICurrentEmployee current, ResultPipelineService pipeline, ReportService reports)
    { _db = db; _policy = policy; _audit = audit; _current = current; _pipeline = pipeline; _reports = reports; }

    /// <summary>Лікар-лаборант змінює автоматичний прапорець із обов'язковим коментарем; зміна аудитується, на бланку — «оцінено лікарем». Після видачі — виправлений бланк.</summary>
    public async Task<WorklistRowDto> OverrideAsync(string orderTestId, FlagOverrideRequest req)
    {
        _policy.Require(nameof(ApplicationOperations.ResultInterpretationWrite));
        var flag = (req?.Flag ?? "").Trim().ToUpperInvariant();
        if (!Allowed.Contains(flag)) throw ValidationException.Field("flag", $"Прапорець має бути одним із: {string.Join(", ", Allowed)}");
        var comment = (req?.Comment ?? "").Trim();
        if (comment.Length < 5) throw ValidationException.Field("comment", "Вкажіть коментар до зміни прапорця (мінімум 5 символів)");
        if (comment.Length > 480) throw ValidationException.Field("comment", "Коментар — до 480 символів");
        var test = await _pipeline.LoadAsync(orderTestId);
        var result = test.Result ?? throw new ConflictException($"Тест {test.TestCode} не має результату") { Code = "NO_RESULT" };
        if (test.Status == OrderTestStatuses.Rejected) throw new ConflictException($"Результат {test.TestCode} відхилено — прапорець змінити не можна");
        if (string.Equals(result.Flag, flag, StringComparison.OrdinalIgnoreCase)) throw new ConflictException($"Прапорець уже «{flag}»") { Code = "FLAG_UNCHANGED" };
        var order = test.Order!;
        var released = order.Status == OrderStatuses.Released;
        if (released && !await _db.ReportArchive.AnyAsync(a => a.OrderId == order.Id)) await _reports.ArchiveAsync(order.Id, null);
        var before = result.Flag;
        result.Flag = flag;
        _db.ResultHistory.Add(new LabResultHistory
        {
            OrderTestId = test.Id, ResultId = result.Id, Version = result.Version, Action = "FLAG_OVERRIDDEN", NumericValue = result.NumericValue, StringValue = result.StringValue,
            Flag = flag, ActorId = _current.EmployeeId, At = DateTime.UtcNow, Comment = $"{before} → {flag}: {comment}"
        });
        _audit.Log("RESULT_FLAG_OVERRIDDEN", "lab_test_result", result.Id, new { flag = before }, new { flag, order.OrderNumber, test.TestCode }, comment);
        await _db.SaveChangesAsync();
        var row = await _pipeline.RowAsync(test.Id);
        if (released) await _reports.ArchiveAsync(order.Id, null, $"Змінено прапорець {test.TestCode}: {before} → {flag} (оцінено лікарем)");
        if (test.ReleasedAt != null) { await MisLabEvents.EmitResultValuesAsync(_db, order, new[] { test }, "FLAG_OVERRIDDEN"); await _db.SaveChangesAsync(); }
        return row;
    }
}

// ------------------------------------------------------------------ дворівневі показники (FR-TND-027)
public sealed class TestGroupService
{
    private readonly LisDbContext _db;
    public TestGroupService(LisDbContext db) { _db = db; }

    /// <summary>Групи замовлення: статус групи за статусами підпоказників (PENDING → IN_PROGRESS → RESULTED «є результат» → VERIFIED).</summary>
    public async Task<List<object>> GroupsAsync(string orderId)
    {
        var tests = await _db.OrderTests.AsNoTracking().Include(t => t.Result).Include(t => t.Test)
            .Where(t => t.OrderId == orderId && t.RecordState != RecordStates.Deleted && t.Status != OrderTestStatuses.Rejected && t.Test!.ParentTestCode != null).ToListAsync();
        var codes = tests.Select(t => t.Test!.ParentTestCode!).Distinct().ToList();
        var names = await _db.Tests.AsNoTracking().Where(x => codes.Contains(x.Code)).ToDictionaryAsync(x => x.Code, x => x.Name);
        return tests.GroupBy(t => t.Test!.ParentTestCode!).Select(g =>
        {
            var withResult = g.Count(t => t.Result != null && (t.Result.NumericValue != null || !string.IsNullOrEmpty(t.Result.StringValue)));
            var verified = g.Count(t => OrderTestStatuses.VerifiedAny.Contains(t.Status));
            var status = verified == g.Count() ? "VERIFIED" : withResult == g.Count() ? "RESULTED" : withResult > 0 ? "IN_PROGRESS" : "PENDING";
            var label = status switch { "VERIFIED" => "Верифіковано", "RESULTED" => "Є результат", "IN_PROGRESS" => "Введення триває", _ => "Очікує" };
            return (object)new
            {
                groupCode = g.Key, groupName = names.GetValueOrDefault(g.Key, g.Key), status, statusLabel = label, total = g.Count(), withResult, verified,
                children = g.OrderBy(t => t.DisplayOrder).Select(t => new { orderTestId = t.Id, t.TestCode, t.TestName, t.Status, value = t.Result?.NumericValue?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? t.Result?.StringValue }).ToList()
            };
        }).ToList();
    }
}
