using System.Text.Json;

namespace MedLink.Guide;

public sealed class PresentationItem
{
    public string Code { get; set; } = "";
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public string File { get; set; } = "";
    public string? Poster { get; set; }
    public string? Subtitles { get; set; }
    public int DurationSec { get; set; }
    public int SortOrder { get; set; }
}

public sealed class PresentationManifest
{
    public List<PresentationItem> Items { get; set; } = new();
}

public sealed class PresentationDto
{
    public string Code { get; set; } = "";
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public int DurationSec { get; set; }
    public int SortOrder { get; set; }
    public bool Available { get; set; }
    public string VideoUrl { get; set; } = "";
    public string? PosterUrl { get; set; }
    public string? SubtitlesUrl { get; set; }
}

public sealed class PresentationCatalog
{
    public const string ManifestName = "presentations.json";
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    public string Directory { get; }
    public PresentationCatalog(string directory) => Directory = directory;

    public PresentationManifest LoadManifest()
    {
        var path = Path.Combine(Directory, ManifestName);
        if (!System.IO.File.Exists(path)) return new PresentationManifest();
        return JsonSerializer.Deserialize<PresentationManifest>(System.IO.File.ReadAllText(path), Json) ?? new PresentationManifest();
    }

    public static bool IsSafeName(string? name, params string[] extensions) =>
        !string.IsNullOrWhiteSpace(name) && name == Path.GetFileName(name) && !name.Contains("..") &&
        extensions.Any(e => name.EndsWith(e, StringComparison.OrdinalIgnoreCase));

    public List<PresentationDto> List(string routePrefix)
    {
        var prefix = routePrefix.TrimEnd('/') + "/presentations/";
        return LoadManifest().Items
            .Where(i => !string.IsNullOrWhiteSpace(i.Code))
            .OrderBy(i => i.SortOrder).ThenBy(i => i.Title, StringComparer.CurrentCulture)
            .Select(i => new PresentationDto
            {
                Code = i.Code, Title = i.Title, Description = i.Description, DurationSec = i.DurationSec, SortOrder = i.SortOrder,
                Available = Resolve(i.Code, "video") != null,
                VideoUrl = prefix + Uri.EscapeDataString(i.Code) + "/video",
                PosterUrl = Resolve(i.Code, "poster") != null ? prefix + Uri.EscapeDataString(i.Code) + "/poster" : null,
                SubtitlesUrl = Resolve(i.Code, "subtitles") != null ? prefix + Uri.EscapeDataString(i.Code) + "/subtitles" : null
            }).ToList();
    }

    public (string Path, string Mime)? Resolve(string code, string kind)
    {
        var item = LoadManifest().Items.FirstOrDefault(i => string.Equals(i.Code, code, StringComparison.OrdinalIgnoreCase));
        if (item == null) return null;
        var (name, mime, exts) = kind switch
        {
            "video" => (item.File, "video/mp4", new[] { ".mp4" }),
            "poster" => (item.Poster, "image/jpeg", new[] { ".jpg", ".jpeg" }),
            "subtitles" => (item.Subtitles, "text/vtt; charset=utf-8", new[] { ".vtt" }),
            _ => (null, "", Array.Empty<string>())
        };
        if (!IsSafeName(name, exts)) return null;
        var full = Path.Combine(Directory, name!);
        return System.IO.File.Exists(full) ? (full, mime) : null;
    }
}
