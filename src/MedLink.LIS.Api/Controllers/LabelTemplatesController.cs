// Конфігуратор етикеток (FR-TL-021): шаблони, ZPL/EPL, PDF-перегляд, прив'язка до пункту забору й принтера.
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;


public sealed class LabelTemplatesController : LisControllerBase
{
    private readonly LabelTemplateService _svc;
    public LabelTemplatesController(LabelTemplateService svc) => _svc = svc;

    [HttpGet("label-templates/fields")]
    public IActionResult Fields() => Ok(_svc.FieldCatalog());

    [HttpGet("label-templates")]
    public async Task<IActionResult> List() => Ok(await _svc.ListAsync());

    [HttpGet("label-templates/{id}")]
    public async Task<IActionResult> Get(string id) => Ok(await _svc.GetAsync(id));

    [HttpPost("label-templates")]
    [OperationRight(nameof(ApplicationOperations.LabelTemplates))]
    public async Task<IActionResult> Create([FromBody] LabelTemplateRequest r) => Ok(await _svc.SaveAsync(null, r));

    [HttpPut("label-templates/{id}")]
    [OperationRight(nameof(ApplicationOperations.LabelTemplates))]
    public async Task<IActionResult> Update(string id, [FromBody] LabelTemplateRequest r) => Ok(await _svc.SaveAsync(id, r));

    [HttpDelete("label-templates/{id}")]
    [OperationRight(nameof(ApplicationOperations.LabelTemplates))]
    public async Task<IActionResult> Delete(string id) { await _svc.DeleteAsync(id); return NoContent(); }

    /// <summary>PDF-перегляд збереженого шаблону на прикладі даних (розмір сторінки = розмір етикетки).</summary>
    [HttpGet("label-templates/{id}/preview.pdf")]
    [OperationRight(nameof(ApplicationOperations.LabelTemplates))]
    public async Task<IActionResult> PreviewSaved(string id) => File(await _svc.PreviewPdfAsync(id), "application/pdf", "label-preview.pdf");

    /// <summary>PDF-перегляд чернетки шаблону (до збереження).</summary>
    [HttpPost("label-templates/preview.pdf")]
    [OperationRight(nameof(ApplicationOperations.LabelTemplates))]
    public IActionResult Preview([FromBody] LabelTemplateRequest r) => File(_svc.PreviewPdf(r), "application/pdf", "label-preview.pdf");

    /// <summary>Код для принтера (ZPL або EPL залежно від printerLanguage) для чернетки шаблону на прикладі даних.</summary>
    [HttpPost("label-templates/preview.code")]
    [OperationRight(nameof(ApplicationOperations.LabelTemplates))]
    public IActionResult PreviewCode([FromBody] LabelTemplateRequest r) => Content(_svc.PreviewPrinterCode(r), "text/plain; charset=utf-8");
}
