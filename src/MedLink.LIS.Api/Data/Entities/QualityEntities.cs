// Якість (пакет 3.1): коригувальні дії CAPA (FR-GAP-034.4) і журнал доступу до результатів (FR-GAP-005, 004.5, 004.6).
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

/// <summary>[ЛІС] Коригувальна дія невідповідності (CAPA, FR-GAP-034.4): опис, відповідальний, строк, стан, доказ.</summary>
[Table("lab_nonconformity_action")]
public class LabNonconformityAction : TenantEntity
{
    [MaxLength(64)] public string NonconformityId { get; set; } = "";
    /// <summary>Порядковий номер дії в межах запису (1, 2…).</summary>
    public int No { get; set; } = 1;
    [MaxLength(4000)] public string Description { get; set; } = "";
    [MaxLength(64)] public string? ResponsibleId { get; set; }
    public DateTime? DueDate { get; set; }
    /// <summary>PLANNED | DONE | CANCELLED (NonconformityActionStatuses).</summary>
    [MaxLength(16)] public string Status { get; set; } = NonconformityActionStatuses.Planned;
    public DateTime? DoneAt { get; set; }
    [MaxLength(64)] public string? DoneById { get; set; }
    [MaxLength(2000)] public string? Comment { get; set; }
    // файл-доказ виконання (до 5 МБ)
    [MaxLength(256)] public string? EvidenceFileName { get; set; }
    [MaxLength(128)] public string? EvidenceContentType { get; set; }
    [MaxLength(64)] public string? EvidenceSha256 { get; set; }
    public byte[]? EvidenceContent { get; set; }
    /// <summary>Коли відповідальному надіслано нагадування про строк (FR-GAP-034.7) — повторно не надсилається.</summary>
    public DateTime? RemindedAt { get; set; }
}

public static class NonconformityActionStatuses
{
    public const string Planned = "PLANNED", Done = "DONE", Cancelled = "CANCELLED";
    public static readonly string[] All = { Planned, Done, Cancelled };
    public static string Label(string s) => s switch { Planned => "Заплановано", Done => "Виконано", Cancelled => "Скасовано", _ => s };
}

/// <summary>
/// [ЛІС] Журнал доступу до результатів (FR-GAP-005): хто, коли, звідки (IP) переглядав, друкував, експортував або видавав результати;
/// конфіденційні — з ознакою (FR-GAP-004.6); видача кодованого результату за кодом і PIN, зокрема невдалі спроби (FR-GAP-004.5).
/// </summary>
[Table("lab_result_access_log")]
public class LabResultAccessLog : TenantEntity
{
    public DateTime At { get; set; } = DateTime.UtcNow;
    [MaxLength(64)] public string? EmployeeId { get; set; }
    [MaxLength(256)] public string? EmployeeName { get; set; }
    [MaxLength(64)] public string? OrderId { get; set; }
    [MaxLength(32)] public string? OrderNumber { get; set; }
    [MaxLength(64)] public string? PatientId { get; set; }
    /// <summary>VIEW | PRINT | EXPORT | ISSUE | ISSUE_DENIED | ISSUE_LOCKED | UNLOCK (ResultAccessActions).</summary>
    [MaxLength(16)] public string Action { get; set; } = ResultAccessActions.View;
    /// <summary>Канал: order, result, worklist, report, batch-print, portal, attachment, issue…</summary>
    [MaxLength(32)] public string Channel { get; set; } = "";
    [MaxLength(1024)] public string? TestCodes { get; set; }
    public bool IsConfidential { get; set; }
    [MaxLength(32)] public string? AnonymousCode { get; set; }
    [MaxLength(64)] public string? Ip { get; set; }
    [MaxLength(512)] public string? Comment { get; set; }
}

public static class ResultAccessActions
{
    public const string View = "VIEW", Print = "PRINT", Export = "EXPORT", Issue = "ISSUE", IssueDenied = "ISSUE_DENIED", IssueLocked = "ISSUE_LOCKED", Unlock = "UNLOCK";
    public static string Label(string a) => a switch
    {
        View => "Перегляд", Print => "Друк", Export => "Експорт", Issue => "Видача за кодом і PIN", IssueDenied => "Невірний PIN",
        IssueLocked => "Видачу заблоковано", Unlock => "Розблокування видачі", _ => a
    };
}

/// <summary>[ЛІС] Доставка бланка: друк пакетом (позначка «надруковано»), відправка замовнику (портал, e-mail, вебхук) зі статусами й повторами (FR-GAP-070.1, 070.2).</summary>
