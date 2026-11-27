using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

/// <summary>Система одиниць на бланку (FR-GAP-051).</summary>
public static class ReportUnitSystems
{
    public const string AsEntered = "AS_ENTERED", Si = "SI", Traditional = "TRADITIONAL";
    public static readonly string[] All = { AsEntered, Si, Traditional };
    public static string? Normalize(string? s)
    {
        var v = (s ?? "").Trim().ToUpperInvariant();
        return v switch { "" => null, "CONVENTIONAL" or "TRAD" => Traditional, _ => All.Contains(v) ? v : throw ValidationException.Field("units", "Система одиниць: AS_ENTERED, SI або TRADITIONAL") };
    }
}

/// <summary>Значення результату в іншій системі одиниць: значення, одиниця, межі норми, коефіцієнт.</summary>
public sealed record ConvertedValue(double Value, LabUnit Unit, double? NormLow, double? NormHigh, double Factor, double Offset);

public static class UnitCatalog
{
    /// <summary>
    /// Перерахунок результату в систему SI / TRADITIONAL за правилами lab_unit_conversion (FR-GAP-051): одиниця результату шукається в довіднику
    /// за назвою; якщо вона вже в цільовій системі або правила немає — null (бланк показує як введено). Межі норми перераховуються тим самим правилом.
    /// </summary>
    public static ConvertedValue? ConvertForSystem(string testCode, double value, string? unitName, double? normLow, double? normHigh, string system,
        IReadOnlyCollection<LabUnit> units, IReadOnlyCollection<LabUnitConversion> rules)
    {
        if (system is not (ReportUnitSystems.Si or ReportUnitSystems.Traditional)) return null;
        var from = units.FirstOrDefault(u => Norm(u.Name) == Norm(unitName) && u.RecordState != RecordStates.Deleted);
        if (from == null || from.SystemKind == system) return null;
        var byId = units.ToDictionary(u => u.Id);
        foreach (var r in rules.Where(r => r.IsActive && r.TestCode == testCode))
        {
            if (r.FromUnitId == from.Id && byId.TryGetValue(r.ToUnitId, out var to) && to.SystemKind == system)
                return new ConvertedValue(value * r.Factor + r.Offset, to, normLow * r.Factor + r.Offset, normHigh * r.Factor + r.Offset, r.Factor, r.Offset);
            if (r.ToUnitId == from.Id && r.Factor != 0 && byId.TryGetValue(r.FromUnitId, out var back) && back.SystemKind == system)
                return new ConvertedValue((value - r.Offset) / r.Factor, back, (normLow - r.Offset) / r.Factor, (normHigh - r.Offset) / r.Factor, 1 / r.Factor, -r.Offset / r.Factor);
        }
        return null;
    }

    public const string NoneCode = "NONE";

    private static string Norm(string? s) => (s ?? "").Trim().ToLowerInvariant();

    public static async Task<LabUnit> ResolveOrCreateAsync(LisDbContext db, string? text)
    {
        var key = Norm(text);
        var local = db.Units.Local.FirstOrDefault(u => u.RecordState != RecordStates.Deleted && Norm(u.Name) == key);
        if (local != null) return local;
        var found = (await db.Units.Where(u => u.RecordState != RecordStates.Deleted).ToListAsync()).FirstOrDefault(u => Norm(u.Name) == key);
        if (found != null) return found;
        var codes = (await db.Units.Select(u => u.Code).ToListAsync()).Concat(db.Units.Local.Select(u => u.Code)).ToHashSet();
        var nextId = await db.NextIdentityIdAsync("lab_unit");
        var n = nextId;
        var code = $"CUSTOM_{n}";
        while (codes.Contains(code)) code = $"CUSTOM_{++n}";
        var unit = new LabUnit { Id = nextId, Code = code, Name = (text ?? "").Trim(), Dimension = "OTHER", SystemKind = "OTHER", SortOrder = 500, FullName = "Додано автоматично з наявного тексту" };
        db.Units.Add(unit);
        return unit;
    }

    public static async Task SyncTestAsync(LisDbContext db, LabTestDefinition test, int? prevUnitId, string? prevUnit)
    {
        var idChanged = test.UnitId != prevUnitId;
        var textChanged = Norm(test.Unit) != Norm(prevUnit);
        if (idChanged && test.UnitId.HasValue)
        {
            var unit = await db.Units.FirstOrDefaultAsync(u => u.Id == test.UnitId.Value) ?? throw ValidationException.Field("unitId", "Одиницю виміру не знайдено");
            test.Unit = unit.Name;
        }
        else if (textChanged || !test.UnitId.HasValue)
        {
            var unit = await ResolveOrCreateAsync(db, test.Unit);
            test.UnitId = unit.Id;
            test.Unit = unit.Name;
        }
    }

