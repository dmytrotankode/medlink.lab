using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

[Table("lab_report_template")]
public class LabReportTemplate : TenantEntity
{
    [MaxLength(16)] public string Variant { get; set; } = "final";
    public int Version { get; set; } = 1;
    [MaxLength(128)] public string Name { get; set; } = "";
    [MaxLength(256)] public string? Title { get; set; }
    [MaxLength(512)] public string? HeaderNote { get; set; }
    public string? FooterText { get; set; }
    [MaxLength(32)] public string Languages { get; set; } = "uk";
    [MaxLength(512)] public string? Note { get; set; }
    public bool IsActive { get; set; }
}

[Table("lab_report_archive")]
public class LabReportArchive : TenantEntity
{
    [MaxLength(64)] public string OrderId { get; set; } = "";
    public int VersionNo { get; set; } = 1;
    [MaxLength(16)] public string Kind { get; set; } = "ISSUED";
    [MaxLength(8)] public string Language { get; set; } = "uk";
    [MaxLength(16)] public string Variant { get; set; } = "final";
    public int? AmendsVersionNo { get; set; }
    [MaxLength(512)] public string? AmendReason { get; set; }
    [MaxLength(64)] public string ContentHash { get; set; } = "";
    public string Html { get; set; } = "";
    public byte[]? Pdf { get; set; }
    [MaxLength(64)] public string? IssuedById { get; set; }
    public int DuplicatesPrinted { get; set; }
    /// <summary>FR-TL-020: версія шаблону бланка (lab_report_template), за якою сформовано копію; використана версія незмінна.</summary>
    [MaxLength(64)] public string? TemplateId { get; set; }
    public int? TemplateVersion { get; set; }

    [ForeignKey(nameof(OrderId))] public LabOrder? Order { get; set; }
}

[Table("lab_report_run")]
public class LabReportRun : TenantEntity
{
    [MaxLength(32)] public string ReportType { get; set; } = "";
    public string? ParamsJson { get; set; }
    [MaxLength(64)] public string? PatientId { get; set; }
    [MaxLength(64)] public string? RunBy { get; set; }
    public DateTime RunAt { get; set; } = DateTime.UtcNow;
    [MaxLength(8)] public string Format { get; set; } = "json";
    public int Rows { get; set; }
}

[Table("lab_stat_daily")]
public class LabStatDaily : TenantEntity
{
    public DateTime Day { get; set; }
    [MaxLength(64)] public string? AnalyzerId { get; set; }
    [MaxLength(64)] public string? ProfileId { get; set; }
    [MaxLength(64)] public string? TestCode { get; set; }
    [MaxLength(16)] public string Source { get; set; } = "OTHER";
    [MaxLength(64)] public string? PackageCode { get; set; }
    public string? DepartmentId { get; set; }
    public bool IsCito { get; set; }
    public int Tests { get; set; }
    public int Reruns { get; set; }
    public int Rejected { get; set; }
    public double? TatP50 { get; set; }
    public double? TatP90 { get; set; }

    [ForeignKey(nameof(DepartmentId))] public TnDivision? Department { get; set; }
}

[Table("lab_notify_channel")]
public class LabNotifyChannel : TenantEntity
{
    [MaxLength(16)] public string Channel { get; set; } = "";
    public bool IsEnabled { get; set; } = true;
}

/// <summary>Шаблон тексту сповіщення лабораторії. Kind: EMAIL — лист (тема й текст), TEXT — SMS / Viber / Telegram. Без запису діє вбудований текст.</summary>
[Table("lab_notify_template")]
public class LabNotifyTemplate : TenantEntity
{
    [MaxLength(32)] public string Code { get; set; } = "";
    [MaxLength(8)] public string Kind { get; set; } = "EMAIL";
    [MaxLength(256)] public string? Subject { get; set; }
    [MaxLength(4000)] public string Body { get; set; } = "";
    /// <summary>Додавати PDF бланка до листа (лише для шаблонів результатів).</summary>
    public bool AttachReport { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Прив'язка пацієнта до чату месенджера (Telegram chat_id, Viber user id), встановлена самим пацієнтом через бота.</summary>
[Table("lab_patient_messenger_link")]
public class LabPatientMessengerLink : TenantEntity
{
    [MaxLength(64)] public string PatientId { get; set; } = "";
    [MaxLength(16)] public string Channel { get; set; } = "";
    [MaxLength(128)] public string ExternalId { get; set; } = "";
    public DateTime LinkedAt { get; set; } = DateTime.UtcNow;
    public DateTime? RevokedAt { get; set; }
}

/// <summary>Прив'язка співробітника (лікаря, завідувача) до чату месенджера: сповіщення про критичні результати й ескалації.</summary>
[Table("lab_employee_messenger_link")]
public class LabEmployeeMessengerLink : TenantEntity
{
    [MaxLength(64)] public string EmployeeId { get; set; } = "";
    [MaxLength(16)] public string Channel { get; set; } = "";
    [MaxLength(128)] public string ExternalId { get; set; } = "";
    public DateTime LinkedAt { get; set; } = DateTime.UtcNow;
    public DateTime? RevokedAt { get; set; }
}

/// <summary>Одноразовий код входу пацієнта до кабінету. Контакт і код зберігаються лише як хеші.</summary>
[Table("lab_portal_otp")]
public class LabPortalOtp : TenantEntity
{
    [MaxLength(64)] public string ContactHash { get; set; } = "";
    [MaxLength(64)] public string CodeHash { get; set; } = "";
    [MaxLength(16)] public string Channel { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
    public int Attempts { get; set; }
    public DateTime? ConsumedAt { get; set; }
}
