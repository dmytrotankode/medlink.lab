// =============================================================================
// ТЗ 21.4, 21.6 (потік mis): пропозиції співставлення інтервенцій як задачі LAB_ADMIN (FR-MIS-023) і планові/повторювані
// призначення МІС (FR-MIS-028, FR-PKG-008): одне призначення з розкладом → окреме замовлення на кожне виконання.
// =============================================================================
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

/// <summary>Стан пропозиції співставлення / задачі «Співставити інтервенцію».</summary>
public static class MapProposalStatuses
{
    public const string Open = "OPEN", Accepted = "ACCEPTED", Rejected = "REJECTED";
    public static string Label(string s) => s switch { Open => "Очікує рішення", Accepted => "Прийнято", Rejected => "Відхилено", _ => s };
}

/// <summary>[ЛІС] Задача LAB_ADMIN «Співставити інтервенцію» з пропозицією мапінгу: вибір реєстратора для неспівставленої позиції (FR-MIS-023).</summary>
[Table("lab_intervention_map_proposal")]
public class LabInterventionMapProposal : TenantEntity
{
    [MaxLength(64)] public string? InterventionId { get; set; }
    [MaxLength(64)] public string InterventionCode { get; set; } = "";
    [MaxLength(512)] public string? InterventionName { get; set; }
    /// <summary>Послуга ЛІС, яку обрав реєстратор (пропозиція). Порожньо — вибору ще немає (лише задача).</summary>
    [MaxLength(64)] public string? ProfileId { get; set; }
    /// <summary>Обрані показники (JSON-масив кодів).</summary>
    public string? TestCodesJson { get; set; }
    [MaxLength(64)] public string? OrderId { get; set; }
    [MaxLength(64)] public string? OrderItemId { get; set; }
    [MaxLength(64)] public string? ProposedById { get; set; }
    public DateTime ProposedAt { get; set; } = DateTime.UtcNow;
    /// <summary>OPEN | ACCEPTED | REJECTED</summary>
    [MaxLength(16)] public string Status { get; set; } = MapProposalStatuses.Open;
    [MaxLength(64)] public string? ResolvedById { get; set; }
    public DateTime? ResolvedAt { get; set; }
    [MaxLength(64)] public string? MapId { get; set; }
    [MaxLength(512)] public string? ResolutionNote { get; set; }

    [ForeignKey(nameof(ProfileId))] public LabTestProfile? Profile { get; set; }
}

public static class MisScheduleStatuses
{
    public const string Active = "ACTIVE", Cancelled = "CANCELLED", Done = "DONE";
    public const string Planned = "PLANNED", Created = "CREATED", Failed = "FAILED";
    public static string Label(string s) => s switch
    {
        Active => "Діє", Cancelled => "Скасовано", Done => "Виконано", Planned => "Заплановано", Created => "Замовлення створено", Failed => "Помилка", _ => s
    };
}

/// <summary>[ЛІС] Планове/повторюване призначення МІС (FR-MIS-028): склад призначення і розклад (перше виконання, інтервал, кількість).</summary>
[Table("lab_mis_referral_schedule")]
public class LabMisReferralSchedule : TenantEntity
{
    /// <summary>Ідентифікатор призначення в МІС (ідемпотентність): ідентифікатори замовлень виводяться з нього детерміновано.</summary>
    [MaxLength(64)] public string MisReferralId { get; set; } = "";
    [MaxLength(64)] public string? ReferralNumber { get; set; }
    [MaxLength(64)] public string PatientId { get; set; } = "";
    [MaxLength(64)] public string? PackageCode { get; set; }
    /// <summary>Тіло призначення (POST /mis/referrals без блоку schedule) — шаблон кожного замовлення.</summary>
    public string RequestJson { get; set; } = "{}";
    public DateTime FirstAt { get; set; }
    public int IntervalHours { get; set; } = 24;
    public int Count { get; set; } = 1;
    /// <summary>ACTIVE | CANCELLED | DONE</summary>
    [MaxLength(16)] public string Status { get; set; } = MisScheduleStatuses.Active;
    /// <summary>Підрозділ, від імені якого створюються замовлення у фоновому режимі.</summary>
    [MaxLength(64)] public string? DepartmentId { get; set; }
    [MaxLength(64)] public string? CreatedById { get; set; }
    [MaxLength(512)] public string? CancelReason { get; set; }
    public DateTime? CancelledAt { get; set; }

    public List<LabMisReferralOccurrence> Occurrences { get; set; } = new();
}

/// <summary>[ЛІС] Виконання розкладу: плановий час і створене замовлення.</summary>
[Table("lab_mis_referral_occurrence")]
public class LabMisReferralOccurrence : TenantEntity
{
    [MaxLength(64)] public string ScheduleId { get; set; } = "";
    public int No { get; set; }
    public DateTime PlannedAt { get; set; }
    /// <summary>PLANNED | CREATED | CANCELLED | FAILED</summary>
    [MaxLength(16)] public string Status { get; set; } = MisScheduleStatuses.Planned;
    [MaxLength(64)] public string? OrderId { get; set; }
    [MaxLength(1024)] public string? Error { get; set; }
    public DateTime? GeneratedAt { get; set; }

    [ForeignKey(nameof(ScheduleId))] public LabMisReferralSchedule? Schedule { get; set; }
}