    public static async Task SyncLayerAsync(LisDbContext db, LabReferenceLayer layer, LabTestDefinition test)
    {
        if (layer.UnitId.HasValue)
        {
            var unit = await db.Units.FirstOrDefaultAsync(u => u.Id == layer.UnitId.Value) ?? throw ValidationException.Field("unitId", "Одиницю виміру не знайдено");
            layer.Unit = unit.Name;
        }
        else if (layer.Unit != null && Norm(layer.Unit) != Norm(test.Unit))
        {
            var unit = await ResolveOrCreateAsync(db, layer.Unit);
            layer.UnitId = unit.Id; layer.Unit = unit.Name;
        }
        else
        {
            layer.UnitId = test.UnitId; layer.Unit = test.Unit;
        }
    }

    public static async Task<int> LinkAllAsync(LisDbContext db)
    {
        var changed = 0;
        foreach (var t in await db.Tests.Where(t => t.UnitId == null).ToListAsync())
        {
            var u = await ResolveOrCreateAsync(db, t.Unit);
            t.UnitId = u.Id; changed++;
            await db.SaveChangesAsync();
        }
        foreach (var l in await db.ReferenceLayers.Where(l => l.UnitId == null).ToListAsync())
        {
            var u = await ResolveOrCreateAsync(db, l.Unit);
            l.UnitId = u.Id; changed++;
        }
        if (db.ChangeTracker.HasChanges()) await db.SaveChangesAsync();
        return changed;
    }

    public static async Task<object> ConvertAsync(LisDbContext db, string testCode, double value, string from, string to)
    {
        var test = await db.Tests.AsNoTracking().FirstOrDefaultAsync(t => t.Code == testCode || t.Id == testCode) ?? throw NotFoundException.For("Показник", testCode);
        var fromUnit = await FindAsync(db, from) ?? throw ValidationException.Field("from", $"Одиницю '{from}' не знайдено");
        var toUnit = await FindAsync(db, to) ?? throw ValidationException.Field("to", $"Одиницю '{to}' не знайдено");
        if (fromUnit.Id == toUnit.Id) return new { testCode = test.Code, value, from = fromUnit.Code, to = toUnit.Code, result = value, factor = 1.0, offset = 0.0, direct = true };
        var rules = await db.UnitConversions.AsNoTracking().Where(c => c.TestCode == test.Code && c.IsActive).ToListAsync();
        var direct = rules.FirstOrDefault(c => c.FromUnitId == fromUnit.Id && c.ToUnitId == toUnit.Id);
        if (direct != null)
            return new { testCode = test.Code, value, from = fromUnit.Code, to = toUnit.Code, result = Round(value * direct.Factor + direct.Offset), factor = direct.Factor, offset = direct.Offset, direct = true, note = direct.Note };
        var rev = rules.FirstOrDefault(c => c.FromUnitId == toUnit.Id && c.ToUnitId == fromUnit.Id);
        if (rev != null && rev.Factor != 0)
            return new { testCode = test.Code, value, from = fromUnit.Code, to = toUnit.Code, result = Round((value - rev.Offset) / rev.Factor), factor = 1 / rev.Factor, offset = -rev.Offset / rev.Factor, direct = false, note = rev.Note };
        throw new ValidationException($"Для показника {test.Code} немає правила перерахунку з «{fromUnit.Name}» у «{toUnit.Name}»");
    }

    private static double Round(double v) => Math.Round(v, 4, MidpointRounding.AwayFromZero);

    private static async Task<LabUnit?> FindAsync(LisDbContext db, string key)
    {
        var k = Norm(key);
        return await db.Units.AsNoTracking().FirstOrDefaultAsync(u => u.Id.ToString() == key || u.Code.ToLower() == k);
    }
}

public static class ReasonCatalog
{
    private static string Norm(string? s) => (s ?? "").Trim().ToLowerInvariant();

    public static async Task<(string? Code, string Text)> ResolveRejectionAsync(LisDbContext db, string? input)
    {
        var key = Norm(input);
        if (key.Length == 0) return (null, input ?? "");
        var list = await db.RejectionReasons.AsNoTracking().Where(r => r.IsActive && r.RecordState != RecordStates.Deleted).ToListAsync();
        var hit = list.FirstOrDefault(r => Norm(r.Code) == key) ?? list.FirstOrDefault(r => Norm(r.Name) == key);
        return hit == null ? (null, input!.Trim()) : (hit.Code, hit.Name);
    }

    public static async Task<(string? Code, string Text)> ResolveCancelAsync(LisDbContext db, string? input)
    {
        var key = Norm(input);
        if (key.Length == 0) return (null, input ?? "");
        var list = await db.CancelReasons.AsNoTracking().Where(r => r.IsActive && r.RecordState != RecordStates.Deleted).ToListAsync();
        var hit = list.FirstOrDefault(r => Norm(r.Code) == key) ?? list.FirstOrDefault(r => Norm(r.Name) == key);
        return hit == null ? (null, input!.Trim()) : (hit.Code, hit.Name);
    }
}
