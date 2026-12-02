using System.Text;
using Core.Security;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Cash;
using MedLink.LIS.Api.Services.Cash.External;
using MedLink.LIS.Api.Services.Integrations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MedLink.LIS.Api.Controllers;

/// <summary>Обмін із зовнішніми сервісами: стан налаштування, журнал, страхова (поліс, гарантійний лист, реєстр), бухгалтерія.</summary>
public sealed class ExternalIntegrationsController : LisControllerBase
{
    private readonly LisDbContext _db;
    public ExternalIntegrationsController(LisDbContext db) => _db = db;

    /// <summary>Які зовнішні сервіси налаштовано (екран показує лише доступні дії).</summary>
    [HttpGet("integrations/status")]
    public async Task<IActionResult> Status([FromServices] ExternalIntegrationsOptions o, [FromServices] IOptions<CashPosOptions> pos, [FromServices] IOptions<CashFiscalOptions> fiscal, [FromServices] IPaymentTerminalResolver terminal)
    {
        var insurerPayers = await _db.Payers.AsNoTracking().Where(p => p.Kind == PayerKinds.Insurance && p.RecordState != RecordStates.Deleted).Select(p => p.Code).ToListAsync();
        return Ok(new
        {
            payment = new
            {
                configured = terminal.Current != null,
                allRegisters = terminal.Current != null && !string.IsNullOrWhiteSpace(pos.Value.TerminalId),
                terminalRegisters = terminal.Current != null ? pos.Value.Registers.Where(t => !string.IsNullOrWhiteSpace(t.Value)).Select(t => t.Key).ToList() : new List<string>()
            },
            prro = new { configured = PrroCheckboxClient.Configured(fiscal.Value) },
            insurance = new { configured = o.Insurance.IsConfigured, payers = insurerPayers.Where(c => o.Insurance.For(c) != null).ToList() },
            accounting = new { configured = o.Accounting.IsConfigured, format = o.Accounting.Format.ToUpperInvariant() }
        });
    }

    [HttpGet("integrations/exchange")]
    [OperationRight(nameof(ApplicationOperations.CashRead))]
    public async Task<IActionResult> Exchange([FromQuery] string? system, [FromQuery] string? entityType, [FromQuery] string? entityId, [FromQuery] int take = 200)
    {
        var q = _db.IntegrationExchanges.AsNoTracking().Where(x => x.RecordState != RecordStates.Deleted);
        if (!string.IsNullOrWhiteSpace(system)) q = q.Where(x => x.System == system);
        if (!string.IsNullOrWhiteSpace(entityType)) q = q.Where(x => x.EntityType == entityType);
        if (!string.IsNullOrWhiteSpace(entityId)) q = q.Where(x => x.EntityId == entityId);
        var rows = await q.OrderByDescending(x => x.CreatedOn).Take(Math.Clamp(take, 1, 1000)).ToListAsync();
        return Ok(rows.Select(x => new { x.Id, x.System, x.Operation, x.EntityType, x.EntityId, x.ExternalId, x.ExternalRef, x.Status, x.ResultCode, x.ResultText, x.Amount, x.CreatedOn, x.CompletedAt }));
    }

    [HttpPost("patients/{patientId}/insurances/{insuranceId}/check")]
    [OperationRight(nameof(ApplicationOperations.PatientInsurancesEdit))]
    public async Task<IActionResult> CheckPolicy(string patientId, string insuranceId, [FromServices] InsuranceExchangeService svc, CancellationToken ct)
    {
        if (!await _db.PatientInsurances.AnyAsync(i => i.Id == insuranceId && i.PatientCardId == patientId, ct)) throw NotFoundException.For("Поліс пацієнта", insuranceId);
        return Ok(await svc.CheckPolicyAsync(insuranceId, ct));
    }

    [HttpGet("patients/{patientId}/insurances/checks")]
    public async Task<IActionResult> PolicyChecks(string patientId, [FromServices] InsuranceExchangeService svc) => Ok(await svc.PolicyChecksAsync(patientId));

    [HttpPost("preauths/{id}/send-to-insurer")]
    [LabModule(LabModules.Finance)]
    [OperationRight(nameof(ApplicationOperations.PreauthCreate))]
    public async Task<IActionResult> SendGuarantee(string id, [FromServices] InsuranceExchangeService svc, CancellationToken ct) => Ok(await svc.SendGuaranteeAsync(id, ct));

