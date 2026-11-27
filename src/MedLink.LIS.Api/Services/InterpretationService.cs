// =============================================================================
// Інтерпретація лікаря до результату (FR-GAP-013, 013.1) і шаблони інтерпретацій з умовою (FR-GAP-013.2).
//   • коментар лікаря під показником (order_test_id) і загальний — до замовлення; автор, час, версії (попередні — is_current=false);
//   • друкується на бланку під показником / в кінці (ReportService);
//   • зміна після видачі замовлення — лише через виправлений бланк: архівується оригінал (якщо ще не архівовано)
//     і нова версія «ВИПРАВЛЕНО» з причиною (FR-GAP-010);
//   • шаблони: показник + умова (прапорець H/L/A/N/C, діапазон значень), необов'язково — другий показник замовлення з умовою;
//     при верифікації система пропонує відповідні шаблони, лікар вставляє й редагує текст.
// =============================================================================
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class InterpretationRequest
{
    public string? Text { get; set; }
    public string? TemplateId { get; set; }
}

public sealed class InterpretationTemplateRequest
{
    public string TestCode { get; set; } = "";
    public string? FlagCondition { get; set; }
    public double? ValueFrom { get; set; }
    public double? ValueTo { get; set; }
    public string? SecondTestCode { get; set; }
    public string? SecondFlagCondition { get; set; }
    public double? SecondValueFrom { get; set; }
    public double? SecondValueTo { get; set; }
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

public static class InterpretationConditions
{
    public const string Any = "ANY", High = "H", Low = "L", Abnormal = "A", Normal = "N", Critical = "C";
    public static readonly string[] All = { Any, High, Low, Abnormal, Normal, Critical };

    public static string Label(string? c) => c switch
    {
        High => "підвищено (H)", Low => "знижено (L)", Abnormal => "будь-яке відхилення (A)", Normal => "норма (N)", Critical => "критичне (C)", _ => "будь-яке значення"
    };

    /// <summary>Чи відповідає результат умові: прапорець і (необов'язково) діапазон значень [from; to].</summary>
    public static bool Matches(string? condition, double? from, double? to, string? flag, double? value)
    {
        var ok = (condition ?? Any) switch
        {
            High => flag is ResultFlags.High or ResultFlags.CritHigh,
            Low => flag is ResultFlags.Low or ResultFlags.CritLow,
            Abnormal => ResultFlags.IsAbnormal(flag),
            Normal => flag == ResultFlags.Normal,
            Critical => ResultFlags.IsCritical(flag),
            _ => true
        };
        if (!ok) return false;
        if (from == null && to == null) return true;
        if (value == null) return false;
        return (from == null || value >= from) && (to == null || value <= to);
    }
}

public sealed class InterpretationService
{
    public const int MaxText = 4000;
    private readonly LisDbContext _db;
    private readonly IRolePolicy _policy;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly ReportService _reports;

    public InterpretationService(LisDbContext db, IRolePolicy policy, IAuditService audit, ICurrentEmployee current, ReportService reports)
    { _db = db; _policy = policy; _audit = audit; _current = current; _reports = reports; }

    // ------------------------------------------------------------------ інтерпретації
    public async Task<object> ListAsync(string orderId)
    {
        if (!await _db.Orders.AnyAsync(o => o.Id == orderId)) throw NotFoundException.For("Замовлення", orderId);
        var rows = await _db.Interpretations.AsNoTracking().Where(i => i.OrderId == orderId).OrderBy(i => i.OrderTestId).ThenByDescending(i => i.Version).ToListAsync();
        var ids = rows.Select(r => r.AuthorId).Where(a => a != null).Distinct().ToList();
        var names = await _db.Employees.AsNoTracking().Where(e => ids.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Caption ?? "");
        object Dto(LabResultInterpretation i) => new
        {
            i.Id, i.OrderId, i.OrderTestId, i.Text, i.TemplateId, i.Version, i.IsCurrent, i.AuthorId, author = i.AuthorId == null ? null : names.GetValueOrDefault(i.AuthorId),
            i.AuthoredAt, i.ChangedAfterRelease
        };
        return new
        {
            order = rows.Where(r => r.OrderTestId == null && r.IsCurrent && r.Text != "").Select(Dto).FirstOrDefault(),
            tests = rows.Where(r => r.OrderTestId != null && r.IsCurrent && r.Text != "").Select(Dto).ToList(),
            history = rows.Select(Dto).ToList()
        };
    }

