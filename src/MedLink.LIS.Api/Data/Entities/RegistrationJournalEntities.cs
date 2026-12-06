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
    /// <summary>Журнал відділення лабораторії: один номер на направлення (RN1).</summary>
    public const string Section = "SECTION";
    public static readonly string[] All = { Referrals, SectionResults, Qc, Section };
    /// <summary>Журнали з номером направлення (одна позиція на направлення в журналі).</summary>
    public static readonly string[] OrderLevel = { Referrals, Section };
}

/// <summary>Момент присвоєння номера в журналі направлень/відділення.</summary>
public static class RegAssignOn
{
    public const string OrderCreated = "ORDER_CREATED", Distributed = "DISTRIBUTED", SampleReceived = "SAMPLE_RECEIVED", WorkStarted = "WORK_STARTED";
    public static readonly string[] All = { OrderCreated, Distributed, SampleReceived, WorkStarted };
    /// <summary>Порядок подій процесу: номер, не присвоєний на своїй події, присвоюється на будь-якій пізнішій (страховка).</summary>
    public static int Rank(string? v) => Array.IndexOf(All, v ?? OrderCreated);
}

public static class RegEntryStatuses
{
    public const string Active = "ACTIVE", Annulled = "ANNULLED";
}

/// <summary>Джерело номера: генератор, вручну, генератор у момент першого результату (страховка).</summary>
public static class RegNumberSources
{
    public const string Auto = "AUTO", Manual = "MANUAL", AutoOnResult = "AUTO_ON_RESULT";
}

public static class RegReuseFreed
{
    public const string Never = "NEVER", ManualConfirm = "MANUAL_CONFIRM";
    public static readonly string[] All = { Never, ManualConfirm };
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
    /// <summary>Момент присвоєння номера: ORDER_CREATED | DISTRIBUTED | SAMPLE_RECEIVED | WORK_STARTED.</summary>
    [MaxLength(16)] public string AssignOn { get; set; } = RegAssignOn.OrderCreated;
    /// <summary>Дозволено ручне введення номера.</summary>
    public bool AllowManual { get; set; } = true;
    /// <summary>Формат ручного номера (регулярний вираз); порожньо — перевірка за маскою.</summary>
    [MaxLength(128)] public string? ManualPattern { get; set; }
    /// <summary>Найдавніший фактичний час реєстрації, год від поточного.</summary>
    public int BackdateMaxHours { get; set; } = 720;
    /// <summary>Звільнені номери: NEVER — ніколи; MANUAL_CONFIRM — лише вручну з підтвердженням.</summary>
    [MaxLength(16)] public string ReuseFreed { get; set; } = RegReuseFreed.ManualConfirm;
    /// <summary>Графи друку (JSON-масив ключів у потрібному порядку); порожньо — типовий набір.</summary>
    public string? PrintColumnsJson { get; set; }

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
    /// <summary>Вид біоматеріалу проб направлення (графа паперового журналу прийому).</summary>
    [MaxLength(512)] public string? Biomaterial { get; set; }
    [MaxLength(2000)] public string? TestsText { get; set; }
    [MaxLength(2000)] public string? ResultsText { get; set; }
    [MaxLength(256)] public string? ExecutorName { get; set; }
    [MaxLength(1024)] public string? Note { get; set; }
    /// <summary>Для виправлення — запис, який виправляється.</summary>
    [MaxLength(64)] public string? CorrectsEntryId { get; set; }
    [MaxLength(512)] public string? CorrectionReason { get; set; }
    [MaxLength(64)] public string? RegisteredById { get; set; }
    /// <summary>ACTIVE | ANNULLED</summary>
    [MaxLength(16)] public string Status { get; set; } = RegEntryStatuses.Active;
    /// <summary>AUTO | MANUAL | AUTO_ON_RESULT</summary>
    [MaxLength(16)] public string NumberSource { get; set; } = RegNumberSources.Auto;
    /// <summary>Номер активного запису (для унікальності в журналі й періоді); null — анульовано.</summary>
    [MaxLength(64)] public string? ActiveNumber { get; set; }
    /// <summary>Серверний час внесення запису (registered_at — фактичний час реєстрації).</summary>
    public DateTime? RecordedAt { get; set; }
    public bool IsBackdated { get; set; }
    [MaxLength(512)] public string? BackdateReason { get; set; }
    [MaxLength(512)] public string? AnnulReason { get; set; }
    public DateTime? AnnulledAt { get; set; }
    [MaxLength(64)] public string? AnnulledById { get; set; }
    public bool NumberChanged { get; set; }

    [ForeignKey(nameof(JournalId))] public LabRegJournal? Journal { get; set; }
}
