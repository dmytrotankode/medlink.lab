// Інтерфейс HL7 FHIR R4 (/fhir/r4): клієнти-інтеграції (МІС), замовлення ServiceRequest, підписки rest-hook і черга повідомлень.
// Ключі клієнтів — у lab_partner_access (kind = FHIR, subject_id = id клієнта), у БД лише SHA-256.
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Entities;

/// <summary>Клієнт FHIR-інтеграції (МІС або інша система). Область даних: OWN — лише замовлення, надіслані цим клієнтом; ALL — усі замовлення лабораторії.</summary>
[Table("lab_fhir_client")]
public class LabFhirClient : TenantEntity
{
    [MaxLength(256)] public string Name { get; set; } = "";
    [MaxLength(8)] public string Scope { get; set; } = FhirClientScopes.Own;
    /// <summary>Платник (lab_payer) для замовлень, що надходять від клієнта; null — за правилами реєстрації (пацієнт).</summary>
    [MaxLength(64)] public string? PayerId { get; set; }
    public bool IsActive { get; set; } = true;
    [MaxLength(64)] public string? CreatedById { get; set; }
}

public static class FhirClientScopes
{
    public const string Own = "OWN", All = "ALL";
    public static string Label(string s) => s == All ? "Усі замовлення лабораторії" : "Лише власні замовлення";
}

/// <summary>Замовлення (ServiceRequest), прийняте через FHIR: ідемпотентність за identifier у межах клієнта, зв'язок із замовленням ЛІС і його тестами.</summary>
[Table("lab_fhir_service_request")]
[Index(nameof(TenantId), nameof(ClientId), nameof(IdentifierSystem), nameof(IdentifierValue), IsUnique = true, Name = "ux_lab_fhir_service_request_identifier")]
[Index(nameof(TenantId), nameof(OrderId))]
public class LabFhirServiceRequest : TenantEntity
{
    [MaxLength(64)] public string ClientId { get; set; } = "";
    [MaxLength(256)] public string IdentifierSystem { get; set; } = "";
    [MaxLength(256)] public string IdentifierValue { get; set; } = "";
    /// <summary>Номер направлення (requisition) — групує ServiceRequest в одне замовлення ЛІС.</summary>
    [MaxLength(256)] public string? Requisition { get; set; }
    [MaxLength(64)] public string OrderId { get; set; } = "";
    [MaxLength(64)] public string PatientId { get; set; } = "";
    /// <summary>Коди досліджень ЛІС (профілі/показники), JSON-масив.</summary>
    [MaxLength(2000)] public string Codes { get; set; } = "[]";
    /// <summary>Тести замовлення ЛІС, створені за цим ServiceRequest (lab_order_test.id), JSON-масив.</summary>
    [MaxLength(4000)] public string OrderTestIds { get; set; } = "[]";
    /// <summary>active | revoked.</summary>
    [MaxLength(16)] public string Status { get; set; } = FhirRequestStatuses.Active;
    [MaxLength(16)] public string Priority { get; set; } = "routine";
    public DateTime? RevokedAt { get; set; }

    [ForeignKey(nameof(OrderId))] public LabOrder? Order { get; set; }
}

public static class FhirRequestStatuses
{
    public const string Active = "active", Revoked = "revoked";
}

/// <summary>Підписка FHIR R4 (channel rest-hook) на готовність DiagnosticReport.</summary>
[Table("lab_fhir_subscription")]
[Index(nameof(TenantId), nameof(Status))]
public class LabFhirSubscription : TenantEntity
{
    [MaxLength(64)] public string ClientId { get; set; } = "";
    [MaxLength(1024)] public string Criteria { get; set; } = "";
    [MaxLength(512)] public string? Reason { get; set; }
    /// <summary>requested | active | error | off.</summary>
    [MaxLength(16)] public string Status { get; set; } = FhirSubscriptionStatuses.Active;
    [MaxLength(1024)] public string Endpoint { get; set; } = "";
    /// <summary>MIME тіла повідомлення (application/fhir+json) або порожньо — повідомлення без тіла.</summary>
    [MaxLength(64)] public string? Payload { get; set; }
    /// <summary>Заголовки каналу (JSON-масив рядків «Назва: значення»); назовні не повертаються.</summary>
    [MaxLength(4000)] public string HeadersJson { get; set; } = "[]";
    public DateTime? EndAt { get; set; }
    [MaxLength(512)] public string? Error { get; set; }
    /// <summary>Межа сканування подій: бланки, змінені після цього моменту, ще не переглянуто.</summary>
    public DateTime CursorAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastDeliveredAt { get; set; }
    public int DeliveredCount { get; set; }
}

public static class FhirSubscriptionStatuses
{
    public const string Requested = "requested", Active = "active", Error = "error", Off = "off";
    public static string Label(string s) => s switch { Active => "Активна", Error => "Помилка доставки", Off => "Вимкнена", _ => "Очікує" };
}

/// <summary>Повідомлення підписки (черга доставки rest-hook): одна подія = стан бланка замовлення.</summary>
[Table("lab_fhir_notification")]
[Index(nameof(TenantId), nameof(SubscriptionId), nameof(OrderId), nameof(EventKey), IsUnique = true, Name = "ux_lab_fhir_notification_event")]
[Index(nameof(TenantId), nameof(Status), nameof(NextAttemptAt))]
public class LabFhirNotification : TenantEntity
{
    [MaxLength(64)] public string SubscriptionId { get; set; } = "";
    [MaxLength(64)] public string OrderId { get; set; } = "";
    /// <summary>Стан бланка на момент події (статус + час останньої видачі) — запобігає повторам.</summary>
    [MaxLength(64)] public string EventKey { get; set; } = "";
    /// <summary>Статус DiagnosticReport на момент події (partial | final | corrected).</summary>
    [MaxLength(16)] public string ReportStatus { get; set; } = "";
    [MaxLength(16)] public string Status { get; set; } = FhirNotificationStatuses.Queued;
    public int Attempts { get; set; }
    public DateTime? NextAttemptAt { get; set; }
    public int? HttpStatus { get; set; }
    [MaxLength(512)] public string? LastError { get; set; }
    public DateTime? DeliveredAt { get; set; }
}

public static class FhirNotificationStatuses
{
    public const string Queued = "QUEUED", Delivered = "DELIVERED", Failed = "FAILED";
}
