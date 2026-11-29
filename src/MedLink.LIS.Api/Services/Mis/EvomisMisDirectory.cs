using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Localization;

namespace MedLink.LIS.Api.Services.Mis;

/// <summary>
/// Читає вже наявні GET МІС evomis. Картку на кожен рядок списку не запитує.
/// Токен і персональні дані в журнал не пише.
/// </summary>
public sealed class EvomisMisDirectory : IMisDirectory
{
    public static string AddressIsNotConfigured => ApiText.Mis.MessageAddressNotConfigured;
    private const int PageSize = 100;
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(3);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly Dictionary<string, List<JsonElement>> _listedEmployees = new(StringComparer.OrdinalIgnoreCase);
    private readonly IHttpContextAccessor _http;

    public EvomisMisDirectory(IHttpClientFactory httpClientFactory, IHttpContextAccessor http)
    {
        _httpClientFactory = httpClientFactory;
        _http = http;
    }

    public async Task<IReadOnlyList<MisOrganizationSummary>> OrganizationsAsync(string? baseUrl, CancellationToken cancellationToken = default)
    {
        var organizations = await PageAsync(baseUrl, "api/Organization", null, cancellationToken);
        var ehealth = await PageAsync(baseUrl, "api/EhealthOrganization", null, cancellationToken);
        var byOrganization = ehealth.Where(MisJson.IsActive)
            .Select(row => (OrganizationId: MisJson.Str(row, "organizationId"), Row: row))
            .Where(row => MisJson.HasIdentifier(row.OrganizationId))
            .GroupBy(row => row.OrganizationId!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().Row, StringComparer.OrdinalIgnoreCase);

        return organizations.Where(MisJson.IsActive).Select(row =>
        {
            var id = MisJson.IdOf(row);
            byOrganization.TryGetValue(id, out var profile);
            return new MisOrganizationSummary
            {
                Id = id,
                Caption = MisJson.Str(row, "caption"),
                Edrpou = profile.ValueKind == JsonValueKind.Undefined ? null : MisJson.Str(profile, "edrpou"),
                EhealthId = profile.ValueKind == JsonValueKind.Undefined ? null : MisJson.Str(profile, "ehealthId")
            };
        }).Where(row => !string.IsNullOrEmpty(row.Id)).ToList();
    }

    public async Task<MisOrganizationBundle?> OrganizationAsync(string organizationId, string? baseUrl, CancellationToken cancellationToken = default) =>
        (await OrganizationPackageAsync(organizationId, baseUrl, cancellationToken))?.Bundle;

    /// <summary>
    /// Уся організація одним запитом до МІС: картка, підрозділи, місця провадження, власник і співробітники.
    /// Окремих api/EhealthDivision, api/EhealthOrganization/ext і api/EhealthEmployee тут немає.
    /// </summary>
    public async Task<MisOrganizationPackage?> OrganizationPackageAsync(string organizationId, string? baseUrl, CancellationToken cancellationToken = default)
    {
        var id = organizationId?.Trim() ?? "";
        if (id.Length == 0) return null;

        var json = await GetJsonAsync(baseUrl, "api/AdminOrganization/package", OrganizationQuery(id), null, cancellationToken);
        if (json.ValueKind != JsonValueKind.Object) return null;

        var organization = MisJson.Child(json, "organization");
        var bundle = new MisOrganizationBundle { Organization = MapOrganization(organization ?? default, id, null) };

        var ehealth = MisJson.Child(json, "ehealthOrganization");
        if (ehealth != null && MisJson.IsActive(ehealth.Value)) bundle.EhealthOrganization = MapEhealthOrganization(ehealth.Value, id);

        bundle.Departments = MisJson.Children(json, "departments").Where(MisJson.IsActive)
            .Select(row => MapDepartment(row, id)).Where(row => !string.IsNullOrEmpty(row.Id)).ToList();
        bundle.Divisions = MisJson.Children(json, "divisions").Where(MisJson.IsActive)
            .Select(row => MapDivision(row, id, "EhealthDivision"))
            .Concat(MisJson.Children(json, "licensedUnits").Where(MisJson.IsActive).Select(row => MapDivision(row, id, "EhealthLicensedUnit")))
            .Where(row => !string.IsNullOrEmpty(row.Id)).ToList();

        var employeeRows = MisJson.Children(json, "employees").Where(MisJson.ApprovedEmployee).ToList();
        var employees = employeeRows
            .Select(row => MapEmployeeBundle(row, id, MisJson.Str(row, "employeeId") ?? MisJson.IdOf(row)))
            .Where(row => !string.IsNullOrEmpty(row.Employee.Id))
            .ToList();

        var card = MisJson.Child(json, "card");
        if (card != null) MapCard(bundle, card.Value, id);
        MapPackageOwner(bundle, json, id, employeeRows);

        return new MisOrganizationPackage { Bundle = bundle, Employees = employees };
    }

