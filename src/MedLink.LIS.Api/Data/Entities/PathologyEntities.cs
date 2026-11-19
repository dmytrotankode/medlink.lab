using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

[Table("lab_path_referral")]
public class LabPathReferral : TenantEntity
{
    [MaxLength(64)] public string OrderId { get; set; } = "";
    public string? Form014Json { get; set; }
    [MaxLength(16)] public string BiopsyKind { get; set; } = "PRIMARY";
    [MaxLength(64)] public string? PrimaryCaseNo { get; set; }
    public string? ClinicalData { get; set; }
    [MaxLength(256)] public string? ClinicalDxIcd10 { get; set; }
    [MaxLength(256)] public string? ReferringDoctor { get; set; }
    [MaxLength(256)] public string? ReferringDepartment { get; set; }
    [MaxLength(64)] public string? MedicalCardNo { get; set; }
    [MaxLength(1024)] public string? OperationText { get; set; }
    [MaxLength(1024)] public string? MarkingText { get; set; }
    [MaxLength(256)] public string? ExternalInstitution { get; set; }
    [MaxLength(64)] public string? ExternalNumber { get; set; }
    public DateTime? ExternalDate { get; set; }
    public int ExternalSlides { get; set; }
    public int ExternalBlocks { get; set; }
    [MaxLength(128)] public string? TemplateName { get; set; }
    [MaxLength(16)] public string IntakeStatus { get; set; } = "INCOMING";
    [MaxLength(16)] public string Stage { get; set; } = "RCV";
    public DateTime? AcceptedAt { get; set; }
    [MaxLength(64)] public string? AcceptedById { get; set; }
    [MaxLength(256)] public string? RejectReason { get; set; }
    [MaxLength(1024)] public string? RejectComment { get; set; }
    public string? Macro { get; set; }
    public DateTime? GrossFinishedAt { get; set; }
    [MaxLength(64)] public string? GrossById { get; set; }
    [MaxLength(64)] public string? PathologistId { get; set; }
    [MaxLength(256)] public string? PathologistName { get; set; }
    [MaxLength(64)] public string? AssistantId { get; set; }
    [MaxLength(256)] public string? AssistantName { get; set; }
    public decimal Price { get; set; }
    public DateTime? CitoNotifiedAt { get; set; }
    public int? CycleDay { get; set; }
    public DateTime? LastMenstrualDate { get; set; }
    [MaxLength(16)] public string? MenopauseState { get; set; }
    [MaxLength(256)] public string? ResultEmail { get; set; }
    [MaxLength(16)] public string? CytoMaterial { get; set; }
    public DateTime? PreparedAt { get; set; }
    [MaxLength(16)] public string? ScreenAssessment { get; set; }
    [MaxLength(512)] public string? ScreenNote { get; set; }
    [MaxLength(64)] public string? ScreenerId { get; set; }
    [MaxLength(256)] public string? ScreenerName { get; set; }
    public DateTime? ScreenedAt { get; set; }
    [MaxLength(32)] public string? DoubleSignReason { get; set; }
    [MaxLength(16)] public string? CitoDiscrepancy { get; set; }
    [MaxLength(512)] public string? CitoDiscrepancyNote { get; set; }

    [ForeignKey(nameof(OrderId))] public LabOrder? Order { get; set; }
    [ForeignKey(nameof(PathologistId))] public OrgEmployee? Pathologist { get; set; }
    [ForeignKey(nameof(AssistantId))] public OrgEmployee? Assistant { get; set; }
}

[Table("lab_path_object")]
public class LabPathObject : TenantEntity
{
    [MaxLength(64)] public string OrderId { get; set; } = "";
    [MaxLength(4)] public string Letter { get; set; } = "A";
    [MaxLength(32)] public string Mark { get; set; } = "";
    [MaxLength(512)] public string? Description { get; set; }
    [MaxLength(256)] public string? Localization { get; set; }
    public int Fragments { get; set; }
    [MaxLength(64)] public string? Fixative { get; set; }
    public DateTime? TakenAt { get; set; }
    public DateTime? FixationStartAt { get; set; }
    [MaxLength(32)] public string Barcode { get; set; } = "";
    public bool IsLabeled { get; set; } = true;
    public bool IsExternal { get; set; }
    public bool Accepted { get; set; }
    [MaxLength(256)] public string? RejectReason { get; set; }
    public int DisplayOrder { get; set; }
    [MaxLength(16)] public string RemainderState { get; set; } = "NONE";
    [MaxLength(256)] public string? RemainderNote { get; set; }

