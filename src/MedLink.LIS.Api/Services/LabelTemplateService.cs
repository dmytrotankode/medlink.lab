// Конфігуратор етикеток (FR-TL-021): розмір, поля з положенням і шрифтом, тип штрихкоду; мова принтера ZPL/EPL; прив'язка до пункту забору (підрозділу) і принтера.
// Той самий шаблон дає ZPL/EPL для термопринтера (через агент друку) і PDF-етикетку довільного розміру (попередній перегляд і друк на звичайному принтері).
using System.Globalization;
using System.Text;
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Core.Barcodes;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace MedLink.LIS.Api.Services;

public sealed class LabelFieldDef
{
    /// <summary>patientName | birthDate | barcode (текст) | barcodeImage (штрихкод) | orderNumber | referralNumber | tube | collectedAt | testCodes | cito | text (довільний напис)</summary>
    public string Field { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    public double FontSize { get; set; } = 7;
    public bool Bold { get; set; }
    /// <summary>CODE128 | CODE39 | EAN13 | QR — для barcodeImage.</summary>
    public string? BarcodeType { get; set; }
    public double BarcodeHeight { get; set; } = 10;
    /// <summary>Довільний текст (field = text).</summary>
    public string? Text { get; set; }
    /// <summary>Максимальна ширина поля, мм (для обрізання тексту).</summary>
    public double? Width { get; set; }
}

public sealed class LabelTemplateRequest
{
    public string Name { get; set; } = "";
    public double WidthMm { get; set; } = 40;
    public double HeightMm { get; set; } = 25;
    public int Dpi { get; set; } = 203;
    public List<LabelFieldDef> Fields { get; set; } = new();
    public string? PrinterLanguage { get; set; }
    public string? DivisionId { get; set; }
    public string? PrinterName { get; set; }
    public bool? IsDefault { get; set; }
    public bool? IsActive { get; set; }
}

public sealed class LabelTemplateService
{
    public static readonly string[] FieldKeys = { "patientName", "birthDate", "barcode", "barcodeImage", "orderNumber", "referralNumber", "tube", "collectedAt", "testCodes", "cito", "text" };
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly LisDbContext _db;
    private readonly IRolePolicy _policy;
    private readonly IAuditService _audit;

    public LabelTemplateService(LisDbContext db, IRolePolicy policy, IAuditService audit) { _db = db; _policy = policy; _audit = audit; }

    public static List<LabelFieldDef> ParseFields(string json) { try { return JsonSerializer.Deserialize<List<LabelFieldDef>>(json, Json) ?? new(); } catch (JsonException) { return new(); } }

    private static object Dto(LabLabelTemplate t) => new
    {
        t.Id, t.Name, t.WidthMm, t.HeightMm, t.Dpi, fields = ParseFields(t.FieldsJson), t.PrinterLanguage, t.DivisionId, t.PrinterName, t.IsDefault, t.IsActive
    };

    public object FieldCatalog() => new
    {
        fields = new[]
        {
            new { key = "patientName", label = "ПІБ пацієнта" }, new { key = "birthDate", label = "Дата народження" }, new { key = "barcode", label = "Номер штрихкоду (текст)" }, new { key = "barcodeImage", label = "Штрихкод" },
            new { key = "orderNumber", label = "Номер замовлення" }, new { key = "referralNumber", label = "Номер направлення" }, new { key = "tube", label = "Пробірка / біоматеріал" },
            new { key = "collectedAt", label = "Дата й час забору" }, new { key = "testCodes", label = "Коди досліджень" }, new { key = "cito", label = "Позначка CITO" }, new { key = "text", label = "Довільний напис" }
        },
        barcodeTypes = new[] { "CODE128", "CODE39", "EAN13", "QR" }, printerLanguages = new[] { "ZPL", "EPL" }, dpi = new[] { 203, 300, 600 }
    };

    public async Task<object> ListAsync() => (await _db.LabelTemplates.AsNoTracking().Where(t => t.RecordState != RecordStates.Deleted).OrderBy(t => t.Name).ToListAsync()).Select(Dto).ToList();

    public async Task<object> GetAsync(string id) => Dto(await LoadAsync(id));