    /// <summary>Власник приходить окремими блоками пакета; якщо їх немає — шукаємо серед співробітників.</summary>
    private static void MapPackageOwner(MisOrganizationBundle bundle, JsonElement root, string organizationId, List<JsonElement> employees)
    {
        var owner = MisJson.Child(root, "owner");
        if (owner != null && MisJson.IsActive(owner.Value))
        {
            bundle.Owner = MapPerson(owner.Value, organizationId, "EhealthOrganizationOwner");
            if (bundle.EhealthOrganization != null && string.IsNullOrEmpty(bundle.EhealthOrganization.OwnerId))
                bundle.EhealthOrganization.OwnerId = bundle.Owner.Id;
        }

        var person = MisJson.Child(root, "ownerPerson");
        var employee = MisJson.Child(root, "ownerEmployee");
        if (person != null && employee != null)
        {
            var ownerPerson = MapCmnPerson(person.Value);
            var ownerId = MisJson.IdOf(employee.Value);
            if (string.IsNullOrEmpty(ownerPerson.Id)) ownerPerson.Id = ownerId;
            bundle.OwnerPerson = ownerPerson;
            bundle.OwnerEmployee = new MisOrgEmployeeRow
            {
                Id = string.IsNullOrEmpty(ownerId) ? ownerPerson.Id : ownerId,
                Caption = MisJson.Str(employee.Value, "caption") ?? ownerPerson.Caption,
                PersonId = MisJson.Str(employee.Value, "personId") ?? ownerPerson.Id,
                DepartmentId = MisJson.Str(employee.Value, "departmentId") ?? MisJson.Str(employee.Value, "divisionId"),
                WorkingStartDate = MisJson.Date(employee.Value, "startDate") ?? MisJson.Date(employee.Value, "workingStartDate")
            };
            var ehd = MisJson.Child(root, "ownerEhealthEmployee");
            if (ehd != null)
            {
                var mapped = MapEmployeeBundle(ehd.Value, organizationId, bundle.OwnerEmployee.Id);
                bundle.OwnerEhdEmployee = mapped.EhdEmployee;
                bundle.OwnerParty = mapped.Party;
            }
        }
        else
        {
            MapOwnerStaff(bundle, employees, organizationId);
        }
        if (bundle.Roles.Count == 0)
            bundle.Roles = MisJson.Children(root, "ownerProfiles").Select(MapRole).Where(item => !string.IsNullOrEmpty(item.Code)).ToList();
        bundle.OwnerEmployeeSpecialities = MisJson.Children(root, "ownerSpecialities").Concat(MisJson.Children(root, "ownerEmployeeSpecialities"))
            .Select(item => MapEmployeeSpeciality(item, bundle.OwnerEmployee?.Id ?? ""))
            .Where(item => !string.IsNullOrEmpty(item.Id) && !string.IsNullOrEmpty(item.SpecialityId)).ToList();
        bundle.OwnerEhealthSpecialities = MisJson.Children(root, "ownerEhealthSpecialities").Concat(MisJson.Children(root, "ownerEhdSpecialities"))
            .Select(item => MapEhdSpeciality(item, organizationId, bundle.OwnerEhdEmployee?.Id ?? ""))
            .Where(item => !string.IsNullOrEmpty(item.Id)).ToList();
        if (string.IsNullOrEmpty(bundle.Owner?.EntityId) && bundle.OwnerParty != null) bundle.Owner ??= bundle.OwnerParty;
    }

    public async Task<IReadOnlyList<MisEmployeeSummary>> EmployeesWithoutAccountAsync(string organizationId, string? baseUrl, CancellationToken cancellationToken = default)
    {
        var json = await GetJsonAsync(baseUrl, "api/AdminOrganization/synced-employees-without-account", OrganizationQuery(organizationId), null, cancellationToken);
        return MisJson.AsArray(json).Where(MisJson.IsActive).Select(MapAccountlessEmployee).Where(row => !string.IsNullOrEmpty(row.Id)).ToList();
    }

    public async Task<MisEmployeeBundle?> EmployeeAsync(string organizationId, string employeeId, string? baseUrl, CancellationToken cancellationToken = default)
    {
        var rows = await EmployeesPageAsync(baseUrl, organizationId, cancellationToken);
        var match = rows.FirstOrDefault(row => Belongs(row, organizationId) && MisJson.ApprovedEmployee(row) &&
            (MisJson.Same(MisJson.Str(row, "employeeId"), employeeId) || MisJson.Same(MisJson.IdOf(row), employeeId)));
        if (match.ValueKind == JsonValueKind.Undefined) return null;
        var card = await GetObjectAsync(baseUrl, $"api/EhealthEmployee/Ext/{MisJson.IdOf(match)}", cancellationToken) ?? match;
        return MapEmployeeBundle(card, organizationId, employeeId);
    }

    /// <summary>Один список співробітників організації на прохід; у межах однієї операції читається не більше ніж раз.</summary>
    private Task<List<JsonElement>> EmployeesPageAsync(string? baseUrl, string organizationId, CancellationToken cancellationToken)
    {
        var key = (baseUrl?.Trim() ?? "") + "|" + organizationId;
        if (_listedEmployees.TryGetValue(key, out var cached)) return Task.FromResult(cached);
        return LoadEmployeesAsync(key, baseUrl, organizationId, cancellationToken);
    }

