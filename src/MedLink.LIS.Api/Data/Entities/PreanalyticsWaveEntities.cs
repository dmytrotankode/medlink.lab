// Преаналітика-хвиля (пакет 3.5): профіль пункту забору (FR-PRE-001), події PWA кур'єра (FR-GAP-071), резервний пул штрихкодів (FR-TL-023),
// інциденти простою ЛІС (FR-TL-024), робочі штативи (FR-TND-025), журнал офлайн-синхронізації (FR-TND-006),
// політика зберігання зразків і акти утилізації (FR-GAP-050).
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

/// <summary>[ЛІС] Профіль пункту забору (FR-PRE-001): адреса, графік, відповідальна медсестра, кур'єрський маршрут, типовий набір тари. Один рядок на підрозділ.</summary>
[Table("lab_collection_point_profile")]
public class LabCollectionPointProfile : TenantEntity
{
    /// <summary>Підрозділ (tn_division) виду COLLECTION_POINT.</summary>
    [MaxLength(64)] public string DivisionId { get; set; } = "";
    /// <summary>Адреса пункту (якщо в tn_division не задано або відрізняється).</summary>
    [MaxLength(512)] public string? Address { get; set; }
    /// <summary>Графік роботи, напр. «Пн–Пт 07:30–12:00; Сб 08:00–11:00».</summary>
    [MaxLength(512)] public string? WorkSchedule { get; set; }
    /// <summary>Відповідальна медсестра (org_employee).</summary>
    [MaxLength(64)] public string? ResponsibleNurseId { get; set; }
    /// <summary>Кур'єрський маршрут (lab_courier_route).</summary>
    [MaxLength(64)] public string? CourierRouteId { get; set; }
    /// <summary>Типовий набір тари: JSON [{"tubeTypeId":1,"quantity":50}].</summary>
    public string? DefaultTubeSetJson { get; set; }
    [MaxLength(1024)] public string? Notes { get; set; }

    [ForeignKey(nameof(DivisionId))] public TnDivision? Division { get; set; }
    [ForeignKey(nameof(CourierRouteId))] public LabCourierRoute? CourierRoute { get; set; }
}

/// <summary>[ЛІС] Подія сканування з PWA кур'єра (FR-GAP-071): що відскановано, де (геомітка), температура, коли; ідемпотентність за client_event_id (офлайн-черга браузера).</summary>
[Table("lab_courier_scan")]
public class LabCourierScan : TenantEntity
{
    /// <summary>Ідентифікатор події, згенерований у браузері (повторна синхронізація не дублює подію).</summary>
    [MaxLength(64)] public string ClientEventId { get; set; } = "";
    /// <summary>Відсканований код: номер маніфесту, штрихкод транспортного контейнера або пробірки.</summary>
    [MaxLength(64)] public string Code { get; set; } = "";
    /// <summary>PICKUP | STOP | ARRIVAL (CheckpointKinds).</summary>
    [MaxLength(16)] public string Action { get; set; } = CheckpointKinds.Stop;
    [MaxLength(64)] public string? DepartmentId { get; set; }
    [MaxLength(64)] public string? ManifestId { get; set; }
    [MaxLength(64)] public string? CheckpointId { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public double? AccuracyM { get; set; }
    public double? Temperature { get; set; }
    /// <summary>Час сканування на пристрої (UTC).</summary>
    public DateTime ScannedAt { get; set; } = DateTime.UtcNow;
    /// <summary>Час надходження на сервер (для офлайн-подій пізніший за scanned_at).</summary>
    public DateTime SyncedAt { get; set; } = DateTime.UtcNow;
    [MaxLength(64)] public string? CourierId { get; set; }
    [MaxLength(128)] public string? DeviceId { get; set; }
    /// <summary>OK | REJECTED.</summary>
    [MaxLength(16)] public string Result { get; set; } = "OK";
    [MaxLength(512)] public string? Message { get; set; }
}

/// <summary>[ЛІС] Резервний діапазон штрихкодів, виданий пункту забору на випадок простою ЛІС (FR-TL-023). Видача фіксується; номери — {prefix}{число з нулями до digits}.</summary>
[Table("lab_reserve_barcode_range")]
public class LabReserveBarcodeRange : TenantEntity
{
    [MaxLength(64)] public string DivisionId { get; set; } = "";
    [MaxLength(16)] public string Prefix { get; set; } = "";
    public long RangeFrom { get; set; }
    public long RangeTo { get; set; }
    public int Digits { get; set; } = 8;
    public DateTime IssuedAt { get; set; } = DateTime.UtcNow;
    [MaxLength(64)] public string? IssuedById { get; set; }
    /// <summary>Кому видано (ПІБ медсестри/відповідального пункту).</summary>
    [MaxLength(256)] public string? IssuedTo { get; set; }
    /// <summary>ISSUED | CLOSED.</summary>
    [MaxLength(16)] public string Status { get; set; } = "ISSUED";
    [MaxLength(512)] public string? Note { get; set; }

