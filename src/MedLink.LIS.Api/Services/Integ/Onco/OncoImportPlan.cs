// План імпорту довідників Онкоцентру: чиста (без БД) трансформація вивантажень у сутності MedLink + список відхилених рядків із причинами.
using System.Text;
using System.Text.RegularExpressions;

namespace MedLink.LIS.Api.Services.Integ.Onco;

public sealed record OncoReject(string Entity, string Key, string Severity, string Reason);

public sealed class PlanMethod { public string Code = "", Name = ""; }
public sealed class PlanBiomaterial { public int SourceId; public string Name = ""; }
public sealed class PlanTube { public int SourceId; public string Name = "", Code = ""; public string ColorCode = "#4274A7"; public double VolumeMl = 4; }
public sealed class PlanAnalyzer
{
    public string Code = "", Name = "", TypeName = "", Protocol = "ASTM", Mode = "COM", ComPort = "", Host = "", Parity = "None", StopBits = "One";
    public int? TcpPort; public int BaudRate = 9600, DataBits = 8; public bool IsActive = true; public int SourceId;
}
public sealed class PlanTest
{
    public string Code = "", Name = "", Unit = "", ResultType = "NUMERIC", Category = "BIOCHEM", Origin = "attribute";
    public List<string> Options = new();
    public int DecimalPlaces = 2;
    public string? MethodCode, LoincCode, BiomaterialName;
    public bool IsActive = true;
    public readonly List<int> AttributeIds = new();
}
public sealed class PlanProfileItem { public string TestCode = ""; public int Order; }
public sealed class PlanProfile
{
    public string Code = "", Name = "", Category = "", Origin = "local";
    public bool IsActive = true;
    public int? TurnaroundHours;
    public string? BiomaterialName, TubeName, EhealthCode;
    public readonly List<string> EhealthIds = new();
    public readonly List<PlanProfileItem> Items = new();
    public readonly List<int> ServiceIds = new();
}
public sealed class PlanLayer
{
    public string Key = "", TestCode = "", NormName = "", LayerType = "BASELINE", Gender = "ANY", AgeUnit = "YEARS";
    public string? MethodCode, MethodName, NormText, Unit, AnalyzerCode;
    public int Priority = 10;
    public bool IsGender, IsAge;
    public double AgeFrom, AgeTo = 120;
    public double? Low, High, CritLow, CritHigh, Dilution;
    public int Merged;
}
public sealed class PlanParam { public string AnalyzerCode = "", ParamCode = "", TestCode = "", MethodCode = ""; }

public sealed class OncoPlan
{
    public readonly Dictionary<string, PlanMethod> Methods = new();
    public readonly List<PlanBiomaterial> Biomaterials = new();
    public readonly List<PlanTube> Tubes = new();
    public readonly List<PlanAnalyzer> Analyzers = new();
    public readonly Dictionary<string, PlanTest> Tests = new();
    public readonly Dictionary<string, PlanProfile> Profiles = new();
    public readonly Dictionary<string, PlanLayer> Layers = new();
    public readonly List<PlanParam> Params = new();
    public readonly List<OncoReject> Rejects = new();
    public readonly List<string> Warnings = new();
    public readonly Dictionary<string, int> SourceRows = new();
    public readonly Dictionary<string, int> Counters = new();
    public void Count(string key, int n = 1) => Counters[key] = Counters.GetValueOrDefault(key) + n;
}

/// <summary>Правила перетворення полів Онкоцентру в модель MedLink (див. docs/API_CONTRACT.md, розділ «Імпорт довідників Онкоцентру»).</summary>
public static class OncoImportPlanner
{
    public const string Source = "Імпорт довідників Онкоцентру (lik_kha_oco)";
    public const int FullAge = 120;
    /// <summary>Типи атрибутів форми, які не є лабораторними показниками: 4 — дата, 17 — лікар.</summary>
    private static readonly HashSet<int> ServiceFieldTypes = new() { 4, 17 };

