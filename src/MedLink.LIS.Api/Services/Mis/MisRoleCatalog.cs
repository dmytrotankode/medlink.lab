using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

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
        // Local потрібен для повторного імпорту в одному контексті: щойно додані ролі ще не в базі.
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
                // Ідентифікатор МІС зберігаємо, коли він є GUID: такі самі рядки в обох системах.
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
            // Повторний імпорт в одному контексті: рядок міг бути доданий цим же запитом, тому спершу — у відстежуваних.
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

            // Профіль із тією самою назвою, як у ролі МІС: так із ролі можна вивести профіль користувача.
            // TypeId у лабораторній сутності Profile не мапиться, тому зв'язок тримаємо за назвою.
            // Перевіряємо й додані в цьому ж контексті рядки, інакше повторний виклик створив би дубль
            // і наступний SingleOrDefault у сідері впав би на «більше одного елемента».
            var caption = record.Caption ?? code;
            var knownProfile = _db.SecurityProfiles!.Local.Any(p => string.Equals(p.Caption, caption, StringComparison.Ordinal))
                || await _db.SecurityProfiles!.AnyAsync(p => p.Caption == caption, cancellationToken);
            if (!knownProfile) Data.Seed.RightsSeedHelper.CreateProfileIfAbsent(_db, caption);
        }
        return added;
    }
}
