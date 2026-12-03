// =============================================================================
// Довідкові дані демо-організації «Обласна клінічна лікарня» (Харків): умовна структура відділень обласної лікарні,
// лабораторні підрозділи, районні лікарні області як замовники, парк приладів за назвами відкритих закупівель (Prozorro),
// лоти реагентів з очікуваною вартістю закупівель. Персонал і пацієнти — вигадані імена.
// =============================================================================
namespace MedLink.LIS.Api.Data.Seed.Hokl;

public sealed record HoklDepartment(string Code, string Name, double Weight, double CitoShare, double Severity, string[] Panels, bool Inpatient = true);
public sealed record HoklDistrict(string Code, string Name, string Organization, string Contract, double Weight, int DeliveryMinMinutes, int DeliveryMaxMinutes);
public sealed record HoklAnalyzer(string Code, string Name, string TypeCode, string Location, string Division, int AvgTatMinutes, string Kind = "ANALYZER");
public sealed record HoklPanel(string Code, string Name, string? ProfileCode, string[] Tests, string Analyzer, decimal Price);
public sealed record HoklNorm(double Low, double High, double? CritLow, double? CritHigh, int Decimals);
public sealed record HoklStaff(string Key, string LastName, string FirstName, string MiddleName, string Role, string Position, string Division);
public sealed record HoklReagent(string Code, string Name, string Analyzer, string Supplier, string Tender, decimal Amount, int Packs, int TestsPerPack, string? TestCode);

public static class HoklData
{
    public const string TenantName = "КНП ХОР «Обласна клінічна лікарня»";
    public const string LegalName = "Комунальне некомерційне підприємство Харківської обласної ради «Обласна клінічна лікарня»";
    public const string Edrpou = "39145872";
    public const string Address = "м. Харків, вул. Лікарняна, 21";
    public const string LabName = "Клініко-діагностична лабораторія ОКЛ";
    public const string Phone = "+380 57 700-12-34", PanicPhone = "+380 57 700-12-00", Email = "lab@okl-demo.example", License = "Ліцензія МОЗ України: серія АЕ № 000417 від 15.03.2024",
        Director = "Савчук Ігор Петрович", WorkingHours = "Цілодобово", OldEdrpou = "02003563";

    public const string LabKdl = "LAB-KDL", LabUrgent = "LAB-URG", LabMicro = "LAB-MICRO", LabPath = "LAB-PATH", Reception = "LAB-RCPT";

    /// <summary>Лабораторні підрозділи (tn_division, тип LABORATORY).</summary>
    public static readonly (string Code, string Name)[] LabDivisions =
    {
        (LabKdl, "Багатопрофільна клініко-діагностична лабораторія"),
        (LabUrgent, "Ургентна (експрес-) лабораторія приймального відділення"),
        (LabMicro, "Бактеріологічна лабораторія"),
        (LabPath, "Патологоанатомічне відділення"),
        (Reception, "Приймання проб від районних лікарень")
    };

    private static readonly string[] Icu = { "ABG", "ELEC", "CBC", "COAG", "BIO", "CRP" };
    private static readonly string[] Surgery = { "CBC", "BIO", "COAG", "ELEC", "CRP", "BG" };
    private static readonly string[] Therapy = { "CBC", "BIO", "ELEC", "CRP", "LIPID" };

