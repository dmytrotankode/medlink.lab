using System.Globalization;
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace HocoDemoLoad;

public sealed class ProfAttr
{
    public string TestId = "", TestCode = "", TestName = "", Unit = "", Kind = "NUMERIC", RefDisplay = "";
    public double? Low, High, CritLow, CritHigh;
    public double P = 1;
    public List<string> Options = new();
}

public sealed class Prof
{
    public string Id = "", Code = "", Name = "", Section = "", AnalyzerCode = "MANUAL";
    public int N12;
    public List<ProfAttr> Attrs = new();
}

public static class HocoCodes
{
    public const string AnalyzerKind = "ANALYZER", ManualKind = "MANUAL", ServiceActive = "ACTIVE";
    public const string Ambulatory = "AMBULATORY", Inpatient = "INPATIENT";
    public const string SelectionRegistrar = "REGISTRAR", SelectionFixed = "FIXED";
    public const string RoutingRouted = "ROUTED", RoutingManual = "MANUAL";
    public const string EhealthNotSent = "NOT_SENT";
}

public sealed class Generator
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly LisDbContext _db;
    private readonly JsonElement _snap;
    private readonly GenConfig _cfg;
    private readonly TextWriter _out;
    private readonly Random _r;

    private string? _admin, _doctor, _tech;
    private Dictionary<string, LabTestDefinition> _tests = new();
    private Dictionary<string, string> _sections = new();
    private Dictionary<string, int> _tubes = new(), _bios = new(), _analyzerTypes = new();
    private Dictionary<string, LabAnalyzer> _analyzers = new();
    private HashSet<string> _profileCodes = new(), _barcodes = new();

    private readonly List<Prof> _profs = new();
    private double[] _hourW = new double[24], _wdW = new double[7];
    private double[][] _tatBuckets = Array.Empty<double[]>();
    private double[] _tatW = Array.Empty<double>();
    private List<(string Name, double W)> _depts = new();
    private TimeZoneInfo _tz = TimeZoneInfo.Utc;
    private DateTime _now;
    private readonly Counters _c = new();

    public Generator(LisDbContext db, JsonElement snap, GenConfig cfg, TextWriter output) { _db = db; _snap = snap; _cfg = cfg; _out = output; _r = new Random(cfg.Seed); }

    private sealed class Counters { public int Patients, Orders, Items, Samples, Tests, Results, Rejected, Panic, NewTests, NewProfiles, NewAnalyzers, Cancelled, Cito, WithResults, Debt; }

    private double U(double a, double b) => a + _r.NextDouble() * (b - a);
    private bool Chance(double p) => _r.NextDouble() < p;

    private T Pick<T>(IReadOnlyList<T> items, IReadOnlyList<double> w)
    {
        var sum = 0.0; foreach (var x in w) sum += x;
        var t = _r.NextDouble() * sum;
        for (var i = 0; i < items.Count; i++) { t -= w[i]; if (t <= 0) return items[i]; }
        return items[^1];
    }

    public async Task RunAsync()
    {
        _now = _cfg.Now ?? DateTime.UtcNow; _now = new DateTime(_now.Year, _now.Month, _now.Day, _now.Hour, _now.Minute, 0, DateTimeKind.Utc);
        _tz = MedLink.LIS.Api.Infrastructure.LabClock.Zone(await _db.Tenants.AsNoTracking().Where(t => t.Id == _db.CurrentTenantId).Select(t => t.TimeZone).FirstOrDefaultAsync());
        await LoadStandDictionariesAsync();
        LoadProportions();
        await BuildDictionariesAsync();
        var orders = PlanOrders();
        _out.WriteLine($"Довідники: нових показників {_c.NewTests}, нових послуг {_c.NewProfiles}, нових приладів {_c.NewAnalyzers}. Заплановано направлень: {orders}.");
        await GenerateOrdersAsync();
        _out.WriteLine($"Підсумок: пацієнтів {_c.Patients}, направлень {_c.Orders} (CITO {_c.Cito}, скасовано {_c.Cancelled}, з боргом {_c.Debt}), позицій {_c.Items}, проб {_c.Samples} (відхилено {_c.Rejected}), показників {_c.Tests}, результатів {_c.Results}, критичних дзвінків {_c.Panic}.");
    }

    private async Task<string?> EmployeeOfRoleAsync(string role) =>
        await _db.EmployeeSettings.AsNoTracking().Where(s => s.LabRoles.Contains(role)).OrderBy(s => s.EmployeeId).Select(s => s.EmployeeId).FirstOrDefaultAsync();

    private async Task LoadStandDictionariesAsync()
    {
        _admin = await EmployeeOfRoleAsync(LabRoles.Admin);
        _doctor = await EmployeeOfRoleAsync(LabRoles.Doctor);
        _tech = await EmployeeOfRoleAsync(LabRoles.Technician);
        _tests = (await _db.Tests.AsNoTracking().ToListAsync()).ToDictionary(t => t.Code, StringComparer.OrdinalIgnoreCase);
        _sections = await _db.Sections.AsNoTracking().ToDictionaryAsync(s => s.Code, s => s.Id);
        _tubes = await _db.TubeTypes.AsNoTracking().ToDictionaryAsync(t => t.Code, t => t.Id);
        _bios = await _db.BiomaterialTypes.AsNoTracking().ToDictionaryAsync(t => t.Code, t => t.Id);
        _analyzerTypes = await _db.AnalyzerTypes.AsNoTracking().ToDictionaryAsync(t => t.Code, t => t.Id, StringComparer.OrdinalIgnoreCase);
        _analyzers = (await _db.Analyzers.AsNoTracking().ToListAsync()).ToDictionary(a => a.Code, StringComparer.OrdinalIgnoreCase);
        _profileCodes = (await _db.Profiles.AsNoTracking().Select(p => p.Code).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _barcodes = (await _db.Samples.AsNoTracking().Select(s => s.Barcode).ToListAsync()).ToHashSet();
    }

    private void LoadProportions()
    {
        foreach (var h in _snap.GetProperty("hours").EnumerateArray()) _hourW[h.GetProperty("h").GetInt32()] = h.GetProperty("n").GetDouble();
        foreach (var d in _snap.GetProperty("weekdays").EnumerateArray()) _wdW[d.GetProperty("d").GetInt32()] = d.GetProperty("n").GetDouble();
        var edges = new Dictionary<int, (double, double)> { [0] = (3, 30), [1] = (30, 60), [2] = (60, 120), [3] = (120, 240), [4] = (240, 480), [5] = (480, 1440), [6] = (1440, 2880), [7] = (2880, 7200) };
        var list = new List<double[]>(); var w = new List<double>();
        foreach (var b in _snap.GetProperty("tatBuckets").EnumerateArray())
        {
            var k = b.GetProperty("b").GetInt32(); if (!edges.TryGetValue(k, out var e)) continue;
            list.Add(new[] { e.Item1, e.Item2 }); w.Add(b.GetProperty("n").GetDouble());
        }
        _tatBuckets = list.ToArray(); _tatW = w.ToArray();
        foreach (var d in _snap.GetProperty("departments").EnumerateArray())
        {
            var n = d.GetProperty("name").GetString() ?? ""; if (n.Length > 0) _depts.Add((n, d.GetProperty("n").GetDouble()));
        }
    }

    private static string SectionOf(string name)
    {
        var n = name.ToLowerInvariant();
        bool Has(params string[] k) => k.Any(n.Contains);
        if (Has("цитолог")) return "CYTO";
        if (Has("патоморф", "гістолог", "біопс")) return "PATH";
        if (Has("посів", "мікробіол", "бактеріол", "чутлив")) return "MICRO";
        if (Has("згортан", "коагул", "мнв", "фібриноген", "ачтч", "аптч", "протромбін", "тромбінов", "гемостаз", "cx6010", "сх6010", "xl1000")) return "COAG";
        if (Has("сеч", "eu 5600", "eu-5600")) return "URINE";
        if (Has("гематолог", "клінічний аналіз крові", "bc-780", "bc-20s", "bc-3000", "група крові", "резус", "ретикулоц", "шое")) return "HEMA";
        if (Has("імунохемілюм", "cl-900", "антиген", "антитіл", "онкомаркер", "псa", "пса", "гормон", "ттг", "феритин", "вітамін", "ca 19", "ca-125", "інсулін")) return "IMMUNO";
        return "BIOCHEM";
    }

    private static string AnalyzerFor(string name, string section)
    {
        var n = name.ToLowerInvariant();
        if (n.Contains("bc-780")) return "MINDRAY_BC780";
        if (n.Contains("bc-20s")) return "MINDRAY_BC20S";
        if (n.Contains("bc-3000")) return "MINDRAY_BC3000";
        if (n.Contains("cl-900")) return "MINDRAY_CL900I";
        if (n.Contains("cx6010") || n.Contains("сх6010")) return "MINDRAY_CX6010";
        if (n.Contains("eu 5600") || n.Contains("eu-5600")) return "EU5600PRO";
        if (n.Contains("ise")) return "ISE_COMFORT";
        if (n.Contains("xl1000")) return "ZONCI_XL1000E";
        if (n.Contains("ms-380")) return "MS380P";
        if (n.Contains("respons")) return "RESPONS940";
        if (n.Contains("easystat")) return "EASYSTAT";
        return section switch { "HEMA" => "MINDRAY_BC780", "COAG" => "MINDRAY_CX6010", "IMMUNO" => "MINDRAY_CL900I", "URINE" => "EU5600PRO", "BIOCHEM" => "RESPONS940", _ => "MANUAL" };
    }

    public static readonly Dictionary<string, (string Tube, string Bio, int Tat, string Title)> SectionInfo = new()
    {
        ["HEMA"] = ("EDTA_CBC", "BM_18", 8, "Гематологія"), ["COAG"] = ("CITRATE", "BM_05", 12, "Гемостаз"), ["BIOCHEM"] = ("SERUM_GEL", "BM_04", 24, "Біохімія"),
        ["IMMUNO"] = ("SERUM_GEL", "BM_04", 48, "Імунохімія"), ["URINE"] = ("URINE_CONTAINER", "BM_07", 12, "Дослідження сечі"), ["CYTO"] = ("SLIDE", "BM_12", 72, "Цитологія"),
        ["MICRO"] = ("SWAB", "BM_12", 96, "Мікробіологія"), ["PATH"] = ("SLIDE", "BM_12", 120, "Патоморфологія")
    };

    private async Task SaveChunkAsync()
    {
        _db.ChangeTracker.DetectChanges();
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
    }

    private async Task BuildDictionariesAsync()
    {
        foreach (var a in _snap.GetProperty("analyzers").EnumerateArray())
        {
            var name = a.GetProperty("name").GetString() ?? "";
            var code = name.Replace(" ", "").Replace("-", "").ToUpperInvariant();
            string? map = null;
            var n = name.ToLowerInvariant();
            if (n.Contains("3000")) map = "MINDRAY_BC3000";
            else if (n.Contains("c3100") || n.Contains("hydrasys") || n.Contains("x5")) map = "HOCO_" + code;
            if (map == null || _analyzers.ContainsKey(map)) continue;
            var typeCode = a.GetProperty("type_code").GetString() ?? "";
            if (!_analyzerTypes.TryGetValue(typeCode, out var typeId)) typeId = _analyzerTypes.Values.First();
            var an = new LabAnalyzer
            {
                Code = map, Name = name + " (" + Program.Mark + ")", AnalyzerTypeId = typeId, ConnectionMode = a.GetProperty("mode").GetString() == "TCP" ? "TCP" : "COM",
                Kind = HocoCodes.AnalyzerKind, ServiceStatus = HocoCodes.ServiceActive, Location = "Лабораторія (" + Program.Mark + ")", AvgTatMinutes = 30, IsActive = true, IsOnline = false
            };
            _analyzers[map] = an; _c.NewAnalyzers++;
            if (!_cfg.DryRun) _db.Analyzers.Add(an);
        }
        if (!_cfg.DryRun) await SaveChunkAsync();

        var attrs = _snap.GetProperty("attributes").EnumerateArray().ToList();
        var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Notes", "date_delivery_material", "likar" };
        var services = _snap.GetProperty("services").EnumerateArray().Where(s => s.GetProperty("n12").GetInt32() > 0 && s.GetProperty("is_active").GetInt32() == 1).ToList();
        var attrsByService = attrs.GroupBy(a => a.GetProperty("service_id").GetInt32()).ToDictionary(g => g.Key, g => g.ToList());
        var svcLoadByAttr = new Dictionary<int, double>();
        foreach (var s in services)
            if (attrsByService.TryGetValue(s.GetProperty("service_id").GetInt32(), out var l))
                foreach (var a in l) { var id = a.GetProperty("attribute_id").GetInt32(); svcLoadByAttr[id] = svcLoadByAttr.GetValueOrDefault(id) + s.GetProperty("n12").GetInt32() * 0.8; }

        var newTests = new Dictionary<string, LabTestDefinition>(StringComparer.OrdinalIgnoreCase);
        var newProfiles = new List<LabTestProfile>(); var layers = new List<LabReferenceLayer>();
        foreach (var s in services)
        {
            var sid = s.GetProperty("service_id").GetInt32();
            if (!attrsByService.TryGetValue(sid, out var list)) continue;
            var sname = (s.GetProperty("name").GetString() ?? "").Trim();
            var section = SectionOf(sname);
            var info = SectionInfo.GetValueOrDefault(section, SectionInfo["BIOCHEM"]);
            var prof = new Prof { Section = section, Name = sname, N12 = s.GetProperty("n12").GetInt32(), AnalyzerCode = AnalyzerFor(sname, section) };
            if (!_analyzers.ContainsKey(prof.AnalyzerCode)) prof.AnalyzerCode = "MANUAL";
            var order = 0;
            var profileItems = new List<LabTestProfileItem>();
            foreach (var a in list.OrderBy(a => a.GetProperty("ord").GetInt32()))
            {
                var typeId = a.GetProperty("type_id").GetInt32();
                var rawCode = (a.GetProperty("code").GetString() ?? "").Trim();
                var aname = (a.GetProperty("name").GetString() ?? "").Trim();
                if (typeId is 4 or 17 || skip.Contains(rawCode) || aname.Length == 0) continue;
                var attrId = a.GetProperty("attribute_id").GetInt32();
                var code = rawCode.Length > 0 && rawCode.Length <= 60 ? rawCode : "HOCO_A" + attrId;
                JsonElement? norm = null;
                foreach (var nn in a.GetProperty("norms").EnumerateArray()) { if (norm == null || (nn.GetProperty("is_gender").ValueKind == JsonValueKind.Number && nn.GetProperty("is_gender").GetInt32() == 0 && nn.GetProperty("is_age").GetInt32() <= 1)) { if (norm == null) norm = nn; } }
                double? low = norm.HasValue ? Dbl(norm.Value, "norm_low") : null, high = norm.HasValue ? Dbl(norm.Value, "norm_high") : null;
                var normText = norm.HasValue && norm.Value.GetProperty("norm_text").ValueKind == JsonValueKind.String ? norm.Value.GetProperty("norm_text").GetString() : null;
                var vals = a.GetProperty("vals").ValueKind == JsonValueKind.String ? a.GetProperty("vals").GetString()! : "";
                var options = vals.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
                var kind = low.HasValue || high.HasValue ? "NUMERIC" : options.Count > 0 ? "DROPDOWN" : "TEXT";
                if (kind == "TEXT" && normText == null) continue;
                var unit = a.GetProperty("unit").ValueKind == JsonValueKind.String ? a.GetProperty("unit").GetString()! : "";
                var pa = new ProfAttr { TestCode = code, TestName = aname, Unit = unit, Kind = kind, Low = low, High = high, Options = options, RefDisplay = normText ?? (kind == "NUMERIC" ? Fmt(low) + " – " + Fmt(high) : "") };
                if (low.HasValue && high.HasValue)
                {
                    var range = high.Value - low.Value;
                    pa.CritHigh = high + 0.5 * range; if (low - 0.5 * range > 0) pa.CritLow = low - 0.5 * range;
                }
                var load = svcLoadByAttr.GetValueOrDefault(attrId, 1); pa.P = Math.Clamp(a.GetProperty("use12").GetInt32() / Math.Max(1, load), 0.15, 1.0);
                if (kind == "TEXT") pa.Options = new List<string> { normText! };

                if (_tests.TryGetValue(code, out var ex)) { pa.TestId = ex.Id; if (string.IsNullOrEmpty(pa.Unit)) pa.Unit = ex.Unit ?? ""; }
                else if (newTests.TryGetValue(code, out var nt)) pa.TestId = nt.Id;
                else
                {
                    var t = new LabTestDefinition
                    {
                        Code = code, Name = aname.Length > 250 ? aname[..250] : aname, Unit = unit, ResultType = kind, Category = section switch { "HEMA" => "HEMATOLOGY", "COAG" => "COAG", "IMMUNO" => "IMMUNO", "URINE" => "URINE", "BIOCHEM" => "BIOCHEM", "CYTO" => "CYTOLOGY", "PATH" => "PATHOLOGY", _ => "MICRO" },
                        BiomaterialTypeId = _bios[info.Bio], TubeTypeId = _tubes[info.Tube], LabSectionId = _sections.GetValueOrDefault(section), DecimalPlaces = 2, IsActive = true
                    };
                    if (kind == "DROPDOWN") t.DropdownOptionsJson = JsonSerializer.Serialize(options);
                    newTests[code] = t; pa.TestId = t.Id; _c.NewTests++;
                    if (kind == "NUMERIC")
                        layers.Add(new LabReferenceLayer { TestId = t.Id, TestCode = code, LayerType = "DEMOGRAPHIC", PriorityOrder = 40, NormName = "ХОЦО", NormLow = low, NormHigh = high, CritLow = pa.CritLow, CritHigh = pa.CritHigh, Unit = unit, Source = "Довідник ХОЦО (" + Program.Mark + ")" });
                }
                prof.Attrs.Add(pa);
                profileItems.Add(new LabTestProfileItem { TestId = pa.TestId, DisplayOrder = ++order, IsRequired = false });
            }
            if (prof.Attrs.Count == 0) continue;
            var scode = (s.GetProperty("code").GetString() ?? "").Trim();
            var pcode = scode.Length is > 0 and <= 60 && !_profileCodes.Contains(scode) ? scode : "HOCO-S" + sid;
            _profileCodes.Add(pcode);
            var p = new LabTestProfile
            {
                Code = pcode, Name = sname.Length > 500 ? sname[..500] : sname, Category = info.Title, TurnaroundHours = info.Tat, FastingRequired = section is "BIOCHEM" or "IMMUNO",
                DefaultBiomaterialTypeId = _bios[info.Bio], DefaultTubeTypeId = _tubes[info.Tube], IsActive = true, Price = 0
            };
            foreach (var pi in profileItems) pi.ProfileId = p.Id;
            p.Items = profileItems;
            prof.Id = p.Id; prof.Code = pcode; newProfiles.Add(p); _profs.Add(prof); _c.NewProfiles++;
        }
        if (!_cfg.DryRun)
        {
            _db.Tests.AddRange(newTests.Values); await SaveChunkAsync();
            _db.ReferenceLayers.AddRange(layers); await SaveChunkAsync();
            foreach (var chunk in newProfiles.Chunk(40)) { _db.Profiles.AddRange(chunk); await SaveChunkAsync(); }
        }
    }

    private static double? Dbl(JsonElement e, string k) => e.GetProperty(k).ValueKind == JsonValueKind.Number ? e.GetProperty(k).GetDouble() : null;
    private static string Fmt(double? v) => v.HasValue ? v.Value.ToString("0.##", Inv) : "";

    private sealed record DayPlan(DateTime Day, int Lines);
    private readonly List<DayPlan> _plan = new();

    private int PlanOrders()
    {
        var monthly = _snap.GetProperty("monthly").EnumerateArray().ToDictionary(m => m.GetProperty("m").GetString()!, m => m.GetProperty("n").GetDouble());
        var today = _now.Date; var start = today.AddMonths(-_cfg.Months);
        var avgW = _wdW.Average();
        var total = 0;
        for (var d = start; d <= today; d = d.AddDays(1))
        {
            var key = d.ToString("yyyy-MM");
            if (!monthly.TryGetValue(key, out var mn)) continue;
            var daysCovered = key == "2026-11" ? 9 : DateTime.DaysInMonth(d.Year, d.Month);
            var wd = ((int)d.DayOfWeek + 6) % 7;
            var expected = mn / daysCovered * (_wdW[wd] / avgW) * _cfg.Scale;
            var lines = (int)Math.Round(expected * U(0.9, 1.1));
            if (d == today) lines = (int)Math.Round(lines * 0.6);
            _plan.Add(new DayPlan(d, lines)); total += lines;
        }
        return (int)(total / 2.31);
    }

    private static readonly string[] Last = { "Шевченко", "Коваленко", "Бондаренко", "Ткаченко", "Кравченко", "Олійник", "Шевчук", "Коваль", "Мельник", "Бойко", "Мазур", "Лисенко", "Руденко", "Савченко", "Петренко", "Гриценко", "Мороз", "Павленко", "Литвиненко", "Тимошенко", "Харченко", "Сидоренко", "Яременко", "Остапенко", "Захарченко", "Пономаренко" };
    private static readonly string[] FemFirst = { "Олена", "Ірина", "Наталія", "Тетяна", "Оксана", "Людмила", "Світлана", "Галина", "Марія", "Юлія", "Катерина", "Анна", "Валентина", "Лариса", "Вікторія" };
    private static readonly string[] MalFirst = { "Олександр", "Сергій", "Андрій", "Володимир", "Віктор", "Микола", "Іван", "Олег", "Юрій", "Петро", "Дмитро", "Василь", "Анатолій", "Богдан", "Максим" };
    private static readonly string[] FemMid = { "Олександрівна", "Іванівна", "Петрівна", "Миколаївна", "Володимирівна", "Сергіївна", "Андріївна", "Вікторівна", "Юріївна" };
    private static readonly string[] MalMid = { "Олександрович", "Іванович", "Петрович", "Миколайович", "Володимирович", "Сергійович", "Андрійович", "Вікторович", "Юрійович" };

    private List<OrdPatient> _patients = new();

    private async Task MakePatientsAsync(int count)
    {
        var made = new List<OrdPatient>();
        for (var i = 0; i < count; i++)
        {
            var female = Chance(0.56);
            var age = (int)Math.Clamp(Math.Round(55 + 15 * Gauss()), 3, 92);
            var last = Last[_r.Next(Last.Length)]; if (female && (last.EndsWith("ий") || last.EndsWith("ой"))) last = last[..^2] + "а";
            var req = new NewPatientRequest
            {
                LastName = last, FirstName = (female ? FemFirst : MalFirst)[_r.Next(15)], SecondName = (female ? FemMid : MalMid)[_r.Next(9)],
                BirthDate = DateTime.SpecifyKind(_now.Date.AddYears(-age).AddDays(-_r.Next(0, 365)), DateTimeKind.Utc), Gender = female ? "F" : "M"
            };
            made.Add(MedLinkPeople.NewPatient(req, _db.CurrentTenantId));
        }
        _c.Patients = made.Count; _patients = made;
        if (_cfg.DryRun) return;
        foreach (var chunk in made.Chunk(300)) { _db.Patients.AddRange(chunk); await SaveChunkAsync(); }
    }

    private double Gauss() { var u1 = 1 - _r.NextDouble(); var u2 = _r.NextDouble(); return Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2); }

    private string NextBarcode()
    {
        while (true)
        {
            var body = (70000000 + _r.Next(0, 9_999_999)).ToString();
            body = body[..7];
            var sum = 0; for (var i = 0; i < 7; i++) sum += (body[i] - '0') * (i % 2 == 0 ? 3 : 1);
            var code = body + ((10 - sum % 10) % 10);
            if (_barcodes.Add(code)) return code;
        }
    }

    private static readonly string[] CancelCodes = { "DOCTOR_CANCELLED", "PATIENT_REFUSED", "PATIENT_NO_SHOW", "DUPLICATE", "WRONG_ORDER" };
    private static readonly double[] CancelW = { 35, 20, 20, 10, 15 };
    private static readonly string[] RejCodes = { "HEMOLYSIS", "CLOT", "INSUFFICIENT_VOLUME", "WRONG_TUBE", "LIPEMIA", "NO_LABEL", "ID_MISMATCH" };
    private static readonly double[] RejW = { 35, 20, 20, 8, 7, 5, 5 };
    private static readonly Dictionary<string, string> RejText = new()
    {
        ["HEMOLYSIS"] = "Гемоліз", ["CLOT"] = "Згусток у пробірці", ["INSUFFICIENT_VOLUME"] = "Недостатній об’єм", ["WRONG_TUBE"] = "Невідповідність пробірки", ["LIPEMIA"] = "Ліпемія",
        ["NO_LABEL"] = "Немає ідентифікації / штрихкоду", ["ID_MISMATCH"] = "Дані на пробірці не збігаються з направленням"
    };
    private static readonly Dictionary<string, string> CancelText = new()
    {
        ["DOCTOR_CANCELLED"] = "Направлення скасовано лікарем", ["PATIENT_REFUSED"] = "Відмова пацієнта", ["PATIENT_NO_SHOW"] = "Пацієнт не з’явився", ["DUPLICATE"] = "Дублікат замовлення", ["WRONG_ORDER"] = "Замовлення створено помилково"
    };

    private sealed class Built
    {
        public LabOrder Order = null!;
        public List<LabOrderItem> Items = new();
        public List<LabOrderItemIndicator> Indicators = new();
    }

    private async Task GenerateOrdersAsync()
    {
        var totalLines = _plan.Sum(p => p.Lines);
        await MakePatientsAsync(Math.Max(50, (int)(totalLines / 2.31 / 1.8)));
        var patientIdx = Enumerable.Range(0, _patients.Count).OrderBy(_ => _r.Next()).ToList(); var pcur = 0;

        var profW = _profs.Select(p => (double)p.N12).ToList();
        var kVals = new[] { 1, 2, 3, 4, 5, 6 }; var kW = new[] { 40.0, 25, 15, 9, 6, 5 };
        var monthSeq = new Dictionary<string, int>();
        var tracked = new List<Built>();
        var panicPending = new List<LabPanicCall>();

        foreach (var day in _plan)
        {
            var lines = 0;
            while (lines < day.Lines)
            {
                var k = Pick(kVals, kW);
                var built = BuildOrder(day.Day, k, profW, ref pcur, patientIdx, monthSeq, panicPending);
                if (built == null) continue;
                lines += built.Items.Count;
                tracked.Add(built);
                if (tracked.Count >= 120) await FlushAsync(tracked, panicPending);
            }
        }
        await FlushAsync(tracked, panicPending);
    }

    private async Task FlushAsync(List<Built> orders, List<LabPanicCall> panics)
    {
        if (_cfg.DryRun) { orders.Clear(); panics.Clear(); return; }
        _db.Orders.AddRange(orders.Select(o => o.Order));
        _db.OrderItems.AddRange(orders.SelectMany(o => o.Items));
        _db.OrderItemIndicators.AddRange(orders.SelectMany(o => o.Indicators));
        await SaveChunkAsync();
        if (panics.Count > 0) { _db.PanicCalls.AddRange(panics); await SaveChunkAsync(); }
        orders.Clear(); panics.Clear();
        _out.WriteLine($"  направлень збережено: {_c.Orders}");
    }

    private DateTime OrderTime(DateTime day)
    {
        for (var i = 0; i < 30; i++)
        {
            var h = Pick(Enumerable.Range(0, 24).ToList(), _hourW);
            var local = DateTime.SpecifyKind(day.AddHours(h).AddMinutes(_r.Next(0, 60)).AddSeconds(_r.Next(0, 60)), DateTimeKind.Unspecified);
            DateTime utc; try { utc = TimeZoneInfo.ConvertTimeToUtc(local, _tz); } catch (ArgumentException) { utc = DateTime.SpecifyKind(local.AddHours(-2), DateTimeKind.Utc); }
            if (utc <= _now.AddMinutes(-3)) return utc;
        }
        return _now.AddMinutes(-_r.Next(5, 120));
    }

    private Built? BuildOrder(DateTime day, int k, List<double> profW, ref int pcur, List<int> patientIdx, Dictionary<string, int> monthSeq, List<LabPanicCall> panicPending)
    {
        var t0 = OrderTime(day);
        var cito = Chance(0.051);
        var patient = _patients[patientIdx[pcur++ % patientIdx.Count]];
        var ym = t0.ToString("yyMM"); monthSeq[ym] = monthSeq.GetValueOrDefault(ym) + 1;
        var inpatient = Chance(0.106);
        var dept = inpatient && _depts.Count > 0 ? Pick(_depts.Select(d => d.Name).ToList(), _depts.Select(d => d.W).ToList()) : null;
        var refType = inpatient ? ReferralTypes.Internal : Pick(new[] { ReferralTypes.Internal, ReferralTypes.Ehealth, ReferralTypes.Self }, new[] { 50.0, 30, 20 });
        var order = new LabOrder
        {
            OrderNumber = $"HD{ym}-{monthSeq[ym]:D6}", PatientId = patient.Id, DoctorId = _doctor, OrderDatetime = t0, IsUrgentCito = cito, CreatedById = _admin, CreatedOn = t0,
            ClinicalNotes = Program.Mark, ReferralType = refType, ReferralContext = inpatient ? HocoCodes.Inpatient : HocoCodes.Ambulatory,
            RequestingDepartmentName = dept, Icd10Code = null, EhealthStatus = HocoCodes.EhealthNotSent, ReferrerDoctorName = refType == ReferralTypes.Internal ? "Лікар-направник (" + Program.Mark + ")" : null
        };
        var built = new Built { Order = order };
        if (cito) _c.Cito++;
        var rs = _r.NextDouble() * 100;
        var intent = rs < 47.4 ? "closed" : rs < 80.1 ? "done" : rs < 81.0 ? "cancelled" : "pending";
        var pendingKind = intent == "pending" ? Pick(new[] { "new", "collected", "received" }, new[] { 30.0, 25, 45 }) : "";

        var chosen = new List<Prof>();
        for (var i = 0; i < k * 3 && chosen.Count < k; i++) { var p = Pick(_profs, profW); if (!chosen.Contains(p)) chosen.Add(p); }
        double total = cito ? U(15, 110) : Pick(_tatBuckets, _tatW) is var b ? U(b[0], b[1]) : 240;
        var collected = t0.AddMinutes(cito ? U(3, 10) : U(5, 40));
        var received = collected.AddMinutes(cito ? U(3, 10) : U(10, 60));
        var baseResult = t0.AddMinutes(Math.Max(total, (received - t0).TotalMinutes + 6));
        var verifyLag = cito ? U(2, 10) : U(5, 40);
        var releaseLag = cito ? U(2, 15) : U(5, 120);

        var sampleBySection = new Dictionary<string, LabOrderSample>();
        foreach (var p in chosen)
        {
            var info = SectionInfo.GetValueOrDefault(p.Section, SectionInfo["BIOCHEM"]);
            var skey = info.Tube + "|" + info.Bio;
            if (sampleBySection.ContainsKey(skey)) continue;
            sampleBySection[skey] = new LabOrderSample
            {
                OrderId = order.Id, Barcode = NextBarcode(), TubeTypeId = _tubes[info.Tube], BiomaterialTypeId = _bios[info.Bio], GroupNumb = sampleBySection.Count + 1, LabSectionId = _sections.GetValueOrDefault(p.Section),
                Status = SampleStatuses.Pending, VolumeMl = Math.Round(U(1.5, 4.5), 1), CreatedOn = t0
            };
        }
        foreach (var s in sampleBySection.Values)
        {
            if (intent == "cancelled") continue;
            if (pendingKind == "new") continue;
            s.Status = SampleStatuses.Collected; s.CollectedAt = collected; s.CollectedById = _admin;
            if (pendingKind == "collected") continue;
            s.Status = SampleStatuses.Received; s.ReceivedAt = received; s.ReceivedById = _admin;
            if (Chance(0.018))
            {
                var code = Pick(RejCodes, RejW);
                s.Status = SampleStatuses.Rejected; s.RejectReasonCode = code; s.RejectReason = RejText[code];
                s.IsHemolyzed = code == "HEMOLYSIS"; s.IsClotted = code == "CLOT"; s.IsLipemic = code == "LIPEMIA"; s.IsInsufficientVolume = code == "INSUFFICIENT_VOLUME";
                _c.Rejected++;
            }
        }
        _c.Samples += sampleBySection.Count;

        var itemNo = 0; var tatHours = 0;
        foreach (var p in chosen)
        {
            var info = SectionInfo.GetValueOrDefault(p.Section, SectionInfo["BIOCHEM"]);
            var sample = sampleBySection[info.Tube + "|" + info.Bio];
            var item = new LabOrderItem
            {
                OrderId = order.Id, InterventionCode = p.Code, InterventionName = p.Name.Length > 500 ? p.Name[..500] : p.Name, ProfileId = p.Id, SelectionSource = HocoCodes.SelectionRegistrar,
                SelectionMode = HocoCodes.SelectionFixed, Status = "ACTIVE", IsCito = cito, DisplayOrder = ++itemNo, CreatedOn = t0
            };
            built.Items.Add(item); _c.Items++;
            var indicators = new List<LabOrderItemIndicator>();
            var analyzer = _analyzers[p.AnalyzerCode];
            var chosenAttrs = p.Attrs.Where(a => Chance(a.P)).ToList(); if (chosenAttrs.Count == 0) chosenAttrs.Add(p.Attrs[0]);
            var itemVerified = true;
            var disp = 0;
            foreach (var a in chosenAttrs)
            {
                var test = new LabOrderTest
                {
                    OrderId = order.Id, SampleId = sample.Id, ProfileId = p.Id, TestId = a.TestId, TestCode = a.TestCode, TestName = a.TestName.Length > 250 ? a.TestName[..250] : a.TestName,
                    Status = OrderTestStatuses.Pending, AssignedAnalyzerId = analyzer.Id, RoutingStatus = p.AnalyzerCode == "MANUAL" ? HocoCodes.RoutingManual : HocoCodes.RoutingRouted, RoutedBy = "AUTO",
                    EnqueuedOn = t0, OrderItemId = item.Id, DisplayOrder = ++disp, CreatedOn = t0
                };
                order.Tests.Add(test); _c.Tests++;
                indicators.Add(new LabOrderItemIndicator { ItemId = item.Id, TestId = a.TestId, TestCode = a.TestCode, IsRequired = false, IsSelected = true, SelectedBy = "REGISTRAR", SelectedOn = t0, OrderTestId = test.Id });
                if (intent == "cancelled") { itemVerified = false; continue; }
                if (sample.Status == SampleStatuses.Rejected) { test.Status = OrderTestStatuses.Rejected; test.RejectReason = sample.RejectReason; continue; }
                if (intent == "pending")
                {
                    if (pendingKind != "received") { itemVerified = false; continue; }
                    test.Status = OrderTestStatuses.InAnalysis; itemVerified = false; continue;
                }
                var resAt = baseResult.AddMinutes(U(0, 15));
                if (resAt > _now) { test.Status = received <= _now ? OrderTestStatuses.InAnalysis : OrderTestStatuses.Pending; itemVerified = false; continue; }
                var res = MakeResult(test, a, analyzer, resAt);
                test.Result = res; _c.Results++;
                var verAt = resAt.AddMinutes(verifyLag + U(0, 25));
                var needsReview = ResultFlags.IsCritical(res.Flag) ? Chance(0.15) : Chance(0.01);
                if (verAt > _now || needsReview)
                {
                    test.Status = needsReview ? OrderTestStatuses.NeedsReview : OrderTestStatuses.Resulted; itemVerified = false; continue;
                }
                var auto = analyzer.Kind != HocoCodes.ManualKind && !ResultFlags.IsCritical(res.Flag) && res.Flag is "NORMAL" or "NONE" && Chance(0.7);
                res.IsAutoVerified = auto; res.VerifiedAt = auto ? resAt.AddMinutes(1) : verAt; res.VerifiedById = auto ? null : _doctor;
                test.Status = auto ? OrderTestStatuses.AutoVerified : OrderTestStatuses.Verified;
                if (ResultFlags.IsCritical(res.Flag))
                {
                    panicPending.Add(new LabPanicCall
                    {
                        ResultId = res.Id, OrderId = order.Id, PatientName = patient.Caption ?? "", TestCode = a.TestCode, Value = res.StringValue ?? Fmt(res.NumericValue),
                        DoctorNotifiedName = dept != null ? "Черговий лікар відділення" : "Лікар-направник", Phone = "внутр. 1" + _r.Next(10, 99), Department = dept, ReadbackConfirmed = Chance(0.92),
                        NotifiedById = _doctor ?? "", NotifiedAt = res.VerifiedAt.Value.AddMinutes(-2), Comments = Program.Mark, CreatedOn = res.VerifiedAt.Value.AddMinutes(-2)
                    });
                    _c.Panic++;
                }
            }
            built.Indicators.AddRange(indicators);
            item.Status = itemVerified && indicators.Count > 0 ? "DONE" : "ACTIVE";
            tatHours = Math.Max(tatHours, info.Tat);
        }

        var live = order.Tests.Where(t => t.Status != OrderTestStatuses.Rejected).ToList();
        if (intent == "cancelled")
        {
            var code = Pick(CancelCodes, CancelW);
            order.Status = OrderStatuses.Cancelled; order.CancelReasonCode = code; order.CancelReason = CancelText[code]; _c.Cancelled++;
        }
        else if (live.Count == 0 && order.Tests.Count > 0) order.Status = OrderStatuses.Rejected;
        else if (live.All(t => OrderTestStatuses.VerifiedAny.Contains(t.Status)))
        {
            var lastVer = live.Max(t => t.Result!.VerifiedAt!.Value);
            order.Status = OrderStatuses.Completed; order.CompletedAt = lastVer;
            var relAt = lastVer.AddMinutes(releaseLag);
            if (intent == "closed" && relAt <= _now)
            {
                order.Status = OrderStatuses.Released; order.ReleasedAt = relAt; order.ReleasedById = _doctor;
                foreach (var t in live) t.ReleasedAt = relAt;
            }
        }
        else if (live.Any(t => t.Result != null)) order.Status = live.Any(t => OrderTestStatuses.VerifiedAny.Contains(t.Status)) ? OrderStatuses.PartiallyCompleted : OrderStatuses.InProgress;
        else if (sampleBySection.Values.Any(s => s.Status == SampleStatuses.Received)) order.Status = OrderStatuses.Received;
        else if (sampleBySection.Values.Any(s => s.Status == SampleStatuses.Collected)) order.Status = OrderStatuses.Collected;
        else order.Status = OrderStatuses.New;
        if (order.Tests.Any(t => t.Result != null) && order.Status != OrderStatuses.Cancelled) _c.WithResults++;
        order.SlaDueAt = t0.AddHours(cito ? 2 : Math.Max(4, tatHours));
        foreach (var s in sampleBySection.Values) order.Samples.Add(s);

        if (refType == ReferralTypes.Self && order.Status != OrderStatuses.Cancelled)
        {
            var price = built.Items.Count * 180m + (decimal)_r.Next(0, 6) * 20m;
            order.TotalPrice = price; order.PatientAmount = price; order.PaidAmount = Chance(0.06) ? 0m : price;
            if (order.PaidAmount < order.PatientAmount) _c.Debt++;
        }
        _c.Orders++;
        return built;
    }

    private LabTestResult MakeResult(LabOrderTest test, ProfAttr a, LabAnalyzer analyzer, DateTime resAt)
    {
        var res = new LabTestResult
        {
            OrderTestId = test.Id, Unit = a.Unit, ReferenceDisplay = a.RefDisplay ?? "", AnalyzerId = analyzer.Id, EnteredAt = resAt, MeasuredAt = resAt.AddMinutes(-1),
            EnteredById = analyzer.Kind == HocoCodes.ManualKind ? _tech : null, Flag = ResultFlags.None, CreatedOn = resAt
        };
        if (a.Kind == "NUMERIC" && (a.Low.HasValue || a.High.HasValue))
        {
            res.NormLow = a.Low; res.NormHigh = a.High; res.CritLow = a.CritLow; res.CritHigh = a.CritHigh;
            var low = a.Low ?? (a.High!.Value * 0.5); var high = a.High ?? (a.Low!.Value * 1.5); var range = Math.Max(high - low, Math.Abs(high) * 0.05 + 0.01);
            double v; var u = _r.NextDouble();
            if (u < 0.71) v = low + range * Math.Clamp(0.5 + 0.22 * Gauss(), 0.02, 0.98);
            else if (u < 0.71 + 0.008)
            {
                if (a.CritHigh.HasValue && (!a.CritLow.HasValue || Chance(0.6))) v = a.CritHigh.Value + range * U(0.05, 0.5);
                else if (a.CritLow.HasValue) v = a.CritLow.Value - range * U(0.02, 0.2) * Math.Min(1, a.CritLow.Value / range);
                else v = high + range * U(0.05, 0.4);
            }
            else if (Chance(0.6)) v = high + range * U(0.02, 0.45);
            else v = Math.Max(low - range * U(0.02, 0.45), low > 0 ? low * 0.05 : low - range * 0.45);
            if (v < 0 && low >= 0) v = Math.Abs(v) * 0.1;
            v = Math.Abs(v) >= 100 ? Math.Round(v, 0) : Math.Abs(v) >= 10 ? Math.Round(v, 1) : Math.Round(v, 2);
            res.NumericValue = v; res.StringValue = null;
            res.Flag = a.CritHigh.HasValue && v >= a.CritHigh.Value ? ResultFlags.CritHigh : a.CritLow.HasValue && v <= a.CritLow.Value ? ResultFlags.CritLow
                : a.High.HasValue && v > a.High.Value ? ResultFlags.High : a.Low.HasValue && v < a.Low.Value ? ResultFlags.Low : ResultFlags.Normal;
        }
        else
        {
            var opts = a.Options.Count > 0 ? a.Options : new List<string> { "—" };
            res.StringValue = Chance(0.85) ? opts[0] : opts[_r.Next(opts.Count)];
            res.Flag = ResultFlags.None;
        }
        return res;
    }
}
