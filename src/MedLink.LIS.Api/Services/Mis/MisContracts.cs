namespace MedLink.LIS.Api.Services.Mis;

public sealed class MisOrganizationSummary
{
    public string Id { get; set; } = "";
    public string? Caption { get; set; }
    public string? Edrpou { get; set; }
    public string? EhealthId { get; set; }
}

public sealed class MisEmployeeSummary
{
    public string Id { get; set; } = "";
    public string? Name { get; set; }
    public string? Department { get; set; }
    public string? EhealthId { get; set; }
    public string? EmployeeTypeCode { get; set; }
    public bool UserIdIsEmpty { get; set; }
    /// <summary>Обліковий запис уже є (user_id заповнений). Тоді екран питає лише роль.</summary>
    public bool HasAccount { get; set; }
    /// <summary>Призначені ролі лабораторії; екран показує їх для власника.</summary>
    public List<string> LabRoles { get; set; } = new();
    /// <summary>Це власник організації — такий рядок у списку показується завжди.</summary>
    public bool IsOwner { get; set; }
    /// <summary>Логін облікового запису з сервера ідентифікації (лише для тих, у кого є user_id).</summary>
    public string? Login { get; set; }
    /// <summary>Коди ролей МІС (SPECIALIST, ADMIN, …).</summary>
    public List<string> MisRoleCodes { get; set; } = new();
    /// <summary>Назви ролей МІС для показу.</summary>
    public List<string> MisRoleCaptions { get; set; } = new();
    /// <summary>Усі ролі МІС із кодом, назвою та eHealth-типом.</summary>
    public List<MisRoleDisplay> MisRoles { get; set; } = new();
    /// <summary>Усі спеціальності працівника; основна — першою.</summary>
    public List<MisSpecialityDisplay> MisSpecialities { get; set; } = new();
    /// <summary>Назва основної спеціальності.</summary>
    public string? MainSpeciality { get; set; }
}

public sealed class MisEnumRow
{
    public string Id { get; set; } = "";
    public string? Caption { get; set; }
    public string? Code { get; set; }
    public string? EnumType { get; set; }
    public int ValueType { get; set; }
}

public sealed class MisOrganizationRow
{
    public string Id { get; set; } = "";
    public string? Caption { get; set; }
    public string? FullName { get; set; }
    public string? Code { get; set; }
    public string? ParentId { get; set; }
    public string? Description { get; set; }
    public string? Category { get; set; }
    public bool AllowsOperatingWithoutEhealth { get; set; }
}

public sealed class MisDepartmentRow
{
    public string Id { get; set; } = "";
    public string? Caption { get; set; }
    public string? FullName { get; set; }
    public string? Code { get; set; }
    public string? ParentId { get; set; }
    public string? Description { get; set; }
    public string? ZipCode { get; set; }
    public string? Category { get; set; }
    public string? Location { get; set; }
    public string? DepartmentTypeId { get; set; }
    public string OrganizationId { get; set; } = "";
    public MisEnumRow? DepartmentType { get; set; }
}

public sealed class MisEhealthOrganizationRow
{
    public string Id { get; set; } = "";
    public string? Caption { get; set; }
    public string? Edrpou { get; set; }
    public string? TypeCode { get; set; }
    public string? Email { get; set; }
    public string? Website { get; set; }
    public string? ReceiverFundsCode { get; set; }
    public string? Beneficiary { get; set; }
    public string? SecurityRedirectUri { get; set; }
    public string? PublicOfferConsentText { get; set; }
    public bool PublicOfferConsent { get; set; }
    public string? EhealthId { get; set; }
    public string OwnerId { get; set; } = "";
    public string? AccreditationId { get; set; }
    public string OrganizationId { get; set; } = "";
    public string? EmployeeRequestId { get; set; }
    public string? SecurityClientId { get; set; }
    public int Status { get; set; }
    public bool IsUpdatedDataInEhealth { get; set; }
    public bool NoTaxId { get; set; }
}

