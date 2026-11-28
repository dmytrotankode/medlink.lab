// Моніторинг інсталяції (FR-GAP-074): сповіщення адміністратору про офлайн коннектор, переповнений буфер,
// зупинений аналізатор, застарілу резервну копію чи невдалу перевірку відновлення (FR-GAP-073).
// Одне відкрите сповіщення на (вид, об'єкт); коли умова зникає — сповіщення закривається автоматично.
using System.ComponentModel.DataAnnotations;

namespace MedLink.LIS.Api.Data.Entities;

/// <summary>[ЛІС] Сповіщення моніторингу для адміністратора організації.</summary>
[System.ComponentModel.DataAnnotations.Schema.Table("lab_monitoring_alert")]
public class LabMonitoringAlert : TenantEntity
{
    /// <summary>CONNECTOR_OFFLINE | BUFFER_OVERFLOW | ANALYZER_STOPPED | BACKUP_STALE | BACKUP_VERIFY_FAILED (MonitoringAlertKinds).</summary>
    [MaxLength(32)] public string Kind { get; set; } = "";
    /// <summary>WARNING | CRITICAL.</summary>
    [MaxLength(16)] public string Severity { get; set; } = MonitoringSeverities.Warning;
    /// <summary>Об'єкт: id коннектора/аналізатора; для резервних копій — «backup».</summary>
    [MaxLength(64)] public string ObjectId { get; set; } = "";
    [MaxLength(256)] public string? ObjectName { get; set; }
    [MaxLength(1024)] public string Message { get; set; } = "";
    /// <summary>Числове значення умови (кількість у буфері, хвилини без зв'язку, години від останньої копії).</summary>
    public long? Value { get; set; }
    public DateTime RaisedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastSeenAt { get; set; } = DateTime.UtcNow;
    public DateTime? ResolvedAt { get; set; }
    public DateTime? AcknowledgedAt { get; set; }
    [MaxLength(64)] public string? AcknowledgedById { get; set; }
    /// <summary>Лист адміністратору: SENT | NOT_CONFIGURED | FAILED (null — ще не надсилали).</summary>
    [MaxLength(16)] public string? NotifyStatus { get; set; }
    public DateTime? NotifiedAt { get; set; }
    [MaxLength(512)] public string? NotifyError { get; set; }
}

public static class MonitoringAlertKinds
{
    public const string ConnectorOffline = "CONNECTOR_OFFLINE", BufferOverflow = "BUFFER_OVERFLOW", AnalyzerStopped = "ANALYZER_STOPPED",
        BackupStale = "BACKUP_STALE", BackupVerifyFailed = "BACKUP_VERIFY_FAILED";
    public static readonly string[] All = { ConnectorOffline, BufferOverflow, AnalyzerStopped, BackupStale, BackupVerifyFailed };
    public static string Label(string kind) => kind switch
    {
        ConnectorOffline => "Коннектор не на зв'язку",
        BufferOverflow => "Переповнений буфер коннектора",
        AnalyzerStopped => "Аналізатор зупинено",
        BackupStale => "Резервна копія застаріла",
        BackupVerifyFailed => "Перевірка відновлення не пройдена",
        _ => kind
    };
}

public static class MonitoringSeverities
{
    public const string Warning = "WARNING", Critical = "CRITICAL";
}
