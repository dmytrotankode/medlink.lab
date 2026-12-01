// Довідник пунктів забору (FR-PRE-001): пункт = підрозділ (tn_division) виду COLLECTION_POINT + профіль ЛІС (lab_collection_point_profile):
// адреса, графік, відповідальна медсестра, кур'єрський маршрут, типовий набір тари. Пункт обирається при реєстрації (departmentId замовлення)
// і фіксується в пробі (lab_order_sample.collection_point_id).
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class TubeSetItem
{
    public int TubeTypeId { get; set; }
    public int Quantity { get; set; }
}

public class CollectionPointProfileRequest
{
    public string? Address { get; set; }
    public string? WorkSchedule { get; set; }
    public string? ResponsibleNurseId { get; set; }
    public string? CourierRouteId { get; set; }
    public List<TubeSetItem>? DefaultTubeSet { get; set; }
    public string? Notes { get; set; }
}

public sealed class CollectionPointCreateRequest : CollectionPointProfileRequest
{
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? Phone { get; set; }
}

public sealed class CollectionPointService
{
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly OrgDictionaryService _org;

    public CollectionPointService(LisDbContext db, IAuditService audit, OrgDictionaryService org)
    {
        _db = db; _audit = audit; _org = org;
    }

    /// <summary>Новий пункт забору: підрозділ MedLink виду COLLECTION_POINT (код, назва, адреса) і профіль ЛІС (графік, медсестра, маршрут, набір тари).</summary>
    public async Task<object> CreateAsync(CollectionPointCreateRequest req)
    {
        var body = JsonSerializer.SerializeToElement(new
        {
            code = Clean(req.Code)?.ToUpperInvariant(), name = Clean(req.Name), address = Clean(req.Address), phone = Clean(req.Phone),
            departmentType = DivisionTypes.CollectionPoint, isActive = true
        }, JsonDefaults.Options);
        var created = await _org.SaveDepartmentAsync(null, body);
        return await SaveAsync(created.Id, req);
    }