    /// <summary>Відділення-замовники (умовна структура обласної лікарні). Вага — частка направлень.</summary>
    public static readonly HoklDepartment[] Departments =
    {
        new("EMD", "Приймально-діагностичне відділення (ЕМД)", 13, 0.32, 1.6, new[] { "CBC", "ELEC", "ABG", "BIO", "COAG", "TROP", "BG", "CRP" }),
        new("ICU-S", "ВАІТ хірургічна", 7, 0.28, 2.2, Icu),
        new("ICU-N", "ВАІТ неврологічна", 5, 0.24, 2.0, Icu),
        new("CARD", "Кардіологія з ПІТ (інфарктний центр)", 6, 0.18, 1.5, new[] { "TROP", "CBC", "COAG", "ELEC", "BIO", "LIPID" }),
        new("XRAY", "Рентгенхірургічний блок", 2, 0.20, 1.3, new[] { "COAG", "CBC", "CREAT", "TROP" }),
        new("STROKE", "Інсультне відділення", 5, 0.15, 1.4, new[] { "CBC", "COAG", "BIO", "ELEC", "LIPID" }),
        new("NSURG", "Нейрохірургія", 4, 0.06, 1.3, Surgery),
        new("TRAUMA", "Травматологія і ортопедія", 5, 0.06, 1.2, Surgery),
        new("SURG", "Загальна хірургія", 6, 0.06, 1.3, Surgery),
        new("VASC", "Судинна хірургія", 2.5, 0.05, 1.2, Surgery),
        new("THOR", "Торакальна хірургія", 2, 0.05, 1.2, Surgery),
        new("GYN", "Гінекологія", 3, 0.04, 1.0, new[] { "CBC", "BIO", "COAG", "BG" }),
        new("PERI", "Перинатальне відділення", 4, 0.06, 1.1, new[] { "CBC", "COAG", "BIO", "BG", "URINE" }),
        new("NICU", "ВІТ новонароджених", 2, 0.25, 1.8, new[] { "ABG", "CBC", "BIO", "CRP" }),
        new("THER", "Терапія", 4, 0.02, 1.0, Therapy),
        new("ENDO", "Ендокринологія", 2.5, 0.01, 1.1, new[] { "BIO", "LIPID", "THYR", "CBC" }),
        new("GASTR", "Гастроентерологія", 2.5, 0.02, 1.1, new[] { "BIO", "CBC", "COAG", "CRP" }),
        new("NEPH", "Нефрологія", 2.5, 0.04, 1.4, new[] { "BIO", "ELEC", "CBC", "URINE" }),
        new("PULM", "Пульмонологія", 2.5, 0.03, 1.1, new[] { "CBC", "CRP", "ABG", "BIO" }),
        new("RHEUM", "Ревматологія", 1.5, 0.01, 1.0, new[] { "CBC", "CRP", "BIO", "URINE" }),
        new("HEMAT", "Гематологія", 2, 0.05, 1.6, new[] { "CBC", "COAG", "BIO" }),
        new("DERM", "Шкірно-венерологічне відділення", 1, 0.0, 0.9, new[] { "CBC", "BIO", "URINE" }),
        new("REHAB", "Реабілітаційний центр", 1.5, 0.0, 0.9, new[] { "CBC", "BIO", "LIPID" }),
        new("POLY", "Консультативна поліклініка", 9, 0.0, 0.9, new[] { "CBC", "BIO", "LIPID", "THYR", "URINE", "COAG" }, Inpatient: false)
    };

    /// <summary>Районні лікарні області як замовники (умовні назви). Час доставки — забір у районі → приймання в лабораторії.</summary>
    public static readonly HoklDistrict[] Districts =
    {
        new("RL-KHARK", "Харківський район", "Лікарня Харківського району", "Д-01/2026", 3.0, 60, 150),
        new("RL-CHUH", "Чугуївський район", "Лікарня Чугуївського району", "Д-02/2026", 1.6, 80, 200),
        new("RL-IZIUM", "Ізюмський район", "Лікарня Ізюмського району", "Д-03/2026", 1.2, 150, 320),
        new("RL-KUPI", "Куп'янський район", "Лікарня Куп'янського району", "Д-04/2026", 0.8, 170, 360),
        new("RL-LOZ", "Лозівський район", "Лікарня Лозівського району", "Д-05/2026", 1.4, 130, 260),
        new("RL-BOHO", "Богодухівський район", "Лікарня Богодухівського району", "Д-06/2026", 1.1, 90, 210),
        new("RL-BERE", "Берестинський район", "Лікарня Берестинського району", "Д-07/2026", 1.2, 110, 240)
    };

