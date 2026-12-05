// =============================================================================
// Лоти контрольних матеріалів, якими говорять емулятори приладів стенду (src/MedLink.LabConnector/Emulator/DeviceProfiles.cs).
// ЛІС відкидає ВКЯ з лотом, якого немає в довіднику організації («Лот ВКЯ '…' не знайдено»), тому інваріант QC-LOTS створює матеріали
// з цими лотами на приладах відповідного типу. Збіг із профілями емулятора перевіряє тест StandRollForwardTests.
// =============================================================================
namespace MedLink.LIS.Api.Services.Stand;

public sealed record StandQcLot(string TypeCode, string Lot, string Level, string Manufacturer, IReadOnlyDictionary<string, (double Mean, double Sd)> Targets);

public static class StandQcLots
{
    private static IReadOnlyDictionary<string, (double Mean, double Sd)> T(params (string Code, double Mean, double Sd)[] t) =>
        t.ToDictionary(x => x.Code, x => (x.Mean, x.Sd), StringComparer.OrdinalIgnoreCase);

    public static readonly StandQcLot[] All =
    {
        new("MINDRAY240", "CCM1-5581", "LEVEL_1_LOW", "Mindray", T(("GLU", 4.2, 0.15), ("Crea", 85, 4.0), ("ALT", 32, 2.0), ("K", 3.8, 0.1))),
        new("MINDRAY240", "CCM2-5582", "LEVEL_3_HIGH", "Mindray", T(("GLU", 12.5, 0.4), ("Crea", 420, 15.0), ("ALT", 120, 6.0), ("K", 6.2, 0.15))),
        new("SYSMEXXN", "XN1-24091", "LEVEL_1_LOW", "Sysmex", T(("WBC", 2.9, 0.12), ("RBC", 2.3, 0.05), ("HGB", 62, 1.5), ("PLT", 60, 5.0))),
        new("SYSMEXXN", "XN2-24092", "LEVEL_2_NORMAL", "Sysmex", T(("WBC", 7.2, 0.3), ("RBC", 4.5, 0.08), ("HGB", 138, 2.5), ("PLT", 245, 12.0))),
        new("SYSMEXCA600", "CN-P-0521", "LEVEL_2_NORMAL", "Siemens Healthineers", T(("PT", 12.6, 0.3), ("APTT", 31.0, 0.8), ("FIB", 2.8, 0.1))),
        new("SYSMEXCA600", "CN-A-0522", "LEVEL_3_HIGH", "Siemens Healthineers", T(("PT", 27.5, 0.9), ("APTT", 58.0, 1.8), ("FIB", 1.1, 0.06))),
        new("COBAS411", "PCU1-21-04", "LEVEL_1_LOW", "Roche Diagnostics", T(("TSH", 1.52, 0.06), ("FT4", 16.8, 0.6))),
        new("COBAS411", "PCU2-21-05", "LEVEL_3_HIGH", "Roche Diagnostics", T(("TSH", 8.90, 0.32), ("FT4", 42.0, 1.5)))
    };

    /// <summary>Поширені назви каналів (як в емуляторі) → канал профілю.</summary>
    public static readonly IReadOnlyDictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Crea"] = "CREAT", ["FIB"] = "FIBRINOGEN"
    };

    public static IEnumerable<string> TypeCodes => All.Select(l => l.TypeCode).Distinct();
}
