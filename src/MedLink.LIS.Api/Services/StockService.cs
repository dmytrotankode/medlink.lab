// Склад витратних матеріалів і собівартість дослідження (FR-REA-005…008).
// Залишок позиції в підрозділі = сума рухів (lab_stock_movement). Надходження/переміщення/списання/інвентаризація створюють рухи;
// після кожної операції перераховуються алерти мінімального залишку й чернетки заявок на закупівлю (до максимального рівня, кратно упаковці).
// Собівартість: норми витрат на тест × ціна одиниці (остання прибуткова накладна або ціна упаковки / кратність) × (1 + частка повторів)
// + частка ВКЯ і калібрувань (вимірювання ВКЯ/калібрувань за період × вартість тесту / кількість пацієнтських тестів).
using System.Globalization;
using System.Text;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class StockItemRequest
{
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? Category { get; set; }
    public string? Unit { get; set; }
    public int? PackSize { get; set; }
    public string? Supplier { get; set; }
    public string? CatalogNumber { get; set; }
    public decimal? PackPrice { get; set; }
    public string? ReagentItemId { get; set; }
    public int? TubeTypeId { get; set; }
    public bool? IsActive { get; set; }
}

public sealed class StockLevelRequest { public string? DivisionId { get; set; } public decimal MinQty { get; set; } public decimal MaxQty { get; set; } }

public sealed class StockLineRequest
{
    public string ItemId { get; set; } = "";
    /// <summary>Кількість в одиницях обліку; або packages — у упаковках.</summary>
    public decimal? Qty { get; set; }
    public int? Packages { get; set; }
    public string? LotNumber { get; set; }
    public DateTime? ExpiryDate { get; set; }
    /// <summary>Ціна упаковки з накладної (для надходження).</summary>
    public decimal? PackPrice { get; set; }
}

public sealed class StockReceiptRequest
{
    public string? DivisionId { get; set; }
    public string? DocumentNumber { get; set; }
    public DateTime? At { get; set; }
    public List<StockLineRequest> Lines { get; set; } = new();
}

public sealed class StockTransferRequest
{
    public string? FromDivisionId { get; set; }
    public string? ToDivisionId { get; set; }
    public string? Comment { get; set; }
    public List<StockLineRequest> Lines { get; set; } = new();
}

public sealed class StockWriteOffRequest
{
    public string? DivisionId { get; set; }
    /// <summary>DEFECT | EXPIRED | OTHER</summary>
    public string Reason { get; set; } = "OTHER";
    public string? Comment { get; set; }
    public List<StockLineRequest> Lines { get; set; } = new();
}

public sealed class StockAutoConsumeRequest
{
    public string? DivisionId { get; set; }
    public DateTime From { get; set; }
    public DateTime To { get; set; }
}

public sealed class InventoryCountRequest { public string ItemId { get; set; } = ""; public decimal? CountedQty { get; set; } public string? Note { get; set; } }

public sealed class CostNormRequest { public string ItemId { get; set; } = ""; public decimal QtyPerTest { get; set; } public string? Note { get; set; } }

public sealed class PurchaseLineRequest { public string ItemId { get; set; } = ""; public decimal Qty { get; set; } }

public sealed class StockService
{
    private static readonly string[] WriteOffReasons = { "DEFECT", "EXPIRED", "OTHER" };
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;

    public StockService(LisDbContext db, IAuditService audit, ICurrentEmployee current)
    {
        _db = db; _audit = audit; _current = current;
    }

    // ================================================================== номенклатура (FR-REA-005)

    public async Task<List<object>> ItemsAsync(string? search, string? category, bool includeInactive)
    {
        var q = _db.StockItems.AsNoTracking().Where(i => i.RecordState != RecordStates.Deleted);
        if (!includeInactive) q = q.Where(i => i.IsActive);
        if (!string.IsNullOrWhiteSpace(category)) { var c = category.Trim().ToUpperInvariant(); q = q.Where(i => i.Category == c); }
        if (!string.IsNullOrWhiteSpace(search)) { var s = search.Trim().ToLower(); q = q.Where(i => i.Name.ToLower().Contains(s) || i.Code.ToLower().Contains(s)); }
        var items = await q.OrderBy(i => i.Name).ToListAsync();
        var ids = items.Select(i => i.Id).ToList();
        var totals = await _db.StockMovements.AsNoTracking().Where(m => ids.Contains(m.ItemId)).GroupBy(m => m.ItemId).Select(g => new { g.Key, Qty = g.Sum(m => m.Qty) }).ToDictionaryAsync(x => x.Key, x => x.Qty);
        var levels = await _db.StockLevels.AsNoTracking().Where(l => ids.Contains(l.ItemId)).ToListAsync();
        var prices = await UnitValuesAsync(ids);
        return items.Select(i => (object)ItemDto(i, totals.GetValueOrDefault(i.Id), levels.Where(l => l.ItemId == i.Id).ToList(), prices.GetValueOrDefault(i.Id))).ToList();
    }

