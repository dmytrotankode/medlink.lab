// Робочий процес: замовлення, проби, тести, результати, історія, панічні дзвінки, батчі
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;

namespace MedLink.LIS.Api.Data.Entities;

public static class OrderStatuses
{
    public const string New = "NEW", Collected = "COLLECTED", InTransit = "IN_TRANSIT", Received = "RECEIVED",
        InProgress = "IN_PROGRESS", PartiallyCompleted = "PARTIALLY_COMPLETED", Completed = "COMPLETED", Released = "RELEASED", Cancelled = "CANCELLED", Rejected = "REJECTED";
    public static readonly string[] Terminal = { Cancelled, Rejected };
    /// <summary>Статуси, у яких триває робота з результатами.</summary>
    public static readonly string[] Working = { InProgress, PartiallyCompleted };
    public static readonly string[] All = { New, Collected, InTransit, Received, InProgress, PartiallyCompleted, Completed, Released, Cancelled, Rejected };
}

public static class SampleStatuses
{
    public const string Pending = "PENDING", Collected = "COLLECTED", InTransit = "IN_TRANSIT", Received = "RECEIVED",
        Processing = "PROCESSING", Stored = "STORED", Disposed = "DISPOSED", Rejected = "REJECTED";
}

/// <summary>Типи направлень на лабораторне дослідження (FR-REF-001).</summary>
public static class ReferralTypes
{
    /// <summary>Електронне направлення ЕСОЗ (ehe_incoming_medical_referral).</summary>
    public const string Ehealth = "EHEALTH";
    /// <summary>Паперове направлення (ehe_paper_medical_referral).</summary>
    public const string Paper = "PAPER";
    /// <summary>Внутрішнє — лікар закладу (org_employee).</summary>
    public const string Internal = "INTERNAL";
    /// <summary>Клініка-партнер / сторонній заклад.</summary>
    public const string ExternalClinic = "EXTERNAL_CLINIC";
    /// <summary>Самозвернення пацієнта.</summary>
    public const string Self = "SELF";
    public static readonly string[] All = { Ehealth, Paper, Internal, ExternalClinic, Self };
    public static string Label(string t) => t switch
    {
        Ehealth => "Е-направлення", Paper => "Паперове направлення", Internal => "Внутрішнє", ExternalClinic => "Клініка-партнер", _ => "Самозвернення"
    };
}

public static class OrderTestStatuses
{
    public const string Pending = "PENDING", InAnalysis = "IN_ANALYSIS", Resulted = "RESULTED", NeedsReview = "NEEDS_REVIEW",
        AutoVerified = "AUTO_VERIFIED", Verified = "VERIFIED", Rejected = "REJECTED", Rerun = "RERUN",
        /// <summary>Відправлено на виконання в зовнішню лабораторію, очікується результат.</summary>
        SentOut = "SENT_OUT";
    public static readonly string[] Final = { AutoVerified, Verified, Rejected };
    public static readonly string[] VerifiedAny = { AutoVerified, Verified };
    public static readonly string[] AllowsResultEntry = { Pending, InAnalysis, Resulted, NeedsReview, Rerun, SentOut };
}

