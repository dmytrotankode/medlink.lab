// Розширений ВКЯ і ЗОЯ (ISO 15189 §7.3.7): довідник TEa, мітки подій на карті, невизначеність калібратора, електронні підписи,
// програми/раунди/результати ЗОЯ, альтернативна оцінка, зіставність приладів, верифікація/валідація методик.
// FR-QC-010…016, FR-TL-001…007, FR-GAP-033, FR-GAP-042.
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;

namespace MedLink.LIS.Api.Data.Entities;

/// <summary>[ЛІС] Допустима загальна похибка (TEa) показника, з версіями: одне чинне значення (valid_to = null) на показник/пару «прилад + показник».</summary>
[Table("lab_qc_tea")]
public class LabQcTea : TenantEntity
{
    [MaxLength(64)] public string TestCode { get; set; } = "";
    /// <summary>Прилад (необов'язково) — TEa для пари «прилад + показник» має пріоритет над загальною.</summary>
    [MaxLength(64)] public string? AnalyzerId { get; set; }
    public double TeaPct { get; set; }
    /// <summary>Абсолютна межа в одиницях показника (для низьких концентрацій береться більша з двох).</summary>
    public double? TeaAbs { get; set; }
    [MaxLength(64)] public string? Unit { get; set; }
    /// <summary>CLIA_2024 | RILIBAK | EFLM_BV_OPTIMAL | EFLM_BV_DESIRABLE | EFLM_BV_MINIMUM | MANUFACTURER | OWN (TeaSources).</summary>
    [MaxLength(32)] public string Source { get; set; } = TeaSources.Own;
    public DateTime ValidFrom { get; set; } = DateTime.UtcNow;
    /// <summary>Кінець дії версії; null — чинне значення.</summary>
    public DateTime? ValidTo { get; set; }
    public DateTime ApprovedAt { get; set; } = DateTime.UtcNow;
    [MaxLength(64)] public string? ApprovedById { get; set; }
    [MaxLength(256)] public string? ApprovedByName { get; set; }
    [MaxLength(1024)] public string? Comment { get; set; }
}

public static class TeaSources
{
    public const string Clia2024 = "CLIA_2024", Rilibak = "RILIBAK", EflmOptimal = "EFLM_BV_OPTIMAL", EflmDesirable = "EFLM_BV_DESIRABLE", EflmMinimum = "EFLM_BV_MINIMUM", Manufacturer = "MANUFACTURER", Own = "OWN";
    public static readonly string[] All = { Clia2024, Rilibak, EflmOptimal, EflmDesirable, EflmMinimum, Manufacturer, Own };
    public static string Label(string s) => s switch
    {
        Clia2024 => "CLIA 2024", Rilibak => "RiliBÄK", EflmOptimal => "EFLM БВ — оптимальна", EflmDesirable => "EFLM БВ — бажана", EflmMinimum => "EFLM БВ — мінімальна",
        Manufacturer => "Вимога виробника", Own => "Власна", _ => s
    };
}

/// <summary>
/// [ЛІС] Мітка події на карті ВКЯ (FR-QC-016, FR-GAP-032.5): вручну або з іншого модуля (журнал ТО приладу тощо) через QcEventService.RegisterAsync.
/// Калібрування, розблокування lockout, зміна лоту реагенту й контролю беруться з власних журналів і тут не дублюються.
/// </summary>
[Table("lab_qc_event")]
public class LabQcEvent : TenantEntity
{
    [MaxLength(64)] public string AnalyzerId { get; set; } = "";
    /// <summary>Показник; null — подія стосується всіх показників приладу.</summary>
    [MaxLength(64)] public string? TestCode { get; set; }
    /// <summary>MAINTENANCE | REPAIR | SOFTWARE_UPDATE | CALIBRATION | REAGENT_LOT_CHANGE | CONTROL_LOT_CHANGE | LOCKOUT_RESOLVED | OTHER (QcEventTypes).</summary>
    [MaxLength(32)] public string EventType { get; set; } = QcEventTypes.Other;
    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;
    [MaxLength(1024)] public string Description { get; set; } = "";
    [MaxLength(64)] public string? PerformedById { get; set; }
    [MaxLength(256)] public string? PerformedByName { get; set; }
    /// <summary>Модуль-джерело (MANUAL, EQUIPMENT…) і посилання на запис джерела — для ідемпотентності.</summary>
    [MaxLength(32)] public string Source { get; set; } = "MANUAL";
    [MaxLength(160)] public string? SourceRef { get; set; }
}

