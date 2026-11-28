// Ресурсна модель послуги (FR-RES-001…012): персонал, обладнання, приміщення й умови на одне виконання показника; ставки посад/приладів/приміщень;
// собівартість персоналу й обладнання (додається до звіту FR-REA-008); перевірка допусків персоналу (FR-GAP-040). Матеріали — lab_cost_norm.
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class ResourceRateRequest
{
    public string Kind { get; set; } = RateKinds.Position;
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal HourlyRate { get; set; }
    public bool IsActive { get; set; } = true;
    public string? Note { get; set; }
}

public sealed class ServiceResourceRequest
{
    public string Kind { get; set; } = ResourceKinds.Personnel;
    public string Stage { get; set; } = ResourceStages.Analysis;
    public string ResourceCode { get; set; } = "";
    public string? AnalyzerId { get; set; }
    public string? CompetencyKind { get; set; }
    public string? CompetencyCode { get; set; }
    public decimal Minutes { get; set; }
    public int PositionsPerSeries { get; set; } = 1;
    public string? Conditions { get; set; }
    public string? Note { get; set; }
}

/// <summary>Вартість ресурсів на одне виконання показника: персонал, обладнання, приміщення.</summary>
public sealed record ResourceCost(decimal Personnel, decimal Equipment, decimal Room, decimal Minutes, List<string> MissingRates)
{
    public decimal Total => Personnel + Equipment + Room;
    public static readonly ResourceCost Empty = new(0, 0, 0, 0, new());
}

public sealed class ServiceResourceService
{
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly StockService _stock;

    public ServiceResourceService(LisDbContext db, IAuditService audit, StockService stock) { _db = db; _audit = audit; _stock = stock; }

    private static string? Trim(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    // ================================================================== ставки

    public async Task<List<object>> RatesAsync(string? kind)
    {
        var q = _db.ResourceRates.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(kind)) q = q.Where(r => r.Kind == kind.Trim().ToUpper());
        return (await q.OrderBy(r => r.Kind).ThenBy(r => r.Code).ToListAsync()).Select(r => (object)Dto(r)).ToList();
    }

    private static object Dto(LabResourceRate r) => new { r.Id, r.Kind, r.Code, r.Name, r.HourlyRate, r.IsActive, r.Note };

    public async Task<object> SaveRateAsync(ResourceRateRequest req)
    {
        var kind = (req.Kind ?? "").Trim().ToUpperInvariant();
        if (!RateKinds.All.Contains(kind)) throw ValidationException.Field("kind", "Вид ставки: POSITION, EQUIPMENT або ROOM");
        var code = (req.Code ?? "").Trim();
        if (code.Length == 0) throw ValidationException.Field("code", "Вкажіть код ставки");
        if (string.IsNullOrWhiteSpace(req.Name)) throw ValidationException.Field("name", "Назва обов'язкова");
        if (req.HourlyRate < 0) throw ValidationException.Field("hourlyRate", "Ставка не може бути від'ємною");
        var r = await _db.ResourceRates.FirstOrDefaultAsync(x => x.Kind == kind && x.Code == code);
        var before = r == null ? null : new { r.HourlyRate, r.IsActive };
        if (r == null) { r = new LabResourceRate { Kind = kind, Code = code }; _db.ResourceRates.Add(r); }
        r.Name = req.Name.Trim(); r.HourlyRate = req.HourlyRate; r.IsActive = req.IsActive; r.Note = Trim(req.Note);
        _audit.Log("UPSERT", "lab_resource_rate", r.Id, before, new { kind, code, req.HourlyRate, req.IsActive });
        await _db.SaveChangesAsync();
        return Dto(r);
    }

    public async Task DeleteRateAsync(string id)
    {
        var r = await _db.ResourceRates.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Ставка", id);
        _db.ResourceRates.Remove(r);
        _audit.Log("DELETE", "lab_resource_rate", id, new { r.Kind, r.Code }, null);
        await _db.SaveChangesAsync();
    }

    // ================================================================== ресурси послуги

