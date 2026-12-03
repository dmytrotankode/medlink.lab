// Бланк результатів: HTML A4 (реквізити, пацієнт, таблиця з прапорцями, лікар, QR верифікації) та PDF (QuestPDF)
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Core.Barcodes;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace MedLink.LIS.Api.Services;

public sealed partial class ReportService
{
    private readonly LisDbContext _db;
    private readonly OrderService _orders;
    private readonly OrderStateService _state;
    private readonly IConfiguration _config;
    private readonly ILogger<ReportService> _logger;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly IRolePolicy _policy;

    static ReportService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.CheckIfAllTextGlyphsAreAvailable = false;
    }

    public ReportService(LisDbContext db, OrderService orders, OrderStateService state, IConfiguration config, ILogger<ReportService> logger, IAuditService audit, ICurrentEmployee current, IRolePolicy policy)
    {
        _db = db; _orders = orders; _state = state; _config = config; _logger = logger; _audit = audit; _current = current; _policy = policy;
    }

    public static string? NormalizeLang(string? lang) => (lang ?? "").Trim().ToLowerInvariant() switch
    {
        "uk" or "ua" or "" => lang == null ? null : "uk",
        "en" => "en",
        "both" or "uk-en" or "bilingual" => "both",
        _ => null
    };

    private static readonly Dictionary<string, (string Uk, string En)> Texts = new()
    {
        ["title"] = ("РЕЗУЛЬТАТИ ЛАБОРАТОРНИХ ДОСЛІДЖЕНЬ", "LABORATORY TEST RESULTS"),
        ["doc"] = ("Бланк результатів", "Results report"),
        ["patient"] = ("Пацієнт", "Patient"), ["dob"] = ("Дата народження", "Date of birth"), ["sex"] = ("стать", "sex"),
        ["male"] = ("чоловіча", "male"), ["female"] = ("жіноча", "female"), ["phone"] = ("Телефон", "Phone"), ["tel"] = ("Тел.", "Tel."),
        ["referral"] = ("Напрямок", "Referred by"), ["ordered"] = ("Замовлення", "Ordered"), ["collected"] = ("Забір матеріалу", "Collected"),
        ["released"] = ("Видано", "Released"), ["barcodes"] = ("Штрихкоди", "Barcodes"),
        ["test"] = ("Показник", "Test"), ["result"] = ("Результат", "Result"), ["unit"] = ("Од. вимір.", "Unit"), ["ref"] = ("Референтні значення", "Reference range"),
        ["flag"] = ("Позн.", "Flag"), ["prev"] = ("Попередній", "Previous"), ["single"] = ("Окремі дослідження", "Individual tests"),
        ["unverified"] = ("(не верифіковано)", "(not verified)"), ["comments"] = ("Коментарі", "Comments"),
        ["physician"] = ("Лікар-лаборант", "Laboratory physician"), ["director"] = ("Керівник лабораторії", "Laboratory director"),
        ["auto"] = ("Автоматична верифікація: {0} показник(ів) за правилами ЛІС", "Automatic verification: {0} result(s) by LIS rules"),
        ["auth"] = ("Перевірка автентичності", "Authenticity check"),
        ["prelimWm"] = ("ПОПЕРЕДНІЙ", "PRELIMINARY"), ["prelimBanner"] = ("ПОПЕРЕДНІЙ БЛАНК — результати не видано", "PRELIMINARY REPORT — results not released"),
        ["noteLbl"] = ("Примітка", "Note"), ["signature"] = ("Підпис", "Signature"),
        ["crit"] = ("КРИТ", "CRIT"), ["years"] = ("р.", "y."), ["page"] = ("Сторінка", "Page"), ["of"] = ("з", "of"),
        ["duplicate"] = ("ДУБЛІКАТ", "DUPLICATE"), ["amended"] = ("ВИПРАВЛЕНО", "AMENDED"),
        ["amendNote"] = ("Версія {0}. Замінює бланк версії {1} від {2}. Причина: {3}", "Version {0}. Replaces report version {1} dated {2}. Reason: {3}"),
        ["dupNote"] = ("Копія бланка версії {0} від {1}. Оригінал збережено в архіві, хеш {2}", "Copy of report version {0} dated {1}. Original kept in the archive, hash {2}"),
        ["external"] = ("Дослідження виконано зовнішньою лабораторією: {0}.", "Test performed by an external laboratory: {0}."),
        ["flagDoc"] = ("оцінено лікарем", "assessed by physician"), ["interp"] = ("Інтерпретація лікаря", "Physician's interpretation"), ["orderInterp"] = ("Висновок лікаря", "Physician's conclusion"),
    };

    internal static string Tx(string lang, string key, params object[] args)
    {
        var (uk, en) = Texts[key];
        var t = lang switch { "en" => en, "both" => uk == en ? uk : uk + " / " + en, _ => uk };
        return args.Length == 0 ? t : string.Format(CultureInfo.InvariantCulture, t, args);
    }

    private sealed class ReportModel
    {
        public LabOrder Order { get; set; } = null!;
        public LabSettings Lab { get; set; } = null!;
        public Dictionary<string, string> Employees { get; set; } = new();
        public string VerifyUrl { get; set; } = "";
        public string QrSvg { get; set; } = "";
        public bool IsPreliminary { get; set; }
        /// <summary>final | preliminary | cito</summary>
        public string Variant { get; set; } = "final";
        public bool ShowCitoBadge { get; set; }
        public Dictionary<string, bool> Templates { get; set; } = new();
        public TimeZoneInfo Zone { get; set; } = LabClock.Zone(null);
        public string Lang { get; set; } = "uk";
        public string Mark { get; set; } = "";
        /// <summary>Інтерпретації лікаря (FR-GAP-013.1): order_test_id → текст; null-ключ (OrderInterpretation) — до замовлення.</summary>
        public Dictionary<string, string> Interpretations { get; set; } = new();
        public string? OrderInterpretation { get; set; }
        /// <summary>Система одиниць бланка (FR-GAP-051) і перераховані значення за id тесту замовлення.</summary>
        public string UnitSystem { get; set; } = ReportUnitSystems.AsEntered;
        public Dictionary<string, (string Value, string Unit, string? Reference)> Converted { get; set; } = new();
        /// <summary>FR-TND-028: order_test_id показників, чий прапорець змінив лікар-лаборант (позначка «оцінено лікарем»).</summary>
        public HashSet<string> FlagOverridden { get; set; } = new();
        /// <summary>FR-TND-027: код показника-групи → назва (ієрархія на бланку).</summary>
        public Dictionary<string, string> GroupNames { get; set; } = new();
        /// <summary>Код методики → назва з довідника (примітка до показника на бланку).</summary>
        public Dictionary<string, string> MethodNames { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public string? MarkNote { get; set; }
        /// <summary>Друкувати значення конфіденційних тестів (FR-GAP-004): явний запит із правом ConfidentialResultsRead або видача за кодом і PIN.</summary>
        public bool IncludeConfidential { get; set; }
        public LabReportTemplate? Tpl { get; set; }
        public string Title => string.IsNullOrWhiteSpace(Tpl?.Title) ? "РЕЗУЛЬТАТИ ЛАБОРАТОРНИХ ДОСЛІДЖЕНЬ" : Tpl!.Title!;
        public string? TitleEn => string.IsNullOrWhiteSpace(Tpl?.Title) && (Tpl?.Languages ?? "uk").Split(',').Contains("en") ? "LABORATORY TEST RESULTS" : null;
        public string? FooterText { get { var f = string.IsNullOrWhiteSpace(Tpl?.FooterText) ? Lab.ReportFooter : Tpl!.FooterText; return Lang == "en" && HasCyrillic(f) ? null : f; } }
    }

    public static string NormalizeVariant(string? variant) => (variant ?? "final").Trim().ToLowerInvariant() switch
    {
        "preliminary" or "prelim" => "preliminary",
        "cito" => "cito",
        _ => "final"
    };

    /// <summary>Позначка «*», «**»… для тестів, виконаних зовнішніми лабораторіями (send-out), — по одній на виконавця.</summary>
    private static string ExternalMark(LabOrderTest t)
    {
        var performers = t.Order?.Tests.Where(x => x.PerformerId != null).Select(x => x.PerformerId).Distinct().OrderBy(x => x).ToList() ?? new();
        var idx = t.PerformerId == null ? -1 : performers.IndexOf(t.PerformerId);
        return idx < 0 ? "" : " " + new string('*', idx + 1);
    }

    private static List<(string Mark, string Text)> ExternalNotes(LabOrder o, string lang) =>
        o.Tests.Where(x => x.PerformerId != null).Select(x => x.PerformerId!).Distinct().OrderBy(x => x)
            .Select((id, i) =>
            {
                var p = o.Tests.First(x => x.PerformerId == id).Performer;
                var text = !string.IsNullOrWhiteSpace(p?.ReportNote) ? p!.ReportNote! : Tx(lang, "external", p?.Name ?? id);
                return (new string('*', i + 1), text);
            }).ToList();

    private async Task<List<LabReportArchive>> ArchiveHeadersAsync(string orderId) =>
        await _db.ReportArchive.AsNoTracking().Where(a => a.OrderId == orderId).OrderBy(a => a.VersionNo)
            .Select(a => new LabReportArchive { Id = a.Id, OrderId = a.OrderId, VersionNo = a.VersionNo, Kind = a.Kind, CreatedOn = a.CreatedOn, AmendReason = a.AmendReason, ContentHash = a.ContentHash }).ToListAsync();

    private async Task<TimeZoneInfo> ZoneAsync() =>
        LabClock.Zone(await _db.Tenants.AsNoTracking().Where(t => t.Id == _db.CurrentTenantId).Select(t => t.TimeZone).FirstOrDefaultAsync());

    private async Task<ReportModel> BuildModelAsync(string orderId, string? host, string? variant = null, string? lang = null, int? archivingVersion = null, string? archivingReason = null, string? units = null,
        bool includeConfidential = false, bool confidentialAuthorized = false, string? templateId = null)
    {
        // FR-GAP-004: значення конфіденційних тестів — лише на явний запит із правом; confidentialAuthorized — видача кодованого результату за кодом і PIN
        if (includeConfidential && !confidentialAuthorized) _policy.Require(nameof(ApplicationOperations.ConfidentialResultsRead));
        var order = await _orders.LoadAsync(orderId);
        if (order.Status is OrderStatuses.New or OrderStatuses.Collected or OrderStatuses.InTransit or OrderStatuses.Received)
            throw new ConflictException($"Бланк недоступний: направлення {order.OrderNumber} має статус «{UkLabels.Status(LisEntities.Order, order.Status)}» (немає результатів)");
        var lab = await _db.LabSettingsAsync() ?? new LabSettings();
        var language = string.IsNullOrWhiteSpace(lang) ? (NormalizeLang(lab.ReportLanguage) ?? "uk") : NormalizeLang(lang) ?? throw ValidationException.Field("lang", "Мова бланка: uk, en або both");
        var employees = await _db.Employees.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.Caption ?? "");
        var zone = await ZoneAsync();
        var baseUrl = (_config["Lab:PublicBaseUrl"] ?? (host != null ? $"http://{host}" : "http://localhost:5055")).TrimEnd('/');
        var token = order.VerifyToken ?? _state.VerifyToken(order.Id, order.ReleasedAt ?? order.CompletedAt ?? order.OrderDatetime);
        var url = $"{baseUrl}/verify/{token}";
        var v = NormalizeVariant(variant);
        var templates = lab.ReportTemplates;
        // FR-TL-020: бланк у вказаній версії шаблону (відтворення архівної копії) або в активній версії варіанта
        var tpl = templateId != null
            ? await _db.ReportTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == templateId) ?? throw NotFoundException.For("Версія шаблону бланка", templateId)
            : await _db.ReportTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.Variant == v && x.IsActive && x.RecordState != RecordStates.Deleted);
        if (templates.TryGetValue(v, out var enabled) && !enabled) throw new ConflictException($"Шаблон бланка «{v}» вимкнено в налаштуваннях лабораторії");
        var allVerified = order.Tests.Where(t => t.Status != OrderTestStatuses.Rejected).All(t => OrderTestStatuses.VerifiedAny.Contains(t.Status));
        var isPreliminary = v == "preliminary" || !allVerified || order.Status != OrderStatuses.Released;
        var model = new ReportModel
        {
            Order = order, Lab = lab, Employees = employees, VerifyUrl = url, QrSvg = templates.TryGetValue("showQr", out var qr) && !qr ? "" : QrSvg.Render(url, 3, 2),
            IsPreliminary = isPreliminary, Variant = v, ShowCitoBadge = v == "cito" || order.IsUrgentCito, Templates = templates, Zone = zone, Lang = language, Tpl = tpl,
            IncludeConfidential = includeConfidential
        };
        // FR-GAP-013.1: інтерпретація лікаря під показником і загальна — в кінці бланка
        var interps = await _db.Interpretations.AsNoTracking().Where(i => i.OrderId == orderId && i.IsCurrent && i.Text != "").ToListAsync();
        model.Interpretations = interps.Where(i => i.OrderTestId != null).GroupBy(i => i.OrderTestId!).ToDictionary(g => g.Key, g => g.OrderByDescending(i => i.Version).First().Text);
        model.OrderInterpretation = interps.Where(i => i.OrderTestId == null).OrderByDescending(i => i.Version).FirstOrDefault()?.Text;
        await ApplyUnitSystemAsync(model, ReportUnitSystems.Normalize(units) ?? ReportUnitSystems.Normalize(lab.ReportUnitSystem) ?? ReportUnitSystems.AsEntered);
        var overridden = await _db.ResultHistory.AsNoTracking().Where(h => h.Action == "FLAG_OVERRIDDEN" && _db.OrderTests.Any(t => t.Id == h.OrderTestId && t.OrderId == orderId)).Select(h => h.OrderTestId).ToListAsync();
        model.FlagOverridden = overridden.ToHashSet();
        var parentCodes = model.Order.Tests.Select(t => t.Test?.ParentTestCode).Where(c => c != null).Distinct().ToList();
        if (parentCodes.Count > 0)
            model.GroupNames = await _db.Tests.AsNoTracking().Where(x => parentCodes.Contains(x.Code)).ToDictionaryAsync(x => x.Code, x => x.Name);
        var methodCodes = model.Order.Tests.Select(t => t.Result?.MethodCode).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().ToList();
        if (methodCodes.Count > 0)
            foreach (var mt in await _db.MethodTypes.AsNoTracking().Where(x => methodCodes.Contains(x.Code)).Select(x => new { x.Code, x.Name }).ToListAsync())
                model.MethodNames[mt.Code] = mt.Name;
        if (!isPreliminary)
        {
            var versions = await ArchiveHeadersAsync(orderId);
            var current = archivingVersion ?? versions.LastOrDefault()?.VersionNo ?? 0;
            if (current > 1)
            {
                var prev = versions.FirstOrDefault(a => a.VersionNo == current - 1);
                var reason = archivingReason ?? versions.FirstOrDefault(a => a.VersionNo == current)?.AmendReason ?? "виправлення результатів";
                model.Mark = "AMENDED";
                model.MarkNote = Tx(language, "amendNote", current, current - 1, prev?.CreatedOn.ToLab(zone).ToString("dd.MM.yyyy HH:mm") ?? "—", reason);
            }
        }
        if (includeConfidential && !confidentialAuthorized) await ConfidentialPolicy.LogReadAsync(_db, _audit, _policy, VisibleTests(model), "report", order);
        return model;
    }

    /// <summary>Варіант preliminary показує лише відкриті пацієнту (released) тести; інші — усі невідхилені.</summary>
    private static IEnumerable<LabOrderTest> VisibleTests(ReportModel m)
    {
        var tests = m.Order.Tests.Where(t => t.Status != OrderTestStatuses.Rejected);
        return m.Variant == "preliminary" ? tests.Where(t => t.ReleasedAt != null) : tests;
    }

    /// <summary>FR-TND-026: методика результату — окремою позначкою після інших (розрахунок, розведення, повтор).</summary>
    internal static string MethodMark(LabOrderTest t, IReadOnlyDictionary<string, string>? names = null)
    {
        var code = t.Result?.MethodCode;
        if (string.IsNullOrWhiteSpace(code) || t.Result!.IsCalculated) return "";
        // лише людська назва методики з довідника; службовий код на бланк не друкується
        return names != null && names.TryGetValue(code, out var name) && !string.IsNullOrWhiteSpace(name) && name != code ? "метод: " + name : "";
    }

    /// <summary>Примітка до показника (у колонці «Показник», не в результаті): розрахунок, розведення, повтор, методика.</summary>
    internal static string TestNote(LabOrderTest t, IReadOnlyDictionary<string, string>? methodNames)
    {
        var parts = new[] { ResultMarks(t), MethodMark(t, methodNames) }.Where(s => s.Length > 0).ToList();
        return parts.Count == 0 ? "" : "(" + string.Join(", ", parts) + ")";
    }

    internal static string ResultMarks(LabOrderTest t)
    {
        var r = t.Result;
        if (r == null) return "";
        var marks = new List<string>();
        if (r.IsCalculated) marks.Add("розрахунок");
        if (r.DilutionFactor is > 1) marks.Add($"розведення 1:{r.DilutionFactor.Value.ToString("0.##", CultureInfo.InvariantCulture)}");
        if (t.RerunCount > 0 && !r.IsCalculated) marks.Add("повторний аналіз");
        return string.Join(", ", marks);
    }

    private static string FlagLabel(string flag, string lang) => flag switch
    {
        ResultFlags.Low => "↓", ResultFlags.High => "↑", ResultFlags.CritLow => "↓↓ " + Tx(lang == "both" ? "en" : lang, "crit"), ResultFlags.CritHigh => "↑↑ " + Tx(lang == "both" ? "en" : lang, "crit"), ResultFlags.Abnormal => "!", _ => ""
    };

    private static string Age(OrdPatient? p, DateTime at, string lang = "uk") => p?.Birthday == null ? "" : $"{AgeUnits.AgeYears(p.Birthday.Value, at)} {Tx(lang == "both" ? "en" : lang, "years")}";

    private static string GenderText(OrdPatient? p, string lang) => p?.Gender == "M" ? Tx(lang, "male") : p?.Gender == "F" ? Tx(lang, "female") : "—";

    private static string TestTitle(LabOrderTest t, string lang)
    {
        var en = t.Test?.NameEn;
        if (string.IsNullOrWhiteSpace(en)) return t.TestName;
        return lang switch { "en" => en, "both" => en.Equals(t.TestName, StringComparison.OrdinalIgnoreCase) ? t.TestName : $"{t.TestName} / {en}", _ => t.TestName };
    }

    private static string GroupTitle(LabOrderTest t, string lang)
    {
        var p = t.Profile;
        if (p == null) return Tx(lang, "single");
        if (string.IsNullOrWhiteSpace(p.NameEn)) return p.Name;
        return lang switch { "en" => p.NameEn, "both" => $"{p.Name} / {p.NameEn}", _ => p.Name };
    }

    private static bool HasCyrillic(string? s) => s != null && s.Any(ch => ch is >= 'Ѐ' and <= 'ӿ');

    private static string? PrintableComment(LabOrderTest t, string lang)
    {
        var c = t.Result?.VerificationComment ?? t.Result?.OperatorComment;
        if (string.IsNullOrWhiteSpace(c)) return null;
        if (c.StartsWith(ImportService.ImportCommentPrefix, StringComparison.Ordinal)) return null;
        if (c.StartsWith(ResultPipelineService.CalcCommentPrefix, StringComparison.Ordinal)) return null;
        if (lang == "en" && HasCyrillic(c)) return null;
        return c;
    }

    private static string MarkText(ReportModel m) => m.Mark == "AMENDED" ? Tx(m.Lang, "amended") : m.Mark == "DUPLICATE" ? Tx(m.Lang, "duplicate") : "";

    private static string FormatValue(LabOrderTest t, string lang)
    {
        var r = t.Result;
        if (r == null) return "—";
        var val = DtoMapper.FormatValue(r.NumericValue, r.StringValue, t.Test?.DecimalPlaces ?? 2);
        return r.NumericValue.HasValue && lang != "en" ? val.Replace('.', ',') : val;
    }

    /// <summary>FR-GAP-051: показ числових результатів у обраній системі одиниць (SI / традиційні) за правилами перерахунку показника.</summary>
    private async Task ApplyUnitSystemAsync(ReportModel m, string system)
    {
        m.UnitSystem = system;
        if (system == ReportUnitSystems.AsEntered) return;
        var codes = m.Order.Tests.Select(t => t.TestCode).Distinct().ToList();
        var rules = await _db.UnitConversions.AsNoTracking().Where(c => c.IsActive && codes.Contains(c.TestCode)).ToListAsync();
        if (rules.Count == 0) return;
        var units = await _db.Units.AsNoTracking().Where(u => u.RecordState != RecordStates.Deleted).ToListAsync();
        foreach (var t in m.Order.Tests)
        {
            var r = t.Result;
            if (r?.NumericValue == null) continue;
            var c = UnitCatalog.ConvertForSystem(t.TestCode, r.NumericValue.Value, r.Unit ?? t.Test?.Unit, r.NormLow, r.NormHigh, system, units, rules);
            if (c == null) continue;
            var dp = t.Test?.DecimalPlaces ?? 2;
            string F(double v) { var s = Math.Round(v, dp, MidpointRounding.AwayFromZero).ToString("0." + new string('#', Math.Max(dp, 1)), CultureInfo.InvariantCulture); return m.Lang == "en" ? s : s.Replace('.', ','); }
            var reference = c.NormLow != null && c.NormHigh != null ? $"{F(c.NormLow.Value)} – {F(c.NormHigh.Value)}" : c.NormLow != null ? $"> {F(c.NormLow.Value)}" : c.NormHigh != null ? $"< {F(c.NormHigh.Value)}" : r.ReferenceDisplay;
            m.Converted[t.Id] = (F(c.Value), c.Unit.Name, reference);
        }
    }

    private static string ShownValue(ReportModel m, LabOrderTest t, LabTestResult? r, string val) => r != null && m.Converted.TryGetValue(t.Id, out var c) ? c.Value : val;
    private static string? ShownUnit(ReportModel m, LabOrderTest t, LabTestResult? r) => r != null && m.Converted.TryGetValue(t.Id, out var c) ? c.Unit : r?.Unit ?? t.Test?.Unit;
    private static string? ShownRef(ReportModel m, LabOrderTest t, LabTestResult? r) => r != null && m.Converted.TryGetValue(t.Id, out var c) ? c.Reference : r?.ReferenceDisplay;

    public async Task<string> HtmlAsync(string orderId, string? host, string? variant = null, string? lang = null, string? units = null, bool includeConfidential = false, string? templateId = null)
    {
        var m = await BuildModelAsync(orderId, host, variant, lang, units: units, includeConfidential: includeConfidential, templateId: templateId);
        return RenderHtml(m);
    }

    /// <summary>Бланк кодованого результату, виданий за кодом і PIN (FR-GAP-004.5): зі значеннями, без права ConfidentialResultsRead.</summary>
    public async Task<string> IssuedByPinHtmlAsync(string orderId, string? host)
    {
        var m = await BuildModelAsync(orderId, host, "final", null, includeConfidential: true, confidentialAuthorized: true);
        return RenderHtml(m);
    }

    /// <summary>Значення тесту на бланку приховано: конфіденційний тест без явного запиту з правом (FR-GAP-004).</summary>
    private static bool Hidden(ReportModel m, LabOrderTest t) => !m.IncludeConfidential && ConfidentialPolicy.IsConfidential(t, m.Order);

    private static string RenderHtml(ReportModel m)
    {
        var o = m.Order; var lab = m.Lab; var L = m.Lang;
        string H(string? s) => WebUtility.HtmlEncode(s ?? "");
        var sb = new StringBuilder();
        sb.Append($"<!doctype html><html lang=\"{(L == "en" ? "en" : "uk")}\"><head><meta charset=\"utf-8\"><title>").Append(H(Tx(L, "doc"))).Append(' ').Append(H(o.OrderNumber)).Append("</title>");
        sb.Append("<style>@page{size:A4;margin:15mm}body{font-family:'Source Sans Pro',Arial,sans-serif;font-size:11pt;color:#212121;margin:0}.hdr{display:flex;justify-content:space-between;border-bottom:3px solid #4274A7;padding-bottom:8px}.hdr h1{margin:0;font-size:15pt;color:#4274A7}.hdr .req{font-size:9pt;color:#555}.meta{display:flex;justify-content:space-between;margin:10px 0;font-size:10pt}.meta table td{padding:1px 8px 1px 0}table.res{width:100%;border-collapse:collapse;margin-top:8px}table.res th{background:#eef3f9;border:1px solid #bbb;padding:4px 6px;text-align:left;font-size:10pt}table.res td{border:1px solid #bbb;padding:3px 6px}.grp{background:#f7f7f7;font-weight:bold}.LOW,.HIGH,.ABNORMAL{color:#b45309;font-weight:bold}.CRIT_LOW,.CRIT_HIGH{color:#b91c1c;font-weight:bold;background:#fee2e2}.foot{margin-top:16px;display:flex;justify-content:space-between;align-items:flex-end;font-size:9.5pt}.prelim{color:#b91c1c;font-weight:bold;border:1px solid #b91c1c;padding:2px 6px;display:inline-block}.small{font-size:8.5pt;color:#555}.wm{position:fixed;top:40%;left:10%;right:10%;text-align:center;font-size:64pt;color:rgba(185,28,28,.12);transform:rotate(-25deg);pointer-events:none;font-weight:bold}.cito{display:inline-block;background:#b91c1c;color:#fff;font-weight:bold;padding:2px 10px;border-radius:4px;margin-left:8px}.mark{text-align:center;margin:8px 0}.mark b{display:inline-block;border:2px solid #b45309;color:#b45309;padding:2px 12px;font-size:13pt}</style></head><body>");
        if (m.IsPreliminary) sb.Append($"<div class=\"wm\">{H(Tx(L, "prelimWm"))}</div>");
        sb.Append($"<div class=\"hdr\"><div><h1>{H(lab.Name)}</h1><div class=\"req\">{H(lab.Address)}<br>{H(Tx(L == "both" ? "en" : L, "tel"))}: {H(lab.Phone)} · {H(lab.Email)}<br>{H(lab.LicenseNumber)} · ЄДРПОУ {H(lab.Edrpou)}</div></div>");
        if (!string.IsNullOrEmpty(lab.LogoBase64)) sb.Append($"<img src=\"{H(lab.LogoBase64)}\" style=\"height:48px\">");
        sb.Append("</div>");
        sb.Append($"<h2 style=\"text-align:center;margin:10px 0 4px;font-size:14pt\">{H(string.IsNullOrWhiteSpace(m.Tpl?.Title) ? Tx(L, "title") : m.Title)} № {H(o.OrderNumber)}{(m.ShowCitoBadge ? "<span class=\"cito\">CITO</span>" : "")}</h2>");
        if (m.Mark != "") sb.Append($"<div class=\"mark\"><b>{H(MarkText(m))}</b>{(m.MarkNote != null ? $"<div class=\"small\">{H(m.MarkNote)}</div>" : "")}</div>");
        if (m.TitleEn != null && L == "uk") sb.Append($"<div style=\"text-align:center;color:#555;margin-bottom:4px\">{H(m.TitleEn)} № {H(o.OrderNumber)}</div>");
        if (!string.IsNullOrWhiteSpace(m.Tpl?.HeaderNote)) sb.Append($"<div style=\"text-align:center\" class=\"small\">{H(m.Tpl!.HeaderNote)}</div>");
        if (m.IsPreliminary) sb.Append($"<div style=\"text-align:center\"><span class=\"prelim\">{H(Tx(L, "prelimBanner"))}</span></div>");
        var p = o.Patient;
        sb.Append("<div class=\"meta\"><table>");
        // FR-GAP-004: анонімне замовлення — лише код пацієнта, без дати народження й телефону
        if (o.IsAnonymous) sb.Append($"<tr><td><b>{H(Tx(L, "patient"))}:</b></td><td>{H(ConfidentialPolicy.PrintedPatientName(o))}</td></tr><tr><td><b>{H(Tx(L, "dob"))}:</b></td><td>—</td></tr>");
        else sb.Append($"<tr><td><b>{H(Tx(L, "patient"))}:</b></td><td>{H(p?.Caption)}</td></tr><tr><td><b>{H(Tx(L, "dob"))}:</b></td><td>{(p?.Birthday?.ToString("dd.MM.yyyy") ?? "—")} ({Age(p, o.OrderDatetime, L)}), {H(Tx(L, "sex"))}: {H(GenderText(p, L))}</td></tr>");
        sb.Append($"<tr><td><b>{H(Tx(L, "phone"))}:</b></td><td>{(o.IsAnonymous ? "—" : H(p?.Phone))}</td></tr><tr><td><b>{H(Tx(L, "referral"))}:</b></td><td>{H(o.Doctor?.Caption ?? "—")} {(o.Department != null ? "· " + H(o.Department.Name) : "")}</td></tr></table>");
        sb.Append("<table>");
        sb.Append($"<tr><td><b>{H(Tx(L, "ordered"))}:</b></td><td>{o.OrderDatetime.ToLab(m.Zone):dd.MM.yyyy HH:mm}{(o.IsUrgentCito ? " <b style=\"color:#b91c1c\">CITO</b>" : "")}</td></tr>");
        var collected = o.Samples.Where(s => s.CollectedAt != null).Select(s => s.CollectedAt).Min();
        sb.Append($"<tr><td><b>{H(Tx(L, "collected"))}:</b></td><td>{(collected?.ToLab(m.Zone).ToString("dd.MM.yyyy HH:mm") ?? "—")}</td></tr>");
        sb.Append($"<tr><td><b>{H(Tx(L, "released"))}:</b></td><td>{(o.ReleasedAt?.ToLab(m.Zone).ToString("dd.MM.yyyy HH:mm") ?? "—")}</td></tr><tr><td><b>{H(Tx(L, "barcodes"))}:</b></td><td>{string.Join(", ", o.Samples.Select(s => s.Barcode))}</td></tr></table></div>");

        sb.Append($"<table class=\"res\"><tr><th style=\"width:38%\">{H(Tx(L, "test"))}</th><th>{H(Tx(L, "result"))}</th><th>{H(Tx(L, "unit"))}</th><th>{H(Tx(L, "ref"))}</th><th>{H(Tx(L, "flag"))}</th><th>{H(Tx(L, "prev"))}</th></tr>");
        foreach (var grp in VisibleTests(m).OrderBy(t => t.DisplayOrder).GroupBy(t => GroupTitle(t, L)))
        {
            sb.Append($"<tr class=\"grp\"><td colspan=\"6\">{H(grp.Key)}</td></tr>");
            string? lastParent = null;
            foreach (var t in grp)
            {
                var parentCode = t.Test?.ParentTestCode;
                if (parentCode != null && parentCode != lastParent)
                    sb.Append($"<tr class=\"grp2\"><td colspan=\"6\" style=\"padding-left:10px\"><b>{H(m.GroupNames.GetValueOrDefault(parentCode, parentCode))}</b></td></tr>");
                lastParent = parentCode;
                var r = t.Result;
                var hidden = Hidden(m, t);
                var val = hidden ? (r == null ? "—" : ConfidentialPolicy.ReportMessage) : FormatValue(t, L);
                var cls = hidden ? "" : r?.Flag ?? "";
                var prev = !hidden && r?.PreviousValue != null ? $"{r.PreviousValue.Value.ToString("0.##", CultureInfo.InvariantCulture)} ({r.PreviousAt?.ToLab(m.Zone):dd.MM.yy}) {(r.DeltaPercent.HasValue ? $"Δ{r.DeltaPercent:+0.0;-0.0}%" : "")}" : "";
                var unverified = r != null && !OrderTestStatuses.VerifiedAny.Contains(t.Status) ? $" <span class=\"small\">{H(Tx(L, "unverified"))}</span>" : "";
                sb.Append($"<tr><td{(parentCode != null ? " style=\"padding-left:22px\"" : "")}>{H(TestTitle(t, L))}{ExternalMark(t)}{(t.IsReflex ? " <span class=\"small\">(reflex)</span>" : "")}{(TestNote(t, m.MethodNames) is { Length: > 0 } note ? $" <span class=\"small\">{H(note)}</span>" : "")}</td><td class=\"{cls}\">{H(hidden ? val : ShownValue(m, t, r, val))}{unverified}</td><td>{H(UnitText.Pretty(r?.Unit ?? t.Test?.Unit))}</td><td>{H(hidden ? "" : r?.ReferenceDisplay)}</td><td class=\"{cls}\">{FlagLabel(hidden ? "" : r?.Flag ?? "", L)}{(m.FlagOverridden.Contains(t.Id) ? $" <span class=\"small\">({H(Tx(L, "flagDoc"))})</span>" : "")}</td><td class=\"small\">{H(prev)}</td></tr>");
                if (!hidden && m.Interpretations.TryGetValue(t.Id, out var interp))
                    sb.Append($"<tr class=\"interp\"><td colspan=\"6\"><span class=\"small\"><b>{H(Tx(L, "interp"))}:</b> {H(interp)}</span></td></tr>");
            }
        }
        sb.Append("</table>");
        foreach (var note in ExternalNotes(o, L)) sb.Append($"<p class=\"small\"><b>{H(note.Mark)}</b> {H(note.Text)}</p>");
        var comments = o.Tests.Where(t => PrintableComment(t, L) != null).ToList();
        if (!string.IsNullOrWhiteSpace(m.OrderInterpretation))
            sb.Append($"<div class=\"interp-order\" style=\"margin-top:8px;padding:6px 8px;border:1px solid #bbb;background:#fafafa\"><b>{H(Tx(L, "orderInterp"))}:</b><br>{H(m.OrderInterpretation).Replace("\n", "<br>")}</div>");
        if (comments.Count > 0)
        {
            sb.Append($"<p class=\"small\"><b>{H(Tx(L, "comments"))}:</b><br>");
            foreach (var t in comments) sb.Append($"{H(t.TestCode)}: {H(PrintableComment(t, L))}<br>");
            sb.Append("</p>");
        }
        var doctors = o.Tests.Select(t => t.Result?.VerifiedById).Where(v => v != null).Distinct().Select(v => m.Employees.TryGetValue(v!, out var n) ? n : v!).ToList();
        var autoCount = o.Tests.Count(t => t.Result?.IsAutoVerified == true);
        sb.Append("<div class=\"foot\"><div>");
        sb.Append($"<b>{H(Tx(L, "physician"))}:</b> {H(doctors.Count > 0 ? string.Join(", ", doctors) : "—")}{(autoCount > 0 ? $"<br><span class=\"small\">{H(Tx(L, "auto", autoCount))}</span>" : "")}");
        sb.Append($"<br><b>{H(Tx(L, "director"))}:</b> {H(lab.DirectorName)}<br><span class=\"small\">{H(m.FooterText)}</span></div>");
        sb.Append($"<div style=\"text-align:center\">{m.QrSvg}<div class=\"small\">{H(Tx(L, "auth"))}:<br>{H(m.VerifyUrl)}</div></div></div>");
        sb.Append("</body></html>");
        return sb.ToString();
    }

    /// <summary>PDF не сформовано (збій рушія): користувач отримує зрозумілу помилку замість підміненого HTML.</summary>
    public static LisException PdfUnavailable() =>
        new(503, Localization.ApiText.Text("Report.PdfUnavailable.Title"), Localization.ApiText.Text("Report.PdfUnavailable.Detail")) { Code = "PDF_UNAVAILABLE" };

    /// <summary>PDF через QuestPDF (шрифт Lato з кирилицею вбудований у бібліотеку). Повертає null, якщо генерація недоступна.</summary>
    public async Task<byte[]?> PdfAsync(string orderId, string? host, string? variant = null, string? pageSize = null, string? lang = null, string? units = null, bool includeConfidential = false, string? templateId = null, bool confidentialAuthorized = false)
    {
        var m = await BuildModelAsync(orderId, host, variant, lang, units: units, includeConfidential: includeConfidential, templateId: templateId, confidentialAuthorized: confidentialAuthorized);
        return RenderPdf(m, pageSize);
    }

    private byte[]? RenderPdf(ReportModel m, string? pageSize = null)
    {
        try
        {
            return BuildDocument(m, pageSize).GeneratePdf();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Генерація PDF недоступна (QuestPDF/Skia)");
            return null;
        }
    }

    /// <summary>Документ QuestPDF бланка: з нього формуються PDF і растрові формати (JPEG/PNG, FR-TND-008).</summary>
    private static Document BuildDocument(ReportModel m, string? pageSize = null)
    {
        var L1 = m.Lang == "both" ? "en" : m.Lang;
        var isA5 = (pageSize ?? "").Trim().Equals("A5", StringComparison.OrdinalIgnoreCase)
                   || (m.Templates.TryGetValue("pageSizeA5", out var a5) && a5);

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(isA5 ? PageSizes.A5 : PageSizes.A4);
                page.Margin(isA5 ? 10 : 15, Unit.Millimetre);
                page.DefaultTextStyle(x => x.FontSize(isA5 ? 8f : 9.5f).FontFamily("Lato"));
                if (m.IsPreliminary) page.Background().AlignCenter().AlignMiddle().Rotate(-25).Text(Tx(L1, "prelimWm")).FontSize(isA5 ? 54 : 72).Bold().FontColor("#F5D0D0");
                page.Header().Element(c => ComposeHeader(c, m));
                page.Content().Element(c => ComposeContent(c, m));
                page.Footer().AlignCenter().Text(t => { t.Span(Tx(L1, "page") + " "); t.CurrentPageNumber(); t.Span(" " + Tx(L1, "of") + " "); t.TotalPages(); });
            });
        });
    }

    public async Task<string> ReferralHtmlAsync(string orderId, string? host)
    {
        var order = await _orders.LoadAsync(orderId);
        var lab = await _db.LabSettingsAsync() ?? new LabSettings();
        string H(string? s) => WebUtility.HtmlEncode(s ?? "");
        var refNum = order.Referral?.RefNumber ?? order.PaperReferral?.RefNumber;
        var p = order.Patient;

        var sb = new StringBuilder();
        sb.Append("<!doctype html><html lang=\"uk\"><head><meta charset=\"utf-8\"><title>Направлення ").Append(H(order.OrderNumber)).Append("</title>");
        sb.Append("<style>@page{size:A4;margin:15mm}body{font-family:'Source Sans Pro',Arial,sans-serif;font-size:11pt;color:#212121;margin:0}.hdr{display:flex;justify-content:space-between;border-bottom:3px solid #4274A7;padding-bottom:8px}.meta{display:flex;justify-content:space-between;margin:10px 0;font-size:10pt}table{width:100%;border-collapse:collapse;margin-top:8px}th{background:#eef3f9;border:1px solid #bbb;padding:4px 6px;text-align:left;font-size:10pt}td{border:1px solid #bbb;padding:4px 6px}.foot{margin-top:20px;display:flex;justify-content:space-between}</style></head><body>");
        sb.Append($"<div class=\"hdr\"><div><h1 style=\"margin:0;font-size:15pt;color:#4274A7\">{H(lab.Name)}</h1><div style=\"font-size:9pt;color:#555\">{H(lab.Address)} · Тел.: {H(lab.Phone)}</div></div></div>");
        sb.Append($"<h2 style=\"text-align:center;margin:12px 0 6px;font-size:14pt\">НАПРАВЛЕННЯ НА ЛАБОРАТОРНІ ДОСЛІДЖЕННЯ № {H(order.OrderNumber)}</h2>");
        if (!string.IsNullOrEmpty(refNum)) sb.Append($"<div style=\"text-align:center;font-size:10pt;color:#555\">Електронне/паперове направлення: <b>{H(refNum)}</b></div>");

        sb.Append("<div class=\"meta\"><table>");
        sb.Append($"<tr><td><b>Пацієнт:</b></td><td>{H(order.IsAnonymous ? ConfidentialPolicy.PrintedPatientName(order) : p?.Caption)}</td><td><b>Дата нар.:</b></td><td>{(order.IsAnonymous ? "—" : $"{p?.Birthday?.ToString("dd.MM.yyyy") ?? "—"} ({Age(p, order.OrderDatetime)})")}</td></tr>");
        sb.Append($"<tr><td><b>Стать:</b></td><td>{(p?.Gender == "M" ? "чоловіча" : p?.Gender == "F" ? "жіноча" : "—")}</td><td><b>Телефон:</b></td><td>{H(p?.Phone ?? "—")}</td></tr>");
        sb.Append($"<tr><td><b>Лікар:</b></td><td>{H(order.Doctor?.Caption ?? "—")}</td><td><b>Відділення:</b></td><td>{H(order.Department?.Name ?? "—")}</td></tr>");
        if (!string.IsNullOrEmpty(order.Icd10Code)) sb.Append($"<tr><td><b>Діагноз МКХ-10:</b></td><td colspan=\"3\">{H(order.Icd10Code)}</td></tr>");
        sb.Append("</table></div>");

        sb.Append("<h3>Призначені проби та біоматеріали</h3><table><tr><th>Штрихкод</th><th>Пробірка / Контейнер</th><th>Біоматеріал</th><th>Статус</th></tr>");
        foreach (var s in order.Samples)
            sb.Append($"<tr><td><b>{H(s.Barcode)}</b></td><td>{H(s.TubeType?.Name)}</td><td>{H(s.BiomaterialType?.Name)}</td><td>{H(s.Status)}</td></tr>");
        sb.Append("</table>");

        sb.Append("<h3>Перелік досліджень</h3><table><tr><th>Код</th><th>Дослідження</th><th>Профіль</th></tr>");
        foreach (var t in order.Tests.OrderBy(x => x.DisplayOrder))
            sb.Append($"<tr><td>{H(t.TestCode)}</td><td>{H(t.TestName)}</td><td>{H(t.Profile?.Name ?? "—")}</td></tr>");
        sb.Append("</table>");

        sb.Append("<div style=\"margin-top:14px;padding:8px;background:#f9f9f9;border:1px solid #ddd;font-size:9pt\"><b>Пам'ятка пацієнту:</b> Більшість аналізів крові здаються натще (8-12 годин голодування). За добу виключити жирну їжу, алкоголь та фізичні навантаження.</div>");
        sb.Append($"<div class=\"foot\"><div><b>Направлення сформовано:</b> {order.OrderDatetime.ToLocalTime():dd.MM.yyyy HH:mm}</div><div><b>Підпис лікаря / реєстратора:</b> ____________________</div></div>");
        sb.Append("</body></html>");
        return sb.ToString();
    }

    public async Task<byte[]?> ReferralPdfAsync(string orderId, string? host)
    {
        var order = await _orders.LoadAsync(orderId);
        var lab = await _db.LabSettingsAsync() ?? new LabSettings();
        var p = order.Patient;
        var refNum = order.Referral?.RefNumber ?? order.PaperReferral?.RefNumber;
        var baseUrl = (_config["Lab:PublicBaseUrl"] ?? (host != null ? $"http://{host}" : "http://localhost:5055")).TrimEnd('/');
        var token = order.VerifyToken ?? _state.VerifyToken(order.Id, order.ReleasedAt ?? order.CompletedAt ?? order.OrderDatetime);
        var qrSvg = QrSvg.Render($"{baseUrl}/verify/{token}", 3, 2);

        try
        {
            var doc = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(12, Unit.Millimetre);
                    page.DefaultTextStyle(x => x.FontSize(9f).FontFamily("Lato"));

                    page.Header().Column(col =>
                    {
                        col.Item().BorderBottom(2).BorderColor("#4274A7").PaddingBottom(4).Row(r =>
                        {
                            r.RelativeItem().Column(cc =>
                            {
                                cc.Item().Text(lab.Name).FontSize(13).Bold().FontColor("#4274A7");
                                cc.Item().Text($"{lab.Address}  ·  Тел.: {lab.Phone}").FontSize(8).FontColor("#555");
                            });
                            r.ConstantItem(60).Svg(qrSvg);
                        });
                        col.Item().PaddingTop(6).AlignCenter().Text($"НАПРАВЛЕННЯ НА ЛАБОРАТОРНІ ДОСЛІДЖЕННЯ № {order.OrderNumber}").FontSize(12).Bold();
                        if (!string.IsNullOrEmpty(refNum))
                            col.Item().AlignCenter().Text($"Е-направлення: {refNum}").FontSize(8.5f).FontColor("#555");
                    });

                    page.Content().PaddingTop(6).Column(col =>
                    {
                        col.Item().Border(0.5f).BorderColor("#bbb").Padding(5).Row(r =>
                        {
                            r.RelativeItem().Column(cc =>
                            {
                                cc.Item().Text(t => { t.Span("Пацієнт: ").Bold(); t.Span(order.IsAnonymous ? ConfidentialPolicy.PrintedPatientName(order) : p?.Caption ?? "—"); });
                                cc.Item().Text(t => { t.Span("Дата народження: ").Bold(); t.Span($"{p?.Birthday:dd.MM.yyyy} ({Age(p, order.OrderDatetime)}), стать: {(p?.Gender == "M" ? "чоловіча" : p?.Gender == "F" ? "жіноча" : "—")}"); });
                                cc.Item().Text(t => { t.Span("Телефон: ").Bold(); t.Span(p?.Phone ?? "—"); });
                            });
                            r.RelativeItem().Column(cc =>
                            {
                                cc.Item().Text(t => { t.Span("Дата створення: ").Bold(); t.Span($"{order.OrderDatetime.ToLocalTime():dd.MM.yyyy HH:mm}"); });
                                cc.Item().Text(t => { t.Span("Лікар: ").Bold(); t.Span(order.Doctor?.Caption ?? "—"); });
                                cc.Item().Text(t => { t.Span("Відділення: ").Bold(); t.Span(order.Department?.Name ?? "—"); });
                                if (!string.IsNullOrEmpty(order.Icd10Code))
                                    cc.Item().Text(t => { t.Span("МКХ-10: ").Bold(); t.Span(order.Icd10Code); });
                            });
                        });

                        col.Item().PaddingTop(8).Text("Призначені проби та маркування:").Bold();
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(cd => { cd.RelativeColumn(2.5f); cd.RelativeColumn(2.5f); cd.RelativeColumn(2f); cd.RelativeColumn(3f); });
                            table.Header(h =>
                            {
                                h.Cell().Background("#eef3f9").Border(0.5f).BorderColor("#bbb").Padding(3).Text("Штрихкод").Bold();
                                h.Cell().Background("#eef3f9").Border(0.5f).BorderColor("#bbb").Padding(3).Text("Пробірка").Bold();
                                h.Cell().Background("#eef3f9").Border(0.5f).BorderColor("#bbb").Padding(3).Text("Біоматеріал").Bold();
                                h.Cell().Background("#eef3f9").Border(0.5f).BorderColor("#bbb").Padding(3).Text("Зразок штрихкоду").Bold();
                            });
                            foreach (var s in order.Samples)
                            {
                                table.Cell().Border(0.5f).BorderColor("#bbb").Padding(3).Text(s.Barcode).Bold();
                                table.Cell().Border(0.5f).BorderColor("#bbb").Padding(3).Text(s.TubeType?.Name ?? "—");
                                table.Cell().Border(0.5f).BorderColor("#bbb").Padding(3).Text(s.BiomaterialType?.Name ?? "—");
                                var svg = TubeBarcodeGenerator.RenderSvg(s.Barcode, null, 24, 1, false);
                                table.Cell().Border(0.5f).BorderColor("#bbb").Padding(2).Height(8, Unit.Millimetre).Svg(svg);
                            }
                        });

                        col.Item().PaddingTop(8).Text("Перелік призначених досліджень:").Bold();
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(cd => { cd.RelativeColumn(1.5f); cd.RelativeColumn(4f); cd.RelativeColumn(3f); });
                            table.Header(h =>
                            {
                                h.Cell().Background("#eef3f9").Border(0.5f).BorderColor("#bbb").Padding(3).Text("Код").Bold();
                                h.Cell().Background("#eef3f9").Border(0.5f).BorderColor("#bbb").Padding(3).Text("Дослідження").Bold();
                                h.Cell().Background("#eef3f9").Border(0.5f).BorderColor("#bbb").Padding(3).Text("Профіль / Група").Bold();
                            });
                            foreach (var t in order.Tests.OrderBy(x => x.DisplayOrder))
                            {
                                table.Cell().Border(0.5f).BorderColor("#bbb").Padding(3).Text(t.TestCode);
                                table.Cell().Border(0.5f).BorderColor("#bbb").Padding(3).Text(t.TestName);
                                table.Cell().Border(0.5f).BorderColor("#bbb").Padding(3).Text(t.Profile?.Name ?? "Окреме дослідження");
                            }
                        });

                        col.Item().PaddingTop(10).Background("#f8f9fa").Border(0.5f).BorderColor("#ddd").Padding(5).Column(cc =>
                        {
                            cc.Item().Text("Пам'ятка пацієнту щодо підготовки:").Bold().FontSize(8.5f);
                            cc.Item().Text("• Здавати кров рекомендується вранці натщесерце (після 8-12 годин нічного голодування).").FontSize(8f);
                            cc.Item().Text("• За 24 години уникати жирної їжі, алкоголю, важких фізичних навантажень.").FontSize(8f);
                            cc.Item().Text("• До забору крові дозволяється випити невелику кількість негазованої чистої води.").FontSize(8f);
                        });

                        col.Item().PaddingTop(16).Row(r =>
                        {
                            r.RelativeItem().Text($"Дата направлення: {order.OrderDatetime.ToLocalTime():dd.MM.yyyy}").FontSize(8.5f);
                            r.RelativeItem().AlignRight().Text("Підпис лікаря / реєстратора: ____________").FontSize(8.5f);
                        });
                    });

                    page.Footer().AlignCenter().Text(t => { t.Span("Сторінка "); t.CurrentPageNumber(); t.Span(" з "); t.TotalPages(); });
                });
            });
            return doc.GeneratePdf();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Генерація PDF направлення недоступна");
            return null;
        }
    }

    public async Task<byte[]?> BarcodesPdfAsync(string orderId)
    {
        var order = await _orders.LoadAsync(orderId);
        try
        {
            var doc = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(12, Unit.Millimetre);
                    page.DefaultTextStyle(x => x.FontSize(9f).FontFamily("Lato"));

                    page.Header().BorderBottom(1).BorderColor("#ccc").PaddingBottom(4).Row(r =>
                    {
                        r.RelativeItem().Text($"АРКУШ ШТРИХКОДІВ ДО ЗАМОВЛЕННЯ № {order.OrderNumber}").FontSize(12).Bold();
                        r.AutoItem().Text($"Пацієнт: {ConfidentialPolicy.PrintedPatientName(order)}").FontSize(9.5f);
                    });

                    page.Content().PaddingTop(10).Table(table =>
                    {
                        table.ColumnsDefinition(cd =>
                        {
                            cd.RelativeColumn();
                            cd.RelativeColumn();
                        });

                        foreach (var s in order.Samples)
                        {
                            table.Cell().Border(0.5f).BorderColor("#aaa").Padding(8).Column(col =>
                            {
                                col.Item().Row(r =>
                                {
                                    r.RelativeItem().Text(s.TubeType?.Name ?? "Пробірка").Bold().FontSize(10f);
                                    r.AutoItem().Text(s.BiomaterialType?.Name ?? "").FontSize(8f);
                                });
                                var svg = TubeBarcodeGenerator.RenderSvg(s.Barcode, null, 40, 2, false);
                                col.Item().PaddingVertical(4).Height(14, Unit.Millimetre).Svg(svg);
                                col.Item().Row(r =>
                                {
                                    r.RelativeItem().Text(s.Barcode).Bold().FontSize(11f);
                                    r.AutoItem().Text($"Замовлення №{order.OrderNumber}").FontSize(8f);
                                });
                                col.Item().Text(ConfidentialPolicy.PrintedPatientName(order)).FontSize(8.5f);
                            });
                        }
                    });

                    page.Footer().AlignCenter().Text(t => { t.Span("Сторінка "); t.CurrentPageNumber(); t.Span(" з "); t.TotalPages(); });
                });
            });
            return doc.GeneratePdf();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Генерація PDF штрихкодів недоступна");
            return null;
        }
    }

    private const string Brand = "#4274A7", BrandLight = "#eef3f9", Line = "#cfd8e3";

    /// <summary>Логотип лабораторії з data-URI: SVG або растр (PNG/JPEG); некоректний логотип пропускається.</summary>
    private static void ComposeLogo(IContainer c, string? dataUri)
    {
        if (string.IsNullOrWhiteSpace(dataUri) || !dataUri.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            var comma = dataUri.IndexOf(',');
            if (comma < 0) return;
            var raw = Convert.FromBase64String(dataUri[(comma + 1)..]);
            if (dataUri.StartsWith("data:image/svg", StringComparison.OrdinalIgnoreCase)) c.Width(54).Height(54).Svg(Encoding.UTF8.GetString(raw));
            else c.Width(54).Height(54).Image(raw).FitArea();
        }
        catch (FormatException) { }
    }

    private static void ComposeHeader(IContainer c, ReportModel m)
    {
        var lab = m.Lab; var o = m.Order; var L = m.Lang; var L1 = L == "both" ? "en" : L;
        c.Column(col =>
        {
            col.Item().Height(6).Background(Brand);
            col.Item().BorderBottom(1.2f).BorderColor(Brand).PaddingVertical(6).Row(r =>
            {
                if (!string.IsNullOrWhiteSpace(lab.LogoBase64)) r.ConstantItem(62).AlignMiddle().Element(x => ComposeLogo(x, lab.LogoBase64));
                r.RelativeItem().AlignMiddle().Column(cc =>
                {
                    cc.Item().Text(lab.Name).FontSize(14).Bold().FontColor(Brand);
                    cc.Item().Text($"{lab.Address}  ·  {Tx(L1, "tel")}: {lab.Phone}  ·  {lab.Email}").FontSize(8).FontColor("#555");
                    cc.Item().Text($"{lab.LicenseNumber}  ·  ЄДРПОУ {lab.Edrpou}").FontSize(8).FontColor("#555");
                });
                if (!string.IsNullOrEmpty(m.QrSvg)) r.ConstantItem(70).Svg(m.QrSvg);
            });
            col.Item().PaddingTop(6).AlignCenter().Text(t => { t.Span($"{(string.IsNullOrWhiteSpace(m.Tpl?.Title) ? Tx(L, "title") : m.Title)} № {o.OrderNumber}").FontSize(12).Bold(); if (m.ShowCitoBadge) t.Span("   CITO").FontSize(12).Bold().FontColor("#b91c1c"); });
            if (m.Mark != "")
            {
                col.Item().AlignCenter().Text(MarkText(m)).FontSize(13).Bold().FontColor("#b45309");
                if (m.MarkNote != null) col.Item().AlignCenter().Text(m.MarkNote).FontSize(8).FontColor("#555");
            }
            if (!string.IsNullOrWhiteSpace(m.Tpl?.HeaderNote)) col.Item().AlignCenter().Text(m.Tpl!.HeaderNote).FontSize(8).FontColor("#555");
            if (m.IsPreliminary) col.Item().AlignCenter().Text(Tx(L, "prelimBanner")).FontColor("#b91c1c").Bold();
        });
    }

    private static void ComposeContent(IContainer c, ReportModel m)
    {
        var o = m.Order; var p = o.Patient; var L = m.Lang;
        c.PaddingTop(6).Column(col =>
        {
            col.Item().Background(BrandLight).Border(0.5f).BorderColor(Line).Padding(6).Row(r =>
            {
                r.RelativeItem().Column(cc =>
                {
                    cc.Item().Text(t => { t.Span(Tx(L, "patient") + ": ").Bold(); t.Span(o.IsAnonymous ? ConfidentialPolicy.PrintedPatientName(o) : p?.Caption ?? ""); });
                    if (!o.IsAnonymous) cc.Item().Text(t => { t.Span(Tx(L, "dob") + ": ").Bold(); t.Span($"{p?.Birthday:dd.MM.yyyy} ({Age(p, o.OrderDatetime, L)}), {Tx(L, "sex")}: {GenderText(p, L)}"); });
                    cc.Item().Text(t => { t.Span(Tx(L, "referral") + ": ").Bold(); t.Span($"{o.Doctor?.Caption ?? "—"} {(o.Department != null ? "· " + o.Department.Name : "")}"); });
                });
                r.RelativeItem().Column(cc =>
                {
                    cc.Item().Text(t => { t.Span(Tx(L, "ordered") + ": ").Bold(); t.Span($"{o.OrderDatetime.ToLab(m.Zone):dd.MM.yyyy HH:mm}{(o.IsUrgentCito ? "  CITO" : "")}"); });
                    var collected = o.Samples.Where(s => s.CollectedAt != null).Select(s => s.CollectedAt).Min();
                    cc.Item().Text(t => { t.Span(Tx(L, "collected") + ": ").Bold(); t.Span(collected?.ToLab(m.Zone).ToString("dd.MM.yyyy HH:mm") ?? "—"); });
                    cc.Item().Text(t => { t.Span(Tx(L, "released") + ": ").Bold(); t.Span(o.ReleasedAt?.ToLab(m.Zone).ToString("dd.MM.yyyy HH:mm") ?? "—"); });
                    cc.Item().Text(t => { t.Span(Tx(L, "barcodes") + ": ").Bold(); t.Span(string.Join(", ", o.Samples.Select(s => s.Barcode))); });
                });
            });

            col.Item().PaddingTop(8).Table(table =>
            {
                table.ColumnsDefinition(cd => { cd.RelativeColumn(4); cd.RelativeColumn(1.6f); cd.RelativeColumn(1.3f); cd.RelativeColumn(2); cd.RelativeColumn(1.1f); cd.RelativeColumn(1.8f); });
                table.Header(h =>
                {
                    foreach (var title in new[] { Tx(L, "test"), Tx(L, "result"), Tx(L, "unit"), Tx(L, "ref"), Tx(L, "flag"), Tx(L, "prev") })
                        h.Cell().Background(Brand).Border(0.5f).BorderColor(Brand).Padding(3).Text(title).Bold().FontColor(Colors.White);
                });
                var rowNo = 0;
                foreach (var grp in VisibleTests(m).OrderBy(t => t.DisplayOrder).GroupBy(t => GroupTitle(t, L)))
                {
                    table.Cell().ColumnSpan(6).Background(BrandLight).Border(0.5f).BorderColor(Line).Padding(3).Text(grp.Key).Bold().FontColor(Brand);
                    foreach (var t in grp)
                    {
                        var r = t.Result;
                        var hidden = Hidden(m, t);
                        var val = hidden ? (r == null ? "—" : ConfidentialPolicy.ReportMessage) : FormatValue(t, L);
                        var isCrit = !hidden && ResultFlags.IsCritical(r?.Flag);
                        var isAbn = !hidden && ResultFlags.IsAbnormal(r?.Flag);
                        var color = isCrit ? "#b91c1c" : isAbn ? "#b45309" : "#212121";
                        var prev = !hidden && r?.PreviousValue != null ? $"{r.PreviousValue.Value.ToString("0.##", CultureInfo.InvariantCulture)} ({r.PreviousAt?.ToLab(m.Zone):dd.MM.yy}){(r.DeltaPercent.HasValue ? $" Δ{r.DeltaPercent:+0.0;-0.0}%" : "")}" : "";
                        rowNo++;
                        IContainer Cell() => table.Cell().Border(0.5f).BorderColor(Line).Padding(3).Background(isCrit ? "#fee2e2" : rowNo % 2 == 0 ? "#f8fafc" : "#ffffff");
                        var note = TestNote(t, m.MethodNames);
                        Cell().Text(txt =>
                        {
                            txt.Span((t.Test?.ParentTestCode != null ? "    " + (m.GroupNames.GetValueOrDefault(t.Test.ParentTestCode, t.Test.ParentTestCode)) + ": " : "") + TestTitle(t, L) + ExternalMark(t) + (t.IsReflex ? " (reflex)" : ""));
                            if (note.Length > 0) txt.Span(" " + note).FontSize(7).FontColor("#555");
                        });
                        Cell().Text(txt => txt.Span(hidden ? val : ShownValue(m, t, r, val)).FontColor(color).Bold());
                        Cell().Text(UnitText.Pretty(ShownUnit(m, t, r)) ?? "");
                        Cell().Text(hidden ? "" : ShownRef(m, t, r) ?? "");
                        Cell().Text(FlagLabel(hidden ? "" : r?.Flag ?? "", L) + (m.FlagOverridden.Contains(t.Id) ? " (" + Tx(L, "flagDoc") + ")" : "")).FontColor(color).Bold();
                        Cell().Text(prev).FontSize(8);
                        if (!hidden && m.Interpretations.TryGetValue(t.Id, out var interp))
                            table.Cell().ColumnSpan(6).Border(0.5f).BorderColor("#bbb").Padding(3).Text(txt => { txt.Span(Tx(L, "interp") + ": ").Bold().FontSize(8); txt.Span(interp).FontSize(8); });
                    }
                }
            });

            foreach (var note in ExternalNotes(o, L)) col.Item().PaddingTop(4).Text($"{note.Mark} {note.Text}").FontSize(8).FontColor("#555");
            if (!string.IsNullOrWhiteSpace(m.OrderInterpretation))
                col.Item().PaddingTop(6).Border(0.5f).BorderColor("#bbb").Padding(4).Text(t => { t.Span(Tx(L, "orderInterp") + ": ").Bold(); t.Span(m.OrderInterpretation); });
            var doctors = o.Tests.Select(t => t.Result?.VerifiedById).Where(v => v != null).Distinct().Select(v => m.Employees.TryGetValue(v!, out var n) ? n : v!).ToList();
            var autoCount = o.Tests.Count(t => t.Result?.IsAutoVerified == true);
            if (!string.IsNullOrWhiteSpace(m.FooterText))
                col.Item().PaddingTop(8).Background(BrandLight).Border(0.5f).BorderColor(Line).Padding(5).Text(t => { t.Span(Tx(L, "noteLbl") + ": ").Bold().FontSize(8); t.Span(m.FooterText).FontSize(8).FontColor("#555"); });
            col.Item().PaddingTop(14).Row(r =>
            {
                r.RelativeItem().Column(cc =>
                {
                    cc.Item().Text(t => { t.Span(Tx(L, "physician") + ": ").Bold(); t.Span(doctors.Count > 0 ? string.Join(", ", doctors) : "—"); });
                    cc.Item().PaddingTop(14).Row(rr => { rr.ConstantItem(34).Text(Tx(L, "signature") + ":").FontSize(8).FontColor("#555"); rr.ConstantItem(120).BorderBottom(0.6f).BorderColor("#777").Height(10); });
                    if (autoCount > 0) cc.Item().PaddingTop(3).Text(Tx(L, "auto", autoCount)).FontSize(8).FontColor("#555");
                });
                r.RelativeItem().Column(cc =>
                {
                    cc.Item().Text(t => { t.Span(Tx(L, "director") + ": ").Bold(); t.Span(m.Lab.DirectorName ?? ""); });
                    cc.Item().PaddingTop(14).Row(rr => { rr.ConstantItem(34).Text(Tx(L, "signature") + ":").FontSize(8).FontColor("#555"); rr.ConstantItem(120).BorderBottom(0.6f).BorderColor("#777").Height(10); });
                });
            });
            col.Item().PaddingTop(8).Text($"{Tx(L, "auth")}: {m.VerifyUrl}").FontSize(8).FontColor("#555");
        });
    }

    private static string Sha256(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    public async Task<LabReportArchive> ArchiveAsync(string orderId, string? host, string? reason = null, string? lang = null)
    {
        var order = await _db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == orderId) ?? throw NotFoundException.For("Замовлення", orderId);
        if (order.Status != OrderStatuses.Released) throw new ConflictException($"Архівувати бланк можна лише для виданого замовлення (зараз «{UkLabels.Status(LisEntities.Order, order.Status)}»)");
        var last = await _db.ReportArchive.AsNoTracking().Where(a => a.OrderId == orderId).OrderByDescending(a => a.VersionNo).Select(a => new { a.VersionNo, a.CreatedOn }).FirstOrDefaultAsync();
        var version = (last?.VersionNo ?? 0) + 1;
        if (version > 1 && string.IsNullOrWhiteSpace(reason))
        {
            reason = await _db.AuditLog.AsNoTracking().Where(a => a.Entity == "lab_order" && a.EntityId == orderId && a.Action == "REOPEN").OrderByDescending(a => a.At).Select(a => a.Comment).FirstOrDefaultAsync();
            if (string.IsNullOrWhiteSpace(reason)) reason = "виправлення результатів";
        }
        var m = await BuildModelAsync(orderId, host, "final", lang, archivingVersion: version, archivingReason: reason);
        var html = RenderHtml(m);
        var pdf = RenderPdf(m);
        var entry = new LabReportArchive
        {
            OrderId = orderId, VersionNo = version, Kind = version == 1 ? "ISSUED" : "AMENDED", Language = m.Lang, Variant = "final",
            AmendsVersionNo = version > 1 ? version - 1 : null, AmendReason = version > 1 ? reason!.Trim() : null,
            Html = html, Pdf = pdf, ContentHash = Sha256(pdf ?? Encoding.UTF8.GetBytes(html)), IssuedById = _current.EmployeeId,
            TemplateId = m.Tpl?.Id, TemplateVersion = m.Tpl?.Version
        };
        _db.ReportArchive.Add(entry);
        _audit.Log(version == 1 ? "ARCHIVE_REPORT" : "ARCHIVE_REPORT_AMENDED", "lab_report_archive", entry.Id, null, new { orderId, version, entry.ContentHash, entry.Kind }, entry.AmendReason);
        if (version > 1) await Notifications.ResultCorrectionNotifier.OnAmendedAsync(_db, _config, order, version, entry.AmendReason, DateTime.UtcNow);
        await _db.SaveChangesAsync();
        return entry;
    }

    public async Task<List<object>> ArchiveListAsync(string orderId)
    {
        var items = await _db.ReportArchive.AsNoTracking().Where(a => a.OrderId == orderId).OrderBy(a => a.VersionNo)
            .Select(a => new { a.Id, a.VersionNo, a.Kind, a.Language, a.Variant, a.AmendsVersionNo, a.AmendReason, a.ContentHash, HasPdf = a.Pdf != null, a.CreatedOn, a.IssuedById, a.DuplicatesPrinted, a.TemplateId, a.TemplateVersion }).ToListAsync();
        var emp = await _db.Employees.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.Caption ?? "");
        var max = items.Count == 0 ? 0 : items.Max(x => x.VersionNo);
        return items.Select(a => (object)new
        {
            a.Id, a.VersionNo, a.Kind, a.Language, a.Variant, a.AmendsVersionNo, a.AmendReason, a.ContentHash, hasPdf = a.HasPdf, issuedAt = a.CreatedOn,
            issuedBy = a.IssuedById != null && emp.TryGetValue(a.IssuedById, out var n) ? n : null, a.DuplicatesPrinted, isCurrent = a.VersionNo == max, a.TemplateId, a.TemplateVersion
        }).ToList();
    }

    private async Task<LabReportArchive> LoadArchiveAsync(string orderId, int version) =>
        await _db.ReportArchive.FirstOrDefaultAsync(a => a.OrderId == orderId && a.VersionNo == version) ?? throw NotFoundException.For("Версія бланка", $"{orderId}/{version}");

    public async Task<string> DuplicateHtmlAsync(string orderId, int version)
    {
        var a = await LoadArchiveAsync(orderId, version);
        a.DuplicatesPrinted++;
        _audit.Log("PRINT_DUPLICATE", "lab_report_archive", a.Id, null, new { orderId, version, a.ContentHash });
        await _db.SaveChangesAsync();
        var zone = await ZoneAsync();
        var L = a.Language;
        var banner = $"<div style=\"text-align:center;margin:8px 0\"><b style=\"display:inline-block;border:3px solid #b91c1c;color:#b91c1c;padding:3px 16px;font-size:16pt\">{WebUtility.HtmlEncode(Tx(L, "duplicate"))}</b>"
            + $"<div style=\"font-size:8.5pt;color:#555\">{WebUtility.HtmlEncode(Tx(L, "dupNote", a.VersionNo, a.CreatedOn.ToLab(zone).ToString("dd.MM.yyyy HH:mm"), a.ContentHash[..16]))}</div></div>"
            + $"<div style=\"position:fixed;top:40%;left:10%;right:10%;text-align:center;font-size:64pt;color:rgba(185,28,28,.12);transform:rotate(-25deg);pointer-events:none;font-weight:bold\">{WebUtility.HtmlEncode(Tx(L, "duplicate"))}</div>";
        var i = a.Html.IndexOf("<body>", StringComparison.Ordinal);
        return i < 0 ? banner + a.Html : a.Html.Insert(i + 6, banner);
    }

    public async Task<(byte[] Pdf, string Hash)?> ArchivePdfAsync(string orderId, int version)
    {
        var a = await LoadArchiveAsync(orderId, version);
        if (a.Pdf == null) return null;
        if (Sha256(a.Pdf) != a.ContentHash) throw new ConflictException("Хеш збереженого бланка не збігається — копію пошкоджено");
        return (a.Pdf, a.ContentHash);
    }

    public async Task<object> ArchiveVerifyAsync(string orderId, int version)
    {
        var a = await LoadArchiveAsync(orderId, version);
        var actual = Sha256(a.Pdf ?? Encoding.UTF8.GetBytes(a.Html));
        return new { orderId, version, expected = a.ContentHash, actual, valid = actual == a.ContentHash };
    }
}
