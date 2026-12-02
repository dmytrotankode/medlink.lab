using System.Text;
using Core.Security;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Services.Cash.External;
using MedLink.LIS.Api.Services.Integrations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Controllers;

public sealed class TerminalPaymentRequest
{
    public string RegisterId { get; set; } = "";
    public decimal Amount { get; set; }
}

/// <summary>Обмін із зовнішніми сервісами: стан налаштування, журнал, оплата на терміналі, страхова (поліс, гарантійний лист, реєстр), бухгалтерія.</summary>
public sealed class ExternalIntegrationsController : LisControllerBase
{
    private readonly LisDbContext _db;
    public ExternalIntegrationsController(LisDbContext db) => _db = db;

    /// <summary>Які зовнішні сервіси налаштовано (екран показує лише доступні дії).</summary>
    [HttpGet("integrations/status")]
    public async Task<IActionResult> Status([FromServices] ExternalIntegrationsOptions o, [FromServices] PrroClientOptions prro)
    {
        var insurerPayers = await _db.Payers.AsNoTracking().Where(p => p.Kind == PayerKinds.Insurance && p.RecordState != RecordStates.Deleted).Select(p => p.Code).ToListAsync();
        return Ok(new
        {
            payment = new { configured = o.Payment.IsConfigured, terminalRegisters = o.Payment.IsConfigured ? o.Payment.Terminals.Where(t => !string.IsNullOrWhiteSpace(t.Value)).Select(t => t.Key).ToList() : new List<string>() },
            prro = new { configured = prro.IsConfigured },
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

    /// <summary>Оплата карткою на POS-терміналі каси: термінал підтверджує списання, після чого оплата реєструється в зміні каси.</summary>
    [HttpPost("orders/{id}/payments/terminal")]
    [OperationRight(nameof(ApplicationOperations.PaymentAdd))]
    public async Task<IActionResult> TerminalPay(string id, [FromBody] TerminalPaymentRequest req, [FromServices] PosTerminalClient pos, [FromServices] FinanceCashService cash, CancellationToken ct)
    {
        if (req.Amount <= 0) throw ValidationException.Field("amount", "Сума має бути більшою за 0");
        var reg = await _db.CashRegisters.AsNoTracking().FirstOrDefaultAsync(r => (r.Id == req.RegisterId || r.Code == req.RegisterId) && r.RecordState != RecordStates.Deleted, ct)
                  ?? throw ValidationException.Field("registerId", "Касу не знайдено");
        if (!pos.IsAvailable(reg.Code)) throw ExternalHttp.NotConfigured($"Термінал каси «{reg.Name}»");
        if (!reg.IsActive) throw new ConflictException("Касу вимкнено");
        if (!await _db.CashShifts.AnyAsync(s => s.RegisterId == reg.Id && s.Status == CashShiftStatuses.Open, ct))
            throw new LisException(409, "Конфлікт стану", $"На касі «{reg.Name}» немає відкритої зміни. Відкрийте зміну, щоб приймати оплату.") { Code = "NO_OPEN_SHIFT" };
        var order = await _db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id, ct) ?? throw NotFoundException.For("Замовлення", id);
        if (req.Amount > order.PatientAmount - order.PaidAmount) throw new ConflictException($"Сума перевищує борг пацієнта ({order.PatientAmount - order.PaidAmount:0.00} грн)");
        var res = await pos.PurchaseAsync(reg.Code, req.Amount, order.OrderNumber, ct);
        if (!res.Approved) throw new LisException(409, "Оплату не виконано", res.Error ?? "Оплату відхилено") { Code = "POS_DECLINED" };
        var note = $"Термінал {res.TerminalId}, картка {res.CardMask}, код авторизації {res.AuthCode}, RRN {res.Rrn}";
        return Ok(await cash.PayAsync(id, new PaymentRequest { Amount = req.Amount, Method = "CARD", RegisterId = reg.Id, Note = note }));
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
    public async Task<IActionResult> Payment(string tenantId, [FromServices] LisDbContext db, [FromServices] ExternalIntegrationsOptions o, CancellationToken ct)
    {
        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        var body = await reader.ReadToEndAsync(ct);
        if (!Guid.TryParse(tenantId, out _) || !ExternalHttp.VerifySignature(o.Payment.CallbackSecret, Request.Headers["X-Timestamp"].FirstOrDefault(), body, Request.Headers["X-Signature"].FirstOrDefault()))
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
