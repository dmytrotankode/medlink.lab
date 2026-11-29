using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MedLink.LIS.Api.Data.Entities;

public interface IOrganizationScoped
{
    string OrganizationId { get; set; }
}

/// <summary>cdn_speciality — довідник спеціальностей evomis. Глобальний, без організації.</summary>
[Table("cdn_speciality")]
public class CdnSpeciality : GuidEntity
{
    public string? Caption { get; set; }
    public string? Description { get; set; }
    [MaxLength(64)] public string? ParentId { get; set; }
    public string? Code { get; set; }
    public int Gender { get; set; }
    public int Maturity { get; set; }
    public bool ForTelemedicine { get; set; }

    [ForeignKey(nameof(ParentId))] public CdnSpeciality? Parent { get; set; }
}

/// <summary>ehd_dictionary — рядки довідника ЄСОЗ (лише ті, що потрібні спеціальностям). Глобальний.</summary>
[Table("ehd_dictionary")]
public class EhdDictionary : GuidEntity
{
    public string? Caption { get; set; }
    public string? Name { get; set; }
    public bool IsActive { get; set; }
    public string? Code { get; set; }
    public string? Value { get; set; }
    public bool IsOwn { get; set; }
    public bool Hidden { get; set; }
}

/// <summary>cdn_speciality_ehealth_evomis_map — пара спеціальності evomis і рядка ehd_dictionary. Глобальний.</summary>
[Table("cdn_speciality_ehealth_evomis_map")]
public class CdnSpecialityEhealthEvomisMap : GuidEntity
{
    public string? Caption { get; set; }
    [MaxLength(64)] public string EvoSpecialityId { get; set; } = "";
    [MaxLength(64)] public string EhealthSpecialityId { get; set; } = "";

    [ForeignKey(nameof(EvoSpecialityId))] public CdnSpeciality? EvoSpeciality { get; set; }
    [ForeignKey(nameof(EhealthSpecialityId))] public EhdDictionary? EhealthSpeciality { get; set; }
}

/// <summary>sys_application_setting — пара EhealthRoles:{code} → DOCTOR / SPECIALIST / … Глобальний.</summary>
[Table("sys_application_setting")]
public class SysApplicationSetting : GuidEntity
{
    public string? Caption { get; set; }
    public string? Name { get; set; }
    public string? Type { get; set; }
    public string? TypeName { get; set; }
    public bool IsEnabled { get; set; }
    public string? Value { get; set; }
}

/// <summary>ehd_employee — співробітник ЄСОЗ. Організація в organization_id, без tenant_id.</summary>
[Table("ehd_employee")]
public class EhdEmployee : GuidEntity, IOrganizationScoped
{
    public string? Caption { get; set; }
    [MaxLength(64)] public string? DivisionId { get; set; }
    [MaxLength(64)] public string? LegalEntityId { get; set; }
    public string? PositionCode { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public string? EmployeeTypeCode { get; set; }
    [MaxLength(64)] public string? EhealthId { get; set; }
    [MaxLength(64)] public string? EhealthRequestId { get; set; }
    [MaxLength(64)] public string PartyId { get; set; } = "";
    [MaxLength(64)] public string EmployeeId { get; set; } = "";
    [MaxLength(64)] public string OrganizationId { get; set; } = "";
    public int RequestStatus { get; set; }
    public int Status { get; set; }
    public bool IsFullySynced { get; set; } = true;
    public DateTime? EhealthUpdatedAt { get; set; }
    public bool IsSyncedWithEhealth { get; set; }
    [MaxLength(64)] public string? EhealthPartyId { get; set; }

    [ForeignKey(nameof(EmployeeId))] public OrgEmployee? Employee { get; set; }
}

/// <summary>ehd_employee_profile — усі ролі (профілі) співробітника з МІС. Організація в organization_id, без tenant_id.</summary>
[Table("ehd_employee_profile")]
public class EhdEmployeeProfile : GuidEntity, IOrganizationScoped
{
    public string? Caption { get; set; }
    [MaxLength(64)] public string EmployeeId { get; set; } = "";
    [MaxLength(64)] public string Code { get; set; } = "";
    [MaxLength(64)] public string? EhealthType { get; set; }
    [MaxLength(64)] public string OrganizationId { get; set; } = "";

    [ForeignKey(nameof(EmployeeId))] public OrgEmployee? Employee { get; set; }
}

/// <summary>ehd_speciality — спеціальність співробітника ЄСОЗ. entity_id → ehd_employee.</summary>
[Table("ehd_speciality")]
public class EhdSpeciality : GuidEntity, IOrganizationScoped
{
    public string? Caption { get; set; }
    public string? SpecialityCode { get; set; }
    public bool SpecialityOfficio { get; set; }
    public string? LevelCode { get; set; }
    public string? QualificationTypeCode { get; set; }
    public string? AttestationName { get; set; }
    public DateTime? AttestationDate { get; set; }
    public DateTime? ValidToDate { get; set; }
    public string? CertificateNumber { get; set; }
    [MaxLength(64)] public string? EntityId { get; set; }
    [MaxLength(64)] public string OrganizationId { get; set; } = "";

    [ForeignKey(nameof(EntityId))] public EhdEmployee? Employee { get; set; }
}

/// <summary>cdn_employee_speciality — спеціальність org_employee. Видно лише співробітника поточної організації.</summary>
[Table("cdn_employee_speciality")]
public class CdnEmployeeSpeciality : GuidEntity
{
    public string? Caption { get; set; }
    [MaxLength(64)] public string EmployeeId { get; set; } = "";
    [MaxLength(64)] public string SpecialityId { get; set; } = "";
    public bool IsMainSpeciality { get; set; }

    [ForeignKey(nameof(EmployeeId))] public OrgEmployee? Employee { get; set; }
    [ForeignKey(nameof(SpecialityId))] public CdnSpeciality? Speciality { get; set; }
}

/// <summary>ehd_health_care_service — послуга закладу в ЄСОЗ.</summary>
[Table("ehd_health_care_service")]
public class EhdHealthCareService : GuidEntity, IOrganizationScoped
{
    public string? Caption { get; set; }
    [MaxLength(64)] public string LicensedUnitId { get; set; } = "";
    [MaxLength(64)] public string SpecialityTypeId { get; set; } = "";
    [MaxLength(64)] public string ProvidingConditionId { get; set; } = "";
    public string? Comment { get; set; }
    public bool IsActive { get; set; }
    [MaxLength(64)] public string? EhealthId { get; set; }
    public bool IsSyncedWithEhealth { get; set; }
    [MaxLength(64)] public string OrganizationId { get; set; } = "";
    public int Status { get; set; }
    public string? CategoryCode { get; set; }
    public string? TypeCode { get; set; }
    [MaxLength(64)] public string? LicenseId { get; set; }
    public string? LicensedStatus { get; set; }
}

/// <summary>ehd_employee_health_care_service — роль співробітника (послуга, яку він надає). Фізична назва як у базовому класі evomis.</summary>
[Table("ehd_employee_health_care_service")]
public class EhdEmployeeHealthCareService : GuidEntity
{
    public string? Caption { get; set; }
    [MaxLength(64)] public string EmployeeId { get; set; } = "";
    [MaxLength(64)] public string HealthCareServiceId { get; set; } = "";
    [MaxLength(64)] public string? EhealthId { get; set; }
    [MaxLength(64)] public string StatusId { get; set; } = "";
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }

    [ForeignKey(nameof(EmployeeId))] public EhdEmployee? Employee { get; set; }
    [ForeignKey(nameof(HealthCareServiceId))] public EhdHealthCareService? HealthCareService { get; set; }
}
