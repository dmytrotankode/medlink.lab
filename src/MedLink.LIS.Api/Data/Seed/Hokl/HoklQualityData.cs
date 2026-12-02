// =============================================================================
// Довідкові дані контролю якості демо-організації ХОКЛ: матеріали ВКЯ (два рівні) на приладах, показники з цілями й допустимою
// похибкою, закладені порушення правил Вестгарда, програми ЗОЯ, калібрування. Усі значення вигадані.
// =============================================================================
namespace MedLink.LIS.Api.Data.Seed.Hokl;

/// <summary>Показник контролю: одиниця, середні двох рівнів, TEa, %, CV, % (на нормальному рівні).</summary>
public sealed record HoklQcTest(string Test, string Unit, double Mean1, double Mean2, double TeaPct, double CvPct);

/// <summary>Прилад із контрольними матеріалами: назва, виробник, префікс лоту й показники.</summary>
public sealed record HoklQcAnalyzer(string AnalyzerCode, string MaterialName, string Manufacturer, string LotPrefix, HoklQcTest[] Tests);

/// <summary>Закладене порушення: правило, прилад, показник, рівень (1/2), дні тому першої точки, серія (0 ранкова, 1 вечірня), z-оцінки точок.</summary>
public sealed record HoklQcViolation(string Rule, string AnalyzerCode, string Test, int Level, int DaysAgo, int Run, double[] Z, string Cause, string Action, bool Active = false);

public static class HoklQualityData
{
    public const int Days = 30;

    private static HoklQcTest[] AblTests() => new HoklQcTest[]
    {
        new("PH", "", 7.15, 7.42, 0.6, 0.12), new("PCO2", "мм рт.ст.", 35, 60, 8, 1.8), new("PO2", "мм рт.ст.", 65, 150, 10, 2.5), new("K", "ммоль/л", 3.0, 6.0, 5, 0.9),
        new("NA", "ммоль/л", 120, 150, 2, 0.4), new("ICA", "ммоль/л", 0.8, 1.4, 5, 1.3), new("GLU", "ммоль/л", 3.0, 15, 8, 1.8), new("LACTATE", "ммоль/л", 1.2, 6.5, 15, 3.5)
    };

