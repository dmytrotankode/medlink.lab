using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace MedLink.LIS.Tests.Localization;

public class SpaCatalogTests
{
    private static readonly Regex KeyPattern = new("^[A-Za-z0-9]+(\\.[A-Za-z0-9]+)+$", RegexOptions.Compiled);
    private static readonly Regex Cyrillic = new("[А-Яа-яІіЇїЄєҐґ]", RegexOptions.Compiled);
    private static readonly Regex CallPattern = new("(?<![\\w$])\\$?t\\(\\s*'([^']+)'", RegexOptions.Compiled);
    private static readonly Regex TemplateCall = new("(?<![\\w$])\\$?t\\(\\s*`", RegexOptions.Compiled);

    private static string Root() =>
        typeof(SpaCatalogTests).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .Cast<System.Reflection.AssemblyMetadataAttribute>().First(a => a.Key == "LabRoot").Value!;

    private static string Web() => Path.Combine(Root(), "src", "MedLink.LIS.Web");

    private static string I18n() => Path.Combine(Web(), "src", "i18n");

    private static JsonObject Catalog() => JsonNode.Parse(File.ReadAllText(Path.Combine(I18n(), "locales", "uk.json")))!.AsObject();

    private static IEnumerable<(string Path, string Text)> SourceFiles()
    {
        var root = Path.Combine(Web(), "src");
        foreach (var path in Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories))
        {
            if (path.Contains($"{Path.DirectorySeparatorChar}node_modules{Path.DirectorySeparatorChar}", StringComparison.Ordinal)) continue;
            var extension = Path.GetExtension(path);
            if (extension != ".vue" && extension != ".js") continue;
            yield return (path, File.ReadAllText(path));
        }
    }

    [Fact]
    public void Catalog_parses_and_every_key_follows_the_convention()
    {
        var catalog = Catalog();
        var bad = catalog.Where(kv => !KeyPattern.IsMatch(kv.Key)).Select(kv => kv.Key).ToList();
        Assert.True(bad.Count == 0, "Ключі поза конвенцією:\n" + string.Join("\n", bad));
        Assert.True(catalog.Count > 0, "uk.json порожній");
    }

    [Fact]
    public void Every_value_is_non_empty_ukrainian_text()
    {
        var bad = new List<string>();
        foreach (var (key, value) in Catalog())
        {
            var text = value?.GetValue<string>() ?? "";
            if (string.IsNullOrWhiteSpace(text)) bad.Add($"{key}: порожнє значення");
            else if (!Cyrillic.IsMatch(text) && !text.Contains('{', StringComparison.Ordinal)) bad.Add($"{key}: немає українського тексту");
        }
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }

    [Fact]
    public void Quasar_config_registers_the_i18n_boot_file()
    {
        var conf = File.ReadAllText(Path.Combine(Web(), "quasar.conf.js"));
        Assert.Contains("'i18n'", conf, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(Web(), "src", "boot", "i18n.js")), "Немає boot/i18n.js");
    }

    [Fact]
    public void Boot_file_exposes_t_as_dollar_t_and_the_module_is_ours()
    {
        var boot = File.ReadAllText(Path.Combine(Web(), "src", "boot", "i18n.js"));
        Assert.Contains("Vue.prototype.$t = t", boot, StringComparison.Ordinal);
        var module = File.ReadAllText(Path.Combine(I18n(), "index.js"));
        Assert.DoesNotContain("vue-i18n", module, StringComparison.Ordinal);
        Assert.DoesNotContain("from 'vue'", module, StringComparison.Ordinal);
        Assert.Contains("export function t", module, StringComparison.Ordinal);
        Assert.Contains("export function setLocale", module, StringComparison.Ordinal);
        Assert.Contains("export function getLocale", module, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_call_site_has_a_key_and_every_key_has_a_call_site()
    {
        var catalog = Catalog();
        var keys = catalog.Select(kv => kv.Key).ToHashSet(StringComparer.Ordinal);
        var used = new HashSet<string>(StringComparer.Ordinal);
        var missing = new List<string>();
        var templated = new List<string>();

        foreach (var (path, text) in SourceFiles())
        {
            if (TemplateCall.IsMatch(text)) templated.Add(path);
            foreach (Match match in CallPattern.Matches(text))
            {
                var key = match.Groups[1].Value;
                used.Add(key);
                if (!keys.Contains(key)) missing.Add($"{Path.GetFileName(path)}: {key}");
            }
        }

        Assert.True(templated.Count == 0, "Ключ через шаблонний рядок:\n" + string.Join("\n", templated));
        Assert.True(missing.Count == 0, "Ключа немає в uk.json:\n" + string.Join("\n", missing));

        var orphans = keys.Where(key => !used.Contains(key)).OrderBy(key => key, StringComparer.Ordinal).ToList();
        Assert.True(orphans.Count == 0, "Ключ без виклику в коді:\n" + string.Join("\n", orphans));
    }

    [Fact]
    public void Migrated_shared_components_and_the_http_service_have_no_ukrainian_literals()
    {
        var files = new[]
        {
            Path.Combine(Web(), "src", "components", "common", "ApiErrorBanner.vue"),
            Path.Combine(Web(), "src", "components", "common", "EmptyState.vue"),
            Path.Combine(Web(), "src", "components", "common", "LoadingBlock.vue"),
            Path.Combine(Web(), "src", "services", "http.js")
        };

        var offenders = new List<string>();
        foreach (var path in files)
        {
            Assert.True(File.Exists(path), "Немає файлу " + path);
            var text = File.ReadAllText(path);
            var line = 1;
            foreach (var raw in text.Split('\n'))
            {
                if (Cyrillic.IsMatch(raw)) offenders.Add($"{Path.GetFileName(path)}:{line}: {raw.Trim()}");
                line++;
            }
        }

        Assert.True(offenders.Count == 0, "Український текст поза uk.json:\n" + string.Join("\n", offenders));
    }
}
