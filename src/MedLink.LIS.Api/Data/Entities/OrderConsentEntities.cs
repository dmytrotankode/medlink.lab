// Згода пацієнта на передачу даних замовлення третім сторонам (FR-REF-005, FR-GAP-003).
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

public static class ConsentRecipients
{
    public const string Clinic = "CLINIC", Insurer = "INSURER", ExternalLab = "EXTERNAL_LAB";
    public static readonly string[] All = { Clinic, Insurer, ExternalLab };
    public static string Label(string k) => k switch { Clinic => "Клініка-направник", Insurer => "Страхова компанія", ExternalLab => "Зовнішня лабораторія", _ => k };
}

public static class ConsentMethods
{
    public const string Written = "WRITTEN", Electronic = "ELECTRONIC", Verbal = "VERBAL";
    public static readonly string[] All = { Written, Electronic, Verbal };
}

/// <summary>[ЛІС] Згода пацієнта на передачу даних замовлення третій стороні (FR-REF-005, FR-GAP-003). Відкликана згода зберігається (revoked_at).</summary>
[Table("lab_order_consent")]
public class LabOrderConsent : TenantEntity
{
    [MaxLength(64)] public string OrderId { get; set; } = "";
    /// <summary>CLINIC | INSURER | EXTERNAL_LAB (ConsentRecipients).</summary>
    [MaxLength(16)] public string RecipientKind { get; set; } = ConsentRecipients.Clinic;
    /// <summary>Назва отримувача (клініка, страхова, лабораторія) — довідково.</summary>
    [MaxLength(256)] public string? RecipientName { get; set; }
    public bool Granted { get; set; } = true;
    /// <summary>WRITTEN | ELECTRONIC | VERBAL — спосіб отримання згоди.</summary>
    [MaxLength(16)] public string Method { get; set; } = ConsentMethods.Written;
    /// <summary>Номер/посилання на підписаний документ згоди.</summary>
    [MaxLength(128)] public string? DocumentRef { get; set; }
    public DateTime RecordedAt { get; set; } = DateTime.UtcNow;
    [MaxLength(64)] public string? RecordedById { get; set; }
    public DateTime? RevokedAt { get; set; }
    [MaxLength(64)] public string? RevokedById { get; set; }

    [ForeignKey(nameof(OrderId))] public LabOrder? Order { get; set; }
}