    public static readonly HoklQcAnalyzer[] Analyzers =
    {
        new("OKL-HEMA", "Контроль гематологічний", "Контрольні матеріали (гематологія)", "HM", new HoklQcTest[]
        {
            new("WBC", "10^9/л", 3.0, 7.5, 15, 2.8), new("RBC", "10^12/л", 2.4, 4.6, 6, 1.4), new("HGB", "г/л", 65, 138, 7, 1.2), new("HCT", "%", 20, 40, 6, 1.5),
            new("PLT", "10^9/л", 60, 250, 25, 4.0), new("MCV", "фл", 70, 88, 3, 0.8), new("MCH", "пг", 26.5, 29.8, 4, 1.1), new("MCHC", "г/л", 320, 340, 3, 0.9)
        }),
        new("OKL-COBAS-C303", "Контроль біохімічний", "Контрольні матеріали (біохімія)", "BC", new HoklQcTest[]
        {
            new("GLU", "ммоль/л", 5.1, 14.5, 8, 1.6), new("CREAT", "мкмоль/л", 85, 420, 10, 2.2), new("UREA", "ммоль/л", 6.0, 20.0, 9, 3.4), new("ALT", "Од/л", 38, 190, 15, 3.0),
            new("AST", "Од/л", 42, 200, 15, 3.4), new("BIL_TOT", "мкмоль/л", 15, 105, 20, 4.5), new("CHOL", "ммоль/л", 3.9, 6.8, 10, 2.4), new("CRP", "мг/л", 8.5, 45, 25, 6.0)
        }),
        new("OKL-COBAS-E402", "Контроль імунохімічний", "Контрольні матеріали (імунохімія)", "IM", new HoklQcTest[]
        {
            new("TSH", "мМО/л", 0.9, 6.5, 20, 3.2), new("FT4", "пмоль/л", 9, 24, 15, 3.5), new("TROP_I", "нг/л", 30, 1500, 20, 5.5), new("PSA", "нг/мл", 0.9, 14, 20, 3.8),
            new("FPSA", "нг/мл", 0.25, 3.1, 25, 5.5), new("VITD", "нг/мл", 18, 52, 25, 7.0)
        }),
        new("OKL-IMMULITE", "Контроль імунохімічний (хемілюмінесценція)", "Контрольні матеріали (імунохімія)", "IL", new HoklQcTest[]
        {
            new("TSH", "мМО/л", 0.8, 6.0, 20, 4.5), new("FT4", "пмоль/л", 9, 22, 15, 4.0), new("FT3", "пмоль/л", 3.2, 7.1, 15, 4.2), new("PSA", "нг/мл", 1.0, 12, 20, 4.5),
            new("FPSA", "нг/мл", 0.3, 2.8, 25, 6.0), new("CORT", "нмоль/л", 140, 520, 20, 5.0)
        }),
        new("OKL-ABL800-URG", "Контроль газів крові", "Контрольні матеріали (гази крові)", "GU", AblTests()),
        new("OKL-ABL800-ICU", "Контроль газів крові", "Контрольні матеріали (гази крові)", "GI", AblTests()),
        new("OKL-COAG", "Контроль коагуляційний", "Контрольні матеріали (гемостаз)", "CG", new HoklQcTest[]
        {
            new("PT", "с", 12.4, 28.0, 12, 2.2), new("INR", "", 1.0, 2.6, 12, 2.8), new("APTT", "с", 29, 65, 15, 2.6), new("FIBRINOGEN", "г/л", 1.0, 2.8, 20, 4.5),
            new("TT", "с", 17, 35, 15, 3.0), new("PTI", "%", 98, 45, 12, 3.0)
        }),
        new("OKL-EU5600", "Контроль сечі", "Контрольні матеріали (сеча)", "UR", new HoklQcTest[]
        {
            new("U_SG", "", 1.005, 1.020, 0.8, 0.12), new("U_PH", "", 5.0, 8.0, 6, 1.5), new("U_PRO", "г/л", 0.3, 3.0, 25, 6.0), new("U_GLU", "ммоль/л", 5.5, 28, 25, 7.0),
            new("U_KET", "ммоль/л", 1.5, 8.0, 30, 8.0), new("U_BIL", "мкмоль/л", 17, 70, 30, 9.0)
        })
    };

    /// <summary>Закладені порушення правил Вестгарда: 1_3s, 2_2s, R_4s, 4_1s, 10_x у різних серіях; одне (FT3) лишається активним блокуванням.</summary>
    public static readonly HoklQcViolation[] Violations =
    {
        new("1_3s", "OKL-COBAS-C303", "ALT", 2, 9, 0, new[] { 3.4 }, "Забруднення голки дозатора реагенту після заміни кювет", "Промито голку дозатора, повторно виміряно контроль двох рівнів, виконано калібрування ALT"),
        new("2_2s", "OKL-HEMA", "WBC", 2, 17, 1, new[] { 2.3, 2.4 }, "Зміна температури реакційного блока після сервісних робіт", "Перевірено температуру блока, виконано очищення каналу WBC, контроль повторено в нормі"),
        new("R_4s", "OKL-ABL800-URG", "K", 1, 5, 1, new[] { 2.3, -2.2 }, "Нестабільний електрод калію після заміни мембрани", "Замінено електрод K+, виконано двоточкове калібрування, контроль повторено в нормі"),
        new("4_1s", "OKL-COBAS-E402", "TSH", 2, 12, 0, new[] { 1.2, 1.4, 1.1, 1.6 }, "Систематичний зсув після зміни лоту реагенту", "Виконано калібрування новим лотом реагенту, цілі контролю підтверджено новим вимірюванням"),
        new("10_x", "OKL-COAG", "APTT", 2, 26, 0, new[] { 0.3, 0.6, 0.4, 0.8, 0.5, 0.9, 0.35, 0.7, 0.45, 0.85 }, "Повільний зсув калібрування активатора АЧТЧ", "Виконано калібрування, замінено флакон реагенту, зсув усунено"),
        new("1_3s", "OKL-IMMULITE", "FT3", 2, 0, 1, new[] { -3.3 }, "", "", true)
    };

