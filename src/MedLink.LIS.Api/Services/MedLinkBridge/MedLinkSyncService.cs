// Проєкції MedLink у таблицях ЛІС: при вході працівник МІС стає співробітником лабораторії своєї організації
// (за моделлю ЛІС: особа, членство, профілі безпеки, ролі), картка пацієнта МІС стає ord_patient з тим самим id.
// Записи в схему МІС не виконуються. Увімкнено лише за Lab:MedLink:Enabled=true; інакше всі методи нічого не роблять.
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using CoreRecordState = Core.Base.Data.RecordState;

namespace MedLink.LIS.Api.Services.MedLinkBridge;

public sealed class MedLinkSyncService
{
    private readonly LisDbContext _db;
    private readonly IMedLinkDirectory _directory;
    private readonly MedLinkOptions _options;
    private readonly ILogger<MedLinkSyncService> _logger;

    public MedLinkSyncService(LisDbContext db, IMedLinkDirectory directory, IOptions<MedLinkOptions> options, ILogger<MedLinkSyncService> logger)
    {
        _db = db; _directory = directory; _options = options.Value; _logger = logger;
    }

    public bool Enabled => _directory.Enabled;

    /// <summary>
    /// Ролі ЛІС за профілями МІС: профіль лабораторії (назва однієї з 16 ролей ЛІС у sys_profile) — своя роль;
    /// інші профілі MedLink — за Lab:MedLink:ProfileRoles; жодного збігу — роль за замовчуванням. Усі відповідні профілі дають окремі ролі.
    /// </summary>
    internal List<string> RolesFor(IEnumerable<MedLinkProfile> profiles)
    {
        var roles = new List<string>();
        foreach (var caption in profiles.Select(p => p.Caption?.Trim()).Where(c => !string.IsNullOrEmpty(c)))
        {
            var own = RightsSeedHelper.Security.ForCaption(caption!)?.Code;
            if (own != null && LabRoles.All.Contains(own)) roles.Add(own);
            else if (_options.ProfileRoles.TryGetValue(caption!, out var mapped) && LabRoles.All.Contains(mapped)) roles.Add(mapped);
        }
        if (roles.Count == 0 && _options.DefaultLabRole != null && LabRoles.All.Contains(_options.DefaultLabRole)) roles.Add(_options.DefaultLabRole);
        return LabRoles.Ordered(roles.Distinct());
    }

    /// <summary>
    /// Викликається перед вибором профілю. Недоступність МІС не блокує вхід користувачів лабораторії, що вже мають проєкцію.
    /// Працівники організацій, для яких лабораторію не підключено (немає організації в ЛІС), пропускаються.
    /// </summary>
    public async Task SyncUserAsync(string identityUserId, CancellationToken ct = default)
    {
        if (!_directory.Enabled || string.IsNullOrWhiteSpace(identityUserId)) return;
        MedLinkPerson? person;
        IReadOnlyList<MedLinkEmployee> employees;
        IReadOnlyList<MedLinkProfile> profiles;
        try
        {
            person = await _directory.PersonByIdentityUserAsync(identityUserId, ct);
            if (person == null) return;
            employees = await _directory.EmployeesOfPersonAsync(person.Id, identityUserId, ct);
            profiles = await _directory.ProfilesOfEmployeesAsync(employees.Select(e => e.Id).ToList(), ct);
        }
        catch (Exception ex) when (ex is NpgsqlException or TimeoutException)
        {
            _logger.LogWarning(ex, "МІС недоступна, працівника {IdentityUserId} не оновлено", identityUserId);
            return;
        }

        var tenants = await _db.RunAsTenantEnumerationAsync(() => _db.Tenants.AsNoTracking().Select(t => t.Id).ToListAsync(ct), ct);
        foreach (var employee in employees.Where(e => tenants.Contains(e.OrganizationId)))
        {
            var roles = RolesFor(profiles.Where(p => p.UserId == employee.Id));
            await _db.RunAsTenantAsync(employee.OrganizationId, () => UpsertEmployeeAsync(person, employee, roles, ct), ct);
        }
    }

