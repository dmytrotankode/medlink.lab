// Пакет 3.4 «Звіти й документи»: пакетна видача й автовідправка бланків, акти передачі (FR-GAP-070.1…070.3), конструктор звітів (FR-TL-019),
// збережені варіанти й розсилка звітів за розкладом (FR-RPT-014), шаблони етикеток (FR-TL-021), документи DOCX/RTF/XLSX з версіями (FR-TND-009).
// Дії CAPA та журнал доступу до результатів перенесено в пакеті 3.1 (QualityEntities.cs).
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

/// <summary>[ЛІС] Доставка бланка: друк пакетом (позначка «надруковано»), відправка замовнику (портал, e-mail, вебхук) зі статусами й повторами (FR-GAP-070.1, 070.2).</summary>
[Table("lab_report_delivery")]
public class LabReportDelivery : TenantEntity
{
    [MaxLength(64)] public string OrderId { get; set; } = "";
    /// <summary>DOCTOR | CLIENT | null (друк без замовника).</summary>
    [MaxLength(16)] public string? TargetType { get; set; }
    [MaxLength(64)] public string? TargetId { get; set; }
    /// <summary>PRINT | PORTAL | EMAIL_LINK | EMAIL_ZIP | WEBHOOK (ReportDeliveryChannels).</summary>
    [MaxLength(16)] public string Channel { get; set; } = ReportDeliveryChannels.Print;
    /// <summary>QUEUED | SENT | PRINTED | FAILED | NOT_CONFIGURED | SKIPPED (ReportDeliveryStatuses).</summary>
    [MaxLength(16)] public string Status { get; set; } = ReportDeliveryStatuses.Queued;
    /// <summary>Пакет друку / зведена відправка (кілька замовлень одним листом).</summary>
    [MaxLength(64)] public string? BatchId { get; set; }
    [MaxLength(64)] public string? SettingId { get; set; }
    public int Attempts { get; set; }
    public DateTime? NextAttemptAt { get; set; }
    public DateTime? SentAt { get; set; }
    [MaxLength(1024)] public string? LastError { get; set; }
    [MaxLength(128)] public string? RecipientMasked { get; set; }
    [MaxLength(64)] public string? ByEmployeeId { get; set; }
}

public static class ReportDeliveryChannels
{
    public const string Print = "PRINT", Portal = "PORTAL", EmailLink = "EMAIL_LINK", EmailZip = "EMAIL_ZIP", Webhook = "WEBHOOK";
    public static readonly string[] Auto = { Portal, EmailLink, EmailZip, Webhook };
    public static string Label(string c) => c switch
    {
        Print => "Друк", Portal => "Портал", EmailLink => "E-mail з посиланням на портал", EmailZip => "E-mail з архівом PDF", Webhook => "Вебхук API", _ => c
    };
}

public static class ReportDeliveryStatuses
{
    public const string Queued = "QUEUED", Sent = "SENT", Printed = "PRINTED", Failed = "FAILED", NotConfigured = "NOT_CONFIGURED", Skipped = "SKIPPED";
    public static string Label(string s) => s switch
    {
        Queued => "У черзі", Sent => "Надіслано", Printed => "Надруковано", Failed => "Помилка", NotConfigured => "Канал не налаштовано", Skipped => "Пропущено", _ => s
    };
}

