using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Xunit.Abstractions;

namespace MedLink.LIS.Tests.Localization;

public class LocalizationGuardTests
{
    private const string RefreshCommand = "node tools/i18n/refresh-baseline.mjs --write";

    private static readonly Regex Cyrillic = new("[А-Яа-яІіЇїЄєҐґ]", RegexOptions.Compiled);

    private static readonly string[] MigratedFiles =
    {
        "src/MedLink.LIS.Api/Infrastructure/ProblemDetailsMiddleware.cs",
        "src/MedLink.LIS.Api/Infrastructure/Exceptions.cs",
        "src/MedLink.LIS.Api/Infrastructure/PortalAccessFilter.cs",
        "src/MedLink.LIS.Api/Filters/ApiAuthorizationFilter.cs",
        "src/MedLink.LIS.Api/Configuration/ApiUnauthorizedResponseWriter.cs",
        "src/MedLink.LIS.Api/Controllers/adm/GlobalAdminController.cs",
        "src/MedLink.LIS.Api/Localization/ApiText.cs",
        "src/MedLink.LIS.Api/Program.cs",
        "src/MedLink.LIS.Api/Services/Mis/ConfiguredMisDirectory.cs",
        "src/MedLink.LIS.Api/Services/Mis/EvomisMisDirectory.cs",
        "src/MedLink.LIS.Api/Services/Mis/OrganizationImportService.cs",
        "src/MedLink.LIS.Web/src/components/common/ApiErrorBanner.vue",
        "src/MedLink.LIS.Web/src/components/common/EmptyState.vue",
        "src/MedLink.LIS.Web/src/components/common/LoadingBlock.vue",
        "src/MedLink.LIS.Web/src/services/http.js"
    };

    private static readonly (string Pattern, string Sample)[] ExemptionSamples =
    {
        ("**/Migrations/**", "src/MedLink.LIS.Api/Migrations/20260101000000_initial.cs"),
        ("**/Data/Seed/**", "src/MedLink.LIS.Api/Data/Seed/SeedService.cs"),
        ("**/Data/Helpers/ApplicationOperations.cs", "src/MedLink.LIS.Api/Data/Helpers/ApplicationOperations.cs"),
        ("**/Core.Security/**", "src/MedLink.LIS.Core/Core.Security/Models/Profile.cs"),
        ("**/Resources/*.json", "src/MedLink.LIS.Core/Resources/analyzer_types.json"),
        ("**/src/statics/**", "src/MedLink.LIS.Web/src/statics/js/euSign.js"),
        ("db/**", "db/seed/reference_layers.json")
    };

    private readonly ITestOutputHelper _out;

    public LocalizationGuardTests(ITestOutputHelper output) => _out = output;

    private static string Root() =>
        typeof(LocalizationGuardTests).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
            .Cast<System.Reflection.AssemblyMetadataAttribute>().First(a => a.Key == "LabRoot").Value!;

