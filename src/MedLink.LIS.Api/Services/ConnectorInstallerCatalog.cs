// Каталог програм для підключення приладів (інсталятори коннектора). Каталог Lab:InstallerDir:
//   <dir>/catalog.json — масив ConnectorInstallerDto (id, platform, kind, version, fileName, sha256, notes, publishedAt)
//   <dir>/<fileName>   — файл інсталятора
// Розмір береться з файлу; SHA-256 з каталогу, а за його відсутності обчислюється й кешується в пам'яті.
using System.Collections.Concurrent;
using System.Text.Json;
using MedLink.LIS.Core.Contracts;

namespace MedLink.LIS.Api.Services;

public static class ConnectorInstallerCatalog
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly ConcurrentDictionary<string, string> HashCache = new();

    public static string? Dir(IConfiguration config) => config["Lab:InstallerDir"] is { Length: > 0 } d ? d : null;

    public static List<ConnectorInstallerDto> List(IConfiguration config)
    {
        var dir = Dir(config);
        var res = new List<ConnectorInstallerDto>();
        var file = dir == null ? null : Path.Combine(dir, "catalog.json");
        if (dir == null || file == null || !File.Exists(file)) return res;
        List<ConnectorInstallerDto>? items;
        try { items = JsonSerializer.Deserialize<List<ConnectorInstallerDto>>(File.ReadAllText(file), Json); }
        catch (JsonException) { return res; }
        foreach (var m in items ?? new())
        {
            if (string.IsNullOrWhiteSpace(m.Id) || string.IsNullOrWhiteSpace(m.FileName)) continue;
            var path = Resolve(dir, m.FileName);
            if (path == null) continue;
            var fi = new FileInfo(path);
            m.SizeBytes = fi.Length;
            if (string.IsNullOrWhiteSpace(m.Sha256))
                m.Sha256 = HashCache.GetOrAdd($"{path}|{fi.Length}|{fi.LastWriteTimeUtc.Ticks}", _ => Hash(path));
            m.Platform = string.Equals(m.Platform, "Linux", StringComparison.OrdinalIgnoreCase) ? "Linux" : "Windows";
            res.Add(m);
        }
        return res.OrderBy(m => m.Platform).ThenByDescending(m => { ConnectorUpdateChannel.TryParse(m.Version, out var v); return v; }).ToList();
    }

    /// <summary>Повний шлях до файлу за id запису каталогу; null — немає.</summary>
    public static string? FilePath(IConfiguration config, string id, out ConnectorInstallerDto? item)
    {
        item = List(config).FirstOrDefault(m => m.Id == id);
        var dir = Dir(config);
        return item == null || dir == null ? null : Resolve(dir, item.FileName);
    }

    private static string? Resolve(string dir, string fileName)
    {
        if (fileName != Path.GetFileName(fileName)) return null;
        var p = Path.Combine(dir, fileName);
        return File.Exists(p) ? p : null;
    }

    private static string Hash(string path)
    {
        using var s = File.OpenRead(path);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(s)).ToLowerInvariant();
    }
}
