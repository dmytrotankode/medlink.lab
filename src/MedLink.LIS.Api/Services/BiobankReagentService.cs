// Біобанк (штативи 8×12, комірки) та реагенти (лоти, списання, попередження)
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class RackRequest
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? RoomNumber { get; set; }
    public string? FreezerName { get; set; }
    public string? ShelfNumber { get; set; }
    public double TemperatureCelsius { get; set; } = -20;
    public int RowsCount { get; set; } = 8;
    public int ColsCount { get; set; } = 12;
    public bool IsActive { get; set; } = true;
}

public sealed class PlaceBatchRequest
{
    public string RackId { get; set; } = "";
    public List<string>? Barcodes { get; set; }
}

public sealed class PlaceCellRequest
{
    public string RackId { get; set; } = "";
    /// <summary>1..rows або літера A..H</summary>
    public string Row { get; set; } = "";
    public int Col { get; set; }
    public string Barcode { get; set; } = "";
    public DateTime? ExpiryAt { get; set; }
}

public sealed class ReagentLotRequest
{
    public string? AnalyzerId { get; set; }
    public string? TestCode { get; set; }
    public string ReagentName { get; set; } = "";
    public string? ReagentItemId { get; set; }
    public string LotNumber { get; set; } = "";
    public string? Manufacturer { get; set; }
    public int TestsInitial { get; set; }
    public int? TestsRemaining { get; set; }
    public int MinimumTests { get; set; } = 50;
    public DateTime ExpiryDate { get; set; }
    public DateTime? OpenedAt { get; set; }
    public int? OnboardStabilityDays { get; set; }
    public bool IsActive { get; set; } = true;
    public int UnitsPerTest { get; set; } = 1;
}

public sealed class BiobankService
{
    private readonly LisDbContext _db;
    private readonly IRolePolicy _policy;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly OrderStateService _state;
    private readonly RetentionService _retention;

    public BiobankService(LisDbContext db, IRolePolicy policy, IAuditService audit, ICurrentEmployee current, OrderStateService state, RetentionService retention)
    {
        _db = db; _policy = policy; _audit = audit; _current = current; _state = state; _retention = retention;
    }

    public async Task<List<object>> RacksAsync()
    {
        var racks = await _db.Racks.AsNoTracking().Include(r => r.Cells).Where(r => r.RecordState != RecordStates.Deleted).OrderBy(r => r.Code).ToListAsync();
        return racks.Select(r => RackDto(r)).ToList();
    }

    private static object RackDto(LabArchiveRack r) => new
    {
        r.Id, r.Code, r.Name, r.RoomNumber, r.FreezerName, r.ShelfNumber, r.TemperatureCelsius, r.RowsCount, r.ColsCount, r.IsActive, r.CreatedOn,
        capacity = r.RowsCount * r.ColsCount, occupied = r.Cells.Count(c => !c.IsDisposed && c.SampleId != null),
        expiredCount = r.Cells.Count(c => !c.IsDisposed && c.SampleId != null && c.ExpiryAt < DateTime.UtcNow)
    };