public sealed class MisDivisionRow
{
    public string Id { get; set; } = "";
    public string? Caption { get; set; }
    public string? Name { get; set; }
    public string? TypeCode { get; set; }
    public string? ExternalId { get; set; }
    public string? Email { get; set; }
    public decimal LocationLatitude { get; set; }
    public decimal LocationLongitude { get; set; }
    public string? EhealthId { get; set; }
    public string? Discriminator { get; set; }
    public string DepartmentId { get; set; } = "";
    public int Status { get; set; }
    public string? LegalEntityId { get; set; }
    public string OrganizationId { get; set; } = "";
    public bool IsFullySynced { get; set; } = true;
    public bool IsSyncedWithEhealth { get; set; }
}

public sealed class MisEhdPersonRow
{
    public string Id { get; set; } = "";
    public string? Caption { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? SecondName { get; set; }
    public DateTime? BirthDate { get; set; }
    public string? GenderCode { get; set; }
    public string? TaxId { get; set; }
    public string? Email { get; set; }
    public int PersonRequestStatus { get; set; }
    public string? EhealthId { get; set; }
    public string OrganizationId { get; set; } = "";
    public string? Discriminator { get; set; }
    public string? EntityId { get; set; }
    public string? PositionCode { get; set; }
    public bool? NoTaxId { get; set; }
    public bool EmailVerified { get; set; }
}

public sealed class MisAddressRow
{
    public string Id { get; set; } = "";
    public string? Caption { get; set; }
    public string? TypeCode { get; set; }
    public string? CountryCode { get; set; }
    public string? Area { get; set; }
    public string? Region { get; set; }
    public string? Settlement { get; set; }
    public string? SettlementTypeCode { get; set; }
    public string? SettlementId { get; set; }
    public string? StreetTypeCode { get; set; }
    public string? Street { get; set; }
    public string? Building { get; set; }
    public string? Apartment { get; set; }
    public string? Zip { get; set; }
    public string? EntityId { get; set; }
    public string? RegionId { get; set; }
    public string? AreaId { get; set; }
    public string? StreetId { get; set; }
}

public sealed class MisPhoneRow
{
    public string Id { get; set; } = "";
    public string? Caption { get; set; }
    public string? TypeCode { get; set; }
    public string? Number { get; set; }
    public string EntityId { get; set; } = "";
}

public sealed class MisDocumentRow
{
    public string Id { get; set; } = "";
    public string? Caption { get; set; }
    public string? TypeCode { get; set; }
    public string? Number { get; set; }
    public string? IssuedBy { get; set; }
    public DateTime? IssuedAt { get; set; }
    public string? EntityId { get; set; }
    public string? IssuingCountry { get; set; }
    public string OrganizationId { get; set; } = "";
}

public sealed class MisAccreditationRow
{
    public string Id { get; set; } = "";
    public string? Caption { get; set; }
    public string? CategoryCode { get; set; }
    public DateTime? IssuedDate { get; set; }
    public DateTime? ExpiryDate { get; set; }
    public string? OrderNo { get; set; }
    public DateTime? OrderDate { get; set; }
    public string OrganizationId { get; set; } = "";
}

public sealed class MisLicenseRow
{
    public string Id { get; set; } = "";
    public string? Caption { get; set; }
    public string? TypeCode { get; set; }
    public string? LicenseNumber { get; set; }
    public string? IssuedBy { get; set; }
    public DateTime? IssuedDate { get; set; }
    public DateTime? ExpiryDate { get; set; }
    public DateTime? ActiveFromDate { get; set; }
    public string? WhatLicensed { get; set; }
    public string? OrderNo { get; set; }
    public string? EntityId { get; set; }
    public bool IsPrimary { get; set; }
    public string OrganizationId { get; set; } = "";
}

public sealed class MisArchiveRow
{
    public string Id { get; set; } = "";
    public string? Caption { get; set; }
    public DateTime? Date { get; set; }
    public string? Place { get; set; }
    public string? EntityId { get; set; }
    public string OrganizationId { get; set; } = "";
}

public sealed class MisCmnPersonRow
{
    public string Id { get; set; } = "";
    public string? LastName { get; set; }
    public string? Name { get; set; }
    public string? MiddleName { get; set; }
    public DateTime? Birthday { get; set; }
    public string? GenderId { get; set; }
    public string? Ipn { get; set; }
    public bool NoIpn { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Location { get; set; }
    public string? Caption { get; set; }
    public string? UserId { get; set; }
}

public sealed class MisOrgEmployeeRow
{
    public string Id { get; set; } = "";
    public string? Caption { get; set; }
    public string PersonId { get; set; } = "";
    public string? DepartmentId { get; set; }
    public DateTime? WorkingStartDate { get; set; }
}

public sealed class MisEhdEmployeeRow
{
    public string Id { get; set; } = "";
    public string? Caption { get; set; }
    public string? DivisionId { get; set; }
    public string? LegalEntityId { get; set; }
    public string? PositionCode { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public string? EmployeeTypeCode { get; set; }
    public string? EhealthId { get; set; }
    public string? EhealthRequestId { get; set; }
    public string PartyId { get; set; } = "";
    public string EmployeeId { get; set; } = "";
    public string OrganizationId { get; set; } = "";
    public int RequestStatus { get; set; }
    public int Status { get; set; }
    public bool IsFullySynced { get; set; } = true;
    public DateTime? EhealthUpdatedAt { get; set; }
    public bool IsSyncedWithEhealth { get; set; }
    public string? EhealthPartyId { get; set; }
}

public sealed class MisSpecialityRow
{
    public string Id { get; set; } = "";
    public string? Caption { get; set; }
    public string? Code { get; set; }
}

/// <summary>
/// Роль МІС (профіль) співробітника: код типу (SPECIALIST, ADMIN, …) і eHealth-тип з налаштування.
/// </summary>
public sealed class MisRoleRow
{
    public string Id { get; set; } = "";
    public string? Caption { get; set; }
    /// <summary>Код cmn_enum_record з enum_type = EhealthRoles.</summary>
    public string Code { get; set; } = "";
    /// <summary>eHealth-тип із sys_application_setting (EhealthRoles:{code}).</summary>
    public string? EhealthType { get; set; }
}

public sealed class MisEhdSpecialityRow
{
    public string Id { get; set; } = "";
    public string? Caption { get; set; }
    public string? SpecialityCode { get; set; }
    public bool SpecialityOfficio { get; set; }
    public string? LevelCode { get; set; }
    public string? QualificationTypeCode { get; set; }
    public string? AttestationName { get; set; }
    public DateTime? AttestationDate { get; set; }
    public DateTime? ValidToDate { get; set; }
    public string? CertificateNumber { get; set; }
    public string? EntityId { get; set; }
    public string OrganizationId { get; set; } = "";
}

public sealed class MisEmployeeSpecialityRow
{
    public string Id { get; set; } = "";
    public string? Caption { get; set; }
    public string EmployeeId { get; set; } = "";
    public string SpecialityId { get; set; } = "";
    public bool IsMainSpeciality { get; set; }
    public MisSpecialityRow? Speciality { get; set; }
}

public sealed class MisHealthCareServiceRow
{
    public string Id { get; set; } = "";
    public string? Caption { get; set; }
    public string LicensedUnitId { get; set; } = "";
    public string SpecialityTypeId { get; set; } = "";
    public string ProvidingConditionId { get; set; } = "";
    public string? Comment { get; set; }
    public bool IsActive { get; set; }
    public string? EhealthId { get; set; }
    public bool IsSyncedWithEhealth { get; set; }
    public string OrganizationId { get; set; } = "";
    public int Status { get; set; }
    public string? CategoryCode { get; set; }
    public string? TypeCode { get; set; }
    public string? LicenseId { get; set; }
    public string? LicensedStatus { get; set; }
}

public sealed class MisEmployeeServiceRow
{
    public string Id { get; set; } = "";
    public string? Caption { get; set; }
    public string EmployeeId { get; set; } = "";
    public string HealthCareServiceId { get; set; } = "";
    public string? EhealthId { get; set; }
    public string StatusId { get; set; } = "";
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
}

public sealed class MisOrganizationBundle
{    public MisOrganizationRow Organization { get; set; } = new();
    public List<MisDepartmentRow> Departments { get; set; } = new();
    public MisEhealthOrganizationRow? EhealthOrganization { get; set; }
    public List<MisDivisionRow> Divisions { get; set; } = new();
    public MisEhdPersonRow? Owner { get; set; }
    public List<MisAddressRow> Addresses { get; set; } = new();
    public List<MisPhoneRow> Phones { get; set; } = new();
    public List<MisDocumentRow> Documents { get; set; } = new();
    public MisAccreditationRow? Accreditation { get; set; }
    public List<MisLicenseRow> Licenses { get; set; } = new();
    public List<MisArchiveRow> Archives { get; set; } = new();
    public MisCmnPersonRow? OwnerPerson { get; set; }
    public MisOrgEmployeeRow? OwnerEmployee { get; set; }
    public MisEhdEmployeeRow? OwnerEhdEmployee { get; set; }
    public MisEhdPersonRow? OwnerParty { get; set; }
    /// <summary>Ролі МІС власника, якщо МІС віддала їх окремим блоком пакета.</summary>
    public List<MisRoleRow> Roles { get; set; } = new();
    /// <summary>Спеціальності власника з кореневого блока пакета.</summary>
    public List<MisEmployeeSpecialityRow> OwnerEmployeeSpecialities { get; set; } = new();
    /// <summary>eHealth-спеціальності власника з кореневого блока пакета.</summary>
    public List<MisEhdSpecialityRow> OwnerEhealthSpecialities { get; set; } = new();
}

public sealed class MisEmployeeBundle
{
    public MisCmnPersonRow Person { get; set; } = new();
    public MisOrgEmployeeRow Employee { get; set; } = new();
    public MisEhdEmployeeRow EhdEmployee { get; set; } = new();
    public MisEhdPersonRow? Party { get; set; }
    public List<MisEhdSpecialityRow> EhealthSpecialities { get; set; } = new();
    public List<MisEmployeeSpecialityRow> EmployeeSpecialities { get; set; } = new();
    /// <summary>Ролі (профілі) співробітника з МІС. Порожньо, якщо МІС їх не повернула.</summary>
    public List<MisRoleRow> Roles { get; set; } = new();
    public List<MisHealthCareServiceRow> HealthCareServices { get; set; } = new();
    public List<MisEmployeeServiceRow> EmployeeServices { get; set; } = new();
    public List<MisPhoneRow> Phones { get; set; } = new();
    public List<MisDocumentRow> Documents { get; set; } = new();
}

/// <summary>
/// Один пакет організації з МІС: усе для створення в лабораторії за один запит.
/// </summary>
public sealed class MisOrganizationPackage
{
    public MisOrganizationBundle Bundle { get; set; } = new();
    public List<MisEmployeeBundle> Employees { get; set; } = new();
}

public interface IMisDirectory
{
    Task<IReadOnlyList<MisOrganizationSummary>> OrganizationsAsync(string? baseUrl, CancellationToken cancellationToken = default);
    Task<MisOrganizationBundle?> OrganizationAsync(string organizationId, string? baseUrl, CancellationToken cancellationToken = default);
    /// <summary>Пакет організації одним запитом МІС. Порожній ідентифікатор — null без звернення до мережі.</summary>
    Task<MisOrganizationPackage?> OrganizationPackageAsync(string organizationId, string? baseUrl, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MisEmployeeSummary>> EmployeesWithoutAccountAsync(string organizationId, string? baseUrl, CancellationToken cancellationToken = default);
    Task<MisEmployeeBundle?> EmployeeAsync(string organizationId, string employeeId, string? baseUrl, CancellationToken cancellationToken = default);
}
