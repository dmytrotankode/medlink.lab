using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace MedLink.LIS.Tests.Localization;

public class ResourceCatalogTests
{
    private static readonly Regex KeyPattern = new("^[A-Za-z0-9]+(\\.[A-Za-z0-9]+)+$", RegexOptions.Compiled);
    private static readonly Regex ResxCall = new("ApiText\\.(?:Text|Format)\\(\\s*\"([A-Za-z0-9.]+)\"", RegexOptions.Compiled);
    private static readonly Regex LocalizerCall = new("localizer\\[\\s*\"([A-Za-z0-9.]+)\"\\s*\\]", RegexOptions.Compiled);
    private static readonly Regex SpaCall = new("(?<![\\w$])\\$?t\\(\\s*'([A-Za-z0-9.]+)'(\\s*,\\s*\\{)?", RegexOptions.Compiled);

    private static string Root() =>
        typeof(ResourceCatalogTests).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .Cast<System.Reflection.AssemblyMetadataAttribute>().First(a => a.Key == "LabRoot").Value!;

    private static string ResxPath() => Path.Combine(Root(), "src", "MedLink.LIS.Api", "Localization", "ApiText.resx");

    private static string SpaCatalogPath() => Path.Combine(Root(), "src", "MedLink.LIS.Web", "src", "i18n", "locales", "uk.json");

    private static List<(string Key, string Value)> ResxEntries() =>
        XDocument.Load(ResxPath()).Root!.Elements("data")
            .Select(e => (e.Attribute("name")!.Value, e.Element("value")?.Value ?? ""))
            .ToList();

    private static JsonObject SpaEntries() => JsonNode.Parse(File.ReadAllText(SpaCatalogPath()))!.AsObject();

