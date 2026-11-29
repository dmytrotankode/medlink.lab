using Core.Services;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Api.Services.Mis;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedLink.LIS.Api.Controllers.adm;

[ApiController]
[Authorize]
[Route("api/global-admin")]
[Produces("application/json")]
public sealed class GlobalAdminController : ControllerBase
{
    public const string OrganizationForbidden = "Створення організації доступне лише глобальному адміністратору.";
    public const string MisAddressForbidden = "Зміна адреси МІС доступна лише глобальному адміністратору.";
    public const string EmployeeForbidden = "Створення співробітника доступне лише глобальному адміністратору.";
    /// <summary>POST із порожнім ідентифікатором організації.</summary>
    public const string OrganizationNotSpecified = "Не вказано організацію";
    /// <summary>DELETE/архів із ідентифікатором, що не є GUID.</summary>
    public const string OrganizationIdInvalid = "Некоректний ідентифікатор організації";
    /// <summary>Спільна причина для архіву, коли організації немає або її не вдалося архівувати.</summary>
    public const string OrganizationMissing = "Організацію не знайдено і не вдалося архівувати.";
    public const string OrganizationArchived = "Організацію архівовано";

    private readonly IUserInfoService _users;
    private readonly OrganizationImportService _organizations;
    private readonly EmployeeImportService _employees;
    private readonly MisDirectoryRefreshService _refresh;

    public GlobalAdminController(IUserInfoService users, OrganizationImportService organizations, EmployeeImportService employees, MisDirectoryRefreshService refresh)
    {
        _users = users;
        _organizations = organizations;
        _employees = employees;
        _refresh = refresh;
    }

    [HttpGet("organizations")]
    public async Task<ActionResult<GlobalAdminOrganizationList>> Organizations(CancellationToken cancellationToken)
    {
        await RequireAsync(OrganizationForbidden);
        return await _refresh.OrganizationsAsync(cancellationToken);
    }

    [HttpGet("organizations/{id}/package")]
    public async Task<ActionResult<GlobalAdminOrganizationPackage>> OrganizationPackage(string id, CancellationToken cancellationToken)
    {
        await RequireAsync(OrganizationForbidden);
        return await _refresh.PackageAsync(id, cancellationToken);
    }

    [HttpPost("organizations")]
    public async Task<ActionResult<GlobalAdminOrganizationCreated>> CreateOrganization([FromBody] GlobalAdminOrganizationCreate? body, CancellationToken cancellationToken)
    {
        await RequireAsync(OrganizationForbidden);
        var organizationId = body?.OrganizationId?.Trim();
        if (string.IsNullOrEmpty(organizationId)) throw new NotFoundException(OrganizationNotSpecified);
        return await _refresh.UpsertAsync(organizationId, body, cancellationToken);
    }

    [HttpDelete("organizations/{id}")]
    public async Task<ActionResult<GlobalAdminOrganizationArchived>> ArchiveOrganization(string id, CancellationToken cancellationToken)
    {
        await RequireAsync(OrganizationForbidden);
        if (!Guid.TryParse(id, out _)) throw new NotFoundException(OrganizationIdInvalid);
        await _organizations.DeactivateAsync(id, cancellationToken);
        return new GlobalAdminOrganizationArchived { Message = OrganizationArchived };
    }

    [HttpPut("organizations/{id}/mis")]
    public async Task<ActionResult<GlobalAdminMisAddressSaved>> SaveMisAddress(string id, [FromBody] GlobalAdminMisAddressUpdate? body, CancellationToken cancellationToken)
    {
        await RequireAsync(MisAddressForbidden);
        var saved = await _organizations.SetMisBaseUrlAsync(id, body?.BaseUrl, cancellationToken);
        return new GlobalAdminMisAddressSaved { MisBaseUrl = saved };
    }

    [HttpGet("organizations/{id}/employees")]
    public async Task<ActionResult<List<GlobalAdminEmployeeListItem>>> Employees(string id, CancellationToken cancellationToken)
    {
        await RequireAsync(EmployeeForbidden);
        var rows = await _employees.ListAsync(id, cancellationToken);
        return rows.Select(row => new GlobalAdminEmployeeListItem
        {
            Id = row.Id, Name = row.Name, Department = row.Department, EhealthId = row.EhealthId,
            EmployeeTypeCode = row.EmployeeTypeCode, UserIdIsEmpty = row.UserIdIsEmpty,
            HasAccount = row.HasAccount || !row.UserIdIsEmpty,
            LabRoles = row.LabRoles, IsOwner = row.IsOwner,
            Login = row.Login, MisRoleCodes = row.MisRoleCodes, MisRoleCaptions = row.MisRoleCaptions,
            MainSpeciality = row.MainSpeciality
        }).ToList();
    }

    [HttpPost("organizations/{id}/employees")]
    public async Task<ActionResult<GlobalAdminEmployeeCreated>> CreateEmployee(string id, [FromBody] GlobalAdminEmployeeCreate? body, CancellationToken cancellationToken)
    {
        await RequireAsync(EmployeeForbidden);
        var employeeId = body?.EmployeeId?.Trim();
        if (string.IsNullOrEmpty(employeeId)) throw new NotFoundException("Співробітника не знайдено або він не зареєстрований в ЕСОЗ");
        var created = await _employees.ImportAsync(id, employeeId, body?.IdentityLogin, body?.IdentityPassword, body?.LabRole, cancellationToken);
        return new GlobalAdminEmployeeCreated { EmployeeId = created.EmployeeId, EhealthId = created.EhealthId, UserId = created.UserId, Note = created.Note };
    }

    private async Task RequireAsync(string detail)
    {
        var user = await _users.GetCurrentUserInfoAsync();
        if (user == null || !user.IsInGlobalAdminRole()) throw new ForbiddenException(detail);
    }
}
