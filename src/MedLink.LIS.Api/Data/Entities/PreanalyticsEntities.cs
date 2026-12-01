using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

public static class IdentificationSchemes
{
    public const string TubeUnique = "TUBE_UNIQUE", OrderPlusSuffix = "ORDER_PLUS_SUFFIX";
    public static readonly string[] All = { TubeUnique, OrderPlusSuffix };
    public static string Label(string s) => s switch
    {
        TubeUnique => "Унікальний штрихкод на кожну пробірку",
        OrderPlusSuffix => "Штрихкод замовлення + суфікс пробірки",
        _ => s
    };
}

public static class CheckpointKinds
{
    public const string Pickup = "PICKUP", Stop = "STOP", Arrival = "ARRIVAL";
    public static readonly string[] All = { Pickup, Stop, Arrival };
}

public static class RouteViolationCodes
{
    public const string TransitTooLong = "TRANSIT_TOO_LONG", MissedCheckpoint = "MISSED_CHECKPOINT", OutOfOrder = "OUT_OF_ORDER",
        LateCheckpoint = "LATE_CHECKPOINT", ColdChain = "COLD_CHAIN", UnknownPoint = "UNKNOWN_POINT";
    public static string Label(string c) => c switch
    {
        TransitTooLong => "Перевищено час у дорозі",
        MissedCheckpoint => "Пропущено контрольну точку",
        OutOfOrder => "Порушено порядок точок",
        LateCheckpoint => "Запізнення на контрольну точку",
        ColdChain => "Порушено холодовий ланцюг",
        UnknownPoint => "Точка поза маршрутом",
        _ => c
    };
}

[Table("lab_courier_route")]
public class LabCourierRoute : TenantEntity
{
    [MaxLength(64)] public string Code { get; set; } = "";
    [MaxLength(256)] public string Name { get; set; } = "";
    [MaxLength(128)] public string? CourierName { get; set; }
    [MaxLength(32)] public string? CourierPhone { get; set; }
    /// <summary>Співробітник-кур'єр (org_employee), якому призначено маршрут: у PWA він бачить «мої маршрути».</summary>
    [MaxLength(64)] public string? CourierEmployeeId { get; set; }
    public int? MaxTransitMinutes { get; set; }
    public bool IsActive { get; set; } = true;

    public List<LabCourierRoutePoint> Points { get; set; } = new();
}

[Table("lab_courier_route_point")]
public class LabCourierRoutePoint : TenantEntity
{
    [MaxLength(64)] public string RouteId { get; set; } = "";
    public string DepartmentId { get; set; } = "";
    public int Seq { get; set; }
    public int? PlannedOffsetMinutes { get; set; }

    [ForeignKey(nameof(RouteId))] public LabCourierRoute? Route { get; set; }
    [ForeignKey(nameof(DepartmentId))] public TnDivision? Department { get; set; }
}

[Table("lab_courier_checkpoint")]
public class LabCourierCheckpoint : TenantEntity
{
    [MaxLength(64)] public string ManifestId { get; set; } = "";
    public string DepartmentId { get; set; } = "";
    [MaxLength(16)] public string Kind { get; set; } = "STOP";
    public DateTime ScannedAt { get; set; } = DateTime.UtcNow;
    [MaxLength(64)] public string? ScannedById { get; set; }
    public double? Temperature { get; set; }
    /// <summary>Геомітка (PWA кур'єра, FR-GAP-071).</summary>
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    [MaxLength(512)] public string? Note { get; set; }

    [ForeignKey(nameof(ManifestId))] public LabSampleLogistics? Manifest { get; set; }
    [ForeignKey(nameof(DepartmentId))] public TnDivision? Department { get; set; }
}
