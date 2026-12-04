// =============================================================================
// Оформлений HTML-лист лабораторії (стиль MedLink): шапка з логотипом або назвою лабораторії, заголовок, абзаци,
// картка з полями, кнопка, QR-код з тим самим посиланням (для відкриття на телефоні), код входу, підвал з реквізитами.
// Верстка — таблиці з вбудованими стилями (поштові клієнти не підтримують зовнішні стилі й SVG).
// Логотип і QR — вбудовані зображення (Content-ID), лист надсилається як multipart/alternative з текстовою частиною.
// =============================================================================
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Core.Barcodes;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;

namespace MedLink.LIS.Api.Services.Notifications;

/// <summary>Вбудоване зображення листа: у HTML — src="cid:{ContentId}".</summary>
public sealed record MailInlineImage(string ContentId, byte[] Content, string ContentType);

/// <summary>HTML-частина листа і вбудовані зображення до неї.</summary>
public sealed record HtmlMailContent(string Html, IReadOnlyList<MailInlineImage> Images);

/// <summary>Реквізити лабораторії для шапки й підвалу листа.</summary>
public sealed record EmailBrand(string Name, string? Phone, string? Address, string? LogoDataUri)
{
    /// <summary>Реквізити організації (tn_requisites) напряму — не залежать від наявності рядка налаштувань лабораторії.</summary>
    public static async Task<EmailBrand> LoadAsync(MedLink.LIS.Api.Data.LisDbContext db, CancellationToken ct = default)
    {
        var r = await db.Requisites.AsNoTracking().FirstOrDefaultAsync(ct);
        var name = new LabSettings().Name;
        return r == null ? new EmailBrand(name, null, null, null)
            : new EmailBrand(string.IsNullOrWhiteSpace(r.LegalName) ? name : r.LegalName.Trim(), r.Phone, r.Address, r.LogoUrl);
    }

    public static EmailBrand From(LabSettings? s) => s == null
        ? new EmailBrand(new LabSettings().Name, null, null, null)
        : new EmailBrand(string.IsNullOrWhiteSpace(s.Name) ? new LabSettings().Name : s.Name.Trim(), s.Phone, s.Address, s.LogoBase64);
}

/// <summary>Тони картки: критичне значення (червоний акцент) або звичайна інформація (синій).</summary>
public enum EmailTone { Info, Critical }

public sealed class EmailComposer
{
    // кольори MedLink (quasar.variables): primary #4274A7, accent #0178BC, negative #d04f45
    public const string Primary = "#4274A7", Accent = "#0178BC", Negative = "#D04F45", Text = "#263238", Muted = "#607D8B", Line = "#E1E7EF", Page = "#F2F5F9";
    private const string Font = "font-family:'Segoe UI',Roboto,Helvetica,Arial,sans-serif;";
    public const string LogoCid = "logo@medlink", QrCid = "qr@medlink";

    private readonly EmailBrand _brand;
    private readonly StringBuilder _body = new();
    private readonly List<MailInlineImage> _images = new();
    private string _title = "", _preheader = "";
    private readonly List<string> _notes = new();

    public EmailComposer(EmailBrand brand) => _brand = brand;

    private static string H(string? s) => WebUtility.HtmlEncode(s ?? "");

    public EmailComposer Title(string title) { _title = title; return this; }
    public EmailComposer Preheader(string text) { _preheader = text; return this; }

    public EmailComposer Paragraph(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return this;
        _body.Append($"<p style=\"margin:0 0 14px;{Font}font-size:15px;line-height:1.55;color:{Text}\">{H(text).Replace("\n", "<br>")}</p>");
        return this;
    }

    /// <summary>Абзац із посиланням усередині тексту (адреса — як є, щоб її можна було скопіювати).</summary>
    public EmailComposer ParagraphWithLink(string text, string url)
    {
        if (string.IsNullOrWhiteSpace(text)) return this;
        var html = H(text).Replace("\n", "<br>");
        var encodedUrl = H(url);
        if (!string.IsNullOrEmpty(url)) html = html.Replace(encodedUrl, $"<a href=\"{encodedUrl}\" style=\"color:{Accent};text-decoration:underline;word-break:break-all\">{encodedUrl}</a>");
        _body.Append($"<p style=\"margin:0 0 14px;{Font}font-size:15px;line-height:1.55;color:{Text}\">{html}</p>");
        return this;
    }

