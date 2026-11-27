// Додатки до результату:
//  • графіки з приладу (FR-TL-017) — HL7 OBX типу ED (вбудоване зображення base64 PNG/BMP/JPEG) і NA (масив каналів гістограми),
//    а також готові масиви каналів/точок скатерограми від коннектора; зберігаються як вкладення результату (lab_result_attachment);
//  • простежуваність результату (FR-GAP-030) — лот реагенту, калібрування (лот калібратора) і контрольні матеріали ВКЯ (рівень, лот, остання серія),
//    що діяли на приладі в момент вимірювання; обчислюється з журналів списання, калібрувань і ВКЯ.
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class ResultAttachmentUpload
{
    public string AnalyzerId { get; set; } = "";
    public string Barcode { get; set; } = "";
    /// <summary>Код показника на приладі (зіставляється через мапу параметрів приладу) або код показника ЛІС.</summary>
    public string? AnalyzerCode { get; set; }
    public string? TestCode { get; set; }
    /// <summary>IMAGE | HISTOGRAM | SCATTERGRAM (для готових масивів).</summary>
    public string? Kind { get; set; }
    public string? Channel { get; set; }
    public string? Title { get; set; }
    public string? ContentType { get; set; }
    public string? DataBase64 { get; set; }
    /// <summary>Канали гістограми (напр. 256 значень).</summary>
    public List<double>? Series { get; set; }
    /// <summary>Точки скатерограми [[x,y],…].</summary>
    public List<double[]>? Points { get; set; }
    /// <summary>Сирі сегменти HL7 (OBX типу ED/NA), по одному на рядок — розбираються сервером.</summary>
    public string? Hl7 { get; set; }
    public bool ShowOnReport { get; set; }
}

public sealed record ParsedGraph(string Kind, string Channel, string? Title, string? ContentType, byte[]? Data, List<double>? Series, string Source, string? ObservationCode);

