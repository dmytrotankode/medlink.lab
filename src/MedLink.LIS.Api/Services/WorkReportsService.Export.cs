using System.Globalization;
using ClosedXML.Excel;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace MedLink.LIS.Api.Services;

public sealed class ReportTable
{
    public string Type { get; set; } = "";
    public string Title { get; set; } = "";
    public List<ReportColumn> Columns { get; set; } = new();
    public List<Dictionary<string, object?>> Rows { get; set; } = new();
    public Dictionary<string, object?>? Totals { get; set; }
    public Dictionary<string, object?>? TotalRow { get; set; }
    public string? Note { get; set; }
}

public sealed record ReportColumn(string Key, string Label, bool Numeric = false);

public sealed partial class WorkReportsService
{
    private static readonly CultureInfo Uk = CultureInfo.GetCultureInfo("uk-UA");

    public static byte[] Xlsx(ReportTable t)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("Звіт");
        ws.Cell(1, 1).Value = t.Title;
        ws.Cell(1, 1).Style.Font.Bold = true;
        for (var i = 0; i < t.Columns.Count; i++) { ws.Cell(3, i + 1).Value = t.Columns[i].Label; ws.Cell(3, i + 1).Style.Font.Bold = true; }
        var row = 4;
        foreach (var r in t.Rows)
        {
            for (var i = 0; i < t.Columns.Count; i++)
            {
                var v = r.GetValueOrDefault(t.Columns[i].Key);
                var cell = ws.Cell(row, i + 1);
                switch (v)
                {
                    case null: break;
                    case int n: cell.Value = n; break;
                    case double d: cell.Value = d; cell.Style.NumberFormat.Format = "0.0"; break;
                    case decimal m: cell.Value = m; cell.Style.NumberFormat.Format = "0.00"; break;
                    case DateTime dt: cell.Value = dt; cell.Style.DateFormat.Format = "dd.MM.yyyy"; break;
                    default: cell.Value = v.ToString(); break;
                }
            }
            row++;
        }
        if (t.TotalRow != null)
        {
            for (var i = 0; i < t.Columns.Count; i++)
            {
                var v = t.TotalRow.GetValueOrDefault(t.Columns[i].Key); var cell = ws.Cell(row, i + 1);
                switch (v) { case null: break; case int n: cell.Value = n; break; case double d: cell.Value = d; cell.Style.NumberFormat.Format = "0.0"; break; default: cell.Value = v.ToString(); break; }
                cell.Style.Font.Bold = true;
            }
            row++;
        }
        var lastDataRow = row - 1;
        if (t.Note != null) ws.Cell(row + 1, 1).Value = t.Note;
        if (t.Columns.Count > 0 && lastDataRow >= 3)
        {
            ws.Columns(1, t.Columns.Count).AdjustToContents(3, lastDataRow, 8, 40);
            ws.Range(3, 1, lastDataRow, t.Columns.Count).Style.Alignment.WrapText = true;
            ws.Range(3, 1, lastDataRow, t.Columns.Count).Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
        }
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public static byte[] Pdf(ReportTable t) => BuildPdfDocument(t).GeneratePdf();

    /// <summary>Документ QuestPDF таблиці звіту: з нього формуються PDF і растрові формати (JPEG/PNG, FR-TND-008).</summary>
    public static Document BuildPdfDocument(ReportTable t)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.CheckIfAllTextGlyphsAreAvailable = false;
        static string Cell(object? v) => v switch { null => "", double d => d.ToString("0.#", Uk), decimal m => m.ToString("0.00", Uk), DateTime dt => dt.ToString("dd.MM.yyyy", Uk), _ => v.ToString() ?? "" };
        return Document.Create(c => c.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(20);
            page.DefaultTextStyle(x => x.FontSize(8.5f).FontFamily("Lato"));
            page.Header().Text(t.Title).FontSize(13).Bold().FontColor("#4274A7");
            page.Content().PaddingTop(8).Column(body =>
            {
                body.Item().Table(table =>
                {
                    table.ColumnsDefinition(cd => { foreach (var _ in t.Columns) cd.RelativeColumn(); });
                    table.Header(h => { foreach (var col in t.Columns) h.Cell().Background("#EEF3F9").Border(0.5f).Padding(3).Text(col.Label).Bold(); });
                    foreach (var r in t.Rows)
                        foreach (var col in t.Columns)
                            table.Cell().Border(0.5f).BorderColor("#CFD8E3").Padding(3).AlignLeft().Text(Cell(r.GetValueOrDefault(col.Key)));
                    if (t.TotalRow != null)
                        foreach (var col in t.Columns)
                            table.Cell().Background("#EEF3F9").Border(0.5f).BorderColor("#CFD8E3").Padding(3).AlignLeft().Text(Cell(t.TotalRow.GetValueOrDefault(col.Key))).Bold();
                });
                if (!string.IsNullOrWhiteSpace(t.Note)) body.Item().PaddingTop(6).Text(t.Note).FontSize(8).FontColor("#6B7785");
            });
            page.Footer().AlignRight().Text(x => { x.Span("MedLink ЛІС · сторінка "); x.CurrentPageNumber(); });
        }));
    }
}