[Table("lab_order")]
public class LabOrder : TenantEntity
{
    [MaxLength(32)] public string OrderNumber { get; set; } = "";
    [MaxLength(64)] public string PatientId { get; set; } = "";
    [MaxLength(64)] public string? DoctorId { get; set; }
    public string? DepartmentId { get; set; }
    public DateTime OrderDatetime { get; set; } = DateTime.UtcNow;
    [MaxLength(32)] public string Status { get; set; } = OrderStatuses.New;
    public bool IsUrgentCito { get; set; }
    /// <summary>Анонімне (кодоване) замовлення (FR-GAP-004, напр. анонімне тестування на ВІЛ): пацієнт скрізь показується кодом,
    /// усі тести замовлення — конфіденційні, сповіщення пацієнту не надсилаються, у кабінеті пацієнта замовлення немає (видача лише за кодом).</summary>
    public bool IsAnonymous { get; set; }
    /// <summary>Код анонімного пацієнта A-{рр}-{00000} (нумератор lab_anonymous_code); видається при створенні замовлення.</summary>
    [MaxLength(32)] public string? AnonymousCode { get; set; }
    /// <summary>FR-GAP-004.5: хеш одноразового PIN видачі кодованого результату (SHA-256 із сіллю = id замовлення); сам PIN показується лише при реєстрації.</summary>
    [MaxLength(128)] public string? AnonymousPinHash { get; set; }
    public int AnonymousPinFailures { get; set; }
    /// <summary>Видачу заблоковано після 5 невдалих спроб — до розблокування лікарем-лаборантом.</summary>
    public DateTime? AnonymousPinLockedAt { get; set; }
    /// <summary>Коли кодований результат видано за кодом і PIN (PIN після цього недійсний).</summary>
    public DateTime? AnonymousIssuedAt { get; set; }
    /// <summary>Згенерований PIN (лише в пам'яті — для відповіді на створення; не зберігається).</summary>
    [NotMapped] public string? IssuedPin { get; set; }
    /// <summary>Введено заднім числом після простою ЛІС (FR-TL-023): фактичний час забору в пробах, позначка «введено після простою».</summary>
    public bool IsBackdated { get; set; }
    [MaxLength(512)] public string? BackdatedReason { get; set; }
    [MaxLength(64)] public string? EhealthReferralId { get; set; }
    public string? ClinicalNotes { get; set; }
    // Клінічний контекст для каскаду норм
    public bool IsPregnant { get; set; }
    public int? PregnancyWeek { get; set; }
    [MaxLength(32)] public string? MenstrualPhase { get; set; }
    [MaxLength(16)] public string? Icd10Code { get; set; }
    public decimal TotalPrice { get; set; }
    [MaxLength(64)] public string? CreatedById { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime? ReleasedAt { get; set; }
    [MaxLength(64)] public string? ReleasedById { get; set; }
    [MaxLength(128)] public string? VerifyToken { get; set; }
    [MaxLength(512)] public string? CancelReason { get; set; }
    [MaxLength(64)] public string? CancelReasonCode { get; set; }
    [MaxLength(64)] public string? RepeatOfOrderId { get; set; }
    /// <summary>Тип направлення (FR-REF-001): EHEALTH | PAPER | INTERNAL | EXTERNAL_CLINIC | SELF.</summary>
    [MaxLength(16)] public string ReferralType { get; set; } = ReferralTypes.Self;
    /// <summary>Паперове направлення MedLink (ehe_paper_medical_referral).</summary>
    [MaxLength(64)] public string? PaperReferralId { get; set; }
    /// <summary>Заклад-направник (для EXTERNAL_CLINIC/PAPER без картки контрагента).</summary>
    [MaxLength(256)] public string? ReferrerOrganizationName { get; set; }
    [MaxLength(16)] public string? ReferrerOrganizationEdrpou { get; set; }
    /// <summary>ПІБ лікаря-направника поза закладом.</summary>
    [MaxLength(256)] public string? ReferrerDoctorName { get; set; }
    /// <summary>Номер направлення в системі направника (клініки-партнера).</summary>
    [MaxLength(64)] public string? ReferrerNumber { get; set; }
    // --- Оплата (FR-GAP-060) ---
    /// <summary>Основний платник замовлення (lab_payer).</summary>
    [MaxLength(64)] public string? PayerId { get; set; }
    /// <summary>Поліс пацієнта, за яким застосовано страхову програму ([MedLink-new] mis_patient_insurance).</summary>
    [MaxLength(64)] public string? PatientInsuranceId { get; set; }
    /// <summary>Номер полісу на момент замовлення (знімок для документів).</summary>
    [MaxLength(64)] public string? InsurancePolicyNumber { get; set; }
    /// <summary>Номер гарантійного листа / погодження страхової.</summary>
    [MaxLength(64)] public string? AuthorizationNumber { get; set; }
    public decimal PayerAmount { get; set; }
    public decimal PatientAmount { get; set; }
    public decimal PaidAmount { get; set; }
    /// <summary>Знижка на частку пацієнта (FR-BIL-001), грн — уже враховано в PatientAmount.</summary>
    public decimal DiscountAmount { get; set; }
    /// <summary>Сума понад ліміт страхової програми (річний / на звернення), перенесена на пацієнта (FR-BIL-001), грн.</summary>
    public decimal LimitExcessAmount { get; set; }
    /// <summary>Медичний висновок MedLink (mis_diagnostic_report), створений при видачі.</summary>
    [MaxLength(64)] public string? DiagnosticReportId { get; set; }
    public string? RequesterId { get; set; }
    [MaxLength(16)] public string? ReferralContext { get; set; }
    [MaxLength(64)] public string? MisReferralId { get; set; }
    [MaxLength(64)] public string? MisReferralNumber { get; set; }
    [MaxLength(64)] public string? MisHospitalizationId { get; set; }
    [MaxLength(256)] public string? RequestingDepartmentName { get; set; }
    [MaxLength(32)] public string? Ward { get; set; }
    [MaxLength(32)] public string? Room { get; set; }
    [MaxLength(32)] public string? Bed { get; set; }
    public DateTime? PlannedCollectionAt { get; set; }
    [MaxLength(64)] public string? PackageCode { get; set; }
    [MaxLength(256)] public string? PackageName { get; set; }
    public bool PackageChangedByDoctor { get; set; }
    [MaxLength(16)] public string DistributionStatus { get; set; } = "NONE";
    [MaxLength(64)] public string? DistributedById { get; set; }
    public DateTime? DistributedAt { get; set; }
    [MaxLength(32)] public string EhealthStatus { get; set; } = "NOT_SENT";
    public DateTime? PublishedAt { get; set; }
    public bool PublishPending { get; set; }
    [MaxLength(16)] public string? LabDepartment { get; set; }
    [MaxLength(16)] public string? PathologyKind { get; set; }
    [MaxLength(64)] public string? MisOperationId { get; set; }
    [MaxLength(32)] public string? CaseNo { get; set; }
    /// <summary>Строк SLA: патоморфологія — від прийому справи; CITO КДЛ — від замовлення до видачі (CitoSla, FR-REG-004).</summary>
    public DateTime? SlaDueAt { get; set; }
    /// <summary>CITO КДЛ: момент, коли фоновий прохід зафіксував порушення SLA й повідомив завідувача (один раз на замовлення).</summary>
    public DateTime? SlaBreachedAt { get; set; }
    /// <summary>CITO КДЛ: норматив хвилин, за яким встановлено SlaDueAt (довідник lab_cito_sla_rule).</summary>
    public int? SlaMinutes { get; set; }

    [ForeignKey(nameof(PatientId))] public OrdPatient? Patient { get; set; }
    [ForeignKey(nameof(RequesterId))] public OrdRequester? Requester { get; set; }
    [ForeignKey(nameof(DiagnosticReportId))] public MisDiagnosticReport? DiagnosticReport { get; set; }
    [ForeignKey(nameof(PaperReferralId))] public EhePaperMedicalReferral? PaperReferral { get; set; }
    [ForeignKey(nameof(PayerId))] public LabPayer? Payer { get; set; }
    public List<LabOrderCharge> Charges { get; set; } = new();
    [ForeignKey(nameof(DoctorId))] public OrgEmployee? Doctor { get; set; }
    [ForeignKey(nameof(DepartmentId))] public TnDivision? Department { get; set; }
    [ForeignKey(nameof(EhealthReferralId))] public EheIncomingMedicalReferral? Referral { get; set; }
    public List<LabOrderItem> Items { get; set; } = new();
    public List<LabOrderSample> Samples { get; set; } = new();
    public List<LabOrderTest> Tests { get; set; } = new();
}

[Table("ord_order_identifier")]
public class OrdOrderIdentifier : AuditableEntity, ITenantScoped
{
    [Key] public string Id { get; set; } = UuidV7.New();
    public string TenantId { get; set; } = "";
    [MaxLength(64)] public string OrderId { get; set; } = "";
    [MaxLength(128)] public string System { get; set; } = "";
    [MaxLength(256)] public string Value { get; set; } = "";

