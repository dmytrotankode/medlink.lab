// Мікробіологія: категорії EUCAST із ATU й ECOFF (FR-MIC-012) і рушій експертних правил EUCAST (FR-MIC-010).
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public static class MicroCategories
{
    public const string Atu = "ATU", Wt = "WT", Nwt = "NWT";
    public static readonly string[] All = { "S", "I", "R", Atu, Wt, Nwt };

    public static string Label(string? c) => c switch
    {
        "S" => "S — чутливий (стандартний режим дозування)", "I" => "I — чутливий при збільшеній експозиції", "R" => "R — резистентний",
        Atu => "ATU — зона технічної невизначеності, потребує перевірки", Wt => "WT — дикий тип (≤ ECOFF)", Nwt => "NWT — не дикий тип (> ECOFF)", _ => c ?? ""
    };

    /// <summary>
    /// Категорія за EUCAST: природна стійкість → R; значення в ATU → «ATU» (без автоматичної S/I/R); клінічні breakpoints → S/I/R;
    /// без клінічних, але з ECOFF → WT/NWT; інакше — «» (потрібна ручна інтерпретація). Категорія SDD (CLSI) не підтримується (FR-MIC-014).
    /// </summary>
    public static (string Category, bool IsAtu) Interpret(LabEucastBreakpoint bp, string organismCode, string antibioticCode, double? zoneMm, double? mic)
    {
        if (bp.IntrinsicResistance) return ("R", false);
        if (mic.HasValue && !string.IsNullOrWhiteSpace(bp.AtuMicValues))
        {
            var atu = bp.AtuMicValues.Split(new[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(v => double.TryParse(v.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : double.NaN);
            if (atu.Any(v => Math.Abs(v - mic.Value) < 1e-9)) return (Atu, true);
        }
        if (!mic.HasValue && zoneMm.HasValue && bp.AtuZoneLow.HasValue && bp.AtuZoneHigh.HasValue && zoneMm >= bp.AtuZoneLow && zoneMm <= bp.AtuZoneHigh) return (Atu, true);
        var clinical = EucastInterpreter.Interpret(new EucastBreakpointInput
        {
            OrganismCode = organismCode, AntibioticCode = antibioticCode, MicSusceptibleLe = bp.MicSusceptibleLe, MicResistantGt = bp.MicResistantGt,
            ZoneSusceptibleGe = bp.ZoneSusceptibleGe, ZoneResistantLt = bp.ZoneResistantLt
        }, zoneMm, mic);
        if (clinical.Length > 0) return (clinical, false);
        if (mic.HasValue && bp.EcoffMic.HasValue) return (mic.Value <= bp.EcoffMic.Value ? Wt : Nwt, false);
        if (zoneMm.HasValue && bp.EcoffZone.HasValue) return (zoneMm.Value >= bp.EcoffZone.Value ? Wt : Nwt, false);
        return ("", false);
    }
}

public static class MicroRulesEngine
{
    public const string InferredMethod = "INFERRED";
    public static readonly string[] Actions = { "SET_R", "SET_CATEGORY", "ADD_COMMENT", "HIDE" };
    public static readonly string[] Groups = { "STAPH_AUREUS", "ENTEROBACTERALES", "ENTEROCOCCUS", "PSEUDOMONAS", "ACINETOBACTER", "GRAM_POSITIVE", "GRAM_NEGATIVE", "ANY" };

    private static readonly string[] EnterobacteralesCodes = { "ECOL", "KPNE", "KOXY", "PMIR", "ENTC", "ECLO", "SMAR", "CFRE", "SALM", "SHIG", "PROT" };
    private static readonly string[] EnterobacteralesGenera = { "escherichia", "klebsiella", "proteus", "enterobacter", "citrobacter", "serratia", "salmonella", "shigella", "morganella", "providencia" };

    public static bool MatchesGroup(string? group, LabMicroOrganism o)
    {
        var code = o.Code.ToUpperInvariant();
        var latin = (o.LatinName ?? "").ToLowerInvariant();
        var gram = (o.GramStain ?? "").ToUpperInvariant();
        return (group ?? "ANY").ToUpperInvariant() switch
        {
            "STAPH_AUREUS" => code is "SAUR" or "MRSA" || latin.Contains("staphylococcus aureus"),
            "ENTEROBACTERALES" => EnterobacteralesCodes.Contains(code) || EnterobacteralesGenera.Any(latin.Contains),
            "ENTEROCOCCUS" => code.StartsWith("EFA") || code.StartsWith("EFM") || latin.Contains("enterococcus"),
            "PSEUDOMONAS" => code == "PAER" || latin.Contains("pseudomonas"),
            "ACINETOBACTER" => code == "ABAU" || latin.Contains("acinetobacter"),
            "GRAM_POSITIVE" => gram.Contains("POS") || gram == "+",
            "GRAM_NEGATIVE" => gram.Contains("NEG") || gram == "-",
            _ => true
        };
    }

    private static List<string> Codes(string? csv) => (csv ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(c => c.ToUpperInvariant()).ToList();

    /// <summary>
    /// Застосування активних експертних правил до ізоляту. Спершу всі рядки повертаються до категорії за breakpoints (RawInterpretation),
    /// виведені правилами (INFERRED) рядки перестворюються; рядки з ручною інтерпретацією лікаря та зі скасованим правилом не змінюються.
    /// Умови перевіряються за «сирими» категоріями і фенотипами (MRSA, ESBL, CRE, VRE). Повертає коди застосованих правил.
    /// </summary>
    public static async Task<List<string>> ApplyAsync(LisDbContext db, string isolateId)
    {
        var isolate = await db.Isolates.Include(i => i.Organism).Include(i => i.Susceptibilities).ThenInclude(s => s.Antibiotic).FirstAsync(i => i.Id == isolateId);
        var organism = isolate.Organism!;
        // 1) скидання попереднього застосування
        foreach (var s in isolate.Susceptibilities.Where(s => s.Method == InferredMethod && !s.RuleCancelled).ToList())
        {
            isolate.Susceptibilities.Remove(s);
            db.Susceptibilities.Remove(s);
        }
        foreach (var s in isolate.Susceptibilities.Where(s => !s.RuleCancelled))
        {
            if (s.RawInterpretation != null && s.OverriddenById == null) s.Interpretation = s.RawInterpretation;
            s.AppliedRuleCode = null; s.RuleComment = null; s.HiddenOnReport = false;
        }
        var raw = isolate.Susceptibilities.Where(s => s.Method != InferredMethod)
            .Select(s => new SusceptibilityObservation { AntibioticCode = s.Antibiotic?.Code ?? "", Interpretation = s.RawInterpretation ?? s.Interpretation }).ToList();
        var phenotypes = EucastInterpreter.DetectPhenotypes(organism.Code, organism.LatinName, raw).Select(p => p.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (organism.Code.Equals("MRSA", StringComparison.OrdinalIgnoreCase)) phenotypes.Add("MRSA");

        var rules = await db.ExpertRules.AsNoTracking().Where(r => r.IsActive && r.RecordState != RecordStates.Deleted).OrderBy(r => r.Priority).ThenBy(r => r.Code).ToListAsync();
        var antibiotics = await db.Antibiotics.ToDictionaryAsync(a => a.Code.ToUpper(), a => a); // відстежувані: ті самі екземпляри, що й у навігаціях ізоляту
        var applied = new List<string>();
        foreach (var rule in rules)
        {
            var orgCodes = Codes(rule.OrganismCodes);
            if (orgCodes.Count > 0 ? !orgCodes.Contains(organism.Code.ToUpperInvariant()) : !MatchesGroup(rule.OrganismGroup, organism)) continue;
            if (!string.IsNullOrWhiteSpace(rule.ConditionPhenotype) && !phenotypes.Contains(rule.ConditionPhenotype.Trim())) continue;
            if (!string.IsNullOrWhiteSpace(rule.ConditionAntibioticCode))
            {
                var cond = rule.ConditionAntibioticCode.Trim();
                var want = (rule.ConditionInterpretation ?? "R").Trim().ToUpperInvariant();
                if (!raw.Any(o => o.AntibioticCode.Equals(cond, StringComparison.OrdinalIgnoreCase) && o.Interpretation == want)) continue;
            }
            var hit = false;
            foreach (var code in Codes(rule.TargetAntibioticCodes))
            {
                var row = isolate.Susceptibilities.FirstOrDefault(s => (s.Antibiotic?.Code ?? "").Equals(code, StringComparison.OrdinalIgnoreCase));
                if (row == null)
                {
                    if (!rule.InferUntested || rule.Action is not ("SET_R" or "SET_CATEGORY") || !antibiotics.TryGetValue(code, out var ab)) continue;
                    row = new LabSusceptibilityResult { IsolateId = isolate.Id, AntibioticId = ab.Id, Antibiotic = ab, Method = InferredMethod, Interpretation = "" };
                    isolate.Susceptibilities.Add(row);
                }
                if (row.RuleCancelled || row.OverriddenById != null) continue;
                switch (rule.Action)
                {
                    case "SET_R": row.Interpretation = "R"; break;
                    case "SET_CATEGORY": row.Interpretation = (rule.TargetCategory ?? "R").Trim().ToUpperInvariant(); break;
                    case "HIDE": row.HiddenOnReport = true; break;
                }
                if (rule.Action is "SET_R" or "SET_CATEGORY" && row.Method == InferredMethod) row.IsIntrinsicResistance = row.Interpretation == "R" && rule.ConditionAntibioticCode == null && rule.ConditionPhenotype == null;
                row.AppliedRuleCode = rule.Code;
                if (!string.IsNullOrWhiteSpace(rule.Comment)) row.RuleComment = row.RuleComment == null ? rule.Comment : row.RuleComment + " " + rule.Comment;
                hit = true;
            }
            if (hit) applied.Add(rule.Code);
        }
        // фенотипи — за підсумковими категоріями
        var final = isolate.Susceptibilities.Select(s => new SusceptibilityObservation { AntibioticCode = s.Antibiotic?.Code ?? "", Interpretation = s.Interpretation });
        var ph = EucastInterpreter.DetectPhenotypes(organism.Code, organism.LatinName, final).Select(p => p.Code).ToList();
        isolate.ResistancePhenotypes = ph.Count == 0 ? null : string.Join(",", ph);
        await db.SaveChangesAsync();
        return applied;
    }

    /// <summary>Стартовий набір правил EUCAST Expert Rules v3.2 / Intrinsic Resistance (довідкові дані, а не демо): завантажується на вимогу адміністратора.</summary>
    public static IEnumerable<LabMicroExpertRule> EucastStarter() => new[]
    {
        new LabMicroExpertRule { Code = "EUCAST-SA-01", Name = "S. aureus, стійкий до цефокситину (MRSA) → стійкий до β-лактамів, крім цефтароліну/цефтобіпролу", OrganismGroup = "STAPH_AUREUS",
            ConditionAntibioticCode = "FOX", ConditionInterpretation = "R", Action = "SET_R", TargetAntibioticCodes = "OXA,AMX,AMP,AMC,TZP,CTX,CRO,CAZ,FEP,MEM,IPM",
            Comment = "Експертне правило EUCAST: MRSA стійкий до всіх β-лактамів, крім цефтароліну та цефтобіпролу.", Priority = 10 },
        new LabMicroExpertRule { Code = "EUCAST-SA-02", Name = "Фенотип MRSA → стійкий до β-лактамів", OrganismGroup = "STAPH_AUREUS", ConditionPhenotype = "MRSA",
            Action = "SET_R", TargetAntibioticCodes = "OXA,AMX,AMP,AMC,TZP,CTX,CRO,CAZ,FEP,MEM,IPM", Comment = "Експертне правило EUCAST: MRSA стійкий до всіх β-лактамів, крім цефтароліну та цефтобіпролу.", Priority = 11 },
        new LabMicroExpertRule { Code = "EUCAST-IR-ENT-VAN", Name = "Природна стійкість Enterobacterales до глікопептидів і лінезоліду", OrganismGroup = "ENTEROBACTERALES",
            Action = "SET_R", TargetAntibioticCodes = "VAN,LZD", InferUntested = true, Comment = "Природна стійкість (EUCAST Intrinsic Resistance).", Priority = 20 },
        new LabMicroExpertRule { Code = "EUCAST-IR-EFA-CEPH", Name = "Природна стійкість ентерококів до цефалоспоринів", OrganismGroup = "ENTEROCOCCUS",
            Action = "SET_R", TargetAntibioticCodes = "CTX,CRO,CAZ,FEP", InferUntested = true, Comment = "Природна стійкість (EUCAST Intrinsic Resistance).", Priority = 20 },
        new LabMicroExpertRule { Code = "EUCAST-IR-PAE", Name = "Природна стійкість P. aeruginosa до амінопеніцилінів і цефотаксиму/цефтріаксону", OrganismGroup = "PSEUDOMONAS",
            Action = "SET_R", TargetAntibioticCodes = "AMX,AMP,AMC,CTX,CRO,SXT", InferUntested = true, Comment = "Природна стійкість (EUCAST Intrinsic Resistance).", Priority = 20 },
        new LabMicroExpertRule { Code = "EUCAST-ESBL-01", Name = "ESBL-продуцент: коментар до цефалоспоринів", OrganismGroup = "ENTEROBACTERALES", ConditionPhenotype = "ESBL",
            Action = "ADD_COMMENT", TargetAntibioticCodes = "CTX,CRO,CAZ,FEP", Comment = "Продуцент ESBL: застосування цефалоспоринів обмежене, препарати вибору — карбапенеми.", Priority = 30 }
    };
}
