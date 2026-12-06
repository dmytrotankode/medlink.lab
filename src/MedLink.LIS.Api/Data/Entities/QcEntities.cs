// Внутрішній контроль якості: матеріали, цільові значення, результати, lockout
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;

namespace MedLink.LIS.Api.Data.Entities;

[Table("lab_qc_material")]
public class LabQcMaterial : TenantEntity
{
    [MaxLength(64)] public string AnalyzerId { get; set; } = "";
    [MaxLength(256)] public string Name { get; set; } = "";
    /// <summary>LEVEL_1_LOW | LEVEL_2_NORMAL | LEVEL_3_HIGH</summary>
    [MaxLength(16)] public string Level { get; set; } = "LEVEL_2_NORMAL";
    [MaxLength(64)] public string LotNumber { get; set; } = "";
    [MaxLength(128)] public string? Manufacturer { get; set; }
    public DateTime ExpiryDate { get; set; }
    public DateTime? OpenedAt { get; set; }
    public int OpenStabilityDays { get; set; } = 30;
    public bool IsActive { get; set; } = true;
    /// <summary>Активний набір правил Вестгарда матеріалу (FR-QC-002, FR-QC-012, FR-QC-014), JSON-масив кодів; null — класичні 6 правил.</summary>
    public string? ActiveRulesJson { get; set; }
    /// <summary>Попередній лот того самого контролю (зміна лоту, FR-QC-016): період паралельних вимірювань.</summary>
    [MaxLength(64)] public string? PreviousMaterialId { get; set; }

    [ForeignKey(nameof(AnalyzerId))] public LabAnalyzer? Analyzer { get; set; }
    public List<LabQcTarget> Targets { get; set; } = new();

    [NotMapped]
    public List<string> ActiveRules
    {
        get => string.IsNullOrWhiteSpace(ActiveRulesJson) ? MedLink.LIS.Core.Clinical.WestgardRules.Default.ToList() : JsonSerializer.Deserialize<List<string>>(ActiveRulesJson) ?? new();
        set => ActiveRulesJson = value == null || value.Count == 0 ? null : JsonSerializer.Serialize(value);
    }

    /// <summary>FR-QC-007: попередження матеріалу на момент <paramref name="at"/> — прострочено або перевищено стабільність після відкриття.</summary>
    public List<string> WarningsAt(DateTime at)
    {
        var w = new List<string>();
        if (ExpiryDate != default && ExpiryDate < at) w.Add($"Термін придатності лоту {LotNumber} минув {ExpiryDate:dd.MM.yyyy}");
        if (OpenedAt.HasValue && OpenStabilityDays > 0 && OpenedAt.Value.AddDays(OpenStabilityDays) < at)
            w.Add($"Відкритий {OpenedAt.Value:dd.MM.yyyy} — перевищено стабільність після відкриття ({OpenStabilityDays} дн.)");
        return w;
    }

    /// <summary>Поточні попередження матеріалу (картка матеріалу).</summary>
    [NotMapped] public List<string> Warnings => WarningsAt(DateTime.UtcNow);
}

[Table("lab_qc_target")]
public class LabQcTarget : TenantEntity
{
    [MaxLength(64)] public string QcMaterialId { get; set; } = "";
    [MaxLength(64)] public string TestCode { get; set; } = "";
    public double TargetMean { get; set; }
    public double TargetSd { get; set; }
    [MaxLength(64)] public string? Unit { get; set; }
    /// <summary>Total allowable error, %</summary>
    public double? TeaPct { get; set; }
    /// <summary>Тимчасові цілі (від виробника) нового лоту — до «Прийняти як цілі» за власними вимірюваннями (FR-QC-016).</summary>
    public bool IsProvisional { get; set; }

    [ForeignKey(nameof(QcMaterialId))] public LabQcMaterial? Material { get; set; }
}

[Table("lab_qc_result")]
public class LabQcResult : TenantEntity
{
    [MaxLength(64)] public string QcMaterialId { get; set; } = "";
    [MaxLength(64)] public string AnalyzerId { get; set; } = "";
    [MaxLength(64)] public string TestCode { get; set; } = "";
    public double MeasuredValue { get; set; }
    public double TargetMean { get; set; }
    public double TargetSd { get; set; }
    public double ZScore { get; set; }
    public string ViolatedRulesJson { get; set; } = "[]";
    public bool IsWarning { get; set; }
    public bool IsRejection { get; set; }
    public bool LockoutEnforced { get; set; }
    [MaxLength(64)] public string? LockoutId { get; set; }
    [MaxLength(64)] public string? ResolvedById { get; set; }
    public DateTime? ResolvedAt { get; set; }
    [MaxLength(512)] public string? ResolutionAction { get; set; }
    public DateTime RunAt { get; set; } = DateTime.UtcNow;
    [MaxLength(64)] public string? OperatorId { get; set; }

    [ForeignKey(nameof(QcMaterialId))] public LabQcMaterial? Material { get; set; }

    [NotMapped]
    public List<string> ViolatedRules
    {
        get => JsonSerializer.Deserialize<List<string>>(ViolatedRulesJson) ?? new();
        set => ViolatedRulesJson = JsonSerializer.Serialize(value);
    }
}

/// <summary>E2: режим реакції на порушення правила-бракування ВКЯ.</summary>
public static class QcEnforcementModes
{
    /// <summary>Лише попередження: результати пари не автоверифікуються, ручна верифікація — без зняття.</summary>
    public const string Warn = "WARN";
    /// <summary>Блокування пари «аналізатор + тест» до зняття за протоколом.</summary>
    public const string Block = "BLOCK";
    public static readonly string[] All = { Warn, Block };
}

[Table("lab_analyzer_lockout")]
public class LabAnalyzerLockout : TenantEntity
{
    [MaxLength(64)] public string AnalyzerId { get; set; } = "";
    [MaxLength(64)] public string? TestCode { get; set; }
    [MaxLength(512)] public string Reason { get; set; } = "";
    [MaxLength(64)] public string? QcResultId { get; set; }
    /// <summary>E2: BLOCK — блокування (верифікація лише зі зняттям); WARN — попередження ВКЯ (без автоверифікації, ручна верифікація без зняття).</summary>
    [MaxLength(16)] public string Mode { get; set; } = QcEnforcementModes.Block;
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ResolvedAt { get; set; }
    [MaxLength(64)] public string? ResolvedById { get; set; }
    [MaxLength(512)] public string? Cause { get; set; }
    [MaxLength(512)] public string? Action { get; set; }
    [MaxLength(1024)] public string? Comment { get; set; }
    public string? ProtocolText { get; set; }
    /// <summary>FR-QC-004: повторні порушення під час активного lockout — [{ qcResultId, at, value, z, rules }].</summary>
    public string ViolationsJson { get; set; } = "[]";

    [ForeignKey(nameof(AnalyzerId))] public LabAnalyzer? Analyzer { get; set; }
    [NotMapped] public bool IsActive => ResolvedAt == null;
    [NotMapped]
    public List<LockoutViolation> Violations
    {
        get => JsonSerializer.Deserialize<List<LockoutViolation>>(string.IsNullOrWhiteSpace(ViolationsJson) ? "[]" : ViolationsJson, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? new();
        set => ViolationsJson = JsonSerializer.Serialize(value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
    }
}

public sealed class LockoutViolation
{
    public string QcResultId { get; set; } = "";
    public DateTime At { get; set; }
    public double Value { get; set; }
    public double Z { get; set; }
    public List<string> Rules { get; set; } = new();
}