public sealed class ResultExtrasService
{
    private const int MaxImageBytes = 2 * 1024 * 1024;
    private const int MaxSeries = 4096;
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);
    private static readonly string[] Kinds = { "IMAGE", "HISTOGRAM", "SCATTERGRAM" };

    private readonly LisDbContext _db;
    private readonly IAuditService _audit;

    public ResultExtrasService(LisDbContext db, IAuditService audit)
    {
        _db = db; _audit = audit;
    }

    // ================================================================== графіки з приладу

    /// <summary>
    /// Розбір OBX сегментів HL7 v2: OBX-2 = ED (OBX-5 = «джерело^Image^PNG^Base64^дані») → IMAGE; OBX-2 = NA (OBX-5 = «v1^v2^…») → HISTOGRAM.
    /// Канал визначається з OBX-3 (напр. «15051^RBC Histogram. BMP^99MRC» → RBC); у назві «Scatter» → SCATTERGRAM. Інші сегменти ігноруються.
    /// </summary>
    public static List<ParsedGraph> ParseHl7(string text)
    {
        var list = new List<ParsedGraph>();
        foreach (var raw in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var line = raw.Trim();
            if (!line.StartsWith("OBX|", StringComparison.Ordinal)) continue;
            var f = line.Split('|');
            if (f.Length < 6) continue;
            var type = f[2].Trim().ToUpperInvariant();
            var obs = f[3].Split('^');
            var code = obs.ElementAtOrDefault(0)?.Trim();
            var name = obs.ElementAtOrDefault(1)?.Trim() ?? code ?? "";
            var channel = ChannelOf(name);
            var scatter = name.Contains("scatter", StringComparison.OrdinalIgnoreCase) || name.Contains("scattergram", StringComparison.OrdinalIgnoreCase);
            if (type == "ED")
            {
                var c = f[5].Split('^');
                var subtype = (c.ElementAtOrDefault(2) ?? "").Trim().ToUpperInvariant();
                var encoding = (c.ElementAtOrDefault(3) ?? "").Trim().ToUpperInvariant();
                var payload = c.ElementAtOrDefault(4) ?? "";
                if (encoding != "BASE64" || payload.Length == 0) continue;
                byte[] bytes;
                try { bytes = Convert.FromBase64String(payload.Replace("\\.br\\", "").Trim()); } catch (FormatException) { continue; }
                list.Add(new ParsedGraph("IMAGE", channel, name, subtype switch { "BMP" => "image/bmp", "JPEG" or "JPG" => "image/jpeg", "GIF" => "image/gif", _ => "image/png" },
                    bytes, null, "HL7_ED", code));
            }
            else if (type == "NA")
            {
                var values = f[5].Split('^').Select(v => double.TryParse(v.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : (double?)null).ToList();
                if (values.Count == 0 || values.Any(v => v == null)) continue;
                list.Add(new ParsedGraph(scatter ? "SCATTERGRAM" : "HISTOGRAM", channel, name, null, null, values.Select(v => v!.Value).ToList(), "HL7_NA", code));
            }
        }
        return list;
    }

    private static string ChannelOf(string name)
    {
        var m = Regex.Match(name.ToUpperInvariant(), @"\b(WBC|RBC|PLT|DIFF|BASO|RET|NRBC|WNR|WDF|WPC|LMNE)\b");
        if (m.Success) return m.Value;
        var first = name.Split(new[] { ' ', '.', '_' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return string.IsNullOrEmpty(first) ? "GRAPH" : first.ToUpperInvariant()[..Math.Min(first.Length, 64)];
    }

    /// <summary>Прийом графіків від коннектора: прив'язка за штрихкодом до замовлення і (якщо можна) до тесту — інакше до пробірки.</summary>
    public async Task<object> AcceptFromConnectorAsync(LabConnectorInstallation connector, ResultAttachmentUpload req)
    {
        var analyzer = await _db.Analyzers.AsNoTracking().Include(a => a.ParameterMap).FirstOrDefaultAsync(a => a.Id == req.AnalyzerId)
                       ?? throw ValidationException.Field("analyzerId", $"Аналізатор {req.AnalyzerId} не знайдено");
        if (analyzer.ConnectorId != null && analyzer.ConnectorId != connector.Id) throw new ForbiddenConnectorException("Аналізатор належить іншій інсталяції коннектора");
        var sample = await _db.Samples.AsNoTracking().FirstOrDefaultAsync(s => s.Barcode == req.Barcode || s.ExternalBarcode == req.Barcode)
                     ?? throw ValidationException.Field("barcode", $"Штрихкод «{req.Barcode}» не знайдено");
        var graphs = new List<ParsedGraph>();
        if (!string.IsNullOrWhiteSpace(req.Hl7)) graphs.AddRange(ParseHl7(req.Hl7));
        var kind = string.IsNullOrWhiteSpace(req.Kind) ? null : req.Kind.Trim().ToUpperInvariant();
        if (kind != null && !Kinds.Contains(kind)) throw ValidationException.Field("kind", $"Вид графіка: {string.Join(", ", Kinds)}");
        if (!string.IsNullOrWhiteSpace(req.DataBase64))
        {
            byte[] bytes;
            try { bytes = Convert.FromBase64String(req.DataBase64); } catch (FormatException) { throw ValidationException.Field("dataBase64", "Зображення має бути в base64"); }
            graphs.Add(new ParsedGraph("IMAGE", req.Channel?.Trim().ToUpperInvariant() ?? "GRAPH", req.Title, req.ContentType ?? "image/png", bytes, null, "ARRAY", req.AnalyzerCode));
        }
        if (req.Series is { Count: > 0 }) graphs.Add(new ParsedGraph(kind ?? "HISTOGRAM", req.Channel?.Trim().ToUpperInvariant() ?? "GRAPH", req.Title, null, null, req.Series, "ARRAY", req.AnalyzerCode));
        if (graphs.Count == 0 && req.Points is not { Count: > 0 }) throw ValidationException.Field("hl7", "Немає графіків: передайте HL7 OBX (ED/NA), dataBase64, series або points");

        var tests = await _db.OrderTests.AsNoTracking().Where(t => t.OrderId == sample.OrderId && t.Status != OrderTestStatuses.Rejected).Select(t => new { t.Id, t.TestCode, t.SampleId }).ToListAsync();
        string? Resolve(string? obsCode, string channel)
        {
            var code = req.TestCode;
            var mapCode = obsCode ?? req.AnalyzerCode;
            if (code == null && mapCode != null) code = analyzer.ParameterMap.FirstOrDefault(m => string.Equals(m.AnalyzerCode, mapCode, StringComparison.OrdinalIgnoreCase))?.TestCode;
            code ??= tests.Any(t => string.Equals(t.TestCode, channel, StringComparison.OrdinalIgnoreCase)) ? channel : null;
            if (code == null) return null;
            return tests.Where(t => string.Equals(t.TestCode, code, StringComparison.OrdinalIgnoreCase)).OrderBy(t => t.SampleId == sample.Id ? 0 : 1).Select(t => t.Id).FirstOrDefault();
        }

        var saved = new List<object>();
        void Add(ParsedGraph g, string? seriesJson)
        {
            if (g.Data != null && g.Data.Length > MaxImageBytes) throw ValidationException.Field("dataBase64", "Зображення більше за 2 МБ");
            if (g.Series != null && g.Series.Count > MaxSeries) throw ValidationException.Field("series", $"Не більше {MaxSeries} каналів");
            var att = new LabResultAttachment
            {
                OrderTestId = Resolve(g.ObservationCode, g.Channel), SampleId = sample.Id, OrderId = sample.OrderId, AnalyzerId = analyzer.Id,
                Kind = g.Kind, Channel = g.Channel.Length > 64 ? g.Channel[..64] : g.Channel, Title = g.Title is { Length: > 256 } ? g.Title[..256] : g.Title,
                ContentType = g.ContentType, Data = g.Data, SeriesJson = seriesJson ?? (g.Series == null ? null : JsonSerializer.Serialize(g.Series, JsonOpts)),
                Source = g.Source, ShowOnReport = req.ShowOnReport
            };
            _db.ResultAttachments.Add(att);
            saved.Add(new { att.Id, att.Kind, att.Channel, att.OrderTestId, att.Source });
        }
        foreach (var g in graphs) Add(g, null);
        if (req.Points is { Count: > 0 })
        {
            if (req.Points.Count > 20000) throw ValidationException.Field("points", "Не більше 20000 точок");
            Add(new ParsedGraph("SCATTERGRAM", req.Channel?.Trim().ToUpperInvariant() ?? "DIFF", req.Title, null, null, null, "ARRAY", req.AnalyzerCode),
                JsonSerializer.Serialize(req.Points, JsonOpts));
        }
        _audit.Log("RESULT_GRAPHS", "lab_result_attachment", sample.Id, null, new { analyzer = analyzer.Code, req.Barcode, count = saved.Count });
        await _db.SaveChangesAsync();
        return new { accepted = saved.Count, items = saved };
    }

    /// <summary>Графіки для картки результату: прикріплені до тесту і до його пробірки/замовлення без конкретного тесту.</summary>
    public async Task<List<object>> AttachmentsAsync(string orderTestId)
    {
        var t = await _db.OrderTests.AsNoTracking().Where(x => x.Id == orderTestId).Select(x => new { x.Id, x.OrderId, x.SampleId }).FirstOrDefaultAsync()
                ?? throw NotFoundException.For("Тест замовлення", orderTestId);
        var items = await _db.ResultAttachments.AsNoTracking()
            .Where(a => a.RecordState != RecordStates.Deleted && (a.OrderTestId == t.Id || (a.OrderTestId == null && a.OrderId == t.OrderId && (t.SampleId == null || a.SampleId == t.SampleId))))
            .OrderBy(a => a.Kind).ThenBy(a => a.Channel).ToListAsync();
        return items.Select(a => (object)new
        {
            a.Id, a.Kind, a.Channel, a.Title, a.ContentType, a.Source, a.ShowOnReport, a.ReceivedAt, a.AnalyzerId, a.OrderTestId, sampleLevel = a.OrderTestId == null,
            dataUri = a.Data == null ? null : $"data:{a.ContentType ?? "image/png"};base64,{Convert.ToBase64String(a.Data)}",
            series = a.Kind == "HISTOGRAM" && a.SeriesJson != null ? JsonSerializer.Deserialize<List<double>>(a.SeriesJson, JsonOpts) : null,
            points = a.Kind == "SCATTERGRAM" && a.SeriesJson != null ? JsonSerializer.Deserialize<List<double[]>>(a.SeriesJson, JsonOpts) : null
        }).ToList();
    }

    // ================================================================== простежуваність (FR-GAP-030)

    /// <summary>
    /// Що діяло на приладі в момент вимірювання результату: лот(и) реагенту (списання), калібрування з лотом калібратора
    /// (збережене в результаті або останнє прийняте до вимірювання) і контрольні матеріали ВКЯ з цільовим значенням для показника —
    /// для кожного рівня остання серія до вимірювання (лот, час, z-оцінка, відхилена чи ні).
    /// </summary>
    public async Task<object> TraceabilityAsync(string orderTestId)
    {
        var t = await _db.OrderTests.AsNoTracking().Include(x => x.Result).FirstOrDefaultAsync(x => x.Id == orderTestId) ?? throw NotFoundException.For("Тест замовлення", orderTestId);
        var r = t.Result;
        if (r == null) return new { orderTestId, t.TestCode, hasResult = false };
        var at = r.MeasuredAt ?? r.EnteredAt;
        var reagents = await _db.ReagentConsumptions.AsNoTracking().Include(c => c.Lot).Where(c => c.OrderTestId == orderTestId).OrderBy(c => c.At)
            .Select(c => new { c.LotId, lotNumber = c.Lot!.LotNumber, reagentName = c.Lot.ReagentName, expiryDate = c.Lot.ExpiryDate, c.Units, c.Kind, c.At }).ToListAsync();
        if (reagents.Count == 0 && r.ReagentLotId != null)
        {
            var lot = await _db.ReagentLots.AsNoTracking().FirstOrDefaultAsync(l => l.Id == r.ReagentLotId);
            if (lot != null) reagents.Add(new { LotId = lot.Id, lotNumber = lot.LotNumber, reagentName = lot.ReagentName, expiryDate = lot.ExpiryDate, Units = 0, Kind = "RESULT", At = at });
        }
        object? calibration = null;
        if (r.AnalyzerId != null)
        {
            var cal = r.CalibrationId != null
                ? await _db.Calibrations.AsNoTracking().FirstOrDefaultAsync(c => c.Id == r.CalibrationId)
                : await _db.Calibrations.AsNoTracking().Where(c => c.AnalyzerId == r.AnalyzerId && c.Accepted && c.PerformedAt <= at && (c.TestCode == null || c.TestCode == t.TestCode))
                    .OrderByDescending(c => c.TestCode != null).ThenByDescending(c => c.PerformedAt).FirstOrDefaultAsync();
            if (cal != null)
                calibration = new { cal.Id, cal.CalibratorName, cal.CalibratorLot, cal.PerformedAt, cal.ValidUntil, cal.Accepted, cal.ReagentLotId, validAtMeasurement = cal.Accepted && cal.ValidUntil >= at, storedInResult = r.CalibrationId != null };
        }
        var controls = new List<object>();
        var anyRejected = false;
        if (r.AnalyzerId != null)
        {
            var materials = await _db.QcMaterials.AsNoTracking().Include(m => m.Targets)
                .Where(m => m.AnalyzerId == r.AnalyzerId && m.Targets.Any(x => x.TestCode == t.TestCode)).ToListAsync();
            foreach (var m in materials.OrderBy(m => m.Level))
            {
                var last = await _db.QcResults.AsNoTracking().Where(q => q.QcMaterialId == m.Id && q.TestCode == t.TestCode && q.RunAt <= at)
                    .OrderByDescending(q => q.RunAt).FirstOrDefaultAsync();
                if (last == null) continue; // матеріал не використовувався до вимірювання
                anyRejected |= last.IsRejection;
                controls.Add(new { materialId = m.Id, m.Name, m.Level, m.LotNumber, m.ExpiryDate, qcResultId = last.Id, runAt = last.RunAt, last.MeasuredValue, last.ZScore, last.IsRejection, last.IsWarning });
            }
        }
        return new
        {
            orderTestId, t.TestCode, hasResult = true, resultId = r.Id, analyzerId = r.AnalyzerId, measuredAt = at,
            reagentLots = reagents, calibration, controls,
            controlsOk = controls.Count > 0 && !anyRejected
        };
    }
}