    [ForeignKey(nameof(DivisionId))] public TnDivision? Division { get; set; }
}

/// <summary>[ЛІС] Інцидент простою ЛІС (FR-TL-024): період, звірка після відновлення («звірено»), запис CAPA категорії «ІТ».</summary>
[Table("lab_downtime_incident")]
public class LabDowntimeIncident : TenantEntity
{
    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    [MaxLength(1024)] public string? Reason { get; set; }
    /// <summary>OPEN | RECONCILED.</summary>
    [MaxLength(16)] public string Status { get; set; } = "OPEN";
    public DateTime? ReconciledAt { get; set; }
    [MaxLength(64)] public string? ReconciledById { get; set; }
    [MaxLength(2000)] public string? ReconcileNote { get; set; }
    /// <summary>Підсумок звірки на момент позначки: JSON із кількостями (буфер коннектора, замовлення заднім числом, неприв'язані).</summary>
    public string? SummaryJson { get; set; }
    /// <summary>Запис журналу невідповідностей (CAPA), створений при звірці.</summary>
    [MaxLength(64)] public string? NonconformityId { get; set; }
}

/// <summary>[ЛІС] Робочий штатив підрозділу або аналізатора (FR-TND-025): розмір, нумерація позицій. Відрізняється від архівного штатива біобанку (lab_archive_rack).</summary>
[Table("lab_work_rack")]
public class LabWorkRack : TenantEntity
{
    [MaxLength(64)] public string Code { get; set; } = "";
    [MaxLength(256)] public string Name { get; set; } = "";
    /// <summary>DEPARTMENT | ANALYZER.</summary>
    [MaxLength(16)] public string Kind { get; set; } = "DEPARTMENT";
    [MaxLength(64)] public string? DepartmentId { get; set; }
    [MaxLength(64)] public string? AnalyzerId { get; set; }
    public int PositionsCount { get; set; } = 50;
    /// <summary>FREE | IN_USE (звільняється після завершення).</summary>
    [MaxLength(16)] public string Status { get; set; } = "FREE";
    public bool IsActive { get; set; } = true;
}

/// <summary>[ЛІС] Позиція проби у робочому штативі (FR-TND-025). Звільнена позиція (released_at) зберігається як історія.</summary>
[Table("lab_work_rack_position")]
public class LabWorkRackPosition : TenantEntity
{
    [MaxLength(64)] public string RackId { get; set; } = "";
    public int Position { get; set; }
    [MaxLength(64)] public string SampleId { get; set; } = "";
    [MaxLength(32)] public string Barcode { get; set; } = "";
    public DateTime PlacedAt { get; set; } = DateTime.UtcNow;
    [MaxLength(64)] public string? PlacedById { get; set; }
    public DateTime? ReleasedAt { get; set; }