    [ForeignKey(nameof(OrderId))] public LabOrder? Order { get; set; }
}

[Table("ord_requester")]
public class OrdRequester : AuditableEntity, ITenantScoped
{
    [Key] public string Id { get; set; } = UuidV7.New();
    public string TenantId { get; set; } = "";
    [MaxLength(256)] public string Name { get; set; } = "";
    [MaxLength(256)] public string? Organization { get; set; }
    [Column("identifiers", TypeName = "jsonb")] public string Identifiers { get; set; } = "[]";
}

[Table("lab_order_sample")]
public class LabOrderSample : TenantEntity
{
    [MaxLength(64)] public string OrderId { get; set; } = "";
    [MaxLength(32)] public string Barcode { get; set; } = "";
    [MaxLength(64)] public string? ExternalBarcode { get; set; }
    public DateTime? ExternalBarcodeAt { get; set; }
    [MaxLength(64)] public string? ExternalBarcodeById { get; set; }
    public int TubeTypeId { get; set; }
    public int BiomaterialTypeId { get; set; }
    /// <summary>group_numb Simplex — різні штрихкоди при однаковому tube_type_id</summary>
    public int GroupNumb { get; set; }
    /// <summary>Пояснення плану пробірок для медсестри: чому пробірка окрема (коди TubePlanReasons через кому).</summary>
    [MaxLength(128)] public string? PlanReasons { get; set; }
    // --- Преаналітична простежуваність (ISO 15189): батьківська/дочірня проба ---
    [MaxLength(64)] public string? ParentSampleId { get; set; }
    /// <summary>PRIMARY|ALIQUOT|CASSETTE|BLOCK|SLIDE|CULTURE_PLATE|DILUTION</summary>
    [MaxLength(16)] public string DerivationType { get; set; } = "PRIMARY";
    public int DerivationIndex { get; set; }
    [MaxLength(64)] public string? ContainerType { get; set; }
    [MaxLength(64)] public string? LabSectionId { get; set; }
    /// <summary>Поточний етап обробки за шаблоном робочого процесу секції.</summary>
    [MaxLength(32)] public string? CurrentStage { get; set; }
    [MaxLength(32)] public string Status { get; set; } = SampleStatuses.Pending;
    public DateTime? CollectedAt { get; set; }
    [MaxLength(64)] public string? CollectedById { get; set; }
    public DateTime? ReceivedAt { get; set; }
    [MaxLength(64)] public string? ReceivedById { get; set; }
    public double? VolumeMl { get; set; }
    public bool IsHemolyzed { get; set; }
    public bool IsLipemic { get; set; }
    public bool IsIcteric { get; set; }
    public bool IsClotted { get; set; }
    public bool IsInsufficientVolume { get; set; }
    /// <summary>Холодовий ланцюг на рівні пробірки (FR-LOG-002): порушення під час транспортування чи зберігання — з маніфесту/контейнера або позначене вручну.</summary>
    public bool IsColdChainViolated { get; set; }
    /// <summary>Температура пробірки (контейнера, у якому її доставлено) при прийомі, °C.</summary>
    public double? ReceiptTemperatureC { get; set; }
    /// <summary>Пояснення порушення холодового ланцюга: звідки (маніфест/контейнер) і яка температура.</summary>
    [MaxLength(256)] public string? ColdChainNote { get; set; }
    [MaxLength(512)] public string? RejectReason { get; set; }
    [MaxLength(64)] public string? RejectReasonCode { get; set; }
    public string? CollectChecklistJson { get; set; }
    /// <summary>Спосіб ідентифікації пацієнта при заборі (FR-GAP-002): NAME_DOB | NAME_DOCUMENT.</summary>
    [MaxLength(32)] public string? PatientIdMethod { get; set; }
    /// <summary>Пункт забору (tn_division), де взято пробу (FR-PRE-001): з реєстрації або забору.</summary>
    [MaxLength(64)] public string? CollectionPointId { get; set; }
    /// <summary>Штрихкод із резервного пулу (FR-TL-023), наклеєний під час простою ЛІС.</summary>
    public bool IsReserveBarcode { get; set; }

