// Таблиці організації МІС з тими самими назвами, що в evomis. Ключ — рядок GUID.
// org_organization без фільтра організації: це довідник закладів, а не рядок поточного тенанта.
// security_client_secret сюди не входить.
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

[Table("org_organization")]
public class OrgOrganization : GuidEntity
{
    public string? Caption { get; set; }
    public string? FullName { get; set; }
    [MaxLength(400)] public string? Code { get; set; }
    [MaxLength(64)] public string? ParentId { get; set; }
    public string? Description { get; set; }
    public string? Category { get; set; }
    public bool AllowsOperatingWithoutEhealth { get; set; }

    [ForeignKey(nameof(ParentId))] public OrgOrganization? Parent { get; set; }
}

/// <summary>
/// Адреса МІС для організації. Окрема таблиця, бо адресу можна зберегти до імпорту:
/// рядок тут не означає, що організація вже є в лабораторії.
/// Ні record_state, ні tenant_id: це не тенантні дані і не довідник закладів.
/// Колонка ключа — mis_organization_id, щоб її не плутати з organization_id тенантних таблиць.
/// </summary>
[Table("mis_organization_address")]
public class MisOrganizationAddress
{
    /// <summary>Ідентифікатор організації МІС (GUID рядком), а не ідентифікатор тенанта.</summary>
    [Key, MaxLength(64), Column("mis_organization_id")] public string OrganizationId { get; set; } = "";
    [MaxLength(512)] public string BaseUrl { get; set; } = "";
    public DateTime CreatedOn { get; set; } = DateTime.UtcNow;
    public DateTime? ModifiedOn { get; set; }
}

[Table("org_department")]
public class OrgDepartment : GuidEntity, IOrganizationScoped
{
    public string? Caption { get; set; }
    public string? FullName { get; set; }
    public string? Code { get; set; }
    [MaxLength(64)] public string? ParentId { get; set; }
    public string? Description { get; set; }
    public string? ZipCode { get; set; }
    public string? Category { get; set; }
    public string? Location { get; set; }
    [MaxLength(64)] public string? DepartmentTypeId { get; set; }
    [MaxLength(64)] public string OrganizationId { get; set; } = "";

    [ForeignKey(nameof(ParentId))] public OrgDepartment? Parent { get; set; }
    [ForeignKey(nameof(DepartmentTypeId))] public CmnEnumRecord? DepartmentType { get; set; }
    [ForeignKey(nameof(OrganizationId))] public OrgOrganization? Organization { get; set; }
}

[Table("ehd_organization")]
public class EhdOrganization : GuidEntity, IOrganizationScoped
{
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
    [MaxLength(64)] public string? EhealthId { get; set; }
    [MaxLength(64)] public string OwnerId { get; set; } = "";
    [MaxLength(64)] public string? AccreditationId { get; set; }
    [MaxLength(64)] public string OrganizationId { get; set; } = "";
    [MaxLength(64)] public string? EmployeeRequestId { get; set; }
    [MaxLength(64)] public string? SecurityClientId { get; set; }
    public int Status { get; set; }
    public bool IsUpdatedDataInEhealth { get; set; }
    public bool NoTaxId { get; set; }

    [ForeignKey(nameof(OwnerId))] public EhdPerson? Owner { get; set; }
    [ForeignKey(nameof(AccreditationId))] public EhdAccreditation? Accreditation { get; set; }
    [ForeignKey(nameof(OrganizationId))] public OrgOrganization? Organization { get; set; }
}

[Table("ehd_division")]
public class EhdDivision : GuidEntity, IOrganizationScoped
{
    public string? Caption { get; set; }
    public string? Name { get; set; }
    public string? TypeCode { get; set; }
    public string? ExternalId { get; set; }
    public string? Email { get; set; }
    public decimal LocationLatitude { get; set; }
    public decimal LocationLongitude { get; set; }
    [MaxLength(64)] public string? EhealthId { get; set; }
    [Column("discriminator")] public string? Discriminator { get; set; }
    [MaxLength(64)] public string DepartmentId { get; set; } = "";
    public int Status { get; set; }
    [MaxLength(64)] public string? LegalEntityId { get; set; }
    [MaxLength(64)] public string OrganizationId { get; set; } = "";
    public bool IsFullySynced { get; set; } = true;
    public bool IsSyncedWithEhealth { get; set; }

    [ForeignKey(nameof(DepartmentId))] public OrgDepartment? Department { get; set; }
    [ForeignKey(nameof(OrganizationId))] public OrgOrganization? Organization { get; set; }
}

