using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace MedLink.LIS.Api.Services;

public sealed class BloodGroupJournalRow
{
    public int No { get; set; }
    public DateTime Date { get; set; }
    public string PatientId { get; set; } = "";
    public string PatientName { get; set; } = "";
    public string OrderId { get; set; } = "";
    public string OrderNumber { get; set; } = "";
    public string BloodGroup { get; set; } = "";
    public string Rh { get; set; } = "";
    public string Performer { get; set; } = "";
    public string Device { get; set; } = "";
}

public sealed class BloodGroupJournal
{
    public string Title { get; set; } = "";
    public string LabName { get; set; } = "";
    public DateTime From { get; set; }
    public DateTime To { get; set; }
    public DateTime GeneratedAt { get; set; }
    public int Total { get; set; }
    public List<ReportColumn> Columns { get; set; } = new();
    public List<BloodGroupJournalRow> Rows { get; set; } = new();
}

public sealed class BloodGroupJournalService
{
    public const string ReportType = "blood-group-journal";
    public const string TitleText = "Контрольний журнал реєстрації групи крові і резус приналежності";
    private static readonly CultureInfo Uk = CultureInfo.GetCultureInfo("uk-UA");
    private static readonly Regex CodePattern = new(@"^[A-Za-z0-9_.\-]{1,64}$", RegexOptions.Compiled);
    private static readonly System.Text.Json.JsonSerializerOptions ParamsJson = new(System.Text.Json.JsonSerializerDefaults.Web);

    private readonly LisDbContext _db;
    private readonly ICurrentEmployee _current;
    private readonly IAuditService _audit;
    public BloodGroupJournalService(LisDbContext db, ICurrentEmployee current, IAuditService audit) { _db = db; _current = current; _audit = audit; }

    public static readonly List<ReportColumn> JournalColumns = new()
    {
        new("no", "№", true), new("date", "Дата"), new("patientName", "Пацієнт"), new("orderNumber", "№ замовлення"), new("bloodGroup", "Група крові"),
        new("rh", "Резус"), new("performer", "Виконавець"), new("device", "Прилад / методика")
    };

