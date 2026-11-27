using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class PathologyController : LisControllerBase
{
    private readonly PathologyService _svc;
    public PathologyController(PathologyService svc) => _svc = svc;

    [HttpGet("pathology/incoming")]
    [OperationRight(nameof(ApplicationOperations.PathologyRead))]
    public async Task<IActionResult> Incoming() => Ok(await _svc.IncomingAsync());

    [HttpPost("pathology/referrals")]
    [OperationRight(nameof(ApplicationOperations.PathologyReferralCreate))]
    public async Task<IActionResult> Create([FromBody] PathologyReferralRequest req) => StatusCode(201, await _svc.CreateReferralAsync(req));

    [HttpPost("pathology/incoming/{id}/accept")]
    [OperationRight(nameof(ApplicationOperations.PathologyIntakeAccept))]
    public async Task<IActionResult> Accept(string id, [FromBody] PathAcceptRequest req) => Ok(await _svc.AcceptAsync(id, req));

    [HttpPost("pathology/incoming/{id}/reject")]
    [OperationRight(nameof(ApplicationOperations.PathologyIntakeReject))]
    public async Task<IActionResult> Reject(string id, [FromBody] PathRejectRequest req) => Ok(await _svc.RejectAsync(id, req));

    [HttpPost("pathology/incoming/{id}/query")]
    [OperationRight(nameof(ApplicationOperations.PathologyIntakeQuery))]
    public async Task<IActionResult> Query(string id, [FromBody] PathQueryRequest req) => Ok(await _svc.QueryAsync(id, req));

    [HttpGet("pathology/cases")]
    [OperationRight(nameof(ApplicationOperations.PathologyRead))]
    public async Task<IActionResult> Cases([FromQuery] string? stage, [FromQuery] string? src, [FromQuery] string? q, [FromQuery] string? group) => Ok(await _svc.CasesAsync(stage, src, q, group));

    [HttpGet("pathology/summary")]
    [OperationRight(nameof(ApplicationOperations.PathologyRead))]
    public async Task<IActionResult> Summary() => Ok(await _svc.SummaryAsync());

    [HttpGet("pathology/cases/{id}")]
    [OperationRight(nameof(ApplicationOperations.PathologyRead))]
    public async Task<IActionResult> Case(string id) => Ok(await _svc.CaseAsync(id));

    [HttpPut("pathology/cases/{id}/gross")]
    [OperationRight(nameof(ApplicationOperations.PathologyGrossSave))]
    public async Task<IActionResult> Gross(string id, [FromBody] PathGrossRequest req) => Ok(await _svc.SaveGrossAsync(id, req));

    [HttpPost("pathology/cases/{id}/blocks")]
    [OperationRight(nameof(ApplicationOperations.PathologyGrossSave))]
    public async Task<IActionResult> Blocks(string id, [FromBody] PathGrossRequest req) => Ok(await _svc.SaveGrossAsync(id, req));

    [HttpPost("pathology/scan")]
    [OperationRight(nameof(ApplicationOperations.PathologyStageScan))]
    public async Task<IActionResult> Scan([FromBody] PathScanRequest req) => Ok(await _svc.ScanAsync(req));

    [HttpPost("pathology/cases/{id}/advance")]
    [OperationRight(nameof(ApplicationOperations.PathologyStageAdvance))]
    public async Task<IActionResult> Advance(string id, [FromBody] PathScanRequest req) => Ok(await _svc.AdvanceAsync(id, req));

    [HttpPost("pathology/cases/{id}/additional")]
    [OperationRight(nameof(ApplicationOperations.PathologyAdditionalStudy))]
    public async Task<IActionResult> Additional(string id, [FromBody] PathAdditionalRequest req) => Ok(await _svc.AdditionalAsync(id, req));

    [HttpPost("pathology/slides/{id}/ready")]
    [OperationRight(nameof(ApplicationOperations.PathologySlideReady))]
    public async Task<IActionResult> SlideReady(string id) => Ok(await _svc.SlideReadyAsync(id));

    [HttpPut("pathology/cases/{id}/report")]
    [OperationRight(nameof(ApplicationOperations.PathologyReportSave))]
    public async Task<IActionResult> Report(string id, [FromBody] PathReportRequest req) => Ok(await _svc.SaveReportAsync(id, req));

    [HttpPost("pathology/cases/{id}/report/preliminary")]
    [OperationRight(nameof(ApplicationOperations.PathologyReportPreliminary))]
    public async Task<IActionResult> Preliminary(string id, [FromBody] PathPreliminaryRequest req) => Ok(await _svc.PreliminaryAsync(id, req));

    [HttpPost("pathology/cases/{id}/report/sign")]
    [OperationRight(nameof(ApplicationOperations.PathologyReportSign))]
    public async Task<IActionResult> Sign(string id, [FromBody] PathSignRequest req) => Ok(await _svc.SignAsync(id, req));

    [HttpPost("pathology/cases/{id}/report/addendum")]
    [OperationRight(nameof(ApplicationOperations.PathologyAddendum))]
    public async Task<IActionResult> Addendum(string id, [FromBody] PathAddendumRequest req) => Ok(await _svc.AddendumAsync(id, req));

    [HttpPost("pathology/cases/{id}/cito-notice")]
    [OperationRight(nameof(ApplicationOperations.PathologyCitoNotice))]
    public async Task<IActionResult> CitoNotice(string id, [FromBody] PathCitoNoticeRequest req) => Ok(await _svc.CitoNoticeAsync(id, req));

    [HttpGet("pathology/archive")]
    [OperationRight(nameof(ApplicationOperations.PathologyRead))]
    public async Task<IActionResult> Archive([FromQuery] string? q, [FromQuery] string? status) => Ok(await _svc.ArchiveAsync(q, status));

    [HttpPost("pathology/blocks/{id}/issue")]
    [OperationRight(nameof(ApplicationOperations.PathologyBlockIssue))]
    public async Task<IActionResult> Issue(string id, [FromBody] PathIssueRequest req) => Ok(await _svc.IssueAsync(id, req));

    [HttpGet("pathology/issues/{id}/act.pdf")]
    [OperationRight(nameof(ApplicationOperations.PathologyRead))]
    public async Task<IActionResult> IssueAct(string id) => File(await _svc.IssueActPdfAsync(id), "application/pdf", "issue-act.pdf");

    [HttpPost("pathology/blocks/{id}/return")]
    [OperationRight(nameof(ApplicationOperations.PathologyBlockReturn))]
    public async Task<IActionResult> Return(string id) => Ok(await _svc.ReturnAsync(id));

    [HttpPost("pathology/slides/{id}/dispose")]
    [OperationRight(nameof(ApplicationOperations.PathologySlideDispose))]
    public async Task<IActionResult> DisposeSlide(string id, [FromBody] PathDisposeRequest req) => Ok(await _svc.DisposeSlideAsync(id, req));

    [HttpPut("pathology/blocks/{id}/storage")]
    [OperationRight(nameof(ApplicationOperations.PathologyBlockStorageSet))]
    public async Task<IActionResult> SetStorage(string id, [FromBody] PathStorageRequest req) => Ok(await _svc.SetStorageAsync(id, req));

    [HttpGet("pathology/rooms")]
    [OperationRight(nameof(ApplicationOperations.PathologyRead))]
    public async Task<IActionResult> Rooms() => Ok(await _svc.RoomsAsync());

    [HttpPost("pathology/rooms")]
    [OperationRight(nameof(ApplicationOperations.PathologyRoomCreate))]
    public async Task<IActionResult> AddRoom([FromBody] PathRoomRequest req) => Ok(await _svc.AddRoomAsync(req));

    [HttpPut("pathology/methods/{code}/price")]
    [OperationRight(nameof(ApplicationOperations.PathologyMethodPriceSet))]
    public async Task<IActionResult> MethodPrice(string code, [FromBody] PathMethodPriceRequest req) => Ok(await _svc.SetMethodPriceAsync(code, req));

    [HttpGet("pathology/staff")]
    [OperationRight(nameof(ApplicationOperations.PathologyRead))]
    public async Task<IActionResult> Staff() => Ok(await _svc.StaffAsync());

    [HttpPost("pathology/cases/{id}/dispatch")]
    [OperationRight(nameof(ApplicationOperations.PathologyReportDispatch))]
    public async Task<IActionResult> Dispatch(string id, [FromBody] PathDispatchRequest req) => Ok(await _svc.DispatchAsync(id, req));

    [HttpGet("pathology/cases/{id}/dispatches")]
    [OperationRight(nameof(ApplicationOperations.PathologyRead))]
    public async Task<IActionResult> Dispatches(string id) => Ok(await _svc.DispatchesAsync(id));

    [HttpPost("pathology/cases/{id}/prepare")]
    [OperationRight(nameof(ApplicationOperations.CytologyPrepare))]
    public async Task<IActionResult> Prepare(string id, [FromBody] PathPrepareRequest req) => Ok(await _svc.PrepareAsync(id, req));

    [HttpPost("pathology/cases/{id}/prepare-repeat")]
    [OperationRight(nameof(ApplicationOperations.CytologyPrepareRepeat))]
    public async Task<IActionResult> PrepareRepeat(string id, [FromBody] PathRepeatRequest req) => Ok(await _svc.RepeatPrepAsync(id, req));

    [HttpPost("pathology/cases/{id}/screening")]
    [OperationRight(nameof(ApplicationOperations.CytologyScreening))]
    public async Task<IActionResult> Screening(string id, [FromBody] PathScreeningRequest req) => Ok(await _svc.ScreeningAsync(id, req));

    [HttpGet("pathology/cytology/analytics")]
    [OperationRight(nameof(ApplicationOperations.PathologyJournalRead))]
    public async Task<IActionResult> CytoAnalytics() => Ok(await _svc.CytoAnalyticsAsync());

    [HttpGet("pathology/dictionaries")]
    [OperationRight(nameof(ApplicationOperations.PathologyRead))]
    public async Task<IActionResult> Dictionaries() => Ok(await _svc.DictionariesAsync());

    [HttpGet("pathology/cases/{id}/form014")]
    [OperationRight(nameof(ApplicationOperations.PathologyRead))]
    public async Task<IActionResult> Form014(string id) => Ok(await _svc.Form014Async(id));

    [HttpGet("pathology/cases/{id}/form014.pdf")]
    [OperationRight(nameof(ApplicationOperations.PathologyRead))]
    public async Task<IActionResult> Form014Pdf(string id, [FromQuery] string? sides) => File(await _svc.Form014PdfAsync(id, sides), "application/pdf", "form014.pdf");

    /// <summary>Відповідь направника на запит уточнення (FR-PAT-002): вхідна подія QUERY_ANSWER у подіях справи.</summary>
    [HttpPost("pathology/incoming/{id}/query-answer")]
    [OperationRight(nameof(ApplicationOperations.PathologyQueryAnswer))]
    public async Task<IActionResult> QueryAnswer(string id, [FromBody] PathQueryAnswerRequest req) => Ok(await _svc.QueryAnswerAsync(id, req));

    /// <summary>Етикетки справи (FR-PAT-006): what = all | containers | blocks | slides; size = 30x20 | 50x25 | a4.</summary>
    [HttpGet("pathology/cases/{id}/labels.pdf")]
    [OperationRight(nameof(ApplicationOperations.PathologyLabelsPrint))]
    public async Task<IActionResult> Labels(string id, [FromQuery] string? what, [FromQuery] string? size) => File(await _svc.LabelsPdfAsync(id, what, size), "application/pdf", "pathology-labels.pdf");

    /// <summary>Лоти антитіл і реагентів на складі (FR-PAT-027): code — маркер ІГХ або код методики.</summary>
    [HttpGet("pathology/reagent-lots")]
    [OperationRight(nameof(ApplicationOperations.PathologyRead))]
    public async Task<IActionResult> ReagentLots([FromQuery] string? code) => Ok(await _svc.ReagentLotsAsync(code));

    /// <summary>Списання антитіла/реагенту зі складу на скельце з лотом і строком придатності (FR-PAT-027).</summary>
    [HttpPost("pathology/slides/{id}/reagent")]
    [OperationRight(nameof(ApplicationOperations.PathologyReagentWriteOff))]
    public async Task<IActionResult> SlideReagent(string id, [FromBody] PathReagentRequest req) => Ok(await _svc.SlideReagentAsync(id, req));

    /// <summary>Задачі завідувача за простроченим поверненням з архіву (FR-PAT-072): status = OPEN | DONE | all.</summary>
    [HttpGet("pathology/archive/tasks")]
    [OperationRight(nameof(ApplicationOperations.PathologyRead))]
    public async Task<IActionResult> ArchiveTasks([FromQuery] string? status) => Ok(await _svc.ArchiveTasksAsync(status));

    [HttpPost("pathology/archive/tasks/{id}/close")]
    [OperationRight(nameof(ApplicationOperations.PathologyArchiveTaskClose))]
    public async Task<IActionResult> CloseArchiveTask(string id, [FromBody] PathArchiveTaskCloseRequest req) => Ok(await _svc.CloseArchiveTaskAsync(id, req));

    /// <summary>Довідник МКХ-О (FR-PAT-101): додати або змінити код; видалити код, що не використаний у висновках.</summary>
    [HttpPut("pathology/icdo")]
    [OperationRight(nameof(ApplicationOperations.PathologyIcdoEdit))]
    public async Task<IActionResult> SaveIcdo([FromBody] PathIcdoRequest req) => Ok(await _svc.SaveIcdoAsync(req));

    [HttpDelete("pathology/icdo/{axis}/{code}")]
    [OperationRight(nameof(ApplicationOperations.PathologyIcdoEdit))]
    public async Task<IActionResult> DeleteIcdo(string axis, string code) { await _svc.DeleteIcdoAsync(axis, Uri.UnescapeDataString(code)); return NoContent(); }
}
