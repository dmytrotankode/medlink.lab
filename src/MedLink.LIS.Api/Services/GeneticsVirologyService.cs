// Генетика та вірусологія (FR-TL-033): типовий каталог підрозділів, показників і ПЛР-панелей, розрахунок вірусного навантаження
// (МО/мл, log10), інтерпретація якісних результатів і згода на генетичні дослідження. Опирається на модуль «ПЛР та ІФА» (plate-assays).
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class ViralInterpretRequest
{
    public string? TestCode { get; set; }
    /// <summary>Значення кількісної мішені в одиницях приладу (копії/мл); null — мішень не виявлена.</summary>
    public double? Quantity { get; set; }
    /// <summary>Коефіцієнт переведення копій у МО (з інструкції набору); типово 1.</summary>
    public double? CopiesPerIu { get; set; }
    /// <summary>Нижня межа кількісного визначення, МО/мл.</summary>
    public double? Loq { get; set; }
    /// <summary>Чи виявлено мішень (для якісних результатів і значень нижче LOQ).</summary>
    public bool? Detected { get; set; }
    /// <summary>Статус контролів серії: false — внутрішній/позитивний/негативний контроль не пройшов.</summary>
    public bool? ControlsValid { get; set; }
    public double? CriticalLog10 { get; set; }
}

public sealed class GeneticsVirologyService
{
    public const string ConsentKind = "GENETIC_TESTING";
    public const string GeneticsCategory = "GENETICS";
    public const string VirologyCategory = "VIROLOGY";
    public static readonly string[] QualitativeOptions = { "Виявлено", "Не виявлено", "Недостовірно" };

    private sealed record TestDef(string Code, string Name, string Category, string ResultType, string? Unit, int Decimals, string[]? Options, bool Confidential, double? CritHigh, string Section);
    private sealed record PanelDef(string Code, string Name, string Section, string[] Tests);

    private static readonly TestDef[] Tests =
    {
        new("GV_HIV_VL", "ВІЛ-1 РНК, вірусне навантаження", VirologyCategory, "NUMERIC", "МО/мл", 0, null, true, 1_000_000, "VIROLOGY"),
        new("GV_HIV_VL_LOG", "ВІЛ-1 РНК, log10", VirologyCategory, "NUMERIC", "log10 МО/мл", 2, null, true, 6, "VIROLOGY"),
        new("GV_HBV_VL", "HBV ДНК, вірусне навантаження", VirologyCategory, "NUMERIC", "МО/мл", 0, null, false, 100_000_000, "VIROLOGY"),
        new("GV_HBV_VL_LOG", "HBV ДНК, log10", VirologyCategory, "NUMERIC", "log10 МО/мл", 2, null, false, 8, "VIROLOGY"),
        new("GV_HCV_VL", "HCV РНК, вірусне навантаження", VirologyCategory, "NUMERIC", "МО/мл", 0, null, false, 100_000_000, "VIROLOGY"),
        new("GV_HCV_VL_LOG", "HCV РНК, log10", VirologyCategory, "NUMERIC", "log10 МО/мл", 2, null, false, 8, "VIROLOGY"),
        new("GV_SARS2_QL", "SARS-CoV-2 РНК (якісно)", VirologyCategory, "DROPDOWN", null, 0, QualitativeOptions, false, null, "VIROLOGY"),
        new("GV_CMV_QL", "ЦМВ ДНК (якісно)", VirologyCategory, "DROPDOWN", null, 0, QualitativeOptions, false, null, "VIROLOGY"),
        new("GV_HPV_QL", "ВПЛ високого ризику ДНК (якісно)", VirologyCategory, "DROPDOWN", null, 0, QualitativeOptions, false, null, "VIROLOGY"),
        new("GV_F5_LEIDEN", "Фактор V Лейден (G1691A), генотип", GeneticsCategory, "DROPDOWN", null, 0, new[] { "GG (норма)", "GA (гетерозигота)", "AA (гомозигота)", "Недостовірно" }, true, null, "GENETICS"),
        new("GV_MTHFR", "MTHFR C677T, генотип", GeneticsCategory, "DROPDOWN", null, 0, new[] { "CC (норма)", "CT (гетерозигота)", "TT (гомозигота)", "Недостовірно" }, true, null, "GENETICS"),
    };

