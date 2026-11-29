using System.Collections.Concurrent;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Dto.Ehealth.ehd.NotMappedDto;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Ehealth;

/// <summary>Порядок як у evomis HealthCareType. value_type з SQL лишається як є.</summary>
public enum HealthCareType
{
    UNDEFINED = 0,
    PRIMARY_CARE = 1,
    OUTPATIENT = 2,
    EMERGENCY = 3,
    PHARMACY = 4
}

/// <summary>Порядок як у evomis EhealthEmployeeStatus.</summary>
public enum EhealthEmployeeStatus
{
    UNKNOWN = 0,
    APPROVED = 1,
    STOPPED = 2,
    REORGANIZED = 3,
    AUTODEACTIVATED = 4,
    ENTERED_IN_ERROR = 5,
    DISMISSED = 6,
    NEW = 7
}

public sealed class LaboratoryEhealthProfile
{
    public string RoleName { get; init; } = "";
    public string TypeCode { get; init; } = "";
    public string? OwnerType { get; init; }
    public Guid? EhealthEmployeeId { get; init; }
    public Guid? EhealthSpecialityId { get; init; }
    public string? SpecialityCode { get; init; }
    public Guid? EhealthOrganizationId { get; init; }
    public int? EmployeeStatus { get; init; }

    /// <summary>
    /// У evomis це статус юрособи ehd_organization.status = EhealthOrganizationStatus.REORGANIZED.
    /// У ЛІС такої колонки немає: ні tn_tenant, ні tn_settings її не зберігають. Прапорець лишається false.
    /// </summary>
    public bool IsReorganized { get; init; }

    public static string TypeCodeOf(int valueType) =>
        Enum.IsDefined(typeof(HealthCareType), valueType) ? ((HealthCareType)valueType).ToString() : "";

    public static string? OwnerTypeOf(string? typeCode) =>
        string.IsNullOrWhiteSpace(typeCode) || string.Equals(typeCode, nameof(HealthCareType.UNDEFINED), StringComparison.OrdinalIgnoreCase) ? null : typeCode;
}

public sealed class EhealthProfileMemory
{
    private readonly ConcurrentDictionary<string, EhealthInfoDto> _items = new(StringComparer.OrdinalIgnoreCase);
    public EhealthInfoDto? Get(string identityUserId) => _items.TryGetValue(identityUserId, out var info) ? info : null;
    public void Set(string identityUserId, EhealthInfoDto info) => _items[identityUserId] = info;
}

public sealed class LaboratoryEhealthProfileResolver
{
    private readonly LisDbContext _db;

    public LaboratoryEhealthProfileResolver(LisDbContext db) => _db = db;

    public async Task<LaboratoryEhealthProfile> ResolveAsync(string employeeId, Guid profileId, Guid? typeId, CancellationToken ct = default)
    {
        var map = await ResolveManyAsync(new[] { (employeeId, profileId, typeId) }, ct);
        return map[(employeeId, profileId)];
    }

