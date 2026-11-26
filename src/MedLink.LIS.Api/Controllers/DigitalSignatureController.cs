using MedLink.LIS.Api.Services.Ehealth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

[AllowAnonymous]
public sealed class DigitalSignatureController : LisControllerBase
{
    private readonly DigitalSignatureProxy _proxy;
    public DigitalSignatureController(DigitalSignatureProxy proxy) => _proxy = proxy;

    [HttpGet("digital-signature")]
    [HttpPost("digital-signature")]
    public async Task<IActionResult> Proxy()
    {
        await _proxy.HandleAsync(HttpContext);
        return new EmptyResult();
    }
}
