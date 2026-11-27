// FR-TND-035: канал оновлень коннектора на сервері ЛІС. Каталог Lab:ConnectorUpdateDir:
//   <dir>/<версія>/manifest.json   — ConnectorUpdateManifestDto (version, fileName, sha256, signature, …)
//   <dir>/<версія>/<fileName>      — пакет (zip зі збіркою коннектора)
// Підпис (RSA-SHA256 над «version|sha256») створює випускний інструмент (команда коннектора sign-package); перевіряє коннектор.
using System.Text.Json;
using MedLink.LIS.Core.Contracts;

namespace MedLink.LIS.Api.Services;

public static class ConnectorUpdateChannel
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string? Dir(IConfiguration config) => config["Lab:ConnectorUpdateDir"] is { Length: > 0 } d ? d : null;

    /// <summary>Усі манифести каналу, від найновішої версії.</summary>
    public static List<ConnectorUpdateManifestDto> List(IConfiguration config)
    {
        var dir = Dir(config);
        var res = new List<ConnectorUpdateManifestDto>();
        if (dir == null || !Directory.Exists(dir)) return res;
        foreach (var sub in Directory.GetDirectories(dir))
        {
            var mf = Path.Combine(sub, "manifest.json");
            if (!File.Exists(mf)) continue;
            try
            {
                var m = JsonSerializer.Deserialize<ConnectorUpdateManifestDto>(File.ReadAllText(mf), Json);
                if (m != null && TryParse(m.Version, out _) && !string.IsNullOrWhiteSpace(m.FileName) && File.Exists(Path.Combine(sub, Path.GetFileName(m.FileName)))) res.Add(m);
            }
            catch (JsonException) { /* пошкоджений маніфест ігнорується */ }
        }
        return res.OrderByDescending(m => { TryParse(m.Version, out var v); return v; }).ToList();
    }

    public static ConnectorUpdateManifestDto? Latest(IConfiguration config) => List(config).FirstOrDefault();

    /// <summary>true — у каналі є версія новіша за поточну версію коннектора.</summary>
    public static bool IsNewer(string? latest, string? current)
        => TryParse(latest, out var l) && (!TryParse(current, out var c) || l > c);

    /// <summary>Повний шлях до файлу пакета версії; null — немає.</summary>
    public static string? PackagePath(IConfiguration config, string version, string fileName)
    {
        var dir = Dir(config);
        if (dir == null || fileName != Path.GetFileName(fileName) || version != Path.GetFileName(version)) return null;
        var p = Path.Combine(dir, version, fileName);
        return File.Exists(p) ? p : null;
    }

    public static bool TryParse(string? s, out Version v)
    {
        v = new Version(0, 0);
        if (string.IsNullOrWhiteSpace(s)) return false;
        var core = new string(s.Trim().TrimStart('v', 'V').TakeWhile(ch => char.IsDigit(ch) || ch == '.').ToArray()).Trim('.');
        if (core.Length > 0 && !core.Contains('.')) core += ".0";
        return Version.TryParse(core, out v!);
    }
}
