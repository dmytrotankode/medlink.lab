// Вивантаження табличних звітів якості (Sigma, невизначеність, річний звіт ЗОЯ) у XLSX і PDF з рядками підписів (FR-GAP-042).
using ClosedXML.Excel;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace MedLink.LIS.Api.Services;

public sealed class QcTable
{
    public string Title { get; set; } = "";
    public List<string> Subtitle { get; set; } = new();
    public List<string> Columns { get; set; } = new();
    public List<string[]> Rows { get; set; } = new();
    public List<string> Signatures { get; set; } = new();
    public DateTime GeneratedAt { get; set; } = DateTime.UtcNow;
}

public static class QcTableExport
{
    public static byte[] ToXlsx(QcTable t)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Звіт");
        var row = 1;
        ws.Cell(row++, 1).Value = t.Title;
        ws.Cell(1, 1).Style.Font.Bold = true;
        foreach (var s in t.Subtitle) ws.Cell(row++, 1).Value = s;
        row++;
        for (var c = 0; c < t.Columns.Count; c++) { ws.Cell(row, c + 1).Value = t.Columns[c]; ws.Cell(row, c + 1).Style.Font.Bold = true; }
        row++;
        foreach (var r in t.Rows)
        {
            for (var c = 0; c < r.Length; c++)
            {
                var v = r[c] ?? "";
                // числа — числами (для подальших розрахунків у Excel); текст із «=» — як текст
                if (double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d)) ws.Cell(row, c + 1).Value = d;
                else ws.Cell(row, c + 1).Value = v.StartsWith('=') ? "'" + v : v;
            }
            row++;
        }
        row++;
        foreach (var s in t.Signatures) ws.Cell(row++, 1).Value = s;
        ws.Cell(row, 1).Value = $"Сформовано {t.GeneratedAt:dd.MM.yyyy HH:mm} UTC, MedLink ЛІС";
        ws.Columns().AdjustToContents(1, 60);
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public static byte[] ToPdf(QcTable t)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.CheckIfAllTextGlyphsAreAvailable = false;
        return Document.Create(c => c.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(20);
            page.DefaultTextStyle(x => x.FontSize(8).FontFamily("Lato"));
            page.Header().Column(h =>
            {
                h.Item().Text(t.Title).FontSize(13).Bold().FontColor("#4274A7");
                foreach (var s in t.Subtitle) h.Item().Text(s).FontSize(9);
            });
            page.Content().PaddingTop(8).Column(body =>
            {
                body.Item().Table(table =>
                {
                    table.ColumnsDefinition(cd => { foreach (var _ in t.Columns) cd.RelativeColumn(); });
                    table.Header(h => { foreach (var col in t.Columns) h.Cell().Background("#EEF3F9").Border(0.5f).Padding(2).Text(col).Bold(); });
                    foreach (var r in t.Rows)
                        for (var i = 0; i < t.Columns.Count; i++)
                            table.Cell().Border(0.5f).BorderColor("#CFD8E3").Padding(2).Text(i < r.Length ? r[i] ?? "" : "");
                });
                if (t.Rows.Count == 0) body.Item().PaddingTop(6).Text("Даних за вибраний період немає.").FontColor("#6B7785");
                body.Item().PaddingTop(14).Column(sig =>
                {
                    if (t.Signatures.Count == 0) sig.Item().Text("Підпис ______________________ / ______________________ /");
                    foreach (var s in t.Signatures) sig.Item().Text(s);
                });
            });
            page.Footer().AlignRight().Text(x => { x.Span($"MedLink ЛІС · сформовано {t.GeneratedAt:dd.MM.yyyy HH:mm} UTC · сторінка "); x.CurrentPageNumber(); });
        })).GeneratePdf();
    }

    public static string N(double? v, int digits = 2) => v.HasValue ? Math.Round(v.Value, digits).ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
}
