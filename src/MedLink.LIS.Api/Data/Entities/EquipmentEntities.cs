// Обладнання (FR-GAP-032.1…032.6, FR-TL-017/018): паспорт приладу, документи, журнал подій без видалення, план ТО за чек-листом,
// простої й повернення в роботу після ВКЯ, look-back результатів після інциденту, графіки (гістограми/скатерограми) з приладу.
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

/// <summary>[ЛІС] Паспорт приладу (1:1 з lab_analyzer): інвентарні дані, сервіс, гарантія, технічний стан з приладу.</summary>
[Table("lab_equipment_passport")]
public class LabEquipmentPassport : TenantEntity
{
    [MaxLength(64)] public string AnalyzerId { get; set; } = "";
    [MaxLength(64)] public string? InventoryNumber { get; set; }
    [MaxLength(128)] public string? SerialNumber { get; set; }
    [MaxLength(256)] public string? Manufacturer { get; set; }
    [MaxLength(256)] public string? Model { get; set; }
    public int? ManufactureYear { get; set; }
    [MaxLength(256)] public string? Supplier { get; set; }
    [MaxLength(256)] public string? ServiceOrganization { get; set; }
    /// <summary>Контакти сервісної організації (телефон, e-mail, інженер).</summary>
    [MaxLength(1024)] public string? ServiceContacts { get; set; }
    public DateTime? CommissionedOn { get; set; }
    public DateTime? WarrantyUntil { get; set; }
    [MaxLength(2048)] public string? Note { get; set; }

    // --- технічний стан з приладу (FR-TL-018) ---
    /// <summary>OK | WARNING | ERROR | UNKNOWN (EquipmentTechStates).</summary>
    [MaxLength(16)] public string TechState { get; set; } = EquipmentTechStates.Unknown;
    [MaxLength(64)] public string? TechStateCode { get; set; }
    [MaxLength(1024)] public string? TechStateMessage { get; set; }
    public DateTime? TechStateAt { get; set; }
    /// <summary>Рівні реагентів/витратних матеріалів з приладу: JSON [{name, percent, remaining}].</summary>
    public string? ReagentLevelsJson { get; set; }
}

public static class EquipmentTechStates
{
    public const string Ok = "OK", Warning = "WARNING", Error = "ERROR", Unknown = "UNKNOWN";
    public static readonly string[] All = { Ok, Warning, Error, Unknown };
    public static string Label(string s) => s switch { Ok => "Норма", Warning => "Попередження", Error => "Помилка", _ => "Невідомо" };
}