    /// <summary>Комерційні клініки й сторонні заклади-замовники (вигадані назви): комерційний прайс, договори, доставка проб власним транспортом.</summary>
    public static readonly HoklDistrict[] CommercialClinics =
    {
        new("CK-1", "Клініка 1", "Клініка 1", "К-01/2026", 2.2, 25, 70),
        new("CK-2", "Клініка 2", "Клініка 2", "К-02/2026", 1.7, 30, 80),
        new("CK-PMC", "Приватний медичний центр", "Приватний медичний центр «Лікувальний дім»", "К-03/2026", 1.3, 20, 60),
        new("CK-POLY", "Стороння поліклініка", "Поліклініка № 7 (стороння)", "К-04/2026", 1.0, 35, 90)
    };

    /// <summary>Усі клієнти-замовники: районні лікарні й комерційні клініки.</summary>
    public static readonly HoklDistrict[] AllClients = Districts.Concat(CommercialClinics).ToArray();

    public const string CommercialPriceList = "OKL-COMMERCIAL";
    public const decimal CommercialPriceFactor = 1.6m;
    public static bool IsClient(string? code) => code != null && (code.StartsWith("RL-", StringComparison.Ordinal) || code.StartsWith("CK-", StringComparison.Ordinal));
    public static bool IsCommercial(string? code) => code != null && code.StartsWith("CK-", StringComparison.Ordinal);
    /// <summary>Тип клініки за кодом замовника: РЛ — районна лікарня, CK-POLY — інший заклад, решта CK — комерційна клініка.</summary>
    public static string ClinicTypeOf(string code) => code.StartsWith("RL-", StringComparison.Ordinal) ? Entities.ClinicTypes.DistrictHospital : code == "CK-POLY" ? Entities.ClinicTypes.Other : Entities.ClinicTypes.Commercial;
    /// <summary>Ціна послуги для замовника: комерційний прайс — з націнкою (округлено до 5 грн), договірний прайс районних лікарень — без.</summary>
    public static decimal ClientPrice(decimal basePrice, string? clientCode) => IsCommercial(clientCode) ? Math.Round(basePrice * CommercialPriceFactor / 5m, 0, MidpointRounding.AwayFromZero) * 5m : basePrice;

    /// <summary>Частка направлень від районних лікарень у загальному потоці.</summary>
    public const double DistrictShare = 0.08;

    /// <summary>Парк приладів за назвами закупівель. Тип — найближча модель з каталогу ЛІС.</summary>
    public static readonly HoklAnalyzer[] Analyzers =
    {
        new("OKL-COBAS-C303", "Roche cobas pure c 303 (біохімія)", "COBAS311", "КДЛ · біохімія", LabKdl, 45),
        new("OKL-COBAS-E402", "Roche cobas pure e 402 (імунохімія)", "COBAS411", "КДЛ · імунохімія", LabKdl, 60),
        new("OKL-IMMULITE", "Siemens IMMULITE 2000", "SIEMENS", "КДЛ · імунохімія", LabKdl, 90),
        new("OKL-ABL800-URG", "Radiometer ABL800 Flex (ургентна)", "ABL80", "Ургентна лабораторія приймального", LabUrgent, 8),
        new("OKL-ABL800-ICU", "Radiometer ABL800 Flex (ВАІТ)", "ABL80", "ВАІТ хірургічна", LabUrgent, 8),
        new("OKL-EU5600", "Mindray EU-5600 (сечова станція)", "MINDRAY", "КДЛ · загальноклінічні", LabKdl, 30),
        new("OKL-HEMA", "Гематологічний аналізатор Sysmex XN", "SYSMEXXN", "КДЛ · гематологія", LabKdl, 20),
        new("OKL-COAG", "Коагулометр Sysmex CA", "SYSMEXCA600", "КДЛ · гемостаз", LabKdl, 30),
        new("OKL-VITEK2", "bioMérieux Vitek 2 Compact", "SIEMENS", "Бактеріологічна лабораторія", LabMicro, 720),
        new("OKL-BACTEC", "BD BACTEC FX", "SIEMENS", "Бактеріологічна лабораторія", LabMicro, 1440),
        new("OKL-PHOENIX", "BD Phoenix", "SIEMENS", "Бактеріологічна лабораторія", LabMicro, 720)
    };

