using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

public static class LabDepartments
{
    public const string Pathology = "PATHOLOGY";
}

public static class PathKinds
{
    public const string Operative = "OPERATIVE", Biopsy = "BIOPSY", Cito = "CITO", Consult = "CONSULT", Cyto = "CYTO";
    public static readonly string[] All = { Operative, Biopsy, Cito, Consult, Cyto };
    public static string Label(string? k) => k switch
    {
        Operative => "Операційний матеріал", Biopsy => "Біопсія діагностична", Cito => "Термінова інтраопераційна (CITO)", Consult => "Консультація готових препаратів", Cyto => "Цитологічне дослідження", _ => k ?? "—"
    };
}

public static class PathStages
{
    public const string Received = "RCV", Gross = "GROSS", Decalcification = "DECALC", Processing = "PROC", Embedding = "EMB", Sectioning = "SECT", Staining = "STAIN", Microscopy = "MICRO", Signed = "SIGNED";
    public const string Coverslip = "COVER";
    public static readonly string[] All = { Received, Gross, Decalcification, Processing, Embedding, Sectioning, Staining, Microscopy, Signed };
    public static readonly string[] Lab = { Decalcification, Processing, Embedding, Sectioning, Staining };
    public static string Label(string? s) => s switch
    {
        Received => "Прийнято", Gross => "Вирізка", Decalcification => "Декальцинація", Coverslip => "Покриття скла", Processing => "Проводка", Embedding => "Заливка", Sectioning => "Мікротомія", Staining => "Фарбування",
        Microscopy => "Мікроскопія й опис", Signed => "Підписано", _ => s ?? "—"
    };
    public static string LabelFor(string? kind, string? s) => kind == PathKinds.Cyto
        ? s switch { Received => "Прийом і приготування", Gross => "Приготування препаратів", Microscopy => "Скринінг і висновок", _ => Label(s) }
        : Label(s);
    public static string? Next(string stage) { var i = Array.IndexOf(All, stage); return i >= 0 && i < All.Length - 1 ? All[i + 1] : null; }
}

public sealed class PathPrices
{
    public static readonly (string Code, string Name, decimal Default)[] Defaults =
    {
        ("FIRST_BLOCK", "Вирізка: перший блок", 420m), ("NEXT_BLOCK", "Вирізка: кожен наступний блок", 140m), ("IHC", "ІГХ-маркер (типова ціна)", 650m),
        ("CONSULT_SLIDE", "Консультація готових препаратів: за скельце", 210m), ("CITO", "Надбавка за термінове (CITO)", 900m),
        ("CYTO_SLIDE", "Цитологія: скельце (типова ціна)", 160m), ("IHC_EXTRA_DAYS", "ІГХ: додаткові робочі дні до терміну", 3m)
    };

    private readonly Dictionary<string, decimal> _values;
    private PathPrices(Dictionary<string, decimal> values) => _values = values;

    private decimal Get(string code) => _values.TryGetValue(code, out var v) ? v : Defaults.First(d => d.Code == code).Default;
    public decimal FirstBlock => Get("FIRST_BLOCK");
    public decimal NextBlock => Get("NEXT_BLOCK");
    public decimal Ihc => Get("IHC");
    public decimal ConsultSlide => Get("CONSULT_SLIDE");
    public decimal Cito => Get("CITO");
    public decimal CytoSlide => Get("CYTO_SLIDE");
    public int IhcExtraWorkdays => (int)Get("IHC_EXTRA_DAYS");

    public static PathPrices From(IEnumerable<LabPathPrice> rows) =>
        new(rows.Where(r => r.IsActive && r.RecordState != RecordStates.Deleted).GroupBy(r => r.Code).ToDictionary(g => g.Key, g => g.First().Amount));
}

public static class PathIntake
{
    public const string Incoming = "INCOMING", Accepted = "ACCEPTED", Rejected = "REJECTED";
}

public static class PathReportKinds
{
    public const string Main = "MAIN", Preliminary = "PRELIMINARY", Addendum = "ADDENDUM", Cito = "CITO";
}

public static class PathTracks
{
    public const string Standard = "STANDARD", Decalc = "DECALC";
    public static readonly string[] All = { Standard, Decalc };
    public static string Label(string? t) => t == Decalc ? "Декальцинація → проводка" : "Проводка";
}

public static class PathRemainder
{
    public const string None = "NONE", Kept = "KEPT", Discarded = "DISCARDED";
    public static readonly string[] All = { None, Kept, Discarded };
}

