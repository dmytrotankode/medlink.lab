// Кумулятивна антибіотикограма закладу: % чутливих ізолятів за парою «мікроорганізм × антибіотик» за період,
// правило першого ізоляту від пацієнта (CLSI M39), поріг n ≥ 30, фільтри відділення й матеріалу; список ізолятів клітинки; звіт PDF/XLSX.
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Bi;

public sealed class AntibiogramQuery
{
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    /// <summary>Відділення-замовник (як у статистиці бактеріології).</summary>
    public string? Ward { get; set; }
    /// <summary>Матеріал (локус посіву).</summary>
    public string? Specimen { get; set; }
    public bool FirstIsolate { get; set; } = true;
    public int MinN { get; set; } = AntibiogramCalculator.DefaultMinIsolates;
}

public sealed class AntibiogramService
{
    public const string Method = "Перший ізолят виду від пацієнта за період (CLSI M39); враховано клінічно значущі ізоляти з категорією S/I/R за EUCAST; комбінації з n < 30 позначено як статистично ненадійні.";
    private readonly LisDbContext _db;
    public AntibiogramService(LisDbContext db) => _db = db;

    internal sealed record Row(string IsolateId, string CultureId, string OrderId, string PatientId, int OrganismId, string OrganismCode, string Organism, DateTime At, string Ward, string Specimen,
        string? Phenotypes, List<(string Code, string Name, string Group, string Interp)> Results);

    private static (DateTime From, DateTime To, DateTime End) Period(AntibiogramQuery q)
    {
        var to = q.To ?? DateTime.UtcNow.Date;
        var from = q.From ?? to.AddYears(-1).AddDays(1);
        if (to < from) throw ValidationException.Field("to", "Кінець періоду раніше початку");
        return (from, to, to.TimeOfDay == TimeSpan.Zero ? to.Date.AddDays(1) : to);
    }

    internal static string WardOf(LabCultureOrder c, IReadOnlyDictionary<string, string> divisions) =>
        !string.IsNullOrWhiteSpace(c.Order?.RequestingDepartmentName) ? c.Order!.RequestingDepartmentName!
        : !string.IsNullOrWhiteSpace(c.Order?.Ward) ? c.Order!.Ward!
        : c.Order?.DepartmentId != null && divisions.TryGetValue(c.Order.DepartmentId, out var n) ? n : "Не вказано";

    internal static string SpecimenOf(LabCultureOrder c) => string.IsNullOrWhiteSpace(c.SpecimenLocus) ? "Не вказано" : c.SpecimenLocus!.Trim();

