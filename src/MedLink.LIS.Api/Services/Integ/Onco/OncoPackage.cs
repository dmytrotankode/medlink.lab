// Імпорт лабораторних довідників Харківського Онкоцентру (lik_kha_oco): читання двох JSON-вивантажень.
// Файли читаються лише з указаного шляху; жодні дані з них не потрапляють у репозиторій.
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using MedLink.LIS.Api.Infrastructure;

namespace MedLink.LIS.Api.Services.Integ.Onco;

/// <summary>Толерантний доступ до полів JSON-рядка: число може бути рядком, порожній рядок = null.</summary>
public sealed class OncoRow
{
    private readonly JsonElement _el;
    public OncoRow(JsonElement el) { _el = el; }

    public string? Str(string name)
    {
        if (_el.ValueKind != JsonValueKind.Object || !_el.TryGetProperty(name, out var v)) return null;
        var s = v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number => v.GetRawText(), JsonValueKind.True => "1", JsonValueKind.False => "0", _ => null };
        s = s?.Trim();
        return string.IsNullOrEmpty(s) ? null : s;
    }

    public double? Dbl(string name)
    {
        if (_el.ValueKind != JsonValueKind.Object || !_el.TryGetProperty(name, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number) return v.GetDouble();
        if (v.ValueKind == JsonValueKind.String && double.TryParse(v.GetString()!.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return d;
        return null;
    }

    public int? Int(string name) => Dbl(name) is { } d && !double.IsNaN(d) && !double.IsInfinity(d) ? (int)Math.Round(d) : null;
    public bool Bool(string name, bool def = false) => Int(name) is { } i ? i != 0 : def;
    /// <summary>Значення без обрізання пробілів (багаторядкові списки значень).</summary>
    public string? Raw(string name) => _el.ValueKind == JsonValueKind.Object && _el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}

/// <summary>Одне вивантаження (1_local_analyzer_services.json або 2_ehealth_lab_services.json).</summary>
public sealed class OncoPackage
{
    public string Kind { get; init; } = "local";
    public string Sha256 { get; init; } = "";
    public List<OncoRow> Analyzers { get; } = new();
    public List<OncoRow> NormProfiles { get; } = new();
    public List<OncoRow> Biomaterials { get; } = new();
    public List<OncoRow> Tubes { get; } = new();
    public List<OncoRow> Services { get; } = new();
    public List<OncoRow> Methods { get; } = new();
    public List<OncoRow> Attributes { get; } = new();
    public List<OncoRow> Norms { get; } = new();
    public List<OncoRow> Observations { get; } = new();

    public bool IsEhealth => Kind == "ehealth";
    public int RowCount => Analyzers.Count + NormProfiles.Count + Biomaterials.Count + Tubes.Count + Services.Count + Methods.Count + Attributes.Count + Norms.Count + Observations.Count;

    public static OncoPackage Parse(string kind, byte[] utf8)
    {
        JsonElement root;
        try { root = JsonSerializer.Deserialize<JsonElement>(utf8); }
        catch (JsonException ex) { throw new ValidationException($"Файл «{kind}»: некоректний JSON — {ex.Message}"); }
        if (root.ValueKind != JsonValueKind.Object) throw new ValidationException($"Файл «{kind}»: очікується JSON-об'єкт з розділами services, attributes, norms");
        var pkg = new OncoPackage { Kind = kind, Sha256 = Convert.ToHexString(SHA256.HashData(utf8)).ToLowerInvariant() };
        void Fill(string section, List<OncoRow> into)
        {
            if (root.TryGetProperty(section, out var arr) && arr.ValueKind == JsonValueKind.Array)
                foreach (var el in arr.EnumerateArray()) into.Add(new OncoRow(el));
        }
        Fill("analyzers", pkg.Analyzers); Fill("norm_profiles", pkg.NormProfiles); Fill("biomaterials", pkg.Biomaterials); Fill("tubes", pkg.Tubes);
        Fill("services", pkg.Services); Fill("methods", pkg.Methods); Fill("attributes", pkg.Attributes); Fill("norms", pkg.Norms);
        Fill("loinc_observations_mapping", pkg.Observations);
        if (pkg.Services.Count == 0 && pkg.Attributes.Count == 0 && pkg.Norms.Count == 0)
            throw new ValidationException($"Файл «{kind}» не містить жодного розділу services/attributes/norms — це не вивантаження довідників Онкоцентру");
        return pkg;
    }

    public static OncoPackage ReadFile(string kind, string path)
    {
        if (!File.Exists(path)) throw new ValidationException($"Файл не знайдено: {path}");
        return Parse(kind, File.ReadAllBytes(path));
    }
}
