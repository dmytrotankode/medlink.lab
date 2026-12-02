// Довідники, які мають бути заповнені в кожній лабораторії (не демо-дані): політики зберігання зразків, профілі мікробіологічних приладів,
// експертні правила EUCAST, зіставлення кодів WHONET, локалізації інфекцій, додаткові breakpoints EUCAST, допустима загальна похибка (CLIA 2024).
// Кожен пакет ставиться один раз (маркер): подальші правки адміністратора не перезаписуються.
using System.Text.Json;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed;

public sealed partial class SeedService
{
    private const string TempFridge = "+2…+8 °C", TempFreezer = "−20 °C", TempRoom = "+15…+25 °C";

    /// <summary>Строки і температура зберігання зразків у біобанку за типовими лабораторними нормами (код біоматеріалу → доби, температура, примітка).</summary>
    private static readonly (string Code, int Days, string Temp, string Note)[] RetentionNorms =
    {
        ("SERUM", 7, TempFridge, "Сироватка: повторні й уточнюючі дослідження"),
        ("BM_03", 7, TempFridge, "Сироватка, гепаринізована плазма"),
        ("BM_04", 7, TempFridge, "Сироватка"),
        ("BM_05", 7, TempFridge, "Плазма"),
        ("BM_16", 7, TempFridge, "Гепаринізована плазма"),
        ("WB_EDTA", 3, TempFridge, "Цільна кров з EDTA: гематологія, повторний підрахунок"),
        ("BM_01", 3, TempFridge, "Цільна кров (капілярна)"),
        ("BM_15", 3, TempFridge, "Цільна кров венозна або капілярна"),
        ("BM_18", 3, TempFridge, "Цільна кров (венозна)"),
        ("PLASMA_CIT", 2, TempFridge, "Плазма з цитратом: коагулограма"),
        ("URINE", 2, TempFridge, "Сеча: повторне дослідження осаду й хімії"),
        ("BM_07", 2, TempFridge, "Сеча"),
        ("URINE_STERILE", 3, TempFridge, "Стерильна сеча: бактеріологічний контроль"),
        ("BM_02", 3, TempFridge, "Кал"),
        ("BM_10", 14, TempFreezer, "Ліквор: заморожується до завершення діагностики"),
        ("BM_06", 7, TempFridge, "Плевральна рідина"),
        ("BM_13", 7, TempFridge, "Випотні рідини"),
        ("BM_17", 7, TempFridge, "Перикардіальна рідина"),
        ("BM_09", 7, TempFridge, "Дренажна рідина"),
        ("BM_11", 3, TempFridge, "Харкотиння: контроль посіву"),
        ("BM_08", 30, TempRoom, "Частинки органів: у фіксуючому розчині до завершення гістологічного дослідження"),
        ("BM_12", 14, TempFreezer, "Біологічна речовина для додаткових досліджень"),
        ("BM_14", 7, TempFreezer, "Грудне молоко")
    };

    private async Task SeedReferenceDirectoriesAsync()
    {
        await SeedOncePerTenantAsync("ref.retention-policies", "Політики зберігання зразків", SeedRetentionPoliciesAsync);
        await SeedOncePerTenantAsync("ref.micro-directories", "Довідники мікробіології: прилади, правила EUCAST, WHONET", SeedMicroDirectoriesAsync);
    }

    private async Task SeedOncePerTenantAsync(string pack, string note, Func<Task> action)
    {
        var code = MarkerCode(pack);
        if (await _db.SeedMarkers.AnyAsync(m => m.Code == code)) return;
        await action();
        _db.SeedMarkers.Add(new LabSeedMarker { Code = code, Note = note, AppliedOn = DateTime.UtcNow });
        await _db.SaveChangesAsync();
    }

