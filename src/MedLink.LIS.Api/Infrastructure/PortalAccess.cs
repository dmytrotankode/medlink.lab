using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace MedLink.LIS.Api.Infrastructure;

public static class PortalAccess
{
    public const string Header = "X-MedLink-Portal-Access";
    public const string QueryParam = "access";
    public const int DefaultDays = 90;

    private static string Secret(IConfiguration config) => VerifySecret(config);

    /// <summary>Секрет підписів перевірки бланків і посилань (Lab:VerifySecret). Відомого запасного значення немає: без секрету підпис не формується.</summary>
    public static string VerifySecret(IConfiguration config) =>
        config["Lab:VerifySecret"] is { Length: > 0 } s ? s : throw new InvalidOperationException("Не задано Lab:VerifySecret (змінна середовища Lab__VerifySecret)");

    public static int LinkDays(IConfiguration config) => Math.Clamp(config.GetValue<int?>("Lab:PortalLinkDays") ?? DefaultDays, 1, 3650);

    public static string CreateToken(IConfiguration config, string patientId, DateTime nowUtc, int? days = null)
    {
        var expDay = (long)(nowUtc.Date - DateTime.UnixEpoch).TotalDays + (days ?? LinkDays(config));
        var exp = expDay.ToString("x", CultureInfo.InvariantCulture);
        return exp + "." + Sign(Secret(config), patientId, exp);
    }

    public static DateTime ExpiresAt(string token) =>
        long.TryParse(token.Split('.')[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var d) ? DateTime.UnixEpoch.AddDays(d + 1) : DateTime.MinValue;

    public static bool Validate(IConfiguration config, string? token, string patientId, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(patientId)) return false;
        var parts = token.Trim().Split('.');
        if (parts.Length != 2 || !long.TryParse(parts[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var expDay)) return false;
        if ((long)(nowUtc.Date - DateTime.UnixEpoch).TotalDays > expDay) return false;
        var expected = Encoding.ASCII.GetBytes(Sign(Secret(config), patientId, parts[0]));
        var actual = Encoding.ASCII.GetBytes(parts[1]);
        return expected.Length == actual.Length && CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    private static string Sign(string secret, string patientId, string exp)
    {
        using var h = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var mac = h.ComputeHash(Encoding.UTF8.GetBytes("portal|" + patientId.Trim().ToLowerInvariant() + "|" + exp));
        return Convert.ToBase64String(mac, 0, 18).Replace('+', '-').Replace('/', '_');
    }

    public static string? FromRequest(HttpRequest request) =>
        request.Headers[Header].FirstOrDefault() is { Length: > 0 } h ? h : request.Query[QueryParam].FirstOrDefault();

    public static string WithToken(IConfiguration config, string path, string patientId, DateTime nowUtc) =>
        path + (path.Contains('?') ? "&" : "?") + QueryParam + "=" + Uri.EscapeDataString(CreateToken(config, patientId, nowUtc));

    public static string? PatientFromPortalPath(string path)
    {
        const string prefix = "/portal/";
        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
        var rest = path[prefix.Length..];
        var end = rest.IndexOfAny(new[] { '/', '?' });
        var id = end < 0 ? rest : rest[..end];
        return id.Length == 0 ? null : id;
    }

    public static LisException Required() =>
        new(401, "Потрібен код доступу", "Кабінет пацієнта відкривається за посиланням із повідомлення лабораторії (воно містить код доступу). Попросіть у реєстратурі нове посилання.") { Code = "PORTAL_ACCESS_REQUIRED" };

    public static LisException Invalid() =>
        new(403, "Посилання недійсне", "Посилання на кабінет пацієнта недійсне або його строк дії минув. Попросіть у реєстратурі нове посилання.") { Code = "PORTAL_ACCESS_INVALID" };
}
