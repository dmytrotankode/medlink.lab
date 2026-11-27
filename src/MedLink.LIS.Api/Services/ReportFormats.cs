// Формати вивантаження звітів і бланків (FR-TND-008): PDF, HTML, XLSX, CSV, DOCX, RTF, ODT, ODS, JPEG/PNG, DBF (dBase III, CP866/CP1251).
// Усе генерується локально, без Інтернету й зовнішнього ПЗ: DOCX — DocumentFormat.OpenXml, XLSX — ClosedXML, ODT/ODS — ZIP з XML (ISO/IEC 26300), RTF і DBF — вручну.
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using MedLink.LIS.Api.Infrastructure;
using QuestPDF.Fluent;
using PdfDocument = QuestPDF.Fluent.Document;
using Document = DocumentFormat.OpenXml.Wordprocessing.Document;
using QuestPDF.Infrastructure;

namespace MedLink.LIS.Api.Services;

public static class ReportFormats
{
    public static readonly string[] Supported = { "json", "pdf", "html", "xlsx", "csv", "docx", "rtf", "odt", "ods", "jpeg", "png", "dbf", "xls", "doc" };
    private static readonly CultureInfo Uk = CultureInfo.GetCultureInfo("uk-UA");

    public sealed record Output(byte[] Content, string ContentType, string Extension);

    /// <summary>Нормалізація імені формату (jpg → jpeg); невідомий формат → 400. xls — книга Excel 97–2003 (NPOI), doc — RTF із розширенням .doc (FR-TND-041).</summary>
    public static string Normalize(string? format)
    {
        var f = (format ?? "json").Trim().ToLowerInvariant().TrimStart('.');
        f = f switch { "jpg" => "jpeg", "dbf866" or "dbf1251" => "dbf", _ => f };
        if (!Supported.Contains(f)) throw ValidationException.Field("format", "Формат: " + string.Join(", ", Supported));
        return f;
    }

    /// <param name="codePage">для DBF: 866 | 1251 (типово 1251).</param>
    public static Output Render(ReportTable t, string format, int? codePage = null)
    {
        var f = Normalize(format);
        return f switch
        {
            "pdf" => new(WorkReportsService.Pdf(t), "application/pdf", "pdf"),
            "xlsx" => new(WorkReportsService.Xlsx(t), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "xlsx"),
            "csv" => new(Csv(t), "text/csv; charset=utf-8", "csv"),
            "html" => new(Encoding.UTF8.GetBytes(Html(t)), "text/html; charset=utf-8", "html"),
            "docx" => new(Docx(t), "application/vnd.openxmlformats-officedocument.wordprocessingml.document", "docx"),
            "rtf" => new(Rtf(t), "application/rtf", "rtf"),
            "xls" => new(BinaryOffice.WriteXls(t), BinaryOffice.XlsContentType, "xls"),
            "doc" => new(BinaryOffice.WriteDoc(t), BinaryOffice.DocContentType, "doc"),
            "odt" => new(Odf(t, false), "application/vnd.oasis.opendocument.text", "odt"),
            "ods" => new(Odf(t, true), "application/vnd.oasis.opendocument.spreadsheet", "ods"),
            "dbf" => new(Dbf(t, codePage ?? 1251), "application/octet-stream", "dbf"),
            "jpeg" or "png" => Images(WorkReportsService.BuildPdfDocument(t), f),
            _ => throw ValidationException.Field("format", "Для формату " + f + " використовуйте JSON-відповідь")
        };
    }