    [HttpPost("preauths/{id}/sync-insurer")]
    [LabModule(LabModules.Finance)]
    [OperationRight(nameof(ApplicationOperations.PreauthRead))]
    public async Task<IActionResult> SyncGuarantee(string id, [FromServices] InsuranceExchangeService svc, CancellationToken ct) => Ok(await svc.SyncGuaranteeAsync(id, ct));

    [HttpPost("invoices/{id}/registry")]
    [OperationRight(nameof(ApplicationOperations.InvoiceIssue))]
    public async Task<IActionResult> SendRegistry(string id, [FromServices] InsuranceExchangeService svc, CancellationToken ct) => Ok(await svc.SendRegistryAsync(id, ct));

    [HttpPost("invoices/{id}/registry/sync")]
    [OperationRight(nameof(ApplicationOperations.InvoiceIssue))]
    public async Task<IActionResult> SyncRegistry(string id, [FromServices] InsuranceExchangeService svc, CancellationToken ct) => Ok(await svc.SyncRegistryAsync(id, ct));

    [HttpPost("finance/exports/{id}/send")]
    [LabModule(LabModules.Finance)]
    [OperationRight(nameof(ApplicationOperations.FinanceExportMarkSent))]
    public async Task<IActionResult> SendExport(string id, [FromServices] AccountingExchangeService svc, CancellationToken ct) => Ok(await svc.SendAsync(id, ct));

    [HttpPost("finance/exports/{id}/sync")]
    [LabModule(LabModules.Finance)]
    [OperationRight(nameof(ApplicationOperations.FinanceExportConfirm))]
    public async Task<IActionResult> SyncExport(string id, [FromServices] AccountingExchangeService svc, CancellationToken ct) => Ok(await svc.SyncAsync(id, ct));

    [HttpGet("finance/exports/{id}/file")]
    [LabModule(LabModules.Finance)]
    [OperationRight(nameof(ApplicationOperations.CashRead))]
    public async Task<IActionResult> ExportFile(string id, [FromQuery] string? format, [FromServices] AccountingExchangeService svc)
    {
        var (content, type, name) = await svc.FileAsync(id, format);
        return File(content, type, name);
    }
}

/// <summary>Зворотні виклики зовнішніх сервісів (без входу користувача): підпис HMAC-SHA256 спільним секретом, організація — з адреси.</summary>
[AllowAnonymous]
public sealed class ExternalCallbacksController : LisControllerBase
{
    [HttpPost("integrations/callbacks/payments/{tenantId}")]
    public async Task<IActionResult> Payment(string tenantId, [FromServices] LisDbContext db, [FromServices] IOptions<CashPosOptions> pos, CancellationToken ct)
    {
        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        var body = await reader.ReadToEndAsync(ct);
        if (!Guid.TryParse(tenantId, out _) || !ExternalHttp.VerifySignature(pos.Value.CallbackSecret, Request.Headers["X-Timestamp"].FirstOrDefault(), body, Request.Headers["X-Signature"].FirstOrDefault()))
            return Unauthorized(new { title = "Підпис не підтверджено", status = 401 });
        System.Text.Json.Nodes.JsonNode? json;
        try { json = System.Text.Json.Nodes.JsonNode.Parse(body); } catch (System.Text.Json.JsonException) { return BadRequest(new { title = "Тіло не є JSON", status = 400 }); }
        var payment = AcquiringPayment.From(json);
        if (string.IsNullOrEmpty(payment.PaymentId)) return BadRequest(new { title = "Немає ідентифікатора платежу", status = 400 });
        await db.RunAsTenantAsync(tenantId, async () =>
        {
            var purchase = await db.IntegrationExchanges.Where(x => x.System == ExchangeSystems.Payment && x.Operation == ExchangeOperations.PosPurchase && x.ExternalId == payment.PaymentId).FirstOrDefaultAsync(ct);
            db.IntegrationExchanges.Add(new LabIntegrationExchange
            {
                System = ExchangeSystems.Payment, Operation = ExchangeOperations.PaymentCallback, EntityType = purchase?.EntityType, EntityId = purchase?.EntityId, ExternalId = payment.PaymentId,
                ExternalRef = payment.Rrn, Amount = payment.Amount, Status = ExchangeStatuses.Done, ResultCode = payment.Status, CompletedAt = DateTime.UtcNow, ResponseJson = body,
                ResultText = purchase is { Status: ExchangeStatuses.Failed } && payment.IsApproved ? "Термінал підтвердив оплату після тайм-ауту: перевірте оплату в касі" : null
            });
            await db.SaveChangesAsync(ct);
            return 0;
        }, ct);
        return Ok(new { received = true });
    }
}
