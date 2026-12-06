// =============================================================================
// Лічильник лейкоцитарної формули й шаблони підрахунку (ТЗ 28.9, FR-TL-008…011).
//   • DifferentialCounter — логіка клавіатурного лічильника (та сама, що в UI utils/differentialCounter.js): клавіша → клітина,
//     Backspace — скасувати останню клітину, ціль 100/200/400 → сигнал завершення й блокування (крім Backspace), сигнал кожні 50;
//   • шаблони: типові (лейкоцитарна формула, формула при лейкозах, мієлограма 500, ретикулоцити на 1000) + власні шаблони лабораторії
//     (lab_counting_template; власний шаблон із тим самим кодом заміняє типовий);
//   • збереження підрахунку: % (до цілого) і абсолютні значення % × WBC / 100 у показники формули замовлення через єдиний конвеєр,
//     коментар «ручний підрахунок» + морфологія; попередній підрахунок лишається в історії (lab_differential_count, lab_result_history).
// =============================================================================
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

/// <summary>Стан клавіатурного лічильника. Події: TICK (клітина), FIFTY (кожні 50), DONE (ціль), LOCKED (натискання після цілі), UNDO, UNKNOWN_KEY, FINISH.</summary>
public sealed class DifferentialCounter
{
    public const string Backspace = "Backspace", Enter = "Enter";
    private readonly Dictionary<string, CountingCell> _byKey;
    private readonly Dictionary<string, CountingCell> _byCode;
    private readonly Stack<string> _history = new();

