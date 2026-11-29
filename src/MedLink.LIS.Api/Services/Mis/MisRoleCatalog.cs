using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using CoreRecordState = Core.Base.Data.RecordState;

namespace MedLink.LIS.Api.Services.Mis;

/// <summary>
/// Каталог ролей МІС у лабораторії та відповідність лабораторним ролям.
///
/// У МІС роль співробітника — це профіль: ehd_employee.employee_type_code -> cmn_enum_record (EhealthRoles)
/// -> sys_application_setting (EhealthRoles:{code}) -> sys_profile.type_id. Лабораторія дзеркалить ті самі рядки,
/// тому жодна роль не губиться, навіть якщо лабораторної відповідності немає.
/// </summary>
public sealed class MisRoleCatalog
{
    public const string EnumType = "EhealthRoles";
    public const string SettingPrefix = "EhealthRoles:";

    /// <summary>
    /// Відповідність коду ролі МІС лабораторній ролі. Використовується ЛИШЕ як типова роль,
    /// коли адміністратор не вибрав роль вручну; сам код МІС завжди зберігається окремим рядком.
    /// </summary>
    private static readonly Dictionary<string, string> DefaultLabRole = new(StringComparer.OrdinalIgnoreCase)
    {
        ["OWNER"] = LabRoles.Admin,
        ["ADMIN"] = LabRoles.Admin,
        ["MED_ADMIN"] = LabRoles.Admin,
        ["MED_COORDINATOR"] = LabRoles.Admin,
        ["SPECIALIST"] = LabRoles.Doctor,
        ["LABORANT"] = LabRoles.Technician,
        ["RECEPTIONIST"] = LabRoles.Registrar,
        ["ASSISTANT"] = LabRoles.SeniorNurse,
        ["HR"] = LabRoles.Financier
    };

    /// <summary>
    /// Лабораторна роль → код cmn_enum_record (enum_type = EhealthRoles).
    /// Сам код має вигляд eHealth_*; роль ЄСОЗ EhealthSignService бере зі значення
    /// sys_application_setting 'EhealthRoles:{code}' (ADMIN, SPECIALIST, …).
    /// </summary>
    private static readonly Dictionary<string, string> LabRoleToEhealthCode = new(StringComparer.OrdinalIgnoreCase)
    {
        [LabRoles.Admin] = "eHealth_Admin_Outpatient",
        [LabRoles.Doctor] = "eHealth_Specialist",
        [LabRoles.Pathologist] = "eHealth_Specialist",
        [LabRoles.Technician] = "eHealth_Assistant",
        [LabRoles.Histotechnician] = "eHealth_Assistant",
        [LabRoles.Phlebotomist] = "eHealth_Assistant",
        [LabRoles.SeniorNurse] = "eHealth_Assistant",
        [LabRoles.Courier] = "eHealth_Assistant",
        [LabRoles.LogisticsMan] = "eHealth_Assistant",
        [LabRoles.Registrar] = "eHealth_Receptionist_Outpatient",
        [LabRoles.PathologyRegistrar] = "eHealth_Receptionist_Outpatient",
        [LabRoles.Financier] = "eHealth_HR_Outpatient",
        // ролі лінії feedback-tanko: клінічні — як лікар-лаборант, аудитор — як немедичний (фінансист)
        [LabRoles.LabHead] = "eHealth_Specialist",
        [LabRoles.QualityManager] = "eHealth_Specialist",
        [LabRoles.Bacteriologist] = "eHealth_Specialist",
        [LabRoles.Auditor] = "eHealth_HR_Outpatient"
    };

    /// <summary>Код eHealth-ролі для лабораторної ролі; порожньо, якщо відповідності немає.</summary>
    public static string EhealthCodeFor(string? labRole) =>
        labRole != null && LabRoleToEhealthCode.TryGetValue(labRole.Trim(), out var code) ? code : "";