public static class QcEventTypes
{
    public const string Maintenance = "MAINTENANCE", Repair = "REPAIR", SoftwareUpdate = "SOFTWARE_UPDATE", Calibration = "CALIBRATION",
        ReagentLotChange = "REAGENT_LOT_CHANGE", ControlLotChange = "CONTROL_LOT_CHANGE", LockoutResolved = "LOCKOUT_RESOLVED", LockoutStarted = "LOCKOUT", Other = "OTHER";
    public static readonly string[] Manual = { Maintenance, Repair, SoftwareUpdate, Calibration, ReagentLotChange, ControlLotChange, Other };
    public static string Label(string s) => s switch
    {
        Maintenance => "Технічне обслуговування", Repair => "Ремонт", SoftwareUpdate => "Оновлення ПЗ", Calibration => "Калібрування",
        ReagentLotChange => "Зміна лоту реагенту", ControlLotChange => "Зміна лоту контролю", LockoutResolved => "Розблокування", LockoutStarted => "Блокування", Other => "Інше", _ => s
    };
}

/// <summary>[ЛІС] Невизначеність калібратора з сертифіката виробника (FR-QC-013): розширена U і коефіцієнт k для лоту калібратора.</summary>
[Table("lab_qc_calibrator_uncertainty")]
public class LabQcCalibratorUncertainty : TenantEntity
{
    [MaxLength(64)] public string AnalyzerId { get; set; } = "";
    [MaxLength(64)] public string TestCode { get; set; } = "";
    [MaxLength(64)] public string CalibratorLot { get; set; } = "";
    [MaxLength(256)] public string? CalibratorName { get; set; }
    /// <summary>Розширена невизначеність з сертифіката, %.</summary>
    public double ExpandedUncertaintyPct { get; set; }
    public double CoverageK { get; set; } = 2;
    [MaxLength(256)] public string? CertificateRef { get; set; }
    public DateTime ValidFrom { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// [ЛІС] Електронний підпис співробітника в документі якості (FR-GAP-042): ПІБ, посада, час, значення підпису
/// і SHA-256 знімка документа на момент підпису. Без КЕП — для внутрішніх документів.
/// </summary>
[Table("lab_qc_signature")]
public class LabQcSignature : TenantEntity
{
    /// <summary>LOCKOUT_PROTOCOL | UNCERTAINTY_REPORT | SIGMA_REPORT | EQA_ROUND | EQA_ANNUAL_REPORT | COMPARABILITY | METHOD_VALIDATION | LOT_CHANGE | QC_REPORT | JOURNAL (QcSignatureDocuments).</summary>
    [MaxLength(32)] public string DocumentType { get; set; } = "";
    [MaxLength(64)] public string DocumentId { get; set; } = "";
    /// <summary>PERFORMED | REVIEWED | APPROVED.</summary>
    [MaxLength(16)] public string Meaning { get; set; } = "PERFORMED";
    [MaxLength(64)] public string EmployeeId { get; set; } = "";
    [MaxLength(256)] public string FullName { get; set; } = "";
    [MaxLength(256)] public string? Position { get; set; }
    [MaxLength(32)] public string? LabRole { get; set; }
    public DateTime SignedAt { get; set; } = DateTime.UtcNow;
    /// <summary>SHA-256 (hex) знімка документа, який підписано.</summary>
    [MaxLength(64)] public string ContentHash { get; set; } = "";
    [MaxLength(512)] public string? Comment { get; set; }
}

public static class QcSignatureDocuments
{
    public const string LockoutProtocol = "LOCKOUT_PROTOCOL", UncertaintyReport = "UNCERTAINTY_REPORT", SigmaReport = "SIGMA_REPORT", EqaRound = "EQA_ROUND",
        EqaAnnualReport = "EQA_ANNUAL_REPORT", Comparability = "COMPARABILITY", MethodValidation = "METHOD_VALIDATION", LotChange = "LOT_CHANGE", QcReport = "QC_REPORT", Journal = "JOURNAL";
    public static readonly string[] All = { LockoutProtocol, UncertaintyReport, SigmaReport, EqaRound, EqaAnnualReport, Comparability, MethodValidation, LotChange, QcReport, Journal };
    public static readonly string[] Meanings = { "PERFORMED", "REVIEWED", "APPROVED" };
    public static string MeaningLabel(string m) => m switch { "PERFORMED" => "Виконав", "REVIEWED" => "Перевірив", "APPROVED" => "Затвердив", _ => m };
}

// ------------------------------------------------------------------ ЗОЯ

/// <summary>[ЛІС] Програма зовнішньої оцінки якості (FR-TL-001).</summary>
[Table("lab_eqa_program")]
public class LabEqaProgram : TenantEntity
{
    [MaxLength(256)] public string Provider { get; set; } = "";
    [MaxLength(256)] public string Name { get; set; } = "";
    /// <summary>Номер учасника (lab ID у провайдера).</summary>
    [MaxLength(64)] public string? ParticipantId { get; set; }
    [MaxLength(128)] public string? ContractNumber { get; set; }
    public DateTime? PeriodFrom { get; set; }
    public DateTime? PeriodTo { get; set; }
    public int RoundsPerYear { get; set; } = 4;
    [MaxLength(256)] public string? ContactPerson { get; set; }
    [MaxLength(256)] public string? CertificateFileName { get; set; }
    [MaxLength(128)] public string? CertificateContentType { get; set; }
    public byte[]? CertificateContent { get; set; }
    /// <summary>Створювати CAPA і для повторного сумнівного результату (FR-TL-004).</summary>
    public bool CapaOnRepeatedQuestionable { get; set; }
    public bool IsActive { get; set; } = true;

    public List<LabEqaAnalyte> Analytes { get; set; } = new();
}

/// <summary>[ЛІС] Аналіт програми ЗОЯ: показник ЛІС, прилад, метод, одиниці провайдера й коефіцієнт перерахунку.</summary>
[Table("lab_eqa_analyte")]
public class LabEqaAnalyte : TenantEntity
{
    [MaxLength(64)] public string ProgramId { get; set; } = "";
    [MaxLength(64)] public string TestCode { get; set; } = "";
    [MaxLength(64)] public string? AnalyzerId { get; set; }
    [MaxLength(128)] public string? ProviderAnalyteCode { get; set; }
    [MaxLength(256)] public string? Method { get; set; }
    [MaxLength(64)] public string? ProviderUnit { get; set; }
    /// <summary>Значення провайдера × коефіцієнт = значення в одиницях ЛІС.</summary>
    public double ConversionFactor { get; set; } = 1;

    [ForeignKey(nameof(ProgramId))] public LabEqaProgram? Program { get; set; }
}

/// <summary>[ЛІС] Раунд ЗОЯ (FR-TL-002): OPEN → SUBMITTED → EVALUATED → CLOSED.</summary>
[Table("lab_eqa_round")]
public class LabEqaRound : TenantEntity
{
    [MaxLength(64)] public string ProgramId { get; set; } = "";
    [MaxLength(64)] public string RoundNumber { get; set; } = "";
    public DateTime ReceivedAt { get; set; } = DateTime.UtcNow;
    public DateTime DueAt { get; set; }
    /// <summary>OPEN | SUBMITTED | EVALUATED | CLOSED (EqaRoundStatuses).</summary>
    [MaxLength(16)] public string Status { get; set; } = EqaRoundStatuses.Open;
    public DateTime? SubmittedAt { get; set; }
    [MaxLength(64)] public string? SubmittedById { get; set; }
    public DateTime? ClosedAt { get; set; }
    [MaxLength(64)] public string? ClosedById { get; set; }
    /// <summary>Обґрунтування «не потребує дій» лікаря-лаборанта для закриття з відкритою CAPA (FR-TL-004).</summary>
    [MaxLength(2000)] public string? NoActionJustification { get; set; }
    [MaxLength(1024)] public string? Comment { get; set; }

    [ForeignKey(nameof(ProgramId))] public LabEqaProgram? Program { get; set; }
    public List<LabEqaSample> Samples { get; set; } = new();
}

public static class EqaRoundStatuses
{
    public const string Open = "OPEN", Submitted = "SUBMITTED", Evaluated = "EVALUATED", Closed = "CLOSED";
    public static string Label(string s) => s switch { Open => "Відкритий", Submitted => "Подано провайдеру", Evaluated => "Оцінено", Closed => "Закритий", _ => s };
}

/// <summary>[ЛІС] Зразок ЗОЯ — службовий зразок без пацієнта (власний нумератор штрихкодів); не входить у статистику обсягів, TAT, фінанси, МІС/ЄСОЗ.</summary>
[Table("lab_eqa_sample")]
public class LabEqaSample : TenantEntity
{
    [MaxLength(64)] public string RoundId { get; set; } = "";
    /// <summary>Код зразка провайдера.</summary>
    [MaxLength(64)] public string SampleCode { get; set; } = "";
    /// <summary>Штрихкод ЛІС (нумератор lab_eqa_sample_barcode, EQA-{yy}-{00000}).</summary>
    [MaxLength(32)] public string Barcode { get; set; } = "";

    [ForeignKey(nameof(RoundId))] public LabEqaRound? Round { get; set; }
}

/// <summary>[ЛІС] Результат зразка ЗОЯ за аналітом і його оцінка (FR-TL-003).</summary>
[Table("lab_eqa_result")]
public class LabEqaResult : TenantEntity
{
    [MaxLength(64)] public string RoundId { get; set; } = "";
    [MaxLength(64)] public string SampleId { get; set; } = "";
    [MaxLength(64)] public string AnalyteId { get; set; } = "";
    [MaxLength(64)] public string TestCode { get; set; } = "";
    [MaxLength(64)] public string? AnalyzerId { get; set; }
    /// <summary>Наш результат в одиницях ЛІС.</summary>
    public double? MeasuredValue { get; set; }
    /// <summary>CONNECTOR | MANUAL.</summary>
    [MaxLength(16)] public string? ValueSource { get; set; }
    public DateTime? MeasuredAt { get; set; }
    // звіт провайдера (в одиницях ЛІС, після перерахунку)
    public double? AssignedValue { get; set; }
    public double? SigmaPt { get; set; }
    public double? LowerLimit { get; set; }
    public double? UpperLimit { get; set; }
    public double? PeerMean { get; set; }
    public double? PeerSd { get; set; }
    public int? Participants { get; set; }
    [MaxLength(16)] public string? ProviderEvaluation { get; set; }
    // розрахунок
    public double? ZScore { get; set; }
    public double? Sdi { get; set; }
    public double? DeviationPct { get; set; }
    public double? TeaPct { get; set; }
    public bool? WithinTea { get; set; }
    /// <summary>SATISFACTORY | QUESTIONABLE | UNSATISFACTORY | PENDING.</summary>
    [MaxLength(16)] public string Evaluation { get; set; } = "PENDING";
    [MaxLength(16)] public string? EvaluationBasis { get; set; }
    public DateTime? EvaluatedAt { get; set; }
    [MaxLength(64)] public string? NonconformityId { get; set; }

    [ForeignKey(nameof(SampleId))] public LabEqaSample? Sample { get; set; }
    [ForeignKey(nameof(AnalyteId))] public LabEqaAnalyte? Analyte { get; set; }
}

/// <summary>[ЛІС] Альтернативна оцінка без програми ЗОЯ (FR-TL-005, ISO 15189 7.3.7.3).</summary>
[Table("lab_eqa_alternative")]
public class LabEqaAlternative : TenantEntity
{
    [MaxLength(64)] public string TestCode { get; set; } = "";
    [MaxLength(64)] public string? AnalyzerId { get; set; }
    /// <summary>SAMPLE_EXCHANGE | ARCHIVED_RETEST | REFERENCE_METHOD | CLINICAL_CORRELATION.</summary>
    [MaxLength(32)] public string AssessmentType { get; set; } = "SAMPLE_EXCHANGE";
    /// <summary>План: частота (напр. «раз на 6 місяців»).</summary>
    [MaxLength(128)] public string? PlanFrequency { get; set; }
    [MaxLength(256)] public string? Partner { get; set; }
    public DateTime PerformedAt { get; set; } = DateTime.UtcNow;
    /// <summary>Критерій прийнятності, % (типово TEa/2); текст критерію — у Criterion.</summary>
    public double? CriterionPct { get; set; }
    [MaxLength(512)] public string? Criterion { get; set; }
    /// <summary>[{ code, ourValue, referenceValue }]</summary>
    public string SamplesJson { get; set; } = "[]";
    /// <summary>ACCEPTABLE | NOT_ACCEPTABLE | null (не завершено).</summary>
    [MaxLength(16)] public string? Conclusion { get; set; }
    [MaxLength(2000)] public string? Comment { get; set; }
    [MaxLength(64)] public string? NonconformityId { get; set; }

    [NotMapped]
    public List<AlternativeSample> Samples
    {
        get => JsonSerializer.Deserialize<List<AlternativeSample>>(SamplesJson, JsonOpts) ?? new();
        set => SamplesJson = JsonSerializer.Serialize(value, JsonOpts);
    }
    internal static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);
}

public sealed class AlternativeSample
{
    public string Code { get; set; } = "";
    public double? OurValue { get; set; }
    public double? ReferenceValue { get; set; }
}

/// <summary>[ЛІС] Дослідження зіставності результатів між приладами/методами (FR-TL-006, ISO 15189 7.3.7.4).</summary>
[Table("lab_comparability_study")]
public class LabComparabilityStudy : TenantEntity
{
    [MaxLength(64)] public string TestCode { get; set; } = "";
    /// <summary>Порівняльний (референтний) прилад; інші — у AnalyzerIdsJson.</summary>
    [MaxLength(64)] public string ReferenceAnalyzerId { get; set; } = "";
    public string AnalyzerIdsJson { get; set; } = "[]";
    /// <summary>PERIODIC | VALIDATION | AFTER_REPAIR | AFTER_REAGENT_CHANGE.</summary>
    [MaxLength(32)] public string Kind { get; set; } = "PERIODIC";
    /// <summary>Періодичність, місяців (типово 6).</summary>
    public int PeriodMonths { get; set; } = 6;
    public int PlannedSamples { get; set; } = 5;
    [MaxLength(128)] public string? ConcentrationRange { get; set; }
    /// <summary>Критерій прийнятності |% різниці|; null — TEa/2 з довідника.</summary>
    public double? CriterionPct { get; set; }
    public DateTime PlannedAt { get; set; } = DateTime.UtcNow;
    public DateTime? PerformedAt { get; set; }
    /// <summary>PLANNED | ACCEPTABLE | NOT_ACCEPTABLE.</summary>
    [MaxLength(16)] public string Status { get; set; } = "PLANNED";
    [MaxLength(2000)] public string? ConclusionComment { get; set; }
    [MaxLength(64)] public string? NonconformityId { get; set; }

