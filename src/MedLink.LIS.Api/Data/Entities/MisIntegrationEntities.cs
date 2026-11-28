using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

public static class ReferralContexts
{
    public const string Ambulatory = "AMBULATORY", Inpatient = "INPATIENT";
    public static readonly string[] All = { Ambulatory, Inpatient };
    public static string Label(string? c) => c switch { Ambulatory => "Амбулаторія", Inpatient => "Стаціонар", _ => "—" };
}

public static class ReferralSources
{
    public const string Inpatient = "INPATIENT", Polyclinic = "POLYCLINIC", Ehealth = "EHEALTH", Partner = "PARTNER", Other = "OTHER";
    public static readonly string[] All = { Inpatient, Polyclinic, Ehealth, Partner, Other };
    public static string Label(string s) => s switch
    {
        Inpatient => "Стаціонар", Polyclinic => "Поліклініка", Ehealth => "Е-направлення ЄСОЗ", Partner => "Клініка-партнер", _ => "Інше"
    };

    public static string Of(LabOrder o) =>
        o.ReferralType == ReferralTypes.Ehealth ? Ehealth
        : o.ReferralType == ReferralTypes.ExternalClinic ? Partner
        : o.ReferralContext == ReferralContexts.Inpatient ? Inpatient
        : o.ReferralType == ReferralTypes.Internal ? Polyclinic
        : Other;
}

public static class SelectionModes
{
    public const string Fixed = "FIXED", Selectable = "SELECTABLE", SelectableAny = "SELECTABLE_ANY";
    public static readonly string[] All = { Fixed, Selectable, SelectableAny };
    public static string Label(string m) => m switch
    {
        Fixed => "Фіксований склад", Selectable => "Лікар обирає (є обов'язкові)", _ => "Лікар обирає довільно"
    };
}

public static class SelectionSources
{
    public const string ReferringDoctor = "REFERRING_DOCTOR", Registrar = "REGISTRAR", LabDoctor = "LAB_DOCTOR", Fixed = "FIXED";
}

public static class Readiness
{
    public const string Unmapped = "UNMAPPED", NoEquipment = "NO_EQUIPMENT", Partial = "PARTIAL", Ready = "READY";
    public static string Label(string r) => r switch
    {
        Unmapped => "Не співставлено", NoEquipment => "Немає обладнання", Partial => "Частково", _ => "Готово"
    };
}

public static class RoutingStatuses
{
    public const string Proposed = "PROPOSED", Routed = "ROUTED", NoEquipment = "NO_EQUIPMENT", SendOut = "SENDOUT", Manual = "MANUAL";
}

public static class RoutingEvents
{
    public const string Propose = "PROPOSE", Change = "CHANGE", Confirm = "CONFIRM", Reroute = "REROUTE", Route = "ROUTE";
}

public static class MisEvents
{
    public const string Received = "RECEIVED", Collected = "COLLECTED", ResultReady = "RESULT_READY", Completed = "COMPLETED", Cancelled = "CANCELLED",
        CriticalResult = "CRITICAL_RESULT", ItemIndicatorsChanged = "ITEM_INDICATORS_CHANGED", CatalogChanged = "CATALOG_CHANGED",
        Rejected = "REJECTED", Query = "QUERY", StageChanged = "STAGE_CHANGED", AdditionalStudyOrdered = "ADDITIONAL_STUDY_ORDERED",
        ResultPreliminary = "RESULT_PRELIMINARY", ResultFinal = "RESULT_FINAL", Addendum = "ADDENDUM",
        /// <summary>Анульовано виданий результат (FR-GAP-011): МІС/ЕМК має позначити його недійсним.</summary>
        ResultAnnulled = "RESULT_ANNULLED",
        /// <summary>Вхідна подія: відповідь лікаря-направника на запит уточнення (FR-PAT-002); у МІС не надсилається.</summary>
        QueryAnswer = "QUERY_ANSWER",
        /// <summary>Перехідний період SMED-8714: візит у кабінеті «Патологоанатомічне відділення» SimplexMED (FR-PAT-009).</summary>
        SimplexVisit = "SIMPLEX_VISIT",
        /// <summary>Значення верифікованих і виданих показників лабораторного замовлення МІС (FR-MIS-040); вимкнено, поки Lab:MedLink:ResultValues:Enabled=false.</summary>
        ResultValues = "RESULT_VALUES",
        /// <summary>Виправлені значення вже переданих показників (повторна верифікація, зміна прапорця лікарем): те саме тіло, що RESULT_VALUES, плюс причина.</summary>
        ResultCorrected = "RESULT_CORRECTED",
        /// <summary>Лабораторія відбракувала пробу направлення МІС (FR-MIS-042).</summary>
        SampleRejected = "SAMPLE_REJECTED",
        /// <summary>Змінився довідник ЛІС (тип і коди без значень норм): МІС оновлює свої довідники (FR-MIS-044).</summary>
        DictionaryChanged = "DICTIONARY_CHANGED",
        /// <summary>Замовлення перейшло в статус «Виконується» (FR-MIS-045).</summary>
        InProgress = "IN_PROGRESS";

