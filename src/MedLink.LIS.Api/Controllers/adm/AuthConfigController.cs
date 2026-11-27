using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers.adm;

/// <summary>
/// Sign-in options come from the server configuration, not from the SPA build: the MedLink identity server
/// (<c>Identity:Authority</c>, <c>Oidc:ClientId</c>, <c>Oidc:Scope</c>) and the stand test sign-in (<c>Stand:LoginEnabled</c>).
/// The script runs synchronously before the SPA starts. It holds no secrets.
/// Without this endpoint (or with an empty <c>Identity:Authority</c>) the SPA keeps its build-time values.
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
