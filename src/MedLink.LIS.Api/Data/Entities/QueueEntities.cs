using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

[Table("lab_queue_service")]
public class LabQueueService : TenantEntity
{
    [MaxLength(8)] public string Code { get; set; } = "";
    [MaxLength(128)] public string Name { get; set; } = "";
    [MaxLength(16)] public string Kind { get; set; } = "OTHER";
    public int SlaMinutes { get; set; } = 15;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

[Table("lab_queue_room")]
public class LabQueueRoom : TenantEntity
{
    [MaxLength(16)] public string Code { get; set; } = "";
    [MaxLength(128)] public string Name { get; set; } = "";
    [MaxLength(256)] public string ServiceCodes { get; set; } = "";
    public bool IsActive { get; set; } = true;
}

[Table("lab_queue_ticket")]
public class LabQueueTicket : TenantEntity
{
    [MaxLength(64)] public string ServiceId { get; set; } = "";
    [MaxLength(8)] public string ServiceCode { get; set; } = "";
    [MaxLength(10)] public string QueueDay { get; set; } = "";
    public int Seq { get; set; }
    [MaxLength(16)] public string Number { get; set; } = "";
    [MaxLength(16)] public string Priority { get; set; } = "NORMAL";
    [MaxLength(16)] public string Status { get; set; } = "WAITING";
    [MaxLength(8)] public string Source { get; set; } = "KIOSK";
    public DateTime IssuedAt { get; set; } = DateTime.UtcNow;
    public DateTime? AppointmentAt { get; set; }
    [MaxLength(16)] public string? CheckInCode { get; set; }
    public DateTime? WaitingSince { get; set; }
    public DateTime? CalledAt { get; set; }
    public int CallCount { get; set; }
    [MaxLength(64)] public string? RoomId { get; set; }
    [MaxLength(128)] public string? RoomName { get; set; }
    public DateTime? ServingAt { get; set; }
    public DateTime? DoneAt { get; set; }
    public DateTime? NoShowAt { get; set; }
    [MaxLength(64)] public string? OrderId { get; set; }
    [MaxLength(64)] public string? PatientId { get; set; }
    [MaxLength(64)] public string? IssuedById { get; set; }
    [MaxLength(64)] public string? CalledById { get; set; }
    [MaxLength(32)] public string AccessCode { get; set; } = "";
    [MaxLength(256)] public string? Note { get; set; }

    [ForeignKey(nameof(PatientId))] public OrdPatient? Patient { get; set; }
}

public static class QueueServiceKinds
{
    public const string Blood = "BLOOD", Material = "MATERIAL", Results = "RESULTS", Other = "OTHER";
    public static readonly string[] All = { Blood, Material, Results, Other };
}

public static class QueuePriorities
{
    public const string Normal = "NORMAL", Cito = "CITO", Benefit = "BENEFIT", Child = "CHILD", Appointment = "APPOINTMENT";
    public static readonly string[] All = { Normal, Cito, Benefit, Child, Appointment };

    public static int Weight(string p) => p switch { Cito => 0, Appointment => 1, Benefit => 2, Child => 3, _ => 9 };

    public static string Label(string p) => p switch
    {
        Cito => "CITO", Benefit => "Пільгова категорія", Child => "Дитина", Appointment => "Запис на час", _ => "Загальна черга"
    };
}

public static class QueueTicketStatuses
{
    public const string Booked = "BOOKED", Waiting = "WAITING", Called = "CALLED", Serving = "SERVING", Done = "DONE", NoShow = "NO_SHOW", Cancelled = "CANCELLED";

    public static string Label(string s) => s switch
    {
        Booked => "Записаний (очікує підтвердження на кіоску)", Waiting => "Очікує", Called => "Викликано", Serving => "Обслуговується",
        Done => "Обслуговано", NoShow => "Не з'явився", Cancelled => "Скасовано", _ => s
    };
}
