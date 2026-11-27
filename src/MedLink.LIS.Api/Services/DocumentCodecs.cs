// Кодеки редактора документів (FR-TND-009): DOCX / RTF ⇄ проста модель блоків ⇄ HTML (для редагування в браузері), XLSX ⇄ аркуші-сітки.
// Підтримується типовий для бланків і СОП підмножина: абзаци, заголовки 1–3, списки, жирний / курсив / підкреслений, таблиці (текст у клітинках).
// Зображення, колонтитули, зміст і складне форматування Word при збереженні з редактора не зберігаються — оригінал лишається в попередній версії.
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace MedLink.LIS.Api.Services;

public sealed class DocRun
{
    public string Text { get; set; } = "";
    public bool Bold { get; set; }
    public bool Italic { get; set; }
    public bool Underline { get; set; }
}

public sealed class DocBlock
{
    /// <summary>p | h1 | h2 | h3 | li | table</summary>
    public string Kind { get; set; } = "p";
    public List<DocRun> Runs { get; set; } = new();
    public List<List<string>> Rows { get; set; } = new();
}

public sealed class DocModel
{
    public List<DocBlock> Blocks { get; set; } = new();
    public string PlainText() => string.Join("\n", Blocks.Select(b => b.Kind == "table" ? string.Join(" | ", b.Rows.SelectMany(r => r)) : string.Concat(b.Runs.Select(r => r.Text))));
}

public sealed class SheetModel
{
    public string Name { get; set; } = "Аркуш1";
    public List<List<string>> Rows { get; set; } = new();
}

public static class DocumentCodecs
{
    // ------------------------------------------------------------------ DOCX

    public static DocModel ReadDocx(byte[] bytes)
    {
        using var ms = new MemoryStream(bytes);
        using var doc = WordprocessingDocument.Open(ms, false);
        var model = new DocModel();
        var body = doc.MainDocumentPart?.Document?.Body ?? throw new InvalidDataException("Файл не є документом Word (DOCX)");
        foreach (var el in body.ChildElements)
        {
            if (el is W.Paragraph p) model.Blocks.Add(ParagraphBlock(p));
            else if (el is W.Table t)
                model.Blocks.Add(new DocBlock { Kind = "table", Rows = t.Elements<W.TableRow>().Select(r => r.Elements<W.TableCell>().Select(c => string.Join("\n", c.Elements<W.Paragraph>().Select(pp => pp.InnerText))).ToList()).ToList() });
        }
        return model;
    }

    private static DocBlock ParagraphBlock(W.Paragraph p)
    {
        var style = p.ParagraphProperties?.ParagraphStyleId?.Val?.Value ?? "";
        var kind = style.StartsWith("Heading1", StringComparison.OrdinalIgnoreCase) || style.Equals("Title", StringComparison.OrdinalIgnoreCase) ? "h1"
            : style.StartsWith("Heading2", StringComparison.OrdinalIgnoreCase) ? "h2" : style.StartsWith("Heading3", StringComparison.OrdinalIgnoreCase) ? "h3"
            : p.ParagraphProperties?.NumberingProperties != null || style.StartsWith("ListParagraph", StringComparison.OrdinalIgnoreCase) ? "li" : "p";
        var b = new DocBlock { Kind = kind };
        foreach (var r in p.Descendants<W.Run>())
        {
            var text = string.Concat(r.Elements<W.Text>().Select(t => t.Text)) + (r.Elements<W.Break>().Any() ? "\n" : "");
            if (text.Length == 0) continue;
            var rp = r.RunProperties;
            b.Runs.Add(new DocRun { Text = text, Bold = rp?.Bold != null && rp.Bold.Val?.Value != false, Italic = rp?.Italic != null && rp.Italic.Val?.Value != false, Underline = rp?.Underline != null && rp.Underline.Val?.Value != W.UnderlineValues.None });
        }
        return b;
    }