    /// <summary>Коди каналів ABL800 для зіставлення з показниками (результат з приладу через коннектор).</summary>
    public static readonly (string Channel, string Test)[] Abl800Map =
    {
        ("pH", "PH"), ("pCO2", "PCO2"), ("pO2", "PO2"), ("cHCO3-", "HCO3"), ("cBase(Ecf)", "BE"), ("cLac", "LACTATE"),
        ("cK+", "K"), ("cNa+", "NA"), ("cCl-", "CL"), ("cCa2+", "ICA"), ("cGlu", "GLU")
    };

    /// <summary>Канали Sysmex XN — як у SYSMEX-XN-1 базової організації (db/seed/analyzers.json).</summary>
    public static readonly (string Channel, string Test)[] SysmexXnMap =
    {
        ("WBC", "WBC"), ("HGB", "HGB"), ("RBC", "RBC"), ("PLT", "PLT"), ("HCT", "HCT"), ("MCV", "MCV"), ("MCH", "MCH"), ("MCHC", "MCHC"),
        ("NEUT%", "NEUT_PCT"), ("LYMPH%", "LYMPH_PCT")
    };

    /// <summary>Канали коагулометра — як у ZONCI_XL1000E (тип SYSMEXCA600, db/seed/mis_catalog.json).</summary>
    public static readonly (string Channel, string Test)[] CoagulometerMap =
    {
        ("PT", "PT"), ("PTI", "PTI"), ("INR", "INR"), ("APTT", "APTT"), ("TT", "TT"), ("FIB", "FIBRINOGEN")
    };

    /// <summary>Канали імунохімічного модуля cobas — як у COBAS_E411 (тип COBAS411, db/seed/mis_catalog.json).</summary>
    public static readonly (string Channel, string Test)[] CobasImmunoMap =
    {
        ("TSH", "TSH"), ("FT4", "FT4"), ("TROPT", "TROP_I"), ("PSA", "PSA"), ("FPSA", "FPSA"), ("VITD", "VITD")
    };

    /// <summary>Карта каналів приладу ХОКЛ за кодом (порожня — прилад без обміну через коннектор).</summary>
    public static (string Channel, string Test)[] ChannelMapFor(string analyzerCode) => analyzerCode switch
    {
        _ when analyzerCode.StartsWith("OKL-ABL800", StringComparison.Ordinal) => Abl800Map,
        "OKL-HEMA" => SysmexXnMap,
        "OKL-COAG" => CoagulometerMap,
        "OKL-COBAS-E402" => CobasImmunoMap,
        _ => Array.Empty<(string, string)>()
    };

    /// <summary>Панелі призначень. Analyzer: URGENT — ABL800 для ургентних відділень, інакше прилад КДЛ.</summary>
    public static readonly HoklPanel[] Panels =
    {
        new("CBC", "Загальний аналіз крові", "PROF_CBC", new[] { "WBC", "RBC", "HGB", "HCT", "PLT" }, "OKL-HEMA", 120),
        new("BIO", "Біохімія базова", "PROF_BIOCHEM_BASE", new[] { "GLU", "CREAT", "UREA", "ALT", "AST", "BIL_TOT" }, "OKL-COBAS-C303", 260),
        new("ELEC", "Електроліти", "PROF_ELECTROLYTES", new[] { "K", "NA", "CL" }, "URGENT", 150),
        new("ABG", "Газ крові і лактат", "PROF_ABG", new[] { "PH", "PCO2", "PO2", "HCO3", "BE", "LACTATE" }, "URGENT", 240),
        new("COAG", "Коагулограма", "PROF_COAG", new[] { "PT", "INR", "APTT", "FIBRINOGEN" }, "OKL-COAG", 210),
        new("CRP", "С-реактивний білок", null, new[] { "CRP" }, "OKL-COBAS-C303", 110),
        new("TROP", "Тропонін I", null, new[] { "TROP_I" }, "OKL-COBAS-E402", 320),
        new("CREAT", "Креатинін перед контрастуванням", null, new[] { "CREAT" }, "OKL-COBAS-C303", 70),
        new("LIPID", "Ліпідограма", "PROF_LIPID", new[] { "CHOL", "HDL", "LDL", "TG" }, "OKL-COBAS-C303", 240),
        new("THYR", "Гормони щитоподібної залози", "PROF_THYROID", new[] { "TSH", "FT4" }, "OKL-IMMULITE", 300),
        new("BG", "Група крові і резус-фактор", null, new[] { "BLOOD_ABO", "RH_FACTOR" }, "", 180),
        new("URINE", "Загальний аналіз сечі", "PROF_URINE", new[] { "U_SG", "U_PH", "U_COLOR", "U_CLARITY", "U_PRO" }, "OKL-EU5600", 90)
    };