    /// <summary>Растр сторінок документа: одна сторінка — файл, кілька — ZIP.</summary>
    public static Output Images(PdfDocument doc, string format)
    {
        var jpeg = format == "jpeg";
        var pages = doc.GenerateImages(new ImageGenerationSettings { ImageFormat = jpeg ? ImageFormat.Jpeg : ImageFormat.Png, ImageCompressionQuality = ImageCompressionQuality.High, RasterDpi = 144 }).ToList();
        var ext = jpeg ? "jpg" : "png"; var mime = jpeg ? "image/jpeg" : "image/png";
        if (pages.Count == 1) return new(pages[0], mime, ext);
        using var ms = new MemoryStream();
        using (var za = new ZipArchive(ms, ZipArchiveMode.Create, true))
            for (var i = 0; i < pages.Count; i++) { var e = za.CreateEntry($"page-{i + 1:D2}.{ext}"); using var s = e.Open(); s.Write(pages[i]); }
        return new(ms.ToArray(), "application/zip", "zip");
    }

    public static string Cell(object? v) => v switch
    {
        null => "", double d => d.ToString("0.##", Uk), float fl => fl.ToString("0.##", Uk), decimal m => m.ToString("0.00", Uk), DateTime dt => dt.ToString("dd.MM.yyyy", Uk), bool b => b ? "так" : "ні", _ => v.ToString() ?? ""
    };

    private static List<List<string>> Grid(ReportTable t)
    {
        var rows = t.Rows.Select(r => t.Columns.Select(c => Cell(r.GetValueOrDefault(c.Key))).ToList()).ToList();
        if (t.TotalRow != null) rows.Add(t.Columns.Select(c => Cell(t.TotalRow.GetValueOrDefault(c.Key))).ToList());
        return rows;
    }

    // ------------------------------------------------------------------ CSV / HTML

    public static byte[] Csv(ReportTable t)
    {
        static string Q(string s) => s.Contains(';') || s.Contains('"') || s.Contains('\n') ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(';', t.Columns.Select(c => Q(c.Label))));
        foreach (var r in Grid(t)) sb.AppendLine(string.Join(';', r.Select(Q)));
        return new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    public static string Html(ReportTable t)
    {
        string H(string s) => WebUtility.HtmlEncode(s);
        var sb = new StringBuilder("<!doctype html><html lang=\"uk\"><head><meta charset=\"utf-8\"><title>").Append(H(t.Title)).Append("</title><style>body{font-family:Arial,sans-serif;font-size:11pt}table{border-collapse:collapse}td,th{border:1px solid #bbb;padding:3px 6px}th{background:#eef3f9;text-align:left}</style></head><body>");
        sb.Append("<h2>").Append(H(t.Title)).Append("</h2><table><thead><tr>");
        foreach (var c in t.Columns) sb.Append("<th>").Append(H(c.Label)).Append("</th>");
        sb.Append("</tr></thead><tbody>");
        foreach (var r in Grid(t)) { sb.Append("<tr>"); foreach (var c in r) sb.Append("<td>").Append(H(c)).Append("</td>"); sb.Append("</tr>"); }
        sb.Append("</tbody></table>");
        if (!string.IsNullOrWhiteSpace(t.Note)) sb.Append("<p><small>").Append(H(t.Note)).Append("</small></p>");
        return sb.Append("</body></html>").ToString();
    }

    // ------------------------------------------------------------------ DOCX