    public List<LabPathBlock> Blocks { get; set; } = new();
}

[Table("lab_path_block")]
public class LabPathBlock : TenantEntity
{
    [MaxLength(64)] public string ObjectId { get; set; } = "";
    [MaxLength(64)] public string OrderId { get; set; } = "";
    [MaxLength(16)] public string Code { get; set; } = "";
    public int Pieces { get; set; } = 1;
    public bool IsExternal { get; set; }
    [MaxLength(32)] public string Barcode { get; set; } = "";
    [MaxLength(128)] public string? StorageLocation { get; set; }
    [MaxLength(64)] public string? RoomId { get; set; }
    [MaxLength(16)] public string Status { get; set; } = "IN_WORK";
    [MaxLength(16)] public string? Stage { get; set; }
    [MaxLength(16)] public string Track { get; set; } = "STANDARD";

    [ForeignKey(nameof(RoomId))] public LabPathStorageRoom? Room { get; set; }
    public List<LabPathSlide> Slides { get; set; } = new();
}

[Table("lab_path_slide")]
public class LabPathSlide : TenantEntity
{
    [MaxLength(64)] public string BlockId { get; set; } = "";
    [MaxLength(64)] public string OrderId { get; set; } = "";
    [MaxLength(24)] public string Code { get; set; } = "";
    [MaxLength(128)] public string StainMethod { get; set; } = "Гематоксилін-еозин (Г-Е)";
    public bool IsIhc { get; set; }
    [MaxLength(32)] public string? Marker { get; set; }
    [MaxLength(64)] public string? AntibodyLot { get; set; }
    public bool IsExternal { get; set; }
    [MaxLength(16)] public string Status { get; set; } = "IN_WORK";
    [MaxLength(32)] public string Barcode { get; set; } = "";
    [MaxLength(512)] public string? WsiUrl { get; set; }
    [MaxLength(16)] public string? WsiFormat { get; set; }
    [MaxLength(128)] public string? WsiScanner { get; set; }
    public int? WsiMagnification { get; set; }
    public DateTime? WsiScannedAt { get; set; }
    public DateTime? WsiAttachedAt { get; set; }
    [MaxLength(64)] public string? WsiAttachedById { get; set; }
    [MaxLength(256)] public string? WsiNote { get; set; }
    [MaxLength(8)] public string? ControlResult { get; set; }
    public DateTime? ControlAt { get; set; }
    [MaxLength(8)] public string? OrderedFrom { get; set; }
    public DateTime? CoveredAt { get; set; }
    public DateTime? DisposedAt { get; set; }
    [MaxLength(256)] public string? DisposeReason { get; set; }
    [MaxLength(64)] public string? ReplacesSlideId { get; set; }
}

[Table("lab_path_stage_log")]
public class LabPathStageLog : TenantEntity
{
    [MaxLength(64)] public string OrderId { get; set; } = "";
    [MaxLength(64)] public string? BlockId { get; set; }
    [MaxLength(64)] public string? SlideId { get; set; }
    [MaxLength(16)] public string Stage { get; set; } = "";
    [MaxLength(64)] public string? PerformedBy { get; set; }
    [MaxLength(256)] public string? PerformedByName { get; set; }
    public DateTime PerformedAt { get; set; } = DateTime.UtcNow;
    [MaxLength(128)] public string? Device { get; set; }
    [MaxLength(512)] public string? Comment { get; set; }
}