[Table("ehd_person")]
public class EhdPerson : GuidEntity, IOrganizationScoped
{
    public string? Caption { get; set; }
    [MaxLength(100)] public string? FirstName { get; set; }
    [MaxLength(100)] public string? LastName { get; set; }
    [MaxLength(100)] public string? SecondName { get; set; }
    public DateTime? BirthDate { get; set; }
    [MaxLength(10)] public string? GenderCode { get; set; }
    [MaxLength(10)] public string? TaxId { get; set; }
    [MaxLength(129)] public string? Email { get; set; }
    public int PersonRequestStatus { get; set; }
    [MaxLength(64)] public string? EhealthId { get; set; }
    [MaxLength(64)] public string OrganizationId { get; set; } = "";
    [Column("discriminator")] public string? Discriminator { get; set; }
    [MaxLength(64)] public string? EntityId { get; set; }
    [MaxLength(50)] public string? PositionCode { get; set; }
    public bool? NoTaxId { get; set; }
    public bool EmailVerified { get; set; }

    [ForeignKey(nameof(OrganizationId))] public OrgOrganization? Organization { get; set; }
}

[Table("ehd_address")]
public class EhdAddress : GuidEntity, IOrganizationScoped
{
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
    [MaxLength(64)] public string? EntityId { get; set; }
    public string? RegionId { get; set; }
    public string? AreaId { get; set; }
    public string? StreetId { get; set; }
    [MaxLength(64)] public string OrganizationId { get; set; } = "";

    [ForeignKey(nameof(OrganizationId))] public OrgOrganization? Organization { get; set; }
}

[Table("ehd_phone")]
public class EhdPhone : GuidEntity, IOrganizationScoped
{
    public string? Caption { get; set; }
    [MaxLength(20)] public string? TypeCode { get; set; }
    [MaxLength(20)] public string? Number { get; set; }
    [MaxLength(64)] public string EntityId { get; set; } = "";
    [MaxLength(64)] public string OrganizationId { get; set; } = "";

    [ForeignKey(nameof(OrganizationId))] public OrgOrganization? Organization { get; set; }
}

[Table("ehd_document")]
public class EhdDocument : GuidEntity, IOrganizationScoped
{
    public string? Caption { get; set; }
    public string? TypeCode { get; set; }
    public string? Number { get; set; }
    public string? IssuedBy { get; set; }
    public DateTime? IssuedAt { get; set; }
    [MaxLength(64)] public string? EntityId { get; set; }
    [MaxLength(2)] public string? IssuingCountry { get; set; }
    [MaxLength(64)] public string OrganizationId { get; set; } = "";

    [ForeignKey(nameof(OrganizationId))] public OrgOrganization? Organization { get; set; }
}

[Table("ehd_accreditation")]
public class EhdAccreditation : GuidEntity, IOrganizationScoped
{
    public string? Caption { get; set; }
    public string? CategoryCode { get; set; }
    public DateTime? IssuedDate { get; set; }
    public DateTime? ExpiryDate { get; set; }
    public string? OrderNo { get; set; }
    public DateTime? OrderDate { get; set; }
    [MaxLength(64)] public string OrganizationId { get; set; } = "";

    [ForeignKey(nameof(OrganizationId))] public OrgOrganization? Organization { get; set; }
}

[Table("ehd_license")]
public class EhdLicense : GuidEntity, IOrganizationScoped
{
    public string? Caption { get; set; }
    public string? TypeCode { get; set; }
    public string? LicenseNumber { get; set; }
    public string? IssuedBy { get; set; }
    public DateTime? IssuedDate { get; set; }
    public DateTime? ExpiryDate { get; set; }
    public DateTime? ActiveFromDate { get; set; }
    public string? WhatLicensed { get; set; }
    public string? OrderNo { get; set; }
    [MaxLength(64)] public string? EntityId { get; set; }
    public bool IsPrimary { get; set; }
    [MaxLength(64)] public string OrganizationId { get; set; } = "";

    [ForeignKey(nameof(OrganizationId))] public OrgOrganization? Organization { get; set; }
}

[Table("ehd_archive")]
public class EhdArchive : GuidEntity, IOrganizationScoped
{
    public string? Caption { get; set; }
    public DateTime? Date { get; set; }
    public string? Place { get; set; }
    [MaxLength(64)] public string? EntityId { get; set; }
    [MaxLength(64)] public string OrganizationId { get; set; } = "";

    [ForeignKey(nameof(OrganizationId))] public OrgOrganization? Organization { get; set; }
}