    public static byte[] WriteDocx(DocModel model)
    {
        using var ms = new MemoryStream();
        using (var doc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document))
        {
            var main = doc.AddMainDocumentPart();
            main.Document = new W.Document(new W.Body());
            var body = main.Document.Body!;
            foreach (var b in model.Blocks)
            {
                if (b.Kind == "table")
                {
                    var table = new W.Table(new W.TableProperties(new W.TableBorders(
                        new W.TopBorder { Val = W.BorderValues.Single, Size = 4 }, new W.BottomBorder { Val = W.BorderValues.Single, Size = 4 },
                        new W.LeftBorder { Val = W.BorderValues.Single, Size = 4 }, new W.RightBorder { Val = W.BorderValues.Single, Size = 4 },
                        new W.InsideHorizontalBorder { Val = W.BorderValues.Single, Size = 4 }, new W.InsideVerticalBorder { Val = W.BorderValues.Single, Size = 4 })));
                    foreach (var row in b.Rows)
                    {
                        var tr = new W.TableRow();
                        foreach (var c in row) tr.Append(new W.TableCell(new W.Paragraph(new W.Run(new W.Text(c) { Space = SpaceProcessingModeValues.Preserve }))));
                        if (!tr.Elements<W.TableCell>().Any()) tr.Append(new W.TableCell(new W.Paragraph()));
                        table.Append(tr);
                    }
                    body.Append(table);
                    body.Append(new W.Paragraph());
                    continue;
                }
                var p = new W.Paragraph();
                var pp = new W.ParagraphProperties();
                switch (b.Kind)
                {
                    case "h1": pp.Append(new W.ParagraphStyleId { Val = "Heading1" }); break;
                    case "h2": pp.Append(new W.ParagraphStyleId { Val = "Heading2" }); break;
                    case "h3": pp.Append(new W.ParagraphStyleId { Val = "Heading3" }); break;
                    case "li": pp.Append(new W.ParagraphStyleId { Val = "ListParagraph" }); break;
                }
                if (pp.HasChildren) p.Append(pp);
                foreach (var r in b.Runs)
                {
                    var rp = new W.RunProperties();
                    if (b.Kind is "h1" or "h2" or "h3") rp.Append(new W.Bold());
                    else if (r.Bold) rp.Append(new W.Bold());
                    if (r.Italic) rp.Append(new W.Italic());
                    if (r.Underline) rp.Append(new W.Underline { Val = W.UnderlineValues.Single });
                    if (b.Kind == "h1") rp.Append(new W.FontSize { Val = "32" }); else if (b.Kind == "h2") rp.Append(new W.FontSize { Val = "28" }); else if (b.Kind == "h3") rp.Append(new W.FontSize { Val = "24" });
                    var run = new W.Run(rp.HasChildren ? rp : null!);
                    var parts = (b.Kind == "li" && p.Elements<W.Run>().Count() == 0 ? "• " + r.Text : r.Text).Split('\n');
                    for (var i = 0; i < parts.Length; i++) { if (i > 0) run.Append(new W.Break()); run.Append(new W.Text(parts[i]) { Space = SpaceProcessingModeValues.Preserve }); }
                    p.Append(run);
                }
                body.Append(p);
            }
            main.Document.Save();
        }
        return ms.ToArray();
    }

    // ------------------------------------------------------------------ HTML

    public static string ToHtml(DocModel model)
    {
        var sb = new StringBuilder();
        string H(string s) => WebUtility.HtmlEncode(s).Replace("\n", "<br>");
        var inList = false;
        foreach (var b in model.Blocks)
        {
            if (b.Kind != "li" && inList) { sb.Append("</ul>"); inList = false; }
            if (b.Kind == "table")
            {
                sb.Append("<table border=\"1\" style=\"border-collapse:collapse\">");
                foreach (var r in b.Rows) { sb.Append("<tr>"); foreach (var c in r) sb.Append("<td>").Append(H(c)).Append("</td>"); sb.Append("</tr>"); }
                sb.Append("</table>");
                continue;
            }
            if (b.Kind == "li" && !inList) { sb.Append("<ul>"); inList = true; }
            var tag = b.Kind switch { "h1" => "h1", "h2" => "h2", "h3" => "h3", "li" => "li", _ => "p" };
            sb.Append('<').Append(tag).Append('>');
            foreach (var r in b.Runs)
            {
                var t = H(r.Text);
                if (r.Bold) t = "<b>" + t + "</b>"; if (r.Italic) t = "<i>" + t + "</i>"; if (r.Underline) t = "<u>" + t + "</u>";
                sb.Append(t);
            }
            if (b.Runs.Count == 0 && tag == "p") sb.Append("<br>");
            sb.Append("</").Append(tag).Append('>');
        }
        if (inList) sb.Append("</ul>");
        return sb.ToString();
    }

    private static readonly Regex Token = new(@"<(/?)([a-zA-Z][a-zA-Z0-9]*)([^>]*)>|([^<]+)", RegexOptions.Compiled);

    /// <summary>Розбір HTML редактора (QEditor / contenteditable) у модель блоків.</summary>
    public static DocModel FromHtml(string html)
    {
        var model = new DocModel();
        DocBlock? cur = null;
        bool b = false, i = false, u = false;
        DocBlock? table = null; List<string>? row = null; StringBuilder? cell = null;
        void Flush() { if (cur != null && (cur.Runs.Count > 0 || cur.Kind != "p")) model.Blocks.Add(cur); cur = null; }
        DocBlock Cur(string kind = "p") => cur ??= new DocBlock { Kind = kind };
        foreach (Match m in Token.Matches(html ?? ""))
        {
            if (m.Groups[4].Success)
            {
                var text = WebUtility.HtmlDecode(m.Groups[4].Value).Replace("\r", "").Replace('\u00a0', ' ');
                if (cell != null) { cell.Append(text.Replace("\n", " ")); continue; }
                if (string.IsNullOrWhiteSpace(text) && cur == null) continue;
                Cur().Runs.Add(new DocRun { Text = text.Replace("\n", " "), Bold = b, Italic = i, Underline = u });
                continue;
            }
            var close = m.Groups[1].Value == "/"; var tag = m.Groups[2].Value.ToLowerInvariant();
            switch (tag)
            {
                case "b" or "strong": b = !close; break;
                case "i" or "em": i = !close; break;
                case "u": u = !close; break;
                case "br": if (cell != null) cell.Append('\n'); else Cur().Runs.Add(new DocRun { Text = "\n", Bold = b, Italic = i, Underline = u }); break;
                case "p" or "div" or "h1" or "h2" or "h3" or "li":
                    if (cell != null) { if (close) cell.Append('\n'); break; }
                    if (close) Flush(); else { Flush(); cur = new DocBlock { Kind = tag is "div" ? "p" : tag }; }
                    break;
                case "ul" or "ol": Flush(); break;
                case "table": if (!close) { Flush(); table = new DocBlock { Kind = "table" }; } else if (table != null) { model.Blocks.Add(table); table = null; } break;
                case "tr": if (!close) row = new List<string>(); else if (row != null && table != null) { table.Rows.Add(row); row = null; } break;
                case "td" or "th": if (!close) cell = new StringBuilder(); else if (cell != null && row != null) { row.Add(cell.ToString().Trim('\n', ' ')); cell = null; } break;
            }
        }
        Flush();
        return model;
    }

    // ------------------------------------------------------------------ RTF

    public static DocModel ReadRtf(byte[] bytes)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var s = Encoding.GetEncoding(1251).GetString(bytes);
        if (!s.TrimStart().StartsWith("{\\rtf")) throw new InvalidDataException("Файл не є RTF");
        var model = new DocModel(); var cur = new DocBlock(); var text = new StringBuilder();
        bool bold = false, ital = false, und = false, skip = false; var depth = 0; var skipDepth = 0;
        void Run() { if (text.Length > 0) { cur.Runs.Add(new DocRun { Text = text.ToString(), Bold = bold, Italic = ital, Underline = und }); text.Clear(); } }
        void Par() { Run(); if (cur.Runs.Count > 0) model.Blocks.Add(cur); cur = new DocBlock(); }
        var stack = new Stack<(bool b, bool i, bool u)>();
        for (var k = 0; k < s.Length; k++)
        {
            var c = s[k];
            if (c == '{') { depth++; stack.Push((bold, ital, und)); if (k + 2 < s.Length && s[k + 1] == '\\' && s[k + 2] == '*') { skip = true; skipDepth = depth; } continue; }
            if (c == '}') { Run(); depth--; if (stack.Count > 0) (bold, ital, und) = stack.Pop(); if (skip && depth < skipDepth) skip = false; continue; }
            if (c == '\\')
            {
                k++; if (k >= s.Length) break;
                var n = s[k];
                if (n is '\\' or '{' or '}') { if (!skip) text.Append(n); continue; }
                if (n == '\'' && k + 2 < s.Length) { if (!skip) text.Append(Encoding.GetEncoding(1251).GetString(new[] { Convert.ToByte(s.Substring(k + 1, 2), 16) })); k += 2; continue; }
                var start = k;
                while (k < s.Length && char.IsLetter(s[k])) k++;
                var word = s[start..k];
                var numStart = k;
                if (k < s.Length && (s[k] == '-' || char.IsDigit(s[k]))) { k++; while (k < s.Length && char.IsDigit(s[k])) k++; }
                var num = s[numStart..k];
                if (k < s.Length && s[k] != ' ') k--; // пробіл після керуючого слова — роздільник
                if (skip) continue;
                switch (word)
                {
                    case "par" or "line": if (word == "par") Par(); else text.Append('\n'); break;
                    case "b": Run(); bold = num != "0"; break;
                    case "i": Run(); ital = num != "0"; break;
                    case "ul": Run(); und = num != "0"; break;
                    case "ulnone": Run(); und = false; break;
                    case "u": if (int.TryParse(num, out var cp)) { text.Append((char)(short)cp); if (k + 1 < s.Length && s[k + 1] == '?') k++; } break;
                    case "tab": text.Append('\t'); break;
                    case "fonttbl" or "colortbl" or "stylesheet" or "info": skip = true; skipDepth = depth; break;
                }
                continue;
            }
            if (c is '\r' or '\n') continue;
            if (!skip) text.Append(c);
        }
        Par();
        return model;
    }

    public static byte[] WriteRtf(DocModel model)
    {
        var sb = new StringBuilder("{\\rtf1\\ansi\\ansicpg1251\\deff0{\\fonttbl{\\f0\\fswiss Arial;}}\\f0\\fs22\n");
        static string Esc(string s) { var o = new StringBuilder(); foreach (var ch in s) { if (ch is '\\' or '{' or '}') o.Append('\\').Append(ch); else if (ch == '\n') o.Append("\\line "); else if (ch < 128) o.Append(ch); else o.Append("\\u").Append((short)ch).Append('?'); } return o.ToString(); }
        foreach (var bl in model.Blocks)
        {
            if (bl.Kind == "table")
            {
                foreach (var row in bl.Rows)
                {
                    var n = Math.Max(1, row.Count);
                    sb.Append("\\trowd\\trgaph60");
                    for (var c = 1; c <= n; c++) sb.Append("\\clbrdrt\\brdrs\\clbrdrl\\brdrs\\clbrdrb\\brdrs\\clbrdrr\\brdrs\\cellx").Append(9000 / n * c);
                    foreach (var cell in row) sb.Append("\\intbl ").Append(Esc(cell)).Append("\\cell");
                    sb.Append("\\row\n");
                }
                sb.Append("\\pard\\par\n");
                continue;
            }
            var size = bl.Kind switch { "h1" => "\\fs36\\b ", "h2" => "\\fs30\\b ", "h3" => "\\fs26\\b ", _ => "" };
            sb.Append('{').Append(size);
            if (bl.Kind == "li") sb.Append("\\bullet  ");
            foreach (var r in bl.Runs)
                sb.Append('{').Append(r.Bold ? "\\b " : "").Append(r.Italic ? "\\i " : "").Append(r.Underline ? "\\ul " : "").Append(Esc(r.Text)).Append('}');
            sb.Append("}\\par\n");
        }
        return Encoding.ASCII.GetBytes(sb.Append('}').ToString());
    }

    // ------------------------------------------------------------------ XLSX

    public static List<SheetModel> ReadXlsx(byte[] bytes)
    {
        using var ms = new MemoryStream(bytes);
        using var wb = new XLWorkbook(ms);
        return wb.Worksheets.Select(ws =>
        {
            var used = ws.RangeUsed();
            var rows = new List<List<string>>();
            if (used != null)
                for (var r = 1; r <= used.LastRow().RowNumber(); r++)
                    rows.Add(Enumerable.Range(1, used.LastColumn().ColumnNumber()).Select(c => ws.Cell(r, c).GetFormattedString()).ToList());
            return new SheetModel { Name = ws.Name, Rows = rows };
        }).ToList();
    }

    public static byte[] WriteXlsx(IEnumerable<SheetModel> sheets)
    {
        using var wb = new XLWorkbook();
        var any = false;
        foreach (var s in sheets)
        {
            any = true;
            var ws = wb.AddWorksheet(string.IsNullOrWhiteSpace(s.Name) ? "Аркуш" + wb.Worksheets.Count : s.Name.Length > 31 ? s.Name[..31] : s.Name);
            for (var r = 0; r < s.Rows.Count; r++)
                for (var c = 0; c < s.Rows[r].Count; c++)
                {
                    var v = s.Rows[r][c];
                    if (string.IsNullOrEmpty(v)) continue;
                    if (double.TryParse(v.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) && !v.StartsWith('0') || v == "0") ws.Cell(r + 1, c + 1).Value = d;
                    else ws.Cell(r + 1, c + 1).Value = v;
                }
        }
        if (!any) wb.AddWorksheet("Аркуш1");
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}
