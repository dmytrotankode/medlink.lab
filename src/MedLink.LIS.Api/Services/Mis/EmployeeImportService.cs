using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Ehealth;
using MedLink.LIS.Api.Services.Identity;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Mis;

public sealed record EmployeeImportResult(string EmployeeId, string? EhealthId, string? UserId, string? Note = null);

/// <summary>Результат прив'язки облікового запису власника: user_id і, за потреби, українське пояснення.</summary>
public sealed record OwnerAccountResult(string? UserId, string? Note);

public sealed class EmployeeImportService
{
    public const string LoginIsRequired = "Логін користувача є обов'язковим";
    private readonly LisDbContext _db;
    private readonly IMisDirectory _directory;
    private readonly IIdentityAccountDirectory _identity;
    private readonly ICurrentEmployee _current;
    private readonly OrgDictionaryService _employees;
    private readonly MisRoleCatalog _roleCatalog;
    private readonly ILogger<EmployeeImportService> _logger;

    public EmployeeImportService(LisDbContext db, IMisDirectory directory, IIdentityAccountDirectory identity, ICurrentEmployee current, OrgDictionaryService employees, MisRoleCatalog roleCatalog, ILogger<EmployeeImportService> logger)
    {
        _db = db;
        _directory = directory;
        _identity = identity;
        _current = current;
        _employees = employees;
        _roleCatalog = roleCatalog;
        _logger = logger;
    }

