using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

[Table("lab_critical_alert")]
public class LabCriticalAlert : TenantEntity
{
    [MaxLength(64)] public string ResultId { get; set; } = "";
    [MaxLength(64)] public string OrderTestId { get; set; } = "";
    [MaxLength(64)] public string OrderId { get; set; } = "";
    [MaxLength(64)] public string PatientId { get; set; } = "";
    [MaxLength(64)] public string TestCode { get; set; } = "";
    [MaxLength(16)] public string Flag { get; set; } = "";
    [MaxLength(16)] public string Status { get; set; } = "OPEN";
    public DateTime DetectedAt { get; set; } = DateTime.UtcNow;
    [MaxLength(64)] public string? DoctorEmployeeId { get; set; }
    [MaxLength(256)] public string? DoctorName { get; set; }
    public DateTime? DoctorNotifiedAt { get; set; }
    [MaxLength(64)] public string? DoctorChannels { get; set; }
    public DateTime EscalateAt { get; set; }
    public DateTime? EscalatedAt { get; set; }
    [MaxLength(512)] public string? EscalatedToIds { get; set; }
    /// <summary>Скільки ланок ланцюга ескалації (lab_critical_escalation_step) уже сповіщено (FR-GAP-020); 0 — жодної.</summary>
    public int EscalationLevel { get; set; }
    public DateTime? AcknowledgedAt { get; set; }
    [MaxLength(64)] public string? PanicCallId { get; set; }
    [MaxLength(1024)] public string? Note { get; set; }
    /// <summary>Час результату (верифікації, інакше введення) — початок відліку «результат → повідомлення».</summary>
    public DateTime? ResultAt { get; set; }
    /// <summary>Як підтверджено: CALL (дзвінок у журналі), LINK (лікар за посиланням із повідомлення), LIS (у ЛІС).</summary>
    [MaxLength(16)] public string? AckSource { get; set; }
    [MaxLength(64)] public string? AckById { get; set; }
    [MaxLength(256)] public string? AckByName { get; set; }
    /// <summary>Сповіщення записано після строку (виявлення + N хв) — позначка «із запізненням» у журналі критичних значень.</summary>
    public bool NotifiedLate { get; set; }
}

public static class CriticalAckSources
{
    public const string Call = "CALL", Link = "LINK", Lis = "LIS";
}

/// <summary>Норматив CITO (хв від замовлення до видачі): DEFAULT — загальний, DEPARTMENT — для відділення-замовника, CATEGORY — для групи досліджень.</summary>
[Table("lab_cito_sla_rule")]
public class LabCitoSlaRule : TenantEntity
{
    [MaxLength(16)] public string Kind { get; set; } = "DEFAULT";
    [MaxLength(64)] public string? DepartmentId { get; set; }
    [MaxLength(64)] public string? Category { get; set; }
    public int Minutes { get; set; }
    public bool IsActive { get; set; } = true;
    [MaxLength(256)] public string? Note { get; set; }
}

public static class CitoSlaRuleKinds
{
    public const string Default = "DEFAULT", Department = "DEPARTMENT", Category = "CATEGORY";
    public static readonly string[] All = { Default, Department, Category };
}

public static class CriticalAlertStatuses
{
    public const string Open = "OPEN", Escalated = "ESCALATED", Acknowledged = "ACKNOWLEDGED", Closed = "CLOSED";
    public static string Label(string s) => s switch
    {
        Open => "Лікаря сповіщено, чекаємо дзвінка", Escalated => "Ескальовано завідувачу", Acknowledged => "Підтверджено", Closed => "Закрито", _ => s
    };
}

[Table("lab_patient_merge")]
public class LabPatientMerge : TenantEntity
{
    [MaxLength(64)] public string SourcePatientId { get; set; } = "";
    [MaxLength(64)] public string TargetPatientId { get; set; } = "";
    [MaxLength(300)] public string? SourceCaption { get; set; }
    [MaxLength(300)] public string? TargetCaption { get; set; }
    [MaxLength(512)] public string Reason { get; set; } = "";
    public bool DifferentIpnConfirmed { get; set; }
    public string MovedJson { get; set; } = "{}";
    [MaxLength(64)] public string? MergedById { get; set; }
    public DateTime MergedAt { get; set; } = DateTime.UtcNow;
}

[Table("lab_sop_acknowledgement")]
public class LabSopAcknowledgement : TenantEntity
{
    [MaxLength(64)] public string SopId { get; set; } = "";
    [MaxLength(64)] public string SopCode { get; set; } = "";
    [MaxLength(32)] public string SopVersion { get; set; } = "";
    [MaxLength(64)] public string EmployeeId { get; set; } = "";
    public DateTime AcknowledgedAt { get; set; } = DateTime.UtcNow;
}