    /// <summary>Відділення, де електроліти й гази виконуються на ABL800 біля ліжка.</summary>
    public static readonly HashSet<string> UrgentDepartments = new() { "EMD", "ICU-S", "ICU-N", "NICU", "CARD", "XRAY" };

    public static readonly Dictionary<string, HoklNorm> Norms = new()
    {
        ["WBC"] = new(4.0, 9.0, 1.5, 30, 2), ["RBC"] = new(3.8, 5.5, null, null, 2), ["HGB"] = new(120, 160, 60, 200, 0), ["HCT"] = new(36, 48, 18, 60, 1), ["PLT"] = new(150, 400, 30, 1000, 0),
        ["GLU"] = new(3.9, 6.1, 2.5, 25, 2), ["CREAT"] = new(62, 115, null, 600, 0), ["UREA"] = new(2.5, 8.3, null, 35, 1), ["ALT"] = new(5, 40, null, null, 0), ["AST"] = new(5, 40, null, null, 0),
        ["BIL_TOT"] = new(3.4, 20.5, null, null, 1), ["K"] = new(3.5, 5.1, 2.8, 6.2, 2), ["NA"] = new(136, 145, 120, 160, 0), ["CL"] = new(98, 107, null, null, 0), ["ICA"] = new(1.15, 1.3, 0.8, 1.6, 2),
        ["PT"] = new(11, 15, null, null, 1), ["INR"] = new(0.8, 1.2, null, 5.0, 2), ["APTT"] = new(25, 36, null, 100, 1), ["FIBRINOGEN"] = new(2.0, 4.0, 1.0, null, 2),
        ["PH"] = new(7.35, 7.45, 7.2, 7.6, 2), ["PCO2"] = new(35, 45, 20, 70, 0), ["PO2"] = new(80, 100, 40, null, 0), ["HCO3"] = new(22, 26, 10, 40, 1), ["BE"] = new(-2, 2, null, null, 1),
        ["LACTATE"] = new(0.5, 2.2, null, 4.0, 1), ["CRP"] = new(0, 5, null, null, 1), ["TROP_I"] = new(0, 0.04, null, 1.0, 3),
        ["CHOL"] = new(3.0, 5.2, null, null, 2), ["HDL"] = new(1.0, 2.2, null, null, 2), ["LDL"] = new(1.5, 3.0, null, null, 2), ["TG"] = new(0.5, 1.7, null, null, 2),
        ["TSH"] = new(0.4, 4.0, null, null, 2), ["FT4"] = new(10, 22, null, null, 1), ["U_SG"] = new(1.010, 1.025, null, null, 3), ["U_PH"] = new(5.0, 7.0, null, null, 1)
    };