    private async Task<LabLabelTemplate> LoadAsync(string id) => await _db.LabelTemplates.FirstOrDefaultAsync(t => t.Id == id && t.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Шаблон етикетки", id);

    private static void Validate(LabelTemplateRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Name)) throw ValidationException.Field("name", "Вкажіть назву шаблону");
        if (r.WidthMm is < 15 or > 210 || r.HeightMm is < 10 or > 297) throw ValidationException.Field("widthMm", "Розмір етикетки: ширина 15–210 мм, висота 10–297 мм");
        if (!new[] { 203, 300, 600 }.Contains(r.Dpi)) throw ValidationException.Field("dpi", "Роздільна здатність: 203, 300 або 600 dpi");
        if (r.PrinterLanguage != null && !new[] { "ZPL", "EPL" }.Contains(r.PrinterLanguage.ToUpperInvariant())) throw ValidationException.Field("printerLanguage", "Мова принтера: ZPL або EPL");
        if (r.Fields.Count == 0) throw ValidationException.Field("fields", "Додайте хоча б одне поле на етикетку");
        foreach (var f in r.Fields)
        {
            if (!FieldKeys.Contains(f.Field)) throw ValidationException.Field("fields", $"Невідоме поле «{f.Field}»");
            if (f.X < 0 || f.Y < 0 || f.X > r.WidthMm || f.Y > r.HeightMm) throw ValidationException.Field("fields", $"Поле «{f.Field}» виходить за межі етикетки {r.WidthMm}×{r.HeightMm} мм");
            if (f.FontSize is < 3 or > 40) throw ValidationException.Field("fields", "Розмір шрифту: 3–40 pt");
            if (f.Field == "barcodeImage" && f.BarcodeType != null && !new[] { "CODE128", "CODE39", "EAN13", "QR" }.Contains(f.BarcodeType.ToUpperInvariant())) throw ValidationException.Field("fields", "Тип штрихкоду: CODE128, CODE39, EAN13, QR");
        }
    }

    public async Task<object> SaveAsync(string? id, LabelTemplateRequest r)
    {
        _policy.Require(nameof(ApplicationOperations.LabelTemplates));
        Validate(r);
        LabLabelTemplate t;
        if (id == null) { t = new LabLabelTemplate(); _db.LabelTemplates.Add(t); } else t = await LoadAsync(id);
        t.Name = r.Name.Trim(); t.WidthMm = r.WidthMm; t.HeightMm = r.HeightMm; t.Dpi = r.Dpi; t.FieldsJson = JsonSerializer.Serialize(r.Fields, Json);
        t.PrinterLanguage = (r.PrinterLanguage ?? "ZPL").ToUpperInvariant(); t.DivisionId = string.IsNullOrWhiteSpace(r.DivisionId) ? null : r.DivisionId; t.PrinterName = string.IsNullOrWhiteSpace(r.PrinterName) ? null : r.PrinterName.Trim();
        t.IsActive = r.IsActive ?? true; t.IsDefault = r.IsDefault ?? t.IsDefault;
        if (t.IsDefault)
            foreach (var o in await _db.LabelTemplates.Where(x => x.Id != t.Id && x.IsDefault && x.DivisionId == t.DivisionId && x.RecordState != RecordStates.Deleted).ToListAsync()) o.IsDefault = false;
        _audit.Log(id == null ? "CREATE" : "UPDATE", "lab_label_template", t.Id, null, new { t.Name, t.WidthMm, t.HeightMm, t.PrinterLanguage, t.DivisionId });
        await _db.SaveChangesAsync();
        return Dto(t);
    }

    public async Task DeleteAsync(string id)
    {
        _policy.Require(nameof(ApplicationOperations.LabelTemplates));
        var t = await LoadAsync(id);
        t.RecordState = RecordStates.Deleted; t.IsDefault = false;
        _audit.Log("DELETE", "lab_label_template", t.Id, null, null);
        await _db.SaveChangesAsync();
    }

    /// <summary>Шаблон для пункту забору: активний «типовий» цього підрозділу, інакше загальний типовий; null — стандартні етикетки.</summary>
    public async Task<LabLabelTemplate?> ResolveAsync(string? templateId, string? divisionId, string? printerName = null)
    {
        if (!string.IsNullOrWhiteSpace(templateId)) return await LoadAsync(templateId);
        var q = _db.LabelTemplates.AsNoTracking().Where(t => t.IsActive && t.RecordState != RecordStates.Deleted);
        if (!string.IsNullOrWhiteSpace(printerName)) { var byPrinter = await q.FirstOrDefaultAsync(t => t.PrinterName == printerName); if (byPrinter != null) return byPrinter; }
        if (!string.IsNullOrWhiteSpace(divisionId)) { var byDiv = await q.Where(t => t.DivisionId == divisionId).OrderByDescending(t => t.IsDefault).FirstOrDefaultAsync(); if (byDiv != null) return byDiv; }
        return await q.FirstOrDefaultAsync(t => t.DivisionId == null && t.IsDefault);
    }

    // ------------------------------------------------------------------ значення полів

