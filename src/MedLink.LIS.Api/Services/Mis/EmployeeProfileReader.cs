using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Mis;

public sealed record MisRoleDisplay(string Code, string Caption, string? EhealthType);

public sealed record MisSpecialityDisplay(string Id, string Caption, bool IsMain);

public sealed record EmployeeProfiles(
    Dictionary<string, List<MisRoleDisplay>> Roles,
    Dictionary<string, List<MisSpecialityDisplay>> Specialities);

public sealed class EmployeeProfileReader
{
    private readonly LisDbContext _db;

    public EmployeeProfileReader(LisDbContext db) => _db = db;

    public async Task<EmployeeProfiles> ReadAsync(string organizationId, IReadOnlyCollection<string> employeeIds, CancellationToken cancellationToken = default)
    {
        var roles = new Dictionary<string, List<MisRoleDisplay>>(StringComparer.OrdinalIgnoreCase);
        var specialities = new Dictionary<string, List<MisSpecialityDisplay>>(StringComparer.OrdinalIgnoreCase);
        var ids = employeeIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (ids.Count == 0) return new EmployeeProfiles(roles, specialities);

        return await _db.RunAsTenantAsync(organizationId, async () =>
        {
            var profiles = await _db.EhdEmployeeProfiles.AsNoTracking()
                .Where(p => p.OrganizationId == organizationId && p.RecordState == RecordStates.Active && ids.Contains(p.EmployeeId))
                .OrderBy(p => p.Code)
                .Select(p => new { p.EmployeeId, p.Code, p.Caption, p.EhealthType })
                .ToListAsync(cancellationToken);

            var legacy = await _db.EhdEmployees.AsNoTracking()
                .Where(e => e.OrganizationId == organizationId && e.RecordState == RecordStates.Active && ids.Contains(e.EmployeeId)
                    && e.EmployeeTypeCode != null && e.EmployeeTypeCode != "")
                .Select(e => new { e.EmployeeId, Code = e.EmployeeTypeCode! })
                .ToListAsync(cancellationToken);

            var codes = profiles.Select(row => row.Code).Concat(legacy.Select(row => row.Code))
                .Where(code => !string.IsNullOrWhiteSpace(code)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var captions = codes.Count == 0
                ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                : (await _db.EnumRecords.AsNoTracking()
                    .Where(r => r.EnumType == MisRoleCatalog.EnumType && codes.Contains(r.Code))
                    .Select(r => new { r.Code, r.Caption })
                    .ToListAsync(cancellationToken))
                    .Where(row => !string.IsNullOrWhiteSpace(row.Caption))
                    .GroupBy(row => row.Code, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(group => group.Key, group => group.First().Caption!, StringComparer.OrdinalIgnoreCase);

            foreach (var employeeId in ids) roles[employeeId] = new List<MisRoleDisplay>();
            foreach (var row in profiles)
            {
                var code = row.Code.Trim();
                if (code.Length == 0) continue;
                var list = roles[row.EmployeeId];
                if (list.Any(item => string.Equals(item.Code, code, StringComparison.OrdinalIgnoreCase))) continue;
                list.Add(new MisRoleDisplay(code, string.IsNullOrWhiteSpace(row.Caption) ? CaptionOf(captions, code) : row.Caption!.Trim(), row.EhealthType));
            }
            foreach (var row in legacy)
            {
                var code = row.Code.Trim();
                if (code.Length == 0) continue;
                var list = roles[row.EmployeeId];
                if (list.Any(item => string.Equals(item.Code, code, StringComparison.OrdinalIgnoreCase))) continue;
                list.Add(new MisRoleDisplay(code, CaptionOf(captions, code), null));
            }

            var links = await _db.EmployeeSpecialities.AsNoTracking()
                .Where(link => ids.Contains(link.EmployeeId))
                .Select(link => new { link.EmployeeId, link.SpecialityId, link.IsMainSpeciality })
                .ToListAsync(cancellationToken);
            var specialityIds = links.Select(link => link.SpecialityId).Where(MisJson.HasIdentifier).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var names = specialityIds.Count == 0
                ? new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
                : await _db.Specialities.AsNoTracking()
                    .Where(s => specialityIds.Contains(s.Id))
                    .Select(s => new { s.Id, s.Caption })
                    .ToDictionaryAsync(s => s.Id, s => s.Caption, StringComparer.OrdinalIgnoreCase, cancellationToken);

            foreach (var employeeId in ids) specialities[employeeId] = new List<MisSpecialityDisplay>();
            foreach (var group in links.GroupBy(link => link.EmployeeId))
            {
                var list = specialities[group.Key];
                foreach (var link in group
                    .OrderByDescending(item => item.IsMainSpeciality)
                    .ThenBy(item => item.SpecialityId, StringComparer.OrdinalIgnoreCase))
                {
                    var caption = names.GetValueOrDefault(link.SpecialityId);
                    if (string.IsNullOrWhiteSpace(caption)) continue;
                    if (list.Any(item => string.Equals(item.Id, link.SpecialityId, StringComparison.OrdinalIgnoreCase))) continue;
                    list.Add(new MisSpecialityDisplay(link.SpecialityId, caption!, link.IsMainSpeciality));
                }
            }

            return new EmployeeProfiles(roles, specialities);
        }, cancellationToken);
    }

    private static string CaptionOf(Dictionary<string, string> captions, string code) =>
        captions.TryGetValue(code, out var caption) && !string.IsNullOrWhiteSpace(caption) ? caption : code;
}