    /// <summary>Перелік показників із налаштованими ресурсами (або всіх показників) з підсумком вартості ресурсів.</summary>
    public async Task<List<object>> ListAsync(string? search, bool onlyConfigured)
    {
        var all = await _db.ServiceResources.AsNoTracking().ToListAsync();
        var codes = all.Select(r => r.TestCode).Distinct().ToList();
        var tq = _db.Tests.AsNoTracking().AsQueryable();
        if (onlyConfigured) tq = tq.Where(t => codes.Contains(t.Code));
        if (!string.IsNullOrWhiteSpace(search)) { var s = search.Trim(); tq = tq.Where(t => t.Code.Contains(s) || t.Name.Contains(s)); }
        var tests = await tq.OrderBy(t => t.Code).Take(300).Select(t => new { t.Code, t.Name }).ToListAsync();
        var costs = await CostsAsync(_db, tests.Select(t => t.Code).ToList());
        return tests.Select(t =>
        {
            var c = costs.GetValueOrDefault(t.Code) ?? ResourceCost.Empty;
            return (object)new
            {
                testCode = t.Code, testName = t.Name, resources = all.Count(r => r.TestCode == t.Code),
                minutes = c.Minutes, personnelCost = Math.Round(c.Personnel, 2), equipmentCost = Math.Round(c.Equipment, 2), roomCost = Math.Round(c.Room, 2), resourceCost = Math.Round(c.Total, 2)
            };
        }).ToList();
    }

    public async Task<object> CardAsync(string testCode)
    {
        var code = testCode.Trim();
        var test = await _db.Tests.AsNoTracking().Where(t => t.Code == code).Select(t => new { t.Code, t.Name }).FirstOrDefaultAsync() ?? throw NotFoundException.For("Показник", code);
        var resources = await _db.ServiceResources.AsNoTracking().Where(r => r.TestCode == code).OrderBy(r => r.Kind).ThenBy(r => r.Stage).ThenBy(r => r.ResourceCode).ToListAsync();
        var analyzers = await _db.Analyzers.AsNoTracking().Select(a => new { a.Id, a.Code, a.Name }).ToDictionaryAsync(a => a.Id);
        var rates = await _db.ResourceRates.AsNoTracking().Where(r => r.IsActive).ToListAsync();
        var norms = await _db.CostNorms.AsNoTracking().Where(n => n.TestCode == code).ToListAsync();
        var items = await _db.StockItems.AsNoTracking().Where(i => norms.Select(n => n.ItemId).Contains(i.Id)).ToDictionaryAsync(i => i.Id);
        var cost = Calc(resources, rates, analyzers.ToDictionary(a => a.Key, a => a.Value.Code));
        decimal materials = 0;
        var materialRows = new List<object>();
        var unitValues = await _stock.UnitValuesAsync(norms.Select(n => n.ItemId).Distinct().ToList());
        foreach (var n in norms)
        {
            var it = items.GetValueOrDefault(n.ItemId);
            var unit = unitValues.GetValueOrDefault(n.ItemId);
            materials += n.QtyPerTest * unit;
            materialRows.Add(new { n.ItemId, itemName = it?.Name, unit = it?.Unit, n.QtyPerTest, unitValue = unit, costPerTest = Math.Round(n.QtyPerTest * unit, 4) });
        }
        return new
        {
            testCode = test.Code, testName = test.Name,
            resources = resources.Select(r =>
            {
                var rate = RateOf(r, rates, r.AnalyzerId != null && analyzers.TryGetValue(r.AnalyzerId, out var a) ? a.Code : null);
                return new
                {
                    r.Id, r.Kind, r.Stage, r.ResourceCode, r.AnalyzerId, analyzerName = r.AnalyzerId != null && analyzers.TryGetValue(r.AnalyzerId, out var an) ? an.Name : null,
                    r.CompetencyKind, r.CompetencyCode, r.Minutes, r.PositionsPerSeries, r.Conditions, r.Note,
                    rateName = rate?.Name, hourlyRate = rate?.HourlyRate, cost = Math.Round(ItemCost(r, rate), 4)
                };
            }),
            materials = materialRows, materialsPerTest = Math.Round(materials, 4),
            personnelPerTest = Math.Round(cost.Personnel, 4), equipmentPerTest = Math.Round(cost.Equipment, 4), roomPerTest = Math.Round(cost.Room, 4),
            resourceCostPerTest = Math.Round(cost.Total, 4), totalPerTest = Math.Round(materials + cost.Total, 4), minutes = cost.Minutes, missingRates = cost.MissingRates
        };
    }