    private async Task<List<JsonElement>> LoadEmployeesAsync(string key, string? baseUrl, string organizationId, CancellationToken cancellationToken)
    {
        var rows = await PageAsync(baseUrl, "api/EhealthEmployee", OrganizationQuery(organizationId), cancellationToken);
        _listedEmployees[key] = rows;
        return rows;
    }

    private async Task<List<JsonElement>> PageAsync(string? baseUrl, string path, IReadOnlyDictionary<string, string?>? query, CancellationToken cancellationToken)
    {
        var all = new List<JsonElement>();
        for (var page = 1; page <= 100; page++)
        {
            var rows = MisJson.AsArray(await GetJsonAsync(baseUrl, path, query, page, cancellationToken));
            if (rows.Count == 0) break;
            all.AddRange(rows);
            if (rows.Count < PageSize) break;
        }
        return all;
    }

    private async Task<JsonElement?> GetObjectAsync(string? baseUrl, string path, CancellationToken cancellationToken)
    {
        var json = await GetJsonAsync(baseUrl, path, null, null, cancellationToken);
        return json.ValueKind == JsonValueKind.Object ? json.Clone() : null;
    }

    private async Task<JsonElement> GetJsonAsync(string? baseUrl, string path, IReadOnlyDictionary<string, string?>? query, int? page, CancellationToken cancellationToken)
    {
        var root = baseUrl?.Trim().TrimEnd('/') ?? "";
        if (root.Length == 0) throw new LisException(400, ApiText.Common.Mis, AddressIsNotConfigured);

        var parts = new List<string>();
        if (page != null)
        {
            parts.Add("pageSize=" + PageSize.ToString(System.Globalization.CultureInfo.InvariantCulture));
            parts.Add("pageNumber=" + page.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        if (query != null)
        {
            foreach (var pair in query)
                if (!string.IsNullOrEmpty(pair.Value)) parts.Add(Uri.EscapeDataString(pair.Key) + "=" + Uri.EscapeDataString(pair.Value));
        }
        var url = root + "/" + path.TrimStart('/');
        if (parts.Count > 0) url += "?" + string.Join("&", parts);

        var client = _httpClientFactory.CreateClient(nameof(EvomisMisDirectory));
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        var authorization = _http.HttpContext?.Request.Headers.Authorization.ToString();
        if (!string.IsNullOrWhiteSpace(authorization)) request.Headers.TryAddWithoutValidation("Authorization", authorization);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var response = await client.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            var wait = RetryDelay(response);
            if (wait > TimeSpan.Zero) await Task.Delay(wait, cancellationToken);
            using var retry = await client.SendAsync(Clone(request), cancellationToken);
            if (retry.IsSuccessStatusCode) return await ReadJsonAsync(retry, cancellationToken);
            throw new LisException((int)retry.StatusCode, ApiText.Common.Mis, ApiText.Mis.MessageMisRequestFailed((int)retry.StatusCode));
        }
        if (!response.IsSuccessStatusCode)
            throw new LisException((int)response.StatusCode, ApiText.Common.Mis, ApiText.Mis.MessageMisRequestFailed((int)response.StatusCode));
        return await ReadJsonAsync(response, cancellationToken);
    }

    /// <summary>Не більше кількох секунд: довге очікування в запиті адміністратора неприйнятне.</summary>
    private static TimeSpan RetryDelay(HttpResponseMessage response)
    {
        var retryAfter = response.Headers.RetryAfter;
        if (retryAfter?.Delta is { } delta) return delta > MaxRetryDelay ? MaxRetryDelay : delta;
        if (retryAfter?.Date is { } date)
        {
            var wait = date - DateTimeOffset.UtcNow;
            if (wait < TimeSpan.Zero) return TimeSpan.Zero;
            return wait > MaxRetryDelay ? MaxRetryDelay : wait;
        }
        return TimeSpan.Zero;
    }

    private static HttpRequestMessage Clone(HttpRequestMessage request)
    {
        var clone = new HttpRequestMessage(request.Method, request.RequestUri);
        foreach (var header in request.Headers) clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
        return clone;
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(body)) return default;
        using var document = JsonDocument.Parse(body);
        return document.RootElement.Clone();
    }

    private static Dictionary<string, string?> OrganizationQuery(string organizationId) => new() { ["organizationId"] = organizationId };

    private static bool Belongs(JsonElement row, string organizationId)
    {
        var value = MisJson.Str(row, "organizationId");
        return MisJson.HasIdentifier(value) && MisJson.Same(value, organizationId);
    }

