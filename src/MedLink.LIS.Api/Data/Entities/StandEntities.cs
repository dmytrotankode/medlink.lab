// Стенд показу (лише стенд, Lab:StandConsole:Enabled): журнал прогонів нічної актуалізації демо-даних і глобальний стан стенду (заморозка).
// У робочій конфігурації таблиці порожні.
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

public static class StandRunKinds
{
    /// <summary>Прокрутка вперед: перевірка й ремонт інваріантів «на ранок».</summary>
    public const string RollForward = "ROLL_FORWARD";
}

public static class StandRunStatuses
{
    public const string Running = "RUNNING", Done = "DONE", Partial = "PARTIAL", Failed = "FAILED", DryRun = "DRY_RUN";
}

public static class StandRunTriggers
{
    /// <summary>Нічна задача сервера (ключ автоматики стенду).</summary>
    public const string Automation = "AUTOMATION";
    /// <summary>Кнопка «Прокрутити зараз» на пульті показу.</summary>
    public const string Console = "CONSOLE";
}

/// <summary>
/// [ЛІС, стенд] Прогін прокрутки вперед для однієї організації: старт, кінець, профіль, лічильники, червоні інваріанти й звіт етапів (JSON).
/// Прогони однієї нічної задачі по різних організаціях мають спільний run_id.
/// </summary>
[Table("lab_stand_run")]
public class LabStandRun : TenantEntity
{
    [MaxLength(64)] public string RunId { get; set; } = "";
    [MaxLength(24)] public string Kind { get; set; } = StandRunKinds.RollForward;
    [MaxLength(16)] public string Trigger { get; set; } = StandRunTriggers.Console;
    [MaxLength(16)] public string Status { get; set; } = StandRunStatuses.Running;
    /// <summary>Профіль даних організації: HOKL | COMMERCIAL_LAB.</summary>
    [MaxLength(24)] public string Profile { get; set; } = "";
    public bool DryRun { get; set; }
    /// <summary>Робоча доба прогону за часом лабораторії (дата без часу).</summary>
    public DateTime BusinessDay { get; set; }
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? FinishedAt { get; set; }
    public int OrdersAdded { get; set; }
    public int DaysFilled { get; set; }
    public int Repaired { get; set; }
    /// <summary>Коди інваріантів, що лишились червоними після ремонту, через кому.</summary>
    [MaxLength(1024)] public string? RedInvariants { get; set; }
    /// <summary>Звіт: масив {code, ok, actual, expected, repaired, changes, note, error}.</summary>
    public string ReportJson { get; set; } = "[]";
    [MaxLength(2048)] public string? Error { get; set; }
}

/// <summary>
/// [ЛІС, стенд] Глобальний стан стенду (без організації): заморозка на час запису відео. Ключ — код параметра (stand.freeze).
/// </summary>
[Table("lab_stand_state")]
public class LabStandState : AuditableEntity
{
    public const string FreezeCode = "stand.freeze";

    [Key, MaxLength(64)] public string Code { get; set; } = "";
    /// <summary>До якого моменту (UTC) діє заморозка; null або минуле — не діє.</summary>
    public DateTime? FreezeUntil { get; set; }
    [MaxLength(512)] public string? Reason { get; set; }
    /// <summary>Хто поставив (ПІБ співробітника або «нічна задача»).</summary>
    [MaxLength(256)] public string? SetBy { get; set; }
}