    [ForeignKey(nameof(RackId))] public LabWorkRack? Rack { get; set; }
    [ForeignKey(nameof(SampleId))] public LabOrderSample? Sample { get; set; }
}

/// <summary>[ЛІС] Журнал синхронізації офлайн-пунктів забору (FR-TND-006): одна подія реєстрації з PWA, ідемпотентно за client_id; конфлікти — на екран звірки.</summary>
[Table("lab_offline_sync")]
public class LabOfflineSync : TenantEntity
{
    [MaxLength(64)] public string ClientId { get; set; } = "";
    [MaxLength(128)] public string? DeviceId { get; set; }
    /// <summary>OK | CONFLICT | REJECTED (OfflineSyncStatuses).</summary>
    [MaxLength(16)] public string Status { get; set; } = "OK";
    [MaxLength(64)] public string? OrderId { get; set; }
    [MaxLength(64)] public string? OrderNumber { get; set; }
    [MaxLength(1024)] public string? Message { get; set; }
    /// <summary>Тип конфлікту: REFERRAL_USED | BARCODE_IN_USE | PATIENT_ID_MISMATCH | OTHER.</summary>
    [MaxLength(32)] public string? ConflictCode { get; set; }
    /// <summary>Запит у JSON — щоб оператор міг виправити й повторити з екрана звірки.</summary>
    public string? PayloadJson { get; set; }
    /// <summary>Час подій на пристрої (мінімальний collected_at) і надходження на сервер.</summary>
    public DateTime? ClientTime { get; set; }
    public DateTime ReceivedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ResolvedAt { get; set; }
    [MaxLength(64)] public string? ResolvedById { get; set; }
    [MaxLength(1024)] public string? ResolutionNote { get; set; }
}

public static class OfflineSyncStatuses
{
    public const string Ok = "OK", Conflict = "CONFLICT", Rejected = "REJECTED";
}

/// <summary>[ЛІС] Політика зберігання зразків за підрозділом лабораторії (FR-GAP-050): термін і температура; порожній підрозділ — типова політика.</summary>
[Table("lab_sample_retention_policy")]
public class LabSampleRetentionPolicy : TenantEntity
{
    /// <summary>Підрозділ (lab_section); null — для всіх підрозділів без власної політики.</summary>
    [MaxLength(64)] public string? SectionId { get; set; }
    /// <summary>Біоматеріал (lab_biomaterial_type); null — будь-який.</summary>
    public int? BiomaterialTypeId { get; set; }
    /// <summary>Скільки днів зберігати від розміщення в біобанку.</summary>
    public int RetentionDays { get; set; } = 7;
    /// <summary>Температурний режим зберігання (текст для акта й етикетки: «+2…+8 °C», «−20 °C»).</summary>
    [MaxLength(64)] public string? StorageTemperature { get; set; }
    [MaxLength(512)] public string? Note { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>[ЛІС] Акт утилізації зразків (FR-GAP-050): номер, дата, хто склав, перелік списаних пробірок (JSON-знімок).</summary>
[Table("lab_sample_disposal_act")]
public class LabSampleDisposalAct : TenantEntity
{
    [MaxLength(32)] public string Number { get; set; } = "";
    public DateTime ActDate { get; set; } = DateTime.UtcNow;
    [MaxLength(64)] public string? ComposedById { get; set; }
    public int ItemsCount { get; set; }
    /// <summary>Спосіб утилізації (автоклавування, передача спецпідприємству…).</summary>
    [MaxLength(256)] public string? Method { get; set; }
    [MaxLength(512)] public string? Note { get; set; }
    /// <summary>Знімок рядків акта: штрихкод, комірка, підрозділ, політика, строк, дата розміщення.</summary>
    public string ItemsJson { get; set; } = "[]";
    /// <summary>COMPOSED — складено, чекає підписів комісії | SIGNED — підписано всіма членами комісії.</summary>
    [MaxLength(16)] public string Status { get; set; } = "COMPOSED";
    /// <summary>Комісія: JSON [{employeeId, name, role: CHAIR|MEMBER, signedAt}].</summary>
    public string? CommissionJson { get; set; }
    public DateTime? SignedAt { get; set; }
}