    private static MisOrganizationRow MapOrganization(JsonElement row, string organizationId, string? caption) => new()
    {
        Id = organizationId,
        Caption = row.ValueKind == JsonValueKind.Undefined ? caption : MisJson.Str(row, "caption") ?? caption,
        FullName = row.ValueKind == JsonValueKind.Undefined ? null : MisJson.Str(row, "fullName"),
        Code = row.ValueKind == JsonValueKind.Undefined ? null : MisJson.Str(row, "code"),
        ParentId = row.ValueKind == JsonValueKind.Undefined ? null : MisJson.Str(row, "parentId"),
        Description = row.ValueKind == JsonValueKind.Undefined ? null : MisJson.Str(row, "description"),
        Category = row.ValueKind == JsonValueKind.Undefined ? null : MisJson.Str(row, "category"),
        AllowsOperatingWithoutEhealth = row.ValueKind != JsonValueKind.Undefined && MisJson.Bool(row, "allowsOperatingWithoutEhealth")
    };

    private static MisEhealthOrganizationRow MapEhealthOrganization(JsonElement row, string organizationId) => new()
    {
        Id = MisJson.IdOf(row),
        Caption = MisJson.Str(row, "caption"),
        Edrpou = MisJson.Str(row, "edrpou"),
        TypeCode = MisJson.Str(row, "typeCode"),
        Email = MisJson.Str(row, "email"),
        Website = MisJson.Str(row, "website"),
        ReceiverFundsCode = MisJson.Str(row, "receiverFundsCode"),
        Beneficiary = MisJson.Str(row, "beneficiary"),
        SecurityRedirectUri = MisJson.Str(row, "securityRedirectUri"),
        PublicOfferConsentText = MisJson.Str(row, "publicOfferConsentText"),
        PublicOfferConsent = MisJson.Bool(row, "publicOfferConsent"),
        EhealthId = MisJson.Str(row, "ehealthId"),
        OwnerId = MisJson.Str(row, "ownerId") ?? "",
        AccreditationId = MisJson.Str(row, "accreditationId"),
        OrganizationId = organizationId,
        EmployeeRequestId = MisJson.Str(row, "employeeRequestId"),
        SecurityClientId = MisJson.Str(row, "securityClientId"),
        Status = MisJson.IntRequired(row, "status"),
        IsUpdatedDataInEhealth = MisJson.Bool(row, "isUpdatedDataInEhealth"),
        NoTaxId = MisJson.Bool(row, "noTaxId")
    };

    private static MisDepartmentRow MapDepartment(JsonElement row, string organizationId)
    {
        var type = MisJson.Child(row, "departmentType");
        var typeId = MisJson.Str(row, "departmentTypeId") ?? (type == null ? null : MisJson.IdOf(type.Value));
        return new MisDepartmentRow
        {
            Id = MisJson.IdOf(row),
            Caption = MisJson.Str(row, "caption"),
            FullName = MisJson.Str(row, "fullName"),
            Code = MisJson.Str(row, "code"),
            ParentId = MisJson.Str(row, "parentId"),
            Description = MisJson.Str(row, "description"),
            ZipCode = MisJson.Str(row, "zipCode"),
            Category = MisJson.Str(row, "category"),
            Location = MisJson.Str(row, "location"),
            DepartmentTypeId = typeId,
            OrganizationId = organizationId,
            DepartmentType = type == null || string.IsNullOrEmpty(typeId) ? null : new MisEnumRow
            {
                Id = typeId,
                Caption = MisJson.Str(type.Value, "caption"),
                Code = MisJson.Str(type.Value, "code"),
                EnumType = MisJson.Str(type.Value, "enumType") ?? "DepartmentType",
                ValueType = MisJson.IntRequired(type.Value, "valueType")
            }
        };
    }

    private static MisDivisionRow MapDivision(JsonElement row, string organizationId, string discriminator) => new()
    {
        Id = MisJson.IdOf(row),
        Caption = MisJson.Str(row, "caption"),
        Name = MisJson.Str(row, "name"),
        TypeCode = MisJson.Str(row, "typeCode"),
        ExternalId = MisJson.Str(row, "externalId"),
        Email = MisJson.Str(row, "email"),
        LocationLatitude = Coordinate(MisJson.Dec(row, "locationLatitude"), 90m),
        LocationLongitude = Coordinate(MisJson.Dec(row, "locationLongitude"), 180m),
        EhealthId = MisJson.Str(row, "ehealthId"),
        Discriminator = MisJson.Str(row, "discriminator") ?? discriminator,
        DepartmentId = MisJson.Str(row, "departmentId") ?? "",
        Status = MisJson.IntRequired(row, "status"),
        LegalEntityId = MisJson.Str(row, "legalEntityId"),
        OrganizationId = organizationId,
        IsFullySynced = MisJson.Str(row, "isFullySynced") == null || MisJson.Bool(row, "isFullySynced"),
        IsSyncedWithEhealth = MisJson.Bool(row, "isSyncedWithEhealth")
    };

    /// <summary>
    /// Координата підрозділу з МІС. Колонка — numeric(18,2), а МІС інколи віддає сміття
    /// (11111111111111110000, 50000000.43499). Значення поза діапазоном або з зайвою точністю
    /// замінюємо нулем, щоб збереження не падало на переповненні.
    /// </summary>
    private static decimal Coordinate(decimal value, decimal limit)
    {
        if (value < -limit || value > limit) return 0m;
        if (decimal.Round(value, 2) != value) return 0m;
        return value;
    }

