// Екран «Інтеграції»: API-клієнти й ключі FHIR, підписки FHIR, вебхуки подій (HMAC), журнал доставки з повтором, журнал звернень.
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Fhir;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace MedLink.LIS.Api.Controllers.Fhir;

public sealed class IntegrationsAdminController : LisControllerBase
{
    private readonly FhirAccessService _access;
    private readonly FhirSubscriptionService _subs;
    private readonly WebhookService _webhooks;
    private readonly FhirBaseUrl _baseUrl;

    public IntegrationsAdminController(FhirAccessService access, FhirSubscriptionService subs, WebhookService webhooks, FhirBaseUrl baseUrl)
    { _access = access; _subs = subs; _webhooks = webhooks; _baseUrl = baseUrl; }

    [HttpGet("integrations")]
    [OperationRight(nameof(ApplicationOperations.IntegrationsRead))]
    public async Task<IActionResult> Summary() => Ok(new
    {
        fhirEndpoint = _baseUrl.Resolve(Request),
        clients = await _access.ClientsAsync(),
        fhirSubscriptions = await _subs.ListAsync(),
        webhooks = await _webhooks.ListAsync(),
        eventTypes = WebhookService.EventTypes()
    });

    [HttpGet("integrations/deliveries")]
    [OperationRight(nameof(ApplicationOperations.IntegrationsRead))]
    public async Task<IActionResult> Deliveries([FromQuery] string? status, [FromQuery] int limit = 100) => Ok(await _webhooks.DeliveriesAsync(status, limit));

    [HttpGet("integrations/calls")]
    [OperationRight(nameof(ApplicationOperations.IntegrationsRead))]
    public async Task<IActionResult> Calls([FromQuery] int limit = 100) => Ok(await _access.CallsAsync(limit));

    // ------------------------------------------------------------------ клієнти FHIR

    [HttpPost("integrations/clients")]
    [OperationRight(nameof(ApplicationOperations.IntegrationsManage))]
    public async Task<IActionResult> CreateClient([FromBody] CreateFhirClientRequest req) => StatusCode(201, await _access.CreateClientAsync(req));

    [HttpPut("integrations/clients/{id}")]
    [OperationRight(nameof(ApplicationOperations.IntegrationsManage))]
    public async Task<IActionResult> UpdateClient(string id, [FromBody] UpdateFhirClientRequest req) => Ok(await _access.UpdateClientAsync(id, req));

    [HttpPost("integrations/clients/{id}/rotate")]
    [OperationRight(nameof(ApplicationOperations.IntegrationsManage))]
    public async Task<IActionResult> RotateKey(string id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RotateFhirKeyRequest? req) => Ok(await _access.RotateKeyAsync(id, req));

    [HttpPost("integrations/clients/{id}/disable")]
    [OperationRight(nameof(ApplicationOperations.IntegrationsManage))]
    public async Task<IActionResult> DisableClient(string id) => Ok(await _access.DisableClientAsync(id));

    // ------------------------------------------------------------------ підписки FHIR

    [HttpPost("integrations/fhir-subscriptions/{id}/on")]
    [OperationRight(nameof(ApplicationOperations.IntegrationsManage))]
    public async Task<IActionResult> SubscriptionOn(string id) => Ok(await _subs.SetStatusAsync(id, true));

    [HttpPost("integrations/fhir-subscriptions/{id}/off")]
    [OperationRight(nameof(ApplicationOperations.IntegrationsManage))]
    public async Task<IActionResult> SubscriptionOff(string id) => Ok(await _subs.SetStatusAsync(id, false));

    [HttpPost("integrations/fhir-subscriptions/{id}/test")]
    [OperationRight(nameof(ApplicationOperations.IntegrationsManage))]
    public async Task<IActionResult> SubscriptionTest(string id) => Ok(await _webhooks.SendFhirTestAsync(id, HttpContext.RequestAborted));

    // ------------------------------------------------------------------ вебхуки подій

    [HttpPost("integrations/webhooks")]
    [OperationRight(nameof(ApplicationOperations.IntegrationsManage))]
    public async Task<IActionResult> CreateWebhook([FromBody] SaveWebhookRequest req) => StatusCode(201, await _webhooks.CreateAsync(req));

    [HttpPut("integrations/webhooks/{id}")]
    [OperationRight(nameof(ApplicationOperations.IntegrationsManage))]
    public async Task<IActionResult> UpdateWebhook(string id, [FromBody] SaveWebhookRequest req) => Ok(await _webhooks.UpdateAsync(id, req));

    [HttpPost("integrations/webhooks/{id}/rotate-secret")]
    [OperationRight(nameof(ApplicationOperations.IntegrationsManage))]
    public async Task<IActionResult> RotateWebhookSecret(string id) => Ok(await _webhooks.RotateSecretAsync(id));

    [HttpDelete("integrations/webhooks/{id}")]
    [OperationRight(nameof(ApplicationOperations.IntegrationsManage))]
    public async Task<IActionResult> DeleteWebhook(string id) { await _webhooks.DeleteAsync(id); return NoContent(); }

    [HttpPost("integrations/webhooks/{id}/test")]
    [OperationRight(nameof(ApplicationOperations.IntegrationsManage))]
    public async Task<IActionResult> TestWebhook(string id) => Ok(await _webhooks.SendTestAsync(id, HttpContext.RequestAborted));

    [HttpPost("integrations/deliveries/{kind}/{id}/retry")]
    [OperationRight(nameof(ApplicationOperations.IntegrationsManage))]
    public async Task<IActionResult> Retry(string kind, string id) => Ok(await _webhooks.RetryAsync(kind, id, HttpContext.RequestAborted));
}
