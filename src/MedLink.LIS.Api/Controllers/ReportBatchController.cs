// Пакетна видача бланків, журнал доставки, автовідправка контрагентам, акти передачі, журнал друку (FR-GAP-070.1…070.3, FR-TND-029/030).
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;


public sealed class ReportBatchController : LisControllerBase
{
    private readonly ReportBatchService _svc;
    public ReportBatchController(ReportBatchService svc) => _svc = svc;

    /// <summary>Готові направлення для пакетної видачі: from/to (дата верифікації), departmentId (пункт), doctorId, payerId, state=all|notPrinted|notSent.</summary>
    [HttpGet("report-batch/candidates")]
    [OperationRight(nameof(ApplicationOperations.ReportBatchIssue))]
    public async Task<IActionResult> Candidates([FromQuery] BatchFilter f) => Ok(await _svc.CandidatesAsync(f));

    /// <summary>Пакетний друк: orderIds або filter → один PDF з титульним аркушем (format=pdf) чи ZIP (format=zip). Заголовки X-Printed / X-Skipped / X-Batch-Id.</summary>
    [HttpPost("report-batch/print")]
    [OperationRight(nameof(ApplicationOperations.ReportBatchIssue))]
    public async Task<IActionResult> Print([FromBody] BatchPrintRequest req)
    {
        var r = await _svc.PrintAsync(req, Request.Host.Value);
        Response.Headers["X-Printed"] = r.Printed.ToString();
        Response.Headers["X-Skipped"] = r.Skipped.ToString();
        Response.Headers["X-Batch-Id"] = r.BatchId;
        return File(r.Content, r.ContentType, r.FileName);
    }

    /// <summary>Журнал доставки бланків: orderId, channel, status, період.</summary>
    [HttpGet("report-deliveries")]
    [OperationRight(nameof(ApplicationOperations.ReportBatchIssue))]
    public async Task<IActionResult> Deliveries([FromQuery] string? orderId, [FromQuery] string? channel, [FromQuery] string? status, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int take = 200)
        => Ok(await _svc.DeliveriesAsync(orderId, channel, status, from, to, take));

    [HttpGet("report-delivery-settings")]
    [OperationRight(nameof(ApplicationOperations.ReportDeliverySettings))]
    public async Task<IActionResult> Settings() => Ok(await _svc.SettingsAsync());

    [HttpPost("report-delivery-settings")]
    [OperationRight(nameof(ApplicationOperations.ReportDeliverySettings))]
    public async Task<IActionResult> CreateSetting([FromBody] DeliverySettingRequest r) => Ok(await _svc.SaveSettingAsync(null, r));

    [HttpPut("report-delivery-settings/{id}")]
    [OperationRight(nameof(ApplicationOperations.ReportDeliverySettings))]
    public async Task<IActionResult> UpdateSetting(string id, [FromBody] DeliverySettingRequest r) => Ok(await _svc.SaveSettingAsync(id, r));

    [HttpDelete("report-delivery-settings/{id}")]
    [OperationRight(nameof(ApplicationOperations.ReportDeliverySettings))]
    public async Task<IActionResult> DeleteSetting(string id) { await _svc.DeleteSettingAsync(id); return NoContent(); }

    /// <summary>Ручний запуск проходу автовідправки (те саме виконує фоновий процес).</summary>
    [HttpPost("report-deliveries/run")]
    [OperationRight(nameof(ApplicationOperations.ReportDeliverySettings))]
    public async Task<IActionResult> Run(CancellationToken ct) => Ok(new { processed = await _svc.RunDeliveriesAsync(ct) });

    [HttpPost("report-handover-acts")]
    [OperationRight(nameof(ApplicationOperations.ReportBatchIssue))]
    public async Task<IActionResult> CreateAct([FromBody] HandoverRequest r)
    {
        var a = await _svc.CreateHandoverAsync(r, Request.Host.Value);
        return Ok(new { a.Id, a.Number, a.ActDate, a.OrdersCount, a.Sheets, a.RecipientName, a.Sha256 });
    }

    [HttpGet("report-handover-acts")]
    [OperationRight(nameof(ApplicationOperations.ReportBatchIssue))]
    public async Task<IActionResult> Acts([FromQuery] DateTime? from, [FromQuery] DateTime? to) => Ok(await _svc.HandoverActsAsync(from, to));

    [HttpGet("report-handover-acts/{id}/pdf")]
    [OperationRight(nameof(ApplicationOperations.ReportBatchIssue))]
    public async Task<IActionResult> ActPdf(string id)
    {
        var a = await _svc.HandoverActAsync(id);
        return File(a.Pdf ?? Array.Empty<byte>(), "application/pdf", $"{a.Number}.pdf");
    }

    /// <summary>Журнал друку бланків направлення (FR-TND-029): дата й час, користувач, канал, версія бланка.</summary>
    [HttpGet("orders/{id}/print-log")]
    public async Task<IActionResult> PrintLog(string id) => Ok(await _svc.PrintLogAsync(id));
}
