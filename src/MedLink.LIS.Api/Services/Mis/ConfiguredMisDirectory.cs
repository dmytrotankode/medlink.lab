using MedLink.LIS.Api.Infrastructure;
using Microsoft.Extensions.Options;

namespace MedLink.LIS.Api.Services.Mis;

/// <summary>Обирає реалізацію МІС. Друга МІС — окремий клас, без змін EvomisMisDirectory.</summary>
public sealed class ConfiguredMisDirectory : IMisDirectory
{
    public const string UnknownProvider = "Невідомий постачальник МІС";

    private readonly MisOptions _options;
    private readonly EvomisMisDirectory _evomis;

    public ConfiguredMisDirectory(IOptions<MisOptions> options, EvomisMisDirectory evomis)
    {
        _options = options.Value;
        _evomis = evomis;
    }

    public Task<IReadOnlyList<MisOrganizationSummary>> OrganizationsAsync(string? baseUrl, CancellationToken cancellationToken = default) =>
        Current().OrganizationsAsync(baseUrl, cancellationToken);

    public Task<MisOrganizationBundle?> OrganizationAsync(string organizationId, string? baseUrl, CancellationToken cancellationToken = default) =>
        Current().OrganizationAsync(organizationId, baseUrl, cancellationToken);

    public Task<MisOrganizationPackage?> OrganizationPackageAsync(string organizationId, string? baseUrl, CancellationToken cancellationToken = default) =>
        Current().OrganizationPackageAsync(organizationId, baseUrl, cancellationToken);

    public Task<IReadOnlyList<MisEmployeeSummary>> EmployeesWithoutAccountAsync(string organizationId, string? baseUrl, CancellationToken cancellationToken = default) =>
        Current().EmployeesWithoutAccountAsync(organizationId, baseUrl, cancellationToken);

    public Task<MisEmployeeBundle?> EmployeeAsync(string organizationId, string employeeId, string? baseUrl, CancellationToken cancellationToken = default) =>
        Current().EmployeeAsync(organizationId, employeeId, baseUrl, cancellationToken);

    private IMisDirectory Current()
    {
        var provider = string.IsNullOrWhiteSpace(_options.Provider) ? MisProviders.Evomis : _options.Provider.Trim();
        if (string.Equals(provider, MisProviders.Evomis, StringComparison.OrdinalIgnoreCase)) return _evomis;
        throw new LisException(400, "МІС", UnknownProvider);
    }
}
