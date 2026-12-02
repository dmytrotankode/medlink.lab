// Реалізації точок розширення каси (CashExtensionPoints) на клієнтах зовнішніх сервісів:
// ACQUIRING — POS-термінал через платіжного провайдера (PosTerminalClient), CHECKBOX — ПРРО за протоколом Checkbox (PrroCheckboxClient).
using System.Text.Json;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Services.Integrations;

namespace MedLink.LIS.Api.Services.Cash.External;

/// <summary>Оплата карткою на POS-терміналі каси (Lab:Cash:Pos:Provider = ACQUIRING).</summary>
public sealed class AcquiringPaymentTerminal : IPaymentTerminal
{
    private readonly PosTerminalClient _pos;
    private readonly AcquiringClient _acq;

    public AcquiringPaymentTerminal(PosTerminalClient pos, AcquiringClient acq) { _pos = pos; _acq = acq; }

    public string Code => PosTerminalClient.AdapterCode;
    public string Caption => "POS-термінал платіжного провайдера";
    public bool IsConfigured => _acq.IsConfigured;

    public async Task<PaymentTerminalResult> InitiateAsync(PaymentTerminalRequest request, CancellationToken ct = default)
    {
        if (!_pos.IsAvailable(request.RegisterCode))
            return new PaymentTerminalResult(PaymentTerminalStatuses.Error, Error: $"Для каси {request.RegisterCode} не налаштовано POS-термінал. Проведіть оплату на терміналі й внесіть код авторизації з чека.");
        // Клієнт чекає рішення банку сам (опитування до MaxWaitSeconds; після тайм-ауту операцію на терміналі скасовано)
        var r = await _pos.PurchaseAsync(request.RegisterCode, request.Amount, request.Reference, ct);
        return Map(r);
    }

    public async Task<PaymentTerminalResult> GetStatusAsync(string transactionId, CancellationToken ct = default)
    {
        try
        {
            var p = await _acq.GetAsync(transactionId, ct);
            var status = p.IsApproved ? PaymentTerminalStatuses.Approved : p.IsFinal ? PaymentTerminalStatuses.Declined : PaymentTerminalStatuses.Pending;
            return new PaymentTerminalResult(status, p.PaymentId, p.ApprovalCode, p.Rrn, p.MaskedPan, p.TerminalId, p.IsFinal && !p.IsApproved ? p.FailureReason ?? "Оплату відхилено" : null);
        }
        catch (ExternalServiceException ex) { return new PaymentTerminalResult(PaymentTerminalStatuses.Error, transactionId, Error: ex.Message); }
    }

    public async Task<PaymentTerminalResult> RefundAsync(PaymentTerminalRefundRequest request, CancellationToken ct = default)
    {
        if (!_pos.IsAvailable(request.RegisterCode))
            return new PaymentTerminalResult(PaymentTerminalStatuses.Error, Error: $"Для каси {request.RegisterCode} не налаштовано POS-термінал");
        var r = await _pos.RefundAsync(request.RegisterCode, request.Amount, request.Reference, request.OriginalRrn, ct);
        return Map(r);
    }

    private static PaymentTerminalResult Map(PosTerminalResult r) =>
        new(r.Approved ? PaymentTerminalStatuses.Approved : PaymentTerminalStatuses.Declined, r.PaymentId, r.AuthCode, r.Rrn, r.CardMask, r.TerminalId, r.Approved ? null : r.Error ?? "Оплату відхилено");
}

/// <summary>ПРРО Checkbox: обирається в картці каси (adapterCode = CHECKBOX).</summary>
public sealed class CheckboxFiscalRegistrar : IFiscalRegistrar
{
    public const string AdapterCode = "CHECKBOX";
    private readonly PrroCheckboxClient _prro;

    public CheckboxFiscalRegistrar(PrroCheckboxClient prro) => _prro = prro;

    public string Code => AdapterCode;
    public string Caption => "ПРРО Checkbox";
    public bool IsConfigured => _prro.IsConfigured;

    public async Task<FiscalShiftResult> OpenShiftAsync(FiscalShiftRequest request, CancellationToken ct = default)
    {
        try { return new FiscalShiftResult(FiscalShiftStatuses.Opened, await _prro.EnsureShiftAsync(request.RegisterCode, ct)); }
        catch (ExternalServiceException ex) { return new FiscalShiftResult(FiscalShiftStatuses.Failed, Error: ex.Message); }
    }

    public async Task<FiscalResult> FiscalizeAsync(FiscalRequest request, CancellationToken ct = default)
    {
        var r = await _prro.FiscalizeAsync(new PrroSale(request.RegisterCode, request.Kind, request.Amount, request.Method, request.OrderNumber, request.ReceiptNumber, request.PaymentId), ct);
        return new FiscalResult(r.Status, r.FiscalCode, r.Error, r.ReceiptId);
    }

    /// <summary>Ідентифікатор чека задає ЛІС, тож повторна відправка в Checkbox не створює дубля, а повертає стан уже прийнятого чека.</summary>
    public Task<FiscalResult> GetReceiptStatusAsync(string externalId, FiscalRequest request, CancellationToken ct = default) => FiscalizeAsync(request, ct);

    public async Task<FiscalShiftResult> CloseShiftAsync(FiscalShiftRequest request, CancellationToken ct = default)
    {
        var z = await _prro.CloseShiftAsync(request.RegisterCode, ct);
        return z.Error != null
            ? new FiscalShiftResult(FiscalShiftStatuses.Failed, request.ExternalShiftId, Error: z.Error)
            : new FiscalShiftResult(FiscalShiftStatuses.Closed, request.ExternalShiftId, z.FiscalCode ?? z.ReportId, null, JsonSerializer.SerializeToElement(z, ExternalHttp.Json));
    }
}