    [ForeignKey(nameof(OrderId))] public LabOrder? Order { get; set; }
    [ForeignKey(nameof(TubeTypeId))] public LabTubeType? TubeType { get; set; }
    [ForeignKey(nameof(BiomaterialTypeId))] public LabBiomaterialType? BiomaterialType { get; set; }
    [ForeignKey(nameof(ParentSampleId))] public LabOrderSample? ParentSample { get; set; }
    [ForeignKey(nameof(LabSectionId))] public LabSection? LabSection { get; set; }
}

[Table("lab_order_test")]
public class LabOrderTest : TenantEntity
{
    [MaxLength(64)] public string OrderId { get; set; } = "";
    /// <summary>Методика, обрана для повторної постановки (FR-TND-026); застосовується до наступного результату.</summary>
    [MaxLength(64)] public string? PlannedMethodCode { get; set; }
    [MaxLength(64)] public string? SampleId { get; set; }
    [MaxLength(64)] public string? ProfileId { get; set; }
    [MaxLength(64)] public string TestId { get; set; } = "";
    [MaxLength(64)] public string TestCode { get; set; } = "";
    [MaxLength(256)] public string TestName { get; set; } = "";
    /// <summary>Планова дата готовності позиції (FR-TND-022): строк, CITO, дні постановки методики, виробничий календар, send-out.</summary>
    public DateTime? PlannedReadyAt { get; set; }
    [MaxLength(32)] public string Status { get; set; } = OrderTestStatuses.Pending;
    [MaxLength(64)] public string? AssignedAnalyzerId { get; set; }
    public bool IsReflex { get; set; }
    [MaxLength(64)] public string? ReflexFromTestId { get; set; }
    /// <summary>Reflex потребує іншого біоматеріалу — чекає підтвердження лаборанта.</summary>
    public bool ReflexNeedsConfirmation { get; set; }
    [MaxLength(512)] public string? RejectReason { get; set; }
    public int DisplayOrder { get; set; }
    /// <summary>Прогресивна видача: результат відкрито пацієнту (після верифікації, якщо секція має autoReleaseVerified).</summary>
    public DateTime? ReleasedAt { get; set; }
    /// <summary>Лабораторія-виконавець (lab_performer); null — власна лабораторія.</summary>
    [MaxLength(64)] public string? PerformerId { get; set; }
    public double? DilutionFactor { get; set; }
    public int RerunCount { get; set; }
    [MaxLength(64)] public string? OrderItemId { get; set; }
    [MaxLength(16)] public string? RoutingStatus { get; set; }
    [MaxLength(8)] public string? RoutedBy { get; set; }
    public DateTime? EnqueuedOn { get; set; }
    [MaxLength(64)] public string? DistributedById { get; set; }
    public DateTime? DistributedAt { get; set; }
    /// <summary>FR-TND-034: початок аналітичного процесу — час із повідомлення приладу або момент передачі завдання приладу.</summary>
    public DateTime? AnalysisStartedAt { get; set; }
    /// <summary>INSTRUMENT (час із повідомлення приладу) | DISPATCH (момент передачі завдання приладу).</summary>
    [MaxLength(16)] public string? AnalysisStartSource { get; set; }