    public static string Label(string e) => e switch
    {
        Received => "Прийнято в роботу", Collected => "Матеріал отримано", ResultReady => "Результат готовий", Completed => "Направлення виконано", Cancelled => "Скасовано",
        CriticalResult => "Критичний результат", ItemIndicatorsChanged => "Змінено показники", CatalogChanged => "Змінено каталог", Rejected => "Відхилено", Query => "Запит лікаря",
        StageChanged => "Змінено етап", AdditionalStudyOrdered => "Призначено додаткове дослідження", ResultPreliminary => "Попередній результат", ResultFinal => "Остаточний результат", Addendum => "Доповнення", ResultAnnulled => "Результат анульовано",
        QueryAnswer => "Відповідь направника", SimplexVisit => "Візит у кабінеті SimplexMED",
        ResultValues => "Значення результатів", ResultCorrected => "Виправлені значення результатів", SampleRejected => "Пробу відбраковано", DictionaryChanged => "Змінено довідник", InProgress => "Виконується", _ => e
    };
}

public static class AnalyzerKinds
{
    public const string Analyzer = "ANALYZER", Manual = "MANUAL";
}

public static class AnalyzerServiceStatuses
{
    public const string Active = "ACTIVE", Maintenance = "MAINTENANCE", Retired = "RETIRED";
    /// <summary>Ремонт і «списано» (паспорт приладу, FR-GAP-032.1). Ремонт — як ТО (кандидат недоступний), списаний — поза маршрутизацією.</summary>
    public const string Repair = "REPAIR", WrittenOff = "WRITTEN_OFF";
    public static readonly string[] All = { Active, Maintenance, Repair, Retired, WrittenOff };
    /// <summary>Статуси, у яких прилад не бере участі в маршрутизації взагалі.</summary>
    public static readonly string[] OutOfService = { Retired, WrittenOff };
    public static string Label(string s) => s switch
    {
        Active => "В роботі", Maintenance => "Технічне обслуговування", Repair => "Ремонт", Retired => "Виведено з експлуатації", WrittenOff => "Списано", _ => s
    };
}

[Table("lab_ehealth_intervention")]
public class LabEhealthIntervention : TenantEntity
{
    [MaxLength(64)] public string Code { get; set; } = "";
    [MaxLength(128)] public string CodeSystem { get; set; } = "eHealth/ICPC2/process";
    [MaxLength(512)] public string Name { get; set; } = "";
    [MaxLength(64)] public string Category { get; set; } = "laboratory_procedure";
    [MaxLength(32)] public string? ServiceGroup { get; set; }
    public bool IsActive { get; set; } = true;
    [MaxLength(32)] public string? SourceVersion { get; set; }
    public DateTime? SyncedOn { get; set; }
}

[Table("lab_intervention_map")]
public class LabInterventionMap : TenantEntity
{
    [MaxLength(64)] public string InterventionId { get; set; } = "";
    [MaxLength(64)] public string? ProfileId { get; set; }
    [MaxLength(16)] public string IndicatorSelectionMode { get; set; } = SelectionModes.Selectable;
    public int MinSelected { get; set; } = 1;
    [MaxLength(16)] public string Readiness { get; set; } = Entities.Readiness.Unmapped;
    public bool IsPathology { get; set; }
    public bool IsActive { get; set; } = true;
    [MaxLength(512)] public string? Note { get; set; }

    [ForeignKey(nameof(InterventionId))] public LabEhealthIntervention? Intervention { get; set; }
    [ForeignKey(nameof(ProfileId))] public LabTestProfile? Profile { get; set; }
    public List<LabInterventionMapTest> Tests { get; set; } = new();
}

[Table("lab_intervention_map_test")]
public class LabInterventionMapTest : TenantEntity
{
    [MaxLength(64)] public string MapId { get; set; } = "";
    [MaxLength(64)] public string TestId { get; set; } = "";
    public bool IsDefault { get; set; } = true;
    public bool IsRequired { get; set; }
    public int DisplayOrder { get; set; }

    [ForeignKey(nameof(MapId))] public LabInterventionMap? Map { get; set; }
    [ForeignKey(nameof(TestId))] public LabTestDefinition? Test { get; set; }
}