    /// <summary>Заміна повного набору ресурсів показника.</summary>
    public async Task<object> SaveAsync(string testCode, List<ServiceResourceRequest> list)
    {
        var code = testCode.Trim();
        if (!await _db.Tests.AnyAsync(t => t.Code == code)) throw NotFoundException.For("Показник", code);
        foreach (var r in list)
        {
            r.Kind = (r.Kind ?? "").Trim().ToUpperInvariant(); r.Stage = (r.Stage ?? "").Trim().ToUpperInvariant();
            if (!ResourceKinds.All.Contains(r.Kind)) throw ValidationException.Field("kind", "Вид ресурсу: PERSONNEL, EQUIPMENT або ROOM");
            if (!ResourceStages.All.Contains(r.Stage)) throw ValidationException.Field("stage", "Етап ресурсу: COLLECTION, PREPARATION, ANALYSIS, VERIFICATION або OTHER");
            if (string.IsNullOrWhiteSpace(r.ResourceCode)) throw ValidationException.Field("resourceCode", "Вкажіть посаду, тип приладу або тип приміщення");
            if (r.Minutes < 0) throw ValidationException.Field("minutes", "Хвилини не можуть бути від'ємними");
            if (r.PositionsPerSeries < 1) throw ValidationException.Field("positionsPerSeries", "У серії має бути щонайменше одна позиція");
            if (!string.IsNullOrWhiteSpace(r.AnalyzerId) && !await _db.Analyzers.AnyAsync(a => a.Id == r.AnalyzerId)) throw NotFoundException.For("Аналізатор", r.AnalyzerId);
            var ck = (r.CompetencyKind ?? "").Trim().ToUpperInvariant();
            if (ck.Length > 0 && !new[] { "TEST", "ANALYZER", "SECTION", "PROCEDURE" }.Contains(ck)) throw ValidationException.Field("competencyKind", "Вид допуску: TEST, ANALYZER, SECTION або PROCEDURE");
            if (ck.Length > 0 && string.IsNullOrWhiteSpace(r.CompetencyCode)) throw ValidationException.Field("competencyCode", "Вкажіть код допуску");
        }
        var existing = await _db.ServiceResources.Where(r => r.TestCode == code).ToListAsync();
        _db.ServiceResources.RemoveRange(existing);
        foreach (var r in list)
        {
            var ck = Trim(r.CompetencyKind)?.ToUpperInvariant();
            _db.ServiceResources.Add(new LabServiceResource
            {
                TestCode = code, Kind = r.Kind, Stage = r.Stage, ResourceCode = r.ResourceCode.Trim(), AnalyzerId = Trim(r.AnalyzerId),
                CompetencyKind = ck, CompetencyCode = ck == null ? null : Trim(r.CompetencyCode), Minutes = r.Minutes,
                PositionsPerSeries = r.PositionsPerSeries, Conditions = Trim(r.Conditions), Note = Trim(r.Note)
            });
        }
        _audit.Log("RESOURCES", "lab_service_resource", code, existing.Select(e => new { e.Kind, e.Stage, e.ResourceCode, e.Minutes }), list.Select(e => new { e.Kind, e.Stage, e.ResourceCode, e.Minutes }));
        await _db.SaveChangesAsync();
        return await CardAsync(code);
    }

    // ================================================================== допуски персоналу (FR-GAP-040)