    public async Task<IReadOnlyList<MisEmployeeSummary>> ListAsync(string organizationId, CancellationToken cancellationToken = default)
    {
        await RequireOrganizationAsync(organizationId, cancellationToken);
        var baseUrl = await MisBaseAddress.ForOrganizationAsync(_db, organizationId, cancellationToken);
        var fromMis = await _directory.EmployeesWithoutAccountAsync(organizationId, baseUrl, cancellationToken);
        // МІС не повертає людей, у яких уже є user_id, тому власник із обліковим записом зникав зі списку.
        // Беремо працівників лабораторії, яким ще не призначено роль, і власника організації — завжди,
        // навіть коли роль уже є: адміністратор має бачити його обліковий запис і роль.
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
        // Ознака власника — через ідентичність, а не employee_type_code: МІС не надсилає 'OWNER',
        // у власника там 'SPECIALIST'. Основний шлях: ehd_organization.owner_id -> ehd_person.entity_id -> org_employee.person_id.
        // Запасний (старі рядки, де entity_id порожній): працівник із ehd_employee.employee_type_code = 'OWNER'.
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
        // Власник — завжди; решта — лише ті, кому роль ще не призначено.
        foreach (var row in local.Where(row => owners.Contains(row.Id) || row.Roles.Count == 0))        {
            var hasAccount = !MisJson.UserIdEmpty(row.UserId);
            var roles = LabRoles.Ordered(row.Roles);
            var isOwner = owners.Contains(row.Id);
            if (byId.TryGetValue(row.Id, out var existing))
            {
                // Уже є в списку МІС: збагачуємо, не дублюємо.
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
    /// Доповнює рядки тим, що лабораторія вже знає: коди й назви ролей МІС, основна спеціальність
    /// і логін облікового запису. Логін читається з сервера ідентифікації одним набором запитів на список,
    /// а не по одному на рядок.
    /// </summary>
    private async Task EnrichAsync(string organizationId, List<MisEmployeeSummary> rows, CancellationToken cancellationToken)
    {
        if (rows.Count == 0) return;
        var ids = rows.Select(row => row.Id).ToList();

        // Лабораторні ролі вже прочитані в ListAsync; тут — ролі МІС з ehd_employee і спеціальності.
        var roleInfo = await _db.RunAsTenantAsync(organizationId, async () =>
        {
            var ehdRoles = await _db.EhdEmployees.AsNoTracking()
                .Where(e => ids.Contains(e.EmployeeId) && e.OrganizationId == organizationId && e.RecordState == RecordStates.Active)
                .Select(e => new { e.EmployeeId, e.EmployeeTypeCode })
                .ToListAsync(cancellationToken);
            var roleCodes = ehdRoles
                .Where(row => !string.IsNullOrWhiteSpace(row.EmployeeTypeCode))
                .GroupBy(row => row.EmployeeId)
                .ToDictionary(group => group.Key, group => group.Select(row => row.EmployeeTypeCode!).Distinct(StringComparer.OrdinalIgnoreCase).ToList());

            var links = await _db.EmployeeSpecialities.AsNoTracking()
                .Where(s => ids.Contains(s.EmployeeId))
                .Select(s => new { s.EmployeeId, s.SpecialityId, s.IsMainSpeciality })
                .ToListAsync(cancellationToken);
            var specialityIds = links.Select(s => s.SpecialityId).Where(MisJson.HasIdentifier).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var captions = specialityIds.Count == 0
                ? new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
                : await _db.Specialities.AsNoTracking()
                    .Where(s => specialityIds.Contains(s.Id))
                    .Select(s => new { s.Id, s.Caption })
                    .ToDictionaryAsync(s => s.Id, s => s.Caption, StringComparer.OrdinalIgnoreCase, cancellationToken);

            var specialityByEmployee = links
                .GroupBy(link => link.EmployeeId)
                .ToDictionary(
                    group => group.Key,
                    group => group.OrderByDescending(link => link.IsMainSpeciality)
                        .Select(link => captions.GetValueOrDefault(link.SpecialityId))
                        .FirstOrDefault(name => !string.IsNullOrWhiteSpace(name)));

            // Коди ролей МІС: ehd_employee.employee_type_code -> cmn_enum_record (EhealthRoles).
            var roleTypes = await _db.EnumRecords.AsNoTracking()
                .Where(r => r.EnumType == MisRoleCatalog.EnumType)
                .Select(r => new { r.Code, r.Caption })
                .ToListAsync(cancellationToken);
            var captionByCode = roleTypes.Where(r => !string.IsNullOrWhiteSpace(r.Code))
                .ToDictionary(r => r.Code, r => r.Caption, StringComparer.OrdinalIgnoreCase);

            return (roleCodes, specialityByEmployee, captionByCode);
        }, cancellationToken);

        // Логін — по одному запиту на кожного з обліковим записом, але не більше ніж на список.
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
            if (roleInfo.roleCodes.TryGetValue(row.Id, out var codes))
            {
                row.MisRoleCodes = codes;
                row.MisRoleCaptions = codes
                    .Select(code => roleInfo.captionByCode.TryGetValue(code, out var caption) && !string.IsNullOrWhiteSpace(caption) ? caption : code)
                    .ToList();
            }
            if (roleInfo.specialityByEmployee.TryGetValue(row.Id, out var speciality)) row.MainSpeciality = speciality;
            if (userIdByEmployee.TryGetValue(row.Id, out var userId)) row.Login = logins.GetValueOrDefault(userId);
        }
    }

    public async Task<EmployeeImportResult> ImportAsync(string organizationId, string employeeId, string? identityLogin, string? identityPassword, string? labRole, CancellationToken cancellationToken = default)
    {
        // Роль не обов'язкова: якщо адміністратор її не вибрав, беремо типову з ролей МІС співробітника.
        if (!string.IsNullOrWhiteSpace(labRole) && !LabRoles.All.Contains(labRole))
            throw ValidationException.Field("labRole", $"Роль має бути однією з: {string.Join(", ", LabRoles.All)}");
        await RequireOrganizationAsync(organizationId, cancellationToken);
        if (Guid.TryParse(_current.EmployeeId, out _)) _db.CurrentUserId = _current.EmployeeId;
        var existingUserId = await _db.RunAsTenantAsync(organizationId, () => _db.Employees.AsNoTracking()
            .Where(e => e.Id == employeeId).Select(e => e.Person!.UserId).FirstOrDefaultAsync(cancellationToken), cancellationToken);
        var baseUrl = await MisBaseAddress.ForOrganizationAsync(_db, organizationId, cancellationToken);
        var bundle = await _directory.EmployeeAsync(organizationId, employeeId, baseUrl, cancellationToken);
        var exists = existingUserId != null || await _db.RunAsTenantAsync(organizationId, () => _db.Employees.AnyAsync(e => e.Id == employeeId, cancellationToken), cancellationToken);
        if (!exists && (bundle == null || string.IsNullOrWhiteSpace(bundle.EhdEmployee.EhealthId)))
            throw new NotFoundException("Співробітника не знайдено або він не зареєстрований в ЕСОЗ");

        // Ролі МІС: каталог лабораторії та типова лабораторна роль, коли адміністратор не вибрав.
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
            // Обліковий запис уже є: другий не створюємо, але введений логін не ігноруємо мовчки.
            // Людина змінила логін лише тоді, коли він справді інший.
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
                throw ValidationException.Field("identityLogin", "У реквізитах закладу не вказано ЄДРПОУ");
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

            var specialityRows = bundle.EmployeeSpecialities.Select(row => row.Speciality).Where(row => row != null && MisJson.HasIdentifier(row.Id)).GroupBy(row => row!.Id, StringComparer.OrdinalIgnoreCase).Select(group => group.First()!).ToList();
            var specialityIds = specialityRows.Select(row => row.Id).ToList();
            var knownSpecialities = (await _db.Specialities.AsNoTracking().Where(s => specialityIds.Contains(s.Id)).Select(s => s.Id).ToListAsync(cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var speciality in specialityRows)
            {
                if (!knownSpecialities.Add(speciality.Id)) continue;
                _db.Specialities.Add(new CdnSpeciality { Id = speciality.Id, Caption = speciality.Caption, Code = speciality.Code, RecordState = RecordStates.Active });
            }
            foreach (var speciality in bundle.EmployeeSpecialities)
            {
                if (string.IsNullOrEmpty(speciality.Id) || !MisJson.HasIdentifier(speciality.SpecialityId)) continue;
                _db.EmployeeSpecialities.Add(new CdnEmployeeSpeciality
                {
                    Id = speciality.Id, Caption = speciality.Caption, EmployeeId = employeeId, SpecialityId = speciality.SpecialityId,
                    IsMainSpeciality = speciality.IsMainSpeciality, RecordState = RecordStates.Active
                });
            }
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

    public const string OwnerRoleWithoutLogin = "Роль власника вказана без логіна";
    /// <summary>Запасна ознака власника для рядків, де ehd_person.entity_id порожній (старі імпорти).</summary>
    private const string LegacyOwnerTypeCode = "OWNER";
    public const string OwnerLoginWithoutRole = "Логін власника вказано без ролі лабораторії";
    public const string OwnerRoleNotAssigned = "Обліковий запис власника створено, але роль лабораторії не призначено: у власника немає працівника в лабораторії.";
    public const string OwnerLoginUnknown = "Власник вже має обліковий запис, логін не вдалося визначити";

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
    public static string OwnerExistingLogin(string login) =>
        $"Власник вже має обліковий запис у системі ідентифікації: {login}. Використано його.";

    /// <summary>
    /// Призначає власнику обліковий запис і роль у лабораторії. Викликається в тій самій транзакції, що й імпорт
    /// організації, тому збій сервера ідентифікації відкочує всю організацію.
    /// </summary>
    public async Task<OwnerAccountResult> AssignOwnerAccountAsync(string organizationId, string ownerEmployeeId, string? identityLogin, string? identityPassword, string? labRole, CancellationToken cancellationToken = default)
    {
        var login = identityLogin?.Trim() ?? "";
        var role = labRole?.Trim() ?? "";
        // Роль без логіна перевіряє контролер лише для явно надісланих полів. Тут роль може бути
        // виведена з ролей МІС, тому така комбінація припустима: логін не створюється, роль призначається.
        if (login.Length > 0 && role.Length == 0) throw ValidationException.Field("ownerLabRole", OwnerLoginWithoutRole);
        if (role.Length > 0 && !LabRoles.All.Contains(role))
            throw ValidationException.Field("ownerLabRole", $"Роль має бути однією з: {string.Join(", ", LabRoles.All)}");
        if (Guid.TryParse(_current.EmployeeId, out _)) _db.CurrentUserId = _current.EmployeeId;

        return await _db.RunAsTenantAsync(organizationId, async () =>
        {
            var staff = await _db.Employees.Include(e => e.Person).Include(e => e.Membership).Include(e => e.LabSettings)
                .FirstOrDefaultAsync(e => e.Id == ownerEmployeeId, cancellationToken);
            // Власника без працівника лабораторії не вигадуємо: лише повідомляємо, що роль призначити нікому.
            if (staff == null) return new OwnerAccountResult(null, OwnerRoleNotAssigned);

            var personId = MisJson.HasIdentifier(staff.PersonId) ? staff.PersonId : staff.Person?.Id;
            var person = staff.Person;
            if (person == null && MisJson.HasIdentifier(personId))
            {
                person = await _db.Persons.FirstOrDefaultAsync(p => p.Id == personId, cancellationToken);
                if (person != null) staff.Person = person;
            }
            if (person == null) return new OwnerAccountResult(null, OwnerRoleNotAssigned);

            // Уже має обліковий запис: другий не створюємо і user_id не перезаписуємо.
            // Але введений адміністратором логін не можна мовчки проігнорувати — інакше йому назвуть логін, який не працює.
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
                    throw ValidationException.Field("ownerIdentityLogin", "У реквізитах закладу не вказано ЄДРПОУ");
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
                        // Зовнішній ключ org_employee.membership_id вимагає рядок. Ролі лабораторії в ньому немає.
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

                var specialityIdsOfEmployee = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var row in bundle.EmployeeSpecialities.Where(s => !string.IsNullOrEmpty(s.Id) && MisJson.HasIdentifier(s.SpecialityId)))
                {
                    specialityIdsOfEmployee.Add(row.Id);
                    if (row.Speciality != null && MisJson.HasIdentifier(row.Speciality.Id) && !knownSpecialities.ContainsKey(row.Speciality.Id))
                    {
                        var created = new CdnSpeciality { Id = row.Speciality.Id, Caption = row.Speciality.Caption, Code = row.Speciality.Code, RecordState = RecordStates.Active };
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
                    link.Caption = row.Caption;
                    link.EmployeeId = item.EmployeeId;
                    link.SpecialityId = row.SpecialityId;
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
            throw new NotFoundException("Організацію не знайдено або вона неактивна");
    }
}
