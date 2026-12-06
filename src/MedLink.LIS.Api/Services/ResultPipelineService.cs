// =============================================================================
// Єдиний конвеєр результатів (ручне введення, коннектор, імпорт): контекст пацієнта →
// каскад норм → прапорець → delta-check → reflex → автоверифікація (lockout блокує) →
// історія + аудит. Також верифікація/відхилення/повтор/reopen/видалення результату.
// =============================================================================
using System.Globalization;
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Localization;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class ResultEntry
{
    public string OrderTestId { get; set; } = "";
    public double? NumericValue { get; set; }
    public string? StringValue { get; set; }
    public string? Unit { get; set; }
    public string? Comment { get; set; }
    /// <summary>Методика вручну (FR-TND-026); якщо відрізняється від автовизначеної — потрібна причина.</summary>
    public string? MethodCode { get; set; }
    public string? MethodReason { get; set; }
    public string? ReportText { get; set; }
    public string? AnalyzerId { get; set; }
    public string? AnalyzerFlags { get; set; }
    public string? RawMessageId { get; set; }
    public DateTime? MeasuredAt { get; set; }
    /// <summary>Технічний актор (коннектор/імпорт) — без рольових обмежень, з автоприйомом проби.</summary>
    public bool IsSystem { get; set; }
    /// <summary>Результат зовнішньої лабораторії (send-out): виконавець і номер її бланка.</summary>
    public string? PerformerId { get; set; }
    public string? ExternalReference { get; set; }
    /// <summary>Референсний інтервал зовнішньої лабораторії (якщо в довіднику норм ЛІС немає шару для показника).</summary>
    public string? ReferenceText { get; set; }
    public bool IsCalculated { get; set; }
    public string? CalcFormula { get; set; }
    public string? CalcInputsJson { get; set; }
    public double? DilutionFactor { get; set; }
    public bool ValueIsFinal { get; set; }
    public bool AboveRange { get; set; }
    public string? AcceptAttemptId { get; set; }
    /// <summary>Причина виправлення наявного значення (код зі <see cref="ResultCorrectionReasons"/> + текст); обов'язкова, коли працівник змінює значення, що вже є.</summary>
    public string? ReasonCode { get; set; }
    public string? ReasonText { get; set; }
    /// <summary>Службова причина для внутрішніх потоків (повторний підрахунок, повторний імпорт): замінює вибір причини користувачем; в API не передається.</summary>
    public string? SystemReasonCode { get; set; }
}

public sealed partial class ResultPipelineService
{
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly IRolePolicy _policy;
    private readonly ICurrentEmployee _current;
    private readonly OrderStateService _state;
    private readonly SampleService _samples;
    private readonly ProgressiveReleaseService _release;
    private readonly ILogger<ResultPipelineService> _logger;

    private readonly BillingService _billing;
    private readonly ReagentConsumptionService _reagents;

    public ResultPipelineService(LisDbContext db, IAuditService audit, IRolePolicy policy, ICurrentEmployee current, OrderStateService state,
        SampleService samples, ProgressiveReleaseService release, ILogger<ResultPipelineService> logger, BillingService billing, ReagentConsumptionService reagents)
    {
        _db = db; _audit = audit; _policy = policy; _current = current; _state = state; _samples = samples; _release = release; _logger = logger; _billing = billing; _reagents = reagents;
    }

    private const int MaxAutoReruns = 3;
    private const double MaxDilution = 1000;

    private IRolePolicy PolicyFor(bool isSystem) => isSystem ? new SystemRolePolicy() : _policy;

    public IQueryable<LabOrderTest> RowQuery() => _db.OrderTests
        .Include(t => t.Test).ThenInclude(d => d!.LabSection).Include(t => t.Sample).Include(t => t.Profile).Include(t => t.AssignedAnalyzer)
        .Include(t => t.Order).ThenInclude(o => o!.Patient)
        .Include(t => t.Order).ThenInclude(o => o!.Tests)
        .Include(t => t.Order).ThenInclude(o => o!.Samples)
        .Include(t => t.Result).ThenInclude(r => r!.Analyzer);

    public async Task<LabOrderTest> LoadAsync(string orderTestId) =>
        await RowQuery().FirstOrDefaultAsync(t => t.Id == orderTestId) ?? throw NotFoundException.For("Тест замовлення", orderTestId);

    public async Task<WorklistRowDto> RowAsync(string orderTestId)
    {
        var t = await LoadAsync(orderTestId);
        var locked = await IsLockedOutAsync(t.Result?.AnalyzerId ?? t.AssignedAnalyzerId, t.TestCode);
        var row = DtoMapper.ToWorklistRow(t, locked, _policy);
        await DisplayNames.FillWorklistAsync(_db, new[] { row });
        return row;
    }

    private async Task<bool> BlockOnCalibrationAsync() =>
        (await _db.Settings.AsNoTracking().Select(s => (bool?)s.BlockOnExpiredCalibration).FirstOrDefaultAsync()) ?? false;

    /// <summary>E2: активне блокування ВКЯ в режимі BLOCK (попередження WARN верифікацію не блокує).</summary>
    public async Task<bool> IsBlockingLockoutAsync(string? analyzerId, string testCode)
    {
        if (string.IsNullOrEmpty(analyzerId)) return false;
        return await _db.Lockouts.AnyAsync(l => l.AnalyzerId == analyzerId && l.ResolvedAt == null && l.Mode != QcEnforcementModes.Warn && (l.TestCode == null || l.TestCode == testCode));
    }

    public async Task<bool> IsLockedOutAsync(string? analyzerId, string testCode)
    {
        if (string.IsNullOrEmpty(analyzerId)) return false;
        return await _db.Lockouts.AnyAsync(l => l.AnalyzerId == analyzerId && l.ResolvedAt == null && (l.TestCode == null || l.TestCode == testCode));
    }