    private static void MapCard(MisOrganizationBundle bundle, JsonElement card, string organizationId)
    {
        var owner = MisJson.Child(card, "owner");
        if (owner != null && MisJson.IsActive(owner.Value))
        {
            bundle.Owner = MapPerson(owner.Value, organizationId, "EhealthOrganizationOwner");
            if (bundle.EhealthOrganization != null && string.IsNullOrEmpty(bundle.EhealthOrganization.OwnerId))
                bundle.EhealthOrganization.OwnerId = bundle.Owner.Id;
        }
        var address = MisJson.Child(card, "residenceAddress");
        if (address != null && MisJson.IsActive(address.Value) && !string.IsNullOrEmpty(MisJson.IdOf(address.Value))) bundle.Addresses.Add(MapAddress(address.Value));
        bundle.Addresses.AddRange(MisJson.Children(card, "addresses").Where(MisJson.IsActive).Select(MapAddress).Where(row => !string.IsNullOrEmpty(row.Id)));
        bundle.Phones.AddRange(MisJson.Children(card, "phones").Where(MisJson.IsActive).Select(MapPhone).Where(row => !string.IsNullOrEmpty(row.Id)));
        bundle.Documents.AddRange(MisJson.Children(card, "documents").Where(MisJson.IsActive).Select(row => MapDocument(row, organizationId)).Where(row => !string.IsNullOrEmpty(row.Id)));
        var accreditation = MisJson.Child(card, "accreditation");
        if (accreditation != null && MisJson.IsActive(accreditation.Value) && !string.IsNullOrEmpty(MisJson.IdOf(accreditation.Value)))
            bundle.Accreditation = MapAccreditation(accreditation.Value, organizationId);
        bundle.Licenses.AddRange(MisJson.Children(card, "licenses").Where(MisJson.IsActive).Select(row => MapLicense(row, organizationId)).Where(row => !string.IsNullOrEmpty(row.Id)));
        bundle.Archives.AddRange(MisJson.Children(card, "archives").Where(MisJson.IsActive).Select(row => MapArchive(row, organizationId)).Where(row => !string.IsNullOrEmpty(row.Id)));
    }

    /// <summary>
    /// Власник визначається ідентичністю, а не employee_type_code: МІС не надсилає 'OWNER'
    /// (у власника там 'SPECIALIST'). Тому шукаємо за ehd_organization.owner_id -> ehd_person.entity_id.
    /// </summary>
    private static void MapOwnerStaff(MisOrganizationBundle bundle, List<JsonElement> employees, string organizationId)
    {
        JsonElement? match = null;
        if (!string.IsNullOrEmpty(bundle.Owner?.EntityId))
            match = Find(employees, row => MisJson.Same(MisJson.Str(row, "personId"), bundle.Owner.EntityId) || MisJson.Same(PersonId(row), bundle.Owner.EntityId));
        if (match == null && !string.IsNullOrEmpty(bundle.EhealthOrganization?.OwnerId))
        {
            var ownerId = bundle.EhealthOrganization.OwnerId;
            match = Find(employees, row => MisJson.ApprovedEmployee(row) &&
                (MisJson.Same(MisJson.Str(row, "personId"), ownerId) || MisJson.Same(PersonId(row), ownerId)));
        }
        if (match == null) return;
        var mapped = MapEmployeeBundle(match.Value, organizationId, MisJson.Str(match.Value, "employeeId") ?? MisJson.IdOf(match.Value));
        bundle.OwnerPerson = mapped.Person;
        bundle.OwnerEmployee = mapped.Employee;
        bundle.OwnerEhdEmployee = mapped.EhdEmployee;
        bundle.OwnerParty = mapped.Party;
        if (string.IsNullOrEmpty(bundle.Owner?.EntityId)) bundle.Owner ??= mapped.Party;
    }

    private static JsonElement? Find(List<JsonElement> rows, Func<JsonElement, bool> predicate)
    {
        foreach (var row in rows)
            if (row.ValueKind != JsonValueKind.Undefined && predicate(row)) return row;
        return null;
    }

    private static MisEmployeeSummary MapAccountlessEmployee(JsonElement row) => new()
    {
        Id = MisJson.Str(row, "employeeId") ?? "",
        Name = MisJson.Str(row, "caption"),
        Department = MisJson.Str(row, "departmentCaption"),
        UserIdIsEmpty = true
    };

