// =============================================================================
// MedLink LIS Analyzer Connector — профілі емулятора приладу: модель, протокол,
// канали (код приладу, одиниця, діапазон правдоподібних значень), лоти контролю
// якості, реагенти. Одиниці — як їх передає прилад (ASCII).
// Copyright (c) 2026 ТОВ "МедЛінк" (MedLink LLC)
// =============================================================================
namespace MedLink.LabConnector.Emulator;

/// <summary>Канал приладу: код, одиниця, референтний діапазон (для правдоподібних значень і прапорців), знаки після коми.</summary>
public sealed record ChannelSpec(string Code, string Unit, double Low, double High, int Decimals);

/// <summary>Рівень контрольного матеріалу: лот і цільові значення (середнє, SD) за кодами каналів.</summary>
public sealed record QcLevelSpec(string Lot, IReadOnlyDictionary<string, (double Mean, double Sd)> Targets);

public sealed class DeviceProfile
{
    public required string Key { get; init; }
    public required string Model { get; init; }
    /// <summary>Тип аналізатора в каталогу ЛІС (TypeCode), під який емулятор говорить.</summary>
    public required string TypeCode { get; init; }
    /// <summary>ASTM або HL7.</summary>
    public required string Protocol { get; init; }
    /// <summary>query — прилад сам запитує замовлення за штрихкодом; download — чекає пакет замовлень від ЛІС.</summary>
    public required string DefaultMode { get; init; }
    public required IReadOnlyList<ChannelSpec> Channels { get; init; }
    public IReadOnlyList<QcLevelSpec> QcLevels { get; init; } = Array.Empty<QcLevelSpec>();
    public IReadOnlyList<string> Reagents { get; init; } = Array.Empty<string>();
    /// <summary>
    /// Розрахункові індекси приладу (MCV, MCH, MCHC у гематології). У каталозі ЛІС це розрахункові показники (resultType CALCULATED):
    /// ЛІС обчислює їх за формулою і відхиляє значення від приладу. Емулятор їх не надсилає, доки не задано --send-derived.
    /// </summary>
    public IReadOnlyList<string> DerivedCodes { get; init; } = Array.Empty<string>();

    public bool IsDerived(string code) => DerivedCodes.Contains(code, StringComparer.OrdinalIgnoreCase);

    public ChannelSpec? Channel(string code)
        => Channels.FirstOrDefault(c => string.Equals(c.Code, code, StringComparison.OrdinalIgnoreCase))
           ?? (DeviceProfiles.Aliases.TryGetValue(code, out var alias) ? Channels.FirstOrDefault(c => string.Equals(c.Code, alias, StringComparison.OrdinalIgnoreCase)) ?? DeviceProfiles.Common(alias) : null)
           ?? DeviceProfiles.Common(code);
}

public static class DeviceProfiles
{
    private static Dictionary<string, (double, double)> T(params (string Code, double Mean, double Sd)[] t) => t.ToDictionary(x => x.Code, x => (x.Mean, x.Sd), StringComparer.OrdinalIgnoreCase);

