// Бінарні формати Office 97–2003 (FR-TND-041, доповнення до FR-TND-008 / FR-TND-009): .xls і .doc без Інтернету й зовнішнього ПЗ.
//  .xls  — читання й запис: NPOI (HSSF, ліцензія Apache-2.0, .NET 8), без Excel.
//  .doc  — читання: власний розбір OLE2/Word Binary (FIB + таблиця фрагментів) поверх NPOI.POIFS — текст і таблиці (форматування символів не читається);
//          також приймаються файли з розширенням .doc, що насправді є RTF чи DOCX (так «.doc» часто зберігає Word і сторонні програми).
//          запис — RTF із розширенням .doc: Word відкриває його як звичайний документ (визначає формат за вмістом); справжнього бінарного
//          Word-формату (OLE2) ЛІС не створює — відповідної бібліотеки з вільною ліцензією для .NET немає.
using System.Text;
using MedLink.LIS.Api.Infrastructure;
using NPOI.HSSF.UserModel;
using NPOI.POIFS.FileSystem;
using NPOI.SS.UserModel;
using NPOI.SS.Util;

namespace MedLink.LIS.Api.Services;

public static class BinaryOffice
{
    public const int XlsMaxRows = 65536;
    public const int XlsMaxCols = 256;
    private const int XlsMaxText = 32767;
    public const string DocContentType = "application/msword";
    public const string XlsContentType = "application/vnd.ms-excel";

    private static readonly byte[] OleMagic = { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 };

    public static bool IsOle(byte[] b) => b.Length >= 8 && b.AsSpan(0, 8).SequenceEqual(OleMagic);
    public static bool IsZip(byte[] b) => b.Length > 4 && b[0] == 'P' && b[1] == 'K';
    public static bool IsRtf(byte[] b) => b.Length > 5 && Encoding.ASCII.GetString(b, 0, 5) == "{\\rtf";

    // ------------------------------------------------------------------ XLS

    /// <summary>Читання .xls: усі аркуші, значення — як показує Excel (формули — збережений результат).</summary>
    public static List<SheetModel> ReadXls(byte[] bytes)
    {
        if (!IsOle(bytes)) throw new InvalidDataException("Файл не є книгою Excel 97–2003 (XLS)");
        using var ms = new MemoryStream(bytes);
        var wb = new HSSFWorkbook(ms);
        var fmt = new DataFormatter(System.Globalization.CultureInfo.GetCultureInfo("uk-UA"));
        var res = new List<SheetModel>();
        for (var i = 0; i < wb.NumberOfSheets; i++)
        {
            var ws = wb.GetSheetAt(i);
            var rows = new List<List<string>>();
            var width = 0;
            for (var r = ws.FirstRowNum; r <= ws.LastRowNum; r++) { var row = ws.GetRow(r); if (row != null) width = Math.Max(width, row.LastCellNum); }
            for (var r = 0; r <= ws.LastRowNum; r++)
            {
                var row = ws.GetRow(r);
                var cells = new List<string>();
                for (var c = 0; c < width; c++)
                {
                    var cell = row?.GetCell(c);
                    string v;
                    try
                    {
                        if (cell == null) v = "";
                        else if (cell.CellType == CellType.Numeric && !DateUtil.IsCellDateFormatted(cell) && cell.CellStyle.DataFormat == 0)
                            v = cell.NumericCellValue.ToString("0.###############", System.Globalization.CultureInfo.GetCultureInfo("uk-UA")); // «Загальний» формат: кома як десятковий роздільник
                        else v = fmt.FormatCellValue(cell);
                    }
                    catch (Exception) { v = cell?.ToString() ?? ""; }
                    cells.Add(v);
                }
                rows.Add(cells);
            }
            while (rows.Count > 0 && rows[^1].All(string.IsNullOrEmpty)) rows.RemoveAt(rows.Count - 1);
            res.Add(new SheetModel { Name = ws.SheetName, Rows = rows });
        }
        return res;
    }

    private static void CheckXlsLimits(int rows, int cols)
    {
        if (rows > XlsMaxRows) throw new ConflictException($"Формат XLS вміщає не більше {XlsMaxRows} рядків (потрібно {rows}); оберіть XLSX");
        if (cols > XlsMaxCols) throw new ConflictException($"Формат XLS вміщає не більше {XlsMaxCols} стовпців (потрібно {cols}); оберіть XLSX");
    }