    private async Task SeedRetentionPoliciesAsync()
    {
        var bio = await _db.BiomaterialTypes.AsNoTracking().ToDictionaryAsync(b => b.Code, b => b.Id);
        var have = (await _db.RetentionPolicies.AsNoTracking().Where(p => p.SectionId == null).Select(p => p.BiomaterialTypeId).ToListAsync()).ToHashSet();
        foreach (var (code, days, temp, note) in RetentionNorms)
        {
            if (!bio.TryGetValue(code, out var id) || have.Contains(id)) continue;
            _db.RetentionPolicies.Add(new LabSampleRetentionPolicy { Id = SeedId("retention:" + code), SectionId = null, BiomaterialTypeId = id, RetentionDays = days, StorageTemperature = temp, Note = note, IsActive = true });
        }
        await _db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ мікробіологія
    private static readonly (string Code, string Name)[] InfectionLoci =
    {
        ("BSI", "Кровоток (сепсис, бактеріємія)"), ("UTI", "Сечовидільні шляхи"), ("LRTI", "Нижні дихальні шляхи"), ("URTI", "Верхні дихальні шляхи"),
        ("SSI", "Хірургічна рана"), ("SKIN", "Шкіра й м'які тканини"), ("CNS", "Центральна нервова система"), ("IAI", "Черевна порожнина"),
        ("GI", "Шлунково-кишковий тракт"), ("CRBSI", "Катетер-асоційована інфекція"), ("BONE", "Кістки й суглоби"), ("GEN", "Репродуктивні органи")
    };

    /// <summary>Код ЛІС → код WHONET (3 літери), скорочення диска.</summary>
    private static readonly (string Lis, string Whonet)[] WhonetOrganisms =
    {
        ("ECOL", "eco"), ("KPNE", "kpn"), ("SAUR", "sau"), ("MRSA", "sau"), ("PAER", "pae"), ("ENFA", "efa"), ("PMIR", "pmi"), ("ABAU", "aba"), ("SEPI", "sep"), ("CALB", "cal"), ("SPNE", "spn")
    };

    private static readonly (string Lis, string Whonet, string Disk)[] WhonetAntibiotics =
    {
        ("AMP", "AMP", "10"), ("AMX", "AMX", "20"), ("AMC", "AMC", "20_10"), ("TZP", "TZP", "30_6"), ("CTX", "CTX", "30"), ("CRO", "CRO", "30"), ("CAZ", "CAZ", "10"),
        ("FOX", "FOX", "30"), ("IPM", "IPM", "10"), ("MEM", "MEM", "10"), ("GEN", "GEN", "10"), ("AMK", "AMK", "30"), ("CIP", "CIP", "5"), ("LVX", "LVX", "5"),
        ("SXT", "SXT", "1.25_23.75"), ("NIT", "NIT", "100"), ("FOS", "FOS", "200"), ("VAN", "VAN", "5"), ("LZD", "LNZ", "10")
    };

    private static readonly (string Lis, string Whonet)[] WhonetSpecimens =
    {
        ("URINE", "ur"), ("URINE_STERILE", "ur"), ("BM_07", "ur"), ("WB_EDTA", "bl"), ("BM_01", "bl"), ("BM_15", "bl"), ("BM_18", "bl"), ("BM_10", "cs"), ("BM_11", "sp"), ("BM_02", "st")
    };

    private async Task SeedMicroDirectoriesAsync()
    {
        // локалізації інфекцій
        var loci = (await _db.InfectionLoci.AsNoTracking().Select(l => l.Code).ToListAsync()).ToHashSet();
        foreach (var (code, name) in InfectionLoci.Where(l => !loci.Contains(l.Code)))
            _db.InfectionLoci.Add(new LabMicroInfectionLocus { Id = SeedId("micro-locus:" + code), Code = code, Name = name, IsActive = true });

        // профілі приладів: зіставлення колонок файлу експорту з полями ЛІС
        var profiles = (await _db.MicroInstrumentProfiles.AsNoTracking().Select(p => p.Code).ToListAsync()).ToHashSet();
        void Profile(string code, string name, string vendor, string kind, string delimiter, double? minScore, params (string Field, string Header)[] columns)
        {
            if (profiles.Contains(code)) return;
            _db.MicroInstrumentProfiles.Add(new LabMicroInstrumentProfile
            {
                Id = SeedId("micro-profile:" + code), Code = code, Name = name, Vendor = vendor, DataKind = kind, Format = "CSV", Delimiter = delimiter, MinScore = minScore, IsActive = true,
                ColumnsJson = JsonSerializer.Serialize(columns.ToDictionary(c => c.Field, c => c.Header))
            });
        }
        Profile("VITEK2", "bioMérieux VITEK 2: ідентифікація й антибіотикограма", "VITEK2", "AST", ";", 0.85,
            ("barcode", "Specimen ID"), ("isolate", "Isolate Number"), ("organism", "Organism"), ("score", "Probability"), ("antibiotic", "Antibiotic"), ("mic", "MIC"), ("interpretation", "Interpretation"));
        Profile("PHOENIX", "BD Phoenix: ідентифікація й антибіотикограма", "PHOENIX", "AST", ",", null,
            ("barcode", "Sample ID"), ("isolate", "Isolate"), ("organism", "Organism ID"), ("antibiotic", "Drug"), ("mic", "MIC"), ("interpretation", "Interpretation"));
        Profile("MALDI", "Bruker MALDI Biotyper: ідентифікація", "MALDI_BIOTYPER", "ID", ";", 2.0,
            ("barcode", "Sample Name"), ("isolate", "Spot"), ("organism", "Best Match"), ("score", "Score Value"));
        Profile("BACTALERT", "BACT/ALERT: гемокультури", "BACTALERT", "BLOOD_CULTURE", ",", null,
            ("barcode", "Bottle Barcode"), ("positive", "Positive"), ("ttpHours", "Time To Positivity"));

        // зіставлення кодів WHONET (організми, антибіотики з дисками, біоматеріали)
        var maps = (await _db.MicroCodeMaps.AsNoTracking().Where(m => m.Scope == MicrobiologyExtService.WhonetScope).Select(m => m.Kind + ":" + m.LisCode).ToListAsync()).ToHashSet();
        foreach (var (lis, who) in WhonetOrganisms.Where(o => !maps.Contains("ORGANISM:" + o.Lis)))
            _db.MicroCodeMaps.Add(new LabMicroCodeMap { Id = SeedId("whonet:ORGANISM:" + lis), Scope = MicrobiologyExtService.WhonetScope, Kind = "ORGANISM", LisCode = lis, ExternalCode = who });
        foreach (var (lis, who, disk) in WhonetAntibiotics.Where(a => !maps.Contains("ANTIBIOTIC:" + a.Lis)))
            _db.MicroCodeMaps.Add(new LabMicroCodeMap { Id = SeedId("whonet:ANTIBIOTIC:" + lis), Scope = MicrobiologyExtService.WhonetScope, Kind = "ANTIBIOTIC", LisCode = lis, ExternalCode = who, DiskContent = disk });
        foreach (var (lis, who) in WhonetSpecimens.Where(s => !maps.Contains("SPECIMEN:" + s.Lis)))
            _db.MicroCodeMaps.Add(new LabMicroCodeMap { Id = SeedId("whonet:SPECIMEN:" + lis), Scope = MicrobiologyExtService.WhonetScope, Kind = "SPECIMEN", LisCode = lis, ExternalCode = who });

        // зіставлення кодів приладів: назви організмів у файлах приладів → код ЛІС
        var instrumentMaps = new (string Scope, string External, string Lis)[]
        {
            ("VITEK2", "Escherichia coli", "ECOL"), ("VITEK2", "Klebsiella pneumoniae ssp pneumoniae", "KPNE"), ("VITEK2", "Staphylococcus aureus", "SAUR"), ("VITEK2", "Pseudomonas aeruginosa", "PAER"),
            ("VITEK2", "Enterococcus faecalis", "ENFA"), ("VITEK2", "Proteus mirabilis", "PMIR"), ("VITEK2", "Acinetobacter baumannii", "ABAU"), ("VITEK2", "Staphylococcus epidermidis", "SEPI"),
            ("PHOENIX", "Escherichia coli", "ECOL"), ("PHOENIX", "Klebsiella pneumoniae", "KPNE"), ("PHOENIX", "Staphylococcus aureus", "SAUR"), ("PHOENIX", "Pseudomonas aeruginosa", "PAER"),
            ("PHOENIX", "Enterococcus faecalis", "ENFA"), ("MALDI", "Escherichia coli", "ECOL"), ("MALDI", "Klebsiella pneumoniae", "KPNE"), ("MALDI", "Staphylococcus aureus", "SAUR"),
            ("MALDI", "Pseudomonas aeruginosa", "PAER"), ("MALDI", "Enterococcus faecalis", "ENFA"), ("MALDI", "Candida albicans", "CALB")
        };
        foreach (var (scope, ext, lis) in instrumentMaps)
            _db.MicroCodeMaps.Add(new LabMicroCodeMap { Id = SeedId($"instrument-map:{scope}:{ext}"), Scope = scope, Kind = "ORGANISM", LisCode = lis, ExternalCode = ext });

        // експертні правила EUCAST: стартовий набір + природна стійкість окремих груп
        var rules = (await _db.ExpertRules.AsNoTracking().Select(r => r.Code).ToListAsync()).ToHashSet();
        var all = MicroRulesEngine.EucastStarter().Concat(ExtraEucastRules()).Where(r => !rules.Contains(r.Code)).ToList();
        foreach (var r in all) { r.Id = SeedId("expert-rule:" + r.Code); _db.ExpertRules.Add(r); }
        await _db.SaveChangesAsync();

        // додаткові клінічні breakpoints EUCAST v14.0 для типових пар «мікроорганізм — антибіотик»
        var orgs = await _db.Organisms.AsNoTracking().ToDictionaryAsync(o => o.Code, o => o.Id);
        var abs = await _db.Antibiotics.AsNoTracking().ToDictionaryAsync(a => a.Code, a => a.Id);
        var existing = (await _db.EucastBreakpoints.AsNoTracking().Select(b => b.OrganismId + ":" + b.AntibioticId).ToListAsync()).ToHashSet();
        foreach (var b in ExtraBreakpoints)
        {
            if (!orgs.TryGetValue(b.Organism, out var oid) || !abs.TryGetValue(b.Antibiotic, out var aid) || existing.Contains(oid + ":" + aid)) continue;
            _db.EucastBreakpoints.Add(new LabEucastBreakpoint
            {
                Id = SeedId($"bp:{oid}:{aid}:v14.0_2024"), OrganismId = oid, AntibioticId = aid, EucastVersion = "v14.0_2024",
                MicSusceptibleLe = b.MicS, MicResistantGt = b.MicR, ZoneSusceptibleGe = b.ZoneS, ZoneResistantLt = b.ZoneR,
                GuidanceNotes = $"{b.Organism} / {b.Antibiotic} (EUCAST v14.0): МІК S ≤{b.MicS} / R >{b.MicR} мг/л" + (b.ZoneS.HasValue ? $"; зона S ≥{b.ZoneS} / R <{b.ZoneR} мм" : "")
            });
        }
        await _db.SaveChangesAsync();
    }

    private sealed record Bp(string Organism, string Antibiotic, double? MicS, double? MicR, double? ZoneS, double? ZoneR);

    private static readonly Bp[] ExtraBreakpoints =
    {
        new("ECOL", "AMK", 8, 8, 18, 18), new("ECOL", "TZP", 8, 8, 20, 20), new("ECOL", "IPM", 2, 4, 22, 16), new("ECOL", "AMP", 8, 8, 14, 14), new("ECOL", "LVX", 0.5, 1, 23, 19),
        new("KPNE", "GEN", 2, 2, 17, 17), new("KPNE", "AMK", 8, 8, 18, 18), new("KPNE", "TZP", 8, 8, 20, 20), new("KPNE", "IPM", 2, 4, 22, 16), new("KPNE", "CAZ", 1, 4, 22, 19),
        new("KPNE", "SXT", 2, 4, 14, 11), new("KPNE", "AMC", 8, 8, 19, 19),
        new("PAER", "TZP", 0.001, 16, 50, 18), new("PAER", "CIP", 0.001, 0.5, 50, 26), new("PAER", "IPM", 0.001, 4, 50, 20),
        new("SAUR", "SXT", 2, 4, 17, 14), new("SAUR", "CIP", 0.001, 2, 50, 17),
        new("ENFA", "LZD", 4, 4, 21, 21), new("ABAU", "MEM", 2, 8, 21, 15), new("ABAU", "AMK", 8, 8, 18, 18)
    };

    private static IEnumerable<LabMicroExpertRule> ExtraEucastRules() => new[]
    {
        new LabMicroExpertRule { Code = "EUCAST-IR-KPNE-AMX", Name = "Природна стійкість Klebsiella pneumoniae до амінопеніцилінів", OrganismCodes = "KPNE", Action = "SET_R", TargetAntibioticCodes = "AMX,AMP",
            InferUntested = true, Comment = "Природна стійкість (EUCAST Intrinsic Resistance).", Priority = 20 },
        new LabMicroExpertRule { Code = "EUCAST-IR-PMIR-NIT", Name = "Природна стійкість Proteus mirabilis до нітрофурантоїну", OrganismCodes = "PMIR", Action = "SET_R", TargetAntibioticCodes = "NIT",
            InferUntested = true, Comment = "Природна стійкість (EUCAST Intrinsic Resistance).", Priority = 20 },
        new LabMicroExpertRule { Code = "EUCAST-IR-PAE-NIT", Name = "Природна стійкість P. aeruginosa до нітрофурантоїну", OrganismGroup = "PSEUDOMONAS", Action = "SET_R", TargetAntibioticCodes = "NIT,VAN,LZD",
            InferUntested = true, Comment = "Природна стійкість (EUCAST Intrinsic Resistance).", Priority = 20 },
        new LabMicroExpertRule { Code = "EUCAST-IR-ABAU", Name = "Природна стійкість Acinetobacter до амінопеніцилінів, цефотаксиму, глікопептидів", OrganismGroup = "ACINETOBACTER", Action = "SET_R",
            TargetAntibioticCodes = "AMX,AMP,AMC,CTX,CRO,VAN,LZD,FOS", InferUntested = true, Comment = "Природна стійкість (EUCAST Intrinsic Resistance).", Priority = 20 },
        new LabMicroExpertRule { Code = "EUCAST-IR-ENFA-AG", Name = "Ентерококи: аміноглікозиди лише в синергізмі", OrganismGroup = "ENTEROCOCCUS", Action = "ADD_COMMENT", TargetAntibioticCodes = "GEN,AMK",
            Comment = "Природна стійкість низького рівня: аміноглікозиди без β-лактаму неефективні, потрібен тест на високий рівень стійкості.", Priority = 25 },
        new LabMicroExpertRule { Code = "EUCAST-IR-SXT-ENT", Name = "Ентерококи: природна стійкість до ко-тримоксазолу", OrganismGroup = "ENTEROCOCCUS", Action = "SET_R", TargetAntibioticCodes = "SXT", InferUntested = true,
            Comment = "Природна стійкість (EUCAST Intrinsic Resistance).", Priority = 20 }
    };

    // ------------------------------------------------------------------ ВКЯ: допустима загальна похибка
    /// <summary>Викликається після каталогів показників (MIS/біохімія): TEa додається лише для показників, що вже є, і лише там, де чинного значення ще немає.</summary>
    public async Task SeedQcTeaAsync()
    {
        var codes = (await _db.Tests.AsNoTracking().Select(t => t.Code).ToListAsync()).ToHashSet();
        var have = (await _db.QcTea.AsNoTracking().Where(t => t.ValidTo == null && t.AnalyzerId == null).Select(t => t.TestCode).ToListAsync()).ToHashSet();
        var now = DateTime.UtcNow;
        foreach (var (code, pct, abs, unit) in QcQualityService.Clia2024)
        {
            if (!codes.Contains(code) || have.Contains(code)) continue;
            _db.QcTea.Add(new LabQcTea
            {
                Id = SeedId("qc-tea:" + code), TestCode = code, TeaPct = pct, TeaAbs = abs, Unit = unit, Source = TeaSources.Clia2024, ValidFrom = now, ApprovedAt = now,
                ApprovedByName = "Довідник CLIA 2024", Comment = "Довідник CLIA 2024"
            });
        }
        await _db.SaveChangesAsync();
    }
}
