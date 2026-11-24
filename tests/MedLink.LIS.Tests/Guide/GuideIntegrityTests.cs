using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Xunit;
using Xunit.Abstractions;

namespace MedLink.LIS.Tests.Guide;

public class GuideIntegrityTests
{
    private readonly ITestOutputHelper _out;
    public GuideIntegrityTests(ITestOutputHelper output) => _out = output;

    private static string RepoRoot() =>
        typeof(GuideIntegrityTests).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false).Cast<System.Reflection.AssemblyMetadataAttribute>().First(a => a.Key == "LabRoot").Value!;

    private static List<(string Name, JsonNode Json)> LoadBundles() =>
        Directory.GetFiles(Path.Combine(RepoRoot(), "src", "MedLink.Guide", "Seed"), "*.json").OrderBy(f => f, StringComparer.Ordinal)
            .Select(f => (Path.GetFileName(f), JsonNode.Parse(File.ReadAllText(f).TrimStart('\uFEFF'))!)).ToList();

    [Fact]
    public void Scenario_codes_are_unique_across_seed_files()
    {
        var seen = new Dictionary<string, string>();
        var dups = new List<string>();
        foreach (var (name, json) in LoadBundles())
            foreach (var sc in json["scenarios"]?.AsArray() ?? new JsonArray())
            {
                var code = sc!["code"]!.GetValue<string>();
                if (seen.TryGetValue(code, out var first)) dups.Add($"{code}: {first} і {name}");
                else seen[code] = name;
            }
        Assert.True(dups.Count == 0, "Дубльовані коди інструкцій (діє лише остання копія):\n" + string.Join("\n", dups));
    }

    [Fact]
    public void Every_anchored_step_has_an_explicit_or_inherited_route()
    {
        var bad = new List<string>();
        foreach (var (name, json) in LoadBundles())
            foreach (var sc in json["scenarios"]?.AsArray() ?? new JsonArray())
            {
                var cur = sc!["startRoute"]?.GetValue<string>() ?? "";
                JsonNode? prev = null;
                var i = 0;
                foreach (var st in sc["steps"]!.AsArray())
                {
                    i++;
                    var own = st!["route"]?.GetValue<string>();
                    if (!string.IsNullOrEmpty(own)) cur = own;
                    else if (prev != null && !string.IsNullOrEmpty(prev["waitRoute"]?.GetValue<string>())
                             && (prev["expect"]?.GetValue<string>() == "route" || prev["stepType"]?.GetValue<string>() == "navigate"))
                        cur = prev["waitRoute"]!.GetValue<string>();
                    if (st["anchor"] != null && string.IsNullOrEmpty(cur)) bad.Add($"{name} › {sc["code"]} › крок {i}");
                    prev = st;
                }
            }
        Assert.True(bad.Count == 0, "Кроки з якорем без маршруту:\n" + string.Join("\n", bad.Take(40)));
    }

    [Fact]
    public void Guide_strategies_point_to_existing_data_guide_ids()
    {
        var web = Path.Combine(RepoRoot(), "src", "MedLink.LIS.Web", "src");
        var all = string.Join("\n", Directory.EnumerateFiles(web, "*.vue", SearchOption.AllDirectories).Select(File.ReadAllText));
        var ids = new HashSet<string>(Regex.Matches(all, "(?<![:\\w-])data-guide-id\\s*=\\s*\"([^\"]+)\"").Select(m => m.Groups[1].Value));
        var prefixes = new HashSet<string>();
        foreach (Match m in Regex.Matches(all, ":data-guide-id\\s*=\\s*\"([^\"]*)\""))
            foreach (Match l in Regex.Matches(m.Groups[1].Value, "'([^']{2,})'\\s*\\+|`([^`$]{2,})\\$\\{")) prefixes.Add(l.Groups[1].Success && l.Groups[1].Length > 0 ? l.Groups[1].Value : l.Groups[2].Value);
        Assert.True(ids.Count > 300, "Не знайдено data-guide-id у шаблонах: " + ids.Count);

        var bad = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (name, json) in LoadBundles())
            foreach (var sc in json["scenarios"]?.AsArray() ?? new JsonArray())
                foreach (var st in sc!["steps"]!.AsArray())
                    foreach (var s in st!["anchor"]?["strategies"]?.AsArray() ?? new JsonArray())
                    {
                        if (s!["type"]?.GetValue<string>() != "guide") continue;
                        var m = Regex.Match(s["value"]?.GetValue<string>() ?? "", "data-guide-id=\"([^\"]+)\"");
                        if (m.Success && !ids.Contains(m.Groups[1].Value) && !prefixes.Any(p => m.Groups[1].Value.StartsWith(p)))
                            bad.Add($"{name} › {sc["code"]}: {m.Groups[1].Value}");
                    }
        Assert.True(bad.Count == 0, "data-guide-id зі Seed, якого немає в шаблонах:\n" + string.Join("\n", bad.Take(40)));
    }

    [Fact]
    public async Task Static_guide_audit_has_no_violations()
    {
        var root = RepoRoot();
        var script = Path.Combine(root, "tools", "guide", "guide_audit.mjs");
        Assert.True(File.Exists(script), "Немає " + script);
        if (!Directory.Exists(Path.Combine(root, "src", "MedLink.LIS.Web", "node_modules", "vue-template-compiler")))
        { _out.WriteLine("Пропущено: немає node_modules фронтенду (npm ci у src/MedLink.LIS.Web)"); return; }
        string output; int code;
        try
        {
            var psi = new ProcessStartInfo("node", $"\"{script}\"") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            using var p = Process.Start(psi)!;
            var stdout = p.StandardOutput.ReadToEndAsync(); var stderr = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(120_000)) { try { p.Kill(true); } catch { } throw new TimeoutException("guide_audit.mjs не завершився за 120 с"); }
            output = await stdout + await stderr; code = p.ExitCode;
        }
        catch (System.ComponentModel.Win32Exception)
        { _out.WriteLine("Пропущено: node не встановлено на цій машині"); return; }
        _out.WriteLine(output);
        Assert.True(code == 0, "guide_audit.mjs знайшов порушення:\n" + output);
    }
}