    [NotMapped]
    public List<string> AnalyzerIds
    {
        get => JsonSerializer.Deserialize<List<string>>(AnalyzerIdsJson) ?? new();
        set => AnalyzerIdsJson = JsonSerializer.Serialize(value);
    }
}

/// <summary>[ЛІС] Значення зразка дослідження зіставності на одному приладі (вручну або з результатів ЛІС за штрихкодом).</summary>
[Table("lab_comparability_value")]
public class LabComparabilityValue : TenantEntity
{
    [MaxLength(64)] public string StudyId { get; set; } = "";
    [MaxLength(64)] public string SampleLabel { get; set; } = "";
    [MaxLength(64)] public string AnalyzerId { get; set; } = "";
    public double Value { get; set; }
    /// <summary>MANUAL | LIS_RESULT.</summary>
    [MaxLength(16)] public string ValueSource { get; set; } = "MANUAL";
    [MaxLength(64)] public string? ResultId { get; set; }
}

/// <summary>[ЛІС] Верифікація/валідація методики або лоту реагенту перед введенням у роботу (FR-GAP-033, ISO 15189 7.3.2/7.3.3).</summary>
[Table("lab_method_validation")]
public class LabMethodValidation : TenantEntity
{
    /// <summary>VERIFICATION (стандартна методика) | VALIDATION (власна/модифікована).</summary>
    [MaxLength(16)] public string Kind { get; set; } = "VERIFICATION";
    /// <summary>NEW_METHOD | NEW_ANALYZER | NEW_REAGENT_LOT | AFTER_REPAIR | MODIFICATION.</summary>
    [MaxLength(32)] public string Subject { get; set; } = "NEW_METHOD";
    [MaxLength(64)] public string TestCode { get; set; } = "";
    [MaxLength(64)] public string? AnalyzerId { get; set; }
    [MaxLength(64)] public string? ReagentLotId { get; set; }
    [MaxLength(256)] public string? MethodName { get; set; }
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }
    /// <summary>[{ parameter, measured, acceptance, unit, comparison: LE|GE, passed }]</summary>
    public string ParametersJson { get; set; } = "[]";
    [MaxLength(64)] public string? ComparabilityStudyId { get; set; }
    /// <summary>IN_PROGRESS | ACCEPTED | REJECTED.</summary>
    [MaxLength(16)] public string Status { get; set; } = "IN_PROGRESS";
    [MaxLength(2000)] public string? Conclusion { get; set; }

