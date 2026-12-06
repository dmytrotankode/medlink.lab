// Системні таблиці: аудит, налаштування лабораторії, нумератори, лічильники
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

[Table("lab_audit_log")]
public class LabAuditLog : ITenantScoped
{
    [Key, MaxLength(64)] public string Id { get; set; } = Guid.NewGuid().ToString();
    public string TenantId { get; set; } = "";
    [MaxLength(64)] public string? UserId { get; set; }
    [MaxLength(256)] public string? UserName { get; set; }
    [MaxLength(64)] public string Action { get; set; } = "";
    [MaxLength(64)] public string Entity { get; set; } = "";
    [MaxLength(64)] public string? EntityId { get; set; }
    public string? BeforeJson { get; set; }
    public string? AfterJson { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
    [MaxLength(64)] public string? Ip { get; set; }
    [MaxLength(512)] public string? Comment { get; set; }
}

[Table("lab_settings")]
public class LabSettings : TenantEntity
{
    [NotMapped] public string Name { get; set; } = "Клініко-діагностична лабораторія MedLink";
    [NotMapped] public string? Edrpou { get; set; }
    [NotMapped] public string? Address { get; set; }
    [NotMapped] public string? Phone { get; set; }
    [NotMapped] public string? Email { get; set; }
    [NotMapped] public string? LicenseNumber { get; set; }
    [NotMapped] public string? LogoBase64 { get; set; }
    [NotMapped] public string ReportLanguage { get; set; } = "uk";
    [NotMapped] public string? EhealthClientId { get; set; }
    [NotMapped] public string? EhealthLegalEntityId { get; set; }
    [MaxLength(256)] public string? DirectorName { get; set; }
    [MaxLength(128)] public string? WorkingHours { get; set; }
    [MaxLength(64)] public string OrderNumberMask { get; set; } = "{yyMM}-{000000}";
    [MaxLength(16)] public string? BarcodePrefix { get; set; }
    public string? ReportFooter { get; set; }
    [MaxLength(32)] public string? PanicPhone { get; set; }
    public double ColdChainMinC { get; set; } = 2.0;
    public double ColdChainMaxC { get; set; } = 8.0;
    // Принтер етикеток (друк виконує локальний print-агент коннектора; TCP/RAW 9100, без UDP)
    [MaxLength(128)] public string? LabelPrinterHost { get; set; }
    public int LabelPrinterPort { get; set; } = 9100;
    [MaxLength(128)] public string? LabelPrinterName { get; set; }
    /// <summary>Прапорці шаблонів бланка (JSON): {"final":true,"preliminary":true,"cito":true,"showPreviousValues":true,"showQr":true}</summary>
    public string ReportTemplatesJson { get; set; } = "{\"final\":true,\"preliminary\":true,\"cito\":true,\"showPreviousValues\":true,\"showQr\":true}";
    public bool ModuleQc { get; set; } = true;
    public bool ModuleReagents { get; set; } = true;
    public bool ModuleBiobank { get; set; } = true;
    public bool ModuleMicrobiology { get; set; } = true;
    public bool ModulePreanalytics { get; set; }
    public bool ModulePathologyExt { get; set; } = true;
    public bool ModuleQueue { get; set; }
    public bool ModuleDoctorPortal { get; set; }
    public bool ModuleClinicPortal { get; set; }
    /// <summary>Журнал невідповідностей (FR-GAP-034): однакові причини відбраковки одного пункту за добу — один запис (лічильник подій).</summary>
    public bool NcGroupRejectionsDaily { get; set; }
    /// <summary>За скільки днів до строку нагадувати відповідальному за коригувальну дію (0 — не нагадувати).</summary>
    public int NcReminderDaysBefore { get; set; } = 1;
    /// <summary>Відповідальний за якість (org_employee): може закривати записи CAPA так само, як власник права NonconformityClose.</summary>
    [MaxLength(64)] public string? NcQualityManagerId { get; set; }
    /// <summary>Відбраковки → невідповідність: ALL — кожна; LISTED — лише з причинами NcRejectionReasonCodes; NONE — не реєструвати.</summary>
    [MaxLength(8)] public string NcRejectionMode { get; set; } = "ALL";
    [MaxLength(512)] public string? NcRejectionReasonCodes { get; set; }
    /// <summary>Сповіщення пацієнту про замовлення лише з конфіденційними тестами (FR-GAP-004.4): NONE — не надсилати; CONTACT_DOCTOR — «зверніться до лікаря» без посилання на результати.</summary>
    [MaxLength(16)] public string ConfidentialPatientNotice { get; set; } = "NONE";
    public bool ModuleFinance { get; set; }
    public bool ModuleBloodGroupJournal { get; set; } = true;
    [MaxLength(32)] public string? ClinicProfile { get; set; }
    [MaxLength(24)] public string IdentificationScheme { get; set; } = "TUBE_UNIQUE";
    public bool PreprintedBarcodes { get; set; }
    public bool RequireDoctorVerification { get; set; } = true;
    public bool LockClosedOrders { get; set; }
    public int ResultAcceptWindowDays { get; set; }
    public bool AcceptLongBarcodes { get; set; }
    public bool SimplifiedProcess { get; set; }
    public bool RequireCollectChecklist { get; set; }
    /// <summary>Ідентифікація пацієнта при заборі за двома ідентифікаторами обов'язкова (FR-GAP-002, ISO 15189 7.2.6): ПІБ + дата народження або документ.</summary>
    public bool RequireTwoPatientIdentifiers { get; set; }
    /// <summary>Вікно виявлення дублікатів призначень, год (FR-GAP-055): той самий тест пацієнту за цей період — попередження. 0 — вимкнено.</summary>
    public int DuplicateOrderWindowHours { get; set; } = 24;
    /// <summary>Передача даних клініці/страховій/зовнішній лабораторії лише за зафіксованою згодою пацієнта (FR-REF-005).</summary>
    public bool RequireTransferConsent { get; set; }
    public bool BlockOnExpiredCalibration { get; set; }
    public int CalibrationWarnDays { get; set; } = 7;
    public bool ReagentWriteOff { get; set; }
    public bool CriticalNotifyEnabled { get; set; }
    public int CriticalEscalationMinutes { get; set; } = 30;
    [MaxLength(64)] public string? CriticalEscalationEmployeeId { get; set; }
    [MaxLength(16)] public string CompetencyCheckMode { get; set; } = "OFF";
    /// <summary>Де перевіряти допуск (FR-GAP-040): VERIFY — при верифікації (типово), ENTRY — при ручному введенні результату, BOTH — в обох точках.</summary>
    [MaxLength(16)] public string CompetencyCheckPoint { get; set; } = "VERIFY";
    /// <summary>Система одиниць на бланку (FR-GAP-051): AS_ENTERED — як введено (типово), SI, TRADITIONAL — перерахунок за правилами lab_unit_conversion.</summary>
    [MaxLength(16)] public string ReportUnitSystem { get; set; } = "AS_ENTERED";
    public int CourierMaxTransitMinutes { get; set; } = 240;
    [MaxLength(256)] public string BloodGroupTestCodes { get; set; } = "BLOOD_ABO";
    public bool BloodGroupJournalOnlyVerified { get; set; }
    [MaxLength(256)] public string RhTestCodes { get; set; } = "RH_FACTOR";
    [MaxLength(512)] public string? MisOpenUrlTemplate { get; set; }
    [MaxLength(24)] public string RoutingStrategy { get; set; } = "PRIORITY_THEN_LOAD";
    public int RerouteOnOfflineMinutes { get; set; } = 30;
    public bool AutoRerouteOffline { get; set; }
    public bool RequireDistributionConfirmation { get; set; } = true;
    /// <summary>E2: реакція на порушення ВКЯ — WARN (лише попередження, ХОКЛ) | BLOCK (блокування пари).</summary>
    [MaxLength(16)] public string QcEnforcementMode { get; set; } = "BLOCK";
    /// <summary>E2: автоматично переносити чергу на інший прилад при порушенні ВКЯ (за замовчуванням вимкнено).</summary>
    public bool QcRerouteOnFail { get; set; }
    /// <summary>F1: прийом пробірки з PENDING одним скануванням (забір + прийом).</summary>
    public bool ReceiveAllowsUncollected { get; set; }
    /// <summary>F1: джерела направлень, для яких етап прийому пропускається (коди ReferralSources через кому).</summary>
    [MaxLength(256)] public string? SkipReceptionSources { get; set; }
    public int DistributionTargetMinutes { get; set; } = 15;
    [MaxLength(256)] public string InterventionCategories { get; set; } = "laboratory_procedure";
    [MaxLength(64)] public string InterventionSyncCron { get; set; } = "0 3 * * *";
    public int EhealthSessionTtlMinutes { get; set; } = 30;
    public int EhealthSessionIdleMinutes { get; set; } = 15;
    public bool EhealthSubmitInpatient { get; set; }
    public bool ProgressiveRelease { get; set; } = true;
    public bool ConclusionTemplatesEnabled { get; set; } = true;
    [MaxLength(16)] public string ResultPublishOn { get; set; } = "RELEASED";
    [MaxLength(128)] public string? PathDoubleSignTypes { get; set; }
    /// <summary>Нормативи етапів TAT для дашборду (FR-TAT-006), JSON «етап → хвилини»; порожньо — типові (забір 15, логістика 45, бракераж+аналіз 45, верифікація 30).</summary>
    public string? TatStageNormsJson { get; set; }
    public int PathologyCitoTargetMinutes { get; set; } = 20;
    public int PathologyFixationMinHours { get; set; } = 6;
    public int PathologyFixationMaxHours { get; set; } = 72;
    public bool PathologyMirrorToSimplexCabinet { get; set; }