    public static readonly HoklStaff[] Staff =
    {
        new("admin", "Гнатюк", "Олена", "Василівна", "LAB_ADMIN", "Адміністратор ЛІС", LabKdl),
        new("head", "Савчук", "Ігор", "Петрович", "LAB_HEAD", "Завідувач КДЛ", LabKdl),
        new("doctor1", "Литвиненко", "Марина", "Олегівна", "LAB_DOCTOR", "Лікар-лаборант", LabKdl),
        new("doctor2", "Кравець", "Андрій", "Сергійович", "LAB_DOCTOR", "Лікар-лаборант ургентної лабораторії", LabUrgent),
        new("tech1", "Бойко", "Наталія", "Іванівна", "LAB_TECHNICIAN", "Лаборант ургентної лабораторії", LabUrgent),
        new("tech2", "Мороз", "Тетяна", "Миколаївна", "LAB_TECHNICIAN", "Лаборант КДЛ", LabKdl),
        new("tech3", "Ткач", "Юлія", "Андріївна", "LAB_TECHNICIAN", "Лаборант КДЛ", LabKdl),
        new("bact", "Остапенко", "Віра", "Михайлівна", "BACTERIOLOGIST", "Лікар-бактеріолог", LabMicro),
        new("registrar", "Зінченко", "Оксана", "Юріївна", "REGISTRAR", "Реєстратор приймального відділення", LabUrgent),
        new("nurse", "Поліщук", "Світлана", "Петрівна", "PHLEBOTOMIST", "Медична сестра процедурна", LabKdl),
        new("senior-nurse", "Руденко", "Галина", "Степанівна", "SENIOR_NURSE", "Старша медична сестра", LabKdl),
        new("economist", "Дмитренко", "Людмила", "Анатоліївна", "FINANCIER", "Економіст", LabKdl),
        new("epidemiologist", "Лисенко", "Олег", "Вікторович", "QUALITY_MANAGER", "Лікар-епідеміолог, менеджер якості", LabKdl),
        new("courier", "Мартинюк", "Василь", "Іванович", "COURIER", "Водій-кур'єр", Reception),
        new("path-registrar", "Гуменюк", "Ірина", "Василівна", "PATHOLOGY_REGISTRAR", "Медичний реєстратор патологоанатомічного відділення", LabPath),
        new("pathologist", "Яременко", "Віталій", "Олександрович", "PATHOLOGIST", "Лікар-патологоанатом", LabPath),
        new("pathologist2", "Соловйова", "Ганна", "Ігорівна", "PATHOLOGIST", "Лікар-патологоанатом (цитологія)", LabPath),
        new("histotech", "Кучер", "Лілія", "Миколаївна", "HISTOTECHNICIAN", "Лаборант-гістолог", LabPath)
    };

    /// <summary>Лоти реагентів: очікувана вартість закупівель з відкритих тендерів (сума / кількість упаковок = ціна упаковки).</summary>
    public static readonly HoklReagent[] Reagents =
    {
        new("OKL-R-COBAS", "Реагенти для cobas pure c 303 / e 402", "OKL-COBAS-C303", "Roche Diagnostics", "UA-2026-06-01-012252-a", 2_477_903m, 120, 800, "GLU"),
        new("OKL-R-IMMULITE", "Реагенти IMMULITE 2000", "OKL-IMMULITE", "Siemens Healthineers", "IMMULITE-2025", 605_850m, 30, 200, "TSH"),
        new("OKL-R-ABL800", "Реагенти і сенсорні касети ABL800 Flex", "OKL-ABL800-URG", "Radiometer", "ABL800-2026", 926_368m, 48, 600, "PH"),
        new("OKL-R-EU5600", "Тест-смужки H10 і реагенти EU-5600", "OKL-EU5600", "Mindray", "UA-2026-07-30-008236-a", 456_105m, 60, 1000, "U_SG"),
        new("OKL-R-VITEK", "Картки ідентифікації і чутливості Vitek 2", "OKL-VITEK2", "bioMérieux", "VITEK-2026", 264_932m, 40, 20, null),
        new("OKL-R-BACTEC", "Флакони BACTEC і панелі Phoenix", "OKL-BACTEC", "BD", "BACTEC-PHOENIX-2026", 811_649m, 80, 50, null),
        new("OKL-R-AUTOIMM", "Автоімунна панель", "OKL-IMMULITE", "—", "UA-2026-02-24-006864-a", 500_000m, 25, 96, null),
        new("OKL-R-COAG", "Реагенти для коагулометра", "OKL-COAG", "—", "COAG-2024", 180_000m, 30, 300, "PT")
    };

