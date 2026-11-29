namespace MedLink.LIS.Api.Models;

public sealed class GlobalAdminOrganizationListItem
{
    public string Id { get; set; } = "";
    public string? Caption { get; set; }
    public string? Edrpou { get; set; }
    public string? EhealthId { get; set; }
    public string? MisBaseUrl { get; set; }
    /// <summary>Організація є в списку МІС. False — рядок лишився в лабораторії, але МІС його вже не повертає.</summary>
    public bool InMis { get; set; }
    /// <summary>Організацію справді імпортовано в лабораторію. Сама лише збережена адреса МІС — не імпорт.</summary>
    public bool ExistsInLaboratory { get; set; }
    /// <summary>Організацію архівовано; адреса МІС може лишатися, щоб її можна було відновити.</summary>
    public bool Archived { get; set; }
    /// <summary>Українська причина, чому організації немає в списку МІС. Порожньо, якщо вона там є.</summary>
    public string? MissingReason { get; set; }
}

public sealed class GlobalAdminOrganizationList
{
    public List<GlobalAdminOrganizationListItem> Organizations { get; set; } = new();
}

/// <summary>Попередній перегляд організації з МІС: лише читання, без запису в лабораторію.</summary>
public sealed class GlobalAdminOrganizationPackage
{
    public string Id { get; set; } = "";
    public string? Caption { get; set; }
    public string? FullName { get; set; }
    public string? MisBaseUrl { get; set; }
    public bool ExistsInLaboratory { get; set; }
    public int EmployeeCount { get; set; }
    public GlobalAdminEhealthCard? EhealthOrganization { get; set; }
    public GlobalAdminPackagePerson? Owner { get; set; }
    public List<GlobalAdminPackageDepartment> Departments { get; set; } = new();
    public List<GlobalAdminPackageDivision> Divisions { get; set; } = new();
}

public sealed class GlobalAdminEhealthCard
{
    public string? Id { get; set; }
    public string? Caption { get; set; }
    public string? Edrpou { get; set; }
    public string? EhealthId { get; set; }
    public string? SecurityClientId { get; set; }
    public int Status { get; set; }
}

public sealed class GlobalAdminPackagePerson
{
    public string? Id { get; set; }
    public string? Caption { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? PositionCode { get; set; }
}

public sealed class GlobalAdminPackageDepartment
{
    public string Id { get; set; } = "";
    public string? Caption { get; set; }
    public string? Code { get; set; }
    public string? DepartmentType { get; set; }
}

public sealed class GlobalAdminPackageDivision
{
    public string Id { get; set; } = "";
    public string? Caption { get; set; }
    public string? DepartmentId { get; set; }
    public string? EhealthId { get; set; }
    /// <summary>EhealthDivision — підрозділ, EhealthLicensedUnit — місце провадження діяльності.</summary>
    public string? Kind { get; set; }
}

public sealed class GlobalAdminOrganizationArchived
{
    public string Message { get; set; } = "";
}

public sealed class GlobalAdminMisAddressUpdate
{
    public string? BaseUrl { get; set; }
}

public sealed class GlobalAdminMisAddressSaved
{
    public string MisBaseUrl { get; set; } = "";
}

public sealed class GlobalAdminOrganizationCreate
{
    public string? OrganizationId { get; set; }
    /// <summary>Логін власника для входу через сервер ідентифікації. Необов'язковий.</summary>
    public string? OwnerIdentityLogin { get; set; }
    public string? OwnerIdentityPassword { get; set; }
    /// <summary>Роль власника в лабораторії (LabRoles). Без логіна не приймається.</summary>
    public string? OwnerLabRole { get; set; }
}

public sealed class GlobalAdminOrganizationCreated
{
    public string OrganizationId { get; set; } = "";
    public int DepartmentCount { get; set; }
    public string? OwnerId { get; set; }
    /// <summary>user_id власника, якщо обліковий запис прив'язано або він уже був.</summary>
    public string? OwnerUserId { get; set; }
    /// <summary>Українське пояснення, якщо роль призначити не вдалося. Порожньо, коли все гаразд.</summary>
    public string? OwnerNote { get; set; }
}

public sealed class GlobalAdminEmployeeListItem
{
    public string Id { get; set; } = "";
    public string? Name { get; set; }
    public string? Department { get; set; }
    public string? EhealthId { get; set; }
    public string? EmployeeTypeCode { get; set; }
    public bool UserIdIsEmpty { get; set; }
    /// <summary>У людини вже є обліковий запис (user_id). Тоді пароль не питаємо, лише роль.</summary>
    public bool HasAccount { get; set; }
    /// <summary>Призначені ролі лабораторії (для власника показуємо одразу).</summary>
    public List<string> LabRoles { get; set; } = new();
    /// <summary>Рядок власника організації: показується завжди, навіть коли роль уже є.</summary>
    public bool IsOwner { get; set; }
    /// <summary>Логін облікового запису з сервера ідентифікації.</summary>
    public string? Login { get; set; }
    /// <summary>Коди ролей МІС (SPECIALIST, ADMIN, …).</summary>
    public List<string> MisRoleCodes { get; set; } = new();
    /// <summary>Назви ролей МІС для показу.</summary>
    public List<string> MisRoleCaptions { get; set; } = new();
    /// <summary>Усі ролі МІС працівника: код, назва та eHealth-тип.</summary>
    public List<GlobalAdminMisRole> MisRoles { get; set; } = new();
    /// <summary>Усі спеціальності працівника; основна — першою.</summary>
    public List<GlobalAdminMisSpeciality> Specialities { get; set; } = new();
    /// <summary>Назва основної спеціальності.</summary>
    public string? MainSpeciality { get; set; }
}

public sealed class GlobalAdminMisRole
{
    public string Code { get; set; } = "";
    public string Caption { get; set; } = "";
    public string? EhealthType { get; set; }
}

public sealed class GlobalAdminMisSpeciality
{
    public string Id { get; set; } = "";
    public string Caption { get; set; } = "";
    public bool IsMain { get; set; }
}

public sealed class GlobalAdminEmployeeCreate
{
    public string? EmployeeId { get; set; }
    public string? IdentityLogin { get; set; }
    public string? IdentityPassword { get; set; }
    public string? LabRole { get; set; }
}

public sealed class GlobalAdminEmployeeCreated
{
    public string EmployeeId { get; set; } = "";
    public string? EhealthId { get; set; }
    public string? UserId { get; set; }
    /// <summary>Пояснення, якщо введено логін, а в людини вже є інший обліковий запис.</summary>
    public string? Note { get; set; }
}
