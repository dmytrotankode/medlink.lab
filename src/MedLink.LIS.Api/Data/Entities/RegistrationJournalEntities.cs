// Реєстраційні журнали лабораторії: журнал як сутність, записи (без видалення; виправлення — окремим записом із причиною).
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

public static class RegJournalKinds
{
    /// <summary>Реєстрація направлень і проб.</summary>
    public const string Referrals = "REFERRALS";
    /// <summary>Журнал підрозділу з результатами.</summary>
    public const string SectionResults = "SECTION_RESULTS";
    /// <summary>Журнал контролю якості.</summary>
    public const string Qc = "QC";
    public static readonly string[] All = { Referrals, SectionResults, Qc };
}

public static class RegEntrySources
{
    public const string Order = "ORDER", Result = "RESULT", Qc = "QC", Correction = "CORRECTION";
}

[Table("lab_reg_journal")]
public class LabRegJournal : TenantEntity
{
    [MaxLength(32)] public string Code { get; set; } = "";
    [MaxLength(256)] public string Name { get; set; } = "";
    /// <summary>REFERRALS | SECTION_RESULTS | QC</summary>
    [MaxLength(24)] public string Kind { get; set; } = RegJournalKinds.Referrals;
    /// <summary>Підрозділ журналу; порожньо — усі підрозділи лабораторії.</summary>
    [MaxLength(64)] public string? LabSectionId { get; set; }
    /// <summary>Формат номера: {yyyy} {yy} {MM} {dd} {seq} {seqN}.</summary>
    [MaxLength(64)] public string NumberMask { get; set; } = "{yyyy}-{seq6}";
    /// <summary>YEAR — нумерація щороку з 1; NEVER — наскрізна.</summary>
    [MaxLength(8)] public string ResetPeriod { get; set; } = JournalResetPeriods.Year;
    /// <summary>Форма МОЗ, на якій заснована друкована форма (довільний текст, напр. «за змістом ф. 250/о»).</summary>
    [MaxLength(128)] public string? FormBasis { get; set; }
    public bool IsActive { get; set; } = true;

    [ForeignKey(nameof(LabSectionId))] public LabSection? Section { get; set; }
}

[Table("lab_reg_entry")]
public class LabRegEntry : TenantEntity
{
    [MaxLength(64)] public string JournalId { get; set; } = "";
    public long SequenceValue { get; set; }
    [MaxLength(16)] public string PeriodKey { get; set; } = "";
    [MaxLength(64)] public string RegNumber { get; set; } = "";
    public DateTime RegisteredAt { get; set; } = DateTime.UtcNow;
    /// <summary>ORDER | RESULT | QC | CORRECTION</summary>
    [MaxLength(16)] public string SourceKind { get; set; } = RegEntrySources.Order;
    /// <summary>Ідентифікатор джерела (замовлення, тест замовлення, результат ВКЯ) — захист від повторної реєстрації.</summary>
    [MaxLength(64)] public string? SourceRef { get; set; }
    [MaxLength(64)] public string? OrderId { get; set; }
    [MaxLength(64)] public string? OrderNumber { get; set; }
    [MaxLength(256)] public string? PatientName { get; set; }
    [MaxLength(512)] public string? Origin { get; set; }
    [MaxLength(512)] public string? Barcodes { get; set; }
    [MaxLength(2000)] public string? TestsText { get; set; }
    [MaxLength(2000)] public string? ResultsText { get; set; }
    [MaxLength(256)] public string? ExecutorName { get; set; }
    [MaxLength(1024)] public string? Note { get; set; }
    /// <summary>Для виправлення — запис, який виправляється.</summary>
    [MaxLength(64)] public string? CorrectsEntryId { get; set; }
    [MaxLength(512)] public string? CorrectionReason { get; set; }
    [MaxLength(64)] public string? RegisteredById { get; set; }

    [ForeignKey(nameof(JournalId))] public LabRegJournal? Journal { get; set; }
}