    private static readonly PanelDef[] Panels =
    {
        new("GV_PANEL_VIRAL_LOAD", "Вірусне навантаження (ВІЛ, HBV, HCV), ПЛР", "VIROLOGY", new[] { "GV_HIV_VL", "GV_HIV_VL_LOG", "GV_HBV_VL", "GV_HBV_VL_LOG", "GV_HCV_VL", "GV_HCV_VL_LOG" }),
        new("GV_PANEL_VIRAL_QUAL", "Вірусні інфекції, ПЛР якісно", "VIROLOGY", new[] { "GV_SARS2_QL", "GV_CMV_QL", "GV_HPV_QL" }),
        new("GV_PANEL_THROMBOPHILIA", "Генетика тромбофілії", "GENETICS", new[] { "GV_F5_LEIDEN", "GV_MTHFR" }),
    };

    private static readonly string[] ProtocolCodes = { "GV_PCR_VIRAL_LOAD", "GV_PCR_VIRAL_QUAL", "GV_PCR_THROMBOPHILIA" };

    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly PlateAssayService _plates;

    public GeneticsVirologyService(LisDbContext db, IAuditService audit, PlateAssayService plates) { _db = db; _audit = audit; _plates = plates; }

    // ------------------------------------------------------------------ каталог
    public async Task<object> CatalogAsync()
    {
        var codes = Tests.Select(t => t.Code).ToList();
        var present = (await _db.Tests.AsNoTracking().Where(t => codes.Contains(t.Code)).Select(t => t.Code).ToListAsync()).ToHashSet();
        var panelCodes = Panels.Select(p => p.Code).ToList();
        var panelsPresent = (await _db.Profiles.AsNoTracking().Where(p => panelCodes.Contains(p.Code)).Select(p => p.Code).ToListAsync()).ToHashSet();
        var sections = (await _db.Sections.AsNoTracking().Where(s => s.RecordState != RecordStates.Deleted).Select(s => s.Code).ToListAsync()).ToHashSet();
        var protocols = (await _db.AssayProtocols.AsNoTracking().Where(p => ProtocolCodes.Contains(p.Code) && p.RecordState != RecordStates.Deleted).Select(p => p.Code).ToListAsync()).ToHashSet();
        return new
        {
            sections = new[] { "VIROLOGY", "GENETICS" }.Select(c => new { code = c, exists = sections.Contains(c) }).ToList(),
            tests = Tests.Select(t => new { t.Code, t.Name, t.Category, t.ResultType, t.Unit, options = t.Options, confidential = t.Confidential, exists = present.Contains(t.Code) }).ToList(),
            panels = Panels.Select(p => new { p.Code, p.Name, section = p.Section, tests = p.Tests, exists = panelsPresent.Contains(p.Code) }).ToList(),
            protocols = ProtocolCodes.Select(c => new { code = c, exists = protocols.Contains(c) }).ToList(),
            consentKind = ConsentKind,
            controls = new[] { "NC", "PC", "IC" },
            qualitativeOptions = QualitativeOptions
        };
    }