[Table("lab_path_report")]
public class LabPathReport : TenantEntity
{
    [MaxLength(64)] public string OrderId { get; set; } = "";
    public int Version { get; set; } = 1;
    [MaxLength(16)] public string Kind { get; set; } = "MAIN";
    [MaxLength(16)] public string? AddendumType { get; set; }
    public string? Macro { get; set; }
    public string? Micro { get; set; }
    public string? ConclusionText { get; set; }
    [MaxLength(16)] public string? Icd10 { get; set; }
    [MaxLength(16)] public string? IcdoTopo { get; set; }
    [MaxLength(16)] public string? IcdoMorph { get; set; }
    [MaxLength(8)] public string? Grade { get; set; }
    [MaxLength(16)] public string? Pt { get; set; }
    [MaxLength(16)] public string? Pn { get; set; }
    public int? LnTotal { get; set; }
    public int? LnPositive { get; set; }
    [MaxLength(64)] public string? Margin { get; set; }
    public bool? Lvi { get; set; }
    public bool? Pni { get; set; }
    public bool ChangesDiagnosis { get; set; }
    [MaxLength(1024)] public string? Reason { get; set; }
    [MaxLength(16)] public string? Adequacy { get; set; }
    [MaxLength(16)] public string? CytoCategory { get; set; }
    [MaxLength(1024)] public string? Recommendation { get; set; }
    [MaxLength(256)] public string? ConsultantName { get; set; }
    public bool IsPreliminarySent { get; set; }
    [MaxLength(64)] public string? SignedBy { get; set; }
    [MaxLength(256)] public string? SignedByName { get; set; }
    public DateTime? SignedAt { get; set; }
    [MaxLength(128)] public string? SignatureRef { get; set; }
    [MaxLength(64)] public string? FirstSignedBy { get; set; }
    [MaxLength(256)] public string? FirstSignedByName { get; set; }
    public DateTime? FirstSignedAt { get; set; }
    [MaxLength(128)] public string? FirstSignatureRef { get; set; }

    public List<LabPathIhcResult> Ihc { get; set; } = new();
}

[Table("lab_path_ihc_result")]
public class LabPathIhcResult : TenantEntity
{
    [MaxLength(64)] public string ReportId { get; set; } = "";
    [MaxLength(64)] public string? SlideId { get; set; }
    [MaxLength(32)] public string Marker { get; set; } = "";
    [MaxLength(256)] public string? ResultText { get; set; }
    [MaxLength(32)] public string? Score { get; set; }
    [MaxLength(16)] public string? Unit { get; set; }
}

[Table("lab_path_cito_notice")]
public class LabPathCitoNotice : TenantEntity
{
    [MaxLength(64)] public string OrderId { get; set; } = "";
    public string Text { get; set; } = "";
    [MaxLength(256)] public string NotifiedPerson { get; set; } = "";
    [MaxLength(32)] public string Method { get; set; } = "PHONE";
    public bool ReadBack { get; set; }
    public int MinutesFromReceipt { get; set; }
    [MaxLength(64)] public string? NotifiedById { get; set; }
}

[Table("lab_path_issue")]
public class LabPathIssue : TenantEntity
{
    [MaxLength(64)] public string BlockId { get; set; } = "";
    [MaxLength(64)] public string OrderId { get; set; } = "";
    [MaxLength(256)] public string Recipient { get; set; } = "";
    [MaxLength(128)] public string? Document { get; set; }
    [MaxLength(128)] public string Purpose { get; set; } = "";
    public DateTime IssuedAt { get; set; } = DateTime.UtcNow;
    public DateTime? DueBack { get; set; }
    public DateTime? ReturnedAt { get; set; }
    [MaxLength(64)] public string? IssuedById { get; set; }
    [MaxLength(16)] public string Scope { get; set; } = "EXTERNAL";
    [MaxLength(256)] public string? RecipientUnit { get; set; }
}

[Table("lab_path_dispatch")]
public class LabPathDispatch : TenantEntity
{
    [MaxLength(64)] public string OrderId { get; set; } = "";
    [MaxLength(64)] public string ReportId { get; set; } = "";
    [MaxLength(16)] public string Channel { get; set; } = "EMAIL";
    [MaxLength(256)] public string Address { get; set; } = "";
    [MaxLength(16)] public string Status { get; set; } = "QUEUED";
    [MaxLength(512)] public string? Error { get; set; }
    [MaxLength(64)] public string? RequestedById { get; set; }
}

[Table("lab_path_sendout")]
public class LabPathSendOut : TenantEntity
{
    [MaxLength(64)] public string OrderId { get; set; } = "";
    [MaxLength(64)] public string BlockId { get; set; } = "";
    [MaxLength(64)] public string PerformerId { get; set; } = "";
    [MaxLength(256)] public string Purpose { get; set; } = "";
    [MaxLength(16)] public string Status { get; set; } = "SENT";
    public DateTime SentAt { get; set; } = DateTime.UtcNow;
    [MaxLength(64)] public string? SentById { get; set; }
    public DateTime? DueAt { get; set; }
    [MaxLength(64)] public string? ExternalNumber { get; set; }
    public DateTime? ReturnedAt { get; set; }
    public string? ResultText { get; set; }
    public int? AddendumVersion { get; set; }
    [MaxLength(512)] public string? Note { get; set; }