    private static IEnumerable<(string Path, string Text)> Sources()
    {
        var src = Path.Combine(Root(), "src");
        foreach (var path in Directory.EnumerateFiles(src, "*.*", SearchOption.AllDirectories))
        {
            var extension = Path.GetExtension(path);
            if (extension != ".cs" && extension != ".vue" && extension != ".js") continue;
            if (path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)) continue;
            if (path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)) continue;
            if (path.Contains($"{Path.DirectorySeparatorChar}node_modules{Path.DirectorySeparatorChar}", StringComparison.Ordinal)) continue;
            yield return (path, File.ReadAllText(path));
        }
    }

    private static string PlaceholderSummary(string text)
    {
        var names = new SortedSet<string>(StringComparer.Ordinal);
        foreach (Match match in Regex.Matches(text, "\\{(\\w+)\\}")) names.Add(match.Groups[1].Value);
        return string.Join(",", names);
    }

    [Fact]
    public void Resx_keys_follow_the_convention_and_are_unique()
    {
        var entries = ResxEntries();
        var bad = entries.Where(e => !KeyPattern.IsMatch(e.Key)).Select(e => e.Key).ToList();
        var duplicate = entries.GroupBy(e => e.Key, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        Assert.True(bad.Count == 0, "Ключі поза конвенцією:\n" + string.Join("\n", bad));
        Assert.True(duplicate.Count == 0, "Дубльовані ключі:\n" + string.Join("\n", duplicate));
    }

    [Fact]
    public void Resx_values_are_not_empty()
    {
        var empty = ResxEntries().Where(e => string.IsNullOrWhiteSpace(e.Value)).Select(e => e.Key).ToList();
        Assert.True(empty.Count == 0, "Порожні значення:\n" + string.Join("\n", empty));
    }

    [Fact]
    public void Resx_keys_have_a_call_site_and_every_call_site_has_a_key()
    {
        var entries = ResxEntries();
        var keys = entries.ToDictionary(e => e.Key, e => e.Value, StringComparer.Ordinal);
        var used = new HashSet<string>(StringComparer.Ordinal);
        var missing = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var (path, text) in Sources())
        {
            foreach (Match match in ResxCall.Matches(text))
            {
                var key = match.Groups[1].Value;
                used.Add(key);
                if (!keys.ContainsKey(key)) missing.Add($"{Path.GetFileName(path)}: {key}");
            }
            foreach (Match match in LocalizerCall.Matches(text))
            {
                var key = match.Groups[1].Value;
                used.Add(key);
                if (!keys.ContainsKey(key)) missing.Add($"{Path.GetFileName(path)}: {key}");
            }
        }

        var sources = Sources().Select(s => s.Text).ToList();
        foreach (var (key, accessor, _) in FacadeAccessors())
            if (sources.Any(text => text.Contains(accessor, StringComparison.Ordinal))) used.Add(key);

        var orphans = keys.Keys.Where(key => !used.Contains(key)).OrderBy(key => key, StringComparer.Ordinal).ToList();
        var all = string.Join("\n", keys.Keys.OrderBy(key => key, StringComparer.Ordinal));

        Assert.True(missing.Count == 0, "Ключа немає в ApiText.resx:\n" + string.Join("\n", missing) + "\n\nКаталог:\n" + all);
        Assert.True(orphans.Count == 0, "Ключ у каталозі без виклику в коді:\n" + string.Join("\n", orphans) + "\n\nКаталог:\n" + all);
    }

    private static IEnumerable<(string Key, string Accessor, bool Formatted)> FacadeAccessors()
    {
        var facade = File.ReadAllText(Path.Combine(Root(), "src", "MedLink.LIS.Api", "Localization", "ApiText.cs"));
        string? group = null;
        foreach (var raw in facade.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("public static class ", StringComparison.Ordinal))
            {
                group = line["public static class ".Length..].Split(' ', '{')[0];
                continue;
            }
            var property = Regex.Match(line, "^public static string (\\w+)(?:\\([^)]*\\))? => (Text|Format)\\(\"([A-Za-z0-9.]+)\"");
            if (!property.Success || group == null) continue;
            var formatted = property.Groups[2].Value == "Format";
            yield return (property.Groups[3].Value, $"ApiText.{group}.{property.Groups[1].Value}", formatted);
        }
    }

    [Fact]
    public void Keys_with_placeholders_are_used_through_format()
    {
        var entries = ResxEntries();
        var formatted = new HashSet<string>(StringComparer.Ordinal);
        var formatPattern = new Regex("ApiText\\.Format\\(\\s*\"([A-Za-z0-9.]+)\"([^)]*)\\)", RegexOptions.Compiled);

        foreach (var (path, text) in Sources())
            foreach (Match match in formatPattern.Matches(text))
            {
                formatted.Add(match.Groups[1].Value);
                var args = match.Groups[2].Value.Split(',').Length - 1;
                var expected = PlaceholderSummary(entries.FirstOrDefault(e => e.Key == match.Groups[1].Value).Value ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Length;
                Assert.True(args >= expected, $"{Path.GetFileName(path)}: Format(\"{match.Groups[1].Value}\") має {args} аргументів, текст очікує {expected}");
            }

        var wrong = new List<string>();
        foreach (var (key, accessor, formattedThroughFacade) in FacadeAccessors())
            if (formattedThroughFacade) formatted.Add(key);
        foreach (var (key, value) in entries)
        {
            var placeholders = PlaceholderSummary(value);
            // Errors.Validation.*: плейсхолдери підставляє сам атрибут DataAnnotations (ErrorMessageResourceType), не ApiText.Format
            if (key.StartsWith("Errors.Validation.", StringComparison.Ordinal)) continue;
            if (placeholders.Length > 0 && !formatted.Contains(key)) wrong.Add($"{key}: текст має {placeholders}, але виклик не через ApiText.Format");
            if (placeholders.Length == 0 && formatted.Contains(key)) wrong.Add($"{key}: виклик через Format, але в тексті немає плейсхолдерів");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public void Spa_catalog_has_no_duplicate_key_and_no_orphan()
    {
        var raw = File.ReadAllText(SpaCatalogPath());
        var duplicates = Regex.Matches(raw, "\"([A-Za-z0-9.]+)\"\\s*:").Select(m => m.Groups[1].Value)
            .GroupBy(key => key, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        Assert.True(duplicates.Count == 0, "Дубльовані ключі в uk.json:\n" + string.Join("\n", duplicates));

        var catalog = SpaEntries();
        var used = new HashSet<string>(StringComparer.Ordinal);
        var missing = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (path, text) in Sources())
            foreach (Match match in SpaCall.Matches(text))
            {
                var key = match.Groups[1].Value;
                used.Add(key);
                if (!catalog.ContainsKey(key)) missing.Add($"{Path.GetFileName(path)}: {key}");
            }

        var orphans = catalog.Select(kv => kv.Key).Where(key => !used.Contains(key)).OrderBy(key => key, StringComparer.Ordinal).ToList();
        Assert.True(missing.Count == 0, "Ключа немає в uk.json:\n" + string.Join("\n", missing));
        Assert.True(orphans.Count == 0, "Ключ у uk.json без виклику в коді:\n" + string.Join("\n", orphans));
    }

    [Fact]
    public void Spa_placeholder_keys_are_called_with_parameters()
    {
        var catalog = SpaEntries();
        var withParams = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (_, text) in Sources())
            foreach (Match match in SpaCall.Matches(text))
                if (match.Groups[2].Success) withParams.Add(match.Groups[1].Value);

        var wrong = new List<string>();
        foreach (var (key, value) in catalog)
        {
            var text = value?.GetValue<string>() ?? "";
            var placeholders = PlaceholderSummary(text);
            if (placeholders.Length > 0 && !withParams.Contains(key)) wrong.Add($"{key}: текст має {placeholders}, виклик без параметрів");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }
}