    /// <summary>Картка з полями «назва — значення». Strong — значення виділяється кольором тону (напр. критичне значення).</summary>
    public EmailComposer Card(string? heading, IEnumerable<(string Label, string Value, bool Strong)> rows, EmailTone tone = EmailTone.Info)
    {
        var accent = tone == EmailTone.Critical ? Negative : Primary;
        var bg = tone == EmailTone.Critical ? "#FDF3F2" : "#F4F8FC";
        var sb = new StringBuilder();
        sb.Append($"<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"margin:4px 0 20px;border-collapse:separate;background:{bg};border-left:4px solid {accent};border-radius:6px\">");
        sb.Append("<tr><td style=\"padding:16px 18px\">");
        if (!string.IsNullOrWhiteSpace(heading))
            sb.Append($"<div style=\"{Font}font-size:13px;font-weight:600;letter-spacing:.4px;text-transform:uppercase;color:{accent};margin:0 0 10px\">{H(heading)}</div>");
        sb.Append("<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\">");
        foreach (var (label, value, strong) in rows)
        {
            if (string.IsNullOrWhiteSpace(value)) continue;
            var valueStyle = strong ? $"font-weight:700;color:{accent};font-size:16px;" : $"font-weight:600;color:{Text};font-size:15px;";
            sb.Append($"<tr><td valign=\"top\" style=\"{Font}font-size:14px;color:{Muted};padding:5px 12px 5px 0;width:42%\">{H(label)}</td>");
            sb.Append($"<td valign=\"top\" style=\"{Font}{valueStyle}padding:5px 0\">{H(value)}</td></tr>");
        }
        sb.Append("</table></td></tr></table>");
        _body.Append(sb);
        return this;
    }

    /// <summary>Кнопка-посилання (таблична, щоб однаково виглядала в Outlook і веб-пошті).</summary>
    public EmailComposer Button(string label, string url, EmailTone tone = EmailTone.Info)
    {
        if (string.IsNullOrWhiteSpace(url)) return this;
        var color = tone == EmailTone.Critical ? Negative : Primary;
        _body.Append("<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"margin:6px 0 22px\"><tr>");
        _body.Append($"<td align=\"center\" bgcolor=\"{color}\" style=\"border-radius:6px;background:{color}\">");
        _body.Append($"<a href=\"{H(url)}\" target=\"_blank\" data-role=\"primary-button\" style=\"display:inline-block;padding:13px 30px;{Font}font-size:16px;font-weight:600;color:#ffffff;text-decoration:none;border-radius:6px\">{H(label)}</a>");
        _body.Append("</td></tr></table>");
        return this;
    }

    /// <summary>QR-код з посиланням (PNG, вбудований). Якщо адреса задовга для QR — блок не додається.</summary>
    public EmailComposer Qr(string url, string caption)
    {
        if (string.IsNullOrWhiteSpace(url)) return this;
        byte[] png;
        try { png = QrPng.Render(url, 5, 3); }
        catch (ArgumentException) { return this; }
        _images.RemoveAll(i => i.ContentId == QrCid);
        _images.Add(new MailInlineImage(QrCid, png, "image/png"));
        _body.Append("<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"margin:0 0 22px\"><tr>");
        _body.Append($"<td valign=\"middle\" style=\"padding:8px;border:1px solid {Line};border-radius:6px;background:#ffffff\"><img src=\"cid:{QrCid}\" width=\"132\" height=\"132\" alt=\"QR-код\" style=\"display:block;width:132px;height:132px;border:0\"></td>");
        _body.Append($"<td valign=\"middle\" style=\"padding:0 0 0 16px;{Font}font-size:14px;line-height:1.5;color:{Muted}\">{H(caption)}</td>");
        _body.Append("</tr></table>");
        return this;
    }