    private static string Cut(string s) => s.Length > XlsMaxText ? s[..XlsMaxText] : s;

    private static bool TryNumber(string v, out double d) =>
        double.TryParse(v.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d) && (!v.StartsWith('0') || v == "0" || v.StartsWith("0,") || v.StartsWith("0."));

    /// <summary>Запис аркушів-сіток (редактор документів) у .xls; числа зберігаються числами.</summary>
    public static byte[] WriteXls(IEnumerable<SheetModel> sheets)
    {
        var wb = new HSSFWorkbook();
        var any = false;
        foreach (var s in sheets)
        {
            any = true;
            CheckXlsLimits(s.Rows.Count, s.Rows.Count == 0 ? 0 : s.Rows.Max(r => r.Count));
            var name = WorkbookUtil.CreateSafeSheetName(string.IsNullOrWhiteSpace(s.Name) ? "Аркуш" + (wb.NumberOfSheets + 1) : s.Name);
            if (wb.GetSheet(name) != null) name = WorkbookUtil.CreateSafeSheetName((name.Length > 28 ? name[..28] : name) + "_" + (wb.NumberOfSheets + 1));
            var ws = wb.CreateSheet(name);
            for (var r = 0; r < s.Rows.Count; r++)
            {
                var row = ws.CreateRow(r);
                for (var c = 0; c < s.Rows[r].Count; c++)
                {
                    var v = s.Rows[r][c];
                    if (string.IsNullOrEmpty(v)) continue;
                    var cell = row.CreateCell(c);
                    if (TryNumber(v, out var d)) cell.SetCellValue(d); else cell.SetCellValue(Cut(v));
                }
            }
        }
        if (!any) wb.CreateSheet("Аркуш1");
        using var ms = new MemoryStream();
        wb.Write(ms, true);
        return ms.ToArray();
    }

    /// <summary>Табличний звіт (конструктор звітів, статистика, форми МОЗ) → .xls: заголовок, шапка жирним, рядки, підсумок, примітка.</summary>
    public static byte[] WriteXls(ReportTable t)
    {
        var total = t.Rows.Count + (t.TotalRow != null ? 1 : 0) + 4 + (string.IsNullOrWhiteSpace(t.Note) ? 0 : 2);
        CheckXlsLimits(total, t.Columns.Count);
        var wb = new HSSFWorkbook();
        var ws = wb.CreateSheet("Звіт");
        var bold = wb.CreateFont(); bold.IsBold = true;
        var boldStyle = wb.CreateCellStyle(); boldStyle.SetFont(bold);
        var intStyle = wb.CreateCellStyle(); intStyle.DataFormat = wb.CreateDataFormat().GetFormat("0");
        var decStyle = wb.CreateCellStyle(); decStyle.DataFormat = wb.CreateDataFormat().GetFormat("0.00");
        var dateStyle = wb.CreateCellStyle(); dateStyle.DataFormat = wb.CreateDataFormat().GetFormat("dd.mm.yyyy");
        var title = ws.CreateRow(0).CreateCell(0); title.SetCellValue(Cut(t.Title)); title.CellStyle = boldStyle;
        var head = ws.CreateRow(2);
        for (var i = 0; i < t.Columns.Count; i++) { var c = head.CreateCell(i); c.SetCellValue(Cut(t.Columns[i].Label)); c.CellStyle = boldStyle; }
        void Fill(IRow row, Dictionary<string, object?> data, bool isBold)
        {
            for (var i = 0; i < t.Columns.Count; i++)
            {
                var v = data.GetValueOrDefault(t.Columns[i].Key);
                if (v == null) continue;
                var cell = row.CreateCell(i);
                switch (v)
                {
                    case int n: cell.SetCellValue(n); cell.CellStyle = isBold ? boldStyle : intStyle; break;
                    case long l: cell.SetCellValue(l); cell.CellStyle = isBold ? boldStyle : intStyle; break;
                    case double d: cell.SetCellValue(d); cell.CellStyle = isBold ? boldStyle : decStyle; break;
                    case decimal m: cell.SetCellValue((double)m); cell.CellStyle = isBold ? boldStyle : decStyle; break;
                    case DateTime dt: cell.SetCellValue(dt); cell.CellStyle = isBold ? boldStyle : dateStyle; break;
                    default: cell.SetCellValue(Cut(v.ToString() ?? "")); if (isBold) cell.CellStyle = boldStyle; break;
                }
            }
        }
        var rowNo = 3;
        foreach (var r in t.Rows) Fill(ws.CreateRow(rowNo++), r, false);
        if (t.TotalRow != null) Fill(ws.CreateRow(rowNo++), t.TotalRow, true);
        if (!string.IsNullOrWhiteSpace(t.Note)) ws.CreateRow(rowNo + 1).CreateCell(0).SetCellValue(Cut(t.Note));
        using var ms = new MemoryStream();
        wb.Write(ms, true);
        return ms.ToArray();
    }

