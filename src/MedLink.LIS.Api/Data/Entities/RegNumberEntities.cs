// Історія змін реєстраційних номерів (RN1): було → стало, хто, коли, причина. Запис не змінюється й не видаляється.
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

[Table("lab_reg_number_change")]
public class LabRegNumberChange : TenantEntity
{
    [MaxLength(64)] public string EntryId { get; set; } = "";
    [MaxLength(64)] public string JournalId { get; set; } = "";
    [MaxLength(64)] public string OldNumber { get; set; } = "";
    [MaxLength(64)] public string NewNumber { get; set; } = "";
    [MaxLength(16)] public string OldPeriodKey { get; set; } = "";
    [MaxLength(16)] public string NewPeriodKey { get; set; } = "";
    /// <summary>PAPER_SYNC | DUPLICATE | TYPO | DOWNTIME | OTHER</summary>
    [MaxLength(32)] public string ReasonCode { get; set; } = "";
    [MaxLength(1024)] public string? ReasonText { get; set; }
    [MaxLength(64)] public string? ChangedById { get; set; }
    [MaxLength(256)] public string ChangedByName { get; set; } = "";
    public DateTime ChangedAt { get; set; } = DateTime.UtcNow;

    [ForeignKey(nameof(EntryId))] public LabRegEntry? Entry { get; set; }
}