    /// <summary>Одноразовий код — великими цифрами з розрядкою.</summary>
    public EmailComposer Code(string code)
    {
        _body.Append($"<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"margin:4px 0 20px\"><tr><td align=\"center\" style=\"padding:14px 26px;background:{Page};border:1px solid {Line};border-radius:8px\">");
        _body.Append($"<span data-role=\"code\" style=\"font-family:Consolas,'Courier New',monospace;font-size:32px;font-weight:700;letter-spacing:8px;color:{Primary}\">{H(code)}</span>");
        _body.Append("</td></tr></table>");
        return this;
    }

    /// <summary>Дрібний рядок із запасним посиланням: «… за посиланням: https://…».</summary>
    public EmailComposer LinkNote(string prefix, string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return this;
        _body.Append($"<p style=\"margin:0 0 6px;{Font}font-size:12px;line-height:1.5;color:{Muted}\">{H(prefix)} <a href=\"{H(url)}\" style=\"color:{Accent};word-break:break-all\">{H(url)}</a></p>");
        return this;
    }

    /// <summary>Другорядне посилання текстом.</summary>
    public EmailComposer SecondaryLink(string label, string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return this;
        _body.Append($"<p style=\"margin:0 0 14px;{Font}font-size:14px;line-height:1.5\"><a href=\"{H(url)}\" style=\"color:{Accent};text-decoration:underline\">{H(label)}</a></p>");
        return this;
    }

    /// <summary>Примітка в підвалі (напр. «Це автоматичне повідомлення…»).</summary>
    public EmailComposer FooterNote(string text) { if (!string.IsNullOrWhiteSpace(text)) _notes.Add(text); return this; }

    private string Header()
    {
        var logo = Logo();
        var name = $"<span style=\"{Font}font-size:17px;font-weight:600;color:{Primary}\">{H(_brand.Name)}</span>";
        var cell = logo != null
            ? $"<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\"><tr><td valign=\"middle\" style=\"padding-right:12px\"><img src=\"{H(logo)}\" height=\"40\" alt=\"\" style=\"display:block;height:40px;border:0\"></td><td valign=\"middle\">{name}</td></tr></table>"
            : $"<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\"><tr><td valign=\"middle\" style=\"padding-right:12px\"><div style=\"width:36px;height:36px;line-height:36px;border-radius:8px;background:{Primary};color:#ffffff;text-align:center;{Font}font-size:18px;font-weight:700\">+</div></td><td valign=\"middle\">{name}</td></tr></table>";
        return $"<tr><td style=\"height:4px;line-height:4px;font-size:0;background:{Primary}\">&nbsp;</td></tr><tr><td style=\"padding:20px 28px;border-bottom:1px solid {Line}\">{cell}</td></tr>";
    }

    private static readonly Regex DataUri = new(@"^data:(image/(?:png|jpeg|jpg|gif|svg\+xml));base64,(.+)$", RegexOptions.IgnoreCase | RegexOptions.Singleline);

