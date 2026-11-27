// Загальні модулі обробки планшетних досліджень (FR-TL-031 ПЛР, FR-TL-032 ІФА).
// ПЛР: імпорт CSV ампліфікатора (Well; Sample; Target; Ct), за мішенню — «виявлено» (Ct ≤ поріг) / «не виявлено» (немає Ct або вище порогу і ВК в межах) /
// «недостовірно» (ВК поза межами → повтор); кількісні — копій/мл за калібрувальною кривою (Ct = slope·lg(N) + intercept), нижче LoQ — «< LoQ»;
// серія невалідна, якщо NC «виявлено» або PC «не виявлено».
// ІФА: карта планшета 96 лунок (бланк, NC, PC, калібратори, зразки), імпорт ОГ із рідера (сітка 8×12 або Well;OD), cut-off за формулою набору,
// S/CO, сіра зона → повтор; серія з невалідним контролем не дає результатів.
// Перенесення: валідні результати лунок → тест замовлення (штрихкод пробірки + показник) через конвеєр результатів.
using System.Globalization;
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class PcrTarget
{
    public string Target { get; set; } = "";
    public string TestCode { get; set; } = "";
    public double CtCutoff { get; set; } = 40;
    public double? Slope { get; set; }
    public double? Intercept { get; set; }
    public double? Loq { get; set; }
    public string? Unit { get; set; }
}

public sealed class AssayProtocolRequest
{
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? Kind { get; set; }
    public List<PcrTarget>? Targets { get; set; }
    public string? IcTarget { get; set; }
    public double? IcCtMin { get; set; }
    public double? IcCtMax { get; set; }
    public string? TestCode { get; set; }
    public string? CutoffFormula { get; set; }
    public double? CutoffK { get; set; }
    public double? GreyLow { get; set; }
    public double? GreyHigh { get; set; }
    public double? NcMaxOd { get; set; }
    public double? PcMinOd { get; set; }
    public bool? BlankSubtract { get; set; }
    public bool? IsActive { get; set; }
}

public sealed class PlateLayoutItem
{
    public string Well { get; set; } = "";
    /// <summary>SAMPLE | NC | PC | CAL | BLANK</summary>
    public string Role { get; set; } = "SAMPLE";
    public string? Barcode { get; set; }
}

public sealed class PlateRunRequest
{
    public string ProtocolCode { get; set; } = "";
    public string? FileName { get; set; }
    /// <summary>Вміст файлу ампліфікатора/рідера (CSV).</summary>
    public string Content { get; set; } = "";
    /// <summary>Карта планшета (ІФА обов'язково; ПЛР — якщо в файлі немає назв зразків).</summary>
    public List<PlateLayoutItem>? Layout { get; set; }
}

public sealed class PlateAssayService
{
    private static readonly string[] Roles = { "SAMPLE", "NC", "PC", "CAL", "BLANK" };
    private static readonly string[] Formulas = { "NC_MEAN_PLUS", "NC_MEAN_TIMES", "CAL_MEAN_TIMES", "FIXED" };
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly ResultPipelineService _pipeline;

    public PlateAssayService(LisDbContext db, IAuditService audit, ICurrentEmployee current, ResultPipelineService pipeline)
    {
        _db = db; _audit = audit; _current = current; _pipeline = pipeline;
    }

    // ================================================================== протоколи

    public async Task<List<object>> ProtocolsAsync(string? kind)
    {
        var q = _db.AssayProtocols.AsNoTracking().Where(p => p.RecordState != RecordStates.Deleted);
        if (!string.IsNullOrWhiteSpace(kind)) { var k = kind.Trim().ToUpperInvariant(); q = q.Where(p => p.Kind == k); }
        return (await q.OrderBy(p => p.Kind).ThenBy(p => p.Name).ToListAsync()).Select(ProtocolDto).ToList();
    }