    internal async Task<List<Row>> RowsAsync(DateTime from, DateTime end)
    {
        var cultures = await _db.Cultures.AsNoTracking()
            .Include(c => c.Order)
            .Include(c => c.Isolates).ThenInclude(i => i.Organism)
            .Include(c => c.Isolates).ThenInclude(i => i.Susceptibilities).ThenInclude(s => s.Antibiotic)
            .Where(c => c.RecordState != RecordStates.Deleted && (c.SpecimenTakenAt ?? c.IncubationStart) >= from && (c.SpecimenTakenAt ?? c.IncubationStart) < end)
            .AsSplitQuery().ToListAsync();
        var divisions = await _db.Divisions.AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.Name);
        return cultures.SelectMany(c => c.Isolates.Where(i => i.IsClinicallySignificant && i.RecordState != RecordStates.Deleted).Select(i => new Row(
            i.Id, c.Id, c.OrderId, c.Order?.PatientId ?? "", i.OrganismId, i.Organism?.Code ?? i.OrganismId.ToString(), i.Organism?.LatinName ?? "—", c.SpecimenTakenAt ?? c.IncubationStart,
            WardOf(c, divisions), SpecimenOf(c), i.ResistancePhenotypes,
            i.Susceptibilities.Where(s => s.RecordState != RecordStates.Deleted && !s.RuleCancelled).Select(s => (s.Antibiotic?.Code ?? s.AntibioticId.ToString(), s.Antibiotic?.Name ?? "", s.Antibiotic?.GroupName ?? "", s.Interpretation)).ToList())))
            .ToList();
    }

    private async Task<(List<Row> All, List<Row> Selected, (DateTime From, DateTime To, DateTime End) P)> SelectAsync(AntibiogramQuery q)
    {
        var p = Period(q);
        var all = await RowsAsync(p.From, p.End);
        var rows = all.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(q.Ward)) rows = rows.Where(r => string.Equals(r.Ward, q.Ward.Trim(), StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(q.Specimen)) rows = rows.Where(r => string.Equals(r.Specimen, q.Specimen.Trim(), StringComparison.OrdinalIgnoreCase));
        var list = rows.ToList();
        if (q.FirstIsolate) list = FirstIsolateRule.Select(list, r => r.PatientId, r => r.OrganismCode, r => r.At, r => r.IsolateId);
        return (all, list, p);
    }

    public async Task<object> ComputeAsync(AntibiogramQuery q)
    {
        var minN = Math.Max(1, q.MinN);
        var (all, rows, p) = await SelectAsync(q);
        var results = rows.SelectMany(r => r.Results.Select(x => new AntibiogramResult(r.OrganismCode, x.Code, x.Interp))).ToList();
        var cells = AntibiogramCalculator.Cells(results, minN);
        var organisms = rows.GroupBy(r => r.OrganismCode).Select(g => new { code = g.Key, name = g.First().Organism, n = g.Count() }).OrderByDescending(x => x.n).ThenBy(x => x.name).ToList();
        var antibiotics = rows.SelectMany(r => r.Results).Where(x => x.Interp is "S" or "I" or "R").GroupBy(x => x.Code)
            .Select(g => new { code = g.Key, name = g.First().Name, group = g.First().Group }).OrderBy(x => x.group).ThenBy(x => x.name).ToList();
        var phenotypes = EpiPhenotypes.All.Select(ph => new
        {
            code = ph, label = EpiPhenotypes.Label(ph), n = rows.Count(r => Has(r.Phenotypes, ph))
        }).Where(x => x.n > 0).ToList();
        return new
        {
            from = p.From, to = p.To, firstIsolate = q.FirstIsolate, minN, method = Method,
            totals = new { isolates = rows.Count, patients = rows.Select(r => r.PatientId).Distinct().Count(), allIsolates = all.Count },
            organisms, antibiotics,
            cells = cells.Select(c => new { c.OrganismCode, c.AntibioticCode, n = c.N, s = c.S, i = c.I, r = c.R, sPct = c.SPct, iPct = c.IPct, rPct = c.RPct, lowN = c.LowN }),
            phenotypes,
            filters = new
            {
                wards = all.Select(r => r.Ward).Distinct().OrderBy(x => x).ToList(),
                specimens = all.Select(r => r.Specimen).Distinct().OrderBy(x => x).ToList()
            }
        };
    }

    internal static bool Has(string? phenotypes, string code) => (phenotypes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Contains(code, StringComparer.OrdinalIgnoreCase);

    public async Task<object> IsolatesAsync(AntibiogramQuery q, string organismCode, string? antibioticCode)
    {
        var (_, rows, _) = await SelectAsync(q);
        var selected = rows.Where(r => string.Equals(r.OrganismCode, organismCode, StringComparison.OrdinalIgnoreCase)).ToList();
        var patientIds = selected.Select(r => r.PatientId).Distinct().ToList();
        var patients = await _db.Patients.AsNoTracking().Where(x => patientIds.Contains(x.Id)).Select(x => new { x.Id, x.Caption }).ToDictionaryAsync(x => x.Id, x => x.Caption);
        var orderIds = selected.Select(r => r.OrderId).Distinct().ToList();
        var orders = await _db.Orders.AsNoTracking().Where(o => orderIds.Contains(o.Id)).Select(o => new { o.Id, o.OrderNumber }).ToDictionaryAsync(o => o.Id, o => o.OrderNumber);
        return selected.Select(r =>
        {
            var res = antibioticCode == null ? default : r.Results.FirstOrDefault(x => string.Equals(x.Code, antibioticCode, StringComparison.OrdinalIgnoreCase));
            return new
            {
                isolateId = r.IsolateId, cultureId = r.CultureId, orderId = r.OrderId, orderNumber = orders.GetValueOrDefault(r.OrderId), patient = patients.GetValueOrDefault(r.PatientId), at = r.At,
                ward = r.Ward, specimen = r.Specimen, organism = r.Organism, interpretation = res.Interp, phenotypes = (r.Phenotypes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)
            };
        }).Where(x => antibioticCode == null || x.interpretation != null).OrderByDescending(x => x.at).ToList();
    }

    /// <summary>Звіт «Антибіотикограма закладу»: рядок — пара мікроорганізм × антибіотик з n і %S/%I/%R.</summary>
    public async Task<ReportTable> ReportAsync(AntibiogramQuery q)
    {
        var minN = Math.Max(1, q.MinN);
        var (_, rows, p) = await SelectAsync(q);
        var names = rows.SelectMany(r => r.Results).GroupBy(x => x.Code).ToDictionary(g => g.Key, g => g.First().Name);
        var org = rows.GroupBy(r => r.OrganismCode).ToDictionary(g => g.Key, g => (Name: g.First().Organism, N: g.Count()));
        var cells = AntibiogramCalculator.Cells(rows.SelectMany(r => r.Results.Select(x => new AntibiogramResult(r.OrganismCode, x.Code, x.Interp))), minN);
        var scope = string.Join(", ", new[] { q.Ward, q.Specimen }.Where(x => !string.IsNullOrWhiteSpace(x)));
        return new ReportTable
        {
            Type = "antibiogram",
            Title = $"Антибіотикограма закладу · {p.From:dd.MM.yyyy}–{p.To:dd.MM.yyyy}" + (scope.Length > 0 ? $" · {scope}" : ""),
            Columns = new() { new("organism", "Мікроорганізм"), new("isolates", "Ізолятів", true), new("antibiotic", "Антибіотик"), new("n", "n", true), new("s", "%S", true), new("i", "%I", true), new("r", "%R", true), new("note", "Примітка") },
            Rows = cells.OrderByDescending(c => org.GetValueOrDefault(c.OrganismCode).N).ThenBy(c => c.OrganismCode).ThenBy(c => names.GetValueOrDefault(c.AntibioticCode)).Select(c => new Dictionary<string, object?>
            {
                ["organism"] = org.GetValueOrDefault(c.OrganismCode).Name, ["isolates"] = org.GetValueOrDefault(c.OrganismCode).N, ["antibiotic"] = names.GetValueOrDefault(c.AntibioticCode) ?? c.AntibioticCode,
                ["n"] = c.N, ["s"] = c.SPct, ["i"] = c.IPct, ["r"] = c.RPct, ["note"] = c.LowN ? $"n < {minN}" : null
            }).ToList(),
            Totals = new() { ["isolates"] = rows.Count, ["patients"] = rows.Select(r => r.PatientId).Distinct().Count() },
            Note = $"Сформовано {DateTime.UtcNow:dd.MM.yyyy}. Ізолятів: {rows.Count}, пацієнтів: {rows.Select(r => r.PatientId).Distinct().Count()}. Методика: {Method}"
        };
    }
}
