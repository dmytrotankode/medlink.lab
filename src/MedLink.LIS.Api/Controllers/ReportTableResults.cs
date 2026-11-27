// Табличний звіт у форматі запиту: json (типово) | xlsx | pdf — як звіти робіт (WorkReportsController).
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

internal static class ReportTableResults
{
    private const string XlsxType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static IActionResult Render(ControllerBase c, ReportTable table, string? format, string fileName) => (format ?? "json").Trim().ToLowerInvariant() switch
    {
        "xlsx" => c.File(WorkReportsService.Xlsx(table), XlsxType, $"{fileName}.xlsx"),
        "pdf" => c.File(WorkReportsService.Pdf(table), "application/pdf", $"{fileName}.pdf"),
        _ => c.Ok(table)
    };
}
