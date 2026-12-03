// =============================================================================
// Робоче місце лаборанта (ТЗ 28.10): словник результатів у конвеєрі (FR-TL-012), обов'язковий коментар поза фізіологічним
// діапазоном (FR-WS-012), довідник критичних значень (FR-GAP-021), масове введення (FR-TL-013), потокове введення за штрихкодом (FR-TL-014).
// Кожен результат проходить той самий конвеєр ApplyAsync (норми, прапорець, delta, автоверифікація, історія, аудит).
// =============================================================================
using System.Globalization;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class BulkResultRequest
{
    public List<string> OrderTestIds { get; set; } = new();
    public double? NumericValue { get; set; }
    public string? StringValue { get; set; }
    public string? Comment { get; set; }
}

public sealed partial class ResultPipelineService
{
    /// <summary>Максимум рядків в одній дії масового введення.</summary>
    public const int MaxBulkRows = 500;

    /// <summary>Значення словника за коротким кодом або повним значенням (без урахування регістру); null — словника немає.</summary>
    private async Task<LabResultDictionaryItem?> ResolveDictionaryAsync(LabTestDefinition def, string text)
    {
        var dict = await _db.ResultDictionary.AsNoTracking().Where(i => i.TestCode == def.Code && i.IsActive && i.RecordState != RecordStates.Deleted)
            .OrderBy(i => i.SortOrder).ToListAsync();
        if (dict.Count == 0) return null;
        var item = MatchDictionary(dict, text);
        if (item == null && !def.AllowFreeText)
            throw ValidationException.Field("stringValue",
                $"Значення «{text}» відсутнє у словнику результатів показника {def.Code}. Допустимі: {string.Join(", ", dict.Select(d => $"{d.ShortCode} — {d.Value}"))}");
        return item;
    }