    public async Task<object> RackAsync(string id) => RackDto(await LoadRackAsync(id));
    private async Task<LabArchiveRack> LoadRackAsync(string id) => await _db.Racks.Include(r => r.Cells).FirstOrDefaultAsync(r => r.Id == id && r.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Штатив", id);

    public async Task<object> CreateRackAsync(RackRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Code)) throw ValidationException.Field("code", "Вкажіть код штатива");
        if (await _db.Racks.AnyAsync(r => r.Code == req.Code && r.RecordState != RecordStates.Deleted)) throw new ConflictException($"Штатив із кодом {req.Code} вже існує");
        if (req.RowsCount is < 1 or > 26 || req.ColsCount is < 1 or > 50) throw new ValidationException("Розмір штатива: рядків 1..26, колонок 1..50");
        var r = new LabArchiveRack { Code = req.Code, Name = req.Name, RoomNumber = req.RoomNumber, FreezerName = req.FreezerName, ShelfNumber = req.ShelfNumber, TemperatureCelsius = req.TemperatureCelsius, RowsCount = req.RowsCount, ColsCount = req.ColsCount, IsActive = req.IsActive };
        _db.Racks.Add(r);
        _audit.Log("CREATE", "lab_archive_rack", r.Id, null, req);
        await _db.SaveChangesAsync();
        return RackDto(r);
    }

    private async Task<LabArchiveRack> LoadRackWithAllCellsAsync(string id)
    {
        using var organizationWide = _db.Division.RunAs(null);
        return await LoadRackAsync(id);
    }

    public async Task<object> UpdateRackAsync(string id, RackRequest req)
    {
        var r = await LoadRackWithAllCellsAsync(id);
        var before = new { r.Code, r.Name, r.RoomNumber, r.FreezerName, r.ShelfNumber, r.TemperatureCelsius, r.RowsCount, r.ColsCount, r.IsActive };
        var maxRow = r.Cells.Where(c => c.SampleId != null && !c.IsDisposed).Select(c => c.RowNum).DefaultIfEmpty(0).Max();
        var maxCol = r.Cells.Where(c => c.SampleId != null && !c.IsDisposed).Select(c => c.ColNum).DefaultIfEmpty(0).Max();
        if (req.RowsCount < maxRow || req.ColsCount < maxCol) throw new ConflictException("Неможливо зменшити штатив: є зайняті комірки поза новими межами");
        if (!string.IsNullOrWhiteSpace(req.Code)) r.Code = req.Code;
        if (!string.IsNullOrWhiteSpace(req.Name)) r.Name = req.Name;
        r.RoomNumber = req.RoomNumber ?? r.RoomNumber; r.FreezerName = req.FreezerName ?? r.FreezerName; r.ShelfNumber = req.ShelfNumber ?? r.ShelfNumber;
        r.TemperatureCelsius = req.TemperatureCelsius; r.RowsCount = req.RowsCount; r.ColsCount = req.ColsCount; r.IsActive = req.IsActive;
        _audit.Log("UPDATE", "lab_archive_rack", r.Id, before, req);
        await _db.SaveChangesAsync();
        return RackDto(r);
    }

    public async Task DeleteRackAsync(string id)
    {
        var r = await LoadRackWithAllCellsAsync(id);
        if (r.Cells.Any(c => c.SampleId != null && !c.IsDisposed)) throw new ConflictException("Штатив містить зразки — спочатку вилучіть їх");
        _db.Racks.Remove(r);
        _audit.Log("DELETE", "lab_archive_rack", id, new { r.Code }, null);
        await _db.SaveChangesAsync();
    }

    public async Task<object> CellsAsync(string rackId)
    {
        var rack = await _db.Racks.AsNoTracking().Include(r => r.Cells).ThenInclude(c => c.Sample).ThenInclude(s => s!.Order).ThenInclude(o => o!.Patient)
            .Include(r => r.Cells).ThenInclude(c => c.Sample).ThenInclude(s => s!.BiomaterialType)
            .FirstOrDefaultAsync(r => r.Id == rackId) ?? throw NotFoundException.For("Штатив", rackId);
        var cells = new List<object>();
        for (var row = 1; row <= rack.RowsCount; row++)
            for (var col = 1; col <= rack.ColsCount; col++)
            {
                var c = rack.Cells.FirstOrDefault(x => x.RowNum == row && x.ColNum == col && !x.IsDisposed);
                cells.Add(new
                {
                    id = c?.Id, rackId, row, col, coordinate = $"{(char)('A' + row - 1)}{col:00}", isOccupied = c?.SampleId != null,
                    sampleId = c?.SampleId, barcode = c?.Barcode, storedAt = c?.StoredAt, expiryAt = c?.ExpiryAt, isExpired = c?.ExpiryAt < DateTime.UtcNow,
                    patientName = c?.Sample?.Order?.Patient?.Caption, orderNumber = c?.Sample?.Order?.OrderNumber,
                    biomaterialCode = c?.Sample?.BiomaterialType?.Code, biomaterialName = c?.Sample?.BiomaterialType?.Name
                });
            }
        return new { rack = RackDto(rack), cells };
    }

    public async Task<object> PlaceAsync(PlaceCellRequest req)
    {
        var rack = await LoadRackAsync(req.RackId);
        var row = ParseRow(req.Row);
        if (row < 1 || row > rack.RowsCount || req.Col < 1 || req.Col > rack.ColsCount) throw new ValidationException($"Координата поза межами штатива {rack.RowsCount}×{rack.ColsCount}");
        var sample = await _db.Samples.Include(s => s.Order).ThenInclude(o => o!.Samples).FirstOrDefaultAsync(s => s.Barcode == req.Barcode) ?? throw NotFoundException.For("Пробірка", req.Barcode);
        if (await _db.Cells.AnyAsync(c => c.SampleId == sample.Id && !c.IsDisposed)) throw new ConflictException($"Пробірка {req.Barcode} вже розміщена в біобанку");
        var cell = rack.Cells.FirstOrDefault(c => c.RowNum == row && c.ColNum == req.Col);
        if (cell != null && cell.SampleId != null && !cell.IsDisposed) throw new ConflictException($"Комірка {(char)('A' + row - 1)}{req.Col:00} зайнята пробіркою {cell.Barcode}");
        if (cell == null) { cell = new LabArchiveCell { RackId = rack.Id, RowNum = row, ColNum = req.Col }; rack.Cells.Add(cell); }
        cell.SampleId = sample.Id; cell.Barcode = sample.Barcode; cell.StoredAt = DateTime.UtcNow; cell.StoredById = _current.EmployeeId;
        // строк зберігання: вказаний вручну, інакше за політикою підрозділу/біоматеріалу (FR-GAP-050), інакше типові 180 діб
        var (policyExpiry, retentionPolicy) = await _retention.ExpiryForAsync(sample, cell.StoredAt!.Value);
        cell.ExpiryAt = req.ExpiryAt ?? policyExpiry; cell.IsDisposed = false; cell.DisposedAt = null; cell.DisposalReason = null;
        _policy.Ensure(LisEntities.Sample, SampleActions.Store, sample.Status, $"Пробірка {sample.Barcode}");
        sample.Status = SampleStatuses.Stored;
        _audit.Log("PLACE", "lab_archive_cell", cell.Id, null, new { rack.Code, row, req.Col, req.Barcode, cell.ExpiryAt });
        await _db.SaveChangesAsync();
        return new { cell.Id, rack.Code, row, req.Col, coordinate = cell.Coordinate, cell.Barcode, cell.StoredAt, cell.ExpiryAt, retentionDays = retentionPolicy?.RetentionDays ?? RetentionService.DefaultRetentionDays, storageTemperature = retentionPolicy?.StorageTemperature, policyId = retentionPolicy?.Id, manualExpiry = req.ExpiryAt != null };
    }

    /// <summary>
    /// Масове розміщення сканером: кожен штрихкод іде в наступну вільну комірку штатива (за рядками). Помилка однієї пробірки
    /// (немає такої, уже в біобанку, неприпустимий статус) не зупиняє решту; штатив заповнений — решта відхиляється.
    /// </summary>
    public async Task<object> PlaceBatchAsync(PlaceBatchRequest req)
    {
        var codes = (req.Barcodes ?? new()).Select(b => (b ?? "").Trim()).Where(b => b.Length > 0).ToList();
        if (codes.Count == 0) throw ValidationException.Field("barcodes", "Відскануйте хоча б одну пробірку");
        if (codes.Count > 200) throw ValidationException.Field("barcodes", "За один запит — не більше 200 пробірок");
        var rack = await LoadRackAsync(req.RackId);
        var taken = rack.Cells.Where(c => c.SampleId != null && !c.IsDisposed).Select(c => (c.RowNum, c.ColNum)).ToHashSet();
        var results = new List<object>();
        var placed = 0;
        foreach (var code in codes)
        {
            (int Row, int Col)? free = null;
            for (var r = 1; r <= rack.RowsCount && free == null; r++)
                for (var c = 1; c <= rack.ColsCount; c++)
                    if (!taken.Contains((r, c))) { free = (r, c); break; }
            if (free == null) { results.Add(new { barcode = code, ok = false, message = $"Штатив {rack.Code} заповнений" }); continue; }
            try
            {
                var res = await PlaceAsync(new PlaceCellRequest { RackId = rack.Id, Row = ((char)('A' + free.Value.Row - 1)).ToString(), Col = free.Value.Col, Barcode = code });
                taken.Add(free.Value);
                placed++;
                results.Add(new { barcode = code, ok = true, coordinate = $"{(char)('A' + free.Value.Row - 1)}{free.Value.Col:00}", result = res });
            }
            catch (LisException ex)
            {
                // PlaceAsync міг додати комірку в трекер до винятку — скидаємо, щоб не зберегти напівстан
                foreach (var e in _db.ChangeTracker.Entries().Where(x => x.State is EntityState.Added or EntityState.Modified).ToList())
                    e.State = e.State == EntityState.Added ? EntityState.Detached : EntityState.Unchanged;
                rack = await LoadRackAsync(req.RackId);
                results.Add(new { barcode = code, ok = false, message = ex.Message });
            }
        }
        return new { rackId = rack.Id, rackCode = rack.Code, total = codes.Count, placed, failed = codes.Count - placed, results };
    }

    public async Task<object> RemoveAsync(string cellId, string reason)
    {
        var cell = await _db.Cells.Include(c => c.Sample).ThenInclude(s => s!.Order).FirstOrDefaultAsync(c => c.Id == cellId) ?? throw NotFoundException.For("Комірка", cellId);
        if (cell.SampleId == null || cell.IsDisposed) throw new ConflictException("Комірка порожня — вилучати нічого");
        if (string.IsNullOrWhiteSpace(reason)) throw ValidationException.Field("reason", "Вкажіть причину списання (потрібна для акта)");
        if (cell.Sample != null) _policy.Ensure(LisEntities.Sample, SampleActions.Dispose, cell.Sample.Status, $"Пробірка {cell.Barcode}");
        cell.IsDisposed = true; cell.DisposedAt = DateTime.UtcNow; cell.DisposalReason = reason.Trim();
        if (cell.Sample != null && cell.Sample.Status == SampleStatuses.Stored) cell.Sample.Status = SampleStatuses.Disposed;
        _audit.Log("REMOVE", "lab_archive_cell", cell.Id, new { cell.Barcode }, new { reason });
        await _db.SaveChangesAsync();
        return new { cell.Id, cell.Barcode, cell.IsDisposed, cell.DisposedAt, cell.DisposalReason, actNumber = ActNumber(cell) };
    }

    private static string ActNumber(LabArchiveCell c) => $"АС-{(c.DisposedAt ?? DateTime.UtcNow):yyyyMMdd}-{c.Barcode}";

    public async Task<object> RetrieveAsync(string cellId, string reason)
    {
        var cell = await _db.Cells.Include(c => c.Sample).FirstOrDefaultAsync(c => c.Id == cellId) ?? throw NotFoundException.For("Комірка", cellId);
        if (cell.SampleId == null || cell.IsDisposed || cell.Sample == null) throw new ConflictException("Комірка порожня — видавати нічого");
        if (string.IsNullOrWhiteSpace(reason)) throw ValidationException.Field("reason", "Вкажіть причину видачі зразка");
        _policy.Ensure(LisEntities.Sample, SampleActions.Process, cell.Sample.Status, $"Пробірка {cell.Barcode}");
        cell.Sample.Status = SampleStatuses.Processing;
        cell.IsDisposed = true; cell.DisposedAt = DateTime.UtcNow; cell.DisposalReason = "Видано на повтор: " + reason.Trim();
        _audit.Log("RETRIEVE", "lab_archive_cell", cell.Id, new { cell.Barcode, status = SampleStatuses.Stored }, new { status = SampleStatuses.Processing }, reason);
        await _db.SaveChangesAsync();
        return new { cell.Id, cell.Barcode, sampleStatus = cell.Sample.Status, cell.DisposalReason };
    }

    public async Task<string> DisposalActAsync(string cellId)
    {
        var cell = await _db.Cells.AsNoTracking().Include(c => c.Rack).Include(c => c.Sample).ThenInclude(s => s!.Order)
            .FirstOrDefaultAsync(c => c.Id == cellId) ?? throw NotFoundException.For("Комірка", cellId);
        if (!cell.IsDisposed || cell.Sample?.Status != SampleStatuses.Disposed) throw new ConflictException("Акт формується лише для списаного зразка");
        var timeZone = await _db.Tenants.AsNoTracking().Where(t => t.Id == _db.CurrentTenantId).Select(t => t.TimeZone).FirstOrDefaultAsync();
        Func<string, string> h = System.Net.WebUtility.HtmlEncode!;
        // FR-PRN-005: єдина шапка лабораторії, як на бланку результатів
        var lab = await _db.LabSettingsAsync();
        return PrintedForms.Page($"Акт списання біоматеріалу № {ActNumber(cell)}", lab,
            $"<p>Дата списання: <b>{cell.DisposedAt?.ToLab(timeZone):dd.MM.yyyy HH:mm}</b></p>"
            + $"<table><tr><td>Штрихкод пробірки</td><td>{h(cell.Barcode ?? "")}</td></tr>"
            + $"<tr><td>Замовлення</td><td>{h(cell.Sample?.Order?.OrderNumber ?? "—")}</td></tr>"
            + $"<tr><td>Місце зберігання</td><td>{h(cell.Rack?.Name ?? "")} ({h(cell.Rack?.Code ?? "")}), комірка {h(cell.Coordinate)}</td></tr>"
            + $"<tr><td>Зберігався з</td><td>{cell.StoredAt?.ToLab(timeZone):dd.MM.yyyy}</td></tr>"
            + $"<tr><td>Причина списання</td><td>{h(cell.DisposalReason ?? "")}</td></tr>"
            + $"<tr><td>Виконав</td><td>{h(_current.FullName ?? _current.EmployeeId)}</td></tr></table>"
            + "<p style=\"margin-top:40px\">Підпис відповідальної особи: ______________________</p>");
    }

    public async Task<object> UpdateCellAsync(string cellId, DateTime? expiryAt)
    {
        var cell = await _db.Cells.FirstOrDefaultAsync(c => c.Id == cellId) ?? throw NotFoundException.For("Комірка", cellId);
        var before = cell.ExpiryAt;
        cell.ExpiryAt = expiryAt;
        _audit.Log("UPDATE", "lab_archive_cell", cell.Id, new { expiryAt = before }, new { expiryAt });
        await _db.SaveChangesAsync();
        return new { cell.Id, cell.Barcode, cell.ExpiryAt };
    }

    public async Task DeleteCellAsync(string cellId)
    {
        var cell = await _db.Cells.FirstOrDefaultAsync(c => c.Id == cellId) ?? throw NotFoundException.For("Комірка", cellId);
        if (cell.SampleId != null && !cell.IsDisposed) throw new ConflictException("Комірка зайнята — спочатку вилучіть зразок");
        _db.Cells.Remove(cell);
        _audit.Log("DELETE", "lab_archive_cell", cellId, new { cell.Coordinate }, null);
        await _db.SaveChangesAsync();
    }

    public async Task<object?> SearchAsync(string barcode)
    {
        var cell = await _db.Cells.AsNoTracking().Include(c => c.Rack).Include(c => c.Sample).ThenInclude(s => s!.Order).ThenInclude(o => o!.Patient)
            .Include(c => c.Sample).ThenInclude(s => s!.BiomaterialType)
            .FirstOrDefaultAsync(c => c.Barcode == barcode && !c.IsDisposed);
        if (cell == null) return null;
        return new
        {
            cell.Id, rackId = cell.RackId, rackCode = cell.Rack?.Code, rackName = cell.Rack?.Name, freezer = cell.Rack?.FreezerName, shelf = cell.Rack?.ShelfNumber, temperature = cell.Rack?.TemperatureCelsius,
            row = cell.RowNum, col = cell.ColNum, coordinate = cell.Coordinate, cell.Barcode, cell.StoredAt, cell.ExpiryAt, isExpired = cell.ExpiryAt < DateTime.UtcNow,
            patientName = cell.Sample?.Order?.Patient?.Caption, orderNumber = cell.Sample?.Order?.OrderNumber, sampleStatus = cell.Sample?.Status,
            biomaterialCode = cell.Sample?.BiomaterialType?.Code, biomaterialName = cell.Sample?.BiomaterialType?.Name
        };
    }

    public async Task<List<object>> ExpiredAsync()
    {
        var cells = await _db.Cells.AsNoTracking().Include(c => c.Rack).Where(c => !c.IsDisposed && c.SampleId != null && c.ExpiryAt < DateTime.UtcNow).ToListAsync();
        return cells.Select(c => new { c.Id, rackCode = c.Rack?.Code, coordinate = c.Coordinate, c.Barcode, c.ExpiryAt }).ToList<object>();
    }

    private static int ParseRow(string row)
    {
        if (string.IsNullOrWhiteSpace(row)) throw ValidationException.Field("row", "Вкажіть рядок (A..Z або 1..26)");
        if (int.TryParse(row, out var n)) return n;
        var ch = char.ToUpperInvariant(row.Trim()[0]);
        if (ch < 'A' || ch > 'Z') throw ValidationException.Field("row", "Рядок має бути літерою A..Z або числом");
        return ch - 'A' + 1;
    }
}

