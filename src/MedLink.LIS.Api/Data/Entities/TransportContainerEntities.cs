using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

public static class ContainerStatuses
{
    public const string Free = "FREE", Packing = "PACKING", Sealed = "SEALED", InTransit = "IN_TRANSIT",
        Received = "RECEIVED", Returned = "RETURNED", Lost = "LOST";
    public static readonly string[] Active = { Packing, Sealed, InTransit };
}

public static class ContainerItemStatuses
{
    public const string Packed = "PACKED", Received = "RECEIVED", Missing = "MISSING", Damaged = "DAMAGED";
}

[Table("lab_transport_container_type")]
public class LabTransportContainerType : TenantEntity
{
    [MaxLength(64)] public string Code { get; set; } = "";
    [MaxLength(256)] public string Name { get; set; } = "";
    public int Capacity { get; set; }
    public double? TempMinC { get; set; }
    public double? TempMaxC { get; set; }
    public bool IsReusable { get; set; }
    public bool IsActive { get; set; } = true;
}

[Table("lab_transport_container")]
public class LabTransportContainer : TenantEntity
{
    [MaxLength(32)] public string Barcode { get; set; } = "";
    [MaxLength(64)] public string TypeId { get; set; } = "";
    [MaxLength(16)] public string Status { get; set; } = "FREE";
    public string OriginDepartmentId { get; set; } = "";
    public string DestinationDepartmentId { get; set; } = "";
    [MaxLength(64)] public string? ManifestId { get; set; }
    public DateTime? PackedAt { get; set; }
    [MaxLength(64)] public string? PackedById { get; set; }
    public DateTime? SealedAt { get; set; }
    [MaxLength(64)] public string? SealedById { get; set; }
    public double? TemperatureSeal { get; set; }
    public DateTime? DispatchedAt { get; set; }
    [MaxLength(64)] public string? DispatchedById { get; set; }
    public DateTime? ReceivedAt { get; set; }
    [MaxLength(64)] public string? ReceivedById { get; set; }
    public double? TemperatureReceipt { get; set; }
    public bool IsColdChainViolated { get; set; }
    public DateTime? ReturnedAt { get; set; }
    [MaxLength(64)] public string? ReturnedById { get; set; }
    public string? Notes { get; set; }
    public string? ExtraBarcodesJson { get; set; }
    public int MissingCount { get; set; }
    public int ExtraCount { get; set; }
    public int DamagedCount { get; set; }

    [ForeignKey(nameof(TypeId))] public LabTransportContainerType? Type { get; set; }
    [ForeignKey(nameof(OriginDepartmentId))] public TnDivision? OriginDepartment { get; set; }
    [ForeignKey(nameof(DestinationDepartmentId))] public TnDivision? DestinationDepartment { get; set; }
    [ForeignKey(nameof(ManifestId))] public LabSampleLogistics? Manifest { get; set; }
    public List<LabTransportContainerItem> Items { get; set; } = new();
}

[Table("lab_transport_container_item")]
public class LabTransportContainerItem : TenantEntity
{
    [MaxLength(64)] public string ContainerId { get; set; } = "";
    [MaxLength(64)] public string SampleId { get; set; } = "";
    [MaxLength(32)] public string Barcode { get; set; } = "";
    public int Position { get; set; }
    [MaxLength(16)] public string Status { get; set; } = "PACKED";
    public DateTime PackedAt { get; set; } = DateTime.UtcNow;
    [MaxLength(64)] public string? PackedById { get; set; }
    public DateTime? ReceivedAt { get; set; }

    [ForeignKey(nameof(ContainerId))] public LabTransportContainer? Container { get; set; }
    [ForeignKey(nameof(SampleId))] public LabOrderSample? Sample { get; set; }
}

[Table("lab_transport_container_event")]
public class LabTransportContainerEvent : TenantEntity
{
    [MaxLength(64)] public string ContainerId { get; set; } = "";
    [MaxLength(16)] public string EventType { get; set; } = "";
    public DateTime At { get; set; } = DateTime.UtcNow;
    [MaxLength(64)] public string? EmployeeId { get; set; }
    [MaxLength(32)] public string? SampleBarcode { get; set; }
    public int? Position { get; set; }
    public double? Temperature { get; set; }
    [MaxLength(1024)] public string? Details { get; set; }

    [ForeignKey(nameof(ContainerId))] public LabTransportContainer? Container { get; set; }
}
