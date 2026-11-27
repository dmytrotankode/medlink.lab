// Друковані форми лабораторії з єдиною шапкою (FR-PRN-005): протокол розблокування ВКЯ, акт утилізації біобанку, маніфест логістики, бланк мікробіології.
// Шапка — реквізити лабораторії з налаштувань (назва, адреса, телефон, e-mail, ліцензія, ЄДРПОУ, логотип), як на бланку результатів.
using System.Net;
using System.Text;
using MedLink.LIS.Api.Data.Entities;

namespace MedLink.LIS.Api.Services;

public static class PrintedForms
{
    public const string HeaderMarker = "data-form-header=\"lab\"";

    public static string Header(LabSettings? lab)
    {
        string H(string? s) => WebUtility.HtmlEncode(s ?? "");
        var sb = new StringBuilder($"<div {HeaderMarker} style=\"display:flex;justify-content:space-between;border-bottom:3px solid #4274A7;padding-bottom:8px;margin-bottom:12px\"><div>");
        sb.Append($"<div style=\"font-size:15pt;font-weight:bold;color:#4274A7\">{H(lab?.Name)}</div>");
        sb.Append($"<div style=\"font-size:9pt;color:#555\">{H(lab?.Address)}<br>{H(lab?.Phone)} · {H(lab?.Email)}<br>{H(lab?.LicenseNumber)} · ЄДРПОУ {H(lab?.Edrpou)}</div></div>");
        if (!string.IsNullOrEmpty(lab?.LogoBase64)) sb.Append($"<img src=\"{H(lab!.LogoBase64)}\" style=\"height:48px\">");
        return sb.Append("</div>").ToString();
    }

    /// <summary>Повна HTML-сторінка форми: шапка лабораторії + заголовок + тіло.</summary>
    public static string Page(string title, LabSettings? lab, string bodyHtml)
    {
        string H(string? s) => WebUtility.HtmlEncode(s ?? "");
        return $"<!doctype html><html lang=\"uk\"><head><meta charset=\"utf-8\"><title>{H(title)}</title><style>@page{{size:A4;margin:15mm}}body{{font-family:Arial,sans-serif;font-size:11pt;color:#212121;max-width:760px;margin:16px auto}}table{{border-collapse:collapse;width:100%}}td,th{{border:1px solid #bbb;padding:4px 6px;text-align:left}}th{{background:#eef3f9}}</style></head><body>"
            + Header(lab) + $"<h2 style=\"text-align:center\">{H(title)}</h2>" + bodyHtml + "</body></html>";
    }
}