    // ---------------------------------------------------------------- ЗОЯ

    public sealed record HoklEqaAnalyte(string Test, string AnalyzerCode, string Unit, double MeanA, double MeanB, double PtCvPct);
    public sealed record HoklEqaProgram(string Key, string Provider, string Name, string Participant, HoklEqaAnalyte[] Analytes);

    public const string EqaProvider = "Центр зовнішньої оцінки якості лабораторних досліджень";

    public static readonly HoklEqaProgram[] EqaPrograms =
    {
        new("bio", EqaProvider, "Клінічна біохімія", "UA-KH-0412", new HoklEqaAnalyte[]
        {
            new("GLU", "OKL-COBAS-C303", "ммоль/л", 5.6, 13.2, 5), new("CREAT", "OKL-COBAS-C303", "мкмоль/л", 92, 380, 6), new("UREA", "OKL-COBAS-C303", "ммоль/л", 6.4, 18.5, 7),
            new("ALT", "OKL-COBAS-C303", "Од/л", 42, 170, 9), new("AST", "OKL-COBAS-C303", "Од/л", 46, 190, 9), new("CHOL", "OKL-COBAS-C303", "ммоль/л", 4.2, 6.9, 6)
        }),
        new("hema", EqaProvider, "Гематологія та гемостаз", "UA-KH-0413", new HoklEqaAnalyte[]
        {
            new("WBC", "OKL-HEMA", "10^9/л", 5.8, 11.4, 6), new("RBC", "OKL-HEMA", "10^12/л", 3.9, 4.9, 3), new("HGB", "OKL-HEMA", "г/л", 118, 152, 3),
            new("PLT", "OKL-HEMA", "10^9/л", 140, 380, 8), new("APTT", "OKL-COAG", "с", 31, 58, 7), new("FIBRINOGEN", "OKL-COAG", "г/л", 2.1, 4.2, 10)
        }),
        new("gas", EqaProvider, "Гази крові, електроліти й гормони", "UA-KH-0414", new HoklEqaAnalyte[]
        {
            new("PH", "OKL-ABL800-URG", "", 7.31, 7.46, 0.4), new("PCO2", "OKL-ABL800-URG", "мм рт.ст.", 38, 56, 5), new("K", "OKL-ABL800-URG", "ммоль/л", 3.6, 5.4, 3),
            new("NA", "OKL-ABL800-URG", "ммоль/л", 132, 146, 1.5), new("TSH", "OKL-COBAS-E402", "мМО/л", 1.4, 5.2, 8), new("FT4", "OKL-COBAS-E402", "пмоль/л", 12.5, 21, 8)
        })
    };

    /// <summary>Раунд: програма, номер, дні тому отримання, стадія (OPEN | SUBMITTED | EVALUATED | CLOSED), z-оцінки зразків A і B по аналітах програми.</summary>
    public sealed record HoklEqaRound(string Program, string Number, int ReceivedDaysAgo, string Stage, double[] ZA, double[] ZB);

    private static readonly double[] Zero = { 0, 0, 0, 0, 0, 0 };

