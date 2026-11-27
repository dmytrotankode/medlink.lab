// Злиття PDF і підрахунок сторінок: пакетний друк бланків одним файлом, акт передачі (кількість аркушів).
using System.Text;
using QuestPDF.Fluent;

namespace MedLink.LIS.Api.Services;

/// <summary>Злиття PDF (QuestPDF DocumentOperation на основі qpdf): титульний аркуш + бланки пакетного друку.</summary>
public static class PdfMerge
{
    private static readonly Lazy<bool> Available = new(() =>
    {
        try
        {
            byte[] One() => Document.Create(c => c.Page(p => p.Content().Text("x"))).GeneratePdf();
            return Merge(new[] { One(), One() }).Length > 0;
        }
        catch (Exception) { return false; }
    });

    /// <summary>Чи працює злиття на цьому вузлі (потрібні нативні qpdf і libjpeg-turbo8; без них пакетний друк у PDF недоступний).</summary>
    public static bool IsAvailable => Available.Value;

    public static byte[] Merge(IEnumerable<byte[]> parts)
    {
        var list = parts.ToList();
        if (list.Count == 1) return list[0];
        var dir = Path.Combine(Path.GetTempPath(), "medlink-pdf-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var files = new List<string>();
            for (var i = 0; i < list.Count; i++)
            {
                var f = Path.Combine(dir, $"{i:D4}.pdf");
                File.WriteAllBytes(f, list[i]);
                files.Add(f);
            }
            var op = DocumentOperation.LoadFile(files[0]);
            foreach (var f in files.Skip(1)) op = op.MergeFile(f);
            var output = Path.Combine(dir, "out.pdf");
            op.Save(output);
            return File.ReadAllBytes(output);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>Кількість сторінок PDF (для акта передачі — «кількість аркушів»): підрахунок об'єктів /Type /Page.</summary>
    public static int CountPages(byte[] pdf)
    {
        var text = Encoding.Latin1.GetString(pdf);
        var count = System.Text.RegularExpressions.Regex.Matches(text, @"/Type\s*/Page(?![s\w])").Count;
        return Math.Max(1, count);
    }
}