    private static readonly Dictionary<char, char> Lookalike = new()
    {
        ['а'] = 'a', ['в'] = 'b', ['е'] = 'e', ['к'] = 'k', ['м'] = 'm', ['н'] = 'h', ['о'] = 'o', ['р'] = 'p', ['с'] = 'c', ['т'] = 't', ['х'] = 'x', ['у'] = 'y', ['і'] = 'i', ['г'] = 'g', ['л'] = 'l', ['µ'] = 'u', ['μ'] = 'u'
    };

    /// <summary>Згортка для порівняння: нижній регістр, кириличні двійники в латиницю, без пробілів і розділових знаків.</summary>
    public static string Fold(string? s)
    {
        var sb = new StringBuilder();
        foreach (var raw in (s ?? "").ToLowerInvariant())
        {
            var ch = Lookalike.TryGetValue(raw, out var l) ? l : raw;
            if (char.IsLetterOrDigit(ch) || ch == '/' || ch == '%') sb.Append(ch);
        }
        return sb.ToString();
    }

    private static string Clip(string s, int max) => s.Length <= max ? s : s[..max];
    private static string Collapse(string s) => Regex.Replace(s.Trim(), @"\s+", " ");
    private static List<string> Lines(string? s) => (s ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToList();

    public static OncoPlan Build(OncoPackage? local, OncoPackage? ehealth, bool observationTests = true)
    {
        var plan = new OncoPlan();
        var packages = new[] { local, ehealth }.Where(p => p != null).Select(p => p!).ToList();
        foreach (var p in packages)
        {
            plan.SourceRows[p.Kind + ".services"] = p.Services.Count; plan.SourceRows[p.Kind + ".methods"] = p.Methods.Count;
            plan.SourceRows[p.Kind + ".attributes"] = p.Attributes.Count; plan.SourceRows[p.Kind + ".norms"] = p.Norms.Count;
            plan.SourceRows[p.Kind + ".observations"] = p.Observations.Count; plan.SourceRows[p.Kind + ".analyzers"] = p.Analyzers.Count;
        }

        BuildReference(plan, packages);
        var attrCode = BuildTests(plan, packages);
        BuildProfiles(plan, packages, attrCode, observationTests);
        BuildLayers(plan, packages, attrCode);
        return plan;
    }

    // ------------------------------------------------------------------ довідники: методики, біоматеріали, пробірки, аналізатори
    private static void BuildReference(OncoPlan plan, List<OncoPackage> packages)
    {
        foreach (var p in packages)
            foreach (var m in p.Methods)
            {
                var name = m.Str("service_lab_method_name");
                var code = MethodCode(m.Str("service_lab_method_code"), name);
                if (code == null) { plan.Rejects.Add(new("method", m.Str("service_lab_method_id") ?? "?", "ERROR", "Методика без коду й назви")); continue; }
                if (!plan.Methods.ContainsKey(code)) plan.Methods[code] = new PlanMethod { Code = code, Name = Clip(Collapse(name ?? code), 256) };
            }

        var seenBm = new HashSet<string>();
        foreach (var p in packages)
            foreach (var b in p.Biomaterials)
            {
                var name = b.Str("biomaterial_type_name"); var id = b.Int("biomaterial_type_id");
                if (name == null || id == null) { plan.Rejects.Add(new("biomaterial", id?.ToString() ?? "?", "ERROR", "Біоматеріал без назви або ідентифікатора")); continue; }
                if (seenBm.Add(Fold(name))) plan.Biomaterials.Add(new PlanBiomaterial { SourceId = id.Value, Name = Clip(Collapse(name), 256) });
            }
        var seenTube = new HashSet<string>();
        foreach (var p in packages)
            foreach (var t in p.Tubes)
            {
                var name = t.Str("tube_type_name") ?? t.Str("tube_type_code"); var id = t.Int("tube_type_id");
                if (name == null || id == null) { plan.Rejects.Add(new("tube", id?.ToString() ?? "?", "ERROR", "Пробірка без назви або ідентифікатора")); continue; }
                if (!seenTube.Add(Fold(name))) continue;
                var vol = t.Dbl("tube_type_volume");
                plan.Tubes.Add(new PlanTube { SourceId = id.Value, Code = $"ONCO_TUBE_{id}", Name = Clip(Collapse(name), 256), ColorCode = DelphiColor(t.Str("tube_type_color")), VolumeMl = vol is > 0 ? vol.Value : 4 });
            }

        var seenAn = new HashSet<string>();
        foreach (var p in packages)
            foreach (var a in p.Analyzers)
            {
                var id = a.Int("analyzer_id"); var name = a.Str("analyzer_name");
                if (id == null || name == null) { plan.Rejects.Add(new("analyzer", id?.ToString() ?? "?", "ERROR", "Аналізатор без назви або ідентифікатора")); continue; }
                var code = Clip(a.Str("analyzer_code") ?? $"ONCO_{id}", 64);
                if (!seenAn.Add(code)) continue;
                var mode = (a.Str("analyzer_mode") ?? "COM").ToUpperInvariant();
                var cfg = a.Raw("analyzer_config") ?? "";
                var mt = Regex.Match(cfg, "\"protocol_type\"\\s*:\\s*\"([A-Za-z0-9_]+)\"");
                var proto = mt.Success ? mt.Groups[1].Value.ToUpperInvariant() : "ASTM";
                var an = new PlanAnalyzer { SourceId = id.Value, Code = code, Name = Clip(Collapse(name), 256), TypeName = Clip(a.Str("analyzer_type_name") ?? "Невідомий тип", 64), Protocol = proto, IsActive = a.Bool("is_active", true) };
                var port = a.Int("com_port");
                if (mode == "TCP") { an.Mode = "TCP"; an.Host = a.Str("filepath") ?? ""; an.TcpPort = port; }
                else { an.Mode = "COM"; an.ComPort = $"COM{port ?? 1}"; }
                an.BaudRate = a.Int("baudrate") ?? 9600; an.DataBits = a.Int("databits") ?? 8;
                an.Parity = a.Str("paritybits") ?? "None";
                an.StopBits = (a.Str("stopbits") ?? "1") switch { "2" => "Two", "1.5" => "OneAndHalf", _ => "One" };
                plan.Analyzers.Add(an);
            }
    }

    /// <summary>Delphi/BGR-ціле кольору в #RRGGBB; системні (від'ємні) кольори дають типовий.</summary>
    public static string DelphiColor(string? raw)
    {
        if (!long.TryParse(raw, out var c) || c < 0) return "#4274A7";
        return $"#{c & 0xFF:X2}{(c >> 8) & 0xFF:X2}{(c >> 16) & 0xFF:X2}";
    }

    public static string? MethodCode(string? code, string? name)
    {
        var v = code ?? name;
        return v == null ? null : Clip(Collapse(v), 64);
    }

    // ------------------------------------------------------------------ показники (атрибути) -> lab_test_definition
    private static Dictionary<int, string> BuildTests(OncoPlan plan, List<OncoPackage> packages)
    {
        // attribute_id глобальний у межах бази Онкоцентру: однаковий у обох вивантаженнях
        var attrs = new SortedDictionary<int, (OncoRow Row, OncoPackage Pkg)>();
        var rejectedIds = new HashSet<int>();
        foreach (var p in packages)
            foreach (var a in p.Attributes)
            {
                var id = a.Int("attribute_id");
                if (id == null) { plan.Rejects.Add(new("attribute", a.Str("service_attribute_id") ?? "?", "ERROR", "Рядок показника без attribute_id")); continue; }
                var type = a.Int("attribute_type_id") ?? 1;
                if (ServiceFieldTypes.Contains(type))
                {
                    if (rejectedIds.Add(id.Value)) plan.Rejects.Add(new("attribute", $"{id}:{a.Str("attribute_code")}", "SKIP", "Службове поле форми (дата/лікар), а не лабораторний показник"));
                    continue;
                }
                if (a.Str("attribute_name") == null)
                {
                    if (rejectedIds.Add(id.Value)) plan.Rejects.Add(new("attribute", $"{id}:{a.Str("attribute_code")}", "ERROR", "Показник без назви"));
                    continue;
                }
                if (!attrs.ContainsKey(id.Value)) attrs[id.Value] = (a, p);
            }

        var map = new Dictionary<int, string>();
        var bySignature = new Dictionary<(string Base, string Sig), string>();
        foreach (var (id, (a, _)) in attrs)
        {
            var rawCode = a.Str("attribute_code");
            var baseCode = rawCode == null ? $"ONCO_A{id}" : Clip(Collapse(rawCode).ToUpperInvariant(), 64);
            var name = Clip(Collapse(a.Str("attribute_name")!), 256);
            var unit = Clip(a.Str("unit_measure") ?? "", 64);
            var type = a.Int("attribute_type_id") ?? 1;
            var sig = $"{Fold(name)}|{Fold(unit)}|{type}";
            if (!bySignature.TryGetValue((baseCode, sig), out var code))
            {
                var firstForBase = !bySignature.Keys.Any(k => k.Base == baseCode);
                code = firstForBase ? baseCode : Clip(baseCode, 64 - $"_{id}".Length) + $"_{id}";
                bySignature[(baseCode, sig)] = code;
                var test = new PlanTest { Code = code, Name = name, Unit = unit };
                var values = Lines(a.Raw("attribute_values"));
                if (type == 1) { test.ResultType = "NUMERIC"; test.DecimalPlaces = 2; }
                else if (type == 2 && values.Count > 0) { test.ResultType = "DROPDOWN"; test.DecimalPlaces = 0; test.Options = values; }
                else { test.ResultType = "TEXT"; test.DecimalPlaces = 0; }
                plan.Tests[code] = test;
                if (!firstForBase)
                    plan.Warnings.Add($"Код показника «{rawCode}» використано для різних показників (назва/одиниця/тип): «{name}» ({unit}) імпортовано як {code}");
            }
            plan.Tests[code].AttributeIds.Add(id);
            map[id] = code;
        }
        plan.Count("attributes.accepted", attrs.Count);
        plan.Count("tests.from_attributes", plan.Tests.Count);
        return map;
    }

    private static string GuessCategory(string? group, string? serviceName)
    {
        var t = $"{group} {serviceName}".ToLowerInvariant();
        if (t.Contains("коагул") || t.Contains("гемостаз") || t.Contains("протромб") || t.Contains("aptt")) return "COAG";
        if (t.Contains("загальний аналіз крові") || t.Contains("гематол") || t.Contains("bc-") || t.Contains("клінічний аналіз крові")) return "HEMATOLOGY";
        if (t.Contains("сеч") || t.Contains("urin") || t.Contains("xl1000")) return "URINE";
        if (t.Contains("імун") || t.Contains("гормон") || t.Contains("онкомарк") || t.Contains("cl-900") || t.Contains("серолог") || t.Contains("інфекц")) return "IMMUNO";
        return "BIOCHEM";
    }

    // ------------------------------------------------------------------ послуги -> lab_test_profile (+ складники)
    private static void BuildProfiles(OncoPlan plan, List<OncoPackage> packages, Dictionary<int, string> attrCode, bool observationTests)
    {
        foreach (var p in packages)
        {
            var attrsBySvc = p.Attributes.Where(a => a.Int("service_id") != null).GroupBy(a => a.Int("service_id")!.Value)
                .ToDictionary(g => g.Key, g => g.OrderBy(a => a.Int("attribute_order") ?? 0).ThenBy(a => a.Int("service_attribute_id") ?? 0).ToList());
            var obsByCode = p.Observations.Where(o => o.Str("service_code") != null && o.Str("obs_code") != null).GroupBy(o => o.Str("service_code")!).ToDictionary(g => g.Key, g => g.ToList());
            var byProfileCode = new Dictionary<string, PlanProfile>(StringComparer.OrdinalIgnoreCase);
            var localCodes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in p.Services)
            {
                var sid = s.Int("service_id");
                var name = s.Str("service_name");
                if (sid == null) { plan.Rejects.Add(new("service", "?", "ERROR", "Послуга без service_id")); continue; }
                if (name == null) { plan.Rejects.Add(new("service", $"{sid}", "ERROR", "Послуга без назви")); continue; }
                var rawCode = s.Str("service_code");
                string code;
                if (p.IsEhealth)
                {
                    if (rawCode == null) { plan.Rejects.Add(new("service", $"{sid}", "ERROR", "Послуга eHealth без service_code")); continue; }
                    code = Clip(rawCode, 64);
                }
                else
                {
                    code = rawCode == null ? $"ONCO_S{sid}" : Clip(rawCode, 64);
                    if (rawCode != null && localCodes.TryGetValue(code, out var first)) { plan.Warnings.Add($"Код послуги «{rawCode}» повторюється (service_id {first} і {sid}) — для {sid} взято код ONCO_S{sid}"); code = $"ONCO_S{sid}"; }
                    else if (rawCode != null) localCodes[code] = sid.Value;
                }
                if (!byProfileCode.TryGetValue(code, out var prof))
                {
                    var days = s.Int("service_days");
                    prof = new PlanProfile
                    {
                        Code = code, Name = Clip(Collapse(name), 512), Origin = p.Kind, IsActive = s.Bool("is_active", true),
                        Category = Clip(Collapse(s.Str("service_group_name") ?? s.Str("parent_group_name") ?? ""), 128),
                        TurnaroundHours = days is > 0 ? days * 24 : null, BiomaterialName = s.Str("biomaterial_type_name"), TubeName = s.Str("tube_type_name")
                    };
                    if (p.IsEhealth) prof.EhealthCode = code;
                    byProfileCode[code] = prof;
                    if (plan.Profiles.ContainsKey(prof.Code))
                    {
                        plan.Warnings.Add($"Код послуги {code} є і в локальних послугах, і в eHealth — для eHealth взято {code}_EH");
                        prof.Code = Clip(code, 61) + "_EH";
                    }
                    plan.Profiles[prof.Code] = prof;
                }
                else
                {
                    prof.IsActive |= s.Bool("is_active", true);
                    plan.Count("profiles.merged_duplicate_codes");
                }
                prof.ServiceIds.Add(sid.Value);
                var eh = s.Str("service_eh_id");
                if (eh != null && !prof.EhealthIds.Contains(eh)) prof.EhealthIds.Add(eh);

                if (attrsBySvc.TryGetValue(sid.Value, out var rows))
                    foreach (var a in rows)
                    {
                        var aid = a.Int("attribute_id");
                        if (aid == null || !attrCode.TryGetValue(aid.Value, out var tcode)) continue;
                        if (prof.Items.Any(i => i.TestCode == tcode)) { plan.Count("profile_items.duplicates_dropped"); continue; }
                        prof.Items.Add(new PlanProfileItem { TestCode = tcode, Order = (prof.Items.Count + 1) * 10 });
                        var t = plan.Tests[tcode];
                        t.BiomaterialName ??= prof.BiomaterialName;
                        if (t.Category == "BIOCHEM") t.Category = GuessCategory(s.Str("service_group_name"), name);
                    }
            }

            if (!p.IsEhealth) continue;
            foreach (var prof in byProfileCode.Values)
            {
                if (prof.EhealthIds.Count > 1) plan.Warnings.Add($"Послуга eHealth {prof.EhealthCode}: кілька service_eh_id ({prof.EhealthIds.Count}) — буде використано перший");
                var obs = obsByCode.GetValueOrDefault(prof.EhealthCode!) ?? new();
                var distinct = obs.GroupBy(o => o.Str("obs_code")!).Select(g => g.First()).ToList();
                plan.Count("observations.distinct_service_obs_pairs", distinct.Count);
                if (prof.Items.Count == 0)
                {
                    if (!observationTests) { plan.Count("observations.not_imported_option_off", distinct.Count); continue; }
                    foreach (var o in distinct)
                    {
                        var oc = o.Str("obs_code")!;
                        var code = Clip(oc.ToUpperInvariant(), 64);
                        if (!plan.Tests.TryGetValue(code, out var t))
                        {
                            var values = Lines(o.Raw("obcervation_values"));
                            var unit = Clip(o.Str("obcervation_units") ?? "", 64);
                            t = new PlanTest { Code = code, Origin = "observation", LoincCode = Clip(oc, 32), Name = Clip(Collapse(o.Str("obcervation_name") ?? oc), 256), Unit = unit, Category = GuessCategory(prof.Category, prof.Name) };
                            if (values.Count > 0) { t.ResultType = "DROPDOWN"; t.Options = values; t.DecimalPlaces = 0; }
                            else if (unit != "" || o.Dbl("obcervation_val_min") != null || o.Dbl("obcervation_val_max") != null) t.ResultType = "NUMERIC";
                            else { t.ResultType = "TEXT"; t.DecimalPlaces = 0; }
                            plan.Tests[code] = t;
                            plan.Count("tests.from_observations");
                        }
                        if (prof.Items.All(i => i.TestCode != code)) prof.Items.Add(new PlanProfileItem { TestCode = code, Order = (prof.Items.Count + 1) * 10 });
                    }
                }
                else if (distinct.Count > 0)
                {
                    // LOINC для показників послуги: лише однозначні збіги (один показник - одне спостереження, або збіг назви)
                    foreach (var item in prof.Items)
                    {
                        var t = plan.Tests[item.TestCode];
                        if (t.LoincCode != null) continue;
                        var match = distinct.Count == 1 && prof.Items.Count == 1 ? distinct[0] : distinct.FirstOrDefault(o => Fold(o.Str("obcervation_name")) == Fold(t.Name));
                        if (match != null) { t.LoincCode = Clip(match.Str("obs_code")!, 32); plan.Count("observations.linked_to_attribute_tests"); }
                    }
                    var linked = prof.Items.Select(i => plan.Tests[i.TestCode].LoincCode).Where(x => x != null).ToHashSet();
                    var left = distinct.Count(o => !linked.Contains(Clip(o.Str("obs_code")!, 32)));
                    if (left > 0) plan.Count("observations.not_linked_ambiguous", left);
                }
            }
            foreach (var o in p.Observations.Where(o => o.Str("obs_code") == null)) plan.Rejects.Add(new("observation", o.Str("service_code") ?? "?", "ERROR", "Спостереження без obs_code"));
        }
        // порожні послуги - каталожні записи без складників
        plan.Count("profiles.without_items", plan.Profiles.Values.Count(x => x.Items.Count == 0));
    }