    public static readonly HoklEqaRound[] EqaRounds =
    {
        new("bio", "2026-1", 290, "CLOSED", new[] { 0.4, -0.8, 0.9, 0.3, -0.5, 0.6 }, new[] { -0.2, 0.5, -1.1, 0.7, 0.4, -0.3 }),
        new("bio", "2026-2", 200, "CLOSED", new[] { 0.7, 0.2, 1.4, -0.4, 0.8, -0.6 }, new[] { -0.5, -0.9, 1.7, 0.2, -0.3, 0.5 }),
        new("bio", "2026-3", 110, "EVALUATED", new[] { 0.3, -1.2, 2.4, 0.5, -0.7, 0.4 }, new[] { 0.6, 0.1, 3.4, -0.2, 0.9, -0.5 }),
        new("bio", "2026-4", 12, "SUBMITTED", new[] { 0.5, -0.4, 1.0, 0.2, -0.6, 0.3 }, new[] { -0.3, 0.8, -0.7, 0.4, 0.1, -0.9 }),
        new("hema", "2026-1", 285, "CLOSED", new[] { 0.5, -0.3, 0.8, 1.1, 0.6, -0.5 }, new[] { -0.4, 0.7, -0.6, 0.9, -0.2, 0.3 }),
        new("hema", "2026-2", 195, "CLOSED", new[] { -0.7, 0.4, 0.2, -1.3, 0.5, 0.8 }, new[] { 0.9, -0.5, 0.6, -0.8, 1.2, -0.4 }),
        new("hema", "2026-3", 105, "EVALUATED", new[] { 0.2, 0.6, -0.4, 2.3, -0.5, 0.7 }, new[] { -0.6, -0.2, 0.9, 0.3, 0.4, -0.8 }),
        new("hema", "2026-4", 10, "OPEN", Zero, Zero),
        new("gas", "2026-1", 280, "CLOSED", new[] { 0.3, -0.6, 0.5, 0.8, -0.4, 0.2 }, new[] { -0.5, 0.4, -0.7, 0.2, 0.9, -0.3 }),
        new("gas", "2026-2", 190, "CLOSED", new[] { -0.4, 0.8, -0.2, 0.6, 1.1, -0.7 }, new[] { 0.5, -0.3, 0.7, -0.9, -0.4, 0.6 }),
        new("gas", "2026-3", 100, "EVALUATED", new[] { 0.6, -0.5, 0.4, -0.8, 0.3, 0.9 }, new[] { -0.7, 0.2, -0.3, 0.5, 2.2, -0.4 })
    };

    // ---------------------------------------------------------------- калібрування

    public sealed record HoklCalibration(string AnalyzerCode, string Test, string Calibrator, string Lot, int DaysAgo, int ValidDays, bool Accepted, string? RejectReason, string? Comment);

