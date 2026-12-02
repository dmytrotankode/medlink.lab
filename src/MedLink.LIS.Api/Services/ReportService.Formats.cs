// Бланк результатів в інших форматах (FR-TND-008): DOCX, RTF, ODT, ODS, XLSX, CSV, HTML-таблиця, DBF, JPEG/PNG (растр сторінок справжнього PDF-бланка).
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Api.Infrastructure;

namespace MedLink.LIS.Api.Services;

public sealed partial class ReportService
{
    /// <summary>Табличне подання бланка (шапка в примітці, рядки — показники з урахуванням маскування конфіденційних); основа DOCX/RTF/ODT/ODS/XLSX/CSV/DBF.</summary>
    public async Task<ReportTable> BlankTableAsync(string orderId, string? host, string? variant = null, string? lang = null, bool includeConfidential = false, string? templateId = null)
    {
        var m = await BuildModelAsync(orderId, host, variant, lang, includeConfidential: includeConfidential, templateId: templateId);
        return BlankTable(m);
    }

    private static ReportTable BlankTable(ReportModel m)
    {
        var o = m.Order; var L = m.Lang == "both" ? "uk" : m.Lang;
        var rows = new List<Dictionary<string, object?>>();
        foreach (var grp in VisibleTests(m).OrderBy(t => t.DisplayOrder).GroupBy(t => GroupTitle(t, L)))
            foreach (var t in grp)
            {
                var hidden = Hidden(m, t);
                var r = hidden ? null : t.Result;
                var val = hidden ? (t.Result == null ? "—" : ConfidentialPolicy.ReportMessage) : r == null ? "—" : DtoMapper.FormatValue(r.NumericValue, r.StringValue, t.Test?.DecimalPlaces ?? 2);
                if (r != null && r.NumericValue.HasValue && L != "en") val = val.Replace('.', ',');
                rows.Add(new()
                {
                    ["group"] = grp.Key, ["test"] = TestTitle(t, L) + ExternalMark(t), ["result"] = val, ["unit"] = UnitText.Pretty(r?.Unit ?? t.Test?.Unit) ?? "",
                    ["reference"] = r?.ReferenceDisplay ?? "", ["flag"] = FlagLabel(r?.Flag ?? "", L)
                });
            }
        var patient = o.IsAnonymous ? ConfidentialPolicy.PrintedPatientName(o) : o.Patient?.Caption ?? "";
        return new ReportTable
        {
            Type = "blank",
            Title = $"{m.Title} № {o.OrderNumber}",
            Columns = new() { new("group", "Група"), new("test", Tx(L, "test")), new("result", Tx(L, "result")), new("unit", Tx(L, "unit")), new("reference", Tx(L, "ref")), new("flag", Tx(L, "flag")) },
            Rows = rows,
            Note = $"{Tx(L, "patient")}: {patient}. {Tx(L, "released")}: {o.ReleasedAt?.ToLab(m.Zone).ToString("dd.MM.yyyy HH:mm") ?? "—"}. {(m.IsPreliminary ? Tx(L, "prelimWm") + ". " : "")}{m.Lab.Name}"
        };
    }

    /// <summary>Бланк у файлі потрібного формату. pdf/jpeg/png — справжній макет бланка; решта — таблиця показників з шапкою.</summary>
    public async Task<ReportFormats.Output> BlankFileAsync(string orderId, string? host, string format, string? variant = null, string? lang = null, bool includeConfidential = false, string? templateId = null, string? pageSize = null, int? codePage = null)
    {
        var f = ReportFormats.Normalize(format);
        if (f == "json") throw Infrastructure.ValidationException.Field("format", "Для JSON використовуйте GET orders/{id}");
        var m = await BuildModelAsync(orderId, host, variant, lang, includeConfidential: includeConfidential, templateId: templateId);
        switch (f)
        {
            case "pdf":
                return new(RenderPdf(m, pageSize) ?? throw new Infrastructure.ConflictException("Генерація PDF недоступна"), "application/pdf", "pdf");
            case "jpeg" or "png":
                return ReportFormats.Images(BuildDocument(m, pageSize), f);
            case "html":
                return new(System.Text.Encoding.UTF8.GetBytes(RenderHtml(m)), "text/html; charset=utf-8", "html");
            default:
                return ReportFormats.Render(BlankTable(m), f, codePage);
        }
    }
}
