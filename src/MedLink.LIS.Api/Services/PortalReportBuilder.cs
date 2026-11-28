using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

/// <summary>Бланк для пацієнта (кабінет /portal і службове посилання застосунку): один і той самий PDF/HTML для обох каналів.</summary>
public sealed record PortalReportFile(byte[]? Pdf, string? Html, string FileName, string? Version, string? Hash);

public static class PortalReportBuilder
{
    /// <summary>
    /// ?version=N — збережена копія версії N з архіву (final). Без версії: після повної видачі — final, інакше preliminary (лише відкриті тести);
    /// порожній PDF (немає рушія) — HTML-запасний варіант.
    /// </summary>
    public static async Task<PortalReportFile> BuildAsync(LisDbContext db, ReportService reports, LabOrder order, int? version, string host)
    {
        if (version != null)
        {
            var archived = await reports.ArchivePdfAsync(order.Id, version.Value) ?? throw new ConflictException("Для цієї версії PDF не збережено");
            return new PortalReportFile(archived.Pdf, null, $"results-{order.OrderNumber}-v{version.Value}.pdf", version.Value.ToString(), archived.Hash);
        }
        if (!order.Tests.Any(t => t.ReleasedAt != null)) throw new ConflictException("Результати ще не відкрито пацієнту");
        var variant = ResultPublicationService.IsPublished(order) ? "final" : "preliminary";
        var pdf = await reports.PdfAsync(order.Id, host, variant);
        string? v = variant == "final" ? (((await db.ReportArchive.AsNoTracking().Where(a => a.OrderId == order.Id).MaxAsync(a => (int?)a.VersionNo)) ?? 1).ToString()) : null;
        if (pdf == null) return new PortalReportFile(null, await reports.HtmlAsync(order.Id, host, variant), $"results-{order.OrderNumber}.pdf", v, null);
        return new PortalReportFile(pdf, null, $"results-{order.OrderNumber}.pdf", v, null);
    }
}
