using Core.Services;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Localization;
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
    public static string OrganizationForbidden => ApiText.GlobalAdmin.ForbiddenOrganization;
    public static string MisAddressForbidden => ApiText.GlobalAdmin.ForbiddenMisAddress;
    public static string EmployeeForbidden => ApiText.GlobalAdmin.ForbiddenEmployee;
    /// <summary>POST із порожнім ідентифікатором організації.</summary>
    public static string OrganizationNotSpecified => ApiText.GlobalAdmin.ValidationOrganizationNotSpecified;
    /// <summary>DELETE/архів із ідентифікатором, що не є GUID.</summary>
    public static string OrganizationIdInvalid => ApiText.GlobalAdmin.ValidationOrganizationIdInvalid;
    /// <summary>Спільна причина для архіву, коли організації немає або її не вдалося архівувати.</summary>
    public static string OrganizationMissing => ApiText.GlobalAdmin.ValidationOrganizationMissing;
    public static string OrganizationArchived => ApiText.GlobalAdmin.MessageOrganizationArchived;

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
            MisRoles = row.MisRoles.Select(role => new GlobalAdminMisRole { Code = role.Code, Caption = role.Caption, EhealthType = role.EhealthType }).ToList(),
            Specialities = row.MisSpecialities.Select(item => new GlobalAdminMisSpeciality { Id = item.Id, Caption = item.Caption, IsMain = item.IsMain }).ToList(),
            MainSpeciality = row.MainSpeciality
        }).ToList();
    }

    [HttpPost("organizations/{id}/employees")]
    public async Task<ActionResult<GlobalAdminEmployeeCreated>> CreateEmployee(string id, [FromBody] GlobalAdminEmployeeCreate? body, CancellationToken cancellationToken)
    {
        await RequireAsync(EmployeeForbidden);
        var employeeId = body?.EmployeeId?.Trim();
        if (string.IsNullOrEmpty(employeeId)) throw new NotFoundException(ApiText.GlobalAdmin.ValidationEmployeeNotFound);
        var created = await _employees.ImportAsync(id, employeeId, body?.IdentityLogin, body?.IdentityPassword, body?.LabRole, cancellationToken);
        return new GlobalAdminEmployeeCreated { EmployeeId = created.EmployeeId, EhealthId = created.EhealthId, UserId = created.UserId, Note = created.Note };
    }

    private async Task RequireAsync(string detail)
    {
        var user = await _users.GetCurrentUserInfoAsync();
        if (user == null || !user.IsInGlobalAdminRole()) throw new ForbiddenException(detail);
    }
}