    public static readonly HoklCalibration[] Calibrations =
    {
        new("OKL-COBAS-C303", "GLU", "Калібратор біохімічний (багатопараметровий)", "CAL-BC-2611", 12, 28, true, null, "Після заміни лоту реагенту"),
        new("OKL-COBAS-C303", "CREAT", "Калібратор біохімічний (багатопараметровий)", "CAL-BC-2611", 12, 28, true, null, null),
        new("OKL-COBAS-C303", "UREA", "Калібратор біохімічний (багатопараметровий)", "CAL-BC-2611", 12, 28, true, null, null),
        new("OKL-COBAS-C303", "ALT", "Калібратор біохімічний (багатопараметровий)", "CAL-BC-2611", 9, 28, true, null, "Після порушення 1_3s на контролі, протокол розблокування"),
        new("OKL-COBAS-C303", "AST", "Калібратор біохімічний (багатопараметровий)", "CAL-BC-2611", 12, 28, true, null, null),
        new("OKL-COBAS-C303", "BIL_TOT", "Калібратор біохімічний (багатопараметровий)", "CAL-BC-2611", 12, 28, true, null, null),
        new("OKL-COBAS-C303", "CHOL", "Калібратор ліпідний", "CAL-LP-2611", 12, 28, true, null, null),
        new("OKL-COBAS-E402", "PSA", "Калібратор PSA", "CAL-PS-2610", 25, 30, true, null, "Термін дії закінчується"),
        new("OKL-COBAS-E402", "FPSA", "Калібратор вільного PSA", "CAL-FP-2608", 70, 60, true, null, "Термін дії минув"),
        new("OKL-COBAS-C303", "CRP", "Калібратор CRP", "CAL-CR-2609", 20, 90, true, null, null),
        new("OKL-COBAS-E402", "TSH", "Калібратор TSH", "CAL-TS-2610", 11, 28, true, null, "Після зміни лоту реагенту"),
        new("OKL-COBAS-E402", "FT4", "Калібратор FT4", "CAL-F4-2610", 11, 28, true, null, null),
        new("OKL-COBAS-E402", "TROP_I", "Калібратор тропоніну", "CAL-TN-2611", 15, 28, true, null, null),
        new("OKL-COBAS-E402", "VITD", "Калібратор вітаміну D", "CAL-VD-2607", 18, 28, false, "Відхилення середнього калібратора понад допуск виробника, калібрування повторено", null),
        new("OKL-COBAS-E402", "VITD", "Калібратор вітаміну D", "CAL-VD-2607", 17, 28, true, null, "Повторне калібрування прийнято"),
        new("OKL-IMMULITE", "TSH", "Калібратор TSH", "IM-TS-2605", 26, 60, true, null, null),
        new("OKL-IMMULITE", "FT4", "Калібратор FT4", "IM-F4-2605", 26, 60, true, null, null),
        new("OKL-IMMULITE", "FT3", "Калібратор FT3", "IM-F3-2605", 26, 60, true, null, null),
        new("OKL-HEMA", "WBC", "Калібратор гематологічний", "HC-2610", 25, 90, true, null, "Після сервісного обслуговування"),
        new("OKL-HEMA", "HGB", "Калібратор гематологічний", "HC-2610", 25, 90, true, null, null),
        new("OKL-HEMA", "PLT", "Калібратор гематологічний", "HC-2610", 25, 90, true, null, null),
        new("OKL-COAG", "APTT", "Калібратор коагуляційний", "CC-2611", 24, 30, true, null, "Після зсуву контролю (правило 10_x)"),
        new("OKL-COAG", "FIBRINOGEN", "Калібратор фібриногену", "CC-FB-2611", 24, 30, true, null, null),
        new("OKL-COAG", "PT", "Калібратор коагуляційний", "CC-2611", 24, 30, true, null, null),
        new("OKL-ABL800-URG", "K", "Калібрувальний розчин електродів", "AB-CAL-2611", 5, 14, true, null, "Після заміни електрода K+"),
        new("OKL-ABL800-URG", "NA", "Калібрувальний розчин електродів", "AB-CAL-2611", 5, 14, true, null, null),
        new("OKL-ABL800-URG", "PH", "Калібрувальний розчин електродів", "AB-CAL-2611", 5, 14, true, null, null),
        new("OKL-ABL800-ICU", "PH", "Калібрувальний розчин електродів", "AB-CAL-2611", 3, 14, true, null, null),
        new("OKL-ABL800-ICU", "PCO2", "Калібрувальний розчин електродів", "AB-CAL-2611", 3, 14, true, null, null),
        new("OKL-ABL800-ICU", "LACTATE", "Калібратор лактату", "AB-LAC-2610", 16, 14, false, "Вихід калібрувальної кривої за допуск, замінено сенсор", null),
        new("OKL-ABL800-ICU", "LACTATE", "Калібратор лактату", "AB-LAC-2610", 15, 21, true, null, "Повторне калібрування після заміни сенсора")
    };

    public static readonly (string Analyzer, int DaysAgo, string Type, string Text)[] QcEvents =
    {
        ("OKL-HEMA", 18, "MAINTENANCE", "Планове технічне обслуговування: промивання гідравлічної системи"),
        ("OKL-COBAS-C303", 21, "REAGENT_LOT_CHANGE", "Зміна лоту реагентів біохімії"),
        ("OKL-COBAS-E402", 13, "REAGENT_LOT_CHANGE", "Зміна лоту реагенту TSH"),
        ("OKL-ABL800-URG", 6, "REPAIR", "Заміна мембрани електрода калію"),
        ("OKL-COAG", 27, "CONTROL_LOT_CHANGE", "Новий лот контрольної плазми")
    };
}
