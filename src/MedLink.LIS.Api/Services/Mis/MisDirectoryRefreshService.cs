using System.Net.Http;
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Localization;
using MedLink.LIS.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MedLink.LIS.Api.Services.Mis;

/// <summary>
/// Список організацій МІС для глобального адміністратора і створення однієї організації з її пакета.
/// Відкриття сторінки лише читає список: жодного запису і жодного запиту на організацію.
/// «Збережена адреса МІС» і «організація імпортована» — різні факти: адреса живе в mis_organization_address.
/// </summary>
public sealed class MisDirectoryRefreshService
{
    private readonly IMisDirectory _directory;
    private readonly OrganizationImportService _organizations;
    private readonly EmployeeImportService _employees;
    private readonly LisDbContext _db;
    private readonly ILogger<MisDirectoryRefreshService> _logger;
    private readonly MisRoleCatalog _roleCatalog;

    public MisDirectoryRefreshService(IMisDirectory directory, OrganizationImportService organizations, EmployeeImportService employees, LisDbContext db, ILogger<MisDirectoryRefreshService> logger, MisRoleCatalog roleCatalog)
    {
        _directory = directory;
        _organizations = organizations;
        _employees = employees;
        _db = db;
        _logger = logger;
        _roleCatalog = roleCatalog;
    }

    public static string UnreadOrganization => ApiText.Mis.MessageUnreadOrganization;
    public static string OrganizationMissingInMis => ApiText.Mis.ValidationOrganizationMissingInMis;
    public static string PackageNotFound => ApiText.Mis.MessageUnreadOrganization;
    public static string OrganizationNotSpecified => ApiText.Mis.ValidationOrganizationNotSpecified;
    public static string TimeoutReason => ApiText.Mis.MessageTimeoutReason;
    public static string InvalidResponseReason => ApiText.Mis.MessageInvalidResponseReason;
    public static string UnreachableReason => ApiText.Mis.MessageUnreachableReason;
    private const string SavepointName = "lis_mis_organization";