    [ForeignKey(nameof(PerformerId))] public LabPerformer? Performer { get; set; }
}

[Table("lab_path_device")]
public class LabPathDevice : TenantEntity
{
    [MaxLength(32)] public string Code { get; set; } = "";
    [MaxLength(128)] public string Name { get; set; } = "";
    [MaxLength(16)] public string Kind { get; set; } = "OTHER";
    public bool IsActive { get; set; } = true;
}

[Table("lab_path_storage_room")]
public class LabPathStorageRoom : TenantEntity
{
    [MaxLength(32)] public string Code { get; set; } = "";
    [MaxLength(128)] public string Name { get; set; } = "";
    public bool IsActive { get; set; } = true;
}

[Table("lab_path_template")]
public class LabPathTemplate : TenantEntity
{
    [MaxLength(128)] public string Name { get; set; } = "";
    public string? Macro { get; set; }
    public string? Micro { get; set; }
    public bool IsActive { get; set; } = true;
}

[Table("dct_icdo")]
public class LabIcdo : TenantEntity
{
    [MaxLength(8)] public string Axis { get; set; } = "MORPH";
    [MaxLength(16)] public string Code { get; set; } = "";
    [MaxLength(256)] public string Name { get; set; } = "";
    [MaxLength(16)] public string Version { get; set; } = "ICD-O-3.2";
}

[Table("lab_stain_method")]
public class LabStainMethod : TenantEntity
{
    [MaxLength(32)] public string Code { get; set; } = "";
    [MaxLength(128)] public string Name { get; set; } = "";
    public bool IsIhc { get; set; }
    public decimal Price { get; set; }
    public bool IsActive { get; set; } = true;
}

[Table("lab_ihc_reflex_rule")]
public class LabIhcReflexRule : TenantEntity
{
    [MaxLength(8)] public string TopoFrom { get; set; } = "";
    [MaxLength(8)] public string TopoTo { get; set; } = "";
    [MaxLength(128)] public string MorphCodes { get; set; } = "";
    [MaxLength(256)] public string Panel { get; set; } = "";
    [MaxLength(512)] public string? Why { get; set; }
    public bool IsActive { get; set; } = true;
}

[Table("lab_path_material_type")]
public class LabPathMaterialType : TenantEntity
{
    [MaxLength(16)] public string Code { get; set; } = "";
    [MaxLength(128)] public string Name { get; set; } = "";
    public int SlaDays { get; set; }
    [MaxLength(32)] public string? ServiceGroup { get; set; }
    public decimal BasePrice { get; set; }
    public bool IsActive { get; set; } = true;
}

[Table("lab_fixative")]
public class LabFixative : TenantEntity
{
    [MaxLength(64)] public string Name { get; set; } = "";
    public int MinHours { get; set; }
    public int MaxHours { get; set; }
    public bool IsActive { get; set; } = true;
}

[Table("lab_path_reject_reason")]
public class LabPathRejectReason : TenantEntity
{
    [MaxLength(32)] public string Code { get; set; } = "";
    [MaxLength(256)] public string Name { get; set; } = "";
    public bool IsActive { get; set; } = true;
}

[Table("lab_path_cyto_item")]
public class LabPathCytoItem : TenantEntity
{
    [MaxLength(16)] public string Kind { get; set; } = "CATEGORY";
    [MaxLength(32)] public string Code { get; set; } = "";
    [MaxLength(256)] public string Name { get; set; } = "";
    public bool IsHigh { get; set; }
    public bool IsNormal { get; set; }
    [MaxLength(256)] public string? Materials { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

[Table("lab_path_price")]
public class LabPathPrice : TenantEntity
{
    [MaxLength(32)] public string Code { get; set; } = "";
    [MaxLength(128)] public string Name { get; set; } = "";
    public decimal Amount { get; set; }
    public bool IsActive { get; set; } = true;
}
