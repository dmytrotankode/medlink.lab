// DTO відповідей та запитів основного процесу (camelCase JSON)
using MedLink.LIS.Api.Domain;

namespace MedLink.LIS.Api.Models;

public sealed class PatientDto
{
    public string Id { get; set; } = "";
    public string LastName { get; set; } = "";
    public string FirstName { get; set; } = "";
    public string? SecondName { get; set; }
    public string FullName { get; set; } = "";
    public string? LastNameLatin { get; set; }
    public string? FirstNameLatin { get; set; }
    public DateTime? BirthDate { get; set; }
    public int? AgeYears { get; set; }
    public string Gender { get; set; } = "U";
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? TaxId { get; set; }
    public string? Address { get; set; }
}

public sealed class ResultDto
{
    public string Id { get; set; } = "";
    public double? NumericValue { get; set; }
    public string? StringValue { get; set; }
    public string? DisplayValue { get; set; }
    public string? Unit { get; set; }
    public double? NormLow { get; set; }
    public double? NormHigh { get; set; }
    public double? CritLow { get; set; }
    public double? CritHigh { get; set; }
    public string ReferenceDisplay { get; set; } = "";
    public string Flag { get; set; } = "NONE";
    public string? AppliedLayerId { get; set; }
    public string? AppliedLayerName { get; set; }
    public double? DeltaPercent { get; set; }
    public bool DeltaAlert { get; set; }
    public double? PreviousValue { get; set; }
    public DateTime? PreviousAt { get; set; }
    public string? AnalyzerId { get; set; }
    public string? AnalyzerFlags { get; set; }
    public string? RawMessageId { get; set; }
    public bool IsAutoVerified { get; set; }
    public string? AutoVerifyBlockReason { get; set; }
    public string? VerifiedById { get; set; }
    public string? VerifiedByName { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public string? VerificationComment { get; set; }
    public string? OperatorComment { get; set; }
    public string? ReportText { get; set; }
    public string? EnteredById { get; set; }
    public DateTime EnteredAt { get; set; }
    public int Version { get; set; }
    public bool IsCalculated { get; set; }
    public string? CalcFormula { get; set; }
    public double? DilutionFactor { get; set; }
    public double? RawValue { get; set; }
    public bool OutOfLinearity { get; set; }
    public string? ReagentLotNumber { get; set; }
    /// <summary>Значення приладу виправлено вручну (✎); InstrumentValue — що передав прилад.</summary>
    public bool IsCorrected { get; set; }
    public string? InstrumentValue { get; set; }
}

public sealed class OrderTestDto
{
    public string Id { get; set; } = "";
    public string OrderId { get; set; } = "";
    public string? SampleId { get; set; }
    public string? Barcode { get; set; }
    public string? ProfileId { get; set; }
    public string? ProfileCode { get; set; }
    public string TestId { get; set; } = "";
    public string TestCode { get; set; } = "";
    public string TestName { get; set; } = "";
    public string? Unit { get; set; }
    public string ResultType { get; set; } = "NUMERIC";
    public List<string>? DropdownOptions { get; set; }
    public string Status { get; set; } = "";
    public string? AssignedAnalyzerId { get; set; }
    public string? AnalyzerName { get; set; }
    public bool IsReflex { get; set; }
    public string? ReflexFromTestId { get; set; }
    public bool ReflexNeedsConfirmation { get; set; }
    public string? RejectReason { get; set; }
    public int DisplayOrder { get; set; }
    public DateTime? ReleasedAt { get; set; }
    /// <summary>Планова дата готовності позиції (FR-TND-022).</summary>
    public DateTime? PlannedReadyAt { get; set; }
    /// <summary>FR-TND-034: початок аналітичного процесу (час із повідомлення приладу або момент передачі завдання приладу).</summary>
    public DateTime? AnalysisStartedAt { get; set; }
    /// <summary>INSTRUMENT | DISPATCH</summary>
    public string? AnalysisStartSource { get; set; }
    public string? LabSectionId { get; set; }
    public string? LabSectionName { get; set; }
    /// <summary>Зовнішня лабораторія-виконавець (null — власна лабораторія).</summary>
    public string? PerformerId { get; set; }
    public string? PerformerName { get; set; }
    public string? JournalNumber { get; set; }
    public string? OrderItemId { get; set; }
    public string? RoutingStatus { get; set; }
    public string? RoutedBy { get; set; }
    /// <summary>Конфіденційний тест (FR-GAP-004): показник або профіль довідника позначено, або замовлення анонімне.</summary>
    public bool IsConfidential { get; set; }
    /// <summary>Значення приховано від поточного користувача (немає права ConfidentialResultsRead).</summary>
    public bool ResultMasked { get; set; }
    public ResultDto? Result { get; set; }
    public List<AllowedActionDto> AllowedActions { get; set; } = new();
}

public sealed class SampleDto
{
    public string Id { get; set; } = "";
    public string OrderId { get; set; } = "";
    public string Barcode { get; set; } = "";
    public string? ExternalBarcode { get; set; }
    public int TubeTypeId { get; set; }
    public string? TubeTypeName { get; set; }
    public string? TubeColor { get; set; }
    public int BiomaterialTypeId { get; set; }
    public string? BiomaterialName { get; set; }
    public int GroupNumb { get; set; }
    /// <summary>Порядок забору (CLSI) типу тари.</summary>
    public int OrderOfDrawIndex { get; set; }
    /// <summary>Сумарний об'єм матеріалу, потрібний тестам пробірки, мл (FR-PRE-004).</summary>
    public double? PlannedVolumeMl { get; set; }
    public double? CapacityMl { get; set; }
    /// <summary>Коди причин окремої пробірки (TubePlanReasons).</summary>
    public List<string> PlanReasons { get; set; } = new();
    public string? ParentSampleId { get; set; }
    public string DerivationType { get; set; } = "PRIMARY";
    public int DerivationIndex { get; set; }
    public string? ContainerType { get; set; }
    public string? LabSectionId { get; set; }
    public string? CurrentStage { get; set; }
    public string Status { get; set; } = "";
    public DateTime? CollectedAt { get; set; }
    public string? CollectedById { get; set; }
    /// <summary>ПІБ медсестри, що зафіксувала забір (сторінки «Пункт забору» і «Прийом проб»).</summary>
    public string? CollectedByName { get; set; }
    public DateTime? ReceivedAt { get; set; }
    public string? ReceivedById { get; set; }
    /// <summary>ПІБ лаборанта, що прийняв пробу в лабораторії.</summary>
    public string? ReceivedByName { get; set; }
    public double? VolumeMl { get; set; }
    public bool IsHemolyzed { get; set; }
    public bool IsLipemic { get; set; }
    public bool IsIcteric { get; set; }
    public bool IsClotted { get; set; }
    public bool IsInsufficientVolume { get; set; }
    /// <summary>Холодовий ланцюг на рівні пробірки (FR-LOG-002): прапорець, температура прийому, пояснення.</summary>
    public bool IsColdChainViolated { get; set; }
    public double? ReceiptTemperatureC { get; set; }
    public string? ColdChainNote { get; set; }
    /// <summary>Постійні попередження проби: холодовий ланцюг і дефекти якості матеріалу.</summary>
    public List<string> SampleWarnings { get; set; } = new();
    public string? RejectReason { get; set; }
    /// <summary>Спосіб ідентифікації пацієнта при заборі (FR-GAP-002): NAME_DOB | NAME_DOCUMENT.</summary>
    public string? PatientIdMethod { get; set; }
    /// <summary>Пункт забору (FR-PRE-001) і ознака резервного штрихкоду простою (FR-TL-023).</summary>
    public string? CollectionPointId { get; set; }
    public bool IsReserveBarcode { get; set; }
    public List<string> TestCodes { get; set; } = new();
    public string? OrderNumber { get; set; }
    public string? PatientName { get; set; }
    public bool IsUrgentCito { get; set; }
    public List<AllowedActionDto> AllowedActions { get; set; } = new();
}

public sealed class OrderDto
{
    /// <summary>Введено заднім числом після простою ЛІС (FR-TL-023).</summary>
    public bool IsBackdated { get; set; }
    public string? BackdatedReason { get; set; }
    /// <summary>Анонімне (кодоване) замовлення і код пацієнта (FR-GAP-004).</summary>
    public bool IsAnonymous { get; set; }
    public string? AnonymousCode { get; set; }
    /// <summary>У замовленні є конфіденційні тести.</summary>
    public bool HasConfidential { get; set; }
    /// <summary>Дані пацієнта приховано (анонімне замовлення, немає права ConfidentialResultsRead): Patient містить лише код.</summary>
    public bool PatientMasked { get; set; }
    /// <summary>Знижка на частку пацієнта (FR-BIL-001) і сума понад ліміт програми, перенесена на пацієнта, грн.</summary>
    public decimal DiscountAmount { get; set; }
    public decimal LimitExcessAmount { get; set; }
    /// <summary>FR-GAP-004.5: одноразовий PIN видачі кодованого результату — лише у відповіді на створення анонімного замовлення (у БД — хеш).</summary>
    public string? AnonymousPin { get; set; }
    /// <summary>Видачу за PIN заблоковано після 5 невдалих спроб.</summary>
    public bool AnonymousPinLocked { get; set; }
    public DateTime? AnonymousIssuedAt { get; set; }
    /// <summary>Попередження після дії (дозамовлення на взяту пробірку, FR-GAP-054): потрібен новий забір тощо.</summary>
    public List<string> Warnings { get; set; } = new();
    /// <summary>Дублікати призначень (FR-GAP-055): ті самі тести пацієнту в інших замовленнях за вікно перевірки.</summary>
    public List<DuplicateOrderTestDto> DuplicateWarnings { get; set; } = new();
    public string Id { get; set; } = "";
    public string OrderNumber { get; set; } = "";
    public string PatientId { get; set; } = "";
    public PatientDto? Patient { get; set; }
    public string? DoctorId { get; set; }
    public string? DoctorName { get; set; }
    public string? DepartmentId { get; set; }
    public string? DepartmentName { get; set; }
    public DateTime OrderDatetime { get; set; }
    public string Status { get; set; } = "";
    public bool IsUrgentCito { get; set; }
    public string ReferralType { get; set; } = "SELF";
    public string? ReferralTypeName { get; set; }
    /// <summary>Номер направлення: е-направлення / паперового / клініки-партнера.</summary>
    public string? ReferralNumber { get; set; }
    public string? ReferralStatus { get; set; }
    public string EhealthStatus { get; set; } = "NOT_SENT";
    public string? EhealthStatusLabel { get; set; }
    public string? ReferrerOrganizationName { get; set; }
    public string? ReferrerDoctorName { get; set; }
    public string? PayerId { get; set; }
    public string? PayerName { get; set; }
    public string? PayerKind { get; set; }
    public string? InsurancePolicyNumber { get; set; }
    public decimal PayerAmount { get; set; }
    public decimal PatientAmount { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal PatientDebt => Math.Max(0m, PatientAmount - PaidAmount);
    public bool ReleasedWithDebt => Status == "RELEASED" && PatientDebt > 0m;
    public string? EhealthReferralId { get; set; }
    public string? ClinicalNotes { get; set; }
    public bool IsPregnant { get; set; }
    public int? PregnancyWeek { get; set; }
    public string? MenstrualPhase { get; set; }
    public string? Icd10Code { get; set; }
    public decimal TotalPrice { get; set; }
    public string? CreatedById { get; set; }
    public DateTime CreatedOn { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime? ReleasedAt { get; set; }
    /// <summary>CITO КДЛ наживо (FR-REG-004): строк видачі, прострочено (робота триває, строк минув), момент фіксації порушення.</summary>
    public DateTime? CitoDueAt { get; set; }
    public bool CitoOverdue { get; set; }
    public DateTime? CitoBreachedAt { get; set; }
    public string? VerifyToken { get; set; }
    public string? CancelReason { get; set; }
    public string? ReferralContext { get; set; }
    public string ReferralSource { get; set; } = "OTHER";
    public string? MisReferralId { get; set; }
    public string? MisReferralNumber { get; set; }
    public string? RequestingDepartmentName { get; set; }
    public string? Ward { get; set; }
    public string? Room { get; set; }
    public string? Bed { get; set; }
    public DateTime? PlannedCollectionAt { get; set; }
    public string? PackageCode { get; set; }
    public string? PackageName { get; set; }
    public bool PackageChangedByDoctor { get; set; }
    public string DistributionStatus { get; set; } = "NONE";
    public List<OrderItemDto> Items { get; set; } = new();
    public List<SampleDto> Samples { get; set; } = new();
    public List<OrderTestDto> Tests { get; set; } = new();
    public List<AllowedActionDto> AllowedActions { get; set; } = new();
}

public sealed class OrderItemDto
{
    public string Id { get; set; } = "";
    public string? InterventionCode { get; set; }
    public string? InterventionName { get; set; }
    public string? ProfileId { get; set; }
    public string Status { get; set; } = "";
    public string SelectionSource { get; set; } = "";
    public string SelectionMode { get; set; } = "";
    public int? PackageItemNo { get; set; }
    public List<string> Selected { get; set; } = new();
    public List<string> NotOrdered { get; set; } = new();
    public List<string> AutoAdded { get; set; } = new();
}

public sealed class OrderListTestDto
{
    public string TestCode { get; set; } = "";
    public string TestName { get; set; } = "";
    public string? ServiceName { get; set; }
    public string? AnalyzerName { get; set; }
}

public sealed class OrderListItemDto
{
    public string Id { get; set; } = "";
    public string OrderNumber { get; set; } = "";
    public string PatientId { get; set; } = "";
    public string PatientName { get; set; } = "";
    public string? PatientAgeGender { get; set; }
    public DateTime OrderDatetime { get; set; }
    public string Status { get; set; } = "";
    public bool IsUrgentCito { get; set; }
    public string? DepartmentId { get; set; }
    public string? DepartmentName { get; set; }
    public string? DoctorName { get; set; }
    /// <summary>Показники замовлення зі службою (профілем) і аналізатором — для колонок реєстру.</summary>
    public List<OrderListTestDto> Tests { get; set; } = new();
    /// <summary>Послуги замовлення через кому (назва профілю або показника).</summary>
    public string? ServicesText { get; set; }
    /// <summary>Аналізатори, на які розподілено показники (порожньо до розподілу).</summary>
    public string? AnalyzersText { get; set; }
    /// <summary>Реєстраційні номери з журналів підрозділів.</summary>
    public string? RegNumber { get; set; }
    public int TestsTotal { get; set; }
    public int TestsVerified { get; set; }
    public int SamplesCount { get; set; }
    public bool HasCritical { get; set; }
    public decimal TotalPrice { get; set; }
    /// <summary>Анонімне (кодоване) замовлення (FR-GAP-004): PatientName — код пацієнта для ролей без права.</summary>
    public bool IsAnonymous { get; set; }
    public string? AnonymousCode { get; set; }
    /// <summary>FR-GAP-004.1: у замовленні є конфіденційні дослідження (замок у журналі замовлень).</summary>
    public bool HasConfidential { get; set; }
    public List<AllowedActionDto> AllowedActions { get; set; } = new();
}

public sealed class WorklistRowDto
{
    public string OrderTestId { get; set; } = "";
    public string? ResultId { get; set; }
    public string OrderId { get; set; } = "";
    public string OrderNumber { get; set; } = "";
    public string? Barcode { get; set; }
    public string PatientId { get; set; } = "";
    public string PatientName { get; set; } = "";
    public string PatientAgeGender { get; set; } = "";
    public string TestCode { get; set; } = "";
    public string TestName { get; set; } = "";
    public string? Value { get; set; }
    public double? NumericValue { get; set; }
    public string? StringValue { get; set; }
    public string? Unit { get; set; }
    public double? NormLow { get; set; }
    public double? NormHigh { get; set; }
    public string? ReferenceDisplay { get; set; }
    public string Flag { get; set; } = "NONE";
    public double? DeltaPercent { get; set; }
    public bool DeltaAlert { get; set; }
    /// <summary>Останнє верифіковане значення цього показника в пацієнта (раніше за поточне) і дата його верифікації.</summary>
    public double? PreviousValue { get; set; }
    public DateTime? PreviousAt { get; set; }
    public string Status { get; set; } = "";
    public string OrderStatus { get; set; } = "";
    public string? AnalyzerId { get; set; }
    public string? AnalyzerName { get; set; }
    public string? LabSectionId { get; set; }
    public string? LabSectionName { get; set; }
    /// <summary>Послуга (профіль), у складі якої замовлено показник.</summary>
    public string? ProfileId { get; set; }
    public string? ProfileName { get; set; }
    /// <summary>Протокол цитології/патогістології (рядок JSON) — для повторного відкриття діалогу.</summary>
    public string? ReportText { get; set; }
    public string? JournalNumber { get; set; }
    public DateTime? ReleasedAt { get; set; }
    public bool IsCito { get; set; }
    public bool IsAutoVerified { get; set; }
    public bool IsLockedOut { get; set; }
    /// <summary>Критичне значення, для якого сповіщення лікарю ще не записано (lab_panic_call немає) — рядок показує дію «Сповіщення».</summary>
    public bool CriticalNoticePending { get; set; }
    public bool IsReflex { get; set; }
    public string? AutoVerifyBlockReason { get; set; }
    /// <summary>Попередня перевірка: OK | ATTENTION | null (режим OFF).</summary>
    public string? PrecheckStatus { get; set; }
    /// <summary>Як верифіковано: SINGLE | ORDER | ORDER_CLEAN | BATCH | AUTO_RULES.</summary>
    public string? VerificationMode { get; set; }
    public string? CalibrationWarning { get; set; }
    public DateTime? EnteredAt { get; set; }
    public DateTime? VerifiedAt { get; set; }
    /// <summary>FR-TND-034: початок аналітичного процесу.</summary>
    public DateTime? AnalysisStartedAt { get; set; }
    public string? AnalysisStartSource { get; set; }
    public DateTime OrderDatetime { get; set; }
    public string? RoutingStatus { get; set; }
    public string? RoutedBy { get; set; }
    public string? Source { get; set; }
    /// <summary>Джерело результату: ANALYZER — прийнято від приладу через коннектор, MANUAL — введено вручну; null — результату ще немає.</summary>
    public string? ResultSource { get; set; }
    /// <summary>Для ResultSource = CORRECTED: значення, яке передав прилад (позначка «✎ виправлено · прилад: …»).</summary>
    public string? InstrumentValue { get; set; }
    public string? RequestingDepartment { get; set; }
    public string? Bed { get; set; }
    public string? PackageCode { get; set; }
    public bool IsCalculated { get; set; }
    public string? Formula { get; set; }
    public int RerunCount { get; set; }
    public double? DilutionFactor { get; set; }
    public double? PlannedDilution { get; set; }
    public bool OutOfLinearity { get; set; }
    public string? ReagentLotNumber { get; set; }
    /// <summary>Конфіденційний тест (FR-GAP-004) і чи приховано значення від поточного користувача.</summary>
    public bool IsConfidential { get; set; }
    public bool ValueMasked { get; set; }
    public string? SuggestSampleReject { get; set; }
    // --- Відображення (FR-WS-009…012, FR-GAP-011) ---
    public string FlagLabel { get; set; } = "";
    public string FlagColor { get; set; } = "";
    public string FlagIcon { get; set; } = "";
    /// <summary>Критичне значення: мерехтіння 3 с при появі.</summary>
    public bool FlagBlink { get; set; }
    public string StatusLabel { get; set; } = "";
    public string StatusColor { get; set; } = "";
    public string StatusIcon { get; set; } = "";
    /// <summary>Час приймання проби і норма часу профілю (год); прострочено — now − receivedAt > turnaroundHours, статус не термінальний.</summary>
    public DateTime? ReceivedAt { get; set; }
    public int TurnaroundHours { get; set; }
    public bool IsOverdue { get; set; }
    /// <summary>CITO КДЛ наживо: строк видачі замовлення й прострочення (рядок показує зворотний відлік).</summary>
    public DateTime? CitoDueAt { get; set; }
    public bool CitoOverdue { get; set; }
    /// <summary>Попередження проби: холодовий ланцюг і дефекти якості матеріалу (FR-LOG-002).</summary>
    public List<string> SampleWarnings { get; set; } = new();
    public bool IsColdChainViolated { get; set; }
    public string? OperatorComment { get; set; }
    /// <summary>Причина анулювання результату (FR-GAP-011).</summary>
    public string? AnnulReason { get; set; }
    /// <summary>FR-TND-026: методика результату (або запланована для повтору, або показника за замовчуванням).</summary>
    public string? MethodCode { get; set; }
    public string? PlannedMethodCode { get; set; }
    /// <summary>Назва методики для екрана (правило B1: без коду HEX_IFCC тощо); null — назва невідома.</summary>
    public string? MethodName { get; set; }
    /// <summary>FR-TND-027: код показника-групи, якщо це підпоказник.</summary>
    public string? GroupCode { get; set; }
    /// <summary>Назва показника-групи для екрана.</summary>
    public string? GroupName { get; set; }
    public List<string> Warnings { get; set; } = new();
    public List<AllowedActionDto> AllowedActions { get; set; } = new();
}

// ---------------------------------------------------------------- requests
public sealed class NewPatientRequest
{
    public string LastName { get; set; } = "";
    public string FirstName { get; set; } = "";
    public string? SecondName { get; set; }
    public DateTime? BirthDate { get; set; }
    /// <summary>M | F | U; необов'язкове: null/порожнє — стать невідома (U).</summary>
    public string? Gender { get; set; } = "U";
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? TaxId { get; set; }
    public string? Address { get; set; }
}

/// <summary>Дубль призначення (FR-GAP-055): тест уже призначено пацієнту в іншому замовленні за вікно перевірки.</summary>
public sealed class DuplicateOrderTestDto
{
    public string TestCode { get; set; } = "";
    public string TestName { get; set; } = "";
    public string OrderId { get; set; } = "";
    public string OrderNumber { get; set; } = "";
    public DateTime OrderDatetime { get; set; }
    public string OrderStatus { get; set; } = "";
    public string TestStatus { get; set; } = "";
    public string? PayerKind { get; set; }
    public string Message { get; set; } = "";
}

public sealed class DuplicateCheckRequest
{
    public string PatientId { get; set; } = "";
    public List<string> ProfileIds { get; set; } = new();
    public List<string> TestIds { get; set; } = new();
    /// <summary>Вікно перевірки, год (24 — доба, 168 — тиждень); типово — налаштування клініки duplicateOrderWindowHours.</summary>
    public int? WindowHours { get; set; }
    public string? ExcludeOrderId { get; set; }
}

public sealed class OrderConsentRequest
{
    /// <summary>CLINIC | INSURER | EXTERNAL_LAB.</summary>
    public string RecipientKind { get; set; } = "";
    public string? RecipientName { get; set; }
    public bool Granted { get; set; } = true;
    /// <summary>WRITTEN | ELECTRONIC | VERBAL.</summary>
    public string? Method { get; set; }
    public string? DocumentRef { get; set; }
}

/// <summary>Реєстрація після простою (FR-TL-023): фактичний час забору і резервні штрихкоди, вже наклеєні на пробірки.</summary>
public sealed class BackdatedEntryRequest
{
    /// <summary>Фактичний час забору (UTC), не пізніше за поточний.</summary>
    public DateTime CollectedAt { get; set; }
    /// <summary>Резервні штрихкоди в порядку пробірок плану (з виданого пункту діапазону).</summary>
    public List<string> ReserveBarcodes { get; set; } = new();
    public string? Reason { get; set; }
}

public sealed class CreateOrderRequest
{
    /// <summary>Причина замовлення понад кредитний ліміт платника (FR-TL-027; потрібне право «Платник: замовлення понад кредитний ліміт»).</summary>
    public string? CreditLimitOverrideReason { get; set; }
    /// <summary>Реєстрація заднім числом за резервними штрихкодами після простою ЛІС (FR-TL-023).</summary>
    public BackdatedEntryRequest? Backdated { get; set; }
    /// <summary>Згоди пацієнта на передачу даних (FR-REF-005), фіксуються в замовленні.</summary>
    /// <summary>Необов'язкове: null або відсутнє поле — без згод.</summary>
    public List<OrderConsentRequest>? Consents { get; set; } = new();
    public string? PatientId { get; set; }
    public NewPatientRequest? NewPatient { get; set; }
    public string? DoctorId { get; set; }
    public string? DepartmentId { get; set; }
    public bool IsUrgentCito { get; set; }
    /// <summary>Тип направлення (FR-REF-001): EHEALTH | PAPER | INTERNAL | EXTERNAL_CLINIC | SELF; порожньо — визначається автоматично.</summary>
    public string? ReferralType { get; set; }
    public string? EhealthReferralId { get; set; }
    /// <summary>Номер е-направлення (альтернатива ehealthReferralId).</summary>
    public string? EhealthReferralNumber { get; set; }
    public MedLink.LIS.Api.Services.PaperReferralRequest? PaperReferral { get; set; }
    public string? ReferrerOrganizationName { get; set; }
    public string? ReferrerOrganizationEdrpou { get; set; }
    public string? ReferrerDoctorName { get; set; }
    public string? ReferrerNumber { get; set; }
    /// <summary>Платник (lab_payer id/код); порожньо — поліс → НСЗУ з е-направлення → пацієнт.</summary>
    public string? PayerId { get; set; }
    public string? PatientInsuranceId { get; set; }
    public string? AuthorizationNumber { get; set; }
    public string? ClinicalNotes { get; set; }
    public bool IsPregnant { get; set; }
    public int? PregnancyWeek { get; set; }
    public string? MenstrualPhase { get; set; }
    public string? Icd10Code { get; set; }
    /// <summary>Анонімно / кодовано (FR-GAP-004): пацієнт показується кодом A-{рр}-{00000}, результати — лише особисто за кодом і PIN.</summary>
    public bool IsAnonymous { get; set; }
    /// <summary>Ідентифікатори або коди профілів.</summary>
    public List<string> ProfileIds { get; set; } = new();
    /// <summary>Ідентифікатори або коди тестів.</summary>
    public List<string> TestIds { get; set; } = new();
    public DateTime? OrderDatetime { get; set; }
}

public sealed class UpdateOrderRequest
{
    public string? DoctorId { get; set; }
    public string? DepartmentId { get; set; }
    public bool? IsUrgentCito { get; set; }
    public string? EhealthReferralId { get; set; }
    public string? ClinicalNotes { get; set; }
    public bool? IsPregnant { get; set; }
    public int? PregnancyWeek { get; set; }
    public string? MenstrualPhase { get; set; }
    public string? Icd10Code { get; set; }
}

public sealed class AddTestsRequest
{
    public List<string> TestIds { get; set; } = new();
    public List<string> ProfileIds { get; set; } = new();
}

public sealed class AddSampleRequest
{
    public int TubeTypeId { get; set; }
    public int BiomaterialTypeId { get; set; }
    /// <summary>Тести, які перенести на нову пробірку (необов'язково).</summary>
    public List<string> OrderTestIds { get; set; } = new();
}

public sealed class ReasonRequest
{
    public string Reason { get; set; } = "";
}

public sealed class CollectChecklist
{
    public bool IdVerified { get; set; } = true;
    /// <summary>Спосіб ідентифікації (FR-GAP-002, ISO 15189 7.2.6): NAME_DOB — ПІБ + дата народження; NAME_DOCUMENT — ПІБ + документ.</summary>
    public string? IdMethod { get; set; }
    /// <summary>Дата народження, названа пацієнтом (для NAME_DOB) — звіряється з карткою.</summary>
    public DateTime? BirthDate { get; set; }
    /// <summary>Тип і номер документа (для NAME_DOCUMENT).</summary>
    public string? DocumentType { get; set; }
    public string? DocumentNumber { get; set; }
    public bool Fasting { get; set; } = true;
    public bool OrderOfDraw { get; set; } = true;
    public bool Mixing { get; set; } = true;
}

public sealed class CollectSampleRequest
{
    public CollectChecklist? Checklist { get; set; }
    public double? VolumeMl { get; set; }
    public DateTime? CollectedAt { get; set; }
    public string? ExternalBarcode { get; set; }
    /// <summary>Пункт забору (tn_division), якщо відрізняється від пункту реєстрації замовлення (FR-PRE-001).</summary>
    public string? CollectionPointId { get; set; }
}

public sealed class ReceiveSampleRequest
{
    public bool IsHemolyzed { get; set; }
    public bool IsLipemic { get; set; }
    public bool IsIcteric { get; set; }
    public bool IsClotted { get; set; }
    public bool IsInsufficientVolume { get; set; }
    /// <summary>Температура пробірки при прийомі, °C (FR-LOG-002).</summary>
    public double? TemperatureC { get; set; }
    /// <summary>Лаборант позначає порушення холодового ланцюга (з поясненням).</summary>
    public bool IsColdChainViolated { get; set; }
    public string? ColdChainNote { get; set; }
    public string? Notes { get; set; }
}

public sealed class SampleFlagsRequest
{
    public bool? IsHemolyzed { get; set; }
    public bool? IsLipemic { get; set; }
    public bool? IsIcteric { get; set; }
    public bool? IsClotted { get; set; }
    public bool? IsInsufficientVolume { get; set; }
    /// <summary>Позначити (true, з поясненням) або зняти (false) порушення холодового ланцюга пробірки.</summary>
    public bool? IsColdChainViolated { get; set; }
    public string? ColdChainNote { get; set; }
    public double? VolumeMl { get; set; }
    public int? TubeTypeId { get; set; }
    public int? BiomaterialTypeId { get; set; }
}

public sealed class RejectSampleRequest
{
    public string Reason { get; set; } = "";
    public bool CreateRepeatOrder { get; set; }
}

public sealed class ResultInputRequest
{
    public double? NumericValue { get; set; }
    public string? StringValue { get; set; }
    /// <summary>Текст висновку для патогістології/цитології (resultType REPORT).</summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(MedLink.LIS.Api.Infrastructure.JsonTextOrObjectConverter))]
    public string? ReportText { get; set; }
    public string? Comment { get; set; }
    public string? Unit { get; set; }
    public string? AnalyzerId { get; set; }
    public double? DilutionFactor { get; set; }
    public bool ValueIsFinal { get; set; }
    /// <summary>Методика вручну (FR-TND-026) і причина, якщо відрізняється від автовизначеної.</summary>
    public string? MethodCode { get; set; }
    public string? MethodReason { get; set; }
    /// <summary>Причина виправлення (код зі списку GET /results/correction-reasons + текст): обов'язкова, коли змінюється наявне значення.</summary>
    public string? ReasonCode { get; set; }
    public string? ReasonText { get; set; }
}

/// <summary>Рядок історії показника (B4): хто, дія, причина, джерело.</summary>
public sealed class ResultHistoryDto
{
    public string Id { get; set; } = "";
    public int Version { get; set; }
    public string Action { get; set; } = "";
    public string ActionLabel { get; set; } = "";
    public double? NumericValue { get; set; }
    public string? StringValue { get; set; }
    /// <summary>Повний текст висновку (не обрізаний).</summary>
    public string? ReportText { get; set; }
    public string? Flag { get; set; }
    public string? ActorId { get; set; }
    public string? ActorName { get; set; }
    /// <summary>EMPLOYEE | INSTRUMENT | SYSTEM</summary>
    public string ActorKind { get; set; } = "SYSTEM";
    public DateTime At { get; set; }
    public DateTime? MeasuredAt { get; set; }
    public string? Comment { get; set; }
    public string? MethodCode { get; set; }
    public string? ReasonCode { get; set; }
    public string? ReasonName { get; set; }
    public string? ReasonText { get; set; }
    /// <summary>INSTRUMENT | MANUAL | CORRECTION</summary>
    public string? Source { get; set; }
    public string? SourceLabel { get; set; }
    public string? RawMessageId { get; set; }
    /// <summary>Для виправлення: що передав прилад.</summary>
    public string? InstrumentValue { get; set; }
}

public sealed class DeleteResultRequest
{
    public string? ReasonCode { get; set; }
    public string? ReasonText { get; set; }
}

public sealed class RerunRequest
{
    public string? Reason { get; set; }
    public double? DilutionFactor { get; set; }
    /// <summary>Інша методика для повтору (FR-TND-026); потрібна причина.</summary>
    public string? MethodCode { get; set; }
}

public sealed class AcceptAttemptRequest
{
    public string AttemptId { get; set; } = "";
    public string? Comment { get; set; }
}

public sealed class FormulaCheckRequest
{
    public string? Code { get; set; }
    public string? Formula { get; set; }
}

public sealed class VerifyRequest
{
    public string? Comment { get; set; }
    public bool Override { get; set; }
}

public sealed class VerifyBatchRequest
{
    public List<string> OrderTestIds { get; set; } = new();
    public string? Comment { get; set; }
    /// <summary>Явне підтвердження відхилень L/H: перелік id результатів поза нормою, які лікар переглянув і верифікує групою. Без нього відхилення в групі не верифікуються.</summary>
    public List<string>? ConfirmedAbnormalIds { get; set; }
}

public sealed class AutoVerifyRequest
{
    public List<string>? OrderTestIds { get; set; }
}

public sealed class AssignAnalyzerRequest
{
    public string? AnalyzerId { get; set; }
}

public sealed class TransitionRequest
{
    public string Status { get; set; } = "";
    public string? Comment { get; set; }
}

// ------------------------------------------------------------------ план пробірок (FR-PRE-004)
public sealed class TubePlanRequest
{
    public List<string> ProfileIds { get; set; } = new();
    public List<string> TestIds { get; set; } = new();
    /// <summary>Для дозамовлення: план з урахуванням наявних пробірок замовлення.</summary>
    public string? OrderId { get; set; }
}

public sealed class TubePlanTestDto
{
    public string TestId { get; set; } = "";
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public double? RequiredVolumeMl { get; set; }
    /// <summary>false — тест уже був у цій пробірці (дозамовлення).</summary>
    public bool IsNew { get; set; } = true;
}

public sealed class TubePlanItemDto
{
    public int Index { get; set; }
    public string? ExistingSampleId { get; set; }
    public string? ExistingBarcode { get; set; }
    public int TubeTypeId { get; set; }
    public string? TubeCode { get; set; }
    public string? TubeName { get; set; }
    public string? ColorCode { get; set; }
    public string? Anticoagulant { get; set; }
    public int InversionsCount { get; set; }
    public int OrderOfDrawIndex { get; set; }
    public int BiomaterialTypeId { get; set; }
    public string? BiomaterialName { get; set; }
    public string? CompatibilityGroup { get; set; }
    public bool IsSeparate { get; set; }
    public double? CapacityMl { get; set; }
    public double UsedVolumeMl { get; set; }
    public int? MaxTests { get; set; }
    public List<string> Reasons { get; set; } = new();
    public List<string> ReasonTexts { get; set; } = new();
    public List<TubePlanTestDto> Tests { get; set; } = new();
}

public sealed class TubePlanDto
{
    public List<TubePlanItemDto> Tubes { get; set; } = new();
    public int NewTubesCount { get; set; }
    public List<string> Warnings { get; set; } = new();
}