public sealed class ReagentService
{
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;

    public ReagentService(LisDbContext db, IAuditService audit) { _db = db; _audit = audit; }

    public async Task<List<LabReagentLot>> ListAsync(string? analyzerId, bool? isActive) =>
        await _db.ReagentLots.AsNoTracking().Include(l => l.Analyzer).Where(l => l.RecordState != RecordStates.Deleted && (analyzerId == null || l.AnalyzerId == analyzerId) && (isActive == null || l.IsActive == isActive))
            .OrderBy(l => l.ExpiryDate).ToListAsync();

    public async Task<LabReagentLot> GetAsync(string id) => await _db.ReagentLots.AsNoTracking().Include(l => l.Analyzer).FirstOrDefaultAsync(l => l.Id == id && l.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Лот реагенту", id);

    public async Task<LabReagentLot> CreateAsync(ReagentLotRequest req)
    {
        var item = await ResolveItemAsync(req.ReagentItemId);
        if (item != null) { if (string.IsNullOrWhiteSpace(req.ReagentName)) req.ReagentName = item.Name; req.Manufacturer ??= item.Manufacturer; req.TestCode ??= item.TestCode; }
        if (string.IsNullOrWhiteSpace(req.ReagentName) || string.IsNullOrWhiteSpace(req.LotNumber)) throw new ValidationException("Вкажіть назву реагенту та номер лоту");
        if (req.TestsInitial <= 0) throw ValidationException.Field("testsInitial", "Кількість тестів має бути > 0");
        if (req.AnalyzerId != null && !await _db.Analyzers.AnyAsync(a => a.Id == req.AnalyzerId)) throw ValidationException.Field("analyzerId", "Аналізатор не знайдено");
        var lot = new LabReagentLot
        {
            AnalyzerId = req.AnalyzerId, ReagentItemId = item?.Id, TestCode = req.TestCode, ReagentName = req.ReagentName, LotNumber = req.LotNumber, Manufacturer = req.Manufacturer, TestsInitial = req.TestsInitial,
            TestsRemaining = req.TestsRemaining ?? req.TestsInitial, MinimumTests = req.MinimumTests, ExpiryDate = req.ExpiryDate, OpenedAt = req.OpenedAt, OnboardStabilityDays = req.OnboardStabilityDays, IsActive = req.IsActive,
            UnitsPerTest = Math.Max(1, req.UnitsPerTest)
        };
        _db.ReagentLots.Add(lot);
        _audit.Log("CREATE", "lab_reagent_lot", lot.Id, null, req);
        await _db.SaveChangesAsync();
        return lot;
    }

    private async Task<LabReagentItem?> ResolveItemAsync(string? itemId)
    {
        if (string.IsNullOrWhiteSpace(itemId)) return null;
        return await _db.ReagentItems.AsNoTracking().FirstOrDefaultAsync(i => (i.Id == itemId || i.Code == itemId) && i.RecordState != RecordStates.Deleted)
            ?? throw ValidationException.Field("reagentItemId", "Позицію номенклатури реагентів не знайдено");
    }

    public async Task<LabReagentLot> UpdateAsync(string id, ReagentLotRequest req)
    {
        var lot = await _db.ReagentLots.FirstOrDefaultAsync(l => l.Id == id && l.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Лот реагенту", id);
        var before = new { lot.ReagentName, lot.LotNumber, lot.TestsRemaining, lot.MinimumTests, lot.ExpiryDate, lot.IsActive };
        if (req.ReagentItemId != null)
        {
            var item = await ResolveItemAsync(req.ReagentItemId);
            lot.ReagentItemId = item?.Id;
            if (item != null && string.IsNullOrWhiteSpace(req.ReagentName)) lot.ReagentName = item.Name;
        }
        if (!string.IsNullOrWhiteSpace(req.ReagentName)) lot.ReagentName = req.ReagentName;
        if (!string.IsNullOrWhiteSpace(req.LotNumber)) lot.LotNumber = req.LotNumber;
        lot.AnalyzerId = req.AnalyzerId ?? lot.AnalyzerId; lot.TestCode = req.TestCode ?? lot.TestCode; lot.Manufacturer = req.Manufacturer ?? lot.Manufacturer;
        if (req.TestsInitial > 0) lot.TestsInitial = req.TestsInitial;
        if (req.TestsRemaining.HasValue) lot.TestsRemaining = req.TestsRemaining.Value;
        lot.MinimumTests = req.MinimumTests;
        if (req.ExpiryDate != default) lot.ExpiryDate = req.ExpiryDate;
        lot.OpenedAt = req.OpenedAt ?? lot.OpenedAt; lot.OnboardStabilityDays = req.OnboardStabilityDays ?? lot.OnboardStabilityDays; lot.IsActive = req.IsActive;
        if (req.UnitsPerTest > 0) lot.UnitsPerTest = req.UnitsPerTest;
        _audit.Log("UPDATE", "lab_reagent_lot", lot.Id, before, req);
        await _db.SaveChangesAsync();
        return lot;
    }

    public async Task DeleteAsync(string id)
    {
        var lot = await _db.ReagentLots.FirstOrDefaultAsync(l => l.Id == id) ?? throw NotFoundException.For("Лот реагенту", id);
        if (lot.TestsRemaining != lot.TestsInitial) { lot.IsActive = false; lot.RecordState = RecordStates.Deleted; _audit.Log("SOFT_DELETE", "lab_reagent_lot", id, null, null, "Лот частково використано — деактивовано"); }
        else { _db.ReagentLots.Remove(lot); _audit.Log("DELETE", "lab_reagent_lot", id, new { lot.LotNumber }, null); }
        await _db.SaveChangesAsync();
    }

    public async Task<(LabReagentLot Lot, string? Warning, int Shortfall)> ConsumeAsync(string id, int tests)
    {
        if (tests <= 0) throw ValidationException.Field("tests", "Кількість має бути > 0");
        var lot = await _db.ReagentLots.FirstOrDefaultAsync(l => l.Id == id && l.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Лот реагенту", id);
        if (!lot.IsActive) throw new ConflictException("Лот вимкнено — списання неможливе");
        if (tests > Math.Max(0, lot.TestsRemaining))
            throw new ConflictException($"Недостатньо залишку: у лоті {lot.LotNumber} реагенту «{lot.ReagentName}» залишилось {Math.Max(0, lot.TestsRemaining)}, а списується {tests}");
        var take = tests;
        var shortfall = 0;
        lot.TestsRemaining -= take;
        lot.OpenedAt ??= DateTime.UtcNow;
        var warnings = new List<string>();
        if (lot.TestsRemaining <= 0) warnings.Add($"Реагент «{lot.ReagentName}» (лот {lot.LotNumber}) вичерпано");
        else if (lot.TestsRemaining <= lot.MinimumTests) warnings.Add($"Залишок реагенту «{lot.ReagentName}» (лот {lot.LotNumber}) — {lot.TestsRemaining}, мінімум {lot.MinimumTests}");
        var warning = warnings.Count == 0 ? null : string.Join("; ", warnings);
        _db.ReagentConsumptions.Add(new LabReagentConsumption { LotId = lot.Id, AnalyzerId = lot.AnalyzerId, TestCode = lot.TestCode, Units = take, Shortfall = shortfall, Kind = "MANUAL", Warning = warning });
        _audit.Log("CONSUME", "lab_reagent_lot", lot.Id, null, new { tests, consumed = take, shortfall, lot.TestsRemaining });
        await _db.SaveChangesAsync();
        return (lot, warning, shortfall);
    }

    public async Task<object> ConsumptionReportAsync(DateTime? from, DateTime? to, string? lotId, string? analyzerId, string? testCode)
    {
        var f = from ?? DateTime.UtcNow.AddDays(-30);
        var t = to.HasValue ? (to.Value.TimeOfDay == TimeSpan.Zero ? to.Value.Date.AddDays(1) : to.Value) : DateTime.UtcNow.AddMinutes(1);
        var q = _db.ReagentConsumptions.AsNoTracking().Include(c => c.Lot).ThenInclude(l => l!.Analyzer).Where(c => c.At >= f && c.At < t);
        if (!string.IsNullOrWhiteSpace(lotId)) q = q.Where(c => c.LotId == lotId);
        if (!string.IsNullOrWhiteSpace(analyzerId)) q = q.Where(c => c.AnalyzerId == analyzerId);
        if (!string.IsNullOrWhiteSpace(testCode)) q = q.Where(c => c.TestCode == testCode);
        var rows = await q.OrderByDescending(c => c.At).ToListAsync();
        var byLot = rows.GroupBy(c => c.LotId).Select(g =>
        {
            var lot = g.First().Lot;
            return new
            {
                lotId = g.Key, reagentName = lot?.ReagentName, lotNumber = lot?.LotNumber, analyzer = lot?.Analyzer?.Name, testCode = lot?.TestCode,
                units = g.Sum(x => x.Units), shortfall = g.Sum(x => x.Shortfall), runs = g.Count(), auto = g.Count(x => x.Kind != "MANUAL"), manual = g.Count(x => x.Kind == "MANUAL"),
                remaining = lot?.TestsRemaining, minimum = lot?.MinimumTests, belowMinimum = lot != null && lot.TestsRemaining <= lot.MinimumTests,
                firstAt = g.Min(x => x.At), lastAt = g.Max(x => x.At)
            };
        }).OrderByDescending(x => x.units).ToList();
        return new
        {
            from = f, to = t,
            totals = new { units = rows.Sum(r => r.Units), shortfall = rows.Sum(r => r.Shortfall), records = rows.Count, lots = byLot.Count },
            byLot,
            items = rows.Take(500).Select(c => new { c.Id, c.LotId, lotNumber = c.Lot?.LotNumber, reagentName = c.Lot?.ReagentName, c.OrderTestId, c.ResultId, c.TestCode, c.AnalyzerId, c.Units, c.Shortfall, c.Kind, c.At, c.Warning }).ToList()
        };
    }

    public async Task<List<object>> ByResultAsync(string orderTestId)
    {
        var rows = await _db.ReagentConsumptions.AsNoTracking().Include(c => c.Lot).Where(c => c.OrderTestId == orderTestId).OrderBy(c => c.At).ToListAsync();
        return rows.Select(c => (object)new { c.Id, c.LotId, lotNumber = c.Lot?.LotNumber, reagentName = c.Lot?.ReagentName, expiryDate = c.Lot?.ExpiryDate, c.Units, c.Shortfall, c.Kind, c.At, c.Warning }).ToList();
    }

    public async Task<List<object>> AlertsAsync()
    {
        var now = DateTime.UtcNow;
        var lots = await _db.ReagentLots.AsNoTracking().Include(l => l.Analyzer).Where(l => l.IsActive && l.RecordState != RecordStates.Deleted).ToListAsync();
        var alerts = new List<object>();
        foreach (var l in lots)
        {
            if (l.TestsRemaining <= 0) alerts.Add(new { l.Id, l.ReagentName, l.LotNumber, analyzer = l.Analyzer?.Name, type = "EMPTY", severity = "CRITICAL", message = "Реагент вичерпано" });
            else if (l.TestsRemaining <= l.MinimumTests) alerts.Add(new { l.Id, l.ReagentName, l.LotNumber, analyzer = l.Analyzer?.Name, type = "LOW_STOCK", severity = "WARNING", message = $"Залишок {l.TestsRemaining} тестів (мінімум {l.MinimumTests})" });
            if (l.ExpiryDate < now) alerts.Add(new { l.Id, l.ReagentName, l.LotNumber, analyzer = l.Analyzer?.Name, type = "EXPIRED", severity = "CRITICAL", message = $"Термін придатності минув {l.ExpiryDate:dd.MM.yyyy}" });
            else if (l.ExpiryDate < now.AddDays(14)) alerts.Add(new { l.Id, l.ReagentName, l.LotNumber, analyzer = l.Analyzer?.Name, type = "EXPIRING", severity = "WARNING", message = $"Термін придатності спливає {l.ExpiryDate:dd.MM.yyyy}" });
            if (l.OpenedAt.HasValue && l.OnboardStabilityDays.HasValue && l.OpenedAt.Value.AddDays(l.OnboardStabilityDays.Value) < now)
                alerts.Add(new { l.Id, l.ReagentName, l.LotNumber, analyzer = l.Analyzer?.Name, type = "ONBOARD_EXPIRED", severity = "WARNING", message = $"Перевищено on-board стабільність ({l.OnboardStabilityDays} дн. після відкриття)" });
        }
        return alerts;
    }
}
