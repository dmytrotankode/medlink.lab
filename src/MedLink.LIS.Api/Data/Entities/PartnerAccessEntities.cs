using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

[Table("lab_partner_access")]
public class LabPartnerAccess : TenantEntity
{
    [MaxLength(16)] public string Kind { get; set; } = "CLINIC";
    [MaxLength(64)] public string SubjectId { get; set; } = "";
    [MaxLength(256)] public string SubjectName { get; set; } = "";
    [MaxLength(256)] public string? IssuedTo { get; set; }
    [MaxLength(64)] public string KeyHash { get; set; } = "";
    [MaxLength(8)] public string KeyHint { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    [MaxLength(64)] public string? RevokedById { get; set; }
    public DateTime? LastUsedAt { get; set; }
    [MaxLength(64)] public string? IssuedById { get; set; }
}

public static class PartnerKinds
{
    public const string Doctor = "DOCTOR", Clinic = "CLINIC";
    /// <summary>Службовий ключ інтеграції застосунку пацієнта (шлюз PIS): доступ лише до прив'язаних пацієнтів, портали /partner недоступні.</summary>
    public const string PatientApp = "PATIENT_APP";
    /// <summary>Ключ клієнта FHIR-інтеграції (lab_fhir_client): лише /fhir/r4, портали /partner недоступні.</summary>
    public const string Fhir = "FHIR";
    public static string Label(string k) => k == Doctor ? "Лікар-замовник" : k == PatientApp ? "Застосунок пацієнта" : k == Fhir ? "FHIR-інтеграція" : "Клініка-клієнт";
}