    private static string Value(LabelFieldDef f, LabelDto l) => f.Field switch
    {
        "patientName" => l.PatientName, "birthDate" => l.PatientBirthDate?.ToString("dd.MM.yyyy") ?? "", "barcode" => l.Barcode, "orderNumber" => l.OrderNumber.Length > 0 ? "№" + l.OrderNumber : "",
        "referralNumber" => l.ReferralNumber ?? "", "tube" => l.Tube, "collectedAt" => (l.CollectedAt ?? DateTime.UtcNow).ToString("dd.MM.yyyy HH:mm"), "testCodes" => string.Join(", ", l.TestCodes.Take(6)),
        "cito" => l.IsCito ? "CITO" : "", "text" => f.Text ?? "", _ => ""
    };

    private static string Trunc(string s, double? widthMm, double fontPt)
    {
        if (widthMm == null || s.Length == 0) return s;
        var max = Math.Max(1, (int)(widthMm.Value / (fontPt * 0.3528 * 0.55)));
        return s.Length <= max ? s : s[..(max - 1)] + "…";
    }

    private static int Dots(double mm, int dpi) => (int)Math.Round(mm * dpi / 25.4);
    private static int PtDots(double pt, int dpi) => (int)Math.Round(pt * dpi / 72.0);
    private static string Esc(string s) => s.Replace("^", " ").Replace("~", " ");

    // ------------------------------------------------------------------ ZPL / EPL

    public static string Zpl(LabLabelTemplate t, LabelDto l)
    {
        var sb = new StringBuilder();
        sb.Append($"^XA\n^CI28\n^PW{Dots(t.WidthMm, t.Dpi)}\n^LL{Dots(t.HeightMm, t.Dpi)}\n^LH0,0\n");
        foreach (var f in ParseFields(t.FieldsJson))
        {
            var x = Dots(f.X, t.Dpi); var y = Dots(f.Y, t.Dpi);
            if (f.Field == "barcodeImage")
            {
                var h = Dots(f.BarcodeHeight, t.Dpi);
                switch ((f.BarcodeType ?? "CODE128").ToUpperInvariant())
                {
                    case "QR": sb.Append($"^FO{x},{y}^BQN,2,{Math.Max(2, h / 25)}^FDQA,{Esc(l.Barcode)}^FS\n"); break;
                    case "CODE39": sb.Append($"^FO{x},{y}^BY2,2,{h}^B3N,N,{h},N,N^FD{Esc(l.Barcode.Trim('*').ToUpperInvariant())}^FS\n"); break;
                    case "EAN13": sb.Append($"^FO{x},{y}^BEN,{h},N,N^FD{Esc(l.Barcode)}^FS\n"); break;
                    default: sb.Append($"^FO{x},{y}^BY2,2,{h}^BCN,{h},N,N,N^FD{Esc(l.Barcode)}^FS\n"); break;
                }
                continue;
            }
            var v = Trunc(Value(f, l), f.Width, f.FontSize);
            if (v.Length == 0) continue;
            var d = PtDots(f.FontSize, t.Dpi);
            if (f.Field == "cito") sb.Append($"^FO{x},{y}^GB{d * 4},{d + 4},{d + 4}^FS\n^FO{x + 4},{y + 2}^A0N,{d},{d}^FR^FD{Esc(v)}^FS\n");
            else sb.Append($"^FO{x},{y}^A0N,{d},{d}^FD{Esc(v)}^FS\n");
        }
        return sb.Append("^XZ").ToString();
    }

    /// <summary>EPL2 (Zebra LP/TLP 2824, Eltron): текст — вбудовані шрифти 1–5 за розміром, штрихкоди 128/39/EAN13/QR.</summary>
    public static string Epl(LabLabelTemplate t, LabelDto l)
    {
        var sb = new StringBuilder();
        sb.Append($"\nN\nq{Dots(t.WidthMm, t.Dpi)}\nQ{Dots(t.HeightMm, t.Dpi)},24\n");
        static string Q(string s) => s.Replace("\\", "\\\\").Replace("\"", "'");
        foreach (var f in ParseFields(t.FieldsJson))
        {
            var x = Dots(f.X, t.Dpi); var y = Dots(f.Y, t.Dpi);
            if (f.Field == "barcodeImage")
            {
                var h = Dots(f.BarcodeHeight, t.Dpi);
                switch ((f.BarcodeType ?? "CODE128").ToUpperInvariant())
                {
                    case "QR": sb.Append($"b{x},{y},Q,m2,s4,eM,iA,\"{Q(l.Barcode)}\"\n"); break;
                    case "CODE39": sb.Append($"B{x},{y},0,3,2,5,{h},N,\"{Q(l.Barcode.Trim('*').ToUpperInvariant())}\"\n"); break;
                    case "EAN13": sb.Append($"B{x},{y},0,E30,2,4,{h},N,\"{Q(l.Barcode)}\"\n"); break;
                    default: sb.Append($"B{x},{y},0,1,2,4,{h},N,\"{Q(l.Barcode)}\"\n"); break;
                }
                continue;
            }
            var v = Trunc(Value(f, l), f.Width, f.FontSize);
            if (v.Length == 0) continue;
            var font = f.FontSize switch { < 6 => 1, < 8 => 2, < 11 => 3, < 16 => 4, _ => 5 };
            sb.Append($"A{x},{y},0,{font},1,1,{(f.Field == "cito" ? "R" : "N")},\"{Q(v)}\"\n");
        }
        return sb.Append("P1\n").ToString();
    }