    public static LabResultDictionaryItem? MatchDictionary(IEnumerable<LabResultDictionaryItem> dict, string text)
    {
        var t = (text ?? "").Trim();
        var list = dict.ToList();
        return list.FirstOrDefault(d => string.Equals(d.ShortCode.Trim(), t, StringComparison.OrdinalIgnoreCase))
               ?? list.FirstOrDefault(d => string.Equals(d.Value.Trim(), t, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Критичні межі: затверджений запис довідника критичних значень (FR-GAP-021), інакше — межі шару норм.</summary>
    internal async Task<(double? Low, double? High)> CriticalLimitsAsync(string testCode, double? layerLow, double? layerHigh)
    {
        var cv = await _db.CriticalValues.AsNoTracking()
            .Where(v => v.TestCode == testCode && v.IsActive && v.ApprovedAt != null && v.RecordState != RecordStates.Deleted)
            .OrderByDescending(v => v.ApprovedAt).FirstOrDefaultAsync();
        return cv == null ? (layerLow, layerHigh) : (cv.CritLow, cv.CritHigh);
    }

    /// <summary>Чи має показник критичні межі (шари норм або довідник критичних значень).</summary>
    internal async Task<bool> HasCriticalLimitsAsync(string testCode) =>
        await _db.ReferenceLayers.AsNoTracking().AnyAsync(l => l.TestCode == testCode && l.IsActive && (l.CritLow != null || l.CritHigh != null))
        || await _db.CriticalValues.AsNoTracking().AnyAsync(v => v.TestCode == testCode && v.IsActive && v.RecordState != RecordStates.Deleted && (v.CritLow != null || v.CritHigh != null));

    // ------------------------------------------------------------------ масове введення (FR-TL-013)
    public async Task<object> BulkEnterAsync(BulkResultRequest req)
    {
        _policy.Require(nameof(Data.Helpers.ApplicationOperations.ResultsBulkEnter));
        var ids = (req.OrderTestIds ?? new()).Where(i => !string.IsNullOrWhiteSpace(i)).Distinct().ToList();
        if (ids.Count == 0) throw ValidationException.Field("orderTestIds", "Виділіть рядки для масового введення");
        if (ids.Count > MaxBulkRows) throw ValidationException.Field("orderTestIds", $"За один раз — не більше {MaxBulkRows} рядків");
        var text = req.StringValue?.Trim();
        if (req.NumericValue == null && string.IsNullOrEmpty(text)) throw new ValidationException("Вкажіть значення (зі словника або числове)");
        var codes = await _db.OrderTests.AsNoTracking().Where(t => ids.Contains(t.Id)).Select(t => new { t.Id, t.TestCode }).ToListAsync();
        var missing = ids.Except(codes.Select(c => c.Id)).ToList();
        if (missing.Count > 0) throw NotFoundException.For("Тест замовлення", missing[0]);
        var distinct = codes.Select(c => c.TestCode).Distinct().ToList();
        if (distinct.Count > 1) throw ValidationException.Field("orderTestIds", $"Масове введення — лише для рядків одного показника (виділено: {string.Join(", ", distinct)})");
        var code = distinct[0];
        var def = await _db.Tests.AsNoTracking().FirstOrDefaultAsync(t => t.Code == code) ?? throw new ValidationException($"Тест {code} не має визначення у довіднику");
        var isNumeric = req.NumericValue != null || (def.ResultType == "NUMERIC" && double.TryParse((text ?? "").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out _));
        if (isNumeric && await HasCriticalLimitsAsync(code))
            throw new ConflictException($"Масове введення числового значення для показника {code} заборонене: показник має критичні межі — вводьте кожен результат окремо")
            { Code = "BULK_CRITICAL_FORBIDDEN" };

        var applied = new List<string>();
        var failed = new List<object>();
        foreach (var id in ids)
        {
            try
            {
                await ApplyAsync(new ResultEntry { OrderTestId = id, NumericValue = req.NumericValue, StringValue = text, Comment = req.Comment });
                applied.Add(id);
            }
            catch (LisException ex) { failed.Add(new { orderTestId = id, reason = ex.Message }); _db.ChangeTracker.Clear(); }
        }
        _audit.Log("RESULTS_BULK_ENTERED", "lab_order_test", null, null, new { testCode = code, requested = ids.Count, applied = applied.Count, failed = failed.Count, req.NumericValue, value = text });
        await _db.SaveChangesAsync();
        return new { testCode = code, requested = ids.Count, applied = applied.Count, appliedIds = applied, failed };
    }

    // ------------------------------------------------------------------ потокове введення за штрихкодом (FR-TL-014)
    /// <summary>
    /// Рядки зразка за штрихкодом для обраного набору показників (порядок як у замовленні) і перший порожній.
    /// Невідомий штрихкод → 404 (UNKNOWN_BARCODE); у зразку немає цих показників → 409 (NO_TESTS). Дані не змінюються.
    /// </summary>
    /// <summary>Перевірка методики за довідником «Методики» (FR-TND-026).</summary>
    internal async Task<string> ValidateMethodAsync(string code)
    {
        var c = (code ?? "").Trim().ToUpperInvariant();
        if (!await _db.MethodTypes.AsNoTracking().AnyAsync(m => m.Code == c && m.IsActive))
            throw ValidationException.Field("methodCode", $"Методики «{c}» немає в довіднику або вона вимкнена");
        return c;
    }

    /// <summary>
    /// FR-TND-026: методика результату. Пріоритет: обрана вручну (з причиною, якщо відрізняється від автовизначеної) → призначена для повтору →
    /// методика приладу для показника (мапа параметрів) → методика показника в довіднику. Вибрана методика потрапляє в каскад норм.
    /// </summary>
    internal async Task<string?> ResolveMethodAsync(ResultEntry entry, LabOrderTest test, LabTestDefinition def, string? analyzerId)
    {
        string? auto = null;
        if (analyzerId != null)
            auto = await _db.AnalyzerParameters.AsNoTracking().Where(m => m.AnalyzerId == analyzerId && m.TestCode == def.Code && m.MethodCode != null).Select(m => m.MethodCode).FirstOrDefaultAsync();
        auto ??= def.MethodCode;
        // Прийняття спроби (accept-attempt): методику вже зафіксовано на спробі — повторно не перевіряємо
        if (entry.AcceptAttemptId != null) return string.IsNullOrWhiteSpace(entry.MethodCode) ? test.PlannedMethodCode ?? auto : entry.MethodCode;
        if (!string.IsNullOrWhiteSpace(entry.MethodCode))
        {
            var manual = await ValidateMethodAsync(entry.MethodCode);
            var expected = test.PlannedMethodCode ?? auto;
            if (!string.Equals(manual, expected, StringComparison.OrdinalIgnoreCase))
            {
                if (!entry.IsSystem && string.IsNullOrWhiteSpace(entry.MethodReason)) throw ValidationException.Field("methodReason", $"Методика «{manual}» відрізняється від автовизначеної («{expected ?? "не визначена"}») — вкажіть причину");
                _audit.Log("RESULT_METHOD_CHANGED", "lab_order_test", test.Id, new { method = expected }, new { method = manual, test.TestCode }, entry.MethodReason);
            }
            return manual;
        }
        return test.PlannedMethodCode ?? auto;
    }

    public async Task<object> ScanAsync(string barcode, string? testCodes)
    {
        var bc = (barcode ?? "").Trim();
        if (bc.Length == 0) throw ValidationException.Field("barcode", "Відскануйте штрихкод");
        var sample = await _db.Samples.AsNoTracking().Include(s => s.Order)
            .Where(s => s.Barcode == bc || s.ExternalBarcode == bc).OrderByDescending(s => s.CreatedOn).FirstOrDefaultAsync()
            ?? throw new NotFoundException($"Штрихкод {bc} не знайдено") { Code = "UNKNOWN_BARCODE" };
        var codes = (testCodes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(c => c.ToUpperInvariant()).ToList();
        var tests = await RowQuery().Where(t => t.SampleId == sample.Id && t.RecordState != RecordStates.Deleted && t.Status != OrderTestStatuses.Rejected).ToListAsync();
        if (codes.Count > 0) tests = tests.Where(t => codes.Contains(t.TestCode.ToUpperInvariant())).ToList();
        if (tests.Count == 0)
            throw new ConflictException(codes.Count == 0 ? $"У зразку {bc} немає показників для введення" : $"У зразку {bc} немає показників {string.Join(", ", codes)}") { Code = "NO_TESTS" };
        var ordered = codes.Count == 0 ? tests.OrderBy(t => t.DisplayOrder).ToList() : tests.OrderBy(t => codes.IndexOf(t.TestCode.ToUpperInvariant())).ThenBy(t => t.DisplayOrder).ToList();
        var rows = ordered.Select(t => DtoMapper.ToWorklistRow(t, false, _policy)).ToList();
        await DisplayNames.FillWorklistAsync(_db, rows);
        var first =rows.FirstOrDefault(r => r.Value == null && OrderTestStatuses.AllowsResultEntry.Contains(r.Status));
        return new
        {
            barcode = sample.Barcode, sampleId = sample.Id, orderId = sample.OrderId, orderNumber = sample.Order?.OrderNumber,
            patientName = rows[0].PatientName, rows, firstEmptyOrderTestId = first?.OrderTestId, complete = first == null
        };
    }
}
