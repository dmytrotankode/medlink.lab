// Логістика зразків: маніфести (створення → DISPATCHED → RECEIVED/REJECTED), холодовий ланцюг +2..+8 °C
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class ManifestRequest
{
    public string OriginDepartmentId { get; set; } = "";
    public string DestinationDepartmentId { get; set; } = "";
    public string? CourierName { get; set; }
    public string? CourierPhone { get; set; }
    public double? TemperatureDispatch { get; set; }
    public List<string> Barcodes { get; set; } = new();
    public string? Notes { get; set; }
    /// <summary>false → створити чернетку (CREATED) без відправки.</summary>
    public bool DispatchNow { get; set; } = true;
}

public sealed class ManifestReceiveRequest
{
    public double? TemperatureReceipt { get; set; }
    public List<string> ReceivedBarcodes { get; set; } = new();
    public string? Notes { get; set; }
}

public sealed partial class LogisticsService
{
    private readonly LisDbContext _db;
    private readonly IRolePolicy _policy;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly INumeratorService _numerators;
    private readonly OrderStateService _state;
    private readonly SectionJournalService _journal;

    public LogisticsService(LisDbContext db, IRolePolicy policy, IAuditService audit, ICurrentEmployee current, INumeratorService numerators, OrderStateService state, SectionJournalService journal)
    {
        _db = db; _policy = policy; _audit = audit; _current = current; _numerators = numerators; _state = state; _journal = journal;
    }

    private IQueryable<LabSampleLogistics> Query() => _db.Logistics.Include(m => m.Items).Include(m => m.OriginDepartment).Include(m => m.DestinationDepartment);

    /// <summary>Друкований супровідний лист маніфесту з єдиною шапкою лабораторії (FR-PRN-005).</summary>
    public async Task<string> ManifestPrintHtmlAsync(string id)
    {
        var m = await Query().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Маніфест", id);
        var timeZone = await _db.Tenants.AsNoTracking().Where(t => t.Id == _db.CurrentTenantId).Select(t => t.TimeZone).FirstOrDefaultAsync();
        string h(string? v) => System.Net.WebUtility.HtmlEncode(v ?? "");
        var lab = await _db.LabSettingsAsync();
        var rows = string.Concat(m.Items.OrderBy(i => i.Barcode).Select((i, n) => $"<tr><td>{n + 1}</td><td>{h(i.Barcode)}</td></tr>"));
        var body = $"<table><tr><td>Номер маніфесту</td><td>{h(m.ManifestNumber)}</td></tr><tr><td>Відправник</td><td>{h(m.OriginDepartment?.Name)}</td></tr>"
            + $"<tr><td>Одержувач</td><td>{h(m.DestinationDepartment?.Name)}</td></tr><tr><td>Кур'єр</td><td>{h(m.CourierName)} {h(m.CourierPhone)}</td></tr>"
            + $"<tr><td>Відправлено</td><td>{m.DispatchedAt?.ToLab(timeZone):dd.MM.yyyy HH:mm}</td></tr><tr><td>Температура відправлення</td><td>{m.TemperatureDispatch?.ToString("0.0")} °C</td></tr></table>"
            + $"<h3>Проби ({m.Items.Count})</h3><table><tr><th>№</th><th>Штрихкод</th></tr>{rows}</table>"
            + "<p style=\"margin-top:40px\">Здав: ____________ &nbsp; Прийняв: ____________</p>";
        return PrintedForms.Page($"Супровідний лист до маніфесту {m.ManifestNumber}", lab, body);
    }

    public async Task<List<object>> ListAsync(string? status)
    {
        var items = await Query().AsNoTracking().Where(m => m.RecordState != RecordStates.Deleted && (status == null || m.Status == status.ToUpper())).OrderByDescending(m => m.CreatedOn).ToListAsync();
        var regimes = await RegimesAsync(items.Select(m => m.Id).ToList());
        return items.Select(m => ToDto(m, regimes[m.Id])).ToList();
    }