    /// <summary>
    /// Прив'язує профілі лабораторії до ролей eHealth: sys_profile.type_id → cmn_enum_record (EhealthRoles).
    /// Ідемпотентно за назвою профілю; рядок enum-запису створюється тим самим шляхом, що й каталог ролей.
    /// </summary>
    public async Task<int> EnsureProfileTypesAsync(IEnumerable<string> labRoles, CancellationToken cancellationToken = default)
    {
        var roles = (labRoles ?? Array.Empty<string>())
            .Where(role => !string.IsNullOrWhiteSpace(role))
            .Select(role => role.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (roles.Count == 0) return 0;

        await EnsureRolesAsync(roles.Select(role => new MisRoleRow { Code = EhealthCodeFor(role), Caption = role }), cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);

        var codes = roles.Select(EhealthCodeFor).Where(code => code.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var enumByCode = (await _db.EnumRecords.AsNoTracking()
            .Where(r => r.EnumType == EnumType && codes.Contains(r.Code) && r.RecordState == RecordStates.Active)
            .ToListAsync(cancellationToken))
            .GroupBy(r => r.Code, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);

        var profiles = await (
            from link in _db.ProfileRoles!.AsNoTracking()
            join role in _db.Roles!.AsNoTracking() on link.RoleId equals role.Id
            where link.RecordState == CoreRecordState.Active && role.RecordState == CoreRecordState.Active
            select new { link.ProfileId, role.Caption }).ToListAsync(cancellationToken);

        var seed = Data.Seed.RightsSeedHelper.Security;
        var captionToRole = seed.LabRoles.ToDictionary(r => r.Caption, r => r.Code, StringComparer.OrdinalIgnoreCase);
        foreach (var labRole in seed.LabRoles)
            foreach (var former in labRole.FormerCaptions ?? new List<string>())
                if (!captionToRole.ContainsKey(former)) captionToRole[former] = labRole.Code;
        var profileCode = profiles
            .Where(row => row.Caption != null && captionToRole.ContainsKey(row.Caption))
            .GroupBy(row => row.ProfileId)
            .ToDictionary(g => g.Key, g => captionToRole[g.First().Caption!]);
        if (profileCode.Count == 0) return 0;

        var byId = (await _db.SecurityProfiles!.Where(p => profileCode.Keys.Contains(p.Id)).ToListAsync(cancellationToken))
            .ToDictionary(p => p.Id);
        var updated = 0;
        foreach (var pair in profileCode)
        {
            if (!enumByCode.TryGetValue(EhealthCodeFor(pair.Value), out var typeId)) continue;
            if (!Guid.TryParse(typeId, out var parsed) || !byId.TryGetValue(pair.Key, out var profile)) continue;
            if (profile.TypeId == parsed) continue;
            profile.TypeId = parsed;
            updated++;
        }
        if (updated > 0) await _db.SaveChangesAsync(cancellationToken);
        return updated;
    }

    private readonly LisDbContext _db;
    private readonly ILogger<MisRoleCatalog> _logger;

    public MisRoleCatalog(LisDbContext db, ILogger<MisRoleCatalog> logger)
    {
        _db = db;
        _logger = logger;
    }

    /// <summary>Лабораторна роль за кодами МІС; перший знайомий код виграє, інакше null.</summary>
    public static string? DefaultLaboratoryRole(IEnumerable<MisRoleRow>? roles) =>
        roles?.Select(row => row.Code).Where(code => !string.IsNullOrWhiteSpace(code))
            .Select(code => DefaultLabRole.TryGetValue(code, out var lab) ? lab : null)
            .FirstOrDefault(lab => lab != null);

    /// <summary>
    /// Дзеркалить ролі МІС у каталог лабораторії: cmn_enum_record (EhealthRoles), sys_application_setting
    /// (EhealthRoles:{code}) і sys_profile за типом enum-запису. Ідемпотентно за кодом.
    /// </summary>
    public async Task<int> EnsureRolesAsync(IEnumerable<MisRoleRow>? roles, CancellationToken cancellationToken = default)
    {
        var rows = (roles ?? Array.Empty<MisRoleRow>())
            .Where(row => !string.IsNullOrWhiteSpace(row.Code))
            .GroupBy(row => row.Code.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();
        if (rows.Count == 0) return 0;

        var codes = rows.Select(row => row.Code.Trim()).ToList();
        var known = _db.EnumRecords.Local.Where(r => r.EnumType == EnumType && codes.Contains(r.Code)).ToList();
        known.AddRange(await _db.EnumRecords
            .Where(r => r.EnumType == EnumType && codes.Contains(r.Code) && !known.Select(k => k.Id).Contains(r.Id))
            .ToListAsync(cancellationToken));
        var byCode = known.GroupBy(r => r.Code, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var added = 0;
        foreach (var row in rows)
        {
            var code = row.Code.Trim();
            if (!byCode.TryGetValue(code, out var record))
            {
                var id = Guid.TryParse(row.Id, out var parsed) && !await _db.EnumRecords.AnyAsync(r => r.Id == row.Id, cancellationToken)
                    ? row.Id
                    : Guid.NewGuid().ToString();
                record = new CmnEnumRecord
                {
                    Id = id,
                    Code = code,
                    Caption = string.IsNullOrWhiteSpace(row.Caption) ? code : row.Caption.Trim(),
                    EnumType = EnumType,
                    ValueType = 0,
                    RecordState = RecordStates.Active
                };
                _db.EnumRecords.Add(record);
                byCode[code] = record;
                added++;
                if (!DefaultLabRole.ContainsKey(code))
                    _logger.LogWarning("МІС: невідомий код ролі {RoleCode}; рядок ролі збережено без типової лабораторної ролі", code);
            }
            else
            {
                record.RecordState = RecordStates.Active;
                if (!string.IsNullOrWhiteSpace(row.Caption) && string.IsNullOrWhiteSpace(record.Caption)) record.Caption = row.Caption.Trim();
            }

            var settingName = SettingPrefix + code;
            var setting = _db.ApplicationSettings.Local.FirstOrDefault(s => string.Equals(s.Name, settingName, StringComparison.OrdinalIgnoreCase))
                ?? await _db.ApplicationSettings.FirstOrDefaultAsync(s => s.Name == settingName, cancellationToken);
            if (setting == null)
            {
                _db.ApplicationSettings.Add(new SysApplicationSetting
                {
                    Id = Infrastructure.DeterministicGuid.For(settingName),
                    Name = settingName,
                    Caption = record.Caption,
                    Value = row.EhealthType ?? code,
                    IsEnabled = true,
                    RecordState = RecordStates.Active
                });
            }
            else
            {
                setting.RecordState = RecordStates.Active;
                setting.IsEnabled = true;
                if (!string.IsNullOrWhiteSpace(row.EhealthType)) setting.Value = row.EhealthType;
            }

            var caption = record.Caption ?? code;
            var knownProfile = _db.SecurityProfiles!.Local.Any(p => string.Equals(p.Caption, caption, StringComparison.Ordinal))
                || await _db.SecurityProfiles!.AnyAsync(p => p.Caption == caption, cancellationToken);
            var profile = knownProfile ? null : Data.Seed.RightsSeedHelper.CreateProfileIfAbsent(_db, caption);
            if (profile != null && Guid.TryParse(record.Id, out var profileTypeId)) profile.TypeId = profileTypeId;
        }
        return added;
    }
}