    public async Task<object> SaveItemAsync(string? id, StockItemRequest req)
    {
        LabStockItem i;
        object? before = null;
        if (id == null) { i = new LabStockItem(); _db.StockItems.Add(i); }
        else { i = await _db.StockItems.FirstOrDefaultAsync(x => x.Id == id && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Позиція складу", id); before = Snapshot(i); }
        if (id == null || req.Code != null)
        {
            var code = (req.Code ?? "").Trim().ToUpperInvariant();
            if (code.Length == 0) throw ValidationException.Field("code", "Вкажіть код позиції");
            if (await _db.StockItems.AnyAsync(x => x.Code == code && x.Id != i.Id && x.RecordState != RecordStates.Deleted)) throw new ConflictException($"Позиція з кодом «{code}» уже є") { Code = "STOCK_ITEM_CODE_EXISTS" };
            i.Code = code;
        }
        if (id == null || req.Name != null)
        {
            if (string.IsNullOrWhiteSpace(req.Name)) throw ValidationException.Field("name", "Вкажіть назву позиції");
            i.Name = req.Name.Trim();
        }
        if (req.Category != null || id == null)
        {
            var c = (req.Category ?? StockCategories.Other).Trim().ToUpperInvariant();
            if (!StockCategories.All.Contains(c)) throw ValidationException.Field("category", $"Категорія: {string.Join(", ", StockCategories.All)}");
            i.Category = c;
        }
        if (req.Unit != null) { if (string.IsNullOrWhiteSpace(req.Unit)) throw ValidationException.Field("unit", "Вкажіть одиницю обліку"); i.Unit = req.Unit.Trim(); }
        if (req.PackSize.HasValue) { if (req.PackSize < 1) throw ValidationException.Field("packSize", "Кратність упаковки — від 1"); i.PackSize = req.PackSize.Value; }
        if (req.Supplier != null) i.Supplier = Trim(req.Supplier);
        if (req.CatalogNumber != null) i.CatalogNumber = Trim(req.CatalogNumber);
        if (req.PackPrice.HasValue) { if (req.PackPrice < 0) throw ValidationException.Field("packPrice", "Ціна не може бути від'ємною"); i.PackPrice = req.PackPrice.Value; }
        if (req.ReagentItemId != null)
        {
            i.ReagentItemId = Trim(req.ReagentItemId);
            if (i.ReagentItemId != null && !await _db.ReagentItems.AnyAsync(r => r.Id == i.ReagentItemId)) throw ValidationException.Field("reagentItemId", "Позицію номенклатури реагентів не знайдено");
        }
        if (req.TubeTypeId.HasValue)
        {
            i.TubeTypeId = req.TubeTypeId.Value == 0 ? null : req.TubeTypeId;
            if (i.TubeTypeId != null && !await _db.TubeTypes.AnyAsync(t => t.Id == i.TubeTypeId)) throw ValidationException.Field("tubeTypeId", "Тип пробірки не знайдено");
        }
        if (req.IsActive.HasValue) i.IsActive = req.IsActive.Value;
        _audit.Log(id == null ? "CREATE" : "UPDATE", "lab_stock_item", i.Id, before, Snapshot(i));
        await _db.SaveChangesAsync();
        var balance = await _db.StockMovements.Where(m => m.ItemId == i.Id).SumAsync(m => (decimal?)m.Qty) ?? 0;
        return ItemDto(i, balance, await _db.StockLevels.AsNoTracking().Where(l => l.ItemId == i.Id).ToListAsync(), await UnitValueAsync(i));
    }

    public async Task<object> SaveLevelsAsync(string itemId, List<StockLevelRequest> levels)
    {
        var item = await ItemAsync(itemId);
        foreach (var l in levels)
        {
            if (l.MinQty < 0 || l.MaxQty < 0) throw ValidationException.Field("minQty", "Залишки не можуть бути від'ємними");
            if (l.MaxQty < l.MinQty) throw ValidationException.Field("maxQty", "Максимальний рівень не може бути меншим за мінімальний");
            await DivisionOrNullAsync(l.DivisionId, "divisionId");
        }
        if (levels.GroupBy(l => Trim(l.DivisionId)).Any(g => g.Count() > 1)) throw ValidationException.Field("divisionId", "Підрозділ повторюється");
        var existing = await _db.StockLevels.Where(l => l.ItemId == item.Id).ToListAsync();
        _db.StockLevels.RemoveRange(existing);
        foreach (var l in levels) _db.StockLevels.Add(new LabStockLevel { ItemId = item.Id, DivisionId = Trim(l.DivisionId), MinQty = l.MinQty, MaxQty = l.MaxQty });
        _audit.Log("STOCK_LEVELS", "lab_stock_item", item.Id, existing.Select(e => new { e.DivisionId, e.MinQty, e.MaxQty }), levels);
        await _db.SaveChangesAsync();
        await RefreshPurchaseDraftsAsync();
        return await ItemsAsync(null, null, true);
    }

    // ================================================================== залишки й рух (FR-REA-007)

    public async Task<List<object>> BalancesAsync(string? divisionId, string? itemId)
    {
        var q = _db.StockMovements.AsNoTracking().AsQueryable();
        if (divisionId != null) { var d = Trim(divisionId); q = q.Where(m => m.DivisionId == d); }
        if (!string.IsNullOrWhiteSpace(itemId)) q = q.Where(m => m.ItemId == itemId);
        var rows = await q.GroupBy(m => new { m.ItemId, m.DivisionId, m.LotNumber }).Select(g => new { g.Key.ItemId, g.Key.DivisionId, g.Key.LotNumber, Qty = g.Sum(m => m.Qty), Expiry = g.Max(m => m.ExpiryDate) }).ToListAsync();
        var items = await _db.StockItems.AsNoTracking().Where(i => rows.Select(r => r.ItemId).Contains(i.Id)).ToDictionaryAsync(i => i.Id);
        var divisions = await DivisionNamesAsync(rows.Select(r => r.DivisionId));
        return rows.GroupBy(r => new { r.ItemId, r.DivisionId }).Select(g => (object)new
        {
            itemId = g.Key.ItemId, itemCode = items.GetValueOrDefault(g.Key.ItemId)?.Code, itemName = items.GetValueOrDefault(g.Key.ItemId)?.Name, unit = items.GetValueOrDefault(g.Key.ItemId)?.Unit,
            divisionId = g.Key.DivisionId, divisionName = g.Key.DivisionId == null ? "Склад лабораторії" : divisions.GetValueOrDefault(g.Key.DivisionId),
            qty = g.Sum(x => x.Qty),
            lots = g.Where(x => x.Qty != 0).OrderBy(x => x.Expiry).Select(x => new { lotNumber = x.LotNumber, qty = x.Qty, expiryDate = x.Expiry, expired = x.Expiry != null && x.Expiry < DateTime.UtcNow })
        }).ToList();
    }

    public async Task<List<object>> MovementsAsync(string? itemId, string? divisionId, string? kind, DateTime? from, DateTime? to)
    {
        var q = _db.StockMovements.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(itemId)) q = q.Where(m => m.ItemId == itemId);
        if (divisionId != null) { var d = Trim(divisionId); q = q.Where(m => m.DivisionId == d); }
        if (!string.IsNullOrWhiteSpace(kind)) { var k = kind.Trim().ToUpperInvariant(); q = q.Where(m => m.Kind == k); }
        if (from.HasValue) q = q.Where(m => m.At >= from.Value);
        if (to.HasValue) { var t = to.Value.TimeOfDay == TimeSpan.Zero ? to.Value.Date.AddDays(1) : to.Value; q = q.Where(m => m.At < t); }
        var rows = await q.OrderByDescending(m => m.At).Take(1000).ToListAsync();
        var items = await _db.StockItems.AsNoTracking().Where(i => rows.Select(r => r.ItemId).Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Name);
        var divisions = await DivisionNamesAsync(rows.Select(r => r.DivisionId));
        return rows.Select(m => (object)new
        {
            m.Id, m.ItemId, itemName = items.GetValueOrDefault(m.ItemId), m.DivisionId, divisionName = m.DivisionId == null ? "Склад лабораторії" : divisions.GetValueOrDefault(m.DivisionId),
            m.Kind, kindLabel = StockMovementKinds.Label(m.Kind), m.Qty, m.LotNumber, m.ExpiryDate, m.UnitValue, value = Math.Round(m.Qty * m.UnitValue, 2), m.DocumentNumber, m.Reason, m.RelatedId, m.At, m.ActorId
        }).ToList();
    }

    public async Task<object> ReceiptAsync(StockReceiptRequest req)
    {
        var division = await DivisionOrNullAsync(req.DivisionId, "divisionId");
        if (req.Lines.Count == 0) throw ValidationException.Field("lines", "Додайте позиції накладної");
        if (string.IsNullOrWhiteSpace(req.DocumentNumber)) throw ValidationException.Field("documentNumber", "Вкажіть номер прибуткової накладної");
        var created = new List<LabStockMovement>();
        foreach (var l in req.Lines)
        {
            var item = await ItemAsync(l.ItemId);
            var qty = Qty(l, item);
            if (item.Category is StockCategories.Reagent or StockCategories.Control or StockCategories.Calibrator)
            {
                if (string.IsNullOrWhiteSpace(l.LotNumber)) throw ValidationException.Field("lotNumber", $"{item.Name}: вкажіть лот");
                if (l.ExpiryDate == null) throw ValidationException.Field("expiryDate", $"{item.Name}: вкажіть термін придатності");
            }
            var packPrice = l.PackPrice ?? item.PackPrice;
            var m = new LabStockMovement
            {
                ItemId = item.Id, DivisionId = division, Kind = StockMovementKinds.Receipt, Qty = qty, LotNumber = Trim(l.LotNumber), ExpiryDate = l.ExpiryDate,
                UnitValue = item.PackSize > 0 ? Math.Round(packPrice / item.PackSize, 6) : packPrice, DocumentNumber = req.DocumentNumber.Trim(), At = req.At ?? DateTime.UtcNow, ActorId = Actor
            };
            _db.StockMovements.Add(m); created.Add(m);
        }
        _audit.Log("STOCK_RECEIPT", "lab_stock_movement", req.DocumentNumber.Trim(), null, created.Select(c => new { c.ItemId, c.Qty, c.LotNumber, c.ExpiryDate, c.UnitValue }));
        await _db.SaveChangesAsync();
        await RefreshPurchaseDraftsAsync();
        return new { documentNumber = req.DocumentNumber.Trim(), movements = created.Select(c => c.Id) };
    }

    /// <summary>Часовий пояс лабораторії з налаштувань організації (за замовчуванням Europe/Kyiv).</summary>
    private async Task<TimeZoneInfo> LabZoneAsync() =>
        LabClock.Zone(await _db.Tenants.AsNoTracking().Where(t => t.Id == _db.CurrentTenantId).Select(t => t.TimeZone).FirstOrDefaultAsync());

    public async Task<object> TransferAsync(StockTransferRequest req)
    {
        var from = await DivisionOrNullAsync(req.FromDivisionId, "fromDivisionId");
        var to = await DivisionOrNullAsync(req.ToDivisionId, "toDivisionId");
        if (from == to) throw ValidationException.Field("toDivisionId", "Підрозділи відправлення й отримання збігаються");
        if (req.Lines.Count == 0) throw ValidationException.Field("lines", "Додайте позиції переміщення");
        var doc = "TR-" + DateTime.UtcNow.ToLab(await LabZoneAsync()).ToString("yyMMddHHmmss");
        foreach (var l in req.Lines)
        {
            var item = await ItemAsync(l.ItemId);
            var qty = Qty(l, item);
            await EnsureAvailableAsync(item, from, Trim(l.LotNumber), qty);
            var unit = await UnitValueAsync(item);
            var expiry = Trim(l.LotNumber) == null ? null : await _db.StockMovements.Where(m => m.ItemId == item.Id && m.LotNumber == l.LotNumber).MaxAsync(m => m.ExpiryDate);
            var outM = new LabStockMovement { ItemId = item.Id, DivisionId = from, Kind = StockMovementKinds.TransferOut, Qty = -qty, LotNumber = Trim(l.LotNumber), ExpiryDate = expiry, UnitValue = unit, DocumentNumber = doc, Reason = Trim(req.Comment), At = DateTime.UtcNow, ActorId = Actor };
            var inM = new LabStockMovement { ItemId = item.Id, DivisionId = to, Kind = StockMovementKinds.TransferIn, Qty = qty, LotNumber = Trim(l.LotNumber), ExpiryDate = expiry, UnitValue = unit, DocumentNumber = doc, Reason = Trim(req.Comment), At = outM.At, ActorId = Actor };
            outM.RelatedId = inM.Id; inM.RelatedId = outM.Id;
            _db.StockMovements.AddRange(outM, inM);
        }
        _audit.Log("STOCK_TRANSFER", "lab_stock_movement", doc, null, new { from, to, req.Lines });
        await _db.SaveChangesAsync();
        await RefreshPurchaseDraftsAsync();
        return new { documentNumber = doc };
    }

    public async Task<object> WriteOffAsync(StockWriteOffRequest req)
    {
        var division = await DivisionOrNullAsync(req.DivisionId, "divisionId");
        var reason = (req.Reason ?? "OTHER").Trim().ToUpperInvariant();
        if (!WriteOffReasons.Contains(reason)) throw ValidationException.Field("reason", $"Причина списання: {string.Join(", ", WriteOffReasons)}");
        if (reason == "OTHER" && string.IsNullOrWhiteSpace(req.Comment)) throw ValidationException.Field("comment", "Опишіть причину списання");
        if (req.Lines.Count == 0) throw ValidationException.Field("lines", "Додайте позиції списання");
        var doc = "WO-" + DateTime.UtcNow.ToLab(await LabZoneAsync()).ToString("yyMMddHHmmss");
        foreach (var l in req.Lines)
        {
            var item = await ItemAsync(l.ItemId);
            var qty = Qty(l, item);
            await EnsureAvailableAsync(item, division, Trim(l.LotNumber), qty);
            _db.StockMovements.Add(new LabStockMovement
            {
                ItemId = item.Id, DivisionId = division, Kind = StockMovementKinds.WriteOff, Qty = -qty, LotNumber = Trim(l.LotNumber), UnitValue = await UnitValueAsync(item),
                DocumentNumber = doc, Reason = reason + (string.IsNullOrWhiteSpace(req.Comment) ? "" : ": " + req.Comment.Trim()), At = DateTime.UtcNow, ActorId = Actor
            });
        }
        _audit.Log("STOCK_WRITE_OFF", "lab_stock_movement", doc, null, new { division, reason, req.Comment, req.Lines });
        await _db.SaveChangesAsync();
        await RefreshPurchaseDraftsAsync();
        return new { documentNumber = doc };
    }

    /// <summary>
    /// Автосписання за період: на кожен отриманий результат показника — за нормами витрат (lab_cost_norm), на кожну взяту пробірку —
    /// позиція-тара її типу (TubeTypeId). Ідемпотентно: тест/пробірка списується один раз (RelatedId). Залишок може піти в мінус — це видно в алертах.
    /// </summary>
    public async Task<object> AutoConsumeAsync(StockAutoConsumeRequest req)
    {
        var division = await DivisionOrNullAsync(req.DivisionId, "divisionId");
        if (req.To < req.From) throw ValidationException.Field("to", "Кінець періоду раніше початку");
        var end = req.To.TimeOfDay == TimeSpan.Zero ? req.To.Date.AddDays(1) : req.To;
        var norms = await _db.CostNorms.AsNoTracking().ToListAsync();
        var normCodes = norms.Select(n => n.TestCode).Distinct().ToList();
        var tests = await _db.Results.AsNoTracking().Where(r => r.EnteredAt >= req.From && r.EnteredAt < end && normCodes.Contains(r.OrderTest!.TestCode))
            .Select(r => new { r.OrderTestId, r.OrderTest!.TestCode, r.OrderTest.RerunCount }).ToListAsync();
        var done = (await _db.StockMovements.AsNoTracking().Where(m => m.Kind == StockMovementKinds.AutoConsume && m.RelatedId != null).Select(m => m.RelatedId!).Distinct().ToListAsync()).ToHashSet();
        var itemsById = await _db.StockItems.AsNoTracking().ToDictionaryAsync(i => i.Id);
        var units = await UnitValuesAsync(itemsById.Keys.ToList());
        int testsConsumed = 0, tubesConsumed = 0;
        foreach (var t in tests.Where(t => !done.Contains(t.OrderTestId)))
        {
            foreach (var n in norms.Where(n => n.TestCode == t.TestCode))
                _db.StockMovements.Add(new LabStockMovement
                {
                    ItemId = n.ItemId, DivisionId = division, Kind = StockMovementKinds.AutoConsume, Qty = -n.QtyPerTest * (1 + t.RerunCount),
                    UnitValue = units.GetValueOrDefault(n.ItemId), RelatedId = t.OrderTestId, Reason = $"TEST: {t.TestCode}" + (t.RerunCount > 0 ? $" (повторів {t.RerunCount})" : ""), At = DateTime.UtcNow, ActorId = Actor
                });
            testsConsumed++;
        }
        var tubeItems = itemsById.Values.Where(i => i.TubeTypeId != null && i.IsActive).ToList();
        if (tubeItems.Count > 0)
        {
            var tubeTypes = tubeItems.Select(i => i.TubeTypeId!.Value).ToList();
            var samples = await _db.Samples.AsNoTracking().Where(s => s.CollectedAt >= req.From && s.CollectedAt < end && tubeTypes.Contains(s.TubeTypeId)).Select(s => new { s.Id, s.TubeTypeId }).ToListAsync();
            foreach (var s in samples.Where(s => !done.Contains(s.Id)))
            {
                var item = tubeItems.First(i => i.TubeTypeId == s.TubeTypeId);
                _db.StockMovements.Add(new LabStockMovement { ItemId = item.Id, DivisionId = division, Kind = StockMovementKinds.AutoConsume, Qty = -1, UnitValue = units.GetValueOrDefault(item.Id), RelatedId = s.Id, Reason = "CONTAINER", At = DateTime.UtcNow, ActorId = Actor });
                tubesConsumed++;
            }
        }
        _audit.Log("STOCK_AUTO_CONSUME", "lab_stock_movement", null, null, new { division, req.From, req.To, testsConsumed, tubesConsumed });
        await _db.SaveChangesAsync();
        await RefreshPurchaseDraftsAsync();
        return new { testsConsumed, tubesConsumed };
    }

    // ================================================================== інвентаризація

    public async Task<object> StartInventoryAsync(string? divisionId, string? note)
    {
        var division = await DivisionOrNullAsync(divisionId, "divisionId");
        if (await _db.StockInventories.AnyAsync(i => i.DivisionId == division && i.Status == "DRAFT"))
            throw new ConflictException("Для підрозділу вже є непроведена інвентаризація") { Code = "STOCK_INVENTORY_OPEN" };
        var balances = await _db.StockMovements.AsNoTracking().Where(m => m.DivisionId == division).GroupBy(m => m.ItemId).Select(g => new { g.Key, Qty = g.Sum(m => m.Qty) }).ToListAsync();
        var levelItems = await _db.StockLevels.AsNoTracking().Where(l => l.DivisionId == division).Select(l => l.ItemId).ToListAsync();
        var itemIds = balances.Where(b => b.Qty != 0).Select(b => b.Key).Union(levelItems).Distinct().ToList();
        var inv = new LabStockInventory { Number = await NextNumberAsync("lab_stock_inventory_number", "INV-{yy}-{00000}"), DivisionId = division, Note = Trim(note) };
        foreach (var id in itemIds)
            inv.Lines.Add(new LabStockInventoryLine { InventoryId = inv.Id, ItemId = id, ExpectedQty = balances.FirstOrDefault(b => b.Key == id)?.Qty ?? 0 });
        _db.StockInventories.Add(inv);
        _audit.Log("CREATE", "lab_stock_inventory", inv.Id, null, new { inv.Number, division, lines = inv.Lines.Count });
        await _db.SaveChangesAsync();
        return await InventoryAsync(inv.Id);
    }

    public async Task<object> CountInventoryAsync(string id, List<InventoryCountRequest> counts)
    {
        var inv = await _db.StockInventories.Include(i => i.Lines).FirstOrDefaultAsync(i => i.Id == id) ?? throw NotFoundException.For("Інвентаризація", id);
        if (inv.Status != "DRAFT") throw new ConflictException("Інвентаризацію вже проведено") { Code = "STOCK_INVENTORY_POSTED" };
        foreach (var c in counts)
        {
            if (c.CountedQty < 0) throw ValidationException.Field("countedQty", "Фактичний залишок не може бути від'ємним");
            var line = inv.Lines.FirstOrDefault(l => l.ItemId == c.ItemId);
            if (line == null)
            {
                await ItemAsync(c.ItemId);
                var expected = await _db.StockMovements.Where(m => m.ItemId == c.ItemId && m.DivisionId == inv.DivisionId).SumAsync(m => (decimal?)m.Qty) ?? 0;
                line = new LabStockInventoryLine { InventoryId = inv.Id, ItemId = c.ItemId, ExpectedQty = expected };
                inv.Lines.Add(line); _db.StockInventoryLines.Add(line);
            }
            line.CountedQty = c.CountedQty; line.Note = Trim(c.Note);
        }
        await _db.SaveChangesAsync();
        return await InventoryAsync(id);
    }

    /// <summary>Проведення: для кожної позиції з розбіжністю — рух INVENTORY_ADJUST на різницю; непідраховані позиції лишаються без змін.</summary>
    public async Task<object> PostInventoryAsync(string id)
    {
        var inv = await _db.StockInventories.Include(i => i.Lines).FirstOrDefaultAsync(i => i.Id == id) ?? throw NotFoundException.For("Інвентаризація", id);
        if (inv.Status != "DRAFT") throw new ConflictException("Інвентаризацію вже проведено") { Code = "STOCK_INVENTORY_POSTED" };
        if (inv.Lines.All(l => l.CountedQty == null)) throw ValidationException.Field("lines", "Внесіть фактичні залишки хоча б для однієї позиції");
        foreach (var l in inv.Lines.Where(l => l.CountedQty != null))
        {
            // облікова кількість на момент проведення (рухи могли бути після старту)
            var current = await _db.StockMovements.Where(m => m.ItemId == l.ItemId && m.DivisionId == inv.DivisionId).SumAsync(m => (decimal?)m.Qty) ?? 0;
            l.ExpectedQty = current;
            var diff = l.CountedQty!.Value - current;
            if (diff == 0) continue;
            var item = await ItemAsync(l.ItemId);
            _db.StockMovements.Add(new LabStockMovement
            {
                ItemId = l.ItemId, DivisionId = inv.DivisionId, Kind = StockMovementKinds.InventoryAdjust, Qty = diff, UnitValue = await UnitValueAsync(item),
                DocumentNumber = inv.Number, RelatedId = inv.Id, Reason = diff > 0 ? "Надлишок за інвентаризацією" : "Нестача за інвентаризацією", At = DateTime.UtcNow, ActorId = Actor
            });
        }
        inv.Status = "POSTED"; inv.PostedAt = DateTime.UtcNow; inv.PostedById = Actor;
        _audit.Log("STOCK_INVENTORY_POST", "lab_stock_inventory", inv.Id, null, new { inv.Number, lines = inv.Lines.Count(l => l.CountedQty != null) });
        await _db.SaveChangesAsync();
        await RefreshPurchaseDraftsAsync();
        return await InventoryAsync(id);
    }

    /// <summary>Акт інвентаризації з розбіжностями (облікова, фактична, різниця, вартість різниці).</summary>
    public async Task<object> InventoryAsync(string id)
    {
        var inv = await _db.StockInventories.AsNoTracking().Include(i => i.Lines).FirstOrDefaultAsync(i => i.Id == id) ?? throw NotFoundException.For("Інвентаризація", id);
        var items = await _db.StockItems.AsNoTracking().Where(i => inv.Lines.Select(l => l.ItemId).Contains(i.Id)).ToDictionaryAsync(i => i.Id);
        var units = await UnitValuesAsync(items.Keys.ToList());
        var lines = inv.Lines.OrderBy(l => items.GetValueOrDefault(l.ItemId)?.Name).Select(l => new
        {
            l.Id, l.ItemId, itemCode = items.GetValueOrDefault(l.ItemId)?.Code, itemName = items.GetValueOrDefault(l.ItemId)?.Name, unit = items.GetValueOrDefault(l.ItemId)?.Unit,
            l.ExpectedQty, l.CountedQty, difference = l.CountedQty == null ? (decimal?)null : l.CountedQty - l.ExpectedQty,
            differenceValue = l.CountedQty == null ? (decimal?)null : Math.Round((l.CountedQty.Value - l.ExpectedQty) * units.GetValueOrDefault(l.ItemId), 2), l.Note
        }).ToList();
        return new
        {
            inv.Id, inv.Number, inv.DivisionId, inv.Status, inv.StartedAt, inv.PostedAt, inv.PostedById, inv.Note, lines,
            discrepancies = lines.Count(l => l.difference is not null and not 0), discrepancyValue = lines.Sum(l => l.differenceValue ?? 0)
        };
    }

    public async Task<List<object>> InventoriesAsync() =>
        (await _db.StockInventories.AsNoTracking().OrderByDescending(i => i.StartedAt).Take(200).Select(i => new { i.Id, i.Number, i.DivisionId, i.Status, i.StartedAt, i.PostedAt, lines = i.Lines.Count }).ToListAsync())
        .Cast<object>().ToList();

    // ================================================================== мінімальні залишки, алерти, заявки (FR-REA-006)

    public sealed record StockAlert(string ItemId, string ItemCode, string ItemName, string Unit, string? DivisionId, decimal Balance, decimal MinQty, decimal MaxQty);

    /// <summary>Позиції, залишок яких у підрозділі досяг мінімального рівня або нижче.</summary>
    public async Task<List<StockAlert>> AlertsInternalAsync()
    {
        var levels = await _db.StockLevels.AsNoTracking().ToListAsync();
        if (levels.Count == 0) return new();
        var balances = await _db.StockMovements.AsNoTracking().GroupBy(m => new { m.ItemId, m.DivisionId }).Select(g => new { g.Key.ItemId, g.Key.DivisionId, Qty = g.Sum(m => m.Qty) }).ToListAsync();
        var items = await _db.StockItems.AsNoTracking().Where(i => i.IsActive && i.RecordState != RecordStates.Deleted).ToDictionaryAsync(i => i.Id);
        return levels.Where(l => items.ContainsKey(l.ItemId)).Select(l =>
        {
            var bal = balances.FirstOrDefault(b => b.ItemId == l.ItemId && b.DivisionId == l.DivisionId)?.Qty ?? 0;
            var i = items[l.ItemId];
            return new StockAlert(i.Id, i.Code, i.Name, i.Unit, l.DivisionId, bal, l.MinQty, l.MaxQty);
        }).Where(a => a.Balance <= a.MinQty && a.MinQty > 0).ToList();
    }

    public async Task<List<object>> AlertsAsync()
    {
        var alerts = await AlertsInternalAsync();
        var names = await DivisionNamesAsync(alerts.Select(a => a.DivisionId));
        return alerts.Select(a => (object)new
        {
            a.ItemId, a.ItemCode, a.ItemName, a.Unit, a.DivisionId, divisionName = a.DivisionId == null ? "Склад лабораторії" : names.GetValueOrDefault(a.DivisionId),
            a.Balance, a.MinQty, a.MaxQty, type = a.Balance <= 0 ? "EMPTY" : "BELOW_MIN", severity = a.Balance <= 0 ? "CRITICAL" : "WARNING",
            message = $"залишок {a.Balance:0.##} {a.Unit}, мінімум {a.MinQty:0.##}"
        }).ToList();
    }

    /// <summary>Чернетка заявки підрозділу доповнюється рядками BELOW_MIN: кількість до максимального рівня, кратно упаковці. Ручні рядки не змінюються.</summary>
    public async Task RefreshPurchaseDraftsAsync()
    {
        var alerts = await AlertsInternalAsync();
        var items = await _db.StockItems.AsNoTracking().Where(i => alerts.Select(a => a.ItemId).Contains(i.Id)).ToDictionaryAsync(i => i.Id);
        var drafts = await _db.PurchaseRequests.Include(r => r.Lines).Where(r => r.Status == "DRAFT").ToListAsync();
        foreach (var g in alerts.GroupBy(a => a.DivisionId))
        {
            var draft = drafts.FirstOrDefault(d => d.DivisionId == g.Key);
            if (draft == null)
            {
                draft = new LabPurchaseRequest { Number = await NextNumberAsync("lab_purchase_request_number", "PR-{yy}-{00000}"), DivisionId = g.Key, Note = "Сформовано автоматично за мінімальними залишками" };
                _db.PurchaseRequests.Add(draft); drafts.Add(draft);
            }
            foreach (var a in g)
            {
                var pack = Math.Max(1, items[a.ItemId].PackSize);
                var need = Math.Max(a.MaxQty, a.MinQty) - a.Balance;
                var packages = (int)Math.Ceiling(need / pack);
                if (packages < 1) packages = 1;
                var line = draft.Lines.FirstOrDefault(l => l.ItemId == a.ItemId);
                if (line == null) { line = new LabPurchaseRequestLine { RequestId = draft.Id, ItemId = a.ItemId }; draft.Lines.Add(line); _db.PurchaseRequestLines.Add(line); }
                else if (line.Reason != "BELOW_MIN") continue;
                line.Packages = packages; line.Qty = packages * pack;
            }
        }
        await _db.SaveChangesAsync();
    }

    public async Task<List<object>> PurchaseRequestsAsync(string? status)
    {
        var q = _db.PurchaseRequests.AsNoTracking().Include(r => r.Lines).AsQueryable();
        if (!string.IsNullOrWhiteSpace(status)) { var s = status.Trim().ToUpperInvariant(); q = q.Where(r => r.Status == s); }
        var list = await q.OrderByDescending(r => r.CreatedOn).Take(200).ToListAsync();
        var result = new List<object>();
        foreach (var r in list) result.Add(await RequestDtoAsync(r));
        return result;
    }

    public async Task<object> PurchaseRequestAsync(string id) =>
        await RequestDtoAsync(await _db.PurchaseRequests.AsNoTracking().Include(r => r.Lines).FirstOrDefaultAsync(r => r.Id == id) ?? throw NotFoundException.For("Заявка на закупівлю", id));

    public async Task<object> SavePurchaseLinesAsync(string id, List<PurchaseLineRequest> lines)
    {
        var r = await _db.PurchaseRequests.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Заявка на закупівлю", id);
        if (r.Status != "DRAFT") throw new ConflictException("Змінювати можна лише чернетку заявки") { Code = "PURCHASE_NOT_DRAFT" };
        _db.PurchaseRequestLines.RemoveRange(r.Lines);
        r.Lines.Clear();
        foreach (var l in lines.Where(l => l.Qty > 0))
        {
            var item = await ItemAsync(l.ItemId);
            var packages = (int)Math.Ceiling(l.Qty / Math.Max(1, item.PackSize));
            var line = new LabPurchaseRequestLine { RequestId = r.Id, ItemId = item.Id, Packages = packages, Qty = packages * Math.Max(1, item.PackSize), Reason = "MANUAL" };
            r.Lines.Add(line); _db.PurchaseRequestLines.Add(line);
        }
        _audit.Log("UPDATE", "lab_purchase_request", r.Id, null, lines);
        await _db.SaveChangesAsync();
        return await PurchaseRequestAsync(id);
    }

    public async Task<object> SendPurchaseRequestAsync(string id)
    {
        var r = await _db.PurchaseRequests.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Заявка на закупівлю", id);
        if (r.Status != "DRAFT") throw new ConflictException("Заявку вже надіслано або скасовано") { Code = "PURCHASE_NOT_DRAFT" };
        if (r.Lines.Count == 0) throw ValidationException.Field("lines", "Заявка порожня");
        r.Status = "SENT"; r.SentAt = DateTime.UtcNow;
        _audit.Log("PURCHASE_SEND", "lab_purchase_request", r.Id, null, new { r.Number });
        await _db.SaveChangesAsync();
        return await PurchaseRequestAsync(id);
    }

    /// <summary>Експорт заявки в CSV (UTF-8, «;»): код; назва; каталожний номер; постачальник; упаковок; кількість; одиниця; ціна упаковки; сума.</summary>
    public async Task<(string FileName, string Csv)> PurchaseCsvAsync(string id)
    {
        var r = await _db.PurchaseRequests.AsNoTracking().Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Заявка на закупівлю", id);
        var items = await _db.StockItems.AsNoTracking().Where(i => r.Lines.Select(l => l.ItemId).Contains(i.Id)).ToDictionaryAsync(i => i.Id);
        var sb = new StringBuilder("Код;Назва;Каталожний номер;Постачальник;Упаковок;Кількість;Одиниця;Ціна упаковки;Сума\n");
        foreach (var l in r.Lines)
        {
            var i = items[l.ItemId];
            sb.Append(string.Join(';', i.Code, Csv(i.Name), Csv(i.CatalogNumber), Csv(i.Supplier), l.Packages, l.Qty.ToString("0.###", CultureInfo.InvariantCulture), Csv(i.Unit),
                i.PackPrice.ToString("0.00", CultureInfo.InvariantCulture), (i.PackPrice * l.Packages).ToString("0.00", CultureInfo.InvariantCulture))).Append('\n');
        }
        return ($"{r.Number}.csv", sb.ToString());
    }

    private async Task<object> RequestDtoAsync(LabPurchaseRequest r)
    {
        var items = await _db.StockItems.AsNoTracking().Where(i => r.Lines.Select(l => l.ItemId).Contains(i.Id)).ToDictionaryAsync(i => i.Id);
        return new
        {
            r.Id, r.Number, r.DivisionId, r.Status, r.CreatedOn, r.SentAt, r.Note,
            lines = r.Lines.Select(l => new { l.Id, l.ItemId, itemCode = items.GetValueOrDefault(l.ItemId)?.Code, itemName = items.GetValueOrDefault(l.ItemId)?.Name, unit = items.GetValueOrDefault(l.ItemId)?.Unit, l.Qty, l.Packages, l.Reason, amount = (items.GetValueOrDefault(l.ItemId)?.PackPrice ?? 0) * l.Packages }),
            total = r.Lines.Sum(l => (items.GetValueOrDefault(l.ItemId)?.PackPrice ?? 0) * l.Packages)
        };
    }

    // ================================================================== норми витрат і собівартість (FR-REA-008)

    public async Task<List<object>> CostNormsAsync(string? testCode)
    {
        var q = _db.CostNorms.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(testCode)) q = q.Where(n => n.TestCode == testCode.Trim());
        var norms = await q.OrderBy(n => n.TestCode).ToListAsync();
        var items = await _db.StockItems.AsNoTracking().Where(i => norms.Select(n => n.ItemId).Contains(i.Id)).ToDictionaryAsync(i => i.Id);
        var units = await UnitValuesAsync(items.Keys.ToList());
        return norms.Select(n => (object)new
        {
            n.Id, n.TestCode, n.ItemId, itemName = items.GetValueOrDefault(n.ItemId)?.Name, unit = items.GetValueOrDefault(n.ItemId)?.Unit, category = items.GetValueOrDefault(n.ItemId)?.Category,
            n.QtyPerTest, unitValue = units.GetValueOrDefault(n.ItemId), costPerTest = Math.Round(n.QtyPerTest * units.GetValueOrDefault(n.ItemId), 4), n.Note
        }).ToList();
    }

