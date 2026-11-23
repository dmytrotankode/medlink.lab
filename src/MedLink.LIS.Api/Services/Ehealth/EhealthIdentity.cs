using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;

namespace MedLink.LIS.Api.Services.Ehealth;

public sealed class EhealthIdentity
{
    private readonly EhealthOptions _o;
    public EhealthIdentity(EhealthOptions o) => _o = o;

    public string? LegalEntityId(string tenantId) =>
        !string.IsNullOrWhiteSpace(_o.LegalEntityId) ? _o.LegalEntityId : _o.IsReal ? null : EhealthClient.SimulatedLegalEntityId(tenantId);

    public string? DivisionId() => string.IsNullOrWhiteSpace(_o.DivisionId) ? null : _o.DivisionId;

    public string? EmployeeId(string? localEmployeeId) =>
        localEmployeeId != null && _o.Employees.TryGetValue(localEmployeeId, out var mapped) && !string.IsNullOrWhiteSpace(mapped) ? mapped
        : !string.IsNullOrWhiteSpace(_o.DefaultEmployeeId) ? _o.DefaultEmployeeId : _o.IsReal ? null : DeterministicGuid.For("ehealth-employee:" + (localEmployeeId ?? MedLinkEnums.EmptyGuid));
}
