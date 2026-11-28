// Версія ЛІС: з атрибута збірки (Directory.Build.props, Version), перевизначається Lab:Version (для стенда й тестів оновлення).
using System.Reflection;

namespace MedLink.LIS.Api.Services.Platform;

public static class AppVersion
{
    private static readonly string FromAssembly = (typeof(AppVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "4.0.0").Split('+')[0];

    public static string Current(IConfiguration config) => config["Lab:Version"] is { Length: > 0 } v ? v : FromAssembly;

    /// <summary>Порівняння версій виду 4.0.1 / 4.1.0-rc1: числові частини, потім відсутність суфікса вища за суфікс. Некоректна — вважається 0.</summary>
    public static int Compare(string? a, string? b)
    {
        var (na, sa) = Parse(a);
        var (nb, sb) = Parse(b);
        for (var i = 0; i < 4; i++)
        {
            var c = na[i].CompareTo(nb[i]);
            if (c != 0) return c;
        }
        if (sa == sb) return 0;
        if (sa.Length == 0) return 1;
        if (sb.Length == 0) return -1;
        return string.CompareOrdinal(sa, sb);
    }

    public static bool IsValid(string? v) => !string.IsNullOrWhiteSpace(v) && System.Text.RegularExpressions.Regex.IsMatch(v.Trim(), @"^\d+(\.\d+){1,3}(-[0-9A-Za-z.]+)?$");

    private static (int[] nums, string suffix) Parse(string? v)
    {
        var nums = new int[4];
        if (string.IsNullOrWhiteSpace(v)) return (nums, "");
        var s = v.Trim();
        var dash = s.IndexOf('-');
        var suffix = dash >= 0 ? s[(dash + 1)..] : "";
        var core = dash >= 0 ? s[..dash] : s;
        var parts = core.Split('.');
        for (var i = 0; i < parts.Length && i < 4; i++) int.TryParse(parts[i], out nums[i]);
        return (nums, suffix);
    }
}
