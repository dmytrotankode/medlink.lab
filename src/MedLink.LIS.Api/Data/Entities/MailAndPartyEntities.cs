// =============================================================================
// Пакет 3.6 «МІС-розширення» (ТЗ 29, тендерні вимоги):
//  • FR-TND-020 — поштовий клієнт (IMAP) і реєстраційно-моніторингові картки (РМК) за вхідними листами з вкладеннями;
//  • FR-TND-037 — пам'ять зіставлення лікаря й організації з е-направлення (ідентифікатори ЄСОЗ) з довідниками ЛІС.
// =============================================================================
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Entities;

public static class MailCardStatuses
{
    public const string New = "NEW", InProgress = "IN_PROGRESS", Processed = "PROCESSED", Archived = "ARCHIVED";
    public static readonly string[] All = { New, InProgress, Processed, Archived };
    public static string Label(string s) => s switch { New => "Нова", InProgress => "В обробці", Processed => "Опрацьовано", Archived => "Архів", _ => s };
}

/// <summary>[ЛІС] lab_mail_card — реєстраційно-моніторингова картка (РМК) вхідного листа лабораторної скриньки (FR-TND-020).</summary>
[Table("lab_mail_card")]
[Index(nameof(TenantId), nameof(MessageId), IsUnique = true)]
[Index(nameof(TenantId), nameof(Status), nameof(ReceivedAt))]
public class LabMailCard : TenantEntity
{
    /// <summary>РМК-РРРР-NNNNN у межах організації.</summary>
    [MaxLength(32)] public string Number { get; set; } = "";
    /// <summary>Заголовок Message-Id листа: ключ ідемпотентності (повторне читання скриньки не дублює картку).</summary>
    [MaxLength(256)] public string MessageId { get; set; } = "";
    [MaxLength(256)] public string FromAddress { get; set; } = "";
    [MaxLength(256)] public string? FromName { get; set; }
    [MaxLength(512)] public string Subject { get; set; } = "";
    public DateTime ReceivedAt { get; set; } = DateTime.UtcNow;
    public string? BodyText { get; set; }
    [MaxLength(16)] public string Status { get; set; } = MailCardStatuses.New;
    /// <summary>Відповідальний співробітник.</summary>
    [MaxLength(64)] public string? AssigneeId { get; set; }
    /// <summary>Направлення (замовлення), створене з вкладення цієї картки.</summary>
    [MaxLength(64)] public string? OrderId { get; set; }
    /// <summary>Контрагент (платник/клієнт), до якого прив'язано картку.</summary>
    [MaxLength(64)] public string? PayerId { get; set; }
    [MaxLength(512)] public string? Note { get; set; }

    public List<LabMailAttachment> Attachments { get; set; } = new();
}

/// <summary>[ЛІС] Вкладення листа у файловому сховищі ЛІС (як lab_order_attachment).</summary>
[Table("lab_mail_attachment")]
[Index(nameof(CardId))]
public class LabMailAttachment : TenantEntity
{
    [MaxLength(64)] public string CardId { get; set; } = "";
    [MaxLength(256)] public string FileName { get; set; } = "";
    [MaxLength(128)] public string ContentType { get; set; } = "application/octet-stream";
    public long SizeBytes { get; set; }
    [MaxLength(64)] public string Sha256 { get; set; } = "";
    public byte[] Content { get; set; } = Array.Empty<byte>();

    [ForeignKey(nameof(CardId))] public LabMailCard? Card { get; set; }
}

/// <summary>[ЛІС] Відповідь, надіслана з ЛІС на лист картки (SMTP).</summary>
[Table("lab_mail_reply")]
[Index(nameof(CardId))]
public class LabMailReply : TenantEntity
{
    [MaxLength(64)] public string CardId { get; set; } = "";
    [MaxLength(256)] public string ToAddress { get; set; } = "";
    [MaxLength(512)] public string Subject { get; set; } = "";
    public string Body { get; set; } = "";
    public DateTime SentAt { get; set; } = DateTime.UtcNow;
    [MaxLength(64)] public string? SentById { get; set; }
    /// <summary>SENT | FAILED</summary>
    [MaxLength(16)] public string Status { get; set; } = "SENT";
    [MaxLength(1024)] public string? Error { get; set; }

    [ForeignKey(nameof(CardId))] public LabMailCard? Card { get; set; }
}

public static class PartyKinds
{
    public const string Doctor = "DOCTOR", Organization = "ORGANIZATION";
}

/// <summary>
/// [ЛІС] lab_ehealth_party_map — запам'ятоване зіставлення лікаря/організації з е-направлення (ідентифікатор ЄСОЗ) з довідником ЛІС (FR-TND-037).
/// Ручне зіставлення (MANUAL) діє для всіх наступних направлень того ж лікаря/організації.
/// </summary>
[Table("lab_ehealth_party_map")]
[Index(nameof(TenantId), nameof(Kind), nameof(EhealthId), IsUnique = true)]
public class LabEhealthPartyMap : TenantEntity
{
    /// <summary>DOCTOR | ORGANIZATION</summary>
    [MaxLength(16)] public string Kind { get; set; } = PartyKinds.Doctor;
    [MaxLength(64)] public string EhealthId { get; set; } = "";
    /// <summary>Співробітник (DOCTOR) або платник/клієнт (ORGANIZATION) ЛІС.</summary>
    [MaxLength(64)] public string LocalId { get; set; } = "";
    [MaxLength(256)] public string? DisplayName { get; set; }
    /// <summary>AUTO | MANUAL</summary>
    [MaxLength(8)] public string MatchedBy { get; set; } = "MANUAL";
}
