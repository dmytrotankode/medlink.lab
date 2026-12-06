// Робочий лист, результати, панічні дзвінки, незв'язані результати, батчі; ВКЯ (Вестгард, Леві-Дженнінгс, lockout)
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class WorklistController : LisControllerBase
{
    private readonly WorklistService _worklist;
    private readonly ResultPipelineService _pipeline;
    private readonly ICurrentEmployee _current;
    public WorklistController(WorklistService worklist, ResultPipelineService pipeline, ICurrentEmployee current) { _worklist = worklist; _pipeline = pipeline; _current = current; }

    /// <summary>Рядки робочого листа (join + projection, пагінація).</summary>
    [HttpGet("worklist")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Query([FromQuery] WorklistFilter filter, [FromQuery] PagingQuery paging) => Ok(await _worklist.QueryAsync(filter, paging));

    [HttpGet("worklist/summary")]
    public async Task<IActionResult> Summary() => Ok(await _worklist.SummaryAsync());

    /// <summary>Повторна автоверифікація вибраних (або всіх RESULTED) тестів.</summary>
    [HttpPost("worklist/autoverify")]
    [OperationRight(nameof(ApplicationOperations.ResultsAutoVerify))]
    public async Task<IActionResult> AutoVerify([FromBody] AutoVerifyRequest? req) => Ok(await _pipeline.AutoVerifyAsync(req?.OrderTestIds));

    [HttpGet("worklist/batches")]
    public async Task<IActionResult> Batches([FromQuery] string? status) => Ok(await _worklist.BatchesAsync(status));

    [HttpPost("worklist/batches")]
    [OperationRight(nameof(ApplicationOperations.WorklistBatchCreate))]
    public async Task<IActionResult> CreateBatch([FromBody] BatchRequest req) => StatusCode(201, await _worklist.CreateBatchAsync(req));

    [HttpPut("worklist/batches/{id}")]
    [OperationRight(nameof(ApplicationOperations.WorklistBatchUpdate))]
    public async Task<IActionResult> UpdateBatch(string id, [FromBody] BatchRequest req) => Ok(await _worklist.UpdateBatchAsync(id, req));

    [HttpDelete("worklist/batches/{id}")]
    [OperationRight(nameof(ApplicationOperations.WorklistBatchDelete))]
    public async Task<IActionResult> DeleteBatch(string id) { await _worklist.DeleteBatchAsync(id); return NoContent(); }

    [HttpGet("worklist/batches/{id}/print")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    [Produces("text/html")]
    public async Task<IActionResult> PrintBatch(string id) => Content(await _worklist.BatchPrintHtmlAsync(id), "text/html; charset=utf-8");

    // ------------------------------------------------------------------ results
    /// <summary>Ручне введення результату: каскад норм → прапорець → delta → reflex → автоверифікація.</summary>
    [HttpPut("results/{orderTestId}")]
    public async Task<IActionResult> Enter(string orderTestId, [FromBody] ResultInputRequest req)
        => Ok(await _pipeline.ApplyAsync(new ResultEntry { OrderTestId = orderTestId, NumericValue = req.NumericValue, StringValue = req.StringValue, ReportText = req.ReportText, Comment = req.Comment, Unit = req.Unit, AnalyzerId = req.AnalyzerId, DilutionFactor = req.DilutionFactor, ValueIsFinal = req.ValueIsFinal, MethodCode = req.MethodCode, MethodReason = req.MethodReason, ReasonCode = req.ReasonCode, ReasonText = req.ReasonText }));

    /// <summary>Список причин виправлення/видалення результату (код + назва; для «Інше» текст обов'язковий).</summary>
    [HttpGet("results/correction-reasons")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public IActionResult CorrectionReasons() => Ok(ResultPipelineService.CorrectionReasons());

    [HttpGet("results/{orderTestId}")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Row(string orderTestId) => Ok(await _pipeline.RowAsync(orderTestId));

    /// <summary>Верифікація (LAB_DOCTOR/LAB_ADMIN); при CRIT_* коментар обов'язковий; lockout → override.</summary>
    [HttpPost("results/{orderTestId}/verify")]
    public async Task<IActionResult> Verify(string orderTestId, [FromBody] VerifyRequest? req) => Ok(await _pipeline.VerifyAsync(orderTestId, req ?? new VerifyRequest()));

    [HttpPost("results/verify-batch")]
    public async Task<IActionResult> VerifyBatch([FromBody] VerifyBatchRequest req) => Ok(await _pipeline.VerifyBatchAsync(req));

    [HttpPost("results/{orderTestId}/reject")]
    public async Task<IActionResult> Reject(string orderTestId, [FromBody] ReasonRequest req) => Ok(await _pipeline.RejectAsync(orderTestId, req.Reason));

    [HttpPost("results/{orderTestId}/rerun")]
    public async Task<IActionResult> Rerun(string orderTestId, [FromBody] RerunRequest? req) => Ok(await _pipeline.RerunAsync(orderTestId, req?.Reason, req?.DilutionFactor, req?.MethodCode));

    [HttpGet("results/{orderTestId}/attempts")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Attempts(string orderTestId) => Ok(await _pipeline.AttemptsAsync(orderTestId));

    [HttpPost("results/{orderTestId}/accept-attempt")]
    [OperationRight(nameof(ApplicationOperations.OrderTestAcceptAttempt))]
    public async Task<IActionResult> AcceptAttempt(string orderTestId, [FromBody] AcceptAttemptRequest req) => Ok(await _pipeline.AcceptAttemptAsync(orderTestId, req.AttemptId, req.Comment));

    [HttpPost("results/{orderTestId}/reopen")]
    public async Task<IActionResult> Reopen(string orderTestId, [FromBody] ReasonRequest? req) => Ok(await _pipeline.ReopenAsync(orderTestId, req?.Reason));

    /// <summary>Видалення результату (історія зберігається) → тест PENDING. Причина обов'язкова: тіло {reasonCode, reasonText} (або застарілий ?reason= як текст «Інше»).</summary>
    [HttpDelete("results/{orderTestId}")]
    public async Task<IActionResult> DeleteResult(string orderTestId, [FromQuery] string? reason, [FromBody] DeleteResultRequest? body = null)
        => Ok(await _pipeline.DeleteResultAsync(orderTestId, body?.ReasonCode, body?.ReasonText ?? reason));

    [HttpPost("results/{orderTestId}/assign-analyzer")]
    public async Task<IActionResult> AssignAnalyzer(string orderTestId, [FromBody] AssignAnalyzerRequest req) => Ok(await _pipeline.AssignAnalyzerAsync(orderTestId, req.AnalyzerId));

    /// <summary>Довільна дія машини станів тесту: VERIFY | REJECT | RERUN | REOPEN | DELETE_RESULT | START_ANALYSIS.</summary>
    [HttpPost("results/{orderTestId}/transition")]
    public async Task<IActionResult> Transition(string orderTestId, [FromBody] TransitionRequest req) => Ok(await _pipeline.TransitionAsync(orderTestId, req.Status, req.Comment));

    [HttpGet("results/{orderTestId}/history")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> History(string orderTestId) => Ok(await _pipeline.HistoryAsync(orderTestId));

    [HttpGet("results/{orderTestId}/calculation")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Calculation(string orderTestId) => Ok(await _pipeline.CalculationInfoAsync(orderTestId));

    [HttpPost("orders/{orderId}/recalculate")]
    [OperationRight(nameof(ApplicationOperations.OrderRecalculate))]
    public async Task<IActionResult> Recalculate(string orderId) => Ok(new { orderId, warnings = await _pipeline.RecalculateByUserAsync(orderId) });

    // ------------------------------------------------------------------ unmatched
    [HttpGet("results/unmatched")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Unmatched([FromQuery] bool includeLinked = false) => Ok(await _worklist.UnmatchedAsync(includeLinked));

    [HttpPost("results/unmatched/{id}/link")]
    [OperationRight(nameof(ApplicationOperations.UnmatchedResultLink))]
    public async Task<IActionResult> Link(string id, [FromBody] LinkRequest req) => Ok(await _worklist.LinkUnmatchedAsync(id, req.OrderTestId));

    [HttpDelete("results/unmatched/{id}")]
    [OperationRight(nameof(ApplicationOperations.UnmatchedResultDelete))]
    public async Task<IActionResult> DeleteUnmatched(string id) { await _worklist.DeleteUnmatchedAsync(id); return NoContent(); }

    // ------------------------------------------------------------------ panic
    [HttpGet("panic-calls")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> PanicCalls([FromQuery] DateTime? from, [FromQuery] DateTime? to) => Ok(await _worklist.PanicCallsAsync(from, to));

    [HttpPost("panic-calls")]
    [OperationRight(nameof(ApplicationOperations.PanicCallCreate))]
    public async Task<IActionResult> CreatePanicCall([FromBody] PanicCallRequest req) => StatusCode(201, await _worklist.CreatePanicCallAsync(req));

    [HttpPut("panic-calls/{id}")]
    [OperationRight(nameof(ApplicationOperations.PanicCallUpdate))]
    public async Task<IActionResult> UpdatePanicCall(string id, [FromBody] PanicCallRequest req) => Ok(await _worklist.UpdatePanicCallAsync(id, req));

    [HttpDelete("panic-calls/{id}")]
    [OperationRight(nameof(ApplicationOperations.PanicCallDelete))]
    public async Task<IActionResult> DeletePanicCall(string id) { await _worklist.DeletePanicCallAsync(id); return NoContent(); }

    /// <summary>Критичні результати без зареєстрованого дзвінка.</summary>
    [HttpGet("panic/pending")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> PanicPending() => Ok(await _worklist.PanicPendingAsync());
}

public sealed class LinkRequest { public string OrderTestId { get; set; } = ""; }

[LabModule(LabModules.Qc)]
public sealed class QcController : LisControllerBase
{
    private readonly QcService _qc;
    public QcController(QcService qc) => _qc = qc;

    [HttpGet("qc/materials")]
    public async Task<IActionResult> Materials([FromQuery] string? analyzerId, [FromQuery] bool? isActive) => Ok(await _qc.MaterialsAsync(analyzerId, isActive));

    [HttpGet("qc/materials/{id}")]
    public async Task<IActionResult> Material(string id) => Ok(await _qc.MaterialAsync(id));

    [HttpPost("qc/materials")]
    [OperationRight(nameof(ApplicationOperations.QcMaterialCreate))]
    public async Task<IActionResult> CreateMaterial([FromBody] QcMaterialRequest req) => StatusCode(201, await _qc.CreateMaterialAsync(req));

    [HttpPut("qc/materials/{id}")]
    [OperationRight(nameof(ApplicationOperations.QcMaterialUpdate))]
    public async Task<IActionResult> UpdateMaterial(string id, [FromBody] QcMaterialRequest req) => Ok(await _qc.UpdateMaterialAsync(id, req));

    [HttpDelete("qc/materials/{id}")]
    [OperationRight(nameof(ApplicationOperations.QcMaterialDelete))]
    public async Task<IActionResult> DeleteMaterial(string id) { await _qc.DeleteMaterialAsync(id); return NoContent(); }

    [HttpDelete("qc/materials/{id}/targets/{targetId}")]
    [OperationRight(nameof(ApplicationOperations.QcTargetDelete))]
    public async Task<IActionResult> DeleteTarget(string id, string targetId) { await _qc.DeleteTargetAsync(id, targetId); return NoContent(); }

    /// <summary>Дані карти Леві-Дженнінгса з оцінкою правил і статусом (OK|WARNING|LOCKOUT).</summary>
    [HttpGet("qc/levey-jennings")]
    public async Task<IActionResult> LeveyJennings([FromQuery] string? analyzerId, [FromQuery] string testCode, [FromQuery] string? materialId, [FromQuery] int days = 30)
        => Ok(await _qc.LeveyJenningsAsync(analyzerId, testCode, materialId, days));

    [HttpGet("qc/results")]
    public async Task<IActionResult> Results([FromQuery] string? materialId, [FromQuery] string? testCode, [FromQuery] int days = 30) => Ok(await _qc.ResultsAsync(materialId, testCode, days));

    /// <summary>Внесення контрольного результату → оцінка Вестгарда → lockout при бракувальних правилах.</summary>
    [HttpPost("qc/results")]
    [OperationRight(nameof(ApplicationOperations.QcResultAdd))]
    public async Task<IActionResult> AddResult([FromBody] QcResultRequest req) => StatusCode(201, await _qc.AddResultAsync(req));

    [HttpPut("qc/results/{id}")]
    [OperationRight(nameof(ApplicationOperations.QcResultUpdate))]
    public async Task<IActionResult> UpdateResult(string id, [FromBody] QcResultRequest req) => Ok(await _qc.UpdateResultAsync(id, req));

    [HttpDelete("qc/results/{id}")]
    [OperationRight(nameof(ApplicationOperations.QcResultDelete))]
    public async Task<IActionResult> DeleteResult(string id) { await _qc.DeleteResultAsync(id); return NoContent(); }

    [HttpGet("qc/lockouts")]
    public async Task<IActionResult> Lockouts([FromQuery] bool? active, [FromQuery] string? analyzerId) => Ok(await _qc.LockoutsAsync(active, analyzerId));

    [HttpPost("qc/lockouts")]
    [OperationRight(nameof(ApplicationOperations.LockoutCreate))]
    public async Task<IActionResult> CreateLockout([FromBody] LockoutCreateRequest req) => StatusCode(201, await _qc.CreateLockoutAsync(req.AnalyzerId, req.TestCode, req.Reason));

    /// <summary>Розблокування з протоколом (причина + коригувальна дія).</summary>
    [HttpPost("qc/lockouts/{id}/resolve")]
    [OperationRight(nameof(ApplicationOperations.LockoutResolve))]
    public async Task<IActionResult> Resolve(string id, [FromBody] LockoutResolveRequest req) => Ok(await _qc.ResolveLockoutAsync(id, req));

    /// <summary>Протокол розблокування для друку (FR-PRN-005); право — як у переліку блокувань.</summary>
    [HttpGet("qc/lockouts/{id}/protocol")]
    public async Task<IActionResult> LockoutProtocol(string id) => Content(await _qc.LockoutProtocolHtmlAsync(id), "text/html; charset=utf-8");

    [HttpDelete("qc/lockouts/{id}")]
    [OperationRight(nameof(ApplicationOperations.LockoutDelete))]
    public async Task<IActionResult> DeleteLockout(string id) { await _qc.DeleteLockoutAsync(id); return NoContent(); }

    [HttpGet("qc/report")]
    public async Task<IActionResult> Report([FromQuery] string? analyzerId, [FromQuery] DateTime? from, [FromQuery] DateTime? to) => Ok(await _qc.ReportAsync(analyzerId, from, to));
}

public sealed class LockoutCreateRequest
{
    public string AnalyzerId { get; set; } = "";
    public string? TestCode { get; set; }
    public string Reason { get; set; } = "";
}

public sealed class CalibrationController : LisControllerBase
{
    private readonly CalibrationService _cal;
    public CalibrationController(CalibrationService cal) => _cal = cal;

    [HttpGet("calibrations")]
    [OperationRight(nameof(ApplicationOperations.CalibrationsRead))]
    public async Task<IActionResult> List([FromQuery] string? analyzerId, [FromQuery] string? testCode, [FromQuery] string? status, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => Ok(await _cal.ListAsync(analyzerId, testCode, status, from, to));

    [HttpGet("calibrations/summary")]
    [OperationRight(nameof(ApplicationOperations.CalibrationsRead))]
    public async Task<IActionResult> Summary([FromQuery] string? analyzerId) => Ok(await _cal.SummaryAsync(analyzerId));

    [HttpGet("calibrations/check")]
    [OperationRight(nameof(ApplicationOperations.CalibrationsRead))]
    public async Task<IActionResult> Check([FromQuery] string analyzerId, [FromQuery] string testCode) => Ok(await _cal.CheckEndpointAsync(analyzerId, testCode));

    [HttpGet("calibrations/{id}")]
    [OperationRight(nameof(ApplicationOperations.CalibrationsRead))]
    public async Task<IActionResult> Get(string id) => Ok(await _cal.GetAsync(id));

    [HttpPost("calibrations")]
    [OperationRight(nameof(ApplicationOperations.CalibrationCreate))]
    public async Task<IActionResult> Create([FromBody] CalibrationRequest req) => StatusCode(201, await _cal.CreateAsync(req));

    [HttpPut("calibrations/{id}")]
    [OperationRight(nameof(ApplicationOperations.CalibrationUpdate))]
    public async Task<IActionResult> Update(string id, [FromBody] CalibrationUpdateRequest req) => Ok(await _cal.UpdateAsync(id, req));

    [HttpDelete("calibrations/{id}")]
    [OperationRight(nameof(ApplicationOperations.CalibrationDelete))]
    public async Task<IActionResult> Delete(string id, [FromQuery] string? reason) { await _cal.DeleteAsync(id, reason); return NoContent(); }
}

public sealed class CriticalAlertsController : LisControllerBase
{
    private readonly CriticalAlertService _svc;
    public CriticalAlertsController(CriticalAlertService svc) => _svc = svc;

    [HttpGet("critical-alerts")]
    [OperationRight(nameof(ApplicationOperations.CriticalAlertsRead))]
    public async Task<IActionResult> List([FromQuery] string? status, [FromQuery] DateTime? from, [FromQuery] DateTime? to) => Ok(await _svc.ListAsync(status, from, to));

    [HttpPost("critical-alerts/run")]
    [OperationRight(nameof(ApplicationOperations.CriticalAlertsRun))]
    public async Task<IActionResult> Run() => Ok(await _svc.RunNowAsync());

    /// <summary>Внутрішні сповіщення ЛІС: непідтверджені критичні результати, адресовані поточному співробітнику (лікар, ланка ескалації).</summary>
    [HttpGet("critical-alerts/mine")]
    public async Task<IActionResult> Mine([FromServices] CriticalAckService ack) => Ok(await ack.MineAsync());

    /// <summary>Підтвердити прочитання в ЛІС: адресат сповіщення або право «Критичні результати: Обробити зараз».</summary>
    [HttpPost("critical-alerts/{id}/ack")]
    public async Task<IActionResult> Ack(string id, [FromServices] CriticalAckService ack) => Ok(await ack.AckInLisAsync(id));

    /// <summary>Месенджери поточного співробітника для сповіщень про критичні результати (Telegram / Viber бот).</summary>
    [HttpGet("critical-alerts/my-messengers")]
    public async Task<IActionResult> MyMessengers([FromServices] Services.Notifications.MessengerLinkService links, [FromServices] ICurrentEmployee current) =>
        Ok(await links.EmployeeListAsync(current.EmployeeId));

    [HttpDelete("critical-alerts/my-messengers/{channel}")]
    public async Task<IActionResult> MyMessengerUnlink(string channel, [FromServices] Services.Notifications.MessengerLinkService links, [FromServices] ICurrentEmployee current) =>
        Ok(await links.EmployeeUnlinkAsync(current.EmployeeId, channel));
}

/// <summary>Підтвердження лікарем за посиланням із повідомлення (підписаний код t, без входу до ЛІС).</summary>
[Microsoft.AspNetCore.Authorization.AllowAnonymous]
public sealed class CriticalAckController : LisControllerBase
{
    private readonly CriticalAckService _svc;
    public CriticalAckController(CriticalAckService svc) => _svc = svc;

    [HttpGet("critical-ack/{id}")]
    public async Task<IActionResult> Get(string id, [FromQuery] string? t) => Ok(await _svc.LinkInfoAsync(id, t));

    [HttpPost("critical-ack/{id}")]
    public async Task<IActionResult> Ack(string id, [FromQuery] string? t) => Ok(await _svc.AckByLinkAsync(id, t));
}