    public int Target { get; }
    public Dictionary<string, int> Counts { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Events { get; } = new();
    public string? LastChanged { get; private set; }
    public bool Finished { get; private set; }

    public DifferentialCounter(IEnumerable<CountingCell> cells, int target, IDictionary<string, string>? layout = null)
    {
        var list = cells.ToList();
        Target = target;
        _byCode = list.ToDictionary(c => c.Code, StringComparer.OrdinalIgnoreCase);
        // розкладка користувача: клавіша → код клітини (заміняє клавіші шаблону для вказаних клітин)
        var keys = list.ToDictionary(c => c.Code, c => c.Key, StringComparer.OrdinalIgnoreCase);
        if (layout != null)
            foreach (var kv in layout)
            {
                if (!_byCode.ContainsKey(kv.Value)) throw ValidationException.Field("layout", $"Клітини {kv.Value} немає в шаблоні");
                foreach (var other in keys.Where(k => k.Value == kv.Key && !k.Key.Equals(kv.Value, StringComparison.OrdinalIgnoreCase)).Select(k => k.Key).ToList()) keys[other] = "";
                keys[kv.Value] = kv.Key;
            }
        _byKey = new Dictionary<string, CountingCell>(StringComparer.Ordinal);
        foreach (var kv in keys.Where(k => !string.IsNullOrEmpty(k.Value)))
        {
            if (_byKey.ContainsKey(kv.Value)) throw ValidationException.Field("layout", $"Клавіша «{kv.Value}» призначена двом клітинам");
            _byKey[kv.Value] = _byCode[kv.Key];
        }
        foreach (var c in list) Counts[c.Code] = 0;
    }

    /// <summary>Сума клітин, що входять у формулу (без «поза сумою», напр. нормобластів).</summary>
    public int Total => _byCode.Values.Where(c => !c.ExcludedFromTotal).Sum(c => Counts[c.Code]);
    public bool Locked => Total >= Target;

    public string Press(string key)
    {
        if (key == Backspace)
        {
            if (_history.Count == 0) return Emit("NOTHING_TO_UNDO");
            var code = _history.Pop();
            Counts[code]--;
            LastChanged = code;
            return Emit("UNDO");
        }
        if (key == Enter) { Finished = true; return Emit("FINISH"); }
        if (!_byKey.TryGetValue(key, out var cell)) return Emit("UNKNOWN_KEY");
        if (Locked) return Emit("LOCKED");
        Counts[cell.Code]++;
        _history.Push(cell.Code);
        LastChanged = cell.Code;
        if (cell.ExcludedFromTotal) return Emit("TICK");
        var total = Total;
        if (total >= Target) return Emit("DONE");
        return Emit(total % 50 == 0 ? "FIFTY" : "TICK");
    }

    private string Emit(string e) { Events.Add(e); return e; }

    /// <summary>Відсоток клітини: від порахованої суми (для «поза сумою» — на 100 клітин формули).</summary>
    public double Percent(string code) => Total == 0 ? 0 : Counts[code] * 100.0 / Total;
}

public sealed class CountingTemplateRequest
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? AppliesTo { get; set; }
    public int DefaultTarget { get; set; } = 100;
    public string? AllowedTargets { get; set; }
    public List<CountingCell> Cells { get; set; } = new();
    public List<string>? Morphology { get; set; }
    public string? WbcTestCode { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class CounterReplayRequest
{
    public List<string> Keys { get; set; } = new();
    public int? Target { get; set; }
    public Dictionary<string, string>? Layout { get; set; }
}

public sealed class DifferentialSaveRequest
{
    public string OrderId { get; set; } = "";
    public string? OrderTestId { get; set; }
    public string TemplateCode { get; set; } = "";
    public int? Target { get; set; }
    /// <summary>Кількість клітин за кодом (якщо не передано keys).</summary>
    public Dictionary<string, int>? Counts { get; set; }
    /// <summary>Послідовність натискань (сервер повторює її тим самим лічильником).</summary>
    public List<string>? Keys { get; set; }
    public Dictionary<string, string>? Layout { get; set; }
    public List<string>? Morphology { get; set; }
    public string? Comment { get; set; }
}

public sealed class CountingService
{
    public const string ManualCountPrefix = "Ручний підрахунок";
    private static readonly Regex CodeRx = new("^[A-Z0-9_\\-]{1,32}$", RegexOptions.Compiled);
    private static readonly string[] ReservedKeys = { DifferentialCounter.Backspace, DifferentialCounter.Enter };
    private readonly LisDbContext _db;
    private readonly IRolePolicy _policy;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly ResultPipelineService _pipeline;

    public CountingService(LisDbContext db, IRolePolicy policy, IAuditService audit, ICurrentEmployee current, ResultPipelineService pipeline)
    { _db = db; _policy = policy; _audit = audit; _current = current; _pipeline = pipeline; }

    // ------------------------------------------------------------------ типові шаблони
    private static CountingCell C(string code, string name, string key, string? pct, string? abs = null, bool excluded = false) =>
        new() { Code = code, Name = name, Key = key, PercentTestCode = pct, AbsoluteTestCode = abs, ExcludedFromTotal = excluded };

    private static readonly string[] BloodMorphology =
        { "Анізоцитоз", "Пойкілоцитоз", "Токсична зернистість нейтрофілів", "Гіперсегментація нейтрофілів", "Тромбоцитарні агрегати", "Поліхроматофілія", "Мішенеподібні еритроцити" };

    /// <summary>Типові шаблони (довідник за замовчуванням; власний шаблон лабораторії з тим самим кодом має пріоритет).</summary>
    public static readonly IReadOnlyList<LabCountingTemplate> BuiltIn = new List<LabCountingTemplate>
    {
        Tpl("LEUKO_FORMULA", "Лейкоцитарна формула", "LEUKO_FORMULA,WBC_DIFF,DIFF,CBC,WBC", 100, "100,200,400", 10, new[]
        {
            C("BAND", "Паличкоядерні нейтрофіли", "1", "NEUT_BAND_PCT,NEUT_PCT", "NEUT_BAND_ABS,NEUT_ABS"),
            C("SEG", "Сегментоядерні нейтрофіли", "2", "NEUT_SEG_PCT,NEUT_PCT", "NEUT_SEG_ABS,NEUT_ABS"),
            C("EOS", "Еозинофіли", "3", "EOS_PCT", "EOS_ABS"),
            C("BASO", "Базофіли", "4", "BASO_PCT", "BASO_ABS"),
            C("LYMPH", "Лімфоцити", "5", "LYMPH_PCT", "LYMPH_ABS"),
            C("MONO", "Моноцити", "6", "MONO_PCT", "MONO_ABS"),
            C("MYELO", "Мієлоцити", "7", "MYELO_PCT"),
            C("METAMYELO", "Метамієлоцити", "8", "METAMYELO_PCT"),
            C("BLAST", "Бласти", "9", "BLAST_PCT"),
            C("PLASMA", "Плазматичні клітини", "0", "PLASMA_PCT"),
            C("ATYP_LYMPH", "Атипові (реактивні) лімфоцити", "/", "ATYP_LYMPH_PCT"),
            C("NRBC", "Нормобласти (на 100 лейкоцитів)", "*", "NRBC", excluded: true)
        }, BloodMorphology),
        Tpl("LEUKEMIA_FORMULA", "Формула при лейкозах (з бластами)", "LEUKEMIA_FORMULA,LEUKO_FORMULA,WBC_DIFF", 200, "100,200,400", 20, new[]
        {
            C("BLAST", "Бласти", "1", "BLAST_PCT", "BLAST_ABS"),
            C("PROMYELO", "Промієлоцити", "2", "PROMYELO_PCT"),
            C("MYELO", "Мієлоцити", "3", "MYELO_PCT"),
            C("METAMYELO", "Метамієлоцити", "4", "METAMYELO_PCT"),
            C("BAND", "Паличкоядерні нейтрофіли", "5", "NEUT_BAND_PCT,NEUT_PCT", "NEUT_ABS"),
            C("SEG", "Сегментоядерні нейтрофіли", "6", "NEUT_SEG_PCT,NEUT_PCT", "NEUT_ABS"),
            C("EOS", "Еозинофіли", "7", "EOS_PCT", "EOS_ABS"),
            C("BASO", "Базофіли", "8", "BASO_PCT", "BASO_ABS"),
            C("LYMPH", "Лімфоцити", "9", "LYMPH_PCT", "LYMPH_ABS"),
            C("MONO", "Моноцити", "0", "MONO_PCT", "MONO_ABS"),
            C("NRBC", "Нормобласти (на 100 лейкоцитів)", "*", "NRBC", excluded: true)
        }, BloodMorphology),
        Tpl("MYELOGRAM", "Мієлограма", "MYELOGRAM,BONE_MARROW", 500, "500,1000", 30, new[]
        {
            C("BLAST", "Бласти", "1", "MG_BLAST_PCT"),
            C("PROMYELO", "Промієлоцити", "2", "MG_PROMYELO_PCT"),
            C("MYELO", "Мієлоцити нейтрофільні", "3", "MG_MYELO_PCT"),
            C("METAMYELO", "Метамієлоцити нейтрофільні", "4", "MG_METAMYELO_PCT"),
            C("BAND", "Паличкоядерні нейтрофіли", "5", "MG_BAND_PCT"),
            C("SEG", "Сегментоядерні нейтрофіли", "6", "MG_SEG_PCT"),
            C("EOS", "Еозинофіли (усіх генерацій)", "7", "MG_EOS_PCT"),
            C("BASO", "Базофіли", "8", "MG_BASO_PCT"),
            C("LYMPH", "Лімфоцити", "9", "MG_LYMPH_PCT"),
            C("MONO", "Моноцити", "0", "MG_MONO_PCT"),
            C("PLASMA", "Плазматичні клітини", "/", "MG_PLASMA_PCT"),
            C("ERYTHRO", "Еритрокаріоцити", "*", "MG_ERYTHRO_PCT"),
            C("MEGA", "Мегакаріоцити", "-", "MG_MEGA_PCT"),
            C("RETIC_CELL", "Ретикулярні клітини", "+", "MG_RETIC_CELL_PCT")
        }, new[] { "Мегакаріоцитарний росток збережений", "Ознаки дисплазії", "Мегалобластоїдність" }),
        Tpl("RETIC_1000", "Ретикулоцити на 1000 еритроцитів", "RETIC,RETIC_PCT", 1000, "1000", 40, new[]
        {
            C("RETIC", "Ретикулоцити", "1", "RETIC_PCT"),
            C("RBC", "Еритроцити (без ретикулоцитів)", "2", null)
        }, Array.Empty<string>())
    };

    private static LabCountingTemplate Tpl(string code, string name, string applies, int target, string allowed, int sort, CountingCell[] cells, string[] morph) => new()
    {
        Id = "builtin:" + code, Code = code, Name = name, AppliesTo = applies, DefaultTarget = target, AllowedTargets = allowed, SortOrder = sort,
        CellsJson = JsonSerializer.Serialize(cells, JsonDefaults.Options), MorphologyJson = JsonSerializer.Serialize(morph, JsonDefaults.Options), WbcTestCode = "WBC"
    };

    /// <summary>
    /// Кількість знаків відсотка за ціллю підрахунку: одна клітина = 100/ціль %, тож результат не округлюється грубіше за цей крок
    /// (100 клітин — цілі, 200 — десяті, 400 — соті; 1000 клітин, ретикулоцити, — десяті: 15 з 1000 = 1,5 %, а не 2 %).
    /// </summary>
    public static int PercentDecimals(int target)
    {
        if (target <= 100) return 0;
        var step = 100.0 / target;
        for (var d = 1; d <= 2; d++)
        {
            var scaled = step * Math.Pow(10, d);
            if (Math.Abs(scaled - Math.Round(scaled)) < 1e-9) return d;
        }
        return 1;
    }

    public static double Percent(int count, int target) => Math.Round(count * 100.0 / target, PercentDecimals(target), MidpointRounding.AwayFromZero);

    public static List<CountingCell> Cells(LabCountingTemplate t) => JsonSerializer.Deserialize<List<CountingCell>>(t.CellsJson, JsonDefaults.Options) ?? new();
    public static List<string> Morphology(LabCountingTemplate t) => string.IsNullOrEmpty(t.MorphologyJson) ? new() : JsonSerializer.Deserialize<List<string>>(t.MorphologyJson, JsonDefaults.Options) ?? new();
    public static List<int> Targets(LabCountingTemplate t) =>
        (t.AllowedTargets ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => int.TryParse(x, out var n) ? n : 0).Where(n => n > 0).Append(t.DefaultTarget).Distinct().OrderBy(n => n).ToList();

    private static object Dto(LabCountingTemplate t, bool builtIn) => new
    {
        id = t.Id, t.Code, t.Name, t.AppliesTo, t.DefaultTarget, allowedTargets = Targets(t), cells = Cells(t), morphology = Morphology(t), t.WbcTestCode,
        t.SortOrder, t.IsActive, isBuiltIn = builtIn
    };

    // ------------------------------------------------------------------ шаблони
    /// <summary>Шаблони (власні + типові, що не перекриті власними). appliesTo — код показника/профілю рядка, з якого відкривається лічильник.</summary>
    public async Task<List<object>> TemplatesAsync(string? appliesTo, bool includeInactive = false)
    {
        var own = await _db.CountingTemplates.AsNoTracking().Where(t => t.RecordState != RecordStates.Deleted).ToListAsync();
        var all = own.Select(t => (t, builtIn: false)).Concat(BuiltIn.Where(b => own.All(o => !o.Code.Equals(b.Code, StringComparison.OrdinalIgnoreCase))).Select(t => (t, builtIn: true)));
        if (!includeInactive) all = all.Where(x => x.t.IsActive);
        if (!string.IsNullOrWhiteSpace(appliesTo))
        {
            var code = appliesTo.Trim().ToUpperInvariant();
            all = all.Where(x => string.IsNullOrWhiteSpace(x.t.AppliesTo) || x.t.AppliesTo.Split(',', StringSplitOptions.TrimEntries).Any(a => a.Equals(code, StringComparison.OrdinalIgnoreCase)));
        }
        return all.OrderBy(x => x.t.SortOrder).ThenBy(x => x.t.Name).Select(x => Dto(x.t, x.builtIn)).ToList();
    }

    public async Task<LabCountingTemplate> ResolveAsync(string code)
    {
        var c = (code ?? "").Trim().ToUpperInvariant();
        var own = await _db.CountingTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Code == c && t.RecordState != RecordStates.Deleted);
        if (own != null) return own.IsActive ? own : throw new ConflictException($"Шаблон підрахунку {c} вимкнено");
        return BuiltIn.FirstOrDefault(b => b.Code == c) ?? throw NotFoundException.For("Шаблон підрахунку", c);
    }

    public async Task<object> CreateTemplateAsync(CountingTemplateRequest req)
    {
        _policy.Require(nameof(ApplicationOperations.CountingTemplateManage));
        var e = new LabCountingTemplate();
        Apply(e, req);
        if (await _db.CountingTemplates.AnyAsync(t => t.Code == e.Code && t.RecordState != RecordStates.Deleted))
            throw new ConflictException($"Шаблон з кодом {e.Code} уже існує");
        _db.CountingTemplates.Add(e);
        _audit.Log("CREATE", "lab_counting_template", e.Id, null, new { e.Code, e.Name, e.DefaultTarget, e.AllowedTargets });
        await _db.SaveChangesAsync();
        return Dto(e, false);
    }

    public async Task<object> UpdateTemplateAsync(string id, CountingTemplateRequest req)
    {
        _policy.Require(nameof(ApplicationOperations.CountingTemplateManage));
        var e = await _db.CountingTemplates.FirstOrDefaultAsync(t => t.Id == id && t.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Шаблон підрахунку", id);
        var before = new { e.Code, e.Name, e.DefaultTarget, e.AllowedTargets, e.CellsJson };
        var code = e.Code;
        Apply(e, req);
        if (!e.Code.Equals(code, StringComparison.Ordinal) && await _db.CountingTemplates.AnyAsync(t => t.Id != id && t.Code == e.Code && t.RecordState != RecordStates.Deleted))
            throw new ConflictException($"Шаблон з кодом {e.Code} уже існує");
        e.ModifiedOn = DateTime.UtcNow;
        _audit.Log("UPDATE", "lab_counting_template", e.Id, before, new { e.Code, e.Name, e.DefaultTarget, e.AllowedTargets, e.CellsJson });
        await _db.SaveChangesAsync();
        return Dto(e, false);
    }

    public async Task DeleteTemplateAsync(string id)
    {
        _policy.Require(nameof(ApplicationOperations.CountingTemplateManage));
        var e = await _db.CountingTemplates.FirstOrDefaultAsync(t => t.Id == id && t.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Шаблон підрахунку", id);
        e.RecordState = RecordStates.Deleted; e.IsActive = false; e.ModifiedOn = DateTime.UtcNow;
        _audit.Log("DELETE", "lab_counting_template", e.Id, new { e.Code }, null);
        await _db.SaveChangesAsync();
    }

    private static void Apply(LabCountingTemplate e, CountingTemplateRequest req)
    {
        var code = (req.Code ?? "").Trim().ToUpperInvariant();
        if (!CodeRx.IsMatch(code)) throw ValidationException.Field("code", "Код шаблону: латинські великі літери, цифри, «_» або «-», до 32 символів");
        if (string.IsNullOrWhiteSpace(req.Name)) throw ValidationException.Field("name", "Назва обов'язкова");
        var cells = req.Cells ?? new();
        if (cells.Count == 0) throw ValidationException.Field("cells", "Додайте хоча б одну клітину");
        foreach (var c in cells)
        {
            c.Code = (c.Code ?? "").Trim().ToUpperInvariant(); c.Key = (c.Key ?? "").Trim(); c.Name = (c.Name ?? "").Trim();
            if (!CodeRx.IsMatch(c.Code)) throw ValidationException.Field("cells", $"Код клітини «{c.Code}» некоректний");
            if (c.Name.Length == 0) throw ValidationException.Field("cells", $"Клітина {c.Code}: вкажіть назву");
            if (c.Key.Length is 0 or > 12 || ReservedKeys.Contains(c.Key)) throw ValidationException.Field("cells", $"Клітина {c.Code}: клавіша має бути одним символом або назвою клавіші (не Backspace/Enter)");
            c.PercentTestCode = Norm(c.PercentTestCode); c.AbsoluteTestCode = Norm(c.AbsoluteTestCode);
        }
        if (cells.GroupBy(c => c.Code).FirstOrDefault(g => g.Count() > 1) is { } dupCode) throw ValidationException.Field("cells", $"Клітина {dupCode.Key} повторюється");
        if (cells.GroupBy(c => c.Key).FirstOrDefault(g => g.Count() > 1) is { } dupKey) throw ValidationException.Field("cells", $"Клавіша «{dupKey.Key}» призначена кільком клітинам");
        if (cells.All(c => c.ExcludedFromTotal)) throw ValidationException.Field("cells", "Хоча б одна клітина має входити в суму");
        var targets = (req.AllowedTargets ?? req.DefaultTarget.ToString(CultureInfo.InvariantCulture)).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (targets.Any(t => !int.TryParse(t, out var n) || n is < 10 or > 2000)) throw ValidationException.Field("allowedTargets", "Цілі підрахунку — цілі числа від 10 до 2000 через кому");
        if (req.DefaultTarget is < 10 or > 2000) throw ValidationException.Field("defaultTarget", "Ціль підрахунку — від 10 до 2000 клітин");
        if (!targets.Contains(req.DefaultTarget.ToString(CultureInfo.InvariantCulture))) targets.Insert(0, req.DefaultTarget.ToString(CultureInfo.InvariantCulture));
        e.Code = code; e.Name = req.Name.Trim(); e.AppliesTo = string.IsNullOrWhiteSpace(req.AppliesTo) ? null : req.AppliesTo.Trim().ToUpperInvariant();
        e.DefaultTarget = req.DefaultTarget; e.AllowedTargets = string.Join(",", targets.Select(int.Parse).Distinct().OrderBy(n => n));
        e.CellsJson = JsonSerializer.Serialize(cells, JsonDefaults.Options);
        e.MorphologyJson = req.Morphology == null ? null : JsonSerializer.Serialize(req.Morphology.Where(m => !string.IsNullOrWhiteSpace(m)).Select(m => m.Trim()).ToList(), JsonDefaults.Options);
        e.WbcTestCode = string.IsNullOrWhiteSpace(req.WbcTestCode) ? "WBC" : req.WbcTestCode.Trim().ToUpperInvariant();
        e.SortOrder = req.SortOrder; e.IsActive = req.IsActive;
    }

    private static string? Norm(string? codes) => string.IsNullOrWhiteSpace(codes) ? null
        : string.Join(",", codes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(c => c.ToUpperInvariant()).Distinct());

    private static int CheckTarget(LabCountingTemplate t, int? target)
    {
        var tg = target ?? t.DefaultTarget;
        var allowed = Targets(t);
        if (!allowed.Contains(tg)) throw ValidationException.Field("target", $"Ціль підрахунку для шаблону «{t.Name}»: {string.Join(" / ", allowed)}");
        return tg;
    }

    // ------------------------------------------------------------------ лічильник
    /// <summary>Повтор послідовності натискань (той самий алгоритм, що в UI): лічильники, відсотки, події (сигнали) і блокування.</summary>
    public async Task<object> ReplayAsync(string templateCode, CounterReplayRequest req)
    {
        var t = await ResolveAsync(templateCode);
        var counter = Run(t, CheckTarget(t, req.Target), req.Keys, req.Layout);
        return CounterState(t, counter);
    }

    private static DifferentialCounter Run(LabCountingTemplate t, int target, IEnumerable<string>? keys, Dictionary<string, string>? layout)
    {
        var counter = new DifferentialCounter(Cells(t), target, layout);
        foreach (var k in keys ?? Enumerable.Empty<string>()) counter.Press(k);
        return counter;
    }

    private static object CounterState(LabCountingTemplate t, DifferentialCounter c) => new
    {
        templateCode = t.Code, target = c.Target, total = c.Total, locked = c.Locked, finished = c.Finished, lastChanged = c.LastChanged, events = c.Events,
        cells = Cells(t).Select(cell => new { cell.Code, cell.Name, count = c.Counts[cell.Code], percent = Math.Round(c.Percent(cell.Code), Math.Max(1, PercentDecimals(c.Target))), cell.ExcludedFromTotal })
    };

    public async Task<List<object>> CountsAsync(string orderId)
    {
        var rows = await _db.DifferentialCounts.AsNoTracking().Where(c => c.OrderId == orderId).OrderByDescending(c => c.CountedAt).ToListAsync();
        var ids = rows.Select(r => r.CountedById).Where(i => i != null).Distinct().ToList();
        var names = await _db.Employees.AsNoTracking().Where(e => ids.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Caption ?? "");
        return rows.Select(r => (object)new
        {
            r.Id, r.OrderId, r.OrderTestId, r.TemplateCode, r.Target, r.Total, counts = JsonSerializer.Deserialize<Dictionary<string, int>>(r.CountsJson), r.Wbc,
            r.MorphologyComment, r.CountedById, countedBy = r.CountedById == null ? null : names.GetValueOrDefault(r.CountedById), r.CountedAt, r.IsCurrent
        }).ToList();
    }

    /// <summary>Зберегти підрахунок: % і абсолютні значення в показники формули замовлення через єдиний конвеєр.</summary>
    public async Task<object> SaveAsync(DifferentialSaveRequest req)
    {
        var t = await ResolveAsync(req.TemplateCode);
        var target = CheckTarget(t, req.Target);
        var cells = Cells(t);
        var order = await _db.Orders.AsNoTracking().Include(o => o.Tests).ThenInclude(x => x.Result).FirstOrDefaultAsync(o => o.Id == req.OrderId)
                    ?? throw NotFoundException.For("Замовлення", req.OrderId);
        if (req.OrderTestId != null && order.Tests.All(x => x.Id != req.OrderTestId)) throw ValidationException.Field("orderTestId", "Тест не належить цьому замовленню");

        DifferentialCounter counter;
        if (req.Keys is { Count: > 0 }) counter = Run(t, target, req.Keys, req.Layout);
        else
        {
            counter = new DifferentialCounter(cells, target);
            foreach (var kv in req.Counts ?? new())
            {
                if (!counter.Counts.ContainsKey(kv.Key)) throw ValidationException.Field("counts", $"Клітини {kv.Key} немає в шаблоні «{t.Name}»");
                if (kv.Value < 0) throw ValidationException.Field("counts", "Кількість клітин не може бути від'ємною");
                counter.Counts[kv.Key] = kv.Value;
            }
        }
        if (counter.Total != target)
            throw ValidationException.Field("counts", counter.Total < target
                ? $"Підрахунок не завершено: {counter.Total} з {target} клітин"
                : $"Порахованих клітин більше за ціль: {counter.Total} з {target}");

        // показник → кількість клітин (клітина може входити в кілька показників, напр. паличкоядерні → NEUT_BAND_PCT і NEUT_PCT)
        var pct = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var abs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in cells)
        {
            foreach (var code in (c.PercentTestCode ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) pct[code] = pct.GetValueOrDefault(code) + counter.Counts[c.Code];
            if (!c.ExcludedFromTotal)
                foreach (var code in (c.AbsoluteTestCode ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) abs[code] = abs.GetValueOrDefault(code) + counter.Counts[c.Code];
        }
        var warnings = new List<string>();
        var wbcTest = order.Tests.FirstOrDefault(x => x.TestCode.Equals(t.WbcTestCode ?? "WBC", StringComparison.OrdinalIgnoreCase) && x.Status != OrderTestStatuses.Rejected);
        var wbc = wbcTest?.Result?.NumericValue;
        if (abs.Count > 0 && wbc == null) warnings.Add($"Немає результату {t.WbcTestCode ?? "WBC"} у замовленні — абсолютні значення не розраховано");

        var live = order.Tests.Where(x => x.Status != OrderTestStatuses.Rejected && x.RecordState != RecordStates.Deleted).ToList();
        var plan = new List<(LabOrderTest Test, double Value, string Kind)>();
        foreach (var kv in pct)
            if (live.FirstOrDefault(x => x.TestCode.Equals(kv.Key, StringComparison.OrdinalIgnoreCase)) is { } ot)
                plan.Add((ot, Percent(kv.Value, target), "PCT"));
        if (wbc != null)
            foreach (var kv in abs)
                if (live.FirstOrDefault(x => x.TestCode.Equals(kv.Key, StringComparison.OrdinalIgnoreCase)) is { } ot)
                    plan.Add((ot, kv.Value * wbc.Value / target, "ABS"));
        var notInOrder = pct.Keys.Concat(wbc != null ? abs.Keys : Enumerable.Empty<string>()).Where(code => live.All(x => !x.TestCode.Equals(code, StringComparison.OrdinalIgnoreCase))).Distinct().ToList();
        if (plan.Count == 0) throw new ConflictException($"У замовленні {order.OrderNumber} немає показників шаблону «{t.Name}» для запису підрахунку") { Code = "NO_FORMULA_TESTS" };

        var morph = (req.Morphology ?? new()).Where(m => !string.IsNullOrWhiteSpace(m)).Select(m => m.Trim()).Distinct().ToList();
        var morphText = string.Join("; ", morph.Concat(string.IsNullOrWhiteSpace(req.Comment) ? Enumerable.Empty<string>() : new[] { req.Comment.Trim() }));
        if (morphText.Length > 900) throw ValidationException.Field("morphology", "Коментар морфології задовгий (до 900 символів)");
        var resultComment = $"{ManualCountPrefix} ({t.Name}, {target} клітин)" + (morphText.Length > 0 ? ". Морфологія: " + morphText : "");

        // попередній підрахунок лишається в історії
        var previous = await _db.DifferentialCounts.Where(c => c.OrderId == order.Id && c.TemplateCode == t.Code && c.IsCurrent).ToListAsync();
        foreach (var p in previous) p.IsCurrent = false;
        var entity = new LabDifferentialCount
        {
            OrderId = order.Id, OrderTestId = req.OrderTestId, TemplateCode = t.Code, Target = target, Total = counter.Total,
            CountsJson = JsonSerializer.Serialize(counter.Counts), Wbc = wbc, MorphologyComment = morphText.Length == 0 ? null : morphText,
            CountedById = _current.EmployeeId, CountedAt = DateTime.UtcNow, IsCurrent = true
        };
        _db.DifferentialCounts.Add(entity);
        _audit.Log("DIFFERENTIAL_COUNT_SAVED", "lab_differential_count", entity.Id, null, new { order.OrderNumber, t.Code, target, counts = counter.Counts, wbc, repeat = previous.Count > 0 }, morphText.Length == 0 ? null : morphText);
        await _db.SaveChangesAsync();

        var written = new List<object>();
        var failed = new List<object>();
        foreach (var (test, value, kind) in plan)
        {
            try
            {
                var row = await _pipeline.ApplyAsync(new ResultEntry { OrderTestId = test.Id, NumericValue = value, Comment = resultComment, SystemReasonCode = "RECOUNT" });
                written.Add(new { orderTestId = test.Id, testCode = test.TestCode, kind, value = row.NumericValue, row.Flag, row.Status });
                warnings.AddRange(row.Warnings);
            }
            catch (LisException ex)
            {
                _db.ChangeTracker.Clear();
                failed.Add(new { orderTestId = test.Id, testCode = test.TestCode, kind, reason = ex.Message });
            }
        }
        return new { id = entity.Id, templateCode = t.Code, target, total = counter.Total, wbc, written, failed, notInOrder, warnings = warnings.Distinct().ToList(), repeat = previous.Count > 0 };
    }
}