    [NotMapped]
    public List<ValidationParameter> Parameters
    {
        get => JsonSerializer.Deserialize<List<ValidationParameter>>(ParametersJson, LabEqaAlternative.JsonOpts) ?? new();
        set => ParametersJson = JsonSerializer.Serialize(value, LabEqaAlternative.JsonOpts);
    }
}

public sealed class ValidationParameter
{
    /// <summary>REPEATABILITY_CV | INTERMEDIATE_CV | BIAS | LINEARITY | LOD | LOQ | CARRYOVER | REFERENCE_INTERVAL | COMPARISON | OTHER.</summary>
    public string Parameter { get; set; } = "";
    public string? Label { get; set; }
    public double? Measured { get; set; }
    public double? Acceptance { get; set; }
    public string? Unit { get; set; }
    /// <summary>LE — вимірене ≤ критерію (CV, bias); GE — ≥ критерію (r, % у межах).</summary>
    public string Comparison { get; set; } = "LE";
    public bool? Passed { get; set; }
}

/// <summary>[ЛІС] Реєстр ризиків методики ВКЯ (FR-TND-031): ризик, ймовірність, наслідки, заходи.</summary>
[Table("lab_qc_risk")]
public class LabQcRisk : TenantEntity
{
    [MaxLength(64)] public string TestCode { get; set; } = "";
    [MaxLength(64)] public string? AnalyzerId { get; set; }
    [MaxLength(1024)] public string Risk { get; set; } = "";
    /// <summary>Ймовірність 1 (рідко) … 5 (майже завжди).</summary>
    public int Probability { get; set; } = 1;
    /// <summary>Наслідки для пацієнта 1 (незначні) … 5 (критичні).</summary>
    public int Severity { get; set; } = 1;
    [MaxLength(1024)] public string? Consequences { get; set; }
    [MaxLength(2000)] public string? Measures { get; set; }
    [MaxLength(64)] public string? OwnerId { get; set; }
    /// <summary>OPEN | MITIGATED | ACCEPTED | CLOSED.</summary>
    [MaxLength(16)] public string Status { get; set; } = "OPEN";
    public DateTime? ReviewDate { get; set; }
    [NotMapped] public int Score => Probability * Severity;
}
