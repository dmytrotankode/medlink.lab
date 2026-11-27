// Статистика бактеріологічних результатів (FR-TND-019, ТЗ 29.3.2): збудники, чутливість (% S/I/R за збудником і антибіотиком),
// відділення-замовники, внутрішньолікарняні інфекції. Дані — з посівів, виділених ізолятів і антибіотикограм ЛІС за періодом взяття зразка.
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class BacteriologyStatsQuery
{
    public DateTime From { get; set; }
    public DateTime To { get; set; }
    public string? DepartmentId { get; set; }
    public string? OrganismCode { get; set; }
    /// <summary>Лише перший ізолят виду в пацієнта за період (CLSI M39 / WHONET) — без дублювання повторних посівів.</summary>
    public bool FirstIsolateOnly { get; set; }
    /// <summary>Мінімум ізолятів збудника для включення в таблицю чутливості (типово 1).</summary>
    public int MinIsolates { get; set; } = 1;
}

public sealed class BacteriologyStatsService
{
    private readonly LisDbContext _db;
    public BacteriologyStatsService(LisDbContext db) => _db = db;

    public async Task<object> StatsAsync(BacteriologyStatsQuery q)
    {
        if (q.To < q.From) throw ValidationException.Field("to", "Кінець періоду раніше початку");
        var end = q.To.TimeOfDay == TimeSpan.Zero ? q.To.Date.AddDays(1) : q.To;
        var cultures = await _db.Cultures.AsNoTracking()
            .Include(c => c.Order)
            .Include(c => c.Isolates).ThenInclude(i => i.Organism)
            .Include(c => c.Isolates).ThenInclude(i => i.Susceptibilities).ThenInclude(s => s.Antibiotic)
            .Where(c => c.RecordState != RecordStates.Deleted && (c.SpecimenTakenAt ?? c.IncubationStart) >= q.From && (c.SpecimenTakenAt ?? c.IncubationStart) < end)
            .ToListAsync();
        if (!string.IsNullOrWhiteSpace(q.DepartmentId)) cultures = cultures.Where(c => c.Order?.DepartmentId == q.DepartmentId).ToList();
        var divisions = await _db.Divisions.AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.Name);
        string Ward(LabCultureOrder c) =>
            !string.IsNullOrWhiteSpace(c.Order?.RequestingDepartmentName) ? c.Order!.RequestingDepartmentName!
            : !string.IsNullOrWhiteSpace(c.Order?.Ward) ? c.Order!.Ward!
            : c.Order?.DepartmentId != null && divisions.TryGetValue(c.Order.DepartmentId, out var n) ? n : "Не вказано";

        var rows = new List<(LabCultureOrder C, LabIsolate I, string Ward, string Patient)>();
        foreach (var c in cultures.OrderBy(c => c.SpecimenTakenAt ?? c.IncubationStart))
            foreach (var i in c.Isolates.Where(i => i.IsClinicallySignificant && i.RecordState != RecordStates.Deleted))
            {
                if (!string.IsNullOrWhiteSpace(q.OrganismCode) && !string.Equals(i.Organism?.Code, q.OrganismCode, StringComparison.OrdinalIgnoreCase)) continue;
                rows.Add((c, i, Ward(c), c.Order?.PatientId ?? ""));
            }
        if (q.FirstIsolateOnly)
            rows = rows.GroupBy(r => (r.Patient, r.I.OrganismId)).Select(g => g.First()).ToList();

        var growth = cultures.Count(c => c.GrowthDetected == true || c.Isolates.Any());
        var totalIsolates = rows.Count;

        var pathogens = rows.GroupBy(r => r.I.Organism?.Code ?? r.I.OrganismId.ToString()).Select(g => new
        {
            organismCode = g.Key, organism = g.First().I.Organism?.LatinName, commonName = g.First().I.Organism?.CommonName,
            isolates = g.Count(), patients = g.Select(r => r.Patient).Distinct().Count(),
            sharePct = totalIsolates == 0 ? 0 : Math.Round(100.0 * g.Count() / totalIsolates, 1),
            hospitalAcquired = g.Count(r => r.C.HospitalAcquired == true)
        }).OrderByDescending(x => x.isolates).ThenBy(x => x.organismCode).ToList();

        var susceptibility = rows.GroupBy(r => r.I.Organism?.Code ?? r.I.OrganismId.ToString())
            .Where(g => g.Count() >= Math.Max(1, q.MinIsolates))
            .Select(g => new
            {
                organismCode = g.Key, organism = g.First().I.Organism?.LatinName, isolates = g.Count(),
                antibiotics = g.SelectMany(r => r.I.Susceptibilities.Where(s => !s.HiddenOnReport && !s.RuleCancelled && s.RecordState != RecordStates.Deleted && (s.Interpretation == "S" || s.Interpretation == "I" || s.Interpretation == "R")))
                    .GroupBy(s => s.Antibiotic?.Code ?? s.AntibioticId.ToString()).Select(a =>
                    {
                        var n = a.Count(); var sCnt = a.Count(s => s.Interpretation == "S"); var iCnt = a.Count(s => s.Interpretation == "I"); var rCnt = a.Count(s => s.Interpretation == "R");
                        return new
                        {
                            antibioticCode = a.Key, antibiotic = a.First().Antibiotic?.Name, group = a.First().Antibiotic?.GroupName, tested = n, s = sCnt, i = iCnt, r = rCnt,
                            susceptiblePct = Math.Round(100.0 * sCnt / n, 1), intermediatePct = Math.Round(100.0 * iCnt / n, 1), resistantPct = Math.Round(100.0 * rCnt / n, 1)
                        };
                    }).OrderBy(a => a.group).ThenBy(a => a.antibiotic).ToList()
            }).OrderByDescending(x => x.isolates).ToList();

        var wards = cultures.GroupBy(Ward).Select(g =>
        {
            var wardRows = rows.Where(r => r.Ward == g.Key).ToList();
            return new
            {
                ward = g.Key, cultures = g.Count(), positive = g.Count(c => c.GrowthDetected == true || c.Isolates.Any()), isolates = wardRows.Count,
                topOrganisms = wardRows.GroupBy(r => r.I.Organism?.LatinName ?? "—").OrderByDescending(x => x.Count()).Take(3).Select(x => new { organism = x.Key, isolates = x.Count() }).ToList(),
                hospitalAcquired = g.Count(c => c.HospitalAcquired == true)
            };
        }).OrderByDescending(x => x.cultures).ToList();

        var hospital = new
        {
            cultures = cultures.Count(c => c.HospitalAcquired == true),
            communityCultures = cultures.Count(c => c.HospitalAcquired == false),
            unknownCultures = cultures.Count(c => c.HospitalAcquired == null),
            sharePct = cultures.Count == 0 ? 0 : Math.Round(100.0 * cultures.Count(c => c.HospitalAcquired == true) / cultures.Count, 1),
            isolates = rows.Count(r => r.C.HospitalAcquired == true),
            byOrganism = rows.Where(r => r.C.HospitalAcquired == true).GroupBy(r => r.I.Organism?.LatinName ?? "—").OrderByDescending(x => x.Count()).Select(x => new { organism = x.Key, isolates = x.Count() }).ToList()
        };

        return new
        {
            from = q.From, to = q.To, firstIsolateOnly = q.FirstIsolateOnly,
            totals = new { cultures = cultures.Count, withGrowth = growth, isolates = totalIsolates, growthPct = cultures.Count == 0 ? 0 : Math.Round(100.0 * growth / cultures.Count, 1) },
            pathogens, susceptibility, wards, hospitalAcquired = hospital
        };
    }
}