    // ---- Політика верифікації (рішення 1 наради з ХОКЛ 04.12.2026) ----
    /// <summary>OFF — усе верифікує людина без позначок; PRECHECK — система позначає чисті, верифікує людина (типово); FULL — дозволене автоверифікується.</summary>
    [MaxLength(16)] public string AutoverifyMode { get; set; } = "PRECHECK";
    public bool AutoverifySuspended { get; set; }
    public DateTime? AutoverifySuspendedAt { get; set; }
    [MaxLength(64)] public string? AutoverifySuspendedBy { get; set; }
    [MaxLength(512)] public string? AutoverifySuspendReason { get; set; }
    /// <summary>Відхилення L/H у груповій дії: CONFIRM — з явним переліком; SINGLE — лише поштучно.</summary>
    [MaxLength(16)] public string VerifyAbnormalInGroup { get; set; } = "CONFIRM";
    /// <summary>Ручні значення в груповій дії: CONFIRM | SINGLE.</summary>
    [MaxLength(16)] public string VerifyManualInGroup { get; set; } = "CONFIRM";
    public bool VerifyCleanOrdersBulk { get; set; } = true;
    /// <summary>Самоверифікація: ALLOW_MARKED — дозволено з позначкою; FORBID — заборонено.</summary>
    [MaxLength(16)] public string VerifySelfPolicy { get; set; } = "ALLOW_MARKED";
    [MaxLength(16)] public string VerifyOwnCorrection { get; set; } = "ALLOW_MARKED";

