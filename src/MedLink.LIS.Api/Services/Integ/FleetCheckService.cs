// FR-TND-042: «Паспорт підключення приладів замовника» — звірка переліку приладів з каталогом профілів коннектора
// (MedLink.LIS.Core.Protocols.FleetCheck) і друкований паспорт приладу (шаблон: docs/templates/DEVICE_PASSPORT_TEMPLATE.md).
using System.Net;
using System.Text;
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Core.Protocols;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Integ;

public sealed class FleetCheckService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;

    public FleetCheckService(LisDbContext db, IAuditService audit) { _db = db; _audit = audit; }

    public sealed class RunInput { public string? Name { get; set; } public string? FileName { get; set; } public string? Csv { get; set; } public bool Save { get; set; } = true; }

    public static object Template() => new { fileName = "fleet-template.csv", csv = FleetCheck.CsvTemplate };

    public static object Profiles() => new
    {
        items = AnalyzerProfileCatalog.Default.All.Where(p => p.IsActive).OrderBy(p => p.Manufacturer).ThenBy(p => p.Name)
            .Select(p => new { code = p.Code, name = p.Name, manufacturer = p.Manufacturer, category = p.Category, exchType = p.ExchType, parserKind = p.ParserKind }).ToList()
    };

    public async Task<object> RunAsync(RunInput req, CancellationToken ct = default)
    {
        List<FleetResult> rows;
        try { rows = FleetCheck.Evaluate(FleetCheck.ParseCsv(req.Csv ?? "")); }
        catch (FormatException ex) { throw ValidationException.Field("csv", ex.Message); }
        if (rows.Count > 2000) throw new LisException(413, "Забагато записів в одному запиті", "Перелік приладів — не більше 2000 рядків") { Code = "batch-too-large" };
        var entity = new LabFleetCheck
        {
            Name = string.IsNullOrWhiteSpace(req.Name) ? "Звірка парку " + DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture) : req.Name.Trim()[..Math.Min(256, req.Name.Trim().Length)],
            FileName = req.FileName, DevicesCount = rows.Count,
            ProfileFoundCount = rows.Count(r => r.Status == FleetCheck.ProfileFound), NoProfileCount = rows.Count(r => r.Status == FleetCheck.NoProfile), NeedsUsbCount = rows.Count(r => r.Status == FleetCheck.NeedsUsbVcom),
            ResultJson = JsonSerializer.Serialize(rows, Json)
        };
        if (req.Save)
        {
            _db.FleetChecks.Add(entity);
            _audit.Log("FLEET_CHECK", "lab_fleet_check", entity.Id, null, new { entity.Name, entity.DevicesCount, entity.ProfileFoundCount, entity.NoProfileCount, entity.NeedsUsbCount });
            await _db.SaveChangesAsync(ct);
        }
        return Map(entity, rows, req.Save);
    }

    /// <summary>Підпис статусу звірки (код статусу лишається в полі status; підпис — для паспорта і CSV).</summary>
    public static string StatusLabel(string status) => status switch
    {
        FleetCheck.ProfileFound => "Є профіль",
        FleetCheck.NeedsUsbVcom => "Профіль є, потрібен USB-віртуальний COM",
        _ => "Профілю немає"
    };

    private static object Map(LabFleetCheck c, List<FleetResult> rows, bool saved = true) => new
    {
        id = saved ? c.Id : null, name = c.Name, fileName = c.FileName, createdAt = c.CreatedOn,
        summary = new { devices = c.DevicesCount, profileFound = c.ProfileFoundCount, noProfile = c.NoProfileCount, needsUsbVcom = c.NeedsUsbCount },
        items = rows
    };

    public async Task<object> ListAsync(CancellationToken ct = default) => new
    {
        items = (await _db.FleetChecks.AsNoTracking().OrderByDescending(c => c.CreatedOn).Take(100).ToListAsync(ct))
            .Select(c => new { id = c.Id, name = c.Name, fileName = c.FileName, createdAt = c.CreatedOn, devices = c.DevicesCount, profileFound = c.ProfileFoundCount, noProfile = c.NoProfileCount, needsUsbVcom = c.NeedsUsbCount }).ToList()
    };

    private async Task<(LabFleetCheck Check, List<FleetResult> Rows)> LoadAsync(string id, CancellationToken ct)
    {
        var c = await _db.FleetChecks.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw NotFoundException.For("Звірка парку", id);
        return (c, JsonSerializer.Deserialize<List<FleetResult>>(c.ResultJson, Json) ?? new());
    }

    public async Task<object> GetAsync(string id, CancellationToken ct = default) { var (c, rows) = await LoadAsync(id, ct); return Map(c, rows); }

    public async Task<string> CsvAsync(string id, CancellationToken ct = default) { var (_, rows) = await LoadAsync(id, ct); return FleetCheck.ToCsv(rows); }

    /// <summary>Друкований паспорт підключення приладу (HTML) за рядком звірки; поля для ручного заповнення інженером лишаються порожніми.
    /// Англійський варіант бланка з'явиться разом з пакетом «Двомовність».</summary>
    public async Task<string> PassportHtmlAsync(string checkId, int line, CancellationToken ct = default)
    {
        var (c, rows) = await LoadAsync(checkId, ct);
        var r = rows.FirstOrDefault(x => x.Line == line) ?? throw NotFoundException.For("Прилад у звірці (рядок)", line.ToString());
        const bool en = false;
        string T(string uk, string eng) => en ? eng : uk;
        static string H(string? s) => WebUtility.HtmlEncode(s ?? "");
        string Row(string label, string? value) => $"<tr><th>{H(label)}</th><td>{(string.IsNullOrWhiteSpace(value) ? "&nbsp;" : H(value))}</td></tr>";
        var sb = new StringBuilder();
        sb.Append($"<!doctype html><html lang=\"{(en ? "en" : "uk")}\"><head><meta charset=\"utf-8\"><title>{T("Паспорт підключення приладу", "Device connection passport")}</title>")
          .Append("<style>body{font-family:Arial,sans-serif;margin:24px;color:#1f2937}h1{font-size:18px}table{border-collapse:collapse;width:100%;margin:10px 0}th,td{border:1px solid #9ca3af;padding:6px 8px;font-size:13px;text-align:left;vertical-align:top}th{width:34%;background:#f3f4f6}.sign{margin-top:28px;display:flex;gap:40px}.sign div{flex:1;border-top:1px solid #111;padding-top:4px;font-size:12px}</style></head><body>")
          .Append($"<h1>{T("Паспорт підключення приладу до MedLink LIS", "Device connection passport for MedLink LIS")}</h1>")
          .Append($"<h2 style=\"font-size:14px\">{T("1. Прилад (з переліку замовника)", "1. Device (from the customer's list)")}</h2><table>")
          .Append(Row(T("Назва / модель", "Name / model"), r.Name)).Append(Row(T("Виробник", "Manufacturer"), r.Manufacturer)).Append(Row(T("Серійний номер", "Serial number"), r.Serial)).Append(Row(T("Кількість, шт.", "Quantity, pcs"), r.Quantity.ToString()))
          .Append(Row(T("Інтерфейс підключення", "Connection interface"), r.Interface)).Append(Row(T("Підрозділ / розташування", "Department / location"), null)).Append(Row(T("Відповідальна особа", "Responsible person"), null)).Append("</table>")
          .Append($"<h2 style=\"font-size:14px\">{T("2. Профіль коннектора", "2. Connector profile")}</h2><table>")
          .Append(Row(T("Результат звірки", "Check result"), StatusLabel(r.Status)))
          .Append(Row(T("Код профілю", "Profile code"), r.ProfileCode)).Append(Row(T("Назва профілю", "Profile name"), r.ProfileName)).Append(Row(T("Протокол обміну", "Exchange protocol"), r.ExchType)).Append(Row(T("Парсер", "Parser"), r.ParserKind)).Append(Row(T("Рекомендація", "Recommendation"), r.Recommendation)).Append("</table>")
          .Append($"<h2 style=\"font-size:14px\">{T("3. Параметри підключення (заповнює інженер)", "3. Connection parameters (filled in by the engineer)")}</h2><table>")
          .Append(Row(T("COM-порт / IP:порт", "COM port / IP:port"), null)).Append(Row(T("Швидкість, біт, парність, стоп-біти", "Baud rate, data bits, parity, stop bits"), null)).Append(Row(T("Режим обміну (запит замовлень / лише результати)", "Exchange mode (order query / results only)"), null))
          .Append(Row(T("Драйвер USB-віртуального COM встановлено", "USB virtual COM driver installed"), null)).Append("</table>")
          .Append($"<h2 style=\"font-size:14px\">{T("4. Приймальний тест", "4. Acceptance test")}</h2><table>")
          .Append(Row(T("Команда test (файл зразка), результат", "test command (sample file), result"), null)).Append(Row(T("Пробне замовлення: штрихкод, показники", "Trial order: barcode, tests"), null)).Append(Row(T("Результат у ЛІС отримано (так/ні, час)", "Result received in the LIS (yes/no, time)"), null)).Append(Row(T("Автозапис контролю якості (так/ні)", "Automatic QC recording (yes/no)"), null)).Append("</table>")
          .Append($"<p style=\"font-size:12px;color:#6b7280\">{(en ? $"Generated from the fleet check \"{H(c.Name)}\" of {c.CreatedOn:yyyy-MM-dd HH:mm} UTC." : $"Сформовано зі звірки «{H(c.Name)}» від {c.CreatedOn:yyyy-MM-dd HH:mm} UTC.")}</p>")
          .Append($"<div class=\"sign\"><div>{T("Інженер впровадження (підпис, дата)", "Implementation engineer (signature, date)")}</div><div>{T("Представник замовника (підпис, дата)", "Customer representative (signature, date)")}</div></div></body></html>");
        return sb.ToString();
    }
}