[Table("lab_analyzer_service")]
public class LabAnalyzerService : TenantEntity
{
    [MaxLength(64)] public string AnalyzerId { get; set; } = "";
    [MaxLength(64)] public string ProfileId { get; set; } = "";
    public bool IsEnabled { get; set; } = true;
    public int Priority { get; set; } = 1;
    public int AvgTatMinutes { get; set; } = 30;
    public int? BiomaterialTypeId { get; set; }
    [MaxLength(512)] public string? Note { get; set; }

    [ForeignKey(nameof(AnalyzerId))] public LabAnalyzer? Analyzer { get; set; }
    [ForeignKey(nameof(ProfileId))] public LabTestProfile? Profile { get; set; }
}

[Table("lab_order_item")]
public class LabOrderItem : TenantEntity
{
    [MaxLength(64)] public string OrderId { get; set; } = "";
    [MaxLength(64)] public string? InterventionId { get; set; }
    [MaxLength(64)] public string? InterventionCode { get; set; }
    [MaxLength(512)] public string? InterventionName { get; set; }
    [MaxLength(64)] public string? ProfileId { get; set; }
    [MaxLength(32)] public string SelectionSource { get; set; } = SelectionSources.ReferringDoctor;
    [MaxLength(16)] public string SelectionMode { get; set; } = SelectionModes.Selectable;
    [MaxLength(16)] public string Status { get; set; } = "ACTIVE";
    [MaxLength(64)] public string? EhealthServiceRequestId { get; set; }
    public int? PackageItemNo { get; set; }
    public bool IsCito { get; set; }
    [MaxLength(1024)] public string? Comment { get; set; }
    public int DisplayOrder { get; set; }

    [ForeignKey(nameof(OrderId))] public LabOrder? Order { get; set; }
    [ForeignKey(nameof(InterventionId))] public LabEhealthIntervention? Intervention { get; set; }
    [ForeignKey(nameof(ProfileId))] public LabTestProfile? Profile { get; set; }
    public List<LabOrderItemIndicator> Indicators { get; set; } = new();
}

[Table("lab_order_item_indicator")]
public class LabOrderItemIndicator : TenantEntity
{
    [MaxLength(64)] public string ItemId { get; set; } = "";
    [MaxLength(64)] public string TestId { get; set; } = "";
    [MaxLength(64)] public string TestCode { get; set; } = "";
    public bool IsRequired { get; set; }
    public bool IsSelected { get; set; } = true;
    public bool IsAutoAdded { get; set; }
    [MaxLength(32)] public string? SelectedBy { get; set; }
    public DateTime? SelectedOn { get; set; }
    [MaxLength(64)] public string? OrderTestId { get; set; }

    [ForeignKey(nameof(ItemId))] public LabOrderItem? Item { get; set; }
}

[Table("lab_routing_log")]
public class LabRoutingLog : TenantEntity
{
    [MaxLength(64)] public string OrderTestId { get; set; } = "";
    [MaxLength(64)] public string? OrderId { get; set; }
    [MaxLength(64)] public string? TestCode { get; set; }
    [MaxLength(16)] public string Event { get; set; } = "ROUTE";
    public string? CandidatesJson { get; set; }
    [MaxLength(64)] public string? FromAnalyzerId { get; set; }
    [MaxLength(64)] public string? AnalyzerId { get; set; }
    [MaxLength(64)] public string? Rule { get; set; }
    [MaxLength(16)] public string RoutedBy { get; set; } = "AUTO";
    [MaxLength(512)] public string? Reason { get; set; }
    [MaxLength(64)] public string? ActorId { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
}

[Table("lab_mis_event_log")]
public class LabMisEventLog : TenantEntity
{
    [MaxLength(64)] public string? OrderId { get; set; }
    [MaxLength(64)] public string? MisReferralId { get; set; }
    [MaxLength(64)] public string Event { get; set; } = "";
    public string? Payload { get; set; }
    [MaxLength(16)] public string Status { get; set; } = "QUEUED";
    public int Attempts { get; set; }
    [MaxLength(1024)] public string? LastError { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
    public DateTime? NextAttemptAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public int? HttpStatus { get; set; }
    [MaxLength(96)] public string? LockedBy { get; set; }
    public DateTime? LockedUntil { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

[Table("lab_service_package")]
public class LabServicePackage : TenantEntity
{
    [MaxLength(64)] public string Code { get; set; } = "";
    [MaxLength(256)] public string Name { get; set; } = "";
    [MaxLength(16)] public string Context { get; set; } = "ANY";
    [MaxLength(256)] public string? Purpose { get; set; }
    public bool IsCito { get; set; }
    public string ItemsJson { get; set; } = "[]";
    [MaxLength(32)] public string? SourceVersion { get; set; }
    public DateTime? SyncedOn { get; set; }
    public bool IsActive { get; set; } = true;
}