    /// <summary>Біохімія Mindray BS-240/BS-430 (HL7 2.3.1, запит QRY^Q02 → QCK^Q02 + DSR^Q03, результати ORU^R01, контроль — MSH-16 = 2).</summary>
    public static readonly DeviceProfile MindrayBs = new()
    {
        Key = "mindray-bs", Model = "BS-240", TypeCode = "MINDRAY240", Protocol = "HL7", DefaultMode = "query",
        Channels = new ChannelSpec[]
        {
            new("GLU", "mmol/L", 4.1, 5.9, 2), new("Crea", "umol/L", 62, 106, 0), new("CREAT", "umol/L", 62, 106, 0), new("Urea", "mmol/L", 2.5, 8.3, 1),
            new("ALT", "U/L", 7, 40, 0), new("AST", "U/L", 10, 38, 0), new("TBIL", "umol/L", 3.4, 20.5, 1), new("TP", "g/L", 64, 83, 1),
            new("ALB", "g/L", 35, 52, 1), new("K", "mmol/L", 3.5, 5.1, 2), new("Na", "mmol/L", 136, 145, 0), new("Cl", "mmol/L", 98, 107, 0),
            new("Ca", "mmol/L", 2.15, 2.55, 2), new("CHOL", "mmol/L", 3.0, 5.2, 2), new("HDL-C", "mmol/L", 1.0, 2.0, 2), new("LDL-C", "mmol/L", 1.5, 3.3, 2),
            new("TG", "mmol/L", 0.5, 1.7, 2), new("UA", "umol/L", 150, 420, 0), new("CRP", "mg/L", 0.1, 5, 1), new("GGT", "U/L", 8, 55, 0),
            new("ALP", "U/L", 40, 130, 0), new("Fe", "umol/L", 9, 30, 1), new("AMY", "U/L", 28, 100, 0), new("GLU-mg", "mg/dL", 74, 106, 0),
        },
        QcLevels = new[]
        {
            new QcLevelSpec("CCM1-5581", T(("GLU", 4.2, 0.15), ("Crea", 85, 4.0), ("ALT", 32, 2.0), ("K", 3.8, 0.1))),
            new QcLevelSpec("CCM2-5582", T(("GLU", 12.5, 0.4), ("Crea", 420, 15.0), ("ALT", 120, 6.0), ("K", 6.2, 0.15))),
        },
        Reagents = new[] { "GLU R1", "CREA R1", "ALT R1", "Wash solution" },
    };

    /// <summary>Гематологія Sysmex XN (ASTM E1381/E1394, запит Q-запису → відповідь O-26 = Q, результати R ^^^^КОД^1, контроль — O-12 = Q).</summary>
    public static readonly DeviceProfile SysmexXn = new()
    {
        Key = "sysmex-xn", Model = "XN-1000", TypeCode = "SYSMEXXN", Protocol = "ASTM", DefaultMode = "query",
        Channels = new ChannelSpec[]
        {
            new("WBC", "10*9/L", 4.0, 9.0, 2), new("RBC", "10*12/L", 3.9, 5.0, 2), new("HGB", "g/L", 120, 160, 0), new("HCT", "%", 36, 48, 1),
            new("MCV", "fL", 80, 100, 1), new("MCH", "pg", 27, 34, 1), new("MCHC", "g/L", 320, 360, 0), new("PLT", "10*9/L", 180, 320, 0),
            new("NEUT%", "%", 47, 72, 1), new("LYMPH%", "%", 19, 37, 1), new("MONO%", "%", 3, 11, 1), new("EO%", "%", 0.5, 5, 1), new("BASO%", "%", 0, 1, 1),
            new("NEUT#", "10*9/L", 2.0, 5.8, 2), new("LYMPH#", "10*9/L", 1.2, 3.0, 2), new("RDW-CV", "%", 11.5, 14.5, 1), new("MPV", "fL", 9.4, 12.4, 1), new("RET%", "%", 0.5, 2.0, 2),
        },
        QcLevels = new[]
        {
            new QcLevelSpec("XN1-24091", T(("WBC", 2.9, 0.12), ("RBC", 2.3, 0.05), ("HGB", 62, 1.5), ("PLT", 60, 5.0))),
            new QcLevelSpec("XN2-24092", T(("WBC", 7.2, 0.3), ("RBC", 4.5, 0.08), ("HGB", 138, 2.5), ("PLT", 245, 12.0))),
        },
        Reagents = new[] { "CELLPACK DCL", "SULFOLYSER", "Lysercell WDF" },
        DerivedCodes = new[] { "MCV", "MCH", "MCHC" },
    };

