// Пакет 3.7 «Фінанси-хвиля»: довідник знижок і промокодів, знижка замовлення (FR-BIL-001), картка кредитного ліміту платника (FR-TL-027),
// акти референс-лабораторій і взаєморозрахунки з партнерами (FR-GAP-062).
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class DiscountsController : LisControllerBase
{
    private readonly BillingService _svc;
    public DiscountsController(BillingService svc) => _svc = svc;

    /// <summary>Довідник знижок: соціальні категорії, акції, промокоди (перегляд — для вибору в замовленні).</summary>
    [HttpGet("discounts")] public async Task<IActionResult> Discounts([FromQuery] bool includeInactive = false) => Ok(await _svc.DiscountsAsync(includeInactive));
    [HttpPost("discounts")] [OperationRight(nameof(ApplicationOperations.DiscountManage))] public async Task<IActionResult> Create([FromBody] DiscountRequest req) => StatusCode(201, await _svc.SaveDiscountAsync(null, req));
    [HttpPut("discounts/{id}")] [OperationRight(nameof(ApplicationOperations.DiscountManage))] public async Task<IActionResult> Update(string id, [FromBody] DiscountRequest req) => Ok(await _svc.SaveDiscountAsync(id, req));
    [HttpDelete("discounts/{id}")] [OperationRight(nameof(ApplicationOperations.DiscountManage))] public async Task<IActionResult> Delete(string id) => Ok(await _svc.DeleteDiscountAsync(id));

    /// <summary>Знижка замовлення (довідник/промокод — OrderDiscountApply; ручна з причиною — додатково OrderDiscountManual, перевіряє сервіс).</summary>
    [HttpPost("orders/{id}/discount")] [OperationRight(nameof(ApplicationOperations.OrderDiscountApply))] public async Task<IActionResult> Apply(string id, [FromBody] OrderDiscountRequest req) => Ok(await _svc.ApplyOrderDiscountAsync(id, req));
    [HttpDelete("orders/{id}/discount")] [OperationRight(nameof(ApplicationOperations.OrderDiscountApply))] public async Task<IActionResult> Remove(string id) => Ok(await _svc.RemoveOrderDiscountAsync(id));

    /// <summary>Картка договору платника: кредитний ліміт, режим, борг, залишок (FR-TL-027).</summary>
    [HttpGet("payers/{id}/credit")] [OperationRight(nameof(ApplicationOperations.FinanceReportsRead))] public async Task<IActionResult> PayerCredit(string id) => Ok(await _svc.PayerCreditAsync(id));
}

/// <summary>FR-GAP-062: акти виконаних робіт референс-лабораторій і зведені взаєморозрахунки з партнерами.</summary>
[LabModule(LabModules.Finance)]
public sealed class PartnerSettlementsController : LisControllerBase
{
    private readonly PartnerSettlementService _svc;
    public PartnerSettlementsController(PartnerSettlementService svc) => _svc = svc;

    /// <summary>Акт виконаних робіт виконавця за період: обсяги за показниками, суми за прайсом виконавця, виставлено/сплачено/залишок.</summary>
    [HttpGet("performer-acts/{id}")] [OperationRight(nameof(ApplicationOperations.PerformerSettlementsRead))]
    public async Task<IActionResult> Act(string id, [FromQuery] DateTime? from, [FromQuery] DateTime? to) => Ok(await _svc.PerformerActAsync(id, from, to));

    /// <summary>Друкована форма акта (HTML).</summary>
    [HttpGet("performer-acts/{id}/html")] [OperationRight(nameof(ApplicationOperations.PerformerSettlementsRead))]
    public async Task<IActionResult> ActHtml(string id, [FromQuery] DateTime? from, [FromQuery] DateTime? to) => Content(await _svc.PerformerActHtmlAsync(id, from, to), "text/html; charset=utf-8");

    /// <summary>Зведення: клієнти (пункти забору, клініки-партнери) ↔ виконавці (референс-лабораторії) і чиста позиція.</summary>
    [HttpGet("partner-settlements")] [OperationRight(nameof(ApplicationOperations.PerformerSettlementsRead))]
    public async Task<IActionResult> Partners([FromQuery] DateTime? from, [FromQuery] DateTime? to) => Ok(await _svc.PartnerSettlementsAsync(from, to));
}
