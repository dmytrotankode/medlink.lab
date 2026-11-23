using System.Text.RegularExpressions;
using MedLink.LIS.Api.Infrastructure;

namespace MedLink.LIS.Api.Domain;

public static class MisOpenUrl
{
    public const int MaxLength = 512;
    public static readonly string[] Placeholders = { "patientId", "orderId", "visitId" };
    private static readonly Regex Token = new(@"\{([^{}]*)\}", RegexOptions.Compiled);

    public static string? ValidateTemplate(string? template)
    {
        var t = (template ?? "").Trim();
        if (t.Length == 0) return null;
        if (t.Length > MaxLength) throw ValidationException.Field("misOpenUrlTemplate", $"Шаблон посилання задовгий: не більше {MaxLength} символів");
        foreach (Match m in Token.Matches(t))
            if (!Placeholders.Contains(m.Groups[1].Value))
                throw ValidationException.Field("misOpenUrlTemplate", $"Невідома підстановка «{{{m.Groups[1].Value}}}». Допустимі: {string.Join(", ", Placeholders.Select(p => "{" + p + "}"))}");
        if (Token.Replace(t, "").IndexOfAny(new[] { '{', '}' }) >= 0)
            throw ValidationException.Field("misOpenUrlTemplate", "Фігурні дужки мають бути парними: {patientId}");
        var sample = Token.Replace(t, "x");
        if (!Uri.TryCreate(sample, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw ValidationException.Field("misOpenUrlTemplate", "Посилання має бути повною адресою http:// або https://");
        if (!string.IsNullOrEmpty(uri.UserInfo)) throw ValidationException.Field("misOpenUrlTemplate", "Логін і пароль в адресі не допускаються");
        if (string.IsNullOrEmpty(uri.Host) || HostPart(t).Contains('{'))
            throw ValidationException.Field("misOpenUrlTemplate", "Підстановки допускаються лише в шляху чи параметрах, не в імені вузла");
        return t;
    }

    private static string HostPart(string t)
    {
        var start = t.IndexOf("//", StringComparison.Ordinal) + 2;
        var end = t.IndexOfAny(new[] { '/', '?', '#' }, start);
        return end < 0 ? t[start..] : t[start..end];
    }

    public sealed record Result(bool Enabled, bool Available, string? Url, string? Reason, string[] Missing);

    public static Result Build(string? template, string? patientId, string? orderId, string? visitId)
    {
        string? t;
        try { t = ValidateTemplate(template); }
        catch (ValidationException) { return new Result(true, false, null, "Шаблон посилання «Відкрити в МІС» некоректний — зверніться до адміністратора лабораторії", Array.Empty<string>()); }
        if (t == null) return new Result(false, false, null, null, Array.Empty<string>());
        var values = new Dictionary<string, string?> { ["patientId"] = patientId, ["orderId"] = orderId, ["visitId"] = visitId };
        var used = Token.Matches(t).Select(m => m.Groups[1].Value).Distinct().ToList();
        var missing = used.Where(u => string.IsNullOrWhiteSpace(values[u])).ToArray();
        if (missing.Length > 0)
            return new Result(true, false, null, missing.Contains("visitId") ? "У замовлення немає ідентифікатора візиту/госпіталізації в МІС" : "Немає ідентифікатора для відкриття в МІС", missing);
        var url = Token.Replace(t, m => Uri.EscapeDataString(values[m.Groups[1].Value]!.Trim()));
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u2) || (u2.Scheme != Uri.UriSchemeHttp && u2.Scheme != Uri.UriSchemeHttps))
            return new Result(true, false, null, "Посилання «Відкрити в МІС» некоректне", Array.Empty<string>());
        return new Result(true, true, url, null, Array.Empty<string>());
    }
}