    public static readonly string[] MaleLast = { "Шевчук", "Коваленко", "Бондаренко", "Ткаченко", "Кравченко", "Олійник", "Шевченко", "Рибак", "Пилипенко", "Гончаренко", "Мельник", "Савченко", "Тимошенко", "Марченко", "Петренко", "Клименко", "Павленко", "Кузьменко", "Левченко", "Харченко", "Демченко", "Сидоренко", "Яковенко", "Остапчук", "Карпенко", "Литвин", "Гаврилюк", "Пономаренко", "Захарченко", "Семенко" };
    public static readonly string[] MaleFirst = { "Олександр", "Сергій", "Андрій", "Віктор", "Микола", "Іван", "Юрій", "Василь", "Петро", "Дмитро", "Олег", "Володимир", "Анатолій", "Михайло", "Роман", "Ігор", "Богдан", "Степан", "Тарас", "Євген" };
    public static readonly string[] FemaleFirst = { "Олена", "Наталія", "Тетяна", "Світлана", "Ірина", "Людмила", "Ганна", "Оксана", "Марія", "Валентина", "Галина", "Юлія", "Катерина", "Ніна", "Лариса", "Вікторія", "Інна", "Алла", "Надія", "Віра" };
    public static readonly string[] Patronymic = { "Олександр", "Сергі", "Андрі", "Віктор", "Микола", "Іван", "Юрі", "Василь", "Петр", "Дмитр", "Олег", "Володимир", "Анатолі", "Михайл", "Роман", "Ігор" };

    public static readonly string[] RejectCodes = { "HEMOLYSIS", "CLOT", "INSUFFICIENT_VOLUME", "WRONG_TUBE", "LIPEMIA", "NO_LABEL", "ID_MISMATCH" };
    public static readonly double[] RejectWeights = { 35, 20, 20, 8, 7, 5, 5 };
    public static readonly Dictionary<string, string> RejectText = new()
    {
        ["HEMOLYSIS"] = "Гемоліз", ["CLOT"] = "Згусток у пробірці", ["INSUFFICIENT_VOLUME"] = "Недостатній об'єм", ["WRONG_TUBE"] = "Невідповідність пробірки",
        ["LIPEMIA"] = "Ліпемія", ["NO_LABEL"] = "Немає штрихкоду", ["ID_MISMATCH"] = "Дані на пробірці не збігаються з направленням"
    };

    /// <summary>Мікроорганізми і локуси для посівів; профілі резистентності (частка R) за кодом антибіотика.</summary>
    public static readonly (string Organism, double Weight, Dictionary<string, double> R)[] Organisms =
    {
        ("KPNE", 26, new() { ["CTX"] = 0.78, ["CAZ"] = 0.75, ["CIP"] = 0.72, ["GEN"] = 0.55, ["AMK"] = 0.35, ["MEM"] = 0.45, ["IPM"] = 0.44, ["TZP"] = 0.70, ["SXT"] = 0.60 }),
        ("ABAU", 18, new() { ["MEM"] = 0.82, ["IPM"] = 0.80, ["CIP"] = 0.90, ["GEN"] = 0.75, ["AMK"] = 0.60, ["SXT"] = 0.55, ["TZP"] = 0.90 }),
        ("PAER", 17, new() { ["CAZ"] = 0.40, ["MEM"] = 0.45, ["IPM"] = 0.48, ["CIP"] = 0.50, ["AMK"] = 0.25, ["TZP"] = 0.42, ["GEN"] = 0.40 }),
        ("ECOL", 22, new() { ["AMP"] = 0.70, ["AMC"] = 0.45, ["CTX"] = 0.38, ["CAZ"] = 0.33, ["CIP"] = 0.42, ["GEN"] = 0.18, ["MEM"] = 0.04, ["NIT"] = 0.06, ["FOS"] = 0.05, ["SXT"] = 0.40 }),
        ("SAUR", 17, new() { ["FOX"] = 0.32, ["CIP"] = 0.30, ["GEN"] = 0.12, ["SXT"] = 0.06, ["VAN"] = 0.0, ["LZD"] = 0.0 })
    };

    public static readonly (string Locus, double Weight)[] Loci =
    {
        ("Рановий вміст", 34), ("Кров", 18), ("Бронхоальвеолярний лаваж", 17), ("Сеча", 21), ("Ліквор", 3), ("Дренажний вміст", 7)
    };
}
