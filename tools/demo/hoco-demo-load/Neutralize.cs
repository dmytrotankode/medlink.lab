using System.Text.Json;
using MedLink.LIS.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace HocoDemoLoad;

public static class Neutralize
{
    private static string Kind(string n)
    {
        var s = n.ToLowerInvariant();
        if (s.Contains("coag") || s.Contains("cx6010") || s.Contains("сх6010") || s.Contains("коагул")) return "Коагулометр";
        if (s.Contains("xl1000") || s.Contains("eu 5600") || s.Contains("eu-5600") || s.Contains("urisys") || s.Contains("сеч")) return "Аналізатор сечі";
        if (s.Contains("cl-900") || s.Contains("cl900") || s.Contains("immuno") || s.Contains("імун")) return "Імунохімічний аналізатор";
        if (s.Contains("bs") || s.Contains("respons") || s.Contains("ise") || s.Contains("easystat") || s.Contains("біохім")) return "Біохімічний аналізатор";
        if (s.Contains("bc") || s.Contains("convergys") || s.Contains("x5") || s.Contains("ms-380") || s.Contains("гемат") || s.Contains("hydrasys")) return "Гематологічний аналізатор";
        return "Лабораторний аналізатор";
    }

    public static async Task<int> RunAsync(LisDbContext db, string file, TextWriter output)
    {
        var all = await db.Analyzers.OrderBy(a => a.Code).ToListAsync();
        var targets = all.Where(a => !a.Code.StartsWith("HOCO_SC_", StringComparison.OrdinalIgnoreCase) && !a.Code.Equals("MANUAL", StringComparison.OrdinalIgnoreCase)).ToList();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        if (!File.Exists(file)) File.WriteAllText(file, JsonSerializer.Serialize(targets.Select(a => new { a.Id, a.Name }), new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        var counters = new Dictionary<string, int>();
        foreach (var a in targets)
        {
            var k = Kind(a.Name + " " + a.Code); counters[k] = counters.GetValueOrDefault(k, 1) + 1;
            a.Name = $"{k} {counters[k]}";
        }
        db.ChangeTracker.DetectChanges();
        await db.SaveChangesAsync();
        output.WriteLine($"Перейменовано приладів: {targets.Count}; старі назви — {file}");
        return 0;
    }

    public static async Task<int> RestoreAsync(LisDbContext db, string file, TextWriter output)
    {
        var old = JsonSerializer.Deserialize<List<Row>>(File.ReadAllText(file)) ?? new();
        var map = old.ToDictionary(r => r.Id, r => r.Name);
        var n = 0;
        foreach (var a in await db.Analyzers.Where(a => map.Keys.Contains(a.Id)).ToListAsync()) { a.Name = map[a.Id]; n++; }
        db.ChangeTracker.DetectChanges();
        await db.SaveChangesAsync();
        output.WriteLine($"Повернуто назв приладів: {n}");
        return 0;
    }

    private sealed record Row(string Id, string Name);
}
