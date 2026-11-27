// Замовлення (повний життєвий цикл), проби (забір/прийом/відбраковка/алікотування/етапи), логістика, секції/журнали
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Controllers;

public sealed class OrdersController : LisControllerBase
{
    private readonly OrderService _orders;
    private readonly SampleService _samples;
    private readonly ReportService _reports;
    private readonly SectionJournalService _journal;
    private readonly TubePlanService _tubePlan;
    public OrdersController(OrderService orders, SampleService samples, ReportService reports, SectionJournalService journal, TubePlanService tubePlan) { _orders = orders; _samples = samples; _reports = reports; _journal = journal; _tubePlan = tubePlan; }

    /// <summary>Черга замовлень із фільтрами та пагінацією.</summary>
    [HttpGet("orders")]
    [OperationRight(nameof(ApplicationOperations.OrdersRead))]
    public async Task<IActionResult> List([FromQuery] string? status, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] bool? cito, [FromQuery] string? departmentId, [FromQuery] string? patientId, [FromQuery] string? search, [FromQuery] PagingQuery paging)
        => Ok(await _orders.ListAsync(status, from, to, cito, departmentId, patientId, search, paging));

    /// <summary>Пошук замовлення за штрихкодом пробірки.</summary>
    [HttpGet("orders/by-barcode/{barcode}")]
    [OperationRight(nameof(ApplicationOperations.OrdersRead))]
    public async Task<IActionResult> ByBarcode(string barcode) => Ok(await _orders.GetByBarcodeAsync(barcode) ?? throw NotFoundException.For("Замовлення за штрихкодом", barcode));

    [HttpGet("orders/{id}")]
    [OperationRight(nameof(ApplicationOperations.OrdersRead))]
    public async Task<IActionResult> Get(string id) => Ok(await _orders.GetAsync(id));

    /// <summary>Дозволені дії для поточного статусу та ролі + опис машини станів.</summary>
    [HttpGet("orders/{id}/transitions")]
    [OperationRight(nameof(ApplicationOperations.OrdersRead))]
    public async Task<IActionResult> Transitions(string id) => Ok(await _orders.TransitionsAsync(id));

    /// <summary>Попередній план пробірок (FR-PRE-004) для обраних профілів/тестів; з orderId — для дозамовлення до наявних пробірок. Нічого не зберігає.</summary>
    [HttpPost("orders/tube-plan")]
    public async Task<IActionResult> TubePlan([FromBody] TubePlanRequest req) => Ok(await _tubePlan.PreviewAsync(req));

    [HttpPost("orders")]
    [OperationRight(nameof(ApplicationOperations.OrderCreate))]
    public async Task<IActionResult> Create([FromBody] CreateOrderRequest req) { var o = await _orders.CreateAsync(req); return CreatedAtAction(nameof(Get), new { id = o.Id }, o); }

    [HttpPost("orders/batch")]
    [OperationRight(nameof(ApplicationOperations.OrderCreateBatch))]
    public async Task<IActionResult> CreateBatch([FromBody] List<CreateOrderRequest> reqs) => StatusCode(201, await _orders.CreateBatchAsync(reqs));

    /// <summary>Редагування шапки замовлення (до забору).</summary>
    [HttpPut("orders/{id}")]
    public async Task<IActionResult> Update(string id, [FromBody] UpdateOrderRequest req) => Ok(await _orders.UpdateAsync(id, req));

    [HttpDelete("orders/{id}")]
    public async Task<IActionResult> Delete(string id) { await _orders.DeleteAsync(id); return NoContent(); }

    [HttpPost("orders/{id}/tests")]
    public async Task<IActionResult> AddTests(string id, [FromBody] AddTestsRequest req) => Ok(await _orders.AddTestsAsync(id, req));

    [HttpDelete("orders/{id}/tests/{orderTestId}")]
    public async Task<IActionResult> RemoveTest(string id, string orderTestId) => Ok(await _orders.RemoveTestAsync(id, orderTestId));

    [HttpPost("orders/{id}/samples")]
    public async Task<IActionResult> AddSample(string id, [FromBody] AddSampleRequest req) => Ok(await _orders.AddSampleAsync(id, req));

    [HttpPost("orders/{id}/cancel")]
    public async Task<IActionResult> Cancel(string id, [FromBody] ReasonRequest req) => Ok(await _orders.CancelAsync(id, req.Reason));

    [HttpPost("orders/{id}/reject")]
    public async Task<IActionResult> Reject(string id, [FromBody] ReasonRequest req) => Ok(await _orders.RejectAsync(id, req.Reason));

    /// <summary>Видача: усі тести верифіковано → RELEASED, mis_diagnostic_report, сповіщення пацієнта.</summary>
    [HttpPost("orders/{id}/release")]
    public async Task<IActionResult> Release(string id)
    {
        var dto = await _orders.ReleaseAsync(id);
        try { await _reports.ArchiveAsync(id, Request.Host.Value); }
        catch (Exception ex) { HttpContext.RequestServices.GetRequiredService<ILogger<OrdersController>>().LogWarning(ex, "Архівація бланка замовлення {OrderId} не вдалася", id); }
        return Ok(dto);
    }

    [HttpPost("orders/{id}/reopen")]
    public async Task<IActionResult> Reopen(string id, [FromBody] ReasonRequest? req) => Ok(await _orders.ReopenAsync(id, req?.Reason));

    /// <summary>HTML-бланк A4. ?variant=final|preliminary|cito; templateId — версія шаблону бланка (FR-TL-020); друк фіксується в журналі доступу (FR-GAP-005).</summary>
    [HttpGet("orders/{id}/report")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    [Produces("text/html")]
    public async Task<IActionResult> Report(string id, [FromQuery] string? variant, [FromQuery] string? lang, [FromQuery] string? units = null, [FromQuery] bool includeConfidential = false, [FromQuery] string? templateId = null)
    {
        var html = await _reports.HtmlAsync(id, Request.Host.Value, variant, lang, units, includeConfidential, templateId);
        await HttpContext.RequestServices.GetRequiredService<IAuditService>().LogAccessAsync(Data.Entities.ResultAccessActions.Print, "report", id);
        return Content(html, "text/html; charset=utf-8");
    }

    /// <summary>PDF-бланк (QuestPDF). Якщо PDF недоступний — HTML із заголовком X-MedLink-Pdf-Fallback.</summary>
    [HttpGet("orders/{id}/report.pdf")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> ReportPdf(string id, [FromQuery] string? variant, [FromQuery] string? pageSize, [FromQuery] string? lang, [FromQuery] bool includeConfidential = false, [FromQuery] string? templateId = null)
    {
        var pdf = await _reports.PdfAsync(id, Request.Host.Value, variant, pageSize, lang, includeConfidential: includeConfidential, templateId: templateId);
        await HttpContext.RequestServices.GetRequiredService<IAuditService>().LogAccessAsync(Data.Entities.ResultAccessActions.Print, "report.pdf", id);
        if (pdf == null)
        {
            Response.Headers["X-MedLink-Pdf-Fallback"] = "html";
            return Content(await _reports.HtmlAsync(id, Request.Host.Value, variant, lang, includeConfidential: includeConfidential), "text/html; charset=utf-8");
        }
        return File(pdf, "application/pdf", $"report-{id}.pdf");
    }

    /// <summary>
    /// Бланк в іншому форматі (FR-TND-008, FR-TND-041): format=pdf|html|docx|rtf|odt|ods|xlsx|xls|doc|csv|dbf|jpeg|png (jpg→jpeg). codePage=866|1251 — лише для DBF.
    /// Друк фіксується в журналі доступу з каналом = форматом.
    /// </summary>
    [HttpGet("orders/{id}/report/file")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> ReportFile(string id, [FromQuery] string format = "pdf", [FromQuery] string? variant = null, [FromQuery] string? lang = null, [FromQuery] string? pageSize = null,
        [FromQuery] bool includeConfidential = false, [FromQuery] string? templateId = null, [FromQuery] int? codePage = null)
    {
        var o = await _reports.BlankFileAsync(id, Request.Host.Value, format, variant, lang, includeConfidential, templateId, pageSize, codePage);
        await HttpContext.RequestServices.GetRequiredService<IAuditService>().LogAccessAsync(Data.Entities.ResultAccessActions.Print, "report." + o.Extension, id);
        return File(o.Content, o.ContentType, $"report-{id}.{o.Extension}");
    }

    [HttpGet("orders/{id}/report/archive")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> ReportArchive(string id) => Ok(await _reports.ArchiveListAsync(id));

    [HttpPost("orders/{id}/report/archive")]
    [OperationRight(nameof(ApplicationOperations.ReportArchiveCreate))]
    public async Task<IActionResult> ArchiveReport(string id, [FromBody] ArchiveReportRequest? req)
    {
        var a = await _reports.ArchiveAsync(id, Request.Host.Value, req?.Reason, req?.Lang);
        return StatusCode(201, new { a.Id, a.VersionNo, a.Kind, a.Language, a.ContentHash, a.AmendsVersionNo, a.AmendReason });
    }

    [HttpGet("orders/{id}/report/archive/{version:int}/duplicate")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    [Produces("text/html")]
    public async Task<IActionResult> ReportDuplicate(string id, int version) => Content(await _reports.DuplicateHtmlAsync(id, version), "text/html; charset=utf-8");

    [HttpGet("orders/{id}/report/archive/{version:int}.pdf")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> ReportArchivePdf(string id, int version)
    {
        var r = await _reports.ArchivePdfAsync(id, version) ?? throw new ConflictException("Для цієї версії PDF не збережено (було лише HTML)");
        Response.Headers["X-MedLink-Content-Hash"] = r.Hash;
        return File(r.Pdf, "application/pdf", $"report-{id}-v{version}.pdf");
    }

    [HttpGet("orders/{id}/report/archive/{version:int}/verify")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> ReportArchiveVerify(string id, int version) => Ok(await _reports.ArchiveVerifyAsync(id, version));

    /// <summary>HTML-бланк направлення на дослідження.</summary>
    [HttpGet("orders/{id}/referral")]
    [OperationRight(nameof(ApplicationOperations.OrderPrintReport))]
    [Produces("text/html")]
    public async Task<IActionResult> Referral(string id) => Content(await _reports.ReferralHtmlAsync(id, Request.Host.Value), "text/html; charset=utf-8");

    /// <summary>PDF-бланк направлення на дослідження.</summary>
    [HttpGet("orders/{id}/referral.pdf")]
    [OperationRight(nameof(ApplicationOperations.OrderPrintReport))]
    public async Task<IActionResult> ReferralPdf(string id)
    {
        var pdf = await _reports.ReferralPdfAsync(id, Request.Host.Value);
        if (pdf == null)
        {
            Response.Headers["X-MedLink-Pdf-Fallback"] = "html";
            return Content(await _reports.ReferralHtmlAsync(id, Request.Host.Value), "text/html; charset=utf-8");
        }
        return File(pdf, "application/pdf", $"referral-{id}.pdf");
    }

    /// <summary>Аркуш штрихкодів замовлення (формат A4).</summary>
    [HttpGet("orders/{id}/barcodes.pdf")]
    [OperationRight(nameof(ApplicationOperations.OrderPrintLabels))]
    public async Task<IActionResult> BarcodesPdf(string id)
    {
        var pdf = await _reports.BarcodesPdfAsync(id);
        if (pdf == null) return NotFound("Не вдалося сформувати аркуш штрихкодів");
        return File(pdf, "application/pdf", $"barcodes-{id}.pdf");
    }

    /// <summary>Етикетки всіх пробірок замовлення (ZPL + SVG).</summary>
    [HttpGet("orders/{id}/labels")]
    [OperationRight(nameof(ApplicationOperations.OrderPrintLabels))]
    public async Task<IActionResult> Labels(string id, [FromQuery] string? templateId = null, [FromQuery] string? printer = null)
    {
        var labels = await _samples.LabelsForOrderAsync(id);
        // FR-TL-021: шаблон етикетки (явний, за принтером або типовий для пункту забору) задає ZPL/EPL для термопринтера
        var tpl = await ResolveLabelTemplateAsync(id, templateId, printer);
        if (tpl != null) foreach (var l in labels) l.Zpl = LabelTemplateService.Printer(tpl, l);
        return Ok(labels);
    }

    private async Task<Data.Entities.LabLabelTemplate?> ResolveLabelTemplateAsync(string orderId, string? templateId, string? printer)
    {
        var sp = HttpContext.RequestServices;
        var division = await sp.GetRequiredService<Data.LisDbContext>().Orders.AsNoTracking().Where(o => o.Id == orderId).Select(o => o.DepartmentId).FirstOrDefaultAsync();
        return await sp.GetRequiredService<LabelTemplateService>().ResolveAsync(templateId, division, printer);
    }

    /// <summary>PDF-етикетки пробірок замовлення (30x20, 50x25, або a4 сітка).</summary>
    [HttpGet("orders/{id}/labels.pdf")]
    [OperationRight(nameof(ApplicationOperations.OrderPrintLabels))]
    public async Task<IActionResult> LabelsPdf(string id, [FromQuery] string? size, [FromQuery] string? templateId = null, [FromQuery] string? printer = null)
    {
        // явний size має пріоритет над типовим шаблоном пункту; templateId — завжди
        var tpl = string.IsNullOrWhiteSpace(size) || !string.IsNullOrWhiteSpace(templateId) ? await ResolveLabelTemplateAsync(id, templateId, printer) : null;
        if (tpl != null) return File(LabelTemplateService.Pdf(tpl, await _samples.LabelsForOrderAsync(id)), "application/pdf", $"labels-{id}.pdf");
        return File(await _samples.LabelsPdfForOrderAsync(id, size), "application/pdf", $"labels-{id}.pdf");
    }

    [HttpGet("orders/{id}/journal-entries")]
    [OperationRight(nameof(ApplicationOperations.OrdersRead))]
    public async Task<IActionResult> JournalEntries(string id) => Ok(await _journal.OrderEntriesAsync(id));

    /// <summary>Публічна перевірка автентичності бланка за QR-токеном (без ПІБ).</summary>
    [HttpGet("verify/{token}")]
    [Microsoft.AspNetCore.Authorization.AllowAnonymous]
    public async Task<IActionResult> Verify(string token) => Ok(await _orders.VerifyByTokenAsync(token) ?? throw new NotFoundException("Токен недійсний або результати ще не видано"));
}

public sealed class SamplesController : LisControllerBase
{
    private readonly SampleService _samples;
    private readonly SampleProcessingService _processing;
    public SamplesController(SampleService samples, SampleProcessingService processing) { _samples = samples; _processing = processing; }

    [HttpGet("samples")]
    public async Task<IActionResult> List([FromQuery] string? status, [FromQuery] string? barcode, [FromQuery] string? orderId, [FromQuery] PagingQuery paging) => Ok(await _samples.ListAsync(status, barcode, orderId, paging));

    [HttpGet("samples/{barcode}")]
    public async Task<IActionResult> Get(string barcode) => Ok(_samples.ToDto(await _samples.LoadAsync(barcode)));

    /// <summary>Забір біоматеріалу з чек-листом (PHLEBOTOMIST).</summary>
    [HttpPost("samples/{barcode}/collect")]
    public async Task<IActionResult> Collect(string barcode, [FromBody] CollectSampleRequest? req) => Ok(await _samples.CollectAsync(barcode, req ?? new CollectSampleRequest()));

    [HttpPost("samples/{barcode}/uncollect")]
    public async Task<IActionResult> Uncollect(string barcode) => Ok(await _samples.UncollectAsync(barcode));

    /// <summary>Прийом у лабораторії (+ гемоліз/ліпемія/іктеричність/згусток) → реєстрація у журналах секцій.</summary>
    [HttpPost("samples/{barcode}/receive")]
    public async Task<IActionResult> Receive(string barcode, [FromBody] ReceiveSampleRequest? req) => Ok(await _samples.ReceiveAsync(barcode, req ?? new ReceiveSampleRequest()));

    [HttpPost("samples/{barcode}/reject")]
    public async Task<IActionResult> Reject(string barcode, [FromBody] RejectSampleRequest req) => Ok(await _samples.RejectAsync(barcode, req));

    /// <summary>Редагування відміток/об'єму (тип пробірки — лише до забору).</summary>
    [HttpPut("samples/{barcode}")]
    public async Task<IActionResult> Update(string barcode, [FromBody] SampleFlagsRequest req) => Ok(await _samples.UpdateAsync(barcode, req));

    /// <summary>Заміна пробірки: новий штрихкод, статус PENDING.</summary>
    [HttpPost("samples/{barcode}/replace")]
    public async Task<IActionResult> Replace(string barcode) => Ok(await _samples.ReplaceAsync(barcode));

    [HttpDelete("samples/{barcode}")]
    public async Task<IActionResult> Delete(string barcode) { await _samples.DeleteAsync(barcode); return NoContent(); }

    /// <summary>Довільний перехід машини станів проби: PROCESS | STORE | DISPOSE | DISPATCH | RECEIVE.</summary>
    [HttpPost("samples/{barcode}/transition")]
    public async Task<IActionResult> Transition(string barcode, [FromBody] TransitionRequest req) => Ok(await _samples.TransitionAsync(barcode, req.Status));

    [HttpGet("samples/{barcode}/label")]
    [OperationRight(nameof(ApplicationOperations.OrderPrintLabels))]
    public async Task<IActionResult> Label(string barcode) => Ok(await _samples.LabelAsync(barcode));

    [HttpGet("samples/{barcode}/label.pdf")]
    [OperationRight(nameof(ApplicationOperations.OrderPrintLabels))]
    public async Task<IActionResult> LabelPdf(string barcode, [FromQuery] string? size)
        => File(await _samples.LabelPdfAsync(barcode, size), "application/pdf", $"label-{barcode}.pdf");

    /// <summary>Алікотування / касети / блоки / скельця: дочірні проби з похідними штрихкодами.</summary>
    [HttpPost("samples/{barcode}/split")]
    [OperationRight(nameof(ApplicationOperations.SampleSplit))]
    public async Task<IActionResult> Split(string barcode, [FromBody] SplitSampleRequest req) => StatusCode(201, await _processing.SplitAsync(barcode, req));

    [HttpGet("samples/{barcode}/tree")]
    public async Task<IActionResult> Tree(string barcode) => Ok(await _processing.TreeAsync(barcode));

    /// <summary>Фіксація етапу обробки за шаблоном робочого процесу секції.</summary>
    [HttpPost("samples/{barcode}/stage")]
    [OperationRight(nameof(ApplicationOperations.SampleStageAdd))]
    public async Task<IActionResult> Stage(string barcode, [FromBody] StageRequest req) => Ok(await _processing.AddStageAsync(barcode, req));

    [HttpGet("samples/{barcode}/stages")]
    public async Task<IActionResult> Stages(string barcode) => Ok(await _processing.StagesAsync(barcode));

    [HttpDelete("samples/stage-events/{eventId}")]
    [OperationRight(nameof(ApplicationOperations.SampleStageEventDelete))]
    public async Task<IActionResult> DeleteStage(string eventId) { await _processing.DeleteStageEventAsync(eventId); return NoContent(); }

    [HttpGet("workflow-templates")]
    public async Task<IActionResult> Templates() => Ok(await _processing.TemplatesAsync());

    [HttpPut("workflow-templates/{code}")]
    [OperationRight(nameof(ApplicationOperations.WorkflowTemplateEdit))]
    public async Task<IActionResult> UpsertTemplate(string code, [FromBody] WorkflowTemplateRequest req) => Ok(await _processing.UpsertTemplateAsync(code, req.Name, req.Stages));
}

public sealed class WorkflowTemplateRequest
{
    public string Name { get; set; } = "";
    public List<Data.Entities.WorkflowStage> Stages { get; set; } = new();
}

public sealed class LogisticsController : LisControllerBase
{
    private readonly LogisticsService _logistics;
    private readonly OrgDictionaryService _org;
    public LogisticsController(LogisticsService logistics, OrgDictionaryService org) { _logistics = logistics; _org = org; }

    [HttpGet("logistics/couriers")]
    [OperationRight(nameof(ApplicationOperations.ManifestCreate))]
    [OperationRight(nameof(ApplicationOperations.ManifestEdit))]
    [OperationRight(nameof(ApplicationOperations.ContainerDispatch))]
    [OperationRight(nameof(ApplicationOperations.CourierRouteCreate))]
    [OperationRight(nameof(ApplicationOperations.CourierRouteUpdate))]
    public async Task<IActionResult> Couriers() => Ok(await _org.CouriersAsync());

    [HttpGet("logistics/manifests")]
    public async Task<IActionResult> List([FromQuery] string? status) => Ok(await _logistics.ListAsync(status));

    [HttpGet("logistics/manifests/{id}")]
    public async Task<IActionResult> Get(string id) => Ok(await _logistics.GetAsync(id));

    /// <summary>Створення маніфесту → DISPATCHED (проби → IN_TRANSIT); dispatchNow=false — чернетка.</summary>
    [HttpPost("logistics/manifests")]
    [OperationRight(nameof(ApplicationOperations.ManifestCreate))]
    public async Task<IActionResult> Create([FromBody] ManifestRequest req) => StatusCode(201, await _logistics.CreateAsync(req));

    /// <summary>Супровідний лист маніфесту для друку (FR-PRN-005); право — як у перегляду маніфесту.</summary>
    [HttpGet("logistics/manifests/{id}/print")]
    public async Task<IActionResult> Print(string id) => Content(await _logistics.ManifestPrintHtmlAsync(id), "text/html; charset=utf-8");

    [HttpPut("logistics/manifests/{id}")]
    public async Task<IActionResult> Update(string id, [FromBody] ManifestRequest req) => Ok(await _logistics.UpdateAsync(id, req));

    [HttpDelete("logistics/manifests/{id}")]
    public async Task<IActionResult> Delete(string id) { await _logistics.DeleteAsync(id); return NoContent(); }

    [HttpDelete("logistics/manifests/{id}/items/{itemId}")]
    public async Task<IActionResult> RemoveItem(string id, string itemId) => Ok(await _logistics.RemoveItemAsync(id, itemId));

    [HttpPost("logistics/manifests/{id}/dispatch")]
    public async Task<IActionResult> Dispatch(string id) => Ok(await _logistics.DispatchAsync(id));

    /// <summary>Прийом у лабораторії з перевіркою холодового ланцюга (+2..+8 °C).</summary>
    [HttpPost("logistics/manifests/{id}/receive")]
    public async Task<IActionResult> Receive(string id, [FromBody] ManifestReceiveRequest req) => Ok(await _logistics.ReceiveAsync(id, req));

    [HttpPost("logistics/manifests/{id}/reject")]
    public async Task<IActionResult> Reject(string id, [FromBody] ReasonRequest req) => Ok(await _logistics.RejectAsync(id, req.Reason));
}

public sealed class SectionsController : LisControllerBase
{
    private readonly SectionJournalService _sections;
    public SectionsController(SectionJournalService sections) => _sections = sections;

    [HttpGet("sections")]
    public async Task<IActionResult> List([FromQuery] bool? isActive) => Ok(await _sections.ListAsync(isActive));

    [HttpGet("sections/{id}")]
    public async Task<IActionResult> Get(string id) => Ok(await _sections.GetAsync(id));

    [HttpPost("sections")]
    [OperationRight(nameof(ApplicationOperations.SectionCreate))]
    public async Task<IActionResult> Create([FromBody] SectionRequest req) => StatusCode(201, await _sections.CreateAsync(req));

    [HttpPut("sections/{id}")]
    [OperationRight(nameof(ApplicationOperations.SectionUpdate))]
    public async Task<IActionResult> Update(string id, [FromBody] SectionRequest req) => Ok(await _sections.UpdateAsync(id, req));

    [HttpDelete("sections/{id}")]
    [OperationRight(nameof(ApplicationOperations.SectionDelete))]
    public async Task<IActionResult> Delete(string id) => Ok(await _sections.DeleteAsync(id));

    /// <summary>Журнал відділення за датою/періодом.</summary>
    [HttpGet("sections/{id}/journal")]
    public async Task<IActionResult> Journal(string id, [FromQuery] DateTime? date, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? status, [FromQuery] PagingQuery paging)
        => Ok(await _sections.JournalAsync(id, date, from, to, status, paging));

    [HttpGet("sections/{id}/journal/export")]
    [OperationRight(nameof(ApplicationOperations.SectionJournalExport))]
    public async Task<IActionResult> JournalExport(string id, [FromQuery] DateTime? date, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? status)
        => File(await _sections.JournalXlsxAsync(id, date, from, to, status), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"journal-{id}.xlsx");

    /// <summary>Dry-run нумерації за маскою (без зміни лічильників).</summary>
    [HttpPost("sections/{id}/journal/renumber-preview")]
    public async Task<IActionResult> RenumberPreview(string id, [FromBody] RenumberPreviewRequest? req)
        => Ok(await _sections.RenumberPreviewAsync(id, req?.Mask, req?.ResetPeriod, req?.At, req?.Count ?? 5));

    [HttpPut("sections/journal-entries/{entryId}/status")]
    [OperationRight(nameof(ApplicationOperations.JournalEntryStatusChange))]
    public async Task<IActionResult> EntryStatus(string entryId, [FromBody] TransitionRequest req) => Ok(await _sections.UpdateEntryStatusAsync(entryId, req.Status));
}

public sealed class RenumberPreviewRequest
{
    public string? Mask { get; set; }
    public string? ResetPeriod { get; set; }
    public DateTime? At { get; set; }
    public int Count { get; set; } = 5;
}

public sealed class ArchiveReportRequest
{
    public string? Reason { get; set; }
    public string? Lang { get; set; }
}