    public async Task<object> GetAsync(string id)
    {
        var m = await LoadAsync(id);
        return ToDto(m, (await RegimesAsync(new List<string> { m.Id }))[m.Id]);
    }

    private async Task<Dictionary<string, (double Min, double Max)>> RegimesAsync(List<string> manifestIds)
    {
        var settings = await _db.LabSettingsAsync();
        var fallback = (Min: settings?.ColdChainMinC ?? 2.0, Max: settings?.ColdChainMaxC ?? 8.0);
        var typed = await _db.TransportContainers.AsNoTracking().Where(c => c.ManifestId != null && manifestIds.Contains(c.ManifestId) && c.Type!.TempMinC != null && c.Type.TempMaxC != null)
            .Select(c => new { Id = c.ManifestId!, Min = c.Type!.TempMinC!.Value, Max = c.Type.TempMaxC!.Value }).ToListAsync();
        var map = new Dictionary<string, (double Min, double Max)>();
        foreach (var id in manifestIds) map[id] = fallback;
        foreach (var t in typed) map[t.Id] = (t.Min, t.Max);
        return map;
    }

    private async Task<LabSampleLogistics> LoadAsync(string id) => await Query().FirstOrDefaultAsync(m => m.Id == id && m.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Маніфест", id);

    private object ToDto(LabSampleLogistics m, (double Min, double Max) regime) => new
    {
        tempMinC = regime.Min, tempMaxC = regime.Max, temperatureRegime = $"{regime.Min:0.#}…{regime.Max:0.#} °C",
        m.Id, m.ManifestNumber, m.OriginDepartmentId, originDepartmentName = m.OriginDepartment?.Name, m.DestinationDepartmentId, destinationDepartmentName = m.DestinationDepartment?.Name,
        m.CourierName, m.CourierPhone, m.RouteId, m.DispatchedAt, m.DispatchedById, m.TemperatureDispatch, m.ReceivedAt, m.ReceivedById, m.TemperatureReceipt, m.IsColdChainViolated, m.Status, m.Notes, m.CreatedOn,
        items = m.Items.Select(i => new { i.Id, i.SampleId, i.Barcode, i.Status }),
        allowedActions = _policy.AllowedActions(LisEntities.Manifest, m.Status), stateMachine = LisStateMachine.Describe(LisEntities.Manifest)
    };

    public async Task<object> CreateAsync(ManifestRequest req)
    {
        if (req.Barcodes.Count == 0) throw ValidationException.Field("barcodes", "Додайте хоча б одну пробірку");
        if (!await _db.Divisions.AnyAsync(d => d.Id == req.OriginDepartmentId)) throw ValidationException.Field("originDepartmentId", "Підрозділ-відправник не знайдено");
        if (!await _db.Divisions.AnyAsync(d => d.Id == req.DestinationDepartmentId)) throw ValidationException.Field("destinationDepartmentId", "Підрозділ-отримувач не знайдено");
        var m = new LabSampleLogistics
        {
            ManifestNumber = await _numerators.NextManifestNumberAsync(DateTime.UtcNow), OriginDepartmentId = req.OriginDepartmentId, DestinationDepartmentId = req.DestinationDepartmentId,
            CourierName = req.CourierName, CourierPhone = req.CourierPhone, TemperatureDispatch = req.TemperatureDispatch, Notes = req.Notes, Status = LisStateMachine.ManifestCreated
        };
        _db.Logistics.Add(m);
        await AddItemsAsync(m, req.Barcodes);
        if (req.DispatchNow) Dispatch(m);
        _audit.Log("CREATE", "lab_sample_logistics", m.Id, null, new { m.ManifestNumber, m.Status, req.Barcodes });
        await _db.SaveChangesAsync();
        return await GetAsync(m.Id);
    }

    private async Task AddItemsAsync(LabSampleLogistics m, IEnumerable<string> barcodes)
    {
        foreach (var bc in barcodes.Distinct())
        {
            var sample = await _db.Samples.Include(s => s.Order).ThenInclude(o => o!.Samples).FirstOrDefaultAsync(s => s.Barcode == bc || s.ExternalBarcode == bc) ?? throw NotFoundException.For("Пробірка", bc);
            if (sample.Status != SampleStatuses.Collected) throw new ConflictException($"Пробірка {bc} має статус «{UkLabels.Status(LisEntities.Sample, sample.Status)}»: до маршрутного листа додаються лише забрані пробірки");
            if (m.Items.Any(i => i.SampleId == sample.Id)) continue;
            m.Items.Add(new LabSampleLogisticsItem { LogisticsId = m.Id, SampleId = sample.Id, Barcode = sample.Barcode, Status = "EN_ROUTE" });
        }
    }

    private void Dispatch(LabSampleLogistics m, bool system = false)
    {
        var rule = system
            ? LisStateMachine.EnsureStatus(LisEntities.Manifest, ManifestActions.Dispatch, m.Status, $"Маніфест {m.ManifestNumber}")
            : _policy.Ensure(LisEntities.Manifest, ManifestActions.Dispatch, m.Status, $"Маніфест {m.ManifestNumber}");
        m.Status = rule.ToStatus!;
        m.DispatchedAt = DateTime.UtcNow;
        m.DispatchedById = _current.EmployeeId;
        foreach (var item in m.Items)
        {
            var sample = _db.Samples.Local.FirstOrDefault(s => s.Id == item.SampleId) ?? _db.Samples.Include(s => s.Order).ThenInclude(o => o!.Samples).First(s => s.Id == item.SampleId);
            if (sample.Status == SampleStatuses.Collected) sample.Status = SampleStatuses.InTransit;
            if (sample.Order != null) _state.RecomputeFromSamples(sample.Order);
        }
    }

    public async Task<object> DispatchAsync(string id)
    {
        var m = await LoadAsync(id);
        Dispatch(m);
        _audit.Log("DISPATCH", "lab_sample_logistics", m.Id, null, new { m.Status, m.DispatchedAt });
        await _db.SaveChangesAsync();
        return await GetAsync(id);
    }

    public async Task<object> UpdateAsync(string id, ManifestRequest req)
    {
        var m = await LoadAsync(id);
        _policy.Ensure(LisEntities.Manifest, ManifestActions.Edit, m.Status, $"Маніфест {m.ManifestNumber}");
        var before = new { m.CourierName, m.CourierPhone, m.TemperatureDispatch, m.Notes, items = m.Items.Select(i => i.Barcode).ToList() };
        if (req.CourierName != null) m.CourierName = req.CourierName;
        if (req.CourierPhone != null) m.CourierPhone = req.CourierPhone;
        if (req.TemperatureDispatch.HasValue) m.TemperatureDispatch = req.TemperatureDispatch;
        if (req.Notes != null) m.Notes = req.Notes;
        if (!string.IsNullOrWhiteSpace(req.OriginDepartmentId)) m.OriginDepartmentId = req.OriginDepartmentId;
        if (!string.IsNullOrWhiteSpace(req.DestinationDepartmentId)) m.DestinationDepartmentId = req.DestinationDepartmentId;
        if (req.Barcodes.Count > 0)
        {
            // Синхронізація складу: прибрати відсутні, додати нові
            foreach (var item in m.Items.Where(i => !req.Barcodes.Contains(i.Barcode)).ToList()) await RemoveItemInternalAsync(m, item);
            await AddItemsAsync(m, req.Barcodes.Where(b => m.Items.All(i => i.Barcode != b)));
            if (m.Status == LisStateMachine.ManifestDispatched)
                foreach (var item in m.Items)
                {
                    var sample = await _db.Samples.Include(s => s.Order).ThenInclude(o => o!.Samples).FirstAsync(s => s.Id == item.SampleId);
                    if (sample.Status == SampleStatuses.Collected) { sample.Status = SampleStatuses.InTransit; _state.RecomputeFromSamples(sample.Order!); }
                }
        }
        _audit.Log("UPDATE", "lab_sample_logistics", m.Id, before, req);
        await _db.SaveChangesAsync();
        return await GetAsync(id);
    }

    private async Task RemoveItemInternalAsync(LabSampleLogistics m, LabSampleLogisticsItem item)
    {
        var sample = await _db.Samples.Include(s => s.Order).ThenInclude(o => o!.Samples).FirstOrDefaultAsync(s => s.Id == item.SampleId);
        if (sample != null && sample.Status == SampleStatuses.InTransit) { sample.Status = SampleStatuses.Collected; if (sample.Order!.Status == OrderStatuses.InTransit) sample.Order.Status = OrderStatuses.Collected; }
        m.Items.Remove(item);
        _db.LogisticsItems.Remove(item);
    }

    public async Task<object> RemoveItemAsync(string id, string itemId)
    {
        var m = await LoadAsync(id);
        _policy.Ensure(LisEntities.Manifest, ManifestActions.Edit, m.Status, $"Маніфест {m.ManifestNumber}");
        var item = m.Items.FirstOrDefault(i => i.Id == itemId) ?? throw NotFoundException.For("Позиція маніфесту", itemId);
        await RemoveItemInternalAsync(m, item);
        _audit.Log("REMOVE_ITEM", "lab_sample_logistics", m.Id, new { item.Barcode }, null);
        await _db.SaveChangesAsync();
        return await GetAsync(id);
    }

    public async Task<object> ReceiveAsync(string id, ManifestReceiveRequest req)
    {
        var m = await LoadAsync(id);
        var received = req.ReceivedBarcodes.Count == 0 ? m.Items.Select(i => i.Barcode).ToList() : req.ReceivedBarcodes;
        var regime = (await RegimesAsync(new List<string> { m.Id }))[m.Id];
        await ReceiveCoreAsync(m, req.TemperatureReceipt, received, new List<string>(), req.Notes, regime, false);
        await _db.SaveChangesAsync();
        return await GetAsync(id);
    }

    private async Task ReceiveCoreAsync(LabSampleLogistics m, double? temperatureReceipt, IReadOnlyCollection<string> received, IReadOnlyCollection<string> damaged,
        string? notes, (double Min, double Max)? corridor, bool system)
    {
        var rule = system
            ? LisStateMachine.EnsureStatus(LisEntities.Manifest, ManifestActions.Receive, m.Status, $"Маніфест {m.ManifestNumber}")
            : _policy.Ensure(LisEntities.Manifest, ManifestActions.Receive, m.Status, $"Маніфест {m.ManifestNumber}");
        var settings = await _db.LabSettingsAsync();
        var min = corridor?.Min ?? settings?.ColdChainMinC ?? 2.0; var max = corridor?.Max ?? settings?.ColdChainMaxC ?? 8.0;
        var now = DateTime.UtcNow;
        m.Status = rule.ToStatus!;
        m.ReceivedAt = now; m.ReceivedById = _current.EmployeeId; m.TemperatureReceipt = temperatureReceipt;
        m.IsColdChainViolated = (temperatureReceipt.HasValue && (temperatureReceipt < min || temperatureReceipt > max))
                                || (m.TemperatureDispatch.HasValue && (m.TemperatureDispatch < min || m.TemperatureDispatch > max));
        if (!string.IsNullOrWhiteSpace(notes)) m.Notes = string.IsNullOrWhiteSpace(m.Notes) ? notes : m.Notes + "\n" + notes;
        if (m.IsColdChainViolated) m.Notes = (m.Notes ?? "") + $"\n[!] Порушення холодового ланцюга: відправка {m.TemperatureDispatch}°C, прийом {temperatureReceipt}°C (норма {min}..{max}°C)";

        var missing = new List<string>();
        foreach (var item in m.Items)
        {
            var sample = await _db.Samples.Include(s => s.Order).ThenInclude(o => o!.Samples).FirstAsync(s => s.Id == item.SampleId);
            if (damaged.Contains(item.Barcode))
            {
                item.Status = "DAMAGED";
                if (sample.Status is SampleStatuses.InTransit or SampleStatuses.Collected)
                {
                    await _db.Entry(sample.Order!).Collection(o => o.Tests).LoadAsync();
                    sample.Status = SampleStatuses.Rejected; sample.RejectReason = "Пошкоджено під час транспортування";
                    foreach (var t in sample.Order!.Tests.Where(t => t.SampleId == sample.Id && !OrderTestStatuses.Final.Contains(t.Status)))
                    { t.Status = OrderTestStatuses.Rejected; t.RejectReason = "Пробірку відбраковано: " + sample.RejectReason; }
                    _state.RecomputeFromSamples(sample.Order);
                }
            }
            else if (received.Contains(item.Barcode))
            {
                item.Status = "RECEIVED";
                if (sample.Status is SampleStatuses.InTransit or SampleStatuses.Collected) { sample.Status = SampleStatuses.Received; sample.ReceivedAt = now; sample.ReceivedById = _current.EmployeeId; }
                // FR-LOG-002: температура прийому — у кожну пробірку; порушення холодового ланцюга не блокує прийом, але позначає пробірку
                if (temperatureReceipt.HasValue) sample.ReceiptTemperatureC = temperatureReceipt;
                if (m.IsColdChainViolated) SampleColdChain.Mark(sample, temperatureReceipt, SampleColdChain.ManifestNote(m, min, max));
                _state.RecomputeFromSamples(sample.Order!);
                await _db.Entry(sample.Order!).Collection(o => o.Tests).LoadAsync();
                await _journal.RegisterSampleAsync(sample, sample.Order!);
            }
            else { item.Status = "MISSING"; missing.Add(item.Barcode); }
        }
        _audit.Log("RECEIVE", "lab_sample_logistics", m.Id, null, new { m.Status, m.TemperatureReceipt, m.IsColdChainViolated, missing });
    }

    public async Task<object> RejectAsync(string id, string reason)
    {
        var m = await LoadAsync(id);
        var rule = _policy.Ensure(LisEntities.Manifest, ManifestActions.Reject, m.Status, $"Маніфест {m.ManifestNumber}");
        m.Status = rule.ToStatus!;
        m.Notes = (m.Notes ?? "") + "\nВідхилено: " + reason;
        foreach (var item in m.Items)
        {
            var sample = await _db.Samples.Include(s => s.Order).ThenInclude(o => o!.Samples).Include(s => s.Order).ThenInclude(o => o!.Tests).FirstAsync(s => s.Id == item.SampleId);
            sample.Status = SampleStatuses.Rejected; sample.RejectReason = "Маніфест відхилено: " + reason;
            foreach (var t in sample.Order!.Tests.Where(t => t.SampleId == sample.Id && !OrderTestStatuses.Final.Contains(t.Status))) { t.Status = OrderTestStatuses.Rejected; t.RejectReason = sample.RejectReason; }
            _state.RecomputeFromSamples(sample.Order);
        }
        _audit.Log("REJECT", "lab_sample_logistics", m.Id, null, new { reason });
        await _db.SaveChangesAsync();
        return await GetAsync(id);
    }

    public async Task DeleteAsync(string id)
    {
        var m = await LoadAsync(id);
        _policy.Ensure(LisEntities.Manifest, ManifestActions.Delete, m.Status, $"Маніфест {m.ManifestNumber}");
        foreach (var item in m.Items.ToList()) await RemoveItemInternalAsync(m, item);
        _db.Logistics.Remove(m);
        _audit.Log("DELETE", "lab_sample_logistics", id, new { m.ManifestNumber }, null);
        await _db.SaveChangesAsync();
    }
}