    public static string NormalizeCodes(string? raw, string field, string fallback)
    {
        var parts = (raw ?? "").Split(new[] { ',', ';', ' ', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal).ToList();
        if (parts.Count == 0) return fallback;
        var bad = parts.FirstOrDefault(p => !CodePattern.IsMatch(p));
        if (bad != null) throw ValidationException.Field(field, $"Код показника «{bad}» некоректний: літери, цифри, «_», «-», «.», до 64 символів");
        var joined = string.Join(",", parts);
        if (joined.Length > 256) throw ValidationException.Field(field, "Забагато кодів: разом не більше 256 символів");
        return joined;
    }

    private static List<string> Codes(string? raw, string fallback) => (string.IsNullOrWhiteSpace(raw) ? fallback : raw).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    public async Task<BloodGroupJournal> BuildAsync(DateTime? from, DateTime? to, string format = "json")
    {
        var now = DateTime.UtcNow;
        var f = from ?? now.Date.AddDays(-30);
        var t = to ?? now;
        if (to.HasValue && to.Value.TimeOfDay == TimeSpan.Zero) t = to.Value.Date.AddDays(1).AddTicks(-1);
        if (t < f) throw ValidationException.Field("to", "Кінець періоду раніше за початок");

        var s = await _db.LabSettingsAsync();
        var groupCodes = Codes(s?.BloodGroupTestCodes, "BLOOD_ABO");
        var rhCodes = Codes(s?.RhTestCodes, "RH_FACTOR");
        var onlyVerified = s?.BloodGroupJournalOnlyVerified == true;
        var all = groupCodes.Union(rhCodes).ToList();

        var raw = await _db.OrderTests.AsNoTracking()
            .Where(x => all.Contains(x.TestCode) && x.Status != OrderTestStatuses.Rejected && x.Result != null && x.Order!.Status != OrderStatuses.Cancelled && x.Order.LabDepartment == null
                        && (!onlyVerified || x.Result.VerifiedAt != null)
                        && (x.Result.StringValue != null || x.Result.NumericValue != null)
                        && (x.Result.MeasuredAt ?? x.Result.EnteredAt) >= f && (x.Result.MeasuredAt ?? x.Result.EnteredAt) <= t)
            .Select(x => new
            {
                x.OrderId, x.TestCode, OrderNumber = x.Order!.OrderNumber, x.Order.PatientId, Patient = x.Order.Patient!.Caption,
                Str = x.Result!.StringValue, Num = x.Result.NumericValue, At = x.Result.MeasuredAt ?? x.Result.EnteredAt, By = x.Result.EnteredById,
                Analyzer = x.Result.Analyzer != null ? x.Result.Analyzer.Name : null, Method = x.Test != null && x.Test.Method != null ? x.Test.Method.Name : null
            }).ToListAsync();

        var byIds = raw.Select(r => r.By).Where(x => x != null).Distinct().ToList();
        var employees = (await _db.Employees.AsNoTracking().Where(e => byIds.Contains(e.Id)).Select(e => new { e.Id, e.Caption }).ToListAsync()).ToDictionary(e => e.Id, e => e.Caption);
        var level = PersonalDataAccess.Level;
        static string Val(string? str, double? num) => !string.IsNullOrWhiteSpace(str) ? str!.Trim() : num.HasValue ? num.Value.ToString("0.##", Uk) : "";

        var rows = new List<BloodGroupJournalRow>();
        foreach (var g in raw.GroupBy(r => r.OrderId))
        {
            var grp = g.Where(r => groupCodes.Contains(r.TestCode)).OrderByDescending(r => r.At).FirstOrDefault();
            var rh = g.Where(r => rhCodes.Contains(r.TestCode)).OrderByDescending(r => r.At).FirstOrDefault();
            var first = grp ?? rh!;
            var last = g.OrderByDescending(r => r.At).First();
            var performers = new[] { grp?.By, rh?.By }.Where(x => !string.IsNullOrEmpty(x)).Distinct().Select(id => employees.GetValueOrDefault(id!) ?? id!).ToList();
            var devices = new[] { grp, rh }.Where(x => x != null).Select(x => x!.Analyzer ?? x.Method).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();
            var name = first.Patient ?? "";
            rows.Add(new BloodGroupJournalRow
            {
                Date = last.At, PatientId = first.PatientId, OrderId = g.Key, OrderNumber = first.OrderNumber,
                PatientName = level == PersonalDataLevel.Minimal ? PersonalDataAccess.Initials(name.Split(' ', StringSplitOptions.RemoveEmptyEntries)) : name,
                BloodGroup = grp == null ? "" : Val(grp.Str, grp.Num), Rh = rh == null ? "" : Val(rh.Str, rh.Num),
                Performer = string.Join(", ", performers), Device = string.Join(", ", devices!)
            });
        }
        rows = rows.OrderBy(r => r.Date).ThenBy(r => r.OrderNumber, StringComparer.Ordinal).ToList();
        for (var i = 0; i < rows.Count; i++) rows[i].No = i + 1;

        var run = new LabReportRun { ReportType = ReportType, ParamsJson = System.Text.Json.JsonSerializer.Serialize(new { from = f, to = t }, ParamsJson), RunBy = _current.EmployeeId, Format = format, Rows = rows.Count };
        _db.ReportRuns.Add(run);
        _audit.Log("REPORT_ACCESS", "lab_report_run", run.Id, null, new { type = ReportType, format, rows = rows.Count });
        await _db.SaveChangesAsync();

        return new BloodGroupJournal
        {
            Title = $"{TitleText} · {f:dd.MM.yyyy}–{t:dd.MM.yyyy}", LabName = s?.Name ?? "", From = f, To = t, GeneratedAt = now, Total = rows.Count,
            Columns = JournalColumns, Rows = rows
        };
    }

    private static string Fmt(DateTime d) => d.ToString("dd.MM.yyyy HH:mm", Uk);

    private static string Csv(string? v)
    {
        var x = v ?? "";
        if (x.Length > 0 && (x[0] is '=' or '@' or '\t' or '\r' || (x[0] is '+' or '-' && x.Length > 1 && (char.IsDigit(x[1]) || x[1] is '=' or '(' or '@')))) x = "'" + x;
        return x.IndexOfAny(new[] { ';', '"', '\n', '\r' }) >= 0 ? "\"" + x.Replace("\"", "\"\"") + "\"" : x;
    }

    private static string[] Cells(BloodGroupJournalRow r) => new[] { r.No.ToString(Uk), Fmt(r.Date), r.PatientName, r.OrderNumber, r.BloodGroup, r.Rh, r.Performer, r.Device };

    public static byte[] ToCsv(BloodGroupJournal j)
    {
        var sb = new StringBuilder();
        sb.Append(string.Join(';', j.Columns.Select(c => Csv(c.Label)))).Append("\r\n");
        foreach (var r in j.Rows) sb.Append(string.Join(';', Cells(r).Select(Csv))).Append("\r\n");
        return new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    public static byte[] ToPdf(BloodGroupJournal j)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.CheckIfAllTextGlyphsAreAvailable = false;
        return Document.Create(c => c.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(20);
            page.DefaultTextStyle(x => x.FontSize(9).FontFamily("Lato"));
            page.Header().Column(h =>
            {
                if (!string.IsNullOrWhiteSpace(j.LabName)) h.Item().Text(j.LabName).FontSize(9).FontColor("#6B7785");
                h.Item().Text(TitleText).FontSize(13).Bold().FontColor("#4274A7");
                h.Item().Text($"за період {j.From:dd.MM.yyyy} – {j.To:dd.MM.yyyy}").FontSize(9);
            });
            page.Content().PaddingTop(8).Column(body =>
            {
                body.Item().Table(table =>
                {
                    table.ColumnsDefinition(cd => { cd.ConstantColumn(28); cd.RelativeColumn(1.2f); cd.RelativeColumn(2.2f); cd.RelativeColumn(1.3f); cd.RelativeColumn(1.1f); cd.RelativeColumn(1.1f); cd.RelativeColumn(2f); cd.RelativeColumn(1.8f); });
                    table.Header(h => { foreach (var col in j.Columns) h.Cell().Background("#EEF3F9").Border(0.5f).Padding(3).Text(col.Label).Bold(); });
                    foreach (var r in j.Rows)
                        foreach (var v in Cells(r))
                            table.Cell().Border(0.5f).BorderColor("#CFD8E3").Padding(3).Text(v);
                });
                if (j.Rows.Count == 0) body.Item().PaddingTop(6).Text("За вибраний період записів немає.").FontColor("#6B7785");
                body.Item().PaddingTop(18).Text("Відповідальна особа ______________________ / ______________________ /").FontSize(9);
            });
            page.Footer().AlignRight().Text(x => { x.Span($"MedLink ЛІС · сформовано {j.GeneratedAt.ToLocalTime():dd.MM.yyyy HH:mm} · сторінка "); x.CurrentPageNumber(); });
        })).GeneratePdf();
    }
}