    public async Task<object> SaveProtocolAsync(string? id, AssayProtocolRequest req)
    {
        var p = id == null ? new LabAssayProtocol() : await _db.AssayProtocols.FirstOrDefaultAsync(x => x.Id == id && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Протокол", id);
        if (id == null || req.Code != null)
        {
            var code = (req.Code ?? "").Trim().ToUpperInvariant();
            if (code.Length == 0) throw ValidationException.Field("code", "Вкажіть код протоколу");
            if (await _db.AssayProtocols.AnyAsync(x => x.Code == code && x.Id != p.Id && x.RecordState != RecordStates.Deleted)) throw new ConflictException($"Протокол «{code}» уже є");
            p.Code = code;
        }
        if (id == null || req.Name != null) { if (string.IsNullOrWhiteSpace(req.Name)) throw ValidationException.Field("name", "Вкажіть назву протоколу"); p.Name = req.Name.Trim(); }
        if (id == null || req.Kind != null)
        {
            var k = (req.Kind ?? "PCR").Trim().ToUpperInvariant();
            if (k is not ("PCR" or "ELISA")) throw ValidationException.Field("kind", "Вид: PCR або ELISA");
            p.Kind = k;
        }
        if (p.Kind == "PCR")
        {
            if (req.Targets != null)
            {
                if (req.Targets.Count == 0) throw ValidationException.Field("targets", "Додайте хоча б одну мішень");
                foreach (var t in req.Targets)
                {
                    if (string.IsNullOrWhiteSpace(t.Target) || string.IsNullOrWhiteSpace(t.TestCode)) throw ValidationException.Field("targets", "Для мішені вкажіть назву каналу й показник ЛІС");
                    if (!await _db.Tests.AnyAsync(x => x.Code == t.TestCode)) throw ValidationException.Field("targets", $"Показник «{t.TestCode}» не знайдено");
                    if (t.CtCutoff <= 0 || t.CtCutoff > 50) throw ValidationException.Field("targets", "Поріг Ct — від 0 до 50");
                    if ((t.Slope == null) != (t.Intercept == null)) throw ValidationException.Field("targets", "Для кількісної мішені задайте і нахил, і перетин калібрувальної кривої");
                    if (t.Slope is >= 0) throw ValidationException.Field("targets", "Нахил калібрувальної кривої має бути від'ємним (типово ≈ −3.3)");
                }
                p.TargetsJson = JsonSerializer.Serialize(req.Targets, JsonOpts);
            }
            else if (id == null) throw ValidationException.Field("targets", "Додайте хоча б одну мішень");
            if (req.IcTarget != null) p.IcTarget = string.IsNullOrWhiteSpace(req.IcTarget) ? null : req.IcTarget.Trim();
            if (req.IcCtMin.HasValue) p.IcCtMin = req.IcCtMin;
            if (req.IcCtMax.HasValue) p.IcCtMax = req.IcCtMax;
            if (p.IcTarget != null && (p.IcCtMin == null || p.IcCtMax == null || p.IcCtMin > p.IcCtMax)) throw ValidationException.Field("icCtMax", "Задайте межі Ct внутрішнього контролю (мін ≤ макс)");
        }
        else
        {
            if (req.TestCode != null || id == null)
            {
                if (string.IsNullOrWhiteSpace(req.TestCode) || !await _db.Tests.AnyAsync(x => x.Code == req.TestCode)) throw ValidationException.Field("testCode", "Вкажіть показник ЛІС для результату ІФА");
                p.TestCode = req.TestCode.Trim();
            }
            if (req.CutoffFormula != null || id == null)
            {
                var f = (req.CutoffFormula ?? "NC_MEAN_PLUS").Trim().ToUpperInvariant();
                if (!Formulas.Contains(f)) throw ValidationException.Field("cutoffFormula", $"Формула: {string.Join(", ", Formulas)}");
                p.CutoffFormula = f;
            }
            if (req.CutoffK.HasValue) p.CutoffK = req.CutoffK;
            if (p.CutoffK == null) throw ValidationException.Field("cutoffK", "Вкажіть коефіцієнт формули cut-off з інструкції набору");
            if (req.GreyLow.HasValue) p.GreyLow = req.GreyLow;
            if (req.GreyHigh.HasValue) p.GreyHigh = req.GreyHigh;
            p.GreyLow ??= 0.9; p.GreyHigh ??= 1.1;
            if (p.GreyLow > p.GreyHigh) throw ValidationException.Field("greyHigh", "Межі сірої зони: нижня ≤ верхня");
            if (req.NcMaxOd.HasValue) p.NcMaxOd = req.NcMaxOd;
            if (req.PcMinOd.HasValue) p.PcMinOd = req.PcMinOd;
            if (req.BlankSubtract.HasValue) p.BlankSubtract = req.BlankSubtract.Value;
        }
        if (req.IsActive.HasValue) p.IsActive = req.IsActive.Value;
        if (id == null) _db.AssayProtocols.Add(p);
        _audit.Log(id == null ? "CREATE" : "UPDATE", "lab_assay_protocol", p.Id, null, ProtocolDto(p));
        await _db.SaveChangesAsync();
        return ProtocolDto(p);
    }

    private static List<PcrTarget> Targets(LabAssayProtocol p) => string.IsNullOrWhiteSpace(p.TargetsJson) ? new() : JsonSerializer.Deserialize<List<PcrTarget>>(p.TargetsJson, JsonOpts) ?? new();

    private static object ProtocolDto(LabAssayProtocol p) => new
    {
        p.Id, p.Code, p.Name, p.Kind, targets = Targets(p), p.IcTarget, p.IcCtMin, p.IcCtMax, p.TestCode, p.CutoffFormula, p.CutoffK, p.GreyLow, p.GreyHigh, p.NcMaxOd, p.PcMinOd, p.BlankSubtract, p.IsActive
    };

    // ================================================================== серії

    public async Task<List<object>> RunsAsync(string? kind)
    {
        var q = _db.PlateRuns.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(kind)) { var k = kind.Trim().ToUpperInvariant(); q = q.Where(r => r.Kind == k); }
        var runs = await q.OrderByDescending(r => r.ImportedAt).Take(200).Select(r => new { r.Id, r.Number, r.Kind, r.ProtocolId, r.Status, r.IsValid, r.InvalidReason, r.Cutoff, r.FileName, r.ImportedAt, r.AppliedAt, wells = r.Wells.Count, retests = r.Wells.Count(w => w.RetestRequired) }).ToListAsync();
        return runs.Cast<object>().ToList();
    }

