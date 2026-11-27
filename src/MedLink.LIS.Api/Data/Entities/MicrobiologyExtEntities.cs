// Мікробіологія — розширення (FR-MIC-009…013): зіставлення кодів WHONET і приладів, експертні правила EUCAST,
// довідник анатомічних локалізацій, профілі імпорту мікробіологічних приладів (VITEK, Phoenix, MALDI-TOF, BacT/ALERT).
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

/// <summary>[ЛІС] Зіставлення коду ЛІС із зовнішнім кодом: WHONET (scope = WHONET) або код приладу (scope = код профілю приладу).</summary>
[Table("lab_micro_code_map")]
public class LabMicroCodeMap : TenantEntity
{
    /// <summary>ORGANISM | ANTIBIOTIC | SPECIMEN | LOCUS</summary>
    [MaxLength(16)] public string Kind { get; set; } = "ORGANISM";
    /// <summary>WHONET або код профілю приладу.</summary>
    [MaxLength(32)] public string Scope { get; set; } = "WHONET";
    /// <summary>Код ЛІС: код організму/антибіотика, код біоматеріалу (або вільний локус посіву), код локалізації.</summary>
    [MaxLength(128)] public string LisCode { get; set; } = "";
    [MaxLength(64)] public string ExternalCode { get; set; } = "";
    /// <summary>Для антибіотиків WHONET — вміст диска (мкг) у назві колонки _ND&lt;доза&gt;.</summary>
    [MaxLength(16)] public string? DiskContent { get; set; }
    [MaxLength(256)] public string? Note { get; set; }
}

/// <summary>[ЛІС] Експертне правило EUCAST (Expert Rules, природна стійкість): умова → дія (FR-MIC-010).</summary>
[Table("lab_micro_expert_rule")]
public class LabMicroExpertRule : TenantEntity
{
    [MaxLength(32)] public string Code { get; set; } = "";
    [MaxLength(512)] public string Name { get; set; } = "";
    /// <summary>Версія правил (разом із breakpoints, FR-MIC-004).</summary>
    [MaxLength(32)] public string EucastVersion { get; set; } = "v14.0_2024";
    /// <summary>Організми: коди ЛІС через кому; порожньо — за групою.</summary>
    [MaxLength(512)] public string? OrganismCodes { get; set; }
    /// <summary>Група: STAPH_AUREUS | ENTEROBACTERALES | ENTEROCOCCUS | PSEUDOMONAS | ACINETOBACTER | GRAM_POSITIVE | GRAM_NEGATIVE | ANY.</summary>
    [MaxLength(32)] public string? OrganismGroup { get; set; }
    /// <summary>Умова: антибіотик (код ЛІС) з категорією ConditionInterpretation; або фенотип (MRSA, ESBL…); порожньо — безумовно (природна стійкість).</summary>
    [MaxLength(64)] public string? ConditionAntibioticCode { get; set; }
    [MaxLength(4)] public string? ConditionInterpretation { get; set; }
    [MaxLength(16)] public string? ConditionPhenotype { get; set; }
    /// <summary>SET_R | SET_CATEGORY | ADD_COMMENT | HIDE</summary>
    [MaxLength(16)] public string Action { get; set; } = "SET_R";
    /// <summary>Антибіотики, до яких застосовується дія: коди ЛІС через кому.</summary>
    [MaxLength(1024)] public string TargetAntibioticCodes { get; set; } = "";
    /// <summary>Нова категорія для SET_CATEGORY (S | I | R).</summary>
    [MaxLength(4)] public string? TargetCategory { get; set; }
    /// <summary>Коментар правила (на бланк).</summary>
    [MaxLength(1024)] public string? Comment { get; set; }
    /// <summary>Виводити результат для неперевіреного антибіотика (INFERRED) — для SET_R природної стійкості.</summary>
    public bool InferUntested { get; set; }
    public int Priority { get; set; } = 100;
    public bool IsActive { get; set; } = true;
}

/// <summary>[ЛІС] Анатомічна локалізація інфекції (FR-MIC-011).</summary>
[Table("lab_micro_infection_locus")]
public class LabMicroInfectionLocus : TenantEntity
{
    [MaxLength(32)] public string Code { get; set; } = "";
    [MaxLength(256)] public string Name { get; set; } = "";
    public bool IsActive { get; set; } = true;
}

/// <summary>
/// [ЛІС] Профіль імпорту мікробіологічного приладу (FR-MIC-013): формат файлу експорту (CSV з роздільником / ASTM),
/// мапа колонок і вид даних — ідентифікація, антибіотикограма (МІК + інтерпретація), сигнал гемокультури.
/// </summary>
[Table("lab_micro_instrument_profile")]
public class LabMicroInstrumentProfile : TenantEntity
{
    [MaxLength(32)] public string Code { get; set; } = "";
    [MaxLength(256)] public string Name { get; set; } = "";
    /// <summary>VITEK2 | VITEK_MS | PHOENIX | MALDI_BIOTYPER | BACTALERT | GENERIC</summary>
    [MaxLength(16)] public string Vendor { get; set; } = "GENERIC";
    /// <summary>AST (ідентифікація + МІК) | ID (лише ідентифікація) | BLOOD_CULTURE (позитивний флакон)</summary>
    [MaxLength(16)] public string DataKind { get; set; } = "AST";
    /// <summary>CSV | ASTM</summary>
    [MaxLength(8)] public string Format { get; set; } = "CSV";
    [MaxLength(4)] public string Delimiter { get; set; } = ";";
    /// <summary>Мапа «поле → назва колонки CSV» (JSON): barcode, isolate, organism, antibiotic, mic, interpretation, positive, ttpHours, score.
    /// Для ASTM — коди тесту R-запису: organismTest (напр. «ORG»), МІК — «MIC_&lt;код&gt;».</summary>
    public string ColumnsJson { get; set; } = "{}";
    /// <summary>Мінімальний бал ідентифікації MALDI (напр. 2.0) — нижче ізолят не створюється.</summary>
    public double? MinScore { get; set; }
    public bool IsActive { get; set; } = true;
}