/// <summary>[ЛІС] Документ приладу: акт введення, протокол верифікації методик (FR-GAP-033), інструкція, сертифікат повірки.</summary>
[Table("lab_equipment_document")]
public class LabEquipmentDocument : TenantEntity
{
    [MaxLength(64)] public string AnalyzerId { get; set; } = "";
    /// <summary>COMMISSIONING_ACT | VERIFICATION_PROTOCOL | MANUAL | CERTIFICATE | OTHER</summary>
    [MaxLength(32)] public string Kind { get; set; } = "OTHER";
    [MaxLength(256)] public string FileName { get; set; } = "";
    [MaxLength(128)] public string ContentType { get; set; } = "application/octet-stream";
    public long SizeBytes { get; set; }
    public byte[] Content { get; set; } = Array.Empty<byte>();
    [MaxLength(512)] public string? Note { get; set; }
    [MaxLength(64)] public string? UploadedById { get; set; }
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// [ЛІС] Подія журналу приладу (FR-GAP-032.2): ТО, калібрування, ремонт, інцидент, оновлення ПЗ, переміщення, повірка, зміна статусу,
/// повідомлення приладу (FR-TL-018). Записи не видаляються (405), лише виправляються з причиною (Revision++, аудит до/після).
/// </summary>
[Table("lab_equipment_event")]
public class LabEquipmentEvent : TenantEntity
{
    [MaxLength(64)] public string AnalyzerId { get; set; } = "";
    /// <summary>Тип події (EquipmentEventKinds).</summary>
    [MaxLength(32)] public string Kind { get; set; } = EquipmentEventKinds.Incident;
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? EndedAt { get; set; }
    /// <summary>Виконавець-працівник (org_employee).</summary>
    [MaxLength(64)] public string? PerformerId { get; set; }
    /// <summary>Сервісний інженер (зовнішній виконавець), ПІБ і організація.</summary>
    [MaxLength(256)] public string? PerformerExternal { get; set; }
    [MaxLength(4000)] public string Description { get; set; } = "";
    [MaxLength(2048)] public string? ReplacedParts { get; set; }
    /// <summary>Вплив на результати пацієнтів: так — CAPA і look-back (FR-GAP-032.6).</summary>
    public bool AffectsResults { get; set; }
    /// <summary>MANUAL | DEVICE (повідомлення приладу) | SYSTEM (зміна статусу, повернення в роботу).</summary>
    [MaxLength(16)] public string Source { get; set; } = "MANUAL";
    /// <summary>Для повідомлень приладу: INFO | WARNING | ERROR.</summary>
    [MaxLength(16)] public string? Severity { get; set; }
    [MaxLength(64)] public string? DeviceCode { get; set; }
    /// <summary>План ТО, за яким виконано подію; результат чек-листа — JSON [{item, done, note}].</summary>
    [MaxLength(64)] public string? PlanId { get; set; }
    public string? ChecklistJson { get; set; }
    [MaxLength(64)] public string? CalibrationId { get; set; }
    [MaxLength(64)] public string? DowntimeId { get; set; }
    /// <summary>Невідповідність (CAPA), створена через вплив на результати.</summary>
    [MaxLength(64)] public string? NonconformityId { get; set; }
    /// <summary>Підпис запису (FR-GAP-042): хто й коли підтвердив.</summary>
    [MaxLength(64)] public string? SignedById { get; set; }
    public DateTime? SignedAt { get; set; }
    public int Revision { get; set; } = 1;
    [MaxLength(1024)] public string? CorrectionReason { get; set; }
    [MaxLength(64)] public string? RecordedById { get; set; }
}

public static class EquipmentEventKinds
{
    public const string MaintDaily = "MAINT_DAILY", MaintWeekly = "MAINT_WEEKLY", MaintMonthly = "MAINT_MONTHLY", MaintService = "MAINT_SERVICE",
        Calibration = "CALIBRATION", Repair = "REPAIR", Incident = "INCIDENT", Software = "SOFTWARE_UPDATE", Relocation = "RELOCATION",
        Verification = "VERIFICATION", StatusChange = "STATUS_CHANGE", DeviceMessage = "DEVICE_MESSAGE", ReturnToService = "RETURN_TO_SERVICE";
    public static readonly string[] All = { MaintDaily, MaintWeekly, MaintMonthly, MaintService, Calibration, Repair, Incident, Software, Relocation, Verification, StatusChange, DeviceMessage, ReturnToService };
    /// <summary>Типи, які записує користувач вручну (решту — система й прилад).</summary>
    public static readonly string[] Manual = { MaintDaily, MaintWeekly, MaintMonthly, MaintService, Calibration, Repair, Incident, Software, Relocation, Verification };
    public static readonly string[] Maintenance = { MaintDaily, MaintWeekly, MaintMonthly, MaintService };
    /// <summary>Події, що показуються мітками на карті Леві-Дженнінгса (FR-GAP-032.5, FR-QC-016).</summary>
    public static readonly string[] QcChartMarkers = { MaintService, MaintMonthly, Calibration, Repair, Incident, Software, Relocation, Verification, ReturnToService };
    public static string Label(string s) => s switch
    {
        MaintDaily => "Щоденне ТО", MaintWeekly => "Щотижневе ТО", MaintMonthly => "Щомісячне ТО", MaintService => "Планове сервісне ТО",
        Calibration => "Калібрування", Repair => "Ремонт", Incident => "Відмова / інцидент", Software => "Оновлення ПЗ", Relocation => "Переміщення",
        Verification => "Метрологічна повірка", StatusChange => "Зміна статусу", DeviceMessage => "Повідомлення приладу", ReturnToService => "Повернення в роботу", _ => s
    };
}

/// <summary>[ЛІС] План (регламент) ТО: для приладу або моделі приладу; чек-лист дій зі СОП і періодичність (FR-GAP-032.3).</summary>
[Table("lab_equipment_maintenance_plan")]
public class LabEquipmentMaintenancePlan : TenantEntity
{
    /// <summary>Прилад; порожньо — план для моделі (AnalyzerTypeId) і діє на всі прилади моделі.</summary>
    [MaxLength(64)] public string? AnalyzerId { get; set; }
    public int? AnalyzerTypeId { get; set; }
    [MaxLength(256)] public string Name { get; set; } = "";
    /// <summary>Тип події ТО: MAINT_DAILY | MAINT_WEEKLY | MAINT_MONTHLY | MAINT_SERVICE.</summary>
    [MaxLength(32)] public string Kind { get; set; } = EquipmentEventKinds.MaintDaily;
    /// <summary>Періодичність, діб (щоденне — 1, щотижневе — 7…).</summary>
    public int PeriodDays { get; set; } = 1;
    /// <summary>Час доби (за Києвом), до якого ТО має бути відмічене, «HH:mm».</summary>
    [MaxLength(5)] public string DueTime { get; set; } = "10:00";
    /// <summary>Чек-лист: JSON-масив рядків (дії зі СОП).</summary>
    public string ChecklistJson { get; set; } = "[]";
    [MaxLength(64)] public string? SopCode { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>[ЛІС] Простій приладу (FR-GAP-032.4): від переходу в ТО/ремонт до повернення в роботу.</summary>
[Table("lab_equipment_downtime")]
public class LabEquipmentDowntime : TenantEntity
{
    [MaxLength(64)] public string AnalyzerId { get; set; } = "";
    /// <summary>MAINTENANCE | REPAIR | RETIRED — статус, у який перевели прилад.</summary>
    [MaxLength(16)] public string Status { get; set; } = AnalyzerServiceStatuses.Maintenance;
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? EndedAt { get; set; }
    [MaxLength(1024)] public string Reason { get; set; } = "";
    [MaxLength(64)] public string? StartedById { get; set; }
    [MaxLength(64)] public string? EndedById { get; set; }
    /// <summary>Як прилад повернули в роботу: QC (успішна ВКЯ) | JUSTIFICATION (обґрунтування лікаря-лаборанта) | NOT_REQUIRED.</summary>
    [MaxLength(16)] public string? ReturnMode { get; set; }
    [MaxLength(2048)] public string? ReturnJustification { get; set; }
    /// <summary>Результат перевірки ВКЯ при поверненні: JSON.</summary>
    public string? QcCheckJson { get; set; }
}

/// <summary>[ЛІС] Результат «під підозрою» після інциденту з впливом (look-back, FR-GAP-032.6).</summary>
[Table("lab_equipment_lookback")]
public class LabEquipmentLookback : TenantEntity
{
    [MaxLength(64)] public string EventId { get; set; } = "";
    [MaxLength(64)] public string AnalyzerId { get; set; } = "";
    [MaxLength(64)] public string OrderTestId { get; set; } = "";
    [MaxLength(64)] public string? ResultId { get; set; }
    [MaxLength(64)] public string? OrderId { get; set; }
    [MaxLength(64)] public string TestCode { get; set; } = "";
    [MaxLength(64)] public string? Barcode { get; set; }
    public DateTime MeasuredAt { get; set; }
    /// <summary>PENDING | REVIEWED | CORRECTED</summary>
    [MaxLength(16)] public string Status { get; set; } = "PENDING";
    [MaxLength(64)] public string? ReviewedById { get; set; }
    public DateTime? ReviewedAt { get; set; }
    [MaxLength(1024)] public string? Note { get; set; }
}

/// <summary>[ЛІС] Графік із приладу, прикріплений до результату (FR-TL-017): зображення (HL7 OBX ED) або масив каналів гістограми/скатерограми.</summary>
[Table("lab_result_attachment")]
public class LabResultAttachment : TenantEntity
{
    [MaxLength(64)] public string? OrderTestId { get; set; }
    [MaxLength(64)] public string? SampleId { get; set; }
    [MaxLength(64)] public string? OrderId { get; set; }
    [MaxLength(64)] public string? AnalyzerId { get; set; }
    /// <summary>IMAGE | HISTOGRAM | SCATTERGRAM</summary>
    [MaxLength(16)] public string Kind { get; set; } = "HISTOGRAM";
    /// <summary>Канал/назва: RBC, PLT, WBC, DIFF…</summary>
    [MaxLength(64)] public string Channel { get; set; } = "";
    [MaxLength(256)] public string? Title { get; set; }
    [MaxLength(64)] public string? ContentType { get; set; }
    /// <summary>Зображення (PNG/BMP/JPEG) — для IMAGE.</summary>
    public byte[]? Data { get; set; }
    /// <summary>Канали гістограми (JSON-масив чисел) або точки скатерограми (JSON [[x,y],…]).</summary>
    public string? SeriesJson { get; set; }
    /// <summary>HL7_ED | HL7_NA | ARRAY | MANUAL</summary>
    [MaxLength(16)] public string Source { get; set; } = "ARRAY";
    /// <summary>Друкувати на бланку (за налаштуванням показника).</summary>
    public bool ShowOnReport { get; set; }
    public DateTime ReceivedAt { get; set; } = DateTime.UtcNow;
}