    // ------------------------------------------------------------------ DOC

    /// <summary>Читання «.doc»: справжній Word 97–2003 (OLE2), RTF або DOCX під розширенням .doc.</summary>
    public static DocModel ReadDoc(byte[] bytes)
    {
        if (IsRtf(bytes)) return DocumentCodecs.ReadRtf(bytes);
        if (IsZip(bytes)) return DocumentCodecs.ReadDocx(bytes);
        if (!IsOle(bytes)) throw new InvalidDataException("Файл не є документом Word 97–2003 (DOC)");
        var text = ExtractWordText(bytes);
        return ModelFromWordText(text);
    }

    /// <summary>Запис «.doc»: RTF із розширенням .doc (відкривається Word); див. обмеження у шапці файлу.</summary>
    public static byte[] WriteDoc(DocModel model) => DocumentCodecs.WriteRtf(model);

    public static byte[] WriteDoc(ReportTable t) => ReportFormats.Rtf(t);

    /// <summary>Текст основного потоку Word: FIB → CLX (таблиця фрагментів) → символи (cp1252 або UTF-16).</summary>
    internal static string ExtractWordText(byte[] bytes)
    {
        using var ms = new MemoryStream(bytes);
        var fs = new POIFSFileSystem(ms);
        var root = fs.Root;
        if (!root.HasEntry("WordDocument")) throw new InvalidDataException("У файлі немає потоку WordDocument: це не документ Word");
        byte[] ReadStream(string name)
        {
            using var s = fs.CreateDocumentInputStream(name);
            var buf = new byte[s.Length]; s.Read(buf, 0, buf.Length); return buf;
        }
        var wd = ReadStream("WordDocument");
        if (wd.Length < 0x01AA || BitConverter.ToUInt16(wd, 0) != 0xA5EC) throw new InvalidDataException("Невідома версія Word-файлу");
        var flags = BitConverter.ToUInt16(wd, 0x0A);
        if ((flags & 0x0100) != 0) throw new InvalidDataException("Документ зашифровано паролем");
        var tableName = (flags & 0x0200) != 0 ? "1Table" : "0Table";
        if (!root.HasEntry(tableName)) throw new InvalidDataException("У файлі немає таблиці форматування Word");
        var tbl = ReadStream(tableName);
        // FIB: ccpText, ccpFtn… (кількість символів основного тексту) і fcClx/lcbClx
        var fibBase = 32; // після FibBase (32 байти): csw, FibRgW…, cslw, FibRgLw
        var csw = BitConverter.ToUInt16(wd, fibBase);
        var posLw = fibBase + 2 + csw * 2;
        var cslw = BitConverter.ToUInt16(wd, posLw);
        var rgLw = posLw + 2;
        var ccpText = BitConverter.ToInt32(wd, rgLw + 3 * 4); // FibRgLw97.ccpText
        var posFc = rgLw + cslw * 4;
        var cbRgFcLcb = BitConverter.ToUInt16(wd, posFc);
        var fcLcb = posFc + 2;
        if (cbRgFcLcb < 34) throw new InvalidDataException("Занадто стара версія формату Word");
        var fcClx = BitConverter.ToInt32(wd, fcLcb + 33 * 8);
        var lcbClx = BitConverter.ToInt32(wd, fcLcb + 33 * 8 + 4);
        if (lcbClx <= 0 || fcClx < 0 || fcClx + lcbClx > tbl.Length) throw new InvalidDataException("Пошкоджена таблиця фрагментів тексту");
        var p = fcClx;
        var end = fcClx + lcbClx;
        while (p < end && tbl[p] == 1) p += 3 + BitConverter.ToUInt16(tbl, p + 1); // Prc: пропускаємо властивості
        if (p >= end || tbl[p] != 2) throw new InvalidDataException("Не знайдено таблицю фрагментів (PlcPcd)");
        var lcb = BitConverter.ToInt32(tbl, p + 1);
        var plc = p + 5;
        var n = (lcb - 4) / 12; // n+1 CP по 4 байти і n PCD по 8 байт: 4(n+1)+8n = lcb
        if (n <= 0) return "";
        var sb = new StringBuilder();
        var cp1252 = CodePagesEncodingProvider.Instance.GetEncoding(1252) ?? Encoding.Latin1;
        for (var i = 0; i < n; i++)
        {
            var cpStart = BitConverter.ToInt32(tbl, plc + i * 4);
            var cpEnd = BitConverter.ToInt32(tbl, plc + (i + 1) * 4);
            if (cpStart >= ccpText) break;
            cpEnd = Math.Min(cpEnd, ccpText);
            var pcd = plc + (n + 1) * 4 + i * 8;
            var fcRaw = BitConverter.ToUInt32(tbl, pcd + 2);
            var compressed = (fcRaw & 0x40000000) != 0;
            var fc = (int)(fcRaw & 0x3FFFFFFF);
            var count = cpEnd - cpStart;
            if (compressed)
            {
                var off = fc / 2;
                if (off < 0 || off + count > wd.Length) break;
                sb.Append(cp1252.GetString(wd, off, count));
            }
            else
            {
                if (fc < 0 || fc + count * 2 > wd.Length) break;
                sb.Append(Encoding.Unicode.GetString(wd, fc, count * 2));
            }
        }
        return sb.ToString();
    }

