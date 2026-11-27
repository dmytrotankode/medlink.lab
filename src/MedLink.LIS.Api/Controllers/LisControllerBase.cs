// Базовий контролер: /api/v1/lab, ProblemDetails. Авторизація — глобальний ApiAuthorizationFilter (вхід + обраний профіль)
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

[ApiController]
[Route("api/v1/lab")]
[Produces("application/json")]
public abstract class LisControllerBase : ControllerBase
{
    /// <summary>Табличний звіт у потрібному форматі (FR-TND-008): json (типово, також для невідомого формату) | pdf | xlsx | csv | html | docx | rtf | odt | ods | jpeg | png | dbf | xls | doc (codePage 866|1251).</summary>
    protected IActionResult TableResult(MedLink.LIS.Api.Services.ReportTable table, string? format, string fileName, int? codePage = null)
    {
        var f = (format ?? "json").Trim().ToLowerInvariant();
        f = f switch { "jpg" => "jpeg", _ => f };
        if (f == "json" || !MedLink.LIS.Api.Services.ReportFormats.Supported.Contains(f)) return Ok(table);
        var o = MedLink.LIS.Api.Services.ReportFormats.Render(table, f, codePage);
        return File(o.Content, o.ContentType, $"{fileName}.{o.Extension}");
    }
}