    public Task<object> SetForOrderAsync(string orderId, InterpretationRequest req) => SetAsync(orderId, null, req);

    public async Task<object> SetForTestAsync(string orderTestId, InterpretationRequest req)
    {
        var orderId = await _db.OrderTests.AsNoTracking().Where(t => t.Id == orderTestId).Select(t => t.OrderId).FirstOrDefaultAsync()
                      ?? throw NotFoundException.For("Тест замовлення", orderTestId);
        return await SetAsync(orderId, orderTestId, req);
    }

    private async Task<object> SetAsync(string orderId, string? orderTestId, InterpretationRequest req)
    {
        _policy.Require(nameof(ApplicationOperations.ResultInterpretationWrite));
        var order = await _db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == orderId) ?? throw NotFoundException.For("Замовлення", orderId);
        if (order.Status == OrderStatuses.Cancelled) throw new ConflictException($"Замовлення {order.OrderNumber} скасовано — інтерпретація неможлива");
        var text = (req.Text ?? "").Trim();
        if (text.Length > MaxText) throw ValidationException.Field("text", $"Текст інтерпретації — до {MaxText} символів");
        if (req.TemplateId != null && !await _db.InterpretationTemplates.AnyAsync(t => t.Id == req.TemplateId)) throw ValidationException.Field("templateId", "Шаблон інтерпретації не знайдено");
        var current = await _db.Interpretations.Where(i => i.OrderId == orderId && i.OrderTestId == orderTestId && i.IsCurrent).ToListAsync();
        var prevText = current.FirstOrDefault()?.Text ?? "";
        if (prevText == text) return await ListAsync(orderId);
        if (prevText.Length == 0 && text.Length == 0) return await ListAsync(orderId);

        // FR-GAP-010: після видачі — оригінал в архів (якщо ще немає), зміна → виправлений бланк
        var released = order.Status == OrderStatuses.Released;
        if (released && !await _db.ReportArchive.AnyAsync(a => a.OrderId == orderId)) await _reports.ArchiveAsync(orderId, null);

        foreach (var c in current) { c.IsCurrent = false; c.ModifiedOn = DateTime.UtcNow; }
        var entity = new LabResultInterpretation
        {
            OrderId = orderId, OrderTestId = orderTestId, Text = text, TemplateId = req.TemplateId, Version = (current.Count == 0 ? await NextVersionAsync(orderId, orderTestId) : current.Max(c => c.Version) + 1),
            IsCurrent = true, AuthorId = _current.EmployeeId, AuthoredAt = DateTime.UtcNow, ChangedAfterRelease = released
        };
        _db.Interpretations.Add(entity);
        _audit.Log(text.Length == 0 ? "INTERPRETATION_REMOVED" : prevText.Length == 0 ? "INTERPRETATION_ADDED" : "INTERPRETATION_CHANGED", "lab_result_interpretation", entity.Id,
            prevText.Length == 0 ? null : new { text = prevText }, new { orderId, orderTestId, text, entity.Version, released });
        await _db.SaveChangesAsync();
        if (released)
        {
            var testCode = orderTestId == null ? null : await _db.OrderTests.AsNoTracking().Where(t => t.Id == orderTestId).Select(t => t.TestCode).FirstOrDefaultAsync();
            await _reports.ArchiveAsync(orderId, null, testCode == null ? "Змінено висновок (інтерпретацію) лікаря до замовлення" : $"Змінено інтерпретацію лікаря до показника {testCode}");
        }
        return await ListAsync(orderId);
    }