    /// <summary>Коагулометр Sysmex CA-600 (ASTM; пакетне завантаження замовлень від ЛІС, результати R ^^^КОД^, контроль — O-12 = Q).</summary>
    public static readonly DeviceProfile CoagCa600 = new()
    {
        Key = "coag-ca600", Model = "CA-600", TypeCode = "SYSMEXCA600", Protocol = "ASTM", DefaultMode = "download",
        Channels = new ChannelSpec[]
        {
            new("PT", "s", 11, 15, 1), new("PT%", "%", 70, 120, 0), new("INR", "", 0.85, 1.15, 2), new("APTT", "s", 25, 37, 1),
            new("TT", "s", 14, 21, 1), new("FIB", "g/L", 2.0, 4.0, 2),
        },
        QcLevels = new[]
        {
            new QcLevelSpec("CN-P-0521", T(("PT", 12.6, 0.3), ("APTT", 31.0, 0.8), ("FIB", 2.8, 0.1))),
            new QcLevelSpec("CN-A-0522", T(("PT", 27.5, 0.9), ("APTT", 58.0, 1.8), ("FIB", 1.1, 0.06))),
        },
        Reagents = new[] { "Thromborel S", "Actin FS", "Thrombin reagent", "CaCl2" },
    };

    /// <summary>Імуноаналізатор Roche cobas e 411 (ASTM; пакетне завантаження TSDWN, результати R ^^^КОД^, контроль — O-12 = Q).</summary>
    public static readonly DeviceProfile CobasE411 = new()
    {
        Key = "cobas-e411", Model = "cobas-e411", TypeCode = "COBAS411", Protocol = "ASTM", DefaultMode = "download",
        Channels = new ChannelSpec[]
        {
            new("TSH", "uIU/mL", 0.27, 4.2, 3), new("FT4", "pmol/L", 12, 22, 2), new("FT3", "pmol/L", 3.1, 6.8, 2), new("TROPT", "ng/mL", 0.0, 0.014, 3),
            new("PSA", "ng/mL", 0.0, 4.0, 3), new("FPSA", "ng/mL", 0.0, 0.93, 3), new("VITD", "ng/mL", 30, 100, 1), new("FERR", "ng/mL", 30, 400, 1),
        },
        QcLevels = new[]
        {
            new QcLevelSpec("PCU1-21-04", T(("TSH", 1.52, 0.06), ("FT4", 16.8, 0.6))),
            new QcLevelSpec("PCU2-21-05", T(("TSH", 8.90, 0.32), ("FT4", 42.0, 1.5))),
        },
        Reagents = new[] { "ProCell M", "CleanCell M", "TSH rackpack", "FT4 rackpack" },
    };

    public static IReadOnlyList<DeviceProfile> All { get; } = new[] { MindrayBs, SysmexXn, CoagCa600, CobasE411 };

    public static DeviceProfile? Find(string? key) => All.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase));

    /// <summary>Поширені назви каналів різних виробників → канал профілю.</summary>
    public static readonly IReadOnlyDictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["CREA"] = "Crea", ["CR"] = "Crea", ["GLUC"] = "GLU", ["Glu-Ox"] = "GLU", ["TBIL"] = "TBIL", ["T-BIL-L"] = "TBIL", ["Neu%"] = "NEUT%", ["Lym%"] = "LYMPH%",
        ["FIBRINOGEN"] = "FIB", ["PTI"] = "PT%", ["PT_%"] = "PT%", ["PT_INR"] = "INR", ["PT_Sec"] = "PT", ["TROP_I"] = "TROPT", ["TPSA"] = "PSA", ["HDL"] = "HDL-C", ["LDL"] = "LDL-C",
    };

    private static readonly Dictionary<string, ChannelSpec> CommonChannels = All.SelectMany(p => p.Channels)
        .GroupBy(c => c.Code, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

    /// <summary>Канал з будь-якого профілю (для кодів, які ЛІС призначила приладу поза його основним переліком).</summary>
    public static ChannelSpec? Common(string code) => CommonChannels.TryGetValue(code, out var c) ? c : null;
}