    // ---- Критичні значення (рішення 2) ----
    /// <summary>BEFORE_VERIFY — верифікація лише після запису сповіщення; AFTER_WITHIN_N — видати одразу, записати протягом N хв (типово); OPTIONAL — запис необов'язковий.</summary>
    [MaxLength(16)] public string CriticalNotifyMode { get; set; } = "AFTER_WITHIN_N";
    /// <summary>Дозволені способи сповіщення через кому: PHONE, IN_PERSON, MIS, LIS, SMS, MESSENGER, OTHER.</summary>
    [MaxLength(128)] public string CriticalMethods { get; set; } = "PHONE,IN_PERSON,MIS,LIS,OTHER";
    public bool CriticalReadbackRequired { get; set; } = true;
    public bool CriticalPhoneRequired { get; set; }
    public bool CriticalRequireDoctorComment { get; set; } = true;

    [NotMapped]
    public Dictionary<string, bool> ReportTemplates
    {
        get => System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, bool>>(ReportTemplatesJson) ?? new();
        set => ReportTemplatesJson = System.Text.Json.JsonSerializer.Serialize(value);
    }

    [NotMapped]
    public string DefaultLabelSize => ReportTemplates.TryGetValue("labelSize50x25", out var s) && s ? "50x25" : "30x20";

    [NotMapped]
    public string ReportPageSize => ReportTemplates.TryGetValue("pageSizeA5", out var a5) && a5 ? "A5" : "A4";

    [NotMapped]
    public string BarcodeSymbology => ReportTemplates.TryGetValue("symbologyEan13", out var e) && e ? "EAN13" : (ReportTemplates.TryGetValue("symbologyCode39", out var c) && c ? "CODE39" : "Code128");
}

[Table("lab_numerator")]
public class LabNumerator : ITenantScoped
{
    [Key, MaxLength(64)] public string Code { get; set; } = "";
    public string TenantId { get; set; } = "";
    [MaxLength(128)] public string Name { get; set; } = "";
    [MaxLength(64)] public string Mask { get; set; } = "{yyMM}-{000000}";
    [NotMapped] public long CurrentValue { get; set; }
    /// <summary>Ключ періоду (yyMM) — при зміні лічильник скидається.</summary>
    [NotMapped] public string? PeriodKey { get; set; }
    public bool ResetByPeriod { get; set; } = true;
    public DateTime? ModifiedOn { get; set; }
}

[Table("lab_seed_marker")]
public class LabSeedMarker : ITenantScoped
{
    [Key, MaxLength(64)] public string Code { get; set; } = "";
    public string TenantId { get; set; } = "";
    public DateTime AppliedOn { get; set; } = DateTime.UtcNow;
    [MaxLength(256)] public string? Note { get; set; }
}