    public static byte[] Docx(ReportTable t)
    {
        using var ms = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document))
        {
            var main = doc.AddMainDocumentPart();
            main.Document = new Document(new Body());
            var body = main.Document.Body!;
            body.Append(new Paragraph(new Run(new RunProperties(new Bold(), new FontSize { Val = "28" }), new Text(t.Title))));
            var table = new Table(new TableProperties(new TableBorders(
                new TopBorder { Val = BorderValues.Single, Size = 4 }, new BottomBorder { Val = BorderValues.Single, Size = 4 },
                new LeftBorder { Val = BorderValues.Single, Size = 4 }, new RightBorder { Val = BorderValues.Single, Size = 4 },
                new InsideHorizontalBorder { Val = BorderValues.Single, Size = 4 }, new InsideVerticalBorder { Val = BorderValues.Single, Size = 4 })));
            TableRow Row(IEnumerable<string> cells, bool bold)
            {
                var tr = new TableRow();
                foreach (var c in cells)
                {
                    var rp = new RunProperties(); if (bold) rp.Append(new Bold());
                    rp.Append(new FontSize { Val = "18" });
                    tr.Append(new TableCell(new Paragraph(new Run(rp, new Text(c) { Space = SpaceProcessingModeValues.Preserve }))));
                }
                return tr;
            }
            table.Append(Row(t.Columns.Select(c => c.Label), true));
            foreach (var r in Grid(t)) table.Append(Row(r, false));
            body.Append(table);
            if (!string.IsNullOrWhiteSpace(t.Note)) body.Append(new Paragraph(new Run(new RunProperties(new FontSize { Val = "16" }), new Text(t.Note))));
            body.Append(new SectionProperties(new PageSize { Width = 16838, Height = 11906, Orient = PageOrientationValues.Landscape }));
            main.Document.Save();
        }
        return ms.ToArray();
    }

    // ------------------------------------------------------------------ RTF

    private static string RtfEscape(string s)
    {
        var sb = new StringBuilder();
        foreach (var ch in s)
        {
            if (ch == '\\' || ch == '{' || ch == '}') sb.Append('\\').Append(ch);
            else if (ch == '\n') sb.Append("\\line ");
            else if (ch < 128) sb.Append(ch);
            else sb.Append("\\u").Append((short)ch).Append('?');
        }
        return sb.ToString();
    }

    public static byte[] Rtf(ReportTable t)
    {
        var sb = new StringBuilder("{\\rtf1\\ansi\\ansicpg1251\\deff0{\\fonttbl{\\f0\\fswiss Arial;}}\\landscape\\paperw16838\\paperh11906\\f0\\fs20\n");
        sb.Append("{\\b\\fs28 ").Append(RtfEscape(t.Title)).Append("}\\par\\par\n");
        var n = Math.Max(1, t.Columns.Count);
        var width = 14400 / n;
        void Row(IEnumerable<string> cells, bool bold)
        {
            sb.Append("\\trowd\\trgaph60");
            for (var i = 1; i <= n; i++) sb.Append("\\clbrdrt\\brdrs\\clbrdrl\\brdrs\\clbrdrb\\brdrs\\clbrdrr\\brdrs\\cellx").Append(width * i);
            foreach (var c in cells) sb.Append("\\intbl ").Append(bold ? "{\\b " : "{").Append(RtfEscape(c)).Append("}\\cell");
            sb.Append("\\row\n");
        }
        Row(t.Columns.Select(c => c.Label), true);
        foreach (var r in Grid(t)) Row(r, false);
        if (!string.IsNullOrWhiteSpace(t.Note)) sb.Append("\\par {\\fs16 ").Append(RtfEscape(t.Note)).Append("}\n");
        sb.Append('}');
        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    // ------------------------------------------------------------------ ODT / ODS

    public static byte[] Odf(ReportTable t, bool spreadsheet)
    {
        string X(string s) => System.Security.SecurityElement.Escape(s) ?? "";
        var mime = spreadsheet ? "application/vnd.oasis.opendocument.spreadsheet" : "application/vnd.oasis.opendocument.text";
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?><office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" xmlns:table=\"urn:oasis:names:tc:opendocument:xmlns:table:1.0\" xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" xmlns:fo=\"urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0\" xmlns:office-ext=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" office:version=\"1.2\">");
        sb.Append("<office:automatic-styles><style:style style:name=\"hd\" style:family=\"table-cell\"><style:table-cell-properties fo:border=\"0.5pt solid #000000\" fo:background-color=\"#eef3f9\"/><style:text-properties fo:font-weight=\"bold\"/></style:style>");
        sb.Append("<style:style style:name=\"bd\" style:family=\"table-cell\"><style:table-cell-properties fo:border=\"0.5pt solid #000000\"/></style:style></office:automatic-styles>");
        sb.Append("<office:body><office:").Append(spreadsheet ? "spreadsheet" : "text").Append('>');
        if (!spreadsheet) sb.Append("<text:p>").Append(X(t.Title)).Append("</text:p>");
        sb.Append("<table:table table:name=\"Звіт\">");
        sb.Append("<table:table-column table:number-columns-repeated=\"").Append(Math.Max(1, t.Columns.Count)).Append("\"/>");
        if (spreadsheet) sb.Append("<table:table-row><table:table-cell office:value-type=\"string\"><text:p>").Append(X(t.Title)).Append("</text:p></table:table-cell></table:table-row>");
        void Row(IEnumerable<string> cells, string style)
        {
            sb.Append("<table:table-row>");
            foreach (var c in cells) sb.Append("<table:table-cell table:style-name=\"").Append(style).Append("\" office:value-type=\"string\"><text:p>").Append(X(c)).Append("</text:p></table:table-cell>");
            sb.Append("</table:table-row>");
        }
        Row(t.Columns.Select(c => c.Label), "hd");
        foreach (var r in Grid(t)) Row(r, "bd");
        sb.Append("</table:table>");
        if (!spreadsheet && !string.IsNullOrWhiteSpace(t.Note)) sb.Append("<text:p>").Append(X(t.Note)).Append("</text:p>");
        sb.Append("</office:").Append(spreadsheet ? "spreadsheet" : "text").Append("></office:body></office:document-content>");
        var manifest = $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\" manifest:version=\"1.2\"><manifest:file-entry manifest:full-path=\"/\" manifest:media-type=\"{mime}\"/><manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\"/></manifest:manifest>";
        using var ms = new MemoryStream();
        using (var za = new ZipArchive(ms, ZipArchiveMode.Create, true, Encoding.UTF8))
        {
            // mimetype — першим і без стиснення (вимога ODF)
            var mt = za.CreateEntry("mimetype", CompressionLevel.NoCompression);
            using (var w = mt.Open()) w.Write(Encoding.ASCII.GetBytes(mime));
            void Add(string name, string content) { var e = za.CreateEntry(name); using var w = e.Open(); w.Write(new UTF8Encoding(false).GetBytes(content)); }
            Add("content.xml", sb.ToString());
            Add("META-INF/manifest.xml", manifest);
        }
        return ms.ToArray();
    }

    // ------------------------------------------------------------------ DBF (dBase III)

    private static Encoding DbfEncoding(int codePage)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return codePage == 866 ? new Cp1125Encoding() : Encoding.GetEncoding(1251);
    }

    /// <summary>CP1125 (DOS-українська, RUSCII): CP866 з літерами Ґ ґ Є є І і Ї ї у позиціях F2–F9. Лише кодування (для DBF); невідомі символи — «?».</summary>
    private sealed class Cp1125Encoding : Encoding
    {
        private static readonly Encoding Cp866 = Encoding.GetEncoding(866, EncoderFallback.ReplacementFallback, DecoderFallback.ReplacementFallback);
        private static readonly Dictionary<char, byte> Ua = new()
        {
            ['Ґ'] = 0xF2, ['ґ'] = 0xF3, ['Є'] = 0xF4, ['є'] = 0xF5, ['І'] = 0xF6, ['і'] = 0xF7, ['Ї'] = 0xF8, ['ї'] = 0xF9
        };
        public override int GetByteCount(char[] chars, int index, int count) => count;
        public override int GetBytes(char[] chars, int charIndex, int charCount, byte[] bytes, int byteIndex)
        {
            for (var i = 0; i < charCount; i++)
            {
                var c = chars[charIndex + i];
                if (Ua.TryGetValue(c, out var b)) { bytes[byteIndex + i] = b; continue; }
                var one = Cp866.GetBytes(new[] { c });
                bytes[byteIndex + i] = one.Length == 1 ? one[0] : (byte)'?';
            }
            return charCount;
        }
        public override int GetCharCount(byte[] bytes, int index, int count) => count;
        public override int GetChars(byte[] bytes, int byteIndex, int byteCount, char[] chars, int charIndex) => throw new NotSupportedException();
        public override int GetMaxByteCount(int charCount) => charCount;
        public override int GetMaxCharCount(int byteCount) => byteCount;
    }

    private static string DbfName(string key, HashSet<string> used)
    {
        var s = new string(key.ToUpperInvariant().Select(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' ? c : '_').ToArray());
        if (s.Length == 0 || char.IsDigit(s[0])) s = "F" + s;
        if (s.Length > 10) s = s[..10];
        var n = 1; var baseName = s;
        while (!used.Add(s)) { var suffix = (++n).ToString(); s = baseName[..Math.Min(baseName.Length, 10 - suffix.Length)] + suffix; }
        return s;
    }

    /// <summary>dBase III (версія 0x03): усі поля символьні (до 254 байтів); числові колонки — N(18,4). Назви полів — латиницею з ключів колонок.</summary>
    public static byte[] Dbf(ReportTable t, int codePage)
    {
        var enc = DbfEncoding(codePage);
        var grid = t.Rows.Select(r => t.Columns.Select(c => (c, v: r.GetValueOrDefault(c.Key))).ToList()).ToList();
        var used = new HashSet<string>();
        var fields = t.Columns.Select((c, i) =>
        {
            var numeric = c.Numeric && t.Rows.All(r => r.GetValueOrDefault(c.Key) is null or int or long or double or decimal or float);
            var len = numeric ? 18 : Math.Clamp(t.Rows.Select(r => enc.GetByteCount(Cell(r.GetValueOrDefault(c.Key)))).DefaultIfEmpty(1).Max(), 1, 254);
            return (Name: DbfName(c.Key, used), Numeric: numeric, Len: len, Col: c);
        }).ToList();
        var recLen = 1 + fields.Sum(f => f.Len);
        var headerLen = 32 + 32 * fields.Count + 1;
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        var now = DateTime.UtcNow;
        w.Write((byte)0x03); w.Write((byte)(now.Year - 1900)); w.Write((byte)now.Month); w.Write((byte)now.Day);
        w.Write(t.Rows.Count); w.Write((ushort)headerLen); w.Write((ushort)recLen);
        w.Write(new byte[17]); w.Write((byte)(codePage == 866 ? 0x26 : 0xC9)); w.Write(new byte[2]);
        foreach (var f in fields)
        {
            var name = new byte[11]; Encoding.ASCII.GetBytes(f.Name).CopyTo(name, 0); w.Write(name);
            w.Write((byte)(f.Numeric ? 'N' : 'C')); w.Write(new byte[4]); w.Write((byte)f.Len); w.Write((byte)(f.Numeric ? 4 : 0)); w.Write(new byte[14]);
        }
        w.Write((byte)0x0D);
        foreach (var row in grid)
        {
            w.Write((byte)0x20);
            for (var i = 0; i < fields.Count; i++)
            {
                var f = fields[i]; var v = row[i].v;
                byte[] bytes;
                if (f.Numeric)
                {
                    var d = v is null ? (decimal?)null : Convert.ToDecimal(v, CultureInfo.InvariantCulture);
                    bytes = Encoding.ASCII.GetBytes((d?.ToString("0.0000", CultureInfo.InvariantCulture) ?? "").PadLeft(f.Len));
                }
                else
                {
                    var raw = enc.GetBytes(Cell(v));
                    bytes = raw.Length >= f.Len ? raw[..f.Len] : raw.Concat(Enumerable.Repeat((byte)0x20, f.Len - raw.Length)).ToArray();
                }
                w.Write(bytes);
            }
        }
        w.Write((byte)0x1A);
        return ms.ToArray();
    }
}