    private static MisEmployeeBundle MapEmployeeBundle(JsonElement row, string organizationId, string employeeId)
    {
        var personElement = MisJson.Child(row, "person") ?? (MisJson.Child(row, "employee") is { } employee ? MisJson.Child(employee, "person") : null);
        var person = personElement == null ? new MisCmnPersonRow { Id = PersonId(row) ?? Guid.NewGuid().ToString() } : MapCmnPerson(personElement.Value);
        if (string.IsNullOrEmpty(person.Id)) person.Id = PersonId(row) ?? Guid.NewGuid().ToString();
        person.UserId ??= MisJson.Str(row, "userId");
        var employeeRow = new MisOrgEmployeeRow
        {
            Id = string.IsNullOrEmpty(employeeId) ? MisJson.Str(row, "employeeId") ?? MisJson.IdOf(row) : employeeId,
            Caption = MisJson.Str(row, "caption") ?? person.Caption,
            PersonId = person.Id,
            DepartmentId = MisJson.Str(row, "departmentId") ?? MisJson.Str(row, "divisionId"),
            WorkingStartDate = MisJson.Date(row, "startDate") ?? MisJson.Date(row, "workingStartDate")
        };
        var partyElement = MisJson.Child(row, "party");
        var party = partyElement == null ? null : MapPerson(partyElement.Value, organizationId, "EhealthEmployeeParty");
        var ehd = new MisEhdEmployeeRow
        {
            Id = MisJson.Str(row, "employeeId") != null && !MisJson.Same(MisJson.Str(row, "employeeId"), MisJson.IdOf(row)) ? MisJson.IdOf(row) : MisJson.Str(row, "ehealthEmployeeId") ?? MisJson.IdOf(row),
            Caption = MisJson.Str(row, "caption"),
            DivisionId = MisJson.Str(row, "divisionId"),
            LegalEntityId = MisJson.Str(row, "legalEntityId"),
            PositionCode = MisJson.Str(row, "positionCode"),
            StartDate = MisJson.Date(row, "startDate"),
            EndDate = MisJson.Date(row, "endDate"),
            EmployeeTypeCode = MisJson.Str(row, "employeeTypeCode"),
            EhealthId = MisJson.Str(row, "ehealthId"),
            EhealthRequestId = MisJson.Str(row, "ehealthRequestId"),
            PartyId = party?.Id ?? MisJson.Str(row, "partyId") ?? "",
            EmployeeId = employeeRow.Id,
            OrganizationId = organizationId,
            RequestStatus = MisJson.IntRequired(row, "requestStatus"),
            Status = MisJson.EmployeeStatus(row) ?? MisJson.IntRequired(row, "status"),
            EhealthPartyId = MisJson.Str(row, "ehealthPartyId")
        };
        if (string.IsNullOrEmpty(ehd.Id)) ehd.Id = Guid.NewGuid().ToString();
        var bundle = new MisEmployeeBundle { Person = person, Employee = employeeRow, EhdEmployee = ehd, Party = party };
        bundle.Roles = MisJson.Children(row, "profiles").Select(MapRole).Where(item => !string.IsNullOrEmpty(item.Code)).ToList();
        bundle.EhealthSpecialities = MisJson.Children(row, "ehealthSpecialities")
            .Concat(MisJson.Children(row, "ehdSpecialities"))
            .Select(item => MapEhdSpeciality(item, organizationId, ehd.Id)).Where(item => !string.IsNullOrEmpty(item.Id)).ToList();
        bundle.EmployeeSpecialities = MisJson.Children(row, "employeeSpecialities").Concat(MisJson.Children(row, "specialities"))
            .Select(item => MapEmployeeSpeciality(item, employeeRow.Id))
            .Where(item => !string.IsNullOrEmpty(item.Id) && !string.IsNullOrEmpty(item.SpecialityId)).ToList();
        bundle.EmployeeServices = MisJson.Children(row, "employeeHealthCareServices").Concat(MisJson.Children(row, "employeeServices"))
            .Select(item => MapEmployeeService(item, ehd.Id)).Where(item => !string.IsNullOrEmpty(item.HealthCareServiceId)).ToList();
        var linked = bundle.EmployeeServices.Select(item => item.HealthCareServiceId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bundle.HealthCareServices = MisJson.Children(row, "healthCareServices").Select(item => MapService(item, organizationId))
            .Where(item => linked.Contains(item.Id)).ToList();
        bundle.Phones = MisJson.Children(row, "phones").Select(MapPhone).Where(item => !string.IsNullOrEmpty(item.Id)).ToList();
        bundle.Documents = MisJson.Children(row, "documents").Select(item => MapDocument(item, organizationId)).Where(item => !string.IsNullOrEmpty(item.Id)).ToList();
        return bundle;
    }

    private static string? PersonId(JsonElement row) =>
        MisJson.Str(row, "personId") ?? (MisJson.Child(row, "person") is { } person ? MisJson.IdOf(person) : null)
        ?? (MisJson.Child(row, "employee") is { } employee ? MisJson.Str(employee, "personId") : null);

    private static MisEhdPersonRow MapPerson(JsonElement row, string organizationId, string discriminator) => new()
    {
        Id = MisJson.IdOf(row),
        Caption = MisJson.Str(row, "caption"),
        FirstName = MisJson.Str(row, "firstName"),
        LastName = MisJson.Str(row, "lastName"),
        SecondName = MisJson.Str(row, "secondName"),
        BirthDate = MisJson.Date(row, "birthDate"),
        GenderCode = MisJson.Str(row, "genderCode"),
        TaxId = MisJson.Str(row, "taxId"),
        Email = MisJson.Str(row, "email"),
        PersonRequestStatus = MisJson.IntRequired(row, "personRequestStatus"),
        EhealthId = MisJson.Str(row, "ehealthId"),
        OrganizationId = organizationId,
        Discriminator = MisJson.Str(row, "discriminator") ?? discriminator,
        EntityId = MisJson.Str(row, "entityId"),
        PositionCode = MisJson.Str(row, "positionCode"),
        NoTaxId = MisJson.Bool(row, "noTaxId"),
        EmailVerified = MisJson.Bool(row, "emailVerified")
    };

    /// <summary>Роль МІС з елемента пакета: id профілю, назва, код типу та eHealth-тип.</summary>
    private static MisRoleRow MapRole(JsonElement row)
    {
        var code = MisJson.Str(row, "code");
        var ehealthType = MisJson.Str(row, "ehealthType");
        return new MisRoleRow
        {
            Id = MisJson.IdOf(row),
            Caption = MisJson.Str(row, "caption"),
            Code = string.IsNullOrWhiteSpace(code) ? ehealthType ?? "" : code,
            EhealthType = ehealthType
        };
    }

    private static MisCmnPersonRow MapCmnPerson(JsonElement row) => new()
    {
        Id = MisJson.IdOf(row),
        LastName = MisJson.Str(row, "lastName"),
        Name = MisJson.Str(row, "name") ?? MisJson.Str(row, "firstName"),
        MiddleName = MisJson.Str(row, "middleName") ?? MisJson.Str(row, "secondName"),
        Birthday = MisJson.Date(row, "birthday") ?? MisJson.Date(row, "birthDate"),
        GenderId = MisJson.Str(row, "genderId"),
        Ipn = MisJson.Str(row, "ipn") ?? MisJson.Str(row, "taxId"),
        NoIpn = MisJson.Bool(row, "noIpn") || MisJson.Bool(row, "noTaxId"),
        Phone = MisJson.Str(row, "phone"),
        Email = MisJson.Str(row, "email"),
        Location = MisJson.Str(row, "location"),
        Caption = MisJson.Str(row, "caption"),
        UserId = MisJson.Str(row, "userId")
    };

    private static MisAddressRow MapAddress(JsonElement row) => new()
    {
        Id = MisJson.IdOf(row),
        Caption = MisJson.Str(row, "caption"),
        TypeCode = MisJson.Str(row, "typeCode"),
        CountryCode = MisJson.Str(row, "countryCode"),
        Area = MisJson.Str(row, "area"),
        Region = MisJson.Str(row, "region"),
        Settlement = MisJson.Str(row, "settlement"),
        SettlementTypeCode = MisJson.Str(row, "settlementTypeCode"),
        SettlementId = MisJson.Str(row, "settlementId"),
        StreetTypeCode = MisJson.Str(row, "streetTypeCode"),
        Street = MisJson.Str(row, "street"),
        Building = MisJson.Str(row, "building"),
        Apartment = MisJson.Str(row, "apartment"),
        Zip = MisJson.Str(row, "zip"),
        EntityId = MisJson.Str(row, "entityId"),
        RegionId = MisJson.Str(row, "regionId"),
        AreaId = MisJson.Str(row, "areaId"),
        StreetId = MisJson.Str(row, "streetId")
    };

    private static MisPhoneRow MapPhone(JsonElement row) => new()
    {
        Id = MisJson.IdOf(row),
        Caption = MisJson.Str(row, "caption"),
        TypeCode = MisJson.Str(row, "typeCode"),
        Number = MisJson.Str(row, "number"),
        EntityId = MisJson.Str(row, "entityId") ?? ""
    };

    private static MisDocumentRow MapDocument(JsonElement row, string organizationId) => new()
    {
        Id = MisJson.IdOf(row),
        Caption = MisJson.Str(row, "caption"),
        TypeCode = MisJson.Str(row, "typeCode"),
        Number = MisJson.Str(row, "number"),
        IssuedBy = MisJson.Str(row, "issuedBy"),
        IssuedAt = MisJson.Date(row, "issuedAt"),
        EntityId = MisJson.Str(row, "entityId"),
        IssuingCountry = MisJson.Str(row, "issuingCountry"),
        OrganizationId = organizationId
    };

    private static MisAccreditationRow MapAccreditation(JsonElement row, string organizationId) => new()
    {
        Id = MisJson.IdOf(row),
        Caption = MisJson.Str(row, "caption"),
        CategoryCode = MisJson.Str(row, "categoryCode"),
        IssuedDate = MisJson.Date(row, "issuedDate"),
        ExpiryDate = MisJson.Date(row, "expiryDate"),
        OrderNo = MisJson.Str(row, "orderNo"),
        OrderDate = MisJson.Date(row, "orderDate"),
        OrganizationId = organizationId
    };

    private static MisLicenseRow MapLicense(JsonElement row, string organizationId) => new()
    {
        Id = MisJson.IdOf(row),
        Caption = MisJson.Str(row, "caption"),
        TypeCode = MisJson.Str(row, "typeCode"),
        LicenseNumber = MisJson.Str(row, "licenseNumber"),
        IssuedBy = MisJson.Str(row, "issuedBy"),
        IssuedDate = MisJson.Date(row, "issuedDate"),
        ExpiryDate = MisJson.Date(row, "expiryDate"),
        ActiveFromDate = MisJson.Date(row, "activeFromDate"),
        WhatLicensed = MisJson.Str(row, "whatLicensed"),
        OrderNo = MisJson.Str(row, "orderNo"),
        EntityId = MisJson.Str(row, "entityId"),
        IsPrimary = MisJson.Bool(row, "isPrimary"),
        OrganizationId = organizationId
    };

    private static MisArchiveRow MapArchive(JsonElement row, string organizationId) => new()
    {
        Id = MisJson.IdOf(row),
        Caption = MisJson.Str(row, "caption"),
        Date = MisJson.Date(row, "date"),
        Place = MisJson.Str(row, "place"),
        EntityId = MisJson.Str(row, "entityId"),
        OrganizationId = organizationId
    };

    private static MisEhdSpecialityRow MapEhdSpeciality(JsonElement row, string organizationId, string employeeId) => new()
    {
        Id = MisJson.IdOf(row),
        Caption = MisJson.Str(row, "caption"),
        SpecialityCode = MisJson.Str(row, "specialityCode"),
        SpecialityOfficio = MisJson.Bool(row, "specialityOfficio"),
        LevelCode = MisJson.Str(row, "levelCode"),
        QualificationTypeCode = MisJson.Str(row, "qualificationTypeCode"),
        AttestationName = MisJson.Str(row, "attestationName"),
        AttestationDate = MisJson.Date(row, "attestationDate"),
        ValidToDate = MisJson.Date(row, "validToDate"),
        CertificateNumber = MisJson.Str(row, "certificateNumber"),
        EntityId = MisJson.Str(row, "entityId") ?? employeeId,
        OrganizationId = organizationId
    };

    private static MisEmployeeSpecialityRow MapEmployeeSpeciality(JsonElement row, string employeeId)
    {
        var speciality = MisJson.Child(row, "speciality");
        var specialityId = MisJson.Str(row, "specialityId") ?? (speciality == null ? null : MisJson.IdOf(speciality.Value));
        var flat = speciality == null
            ? new MisSpecialityRow { Id = specialityId ?? "", Caption = MisJson.Str(row, "caption"), Code = MisJson.Str(row, "code") }
            : new MisSpecialityRow { Id = specialityId ?? "", Caption = MisJson.Str(speciality.Value, "caption"), Code = MisJson.Str(speciality.Value, "code") };
        return new MisEmployeeSpecialityRow
        {
            Id = MisJson.IdOf(row),
            Caption = MisJson.Str(row, "caption"),
            EmployeeId = MisJson.Str(row, "employeeId") ?? employeeId,
            SpecialityId = specialityId ?? "",
            IsMainSpeciality = MisJson.Bool(row, "isMainSpeciality"),
            Speciality = string.IsNullOrEmpty(specialityId) ? null : flat
        };
    }

    private static MisEmployeeServiceRow MapEmployeeService(JsonElement row, string employeeId) => new()
    {
        Id = string.IsNullOrEmpty(MisJson.IdOf(row)) ? Guid.NewGuid().ToString() : MisJson.IdOf(row),
        Caption = MisJson.Str(row, "caption"),
        EmployeeId = MisJson.Str(row, "employeeId") ?? employeeId,
        HealthCareServiceId = MisJson.Str(row, "healthCareServiceId") ?? "",
        EhealthId = MisJson.Str(row, "ehealthId"),
        StatusId = MisJson.Str(row, "statusId") ?? "",
        StartDate = MisJson.Date(row, "startDate"),
        EndDate = MisJson.Date(row, "endDate")
    };

    private static MisHealthCareServiceRow MapService(JsonElement row, string organizationId) => new()
    {
        Id = MisJson.IdOf(row),
        Caption = MisJson.Str(row, "caption"),
        LicensedUnitId = MisJson.Str(row, "licensedUnitId") ?? "",
        SpecialityTypeId = MisJson.Str(row, "specialityTypeId") ?? "",
        ProvidingConditionId = MisJson.Str(row, "providingConditionId") ?? "",
        Comment = MisJson.Str(row, "comment"),
        IsActive = MisJson.Bool(row, "isActive"),
        EhealthId = MisJson.Str(row, "ehealthId"),
        IsSyncedWithEhealth = MisJson.Bool(row, "isSyncedWithEhealth"),
        OrganizationId = organizationId,
        Status = MisJson.IntRequired(row, "status"),
        CategoryCode = MisJson.Str(row, "categoryCode"),
        TypeCode = MisJson.Str(row, "typeCode"),
        LicenseId = MisJson.Str(row, "licenseId"),
        LicensedStatus = MisJson.Str(row, "licensedStatus")
    };
}