    public async Task<object> RunAsync(string id)
    {
        var r = await _db.PlateRuns.AsNoTracking().Include(x => x.Wells).FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Серія", id);
        var p = await _db.AssayProtocols.AsNoTracking().FirstAsync(x => x.Id == r.ProtocolId);
        return new
        {
            r.Id, r.Number, r.Kind, protocol = ProtocolDto(p), r.Status, r.IsValid, r.InvalidReason, r.Cutoff, r.FileName, r.ImportedAt, r.AppliedAt,
            wells = r.Wells.OrderBy(w => w.Well[0]).ThenBy(w => int.TryParse(w.Well[1..], out var n) ? n : 0).ThenBy(w => w.Target).Select(w => new
            {
                w.Id, w.Well, w.Role, w.Barcode, w.Target, w.Value, w.IcValue, indexValue = w.IndexValue, w.Quantity, w.Interpretation, interpretationLabel = Label(w.Interpretation),
                w.Note, w.RetestRequired, w.OrderTestId, w.AppliedAt
            }),
            retests = r.Wells.Where(w => w.RetestRequired).Select(w => new { w.Well, w.Barcode, w.Target, w.Interpretation, w.Note })
        };
    }

    /// <summary>Імпорт файлу й розрахунок серії за протоколом.</summary>
    /// <summary>Часовий пояс лабораторії з налаштувань організації (за замовчуванням Europe/Kyiv).</summary>
    private async Task<TimeZoneInfo> LabZoneAsync() =>
        LabClock.Zone(await _db.Tenants.AsNoTracking().Where(t => t.Id == _db.CurrentTenantId).Select(t => t.TimeZone).FirstOrDefaultAsync());

