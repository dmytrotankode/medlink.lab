using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Localization;
using MedLink.LIS.Api.Services.Ehealth;
using MedLink.LIS.Api.Services.Identity;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Mis;

public sealed record EmployeeImportResult(string EmployeeId, string? EhealthId, string? UserId, string? Note = null);

/// <summary>Результат прив'язки облікового запису власника: user_id і, за потреби, українське пояснення.</summary>
public sealed record OwnerAccountResult(string? UserId, string? Note);

public sealed class EmployeeImportService
{
    public static string LoginIsRequired => ApiText.GlobalAdmin.ValidationLoginRequired;
    private readonly LisDbContext _db;
    private readonly IMisDirectory _directory;
    private readonly IIdentityAccountDirectory _identity;
    private readonly ICurrentEmployee _current;
    private readonly OrgDictionaryService _employees;
    private readonly MisRoleCatalog _roleCatalog;
    private readonly EmployeeProfileReader _profileReader;
    private readonly ILogger<EmployeeImportService> _logger;

    public EmployeeImportService(LisDbContext db, IMisDirectory directory, IIdentityAccountDirectory identity, ICurrentEmployee current, OrgDictionaryService employees, MisRoleCatalog roleCatalog, EmployeeProfileReader profileReader, ILogger<EmployeeImportService> logger)
    {
        _db = db;
        _directory = directory;
        _identity = identity;
        _current = current;
        _employees = employees;
        _roleCatalog = roleCatalog;
        _profileReader = profileReader;
        _logger = logger;
    }

    public async Task<IReadOnlyList<MisEmployeeSummary>> ListAsync(string organizationId, CancellationToken cancellationToken = default)
    {
        await RequireOrganizationAsync(organizationId, cancellationToken);
        var baseUrl = await MisBaseAddress.ForOrganizationAsync(_db, organizationId, cancellationToken);
        var fromMis = await _directory.EmployeesWithoutAccountAsync(organizationId, baseUrl, cancellationToken);
        var local = await _db.RunAsTenantAsync(organizationId, () => _db.Employees.AsNoTracking()
            .Where(e => e.OrganizationId == organizationId && e.RecordState == RecordStates.Active)
            .Select(e => new
            {
                e.Id, e.Caption, e.PersonId,
                Department = e.DepartmentId,
                UserId = e.Person != null ? e.Person.UserId : null,
                Roles = e.LabSettings != null && e.LabSettings.IsActive ? e.LabSettings.LabRoles : new List<string>()
            })
            .ToListAsync(cancellationToken), cancellationToken);
        var ownerPersonIds = await _db.RunAsTenantAsync(organizationId, async () =>
        {
            var ownerIds = await _db.EhdOrganizations.AsNoTracking()
                .Where(c => c.OrganizationId == organizationId && c.RecordState == RecordStates.Active && c.OwnerId != "")
                .Select(c => c.OwnerId)
                .ToListAsync(cancellationToken);
            if (ownerIds.Count == 0) return new List<string>();
            return await _db.EhdPersons.AsNoTracking()
                .Where(p => ownerIds.Contains(p.Id) && p.RecordState == RecordStates.Active && p.EntityId != null)
                .Select(p => p.EntityId!)
                .ToListAsync(cancellationToken);
        }, cancellationToken);
        var owners = ownerPersonIds.Count == 0
            ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            : await _db.RunAsTenantAsync(organizationId, async () =>
            {
                var ids = await _db.Employees.AsNoTracking()
                    .Where(e => e.OrganizationId == organizationId && e.RecordState == RecordStates.Active && ownerPersonIds.Contains(e.PersonId))
                    .Select(e => e.Id)
                    .ToListAsync(cancellationToken);
                return ids.ToHashSet(StringComparer.OrdinalIgnoreCase);
            }, cancellationToken);
        if (owners.Count == 0)
        {
            var legacy = await _db.RunAsTenantAsync(organizationId, () => _db.EhdEmployees.AsNoTracking()
                .Where(e => e.OrganizationId == organizationId && e.RecordState == RecordStates.Active && e.EmployeeTypeCode == LegacyOwnerTypeCode)
                .Select(e => e.EmployeeId)
                .ToListAsync(cancellationToken), cancellationToken);
            owners = legacy.ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        var departmentNames = await _db.RunAsTenantAsync(organizationId, () => _db.Divisions.AsNoTracking()
            .Select(d => new { d.Id, d.Name })
            .ToDictionaryAsync(d => d.Id, d => d.Name, cancellationToken), cancellationToken);

        var byId = new Dictionary<string, MisEmployeeSummary>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in fromMis)
            byId[row.Id] = new MisEmployeeSummary
            {
                Id = row.Id, Name = row.Name, Department = row.Department, EhealthId = row.EhealthId,
                EmployeeTypeCode = row.EmployeeTypeCode, UserIdIsEmpty = row.UserIdIsEmpty, HasAccount = !row.UserIdIsEmpty
            };
        foreach (var row in local.Where(row => owners.Contains(row.Id) || row.Roles.Count == 0))        {
            var hasAccount = !MisJson.UserIdEmpty(row.UserId);
            var roles = LabRoles.Ordered(row.Roles);
            var isOwner = owners.Contains(row.Id);
            if (byId.TryGetValue(row.Id, out var existing))
            {
                existing.HasAccount = existing.HasAccount || hasAccount;
                existing.UserIdIsEmpty = !existing.HasAccount;
                if (existing.LabRoles.Count == 0) existing.LabRoles = roles;
                existing.IsOwner = existing.IsOwner || isOwner;
                continue;
            }
            var departmentName = row.Department != null && departmentNames.TryGetValue(row.Department, out var name) ? name : null;
            byId[row.Id] = new MisEmployeeSummary
            {
                Id = row.Id, Name = row.Caption, Department = departmentName,
                UserIdIsEmpty = !hasAccount, HasAccount = hasAccount,
                LabRoles = roles, IsOwner = isOwner
            };
        }

        var summaries = byId.Values.ToList();
        await EnrichAsync(organizationId, summaries, cancellationToken);
        return summaries;
    }

    /// <summary>
    /// Доповнює рядки тим, що лабораторія вже знає: коди, назви й eHealth-типи ролей МІС, усі спеціальності
    /// з ознакою основної і логін облікового запису. Ролі, спеціальності й облікові записи читаються пакетно
    /// на весь список; логін запитується в сервера ідентифікації окремо для кожного user_id.
    /// </summary>
    private async Task EnrichAsync(string organizationId, List<MisEmployeeSummary> rows, CancellationToken cancellationToken)
    {
        if (rows.Count == 0) return;
        var ids = rows.Select(row => row.Id).ToList();
        var profiles = await _profileReader.ReadAsync(organizationId, ids, cancellationToken);

        var userIds = await _db.RunAsTenantAsync(organizationId, () => _db.Employees.AsNoTracking()
            .Where(e => ids.Contains(e.Id) && e.OrganizationId == organizationId)
            .Select(e => new { e.Id, UserId = e.Person != null ? e.Person.UserId : null })
            .ToListAsync(cancellationToken), cancellationToken);
        var userIdByEmployee = userIds
            .Where(row => !MisJson.UserIdEmpty(row.UserId))
            .ToDictionary(row => row.Id, row => row.UserId!.Trim(), StringComparer.OrdinalIgnoreCase);
        var logins = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var userId in userIdByEmployee.Values.Distinct(StringComparer.OrdinalIgnoreCase))
            logins[userId] = await _identity.LoginOfAsync(userId, cancellationToken);

