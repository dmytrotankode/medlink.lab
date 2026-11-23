using System.Text;
using System.Text.RegularExpressions;

namespace MedLink.LIS.Core.Protocols;

public static class AnalyzerTextRepair
{
    private static readonly Encoding Latin1 = Encoding.Latin1;
    private static readonly Regex EscapedExponent = new(@"&S&(-?\d+)", RegexOptions.Compiled);

    public static string FixDoubleUtf8(string? s)
    {
        if (string.IsNullOrEmpty(s)) return s ?? "";
        var suspicious = false;
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (c > 0xFF) return s;
            if (!suspicious && c >= 0xC2 && c <= 0xF4 && i + 1 < s.Length && s[i + 1] >= 0x80 && s[i + 1] <= 0xBF) suspicious = true;
        }
        if (!suspicious) return s;
        try { return new UTF8Encoding(false, true).GetString(Latin1.GetBytes(s)); }
        catch (ArgumentException) { return s; }
    }

    public static bool IsInvalidMeasurement(string? value)
    {
        var v = (value ?? "").Trim();
        return v.Length >= 2 && v.All(c => c == '*');
    }

    public static string NormalizeUnit(string unit) => unit.Contains("&S&") ? EscapedExponent.Replace(unit, "*$1").Replace("&S&", "") : unit;
}