    /// <summary>
    /// Список для сторінки: два сторінкові читання МІС (організації та їхні eHealth-картки) і запити до бази.
    /// Нічого не створює, не оновлює і не вимикає. Організація в списку не обов'язково вже імпортована.
    /// </summary>
    public async Task<GlobalAdminOrganizationList> OrganizationsAsync(CancellationToken cancellationToken = default)
    {
        var fallback = await MisBaseAddress.DefaultAsync(_db, cancellationToken);
        var summaries = (await _directory.OrganizationsAsync(fallback, cancellationToken))
            .Where(row => !string.IsNullOrWhiteSpace(row.Id))
            .ToList();

        var catalog = await _db.MisOrganizations.AsNoTracking()
            .Select(o => new { o.Id, o.Caption, o.RecordState })
            .ToListAsync(cancellationToken);
        var catalogById = catalog.ToDictionary(o => o.Id, StringComparer.OrdinalIgnoreCase);
        var importedIds = await ImportedOrganizationIdsAsync(
            catalog.Where(o => o.RecordState == RecordStates.Active).Select(o => o.Id).ToList(), cancellationToken);
        var addresses = await _db.MisOrganizationAddresses.AsNoTracking()
            .Select(a => new { a.OrganizationId, a.BaseUrl })
            .ToListAsync(cancellationToken);
        var addressById = addresses.ToDictionary(a => a.OrganizationId, a => a.BaseUrl, StringComparer.OrdinalIgnoreCase);

        var importedIdList = importedIds.ToList();
        var cards = importedIdList.Count == 0
            ? new List<(string OrganizationId, string? Edrpou, string? EhealthId)>()
            : (await _db.EhdOrganizations.AsNoTracking()
                .Where(c => importedIdList.Contains(c.OrganizationId) && c.RecordState == RecordStates.Active)
                .Select(c => new { c.OrganizationId, c.Edrpou, c.EhealthId })
                .ToListAsync(cancellationToken))
                .Select(c => (c.OrganizationId, c.Edrpou, c.EhealthId)).ToList();
        var cardsByOrg = cards.GroupBy(c => c.OrganizationId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        var rows = new Dictionary<string, GlobalAdminOrganizationListItem>(StringComparer.OrdinalIgnoreCase);
        foreach (var summary in summaries)
        {
            catalogById.TryGetValue(summary.Id, out var stored);
            addressById.TryGetValue(summary.Id, out var address);
            var archived = stored != null && stored.RecordState == RecordStates.Deleted;
            rows[summary.Id] = new GlobalAdminOrganizationListItem
            {
                Id = summary.Id,
                Caption = summary.Caption ?? stored?.Caption,
                Edrpou = summary.Edrpou,
                EhealthId = summary.EhealthId,
                MisBaseUrl = address,
                InMis = true,
                ExistsInLaboratory = importedIds.Contains(summary.Id),
                Archived = archived
            };
        }
        foreach (var id in catalogById.Keys.Concat(addressById.Keys).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (rows.ContainsKey(id)) continue;
            catalogById.TryGetValue(id, out var stored);
            cardsByOrg.TryGetValue(id, out var card);
            rows[id] = new GlobalAdminOrganizationListItem
            {
                Id = id,
                Caption = stored?.Caption,
                Edrpou = card.Edrpou,
                EhealthId = card.EhealthId,
                MisBaseUrl = addressById.GetValueOrDefault(id),
                InMis = false,
                ExistsInLaboratory = importedIds.Contains(id),
                Archived = stored != null && stored.RecordState == RecordStates.Deleted,
                MissingReason = OrganizationMissingInMis
            };
        }

        return new GlobalAdminOrganizationList { Organizations = rows.Values.OrderBy(row => row.Caption).ToList() };
    }

    /// <summary>
    /// Попередній перегляд вибраної організації: один запит до МІС, жодного запису.
    /// Збережена адреса не потрібна: без неї використовується «Наша МІС».
    /// </summary>
    public async Task<GlobalAdminOrganizationPackage> PackageAsync(string organizationId, CancellationToken cancellationToken = default)
    {
        var id = organizationId?.Trim() ?? "";
        if (!Guid.TryParse(id, out _))
            throw new NotFoundException(PackageNotFound);

        var baseUrl = await _organizations.RequestBaseUrlAsync(id, cancellationToken);
        MisOrganizationPackage? package;
        try
        {
            package = await _directory.OrganizationPackageAsync(id, baseUrl, cancellationToken);
        }
        catch (Exception ex) when (IsMisFailure(ex) && !cancellationToken.IsCancellationRequested)
        {
            var reason = UnreadReason(ex);
            _logger.LogWarning("МІС: пакет організації {OrganizationId} не прочитано: {Reason}", id, reason);
            throw new NotFoundException(reason);
        }
        if (package == null) throw new NotFoundException(PackageNotFound);

        var bundle = package.Bundle;
        var exists = await IsImportedAsync(id, cancellationToken);
        var card = bundle.EhealthOrganization;
        return new GlobalAdminOrganizationPackage
        {
            Id = id,
            Caption = bundle.Organization.Caption,
            FullName = bundle.Organization.FullName,
            MisBaseUrl = baseUrl,
            ExistsInLaboratory = exists,
            EmployeeCount = package.Employees.Count,
            EhealthOrganization = card == null ? null : new GlobalAdminEhealthCard
            {
                Id = card.Id, Caption = card.Caption, Edrpou = card.Edrpou, EhealthId = card.EhealthId,
                SecurityClientId = card.SecurityClientId, Status = card.Status
            },
            Owner = bundle.Owner == null ? null : new GlobalAdminPackagePerson
            {
                Id = bundle.Owner.Id,
                Caption = bundle.Owner.Caption ?? bundle.OwnerPerson?.Caption,
                FirstName = bundle.Owner.FirstName,
                LastName = bundle.Owner.LastName,
                PositionCode = bundle.Owner.PositionCode
            },
            Departments = bundle.Departments.Select(row => new GlobalAdminPackageDepartment
            {
                Id = row.Id, Caption = row.Caption, Code = row.Code, DepartmentType = row.DepartmentType?.Caption
            }).ToList(),
            Divisions = bundle.Divisions.Select(row => new GlobalAdminPackageDivision
            {
                Id = row.Id, Caption = row.Caption ?? row.Name, DepartmentId = row.DepartmentId, EhealthId = row.EhealthId, Kind = row.Discriminator
            }).ToList()
        };
    }

    /// <summary>
    /// Створення організації з пакета: один запит до МІС, потім організація і співробітники в одній транзакції.
    /// </summary>
    public async Task<GlobalAdminOrganizationCreated> UpsertAsync(string organizationId, GlobalAdminOrganizationCreate? owner = null, CancellationToken cancellationToken = default)
    {
        var id = organizationId?.Trim() ?? "";
        if (!Guid.TryParse(id, out _))
            throw new NotFoundException(OrganizationNotSpecified);
        var ownerLogin = owner?.OwnerIdentityLogin?.Trim() ?? "";
        var ownerRole = owner?.OwnerLabRole?.Trim() ?? "";
        if (ownerLogin.Length > 0 && ownerRole.Length == 0) throw ValidationException.Field("ownerLabRole", EmployeeImportService.OwnerLoginWithoutRole);
        if (ownerLogin.Length == 0 && ownerRole.Length > 0) throw ValidationException.Field("ownerIdentityLogin", EmployeeImportService.OwnerRoleWithoutLogin);

        var baseUrl = await _organizations.RequestBaseUrlAsync(id, cancellationToken);
        MisOrganizationPackage? package;
        try
        {
            package = await _directory.OrganizationPackageAsync(id, baseUrl, cancellationToken);
        }
        catch (Exception ex) when (IsMisFailure(ex) && !cancellationToken.IsCancellationRequested)
        {
            var reason = UnreadReason(ex);
            _logger.LogWarning("МІС: пакет організації {OrganizationId} не прочитано: {Reason}", id, reason);
            throw new NotFoundException(reason);
        }
        if (package == null) throw new NotFoundException(OrganizationImportService.OrganizationMissing);

        var bundle = package.Bundle;
        var outer = _db.Database.CurrentTransaction;
        var own = outer == null ? await _db.Database.BeginTransactionAsync(cancellationToken) : null;
        var current = outer ?? own!;
        var hasSavepoint = false;
        var mayHaveWritten = false;
        try
        {
            if (outer != null && current.SupportsSavepoints)
            {
                try
                {
                    await current.CreateSavepointAsync(SavepointName, cancellationToken);
                    hasSavepoint = true;
                }
                catch (Exception savepointError)
                {
                    _logger.LogError(savepointError, "МІС: не вдалося створити точку збереження для організації {OrganizationId}", id);
                    throw;
                }
            }
            mayHaveWritten = true;
            var imported = await _organizations.UpsertAsync(bundle, cancellationToken);
            await _roleCatalog.EnsureRolesAsync(bundle.Roles, cancellationToken);
            await _roleCatalog.EnsureRolesAsync(package.Employees.SelectMany(row => row.Roles), cancellationToken);
            await _employees.SyncAsync(imported.OrganizationId, package.Employees, bundle.OwnerEmployee?.Id, cancellationToken);
            await _employees.ApplyOwnerProfileAsync(imported.OrganizationId, bundle.OwnerEmployee?.Id, bundle.Roles, bundle.OwnerEmployeeSpecialities, bundle.OwnerEhealthSpecialities, cancellationToken);
            string? ownerUserId = null;
            string? ownerNote = null;
            var derivedOwnerRole = string.IsNullOrEmpty(ownerRole) ? MisRoleCatalog.DefaultLaboratoryRole(bundle.Roles) ?? "" : "";
            if (derivedOwnerRole.Length > 0 && await _employees.HasLaboratoryRoleAsync(imported.OrganizationId, bundle.OwnerEmployee?.Id, cancellationToken))
                derivedOwnerRole = "";
            var effectiveOwnerRole = string.IsNullOrEmpty(ownerRole) ? derivedOwnerRole : ownerRole;
            if (ownerLogin.Length > 0 || effectiveOwnerRole.Length > 0)
            {
                var ownerEmployeeId = bundle.OwnerEmployee?.Id;
                if (string.IsNullOrEmpty(ownerEmployeeId))
                    ownerNote = EmployeeImportService.OwnerRoleNotAssigned;
                else
                {
                    var assigned = await _employees.AssignOwnerAccountAsync(imported.OrganizationId, ownerEmployeeId, ownerLogin, owner?.OwnerIdentityPassword, effectiveOwnerRole, cancellationToken);
                    ownerUserId = assigned.UserId;
                    ownerNote = assigned.Note;
                }
            }
            if (hasSavepoint) await current.ReleaseSavepointAsync(SavepointName, CancellationToken.None);
            else if (own != null) await current.CommitAsync(CancellationToken.None);
            return new GlobalAdminOrganizationCreated
            {
                OrganizationId = imported.OrganizationId,
                DepartmentCount = imported.DepartmentCount,
                OwnerId = imported.OwnerId,
                OwnerUserId = ownerUserId,
                OwnerNote = ownerNote
            };
        }
        catch
        {
            if (mayHaveWritten)
            {
                try
                {
                    if (hasSavepoint) await current.RollbackToSavepointAsync(SavepointName, CancellationToken.None);
                    else await current.RollbackAsync(CancellationToken.None);
                }
                catch (Exception rollbackError)
                {
                    _logger.LogError(rollbackError, "МІС: не вдалося відкотити створення організації {OrganizationId}", id);
                }
            }
            throw;
        }
        finally
        {
            if (mayHaveWritten) _db.ChangeTracker.Clear();
            if (own != null) await own.DisposeAsync();
        }
    }

    /// <summary>
    /// Організація справді є в лабораторії: активний рядок довідника МІС (його пише лише імпорт),
    /// активний тенант і щонайменше один активний підрозділ. Сама лише збережена адреса — не імпорт.
    /// Той самий критерій, що в списку.
    /// </summary>
    private async Task<bool> IsImportedAsync(string organizationId, CancellationToken cancellationToken)
    {
        var active = await _db.MisOrganizations.AsNoTracking()
            .AnyAsync(o => o.Id == organizationId && o.RecordState == RecordStates.Active, cancellationToken);
        if (!active) return false;
        var imported = await ImportedOrganizationIdsAsync(new[] { organizationId }, cancellationToken);
        return imported.Contains(organizationId);
    }

    /// <summary>
    /// Спільне правило: організація справді є в лабораторії, коли серед кандидатів (активні рядки довідника МІС,
    /// його пише лише імпорт) є активний тенант і щонайменше один активний підрозділ.
    /// Сама лише збережена адреса — не імпорт. Використовується і списком, і карткою, тому критерій не дрейфує.
    /// </summary>
    private async Task<HashSet<string>> ImportedOrganizationIdsAsync(IReadOnlyCollection<string> candidates, CancellationToken cancellationToken)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (candidates.Count == 0) return result;

        var (tenants, departments) = await _db.RunAsTenantEnumerationAsync(async () =>
        {
            var tenantRows = await _db.Tenants.AsNoTracking()
                .Where(t => candidates.Contains(t.Id))
                .Select(t => t.Id)
                .ToListAsync(cancellationToken);
            var departmentRows = await _db.MisDepartments.IgnoreQueryFilters().AsNoTracking()
                .Where(d => d.RecordState == RecordStates.Active && candidates.Contains(d.OrganizationId))
                .Select(d => d.OrganizationId)
                .Distinct()
                .ToListAsync(cancellationToken);
            return (tenantRows, departmentRows);
        }, cancellationToken);
        var tenantIds = tenants.Where(candidates.Contains).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return departments.Where(tenantIds.Contains).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Помилка МІС або мережі. Помилки бази даних і коду сюди не входять навмисно.</summary>
    private static bool IsMisFailure(Exception exception) =>
        exception is LisException or HttpRequestException or TaskCanceledException or TimeoutException or JsonException;

    /// <summary>
    /// Український текст для адміністратора. Ні тіла відповіді МІС, ні стека тут немає.
    /// </summary>
    public static string UnreadReason(Exception exception)
    {
        if (exception is TaskCanceledException or TimeoutException) return WithReason(TimeoutReason);
        if (exception is JsonException) return WithReason(InvalidResponseReason);
        int? status = exception switch
        {
            LisException lis => lis.StatusCode,
            HttpRequestException http when http.StatusCode.HasValue => (int)http.StatusCode.Value,
            _ => null
        };
        if (status != null) return WithStatus(status.Value);
        return exception is HttpRequestException ? WithReason(UnreachableReason) : UnreadOrganization;
    }

    private static string WithStatus(int status) =>
        UnreadOrganization + " (" + status.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")";

    private static string WithReason(string reason) => UnreadOrganization + ": " + reason;
}