    public async Task<object> ImportAsync(PlateRunRequest req)
    {
        var p = await _db.AssayProtocols.AsNoTracking().FirstOrDefaultAsync(x => x.Code == (req.ProtocolCode ?? "").Trim().ToUpper() && x.IsActive && x.RecordState != RecordStates.Deleted)
                ?? throw ValidationException.Field("protocolCode", $"Протокол «{req.ProtocolCode}» не знайдено");
        if (string.IsNullOrWhiteSpace(req.Content)) throw ValidationException.Field("content", "Файл порожній");
        var layout = new Dictionary<string, PlateLayoutItem>(StringComparer.OrdinalIgnoreCase);
        foreach (var l in req.Layout ?? new())
        {
            var well = NormWell(l.Well) ?? throw ValidationException.Field("layout", $"Невірна лунка «{l.Well}» (A1…H12)");
            var role = (l.Role ?? "SAMPLE").Trim().ToUpperInvariant();
            if (!Roles.Contains(role)) throw ValidationException.Field("layout", $"Роль лунки: {string.Join(", ", Roles)}");
            if (role == "SAMPLE" && string.IsNullOrWhiteSpace(l.Barcode)) throw ValidationException.Field("layout", $"Лунка {well}: вкажіть штрихкод зразка");
            layout[well] = new PlateLayoutItem { Well = well, Role = role, Barcode = l.Barcode?.Trim() };
        }
        var zone = await LabZoneAsync();
        var run = new LabPlateRun
        {
            Number = $"{p.Kind}-{DateTime.UtcNow.ToLab(zone):yyMMdd-HHmmss}", ProtocolId = p.Id, Kind = p.Kind, FileName = req.FileName,
            ImportedById = string.IsNullOrWhiteSpace(_current.EmployeeId) ? null : _current.EmployeeId
        };
        if (p.Kind == "PCR") CalculatePcr(p, run, ParsePcr(req.Content), layout);
        else
        {
            if (layout.Count == 0) throw ValidationException.Field("layout", "Для ІФА потрібна карта планшета (бланк, контролі, калібратори, зразки)");
            CalculateElisa(p, run, ParseOd(req.Content), layout);
        }
        run.Status = run.IsValid ? "CALCULATED" : "INVALID";
        foreach (var w in run.Wells) w.RunId = run.Id;
        _db.PlateRuns.Add(run);
        _audit.Log("PLATE_IMPORT", "lab_plate_run", run.Id, null, new { run.Number, protocol = p.Code, wells = run.Wells.Count, run.IsValid, run.InvalidReason, run.Cutoff });
        await _db.SaveChangesAsync();
        return await RunAsync(run.Id);
    }

    // ---------------------------------------------------------------- ПЛР

    private sealed record PcrRow(string Well, string? Sample, string Target, double? Ct);

    /// <summary>CSV ампліфікатора: заголовок з колонками лунки (Well/Position), зразка (Sample/Name/Barcode), мішені (Target/Dye/Detector/Channel), Ct (Ct/Cq/CT).
    /// Роздільник «;», «,» або TAB; «Undetermined», «N/A», «-», порожньо — немає ампліфікації.</summary>
    private static List<PcrRow> ParsePcr(string content)
    {
        var lines = content.Replace("\r\n", "\n").Split('\n').Where(l => l.Trim().Length > 0).ToList();
        var headerIx = lines.FindIndex(l => Has(l, "well", "position") && Has(l, "ct", "cq"));
        if (headerIx < 0) throw ValidationException.Field("content", "Не знайдено рядок заголовка з колонками Well і Ct/Cq");
        var delim = Delim(lines[headerIx]);
        var h = lines[headerIx].Split(delim).Select(x => x.Trim().Trim('"').ToLowerInvariant()).ToList();
        int Col(params string[] names) => h.FindIndex(x => names.Contains(x));
        int wi = Col("well", "position", "well position"), si = Col("sample", "sample name", "name", "barcode"), ti = Col("target", "target name", "dye", "detector", "channel", "reporter"), ci = Col("ct", "cq", "c(t)", "cт");
        if (wi < 0 || ci < 0 || ti < 0) throw ValidationException.Field("content", "Потрібні колонки: Well, Target, Ct");
        var rows = new List<PcrRow>();
        foreach (var line in lines.Skip(headerIx + 1))
        {
            var v = line.Split(delim).Select(x => x.Trim().Trim('"')).ToList();
            var well = NormWell(v.ElementAtOrDefault(wi));
            var target = v.ElementAtOrDefault(ti);
            if (well == null || string.IsNullOrWhiteSpace(target)) continue;
            rows.Add(new PcrRow(well, si >= 0 ? v.ElementAtOrDefault(si) : null, target, Num(v.ElementAtOrDefault(ci))));
        }
        return rows;
    }