        foreach (var row in rows)
        {
            var roles = profiles.Roles.GetValueOrDefault(row.Id);
            if (roles != null && roles.Count > 0)
            {
                row.MisRoles = roles;
                row.MisRoleCodes = roles.Select(item => item.Code).ToList();
                row.MisRoleCaptions = roles.Select(item => item.Caption).ToList();
                if (string.IsNullOrWhiteSpace(row.EmployeeTypeCode)) row.EmployeeTypeCode = roles[0].Code;
            }
            var specialities = profiles.Specialities.GetValueOrDefault(row.Id);
            if (specialities != null && specialities.Count > 0)
            {
                row.MisSpecialities = specialities;
                row.MainSpeciality = specialities[0].Caption;
            }
            if (userIdByEmployee.TryGetValue(row.Id, out var userId)) row.Login = logins.GetValueOrDefault(userId);
        }
    }

    public async Task<EmployeeImportResult> ImportAsync(string organizationId, string employeeId, string? identityLogin, string? identityPassword, string? labRole, CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(labRole) && !LabRoles.All.Contains(labRole))
            throw ValidationException.Field("labRole", ApiText.Format("GlobalAdmin.Validation.LabRole", string.Join(", ", LabRoles.All)));
        await RequireOrganizationAsync(organizationId, cancellationToken);
        if (Guid.TryParse(_current.EmployeeId, out _)) _db.CurrentUserId = _current.EmployeeId;
        var existingUserId = await _db.RunAsTenantAsync(organizationId, () => _db.Employees.AsNoTracking()
            .Where(e => e.Id == employeeId).Select(e => e.Person!.UserId).FirstOrDefaultAsync(cancellationToken), cancellationToken);
        var baseUrl = await MisBaseAddress.ForOrganizationAsync(_db, organizationId, cancellationToken);
        var bundle = await _directory.EmployeeAsync(organizationId, employeeId, baseUrl, cancellationToken);
        var exists = existingUserId != null || await _db.RunAsTenantAsync(organizationId, () => _db.Employees.AnyAsync(e => e.Id == employeeId, cancellationToken), cancellationToken);
        if (!exists && (bundle == null || string.IsNullOrWhiteSpace(bundle.EhdEmployee.EhealthId)))
            throw new NotFoundException(ApiText.GlobalAdmin.ValidationEmployeeNotFound);

        if (bundle != null) await _roleCatalog.EnsureRolesAsync(bundle.Roles, cancellationToken);
        if (string.IsNullOrWhiteSpace(labRole)) labRole = MisRoleCatalog.DefaultLaboratoryRole(bundle?.Roles) ?? LabRoles.Technician;
        _logger.LogInformation("МІС: працівнику {EmployeeId} призначено лабораторну роль {LabRole} (ролі МІС: {MisRoleCodes})",
            employeeId, labRole, string.Join(",", bundle?.Roles?.Select(row => row.Code) ?? Array.Empty<string>()));

        var misUserId = bundle?.Person.UserId;
        var userId = !MisJson.UserIdEmpty(existingUserId) ? existingUserId : (!MisJson.UserIdEmpty(misUserId) ? misUserId : null);
        var requestedLogin = identityLogin?.Trim() ?? "";
        string? loginNote = null;
        if (userId != null && requestedLogin.Length > 0)
        {
            var existingLogin = await _identity.LoginOfAsync(userId, cancellationToken);
            if (string.IsNullOrEmpty(existingLogin)) loginNote = OwnerLoginUnknown;
            else if (!string.Equals(existingLogin, requestedLogin, StringComparison.OrdinalIgnoreCase)) loginNote = OwnerExistingLogin(existingLogin);
        }
        if (userId == null)
        {
            var login = requestedLogin;
            if (login.Length == 0) throw ValidationException.Field("identityLogin", LoginIsRequired);
            var subject = await _db.RunAsTenantAsync(organizationId, async () =>
            {
                var requisites = await _db.Requisites.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
                var tenantName = await _db.Tenants.AsNoTracking().Where(t => t.Id == organizationId).Select(t => t.Name).FirstOrDefaultAsync(cancellationToken);
                return (Edrpou: requisites?.Edrpou?.Trim(), requisites?.LegalName, requisites?.Email, TenantName: tenantName);
            }, cancellationToken);
            if (string.IsNullOrEmpty(subject.Edrpou))
                throw ValidationException.Field("identityLogin", ApiText.GlobalAdmin.ValidationEdrpouMissing);
            var draftPerson = bundle?.Person;
            var link = await _identity.EnsureAsync(new IdentityAccountDraft(
                login, identityPassword, draftPerson?.Email, draftPerson?.Phone, draftPerson?.Name, draftPerson?.LastName, draftPerson?.MiddleName,
                subject.Edrpou, string.IsNullOrWhiteSpace(subject.LegalName) ? subject.TenantName ?? subject.Edrpou : subject.LegalName, subject.Email), cancellationToken);
            userId = link.UserId;
        }

        if (exists)
        {
            return await _db.RunAsTenantAsync(organizationId, async () =>
            {
                var employee = await _db.Employees.Include(e => e.Membership).FirstAsync(e => e.Id == employeeId, cancellationToken);
                if (employee.Person != null && MisJson.UserIdEmpty(employee.Person.UserId)) employee.Person.UserId = userId;
                employee.RecordState = RecordStates.Active;
                await _employees.ApplyLaboratoryRoleAsync(employee, employee.Person!, labRole);
                var ehd = await _db.EhdEmployees.Where(e => e.EmployeeId == employeeId).Select(e => e.EhealthId).FirstOrDefaultAsync(cancellationToken);
                await _db.SaveChangesAsync(cancellationToken);
                return new EmployeeImportResult(employeeId, ehd ?? bundle?.EhdEmployee.EhealthId, employee.Person?.UserId, loginNote);
            }, cancellationToken);
        }

        var person = bundle!.Person;
        person.Id = string.IsNullOrEmpty(person.Id) ? Guid.NewGuid().ToString() : person.Id;
        person.UserId = userId;

        return await _db.RunAsTenantAsync(organizationId, async () =>
        {
            if (!string.IsNullOrEmpty(person.GenderId) && !await _db.EnumRecords.AnyAsync(r => r.Id == person.GenderId, cancellationToken))
                person.GenderId = null;

            var personEntity = new CmnPerson
            {
                Id = person.Id, LastName = person.LastName, Name = person.Name, MiddleName = person.MiddleName, Birthday = person.Birthday,
                GenderId = person.GenderId, Ipn = person.Ipn, NoIpn = person.NoIpn, Phone = person.Phone, Email = person.Email,
                Location = person.Location, Caption = person.Caption ?? CmnPerson.BuildCaption(person.LastName, person.Name, person.MiddleName),
                UserId = person.UserId, RecordState = RecordStates.Active
            };
            _db.Persons.Add(personEntity);
            var departmentIds = await _db.Divisions.AsNoTracking().Select(d => d.Id).ToListAsync(cancellationToken);
            var departmentId = !string.IsNullOrEmpty(bundle.Employee.DepartmentId) && departmentIds.Contains(bundle.Employee.DepartmentId) ? bundle.Employee.DepartmentId : null;
            var employee = new OrgEmployee
            {
                Id = employeeId,
                Caption = bundle.Employee.Caption ?? personEntity.Caption,
                PersonId = personEntity.Id,
                Person = personEntity,
                TenantId = organizationId,
                OrganizationId = organizationId,
                DepartmentId = departmentId,
                WorkingStartDate = bundle.Employee.WorkingStartDate ?? DateTime.UtcNow.Date,
                RecordState = RecordStates.Active
            };
            _db.Employees.Add(employee);
            await _employees.ApplyLaboratoryRoleAsync(employee, personEntity, labRole);

            if (bundle.Party != null && !string.IsNullOrEmpty(bundle.Party.Id))
            {
                _db.EhdPersons.Add(new EhdPerson
                {
                    Id = bundle.Party.Id, Caption = bundle.Party.Caption, FirstName = bundle.Party.FirstName, LastName = bundle.Party.LastName,
                    SecondName = bundle.Party.SecondName, BirthDate = bundle.Party.BirthDate, GenderCode = bundle.Party.GenderCode, TaxId = bundle.Party.TaxId,
                    Email = bundle.Party.Email, PersonRequestStatus = bundle.Party.PersonRequestStatus, EhealthId = bundle.Party.EhealthId,
                    OrganizationId = organizationId, Discriminator = bundle.Party.Discriminator ?? "EhealthEmployeeParty", EntityId = bundle.Party.EntityId,
                    PositionCode = bundle.Party.PositionCode, NoTaxId = bundle.Party.NoTaxId, EmailVerified = bundle.Party.EmailVerified, RecordState = RecordStates.Active
                });
                bundle.EhdEmployee.PartyId = bundle.Party.Id;
            }
            var ehd = OrganizationImportService.ToEhdEmployee(bundle.EhdEmployee, organizationId, employeeId);
            _db.EhdEmployees.Add(ehd);

            var specialityRows = bundle.EmployeeSpecialities.Select(row => new
                {
                    Id = MisJson.HasIdentifier(row.Speciality?.Id) ? row.Speciality!.Id : row.SpecialityId,
                    Caption = row.Speciality?.Caption ?? row.Caption,
                    Code = row.Speciality?.Code
                })
                .Where(row => MisJson.HasIdentifier(row.Id))
                .GroupBy(row => row.Id, StringComparer.OrdinalIgnoreCase).Select(group => group.First()).ToList();
            var specialityIds = specialityRows.Select(row => row.Id).ToList();
            var knownSpecialities = (await _db.Specialities.AsNoTracking().Where(s => specialityIds.Contains(s.Id)).Select(s => s.Id).ToListAsync(cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var speciality in specialityRows)
            {
                if (!knownSpecialities.Add(speciality.Id)) continue;
                _db.Specialities.Add(new CdnSpeciality { Id = speciality.Id, Caption = speciality.Caption, Code = speciality.Code, RecordState = RecordStates.Active });
            }
            foreach (var speciality in bundle.EmployeeSpecialities)
            {
                if (string.IsNullOrEmpty(speciality.Id)) continue;
                var catalogueId = MisJson.HasIdentifier(speciality.Speciality?.Id) ? speciality.Speciality!.Id : speciality.SpecialityId;
                if (!MisJson.HasIdentifier(catalogueId)) continue;
                _db.EmployeeSpecialities.Add(new CdnEmployeeSpeciality
                {
                    Id = speciality.Id, Caption = speciality.Caption, EmployeeId = employeeId, SpecialityId = catalogueId,
                    IsMainSpeciality = speciality.IsMainSpeciality, RecordState = RecordStates.Active
                });
            }
            UpsertProfiles(new List<EhdEmployeeProfile>(), employeeId, organizationId, bundle.Roles);
            if (string.IsNullOrWhiteSpace(ehd.EmployeeTypeCode)) ehd.EmployeeTypeCode = PrimaryEhealthType(bundle.Roles);
            foreach (var row in bundle.EhealthSpecialities.Where(s => !string.IsNullOrEmpty(s.Id)))
            {
                _db.EhdSpecialities.Add(new EhdSpeciality
                {
                    Id = row.Id, Caption = row.Caption, SpecialityCode = row.SpecialityCode, SpecialityOfficio = row.SpecialityOfficio,
                    LevelCode = row.LevelCode, QualificationTypeCode = row.QualificationTypeCode, AttestationName = row.AttestationName,
                    AttestationDate = row.AttestationDate, ValidToDate = row.ValidToDate, CertificateNumber = row.CertificateNumber,
                    EntityId = ehd.Id, OrganizationId = organizationId, RecordState = RecordStates.Active
                });
            }

            var linked = bundle.EmployeeServices.Select(s => s.HealthCareServiceId).Where(MisJson.HasIdentifier).Select(id => id!).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var services = bundle.HealthCareServices.Where(s => linked.Contains(s.Id) && MisJson.HasIdentifier(s.Id)).GroupBy(s => s.Id, StringComparer.OrdinalIgnoreCase).Select(group => group.First()).ToList();
            var serviceIds = services.Select(row => row.Id).ToList();
            var knownServices = (await _db.EhdHealthCareServices.AsNoTracking().Where(s => serviceIds.Contains(s.Id)).Select(s => s.Id).ToListAsync(cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var service in services)
            {
                if (!knownServices.Add(service.Id)) continue;
                _db.EhdHealthCareServices.Add(new EhdHealthCareService
                {
                    Id = service.Id, Caption = service.Caption, LicensedUnitId = service.LicensedUnitId, SpecialityTypeId = service.SpecialityTypeId,
                    ProvidingConditionId = service.ProvidingConditionId, Comment = service.Comment, IsActive = service.IsActive, EhealthId = service.EhealthId,
                    IsSyncedWithEhealth = service.IsSyncedWithEhealth, OrganizationId = organizationId, Status = service.Status, CategoryCode = service.CategoryCode,
                    TypeCode = service.TypeCode, LicenseId = service.LicenseId, LicensedStatus = service.LicensedStatus, RecordState = RecordStates.Active
                });
            }
            var linkIds = bundle.EmployeeServices.Select(s => s.Id).Where(MisJson.HasIdentifier).Select(id => id!).ToList();
            var knownLinks = (await _db.EhdEmployeeHealthCareServices.AsNoTracking().Where(s => linkIds.Contains(s.Id)).Select(s => s.Id).ToListAsync(cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var link in bundle.EmployeeServices.Where(s => linked.Contains(s.HealthCareServiceId)))
            {
                var linkId = MisJson.HasIdentifier(link.Id) && knownLinks.Add(link.Id) ? link.Id : Guid.NewGuid().ToString();
                _db.EhdEmployeeHealthCareServices.Add(new EhdEmployeeHealthCareService
                {
                    Id = linkId,
                    Caption = link.Caption, EmployeeId = ehd.Id, HealthCareServiceId = link.HealthCareServiceId, EhealthId = link.EhealthId,
                    StatusId = string.IsNullOrEmpty(link.StatusId) ? MedLinkEnums.EmptyGuid : link.StatusId, StartDate = link.StartDate, EndDate = link.EndDate,
                    RecordState = RecordStates.Active
                });
            }
            var phones = bundle.Phones.Where(p => MisJson.HasIdentifier(p.Id)).GroupBy(p => p.Id, StringComparer.OrdinalIgnoreCase).Select(group => group.First()).ToList();
            var phoneIds = phones.Select(row => row.Id).ToList();
            var knownPhones = (await _db.EhdPhones.AsNoTracking().Where(p => phoneIds.Contains(p.Id)).Select(p => p.Id).ToListAsync(cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var phone in phones)
            {
                if (!knownPhones.Add(phone.Id)) continue;
                _db.EhdPhones.Add(new EhdPhone { Id = phone.Id, Caption = phone.Caption, TypeCode = phone.TypeCode, Number = phone.Number, EntityId = string.IsNullOrEmpty(phone.EntityId) ? bundle.Party?.Id ?? "" : phone.EntityId, OrganizationId = organizationId, RecordState = RecordStates.Active });
            }
            var documents = bundle.Documents.Where(d => MisJson.HasIdentifier(d.Id)).GroupBy(d => d.Id, StringComparer.OrdinalIgnoreCase).Select(group => group.First()).ToList();
            var documentIds = documents.Select(row => row.Id).ToList();
            var knownDocuments = (await _db.EhdDocuments.AsNoTracking().Where(d => documentIds.Contains(d.Id)).Select(d => d.Id).ToListAsync(cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var document in documents)
            {
                if (!knownDocuments.Add(document.Id)) continue;
                _db.EhdDocuments.Add(new EhdDocument
                {
                    Id = document.Id, Caption = document.Caption, TypeCode = document.TypeCode, Number = document.Number, IssuedBy = document.IssuedBy,
                    IssuedAt = document.IssuedAt, EntityId = document.EntityId, IssuingCountry = document.IssuingCountry, OrganizationId = organizationId, RecordState = RecordStates.Active
                });
            }

            await _db.SaveChangesAsync(cancellationToken);
            return new EmployeeImportResult(employeeId, ehd.EhealthId, personEntity.UserId, loginNote);
        }, cancellationToken);
    }

    public static string OwnerRoleWithoutLogin => ApiText.GlobalAdmin.ValidationOwnerRoleWithoutLogin;
    /// <summary>Запасна ознака власника для рядків, де ehd_person.entity_id порожній (старі імпорти).</summary>
    private const string LegacyOwnerTypeCode = "OWNER";
    public static string OwnerLoginWithoutRole => ApiText.GlobalAdmin.ValidationOwnerLoginWithoutRole;
    public static string OwnerRoleNotAssigned => ApiText.GlobalAdmin.MessageOwnerRoleNotAssigned;
    public static string OwnerLoginUnknown => ApiText.GlobalAdmin.MessageOwnerLoginUnknown;

    /// <summary>
    /// Чи має працівник уже призначену лабораторну роль. Повторна синхронізація не перезаписує її.
    /// </summary>
    public async Task<bool> HasLaboratoryRoleAsync(string organizationId, string? employeeId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(employeeId)) return false;
        return await _db.RunAsTenantAsync(organizationId, () => _db.EmployeeSettings.AsNoTracking()
            .AnyAsync(s => s.EmployeeId == employeeId && s.RecordState == RecordStates.Active && s.LabRoles.Count > 0, cancellationToken), cancellationToken);
    }

    /// <summary>Український текст: власник має інший обліковий запис, використано його.</summary>
    public static string OwnerExistingLogin(string login) => ApiText.Format("GlobalAdmin.Message.OwnerExistingLogin", login);

    /// <summary>
    /// Призначає власнику обліковий запис і роль у лабораторії. Викликається в тій самій транзакції, що й імпорт
    /// організації, тому збій сервера ідентифікації відкочує всю організацію.
    /// </summary>
    public async Task<OwnerAccountResult> AssignOwnerAccountAsync(string organizationId, string ownerEmployeeId, string? identityLogin, string? identityPassword, string? labRole, CancellationToken cancellationToken = default)
    {
        var login = identityLogin?.Trim() ?? "";
        var role = labRole?.Trim() ?? "";
        if (login.Length > 0 && role.Length == 0) throw ValidationException.Field("ownerLabRole", OwnerLoginWithoutRole);
        if (role.Length > 0 && !LabRoles.All.Contains(role))
            throw ValidationException.Field("ownerLabRole", ApiText.Format("GlobalAdmin.Validation.LabRole", string.Join(", ", LabRoles.All)));
        if (Guid.TryParse(_current.EmployeeId, out _)) _db.CurrentUserId = _current.EmployeeId;

        return await _db.RunAsTenantAsync(organizationId, async () =>
        {
            var staff = await _db.Employees.Include(e => e.Person).Include(e => e.Membership).Include(e => e.LabSettings)
                .FirstOrDefaultAsync(e => e.Id == ownerEmployeeId, cancellationToken);
            if (staff == null) return new OwnerAccountResult(null, OwnerRoleNotAssigned);

            var personId = MisJson.HasIdentifier(staff.PersonId) ? staff.PersonId : staff.Person?.Id;
            var person = staff.Person;
            if (person == null && MisJson.HasIdentifier(personId))
            {
                person = await _db.Persons.FirstOrDefaultAsync(p => p.Id == personId, cancellationToken);
                if (person != null) staff.Person = person;
            }
            if (person == null) return new OwnerAccountResult(null, OwnerRoleNotAssigned);

            var userId = MisJson.UserIdEmpty(person.UserId) ? null : person.UserId!.Trim();
            string? note = null;
            if (userId != null && login.Length > 0)
            {
                var existingLogin = await _identity.LoginOfAsync(userId, cancellationToken);
                if (string.IsNullOrEmpty(existingLogin)) note = OwnerLoginUnknown;
                else if (!string.Equals(existingLogin, login, StringComparison.OrdinalIgnoreCase)) note = OwnerExistingLogin(existingLogin);
            }
            if (userId == null && login.Length > 0)
            {
                var subject = await _db.RunAsTenantAsync(organizationId, async () =>
                {
                    var requisites = await _db.Requisites.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
                    var tenantName = await _db.Tenants.AsNoTracking().Where(t => t.Id == organizationId).Select(t => t.Name).FirstOrDefaultAsync(cancellationToken);
                    return (Edrpou: requisites?.Edrpou?.Trim(), requisites?.LegalName, requisites?.Email, TenantName: tenantName);
                }, cancellationToken);
                if (string.IsNullOrEmpty(subject.Edrpou))
                    throw ValidationException.Field("ownerIdentityLogin", ApiText.GlobalAdmin.ValidationEdrpouMissing);
                var link = await _identity.EnsureAsync(new IdentityAccountDraft(
                    login, identityPassword, person.Email, person.Phone, person.Name, person.LastName, person.MiddleName,
                    subject.Edrpou, string.IsNullOrWhiteSpace(subject.LegalName) ? subject.TenantName ?? subject.Edrpou : subject.LegalName, subject.Email), cancellationToken);
                userId = link.UserId;
                person.UserId = userId;
            }

            if (role.Length > 0) await _employees.ApplyLaboratoryRoleAsync(staff, person, role);
            await _db.SaveChangesAsync(cancellationToken);
            return new OwnerAccountResult(userId, note);
        }, cancellationToken);
    }

    public async Task SyncAsync(string organizationId, IReadOnlyList<MisEmployeeBundle>? bundles, string? ownerEmployeeId, CancellationToken cancellationToken = default)
    {
        if (Guid.TryParse(_current.EmployeeId, out _)) _db.CurrentUserId = _current.EmployeeId;
        var incoming = (bundles ?? Array.Empty<MisEmployeeBundle>())
            .Where(row => row.EhdEmployee != null && !string.IsNullOrWhiteSpace(row.EhdEmployee.EhealthId) && row.EhdEmployee.Status == (int)EhealthEmployeeStatus.APPROVED)
            .Select(row => (Bundle: row, EmployeeId: EmployeeIdOf(row)))
            .Where(row => row.EmployeeId.Length > 0)
            .GroupBy(row => row.EmployeeId, StringComparer.OrdinalIgnoreCase)
            .Select(row => row.First())
            .ToList();
        await _db.RunAsTenantAsync(organizationId, async () =>
        {
            var employees = await _db.Employees.Include(e => e.Membership).Where(e => e.OrganizationId == organizationId).ToListAsync(cancellationToken);
            var byEmployee = employees.ToDictionary(e => e.Id, StringComparer.OrdinalIgnoreCase);
            var personIds = employees.Select(e => e.PersonId).Concat(incoming.Select(row => row.Bundle.Person?.Id ?? ""))
                .Where(MisJson.HasIdentifier).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var persons = await _db.Persons.Where(p => personIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, StringComparer.OrdinalIgnoreCase, cancellationToken);
            var ehdRows = await _db.EhdEmployees.Where(e => e.OrganizationId == organizationId).ToListAsync(cancellationToken);
            var parties = await _db.EhdPersons.Where(p => p.OrganizationId == organizationId).ToListAsync(cancellationToken);
            var phones = await _db.EhdPhones.Where(p => p.OrganizationId == organizationId).ToListAsync(cancellationToken);
            var documents = await _db.EhdDocuments.Where(d => d.OrganizationId == organizationId).ToListAsync(cancellationToken);
            var employeeIds = employees.Select(e => e.Id).ToList();
            var ehdIds = ehdRows.Select(e => e.Id).ToList();
            var cdnLinks = employeeIds.Count == 0 ? new List<CdnEmployeeSpeciality>() : await _db.EmployeeSpecialities.Where(s => employeeIds.Contains(s.EmployeeId)).ToListAsync(cancellationToken);
            var profileRows = await _db.EhdEmployeeProfiles.Where(p => p.OrganizationId == organizationId).ToListAsync(cancellationToken);
            var ehdSpecialities = await _db.EhdSpecialities.Where(s => s.OrganizationId == organizationId).ToListAsync(cancellationToken);
            var serviceLinks = ehdIds.Count == 0 ? new List<EhdEmployeeHealthCareService>() : await _db.EhdEmployeeHealthCareServices.Where(s => ehdIds.Contains(s.EmployeeId)).ToListAsync(cancellationToken);
            var divisionIds = (await _db.Divisions.AsNoTracking().Select(d => d.Id).ToListAsync(cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var genderIds = incoming.Select(row => row.Bundle.Person?.GenderId).Where(MisJson.HasIdentifier).Select(id => id!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var knownGenders = (await _db.EnumRecords.AsNoTracking().Where(r => genderIds.Contains(r.Id)).Select(r => r.Id).ToListAsync(cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var specialityRows = incoming.SelectMany(row => row.Bundle.EmployeeSpecialities).Select(row => row.Speciality).Where(row => row != null && MisJson.HasIdentifier(row.Id)).GroupBy(row => row!.Id, StringComparer.OrdinalIgnoreCase).Select(group => group.First()!).ToList();
            var specialityIds = specialityRows.Select(row => row.Id).ToList();
            var knownSpecialities = (await _db.Specialities.Where(s => specialityIds.Contains(s.Id)).ToListAsync(cancellationToken)).ToDictionary(s => s.Id, StringComparer.OrdinalIgnoreCase);
            var serviceIds = incoming.SelectMany(row => row.Bundle.HealthCareServices).Select(row => row.Id).Where(MisJson.HasIdentifier).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var knownServices = (await _db.EhdHealthCareServices.Where(s => serviceIds.Contains(s.Id)).ToListAsync(cancellationToken)).ToDictionary(s => s.Id, StringComparer.OrdinalIgnoreCase);
            var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var item in incoming)
            {
                present.Add(item.EmployeeId);
                var bundle = item.Bundle;
                if (bundle.Person != null && MisJson.HasIdentifier(bundle.Person.GenderId) && !knownGenders.Contains(bundle.Person.GenderId!)) bundle.Person.GenderId = null;
                byEmployee.TryGetValue(item.EmployeeId, out var employee);
                var wasDeleted = employee != null && employee.RecordState == RecordStates.Deleted;
                var personId = employee != null && MisJson.HasIdentifier(employee.PersonId) ? employee.PersonId : (MisJson.HasIdentifier(bundle.Person?.Id) ? bundle.Person!.Id : Guid.NewGuid().ToString());
                if (!persons.TryGetValue(personId, out var person))
                {
                    person = new CmnPerson { Id = personId };
                    _db.Persons.Add(person);
                    persons[personId] = person;
                }
                if (bundle.Person != null) ApplySyncedPerson(person, bundle.Person);
                var departmentId = MisJson.HasIdentifier(bundle.Employee?.DepartmentId) && divisionIds.Contains(bundle.Employee!.DepartmentId!) ? bundle.Employee.DepartmentId : null;
                if (employee == null)
                {
                    employee = new OrgEmployee
                    {
                        Id = item.EmployeeId,
                        PersonId = person.Id,
                        Person = person,
                        TenantId = organizationId,
                        OrganizationId = organizationId,
                        Membership = new IdMembership { Id = item.EmployeeId, TenantId = organizationId, UserId = person.Id, IsActive = true }
                    };
                    _db.Employees.Add(employee);
                    byEmployee[employee.Id] = employee;
                    employees.Add(employee);
                }
                employee.Caption = bundle.Employee?.Caption ?? person.Caption;
                employee.DepartmentId = departmentId;
                if (bundle.Employee?.WorkingStartDate != null) employee.WorkingStartDate = bundle.Employee.WorkingStartDate;
                employee.OrganizationId = organizationId;
                employee.RecordState = RecordStates.Active;
                if (wasDeleted)
                {
                    if (employee.LabSettings != null)
                    {
                        employee.LabSettings.RecordState = RecordStates.Active;
                        employee.LabSettings.IsActive = true;
                    }
                    if (employee.Membership != null) employee.Membership.IsActive = true;
                }

                if (bundle.Party != null && !string.IsNullOrEmpty(bundle.Party.Id))
                {
                    var party = parties.FirstOrDefault(p => MisJson.Same(p.Id, bundle.Party.Id));
                    if (party == null)
                    {
                        party = new EhdPerson { Id = bundle.Party.Id };
                        _db.EhdPersons.Add(party);
                        parties.Add(party);
                    }
                    ApplyParty(party, bundle.Party, organizationId);
                    bundle.EhdEmployee.PartyId = party.Id;
                }
                var mapped = OrganizationImportService.ToEhdEmployee(bundle.EhdEmployee, organizationId, item.EmployeeId);
                var ehd = ehdRows.FirstOrDefault(e => MisJson.Same(e.Id, mapped.Id) || MisJson.Same(e.EmployeeId, item.EmployeeId));
                if (ehd == null)
                {
                    ehd = mapped;
                    _db.EhdEmployees.Add(ehd);
                    ehdRows.Add(ehd);
                }
                else ApplySyncedEhd(ehd, mapped);
                if (string.IsNullOrWhiteSpace(ehd.EmployeeTypeCode)) ehd.EmployeeTypeCode = PrimaryEhealthType(bundle.Roles);
                UpsertProfiles(profileRows, item.EmployeeId, organizationId, bundle.Roles);

                var specialityIdsOfEmployee = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var row in bundle.EmployeeSpecialities.Where(s => !string.IsNullOrEmpty(s.Id) && MisJson.HasIdentifier(s.SpecialityId)))
                {
                    var catalogueId = MisJson.HasIdentifier(row.Speciality?.Id) ? row.Speciality!.Id : row.SpecialityId;
                    if (!MisJson.HasIdentifier(catalogueId)) continue;
                    specialityIdsOfEmployee.Add(row.Id);
                    if (!knownSpecialities.ContainsKey(catalogueId))
                    {
                        var created = new CdnSpeciality
                        {
                            Id = catalogueId,
                            Caption = row.Speciality?.Caption ?? row.Caption,
                            Code = row.Speciality?.Code,
                            RecordState = RecordStates.Active
                        };
                        _db.Specialities.Add(created);
                        knownSpecialities[created.Id] = created;
                    }
                    var link = cdnLinks.FirstOrDefault(s => MisJson.Same(s.Id, row.Id));
                    if (link == null)
                    {
                        link = new CdnEmployeeSpeciality { Id = row.Id, EmployeeId = item.EmployeeId };
                        _db.EmployeeSpecialities.Add(link);
                        cdnLinks.Add(link);
                    }
                    link.Caption = row.Caption ?? row.Speciality?.Caption;
                    link.EmployeeId = item.EmployeeId;
                    link.SpecialityId = catalogueId;
                    link.IsMainSpeciality = row.IsMainSpeciality;
                    link.RecordState = RecordStates.Active;
                }
                foreach (var link in cdnLinks.Where(s => MisJson.Same(s.EmployeeId, item.EmployeeId) && !specialityIdsOfEmployee.Contains(s.Id)))
                    link.RecordState = RecordStates.Deleted;

                var ehdSpecialityIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var row in bundle.EhealthSpecialities.Where(s => !string.IsNullOrEmpty(s.Id)))
                {
                    ehdSpecialityIds.Add(row.Id);
                    var stored = ehdSpecialities.FirstOrDefault(s => MisJson.Same(s.Id, row.Id));
                    if (stored == null)
                    {
                        stored = new EhdSpeciality { Id = row.Id };
                        _db.EhdSpecialities.Add(stored);
                        ehdSpecialities.Add(stored);
                    }
                    stored.Caption = row.Caption;
                    stored.SpecialityCode = row.SpecialityCode;
                    stored.SpecialityOfficio = row.SpecialityOfficio;
                    stored.LevelCode = row.LevelCode;
                    stored.QualificationTypeCode = row.QualificationTypeCode;
                    stored.AttestationName = row.AttestationName;
                    stored.AttestationDate = row.AttestationDate;
                    stored.ValidToDate = row.ValidToDate;
                    stored.CertificateNumber = row.CertificateNumber;
                    stored.EntityId = ehd.Id;
                    stored.OrganizationId = organizationId;
                    stored.RecordState = RecordStates.Active;
                }
                foreach (var stored in ehdSpecialities.Where(s => MisJson.Same(s.EntityId, ehd.Id) && !ehdSpecialityIds.Contains(s.Id)))
                    stored.RecordState = RecordStates.Deleted;

                var linkedServices = bundle.EmployeeServices.Select(s => s.HealthCareServiceId).Where(MisJson.HasIdentifier).ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var service in bundle.HealthCareServices.Where(s => linkedServices.Contains(s.Id) && MisJson.HasIdentifier(s.Id)))
                {
                    if (knownServices.ContainsKey(service.Id)) continue;
                    var created = new EhdHealthCareService
                    {
                        Id = service.Id, Caption = service.Caption, LicensedUnitId = service.LicensedUnitId, SpecialityTypeId = service.SpecialityTypeId,
                        ProvidingConditionId = service.ProvidingConditionId, Comment = service.Comment, IsActive = service.IsActive, EhealthId = service.EhealthId,
                        IsSyncedWithEhealth = service.IsSyncedWithEhealth, OrganizationId = organizationId, Status = service.Status, CategoryCode = service.CategoryCode,
                        TypeCode = service.TypeCode, LicenseId = service.LicenseId, LicensedStatus = service.LicensedStatus, RecordState = RecordStates.Active
                    };
                    _db.EhdHealthCareServices.Add(created);
                    knownServices[created.Id] = created;
                }
                var linkIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var link in bundle.EmployeeServices.Where(s => linkedServices.Contains(s.HealthCareServiceId)))
                {
                    var linkId = MisJson.HasIdentifier(link.Id) ? link.Id : Guid.NewGuid().ToString();
                    linkIds.Add(linkId);
                    var stored = serviceLinks.FirstOrDefault(s => MisJson.Same(s.Id, linkId));
                    if (stored == null)
                    {
                        stored = new EhdEmployeeHealthCareService { Id = linkId };
                        _db.EhdEmployeeHealthCareServices.Add(stored);
                        serviceLinks.Add(stored);
                    }
                    stored.Caption = link.Caption;
                    stored.EmployeeId = ehd.Id;
                    stored.HealthCareServiceId = link.HealthCareServiceId;
                    stored.EhealthId = link.EhealthId;
                    stored.StatusId = string.IsNullOrEmpty(link.StatusId) ? MedLinkEnums.EmptyGuid : link.StatusId;
                    stored.StartDate = link.StartDate;
                    stored.EndDate = link.EndDate;
                    stored.RecordState = RecordStates.Active;
                }
                foreach (var stored in serviceLinks.Where(s => MisJson.Same(s.EmployeeId, ehd.Id) && !linkIds.Contains(s.Id)))
                    stored.RecordState = RecordStates.Deleted;

                var side = SideIds(item.EmployeeId, person.Id, ehd);
                var phoneIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var phone in bundle.Phones.Where(p => MisJson.HasIdentifier(p.Id)).GroupBy(p => p.Id, StringComparer.OrdinalIgnoreCase).Select(group => group.First()))
                {
                    phoneIds.Add(phone.Id);
                    var stored = phones.FirstOrDefault(p => MisJson.Same(p.Id, phone.Id));
                    if (stored == null)
                    {
                        stored = new EhdPhone { Id = phone.Id };
                        _db.EhdPhones.Add(stored);
                        phones.Add(stored);
                    }
                    stored.Caption = phone.Caption;
                    stored.TypeCode = phone.TypeCode;
                    stored.Number = phone.Number;
                    stored.EntityId = string.IsNullOrEmpty(phone.EntityId) ? bundle.Party?.Id ?? person.Id : phone.EntityId;
                    stored.OrganizationId = organizationId;
                    stored.RecordState = RecordStates.Active;
                    if (MisJson.HasIdentifier(stored.EntityId)) side.Add(stored.EntityId!);
                }
                foreach (var stored in phones.Where(p => side.Contains(p.EntityId) && !phoneIds.Contains(p.Id))) stored.RecordState = RecordStates.Deleted;

                var documentIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var document in bundle.Documents.Where(d => MisJson.HasIdentifier(d.Id)).GroupBy(d => d.Id, StringComparer.OrdinalIgnoreCase).Select(group => group.First()))
                {
                    documentIds.Add(document.Id);
                    var stored = documents.FirstOrDefault(d => MisJson.Same(d.Id, document.Id));
                    if (stored == null)
                    {
                        stored = new EhdDocument { Id = document.Id };
                        _db.EhdDocuments.Add(stored);
                        documents.Add(stored);
                    }
                    stored.Caption = document.Caption;
                    stored.TypeCode = document.TypeCode;
                    stored.Number = document.Number;
                    stored.IssuedBy = document.IssuedBy;
                    stored.IssuedAt = document.IssuedAt;
                    stored.EntityId = document.EntityId;
                    stored.IssuingCountry = document.IssuingCountry;
                    stored.OrganizationId = organizationId;
                    stored.RecordState = RecordStates.Active;
                    if (MisJson.HasIdentifier(stored.EntityId)) side.Add(stored.EntityId!);
                }
                foreach (var stored in documents.Where(d => MisJson.HasIdentifier(d.EntityId) && side.Contains(d.EntityId!) && !documentIds.Contains(d.Id)))
                    stored.RecordState = RecordStates.Deleted;
            }

            foreach (var employee in employees.Where(e => e.RecordState == RecordStates.Active && !present.Contains(e.Id) && !MisJson.Same(e.Id, ownerEmployeeId)))
            {
                employee.RecordState = RecordStates.Deleted;
                var profiles = ehdRows.Where(e => MisJson.Same(e.EmployeeId, employee.Id)).ToList();
                foreach (var profile in profiles)
                {
                    profile.RecordState = RecordStates.Deleted;
                    foreach (var speciality in ehdSpecialities.Where(s => MisJson.Same(s.EntityId, profile.Id))) speciality.RecordState = RecordStates.Deleted;
                    foreach (var link in serviceLinks.Where(s => MisJson.Same(s.EmployeeId, profile.Id))) link.RecordState = RecordStates.Deleted;
                }
                foreach (var speciality in cdnLinks.Where(s => MisJson.Same(s.EmployeeId, employee.Id))) speciality.RecordState = RecordStates.Deleted;
                foreach (var profile in profileRows.Where(p => MisJson.Same(p.EmployeeId, employee.Id))) profile.RecordState = RecordStates.Deleted;
                if (employee.LabSettings != null)
                {
                    employee.LabSettings.RecordState = RecordStates.Deleted;
                    employee.LabSettings.IsActive = false;
                }
                if (employee.Membership != null) employee.Membership.IsActive = false;
                var side = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { employee.Id };
                if (MisJson.HasIdentifier(employee.PersonId)) side.Add(employee.PersonId);
                foreach (var profile in profiles)
                {
                    side.Add(profile.Id);
                    if (MisJson.HasIdentifier(profile.PartyId)) side.Add(profile.PartyId);
                }
                foreach (var phone in phones.Where(p => side.Contains(p.EntityId))) phone.RecordState = RecordStates.Deleted;
                foreach (var document in documents.Where(d => MisJson.HasIdentifier(d.EntityId) && side.Contains(d.EntityId!))) document.RecordState = RecordStates.Deleted;
            }

            await _db.SaveChangesAsync(cancellationToken);
        }, cancellationToken);
    }

    public async Task ApplyOwnerProfileAsync(string organizationId, string? ownerEmployeeId, IEnumerable<MisRoleRow>? roles, IEnumerable<MisEmployeeSpecialityRow>? specialities, IEnumerable<MisEhdSpecialityRow>? ehealthSpecialities, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(ownerEmployeeId)) return;
        var roleRows = (roles ?? Array.Empty<MisRoleRow>()).ToList();
        var specialityRows = (specialities ?? Array.Empty<MisEmployeeSpecialityRow>()).ToList();
        var ehealthRows = (ehealthSpecialities ?? Array.Empty<MisEhdSpecialityRow>()).Where(row => !string.IsNullOrEmpty(row.Id)).ToList();
        if (roleRows.Count == 0 && specialityRows.Count == 0 && ehealthRows.Count == 0) return;
        if (Guid.TryParse(_current.EmployeeId, out _)) _db.CurrentUserId = _current.EmployeeId;

        await _db.RunAsTenantAsync(organizationId, async () =>
        {
            if (!await _db.Employees.AnyAsync(e => e.Id == ownerEmployeeId, cancellationToken)) return;
            if (roleRows.Count > 0)
            {
                var profiles = await _db.EhdEmployeeProfiles.Where(p => p.OrganizationId == organizationId).ToListAsync(cancellationToken);
                UpsertProfiles(profiles, ownerEmployeeId, organizationId, roleRows);
            }

            if (specialityRows.Count > 0)
            {
                var links = await _db.EmployeeSpecialities.Where(s => s.EmployeeId == ownerEmployeeId).ToListAsync(cancellationToken);
                var catalogueIds = specialityRows.Select(row => MisJson.HasIdentifier(row.Speciality?.Id) ? row.Speciality!.Id : row.SpecialityId)
                    .Where(MisJson.HasIdentifier).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                var known = (await _db.Specialities.Where(s => catalogueIds.Contains(s.Id)).Select(s => s.Id).ToListAsync(cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var row in specialityRows)
                {
                    if (string.IsNullOrEmpty(row.Id) || !kept.Add(row.Id)) continue;
                    var catalogueId = MisJson.HasIdentifier(row.Speciality?.Id) ? row.Speciality!.Id : row.SpecialityId;
                    if (!MisJson.HasIdentifier(catalogueId)) continue;
                    if (known.Add(catalogueId))
                        _db.Specialities.Add(new CdnSpeciality { Id = catalogueId, Caption = row.Speciality?.Caption ?? row.Caption, Code = row.Speciality?.Code, RecordState = RecordStates.Active });
                    var link = links.FirstOrDefault(item => MisJson.Same(item.Id, row.Id));
                    if (link == null)
                    {
                        link = new CdnEmployeeSpeciality { Id = row.Id, EmployeeId = ownerEmployeeId };
                        _db.EmployeeSpecialities.Add(link);
                        links.Add(link);
                    }
                    link.Caption = row.Caption ?? row.Speciality?.Caption;
                    link.SpecialityId = catalogueId;
                    link.IsMainSpeciality = row.IsMainSpeciality;
                    link.RecordState = RecordStates.Active;
                }
                foreach (var link in links.Where(item => MisJson.Same(item.EmployeeId, ownerEmployeeId) && !kept.Contains(item.Id)))
                    link.RecordState = RecordStates.Deleted;
            }

            if (ehealthRows.Count > 0)
            {
                var ehd = await _db.EhdEmployees.FirstOrDefaultAsync(e => e.EmployeeId == ownerEmployeeId && e.OrganizationId == organizationId, cancellationToken);
                if (ehd != null)
                {
                    var stored = await _db.EhdSpecialities.Where(s => s.EntityId == ehd.Id && s.OrganizationId == organizationId).ToListAsync(cancellationToken);
                    var keptEhealth = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var row in ehealthRows)
                    {
                        if (!keptEhealth.Add(row.Id)) continue;
                        var item = stored.FirstOrDefault(s => MisJson.Same(s.Id, row.Id));
                        if (item == null)
                        {
                            item = new EhdSpeciality { Id = row.Id };
                            _db.EhdSpecialities.Add(item);
                            stored.Add(item);
                        }
                        item.Caption = row.Caption;
                        item.SpecialityCode = row.SpecialityCode;
                        item.SpecialityOfficio = row.SpecialityOfficio;
                        item.LevelCode = row.LevelCode;
                        item.QualificationTypeCode = row.QualificationTypeCode;
                        item.AttestationName = row.AttestationName;
                        item.AttestationDate = row.AttestationDate;
                        item.ValidToDate = row.ValidToDate;
                        item.CertificateNumber = row.CertificateNumber;
                        item.EntityId = ehd.Id;
                        item.OrganizationId = organizationId;
                        item.RecordState = RecordStates.Active;
                    }
                    foreach (var item in stored.Where(s => !keptEhealth.Contains(s.Id)))
                        item.RecordState = RecordStates.Deleted;
                }
            }

            await _db.SaveChangesAsync(cancellationToken);
        }, cancellationToken);
    }

    private void UpsertProfiles(List<EhdEmployeeProfile> stored, string employeeId, string organizationId, IEnumerable<MisRoleRow>? roles)
    {
        var rows = (roles ?? Array.Empty<MisRoleRow>())
            .Where(row => !string.IsNullOrWhiteSpace(row.Code))
            .GroupBy(row => row.Code.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();
        var kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var role in rows)
        {
            var code = role.Code.Trim();
            if (!kept.Add(code)) continue;
            var row = stored.FirstOrDefault(item => MisJson.Same(item.EmployeeId, employeeId) && string.Equals(item.Code, code, StringComparison.OrdinalIgnoreCase));
            if (row == null)
            {
                row = new EhdEmployeeProfile { Id = Guid.NewGuid().ToString(), EmployeeId = employeeId, Code = code };
                _db.EhdEmployeeProfiles.Add(row);
                stored.Add(row);
            }
            row.Caption = role.Caption;
            row.Code = code;
            row.EhealthType = role.EhealthType;
            row.OrganizationId = organizationId;
            row.RecordState = RecordStates.Active;
        }
        foreach (var row in stored.Where(item => MisJson.Same(item.EmployeeId, employeeId) && !kept.Contains(item.Code)))
            row.RecordState = RecordStates.Deleted;
    }

    private static string PrimaryEhealthType(IEnumerable<MisRoleRow>? roles)
    {
        var first = (roles ?? Array.Empty<MisRoleRow>())
            .FirstOrDefault(role => !string.IsNullOrWhiteSpace(role.EhealthType) || !string.IsNullOrWhiteSpace(role.Code));
        if (first == null) return "";
        return !string.IsNullOrWhiteSpace(first.EhealthType) ? first.EhealthType!.Trim() : first.Code.Trim();
    }

    private static string EmployeeIdOf(MisEmployeeBundle bundle)
    {
        var id = bundle.Employee?.Id?.Trim();
        if (!string.IsNullOrEmpty(id)) return id;
        return bundle.EhdEmployee?.EmployeeId?.Trim() ?? "";
    }

    private static HashSet<string> SideIds(string employeeId, string personId, EhdEmployee ehd)
    {
        var side = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { employeeId, ehd.Id };
        if (MisJson.HasIdentifier(personId)) side.Add(personId);
        if (MisJson.HasIdentifier(ehd.PartyId)) side.Add(ehd.PartyId);
        return side;
    }

    private static void ApplySyncedPerson(CmnPerson target, MisCmnPersonRow row)
    {
        target.LastName = row.LastName;
        target.Name = row.Name;
        target.MiddleName = row.MiddleName;
        target.Birthday = row.Birthday;
        target.GenderId = row.GenderId;
        target.Ipn = row.Ipn;
        target.NoIpn = row.NoIpn;
        target.Phone = row.Phone;
        target.Email = row.Email;
        target.Location = row.Location;
        target.Caption = row.Caption ?? CmnPerson.BuildCaption(row.LastName, row.Name, row.MiddleName);
        if (!MisJson.UserIdEmpty(row.UserId)) target.UserId = row.UserId!.Trim();
        target.RecordState = RecordStates.Active;
    }

    private static void ApplyParty(EhdPerson target, MisEhdPersonRow row, string organizationId)
    {
        target.Caption = row.Caption;
        target.FirstName = row.FirstName;
        target.LastName = row.LastName;
        target.SecondName = row.SecondName;
        target.BirthDate = row.BirthDate;
        target.GenderCode = row.GenderCode;
        target.TaxId = row.TaxId;
        target.Email = row.Email;
        target.PersonRequestStatus = row.PersonRequestStatus;
        target.EhealthId = row.EhealthId;
        target.OrganizationId = organizationId;
        target.Discriminator = row.Discriminator ?? "EhealthEmployeeParty";
        target.EntityId = row.EntityId;
        target.PositionCode = row.PositionCode;
        target.NoTaxId = row.NoTaxId;
        target.EmailVerified = row.EmailVerified;
        target.RecordState = RecordStates.Active;
    }

    private static void ApplySyncedEhd(EhdEmployee target, EhdEmployee source)
    {
        target.Caption = source.Caption;
        target.DivisionId = source.DivisionId;
        target.LegalEntityId = source.LegalEntityId;
        target.PositionCode = source.PositionCode;
        target.StartDate = source.StartDate;
        target.EndDate = source.EndDate;
        target.EmployeeTypeCode = source.EmployeeTypeCode;
        target.EhealthId = source.EhealthId;
        target.EhealthRequestId = source.EhealthRequestId;
        target.PartyId = source.PartyId;
        target.EmployeeId = source.EmployeeId;
        target.OrganizationId = source.OrganizationId;
        target.RequestStatus = source.RequestStatus;
        target.Status = source.Status;
        target.IsFullySynced = source.IsFullySynced;
        target.EhealthUpdatedAt = source.EhealthUpdatedAt;
        target.IsSyncedWithEhealth = source.IsSyncedWithEhealth;
        target.EhealthPartyId = source.EhealthPartyId;
        target.RecordState = RecordStates.Active;
    }

    private async Task RequireOrganizationAsync(string organizationId, CancellationToken cancellationToken)
    {
        if (!await _db.MisOrganizations.AsNoTracking().AnyAsync(o => o.Id == organizationId && o.RecordState == RecordStates.Active, cancellationToken))
            throw new NotFoundException(ApiText.Mis.ValidationOrganizationMissing);
    }
}
