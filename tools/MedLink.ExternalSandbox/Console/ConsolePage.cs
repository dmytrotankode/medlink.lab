using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MedLink.ExternalSandbox;

/// <summary>Побудова сторінки пульту: посилання з урахуванням PathBase, таблиці, кнопки дій оператора.</summary>
public sealed class ConsolePage
{
    public ConsolePage(HttpContext http)
    {
        Http = http;
        Services = http.RequestServices;
        Store = Services.GetRequiredService<SandboxStore>();
        Options = Services.GetRequiredService<SandboxOptions>();
    }

    public HttpContext Http { get; }
    public IServiceProvider Services { get; }
    public SandboxStore Store { get; }
    public SandboxOptions Options { get; }
    public StringBuilder Sb { get; } = new();

    /// <summary>Префікс зворотного проксі (напр. /lab-v2).</summary>
    public string Base => Http.Request.PathBase.Value ?? "";

    /// <summary>Посилання на шлях застосунку з урахуванням префікса.</summary>
    public string Url(string path) => Base + path;

    public static string H(object? s) => WebUtility.HtmlEncode(s?.ToString() ?? "");

    public ConsolePage Raw(string html) { Sb.Append(html); return this; }

    public ConsolePage Section(string title, string? hint = null)
    {
        Sb.Append("<h2>").Append(H(title)).Append("</h2>");
        if (hint != null) Sb.Append("<p class=hint>").Append(H(hint)).Append("</p>");
        return this;
    }

    public ConsolePage Table(IEnumerable<string> headers, IEnumerable<IEnumerable<string>> rows, string? empty = "Записів немає")
    {
        var list = rows.Select(r => r.ToList()).ToList();
        if (list.Count == 0 && empty != null) { Sb.Append("<p class=empty>").Append(H(empty)).Append("</p>"); return this; }
        Sb.Append("<div class=tbl><table><thead><tr>");
        foreach (var h in headers) Sb.Append("<th>").Append(H(h)).Append("</th>");
        Sb.Append("</tr></thead><tbody>");
        foreach (var r in list)
        {
            Sb.Append("<tr>");
            foreach (var c in r) Sb.Append("<td>").Append(c).Append("</td>");
            Sb.Append("</tr>");
        }
        Sb.Append("</tbody></table></div>");
        return this;
    }

    /// <summary>Кнопка дії оператора (POST на шлях застосунку). Поля fields передаються прихованими.</summary>
    public string Button(string path, string label, string? confirm = null, string kind = "", IDictionary<string, string?>? fields = null)
    {
        var sb = new StringBuilder($"<form method=post class=inline action=\"{H(Url(path))}\"");
        if (confirm != null) sb.Append($" onsubmit=\"return confirm('{H(confirm.Replace("'", "’"))}')\"");
        sb.Append('>');
        if (fields != null) foreach (var (k, v) in fields) sb.Append($"<input type=hidden name=\"{H(k)}\" value=\"{H(v)}\">");
        sb.Append($"<button class=\"btn {kind}\">{H(label)}</button></form>");
        return sb.ToString();
    }

    public string Link(string path, string text) => $"<a href=\"{H(Url(path))}\">{H(text)}</a>";

    public static string Badge(string text, string kind = "") => $"<span class=\"badge {kind}\">{H(text)}</span>";

    public static string Code(int? status) => status switch
    {
        null => "<span class=\"st bad\">—</span>",
        >= 200 and < 300 => $"<span class=\"st ok\">{status}</span>",
        >= 300 and < 400 => $"<span class=st>{status}</span>",
        _ => $"<span class=\"st bad\">{status}</span>"
    };

    public static string When(DateTime? utc) => utc == null ? "" : SandboxClock.ToKyiv(utc.Value).ToString("dd.MM HH:mm:ss");

    public static string Money(decimal v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Тіло запиту/відповіді з відступами (JSON) для перегляду.</summary>
    public static string Pretty(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) return "";
        try { return JsonNode.Parse(body)!.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }); }
        catch (JsonException) { return body; }
    }

    public IResult Html() => Results.Content(Sb.ToString(), "text/html; charset=utf-8");
}