    public static string Printer(LabLabelTemplate t, LabelDto l) => t.PrinterLanguage == "EPL" ? Epl(t, l) : Zpl(t, l);

    // ------------------------------------------------------------------ PDF

    private static readonly Dictionary<string, string> Sym = new() { ["CODE128"] = "CODE128", ["CODE39"] = "CODE39", ["EAN13"] = "EAN13", ["QR"] = "CODE128" };

    public static byte[] Pdf(LabLabelTemplate t, IReadOnlyList<LabelDto> labels)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.CheckIfAllTextGlyphsAreAvailable = false;
        var fields = ParseFields(t.FieldsJson);
        return Document.Create(c =>
        {
            foreach (var l in labels)
                c.Page(p =>
                {
                    p.Size((float)t.WidthMm, (float)t.HeightMm, Unit.Millimetre);
                    p.Margin(0);
                    p.DefaultTextStyle(x => x.FontFamily("Lato"));
                    p.Content().Layers(layers =>
                    {
                        layers.PrimaryLayer().Width((float)t.WidthMm, Unit.Millimetre).Height((float)t.HeightMm, Unit.Millimetre);
                        foreach (var f in fields)
                        {
                            if (f.Field == "barcodeImage")
                            {
                                var type = (f.BarcodeType ?? "CODE128").ToUpperInvariant();
                                var svg = type == "QR" ? QrSvg.Render(l.Barcode) : TubeBarcodeGenerator.RenderSvg(l.Barcode, Sym.GetValueOrDefault(type), 36, 1, false);
                                layers.Layer().TranslateX((float)f.X, Unit.Millimetre).TranslateY((float)f.Y, Unit.Millimetre).Height((float)f.BarcodeHeight, Unit.Millimetre).Svg(svg).FitArea();
                                continue;
                            }
                            var v = Trunc(Value(f, l), f.Width, f.FontSize);
                            if (v.Length == 0) continue;
                            var el = layers.Layer().TranslateX((float)f.X, Unit.Millimetre).TranslateY((float)f.Y, Unit.Millimetre).Text(v).FontSize((float)f.FontSize);
                            if (f.Bold || f.Field == "cito") el.Bold();
                        }
                    });
                });
        }).GeneratePdf();
    }

    /// <summary>Приклад даних для попереднього перегляду шаблону (без реального пацієнта).</summary>
    public static LabelDto Sample() => new()
    {
        Barcode = "2611230001", PatientName = "Шевченко Тарас Григорович", PatientBirthDate = new DateTime(1980, 3, 9), Tube = "Червона (сироватка)", OrderNumber = "26-000123", ReferralNumber = "Н-45",
        CollectedAt = DateTime.UtcNow, IsCito = true, TestCodes = new() { "GLU", "ALT", "AST" }, Symbology = "CODE128"
    };

    public async Task<byte[]> PreviewPdfAsync(string id) => Pdf(await LoadAsync(id), new[] { Sample() });

    public byte[] PreviewPdf(LabelTemplateRequest r)
    {
        Validate(r);
        return Pdf(new LabLabelTemplate { WidthMm = r.WidthMm, HeightMm = r.HeightMm, Dpi = r.Dpi, FieldsJson = JsonSerializer.Serialize(r.Fields, Json), PrinterLanguage = r.PrinterLanguage ?? "ZPL" }, new[] { Sample() });
    }

    public string PreviewPrinterCode(LabelTemplateRequest r)
    {
        Validate(r);
        return Printer(new LabLabelTemplate { WidthMm = r.WidthMm, HeightMm = r.HeightMm, Dpi = r.Dpi, FieldsJson = JsonSerializer.Serialize(r.Fields, Json), PrinterLanguage = (r.PrinterLanguage ?? "ZPL").ToUpperInvariant() }, Sample());
    }
}
