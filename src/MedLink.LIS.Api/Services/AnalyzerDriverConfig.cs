// FR-TND-032/033: серіалізація налаштувань драйверів коннектора (БД приладу, сканер) у lab_analyzer.driver_config_json.
using System.Text.Json;
using System.Text.RegularExpressions;
using MedLink.LIS.Core.Contracts;

namespace MedLink.LIS.Api.Services;

public sealed class AnalyzerDriverConfig
{
    public const string SecretMask = "***";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
    private static readonly Regex Secret = new(@"(?<k>\b(?:pwd|password)\s*=\s*)(?<v>[^;]*)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public AnalyzerDbPollDto? DbPoll { get; set; }
    public AnalyzerScannerDto? Scanner { get; set; }

    public static AnalyzerDriverConfig Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new AnalyzerDriverConfig();
        try { return JsonSerializer.Deserialize<AnalyzerDriverConfig>(json, Json) ?? new AnalyzerDriverConfig(); }
        catch (JsonException) { return new AnalyzerDriverConfig(); }
    }

    public string? ToJson() => DbPoll == null && Scanner == null ? null : JsonSerializer.Serialize(this, Json);

    /// <summary>Пароль у рядку підключення ODBC не віддається в UI (Pwd=***).</summary>
    public static string MaskSecrets(string? connectionString) => Secret.Replace(connectionString ?? "", m => m.Groups["k"].Value + SecretMask);

    /// <summary>Якщо UI повернув маску замість пароля — береться збережений пароль.</summary>
    public static string RestoreSecrets(string? posted, string? stored)
    {
        posted ??= "";
        if (!posted.Contains(SecretMask) || string.IsNullOrEmpty(stored)) return posted;
        var storedSecrets = Secret.Matches(stored).Select(m => (Key: m.Groups["k"].Value.Trim().TrimEnd('=').Trim().ToLowerInvariant(), Val: m.Groups["v"].Value)).ToList();
        return Secret.Replace(posted, m =>
        {
            if (m.Groups["v"].Value != SecretMask) return m.Value;
            var key = m.Groups["k"].Value.Trim().TrimEnd('=').Trim().ToLowerInvariant();
            var old = storedSecrets.FirstOrDefault(x => x.Key == key);
            return m.Groups["k"].Value + (old.Key == null ? SecretMask : old.Val);
        });
    }
}