    public async Task<List<object>> SaveCostNormsAsync(string testCode, List<CostNormRequest> norms)
    {
        var code = testCode.Trim();
        if (!await _db.Tests.AnyAsync(t => t.Code == code)) throw NotFoundException.For("Показник", code);
        foreach (var n in norms)
        {
            if (n.QtyPerTest <= 0) throw ValidationException.Field("qtyPerTest", "Норма витрат має бути більшою за нуль");
            await ItemAsync(n.ItemId);
        }
        if (norms.GroupBy(n => n.ItemId).Any(g => g.Count() > 1)) throw ValidationException.Field("itemId", "Позиція повторюється в нормах");
        var existing = await _db.CostNorms.Where(n => n.TestCode == code).ToListAsync();
        _db.CostNorms.RemoveRange(existing);
        foreach (var n in norms) _db.CostNorms.Add(new LabCostNorm { TestCode = code, ItemId = n.ItemId, QtyPerTest = n.QtyPerTest, Note = Trim(n.Note) });
        _audit.Log("COST_NORMS", "lab_cost_norm", code, existing.Select(e => new { e.ItemId, e.QtyPerTest }), norms);
        await _db.SaveChangesAsync();
        return await CostNormsAsync(code);
    }

    /// <summary>
    /// Звіт «Собівартість і ціна» за період: для кожного показника з нормами — кількість пацієнтських тестів, фактична частка повторів,
    /// вартість матеріалів на тест, частка ВКЯ і калібрувань, собівартість, ціна прайсу за замовчуванням (показник або послуга з одного показника), маржа.
    /// </summary>
    public async Task<object> CostReportAsync(DateTime from, DateTime to, string? testCode)
    {
        var end = to.TimeOfDay == TimeSpan.Zero ? to.Date.AddDays(1) : to;
        var norms = await _db.CostNorms.AsNoTracking().ToListAsync();
        if (!string.IsNullOrWhiteSpace(testCode)) norms = norms.Where(n => n.TestCode == testCode.Trim()).ToList();
        var codes = norms.Select(n => n.TestCode).Distinct().ToList();
        // FR-RES-006: показники з налаштованими ресурсами (персонал, обладнання, приміщення) потрапляють у звіт і без норм матеріалів
        var configured = await ServiceResourceService.ConfiguredCodesAsync(_db);
        if (!string.IsNullOrWhiteSpace(testCode)) configured = configured.Where(c => c == testCode.Trim()).ToList();
        codes = codes.Union(configured).Distinct().ToList();
        var resourceCosts = await ServiceResourceService.CostsAsync(_db, codes);
        var units = await UnitValuesAsync(norms.Select(n => n.ItemId).Distinct().ToList());
        var stats = await _db.Results.AsNoTracking().Where(r => r.EnteredAt >= from && r.EnteredAt < end && codes.Contains(r.OrderTest!.TestCode))
            .GroupBy(r => r.OrderTest!.TestCode).Select(g => new { g.Key, Tests = g.Count(), Reruns = g.Sum(r => r.OrderTest!.RerunCount) }).ToDictionaryAsync(x => x.Key);
        var qc = await _db.QcResults.AsNoTracking().Where(q => q.RunAt >= from && q.RunAt < end && codes.Contains(q.TestCode)).GroupBy(q => q.TestCode).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        var cal = await _db.Calibrations.AsNoTracking().Where(c => c.PerformedAt >= from && c.PerformedAt < end && c.TestCode != null && codes.Contains(c.TestCode)).GroupBy(c => c.TestCode!).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        var tests = await _db.Tests.AsNoTracking().Where(t => codes.Contains(t.Code)).Select(t => new { t.Id, t.Code, t.Name }).ToListAsync();
        var prices = await DefaultPricesAsync(tests.Select(t => t.Id).ToList());
        var categories = await _db.StockItems.AsNoTracking().Where(i => norms.Select(n => n.ItemId).Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Category);
        Bi.CostNormLine Line(LabCostNorm n) => new(n.ItemId, categories.GetValueOrDefault(n.ItemId) ?? StockCategories.Other, n.QtyPerTest, units.GetValueOrDefault(n.ItemId));
        Bi.TestVolume Volume(string code) { var s = stats.GetValueOrDefault(code); return new(s?.Tests ?? 0, s?.Reruns ?? 0, qc.GetValueOrDefault(code), cal.GetValueOrDefault(code)); }
        // факт проти норми: фактичне списання позиції розподіляється між показниками пропорційно їхній нормативній витраті
        var normative = norms.GroupBy(n => n.ItemId).ToDictionary(g => g.Key, g => g.Sum(n => Bi.TestCostCalculator.NormativeQty(Line(n), Volume(n.TestCode))));
        var actual = await ActualConsumptionAsync(normative.Keys.ToList(), from, end);
        var rows = codes.OrderBy(c => c).Select(code =>
        {
            var v = Volume(code);
            var rc = resourceCosts.GetValueOrDefault(code) ?? ResourceCost.Empty;
            var calc = Bi.TestCostCalculator.Compute(norms.Where(n => n.TestCode == code).Select(Line), v, rc.Total);
            var cost = calc.CostPerTest;
            var t = tests.FirstOrDefault(x => x.Code == code);
            decimal? price = t != null && prices.TryGetValue(t.Id, out var p) ? p : null;
            var normValue = norms.Where(n => n.TestCode == code).Sum(n => Bi.TestCostCalculator.NormativeQty(Line(n), v) * units.GetValueOrDefault(n.ItemId));
            var actualValue = norms.Where(n => n.TestCode == code).Sum(n =>
            {
                var nq = Bi.TestCostCalculator.NormativeQty(Line(n), v);
                var total = normative.GetValueOrDefault(n.ItemId);
                return (total == 0 ? 0 : actual.GetValueOrDefault(n.ItemId) * nq / total) * units.GetValueOrDefault(n.ItemId);
            });
            return new
            {
                testCode = code, testName = t?.Name, patientTests = v.PatientTests, reruns = v.Reruns, rerunPct = calc.RerunPct,
                qcRuns = v.QcRuns, calibrations = v.Calibrations,
                materialsPerTest = calc.ReagentPerTest, controlPerRun = calc.ControlPerRun, calibratorPerRun = calc.CalibratorPerRun,
                personnelPerTest = Math.Round(rc.Personnel, 4), equipmentPerTest = Math.Round(rc.Equipment, 4), roomPerTest = Math.Round(rc.Room, 4), qcSharePerTest = calc.QcSharePerTest, costPerTest = cost,
                price, margin = price.HasValue ? Math.Round(price.Value - cost, 2) : (decimal?)null,
                marginPct = price is > 0 ? Math.Round((price.Value - cost) / price.Value * 100, 1) : (decimal?)null,
                totalCost = Math.Round(cost * v.PatientTests, 2),
                normativeValue = Math.Round(normValue, 2), actualValue = Math.Round(actualValue, 2), varianceValue = Math.Round(actualValue - normValue, 2),
                variancePct = normValue == 0 ? (decimal?)null : Math.Round((actualValue - normValue) / normValue * 100, 1)
            };
        }).ToList();
        return new
        {
            from, to = end, rows, totalCost = rows.Sum(r => r.totalCost),
            normativeValue = rows.Sum(r => r.normativeValue), actualValue = rows.Sum(r => r.actualValue), unaccountedLoss = rows.Sum(r => r.varianceValue)
        };
    }