    /// <summary>
    /// Для кожної вимоги допуску персоналу послуги: з employeeId — чи має співробітник чинний допуск; без — перелік співробітників із чинним допуском.
    /// Чинний: активний і не прострочений на момент перевірки.
    /// </summary>
    public async Task<object> CompetencyCheckAsync(string testCode, string? employeeId)
    {
        var code = testCode.Trim();
        if (!await _db.Tests.AnyAsync(t => t.Code == code)) throw NotFoundException.For("Показник", code);
        var requirements = (await _db.ServiceResources.AsNoTracking().Where(r => r.TestCode == code && r.Kind == ResourceKinds.Personnel && r.CompetencyKind != null).ToListAsync())
            .Select(r => new { r.ResourceCode, r.Stage, Kind = r.CompetencyKind!, Code = r.CompetencyCode ?? "" }).Distinct().ToList();
        var now = DateTime.UtcNow;
        var rows = await _db.Competencies.AsNoTracking().Where(c => c.RecordState != RecordStates.Deleted && requirements.Select(q => q.Code).Contains(c.TargetCode)).ToListAsync();
        bool Valid(LabStaffCompetency c) => c.IsActive && (c.ValidUntil == null || c.ValidUntil >= now);
        var employees = await _db.Employees.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.Caption ?? "");
        var checks = requirements.Select(q =>
        {
            var forReq = rows.Where(c => c.Kind == q.Kind && c.TargetCode == q.Code).ToList();
            var eligible = forReq.Where(Valid).Select(c => new { c.EmployeeId, name = employees.GetValueOrDefault(c.EmployeeId), c.ValidUntil }).ToList();
            var mine = employeeId == null ? null : forReq.FirstOrDefault(c => c.EmployeeId == employeeId);
            return new
            {
                position = q.ResourceCode, stage = q.Stage, competencyKind = q.Kind, competencyCode = q.Code,
                allowed = employeeId == null ? (bool?)null : mine != null && Valid(mine),
                reason = employeeId == null || (mine != null && Valid(mine)) ? null : mine == null ? "NO_COMPETENCY" : !mine.IsActive ? "REVOKED" : "EXPIRED",
                validUntil = mine?.ValidUntil, eligibleCount = eligible.Count, eligible = employeeId == null ? eligible : null
            };
        }).ToList();
        return new { testCode = code, employeeId, allowed = employeeId == null ? (bool?)null : checks.All(c => c.allowed == true), checks };
    }

    // ================================================================== собівартість ресурсів

    private static LabResourceRate? RateOf(LabServiceResource r, List<LabResourceRate> rates, string? analyzerCode)
    {
        var kind = ResourceKinds.RateKind(r.Kind);
        if (r.Kind == ResourceKinds.Equipment && analyzerCode != null && rates.FirstOrDefault(x => x.Kind == kind && x.Code == analyzerCode) is { } byAnalyzer) return byAnalyzer;
        return rates.FirstOrDefault(x => x.Kind == kind && x.Code == r.ResourceCode);
    }

    /// <summary>Вартість одного ресурсу: хвилини / 60 × ставка; обладнання — ділиться на позиції в серії.</summary>
    private static decimal ItemCost(LabServiceResource r, LabResourceRate? rate)
    {
        if (rate == null) return 0m;
        var cost = r.Minutes / 60m * rate.HourlyRate;
        return r.Kind == ResourceKinds.Equipment ? cost / Math.Max(1, r.PositionsPerSeries) : cost;
    }

    private static ResourceCost Calc(List<LabServiceResource> resources, List<LabResourceRate> rates, Dictionary<string, string> analyzerCodes)
    {
        decimal p = 0, e = 0, room = 0, minutes = 0;
        var missing = new List<string>();
        foreach (var r in resources)
        {
            var rate = RateOf(r, rates, r.AnalyzerId != null ? analyzerCodes.GetValueOrDefault(r.AnalyzerId) : null);
            if (rate == null && r.Minutes > 0 && !missing.Contains($"{ResourceKinds.RateKind(r.Kind)}:{r.ResourceCode}")) missing.Add($"{ResourceKinds.RateKind(r.Kind)}:{r.ResourceCode}");
            var c = ItemCost(r, rate);
            if (r.Kind == ResourceKinds.Personnel) { p += c; minutes += r.Minutes; }
            else if (r.Kind == ResourceKinds.Equipment) e += c;
            else room += c;
        }
        return new ResourceCost(p, e, room, minutes, missing);
    }

    /// <summary>Вартість ресурсів на одне виконання для кожного показника зі списку (для звіту собівартості FR-REA-008).</summary>
    public static async Task<Dictionary<string, ResourceCost>> CostsAsync(LisDbContext db, List<string> testCodes)
    {
        if (testCodes.Count == 0) return new();
        var resources = await db.ServiceResources.AsNoTracking().Where(r => testCodes.Contains(r.TestCode)).ToListAsync();
        if (resources.Count == 0) return new();
        var rates = await db.ResourceRates.AsNoTracking().Where(r => r.IsActive).ToListAsync();
        var analyzerCodes = await db.Analyzers.AsNoTracking().Select(a => new { a.Id, a.Code }).ToDictionaryAsync(a => a.Id, a => a.Code);
        return resources.GroupBy(r => r.TestCode).ToDictionary(g => g.Key, g => Calc(g.ToList(), rates, analyzerCodes));
    }

    /// <summary>Коди показників, для яких налаштовано ресурси (потрапляють у звіт собівартості навіть без норм матеріалів).</summary>
    public static Task<List<string>> ConfiguredCodesAsync(LisDbContext db) => db.ServiceResources.AsNoTracking().Select(r => r.TestCode).Distinct().ToListAsync();
}