    // ------------------------------------------------------------------ pipeline
    public async Task<WorklistRowDto> ApplyAsync(ResultEntry entry)
    {
        var test = await LoadAsync(entry.OrderTestId);
        var order = test.Order!;
        var def = test.Test ?? throw new ValidationException($"Тест {test.TestCode} не має визначення у довіднику");
        var policy = PolicyFor(entry.IsSystem);
        if (def.ResultType == "CALCULATED" && !entry.IsCalculated)
            throw new ValidationException($"Показник {def.Code} розрахунковий: його значення обчислюється автоматично за формулою, ручне введення заблоковане");
        if (entry.DilutionFactor is { } df0 && (df0 < 1 || df0 > MaxDilution || double.IsNaN(df0))) throw ValidationException.Field("dilutionFactor", $"Коефіцієнт розведення має бути від 1 до {MaxDilution:0}");
        var prevStatus = test.Status;
        var warnings = new List<string>();

        if (OrderStatuses.Terminal.Contains(order.Status) || order.Status == OrderStatuses.Released)
            throw new ConflictException($"Замовлення {order.OrderNumber} у статусі «{UkLabels.Status(LisEntities.Order, order.Status)}» — введення результатів неможливе");

        // Коннектор: проба на приладі = фактично прийнята
        if (entry.IsSystem && !entry.IsCalculated && test.Sample != null) _samples.SystemReceive(test.Sample);
        if (entry.IsSystem && !entry.IsCalculated && order.Status == OrderStatuses.New)
            throw new ConflictException($"Замовлення {order.OrderNumber} ще не має відмітки забору біоматеріалу");

        var testAction = test.Status is OrderTestStatuses.Resulted or OrderTestStatuses.NeedsReview ? TestActions.EditResult : TestActions.EnterResult;
        policy.Ensure(LisEntities.OrderTest, testAction, test.Status, $"Тест {test.TestCode}");
        policy.Ensure(LisEntities.Order, OrderActions.EnterResult, order.Status, $"Замовлення {order.OrderNumber}");
        // Допуски персоналу (FR-GAP-040): у точці ENTRY/BOTH ручне введення без чинного допуску заборонене; результати приладу й розрахунок — не перевіряються
        if (!entry.IsSystem && !entry.IsCalculated) await CompetencyGate.EnsureCanEnterAsync(_db, _current.EmployeeId, test, entry.AnalyzerId ?? test.AssignedAnalyzerId, DateTime.UtcNow);

        // Значення
        double? numeric = entry.NumericValue;
        string? text = entry.StringValue?.Trim();
        if (numeric == null && !string.IsNullOrEmpty(text) && def.ResultType == "NUMERIC" &&
            double.TryParse(text.Replace(',', '.').TrimStart('<', '>', ' '), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
            numeric = parsed;
        if (def.ResultType == "REPORT" && string.IsNullOrWhiteSpace(entry.ReportText) && string.IsNullOrWhiteSpace(text)) throw new ValidationException("Для патогістологічного/цитологічного дослідження вкажіть reportText (висновок)");
        if (def.ResultType == "REPORT" && string.IsNullOrEmpty(text)) text = entry.ReportText!.Length > 120 ? entry.ReportText.Substring(0, 117) + "..." : entry.ReportText;
        if (numeric == null && string.IsNullOrEmpty(text)) throw new ValidationException("Результат порожній: вкажіть numericValue або stringValue");
        // Словник результатів (FR-TL-012): короткий код («сл», «н», «+») → значення; поза словником — лише якщо показник дозволяє вільний текст
        var dictItem = numeric == null && !entry.IsCalculated ? await ResolveDictionaryAsync(def, text!) : null;
        if (dictItem != null) text = dictItem.Value;
        if (def.ResultType == "DROPDOWN" && text != null && def.DropdownOptions.Count > 0 && !def.DropdownOptions.Contains(text, StringComparer.OrdinalIgnoreCase))
            throw ValidationException.Field("stringValue", $"Значення має бути одним із: {string.Join(", ", def.DropdownOptions)}");
        // B1: працівник змінює наявне значення → нова версія з автором-працівником; значення приладу незмінне, прилад/повідомлення/час/прапорці успадковуються
        var existing = test.Result;
        var isCorrection = existing != null && !entry.IsSystem && !entry.IsCalculated && entry.AcceptAttemptId == null && prevStatus != OrderTestStatuses.Rerun;
        // B2: повтор повідомлення приладу не змінює результат, який працівник уже виправив
        if (existing != null && entry.IsSystem && !entry.IsCalculated && existing.IsCorrected && prevStatus != OrderTestStatuses.Rerun)
            throw new ConflictException($"Тест {test.TestCode}: значення приладу виправлено вручну — повторна передача не перезаписує виправлення; для нового вимірювання призначте повтор") { Code = "CORRECTED_BY_USER" };
        var analyzerId = isCorrection ? (existing!.AnalyzerId ?? entry.AnalyzerId ?? test.AssignedAnalyzerId) : (entry.AnalyzerId ?? test.AssignedAnalyzerId);

        double? dilution = entry.DilutionFactor ?? (prevStatus == OrderTestStatuses.Rerun ? test.DilutionFactor : null);
        if (dilution is <= 1) dilution = null;
        double? rawValue = null;
        if (numeric.HasValue && dilution.HasValue)
        {
            if (entry.ValueIsFinal) rawValue = numeric.Value / dilution.Value;
            else { rawValue = numeric.Value; numeric = numeric.Value * dilution.Value; }
            rawValue = Math.Round(rawValue.Value, 6);
        }

        string? linearityMsg = null; bool outOfLinearity = false; double? autoFactor = null;
        if (numeric.HasValue && !entry.IsCalculated && entry.AcceptAttemptId == null && analyzerId != null)
        {
            var map = await _db.AnalyzerParameters.AsNoTracking().FirstOrDefaultAsync(m => m.AnalyzerId == analyzerId && m.TestCode == def.Code);
            var measured = rawValue ?? numeric.Value;
            var high = entry.AboveRange || (map?.LinearityHigh != null && measured > map.LinearityHigh);
            var low = map?.LinearityLow != null && measured < map.LinearityLow;
            if (high || low)
            {
                outOfLinearity = true;
                var inv = CultureInfo.InvariantCulture;
                var next = (dilution ?? 1) * (map?.AutoDilutionFactor is > 1 ? map.AutoDilutionFactor.Value : 10);
                if (high && test.RerunCount < MaxAutoReruns && next <= MaxDilution)
                {
                    autoFactor = next;
                    linearityMsg = $"Значення поза лінійністю приладу (вище {map?.LinearityHigh?.ToString("0.##", inv) ?? "діапазону"}): призначено повтор з розведенням 1:{next:0.##}";
                }
                else if (high) linearityMsg = $"Значення поза лінійністю приладу (вище {map?.LinearityHigh?.ToString("0.##", inv) ?? "діапазону"}); авто-розведення вичерпано — потрібне рішення лікаря";
                else linearityMsg = $"Значення поза лінійністю приладу (нижче {map!.LinearityLow!.Value.ToString("0.##", inv)}) — перевірте вручну";
                warnings.Add(linearityMsg);
            }
        }
        if (numeric.HasValue) numeric = Math.Round(numeric.Value, Math.Clamp(def.DecimalPlaces, 0, 6));
        var now = DateTime.UtcNow;
        var methodCode = await ResolveMethodAsync(entry, test, def, analyzerId);
        // B3: нове значення замість наявного — лише з причиною (сервер перевіряє незалежно від інтерфейсу)
        var valueChanged = isCorrection && ValueDiffers(existing!, numeric, numeric.HasValue ? null : text, entry.ReportText);
        (string? Code, string? Text) reason = default;
        if (valueChanged) reason = entry.SystemReasonCode != null ? (entry.SystemReasonCode, entry.ReasonText ?? entry.Comment) : ResultCorrectionReasons.Require(entry.ReasonCode, entry.ReasonText, "виправлення результату");
        var ctx = BuildPatientContext(order, order.Patient, def, methodCode);

        // Каскад норм
        var layers = await _db.ReferenceLayers.AsNoTracking().Where(l => l.TestCode == def.Code && l.IsActive).ToListAsync();
        var resolution = NormsCascadeResolver.Resolve(layers.Select(ToInput), ctx);

        // Довідник критичних значень (FR-GAP-021): затверджений активний запис має пріоритет над crit-межами шарів норм
        var (critLow, critHigh) = await CriticalLimitsAsync(def.Code, resolution.CritLow, resolution.CritHigh);

        // Прапорець
        string flag;
        if (numeric.HasValue) flag = ResultFlagger.Flag(numeric.Value, resolution.NormLow, resolution.NormHigh, critLow, critHigh);
        else if (dictItem != null) flag = dictItem.IsAbnormal ? ResultFlags.Abnormal : ResultFlags.Normal;
        else flag = ResultFlagger.FlagText(text, resolution.NormText ?? FallbackNormText(def));

        // Delta-check
        DeltaCheckResult delta = new() { HasPrevious = false };
        if (numeric.HasValue)
        {
            var prev = await _db.Results.AsNoTracking()
                .Where(r => r.OrderTestId != test.Id && r.NumericValue != null && r.OrderTest!.TestCode == def.Code
                            && r.OrderTest.Order!.PatientId == order.PatientId && r.OrderTest.Status != OrderTestStatuses.Rejected)
                .OrderByDescending(r => r.EnteredAt).Select(r => new { r.NumericValue, r.EnteredAt }).FirstOrDefaultAsync();
            var maxPct = def.DeltaCheckMaxPct ?? resolution.DeltaCheckMaxPct;
            delta = DeltaCheckEvaluator.Evaluate(numeric.Value, prev?.NumericValue, prev?.EnteredAt, now, def.DeltaCheckHours, maxPct);
        }

        // Lockout
        var locked = await IsLockedOutAsync(analyzerId, def.Code);

        string? implausible = null;
        if (numeric.HasValue)
        {
            var siblings = await _db.Results.AsNoTracking().Where(r => r.OrderTest!.OrderId == order.Id && r.OrderTestId != test.Id && r.NumericValue != null && r.OrderTest.Status != OrderTestStatuses.Rejected)
                .Select(r => new { r.OrderTest!.TestCode, r.NumericValue }).ToListAsync();
            var check = PlausibilityChecker.Check(def.Code, numeric.Value, siblings.GroupBy(x => x.TestCode).ToDictionary(g => g.Key, g => g.First().NumericValue!.Value));
            if (!check.IsPlausible) implausible = check.Summary;
        }
        if (linearityMsg != null) implausible = implausible == null ? linearityMsg : linearityMsg + "; " + implausible;

        var calib = await CalibrationService.CheckAsync(_db, analyzerId, def.Code);
        if (calib.IsProblem && !entry.IsSystem && await BlockOnCalibrationAsync())
            throw new ConflictException($"Введення результату неможливе: {calib.Message}") { Code = "CALIBRATION_EXPIRED" };
        var calibWarning = calib.IsProblem ? calib.Message : null;
        if (calibWarning != null && calibWarning.Length > 500) calibWarning = calibWarning.Substring(0, 497) + "...";

        var unverifiedInputs = entry.IsCalculated ? UnverifiedInputCodes(order, test, entry.CalcInputsJson) : new List<string>();

        // Автоверифікація
        var decision = AutoVerificationEngine.Evaluate(new AutoVerificationInput
        {
            Flag = flag, AnalyzerFlags = entry.AnalyzerFlags, DeltaAlert = delta.IsAlert,
            RequiresManualVerification = def.RequiresManualVerification || (entry.PerformerId ?? test.PerformerId) != null || unverifiedInputs.Count > 0,
            ManualVerificationReason = def.RequiresManualVerification ? "Показник у довіднику вимагає ручної верифікації лікарем"
                : unverifiedInputs.Count > 0 ? UnverifiedInputsMessage(unverifiedInputs)
                : "Призначено виконавця (спеціаліста) — результат верифікує лікар",
            HasActiveLockout = locked, HasValue = numeric.HasValue || !string.IsNullOrEmpty(text),
            ImplausibleReason = implausible ?? calibWarning,
            SampleQualityDefect = SampleQualityDefects(test.Sample)
        });

        // Результат (одна версія на тест, попередні — в історії)
        var result = test.Result;
        var isNew = result == null;
        var isNewMeasurement = !entry.IsCalculated && entry.AcceptAttemptId == null && (isNew || prevStatus == OrderTestStatuses.Rerun);
        var attempts = entry.IsCalculated ? new List<LabResultAttempt>() : await _db.ResultAttempts.Where(a => a.OrderTestId == test.Id).ToListAsync();
        if (!entry.IsCalculated && result != null && attempts.Count == 0)
        {
            var legacy = new LabResultAttempt
            {
                OrderTestId = test.Id, AttemptNo = 1, Kind = "INITIAL", NumericValue = result.NumericValue, StringValue = result.StringValue, Unit = result.Unit, Flag = result.Flag, MethodCode = result.MethodCode,
                DilutionFactor = result.DilutionFactor, RawValue = result.RawValue, OutOfLinearity = result.OutOfLinearity, AnalyzerId = result.AnalyzerId, ReagentLotId = result.ReagentLotId,
                EnteredById = result.EnteredById, EnteredAt = result.EnteredAt, IsAccepted = true,
                RawMessageId = result.RawMessageId, MeasuredAt = result.MeasuredAt, AnalyzerFlags = result.AnalyzerFlags, ReportText = result.ReportText
            };
            attempts.Add(legacy); _db.ResultAttempts.Add(legacy);
        }
        if (result == null)
        {
            result = new LabTestResult { OrderTestId = test.Id };
            _db.Results.Add(result);
            test.Result = result;
        }
        else
        {
            // B4: рядок SUPERSEDED дублював попередню подію (v1 двічі) — попередній стан лишається в рядку ENTERED/CORRECTED
            if (valueChanged && !result.IsCorrected && result.InstrumentValue == null && result.RawMessageId != null && result.EnteredById == null)
                result.InstrumentValue = InstrumentValueText(result);
            result.Version++;
        }

        result.NumericValue = numeric;
        result.MethodCode = methodCode;
        test.PlannedMethodCode = null;
        result.StringValue = numeric.HasValue ? null : text;
        result.Unit = entry.Unit ?? resolution.Unit ?? def.Unit;
        result.NormLow = resolution.NormLow; result.NormHigh = resolution.NormHigh; result.CritLow = critLow; result.CritHigh = critHigh;
        result.ReferenceDisplay = resolution.Found ? resolution.ReferenceDisplay : (entry.ReferenceText?.Trim() ?? "");
        result.Flag = flag;
        result.AppliedLayerId = resolution.WinningLayer?.Id;
        result.AppliedLayerName = resolution.WinningLayer?.NormName;
        result.DeltaPercent = delta.HasPrevious ? delta.DeltaPercent : null;
        result.DeltaAlert = delta.HasPrevious && delta.IsAlert;
        result.PreviousValue = delta.HasPrevious ? delta.PreviousValue : null;
        result.PreviousAt = delta.HasPrevious ? delta.PreviousAt : null;
        result.AnalyzerId = analyzerId;
        // Виправлення успадковує зв'язок із приладом; зв'язування незіставленого результату приносить власне повідомлення приладу
        if (!isCorrection || entry.RawMessageId != null)
        {
            result.AnalyzerFlags = entry.AnalyzerFlags;
            result.RawMessageId = entry.RawMessageId;
            result.MeasuredAt = entry.MeasuredAt;
        }
        result.OperatorComment = entry.Comment;
        result.ReportText = entry.ReportText;
        var actorId = entry.IsSystem ? null : _current.EmployeeId;
        // Збереження без зміни значення (лише коментар, методика) не робить працівника автором значення приладу
        if (!(isCorrection && !valueChanged)) { result.EnteredById = actorId; result.EnteredAt = now; }
        result.PerformerId = entry.PerformerId ?? test.PerformerId;
        result.ExternalReference = entry.ExternalReference;
        result.CalibrationWarning = calibWarning;
        result.CalibrationId = calib.Status is CalibrationStatuses.None ? null : calib.Calibration?.Id;
        if (calibWarning != null) _audit.Log("CALIBRATION_WARNING", "lab_order_test", test.Id, null, new { test.TestCode, analyzerId, calib.Status, calibrationId = calib.Calibration?.Id });
        result.VerifiedById = null; result.VerifiedAt = null; result.VerificationComment = null;
        result.IsCalculated = entry.IsCalculated;
        result.CalcFormula = entry.IsCalculated ? entry.CalcFormula : null;
        result.CalcInputsJson = entry.IsCalculated ? entry.CalcInputsJson : null;
        result.DilutionFactor = dilution;
        result.RawValue = rawValue;
        result.OutOfLinearity = outOfLinearity;
        if (valueChanged) result.IsCorrected = true;
        else if (isNewMeasurement) { result.IsCorrected = false; result.InstrumentValue = null; }
        // Політика верифікації: PRECHECK лише позначає; AUTO_VERIFIED — лише в ефективному FULL без фіксованих правил Ф1–Ф13
        result.VerificationMode = null;
        var autoVerify = await ApplyPolicyAsync(test, result, decision, now);

        if (autoFactor.HasValue)
        {
            test.Status = OrderTestStatuses.Rerun; test.ReleasedAt = null; test.DilutionFactor = autoFactor; test.RerunCount++;
            result.IsAutoVerified = false; result.AutoVerifyBlockReason = linearityMsg;
        }
        else if (autoVerify)
        {
            test.Status = OrderTestStatuses.AutoVerified;
            result.VerifiedAt = now;
            _db.EnqueueRegistration(RegistrationJournalEngine.ResultSource, test.Id, _current);
            _audit.Log("AUTO_VERIFIED", "lab_order_test", test.Id, null, new { test.TestCode, value = numeric?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? text, flag, analyzerId, source = DtoMapper.ResultSourceOf(result), rawMessageId = entry.RawMessageId });
            await _release.ReleaseVerifiedTestAsync(test, order);
        }
        else
        {
            test.ReleasedAt = null;
            test.Status = ResultFlags.IsCritical(flag) || delta.IsAlert || implausible != null || calibWarning != null ? OrderTestStatuses.NeedsReview : OrderTestStatuses.Resulted;
        }
        test.RejectReason = null;
        // FR-MIS-027: критичне значення стаціонарного пацієнта з направлення МІС — подія CRITICAL_RESULT для черги відділення МІС
        if (autoFactor == null) MisReferralService.EmitCritical(_db, order, test, flag);
        if (autoFactor == null && entry.AcceptAttemptId == null) test.DilutionFactor = null;
        if (analyzerId != null) test.AssignedAnalyzerId = analyzerId;

        if (!entry.IsCalculated)
        {
            if (entry.AcceptAttemptId != null)
            {
                var chosen = attempts.FirstOrDefault(a => a.Id == entry.AcceptAttemptId) ?? throw NotFoundException.For("Спроба вимірювання", entry.AcceptAttemptId);
                foreach (var a in attempts) a.IsAccepted = a.Id == chosen.Id;
                chosen.Flag = flag; chosen.AcceptedById = _current.EmployeeId; chosen.AcceptedAt = now; chosen.Comment = entry.Comment ?? chosen.Comment;
                result.IsCorrected = chosen.Kind == "CORRECTION";
                result.RawMessageId = chosen.RawMessageId; result.MeasuredAt = chosen.MeasuredAt; result.AnalyzerFlags = chosen.AnalyzerFlags; result.ReportText = chosen.ReportText ?? result.ReportText;
            }
            else if (isNewMeasurement)
            {
                var prev = attempts.OrderBy(a => a.AttemptNo).LastOrDefault();
                foreach (var a in attempts) { a.IsAccepted = false; if (prevStatus == OrderTestStatuses.Rerun) a.SupersededByRerun = true; }
                var att = new LabResultAttempt
                {
                    OrderTestId = test.Id, AttemptNo = attempts.Count + 1, NumericValue = numeric, StringValue = result.StringValue, Unit = result.Unit, Flag = flag,
                    Kind = isNew ? "INITIAL" : dilution.HasValue ? (prev?.OutOfLinearity == true ? "AUTO_DILUTION" : "DILUTION") : "RERUN",
                    DilutionFactor = dilution, RawValue = rawValue, OutOfLinearity = outOfLinearity, AnalyzerId = analyzerId, EnteredById = result.EnteredById ?? (entry.IsSystem ? "SYSTEM:" + analyzerId : null),
                    EnteredAt = now, IsAccepted = true, Comment = entry.Comment ?? linearityMsg, MethodCode = methodCode,
                    RawMessageId = entry.RawMessageId, MeasuredAt = entry.MeasuredAt, AnalyzerFlags = entry.AnalyzerFlags, ReportText = entry.ReportText
                };
                attempts.Add(att); _db.ResultAttempts.Add(att);
            }
            else if (valueChanged)
            {
                // Спроба приладу не змінюється: виправлення — нова спроба CORRECTION від працівника (зв'язок із повідомленням, час і прапорці приладу успадковано)
                foreach (var a in attempts) a.IsAccepted = false;
                var att = new LabResultAttempt
                {
                    OrderTestId = test.Id, AttemptNo = attempts.Count == 0 ? 1 : attempts.Max(a => a.AttemptNo) + 1, Kind = "CORRECTION", NumericValue = numeric, StringValue = result.StringValue, Unit = result.Unit, Flag = flag,
                    DilutionFactor = dilution, RawValue = rawValue, OutOfLinearity = outOfLinearity, AnalyzerId = analyzerId, EnteredById = _current.EmployeeId, EnteredAt = now, IsAccepted = true,
                    Comment = entry.Comment, MethodCode = methodCode, RawMessageId = result.RawMessageId, MeasuredAt = result.MeasuredAt, AnalyzerFlags = result.AnalyzerFlags, ReportText = entry.ReportText,
                    ReasonCode = reason.Code, ReasonText = reason.Text
                };
                attempts.Add(att); _db.ResultAttempts.Add(att);
            }
            else if (entry.IsSystem)
            {
                // B1: повторна передача приладу (інше повідомлення) не редагує попередню спробу — додається нова спроба RETRANSMIT
                foreach (var a in attempts) a.IsAccepted = false;
                var att = new LabResultAttempt
                {
                    OrderTestId = test.Id, AttemptNo = attempts.Count == 0 ? 1 : attempts.Max(a => a.AttemptNo) + 1, Kind = "RETRANSMIT", NumericValue = numeric, StringValue = result.StringValue, Unit = result.Unit, Flag = flag,
                    DilutionFactor = dilution, RawValue = rawValue, OutOfLinearity = outOfLinearity, AnalyzerId = analyzerId, EnteredById = "SYSTEM:" + analyzerId, EnteredAt = now, IsAccepted = true,
                    Comment = entry.Comment, MethodCode = methodCode, RawMessageId = entry.RawMessageId, MeasuredAt = entry.MeasuredAt, AnalyzerFlags = entry.AnalyzerFlags, ReportText = entry.ReportText
                };
                attempts.Add(att); _db.ResultAttempts.Add(att);
            }
            else
            {
                // збереження працівником без зміни значення (коментар, методика): значення спроби не змінюється
                var cur = attempts.FirstOrDefault(a => a.IsAccepted) ?? attempts.OrderBy(a => a.AttemptNo).Last();
                cur.MethodCode = methodCode; cur.NumericValue = numeric; cur.StringValue = result.StringValue; cur.Unit = result.Unit; cur.Flag = flag; cur.DilutionFactor = dilution; cur.RawValue = rawValue; cur.OutOfLinearity = outOfLinearity;
            }
        }

        if (isNewMeasurement && analyzerId != null && entry.PerformerId == null && test.PerformerId == null)
            warnings.AddRange(await _reagents.ConsumeForResultAsync(test, result, analyzerId, isRerun: !isNew));

        _db.ResultHistory.Add(new LabResultHistory
        {
            OrderTestId = test.Id, ResultId = result.Id, Version = result.Version, Action = isNew ? "ENTERED" : "CORRECTED", NumericValue = numeric,
            StringValue = result.StringValue, Flag = flag, ActorId = actorId ?? (entry.IsCalculated ? CalcActor : entry.IsSystem ? "SYSTEM:" + analyzerId : null), At = now,
            Comment = entry.Comment, SnapshotJson = Snapshot(result), ReasonCode = reason.Code, ReasonText = reason.Text, MethodCode = result.MethodCode,
            Source = HistorySource(result),
            RawMessageId = result.RawMessageId, MeasuredAt = result.MeasuredAt, ReportText = result.ReportText
        });
        if (autoFactor.HasValue)
            _db.ResultHistory.Add(new LabResultHistory { OrderTestId = test.Id, ResultId = result.Id, Version = result.Version, Action = "RERUN", NumericValue = numeric, Flag = flag, ActorId = "SYSTEM:AUTO_DILUTION", At = now, Comment = linearityMsg });

        // Reflex
        var rules = await _db.ReflexRules.AsNoTracking().Where(r => r.IsActive && r.TriggerTestCode == def.Code).ToListAsync();
        var triggered = ReflexRuleEngine.Evaluate(rules.Select(r => new ReflexRuleInput
        {
            Id = r.Id, TriggerTestCode = r.TriggerTestCode, ConditionOperator = r.ConditionOperator, ThresholdValue = r.ThresholdValue,
            ReflexTestCode = r.ReflexTestCode, AutoApprove = r.AutoApprove, RequiresSameSample = r.RequiresSameSample, Description = r.Description, IsActive = r.IsActive
        }), def.Code, numeric, flag, order.Tests.Select(t => t.TestCode));
        foreach (var trig in triggered)
        {
            var reflexDef = await _db.Tests.AsNoTracking().FirstOrDefaultAsync(x => x.Code == trig.Rule.ReflexTestCode && x.IsActive);
            if (reflexDef == null) { _logger.LogWarning("Reflex: тест {Code} не знайдено", trig.Rule.ReflexTestCode); continue; }
            string? sampleId = trig.Rule.RequiresSameSample ? test.SampleId
                : order.Samples.FirstOrDefault(s => s.BiomaterialTypeId == reflexDef.BiomaterialTypeId && (reflexDef.TubeTypeId == null || s.TubeTypeId == reflexDef.TubeTypeId)
                                                  && s.Status != SampleStatuses.Rejected)?.Id;
            var reflexTest = new LabOrderTest
            {
                OrderId = order.Id, SampleId = sampleId, TestId = reflexDef.Id, TestCode = reflexDef.Code, TestName = reflexDef.Name,
                Status = OrderTestStatuses.Pending, IsReflex = true, ReflexFromTestId = test.Id,
                ReflexNeedsConfirmation = !trig.Rule.RequiresSameSample || sampleId == null, DisplayOrder = order.Tests.Max(t => t.DisplayOrder) + 1
            };
            order.Tests.Add(reflexTest);
            _audit.Log("REFLEX_CREATED", "lab_order_test", reflexTest.Id, null, new { trig.Rule.Id, trig.Reason, reflexTest.TestCode, reflexTest.ReflexNeedsConfirmation }, trig.Rule.Description);
        }

        _state.MarkInProgress(order, test);
        _state.RecomputeReopen(order);
        _state.RecomputeCompletion(order);

        _audit.Log(isNew ? "RESULT_ENTERED" : "RESULT_CORRECTED", "lab_test_result", result.Id, null,
            new { test.TestCode, numeric, text, flag, delta.DeltaPercent, delta.IsAlert, autoVerified = decision.Approved && autoFactor == null, block = result.AutoVerifyBlockReason, layer = result.AppliedLayerName,
                  dilution, rawValue, outOfLinearity, autoDilution = autoFactor, reagentLot = result.ReagentLotNumber, acceptedAttempt = entry.AcceptAttemptId,
                  calculated = entry.IsCalculated, formula = result.CalcFormula, inputs = result.CalcInputsJson,
                  correction = valueChanged ? new { reason.Code, reason.Text, instrumentValue = result.InstrumentValue, rawMessageId = result.RawMessageId } : null });
        await _db.SaveChangesAsync();
        if (ResultFlags.IsCritical(result.Flag)) CriticalAlertSignal.Raise();
        if (!entry.IsCalculated) await RecalculateOrderAsync(order.Id, warnings);
        var row = await RowAsync(test.Id);
        row.Warnings = warnings.Distinct().ToList();
        return row;
    }

    internal static PatientContext BuildPatientContext(LabOrder order, OrdPatient? patient, LabTestDefinition def, string? methodCode = null)
    {
        var at = order.OrderDatetime;
        return new PatientContext
        {
            Gender = patient?.Gender ?? "U",
            AgeDays = patient?.Birthday.HasValue == true ? AgeUnits.AgeDays(patient.Birthday.Value, at) : 30 * 365.25,
            IsPregnant = order.IsPregnant, PregnancyWeek = order.PregnancyWeek, MenstrualPhase = order.MenstrualPhase, Icd10Code = order.Icd10Code,
            MethodCode = methodCode ?? def.MethodCode
        };
    }

    internal static ReferenceLayerInput ToInput(LabReferenceLayer l) => new()
    {
        Id = l.Id, TestCode = l.TestCode, MethodCode = l.MethodCode, LayerType = l.LayerType, PriorityOrder = l.PriorityOrder, NormName = l.NormName,
        Gender = l.Gender, IsGender = l.IsGender, AgeUnit = l.AgeUnit, AgeFrom = l.AgeFrom, AgeTo = l.AgeTo, IsAge = l.IsAge, IsMenstrualPhase = l.IsMenstrualPhase,
        MenstrualPhase = l.MenstrualPhase, IsPregnancy = l.IsPregnancy, PregnancyWeekFrom = l.PregnancyWeekFrom, PregnancyWeekTo = l.PregnancyWeekTo,
        Icd10Code = l.Icd10Code, NormLow = l.NormLow, NormHigh = l.NormHigh, CritLow = l.CritLow, CritHigh = l.CritHigh, NormText = l.NormText, Unit = l.Unit,
        DeltaCheckMaxPct = l.DeltaCheckMaxPct
    };

    private static string? FallbackNormText(LabTestDefinition def) => def.ResultType is "TEXT" or "DROPDOWN" && def.DropdownOptions.Count > 0 ? def.DropdownOptions[0] : null;

    private static bool ValueDiffers(LabTestResult existing, double? numeric, string? text, string? reportText)
        => existing.NumericValue != numeric
           || !string.Equals(existing.StringValue ?? "", text ?? "", StringComparison.Ordinal)
           || !string.Equals(existing.ReportText ?? "", reportText ?? "", StringComparison.Ordinal);

    /// <summary>Значення приладу для позначки «виправлено · прилад: …» (інваріантний формат; інтерфейс підставляє кому).</summary>
    private static string? InstrumentValueText(LabTestResult r)
    {
        var v = r.NumericValue.HasValue ? r.NumericValue.Value.ToString("0.######", CultureInfo.InvariantCulture) : r.StringValue;
        return v == null ? null : v.Length > 64 ? v.Substring(0, 61) + "..." : v;
    }

    private static string Snapshot(LabTestResult r) => JsonSerializer.Serialize(new
    {
        r.ReportText, r.RawMessageId, r.MeasuredAt, r.IsCorrected, r.InstrumentValue, r.NumericValue, r.StringValue, r.Unit, r.Flag, r.NormLow, r.NormHigh, r.CritLow, r.CritHigh, r.DeltaPercent, r.DeltaAlert, r.AnalyzerId, r.AnalyzerFlags,
        r.IsAutoVerified, r.VerifiedById, r.VerifiedAt, r.VerificationComment, r.OperatorComment, r.EnteredById, r.EnteredAt, r.Version
    });

    /// <summary>Дефекти якості проби, позначені при прийомі чи пізніше; null — дефектів немає.</summary>
    internal static string? SampleQualityDefects(LabOrderSample? s)
    {
        if (s == null) return null;
        var d = new List<string>();
        if (s.IsHemolyzed) d.Add("гемоліз");
        if (s.IsLipemic) d.Add("ліпемія");
        if (s.IsIcteric) d.Add("іктеричність");
        if (s.IsClotted) d.Add("згусток");
        if (s.IsInsufficientVolume) d.Add("недостатній об'єм");
        return d.Count == 0 ? null : string.Join(", ", d);
    }

    // ------------------------------------------------------------------ verification & lifecycle
    public async Task<WorklistRowDto> VerifyAsync(string orderTestId, VerifyRequest req)
    {
        var test = await LoadAsync(orderTestId);
        var result = test.Result ?? throw new ConflictException($"Тест {test.TestCode} не має результату");
        _policy.Ensure(LisEntities.OrderTest, TestActions.Verify, test.Status, $"Тест {test.TestCode}");
        await EnsureVerifyPolicyAsync(test, result, req);
        if (result.IsCalculated)
        {
            var notVerified = UnverifiedInputCodes(test.Order!, test, result.CalcInputsJson);
            if (notVerified.Count > 0) throw new ConflictException($"Верифікація неможлива: {UnverifiedInputsMessage(notVerified)}") { Code = "INPUTS_NOT_VERIFIED" };
        }
        var locked = await IsBlockingLockoutAsync(result.AnalyzerId ?? test.AssignedAnalyzerId, test.TestCode);
        if (locked && !req.Override) throw new ConflictException($"Аналізатор заблоковано за ВКЯ для {test.TestCode}: верифікація можлива лише зі зняттям блокування та коментарем");
        if (locked && string.IsNullOrWhiteSpace(req.Comment)) throw ValidationException.Field("comment", "Для зняття блокування ВКЯ потрібен коментар");
        var calib = await CalibrationService.CheckAsync(_db, result.AnalyzerId ?? test.AssignedAnalyzerId, test.TestCode);
        var calibBlocked = calib.IsProblem && await BlockOnCalibrationAsync();
        if (calibBlocked && !req.Override) throw new ConflictException($"Верифікація неможлива: {calib.Message} Для виняткового підтвердження вкажіть коментар і позначте «Підтвердити попри прострочене калібрування».") { Code = "CALIBRATION_EXPIRED" };
        if (calibBlocked && string.IsNullOrWhiteSpace(req.Comment)) throw ValidationException.Field("comment", "Підтвердження при простроченому калібруванні потребує коментаря");
        await CompetencyGate.EnsureCanVerifyAsync(_db, _current.EmployeeId, test, result.AnalyzerId ?? test.AssignedAnalyzerId, DateTime.UtcNow);

        var before = test.Status;
        var claimed = await _db.OrderTests.Where(t => t.Id == test.Id && t.Status == before)
            .ExecuteUpdateAsync(u => u.SetProperty(t => t.Status, OrderTestStatuses.Verified));
        if (claimed == 0) throw new ConflictException($"Тест {test.TestCode} уже верифіковано або його стан щойно змінився — оновіть сторінку") { Code = "ALREADY_VERIFIED" };
        try
        {
            test.Status = OrderTestStatuses.Verified;
            result.VerifiedById = _current.EmployeeId;
            result.VerifiedAt = DateTime.UtcNow;
            result.VerificationComment = req.Comment;
            result.IsAutoVerified = false;
            result.VerificationMode = _pendingVerifyMode ?? VerificationModes.Single;
            await _release.ReleaseVerifiedTestAsync(test, test.Order!);
            _db.ResultHistory.Add(new LabResultHistory { OrderTestId = test.Id, ResultId = result.Id, Version = result.Version, Action = "VERIFIED", NumericValue = result.NumericValue, StringValue = result.StringValue, Flag = result.Flag, ActorId = _current.EmployeeId, Comment = req.Comment, SnapshotJson = Snapshot(result), VerificationMode = result.VerificationMode });
            _state.RecomputeCompletion(test.Order!);
            _db.EnqueueRegistration(RegistrationJournalEngine.ResultSource, test.Id, _current);
            _audit.Log("VERIFY", "lab_test_result", result.Id, new { status = before }, new { test.Status, req.Comment, req.Override, lockoutOverride = locked });
            await _db.SaveChangesAsync();
            if (ResultFlags.IsCritical(result.Flag)) CriticalAlertSignal.Raise();
        }
        catch
        {
            await _db.OrderTests.Where(t => t.Id == test.Id && t.Status == OrderTestStatuses.Verified).ExecuteUpdateAsync(u => u.SetProperty(t => t.Status, before));
            throw;
        }
        var dependents = await _db.OrderTests.AsNoTracking().Where(t => t.OrderId == test.OrderId && t.Id != test.Id && t.Status == OrderTestStatuses.Resulted && t.Result != null && t.Result.IsCalculated).Select(t => t.Id).ToListAsync();
        if (dependents.Count > 0) await AutoVerifyAsync(dependents);
        return await RowAsync(test.Id);
    }

    /// <summary>
    /// A2: безпечна групова верифікація. Сервер сам розбирає вибране на категорії (не покладаючись на інтерфейс):
    /// чисті — групою; відхилення L/H — лише з явним переліком <see cref="VerifyBatchRequest.ConfirmedAbnormalIds"/> (інакше 409 ABNORMAL_CONFIRM_REQUIRED, нічого не верифікується);
    /// критичні, виправлені, з блокуванням ВКЯ, з дефектом проби, delta-alert, поза лінійністю, цитологія/висновки та показники з ручною верифікацією — лише поштучно (пропускаються з причиною).
    /// Усе виконується однією транзакцією.
    /// </summary>
    public async Task<object> VerifyBatchAsync(VerifyBatchRequest req)
    {
        var ids = (req.OrderTestIds ?? new List<string>()).Where(i => !string.IsNullOrWhiteSpace(i)).Distinct().ToList();
        if (ids.Count == 0) throw ValidationException.Field("orderTestIds", "Оберіть результати для верифікації");
        var tests = await RowQuery().Where(t => ids.Contains(t.Id)).ToListAsync();
        var confirmed = (req.ConfirmedAbnormalIds ?? new List<string>()).ToHashSet();
        var skipped = new List<object>();
        var eligible = new List<string>();
        var unconfirmed = new List<LabOrderTest>();
        foreach (var id in ids)
        {
            var t = tests.FirstOrDefault(x => x.Id == id);
            if (t == null) { skipped.Add(new { id, code = "NOT_FOUND", reason = "Тест не знайдено" }); continue; }
            var (kind, reason) = await ClassifyForGroupAsync(t);
            if (kind == GroupKind.SingleOnly) skipped.Add(new { id, code = "SINGLE_ONLY", testCode = t.TestCode, reason });
            else if (kind == GroupKind.Abnormal && !confirmed.Contains(id)) unconfirmed.Add(t);
            else eligible.Add(id);
        }
        if (unconfirmed.Count > 0)
        {
            var lines = unconfirmed.Select(t => $"{t.TestCode} {DtoMapper.FormatValue(t.Result!.NumericValue, t.Result.StringValue, t.Test?.DecimalPlaces ?? 2)} {t.Result.Unit} ({t.Result.Flag})".Replace("  ", " ").Trim()).ToArray();
            throw new LisException(409, ApiText.Errors.ConflictTitle,
                $"Серед вибраних {unconfirmed.Count} з відхиленням від норми: {string.Join(", ", lines)}. Перегляньте їх і підтвердіть явно — групова верифікація без підтвердження неможлива",
                new Dictionary<string, string[]> { ["abnormalIds"] = unconfirmed.Select(t => t.Id).ToArray() }) { Code = "ABNORMAL_CONFIRM_REQUIRED" };
        }

        var verified = new List<string>();
        await using var tx = _db.Database.CurrentTransaction == null ? await _db.Database.BeginTransactionAsync() : null;
        foreach (var id in eligible)
        {
            try { _pendingVerifyMode = VerificationModes.Batch; await VerifyAsync(id, new VerifyRequest { Comment = req.Comment }); verified.Add(id); }
            catch (LisException ex) { skipped.Add(new { id, code = ex.Code ?? "REJECTED", reason = ex.Message }); }
            finally { _pendingVerifyMode = null; }
        }
        _audit.Log("VERIFY_BATCH", "lab_order_test", null, null, new { requested = ids.Count, verified = verified.Count, skipped = skipped.Count, confirmedAbnormal = eligible.Count(i => confirmed.Contains(i)) });
        await _db.SaveChangesAsync();
        if (tx != null) await tx.CommitAsync();
        return new { verified = verified.Count, verifiedIds = verified, skipped };
    }

    private enum GroupKind { Clean, Abnormal, SingleOnly }

    /// <summary>Категорія результату для групової верифікації (A2).</summary>
    private async Task<(GroupKind Kind, string? Reason)> ClassifyForGroupAsync(LabOrderTest t)
    {
        var r = t.Result;
        if (r == null) return (GroupKind.Clean, null); // VerifyAsync сам відхилить «немає результату»
        if (ResultFlags.IsCritical(r.Flag)) return (GroupKind.SingleOnly, $"Критичне значення {t.TestCode} верифікується лише поштучно");
        if (r.IsCorrected) return (GroupKind.SingleOnly, $"Значення {t.TestCode} виправлено вручну — верифікація лише поштучно");
        if (t.Test?.ResultType == "REPORT" || !string.IsNullOrWhiteSpace(r.ReportText)) return (GroupKind.SingleOnly, $"Висновок {t.TestCode} (цитологія, патологія) верифікується лише поштучно");
        if (t.Test?.RequiresManualVerification == true) return (GroupKind.SingleOnly, $"Показник {t.TestCode} вимагає ручної верифікації лікарем");
        var defect = SampleQualityDefects(t.Sample);
        if (defect != null) return (GroupKind.SingleOnly, $"Дефект проби ({defect}) — верифікація {t.TestCode} лише поштучно");
        if (await IsLockedOutAsync(r.AnalyzerId ?? t.AssignedAnalyzerId, t.TestCode)) return (GroupKind.SingleOnly, $"Аналізатор заблоковано за ВКЯ для {t.TestCode} — верифікація лише поштучно");
        if (r.DeltaAlert) return (GroupKind.SingleOnly, $"Різка зміна відносно попереднього ({t.TestCode}) — верифікація лише поштучно");
        if (r.OutOfLinearity) return (GroupKind.SingleOnly, $"Значення {t.TestCode} поза лінійністю приладу — верифікація лише поштучно");
        if (r.Flag is ResultFlags.Low or ResultFlags.High or ResultFlags.Abnormal) return (GroupKind.Abnormal, null);
        return (GroupKind.Clean, null);
    }

    public async Task<WorklistRowDto> RejectAsync(string orderTestId, string reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw ValidationException.Field("reason", "Вкажіть причину відхилення");
        var (reasonCode, reasonText) = await ReasonCatalog.ResolveRejectionAsync(_db, reason);
        reason = reasonText;
        var test = await LoadAsync(orderTestId);
        var rule = _policy.Ensure(LisEntities.OrderTest, TestActions.Reject, test.Status, $"Тест {test.TestCode}");
        var before = test.Status;
        var toStatus = rule.ToStatus!;
        var claimed = await _db.OrderTests.Where(t => t.Id == test.Id && t.Status == before).ExecuteUpdateAsync(u => u.SetProperty(t => t.Status, toStatus));
        if (claimed == 0) throw new ConflictException($"Стан тесту {test.TestCode} щойно змінився — оновіть сторінку і повторіть відхилення");
        try
        {
            test.Status = toStatus;
            test.RejectReason = reason;
            if (test.Result != null)
                _db.ResultHistory.Add(new LabResultHistory { OrderTestId = test.Id, ResultId = test.Result.Id, Version = test.Result.Version, Action = "REJECTED", Flag = test.Result.Flag, ActorId = _current.EmployeeId, Comment = reason });
            _state.RecomputeCompletion(test.Order!);
            if (test.Result == null && !await _db.Invoices.AnyAsync(i => i.OrderId == test.OrderId && i.Status != "CANCELLED")) await _billing.RecalculateAsync(test.Order!);
            _audit.Log("REJECT", "lab_order_test", test.Id, new { status = before }, new { test.Status, reason, reasonCode });
            await _db.SaveChangesAsync();
        }
        catch
        {
            await _db.OrderTests.Where(t => t.Id == test.Id && t.Status == toStatus).ExecuteUpdateAsync(u => u.SetProperty(t => t.Status, before));
            throw;
        }
        await RecalculateOrderAsync(test.OrderId, new List<string>());
        var row = await RowAsync(test.Id);
        var category = reasonCode == null ? null : await _db.RejectionReasons.AsNoTracking().Where(r => r.Code == reasonCode).Select(r => r.Category).FirstOrDefaultAsync();
        if (category is "COLLECTION" or "SAMPLE_QUALITY" or "IDENTIFICATION" or "TRANSPORT" && test.Sample != null && test.Sample.Status != SampleStatuses.Rejected)
        {
            row.SuggestSampleReject = test.Sample.Barcode;
            row.Warnings = new List<string> { $"Причина «{reason}» стосується проби: якщо пробірка {test.Sample.Barcode} непридатна, забракуйте її (samples/{test.Sample.Barcode}/reject) — буде запропоновано повторний забір" };
        }
        return row;
    }

    public async Task<WorklistRowDto> RerunAsync(string orderTestId, string? reason, double? dilutionFactor = null, string? methodCode = null)
    {
        var test = await LoadAsync(orderTestId);
        if (test.Test?.ResultType == "CALCULATED") throw new ConflictException($"Показник {test.TestCode} розрахунковий — повторіть вхідні показники, результат перерахується автоматично");
        var rule = _policy.Ensure(LisEntities.OrderTest, TestActions.Rerun, test.Status, $"Тест {test.TestCode}");
        if (dilutionFactor is { } df && (df < 1 || df > MaxDilution || double.IsNaN(df))) throw ValidationException.Field("dilutionFactor", $"Коефіцієнт розведення має бути від 1 до {MaxDilution:0}");
        var before = test.Status;
        test.Status = rule.ToStatus!;
        test.ReleasedAt = null;
        test.RerunCount++;
        await ReadyDatePlanner.RecomputeAsync(_db, test, null, DateTime.UtcNow); // FR-TND-022: повтор — нова планова дата від сьогодні
        test.DilutionFactor = dilutionFactor is > 1 ? dilutionFactor : null;
        var note = string.IsNullOrWhiteSpace(reason) ? null : reason;
        if (!string.IsNullOrWhiteSpace(methodCode))
        {
            var mc = await ValidateMethodAsync(methodCode);
            if (string.IsNullOrWhiteSpace(reason)) throw ValidationException.Field("reason", "Для повтору з іншою методикою вкажіть причину");
            test.PlannedMethodCode = mc;
            note = (note == null ? "" : note + ". ") + $"Методика повтору: {mc}";
        }
        if (test.DilutionFactor.HasValue) note = (note == null ? "" : note + ". ") + $"Розведення 1:{test.DilutionFactor:0.##}";
        if (test.Result != null)
        {
            test.Result.IsAutoVerified = false; test.Result.VerifiedAt = null; test.Result.VerifiedById = null;
            _db.ResultHistory.Add(new LabResultHistory { OrderTestId = test.Id, ResultId = test.Result.Id, Version = test.Result.Version, Action = "RERUN", NumericValue = test.Result.NumericValue, Flag = test.Result.Flag, ActorId = _current.EmployeeId, Comment = note });
        }
        _state.RecomputeReopen(test.Order!);
        _audit.Log("RERUN", "lab_order_test", test.Id, new { status = before }, new { test.Status, reason, dilutionFactor = test.DilutionFactor, test.RerunCount });
        await _db.SaveChangesAsync();
        var warnings = new List<string>();
        await RecalculateOrderAsync(test.OrderId, warnings);
        var row = await RowAsync(test.Id);
        row.Warnings = warnings;
        return row;
    }

    public async Task<WorklistRowDto> ReopenAsync(string orderTestId, string? comment)
    {
        var test = await LoadAsync(orderTestId);
        var rule = _policy.Ensure(LisEntities.OrderTest, TestActions.Reopen, test.Status, $"Тест {test.TestCode}");
        if (string.IsNullOrWhiteSpace(comment)) throw ValidationException.Field("reason", "Вкажіть причину повторного відкриття верифікованого результату");
        var order = test.Order!;
        if (order.Status == OrderStatuses.Released) throw new ConflictException($"Замовлення {order.OrderNumber} видано — спочатку поверніть замовлення в роботу (REOPEN)");
        var before = test.Status;
        test.Status = test.Result == null ? OrderTestStatuses.Pending : rule.ToStatus!;
        test.RejectReason = null;
        test.ReleasedAt = null;
        if (test.Result != null)
        {
            test.Result.IsAutoVerified = false; test.Result.VerifiedAt = null; test.Result.VerifiedById = null;
            _db.ResultHistory.Add(new LabResultHistory { OrderTestId = test.Id, ResultId = test.Result.Id, Version = test.Result.Version, Action = "REOPENED", NumericValue = test.Result.NumericValue, Flag = test.Result.Flag, ActorId = _current.EmployeeId, Comment = comment });
        }
        _state.RecomputeReopen(order);
        _audit.Log("REOPEN", "lab_order_test", test.Id, new { status = before }, new { test.Status }, comment);
        await _db.SaveChangesAsync();
        return await RowAsync(test.Id);
    }

    public async Task<WorklistRowDto> DeleteResultAsync(string orderTestId, string? reasonCode, string? reasonText)
    {
        var test = await LoadAsync(orderTestId);
        var rule = _policy.Ensure(LisEntities.OrderTest, TestActions.DeleteResult, test.Status, $"Тест {test.TestCode}");
        var result = test.Result ?? throw new ConflictException("Результат відсутній");
        // B3: видалення — лише з причиною (код + текст)
        var reason = ResultCorrectionReasons.Require(reasonCode, reasonText, "видалення результату");
        _db.ResultHistory.Add(new LabResultHistory
        {
            OrderTestId = test.Id, ResultId = result.Id, Version = result.Version, Action = "DELETED", NumericValue = result.NumericValue, StringValue = result.StringValue, Flag = result.Flag,
            ActorId = _current.EmployeeId, Comment = reason.Text, SnapshotJson = Snapshot(result), ReasonCode = reason.Code, ReasonText = reason.Text,
            Source = HistorySource(result),
            RawMessageId = result.RawMessageId, MeasuredAt = result.MeasuredAt, ReportText = result.ReportText
        });
        _db.Results.Remove(result);
        test.Result = null;
        test.Status = rule.ToStatus!;
        _state.RecomputeReopen(test.Order!);
        _audit.Log("RESULT_DELETED", "lab_test_result", result.Id, new { result.NumericValue, result.StringValue, result.Flag, result.InstrumentValue, result.RawMessageId }, new { reason.Code }, reason.Text ?? ResultCorrectionReasons.NameOf(reason.Code));
        await _db.SaveChangesAsync();
        await RecalculateOrderAsync(test.OrderId, new List<string>());
        return await RowAsync(test.Id);
    }

    public async Task<WorklistRowDto> AssignAnalyzerAsync(string orderTestId, string? analyzerId)
    {
        var test = await LoadAsync(orderTestId);
        _policy.Ensure(LisEntities.OrderTest, TestActions.AssignAnalyzer, test.Status, $"Тест {test.TestCode}");
        if (analyzerId != null && !await _db.Analyzers.AnyAsync(a => a.Id == analyzerId)) throw NotFoundException.For("Аналізатор", analyzerId);
        var before = test.AssignedAnalyzerId;
        test.AssignedAnalyzerId = analyzerId;
        if (analyzerId != null && test.Status == OrderTestStatuses.Pending) test.Status = OrderTestStatuses.InAnalysis;
        _audit.Log("ASSIGN_ANALYZER", "lab_order_test", test.Id, new { analyzerId = before }, new { analyzerId });
        await _db.SaveChangesAsync();
        return await RowAsync(test.Id);
    }

    public async Task<WorklistRowDto> TransitionAsync(string orderTestId, string action, string? comment)
    {
        return action.ToUpperInvariant() switch
        {
            TestActions.Verify => await VerifyAsync(orderTestId, new VerifyRequest { Comment = comment }),
            TestActions.Reject => await RejectAsync(orderTestId, comment ?? ""),
            TestActions.Rerun => await RerunAsync(orderTestId, comment),
            TestActions.Reopen => await ReopenAsync(orderTestId, comment),
            TestActions.DeleteResult => await DeleteResultAsync(orderTestId, null, comment),
            TestActions.StartAnalysis => await StartAnalysisAsync(orderTestId),
            _ => throw new ValidationException($"Невідома дія '{action}' для тесту")
        };
    }

    public async Task<WorklistRowDto> StartAnalysisAsync(string orderTestId)
    {
        var test = await LoadAsync(orderTestId);
        var rule = _policy.Ensure(LisEntities.OrderTest, TestActions.StartAnalysis, test.Status, $"Тест {test.TestCode}");
        var wasRerun = test.Status == OrderTestStatuses.Rerun;
        test.Status = rule.ToStatus!;
        // FR-TND-034: ручна передача на аналізатор — теж початок аналітичного процесу (якщо ще не зафіксований коннектором)
        if (test.AnalysisStartedAt == null || wasRerun) { test.AnalysisStartedAt = DateTime.UtcNow; test.AnalysisStartSource = AnalysisStartSources.Dispatch; }
        _audit.Log("START_ANALYSIS", "lab_order_test", test.Id, null, new { test.Status });
        await _db.SaveChangesAsync();
        return await RowAsync(test.Id);
    }

    /// <summary>Автор розрахованого значення в історії (не прилад і не працівник).</summary>
    private const string CalcActor = "SYSTEM:CALC";

    /// <summary>Джерело значення для події історії: INSTRUMENT | MANUAL | CORRECTION | CALCULATED.</summary>
    private static string HistorySource(LabTestResult r)
        => r.IsCalculated ? "CALCULATED" : r.IsCorrected ? "CORRECTION" : r.RawMessageId != null && r.AnalyzerId != null ? "INSTRUMENT" : "MANUAL";

    /// <summary>
    /// B4: історія показника — «Хто / Дія / Причина / Джерело»; без службових дублів (SUPERSEDED). Хронологічно від нового до старого.
    /// Для виправлення — значення, яке передав прилад (остання подія приладу перед виправленням).
    /// </summary>
    public async Task<List<ResultHistoryDto>> HistoryAsync(string orderTestId)
    {
        if (!await _db.OrderTests.AnyAsync(t => t.Id == orderTestId)) throw NotFoundException.For("Тест замовлення", orderTestId);
        var rows = await _db.ResultHistory.AsNoTracking().Where(h => h.OrderTestId == orderTestId && h.Action != "SUPERSEDED").ToListAsync();
        rows = rows.OrderByDescending(h => h.At).ThenByDescending(h => h.Version).ToList();
        var employeeIds = rows.Select(h => h.ActorId).Where(a => a != null && !a.StartsWith("SYSTEM:")).Distinct().ToList();
        var names = employeeIds.Count == 0 ? new Dictionary<string, string?>() : await _db.Employees.AsNoTracking().Where(e => employeeIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Caption);
        var analyzerIds = rows.Select(h => h.ActorId).Where(a => a != null && a.StartsWith("SYSTEM:")).Select(a => a!.Substring(7)).Where(a => a.Length > 0).Distinct().ToList();
        var analyzers = analyzerIds.Count == 0 ? new Dictionary<string, string>() : await _db.Analyzers.AsNoTracking().Where(a => analyzerIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.Name);
        var current = await _db.Results.AsNoTracking().Where(r => r.OrderTestId == orderTestId).Select(r => r.InstrumentValue).FirstOrDefaultAsync();

        // значення приладу на момент кожного виправлення
        var instrumentAt = new Dictionary<string, string?>();
        string? lastInstrument = null;
        foreach (var h in Enumerable.Reverse(rows))
        {
            if (h.Action is "ENTERED" or "CORRECTED" && h.Source == "INSTRUMENT") lastInstrument = HistoryValueText(h);
            else if (h.Action == "DELETED") lastInstrument = null;
            if (h.Action == "CORRECTED" && h.Source == "CORRECTION" && h.ReasonCode != null) instrumentAt[h.Id] = lastInstrument ?? current;
        }

        return rows.Select(h =>
        {
            var kind = ActorKindOf(h);
            var actor = kind switch
            {
                "EMPLOYEE" => names.GetValueOrDefault(h.ActorId!) ?? "—",
                "INSTRUMENT" => h.ActorId == null ? "Прилад" : "Прилад: " + (analyzers.GetValueOrDefault(h.ActorId.Substring(7)) ?? h.ActorId.Substring(7)),
                _ => h.ActorId == CalcActor ? "Розрахунок" : "Система"
            };
            return new ResultHistoryDto
            {
                Id = h.Id, Version = h.Version, Action = h.Action, ActionLabel = ActionLabel(h.Action, h.Source, kind, h.ReasonCode != null), NumericValue = h.NumericValue, StringValue = h.StringValue,
                ReportText = h.ReportText, Flag = h.Flag, ActorId = h.ActorId, ActorName = actor, ActorKind = kind, At = h.At, MeasuredAt = h.MeasuredAt, Comment = h.Comment,
                MethodCode = h.MethodCode, ReasonCode = h.ReasonCode, ReasonName = ResultCorrectionReasons.NameOf(h.ReasonCode), ReasonText = h.ReasonText, Source = h.Source, SourceLabel = SourceLabel(h.Source), RawMessageId = h.RawMessageId,
                InstrumentValue = instrumentAt.GetValueOrDefault(h.Id)
            };
        }).ToList();
    }

    /// <summary>EMPLOYEE — працівник; INSTRUMENT — прилад (SYSTEM:&lt;analyzerId&gt;); SYSTEM — розрахунок, автоматичне розведення, службові дії.</summary>
    private static string ActorKindOf(LabResultHistory h)
    {
        if (h.ActorId == null) return h.Source == "INSTRUMENT" && h.Action is "ENTERED" or "CORRECTED" ? "INSTRUMENT" : "SYSTEM";
        if (!h.ActorId.StartsWith("SYSTEM:")) return "EMPLOYEE";
        return h.ActorId is CalcActor or "SYSTEM:AUTO_DILUTION" or "SYSTEM:" ? "SYSTEM" : "INSTRUMENT";
    }

    private static string? HistoryValueText(LabResultHistory h)
        => h.NumericValue.HasValue ? h.NumericValue.Value.ToString("0.######", CultureInfo.InvariantCulture) : h.StringValue;

    private static string ActionLabel(string action, string? source, string actorKind, bool hasReason) => action switch
    {
        "ENTERED" => source == "CALCULATED" ? "Розраховано" : actorKind == "INSTRUMENT" ? "Введено приладом" : "Введено вручну",
        "CORRECTED" => source == "CALCULATED" ? "Перераховано"
            : actorKind == "INSTRUMENT" ? "Повторна передача приладу"
            : hasReason ? "Виправлено вручну"
            : actorKind == "EMPLOYEE" ? "Змінено вручну (без зміни значення)" : "Змінено",
        "VERIFIED" => "Верифіковано",
        "AUTO_VERIFIED" => "Автоверифіковано",
        "REJECTED" => "Відхилено",
        "REOPENED" => "Повернуто в роботу",
        "RERUN" => "Повтор",
        "DELETED" => "Видалено",
        "ANNULLED" => "Анульовано",
        "FLAG_OVERRIDDEN" => "Змінено прапорець",
        _ => action
    };

    private static string? SourceLabel(string? source) => source switch { "INSTRUMENT" => "Прилад", "MANUAL" => "Вручну", "CORRECTION" => "Виправлено", "CALCULATED" => "Розрахунок", _ => null };

    public static IReadOnlyList<ResultCorrectionReason> CorrectionReasons() => ResultCorrectionReasons.All;

    /// <summary>Повторна спроба автоверифікації для вказаних (або всіх RESULTED) тестів.</summary>
    public async Task<object> AutoVerifyAsync(List<string>? ids)
    {
        ids = (ids ?? new List<string>()).Where(i => !string.IsNullOrWhiteSpace(i)).Distinct().ToList();
        if (ids.Count == 0) throw new ValidationException("Оберіть результати для перевірки", new Dictionary<string, string[]> { ["orderTestIds"] = new[] { "Оберіть результати для перевірки" } }) { Code = "SELECTION_REQUIRED" };
        var q = RowQuery().Where(t => t.Result != null && (t.Status == OrderTestStatuses.Resulted || t.Status == OrderTestStatuses.NeedsReview) && ids.Contains(t.Id));
        var now = DateTime.UtcNow;
        int ok = 0, attention = 0;
        var tests = await q.ToListAsync();
        var verified = new List<string>();
        var blocked = new List<object>();
        foreach (var t in tests)
        {
            var r = t.Result!;
            var locked = await IsLockedOutAsync(r.AnalyzerId ?? t.AssignedAnalyzerId, t.TestCode);
            var calib = await CalibrationService.CheckAsync(_db, r.AnalyzerId ?? t.AssignedAnalyzerId, t.TestCode);
            string? implausible = null;
            if (r.NumericValue.HasValue && t.Test != null)
            {
                var siblings = await _db.Results.AsNoTracking().Where(x => x.OrderTest!.OrderId == t.OrderId && x.OrderTestId != t.Id && x.NumericValue != null && x.OrderTest.Status != OrderTestStatuses.Rejected)
                    .Select(x => new { x.OrderTest!.TestCode, x.NumericValue }).ToListAsync();
                var check = PlausibilityChecker.Check(t.Test.Code, r.NumericValue.Value, siblings.GroupBy(x => x.TestCode).ToDictionary(g => g.Key, g => g.First().NumericValue!.Value));
                if (!check.IsPlausible) implausible = check.Summary;
            }
            var hasPerformer = (r.PerformerId ?? t.PerformerId) != null;
            var unverifiedInputs = r.IsCalculated ? UnverifiedInputCodes(t.Order!, t, r.CalcInputsJson) : new List<string>();
            var decision = AutoVerificationEngine.Evaluate(new AutoVerificationInput
            {
                Flag = r.Flag, AnalyzerFlags = r.AnalyzerFlags, DeltaAlert = r.DeltaAlert, RequiresManualVerification = (t.Test?.RequiresManualVerification ?? false) || hasPerformer || unverifiedInputs.Count > 0,
                ManualVerificationReason = (t.Test?.RequiresManualVerification ?? false) ? "Показник у довіднику вимагає ручної верифікації лікарем"
                    : unverifiedInputs.Count > 0 ? UnverifiedInputsMessage(unverifiedInputs) : "Призначено виконавця (спеціаліста) — результат верифікує лікар",
                HasActiveLockout = locked, HasValue = r.NumericValue.HasValue || !string.IsNullOrEmpty(r.StringValue),
                ImplausibleReason = implausible ?? (calib.IsProblem ? calib.Message : null),
                SampleQualityDefect = SampleQualityDefects(t.Sample)
            });
            var auto = await ApplyPolicyAsync(t, r, decision, now);
            if (r.PrecheckStatus == Core.Clinical.PrecheckStatuses.Ok) ok++; else if (r.PrecheckStatus != null) attention++;
            if (auto)
            {
                t.Status = OrderTestStatuses.AutoVerified; r.IsAutoVerified = true; r.VerifiedAt = DateTime.UtcNow; r.AutoVerifyBlockReason = null;
                await _release.ReleaseVerifiedTestAsync(t, t.Order!);
                _db.ResultHistory.Add(new LabResultHistory { OrderTestId = t.Id, ResultId = r.Id, Version = r.Version, Action = "AUTO_VERIFIED", NumericValue = r.NumericValue, Flag = r.Flag, ActorId = _current.EmployeeId, VerificationMode = VerificationModes.AutoRules });
                _state.RecomputeCompletion(t.Order!);
                verified.Add(t.Id);
                _db.EnqueueRegistration(RegistrationJournalEngine.ResultSource, t.Id, _current);
            }
            else if (r.AutoVerifyBlockReason != null) blocked.Add(new { id = t.Id, t.TestCode, reason = r.AutoVerifyBlockReason });
        }
        _audit.Log("AUTOVERIFY_BATCH", "lab_order_test", null, null, new { verified = verified.Count, blocked = blocked.Count });
        await _db.SaveChangesAsync();
        if (verified.Count > 0) CriticalAlertSignal.Raise();
        return new { evaluated = tests.Count, ok, attention, autoVerified = verified.Count, verified = verified.Count, verifiedIds = verified, blocked };
    }
}
