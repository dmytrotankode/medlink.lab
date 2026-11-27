// Розширений ВКЯ і ЗОЯ (ISO 15189 §7.3.7): TEa, Sigma, правила, невизначеність, EWMA/Z, зміна лоту, мітки подій, підписи,
// зіставність приладів, верифікація методик (FR-QC-010…016, FR-TL-006, FR-GAP-033, FR-GAP-042); ЗОЯ (FR-TL-001…005, 007).
using Core.Security;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

[LabModule(LabModules.Qc)]
public sealed class QcQualityController : LisControllerBase
{
    private readonly QcQualityService _q;
    private readonly QcEventService _events;
    private readonly QcSignatureService _signatures;
    private readonly QcStudiesService _studies;
    private readonly Data.LisDbContext _db;
    private readonly QcRetroService _retro;

    public QcQualityController(QcQualityService q, QcEventService events, QcSignatureService signatures, QcStudiesService studies, Data.LisDbContext db, QcRetroService retro)
    {
        _q = q; _events = events; _signatures = signatures; _studies = studies; _db = db; _retro = retro;
    }

    // ------------------------------------------------------------------ R-карти, ретроспектива, ризики (FR-TND-031)
    [HttpGet("qc/range-chart")]
    public async Task<IActionResult> RangeChart([FromQuery] string testCode, [FromQuery] string? materialId, [FromQuery] string? analyzerId, [FromQuery] int days = 90, [FromQuery] int subgroupSize = 1)
        => Ok(await _retro.RangeChartAsync(materialId, analyzerId, testCode, days, subgroupSize));

