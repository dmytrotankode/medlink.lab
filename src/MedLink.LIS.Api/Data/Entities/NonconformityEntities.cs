// Журнал невідповідностей і коригувальних дій (CAPA): ISO 15189 §7.5 (невідповідна робота) і §8.7 (коригувальні дії), FR-GAP-034.
// Один реєстр для ручних записів і автоматичних (відбраковка пробірки, блокування приладу за ВКЯ). Історія змін стану — в lab_audit_log.
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

/// <summary>[ЛІС] Невідповідність: що виявлено, на якому етапі, негайна корекція, причина, коригувальна дія (CAPA), перевірка результативності.</summary>
[Table("lab_nonconformity")]
public class LabNonconformity : TenantEntity
{
    /// <summary>Номер у журналі організації (типово NC-{yy}-{00000}, нумератор lab_nonconformity_number).</summary>
    [MaxLength(32)] public string Number { get; set; } = "";
    public DateTime DetectedAt { get; set; } = DateTime.UtcNow;
    /// <summary>Хто виявив (org_employee); для автоматичних — співробітник, що виконав дію (порожньо — система/коннектор).</summary>
    [MaxLength(64)] public string? DetectedById { get; set; }
    /// <summary>MANUAL | SAMPLE_REJECTION | QC_LOCKOUT | COMPLAINT | EQA | EQUIPMENT | OTHER (NonconformitySources).</summary>
    [MaxLength(32)] public string Source { get; set; } = NonconformitySources.Manual;
    /// <summary>PREANALYTICAL | ANALYTICAL | POSTANALYTICAL | MANAGEMENT (NonconformityStages).</summary>
    [MaxLength(32)] public string Stage { get; set; } = NonconformityStages.Analytical;
    /// <summary>LOW | MEDIUM | HIGH | CRITICAL (NonconformitySeverities).</summary>
    [MaxLength(16)] public string Severity { get; set; } = NonconformitySeverities.Medium;
    [MaxLength(4000)] public string Description { get; set; } = "";

    // зв'язки (без зовнішніх ключів: запис журналу переживає видалення замовлення, пробірки чи блокування)
    [MaxLength(64)] public string? OrderId { get; set; }
    [MaxLength(64)] public string? SampleId { get; set; }
    [MaxLength(64)] public string? SampleBarcode { get; set; }
    [MaxLength(64)] public string? AnalyzerId { get; set; }
    [MaxLength(64)] public string? TestCode { get; set; }
    /// <summary>Блокування приладу за ВКЯ (lab_analyzer_lockout), з якого створено запис.</summary>
    [MaxLength(64)] public string? LockoutId { get; set; }
    /// <summary>
    /// Ключ автоматичної реєстрації (ідемпотентність, унікальний разом із source): QC_LOCKOUT — id блокування;
    /// SAMPLE_REJECTION — «id пробірки:штрихкод» (одна відбраковка; після заміни пробірки штрихкод новий). Для ручних — порожньо.
    /// </summary>
    [MaxLength(160)] public string? SourceRef { get; set; }

    /// <summary>Негайна корекція — що зроблено одразу.</summary>
    [MaxLength(4000)] public string? ImmediateCorrection { get; set; }
    [MaxLength(4000)] public string? RootCause { get; set; }
    /// <summary>Коригувальна дія (CAPA).</summary>
    [MaxLength(4000)] public string? CorrectiveAction { get; set; }
    [MaxLength(64)] public string? ResponsibleId { get; set; }
    public DateTime? DueDate { get; set; }