    [ForeignKey(nameof(OrderId))] public LabOrder? Order { get; set; }
    [ForeignKey(nameof(SampleId))] public LabOrderSample? Sample { get; set; }
    [ForeignKey(nameof(PerformerId))] public LabPerformer? Performer { get; set; }
    [ForeignKey(nameof(ProfileId))] public LabTestProfile? Profile { get; set; }
    [ForeignKey(nameof(TestId))] public LabTestDefinition? Test { get; set; }
    [ForeignKey(nameof(AssignedAnalyzerId))] public LabAnalyzer? AssignedAnalyzer { get; set; }
    public LabTestResult? Result { get; set; }
}

[Table("lab_test_result")]
public class LabTestResult : TenantEntity
{
    [MaxLength(64)] public string OrderTestId { get; set; } = "";
    /// <summary>Методика, якою отримано результат (FR-TND-026): автовизначена за приладом і показником або вибрана вручну.</summary>
    [MaxLength(64)] public string? MethodCode { get; set; }
    public double? NumericValue { get; set; }
    [MaxLength(512)] public string? StringValue { get; set; }
    [MaxLength(64)] public string? Unit { get; set; }
    public double? NormLow { get; set; }
    public double? NormHigh { get; set; }
    public double? CritLow { get; set; }
    public double? CritHigh { get; set; }
    [MaxLength(256)] public string ReferenceDisplay { get; set; } = "";
    /// <summary>NORMAL|LOW|HIGH|CRIT_LOW|CRIT_HIGH|ABNORMAL|NONE</summary>
    [MaxLength(16)] public string Flag { get; set; } = "NONE";
    [MaxLength(64)] public string? AppliedLayerId { get; set; }
    [MaxLength(256)] public string? AppliedLayerName { get; set; }
    public double? DeltaPercent { get; set; }
    public bool DeltaAlert { get; set; }
    public double? PreviousValue { get; set; }
    public DateTime? PreviousAt { get; set; }
    [MaxLength(64)] public string? AnalyzerId { get; set; }
    [MaxLength(64)] public string? AnalyzerFlags { get; set; }
    [MaxLength(64)] public string? RawMessageId { get; set; }
    public bool IsAutoVerified { get; set; }
    [MaxLength(512)] public string? AutoVerifyBlockReason { get; set; }
    [MaxLength(64)] public string? VerifiedById { get; set; }
    public DateTime? VerifiedAt { get; set; }
    [MaxLength(1024)] public string? VerificationComment { get; set; }
    [MaxLength(1024)] public string? OperatorComment { get; set; }
    /// <summary>Структурований/вільний текст висновку (патогістологія, цитологія).</summary>
    public string? ReportText { get; set; }
    [MaxLength(64)] public string? EnteredById { get; set; }
    public DateTime EnteredAt { get; set; } = DateTime.UtcNow;
    public DateTime? MeasuredAt { get; set; }
    public int Version { get; set; } = 1;
    /// <summary>Лабораторія, що виконала дослідження (для результатів зовнішніх лабораторій).</summary>
    [MaxLength(64)] public string? PerformerId { get; set; }
    /// <summary>Номер/посилання на бланк зовнішньої лабораторії.</summary>
    [MaxLength(128)] public string? ExternalReference { get; set; }
    public bool IsCalculated { get; set; }
    [MaxLength(512)] public string? CalcFormula { get; set; }
    public string? CalcInputsJson { get; set; }
    public double? DilutionFactor { get; set; }
    public double? RawValue { get; set; }
    public bool OutOfLinearity { get; set; }
    [MaxLength(64)] public string? ReagentLotId { get; set; }
    /// <summary>Анулювання результату (FR-GAP-011, помилковий зразок): коли, хто, причина. Тест переходить у REJECTED, бланк відкликається.</summary>
    public DateTime? AnnulledAt { get; set; }
    [MaxLength(64)] public string? AnnulledById { get; set; }
    [MaxLength(512)] public string? AnnulReason { get; set; }
    [MaxLength(64)] public string? ReagentLotNumber { get; set; }
    [MaxLength(512)] public string? CalibrationWarning { get; set; }
    [MaxLength(64)] public string? CalibrationId { get; set; }
    /// <summary>Значення приладу виправлено вручну: поточне значення — від працівника, значення приладу лишається в спробі й тут (для позначки «виправлено · прилад: …»).</summary>
    public bool IsCorrected { get; set; }
    [MaxLength(64)] public string? InstrumentValue { get; set; }
    /// <summary>Попередня перевірка (рішення 1 наради з ХОКЛ): OK — чисте; ATTENTION — спрацювало фіксоване правило (причини в AutoVerifyBlockReason); null — режим OFF.</summary>
    [MaxLength(16)] public string? PrecheckStatus { get; set; }
    public DateTime? PrecheckAt { get; set; }
    /// <summary>Як верифіковано: SINGLE | ORDER | ORDER_CLEAN | BATCH | AUTO_RULES (автоверифікація в ефективному FULL).</summary>
    [MaxLength(24)] public string? VerificationMode { get; set; }