    /// <summary>Адреса логотипу для img: вбудоване зображення (з data URI реквізитів) або публічна https-адреса.</summary>
    private string? Logo()
    {
        if (string.IsNullOrWhiteSpace(_brand.LogoDataUri)) return null;
        var raw = _brand.LogoDataUri.Trim();
        if (raw.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return raw;
        var m = DataUri.Match(raw);
        if (!m.Success) return null;
        try
        {
            var bytes = Convert.FromBase64String(m.Groups[2].Value.Trim());
            if (bytes.Length == 0 || bytes.Length > 512 * 1024) return null;
            var type = m.Groups[1].Value.ToLowerInvariant().Replace("jpg", "jpeg");
            if (type == "image/svg+xml")
            {
                // більшість поштових клієнтів не показує SVG — логотип раструється в PNG (один раз на вміст)
                if (!SvgLogos.TryGetValue(raw, out var png))
                {
                    var (r, _) = RasterizeSvg(Encoding.UTF8.GetString(bytes));
                    if (r.Length == 0) return null; // логотип не вдалося раструвати — шапка з назвою лабораторії
                    SvgLogos[raw] = png = r;
                }
                bytes = png;
                type = "image/png";
            }
            _images.RemoveAll(i => i.ContentId == LogoCid);
            _images.Add(new MailInlineImage(LogoCid, bytes, type));
            return "cid:" + LogoCid;
        }
        catch (FormatException) { return null; }
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte[]> SvgLogos = new();
    private static readonly Regex ViewBox = new(@"viewBox\s*=\s*""\s*[-\d.]+[\s,]+[-\d.]+[\s,]+([\d.]+)[\s,]+([\d.]+)\s*""", RegexOptions.IgnoreCase);

    /// <summary>SVG → PNG висотою 120 px (утричі більше за показ у шапці — чітко на екранах високої щільності). Помилка — порожній масив і текст причини.</summary>
    internal static (byte[] Png, string? Error) RasterizeSvg(string svg)
    {
        try
        {
            QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
            var vb = ViewBox.Match(svg);
            var aspect = vb.Success && double.TryParse(vb.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var w)
                && double.TryParse(vb.Groups[2].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var h) && w > 0 && h > 0 ? w / h : 1.0;
            aspect = Math.Clamp(aspect, 0.2, 6);
            const float heightPt = 40f;
            var doc = QuestPDF.Fluent.Document.Create(c => c.Page(p =>
            {
                p.Size(new QuestPDF.Helpers.PageSize(heightPt * (float)aspect, heightPt));
                p.Margin(0);
                p.PageColor(QuestPDF.Helpers.Colors.White);
                p.Content().Svg(svg);
            }));
            var png = doc.GenerateImages(new QuestPDF.Infrastructure.ImageGenerationSettings { ImageFormat = QuestPDF.Infrastructure.ImageFormat.Png, RasterDpi = 216 }).FirstOrDefault();
            return png is { Length: > 0 } ? (png, null) : (Array.Empty<byte>(), "порожнє зображення");
        }
        catch (Exception ex) { return (Array.Empty<byte>(), ex.GetType().Name + ": " + ex.Message); }
    }

    private string Footer()
    {
        var sb = new StringBuilder();
        sb.Append($"<tr><td style=\"padding:18px 28px 22px;border-top:1px solid {Line};background:#FAFBFD\">");
        foreach (var n in _notes) sb.Append($"<p style=\"margin:0 0 8px;{Font}font-size:12px;line-height:1.5;color:{Muted}\">{H(n)}</p>");
        var contacts = string.Join(" · ", new[] { _brand.Name, _brand.Phone, _brand.Address }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim()));
        sb.Append($"<p style=\"margin:0;{Font}font-size:12px;line-height:1.5;color:{Muted}\">{H(contacts)}</p>");
        sb.Append("</td></tr>");
        return sb.ToString();
    }

    public HtmlMailContent Build()
    {
        var header = Header();
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html><html lang=\"uk\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
        sb.Append($"<title>{H(_title)}</title></head>");
        sb.Append($"<body style=\"margin:0;padding:0;background:{Page}\">");
        if (!string.IsNullOrWhiteSpace(_preheader))
            sb.Append($"<div style=\"display:none;max-height:0;overflow:hidden;opacity:0;color:transparent\">{H(_preheader)}</div>");
        sb.Append($"<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"background:{Page}\"><tr><td align=\"center\" style=\"padding:24px 12px\">");
        sb.Append($"<table role=\"presentation\" width=\"600\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"width:100%;max-width:600px;background:#ffffff;border:1px solid {Line};border-radius:8px;overflow:hidden\">");
        sb.Append(header);
        sb.Append("<tr><td style=\"padding:26px 28px 12px\">");
        if (!string.IsNullOrWhiteSpace(_title))
            sb.Append($"<h1 style=\"margin:0 0 16px;{Font}font-size:21px;line-height:1.3;font-weight:600;color:{Text}\">{H(_title)}</h1>");
        sb.Append(_body);
        sb.Append("</td></tr>");
        sb.Append(Footer());
        sb.Append("</table></td></tr></table></body></html>");
        return new HtmlMailContent(sb.ToString(), _images.ToList());
    }
}