    /// <summary>Текст Word → блоки: абзаци (\r), клітинки таблиць (\a = 0x07; порожня «клітинка» після рядка — кінець рядка таблиці).</summary>
    internal static DocModel ModelFromWordText(string text)
    {
        var model = new DocModel();
        DocBlock? table = null; List<string>? row = null;
        var cell = new StringBuilder();
        void CloseTable() { if (table != null) { if (row is { Count: > 0 }) table.Rows.Add(row); model.Blocks.Add(table); table = null; row = null; } }
        void AddPara(string s)
        {
            s = Clean(s);
            var b = new DocBlock { Kind = "p" };
            if (s.Length > 0) b.Runs.Add(new DocRun { Text = s });
            model.Blocks.Add(b);
        }
        // розбір по символах: \r — кінець абзацу; \a — кінець клітинки/рядка
        var para = new StringBuilder();
        var prevCellEnd = false;
        foreach (var ch in text)
        {
            if (ch == '\a')
            {
                if (prevCellEnd && para.Length == 0 && cell.Length == 0 && table != null && row != null)
                {
                    // маркер одразу після кінця клітинки — кінець рядка таблиці (порожня перша клітинка наступного рядка від нього не відрізняється — обмеження)
                    table.Rows.Add(row); row = null; prevCellEnd = false;
                    continue;
                }
                prevCellEnd = true;
                table ??= new DocBlock { Kind = "table" };
                row ??= new List<string>();
                row.Add(Clean(cell.Append(para).ToString()));
                cell.Clear(); para.Clear();
                continue;
            }
            prevCellEnd = false;
            if (ch == '\r')
            {
                if (table != null && row != null) { cell.Append(para).Append('\n'); para.Clear(); continue; } // абзац усередині клітинки
                CloseTable();
                AddPara(para.ToString()); para.Clear();
                continue;
            }
            para.Append(ch);
        }
        CloseTable();
        if (para.Length > 0) AddPara(para.ToString());
        while (model.Blocks.Count > 0 && model.Blocks[^1].Kind == "p" && model.Blocks[^1].Runs.Count == 0) model.Blocks.RemoveAt(model.Blocks.Count - 1);
        return model;
    }

    private static string Clean(string s)
    {
        var sb = new StringBuilder();
        foreach (var c in s)
        {
            if (c == '\u000B') sb.Append('\n');
            else if (c == '\u001E' || c == '\u001F') sb.Append('-');
            else if (c == '\u0013' || c == '\u0014' || c == '\u0015' || c == '\u0001' || c == '\u0008' || c == '\f') continue; // поля, зображення, розриви
            else if (c < 0x20 && c != '\n' && c != '\t') continue;
            else sb.Append(c);
        }
        return sb.ToString().Trim('\n', ' ');
    }
}