    /// <summary>Фактичне списання позицій за період: автосписання, списання й коригування інвентаризації (нестача додатна, надлишок від'ємний).</summary>
    private async Task<Dictionary<string, decimal>> ActualConsumptionAsync(List<string> itemIds, DateTime from, DateTime end) =>
        await _db.StockMovements.AsNoTracking()
            .Where(m => itemIds.Contains(m.ItemId) && m.At >= from && m.At < end && (m.Kind == StockMovementKinds.AutoConsume || m.Kind == StockMovementKinds.WriteOff || m.Kind == StockMovementKinds.InventoryAdjust))
            .GroupBy(m => m.ItemId).Select(g => new { g.Key, Qty = -g.Sum(m => m.Qty) }).ToDictionaryAsync(x => x.Key, x => x.Qty);

    /// <summary>
    /// Факт проти норми за позиціями складу: нормативна витрата = виконані постановки × норма (контроль — на постановку ВКЯ, калібратор — на калібрування),
    /// фактична — списання за період; невраховані втрати, грн = Σ (факт − норма) × ціна одиниці.
    /// </summary>
    public async Task<object> ConsumptionVarianceAsync(DateTime from, DateTime to)
    {
        if (to < from) throw ValidationException.Field("to", "Кінець періоду раніше початку");
        var end = to.TimeOfDay == TimeSpan.Zero ? to.Date.AddDays(1) : to;
        var norms = await _db.CostNorms.AsNoTracking().ToListAsync();
        var itemIds = norms.Select(n => n.ItemId).Distinct().ToList();
        var items = await _db.StockItems.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id);
        var units = await UnitValuesAsync(itemIds);
        var codes = norms.Select(n => n.TestCode).Distinct().ToList();
        var stats = await _db.Results.AsNoTracking().Where(r => r.EnteredAt >= from && r.EnteredAt < end && codes.Contains(r.OrderTest!.TestCode))
            .GroupBy(r => r.OrderTest!.TestCode).Select(g => new { g.Key, Tests = g.Count(), Reruns = g.Sum(r => r.OrderTest!.RerunCount) }).ToDictionaryAsync(x => x.Key);
        var qc = await _db.QcResults.AsNoTracking().Where(q => q.RunAt >= from && q.RunAt < end && codes.Contains(q.TestCode)).GroupBy(q => q.TestCode).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        var cal = await _db.Calibrations.AsNoTracking().Where(c => c.PerformedAt >= from && c.PerformedAt < end && c.TestCode != null && codes.Contains(c.TestCode)).GroupBy(c => c.TestCode!).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        var actual = await ActualConsumptionAsync(itemIds, from, end);
        var variances = itemIds.Select(id =>
        {
            var normQty = norms.Where(n => n.ItemId == id).Sum(n =>
            {
                var s = stats.GetValueOrDefault(n.TestCode);
                return Bi.TestCostCalculator.NormativeQty(new Bi.CostNormLine(id, items.GetValueOrDefault(id)?.Category ?? StockCategories.Other, n.QtyPerTest, units.GetValueOrDefault(id)),
                    new Bi.TestVolume(s?.Tests ?? 0, s?.Reruns ?? 0, qc.GetValueOrDefault(n.TestCode), cal.GetValueOrDefault(n.TestCode)));
            });
            return new Bi.ItemVariance(id, normQty, actual.GetValueOrDefault(id), units.GetValueOrDefault(id));
        }).ToList();
        var rows = variances.Select(v =>
        {
            var i = items.GetValueOrDefault(v.ItemId);
            return new
            {
                itemId = v.ItemId, code = i?.Code, name = i?.Name, category = i?.Category, categoryLabel = StockCategories.Label(i?.Category ?? ""), unit = i?.Unit,
                tests = norms.Where(n => n.ItemId == v.ItemId).Select(n => n.TestCode).Distinct().OrderBy(c => c).ToList(),
                normativeQty = Math.Round(v.NormativeQty, 3), actualQty = Math.Round(v.ActualQty, 3), deltaQty = Math.Round(v.DeltaQty, 3), unitValue = Math.Round(v.UnitValue, 4),
                normativeValue = v.NormativeValue, actualValue = v.ActualValue, deltaValue = v.DeltaValue, deltaPct = v.DeltaPct
            };
        }).OrderByDescending(r => r.deltaValue).ToList();
        var normativeValue = rows.Sum(r => r.normativeValue);
        var loss = Bi.ConsumptionVariance.UnaccountedLoss(variances);
        return new
        {
            from, to = end, rows, normativeValue, actualValue = rows.Sum(r => r.actualValue), unaccountedLoss = loss,
            lossPct = normativeValue == 0 ? (decimal?)null : Math.Round(loss / normativeValue * 100, 1)
        };
    }

    /// <summary>Ціна показника в прайсі за замовчуванням: позиція показника або послуги, що складається лише з цього показника.</summary>
    private async Task<Dictionary<string, decimal>> DefaultPricesAsync(List<string> testIds)
    {
        var list = await _db.PriceLists.AsNoTracking().Where(p => p.IsDefault && p.IsActive).Select(p => p.Id).FirstOrDefaultAsync();
        if (list == null) return new();
        var direct = await _db.PriceListItems.AsNoTracking().Where(i => i.PriceListId == list && i.TestId != null && testIds.Contains(i.TestId)).ToListAsync();
        var result = direct.GroupBy(i => i.TestId!).ToDictionary(g => g.Key, g => g.First().Price);
        var single = await _db.Profiles.AsNoTracking().Where(p => p.Items.Count == 1 && testIds.Contains(p.Items.First().TestId)).Select(p => new { p.Id, TestId = p.Items.First().TestId }).ToListAsync();
        var profilePrices = await _db.PriceListItems.AsNoTracking().Where(i => i.PriceListId == list && i.ProfileId != null && single.Select(s => s.Id).Contains(i.ProfileId)).ToListAsync();
        foreach (var s in single)
            if (!result.ContainsKey(s.TestId) && profilePrices.FirstOrDefault(p => p.ProfileId == s.Id) is { } pp) result[s.TestId] = pp.Price;
        return result;
    }

    // ================================================================== допоміжне

    private string? Actor => string.IsNullOrWhiteSpace(_current.EmployeeId) ? null : _current.EmployeeId;

    private async Task<LabStockItem> ItemAsync(string id) =>
        await _db.StockItems.AsNoTracking().FirstOrDefaultAsync(i => (i.Id == id || i.Code == id) && i.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Позиція складу", id);

    private static decimal Qty(StockLineRequest l, LabStockItem item)
    {
        var qty = l.Qty ?? (l.Packages.HasValue ? l.Packages.Value * (decimal)Math.Max(1, item.PackSize) : 0);
        if (qty <= 0) throw ValidationException.Field("qty", $"{item.Name}: кількість має бути більшою за нуль");
        return qty;
    }

    private async Task EnsureAvailableAsync(LabStockItem item, string? division, string? lot, decimal qty)
    {
        var q = _db.StockMovements.Where(m => m.ItemId == item.Id && m.DivisionId == division);
        if (lot != null) q = q.Where(m => m.LotNumber == lot);
        var balance = await q.SumAsync(m => (decimal?)m.Qty) ?? 0;
        if (balance < qty) throw new ConflictException($"{item.Name}: недостатньо залишку ({balance:0.##} {item.Unit}{(lot != null ? $", лот {lot}" : "")}), потрібно {qty:0.##}") { Code = "STOCK_INSUFFICIENT" };
    }

    private async Task<decimal> UnitValueAsync(LabStockItem item) => (await UnitValuesAsync(new List<string> { item.Id })).GetValueOrDefault(item.Id);

    /// <summary>Ціна одиниці: остання прибуткова накладна з ненульовою ціною, інакше ціна упаковки / кратність.</summary>
    public async Task<Dictionary<string, decimal>> UnitValuesAsync(List<string> itemIds)
    {
        var receipts = await _db.StockMovements.AsNoTracking().Where(m => itemIds.Contains(m.ItemId) && m.Kind == StockMovementKinds.Receipt && m.UnitValue > 0)
            .GroupBy(m => m.ItemId).Select(g => new { g.Key, Last = g.OrderByDescending(m => m.At).Select(m => m.UnitValue).First() }).ToListAsync();
        var items = await _db.StockItems.AsNoTracking().Where(i => itemIds.Contains(i.Id)).Select(i => new { i.Id, i.PackPrice, i.PackSize }).ToListAsync();
        return items.ToDictionary(i => i.Id, i => receipts.FirstOrDefault(r => r.Key == i.Id)?.Last ?? (i.PackSize > 0 ? Math.Round(i.PackPrice / i.PackSize, 6) : i.PackPrice));
    }

    private async Task<string?> DivisionOrNullAsync(string? id, string field)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        var key = id.Trim();
        if (!await _db.Divisions.AsNoTracking().AnyAsync(d => d.Id == key)) throw ValidationException.Field(field, $"Підрозділ «{key}» не знайдено");
        return key;
    }

    private async Task<Dictionary<string, string>> DivisionNamesAsync(IEnumerable<string?> ids)
    {
        var list = ids.Where(x => x != null).Select(x => x!).Distinct().ToList();
        return list.Count == 0 ? new() : await _db.Divisions.AsNoTracking().Where(d => list.Contains(d.Id)).ToDictionaryAsync(d => d.Id, d => d.Name);
    }

    private async Task<string> NextNumberAsync(string code, string mask)
    {
        var at = DateTime.UtcNow;
        var numerator = await _db.Numerators.AsNoTracking().FirstOrDefaultAsync(x => x.Code == code);
        var template = numerator ?? new LabNumerator { Code = code, Name = code, Mask = mask, ResetByPeriod = true };
        var value = await NumeratorService.NextSequenceAsync(_db, code, NumeratorService.ScopeKey(template, at));
        return NumeratorService.ApplyMask(template.Mask, at, value);
    }

    private static object ItemDto(LabStockItem i, decimal balance, List<LabStockLevel> levels, decimal unitValue) => new
    {
        i.Id, i.Code, i.Name, i.Category, categoryLabel = StockCategories.Label(i.Category), i.Unit, i.PackSize, i.Supplier, i.CatalogNumber, i.PackPrice, unitValue,
        i.ReagentItemId, i.TubeTypeId, i.IsActive, balance, levels = levels.Select(l => new { l.DivisionId, l.MinQty, l.MaxQty })
    };

    private static object Snapshot(LabStockItem i) => new { i.Code, i.Name, i.Category, i.Unit, i.PackSize, i.Supplier, i.CatalogNumber, i.PackPrice, i.ReagentItemId, i.TubeTypeId, i.IsActive };
    private static string? Trim(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static string Csv(string? s) => s == null ? "" : s.Contains(';') || s.Contains('"') ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
}
