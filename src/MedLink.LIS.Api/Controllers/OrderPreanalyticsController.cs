// Реєстрація й преаналітика замовлення: перевірка дублікатів призначень (FR-GAP-055), згоди пацієнта на передачу даних (FR-REF-005)
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class OrderPreanalyticsController : LisControllerBase
{
    private readonly OrderService _orders;
    private readonly OrderConsentService _consents;
    public OrderPreanalyticsController(OrderService orders, OrderConsentService consents) { _orders = orders; _consents = consents; }

    /// <summary>FR-GAP-055: ті самі тести пацієнту в інших замовленнях за вікно (доба / тиждень) — попередження до створення замовлення.</summary>
    [HttpPost("orders/duplicate-check")]
    [OperationRight(nameof(ApplicationOperations.OrderCreate))]
    public async Task<IActionResult> DuplicateCheck([FromBody] DuplicateCheckRequest req) => Ok(await _orders.CheckDuplicatesAsync(req));

    /// <summary>FR-REF-005: згоди пацієнта на передачу даних (клініка, страхова, зовнішня лабораторія).</summary>
    [HttpGet("orders/{id}/consents")]
    [OperationRight(nameof(ApplicationOperations.OrdersRead))]
    public async Task<IActionResult> Consents(string id) => Ok(await _consents.ListAsync(id));

    [HttpPost("orders/{id}/consents")]
    [OperationRight(nameof(ApplicationOperations.OrderConsentManage))]
    public async Task<IActionResult> RecordConsent(string id, [FromBody] OrderConsentRequest req) => StatusCode(201, await _consents.RecordAsync(id, req));

    [HttpPost("orders/{id}/consents/{consentId}/revoke")]
    [OperationRight(nameof(ApplicationOperations.OrderConsentManage))]
    public async Task<IActionResult> RevokeConsent(string id, string consentId) => Ok(await _consents.RevokeAsync(id, consentId));
}