    private static JsonObject Baseline() =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Root(), "tools", "i18n", "literals-baseline.json")))!.AsObject();

    private static JsonObject Exemptions() =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(Root(), "tools", "i18n", "exemptions.json")))!.AsObject();

    private static Regex PatternRegex(string pattern) =>
        new("^" + Regex.Escape(pattern).Replace("\\*\\*", "\u0001").Replace("\\*", "[^/]*").Replace("\u0001", ".*") + "$");

    private static bool IsExempt(string repoRelativePath) =>
        Exemptions().Any(kv => PatternRegex(kv.Key).IsMatch(repoRelativePath));

    private static IEnumerable<string> SourceFiles(string extension)
    {
        var src = Path.Combine(Root(), "src");
        foreach (var path in Directory.EnumerateFiles(src, "*" + extension, SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(Root(), path).Replace('\\', '/');
            if (rel.Contains("/obj/", StringComparison.Ordinal) || rel.Contains("/bin/", StringComparison.Ordinal) || rel.Contains("/node_modules/", StringComparison.Ordinal) || rel.Contains("/dist/", StringComparison.Ordinal)) continue; // dist — локальна збірка фронтенду, не в git
            if (IsExempt(rel)) continue;
            yield return rel;
        }
    }

    private static List<(int Line, string Value)> Literals(string path, bool script)
    {
        var found = new List<(int, string)>();
        var lines = File.ReadAllLines(path);
        var inBlockComment = false;
        var inRawString = false;
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index];
            var trimmed = line.TrimStart();
            if (!script)
            {
                if (inRawString)
                {
                    if (line.Contains("\"\"\"", StringComparison.Ordinal)) inRawString = false;
                    continue;
                }
                if (trimmed.Contains("\"\"\"", StringComparison.Ordinal))
                {
                    var first = line.IndexOf("\"\"\"", StringComparison.Ordinal);
                    var second = line.IndexOf("\"\"\"", first + 3, StringComparison.Ordinal);
                    if (second < 0) { inRawString = true; continue; }
                    line = line[..first] + line[(second + 3)..];
                }
                if (trimmed.StartsWith("///", StringComparison.Ordinal) || trimmed.StartsWith("//", StringComparison.Ordinal) || trimmed.StartsWith("/*", StringComparison.Ordinal) || trimmed.StartsWith("*", StringComparison.Ordinal)) continue;
                line = StripTrailingComment(line, "//");
            }
            else
            {
                if (inBlockComment)
                {
                    var end = line.IndexOf("*/", StringComparison.Ordinal);
                    if (end < 0) continue;
                    line = line[(end + 2)..];
                    inBlockComment = false;
                }
                var blockStart = line.IndexOf("/*", StringComparison.Ordinal);
                if (blockStart >= 0)
                {
                    var blockEnd = line.IndexOf("*/", blockStart + 2, StringComparison.Ordinal);
                    if (blockEnd < 0) { inBlockComment = true; line = line[..blockStart]; }
                    else line = line[..blockStart] + line[(blockEnd + 2)..];
                }
                trimmed = line.TrimStart();
                if (trimmed.StartsWith("//", StringComparison.Ordinal) || trimmed.StartsWith("<!--", StringComparison.Ordinal)) continue;
            }
            var quotes = script ? "'\"`" : "\"";
            foreach (var value in QuotedValues(line, quotes))
                if (Cyrillic.IsMatch(value)) found.Add((index + 1, value.Trim()));
        }
        return found;
    }

    private static string StripTrailingComment(string line, string marker)
    {
        char? inString = null;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (inString != null)
            {
                if (ch == '\\') { i++; continue; }
                if (ch == inString) inString = null;
                continue;
            }
            if (ch is '"' or '\'' or '`') { inString = ch; continue; }
            if (line.AsSpan(i).StartsWith(marker, StringComparison.Ordinal)) return line[..i];
        }
        return line;
    }

    private static IEnumerable<string> QuotedValues(string line, string quotes)
    {
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (!quotes.Contains(ch, StringComparison.Ordinal)) continue;
            var j = i + 1;
            var value = new System.Text.StringBuilder();
            while (j < line.Length && line[j] != ch)
            {
                if (line[j] == '\\')
                {
                    value.Append(line[j]);
                    j++;
                    if (j < line.Length) { value.Append(line[j]); j++; }
                    continue;
                }
                value.Append(line[j]);
                j++;
            }
            if (j >= line.Length) yield break;
            yield return value.ToString();
            i = j;
        }
    }

    private void AssertNoGrowth(string extension, JsonObject counts)
    {
        var offenders = new List<string>();
        var unknown = new List<string>();
        foreach (var rel in SourceFiles(extension))
        {
            var found = Literals(Path.Combine(Root(), rel), extension != ".cs");
            if (found.Count == 0) continue;
            var allowed = counts[rel]?.GetValue<int>() ?? 0;
            if (allowed == 0)
            {
                unknown.Add($"{rel}:{found[0].Line}: {found[0].Value}");
                continue;
            }
            if (found.Count > allowed)
                offenders.Add($"{rel}:{found.Count} літералів (базова лінія {allowed}), наприклад рядок {found[^1].Line}: {found[^1].Value}");
        }
        Assert.True(unknown.Count == 0, "Новий український текст поза ресурсом. Перенесіть його в ApiText.resx або uk.json:\n" + string.Join("\n", unknown) + $"\nОновлення базової лінії: {RefreshCommand}");
        Assert.True(offenders.Count == 0, "Кількість літералів зросла:\n" + string.Join("\n", offenders) + $"\nОновлення базової лінії: {RefreshCommand}");
    }

    [Fact]
    public void Backend_sources_have_no_new_ukrainian_literal()
    {
        var counts = Baseline()["counts"]!.AsObject();
        AssertNoGrowth(".cs", counts);
    }

    [Fact]
    public void Frontend_sources_have_no_new_ukrainian_literal()
    {
        var counts = Baseline()["counts"]!.AsObject();
        var offenders = new List<string>();
        foreach (var extension in new[] { ".vue", ".js" })
        {
            foreach (var rel in SourceFiles(extension))
            {
                var found = Literals(Path.Combine(Root(), rel), true);
                if (found.Count == 0) continue;
                var allowed = counts[rel]?.GetValue<int>() ?? 0;
                if (found.Count > allowed) offenders.Add($"{rel}:{found[0].Line}: {found[0].Value}");
            }
        }
        Assert.True(offenders.Count == 0, "Український текст у компоненті чи модулі. Перенесіть його в uk.json:\n" + string.Join("\n", offenders) + $"\nОновлення базової лінії: {RefreshCommand}");
    }

    [Fact]
    public void Migrated_files_carry_no_ukrainian_literal()
    {
        var counts = Baseline()["counts"]!.AsObject();
        var offenders = new List<string>();
        foreach (var rel in MigratedFiles)
        {
            var absolute = Path.Combine(Root(), rel);
            Assert.True(File.Exists(absolute), "Немає файлу " + rel);
            var found = Literals(absolute, !rel.EndsWith(".cs", StringComparison.Ordinal));
            foreach (var (line, value) in found) offenders.Add($"{rel}:{line}: {value}");
            if (counts[rel] != null) offenders.Add($"{rel}: лишився в базовій лінії ({counts[rel]!.GetValue<int>()})");
        }
        Assert.True(offenders.Count == 0, "У перенесених файлах лишився український текст:\n" + string.Join("\n", offenders));
    }

    [Fact]
    public void Every_exemption_pattern_matches_a_real_path()
    {
        var root = Root();
        var all = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .Where(rel => !rel.Contains("/obj/", StringComparison.Ordinal) && !rel.Contains("/bin/", StringComparison.Ordinal) && !rel.Contains("/node_modules/", StringComparison.Ordinal) && !rel.Contains("/dist/", StringComparison.Ordinal))
            .Concat(Directory.EnumerateFiles(Path.Combine(root, "db"), "*.*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/')))
            .ToList();

        var declared = Exemptions().Select(kv => kv.Key).ToHashSet(StringComparer.Ordinal);
        var broken = new List<string>();
        foreach (var (pattern, sample) in ExemptionSamples)
        {
            if (!declared.Contains(pattern)) broken.Add($"{pattern}: немає в exemptions.json");
            else if (!PatternRegex(pattern).IsMatch(sample)) broken.Add($"{pattern}: не збігається з {sample}");
            else if (!all.Any(rel => PatternRegex(pattern).IsMatch(rel))) broken.Add($"{pattern}: жоден реальний файл не збігається");
        }
        foreach (var reason in Exemptions())
            if (string.IsNullOrWhiteSpace(reason.Value?.GetValue<string>())) broken.Add($"{reason.Key}: немає причини");

        Assert.True(broken.Count == 0, "Шаблони винятків не працюють:\n" + string.Join("\n", broken));
    }

    [Fact]
    public void Exempt_files_are_absent_from_the_baseline()
    {
        var counts = Baseline()["counts"]!.AsObject();
        var offenders = counts.Select(kv => kv.Key).Where(IsExempt).OrderBy(key => key, StringComparer.Ordinal).ToList();
        Assert.True(offenders.Count == 0, "Виняткові файли лишилися в базовій лінії:\n" + string.Join("\n", offenders));
    }

    [Fact]
    public void Refresh_script_refuses_to_launder_a_new_literal()
    {
        var root = Root();
        var script = Path.Combine(root, "tools", "i18n", "refresh-baseline.mjs");
        Assert.True(File.Exists(script), "Немає " + script);

        var sandbox = Path.Combine(Path.GetTempPath(), "lis-i18n-guard-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(sandbox, "tools", "i18n"));
        Directory.CreateDirectory(Path.Combine(sandbox, "src"));
        try
        {
            File.Copy(script, Path.Combine(sandbox, "tools", "i18n", "refresh-baseline.mjs"));
            File.Copy(Path.Combine(root, "tools", "i18n", "exemptions.json"), Path.Combine(sandbox, "tools", "i18n", "exemptions.json"));
            File.WriteAllText(Path.Combine(sandbox, "src", "Probe.cs"), "namespace Probe;\ninternal static class Probe\n{\n    public const string Value = \"Перший текст\";\n}\n");

            Assert.Equal(0, RunNode(sandbox, "--write"));
            Assert.Equal(0, RunNode(sandbox, "--write"));

            File.WriteAllText(Path.Combine(sandbox, "src", "Probe.cs"), "namespace Probe;\ninternal static class Probe\n{\n    public const string Value = \"Перший текст\";\n    public const string Other = \"Другий текст\";\n}\n");

            Assert.NotEqual(0, RunNode(sandbox, "--write"));
            Assert.NotEqual(0, RunNode(sandbox, "--allow-growth"));
            Assert.NotEqual(0, RunNode(sandbox, "--write", "--allow-growth"));
            Assert.Equal(0, RunNode(sandbox, "--write", "--allow-growth", "--reason", "test growth is deliberate"));
        }
        finally
        {
            try { Directory.Delete(sandbox, true); } catch { }
        }
    }

    private static int RunNode(string workingDirectory, params string[] args)
    {
        var script = Path.Combine(workingDirectory, "tools", "i18n", "refresh-baseline.mjs");
        var psi = new ProcessStartInfo("node") { WorkingDirectory = workingDirectory, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        psi.ArgumentList.Add(script);
        foreach (var arg in args) psi.ArgumentList.Add(arg);
        using var process = Process.Start(psi)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(120_000)) { try { process.Kill(true); } catch { } throw new TimeoutException("refresh-baseline.mjs не завершився за 120 с"); }
        _ = stdout.Result + stderr.Result;
        return process.ExitCode;
    }

    [Fact]
    public void Baseline_file_matches_the_repository_state()
    {
        var root = Root();
        var script = Path.Combine(root, "tools", "i18n", "refresh-baseline.mjs");
        Assert.True(File.Exists(script), "Немає " + script);
        string output;
        int code;
        try
        {
            var psi = new ProcessStartInfo("node", $"\"{script}\"") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            using var process = Process.Start(psi)!;
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(180_000)) { try { process.Kill(true); } catch { } throw new TimeoutException("refresh-baseline.mjs не завершився за 180 с"); }
            output = stdout.Result + stderr.Result;
            code = process.ExitCode;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            _out.WriteLine("Пропущено: node не встановлено на цій машині");
            return;
        }
        _out.WriteLine(output);
        Assert.True(code == 0, "Базова лінія не відповідає коду. Запустіть: " + RefreshCommand + "\n" + output);
    }
}
