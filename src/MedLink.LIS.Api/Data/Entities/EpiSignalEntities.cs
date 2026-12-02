// Епідмоніторинг: правила кластерів резистентних ізолятів і сигнали за відділеннями.
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

/// <summary>[ЛІС] Правило кластера: не менше MinIsolates пацієнтів з фенотипом у відділенні за WindowDays днів.</summary>
[Table("lab_epi_signal_rule")]
public class LabEpiSignalRule : TenantEntity
{
    /// <summary>MRSA | ESBL | CRE | VRE | CR_NF</summary>
    [MaxLength(16)] public string Phenotype { get; set; } = "";
    public int MinIsolates { get; set; } = 3;
    public int WindowDays { get; set; } = 14;
    public bool IsActive { get; set; } = true;
}

/// <summary>[ЛІС] Сигнал кластера резистентних ізолятів.</summary>
[Table("lab_epi_signal")]
public class LabEpiSignal : TenantEntity
{
    [MaxLength(16)] public string Phenotype { get; set; } = "";
    [MaxLength(64)] public string OrganismCode { get; set; } = "";
    [MaxLength(256)] public string? OrganismName { get; set; }
    [MaxLength(256)] public string Ward { get; set; } = "";
    public DateTime WindowStart { get; set; }
    public DateTime WindowEnd { get; set; }
    public int IsolateCount { get; set; }
    public int MinIsolates { get; set; }
    public int WindowDays { get; set; }
    /// <summary>Ідентифікатори ізолятів (lab_isolate) через кому.</summary>
    public string IsolateIds { get; set; } = "";
    /// <summary>NEW | REVIEWED | CLOSED</summary>
    [MaxLength(16)] public string Status { get; set; } = EpiSignalStatuses.New;
    public DateTime DetectedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewedAt { get; set; }
    [MaxLength(64)] public string? ReviewedById { get; set; }
    public DateTime? ClosedAt { get; set; }
    [MaxLength(64)] public string? ClosedById { get; set; }
    [MaxLength(1024)] public string? Note { get; set; }
    public int NotifiedCount { get; set; }

    [NotMapped] public List<string> IsolateIdList => IsolateIds.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
}

public static class EpiSignalStatuses
{
    public const string New = "NEW", Reviewed = "REVIEWED", Closed = "CLOSED";
    public static readonly string[] All = { New, Reviewed, Closed };
    public static string Label(string s) => s switch { New => "Новий", Reviewed => "Розглянуто", Closed => "Закрито", _ => s };
}

public static class EpiPhenotypes
{
    public static readonly string[] All = { "MRSA", "ESBL", "CRE", "VRE", "CR_NF" };
    public static string Label(string s) => s switch
    {
        "MRSA" => "MRSA", "ESBL" => "ESBL", "CRE" => "CRE (карбапенемази)", "VRE" => "VRE", "CR_NF" => "CRAB / CRPA", _ => s
    };
}