    [ForeignKey(nameof(OrderTestId))] public LabOrderTest? OrderTest { get; set; }
    [ForeignKey(nameof(AnalyzerId))] public LabAnalyzer? Analyzer { get; set; }
}

[Table("lab_result_attempt")]
public class LabResultAttempt : TenantEntity
{
    [MaxLength(64)] public string OrderTestId { get; set; } = "";
    [MaxLength(64)] public string? MethodCode { get; set; }
    public int AttemptNo { get; set; }
    [MaxLength(16)] public string Kind { get; set; } = "INITIAL";
    public double? NumericValue { get; set; }
    [MaxLength(512)] public string? StringValue { get; set; }
    [MaxLength(64)] public string? Unit { get; set; }
    [MaxLength(16)] public string Flag { get; set; } = "NONE";
    public double? DilutionFactor { get; set; }
    public double? RawValue { get; set; }
    public bool OutOfLinearity { get; set; }
    [MaxLength(64)] public string? AnalyzerId { get; set; }
    [MaxLength(64)] public string? ReagentLotId { get; set; }
    [MaxLength(64)] public string? EnteredById { get; set; }
    public DateTime EnteredAt { get; set; } = DateTime.UtcNow;
    public bool IsAccepted { get; set; }
    public bool SupersededByRerun { get; set; }
    [MaxLength(64)] public string? AcceptedById { get; set; }
    public DateTime? AcceptedAt { get; set; }
    [MaxLength(1024)] public string? Comment { get; set; }
    /// <summary>Зв'язок з повідомленням приладу (ключ повідомлення), час вимірювання й прапорці приладу; для CORRECTION успадковуються від спроби приладу.</summary>
    [MaxLength(64)] public string? RawMessageId { get; set; }
    public DateTime? MeasuredAt { get; set; }
    [MaxLength(64)] public string? AnalyzerFlags { get; set; }
    /// <summary>Повний текст висновку (цитологія/патогістологія) на момент спроби.</summary>
    public string? ReportText { get; set; }
    [MaxLength(32)] public string? ReasonCode { get; set; }
    [MaxLength(1024)] public string? ReasonText { get; set; }