    /// <summary>Вимкнення/відновлення пункту. Пункт із відкритими передачами вимкнути не можна.</summary>
    public async Task<object> SetActiveAsync(string divisionId, bool active)
    {
        var d = await _db.Divisions.FirstOrDefaultAsync(x => (x.Id == divisionId || x.Code == divisionId) && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Пункт забору", divisionId);
        if (d.Type != DivisionTypes.CollectionPoint) throw new ConflictException($"Підрозділ «{d.Name}» не є пунктом забору (вид: {d.Type})") { Code = "NOT_COLLECTION_POINT" };
        if (!active && d.IsActive)
        {
            var open = await _db.Logistics.AsNoTracking().CountAsync(m => m.OriginDepartmentId == d.Id && m.RecordState != RecordStates.Deleted
                && (m.Status == LisStateMachine.ManifestCreated || m.Status == LisStateMachine.ManifestDispatched));
            if (open > 0) throw new ConflictException($"У пункті «{d.Name}» є відкриті передачі ({open}) — спершу завершіть їх") { Code = "POINT_HAS_OPEN_MANIFESTS" };
        }
        if (d.IsActive != active)
        {
            d.IsActive = active;
            _audit.Log(active ? "ACTIVATE" : "DEACTIVATE", "tn_division", d.Id, new { isActive = !active }, new { isActive = active, d.Code });
            await _db.SaveChangesAsync();
        }
        return await GetAsync(d.Id);
    }

    public async Task<List<object>> ListAsync(bool includeInactive)
    {
        var points = await _db.Divisions.AsNoTracking().Where(d => d.Type == DivisionTypes.CollectionPoint && (includeInactive || d.IsActive)).OrderBy(d => d.Name).ToListAsync();
        var ids = points.Select(p => p.Id).ToList();
        var profiles = await _db.CollectionPointProfiles.AsNoTracking().Include(p => p.CourierRoute).Where(p => ids.Contains(p.DivisionId)).ToDictionaryAsync(p => p.DivisionId);
        var ctx = await ContextAsync();
        return points.Select(d => Dto(d, profiles.GetValueOrDefault(d.Id), ctx)).ToList();
    }

    public async Task<object> GetAsync(string divisionId)
    {
        var d = await PointAsync(divisionId);
        var p = await _db.CollectionPointProfiles.AsNoTracking().Include(x => x.CourierRoute).FirstOrDefaultAsync(x => x.DivisionId == d.Id);
        return Dto(d, p, await ContextAsync());
    }

    public async Task<object> SaveAsync(string divisionId, CollectionPointProfileRequest req)
    {
        var d = await PointAsync(divisionId);
        var nurse = Clean(req.ResponsibleNurseId);
        if (nurse != null && !await _db.Employees.AsNoTracking().AnyAsync(e => e.Id == nurse)) throw ValidationException.Field("responsibleNurseId", "Співробітника не знайдено");
        var route = Clean(req.CourierRouteId);
        if (route != null && !await _db.CourierRoutes.AsNoTracking().AnyAsync(r => r.Id == route && r.RecordState != RecordStates.Deleted)) throw ValidationException.Field("courierRouteId", "Маршрут кур'єра не знайдено");
        var set = (req.DefaultTubeSet ?? new()).Where(i => i.TubeTypeId > 0).ToList();
        if (set.Any(i => i.Quantity is < 1 or > 10000)) throw ValidationException.Field("defaultTubeSet", "Кількість тари: 1…10000");
        if (set.GroupBy(i => i.TubeTypeId).Any(g => g.Count() > 1)) throw ValidationException.Field("defaultTubeSet", "Тип тари в наборі повторюється");
        var tubeIds = set.Select(i => i.TubeTypeId).ToList();
        var known = await _db.TubeTypes.AsNoTracking().Where(t => tubeIds.Contains(t.Id)).Select(t => t.Id).ToListAsync();
        if (tubeIds.Except(known).FirstOrDefault() is var unknown && unknown > 0) throw ValidationException.Field("defaultTubeSet", $"Тип тари {unknown} не знайдено");

        var p = await _db.CollectionPointProfiles.FirstOrDefaultAsync(x => x.DivisionId == d.Id);
        var before = p == null ? null : new { p.Address, p.WorkSchedule, p.ResponsibleNurseId, p.CourierRouteId, p.DefaultTubeSetJson, p.Notes };
        if (p == null) { p = new LabCollectionPointProfile { DivisionId = d.Id, TenantId = _db.CurrentTenantId }; _db.CollectionPointProfiles.Add(p); }
        p.Address = Clean(req.Address); p.WorkSchedule = Clean(req.WorkSchedule); p.ResponsibleNurseId = nurse; p.CourierRouteId = route; p.Notes = Clean(req.Notes);
        p.DefaultTubeSetJson = set.Count == 0 ? null : JsonSerializer.Serialize(set, JsonDefaults.Options);
        _audit.Log(before == null ? "CREATE" : "UPDATE", "lab_collection_point_profile", p.Id, before, new { d.Code, p.Address, p.WorkSchedule, p.ResponsibleNurseId, p.CourierRouteId, p.DefaultTubeSetJson, p.Notes });
        await _db.SaveChangesAsync();
        return await GetAsync(d.Id);
    }

    private async Task<TnDivision> PointAsync(string divisionId)
    {
        var d = await _db.Divisions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == divisionId || x.Code == divisionId) ?? throw NotFoundException.For("Пункт забору", divisionId);
        if (d.Type != DivisionTypes.CollectionPoint) throw new ConflictException($"Підрозділ «{d.Name}» не є пунктом забору (вид: {d.Type})") { Code = "NOT_COLLECTION_POINT" };
        return d;
    }

    private sealed record Ctx(Dictionary<string, string> Employees, Dictionary<int, (string Name, string Color)> Tubes);

    private async Task<Ctx> ContextAsync()
    {
        var nurseIds = await _db.CollectionPointProfiles.AsNoTracking().Where(p => p.ResponsibleNurseId != null).Select(p => p.ResponsibleNurseId!).Distinct().ToListAsync();
        var employees = await _db.Employees.AsNoTracking().Where(e => nurseIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Caption ?? e.Id);
        var tubes = await _db.TubeTypes.AsNoTracking().ToDictionaryAsync(t => t.Id, t => (t.Name, t.ColorCode));
        return new Ctx(employees, tubes);
    }

    private static object Dto(TnDivision d, LabCollectionPointProfile? p, Ctx ctx)
    {
        var set = string.IsNullOrEmpty(p?.DefaultTubeSetJson) ? new List<TubeSetItem>() : JsonSerializer.Deserialize<List<TubeSetItem>>(p.DefaultTubeSetJson, JsonDefaults.Options) ?? new();
        return new
        {
            divisionId = d.Id, d.Code, d.Name, d.IsActive, d.Phone, address = p?.Address ?? d.Address, p?.WorkSchedule,
            p?.ResponsibleNurseId, responsibleNurseName = p?.ResponsibleNurseId == null ? null : ctx.Employees.GetValueOrDefault(p.ResponsibleNurseId),
            p?.CourierRouteId, courierRouteName = p?.CourierRoute?.Name, courierRouteCode = p?.CourierRoute?.Code,
            defaultTubeSet = set.Select(i => new { i.TubeTypeId, tubeTypeName = ctx.Tubes.TryGetValue(i.TubeTypeId, out var t) ? t.Name : null, color = ctx.Tubes.TryGetValue(i.TubeTypeId, out var c) ? c.Color : null, i.Quantity }),
            p?.Notes, hasProfile = p != null
        };
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
