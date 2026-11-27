// Робочі штативи (FR-TND-025): штативи відділення й аналізатора з розміром і нумерацією позицій. Під час сортування проба отримує штатив і
// позицію: автоматично наступна вільна або вручну вибрана. Карта штатива друкується (HTML), пошук проби за позицією, звільнення після завершення.
using System.Net;
using System.Text;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class WorkRackRequest
{
    public string? Code { get; set; }
    public string? Name { get; set; }
    /// <summary>DEPARTMENT | ANALYZER.</summary>
    public string? Kind { get; set; }
    public string? DepartmentId { get; set; }
    public string? AnalyzerId { get; set; }
    public int? PositionsCount { get; set; }
    public bool? IsActive { get; set; }
}

public sealed class WorkRackPlaceRequest
{
    /// <summary>Штрихкод або ID проби.</summary>
    public string Barcode { get; set; } = "";
    /// <summary>Ручна позиція; порожньо — наступна вільна.</summary>
    public int? Position { get; set; }
}

public sealed class WorkRackService
{
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    public WorkRackService(LisDbContext db, IAuditService audit, ICurrentEmployee current) { _db = db; _audit = audit; _current = current; }

    public async Task<List<object>> ListAsync(bool includeInactive)
    {
        var racks = await _db.WorkRacks.AsNoTracking().Where(r => r.RecordState != RecordStates.Deleted && (includeInactive || r.IsActive)).OrderBy(r => r.Code).ToListAsync();
        var used = await _db.WorkRackPositions.AsNoTracking().Where(p => p.ReleasedAt == null).GroupBy(p => p.RackId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
        return racks.Select(r => (object)Map(r, used.GetValueOrDefault(r.Id))).ToList();
    }

    public async Task<object> SaveAsync(string? id, WorkRackRequest req)
    {
        LabWorkRack r;
        if (id == null)
        {
            if (string.IsNullOrWhiteSpace(req.Code) || string.IsNullOrWhiteSpace(req.Name)) throw ValidationException.Field("code", "Код і назва штатива обов'язкові");
            var code = req.Code.Trim().ToUpperInvariant();
            if (await _db.WorkRacks.AnyAsync(x => x.Code == code && x.RecordState != RecordStates.Deleted)) throw new ConflictException($"Штатив {code} уже існує");
            r = new LabWorkRack { Code = code, TenantId = _db.CurrentTenantId };
            _db.WorkRacks.Add(r);
        }
        else r = await _db.WorkRacks.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Штатив", id);
        if (req.Name != null) { if (string.IsNullOrWhiteSpace(req.Name)) throw ValidationException.Field("name", "Назва не може бути порожньою"); r.Name = req.Name.Trim(); }
        if (req.Kind != null)
        {
            var kind = req.Kind.Trim().ToUpperInvariant();
            if (kind is not ("DEPARTMENT" or "ANALYZER")) throw ValidationException.Field("kind", "Тип штатива: DEPARTMENT або ANALYZER");
            r.Kind = kind;
        }
        if (req.DepartmentId != null) r.DepartmentId = string.IsNullOrWhiteSpace(req.DepartmentId) ? null : req.DepartmentId.Trim();
        if (req.AnalyzerId != null) r.AnalyzerId = string.IsNullOrWhiteSpace(req.AnalyzerId) ? null : req.AnalyzerId.Trim();
        if (r.Kind == "ANALYZER" && string.IsNullOrEmpty(r.AnalyzerId)) throw ValidationException.Field("analyzerId", "Для штатива аналізатора вкажіть аналізатор");
        if (req.PositionsCount.HasValue)
        {
            if (req.PositionsCount.Value is < 1 or > 500) throw ValidationException.Field("positionsCount", "Розмір штатива: 1–500 позицій");
            if (id != null && await _db.WorkRackPositions.AnyAsync(p => p.RackId == r.Id && p.ReleasedAt == null && p.Position > req.PositionsCount.Value))
                throw new ConflictException("У штативі є проби в позиціях за межами нового розміру");
            r.PositionsCount = req.PositionsCount.Value;
        }
        if (req.IsActive.HasValue) r.IsActive = req.IsActive.Value;
        _audit.Log(id == null ? "CREATE" : "UPDATE", "lab_work_rack", r.Id, null, new { r.Code, r.Name, r.Kind, r.PositionsCount, r.IsActive });
        await _db.SaveChangesAsync();
        return Map(r, await _db.WorkRackPositions.CountAsync(p => p.RackId == r.Id && p.ReleasedAt == null));
    }

    /// <summary>Проба на штатив: ручна позиція або наступна вільна. Проба може бути лише в одному штативі одночасно.</summary>
    public async Task<object> PlaceAsync(string rackId, WorkRackPlaceRequest req)
    {
        var rack = await _db.WorkRacks.FirstOrDefaultAsync(r => r.Id == rackId && r.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Штатив", rackId);
        if (!rack.IsActive) throw new ConflictException("Штатив неактивний");
        var code = (req.Barcode ?? "").Trim();
        if (code.Length == 0) throw ValidationException.Field("barcode", "Вкажіть штрихкод проби");
        var sample = await _db.Samples.FirstOrDefaultAsync(s => s.Barcode == code || s.Id == code) ?? throw NotFoundException.For("Проба", code);
        var already = await _db.WorkRackPositions.AsNoTracking().Include(p => p.Rack).FirstOrDefaultAsync(p => p.SampleId == sample.Id && p.ReleasedAt == null);
        if (already != null) throw new ConflictException($"Проба {sample.Barcode} уже у штативі {already.Rack?.Code}, позиція {already.Position}") { Code = "SAMPLE_ALREADY_IN_RACK" };
        var taken = (await _db.WorkRackPositions.AsNoTracking().Where(p => p.RackId == rack.Id && p.ReleasedAt == null).Select(p => p.Position).ToListAsync()).ToHashSet();
        int position;
        if (req.Position.HasValue)
        {
            position = req.Position.Value;
            if (position < 1 || position > rack.PositionsCount) throw ValidationException.Field("position", $"Позиція 1–{rack.PositionsCount}");
            if (taken.Contains(position)) throw new ConflictException($"Позиція {position} штатива {rack.Code} зайнята") { Code = "RACK_POSITION_TAKEN" };
        }
        else
        {
            position = Enumerable.Range(1, rack.PositionsCount).FirstOrDefault(p => !taken.Contains(p));
            if (position == 0) throw new ConflictException($"Штатив {rack.Code} заповнений ({rack.PositionsCount} позицій)") { Code = "RACK_FULL" };
        }
        var row = new LabWorkRackPosition { RackId = rack.Id, Position = position, SampleId = sample.Id, Barcode = sample.Barcode, PlacedById = _current.EmployeeId, TenantId = _db.CurrentTenantId };
        _db.WorkRackPositions.Add(row);
        rack.Status = "IN_USE";
        _audit.Log("RACK_PLACE", "lab_work_rack", rack.Id, null, new { sample.Barcode, position });
        await _db.SaveChangesAsync();
        return new { rackId = rack.Id, rackCode = rack.Code, position, barcode = sample.Barcode, sampleId = sample.Id, free = rack.PositionsCount - taken.Count - 1 };
    }

    /// <summary>Пошук проби за штативом і позицією (або за штрихкодом — де вона лежить).</summary>
    public async Task<object> LookupAsync(string? rackId, int? position, string? barcode)
    {
        var q = _db.WorkRackPositions.AsNoTracking().Include(p => p.Rack).Where(p => p.ReleasedAt == null);
        if (!string.IsNullOrWhiteSpace(barcode)) q = q.Where(p => p.Barcode == barcode.Trim());
        else if (!string.IsNullOrWhiteSpace(rackId) && position.HasValue) q = q.Where(p => p.RackId == rackId && p.Position == position.Value);
        else throw ValidationException.Field("barcode", "Вкажіть штрихкод або штатив і позицію");
        var p = await q.FirstOrDefaultAsync() ?? throw new NotFoundException("Проби в штативі не знайдено");
        return new { p.RackId, rackCode = p.Rack?.Code, rackName = p.Rack?.Name, p.Position, p.SampleId, p.Barcode, p.PlacedAt };
    }

    public async Task<object> ReleaseAsync(string rackId, string? barcode, int? position)
    {
        var rack = await _db.WorkRacks.FirstOrDefaultAsync(r => r.Id == rackId) ?? throw NotFoundException.For("Штатив", rackId);
        var q = _db.WorkRackPositions.Where(p => p.RackId == rack.Id && p.ReleasedAt == null);
        if (!string.IsNullOrWhiteSpace(barcode)) q = q.Where(p => p.Barcode == barcode.Trim());
        else if (position.HasValue) q = q.Where(p => p.Position == position.Value);
        var rows = await q.ToListAsync(); // без фільтра — звільняється весь штатив
        var now = DateTime.UtcNow;
        foreach (var p in rows) p.ReleasedAt = now;
        if (!await _db.WorkRackPositions.AnyAsync(p => p.RackId == rack.Id && p.ReleasedAt == null && !rows.Contains(p))) rack.Status = "FREE";
        _audit.Log("RACK_RELEASE", "lab_work_rack", rack.Id, null, new { released = rows.Select(p => new { p.Position, p.Barcode }) });
        await _db.SaveChangesAsync();
        return new { rackId = rack.Id, released = rows.Count, status = rack.Status };
    }

    public async Task<object> GetAsync(string id)
    {
        var rack = await _db.WorkRacks.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id && r.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Штатив", id);
        var pos = await ActivePositionsAsync(rack.Id);
        return new { rack = Map(rack, pos.Count), positions = pos.Select(p => new { p.Position, p.SampleId, p.Barcode, p.PlacedAt }) };
    }

    private Task<List<LabWorkRackPosition>> ActivePositionsAsync(string rackId) =>
        _db.WorkRackPositions.AsNoTracking().Where(p => p.RackId == rackId && p.ReleasedAt == null).OrderBy(p => p.Position).ToListAsync();

    /// <summary>Карта штатива для друку: сітка позицій із штрихкодами проб.</summary>
    public async Task<string> MapHtmlAsync(string id)
    {
        var rack = await _db.WorkRacks.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id && r.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Штатив", id);
        var pos = (await ActivePositionsAsync(rack.Id)).ToDictionary(p => p.Position);
        string H(string? s) => WebUtility.HtmlEncode(s ?? "");
        var sb = new StringBuilder();
        sb.Append("<!doctype html><html lang=\"uk\"><meta charset=\"utf-8\"><title>Карта штатива ").Append(H(rack.Code)).Append("</title>")
          .Append("<style>body{font:13px Arial;margin:16px}table{border-collapse:collapse;width:100%}td,th{border:1px solid #444;padding:4px 6px}.n{width:48px;text-align:center;font-weight:bold}.free{color:#999}</style>")
          .Append("<h2>Карта штатива ").Append(H(rack.Code)).Append(" — ").Append(H(rack.Name)).Append("</h2>")
          .Append("<p>Тип: ").Append(rack.Kind == "ANALYZER" ? "аналізатор" : "відділення").Append("; позицій: ").Append(rack.PositionsCount).Append("; зайнято: ").Append(pos.Count)
          .Append("; сформовано: ").Append(DateTime.UtcNow.ToString("dd.MM.yyyy HH:mm")).Append(" UTC</p><table><tr><th>Позиція</th><th>Штрихкод проби</th><th>Розміщено</th></tr>");
        for (var i = 1; i <= rack.PositionsCount; i++)
        {
            pos.TryGetValue(i, out var p);
            sb.Append("<tr><td class=\"n\">").Append(i).Append("</td><td").Append(p == null ? " class=\"free\">вільно" : ">" + H(p.Barcode)).Append("</td><td>")
              .Append(p == null ? "" : p.PlacedAt.ToString("dd.MM HH:mm")).Append("</td></tr>");
        }
        sb.Append("</table></html>");
        return sb.ToString();
    }

    private static object Map(LabWorkRack r, int used) => new
    {
        r.Id, r.Code, r.Name, r.Kind, r.DepartmentId, r.AnalyzerId, r.PositionsCount, r.Status, r.IsActive, used, free = r.PositionsCount - used
    };
}