/// <summary>[ЛІС] Налаштування автоматичної відправки бланків замовнику — лікарю або організації (FR-GAP-070.2).</summary>
[Table("lab_report_delivery_setting")]
public class LabReportDeliverySetting : TenantEntity
{
    /// <summary>DOCTOR (org_employee) | CLIENT (lab_payer).</summary>
    [MaxLength(16)] public string TargetType { get; set; } = "CLIENT";
    [MaxLength(64)] public string TargetId { get; set; } = "";
    [MaxLength(16)] public string Channel { get; set; } = ReportDeliveryChannels.Portal;
    /// <summary>EACH — кожне готове замовлення; EVERY_N_HOURS — зведено раз на N годин; AT_TIME — щодня о фіксованому часі.</summary>
    [MaxLength(16)] public string Mode { get; set; } = "EACH";
    public int EveryHours { get; set; } = 4;
    /// <summary>Час відправки для AT_TIME, «HH:mm» (UTC сервера).</summary>
    [MaxLength(8)] public string? AtTime { get; set; }
    /// <summary>SEPARATE — окремі PDF; COMBINED — зведений.</summary>
    [MaxLength(16)] public string Format { get; set; } = "SEPARATE";
    [MaxLength(256)] public string? Email { get; set; }
    [MaxLength(512)] public string? WebhookUrl { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime? LastRunAt { get; set; }
}

/// <summary>[ЛІС] Акт передачі бланків кур'єру/представнику організації (FR-GAP-070.3): номер, перелік замовлень, аркуші, PDF з підписами.</summary>
[Table("lab_report_handover_act")]
public class LabReportHandoverAct : TenantEntity
{
    [MaxLength(32)] public string Number { get; set; } = "";
    public DateTime ActDate { get; set; } = DateTime.UtcNow;
    [MaxLength(64)] public string? PayerId { get; set; }
    [MaxLength(256)] public string RecipientName { get; set; } = "";
    [MaxLength(64)] public string? HandedById { get; set; }
    public string OrderIdsJson { get; set; } = "[]";
    public int OrdersCount { get; set; }
    public int Sheets { get; set; }
    [MaxLength(64)] public string Sha256 { get; set; } = "";
    public byte[]? Pdf { get; set; }
}

/// <summary>[ЛІС] Звіт конструктора (FR-TL-019): набір даних, колонки, фільтри, групування, агрегати, сортування; доступ — за ролями.</summary>
[Table("lab_report_definition")]
public class LabReportDefinition : TenantEntity
{
    [MaxLength(256)] public string Name { get; set; } = "";
    /// <summary>orders | tests | samples | qc | finance (ReportDesignerService.Datasets).</summary>
    [MaxLength(32)] public string Dataset { get; set; } = "tests";
    /// <summary>JSON: {columns, filters, groupBy, aggregates, sort}.</summary>
    public string DefinitionJson { get; set; } = "{}";
    /// <summary>Ролі, яким доступний звіт (LAB_ADMIN,LAB_DOCTOR…); порожньо — лише автору й адміністратору.</summary>
    [MaxLength(512)] public string? Roles { get; set; }
    [MaxLength(64)] public string? OwnerId { get; set; }
    [MaxLength(1024)] public string? Description { get; set; }
}

/// <summary>[ЛІС] Збережений варіант параметрів звіту та розсилка за розкладом на e-mail (FR-RPT-014).</summary>
[Table("lab_report_schedule")]
public class LabReportSchedule : TenantEntity
{
    [MaxLength(256)] public string Name { get; set; } = "";
    /// <summary>Тип звіту каталогу (management, critical…) або custom:{id} — звіт конструктора.</summary>
    [MaxLength(96)] public string ReportType { get; set; } = "";
    /// <summary>Параметри (WorkFilter) JSON; період задається відносно: periodDays (типово 30) або «попередній місяць».</summary>
    public string ParamsJson { get; set; } = "{}";
    /// <summary>NONE (лише збережені параметри) | DAILY | WEEKLY | MONTHLY.</summary>
    [MaxLength(16)] public string Frequency { get; set; } = "NONE";
    [MaxLength(8)] public string AtTime { get; set; } = "07:00";
    public int? DayOfWeek { get; set; }
    public int? DayOfMonth { get; set; }
    [MaxLength(1024)] public string? Emails { get; set; }
    [MaxLength(8)] public string Format { get; set; } = "xlsx";
    public DateTime? NextRunAt { get; set; }
    public DateTime? LastRunAt { get; set; }
    /// <summary>SENT | FAILED | NOT_CONFIGURED.</summary>
    [MaxLength(16)] public string? LastStatus { get; set; }
    [MaxLength(1024)] public string? LastError { get; set; }
    [MaxLength(64)] public string? OwnerId { get; set; }
}

/// <summary>[ЛІС] Шаблон етикетки (FR-TL-021): розмір, поля з положенням і шрифтом, тип штрихкоду; прив'язка до пункту забору або принтера; ZPL/EPL.</summary>
[Table("lab_label_template")]
public class LabLabelTemplate : TenantEntity
{
    [MaxLength(128)] public string Name { get; set; } = "";
    public double WidthMm { get; set; } = 40;
    public double HeightMm { get; set; } = 25;
    public int Dpi { get; set; } = 203;
    /// <summary>JSON-масив полів: [{field, x, y, fontSize, bold, barcodeType, barcodeHeight}] (мм; LabelTemplateService.Fields).</summary>
    public string FieldsJson { get; set; } = "[]";
    /// <summary>ZPL | EPL — мова принтера для друку через агент.</summary>
    [MaxLength(8)] public string PrinterLanguage { get; set; } = "ZPL";
    /// <summary>Пункт забору / підрозділ (tn_division), для якого шаблон типовий.</summary>
    [MaxLength(64)] public string? DivisionId { get; set; }
    [MaxLength(128)] public string? PrinterName { get; set; }
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>[ЛІС] Документ у файловому сховищі ЛІС (FR-TND-009): шаблони бланків, СОП, акти; версії зберігаються, права — за ролями.</summary>
[Table("lab_document")]
public class LabDocument : TenantEntity
{
    [MaxLength(256)] public string Name { get; set; } = "";
    /// <summary>DOCX | RTF | XLSX</summary>
    [MaxLength(8)] public string Kind { get; set; } = "DOCX";
    /// <summary>TEMPLATE | SOP | ACT | OTHER</summary>
    [MaxLength(16)] public string Category { get; set; } = "OTHER";
    public int CurrentVersion { get; set; } = 1;
    [MaxLength(512)] public string? Roles { get; set; }
    [MaxLength(1024)] public string? Description { get; set; }
    [MaxLength(64)] public string? OwnerId { get; set; }
}

[Table("lab_document_version")]
public class LabDocumentVersion : TenantEntity
{
    [MaxLength(64)] public string DocumentId { get; set; } = "";
    public int VersionNo { get; set; }
    public byte[] Content { get; set; } = Array.Empty<byte>();
    [MaxLength(64)] public string Sha256 { get; set; } = "";
    public long SizeBytes { get; set; }
    [MaxLength(64)] public string? SavedById { get; set; }
    [MaxLength(512)] public string? Comment { get; set; }
}
