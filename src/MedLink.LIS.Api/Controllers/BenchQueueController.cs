// Черга направлень робочого столу й верифікації (рішення 4.8, пакет WS1): ліва черга, права панель направлення, скан пробірки.
using Core.Security;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers;

public sealed class BenchQueueController : LisControllerBase
{
    private readonly BenchQueueService _svc;
    public BenchQueueController(WorklistService worklist, LisDbContext db, AccessControlService access) { _svc = new BenchQueueService(worklist, db, access); }

    /// <summary>Ліва черга: направлення з лічильниками; сортування — критичні → CITO за строком → «Увага» → час прийому.</summary>
    [HttpGet("worklist/orders")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Queue([FromQuery] BenchQueueFilter filter) => Ok(await _svc.QueueAsync(filter));

    /// <summary>Права панель: шапка направлення й усі його показники.</summary>
    [HttpGet("worklist/orders/{orderId}")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> Order(string orderId) => Ok(await _svc.OrderAsync(orderId));

    /// <summary>Скан пробірки: до якого направлення належить штрихкод і чи прийнято пробу.</summary>
    [HttpGet("worklist/by-barcode/{barcode}")]
    [OperationRight(nameof(ApplicationOperations.ResultsRead))]
    public async Task<IActionResult> ByBarcode(string barcode) => Ok(await _svc.ByBarcodeAsync(barcode));
}
