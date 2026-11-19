using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

[Table("lab_ehealth_intervention")]
public class LabEhealthIntervention : TenantEntity
{
    [MaxLength(64)] public string Code { get; set; } = "";
    [MaxLength(128)] public string CodeSystem { get; set; } = "eHealth/ICPC2/process";
    [MaxLength(512)] public string Name { get; set; } = "";
    [MaxLength(64)] public string Category { get; set; } = "laboratory_procedure";
    [MaxLength(32)] public string? ServiceGroup { get; set; }
    public bool IsActive { get; set; } = true;
    [MaxLength(32)] public string? SourceVersion { get; set; }
    public DateTime? SyncedOn { get; set; }
}

[Table("lab_intervention_map")]
public class LabInterventionMap : TenantEntity
{
    [MaxLength(64)] public string InterventionId { get; set; } = "";
    [MaxLength(64)] public string? ProfileId { get; set; }
    [MaxLength(16)] public string IndicatorSelectionMode { get; set; } = "SELECTABLE";
    public int MinSelected { get; set; } = 1;
    [MaxLength(16)] public string Readiness { get; set; } = "UNMAPPED";
    public bool IsPathology { get; set; }
    public bool IsActive { get; set; } = true;
    [MaxLength(512)] public string? Note { get; set; }

    [ForeignKey(nameof(InterventionId))] public LabEhealthIntervention? Intervention { get; set; }
    [ForeignKey(nameof(ProfileId))] public LabTestProfile? Profile { get; set; }
}

[Table("lab_intervention_map_test")]
public class LabInterventionMapTest : TenantEntity
{
    [MaxLength(64)] public string MapId { get; set; } = "";
    [MaxLength(64)] public string TestId { get; set; } = "";
    public bool IsDefault { get; set; } = true;
    public bool IsRequired { get; set; }
    public int DisplayOrder { get; set; }

    [ForeignKey(nameof(MapId))] public LabInterventionMap? Map { get; set; }
    [ForeignKey(nameof(TestId))] public LabTestDefinition? Test { get; set; }
}

[Table("lab_analyzer_service")]
public class LabAnalyzerService : TenantEntity
{
    [MaxLength(64)] public string AnalyzerId { get; set; } = "";
    [MaxLength(64)] public string ProfileId { get; set; } = "";
    public bool IsEnabled { get; set; } = true;
    public int Priority { get; set; } = 1;
    public int AvgTatMinutes { get; set; } = 30;
    public int? BiomaterialTypeId { get; set; }
    [MaxLength(512)] public string? Note { get; set; }

    [ForeignKey(nameof(AnalyzerId))] public LabAnalyzer? Analyzer { get; set; }
    [ForeignKey(nameof(ProfileId))] public LabTestProfile? Profile { get; set; }
}

[Table("lab_order_item")]
public class LabOrderItem : TenantEntity
{
    [MaxLength(64)] public string OrderId { get; set; } = "";
    [MaxLength(64)] public string? InterventionId { get; set; }
    [MaxLength(64)] public string? InterventionCode { get; set; }
    [MaxLength(512)] public string? InterventionName { get; set; }
    [MaxLength(64)] public string? ProfileId { get; set; }
    [MaxLength(32)] public string SelectionSource { get; set; } = "REFERRING_DOCTOR";
    [MaxLength(16)] public string SelectionMode { get; set; } = "SELECTABLE";
    [MaxLength(16)] public string Status { get; set; } = "ACTIVE";
    [MaxLength(64)] public string? EhealthServiceRequestId { get; set; }
    public int? PackageItemNo { get; set; }
    public bool IsCito { get; set; }
    [MaxLength(1024)] public string? Comment { get; set; }
    public int DisplayOrder { get; set; }

    [ForeignKey(nameof(OrderId))] public LabOrder? Order { get; set; }
    [ForeignKey(nameof(InterventionId))] public LabEhealthIntervention? Intervention { get; set; }
    [ForeignKey(nameof(ProfileId))] public LabTestProfile? Profile { get; set; }
}

[Table("lab_order_item_indicator")]
public class LabOrderItemIndicator : TenantEntity
{
    [MaxLength(64)] public string ItemId { get; set; } = "";
    [MaxLength(64)] public string TestId { get; set; } = "";
    [MaxLength(64)] public string TestCode { get; set; } = "";
    public bool IsRequired { get; set; }
    public bool IsSelected { get; set; } = true;
    public bool IsAutoAdded { get; set; }
    [MaxLength(32)] public string? SelectedBy { get; set; }
    public DateTime? SelectedOn { get; set; }
    [MaxLength(64)] public string? OrderTestId { get; set; }

    [ForeignKey(nameof(ItemId))] public LabOrderItem? Item { get; set; }
}

[Table("lab_routing_log")]
public class LabRoutingLog : TenantEntity
{
    [MaxLength(64)] public string OrderTestId { get; set; } = "";
    [MaxLength(64)] public string? OrderId { get; set; }
    [MaxLength(64)] public string? TestCode { get; set; }
    [MaxLength(16)] public string Event { get; set; } = "ROUTE";
    public string? CandidatesJson { get; set; }
    [MaxLength(64)] public string? FromAnalyzerId { get; set; }
    [MaxLength(64)] public string? AnalyzerId { get; set; }
    [MaxLength(64)] public string? Rule { get; set; }
    [MaxLength(16)] public string RoutedBy { get; set; } = "AUTO";
    [MaxLength(512)] public string? Reason { get; set; }
    [MaxLength(64)] public string? ActorId { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
}

[Table("lab_mis_event_log")]
public class LabMisEventLog : TenantEntity
{
    [MaxLength(64)] public string? OrderId { get; set; }
    [MaxLength(64)] public string? MisReferralId { get; set; }
    [MaxLength(64)] public string Event { get; set; } = "";
    public string? Payload { get; set; }
    [MaxLength(16)] public string Status { get; set; } = "QUEUED";
    public int Attempts { get; set; }
    [MaxLength(1024)] public string? LastError { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
    public DateTime? NextAttemptAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public int? HttpStatus { get; set; }
    [MaxLength(96)] public string? LockedBy { get; set; }
    public DateTime? LockedUntil { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

[Table("lab_service_package")]
public class LabServicePackage : TenantEntity
{
    [MaxLength(64)] public string Code { get; set; } = "";
    [MaxLength(256)] public string Name { get; set; } = "";
    [MaxLength(16)] public string Context { get; set; } = "ANY";
    [MaxLength(256)] public string? Purpose { get; set; }
    public bool IsCito { get; set; }
    public string ItemsJson { get; set; } = "[]";
    [MaxLength(32)] public string? SourceVersion { get; set; }
    public DateTime? SyncedOn { get; set; }
    public bool IsActive { get; set; } = true;
}