    public async Task<IReadOnlyDictionary<(string EmployeeId, Guid ProfileId), LaboratoryEhealthProfile>> ResolveManyAsync(
        IReadOnlyCollection<(string EmployeeId, Guid ProfileId, Guid? TypeId)> profiles, CancellationToken ct = default)
    {
        var result = new Dictionary<(string, Guid), LaboratoryEhealthProfile>();
        if (profiles.Count == 0) return result;

        var typeIds = profiles.Where(p => p.TypeId.HasValue).Select(p => p.TypeId!.Value.ToString()).Distinct().ToList();
        var enums = typeIds.Count == 0
            ? new List<CmnEnumRecord>()
            : await _db.EnumRecords.AsNoTracking()
                .Where(r => typeIds.Contains(r.Id) && r.EnumType == "EhealthRoles" && r.RecordState == RecordStates.Active)
                .ToListAsync(ct);
        var names = enums.Select(r => "EhealthRoles:" + r.Code).ToList();
        var settings = names.Count == 0
            ? new List<SysApplicationSetting>()
            : await _db.ApplicationSettings.AsNoTracking()
                .Where(s => s.Name != null && names.Contains(s.Name) && s.IsEnabled && s.RecordState == RecordStates.Active)
                .ToListAsync(ct);
        var settingByName = settings.GroupBy(s => s.Name ?? "", StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Value ?? "", StringComparer.OrdinalIgnoreCase);
        var enumById = enums.ToDictionary(r => r.Id, StringComparer.OrdinalIgnoreCase);

        var employeeIds = profiles.Select(p => p.EmployeeId).Where(id => !string.IsNullOrEmpty(id)).Distinct().ToList();
        var orgByEmployee = await _db.Employees.IgnoreQueryFilters().AsNoTracking()
            .Where(e => employeeIds.Contains(e.Id))
            .Select(e => new { e.Id, e.TenantId })
            .ToDictionaryAsync(e => e.Id, e => e.TenantId, ct);
        var ambient = _db.Tenant.TenantId;
        string OrganizationOf(string employeeId) =>
            !string.IsNullOrEmpty(ambient) ? ambient! : orgByEmployee.GetValueOrDefault(employeeId) ?? "";

        var organizations = profiles.Select(p => OrganizationOf(p.EmployeeId)).Where(id => !string.IsNullOrEmpty(id)).Distinct().ToList();
        var roleByProfile = profiles.ToDictionary(
            p => (p.EmployeeId, p.ProfileId),
            p => p.TypeId is { } typeId && enumById.TryGetValue(typeId.ToString(), out var record) && settingByName.TryGetValue("EhealthRoles:" + record.Code, out var role) ? role : "");
        var wantedEmployees = profiles.Where(p => !string.IsNullOrEmpty(roleByProfile[(p.EmployeeId, p.ProfileId)])).Select(p => p.EmployeeId).Distinct().ToList();
        var ehdEmployees = wantedEmployees.Count == 0 || organizations.Count == 0
            ? new List<EhdEmployee>()
            : await _db.EhdEmployees.IgnoreQueryFilters().AsNoTracking()
                .Where(e => organizations.Contains(e.OrganizationId)
                    && wantedEmployees.Contains(e.EmployeeId)
                    && e.EndDate == null
                    && e.Status == (int)EhealthEmployeeStatus.APPROVED
                    && e.RecordState == RecordStates.Active)
                .ToListAsync(ct);
        ehdEmployees = ehdEmployees.Where(e => e.OrganizationId == OrganizationOf(e.EmployeeId)).ToList();

        var ehdIds = ehdEmployees.Select(e => e.Id).ToList();
        var specialities = ehdIds.Count == 0
            ? new List<EhdSpeciality>()
            : await _db.EhdSpecialities.IgnoreQueryFilters().AsNoTracking()
                .Where(s => ehdIds.Contains(s.EntityId!) && s.SpecialityOfficio && s.RecordState == RecordStates.Active && organizations.Contains(s.OrganizationId))
                .ToListAsync(ct);
        specialities = specialities.Where(s =>
        {
            var owner = ehdEmployees.FirstOrDefault(e => e.Id == s.EntityId);
            return owner != null && s.OrganizationId == OrganizationOf(owner.EmployeeId);
        }).ToList();

        var codes = specialities.Select(s => s.SpecialityCode).Where(c => !string.IsNullOrEmpty(c)).Distinct().ToList();
        var dictionaries = codes.Count == 0
            ? new List<EhdDictionary>()
            : await _db.EhdDictionaries.AsNoTracking()
                .Where(d => d.Name == "SPECIALITY_TYPE" && d.RecordState == RecordStates.Active && d.Code != null && codes.Contains(d.Code))
                .ToListAsync(ct);
        var dictionaryByCode = dictionaries.GroupBy(d => d.Code ?? "", StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var settingsRows = organizations.Count == 0
            ? new List<(string TenantId, string? ClientId, string? LegalId)>()
            : (await _db.TenantSettings.IgnoreQueryFilters().AsNoTracking()
                .Where(t => organizations.Contains(t.TenantId))
                .Select(t => new { t.TenantId, t.EhealthClientId, t.EhealthLegalEntityId })
                .ToListAsync(ct))
                .Select(t => (TenantId: t.TenantId, ClientId: t.EhealthClientId, LegalId: t.EhealthLegalEntityId)).ToList();
        var orgEsoz = settingsRows.ToDictionary(t => t.TenantId, t => FirstGuid(t.ClientId, t.LegalId), StringComparer.OrdinalIgnoreCase);

        foreach (var profile in profiles)
        {
            var role = roleByProfile[(profile.EmployeeId, profile.ProfileId)];
            var typeCode = profile.TypeId is { } typeId && enumById.TryGetValue(typeId.ToString(), out var record) && !string.IsNullOrEmpty(role)
                ? LaboratoryEhealthProfile.TypeCodeOf(record.ValueType)
                : "";
            var organizationId = OrganizationOf(profile.EmployeeId);
            var employee = ehdEmployees.FirstOrDefault(e => e.EmployeeId == profile.EmployeeId && e.OrganizationId == organizationId && string.Equals(e.EmployeeTypeCode, role, StringComparison.OrdinalIgnoreCase));
            var speciality = employee == null ? null : specialities.FirstOrDefault(s => s.EntityId == employee.Id && s.OrganizationId == organizationId);
            EhdDictionary? dictionary = null;
            if (speciality?.SpecialityCode != null) dictionaryByCode.TryGetValue(speciality.SpecialityCode, out dictionary);
            result[(profile.EmployeeId, profile.ProfileId)] = new LaboratoryEhealthProfile
            {
                RoleName = role,
                TypeCode = typeCode,
                OwnerType = LaboratoryEhealthProfile.OwnerTypeOf(typeCode),
                EhealthEmployeeId = Parse(employee?.EhealthId),
                EhealthSpecialityId = Parse(dictionary?.Id),
                SpecialityCode = dictionary?.Code ?? speciality?.SpecialityCode,
                EhealthOrganizationId = orgEsoz.GetValueOrDefault(organizationId),
                EmployeeStatus = employee?.Status
            };
        }
        return result;
    }

    private static Guid? FirstGuid(string? clientId, string? legalId) => Parse(clientId) ?? Parse(legalId);

    private static Guid? Parse(string? value) => Guid.TryParse(value, out var id) && id != Guid.Empty ? id : null;
}