    [ForeignKey(nameof(OrderTestId))] public LabOrderTest? OrderTest { get; set; }
}

[Table("lab_result_history")]
public class LabResultHistory : TenantEntity
{
    [MaxLength(64)] public string OrderTestId { get; set; } = "";
    [MaxLength(64)] public string? MethodCode { get; set; }
    [MaxLength(64)] public string ResultId { get; set; } = "";
    public int Version { get; set; }
    /// <summary>ENTERED | CORRECTED | VERIFIED | AUTO_VERIFIED | REJECTED | REOPENED | RERUN</summary>
    [MaxLength(32)] public string Action { get; set; } = "ENTERED";
    public double? NumericValue { get; set; }
    [MaxLength(512)] public string? StringValue { get; set; }
    [MaxLength(16)] public string? Flag { get; set; }
    [MaxLength(64)] public string? ActorId { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
    [MaxLength(1024)] public string? Comment { get; set; }
    public string? SnapshotJson { get; set; }
    /// <summary>Обов'язкова причина виправлення/видалення: код зі списку і вільний текст.</summary>
    [MaxLength(32)] public string? ReasonCode { get; set; }
    [MaxLength(1024)] public string? ReasonText { get; set; }
    /// <summary>INSTRUMENT | MANUAL | CORRECTION — джерело значення на момент події.</summary>
    [MaxLength(16)] public string? Source { get; set; }
    [MaxLength(64)] public string? RawMessageId { get; set; }
    public DateTime? MeasuredAt { get; set; }
    /// <summary>Повний текст висновку (не обрізаний, на відміну від StringValue).</summary>
    public string? ReportText { get; set; }
    /// <summary>Спосіб верифікації (для дії VERIFIED / AUTO_VERIFIED).</summary>
    [MaxLength(24)] public string? VerificationMode { get; set; }
}

[Table("lab_panic_call")]
public class LabPanicCall : TenantEntity
{
    [MaxLength(64)] public string ResultId { get; set; } = "";
    [MaxLength(64)] public string OrderId { get; set; } = "";
    [MaxLength(256)] public string PatientName { get; set; } = "";
    [MaxLength(64)] public string TestCode { get; set; } = "";
    [MaxLength(64)] public string Value { get; set; } = "";
    [MaxLength(256)] public string DoctorNotifiedName { get; set; } = "";
    [MaxLength(32)] public string Phone { get; set; } = "";
    [MaxLength(256)] public string? Department { get; set; }
    public bool ReadbackConfirmed { get; set; }
    [MaxLength(64)] public string NotifiedById { get; set; } = "";
    public DateTime NotifiedAt { get; set; } = DateTime.UtcNow;
    [MaxLength(1024)] public string? Comments { get; set; }
    /// <summary>Початок дзвінка (з журналу спроб lab_call_attempt, якщо дзвінок набрано з ЛІС).</summary>
    public DateTime? CallStartedAt { get; set; }
    /// <summary>TEL | PBX; null — дзвінок зареєстровано без набору з ЛІС.</summary>
    [MaxLength(8)] public string? CallMethod { get; set; }
    /// <summary>Спосіб сповіщення про критичне значення: PHONE | IN_PERSON | MIS | LIS | SMS | MESSENGER | OTHER (рішення 2 наради з ХОКЛ).</summary>
    [MaxLength(16)] public string Method { get; set; } = "PHONE";
    [MaxLength(64)] public string? RecipientEmployeeId { get; set; }
    /// <summary>ORDERING_DOCTOR | DUTY_DOCTOR | DEPT_HEAD | NURSE | OTHER.</summary>
    [MaxLength(24)] public string? RecipientRole { get; set; }
    /// <summary>Серверний час внесення запису (NotifiedAt — фактичний час сповіщення).</summary>
    public DateTime? RecordedAt { get; set; }
    [MaxLength(64)] public string? AlertId { get; set; }
    /// <summary>Записано після строку (виявлення + N хв).</summary>
    public bool IsLate { get; set; }
}

[Table("lab_worklist_batch")]
public class LabWorklistBatch : TenantEntity
{
    [MaxLength(64)] public string BatchCode { get; set; } = "";
    [MaxLength(64)] public string? AnalyzerId { get; set; }
    /// <summary>OPEN | SENT | COMPLETED</summary>
    [MaxLength(16)] public string Status { get; set; } = "OPEN";
    [MaxLength(64)] public string? CreatedById { get; set; }
    public string ItemsJson { get; set; } = "[]";

