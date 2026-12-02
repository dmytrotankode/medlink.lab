// POS-термінал каси через платіжного провайдера: «оплата карткою на терміналі» з очікуванням результату і повернення за RRN.
// Термінал каси — Lab:Cash:Pos:Registers:{код каси} (або типовий Lab:Cash:Pos:TerminalId). Кожна операція записується в журнал обміну lab_integration_exchange.
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Services.Integrations;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Cash.External;

public sealed record PosTerminalResult(bool Approved, string? AuthCode, string? Rrn, string? CardMask, string? TerminalId, string? Error, string? PaymentId = null);

public sealed class PosTerminalClient
{
    public const string AdapterCode = "ACQUIRING";
    private readonly AcquiringClient _acq;
    private readonly LisDbContext _db;
    private readonly ILogger<PosTerminalClient> _log;

    public PosTerminalClient(AcquiringClient acq, LisDbContext db, ILogger<PosTerminalClient> log) { _acq = acq; _db = db; _log = log; }

    public string Code => AdapterCode;

    /// <summary>Каса має термінал і провайдер налаштований.</summary>
    public bool IsAvailable(string registerCode) => _acq.IsConfigured && _acq.TerminalFor(registerCode) != null;

    public async Task<PosTerminalResult> PurchaseAsync(string registerCode, decimal amount, string reference, CancellationToken ct = default)
    {
        var terminal = _acq.TerminalFor(registerCode) ?? throw ExternalHttp.NotConfigured($"Термінал каси {registerCode}");
        var row = new LabIntegrationExchange { System = ExchangeSystems.Payment, Operation = ExchangeOperations.PosPurchase, EntityType = "lab_cash_register", EntityId = registerCode, Amount = amount, RequestJson = JsonSerializer.Serialize(new { terminal, amount, reference }) };
        _db.IntegrationExchanges.Add(row);
        try
        {
            var p = await _acq.CreateAsync(amount, reference, $"Оплата лабораторних досліджень, {reference}", terminal, _acq.CallbackUrl(_db.CurrentTenantId ?? ""), ct);
            row.ExternalId = p.PaymentId;
            p = await _acq.WaitAsync(p, ct);
            if (!p.IsFinal)
            {
                try { p = await _acq.CancelAsync(p.PaymentId, null, ct); } catch (ExternalServiceException) { }
                return await DoneAsync(row, p, "Час очікування оплати на терміналі минув");
            }
            return await DoneAsync(row, p, p.IsApproved ? null : p.FailureReason ?? "Оплату відхилено");
        }
        catch (ExternalServiceException ex)
        {
            row.Status = ExchangeStatuses.Failed; row.ResultText = ex.Message; row.CompletedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(CancellationToken.None);
            _log.LogWarning("Термінал {Terminal}: оплата {Reference} не виконана: {Error}", terminal, reference, ex.Message);
            return new PosTerminalResult(false, null, null, null, terminal, ex.Message);
        }
    }

    public async Task<PosTerminalResult> RefundAsync(string registerCode, decimal amount, string reference, string? originalRrn, CancellationToken ct = default)
    {
        var original = await _db.IntegrationExchanges.Where(x => x.System == ExchangeSystems.Payment && x.Operation == ExchangeOperations.PosPurchase && x.Status == ExchangeStatuses.Done
                                                                 && (originalRrn != null ? x.ExternalRef == originalRrn : x.EntityId == registerCode))
            .OrderByDescending(x => x.CreatedOn).FirstOrDefaultAsync(ct);
        if (original?.ExternalId == null) return new PosTerminalResult(false, null, null, null, null, "Не знайдено оплату карткою для повернення");
        var row = new LabIntegrationExchange { System = ExchangeSystems.Payment, Operation = ExchangeOperations.PosRefund, EntityType = "lab_cash_register", EntityId = registerCode, Amount = amount, ExternalId = original.ExternalId, RequestJson = JsonSerializer.Serialize(new { amount, reference, originalRrn }) };
        _db.IntegrationExchanges.Add(row);
        try
        {
            var p = await _acq.CancelAsync(original.ExternalId, amount, ct);
            row.Status = ExchangeStatuses.Done; row.ExternalRef = p.Rrn; row.ResultCode = p.Status; row.CompletedAt = DateTime.UtcNow; row.ResponseJson = JsonSerializer.Serialize(p);
            await _db.SaveChangesAsync(CancellationToken.None);
            return new PosTerminalResult(true, p.ApprovalCode, p.Rrn, p.MaskedPan, p.TerminalId, null, p.PaymentId);
        }
        catch (ExternalServiceException ex)
        {
            row.Status = ExchangeStatuses.Failed; row.ResultText = ex.Message; row.CompletedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(CancellationToken.None);
            return new PosTerminalResult(false, null, null, null, original.EntityId, ex.Message);
        }
    }

    private async Task<PosTerminalResult> DoneAsync(LabIntegrationExchange row, AcquiringPayment p, string? error)
    {
        row.Status = p.IsApproved ? ExchangeStatuses.Done : ExchangeStatuses.Failed;
        row.ResultCode = p.ErrCode ?? p.Status; row.ResultText = error; row.ExternalRef = p.Rrn; row.CompletedAt = DateTime.UtcNow;
        row.ResponseJson = JsonSerializer.Serialize(p);
        await _db.SaveChangesAsync(CancellationToken.None);
        return new PosTerminalResult(p.IsApproved, p.ApprovalCode, p.Rrn, p.MaskedPan, p.TerminalId, error, p.PaymentId);
    }
}