public static class PathUk
{
    public static string Addendum(string? code) => (code ?? "").ToUpperInvariant() switch
    {
        "IHC" => "результат ІГХ", "MOLECULAR" => "молекулярне дослідження", "REVIEW" => "повторний перегляд", "CORRECTION" => "виправлення", "CONSULT" => "висновок консультанта", var c => c == "" ? "—" : c
    };
    public static string Assessment(string? code) => (code ?? "").ToUpperInvariant() switch { "NORMAL" => "норма", "SUSPECT" => "підозра", var c => c == "" ? "—" : c };
    public static readonly string[] NoticeMethods = { "PHONE", "INTERCOM", "IN_PERSON" };
    public static string StageList => "декальцинація, проводка, заливка, мікротомія, фарбування";
}

public static class PathDeviceKinds
{
    public static readonly string[] All = { "PROCESSOR", "EMBEDDER", "MICROTOME", "STAINER", "OTHER" };
    public static string Label(string? k) => k switch { "PROCESSOR" => "гістопроцесор", "EMBEDDER" => "станція заливки", "MICROTOME" => "мікротом", "STAINER" => "автомат фарбування", "OTHER" => "інший", _ => k ?? "—" };
}

public static class PathDoubleSign
{
    public const string FirstMalignant = "FIRST_MALIGNANT";
    public const string Consult = "CONSULT";
    public static readonly string[] All = { FirstMalignant, Consult };
    public static string Label(string? code) => code switch { FirstMalignant => "перша злоякісна знахідка", Consult => "консультація препаратів", _ => code ?? "—" };

    public static string? Normalize(string? value)
    {
        var parts = (value ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim().ToUpperInvariant()).Distinct().ToList();
        var bad = parts.FirstOrDefault(p => !All.Contains(p));
        if (bad != null) throw MedLink.LIS.Api.Infrastructure.ValidationException.Field("pathDoubleSignTypes", $"Невідомий тип подвійного підпису «{bad}». Допустимі: {string.Join(", ", All)}");
        return parts.Count == 0 ? null : string.Join(",", parts);
    }

    public static HashSet<string> Parse(string? value) => (value ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim().ToUpperInvariant()).ToHashSet();
}

public static class CytoItemKinds
{
    public const string Material = "MATERIAL", Adequacy = "ADEQUACY", Category = "CATEGORY";
    public static readonly string[] All = { Material, Adequacy, Category };
}

public sealed class PathCytology
{
    public sealed record CategoryDef(string Code, string Name, bool High, bool Normal, string[] Materials);

    public static readonly (string Code, string Name)[] DefaultMaterials =
    {
        ("GYN", "Гінекологічний мазок"), ("LIQUID", "Рідинна цитологія"), ("ASPIRATE", "Пунктат / аспірат"),
        ("DISCHARGE", "Виділення і змиви"), ("SEROUS", "Серозна рідина")
    };
    public static readonly (string Code, string Name)[] DefaultAdequacy =
    {
        ("SATISFACTORY", "Задовільний для оцінки"), ("LIMITED", "Обмежено придатний"), ("UNSATISFACTORY", "Непридатний для оцінки")
    };
    public static readonly CategoryDef[] DefaultCategories =
    {
        new("NILM", "Без інтраепітеліальних уражень і злоякісності", false, true, new[] { "GYN" }),
        new("ASC-US", "Атипові клітини плоского епітелію невизначеного значення", false, false, new[] { "GYN" }),
        new("LSIL", "Плоскоклітинне інтраепітеліальне ураження низького ступеня", false, false, new[] { "GYN" }),
        new("ASC-H", "Атипові клітини, не виключено ураження високого ступеня", true, false, new[] { "GYN" }),
        new("HSIL", "Плоскоклітинне інтраепітеліальне ураження високого ступеня", true, false, new[] { "GYN" }),
        new("AGC", "Атипові залозисті клітини", true, false, new[] { "GYN" }),
        new("BENIGN", "Доброякісні зміни", false, true, new[] { "ASPIRATE", "DISCHARGE", "SEROUS" }),
        new("ATYPICAL", "Атипові клітини", false, false, new[] { "ASPIRATE", "DISCHARGE", "SEROUS" }),
        new("SUSPICIOUS", "Підозра на злоякісність", true, false, new[] { "ASPIRATE", "DISCHARGE", "SEROUS" }),
        new("MALIGNANT", "Злоякісні клітини", true, false, Array.Empty<string>())
    };
    public static readonly string[] Assessments = { "NORMAL", "SUSPECT" };