    [HttpGet("qc/retrospective")]
    public async Task<IActionResult> Retrospective([FromQuery] string? analyzerId, [FromQuery] string? testCode, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => Ok(await _retro.RetrospectiveAsync(analyzerId, testCode, from, to));

    [HttpGet("qc/risks")]
    public async Task<IActionResult> Risks([FromQuery] string? testCode, [FromQuery] string? analyzerId, [FromQuery] string? status) => Ok(await _retro.RisksAsync(testCode, analyzerId, status));

    [HttpPost("qc/risks")]
    [OperationRight(nameof(ApplicationOperations.QcRiskManage))]
    public async Task<IActionResult> CreateRisk([FromBody] QcRiskRequest req) => StatusCode(201, await _retro.SaveRiskAsync(null, req));

    [HttpPut("qc/risks/{id}")]
    [OperationRight(nameof(ApplicationOperations.QcRiskManage))]
    public async Task<IActionResult> UpdateRisk(string id, [FromBody] QcRiskRequest req) => Ok(await _retro.SaveRiskAsync(id, req));

    [HttpDelete("qc/risks/{id}")]
    [OperationRight(nameof(ApplicationOperations.QcRiskManage))]
    public async Task<IActionResult> DeleteRisk(string id) { await _retro.DeleteRiskAsync(id); return NoContent(); }

    private static string Stamp => DateTime.UtcNow.ToString("yyyyMMdd-HHmm");
    private IActionResult Export(byte[] content, string format, string name) => format == "pdf"
        ? File(content, "application/pdf", $"{name}-{Stamp}.pdf")
        : File(content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{name}-{Stamp}.xlsx");

    // ------------------------------------------------------------------ TEa (FR-QC-010)
    [HttpGet("qc/tea")]
    public async Task<IActionResult> Tea([FromQuery] string? testCode, [FromQuery] string? analyzerId, [FromQuery] bool history = false) => Ok(await _q.TeaListAsync(testCode, analyzerId, history));

    [HttpPost("qc/tea")]
    [OperationRight(nameof(ApplicationOperations.QcTeaManage))]
    public async Task<IActionResult> CreateTea([FromBody] TeaRequest req) => StatusCode(201, await _q.CreateTeaAsync(req));

    /// <summary>Завантажити довідкові TEa (CLIA 2024) для показників без чинного значення.</summary>
    [HttpPost("qc/tea/import-reference")]
    [OperationRight(nameof(ApplicationOperations.QcTeaManage))]
    public async Task<IActionResult> ImportTea([FromQuery] string source = TeaSources.Clia2024) => Ok(await _q.ImportReferenceTeaAsync(source));

    [HttpGet("qc/tea/effective")]
    public async Task<IActionResult> EffectiveTea([FromQuery] string testCode, [FromQuery] string? analyzerId, [FromQuery] DateTime? at)
    {
        var t = await _q.EffectiveTeaAsync(testCode, analyzerId, at ?? DateTime.UtcNow);
        return t == null ? NotFound(new { detail = "TEa не задано" }) : Ok(t);
    }

    // ------------------------------------------------------------------ Sigma, правила (FR-QC-011/012)
    [HttpGet("qc/sigma")]
    public async Task<IActionResult> Sigma([FromQuery] string? analyzerId, [FromQuery] string? testCode, [FromQuery] DateTime? from, [FromQuery] DateTime? to,
        [FromQuery] string? biasSource, [FromQuery] int eqaRounds = 5, [FromQuery] string? format = null)
    {
        if (format is "xlsx" or "pdf") return Export(await _q.SigmaExportAsync(analyzerId, testCode, from, to, biasSource, eqaRounds, format), format, "qc-sigma");
        return Ok(await _q.SigmaAsync(analyzerId, testCode, from, to, biasSource, eqaRounds));
    }

    [HttpPost("qc/materials/{id}/apply-rules")]
    [OperationRight(nameof(ApplicationOperations.QcRulesApply))]
    public async Task<IActionResult> ApplyRules(string id, [FromBody] ApplyRulesRequest req) => Ok(await _q.ApplyRulesAsync(id, req));

    [HttpPost("qc/sigma/capa")]
    [OperationRight(nameof(ApplicationOperations.QcRulesApply))]
    public async Task<IActionResult> SigmaCapa([FromBody] SigmaCapaRequest req) => StatusCode(201, await _q.SigmaCapaAsync(req));

    // ------------------------------------------------------------------ невизначеність (FR-QC-013)
    [HttpGet("qc/calibrator-uncertainty")]
    public async Task<IActionResult> CalibratorUncertainty([FromQuery] string? analyzerId, [FromQuery] string? testCode) => Ok(await _q.CalibratorUncertaintiesAsync(analyzerId, testCode));

    [HttpPost("qc/calibrator-uncertainty")]
    [OperationRight(nameof(ApplicationOperations.QcUncertaintyManage))]
    public async Task<IActionResult> CreateCalibratorUncertainty([FromBody] CalibratorUncertaintyRequest req) => StatusCode(201, await _q.CreateCalibratorUncertaintyAsync(req));

    [HttpDelete("qc/calibrator-uncertainty/{id}")]
    [OperationRight(nameof(ApplicationOperations.QcUncertaintyManage))]
    public async Task<IActionResult> DeleteCalibratorUncertainty(string id) { await _q.DeleteCalibratorUncertaintyAsync(id); return NoContent(); }

    [HttpGet("qc/uncertainty")]
    public async Task<IActionResult> Uncertainty([FromQuery] UncertaintyReportRequest req) => Ok(new { rows = await _q.UncertaintyRowsAsync(req) });

    [HttpPost("qc/uncertainty/reports")]
    [OperationRight(nameof(ApplicationOperations.QcUncertaintyManage))]
    public async Task<IActionResult> UncertaintyReport([FromBody] UncertaintyReportRequest req) => StatusCode(201, await _q.UncertaintyReportAsync(req));

    [HttpGet("qc/uncertainty/reports/{id}")]
    public async Task<IActionResult> UncertaintyReportGet(string id, [FromQuery] string? format = null)
    {
        if (format is "xlsx" or "pdf") return Export(await _q.UncertaintyReportExportAsync(id, format), format, "qc-uncertainty");
        return Ok(await _q.UncertaintyReportGetAsync(id));
    }

    // ------------------------------------------------------------------ EWMA, Z-карта, накопичувальна статистика (FR-QC-015/016)
    [HttpGet("qc/ewma")]
    public async Task<IActionResult> Ewma([FromQuery] string testCode, [FromQuery] string? materialId, [FromQuery] string? analyzerId, [FromQuery] int days = 90,
        [FromQuery] double lambda = 0.2, [FromQuery] double l = 3.0) => Ok(await _q.EwmaAsync(materialId, analyzerId, testCode, days, lambda, l));

    [HttpGet("qc/z-chart")]
    public async Task<IActionResult> ZChart([FromQuery] string analyzerId, [FromQuery] string testCode, [FromQuery] int days = 30) => Ok(await _q.ZChartAsync(analyzerId, testCode, days));

    [HttpGet("qc/cumulative")]
    public async Task<IActionResult> Cumulative([FromQuery] string analyzerId, [FromQuery] string testCode) => Ok(await _q.CumulativeAsync(analyzerId, testCode));

    // ------------------------------------------------------------------ зміна лоту контролю (FR-QC-016)
    [HttpPost("qc/materials/{id}/lot-change")]
    [OperationRight(nameof(ApplicationOperations.QcLotAccept))]
    public async Task<IActionResult> LotChange(string id, [FromBody] LotChangeRequest req) => StatusCode(201, await _q.LotChangeAsync(id, req));

    [HttpGet("qc/materials/{id}/lot-stats")]
    public async Task<IActionResult> LotStats(string id) => Ok(await _q.LotStatsAsync(id));

    [HttpPost("qc/materials/{id}/accept-targets")]
    [OperationRight(nameof(ApplicationOperations.QcLotAccept))]
    public async Task<IActionResult> AcceptTargets(string id, [FromBody] AcceptTargetsRequest req) => Ok(await _q.AcceptTargetsAsync(id, req));

    // ------------------------------------------------------------------ мітки подій (FR-QC-016, FR-GAP-032.5)
    [HttpGet("qc/events")]
    public async Task<IActionResult> Events([FromQuery] string analyzerId, [FromQuery] string? testCode, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => Ok(await _events.ForChartAsync(analyzerId, testCode, from ?? DateTime.UtcNow.AddDays(-90), to ?? DateTime.UtcNow.AddMinutes(5)));

    [HttpPost("qc/events")]
    [OperationRight(nameof(ApplicationOperations.QcEventManage))]
    public async Task<IActionResult> CreateEvent([FromBody] QcEventRequest req) => StatusCode(201, await _events.CreateAsync(req));

    [HttpDelete("qc/events/{id}")]
    [OperationRight(nameof(ApplicationOperations.QcEventManage))]
    public async Task<IActionResult> DeleteEvent(string id) { await _events.DeleteAsync(id); return NoContent(); }

    // ------------------------------------------------------------------ електронні підписи (FR-GAP-042)
    [HttpGet("qc/signatures")]
    public async Task<IActionResult> Signatures([FromQuery] string documentType, [FromQuery] string documentId) => Ok(await _signatures.ListAsync(documentType, documentId));

    /// <summary>Підпис документа якості поточним співробітником (виконав / перевірив / затвердив).</summary>
    [HttpPost("qc/signatures")]
    [OperationRight(nameof(ApplicationOperations.QcSign))]
    public async Task<IActionResult> Sign([FromBody] QcSignRequest req)
    {
        var meaning = string.IsNullOrWhiteSpace(req.Meaning) ? "PERFORMED" : req.Meaning.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(req.DocumentId)) throw ValidationException.Field("documentId", "Вкажіть документ");
        var sig = await _signatures.SignAsync(req.DocumentType, req.DocumentId, meaning, new { req.DocumentType, req.DocumentId, meaning, req.Comment }, req.Comment);
        await _db.SaveChangesAsync();
        return StatusCode(201, sig);
    }

    // ------------------------------------------------------------------ зіставність (FR-TL-006)
    [HttpGet("qc/comparability")]
    public async Task<IActionResult> Studies([FromQuery] string? testCode, [FromQuery] string? status) => Ok(await _studies.StudiesAsync(testCode, status));

    [HttpGet("qc/comparability/{id}")]
    public async Task<IActionResult> Study(string id) => Ok(await _studies.StudyAsync(id));

    [HttpPost("qc/comparability")]
    [OperationRight(nameof(ApplicationOperations.ComparabilityManage))]
    public async Task<IActionResult> CreateStudy([FromBody] ComparabilityStudyRequest req) => StatusCode(201, await _studies.CreateStudyAsync(req));

    [HttpPost("qc/comparability/{id}/values")]
    [OperationRight(nameof(ApplicationOperations.ComparabilityManage))]
    public async Task<IActionResult> StudyValue(string id, [FromBody] ComparabilityValueRequest req) => Ok(await _studies.SetValueAsync(id, req));

    [HttpPost("qc/comparability/{id}/pull")]
    [OperationRight(nameof(ApplicationOperations.ComparabilityManage))]
    public async Task<IActionResult> StudyPull(string id, [FromBody] ComparabilityPullRequest req) => Ok(await _studies.PullAsync(id, req));

    [HttpPost("qc/comparability/{id}/conclude")]
    [OperationRight(nameof(ApplicationOperations.ComparabilityManage))]
    public async Task<IActionResult> StudyConclude(string id, [FromBody] ComparabilityConcludeRequest req) => Ok(await _studies.ConcludeAsync(id, req));

    // ------------------------------------------------------------------ верифікація/валідація методик (FR-GAP-033)
    [HttpGet("qc/method-validations")]
    public async Task<IActionResult> Validations([FromQuery] string? testCode, [FromQuery] string? analyzerId, [FromQuery] string? status) => Ok(await _studies.ValidationsAsync(testCode, analyzerId, status));

    [HttpGet("qc/method-validations/status")]
    public async Task<IActionResult> ValidationStatus([FromQuery] string testCode, [FromQuery] string? analyzerId, [FromQuery] string? reagentLotId)
        => Ok(await _studies.ValidationStatusAsync(testCode, analyzerId, reagentLotId));

    [HttpGet("qc/method-validations/{id}")]
    public async Task<IActionResult> Validation(string id) => Ok(await _studies.ValidationAsync(id));

    [HttpPost("qc/method-validations")]
    [OperationRight(nameof(ApplicationOperations.MethodValidationManage))]
    public async Task<IActionResult> CreateValidation([FromBody] MethodValidationRequest req) => StatusCode(201, await _studies.SaveValidationAsync(null, req));

    [HttpPut("qc/method-validations/{id}")]
    [OperationRight(nameof(ApplicationOperations.MethodValidationManage))]
    public async Task<IActionResult> UpdateValidation(string id, [FromBody] MethodValidationRequest req) => Ok(await _studies.SaveValidationAsync(id, req));

    [HttpPost("qc/method-validations/{id}/complete")]
    [OperationRight(nameof(ApplicationOperations.MethodValidationManage))]
    public async Task<IActionResult> CompleteValidation(string id, [FromBody] MethodValidationCompleteRequest req) => Ok(await _studies.CompleteValidationAsync(id, req));
}

[LabModule(LabModules.Qc)]
public sealed class EqaController : LisControllerBase
{
    private readonly EqaService _eqa;
    public EqaController(EqaService eqa) => _eqa = eqa;

    [HttpGet("eqa/programs")]
    public async Task<IActionResult> Programs([FromQuery] bool? isActive) => Ok(await _eqa.ProgramsAsync(isActive));

    [HttpGet("eqa/programs/{id}")]
    public async Task<IActionResult> GetProgram(string id) => Ok(await _eqa.ProgramAsync(id));

    [HttpPost("eqa/programs")]
    [OperationRight(nameof(ApplicationOperations.EqaManage))]
    public async Task<IActionResult> CreateProgram([FromBody] EqaProgramRequest req) => StatusCode(201, await _eqa.CreateProgramAsync(req));

    [HttpPut("eqa/programs/{id}")]
    [OperationRight(nameof(ApplicationOperations.EqaManage))]
    public async Task<IActionResult> UpdateProgram(string id, [FromBody] EqaProgramRequest req) => Ok(await _eqa.UpdateProgramAsync(id, req));

    [HttpPost("eqa/programs/{id}/analytes")]
    [OperationRight(nameof(ApplicationOperations.EqaManage))]
    public async Task<IActionResult> AddAnalyte(string id, [FromBody] EqaAnalyteRequest req) => StatusCode(201, await _eqa.AddAnalyteAsync(id, req));

    [HttpDelete("eqa/analytes/{id}")]
    [OperationRight(nameof(ApplicationOperations.EqaManage))]
    public async Task<IActionResult> DeleteAnalyte(string id) { await _eqa.DeleteAnalyteAsync(id); return NoContent(); }

    [HttpGet("eqa/analytes/{id}/history")]
    public async Task<IActionResult> AnalyteHistory(string id) => Ok(await _eqa.AnalyteHistoryAsync(id));

    [HttpPut("eqa/programs/{id}/certificate")]
    [OperationRight(nameof(ApplicationOperations.EqaManage))]
    public async Task<IActionResult> SetCertificate(string id, [FromBody] EqaCertificateRequest req) { await _eqa.SetCertificateAsync(id, req); return NoContent(); }

    [HttpGet("eqa/programs/{id}/certificate")]
    public async Task<IActionResult> Certificate(string id)
    {
        var (content, type, name) = await _eqa.CertificateAsync(id);
        return File(content, type, name);
    }

    [HttpGet("eqa/rounds")]
    public async Task<IActionResult> Rounds([FromQuery] string? programId, [FromQuery] string? status, [FromQuery] int? year) => Ok(await _eqa.RoundsAsync(programId, status, year));

    [HttpGet("eqa/reminders")]
    public async Task<IActionResult> Reminders() => Ok(await _eqa.RemindersAsync());

    [HttpGet("eqa/rounds/{id}")]
    public async Task<IActionResult> Round(string id) => Ok(await _eqa.RoundAsync(id));

    [HttpPost("eqa/rounds")]
    [OperationRight(nameof(ApplicationOperations.EqaManage))]
    public async Task<IActionResult> CreateRound([FromBody] EqaRoundRequest req) => StatusCode(201, await _eqa.CreateRoundAsync(req));

    [HttpPost("eqa/rounds/{id}/samples")]
    [OperationRight(nameof(ApplicationOperations.EqaManage))]
    public async Task<IActionResult> AddSample(string id, [FromBody] EqaSampleRequest req) => Ok(await _eqa.AddSampleAsync(id, req.SampleCode));

    [HttpPut("eqa/results/{id}")]
    [OperationRight(nameof(ApplicationOperations.EqaResultEnter))]
    public async Task<IActionResult> SetResult(string id, [FromBody] EqaResultValueRequest req) => Ok(await _eqa.SetResultAsync(id, req));

    [HttpPost("eqa/rounds/{id}/submit")]
    [OperationRight(nameof(ApplicationOperations.EqaResultEnter))]
    public async Task<IActionResult> Submit(string id) => Ok(await _eqa.SubmitAsync(id));

    [HttpPost("eqa/rounds/{id}/evaluation")]
    [OperationRight(nameof(ApplicationOperations.EqaEvaluate))]
    public async Task<IActionResult> Evaluate(string id, [FromBody] EqaEvaluationRequest req) => Ok(await _eqa.EvaluateAsync(id, req));

    [HttpPost("eqa/rounds/{id}/evaluation/import")]
    [OperationRight(nameof(ApplicationOperations.EqaEvaluate))]
    public async Task<IActionResult> ImportEvaluation(string id, [FromBody] EqaCsvRequest req) => Ok(await _eqa.ImportCsvAsync(id, req));

    [HttpPost("eqa/rounds/{id}/close")]
    [OperationRight(nameof(ApplicationOperations.EqaEvaluate))]
    public async Task<IActionResult> Close(string id, [FromBody] EqaCloseRequest req) => Ok(await _eqa.CloseAsync(id, req));

    [HttpGet("eqa/alternatives")]
    public async Task<IActionResult> Alternatives([FromQuery] string? testCode, [FromQuery] int? year) => Ok(await _eqa.AlternativesAsync(testCode, year));

    [HttpPost("eqa/alternatives")]
    [OperationRight(nameof(ApplicationOperations.EqaManage))]
    public async Task<IActionResult> CreateAlternative([FromBody] EqaAlternativeRequest req) => StatusCode(201, await _eqa.SaveAlternativeAsync(null, req));

    [HttpPut("eqa/alternatives/{id}")]
    [OperationRight(nameof(ApplicationOperations.EqaManage))]
    public async Task<IActionResult> UpdateAlternative(string id, [FromBody] EqaAlternativeRequest req) => Ok(await _eqa.SaveAlternativeAsync(id, req));

    [HttpDelete("eqa/alternatives/{id}")]
    [OperationRight(nameof(ApplicationOperations.EqaManage))]
    public async Task<IActionResult> DeleteAlternative(string id) { await _eqa.DeleteAlternativeAsync(id); return NoContent(); }

    /// <summary>Річний звіт ЗОЯ (json | xlsx | pdf); кожне формування пишеться в lab_report_run.</summary>
    [HttpGet("eqa/annual-report")]
    public async Task<IActionResult> AnnualReport([FromQuery] int? year, [FromQuery] string format = "json")
    {
        var r = await _eqa.AnnualReportAsync(year ?? DateTime.UtcNow.Year, format);
        return format switch
        {
            "pdf" => File(QcTableExport.ToPdf(EqaService.AnnualTable(r)), "application/pdf", $"eqa-annual-{r.Year}.pdf"),
            "xlsx" => File(QcTableExport.ToXlsx(EqaService.AnnualTable(r)), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"eqa-annual-{r.Year}.xlsx"),
            _ => Ok(r)
        };
    }
}

public sealed class EqaSampleRequest { public string SampleCode { get; set; } = ""; }