    // ------------------------------------------------------------------ норми -> lab_reference_layer, коди приладів -> lab_analyzer_parameter_map
    private static void BuildLayers(OncoPlan plan, List<OncoPackage> packages, Dictionary<int, string> attrCode)
    {
        var profilesById = new Dictionary<int, OncoRow>();
        foreach (var p in packages) foreach (var np in p.NormProfiles) if (np.Int("norm_id") is { } nid) profilesById.TryAdd(nid, np);
        var analyzerFold = plan.Analyzers.ToDictionary(a => a.Code, a => Fold(a.Name));
        var unmatchedMethods = new HashSet<string>();
        var paramOwners = new Dictionary<(string Analyzer, string Param), string>();
        var layerGroups = new Dictionary<string, List<PlanLayer>>();

        foreach (var p in packages)
        {
            var methodsById = p.Methods.Where(m => m.Int("service_lab_method_id") != null).GroupBy(m => m.Int("service_lab_method_id")!.Value).ToDictionary(g => g.Key, g => g.First());
            var servicesById = p.Services.Where(s => s.Int("service_id") != null).GroupBy(s => s.Int("service_id")!.Value).ToDictionary(g => g.Key, g => g.First());
            foreach (var n in p.Norms)
            {
                var nid = n.Int("service_lab_attribute_id")?.ToString() ?? "?";
                var aid = n.Int("attribute_id");
                if (aid == null || !attrCode.TryGetValue(aid.Value, out var testCode))
                {
                    plan.Rejects.Add(new("norm", nid, aid == null ? "ERROR" : "SKIP", aid == null ? "Норма без attribute_id" : "Показник норми відхилено (службове поле/некоректний рядок) або відсутній у вивантаженні"));
                    continue;
                }
                var low = n.Dbl("norm_low"); var high = n.Dbl("norm_high"); var text = n.Str("norm_text"); var clow = n.Dbl("norm_low_critical"); var chigh = n.Dbl("norm_high_critical");
                if (low == null && high == null && text == null && clow == null && chigh == null) { plan.Rejects.Add(new("norm", nid, "SKIP", "Порожня норма (немає меж і тексту)")); continue; }
                if (low > high) { plan.Rejects.Add(new("norm", nid, "ERROR", $"Нижня межа {low} більша за верхню {high}")); continue; }

                string? methodCode = null, methodName = null;
                if (n.Int("method_id") is { } mid && methodsById.TryGetValue(mid, out var m))
                {
                    methodName = m.Str("service_lab_method_name");
                    methodCode = MethodCode(m.Str("service_lab_method_code"), methodName);
                }
                var paramCode = n.Str("analyzer_param_code");
                var unit = n.Str("unit_measure");
                var layer = new PlanLayer
                {
                    TestCode = testCode, MethodCode = methodCode, MethodName = methodName == null ? null : Clip(methodName, 256), NormText = text, Low = low, High = high, CritLow = clow, CritHigh = chigh,
                    Unit = unit == null ? null : Clip(unit, 64), AnalyzerCode = paramCode == null ? null : Clip(paramCode, 64), Dilution = n.Dbl("norm_dilution")
                };
                ApplyProfile(layer, n, profilesById);
                var t = plan.Tests[testCode];
                if (methodCode != null && t.MethodCode == null) t.MethodCode = methodCode;
                else if (methodCode != null && t.MethodCode != methodCode) t.MethodCode = "";   // кілька методик: код методики на показнику не задається
                layer.Key = string.Join("|", testCode, methodCode, layer.NormName, layer.LayerType, layer.Gender, layer.IsAge ? $"{layer.AgeFrom}-{layer.AgeTo}" : "", low?.ToString("R"), high?.ToString("R"), text, clow?.ToString("R"), chigh?.ToString("R"), layer.AnalyzerCode, layer.Dilution?.ToString("R"));
                if (plan.Layers.TryGetValue(layer.Key, out var same)) { same.Merged++; continue; }
                plan.Layers[layer.Key] = layer;
                var gkey = string.Join("|", testCode, methodCode, layer.NormName);
                if (!layerGroups.TryGetValue(gkey, out var grp)) layerGroups[gkey] = grp = new();
                grp.Add(layer);

                if (paramCode == null) { plan.Count("norms.without_analyzer_param_code"); continue; }
                var anCode = methodName == null ? null : MatchAnalyzer(methodName, plan.Analyzers, analyzerFold);
                // без методики — прилад за назвою групи послуги («Дослідження … XL1000e (Zonci xl1000e)»)
                if (anCode == null && methodName == null && n.Int("service_id") is { } sid && servicesById.TryGetValue(sid, out var svc) && svc.Str("service_group_name") is { } groupName)
                    anCode = MatchAnalyzerByTokens(groupName, plan.Analyzers);
                if (anCode == null)
                {
                    if (methodName != null) unmatchedMethods.Add(methodName);
                    plan.Count("params.no_analyzer_for_method");
                }
                else if (paramOwners.TryGetValue((anCode, paramCode), out var owner))
                {
                    if (owner != testCode) { plan.Rejects.Add(new("param", $"{anCode}:{paramCode}", "SKIP", $"Код приладу вже закріплений за показником {owner}, а не {testCode}")); plan.Count("params.conflicts"); }
                }
                else
                {
                    paramOwners[(anCode, paramCode)] = testCode;
                    plan.Params.Add(new PlanParam { AnalyzerCode = anCode, ParamCode = Clip(paramCode, 64), TestCode = testCode, MethodCode = methodCode ?? "" });
                }
            }
        }
        plan.Count("layers.conflicting_groups", layerGroups.Values.Count(g => g.Count > 1));
        if (unmatchedMethods.Count > 0) plan.Warnings.Add("Методики без відповідного аналізатора з довідника приладів (коди приладів для них не створюються): " + string.Join("; ", unmatchedMethods.OrderBy(x => x)));
        foreach (var t in plan.Tests.Values.Where(t => t.MethodCode == "")) t.MethodCode = null;
    }