    /// <summary>Ідемпотентно створює підрозділи, показники, панелі й ПЛР-протоколи (лише відсутні; змінені клінікою не чіпає).</summary>
    public async Task<object> ProvisionAsync()
    {
        int nSections = 0, nTests = 0, nPanels = 0, nProtocols = 0;
        var sections = await _db.Sections.Where(s => s.RecordState != RecordStates.Deleted).ToDictionaryAsync(s => s.Code);
        foreach (var (code, name, type) in new[] { ("VIROLOGY", "Вірусологія (ПЛР)", "OTHER"), ("GENETICS", "Генетика", "GENETICS") })
        {
            if (sections.ContainsKey(code)) continue;
            var s = new LabSection { Code = code, Name = name, SectionType = type };
            _db.Sections.Add(s); sections[code] = s; nSections++;
        }
        await _db.SaveChangesAsync();

        var anyTest = await _db.Tests.AsNoTracking().OrderBy(t => t.Id).FirstOrDefaultAsync(t => t.BiomaterialTypeId > 0);
        var biomaterialId = anyTest?.BiomaterialTypeId ?? await _db.BiomaterialTypes.OrderBy(b => b.Id).Select(b => (int?)b.Id).FirstOrDefaultAsync()
            ?? throw new ConflictException("Спершу заповніть довідник біоматеріалів (майстер першого запуску), потім розгорніть каталог генетики й вірусології");
        var tubeId = anyTest?.TubeTypeId ?? await _db.TubeTypes.OrderBy(t => t.Id).Select(t => (int?)t.Id).FirstOrDefaultAsync();
        var testCodes = Tests.Select(x => x.Code).ToList();
        var existing = await _db.Tests.Where(t => testCodes.Contains(t.Code)).ToDictionaryAsync(t => t.Code);
        foreach (var d in Tests)
        {
            if (existing.ContainsKey(d.Code)) continue;
            var t = new LabTestDefinition
            {
                Code = d.Code, Name = d.Name, ShortName = d.Code, Unit = d.Unit ?? "", DecimalPlaces = d.Decimals, ResultType = d.ResultType, Category = d.Category,
                BiomaterialTypeId = biomaterialId, TubeTypeId = tubeId, LabSectionId = sections[d.Section].Id, IsConfidential = d.Confidential, ConfidentialExternalAllowed = false,
                RequiresManualVerification = true, IsQcTracked = false, DropdownOptions = d.Options?.ToList() ?? new()
            };
            _db.Tests.Add(t); existing[d.Code] = t; nTests++;
            if (d.ResultType == "NUMERIC")
                _db.ReferenceLayers.Add(new LabReferenceLayer { TestId = t.Id, TestCode = d.Code, LayerType = "BASELINE", PriorityOrder = 10, NormName = "Не виявлено / нижче LOQ", NormLow = 0, NormHigh = d.Unit!.StartsWith("log10") ? 1.0 : 20.0, CritHigh = d.CritHigh, Unit = d.Unit });
        }
        await _db.SaveChangesAsync();

        var panelCodes = Panels.Select(x => x.Code).ToList();
        var profiles = await _db.Profiles.Where(p => panelCodes.Contains(p.Code)).Select(p => p.Code).ToListAsync();
        foreach (var d in Panels)
        {
            if (profiles.Contains(d.Code)) continue;
            var p = new LabTestProfile { Code = d.Code, Name = d.Name, Category = d.Section == "GENETICS" ? "Генетика" : "Вірусологія", TurnaroundHours = d.Section == "GENETICS" ? 240 : 72, FastingRequired = false, DefaultBiomaterialTypeId = biomaterialId, DefaultTubeTypeId = tubeId, IsConfidential = d.Section == "GENETICS", Items = new() };
            var order = 0;
            foreach (var tc in d.Tests) p.Items.Add(new LabTestProfileItem { ProfileId = p.Id, TestId = existing[tc].Id, DisplayOrder = ++order, IsRequired = true, IsDefaultSelected = true });
            _db.Profiles.Add(p); nPanels++;
        }
        await _db.SaveChangesAsync();

        var have = (await _db.AssayProtocols.Where(p => ProtocolCodes.Contains(p.Code) && p.RecordState != RecordStates.Deleted).Select(p => p.Code).ToListAsync()).ToHashSet();
        var defs = new[]
        {
            new AssayProtocolRequest { Code = "GV_PCR_VIRAL_LOAD", Name = "ПЛР: вірусне навантаження ВІЛ/HBV/HCV (калібрувальна крива, МО/мл)", Kind = "PCR", IcTarget = "IC", IcCtMin = 20, IcCtMax = 32, Targets = new()
            {
                new PcrTarget { Target = "FAM", TestCode = "GV_HIV_VL", CtCutoff = 40, Slope = -3.32, Intercept = 42.0, Loq = 20, Unit = "МО/мл" },
                new PcrTarget { Target = "HEX", TestCode = "GV_HBV_VL", CtCutoff = 40, Slope = -3.32, Intercept = 42.0, Loq = 10, Unit = "МО/мл" },
                new PcrTarget { Target = "ROX", TestCode = "GV_HCV_VL", CtCutoff = 40, Slope = -3.32, Intercept = 42.0, Loq = 15, Unit = "МО/мл" } } },
            new AssayProtocolRequest { Code = "GV_PCR_VIRAL_QUAL", Name = "ПЛР: якісне виявлення SARS-CoV-2, ЦМВ, ВПЛ", Kind = "PCR", IcTarget = "IC", IcCtMin = 20, IcCtMax = 32, Targets = new()
            {
                new PcrTarget { Target = "FAM", TestCode = "GV_SARS2_QL", CtCutoff = 38 },
                new PcrTarget { Target = "HEX", TestCode = "GV_CMV_QL", CtCutoff = 38 },
                new PcrTarget { Target = "ROX", TestCode = "GV_HPV_QL", CtCutoff = 38 } } },
            new AssayProtocolRequest { Code = "GV_PCR_THROMBOPHILIA", Name = "ПЛР (алельна дискримінація): тромбофілія", Kind = "PCR", IcTarget = "IC", IcCtMin = 20, IcCtMax = 32, Targets = new()
            {
                new PcrTarget { Target = "FAM", TestCode = "GV_F5_LEIDEN", CtCutoff = 38 },
                new PcrTarget { Target = "HEX", TestCode = "GV_MTHFR", CtCutoff = 38 } } },
        };
        foreach (var d in defs)
        {
            if (have.Contains(d.Code!)) continue;
            await _plates.SaveProtocolAsync(null, d); nProtocols++;
        }
        _audit.Log("PROVISION", "lab_genetics_virology", "catalog", null, new { nSections, nTests, nPanels, nProtocols });
        await _db.SaveChangesAsync();
        return new { sections = nSections, tests = nTests, panels = nPanels, protocols = nProtocols };
    }

