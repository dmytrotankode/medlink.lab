// Підписки на вебхуки подій ЛІС (події черги lab_mis_event_log), підпис HMAC-SHA256, журнал доставки з повтором.
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Entities;

/// <summary>Підписка зовнішньої системи на події ЛІС: адреса (перевіряється ReportWebhookGuard), секрет підпису, перелік подій.</summary>
[Table("lab_webhook_subscription")]
public class LabWebhookSubscription : TenantEntity
{
    [MaxLength(256)] public string Name { get; set; } = "";
    [MaxLength(1024)] public string Url { get; set; } = "";
    /// <summary>Секрет HMAC-SHA256 (X-MedLink-Signature); назовні показується лише при створенні.</summary>
    [MaxLength(128)] public string Secret { get; set; } = "";
    [MaxLength(8)] public string SecretHint { get; set; } = "";
    /// <summary>Типи подій (WebhookEventTypes), JSON-масив.</summary>
    [MaxLength(2000)] public string EventsJson { get; set; } = "[]";
    public bool IsActive { get; set; } = true;
    /// <summary>Межа сканування черги подій.</summary>
    public DateTime CursorAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastDeliveredAt { get; set; }
    [MaxLength(512)] public string? LastError { get; set; }
}

/// <summary>Доставка однієї події підписці (або тестової події): статус, спроби, код відповіді.</summary>
[Table("lab_webhook_delivery")]
[Index(nameof(TenantId), nameof(SubscriptionId), nameof(EventId), IsUnique = true)]
[Index(nameof(TenantId), nameof(Status), nameof(NextAttemptAt))]
public class LabWebhookDelivery : TenantEntity
{
    [MaxLength(64)] public string SubscriptionId { get; set; } = "";
    /// <summary>lab_mis_event_log.id; для тестової події — власний id доставки.</summary>
    [MaxLength(64)] public string EventId { get; set; } = "";
    [MaxLength(64)] public string Event { get; set; } = "";
    [MaxLength(64)] public string? OrderId { get; set; }
    public bool IsTest { get; set; }
    public DateTime EventAt { get; set; } = DateTime.UtcNow;
    [MaxLength(16)] public string Status { get; set; } = FhirNotificationStatuses.Queued;
    public int Attempts { get; set; }
    public DateTime? NextAttemptAt { get; set; }
    public int? HttpStatus { get; set; }
    [MaxLength(512)] public string? LastError { get; set; }
    public DateTime? DeliveredAt { get; set; }
}

/// <summary>Події, на які можна підписатися (12 типів вихідних подій ЛІС).</summary>
public static class WebhookEventTypes
{
    public const string Test = "TEST";
    public static readonly string[] All =
    {
        MisEvents.Received, MisEvents.Collected, MisEvents.InProgress, MisEvents.ResultReady, MisEvents.ResultPreliminary, MisEvents.ResultFinal,
        MisEvents.ResultCorrected, MisEvents.ResultAnnulled, MisEvents.CriticalResult, MisEvents.SampleRejected, MisEvents.Cancelled, MisEvents.Completed
    };
    public static string Label(string e) => e == Test ? "Тестова подія" : MisEvents.Label(e);
}
