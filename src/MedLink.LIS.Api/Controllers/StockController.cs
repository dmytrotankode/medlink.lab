// Склад витратних матеріалів і собівартість (FR-REA-005…008). Модуль «Реагенти» (lab_settings.module_reagents) вмикає й цей розділ.
// Перегляд — лабораторний персонал; номенклатура, мінімуми, норми витрат і заявки — StockManage; рух і інвентаризація — StockMovement.
using System.Text;
using Core.Security;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

[LabModule(LabModules.Reagents)]
public sealed class StockController : LisControllerBase
{
    private readonly StockService _svc;
    public StockController(StockService svc) => _svc = svc;

    [HttpGet("stock/items")]
    public async Task<IActionResult> Items([FromQuery] string? search, [FromQuery] string? category, [FromQuery] bool includeInactive = false) => Ok(await _svc.ItemsAsync(search, category, includeInactive));

    [HttpPost("stock/items")]
    [OperationRight(nameof(ApplicationOperations.StockManage))]
    public async Task<IActionResult> CreateItem([FromBody] StockItemRequest req) => StatusCode(201, await _svc.SaveItemAsync(null, req));

    [HttpPut("stock/items/{id}")]
    [OperationRight(nameof(ApplicationOperations.StockManage))]
    public async Task<IActionResult> UpdateItem(string id, [FromBody] StockItemRequest req) => Ok(await _svc.SaveItemAsync(id, req));

    /// <summary>Мінімальні/максимальні залишки позиції за підрозділами (порожній divisionId — склад лабораторії); заміна повністю.</summary>
    [HttpPut("stock/items/{id}/levels")]
    [OperationRight(nameof(ApplicationOperations.StockManage))]
    public async Task<IActionResult> Levels(string id, [FromBody] List<StockLevelRequest> levels) => Ok(await _svc.SaveLevelsAsync(id, levels));

    [HttpGet("stock/balances")]
    public async Task<IActionResult> Balances([FromQuery] string? divisionId, [FromQuery] string? itemId) => Ok(await _svc.BalancesAsync(divisionId, itemId));

    [HttpGet("stock/movements")]
    public async Task<IActionResult> Movements([FromQuery] string? itemId, [FromQuery] string? divisionId, [FromQuery] string? kind, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
        => Ok(await _svc.MovementsAsync(itemId, divisionId, kind, from, to));

    [HttpPost("stock/receipts")]
    [OperationRight(nameof(ApplicationOperations.StockMovement))]
    public async Task<IActionResult> Receipt([FromBody] StockReceiptRequest req) => StatusCode(201, await _svc.ReceiptAsync(req));

    [HttpPost("stock/transfers")]
    [OperationRight(nameof(ApplicationOperations.StockMovement))]
    public async Task<IActionResult> Transfer([FromBody] StockTransferRequest req) => StatusCode(201, await _svc.TransferAsync(req));

    [HttpPost("stock/write-offs")]
    [OperationRight(nameof(ApplicationOperations.StockMovement))]
    public async Task<IActionResult> WriteOff([FromBody] StockWriteOffRequest req) => StatusCode(201, await _svc.WriteOffAsync(req));

    /// <summary>Автосписання за нормами витрат на отримані результати й тари на взяті пробірки за період (ідемпотентно).</summary>
    [HttpPost("stock/auto-consume")]
    [OperationRight(nameof(ApplicationOperations.StockMovement))]
    public async Task<IActionResult> AutoConsume([FromBody] StockAutoConsumeRequest req) => Ok(await _svc.AutoConsumeAsync(req));

    [HttpGet("stock/inventories")]
    public async Task<IActionResult> Inventories() => Ok(await _svc.InventoriesAsync());

    [HttpPost("stock/inventories")]
    [OperationRight(nameof(ApplicationOperations.StockMovement))]
    public async Task<IActionResult> StartInventory([FromQuery] string? divisionId, [FromQuery] string? note) => StatusCode(201, await _svc.StartInventoryAsync(divisionId, note));

    [HttpGet("stock/inventories/{id}")]
    public async Task<IActionResult> Inventory(string id) => Ok(await _svc.InventoryAsync(id));

    [HttpPut("stock/inventories/{id}/counts")]
    [OperationRight(nameof(ApplicationOperations.StockMovement))]
    public async Task<IActionResult> Count(string id, [FromBody] List<InventoryCountRequest> counts) => Ok(await _svc.CountInventoryAsync(id, counts));

    /// <summary>Проведення інвентаризації: коригування залишків на різницю й акт розбіжностей.</summary>
    [HttpPost("stock/inventories/{id}/post")]
    [OperationRight(nameof(ApplicationOperations.StockMovement))]
    public async Task<IActionResult> Post(string id) => Ok(await _svc.PostInventoryAsync(id));

    /// <summary>Алерти мінімального залишку (для бейджа меню «Склад реагентів» разом із /reagents/alerts).</summary>
    [HttpGet("stock/alerts")]
    public async Task<IActionResult> Alerts() => Ok(await _svc.AlertsAsync());

    [HttpGet("stock/purchase-requests")]
    public async Task<IActionResult> Requests([FromQuery] string? status) => Ok(await _svc.PurchaseRequestsAsync(status));

    [HttpGet("stock/purchase-requests/{id}")]
    public async Task<IActionResult> Request(string id) => Ok(await _svc.PurchaseRequestAsync(id));

    [HttpPut("stock/purchase-requests/{id}/lines")]
    [OperationRight(nameof(ApplicationOperations.StockManage))]
    public async Task<IActionResult> Lines(string id, [FromBody] List<PurchaseLineRequest> lines) => Ok(await _svc.SavePurchaseLinesAsync(id, lines));

    [HttpPost("stock/purchase-requests/{id}/send")]
    [OperationRight(nameof(ApplicationOperations.StockManage))]
    public async Task<IActionResult> Send(string id) => Ok(await _svc.SendPurchaseRequestAsync(id));

    [HttpGet("stock/purchase-requests/{id}/export")]
    public async Task<IActionResult> Export(string id)
    {
        var (name, csv) = await _svc.PurchaseCsvAsync(id);
        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray(), "text/csv; charset=utf-8", name);
    }

    [HttpGet("stock/cost-norms")]
    public async Task<IActionResult> Norms([FromQuery] string? testCode) => Ok(await _svc.CostNormsAsync(testCode));

    [HttpPut("stock/cost-norms/{testCode}")]
    [OperationRight(nameof(ApplicationOperations.StockManage))]
    public async Task<IActionResult> SaveNorms(string testCode, [FromBody] List<CostNormRequest> norms) => Ok(await _svc.SaveCostNormsAsync(testCode, norms));

    /// <summary>Звіт «Собівартість і ціна» за період (FR-REA-008).</summary>
    [HttpGet("stock/cost-report")]
    public async Task<IActionResult> CostReport([FromQuery] DateTime from, [FromQuery] DateTime to, [FromQuery] string? testCode) => Ok(await _svc.CostReportAsync(from, to, testCode));

    /// <summary>Факт проти норми за позиціями складу й невраховані втрати, грн (економіка тесту).</summary>
    [HttpGet("stock/consumption-variance")]
    [OperationRight(nameof(ApplicationOperations.AnalyticsEconomicsView))]
    public async Task<IActionResult> ConsumptionVariance([FromQuery] DateTime from, [FromQuery] DateTime to) => Ok(await _svc.ConsumptionVarianceAsync(from, to));
}
