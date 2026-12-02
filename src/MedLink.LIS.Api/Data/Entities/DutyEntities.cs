// [ЛІС] Чергування лікарів відділень і журнал спроб дзвінка черговому (панічні значення, FR-GAP-020).
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

/// <summary>lab_duty_shift — чергування співробітника у відділенні: інтервал [StartsAt, EndsAt) в UTC. Поточний черговий відділення — зміна, що містить момент «зараз».</summary>
[Table("lab_duty_shift")]
public class LabDutyShift : TenantEntity
{
    [MaxLength(64)] public string DepartmentId { get; set; } = "";
    [MaxLength(64)] public string EmployeeId { get; set; } = "";
    public DateTime StartsAt { get; set; }
    public DateTime EndsAt { get; set; }
    /// <summary>Зміна: DAY | NIGHT | FULL (доба).</summary>
    [MaxLength(8)] public string Shift { get; set; } = DutyShifts.Day;
    [MaxLength(256)] public string? Note { get; set; }

    [ForeignKey(nameof(EmployeeId))] public OrgEmployee? Employee { get; set; }
}

public static class DutyShifts
{
    public const string Day = "DAY", Night = "NIGHT", Full = "FULL";
    public static readonly string[] All = { Day, Night, Full };
}

/// <summary>lab_call_attempt — початок дзвінка черговому лікарю (до реєстрації результату розмови в lab_panic_call): час, номер, спосіб (TEL — набір з пристрою, PBX — через АТС).</summary>
[Table("lab_call_attempt")]
public class LabCallAttempt : TenantEntity
{
    [MaxLength(64)] public string? ResultId { get; set; }
    [MaxLength(64)] public string? OrderId { get; set; }
    [MaxLength(64)] public string? CalleeEmployeeId { get; set; }
    [MaxLength(256)] public string CalleeName { get; set; } = "";
    [MaxLength(32)] public string Phone { get; set; } = "";
    /// <summary>TEL | PBX</summary>
    [MaxLength(8)] public string Method { get; set; } = CallMethods.Tel;
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    [MaxLength(64)] public string StartedById { get; set; } = "";
    /// <summary>Ідентифікатор дзвінка в АТС (PBX).</summary>
    [MaxLength(64)] public string? PbxCallId { get; set; }
    [MaxLength(32)] public string? PbxStatus { get; set; }
    [MaxLength(512)] public string? Error { get; set; }
}

public static class CallMethods
{
    public const string Tel = "TEL", Pbx = "PBX";
}
