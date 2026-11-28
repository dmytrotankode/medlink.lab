using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

/// <summary>
/// Прив'язка профілю зовнішнього застосунку пацієнта до пацієнта ЛІС (FR-PORT-036). Один рядок на пару «службовий ключ + профіль застосунку».
/// Ключ — lab_partner_access (kind=PATIENT_APP); доступ ключа обмежений лише активними прив'язками (revoked_at IS NULL).
/// </summary>
[Table("lab_patient_app_link")]
public class LabPatientAppLink : TenantEntity
{
    /// <summary>Інтеграція (lab_partner_access.subject_id): спільна для всіх ключів після ротації.</summary>
    [MaxLength(64)] public string IntegrationId { get; set; } = "";
    /// <summary>Вільний ідентифікатор профілю в застосунку (не uuid).</summary>
    [MaxLength(128)] public string ExternalProfile { get; set; } = "";
    [MaxLength(64)] public string PatientId { get; set; } = "";
    /// <summary>Підстава збігу: INN_BIRTHDATE або REGISTRAR.</summary>
    [MaxLength(24)] public string MatchedBy { get; set; } = PatientAppMatch.InnBirthdate;
    public bool ConsentConfirmed { get; set; }
    public DateTime? ConsentAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    [MaxLength(64)] public string? RevokedById { get; set; }
}

/// <summary>Черга ручного підтвердження прив'язки: неоднозначний збіг або явний patientId без доказу (реєстратор вирішує).</summary>
[Table("lab_patient_app_link_request")]
public class LabPatientAppLinkRequest : TenantEntity
{
    [MaxLength(64)] public string IntegrationId { get; set; } = "";
    [MaxLength(128)] public string ExternalProfile { get; set; } = "";
    /// <summary>AMBIGUOUS — кілька карток за ІПН+датою; EXPLICIT_PATIENT — застосунок вказав patientId без доказу.</summary>
    [MaxLength(24)] public string Reason { get; set; } = PatientAppRequestReasons.Ambiguous;
    /// <summary>ІПН у маскованому вигляді (лише останні 4 цифри).</summary>
    [MaxLength(16)] public string? InnMasked { get; set; }
    public DateTime? BirthDate { get; set; }
    /// <summary>JSON-масив id карток-кандидатів (лише GUID).</summary>
    [MaxLength(2000)] public string CandidatePatientIds { get; set; } = "[]";
    [MaxLength(64)] public string? RequestedPatientId { get; set; }
    public bool ConsentConfirmed { get; set; }
    [MaxLength(16)] public string Status { get; set; } = PatientAppRequestStatuses.Pending;
    [MaxLength(64)] public string? ResolvedPatientId { get; set; }
    [MaxLength(64)] public string? ResolvedById { get; set; }
    public DateTime? ResolvedAt { get; set; }
    [MaxLength(256)] public string? ResolutionNote { get; set; }
}

public static class PatientAppMatch
{
    public const string InnBirthdate = "INN_BIRTHDATE", Registrar = "REGISTRAR";
}

public static class PatientAppRequestReasons
{
    public const string Ambiguous = "AMBIGUOUS", ExplicitPatient = "EXPLICIT_PATIENT";
}

public static class PatientAppRequestStatuses
{
    public const string Pending = "PENDING", Approved = "APPROVED", Rejected = "REJECTED";
}
