using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Mis;

public sealed record OrganizationImportResult(string OrganizationId, int DepartmentCount, string? OwnerId);

public sealed class OrganizationImportService
{
    private readonly LisDbContext _db;
    private readonly ICurrentEmployee _current;

    public OrganizationImportService(LisDbContext db, ICurrentEmployee current)
    {
        _db = db;
        _current = current;
    }

    public async Task<OrganizationImportResult> UpsertAsync(MisOrganizationBundle bundle, CancellationToken cancellationToken = default)
    {
        var organizationId = bundle.Organization.Id?.Trim() ?? "";
        if (organizationId.Length == 0) throw new NotFoundException("Організацію не знайдено або вона неактивна");
        if (Guid.TryParse(_current.EmployeeId, out _)) _db.CurrentUserId = _current.EmployeeId;

        return await _db.RunAsTenantAsync(organizationId, async () =>
        {
            var departmentIds = bundle.Departments.Select(d => d.Id).Where(id => !string.IsNullOrEmpty(id)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var knownTypes = await EnsureDepartmentTypesAsync(bundle.Departments, cancellationToken);
            var source = bundle.Organization;
            string? parentId = null;
            if (MisJson.HasIdentifier(source.ParentId) && !string.Equals(source.ParentId, organizationId, StringComparison.OrdinalIgnoreCase)
                && await _db.MisOrganizations.AnyAsync(o => o.Id == source.ParentId && o.RecordState == RecordStates.Active, cancellationToken))
                parentId = source.ParentId;
            var organization = await _db.MisOrganizations.FirstOrDefaultAsync(o => o.Id == organizationId, cancellationToken);
            if (organization == null)
            {
                organization = new OrgOrganization { Id = organizationId };
                _db.MisOrganizations.Add(organization);
            }
            organization.Caption = source.Caption;
            organization.FullName = source.FullName;
            organization.Code = source.Code;
            organization.ParentId = parentId;
            organization.Description = source.Description;
            organization.Category = source.Category;
            organization.AllowsOperatingWithoutEhealth = source.AllowsOperatingWithoutEhealth;
            organization.RecordState = RecordStates.Active;

            var caption = string.IsNullOrWhiteSpace(source.Caption) ? source.FullName ?? organizationId : source.Caption.Trim();
            var tenantName = caption.Length <= 300 ? caption : caption[..300];
            var tenant = await _db.Tenants.FirstOrDefaultAsync(t => t.Id == organizationId, cancellationToken);
            if (tenant == null)
                _db.Tenants.Add(new TnTenant { Id = organizationId, Name = tenantName, Type = TenantTypes.Laboratory });
            else tenant.Name = tenantName;

            var fallbackTypeId = await FallbackDepartmentTypeIdAsync(cancellationToken);
            var departments = await _db.MisDepartments.Where(d => d.OrganizationId == organizationId).ToListAsync(cancellationToken);
            var divisions = await _db.Divisions.ToListAsync(cancellationToken);
            foreach (var department in bundle.Departments.Where(d => !string.IsNullOrEmpty(d.Id)))
            {
                var sourceTypeId = MisJson.HasIdentifier(department.DepartmentTypeId) && knownTypes.Contains(department.DepartmentTypeId!) ? department.DepartmentTypeId : null;
                var storedDepartment = departments.FirstOrDefault(d => MisJson.Same(d.Id, department.Id));
                if (storedDepartment == null)
                {
                    storedDepartment = new OrgDepartment { Id = department.Id, OrganizationId = organizationId };
                    _db.MisDepartments.Add(storedDepartment);
                    departments.Add(storedDepartment);
                }
                storedDepartment.Caption = department.Caption;
                storedDepartment.FullName = department.FullName;
                storedDepartment.Code = department.Code;
                storedDepartment.ParentId = departmentIds.Contains(department.ParentId ?? "") ? department.ParentId : null;
                storedDepartment.Description = department.Description;
                storedDepartment.ZipCode = department.ZipCode;
                storedDepartment.Category = department.Category;
                storedDepartment.Location = department.Location;
                storedDepartment.DepartmentTypeId = sourceTypeId;
                storedDepartment.OrganizationId = organizationId;
                storedDepartment.RecordState = RecordStates.Active;

                var desiredCode = ShortCode(department.Code, department.Id);
                var storedDivision = divisions.FirstOrDefault(d => MisJson.Same(d.Id, department.Id));
                var name = department.Caption ?? department.FullName ?? department.Id;
                if (storedDivision == null)
                {
                    if (CodeTaken(divisions, department.Id, desiredCode)) continue;
                    storedDivision = new TnDivision
                    {
                        Id = department.Id,
                        TenantId = organizationId,
                        Code = desiredCode,
                        Name = name,
                        Type = DivisionTypes.Laboratory,
                        Address = department.Location,
                        DepartmentTypeId = sourceTypeId ?? fallbackTypeId,
                        IsActive = true,
                        RecordState = RecordStates.Active
                    };
                    _db.Divisions.Add(storedDivision);
                    divisions.Add(storedDivision);
                }
                else
                {
                    if (!CodeTaken(divisions, department.Id, desiredCode)) storedDivision.Code = desiredCode;
                    storedDivision.Name = name;
                    storedDivision.Type = DivisionTypes.Laboratory;
                    storedDivision.Address = department.Location;
                    storedDivision.DepartmentTypeId = sourceTypeId ?? storedDivision.DepartmentTypeId ?? fallbackTypeId;
                    storedDivision.IsActive = true;
                    storedDivision.RecordState = RecordStates.Active;
                }
            }
            foreach (var department in departments.Where(d => !departmentIds.Contains(d.Id)))
            {
                department.RecordState = RecordStates.Deleted;
                var paired = divisions.FirstOrDefault(d => MisJson.Same(d.Id, department.Id));
                if (paired == null) continue;
                paired.RecordState = RecordStates.Deleted;
                paired.IsActive = false;
            }

            var ehealth = bundle.EhealthOrganization;
            var legalName = source.FullName ?? source.Caption ?? caption;
            var legal = legalName.Length <= 256 ? legalName : legalName[..256];
            var requisites = await _db.Requisites.FirstOrDefaultAsync(cancellationToken);
            if (requisites == null)
                _db.Requisites.Add(new TnRequisites { TenantId = organizationId, LegalName = legal, Edrpou = Trim(ehealth?.Edrpou, 16) });
            else
            {
                requisites.LegalName = legal;
                requisites.Edrpou = Trim(ehealth?.Edrpou, 16);
            }
            var settings = await _db.TenantSettings.FirstOrDefaultAsync(cancellationToken);
            if (settings == null)
            {
                _db.TenantSettings.Add(new TnSettings
                {
                    TenantId = organizationId,
                    EhealthClientId = Trim(ehealth?.SecurityClientId, 64),
                    EhealthLegalEntityId = Trim(ehealth?.EhealthId, 64),
                    ReportLanguage = "uk"
                });
            }
            else
            {
                settings.EhealthClientId = Trim(ehealth?.SecurityClientId, 64);
                settings.EhealthLegalEntityId = Trim(ehealth?.EhealthId, 64);
            }

            string? ownerId = null;
            if (bundle.Owner != null && !string.IsNullOrEmpty(bundle.Owner.Id))
            {
                ownerId = bundle.Owner.Id;
                await UpsertEhdPersonAsync(bundle.Owner, organizationId, cancellationToken);
                await UpsertOwnerStaffAsync(bundle, organizationId, departmentIds, cancellationToken);
            }

            var accreditations = await _db.EhdAccreditations.Where(a => a.OrganizationId == organizationId).ToListAsync(cancellationToken);
            string? accreditationId = null;
            if (bundle.Accreditation != null && !string.IsNullOrEmpty(bundle.Accreditation.Id))
            {
                accreditationId = bundle.Accreditation.Id;
                var accreditation = accreditations.FirstOrDefault(a => MisJson.Same(a.Id, accreditationId));
                if (accreditation == null)
                {
                    accreditation = ToAccreditation(bundle.Accreditation, organizationId);
                    _db.EhdAccreditations.Add(accreditation);
                    accreditations.Add(accreditation);
                }
                else ApplyAccreditation(accreditation, bundle.Accreditation, organizationId);
            }
            foreach (var accreditation in accreditations)
                if (!MisJson.Same(accreditation.Id, accreditationId)) accreditation.RecordState = RecordStates.Deleted;

            var cards = await _db.EhdOrganizations.Where(c => c.OrganizationId == organizationId).ToListAsync(cancellationToken);
            if (ehealth != null && !string.IsNullOrEmpty(ehealth.Id) && !string.IsNullOrEmpty(ownerId))
            {
                var card = cards.FirstOrDefault(c => MisJson.Same(c.Id, ehealth.Id));
                if (card == null)
                {
                    card = ToEhealthOrganization(ehealth, organizationId, ownerId);
                    card.AccreditationId = accreditationId;
                    _db.EhdOrganizations.Add(card);
                    cards.Add(card);
                }
                else ApplyEhealth(card, ehealth, organizationId, ownerId, accreditationId);
                foreach (var previous in cards)
                    if (!MisJson.Same(previous.Id, ehealth.Id)) previous.RecordState = RecordStates.Deleted;
            }
            else if (ehealth == null)
            {
                foreach (var previous in cards) previous.RecordState = RecordStates.Deleted;
            }

            await UpsertOrganizationContactsAsync(bundle, organizationId, ehealth?.Id, cancellationToken);
            await UpsertLicensesAsync(bundle, organizationId, cancellationToken);
            await UpsertArchivesAsync(bundle, organizationId, cancellationToken);
            await UpsertEhdDivisionsAsync(bundle, organizationId, departmentIds, cancellationToken);

            await _db.SaveChangesAsync(cancellationToken);
            return new OrganizationImportResult(organizationId, departmentIds.Count, ownerId);
        }, cancellationToken);
    }

    public Task<string?> RequestBaseUrlAsync(string organizationId, CancellationToken cancellationToken = default) =>
        MisBaseAddress.ForOrganizationAsync(_db, organizationId, cancellationToken);

    public async Task<string> SetMisBaseUrlAsync(string organizationId, string? baseUrl, CancellationToken cancellationToken = default)
    {
        var value = baseUrl?.Trim() ?? "";
        if (value.Length == 0) throw new LisException(400, "МІС", MisBaseAddress.AddressIsRequired);
        // Адреса — лише абсолютний http/https без облікових даних, параметрів і фрагмента.
        if (!IsValidMisAddress(value)) throw new LisException(400, "МІС", MisBaseAddress.AddressIsInvalid);
        if (Guid.TryParse(_current.EmployeeId, out _)) _db.CurrentUserId = _current.EmployeeId;
        // Ідентифікатор організації — GUID МІС. Інакше всі некоректні значення злиплися б в один рядок.
        if (!Guid.TryParse(organizationId, out _)) throw new NotFoundException("Організацію не знайдено");
        // Адреса зберігається в mis_organization_address: рядок org_organization тут не створюється,
        // тому збережена адреса не робить організацію імпортованою.
        return await MisBaseAddress.SaveAsync(_db, organizationId, value, cancellationToken);
    }

    /// <summary>Абсолютний http/https URI без облікових даних, запиту та фрагмента, не довший за колонку.</summary>
    private static bool IsValidMisAddress(string value) =>
        value.Length <= MisBaseAddress.MaxLength
        && Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && string.IsNullOrEmpty(uri.UserInfo)
        && string.IsNullOrEmpty(uri.Query)
        && string.IsNullOrEmpty(uri.Fragment)
        && !string.IsNullOrEmpty(uri.Host);

    public async Task DeactivateMissingAsync(IReadOnlyCollection<string> activeIds, CancellationToken cancellationToken = default)
    {
        if (Guid.TryParse(_current.EmployeeId, out _)) _db.CurrentUserId = _current.EmployeeId;
        var keep = new HashSet<string>(activeIds.Where(id => !string.IsNullOrWhiteSpace(id)), StringComparer.OrdinalIgnoreCase);
        var stale = (await _db.MisOrganizations.Where(o => o.RecordState == RecordStates.Active).ToListAsync(cancellationToken))
            .Where(o => !keep.Contains(o.Id)).ToList();
        foreach (var org in stale) await DeactivateRowAsync(org, cancellationToken);
    }

    public const string OrganizationMissing = "Організацію не знайдено або вона неактивна";

    /// <summary>
    /// Архівує одну організацію: організацію, її підрозділи з парними підрозділами лабораторії,
    /// картку eHealth, співробітників і їхні eHealth-профілі. Тенант, реквізити й налаштування лишаються.
    /// </summary>
    public async Task DeactivateAsync(string organizationId, CancellationToken cancellationToken = default)
    {
        if (Guid.TryParse(_current.EmployeeId, out _)) _db.CurrentUserId = _current.EmployeeId;
        var org = await _db.MisOrganizations.FirstOrDefaultAsync(o => o.Id == organizationId, cancellationToken);
        if (org == null) throw new NotFoundException(OrganizationMissing);
        await DeactivateRowAsync(org, cancellationToken);
    }

    private async Task DeactivateRowAsync(OrgOrganization org, CancellationToken cancellationToken)
    {
        org.RecordState = RecordStates.Deleted;
        await _db.RunAsTenantAsync(org.Id, async () =>
        {
            var departments = await _db.MisDepartments.Where(d => d.OrganizationId == org.Id && d.RecordState == RecordStates.Active).ToListAsync(cancellationToken);
            var departmentIds = departments.Select(d => d.Id).ToList();
            foreach (var department in departments) department.RecordState = RecordStates.Deleted;
            var paired = await _db.Divisions.Where(d => departmentIds.Contains(d.Id)).ToListAsync(cancellationToken);
            foreach (var division in paired)
            {
                division.RecordState = RecordStates.Deleted;
                division.IsActive = false;
            }
            var cards = await _db.EhdOrganizations.Where(c => c.OrganizationId == org.Id && c.RecordState == RecordStates.Active).ToListAsync(cancellationToken);
            foreach (var card in cards) card.RecordState = RecordStates.Deleted;
            var employees = await _db.Employees.Where(e => e.OrganizationId == org.Id && e.RecordState == RecordStates.Active).ToListAsync(cancellationToken);
            var employeeIds = employees.Select(e => e.Id).ToList();
            foreach (var employee in employees) employee.RecordState = RecordStates.Deleted;
            var profiles = await _db.EhdEmployees.Where(e => employeeIds.Contains(e.EmployeeId) && e.RecordState == RecordStates.Active).ToListAsync(cancellationToken);
            foreach (var profile in profiles) profile.RecordState = RecordStates.Deleted;
            await _db.SaveChangesAsync(cancellationToken);
        }, cancellationToken);
    }

    private async Task UpsertOwnerStaffAsync(MisOrganizationBundle bundle, string organizationId, HashSet<string> departmentIds, CancellationToken cancellationToken)
    {
        var owner = bundle.Owner!;
        MisCmnPersonRow? person;
        MisOrgEmployeeRow? employee;
        if (!string.IsNullOrEmpty(owner.EntityId))
        {
            person = bundle.OwnerPerson;
            employee = bundle.OwnerEmployee;
            if (person == null || employee == null || !string.Equals(person.Id, owner.EntityId, StringComparison.OrdinalIgnoreCase))
                throw new NotFoundException("Власника організації не знайдено");
        }
        else
        {
            person = bundle.OwnerPerson;
            employee = bundle.OwnerEmployee;
            if (person == null || employee == null || !string.Equals(bundle.OwnerEhdEmployee?.EmployeeTypeCode, "OWNER", StringComparison.OrdinalIgnoreCase))
                throw new NotFoundException("Власника організації не знайдено");
        }

        if (!string.IsNullOrEmpty(person.GenderId) && !await _db.EnumRecords.AnyAsync(r => r.Id == person.GenderId, cancellationToken))
            person.GenderId = null;
        var staff = await _db.Employees.Include(e => e.Membership).FirstOrDefaultAsync(e => e.Id == employee.Id, cancellationToken);
        var personId = staff != null && MisJson.HasIdentifier(staff.PersonId) ? staff.PersonId : person.Id;
        var storedPerson = await _db.Persons.FirstOrDefaultAsync(p => p.Id == personId, cancellationToken);
        if (storedPerson == null)
        {
            storedPerson = new CmnPerson { Id = personId };
            _db.Persons.Add(storedPerson);
        }
        ApplyCmnPerson(storedPerson, person);
        var departmentId = !string.IsNullOrEmpty(employee.DepartmentId) && departmentIds.Contains(employee.DepartmentId) ? employee.DepartmentId : null;
        if (staff == null)
        {
            staff = new OrgEmployee
            {
                Id = employee.Id,
                PersonId = storedPerson.Id,
                TenantId = organizationId,
                OrganizationId = organizationId,
                Membership = new IdMembership { Id = employee.Id, TenantId = organizationId, UserId = storedPerson.Id, IsActive = true }
            };
            _db.Employees.Add(staff);
        }
        staff.Caption = employee.Caption ?? storedPerson.Caption;
        staff.DepartmentId = departmentId;
        staff.WorkingStartDate = employee.WorkingStartDate;
        staff.OrganizationId = organizationId;
        staff.RecordState = RecordStates.Active;

        if (string.IsNullOrEmpty(owner.EntityId) && bundle.OwnerEhdEmployee != null && !string.IsNullOrEmpty(bundle.OwnerEhdEmployee.Id))
        {
            if (bundle.OwnerParty != null && !string.IsNullOrEmpty(bundle.OwnerParty.Id))
            {
                await UpsertEhdPersonAsync(bundle.OwnerParty, organizationId, cancellationToken);
                bundle.OwnerEhdEmployee.PartyId = bundle.OwnerParty.Id;
            }
            var mapped = ToEhdEmployee(bundle.OwnerEhdEmployee, organizationId, employee.Id);
            var ehd = await _db.EhdEmployees.FirstOrDefaultAsync(e => e.Id == mapped.Id || e.EmployeeId == employee.Id, cancellationToken);
            if (ehd == null) _db.EhdEmployees.Add(mapped);
            else ApplyEhdEmployee(ehd, mapped);
        }
    }

    private async Task<EhdPerson> UpsertEhdPersonAsync(MisEhdPersonRow row, string organizationId, CancellationToken cancellationToken)
    {
        var stored = await _db.EhdPersons.FirstOrDefaultAsync(p => p.Id == row.Id, cancellationToken);
        if (stored == null)
        {
            stored = new EhdPerson { Id = row.Id };
            _db.EhdPersons.Add(stored);
        }
        stored.Caption = row.Caption;
        stored.FirstName = row.FirstName;
        stored.LastName = row.LastName;
        stored.SecondName = row.SecondName;
        stored.BirthDate = row.BirthDate;
        stored.GenderCode = row.GenderCode;
        stored.TaxId = row.TaxId;
        stored.Email = row.Email;
        stored.PersonRequestStatus = row.PersonRequestStatus;
        stored.EhealthId = row.EhealthId;
        stored.OrganizationId = organizationId;
        stored.Discriminator = row.Discriminator;
        stored.EntityId = row.EntityId;
        stored.PositionCode = row.PositionCode;
        stored.NoTaxId = row.NoTaxId;
        stored.EmailVerified = row.EmailVerified;
        stored.RecordState = RecordStates.Active;
        return stored;
    }

    private async Task UpsertOrganizationContactsAsync(MisOrganizationBundle bundle, string organizationId, string? cardId, CancellationToken cancellationToken)
    {
        var addresses = await _db.EhdAddresses.Where(a => a.OrganizationId == organizationId).ToListAsync(cancellationToken);
        var addressIds = IdsOf(bundle.Addresses.Select(a => a.Id));
        foreach (var row in bundle.Addresses.Where(a => !string.IsNullOrEmpty(a.Id)))
        {
            var stored = addresses.FirstOrDefault(a => MisJson.Same(a.Id, row.Id));
            if (stored == null)
            {
                stored = ToAddress(row, organizationId);
                _db.EhdAddresses.Add(stored);
                addresses.Add(stored);
            }
            else ApplyAddress(stored, row, organizationId);
        }
        foreach (var stored in addresses)
            if (!addressIds.Contains(stored.Id) && BelongsToOrganization(stored.EntityId, cardId, organizationId)) stored.RecordState = RecordStates.Deleted;

        var phones = await _db.EhdPhones.Where(p => p.OrganizationId == organizationId).ToListAsync(cancellationToken);
        var phoneIds = IdsOf(bundle.Phones.Select(p => p.Id));
        foreach (var row in bundle.Phones.Where(p => !string.IsNullOrEmpty(p.Id)))
        {
            var stored = phones.FirstOrDefault(p => MisJson.Same(p.Id, row.Id));
            if (stored == null)
            {
                stored = ToPhone(row, organizationId);
                _db.EhdPhones.Add(stored);
                phones.Add(stored);
            }
            else ApplyPhone(stored, row, organizationId);
        }
        foreach (var stored in phones)
            if (!phoneIds.Contains(stored.Id) && BelongsToOrganization(stored.EntityId, cardId, organizationId)) stored.RecordState = RecordStates.Deleted;

        var documents = await _db.EhdDocuments.Where(d => d.OrganizationId == organizationId).ToListAsync(cancellationToken);
        var documentIds = IdsOf(bundle.Documents.Select(d => d.Id));
        foreach (var row in bundle.Documents.Where(d => !string.IsNullOrEmpty(d.Id)))
        {
            var stored = documents.FirstOrDefault(d => MisJson.Same(d.Id, row.Id));
            if (stored == null)
            {
                stored = ToDocument(row, organizationId);
                _db.EhdDocuments.Add(stored);
                documents.Add(stored);
            }
            else ApplyDocument(stored, row, organizationId);
        }
        foreach (var stored in documents)
            if (!documentIds.Contains(stored.Id) && BelongsToOrganization(stored.EntityId, cardId, organizationId)) stored.RecordState = RecordStates.Deleted;
    }

    private async Task UpsertLicensesAsync(MisOrganizationBundle bundle, string organizationId, CancellationToken cancellationToken)
    {
        var storedRows = await _db.EhdLicenses.Where(l => l.OrganizationId == organizationId).ToListAsync(cancellationToken);
        var ids = IdsOf(bundle.Licenses.Select(l => l.Id));
        foreach (var row in bundle.Licenses.Where(l => !string.IsNullOrEmpty(l.Id)))
        {
            var stored = storedRows.FirstOrDefault(l => MisJson.Same(l.Id, row.Id));
            if (stored == null)
            {
                stored = ToLicense(row, organizationId);
                _db.EhdLicenses.Add(stored);
                storedRows.Add(stored);
            }
            else ApplyLicense(stored, row, organizationId);
        }
        foreach (var stored in storedRows)
            if (!ids.Contains(stored.Id)) stored.RecordState = RecordStates.Deleted;
    }

    private async Task UpsertArchivesAsync(MisOrganizationBundle bundle, string organizationId, CancellationToken cancellationToken)
    {
        var storedRows = await _db.EhdArchives.Where(a => a.OrganizationId == organizationId).ToListAsync(cancellationToken);
        var ids = IdsOf(bundle.Archives.Select(a => a.Id));
        foreach (var row in bundle.Archives.Where(a => !string.IsNullOrEmpty(a.Id)))
        {
            var stored = storedRows.FirstOrDefault(a => MisJson.Same(a.Id, row.Id));
            if (stored == null)
            {
                stored = ToArchive(row, organizationId);
                _db.EhdArchives.Add(stored);
                storedRows.Add(stored);
            }
            else ApplyArchive(stored, row, organizationId);
        }
        foreach (var stored in storedRows)
            if (!ids.Contains(stored.Id)) stored.RecordState = RecordStates.Deleted;
    }

    private async Task UpsertEhdDivisionsAsync(MisOrganizationBundle bundle, string organizationId, HashSet<string> departmentIds, CancellationToken cancellationToken)
    {
        var storedRows = await _db.EhdDivisions.Where(d => d.OrganizationId == organizationId).ToListAsync(cancellationToken);
        var accepted = bundle.Divisions.Where(d => !string.IsNullOrEmpty(d.Id) && departmentIds.Contains(d.DepartmentId)).ToList();
        var ids = IdsOf(accepted.Select(d => d.Id));
        foreach (var row in accepted)
        {
            var stored = storedRows.FirstOrDefault(d => MisJson.Same(d.Id, row.Id));
            if (stored == null)
            {
                stored = ToDivision(row, organizationId);
                _db.EhdDivisions.Add(stored);
                storedRows.Add(stored);
            }
            else ApplyEhdDivision(stored, row, organizationId);
        }
        foreach (var stored in storedRows)
            if (!ids.Contains(stored.Id)) stored.RecordState = RecordStates.Deleted;
    }

    private static bool CodeTaken(IEnumerable<TnDivision> divisions, string id, string code) =>
        divisions.Any(d => !MisJson.Same(d.Id, id) && string.Equals(d.Code, code, StringComparison.OrdinalIgnoreCase));

    private static bool BelongsToOrganization(string? entityId, string? cardId, string organizationId) =>
        !MisJson.HasIdentifier(entityId) || MisJson.Same(entityId, cardId) || MisJson.Same(entityId, organizationId);

    private static HashSet<string> IdsOf(IEnumerable<string?> ids) =>
        ids.Where(id => !string.IsNullOrEmpty(id)).Select(id => id!).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static void ApplyCmnPerson(CmnPerson target, MisCmnPersonRow row)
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

    private static void ApplyEhdEmployee(EhdEmployee target, EhdEmployee source)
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

    private static void ApplyEhealth(EhdOrganization target, MisEhealthOrganizationRow row, string organizationId, string ownerId, string? accreditationId)
    {
        var source = ToEhealthOrganization(row, organizationId, ownerId);
        target.Caption = source.Caption;
        target.Edrpou = source.Edrpou;
        target.TypeCode = source.TypeCode;
        target.Email = source.Email;
        target.Website = source.Website;
        target.ReceiverFundsCode = source.ReceiverFundsCode;
        target.Beneficiary = source.Beneficiary;
        target.SecurityRedirectUri = source.SecurityRedirectUri;
        target.PublicOfferConsentText = source.PublicOfferConsentText;
        target.PublicOfferConsent = source.PublicOfferConsent;
        target.EhealthId = source.EhealthId;
        target.OwnerId = source.OwnerId;
        target.AccreditationId = accreditationId;
        target.OrganizationId = organizationId;
        target.EmployeeRequestId = source.EmployeeRequestId;
        target.SecurityClientId = source.SecurityClientId;
        target.Status = source.Status;
        target.IsUpdatedDataInEhealth = source.IsUpdatedDataInEhealth;
        target.NoTaxId = source.NoTaxId;
        target.RecordState = RecordStates.Active;
    }

    private static void ApplyAccreditation(EhdAccreditation target, MisAccreditationRow row, string organizationId)
    {
        var source = ToAccreditation(row, organizationId);
        target.Caption = source.Caption;
        target.CategoryCode = source.CategoryCode;
        target.IssuedDate = source.IssuedDate;
        target.ExpiryDate = source.ExpiryDate;
        target.OrderNo = source.OrderNo;
        target.OrderDate = source.OrderDate;
        target.OrganizationId = organizationId;
        target.RecordState = RecordStates.Active;
    }

    private static void ApplyAddress(EhdAddress target, MisAddressRow row, string organizationId)
    {
        var source = ToAddress(row, organizationId);
        target.Caption = source.Caption;
        target.TypeCode = source.TypeCode;
        target.CountryCode = source.CountryCode;
        target.Area = source.Area;
        target.Region = source.Region;
        target.Settlement = source.Settlement;
        target.SettlementTypeCode = source.SettlementTypeCode;
        target.SettlementId = source.SettlementId;
        target.StreetTypeCode = source.StreetTypeCode;
        target.Street = source.Street;
        target.Building = source.Building;
        target.Apartment = source.Apartment;
        target.Zip = source.Zip;
        target.EntityId = source.EntityId;
        target.RegionId = source.RegionId;
        target.AreaId = source.AreaId;
        target.StreetId = source.StreetId;
        target.OrganizationId = organizationId;
        target.RecordState = RecordStates.Active;
    }

    private static void ApplyPhone(EhdPhone target, MisPhoneRow row, string organizationId)
    {
        var source = ToPhone(row, organizationId);
        target.Caption = source.Caption;
        target.TypeCode = source.TypeCode;
        target.Number = source.Number;
        target.EntityId = source.EntityId;
        target.OrganizationId = organizationId;
        target.RecordState = RecordStates.Active;
    }

    private static void ApplyDocument(EhdDocument target, MisDocumentRow row, string organizationId)
    {
        var source = ToDocument(row, organizationId);
        target.Caption = source.Caption;
        target.TypeCode = source.TypeCode;
        target.Number = source.Number;
        target.IssuedBy = source.IssuedBy;
        target.IssuedAt = source.IssuedAt;
        target.EntityId = source.EntityId;
        target.IssuingCountry = source.IssuingCountry;
        target.OrganizationId = organizationId;
        target.RecordState = RecordStates.Active;
    }

    private static void ApplyLicense(EhdLicense target, MisLicenseRow row, string organizationId)
    {
        var source = ToLicense(row, organizationId);
        target.Caption = source.Caption;
        target.TypeCode = source.TypeCode;
        target.LicenseNumber = source.LicenseNumber;
        target.IssuedBy = source.IssuedBy;
        target.IssuedDate = source.IssuedDate;
        target.ExpiryDate = source.ExpiryDate;
        target.ActiveFromDate = source.ActiveFromDate;
        target.WhatLicensed = source.WhatLicensed;
        target.OrderNo = source.OrderNo;
        target.EntityId = source.EntityId;
        target.IsPrimary = source.IsPrimary;
        target.OrganizationId = organizationId;
        target.RecordState = RecordStates.Active;
    }

    private static void ApplyArchive(EhdArchive target, MisArchiveRow row, string organizationId)
    {
        var source = ToArchive(row, organizationId);
        target.Caption = source.Caption;
        target.Date = source.Date;
        target.Place = source.Place;
        target.EntityId = source.EntityId;
        target.OrganizationId = organizationId;
        target.RecordState = RecordStates.Active;
    }

    private static void ApplyEhdDivision(EhdDivision target, MisDivisionRow row, string organizationId)
    {
        var source = ToDivision(row, organizationId);
        target.Caption = source.Caption;
        target.Name = source.Name;
        target.TypeCode = source.TypeCode;
        target.ExternalId = source.ExternalId;
        target.Email = source.Email;
        target.LocationLatitude = source.LocationLatitude;
        target.LocationLongitude = source.LocationLongitude;
        target.EhealthId = source.EhealthId;
        target.Discriminator = source.Discriminator;
        target.DepartmentId = source.DepartmentId;
        target.Status = source.Status;
        target.LegalEntityId = source.LegalEntityId;
        target.OrganizationId = organizationId;
        target.IsFullySynced = source.IsFullySynced;
        target.IsSyncedWithEhealth = source.IsSyncedWithEhealth;
        target.RecordState = RecordStates.Active;
    }

    private async Task<HashSet<string>> EnsureDepartmentTypesAsync(IEnumerable<MisDepartmentRow> departments, CancellationToken cancellationToken)
    {
        var rows = departments.Select(d => d.DepartmentType).Where(row => row != null && MisJson.HasIdentifier(row.Id))
            .GroupBy(row => row!.Id, StringComparer.OrdinalIgnoreCase).Select(group => group.First()!).ToList();
        var referenced = departments.Select(d => d.DepartmentTypeId).Where(MisJson.HasIdentifier).Select(id => id!).Concat(rows.Select(row => row.Id))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var known = (await _db.EnumRecords.AsNoTracking().Where(r => referenced.Contains(r.Id)).Select(r => r.Id).ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            if (!known.Add(row.Id)) continue;
            _db.EnumRecords.Add(new CmnEnumRecord
            {
                Id = row.Id,
                Caption = row.Caption,
                Code = row.Code,
                EnumType = string.IsNullOrWhiteSpace(row.EnumType) ? "DepartmentType" : row.EnumType,
                ValueType = row.ValueType,
                RecordState = RecordStates.Active
            });
        }
        return known;
    }

    private async Task<string> FallbackDepartmentTypeIdAsync(CancellationToken cancellationToken)
    {
        var id = await _db.EnumRecords.AsNoTracking()
            .Where(r => r.EnumType == "DepartmentType" && r.RecordState == RecordStates.Active)
            .OrderBy(r => r.Code)
            .Select(r => r.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (string.IsNullOrEmpty(id)) throw new NotFoundException("У довіднику немає типу підрозділу");
        return id;
    }

    private static EhdOrganization ToEhealthOrganization(MisEhealthOrganizationRow row, string organizationId, string? ownerId) => new()
    {
        Id = row.Id,
        Caption = row.Caption,
        Edrpou = row.Edrpou,
        TypeCode = row.TypeCode,
        Email = row.Email,
        Website = row.Website,
        ReceiverFundsCode = row.ReceiverFundsCode,
        Beneficiary = row.Beneficiary,
        SecurityRedirectUri = row.SecurityRedirectUri,
        PublicOfferConsentText = row.PublicOfferConsentText,
        PublicOfferConsent = row.PublicOfferConsent,
        EhealthId = row.EhealthId,
        OwnerId = ownerId ?? row.OwnerId,
        AccreditationId = string.IsNullOrEmpty(row.AccreditationId) ? null : row.AccreditationId,
        OrganizationId = organizationId,
        EmployeeRequestId = row.EmployeeRequestId,
        SecurityClientId = row.SecurityClientId,
        Status = row.Status,
        IsUpdatedDataInEhealth = row.IsUpdatedDataInEhealth,
        NoTaxId = row.NoTaxId,
        RecordState = RecordStates.Active
    };

    private static EhdDivision ToDivision(MisDivisionRow row, string organizationId) => new()
    {
        Id = row.Id,
        Caption = row.Caption,
        Name = row.Name,
        TypeCode = row.TypeCode,
        ExternalId = row.ExternalId,
        Email = row.Email,
        LocationLatitude = row.LocationLatitude,
        LocationLongitude = row.LocationLongitude,
        EhealthId = row.EhealthId,
        Discriminator = row.Discriminator,
        DepartmentId = row.DepartmentId,
        Status = row.Status,
        LegalEntityId = row.LegalEntityId,
        OrganizationId = organizationId,
        IsFullySynced = row.IsFullySynced,
        IsSyncedWithEhealth = row.IsSyncedWithEhealth,
        RecordState = RecordStates.Active
    };

    internal static EhdEmployee ToEhdEmployee(MisEhdEmployeeRow row, string organizationId, string employeeId) => new()
    {
        Id = row.Id,
        Caption = row.Caption,
        DivisionId = row.DivisionId,
        LegalEntityId = row.LegalEntityId,
        PositionCode = row.PositionCode,
        StartDate = row.StartDate,
        EndDate = row.EndDate,
        EmployeeTypeCode = row.EmployeeTypeCode,
        EhealthId = row.EhealthId,
        EhealthRequestId = row.EhealthRequestId,
        PartyId = string.IsNullOrEmpty(row.PartyId) ? row.Id : row.PartyId,
        EmployeeId = employeeId,
        OrganizationId = organizationId,
        RequestStatus = row.RequestStatus,
        Status = row.Status,
        IsFullySynced = row.IsFullySynced,
        EhealthUpdatedAt = row.EhealthUpdatedAt,
        IsSyncedWithEhealth = row.IsSyncedWithEhealth,
        EhealthPartyId = row.EhealthPartyId,
        RecordState = RecordStates.Active
    };

    private static EhdAddress ToAddress(MisAddressRow row, string organizationId) => new()
    {
        Id = row.Id, Caption = row.Caption, TypeCode = row.TypeCode, CountryCode = row.CountryCode, Area = row.Area, Region = row.Region,
        Settlement = row.Settlement, SettlementTypeCode = row.SettlementTypeCode, SettlementId = row.SettlementId, StreetTypeCode = row.StreetTypeCode,
        Street = row.Street, Building = row.Building, Apartment = row.Apartment, Zip = row.Zip, EntityId = row.EntityId, RegionId = row.RegionId,
        AreaId = row.AreaId, StreetId = row.StreetId, OrganizationId = organizationId, RecordState = RecordStates.Active
    };

    private static EhdPhone ToPhone(MisPhoneRow row, string organizationId) => new()
    {
        Id = row.Id, Caption = row.Caption, TypeCode = row.TypeCode, Number = row.Number, EntityId = row.EntityId, OrganizationId = organizationId, RecordState = RecordStates.Active
    };

    private static EhdDocument ToDocument(MisDocumentRow row, string organizationId) => new()
    {
        Id = row.Id, Caption = row.Caption, TypeCode = row.TypeCode, Number = row.Number, IssuedBy = row.IssuedBy, IssuedAt = row.IssuedAt,
        EntityId = row.EntityId, IssuingCountry = row.IssuingCountry, OrganizationId = organizationId, RecordState = RecordStates.Active
    };

    private static EhdAccreditation ToAccreditation(MisAccreditationRow row, string organizationId) => new()
    {
        Id = row.Id, Caption = row.Caption, CategoryCode = row.CategoryCode, IssuedDate = row.IssuedDate, ExpiryDate = row.ExpiryDate,
        OrderNo = row.OrderNo, OrderDate = row.OrderDate, OrganizationId = organizationId, RecordState = RecordStates.Active
    };

    private static EhdLicense ToLicense(MisLicenseRow row, string organizationId) => new()
    {
        Id = row.Id, Caption = row.Caption, TypeCode = row.TypeCode, LicenseNumber = row.LicenseNumber, IssuedBy = row.IssuedBy,
        IssuedDate = row.IssuedDate, ExpiryDate = row.ExpiryDate, ActiveFromDate = row.ActiveFromDate, WhatLicensed = row.WhatLicensed,
        OrderNo = row.OrderNo, EntityId = row.EntityId, IsPrimary = row.IsPrimary, OrganizationId = organizationId, RecordState = RecordStates.Active
    };

    private static EhdArchive ToArchive(MisArchiveRow row, string organizationId) => new()
    {
        Id = row.Id, Caption = row.Caption, Date = row.Date, Place = row.Place, EntityId = row.EntityId, OrganizationId = organizationId, RecordState = RecordStates.Active
    };

    private static string ShortCode(string? code, string id)
    {
        var value = string.IsNullOrWhiteSpace(code) ? id.Replace("-", "", StringComparison.Ordinal) : code.Trim();
        return value.Length <= 10 ? value : value[..10];
    }

    private static string? Trim(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = value.Trim();
        return text.Length <= max ? text : text[..max];
    }
}