    private static void CalculatePcr(LabAssayProtocol p, LabPlateRun run, List<PcrRow> rows, Dictionary<string, PlateLayoutItem> layout)
    {
        var targets = Targets(p);
        var problems = new List<string>();
        foreach (var g in rows.GroupBy(r => r.Well))
        {
            var sampleName = g.Select(r => r.Sample).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s))?.Trim();
            layout.TryGetValue(g.Key, out var map);
            var role = map?.Role ?? RoleFromName(sampleName);
            var barcode = role == "SAMPLE" ? (map?.Barcode ?? sampleName) : null;
            double? ic = p.IcTarget == null ? null : g.FirstOrDefault(r => string.Equals(r.Target, p.IcTarget, StringComparison.OrdinalIgnoreCase))?.Ct;
            var icOk = p.IcTarget == null || (ic.HasValue && ic >= p.IcCtMin && ic <= p.IcCtMax);
            foreach (var r in g.Where(r => p.IcTarget == null || !string.Equals(r.Target, p.IcTarget, StringComparison.OrdinalIgnoreCase)))
            {
                var t = targets.FirstOrDefault(x => string.Equals(x.Target, r.Target, StringComparison.OrdinalIgnoreCase));
                if (t == null) continue; // канал не належить протоколу
                var detected = r.Ct.HasValue && r.Ct <= t.CtCutoff;
                var w = new LabPlateWell { Well = g.Key, Role = role, Barcode = barcode, Target = t.Target, Value = r.Ct, IcValue = ic };
                if (role == "SAMPLE")
                {
                    if (detected)
                    {
                        w.Interpretation = "DETECTED";
                        if (t.Slope.HasValue && t.Intercept.HasValue)
                        {
                            var copies = Math.Pow(10, (r.Ct!.Value - t.Intercept.Value) / t.Slope.Value);
                            if (t.Loq.HasValue && copies < t.Loq) w.Note = $"нижче межі кількісного визначення (< {t.Loq.Value.ToString("0.##", CultureInfo.InvariantCulture)} {t.Unit ?? "копій/мл"})";
                            else w.Quantity = Math.Round(copies, 0);
                        }
                    }
                    else if (icOk) w.Interpretation = "NOT_DETECTED";
                    else
                    {
                        w.Interpretation = "INVALID"; w.RetestRequired = true;
                        w.Note = ic.HasValue ? $"Ct внутрішнього контролю {ic.Value.ToString("0.0", CultureInfo.InvariantCulture)} поза межами {p.IcCtMin}–{p.IcCtMax}" : "внутрішній контроль не ампліфікувався";
                    }
                }
                else if (role == "NC")
                {
                    w.Interpretation = detected ? "CONTROL_FAIL" : "CONTROL_OK";
                    if (detected) problems.Add($"негативний контроль {g.Key} ({t.Target}) дав ампліфікацію (Ct {r.Ct:0.0})");
                }
                else if (role == "PC")
                {
                    w.Interpretation = detected ? "CONTROL_OK" : "CONTROL_FAIL";
                    if (!detected) problems.Add($"позитивний контроль {g.Key} ({t.Target}) не ампліфікувався");
                }
                run.Wells.Add(w);
            }
        }
        if (run.Wells.Count == 0) throw ValidationException.Field("content", "У файлі немає мішеней цього протоколу");
        if (problems.Count > 0)
        {
            run.IsValid = false; run.InvalidReason = "Серія невалідна: " + string.Join("; ", problems);
            foreach (var w in run.Wells.Where(w => w.Role == "SAMPLE")) { w.RetestRequired = true; w.Note = (w.Note == null ? "" : w.Note + "; ") + "серія невалідна — повторити"; }
        }
    }

    // ---------------------------------------------------------------- ІФА

    /// <summary>ОГ з рідера: сітка 8×12 (рядки A…H, 12 значень; рядок-заголовок 1…12 необов'язковий) або пари «Well;OD».</summary>
    private static Dictionary<string, double> ParseOd(string content)
    {
        var lines = content.Replace("\r\n", "\n").Split('\n').Where(l => l.Trim().Length > 0).ToList();
        var result = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines)
        {
            var delim = Delim(line);
            var v = line.Split(delim).Select(x => x.Trim().Trim('"')).ToList();
            if (v.Count == 0) continue;
            var first = v[0].ToUpperInvariant();
            if (first.Length == 1 && first[0] is >= 'A' and <= 'H' && v.Count >= 13)
            {
                for (var c = 1; c <= 12; c++) if (Num(v[c]) is { } od) result[$"{first}{c}"] = od;
            }
            else if (NormWell(v[0]) is { } well && v.Count >= 2 && Num(v[1]) is { } od2) result[well] = od2;
        }
        if (result.Count == 0) throw ValidationException.Field("content", "Не вдалося прочитати оптичну густину: очікується сітка 8×12 (A…H) або пари Well;OD");
        return result;
    }

    private static void CalculateElisa(LabAssayProtocol p, LabPlateRun run, Dictionary<string, double> od, Dictionary<string, PlateLayoutItem> layout)
    {
        var missing = layout.Keys.Where(w => !od.ContainsKey(w)).ToList();
        if (missing.Count > 0) throw ValidationException.Field("content", $"Немає ОГ для лунок: {string.Join(", ", missing.Take(10))}");
        var blank = layout.Values.Where(l => l.Role == "BLANK").Select(l => od[l.Well]).DefaultIfEmpty(0).Average();
        double Val(string well) => p.BlankSubtract ? od[well] - blank : od[well];
        double? Mean(string role) { var list = layout.Values.Where(l => l.Role == role).Select(l => Val(l.Well)).ToList(); return list.Count == 0 ? null : list.Average(); }
        var nc = Mean("NC"); var pc = Mean("PC"); var cal = Mean("CAL");
        var problems = new List<string>();
        double? cutoff = p.CutoffFormula switch
        {
            "NC_MEAN_PLUS" => nc + p.CutoffK, "NC_MEAN_TIMES" => nc * p.CutoffK, "CAL_MEAN_TIMES" => cal * p.CutoffK, _ => p.CutoffK
        };
        if (cutoff == null) problems.Add(p.CutoffFormula == "CAL_MEAN_TIMES" ? "немає лунок калібратора для розрахунку cut-off" : "немає лунок негативного контролю для розрахунку cut-off");
        else if (cutoff <= 0) problems.Add("cut-off ≤ 0");
        if (p.NcMaxOd.HasValue && (nc == null || nc > p.NcMaxOd)) problems.Add(nc == null ? "немає негативного контролю" : $"ОГ негативного контролю {nc:0.000} > {p.NcMaxOd:0.000}");
        if (p.PcMinOd.HasValue && (pc == null || pc < p.PcMinOd)) problems.Add(pc == null ? "немає позитивного контролю" : $"ОГ позитивного контролю {pc:0.000} < {p.PcMinOd:0.000}");
        run.Cutoff = cutoff.HasValue ? Math.Round(cutoff.Value, 4) : null;
        run.IsValid = problems.Count == 0;
        run.InvalidReason = run.IsValid ? null : "Серія невалідна: " + string.Join("; ", problems);
        foreach (var l in layout.Values)
        {
            var w = new LabPlateWell { Well = l.Well, Role = l.Role, Barcode = l.Barcode, Value = Math.Round(Val(l.Well), 4) };
            if (l.Role == "NC") w.Interpretation = p.NcMaxOd == null || Val(l.Well) <= p.NcMaxOd ? "CONTROL_OK" : "CONTROL_FAIL";
            else if (l.Role == "PC") w.Interpretation = p.PcMinOd == null || Val(l.Well) >= p.PcMinOd ? "CONTROL_OK" : "CONTROL_FAIL";
            else if (l.Role == "SAMPLE")
            {
                if (!run.IsValid) { w.Interpretation = "INVALID"; w.RetestRequired = true; w.Note = "серія невалідна — повторити"; }
                else
                {
                    var sco = Math.Round(Val(l.Well) / cutoff!.Value, 2);
                    w.IndexValue = sco;
                    w.Interpretation = sco >= p.GreyHigh ? "POSITIVE" : sco < p.GreyLow ? "NEGATIVE" : "GREY_ZONE";
                    if (w.Interpretation == "GREY_ZONE") { w.RetestRequired = true; w.Note = $"S/CO у сірій зоні {p.GreyLow}–{p.GreyHigh} — повторити"; }
                }
            }
            run.Wells.Add(w);
        }
    }

    // ================================================================== перенесення результатів

    /// <summary>
    /// Перенесення валідних результатів лунок у тести замовлень: ПЛР — «виявлено» (кількість, якщо є) / «не виявлено»; ІФА — «позитивний/негативний (S/CO)».
    /// Невалідна серія, «недостовірно» та сіра зона не переносяться (лишаються в списку повторів). Повторне перенесення не дублює результат.
    /// </summary>
    public async Task<object> ApplyAsync(string runId)
    {
        var run = await _db.PlateRuns.Include(r => r.Wells).FirstOrDefaultAsync(r => r.Id == runId) ?? throw NotFoundException.For("Серія", runId);
        if (!run.IsValid) throw new ConflictException(run.InvalidReason ?? "Серія невалідна — результати не переносяться") { Code = "PLATE_RUN_INVALID" };
        var p = await _db.AssayProtocols.AsNoTracking().FirstAsync(x => x.Id == run.ProtocolId);
        var targets = Targets(p);
        int applied = 0; var skipped = new List<object>();
        foreach (var w in run.Wells.Where(w => w.Role == "SAMPLE" && w.AppliedAt == null && !w.RetestRequired && w.Interpretation is "DETECTED" or "NOT_DETECTED" or "POSITIVE" or "NEGATIVE"))
        {
            var testCode = p.Kind == "PCR" ? targets.FirstOrDefault(t => string.Equals(t.Target, w.Target, StringComparison.OrdinalIgnoreCase))?.TestCode : p.TestCode;
            var sample = await _db.Samples.AsNoTracking().Where(s => s.Barcode == w.Barcode || s.ExternalBarcode == w.Barcode).Select(s => new { s.Id, s.OrderId }).FirstOrDefaultAsync();
            if (sample == null || testCode == null) { skipped.Add(new { w.Well, w.Barcode, reason = $"Пробірку «{w.Barcode}» не знайдено" }); continue; }
            var test = await _db.OrderTests.AsNoTracking().Where(t => t.OrderId == sample.OrderId && t.TestCode == testCode && t.Status != OrderTestStatuses.Rejected)
                .OrderBy(t => t.SampleId == sample.Id ? 0 : 1).Select(t => new { t.Id, t.Status }).FirstOrDefaultAsync();
            if (test == null) { skipped.Add(new { w.Well, w.Barcode, reason = $"У замовленні немає тесту {testCode}" }); continue; }
            if (OrderTestStatuses.VerifiedAny.Contains(test.Status)) { skipped.Add(new { w.Well, w.Barcode, reason = $"Тест {testCode} уже верифіковано" }); continue; }
            var text = w.Interpretation switch
            {
                "DETECTED" => "виявлено" + (w.Quantity.HasValue ? $", {w.Quantity.Value.ToString("0", CultureInfo.InvariantCulture)} {targets.FirstOrDefault(t => t.Target == w.Target)?.Unit ?? "копій/мл"}" : w.Note != null ? $" ({w.Note})" : ""),
                "NOT_DETECTED" => "не виявлено",
                "POSITIVE" => $"позитивний (S/CO {w.IndexValue?.ToString("0.00", CultureInfo.InvariantCulture)})",
                _ => $"негативний (S/CO {w.IndexValue?.ToString("0.00", CultureInfo.InvariantCulture)})"
            };
            var def = await _db.Tests.AsNoTracking().FirstOrDefaultAsync(t => t.Code == testCode);
            double? numericValue = null;
            if (def?.ResultType == "DROPDOWN")
            {
                var positive = w.Interpretation is "DETECTED" or "POSITIVE";
                var option = def.DropdownOptions.FirstOrDefault(o => string.Equals(o, text, StringComparison.OrdinalIgnoreCase))
                             ?? def.DropdownOptions.FirstOrDefault(o => IsNegativeWord(o) == !positive && (IsNegativeWord(o) || IsPositiveWord(o)));
                if (option == null) { skipped.Add(new { w.Well, w.Barcode, reason = $"Показник {testCode} не має варіанта «{(positive ? "виявлено/позитивний" : "не виявлено/негативний")}»" }); continue; }
                text = option;
            }
            else if (def?.ResultType == "NUMERIC")
            {
                numericValue = p.Kind == "PCR" ? w.Quantity : w.IndexValue;
                if (numericValue == null && p.Kind == "PCR" && w.Interpretation == "NOT_DETECTED") numericValue = 0;
            }
            try
            {
                await _pipeline.ApplyAsync(new ResultEntry
                {
                    OrderTestId = test.Id, NumericValue = numericValue, StringValue = numericValue.HasValue ? null : text, IsSystem = true, ValueIsFinal = true, RawMessageId = $"plate:{w.Id}",
                    Comment = p.Kind == "PCR" ? $"ПЛР, серія {run.Number}, лунка {w.Well}, Ct {(w.Value.HasValue ? w.Value.Value.ToString("0.0", CultureInfo.InvariantCulture) : "—")}" : $"ІФА, серія {run.Number}, лунка {w.Well}, ОГ {w.Value:0.000}, cut-off {run.Cutoff:0.000}"
                });
                w.OrderTestId = test.Id; w.AppliedAt = DateTime.UtcNow; applied++;
            }
            catch (LisException ex) { skipped.Add(new { w.Well, w.Barcode, reason = ex.Message }); }
        }
        if (applied > 0) { run.Status = "APPLIED"; run.AppliedAt = DateTime.UtcNow; }
        _audit.Log("PLATE_APPLY", "lab_plate_run", run.Id, null, new { applied, skipped = skipped.Count });
        await _db.SaveChangesAsync();
        return new { applied, skipped, retests = run.Wells.Count(w => w.RetestRequired), run = await RunAsync(run.Id) };
    }

    // ================================================================== допоміжне

    private static string Label(string? i) => i switch
    {
        "DETECTED" => "Виявлено", "NOT_DETECTED" => "Не виявлено", "INVALID" => "Недостовірно — повтор", "POSITIVE" => "Позитивний", "NEGATIVE" => "Негативний",
        "GREY_ZONE" => "Сіра зона — повтор", "CONTROL_OK" => "Контроль у нормі", "CONTROL_FAIL" => "Контроль не пройшов", _ => ""
    };

    private static bool IsNegativeWord(string o) { var l = o.ToLowerInvariant(); return l.Contains("не виявлен") || l.Contains("негатив") || l.Contains("negative") || l.Contains("not detected") || l == "-"; }
    private static bool IsPositiveWord(string o) { var l = o.ToLowerInvariant(); return l.Contains("виявлен") || l.Contains("позитив") || l.Contains("positive") || l.Contains("detected") || l == "+"; }

    private static string RoleFromName(string? name)
    {
        var n = (name ?? "").Trim().ToUpperInvariant();
        return n is "NC" or "NTC" or "NEG" or "K-" or "NEGATIVE CONTROL" ? "NC" : n is "PC" or "POS" or "K+" or "POSITIVE CONTROL" ? "PC" : n is "BLANK" or "B" ? "BLANK" : "SAMPLE";
    }

    private static string? NormWell(string? w)
    {
        if (string.IsNullOrWhiteSpace(w)) return null;
        var s = w.Trim().ToUpperInvariant();
        if (s.Length < 2 || s[0] < 'A' || s[0] > 'H' || !int.TryParse(s[1..], out var n) || n < 1 || n > 12) return null;
        return $"{s[0]}{n}";
    }

    private static bool Has(string line, params string[] names) => line.ToLowerInvariant().Split(new[] { ';', ',', '\t' }).Select(x => x.Trim().Trim('"')).Any(names.Contains);
    private static char Delim(string line) => line.Contains('\t') ? '\t' : line.Contains(';') ? ';' : ',';

    private static double? Num(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var t = s.Trim();
        if (t.Equals("undetermined", StringComparison.OrdinalIgnoreCase) || t is "-" or "N/A" or "NA" or "No Ct") return null;
        return double.TryParse(t.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
    }
}
