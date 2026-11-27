using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers.adm;

/// <summary>
/// Варіанти входу беруться з конфігурації сервера, а не зі збірки SPA: сервер ідентифікації MedLink
/// (<c>Oidc:Authority</c>, <c>Oidc:ClientId</c>, <c>Oidc:Scope</c>, <c>Oidc:Enabled</c>) і тестовий вхід стенду (<c>Stand:LoginEnabled</c>).
/// Скрипт <c>config.js</c> виконується синхронно до старту SPA. Секретів не містить.
/// Без цього ендпоінта (або з порожнім <c>Oidc:Authority</c>) SPA працює зі значеннями зі збірки.
/// </summary>
[ApiController]
[Route("api/auth")]
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class AuthConfigController : ControllerBase
{
    private readonly IConfiguration _cfg;
    public AuthConfigController(IConfiguration cfg) => _cfg = cfg;

    private object Model() => new
    {
        basePath = Request.PathBase.Value + "/",
        stubEnabled = _cfg.GetValue<bool>("Stand:LoginEnabled"),
        medlink = new
        {
            enabled = _cfg.GetValue<bool?>("Oidc:Enabled") ?? true,
            authority = (_cfg["Oidc:Authority"] ?? "").TrimEnd('/'),
            clientId = _cfg["Oidc:ClientId"] ?? "",
            scope = _cfg["Oidc:Scope"] ?? ""
        }
    };

    [HttpGet("config")]
    public IActionResult Config() => Ok(Model());

    [HttpGet("config.js")]
    public ContentResult ConfigScript() =>
        Content("window.LAB_AUTH=" + JsonSerializer.Serialize(Model(), new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Default }) + ";", "application/javascript; charset=utf-8");
}