    private async Task UpsertEmployeeAsync(MedLinkPerson person, MedLinkEmployee employee, List<string> roles, CancellationToken ct)
    {
        var caption = CmnPerson.BuildCaption(person.LastName, person.Name, person.MiddleName);
        var current = await _db.Employees.Include(e => e.LabSettings).FirstOrDefaultAsync(e => e.Id == employee.Id, ct);
        if (current == null && roles.Count == 0)
        {
            _logger.LogInformation("Працівнику МІС {EmployeeId} не призначено роль лабораторії", employee.Id);
            return;
        }

        var local = await _db.Persons.FirstOrDefaultAsync(p => p.Id == person.Id, ct);
        if (local == null)
        {
            local = new CmnPerson { Id = person.Id };
            _db.Persons.Add(local);
        }
        local.LastName = person.LastName; local.Name = person.Name; local.MiddleName = person.MiddleName; local.Birthday = person.Birthday; local.Phone = person.Phone; local.Email = person.Email;
        local.Ipn = person.Ipn; local.UserId = person.UserId; local.Caption = caption;

        if (employee.DepartmentId != null && !await _db.Divisions.AnyAsync(d => d.Id == employee.DepartmentId, ct))
            _db.Divisions.Add(new TnDivision
            {
                Id = employee.DepartmentId, Name = employee.DepartmentName ?? "Підрозділ MedLink", Code = "ML-" + employee.DepartmentId[..6], Type = DivisionTypes.Clinical,
                DepartmentTypeId = await _db.EnumRecordIdAsync("DepartmentType", OrgDictionaryService.DepartmentTypeCodeFor(DivisionTypes.Clinical))
            });

        if (current != null)
        {
            current.Caption = caption; current.DepartmentId = employee.DepartmentId;
            // Профілі, додані працівнику в MedLink, доповнюють його ролі в лабораторії; зняті вручну в ЛІС ролі тут не повертаються лише без профілю.
            if (roles.Count > 0)
            {
                if (current.LabSettings == null)
                    current.LabSettings = new LabEmployeeSettings { EmployeeId = current.Id, LabRoles = roles, IsActive = true };
                else if (roles.Except(current.LabSettings.LabRoles).Any())
                    current.LabSettings.LabRoles = LabRoles.Ordered(current.LabSettings.LabRoles.Union(roles));
                await RightsSeedHelper.SetLabSecurityProfilesAsync(_db, current.Id, current.LabSettings.LabRoles);
            }
            await _db.SaveChangesAsync(ct);
            return;
        }

        var positionTypeIds = new List<string>();
        foreach (var code in roles.Select(OrgDictionaryService.PositionTypeCodeFor).Distinct()) positionTypeIds.Add(await _db.EnumRecordIdAsync("OrgPositionType", code));
        var added = new OrgEmployee
        {
            Id = employee.Id, PersonId = person.Id, Caption = caption, TenantId = employee.OrganizationId, DepartmentId = employee.DepartmentId,
            PositionTypeIds = positionTypeIds, WorkingStartDate = DateTime.UtcNow.Date,
            Membership = new IdMembership { Id = employee.Id, TenantId = employee.OrganizationId, UserId = person.Id, RoleIds = await MembershipRoleIdsAsync(roles), IsActive = true },
            LabSettings = new LabEmployeeSettings { EmployeeId = employee.Id, LabRoles = roles, IsActive = true }
        };
        _db.Employees.Add(added);
        await RightsSeedHelper.SetLabSecurityProfilesAsync(_db, employee.Id, roles);
        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("Працівника МІС {EmployeeId} додано до лабораторії з ролями {Roles}", employee.Id, string.Join(", ", roles));
    }

    private async Task<List<Guid>> MembershipRoleIdsAsync(IEnumerable<string> labRoles)
    {
        var ids = new List<Guid>();
        foreach (var labRole in labRoles)
        {
            var caption = RightsSeedHelper.Security.ForRole(labRole)?.Caption ?? throw new InvalidOperationException($"Роль {labRole}: заголовок профілю не знайдено");
            var profileId = await _db.SecurityProfiles!.AsNoTracking().Where(p => p.Caption == caption && p.RecordState == CoreRecordState.Active).Select(p => p.Id).SingleAsync();
            var roleIds = await _db.ProfileRoles!.AsNoTracking().Where(pr => pr.ProfileId == profileId && pr.RecordState == CoreRecordState.Active).Select(pr => pr.RoleId).ToListAsync();
            ids.Add(roleIds.Count == 1 ? roleIds[0] : throw new InvalidOperationException($"Роль {labRole}: у профілі «{caption}» ролей {roleIds.Count}, очікувалась одна"));
        }
        return ids;
    }

    /// <summary>Пацієнт МІС → ord_patient з тим самим id (за направленням, що надійшло, або вибором у реєстрації). Відсутній у МІС — ігнорується: далі спрацює звичайна перевірка.</summary>
    public async Task EnsurePatientAsync(string? cardId, CancellationToken ct = default)
    {
        if (!_directory.Enabled || !Guid.TryParse(cardId, out _)) return;
        if (await _db.Patients.AnyAsync(p => p.Id == cardId, ct)) return;
        await ImportPatientAsync(cardId!, ct);
    }

    /// <summary>Повторний виклик оновлює дані. Картка іншої організації — 409.</summary>
    public async Task<OrdPatient?> ImportPatientAsync(string cardId, CancellationToken ct = default)
    {
        // Спільна база: картка MedLink і є ord_patient, копіювати нічого.
        if (_directory.Shared) return await _db.Patients.FirstOrDefaultAsync(p => p.Id == cardId, ct);
        var card = await _directory.PatientAsync(cardId, ct);
        if (card == null) return null;
        var tenantId = TenantIds.Require(_db.CurrentTenantId);
        if (card.OrganizationId != tenantId) throw new ConflictException("Картка пацієнта належить іншій організації");
        var person = await _directory.PersonAsync(card.PersonId, ct);
        var patient = await _db.Patients.FirstOrDefaultAsync(p => p.Id == cardId, ct);
        if (patient == null)
        {
            patient = new OrdPatient { Id = cardId, TenantId = tenantId };
            _db.Patients.Add(patient);
        }
        patient.LastName = person?.LastName; patient.Name = person?.Name; patient.MiddleName = person?.MiddleName; patient.Birthday = card.Birthday ?? person?.Birthday; patient.Phone = person?.Phone ?? card.Phone; patient.Sex = card.Sex;
        patient.Email = person?.Email; patient.Ipn = person?.Ipn; patient.Caption = CmnPerson.BuildCaption(person?.LastName, person?.Name, person?.MiddleName);
        patient.LastNameLatin = MedLink.LIS.Core.Common.TransliterationKmu2010.ToLatin(patient.LastName ?? ""); patient.FirstNameLatin = MedLink.LIS.Core.Common.TransliterationKmu2010.ToLatin(patient.Name ?? "");
        await _db.SaveChangesAsync(ct);
        return patient;
    }
}