    [NotMapped]
    public List<string> Items
    {
        get => JsonSerializer.Deserialize<List<string>>(ItemsJson) ?? new();
        set => ItemsJson = JsonSerializer.Serialize(value);
    }
}

[Table("lab_unmatched_result")]
public class LabUnmatchedResult : TenantEntity
{
    [MaxLength(64)] public string? AnalyzerId { get; set; }
    [MaxLength(64)] public string Barcode { get; set; } = "";
    [MaxLength(64)] public string AnalyzerCode { get; set; } = "";
    [MaxLength(128)] public string Value { get; set; } = "";
    [MaxLength(64)] public string? Unit { get; set; }
    [MaxLength(64)] public string? Flags { get; set; }
    public DateTime? MeasuredAt { get; set; }
    [MaxLength(64)] public string? RawMessageId { get; set; }
    [MaxLength(512)] public string Reason { get; set; } = "";
    public bool IsLinked { get; set; }
    [MaxLength(64)] public string? LinkedOrderTestId { get; set; }
    public DateTime ReceivedAt { get; set; } = DateTime.UtcNow;
}

[Table("lab_patient_notification")]
public class LabPatientNotification : TenantEntity
{
    [MaxLength(64)] public string PatientId { get; set; } = "";
    [MaxLength(64)] public string? OrderId { get; set; }
    /// <summary>SMS | EMAIL | PUSH | VIBER</summary>
    [MaxLength(16)] public string Channel { get; set; } = "SMS";
    public string Payload { get; set; } = "";
    /// <summary>QUEUED | SENT | FAILED</summary>
    [MaxLength(16)] public string Status { get; set; } = "QUEUED";
    public DateTime? SentAt { get; set; }
    [MaxLength(32)] public string? TemplateCode { get; set; }
    [MaxLength(128)] public string? IdempotencyKey { get; set; }
    public int Attempts { get; set; }
    public DateTime? NextAttemptAt { get; set; }
    [MaxLength(1024)] public string? LastError { get; set; }
    [MaxLength(32)] public string? ReasonCode { get; set; }
    [MaxLength(128)] public string? RecipientMasked { get; set; }
    [MaxLength(128)] public string? ProviderMessageId { get; set; }
    [MaxLength(96)] public string? LockedBy { get; set; }
    public DateTime? LockedUntil { get; set; }
    public DateTime? UpdatedAt { get; set; }
    [MaxLength(16)] public string RecipientType { get; set; } = "PATIENT";
    [MaxLength(64)] public string? RecipientEmployeeId { get; set; }
    /// <summary>Платник-клініка (lab_payer) для отримувача CLINIC (FR-REF-004); окремо від співробітника, щоб не порушувати FK.</summary>
    [MaxLength(64)] public string? RecipientPayerId { get; set; }
    [MaxLength(1000)] public string? MessageText { get; set; }
}