    /// <summary>OPEN → IN_PROGRESS → ACTION_TAKEN → VERIFIED_EFFECTIVE | CLOSED_INEFFECTIVE (→ IN_PROGRESS); CANCELLED (NonconformityStatuses).</summary>
    [MaxLength(24)] public string Status { get; set; } = NonconformityStatuses.Open;
    /// <summary>Висновок перевірки результативності коригувальної дії.</summary>
    [MaxLength(4000)] public string? EffectivenessNote { get; set; }
    [MaxLength(64)] public string? VerifiedById { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public DateTime? ClosedAt { get; set; }

    // --- розширення FR-GAP-034.1…034.5 (хвиля reports) ---
    /// <summary>Категорія (11 значень, NonconformityCategories): PREANALYTICAL, ANALYTICAL, POSTANALYTICAL, QC, EQA, EQUIPMENT, REAGENT, COMPLAINT, IT, PERSONNEL, OTHER.</summary>
    [MaxLength(24)] public string? Category { get; set; }
    /// <summary>Етап процесу (7 значень, NonconformityProcessSteps): ORDERING, COLLECTION, TRANSPORT, RECEPTION, TESTING, VERIFICATION, REPORTING.</summary>
    [MaxLength(24)] public string? ProcessStep { get; set; }
    /// <summary>Підрозділ (tn_division).</summary>
    [MaxLength(64)] public string? DivisionId { get; set; }
    /// <summary>Пов'язаний результат (lab_test_result).</summary>
    [MaxLength(64)] public string? ResultId { get; set; }
    /// <summary>Інший пов'язаний об'єкт: раунд ЗОЯ, подія приладу, виправлення (тип:id).</summary>
    [MaxLength(160)] public string? RelatedRef { get; set; }
    /// <summary>Вплив на вже видані результати: YES | NO | UNKNOWN.</summary>
    [MaxLength(8)] public string? ImpactOnIssued { get; set; }
    /// <summary>Метод аналізу причин: FIVE_WHYS | ISHIKAWA | OTHER.</summary>
    [MaxLength(16)] public string? AnalysisMethod { get; set; }
    /// <summary>Категорія Ішікави: PERSONNEL | METHOD | EQUIPMENT | MATERIALS | ENVIRONMENT | MEASUREMENT.</summary>
    [MaxLength(16)] public string? IshikawaCategory { get; set; }
    /// <summary>Ризик повторення: LOW | MEDIUM | HIGH.</summary>
    [MaxLength(8)] public string? RecurrenceRisk { get; set; }
    /// <summary>Рішення «потрібна коригувальна дія»: null — ще не вирішено; false — з обґрунтуванням ActionNotRequiredReason.</summary>
    public bool? ActionRequired { get; set; }
    [MaxLength(2000)] public string? ActionNotRequiredReason { get; set; }
    /// <summary>Планова дата перевірки результативності (типово через 2 місяці після виконання дій).</summary>
    public DateTime? EffectivenessCheckDue { get; set; }
    /// <summary>Кількість однакових подій, згрупованих у запис (відбраковки з однією причиною на пункті за добу).</summary>
    public int OccurrenceCount { get; set; } = 1;
}

public static class NonconformityCategories
{
    public const string Preanalytical = "PREANALYTICAL", Analytical = "ANALYTICAL", Postanalytical = "POSTANALYTICAL", Qc = "QC", Eqa = "EQA", Equipment = "EQUIPMENT",
        Reagent = "REAGENT", Complaint = "COMPLAINT", It = "IT", Personnel = "PERSONNEL", Other = "OTHER";
    public static readonly string[] All = { Preanalytical, Analytical, Postanalytical, Qc, Eqa, Equipment, Reagent, Complaint, It, Personnel, Other };
    public static string Label(string? s) => s switch
    {
        Preanalytical => "Преаналітика", Analytical => "Аналітика", Postanalytical => "Постаналітика", Qc => "ВКЯ", Eqa => "ЗОЯ", Equipment => "Обладнання",
        Reagent => "Реагенти / постачальник", Complaint => "Скарга", It => "ІТ", Personnel => "Персонал", Other => "Інше", null => "", _ => s
    };
    /// <summary>Типова категорія за джерелом (для автоматичних записів і старих записів без категорії).</summary>
    public static string FromSource(string source, string stage) => source switch
    {
        NonconformitySources.SampleRejection => Preanalytical, NonconformitySources.QcLockout => Qc, NonconformitySources.Complaint => Complaint,
        NonconformitySources.Eqa or NonconformitySources.EqaFailure => Eqa, NonconformitySources.Equipment or NonconformitySources.EquipmentIncident => Equipment,
        NonconformitySources.Comparability => Analytical, NonconformitySources.ResultCorrection => Postanalytical,
        _ => stage switch { NonconformityStages.Preanalytical => Preanalytical, NonconformityStages.Postanalytical => Postanalytical, NonconformityStages.Analytical => Analytical, _ => Other }
    };
}

public static class NonconformityProcessSteps
{
    public const string Ordering = "ORDERING", Collection = "COLLECTION", Transport = "TRANSPORT", Reception = "RECEPTION", Testing = "TESTING", Verification = "VERIFICATION", Reporting = "REPORTING";
    public static readonly string[] All = { Ordering, Collection, Transport, Reception, Testing, Verification, Reporting };
    public static string Label(string? s) => s switch
    {
        Ordering => "Замовлення", Collection => "Забір", Transport => "Транспортування", Reception => "Приймання", Testing => "Дослідження", Verification => "Верифікація", Reporting => "Видача", null => "", _ => s
    };
    /// <summary>Етап (4 значення) за кроком процесу.</summary>
    public static string StageOf(string step) => step switch
    {
        Ordering or Collection or Transport or Reception => NonconformityStages.Preanalytical, Testing => NonconformityStages.Analytical, _ => NonconformityStages.Postanalytical
    };
}

public static class NonconformityAnalysis
{
    public static readonly string[] Impacts = { "YES", "NO", "UNKNOWN" };
    public static readonly string[] Methods = { "FIVE_WHYS", "ISHIKAWA", "OTHER" };
    public static readonly string[] IshikawaCategories = { "PERSONNEL", "METHOD", "EQUIPMENT", "MATERIALS", "ENVIRONMENT", "MEASUREMENT" };
    public static readonly string[] Risks = { "LOW", "MEDIUM", "HIGH" };
    public static string ImpactLabel(string? s) => s switch { "YES" => "Так", "NO" => "Ні", "UNKNOWN" => "Невідомо", _ => "" };
    public static string MethodLabel(string? s) => s switch { "FIVE_WHYS" => "5 «чому»", "ISHIKAWA" => "Діаграма Ішікави", "OTHER" => "Інший", _ => "" };
    public static string IshikawaLabel(string? s) => s switch
    {
        "PERSONNEL" => "Персонал", "METHOD" => "Метод", "EQUIPMENT" => "Обладнання", "MATERIALS" => "Матеріали", "ENVIRONMENT" => "Середовище", "MEASUREMENT" => "Вимірювання", _ => ""
    };
    public static string RiskLabel(string? s) => s switch { "LOW" => "Низький", "MEDIUM" => "Середній", "HIGH" => "Високий", _ => "" };
}

public static class NonconformitySources
{
    public const string Manual = "MANUAL", SampleRejection = "SAMPLE_REJECTION", QcLockout = "QC_LOCKOUT", Complaint = "COMPLAINT", Eqa = "EQA", Equipment = "EQUIPMENT", Other = "OTHER",
        ResultCorrection = "RESULT_CORRECTION", Comparability = "COMPARABILITY", EquipmentIncident = "EQUIPMENT_INCIDENT", EqaFailure = "EQA_FAILURE";
    public static readonly string[] All = { Manual, SampleRejection, QcLockout, Complaint, Eqa, Equipment, Other, ResultCorrection, Comparability, EquipmentIncident, EqaFailure };
    /// <summary>Джерела, які реєструє лише система (вручну не обираються).</summary>
    public static readonly string[] Automatic = { SampleRejection, QcLockout, ResultCorrection, Comparability, EquipmentIncident, EqaFailure };
    public static string Label(string s) => s switch
    {
        Manual => "Вручну", SampleRejection => "Відбраковка зразка", QcLockout => "Блокування за ВКЯ", Complaint => "Скарга",
        Eqa => "Зовнішня оцінка якості (EQA)", Equipment => "Обладнання", Other => "Інше", ResultCorrection => "Виправлення результату після видачі",
        Comparability => "Неприйнятна зіставність приладів", EquipmentIncident => "Інцидент приладу з впливом на результати", EqaFailure => "Незадовільний результат ЗОЯ", _ => s
    };
}

public static class NonconformityStages
{
    public const string Preanalytical = "PREANALYTICAL", Analytical = "ANALYTICAL", Postanalytical = "POSTANALYTICAL", Management = "MANAGEMENT";
    public static readonly string[] All = { Preanalytical, Analytical, Postanalytical, Management };
    public static string Label(string s) => s switch
    {
        Preanalytical => "Преаналітичний", Analytical => "Аналітичний", Postanalytical => "Постаналітичний", Management => "Система менеджменту", _ => s
    };
}

public static class NonconformitySeverities
{
    public const string Low = "LOW", Medium = "MEDIUM", High = "HIGH", Critical = "CRITICAL";
    public static readonly string[] All = { Low, Medium, High, Critical };
    public static string Label(string s) => s switch { Low => "Низька", Medium => "Середня", High => "Висока", Critical => "Критична", _ => s };
    /// <summary>Типовий строк виконання коригувальної дії, днів.</summary>
    public static int DefaultDueDays(string s) => s switch { Critical => 1, High => 7, Medium => 14, _ => 30 };
}

public static class NonconformityStatuses
{
    public const string Open = "OPEN", InProgress = "IN_PROGRESS", ActionTaken = "ACTION_TAKEN", VerifiedEffective = "VERIFIED_EFFECTIVE",
        ClosedIneffective = "CLOSED_INEFFECTIVE", Cancelled = "CANCELLED";
    public static readonly string[] All = { Open, InProgress, ActionTaken, VerifiedEffective, ClosedIneffective, Cancelled };
    /// <summary>Незакриті: рахуються як відкриті й можуть бути простроченими.</summary>
    public static readonly string[] Active = { Open, InProgress, ActionTaken };
    /// <summary>Закриті: запис більше не редагується (CLOSED_INEFFECTIVE можна повторно відкрити).</summary>
    public static readonly string[] Closed = { VerifiedEffective, ClosedIneffective, Cancelled };

    /// <summary>Дозволені переходи стану.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Transitions = new Dictionary<string, string[]>
    {
        [Open] = new[] { InProgress, ActionTaken, Cancelled },
        [InProgress] = new[] { ActionTaken, Cancelled },
        [ActionTaken] = new[] { VerifiedEffective, ClosedIneffective, InProgress },
        [ClosedIneffective] = new[] { InProgress },
        [VerifiedEffective] = Array.Empty<string>(),
        [Cancelled] = Array.Empty<string>()
    };

    public static string[] AllowedFrom(string status) => Transitions.TryGetValue(status, out var to) ? to : Array.Empty<string>();

    public static string Label(string s) => s switch
    {
        Open => "Відкрита", InProgress => "В роботі", ActionTaken => "Дію виконано", VerifiedEffective => "Результативна (закрита)",
        ClosedIneffective => "Нерезультативна", Cancelled => "Скасована", _ => s
    };
}