    private static void ApplyProfile(PlanLayer layer, OncoRow norm, Dictionary<int, OncoRow> profiles)
    {
        var pid = norm.Int("norm_id");
        layer.NormName = Clip(Collapse(norm.Str("norm_name") ?? "Загальна"), 256);
        if (pid == null || !profiles.TryGetValue(pid.Value, out var prof)) { layer.LayerType = "BASELINE"; layer.Priority = 10; return; }
        var gender = prof.Bool("is_gender") ? prof.Int("gender_id") switch { 1 => "M", 2 => "F", _ => "ANY" } : "ANY";
        var from = prof.Dbl("norm_year_from") ?? 0; var to = prof.Dbl("norm_year_to") ?? FullAge;
        if (to > FullAge) to = FullAge;
        var isAge = prof.Bool("is_age") && (from > 0 || to < FullAge);
        if (gender == "ANY" && !isAge) { layer.LayerType = "BASELINE"; layer.Priority = 10; return; }
        layer.LayerType = "DEMOGRAPHIC"; layer.Priority = 40;
        layer.Gender = gender; layer.IsGender = gender != "ANY"; layer.IsAge = isAge; layer.AgeFrom = from; layer.AgeTo = to;
    }

    /// <summary>Аналізатор за назвою методики: збіг згорток або вкладення (від 5 символів). Неоднозначні збіги не створюються.</summary>
    public static string? MatchAnalyzer(string methodName, List<PlanAnalyzer> analyzers, Dictionary<string, string> foldByCode)
    {
        var m = Fold(methodName);
        if (m.Length < 3) return null;
        var exact = analyzers.Where(a => foldByCode[a.Code] == m).ToList();
        if (exact.Count == 1) return exact[0].Code;
        var contains = analyzers.Where(a => m.Length >= 5 && (foldByCode[a.Code].Contains(m) || (foldByCode[a.Code].Length >= 5 && m.Contains(foldByCode[a.Code])))).ToList();
        if (contains.Count == 1) return contains[0].Code;
        return contains.Count == 0 ? MatchAnalyzerByTokens(methodName, analyzers) : null;
    }

    /// <summary>
    /// Аналізатор, усі слова назви якого (від 2 символів) є словами тексту: «Convergys X5» ↔ «Convergys R X5»,
    /// «XL1000e» ↔ група «Дослідження … XL1000e (Zonci xl1000e)». Лише однозначний збіг.
    /// </summary>
    public static string? MatchAnalyzerByTokens(string text, List<PlanAnalyzer> analyzers)
    {
        var words = Tokens(text);
        if (words.Count == 0) return null;
        var hits = analyzers.Where(a => Tokens(a.Name) is { Count: > 0 } t && t.All(words.Contains)).ToList();
        return hits.Count == 1 ? hits[0].Code : null;
    }

    private static HashSet<string> Tokens(string? s)
        => Regex.Split(s ?? "", @"[^\p{L}\p{Nd}]+").Select(Fold).Where(t => t.Length >= 2).ToHashSet();
}
