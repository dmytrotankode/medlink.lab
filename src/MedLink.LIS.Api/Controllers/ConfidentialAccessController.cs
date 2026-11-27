// Видача кодованого результату за кодом і PIN (FR-GAP-004.5) і журнал доступу до результатів (FR-GAP-005, FR-GAP-004.6).
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Api.Models;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class ConfidentialAccessController : LisControllerBase
{
    private readonly ConfidentialIssueService _svc;
    public ConfidentialAccessController(ConfidentialIssueService svc) => _svc = svc;

    /// <summary>Видача кодованого результату: {code, pin} → HTML-бланк зі значеннями. Невірний PIN — 409 PIN_INVALID; 5 спроб — 409 PIN_LOCKED; повтор — 409 PIN_ALREADY_USED.</summary>
    [HttpPost("confidential/issue")]
    [OperationRight(nameof(ApplicationOperations.ConfidentialResultsIssue))]
    [Produces("text/html")]
    public async Task<IActionResult> Issue([FromBody] PinIssueRequest req)
    {
        var (html, orderId, number, failure) = await _svc.IssueAsync(req, Request.Host.Value);
        if (failure != null)
            return new ContentResult
            {
                StatusCode = 409,
                ContentType = "application/problem+json; charset=utf-8",
                Content = System.Text.Json.JsonSerializer.Serialize(new { type = "https://medlink.ua/problems/" + failure.Code, title = "Конфлікт стану", status = 409, detail = failure.Message, instance = Request.Path.Value, code = failure.Code }, new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping })
            };
        Response.Headers["X-MedLink-Order-Id"] = orderId;
        Response.Headers["X-MedLink-Order-Number"] = number;
        return Content(html, "text/html; charset=utf-8");
    }

    /// <summary>Новий PIN / розблокування видачі (лікар-лаборант, право ConfidentialResultsRead). PIN повертається один раз.</summary>
    [HttpPost("orders/{id}/anonymous-pin/reset")]
    [OperationRight(nameof(ApplicationOperations.ConfidentialResultsRead))]
    public async Task<IActionResult> ResetPin(string id, [FromBody] ReasonRequest? req) => Ok(await _svc.ResetPinAsync(id, req?.Reason));

    /// <summary>
    /// Журнал доступу до результатів за період (FR-GAP-005): orderId, patientId, employeeId, action (через кому), confidentialOnly=true —
    /// звіт «Доступ до конфіденційних результатів» (FR-GAP-004.6). format=json|xlsx|pdf; формування — у lab_report_run, експорт — у самому журналі.
    /// </summary>
    [HttpGet("result-access-log")]
    [OperationRight(nameof(ApplicationOperations.ResultAccessLogRead))]
    public async Task<IActionResult> AccessLog([FromQuery] ConfidentialIssueService.AccessFilter f, [FromQuery] string format = "json")
    {
        var table = await _svc.AccessReportAsync(f);
        var fmt = format.ToLowerInvariant();
        await _svc.LogAccessReportRunAsync(f, fmt, table.Rows.Count);
        return ReportTableResults.Render(this, table, fmt, table.Type);
    }
}
