// Людські назви замість службових кодів для екранів (правило B1, сухий прогін роликів 03.12.2026):
// методика результату (HEX_IFCC → «Гексокіназний IFCC»), показник-група підпоказника.
using System.Text.RegularExpressions;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public static class DisplayNames
{
    /// <summary>Службовий код: латиниця у верхньому регістрі з підкресленням (PROF_CBC, NEUT_PCT, HEX_IFCC, CRIT_HIGH).</summary>
    public static readonly Regex InternalCode = new(@"^[A-Z][A-Z0-9]*(_[A-Z0-9]+)+$", RegexOptions.Compiled);

    public static bool IsInternalCode(string? value) => !string.IsNullOrWhiteSpace(value) && InternalCode.IsMatch(value.Trim());

    /// <summary>
    /// Назви методик, що постачаються з каталогом норм (db/seed: tests.json, reference_layers.json), — коли їх немає
    /// ні в довіднику методик (lab_method_type), ні в шарі норм (lab_reference_layer.method_name).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> MethodCatalog = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["ARSENAZO"] = "Арсеназо III", ["BCG"] = "Бромкрезоловий зелений", ["BIURET"] = "Біуретовий", ["BUTYRYL"] = "Бутирилтіохоліновий",
        ["CALC"] = "Розрахунковий", ["CHOD_PAP"] = "Холестеролоксидазний CHOD-PAP", ["CLAUSS"] = "За Клауссом", ["CLIA"] = "Хемілюмінесцентний імуноаналіз",
        ["CNPG3"] = "Ферментативний CNPG3", ["COAG"] = "Коагулометричний", ["CULTURE"] = "Культуральний", ["CYTOLOGY"] = "Цитологічний",
        ["DIPSTICK"] = "Тест-смужка", ["DIRECT"] = "Прямий", ["DPD"] = "Діазометод DPD", ["ECLIA"] = "Електрохемілюмінесцентний імуноаналіз",
        ["ENZ_COLOR"] = "Ферментативний колориметричний", ["ENZYMATIC"] = "Ферментативний", ["FERROZINE"] = "Ферозиновий", ["FLOW_CYT"] = "Проточна цитометрія",
        ["GOD_PAP"] = "Глюкозооксидазний GOD-PAP", ["GPO_PAP"] = "Гліцеролфосфатоксидазний GPO-PAP", ["HEX_IFCC"] = "Гексокіназний IFCC",
        ["HISTOLOGY"] = "Гістологічний", ["HPLC"] = "Високоефективна рідинна хроматографія", ["IFCC_NAC"] = "Кінетичний IFCC з NAC",
        ["IFCC_UV"] = "Кінетичний УФ IFCC", ["IMMUNOINHIB"] = "Імуноінгібіція", ["IMMUNOTURB"] = "Імунотурбідиметричний",
        ["IMPEDANCE"] = "Імпеданс / проточна цитометрія", ["ISE"] = "Іон-селективний електрод", ["JAFFE"] = "За Яффе",
        ["LATEX_TURB"] = "Латекс-турбідиметричний", ["PETIA"] = "Латексна імунотурбідиметрія PETIA", ["PYROGALLOL"] = "Пірогалоловий червоний",
        ["SLS"] = "SLS-гемоглобіновий", ["UREASE_UV"] = "Уреазний УФ", ["URICASE"] = "Уриказний", ["UV_MOLYBDATE"] = "УФ-молібдатний",
        ["VISUAL"] = "Візуальний", ["WESTERGREN"] = "За Вестергреном", ["XYLIDYL"] = "Ксилідиловий синій"
    };

    /// <summary>
    /// Назви методик за кодами: довідник методик → назва в шарах норм → каталог. Код, для якого назви немає і який
    /// не схожий на службовий (CL-900i, miniSED), повертається як є; службовий без назви — null (екран його не показує).
    /// </summary>
    public static async Task<Dictionary<string, string?>> MethodNamesAsync(LisDbContext db, IEnumerable<string?> codes, CancellationToken ct = default)
    {
        var list = codes.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c!).Distinct(StringComparer.Ordinal).ToList();
        var result = new Dictionary<string, string?>(StringComparer.Ordinal);
        if (list.Count == 0) return result;
        var types = await db.MethodTypes.AsNoTracking().Where(m => list.Contains(m.Code) && m.Name != "").Select(m => new { m.Code, m.Name }).ToListAsync(ct);
        var layers = await db.ReferenceLayers.AsNoTracking().Where(l => l.MethodCode != null && list.Contains(l.MethodCode) && l.MethodName != null && l.MethodName != "")
            .Select(l => new { Code = l.MethodCode!, Name = l.MethodName! }).Distinct().ToListAsync(ct);
        foreach (var code in list)
        {
            // «назва», що сама є службовим кодом (у шарі норм записано HEX_IFCC), назвою не вважається
            var name = types.Where(t => t.Code == code && !IsInternalCode(t.Name)).Select(t => t.Name).FirstOrDefault()
                       ?? layers.Where(l => l.Code == code && !IsInternalCode(l.Name)).Select(l => l.Name).FirstOrDefault()
                       ?? (MethodCatalog.TryGetValue(code, out var known) ? known : null);
            result[code] = name ?? (IsInternalCode(code) ? null : code);
        }
        return result;
    }

    /// <summary>Назви показників за кодами (для показника-групи підпоказника тощо).</summary>
    public static async Task<Dictionary<string, string>> TestNamesAsync(LisDbContext db, IEnumerable<string?> codes, CancellationToken ct = default)
    {
        var list = codes.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c!).Distinct(StringComparer.Ordinal).ToList();
        if (list.Count == 0) return new Dictionary<string, string>(StringComparer.Ordinal);
        var rows = await db.Tests.AsNoTracking().Where(t => list.Contains(t.Code) && t.Name != "").Select(t => new { t.Code, t.Name }).ToListAsync(ct);
        return rows.GroupBy(r => r.Code).ToDictionary(g => g.Key, g => g.First().Name, StringComparer.Ordinal);
    }

    /// <summary>Заповнює назви методики й показника-групи в рядках робочого столу.</summary>
    public static async Task FillWorklistAsync(LisDbContext db, IReadOnlyCollection<WorklistRowDto> rows, CancellationToken ct = default)
    {
        if (rows.Count == 0) return;
        var methods = await MethodNamesAsync(db, rows.Select(r => r.MethodCode), ct);
        var groups = await TestNamesAsync(db, rows.Select(r => r.GroupCode), ct);
        foreach (var r in rows)
        {
            r.MethodName = r.MethodCode != null && methods.TryGetValue(r.MethodCode, out var m) ? m : null;
            r.GroupName = r.GroupCode != null && groups.TryGetValue(r.GroupCode, out var g) ? g : null;
        }
    }
}
