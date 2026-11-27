// FR-GAP-050: політика зберігання зразків за підрозділом (термін, температура), автоматичний список «до утилізації» та акти утилізації.
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class RetentionPolicyRequest
{
    public string? SectionId { get; set; }
    public int? BiomaterialTypeId { get; set; }
    public int RetentionDays { get; set; }
    public string? StorageTemperature { get; set; }
    public string? Note { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class DisposalActRequest
{
    /// <summary>Комірки біобанку для списання; порожньо — усі комірки зі списку «до утилізації» на дату asOf.</summary>
    public List<string>? CellIds { get; set; }
    public DateTime? AsOf { get; set; }
    public string? SectionId { get; set; }
    public string? Method { get; set; }
    public string? Note { get; set; }
}

public sealed class RetentionService
{
    /// <summary>Термін зберігання, якщо жодна політика не підходить, діб (як було до політик).</summary>
    public const int DefaultRetentionDays = 180;
    private readonly LisDbContext _db;
    private readonly IRolePolicy _policy;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly INumeratorService _numerators;

    public RetentionService(LisDbContext db, IRolePolicy policy, IAuditService audit, ICurrentEmployee current, INumeratorService numerators)
    { _db = db; _policy = policy; _audit = audit; _current = current; _numerators = numerators; }

    // ------------------------------------------------------------------ політики
    private async Task<object> ViewAsync(LabSampleRetentionPolicy p)
    {
        var section = p.SectionId == null ? null : await _db.Sections.AsNoTracking().Where(s => s.Id == p.SectionId).Select(s => s.Name).FirstOrDefaultAsync();
        var bio = p.BiomaterialTypeId == null ? null : await _db.BiomaterialTypes.AsNoTracking().Where(b => b.Id == p.BiomaterialTypeId).Select(b => b.Name).FirstOrDefaultAsync();
        return new { p.Id, p.SectionId, sectionName = section ?? "Усі підрозділи", p.BiomaterialTypeId, biomaterialName = bio ?? "Будь-який біоматеріал", p.RetentionDays, p.StorageTemperature, p.Note, p.IsActive };
    }

    public async Task<List<object>> PoliciesAsync()
    {
        var list = await _db.RetentionPolicies.AsNoTracking().Where(p => p.RecordState != RecordStates.Deleted).OrderBy(p => p.SectionId).ThenBy(p => p.BiomaterialTypeId).ToListAsync();
        var result = new List<object>();
        foreach (var p in list) result.Add(await ViewAsync(p));
        return result;
    }

    public async Task<object> SavePolicyAsync(string? id, RetentionPolicyRequest req)
    {
        if (req.RetentionDays is < 1 or > 3650) throw ValidationException.Field("retentionDays", "Термін зберігання: від 1 до 3650 діб");
        var sectionId = string.IsNullOrWhiteSpace(req.SectionId) ? null : req.SectionId.Trim();
        if (sectionId != null && !await _db.Sections.AnyAsync(s => s.Id == sectionId)) throw ValidationException.Field("sectionId", "Підрозділ не знайдено");
        if (req.BiomaterialTypeId != null && !await _db.BiomaterialTypes.AnyAsync(b => b.Id == req.BiomaterialTypeId)) throw ValidationException.Field("biomaterialTypeId", "Біоматеріал не знайдено");
        if (await _db.RetentionPolicies.AnyAsync(p => p.SectionId == sectionId && p.BiomaterialTypeId == req.BiomaterialTypeId && p.Id != id && p.RecordState != RecordStates.Deleted))
            throw new ConflictException("Політика для цього підрозділу й біоматеріалу вже є — змініть наявну");
        LabSampleRetentionPolicy p;
        if (id == null) { p = new LabSampleRetentionPolicy(); _db.RetentionPolicies.Add(p); }
        else p = await _db.RetentionPolicies.FirstOrDefaultAsync(x => x.Id == id && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Політика зберігання", id);
        p.SectionId = sectionId; p.BiomaterialTypeId = req.BiomaterialTypeId; p.RetentionDays = req.RetentionDays;
        p.StorageTemperature = string.IsNullOrWhiteSpace(req.StorageTemperature) ? null : req.StorageTemperature.Trim(); p.Note = req.Note; p.IsActive = req.IsActive;
        _audit.Log(id == null ? "CREATE" : "UPDATE", "lab_sample_retention_policy", p.Id, null, new { p.SectionId, p.BiomaterialTypeId, p.RetentionDays, p.StorageTemperature });
        await _db.SaveChangesAsync();
        return await ViewAsync(p);
    }

    public async Task DeletePolicyAsync(string id)
    {
        var p = await _db.RetentionPolicies.FirstOrDefaultAsync(x => x.Id == id && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Політика зберігання", id);
        p.RecordState = RecordStates.Deleted; p.IsActive = false; p.ModifiedOn = DateTime.UtcNow;
        _audit.Log("DELETE", "lab_sample_retention_policy", id, null, null);
        await _db.SaveChangesAsync();
    }

    /// <summary>Політика для зразка: підрозділ+біоматеріал → підрозділ → біоматеріал → загальна; інакше null (діє типові 180 діб).</summary>
    public async Task<LabSampleRetentionPolicy?> ResolveAsync(string? sectionId, int biomaterialTypeId)
    {
        var all = await _db.RetentionPolicies.AsNoTracking().Where(p => p.IsActive && p.RecordState != RecordStates.Deleted).ToListAsync();
        return all.FirstOrDefault(p => p.SectionId == sectionId && p.BiomaterialTypeId == biomaterialTypeId && sectionId != null)
            ?? all.FirstOrDefault(p => p.SectionId == sectionId && p.BiomaterialTypeId == null && sectionId != null)
            ?? all.FirstOrDefault(p => p.SectionId == null && p.BiomaterialTypeId == biomaterialTypeId)
            ?? all.FirstOrDefault(p => p.SectionId == null && p.BiomaterialTypeId == null);
    }

    /// <summary>Термін зберігання зразка, розміщеного в біобанку в момент at.</summary>
    public async Task<(DateTime ExpiryAt, LabSampleRetentionPolicy? Policy)> ExpiryForAsync(LabOrderSample sample, DateTime at)
    {
        var policy = await ResolveAsync(sample.LabSectionId, sample.BiomaterialTypeId);
        return (at.AddDays(policy?.RetentionDays ?? DefaultRetentionDays), policy);
    }

    // ------------------------------------------------------------------ список «до утилізації»
    /// <summary>Комірки біобанку, строк зберігання яких минув на дату asOf (кінець доби), з політикою, що його визначила.</summary>
    public async Task<object> DisposalDueAsync(DateTime? asOf, string? sectionId)
    {
        var until = (asOf ?? DateTime.UtcNow).Date.AddDays(1);
        var q = _db.Cells.AsNoTracking().Include(c => c.Rack).Include(c => c.Sample).ThenInclude(s => s!.Order)
            .Where(c => !c.IsDisposed && c.SampleId != null && c.ExpiryAt != null && c.ExpiryAt < until);
        if (!string.IsNullOrWhiteSpace(sectionId)) q = q.Where(c => c.Sample!.LabSectionId == sectionId);
        var cells = await q.OrderBy(c => c.ExpiryAt).ToListAsync();
        var sections = await _db.Sections.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name);
        var items = new List<object>();
        foreach (var c in cells)
        {
            var pol = c.Sample == null ? null : await ResolveAsync(c.Sample.LabSectionId, c.Sample.BiomaterialTypeId);
            items.Add(new
            {
                cellId = c.Id, rackCode = c.Rack?.Code, coordinate = c.Coordinate, barcode = c.Barcode, orderNumber = c.Sample?.Order?.OrderNumber, c.StoredAt, expiryAt = c.ExpiryAt,
                sectionId = c.Sample?.LabSectionId, sectionName = c.Sample?.LabSectionId != null && sections.TryGetValue(c.Sample.LabSectionId, out var n) ? n : null,
                retentionDays = pol?.RetentionDays ?? DefaultRetentionDays, storageTemperature = pol?.StorageTemperature, overdueDays = Math.Max(0, (int)(until.AddDays(-1) - c.ExpiryAt!.Value.Date).TotalDays)
            });
        }
        return new { asOf = until.AddDays(-1), total = items.Count, items };
    }

    // ------------------------------------------------------------------ акти утилізації
    /// <summary>Складає акт утилізації: списує комірки (статус зразка DISPOSED), записує знімок рядків і видає номер АУ-ррмм-#####. 409, якщо комірки немає серед прострочених.</summary>
    public async Task<object> CreateActAsync(DisposalActRequest req)
    {
        var due = (dynamic)await DisposalDueAsync(req.AsOf, req.SectionId);
        var dueItems = ((IEnumerable<object>)due.items).Select(i => (dynamic)i).ToList();
        var wanted = req.CellIds is { Count: > 0 } ? req.CellIds.ToHashSet() : null;
        var chosen = wanted == null ? dueItems : dueItems.Where(i => wanted.Contains((string)i.cellId)).ToList();
        if (wanted != null && chosen.Count != wanted.Count) throw new ConflictException("Деякі комірки не мають простроченого строку зберігання або вже списані — оновіть список «до утилізації»");
        if (chosen.Count == 0) throw new ConflictException("Немає зразків із простроченим строком зберігання");

        var now = DateTime.UtcNow;
        var number = $"АУ-{now:yyMM}-{await _numerators.NextCounterAsync("lab_disposal_act:" + now.ToString("yyMM", CultureInfo.InvariantCulture)):00000}";
        var ids = chosen.Select(i => (string)i.cellId).ToList();
        var cells = await _db.Cells.Include(c => c.Sample).Where(c => ids.Contains(c.Id)).ToListAsync();
        foreach (var cell in cells)
        {
            if (cell.Sample != null) _policy.Ensure(LisEntities.Sample, SampleActions.Dispose, cell.Sample.Status, $"Пробірка {cell.Barcode}");
            cell.IsDisposed = true; cell.DisposedAt = now; cell.DisposalReason = $"Строк зберігання минув (акт {number})";
            if (cell.Sample is { Status: SampleStatuses.Stored }) cell.Sample.Status = SampleStatuses.Disposed;
        }
        var act = new LabSampleDisposalAct
        {
            Number = number, ActDate = now, ComposedById = _current.EmployeeId, ItemsCount = chosen.Count, Method = req.Method, Note = req.Note,
            ItemsJson = JsonSerializer.Serialize(chosen.Select(i => new { i.barcode, i.rackCode, i.coordinate, i.orderNumber, i.sectionName, i.retentionDays, i.storageTemperature, i.StoredAt, i.expiryAt }).ToList(), new JsonSerializerOptions(JsonSerializerDefaults.Web))
        };
        _db.DisposalActs.Add(act);
        _audit.Log("DISPOSAL_ACT", "lab_sample_disposal_act", act.Id, null, new { number, count = chosen.Count });
        await _db.SaveChangesAsync();
        return ActView(act);
    }

    private static object ActView(LabSampleDisposalAct a) => new { a.Id, a.Number, a.ActDate, a.ComposedById, a.ItemsCount, a.Method, a.Note, items = JsonSerializer.Deserialize<JsonElement>(a.ItemsJson) };

    public async Task<List<object>> ActsAsync() =>
        (await _db.DisposalActs.AsNoTracking().Where(a => a.RecordState != RecordStates.Deleted).OrderByDescending(a => a.ActDate).ToListAsync()).Select(a => (object)new { a.Id, a.Number, a.ActDate, a.ItemsCount, a.Method }).ToList();

    public async Task<object> ActAsync(string id) => ActView(await _db.DisposalActs.AsNoTracking().FirstOrDefaultAsync(a => (a.Id == id || a.Number == id) && a.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Акт утилізації", id));

    /// <summary>Друкована форма акта утилізації (HTML).</summary>
    public async Task<string> ActHtmlAsync(string id)
    {
        var a = await _db.DisposalActs.AsNoTracking().FirstOrDefaultAsync(x => (x.Id == id || x.Number == id) && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Акт утилізації", id);
        var composer = a.ComposedById == null ? null : await _db.Employees.AsNoTracking().Where(e => e.Id == a.ComposedById).Select(e => e.Caption).FirstOrDefaultAsync();
        string H(object? s) => WebUtility.HtmlEncode(Convert.ToString(s, CultureInfo.InvariantCulture) ?? "");
        var sb = new StringBuilder();
        sb.Append($"<!doctype html><html lang=\"uk\"><head><meta charset=\"utf-8\"><title>Акт утилізації {H(a.Number)}</title><style>body{{font:13px Arial,sans-serif;margin:24px}}table{{border-collapse:collapse;width:100%}}td,th{{border:1px solid #444;padding:4px 8px}}th{{background:#eee}}</style></head><body>");
        sb.Append($"<h2>Акт утилізації біоматеріалу № {H(a.Number)}</h2><p>Дата: <b>{a.ActDate.ToLocalTime():dd.MM.yyyy HH:mm}</b>; склав: {H(composer ?? a.ComposedById)}; спосіб: {H(a.Method ?? "—")}</p>");
        sb.Append("<table><tr><th>№</th><th>Штрихкод</th><th>Направлення</th><th>Підрозділ</th><th>Комірка</th><th>Строк зберігання</th><th>Температура</th></tr>");
        var n = 0;
        foreach (var it in JsonSerializer.Deserialize<JsonElement>(a.ItemsJson).EnumerateArray())
        {
            string G(string k) => it.TryGetProperty(k, out var v) && v.ValueKind != JsonValueKind.Null ? v.ToString() : "";
            sb.Append($"<tr><td>{++n}</td><td>{H(G("barcode"))}</td><td>{H(G("orderNumber"))}</td><td>{H(G("sectionName"))}</td><td>{H(G("rackCode"))} {H(G("coordinate"))}</td><td>{H(G("retentionDays"))} діб, до {H(G("expiryAt").Split('T')[0])}</td><td>{H(G("storageTemperature"))}</td></tr>");
        }
        sb.Append($"</table><p>Усього пробірок: <b>{a.ItemsCount}</b>. {H(a.Note)}</p><p style=\"margin-top:40px\">Комісія: ______________________ &nbsp; ______________________</p></body></html>");
        return sb.ToString();
    }
}
