using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Notifications;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class NotificationsController : LisControllerBase
{
    private readonly NotificationAdminService _svc;
    public NotificationsController(NotificationAdminService svc) => _svc = svc;

    [HttpGet("notifications")]
    [OperationRight(nameof(ApplicationOperations.NotificationsRead))]
    public async Task<IActionResult> List([FromQuery] string? status, [FromQuery] string? channel, [FromQuery] string? search, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] PagingQuery paging)
        => Ok(await _svc.ListAsync(status, channel, search, from, to, paging));

    [HttpGet("notifications/summary")]
    [OperationRight(nameof(ApplicationOperations.NotificationsRead))]
    public async Task<IActionResult> Summary() => Ok(await _svc.SummaryAsync());

    [HttpPost("notifications/{id}/retry")]
    [OperationRight(nameof(ApplicationOperations.NotificationRetry))]
    public async Task<IActionResult> Retry(string id) => Ok(await _svc.RetryAsync(id));

    [HttpPost("notifications/run")]
    [OperationRight(nameof(ApplicationOperations.NotificationsRun))]
    public async Task<IActionResult> Run() => Ok(await _svc.RunNowAsync());

    [HttpGet("notifications/channels")]
    [OperationRight(nameof(ApplicationOperations.NotificationsRead))]
    public async Task<IActionResult> Channels() => Ok(await _svc.ChannelsAsync());

    [HttpPut("notifications/channels/{channel}")]
    [OperationRight(nameof(ApplicationOperations.NotificationChannelSet))]
    public async Task<IActionResult> SetChannel(string channel, [FromBody] SetChannelRequest req) => Ok(await _svc.SetChannelAsync(channel, req.Enabled));

    [HttpGet("notifications/templates")]
    [OperationRight(nameof(ApplicationOperations.NotificationsRead))]
    public async Task<IActionResult> Templates([FromServices] NotifyTemplateService templates) => Ok(await templates.ListAsync());

    [HttpPut("notifications/templates/{code}/{kind}")]
    [OperationRight(nameof(ApplicationOperations.NotificationChannelSet))]
    public async Task<IActionResult> SaveTemplate(string code, string kind, [FromBody] NotifyTemplateRequest req, [FromServices] NotifyTemplateService templates) => Ok(await templates.SaveAsync(code, kind, req));

    [HttpDelete("notifications/templates/{code}/{kind}")]
    [OperationRight(nameof(ApplicationOperations.NotificationChannelSet))]
    public async Task<IActionResult> ResetTemplate(string code, string kind, [FromServices] NotifyTemplateService templates) => Ok(await templates.ResetAsync(code, kind));

    [HttpGet("mis-events")]
    [OperationRight(nameof(ApplicationOperations.MisEventsRead))]
    public async Task<IActionResult> MisEventsList([FromQuery] string? status, [FromQuery(Name = "event")] string? eventName, [FromQuery] string? search, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] PagingQuery paging)
        => Ok(await _svc.MisListAsync(status, eventName, search, from, to, paging));

    [HttpGet("mis-events/status")]
    [OperationRight(nameof(ApplicationOperations.MisEventsRead))]
    public async Task<IActionResult> MisStatus() => Ok(await _svc.MisStatusAsync());

    [HttpPost("mis-events/{id}/retry")]
    [OperationRight(nameof(ApplicationOperations.MisEventRetry))]
    public async Task<IActionResult> MisRetry(string id) => Ok(await _svc.MisRetryAsync(id));
}

public sealed class SetChannelRequest { public bool Enabled { get; set; } }

/// <summary>Вебхуки ботів Telegram і Viber: прив'язка пацієнта до чату. Доступ — лише з секретом / підписом бота.</summary>
[Microsoft.AspNetCore.Authorization.AllowAnonymous]
public sealed class MessengerWebhooksController : LisControllerBase
{
    private readonly MessengerLinkService _links;
    private readonly NotifyOptions _options;
    public MessengerWebhooksController(MessengerLinkService links, NotifyOptions options) { _links = links; _options = options; }

    [HttpPost("notify/telegram/webhook")]
    public async Task<IActionResult> Telegram()
    {
        var secret = _options.Telegram.WebhookSecret;
        var got = Request.Headers[TelegramBotProvider.SecretHeader].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(secret) || string.IsNullOrWhiteSpace(_options.Telegram.ApiKey)) return NotFound();
        if (got == null || !System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(got), System.Text.Encoding.UTF8.GetBytes(secret))) return Unauthorized();
        using var doc = await System.Text.Json.JsonDocument.ParseAsync(Request.Body, cancellationToken: HttpContext.RequestAborted);
        await _links.TelegramUpdateAsync(doc.RootElement, HttpContext.RequestAborted);
        return Ok();
    }

    [HttpPost("notify/viber/webhook")]
    public async Task<IActionResult> Viber()
    {
        if (string.IsNullOrWhiteSpace(_options.Viber.ApiKey)) return NotFound();
        using var reader = new StreamReader(Request.Body, System.Text.Encoding.UTF8);
        var body = await reader.ReadToEndAsync(HttpContext.RequestAborted);
        if (!ViberBotProvider.ValidSignature(_options.Viber.ApiKey, body, Request.Headers[ViberBotProvider.SignatureHeader].FirstOrDefault())) return Unauthorized();
        using var doc = System.Text.Json.JsonDocument.Parse(body);
        var reply = await _links.ViberEventAsync(doc.RootElement, HttpContext.RequestAborted);
        return reply == null ? Ok() : Ok(reply);
    }
}

/// <summary>Вхід пацієнта до кабінету за одноразовим кодом (e-mail або SMS).</summary>
[Microsoft.AspNetCore.Authorization.AllowAnonymous]
public sealed class PortalAuthController : LisControllerBase
{
    private readonly PortalLoginService _login;
    public PortalAuthController(PortalLoginService login) => _login = login;

    [HttpGet("portal-auth/options")] public IActionResult Options() => Ok(_login.Options());

    [HttpPost("portal-auth/code")] public async Task<IActionResult> Code([FromBody] PortalCodeRequest req) => Ok(await _login.RequestCodeAsync(req, HttpContext.RequestAborted));

    [HttpPost("portal-auth/verify")] public async Task<IActionResult> Verify([FromBody] PortalVerifyRequest req) => Ok(await _login.VerifyAsync(req, HttpContext.RequestAborted));
}
