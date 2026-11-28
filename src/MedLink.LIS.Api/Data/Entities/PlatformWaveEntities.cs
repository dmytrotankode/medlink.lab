// Пакет 3.10 «Платформа»: міграція з LIS TerraLab (FR-TND-040),
// боти підтримки Viber/Telegram (FR-TND-043), звірка парку приладів (FR-TND-042).
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

public static class MigrationModes
{
    public const string DryRun = "DRY_RUN", Apply = "APPLY";
}

/// <summary>[ЛІС] lab_migration_run — запуск міграції з чужої ЛІС (TerraLab): режим, підсумки й звіт відповідностей (FR-TND-040).</summary>
[Table("lab_migration_run")]
public class LabMigrationRun : TenantEntity
{
    [MaxLength(32)] public string SourceSystem { get; set; } = "TERRALAB";
    [MaxLength(256)] public string? FileName { get; set; }
    [MaxLength(64)] public string SourceSha256 { get; set; } = "";
    /// <summary>DRY_RUN | APPLY (MigrationModes).</summary>
    [MaxLength(16)] public string Mode { get; set; } = MigrationModes.DryRun;
    /// <summary>DONE | FAILED.</summary>
    [MaxLength(16)] public string Status { get; set; } = "DONE";
    /// <summary>Підсумки за сутностями (JSON): {entity: {total, created, updated, skipped, errors}}.</summary>
    public string TotalsJson { get; set; } = "{}";
    /// <summary>Звіт відповідностей і помилок (JSON): рядки {entity, sourceKey, action, targetKey, reason}.</summary>
    public string ReportJson { get; set; } = "[]";
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? FinishedAt { get; set; }
    [MaxLength(64)] public string? InitiatedBy { get; set; }
}

/// <summary>[ЛІС] lab_migration_map — відповідність ключа в чужій ЛІС записові ЛІС; робить повторний запуск ідемпотентним.</summary>
[Table("lab_migration_map")]
public class LabMigrationMap : TenantEntity
{
    [MaxLength(32)] public string SourceSystem { get; set; } = "TERRALAB";
    [MaxLength(32)] public string EntityType { get; set; } = "";
    [MaxLength(128)] public string SourceKey { get; set; } = "";
    [MaxLength(64)] public string TargetId { get; set; } = "";
    [MaxLength(64)] public string? RunId { get; set; }
}

public static class SupportBotChannels
{
    public const string Telegram = "TELEGRAM", Viber = "VIBER";
    public static readonly string[] All = { Telegram, Viber };
}

/// <summary>[ЛІС] lab_support_bot_chat — розмова користувача месенджера з ботом підтримки; прив'язана до поточного звернення.</summary>
[Table("lab_support_bot_chat")]
public class LabSupportBotChat : TenantEntity
{
    [MaxLength(16)] public string Channel { get; set; } = SupportBotChannels.Telegram;
    [MaxLength(128)] public string ExternalChatId { get; set; } = "";
    [MaxLength(256)] public string? DisplayName { get; set; }
    /// <summary>Відкрите звернення (lab_support_request), до якого додаються нові повідомлення.</summary>
    [MaxLength(64)] public string? RequestId { get; set; }
    public DateTime LastMessageAt { get; set; } = DateTime.UtcNow;
}

/// <summary>[ЛІС] lab_support_bot_message — вхідні й вихідні повідомлення ботів; зовнішній id захищає від дублів вебхука.</summary>
[Table("lab_support_bot_message")]
public class LabSupportBotMessage : TenantEntity
{
    [MaxLength(64)] public string ChatId { get; set; } = "";
    [MaxLength(16)] public string Channel { get; set; } = SupportBotChannels.Telegram;
    [MaxLength(64)] public string? RequestId { get; set; }
    /// <summary>IN | OUT</summary>
    [MaxLength(4)] public string Direction { get; set; } = "IN";
    [MaxLength(4000)] public string Text { get; set; } = "";
    [MaxLength(128)] public string? ExternalMessageId { get; set; }
    /// <summary>RECEIVED | SENT | FAILED | NOT_CONNECTED</summary>
    [MaxLength(16)] public string DeliveryStatus { get; set; } = "RECEIVED";
    [MaxLength(500)] public string? Error { get; set; }
}

/// <summary>[ЛІС] lab_fleet_check — результат звірки парку приладів замовника з каталогом профілів коннектора (FR-TND-042).</summary>
[Table("lab_fleet_check")]
public class LabFleetCheck : TenantEntity
{
    [MaxLength(256)] public string? Name { get; set; }
    [MaxLength(256)] public string? FileName { get; set; }
    public int DevicesCount { get; set; }
    public int ProfileFoundCount { get; set; }
    public int NoProfileCount { get; set; }
    public int NeedsUsbCount { get; set; }
    /// <summary>Рядки звіту (JSON).</summary>
    public string ResultJson { get; set; } = "[]";
}