    private readonly CategoryDef[] _categories;

    private PathCytology((string Code, string Name)[] materials, (string Code, string Name)[] adequacy, CategoryDef[] categories)
    {
        Materials = materials; Adequacy = adequacy; _categories = categories;
    }

    public static PathCytology Default { get; } = new(DefaultMaterials, DefaultAdequacy, DefaultCategories);

    public (string Code, string Name)[] Materials { get; }
    public (string Code, string Name)[] Adequacy { get; }
    public (string Code, string Name, bool High)[] Categories => _categories.Select(c => (c.Code, c.Name, c.High)).ToArray();

    public string? MaterialName(string? code) => code == null ? null : Materials.FirstOrDefault(m => m.Code == code).Name;

    public bool CategoryAllowed(string? material, string? category)
    {
        if (category == null) return true;
        var def = _categories.FirstOrDefault(c => c.Code == category);
        if (def == null) return false;
        if (string.IsNullOrEmpty(material) || material == "LIQUID") return true;
        return def.Materials.Length == 0 || def.Materials.Contains(material);
    }
    public bool IsHigh(string? c) => _categories.Any(x => x.High && x.Code == c);
    public bool IsNormal(string? c) => _categories.Any(x => x.Normal && x.Code == c);

    public static PathCytology From(IEnumerable<LabPathCytoItem> rows)
    {
        var list = rows.Where(r => r.IsActive && r.RecordState != RecordStates.Deleted).OrderBy(r => r.SortOrder).ThenBy(r => r.Code).ToList();
        var mats = list.Where(r => r.Kind == CytoItemKinds.Material).Select(r => (r.Code, r.Name)).ToArray();
        var adq = list.Where(r => r.Kind == CytoItemKinds.Adequacy).Select(r => (r.Code, r.Name)).ToArray();
        var cats = list.Where(r => r.Kind == CytoItemKinds.Category).Select(r => new CategoryDef(r.Code, r.Name, r.IsHigh, r.IsNormal, (r.Materials ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))).ToArray();
        return new PathCytology(mats.Length > 0 ? mats : DefaultMaterials, adq.Length > 0 ? adq : DefaultAdequacy, cats.Length > 0 ? cats : DefaultCategories);
    }
}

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
    /// <summary>Лот складу (lab_reagent_lot), з якого списано антитіло/реагент на скельце (FR-PAT-027).</summary>
    [MaxLength(64)] public string? ReagentLotId { get; set; }
    /// <summary>Строк придатності списаного лота на момент списання.</summary>
    public DateTime? ReagentExpiry { get; set; }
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
    /// <summary>Файл зображення скельця, збережений у ЛІС (lab_order_attachment, kind=WSI_IMAGE) (FR-PAT-028).</summary>
    [MaxLength(64)] public string? WsiImageId { get; set; }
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

public static class PathArchiveTaskStatuses
{
    public const string Open = "OPEN", Done = "DONE";
}

/// <summary>Задача завідувачу архіву: виданий блок не повернуто у строк (FR-PAT-072). Одна задача на видачу.</summary>
[Table("lab_path_archive_task")]
public class LabPathArchiveTask : TenantEntity
{
    [MaxLength(64)] public string IssueId { get; set; } = "";
    [MaxLength(64)] public string BlockId { get; set; } = "";
    [MaxLength(64)] public string OrderId { get; set; } = "";
    [MaxLength(32)] public string Kind { get; set; } = "OVERDUE_RETURN";
    [MaxLength(16)] public string AssigneeRole { get; set; } = "HEAD";
    [MaxLength(512)] public string Text { get; set; } = "";
    public DateTime? DueBack { get; set; }
    [MaxLength(16)] public string Status { get; set; } = PathArchiveTaskStatuses.Open;
    public DateTime? ClosedAt { get; set; }
    [MaxLength(64)] public string? ClosedById { get; set; }
    [MaxLength(512)] public string? CloseNote { get; set; }
}

[Table("lab_path_price")]
public class LabPathPrice : TenantEntity
{
    [MaxLength(32)] public string Code { get; set; } = "";
    [MaxLength(128)] public string Name { get; set; } = "";
    public decimal Amount { get; set; }
    public bool IsActive { get; set; } = true;
}