    // ------------------------------------------------------------------ інтерпретація
    /// <summary>Вірусне навантаження: МО/мл, log10, «менше LOQ», якісний результат; блокується при невалідних контролях серії.</summary>
    public object Interpret(ViralInterpretRequest req)
    {
        static object R(string status, string result, string text, bool retest = false, double? iu = null, double? log10 = null, bool critical = false) =>
            new { status, result, interpretation = text, requiresRetest = retest, iu, log10, critical, unit = "МО/мл" };
        if (req.ControlsValid == false)
            return R("INVALID", "Недостовірно", "Контролі серії (NC/PC/IC) не пройшли — результат не видається, потрібне повторне дослідження", retest: true);
        if (req.Quantity is < 0) throw ValidationException.Field("quantity", "Значення не може бути від'ємним");
        var factor = req.CopiesPerIu is > 0 ? req.CopiesPerIu.Value : 1.0;
        if (req.Quantity == null)
            return req.Detected == true
                ? R("DETECTED_NOT_QUANTIFIED", "Виявлено", "Мішень виявлено, кількісне визначення недоступне для цього протоколу")
                : R("NOT_DETECTED", "Не виявлено", "Мішень не виявлено");
        var iu = req.Quantity.Value / factor;
        var loq = req.Loq ?? 0;
        if (iu <= 0 || iu < loq)
            return req.Detected == true
                ? R("DETECTED_BELOW_LOQ", loq > 0 ? $"Виявлено, менше {loq:0.##} МО/мл" : "Виявлено", "Мішень виявлено нижче межі кількісного визначення")
                : R("NOT_DETECTED", "Не виявлено", "Мішень не виявлено або нижче межі кількісного визначення");
        var log10 = Math.Round(Math.Log10(iu), 2);
        var critical = req.CriticalLog10.HasValue && log10 >= req.CriticalLog10.Value;
        return R("QUANTIFIED", $"{Math.Round(iu):0} МО/мл ({log10:0.00} log10)",
            critical ? "Високе вірусне навантаження — критичний результат, повідомити лікаря" : "Мішень виявлено, кількісний результат",
            iu: Math.Round(iu, 2), log10: log10, critical: critical);
    }

    // ------------------------------------------------------------------ згода на генетичні дослідження
    /// <summary>Чи потрібна згода для набору показників (є генетичні) і чи вона є в пацієнта.</summary>
    public async Task<object> ConsentCheckAsync(string patientId, IEnumerable<string>? testCodes)
    {
        var codes = (testCodes ?? Array.Empty<string>()).Distinct().ToList();
        var genetic = codes.Count == 0 ? new List<string>() : await _db.Tests.AsNoTracking().Where(t => codes.Contains(t.Code) && t.Category == GeneticsCategory).Select(t => t.Code).ToListAsync();
        var granted = await _db.PatientConsents.AsNoTracking().AnyAsync(c => c.PatientId == patientId && c.Kind == ConsentKind && c.IsGranted);
        return new { patientId, required = genetic.Count > 0, geneticTests = genetic, granted, allowed = genetic.Count == 0 || granted, consentKind = ConsentKind };
    }

    /// <summary>Перевірка при створенні замовлення: генетичні дослідження — лише зі згодою пацієнта (анонімні/кодовані замовлення — згода паперова).</summary>
    public static async Task RequireConsentAsync(LisDbContext db, string patientId, bool isAnonymous, IEnumerable<string> testCodes)
    {
        if (isAnonymous) return;
        var codes = testCodes.Distinct().ToList();
        if (codes.Count == 0) return;
        var genetic = await db.Tests.AsNoTracking().Where(t => codes.Contains(t.Code) && t.Category == GeneticsCategory).Select(t => t.Code).ToListAsync();
        if (genetic.Count == 0) return;
        if (!await db.PatientConsents.AsNoTracking().AnyAsync(c => c.PatientId == patientId && c.Kind == ConsentKind && c.IsGranted))
            throw new ConflictException($"Для генетичних досліджень ({string.Join(", ", genetic)}) потрібна письмова згода пацієнта") { Code = "GENETIC_CONSENT_REQUIRED" };
    }
}