    private async Task<int> NextVersionAsync(string orderId, string? orderTestId) =>
        (await _db.Interpretations.Where(i => i.OrderId == orderId && i.OrderTestId == orderTestId).MaxAsync(i => (int?)i.Version) ?? 0) + 1;

    // ------------------------------------------------------------------ шаблони
    public async Task<List<LabInterpretationTemplate>> TemplatesAsync(string? testCode, string? q, bool includeInactive)
    {
        var query = _db.InterpretationTemplates.AsNoTracking().Where(t => t.RecordState != RecordStates.Deleted);
        if (!includeInactive) query = query.Where(t => t.IsActive);
        if (!string.IsNullOrWhiteSpace(testCode)) { var c = testCode.Trim().ToUpperInvariant(); query = query.Where(t => t.TestCode == c || t.SecondTestCode == c); }
        var list = await query.OrderBy(t => t.TestCode).ThenBy(t => t.SortOrder).ThenBy(t => t.Title).ToListAsync();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var s = q.Trim();
            list = list.Where(t => t.Title.Contains(s, StringComparison.OrdinalIgnoreCase) || t.Text.Contains(s, StringComparison.OrdinalIgnoreCase) || t.TestCode.Contains(s, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        return list;
    }

    public async Task<LabInterpretationTemplate> CreateTemplateAsync(InterpretationTemplateRequest req)
    {
        _policy.Require(nameof(ApplicationOperations.InterpretationTemplateManage));
        var e = new LabInterpretationTemplate();
        await ApplyAsync(e, req);
        _db.InterpretationTemplates.Add(e);
        _audit.Log("CREATE", "lab_interpretation_template", e.Id, null, req);
        await _db.SaveChangesAsync();
        return e;
    }

    public async Task<LabInterpretationTemplate> UpdateTemplateAsync(string id, InterpretationTemplateRequest req)
    {
        _policy.Require(nameof(ApplicationOperations.InterpretationTemplateManage));
        var e = await _db.InterpretationTemplates.FirstOrDefaultAsync(t => t.Id == id && t.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Шаблон інтерпретації", id);
        var before = new { e.TestCode, e.FlagCondition, e.Title, e.Text, e.IsActive };
        await ApplyAsync(e, req);
        e.ModifiedOn = DateTime.UtcNow;
        _audit.Log("UPDATE", "lab_interpretation_template", e.Id, before, req);
        await _db.SaveChangesAsync();
        return e;
    }

    public async Task DeleteTemplateAsync(string id)
    {
        _policy.Require(nameof(ApplicationOperations.InterpretationTemplateManage));
        var e = await _db.InterpretationTemplates.FirstOrDefaultAsync(t => t.Id == id && t.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Шаблон інтерпретації", id);
        e.RecordState = RecordStates.Deleted; e.IsActive = false; e.ModifiedOn = DateTime.UtcNow;
        _audit.Log("DELETE", "lab_interpretation_template", e.Id, new { e.TestCode, e.Title }, null);
        await _db.SaveChangesAsync();
    }

    private async Task ApplyAsync(LabInterpretationTemplate e, InterpretationTemplateRequest req)
    {
        var code = (req.TestCode ?? "").Trim().ToUpperInvariant();
        if (!await _db.Tests.AnyAsync(t => t.Code == code)) throw ValidationException.Field("testCode", "Показник не знайдено в довіднику");
        var second = string.IsNullOrWhiteSpace(req.SecondTestCode) ? null : req.SecondTestCode.Trim().ToUpperInvariant();
        if (second != null && !await _db.Tests.AnyAsync(t => t.Code == second)) throw ValidationException.Field("secondTestCode", "Другий показник не знайдено в довіднику");
        if (second == code) throw ValidationException.Field("secondTestCode", "Другий показник має відрізнятися від основного");
        var cond = (req.FlagCondition ?? InterpretationConditions.Any).Trim().ToUpperInvariant();
        if (!InterpretationConditions.All.Contains(cond)) throw ValidationException.Field("flagCondition", "Умова: ANY, H, L, A, N або C");
        var cond2 = second == null ? null : (req.SecondFlagCondition ?? InterpretationConditions.Any).Trim().ToUpperInvariant();
        if (cond2 != null && !InterpretationConditions.All.Contains(cond2)) throw ValidationException.Field("secondFlagCondition", "Умова: ANY, H, L, A, N або C");
        if (req.ValueFrom > req.ValueTo) throw ValidationException.Field("valueFrom", "Межа «від» не може перевищувати «до»");
        if (req.SecondValueFrom > req.SecondValueTo) throw ValidationException.Field("secondValueFrom", "Межа «від» не може перевищувати «до»");
        if (string.IsNullOrWhiteSpace(req.Title)) throw ValidationException.Field("title", "Назва шаблону обов'язкова");
        if (string.IsNullOrWhiteSpace(req.Text)) throw ValidationException.Field("text", "Текст шаблону обов'язковий");
        if (req.Text.Length > MaxText) throw ValidationException.Field("text", $"Текст — до {MaxText} символів");
        e.TestCode = code; e.FlagCondition = cond; e.ValueFrom = req.ValueFrom; e.ValueTo = req.ValueTo;
        e.SecondTestCode = second; e.SecondFlagCondition = cond2; e.SecondValueFrom = second == null ? null : req.SecondValueFrom; e.SecondValueTo = second == null ? null : req.SecondValueTo;
        e.Title = req.Title.Trim(); e.Text = req.Text.Trim(); e.SortOrder = req.SortOrder; e.IsActive = req.IsActive;
    }

    /// <summary>Шаблони, що відповідають результату показника (і, за потреби, іншому показнику того ж замовлення).</summary>
    public async Task<object> SuggestAsync(string orderTestId)
    {
        var test = await _db.OrderTests.AsNoTracking().Include(t => t.Result).FirstOrDefaultAsync(t => t.Id == orderTestId) ?? throw NotFoundException.For("Тест замовлення", orderTestId);
        var siblings = await _db.OrderTests.AsNoTracking().Include(t => t.Result)
            .Where(t => t.OrderId == test.OrderId && t.Status != OrderTestStatuses.Rejected && t.Result != null).ToListAsync();
        var r = test.Result;
        var candidates = await _db.InterpretationTemplates.AsNoTracking().Where(t => t.TestCode == test.TestCode && t.IsActive && t.RecordState != RecordStates.Deleted)
            .OrderBy(t => t.SortOrder).ThenBy(t => t.Title).ToListAsync();
        var matched = r == null ? new List<LabInterpretationTemplate>() : candidates.Where(t =>
        {
            if (!InterpretationConditions.Matches(t.FlagCondition, t.ValueFrom, t.ValueTo, r.Flag, r.NumericValue)) return false;
            if (t.SecondTestCode == null) return true;
            var s = siblings.FirstOrDefault(x => x.TestCode == t.SecondTestCode)?.Result;
            return s != null && InterpretationConditions.Matches(t.SecondFlagCondition, t.SecondValueFrom, t.SecondValueTo, s.Flag, s.NumericValue);
        }).ToList();
        return new
        {
            orderTestId, test.TestCode, flag = r?.Flag, value = r?.NumericValue,
            templates = matched.Select(t => new
            {
                t.Id, t.Title, t.Text, t.FlagCondition, conditionLabel = InterpretationConditions.Label(t.FlagCondition), t.ValueFrom, t.ValueTo,
                t.SecondTestCode, t.SecondFlagCondition, secondConditionLabel = t.SecondTestCode == null ? null : InterpretationConditions.Label(t.SecondFlagCondition)
            })
        };
    }
}
