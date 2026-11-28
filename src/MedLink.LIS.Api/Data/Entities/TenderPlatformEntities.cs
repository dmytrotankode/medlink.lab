// Платформні вимоги тендера UA-2026-11-12-003902-a (ТЗ розд. 29): обслуговування БД (FR-TND-005), оновлення (FR-TND-021),
// звернення до підтримки (FR-TND-036), облік використання (FR-TND-038).
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

/// <summary>[ЛІС] Резервна копія даних організації (архів zip: manifest.json + CSV кожної таблиці) і результат перевірки відновлення.</summary>
[Table("lab_db_backup")]
public class LabDbBackup : TenantEntity
{
    /// <summary>MANUAL | SCHEDULED | PRE_UPDATE (DbBackupKinds).</summary>
    [MaxLength(16)] public string Kind { get; set; } = DbBackupKinds.Manual;
    [MaxLength(256)] public string FileName { get; set; } = "";
    public long SizeBytes { get; set; }
    public int TableCount { get; set; }
    public long RowCount { get; set; }
    [MaxLength(64)] public string? Sha256 { get; set; }
    [MaxLength(32)] public string? AppVersion { get; set; }
    /// <summary>OK | FAILED.</summary>
    [MaxLength(16)] public string Status { get; set; } = "OK";
    [MaxLength(1000)] public string? Error { get; set; }
    [MaxLength(500)] public string? Note { get; set; }
    public DateTime? VerifiedAt { get; set; }
    /// <summary>OK | FAILED; порожньо — перевірку не виконували.</summary>
    [MaxLength(16)] public string? VerifyStatus { get; set; }
    public int? VerifyTables { get; set; }
    public long? VerifyRows { get; set; }
    [MaxLength(1000)] public string? VerifyMessage { get; set; }
}

public static class DbBackupKinds
{
    public const string Manual = "MANUAL", Scheduled = "SCHEDULED", PreUpdate = "PRE_UPDATE";
}

/// <summary>[ЛІС] Архів журналу аудиту: рядки старші за N років переносяться сюди з lab_audit_log (колонки ті самі).</summary>
[Table("lab_audit_log_archive")]
public class LabAuditLogArchive : ITenantScoped
{
    [Key, MaxLength(64)] public string Id { get; set; } = "";
    public string TenantId { get; set; } = "";
    [MaxLength(64)] public string? UserId { get; set; }
    [MaxLength(256)] public string? UserName { get; set; }
    [MaxLength(64)] public string Action { get; set; } = "";
    [MaxLength(64)] public string Entity { get; set; } = "";
    [MaxLength(64)] public string? EntityId { get; set; }
    public string? BeforeJson { get; set; }
    public string? AfterJson { get; set; }
    public DateTime At { get; set; }
    [MaxLength(64)] public string? Ip { get; set; }
    [MaxLength(512)] public string? Comment { get; set; }
    public DateTime ArchivedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>[ЛІС] Журнал оновлень ЛІС: перевірка пакета, підготовка, застосування (запис при старті нової версії), невдачі.</summary>
[Table("lab_system_update")]
public class LabSystemUpdate : TenantEntity
{
    /// <summary>CHECK | STAGED | APPLIED | FAILED (SystemUpdateKinds).</summary>
    [MaxLength(16)] public string Kind { get; set; } = SystemUpdateKinds.Check;
    [MaxLength(32)] public string? FromVersion { get; set; }
    [MaxLength(32)] public string? ToVersion { get; set; }
    /// <summary>LOCAL_PACKAGE | FEED (каталог пакетів або сервер оновлень) | STARTUP (версія змінилась без підготовки з екрана).</summary>
    [MaxLength(16)] public string Source { get; set; } = "LOCAL_PACKAGE";
    [MaxLength(256)] public string? PackageName { get; set; }
    [MaxLength(64)] public string? PackageSha256 { get; set; }
    [MaxLength(64)] public string? BackupId { get; set; }
    public string? ChangesText { get; set; }
    /// <summary>Застосовані міграції БД (через кому) — заповнюється при старті нової версії.</summary>
    public string? MigrationsText { get; set; }
    /// <summary>Кількість шаблонів, звітів, довідників і налаштувань до оновлення (JSON) — основа тесту сумісності.</summary>
    public string? SnapshotBeforeJson { get; set; }
    public string? SnapshotAfterJson { get; set; }
    /// <summary>true — після оновлення дані збереглися (порівняння знімків); null — ще не застосовано.</summary>
    public bool? DataPreserved { get; set; }
    [MaxLength(1000)] public string? Message { get; set; }
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? FinishedAt { get; set; }
}

public static class SystemUpdateKinds
{
    public const string Check = "CHECK", Staged = "STAGED", Applied = "APPLIED", Failed = "FAILED";
}

/// <summary>[ЛІС] Звернення до служби підтримки (FR-TND-036).</summary>
[Table("lab_support_request")]
public class LabSupportRequest : TenantEntity
{
    /// <summary>Номер звернення (SUP-{yy}-{00000}).</summary>
    [MaxLength(32)] public string Number { get; set; } = "";
    [MaxLength(300)] public string Subject { get; set; } = "";
    [MaxLength(4000)] public string Description { get; set; } = "";
    /// <summary>PLANNED | URGENT (SupportSeverities).</summary>
    [MaxLength(16)] public string Severity { get; set; } = SupportSeverities.Planned;
    /// <summary>NEW | IN_PROGRESS | RESOLVED | CLOSED (SupportStatuses).</summary>
    [MaxLength(16)] public string Status { get; set; } = SupportStatuses.New;
    [MaxLength(32)] public string? AppVersion { get; set; }
    [MaxLength(300)] public string? Browser { get; set; }
    [MaxLength(4000)] public string? RecentErrors { get; set; }
    [MaxLength(64)] public string? Phone { get; set; }
    [MaxLength(256)] public string? ContactEmail { get; set; }
    [MaxLength(64)] public string AuthorId { get; set; } = "";
    [MaxLength(256)] public string? AuthorName { get; set; }
    /// <summary>Строк реакції за регламентом: екстрене — 2 години, планове — 5 робочих днів.</summary>
    public DateTime ResponseDueAt { get; set; }
    /// <summary>SENT | FAILED | NOT_CONFIGURED — доставка службі підтримки електронною поштою.</summary>
    [MaxLength(16)] public string DeliveryStatus { get; set; } = "NOT_CONFIGURED";
    [MaxLength(500)] public string? DeliveryError { get; set; }
    [MaxLength(4000)] public string? SupportNote { get; set; }
    public DateTime? RespondedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
}

public static class SupportSeverities
{
    public const string Planned = "PLANNED", Urgent = "URGENT";
    public static readonly string[] All = { Planned, Urgent };
}

public static class SupportStatuses
{
    public const string New = "NEW", InProgress = "IN_PROGRESS", Resolved = "RESOLVED", Closed = "CLOSED";
    public static readonly string[] All = { New, InProgress, Resolved, Closed };
}

/// <summary>[ЛІС] Добовий пік одночасних сеансів і кількість різних користувачів (облік, не обмеження — FR-TND-038).</summary>
[Table("lab_usage_daily")]
public class LabUsageDaily : TenantEntity
{
    public DateTime Day { get; set; }
    public int PeakConcurrent { get; set; }
    public int DistinctUsers { get; set; }
    public long Requests { get; set; }
}
