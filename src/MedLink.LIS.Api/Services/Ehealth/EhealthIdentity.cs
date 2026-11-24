using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Ehealth;

public sealed class EhealthIdentity
{
    private readonly EhealthOptions _o;
    public EhealthIdentity(EhealthOptions o) => _o = o;

    public string? DivisionId() => string.IsNullOrWhiteSpace(_o.DivisionId) ? null : _o.DivisionId;

    public string? EmployeeId(string? localEmployeeId) =>
        localEmployeeId != null && _o.Employees.TryGetValue(localEmployeeId, out var mapped) && !string.IsNullOrWhiteSpace(mapped) ? mapped
        : !string.IsNullOrWhiteSpace(_o.DefaultEmployeeId) ? _o.DefaultEmployeeId : _o.IsReal ? null : DeterministicGuid.For("ehealth-employee:" + (localEmployeeId ?? MedLinkEnums.EmptyGuid));
}

public interface IEhealthTenantIdentity
{
    string? ClientId(string? tenantId);
    string? LegalEntityId(string? tenantId);
}

public sealed class EhealthTenantIdentity : IEhealthTenantIdentity
{
    private readonly LisDbContext _db;
    private readonly EhealthOptions _o;
    private readonly Dictionary<string, (string? ClientId, string? LegalEntityId)> _read = new();

    public EhealthTenantIdentity(LisDbContext db, EhealthOptions o) { _db = db; _o = o; }

    private static string? Value(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private (string? ClientId, string? LegalEntityId) Settings(string tenantId)
    {
        if (_read.TryGetValue(tenantId, out var known)) return known;
        if (_db.Tenant.TenantId != tenantId) return (null, null);
        using var own = _db.Database.CurrentTransaction == null ? _db.Database.BeginTransaction() : null;
        var row = _db.TenantSettings.AsNoTracking().Where(t => t.TenantId == tenantId).Select(t => new { t.EhealthClientId, t.EhealthLegalEntityId }).FirstOrDefault();
        own?.Commit();
        var value = (Value(row?.EhealthClientId), Value(row?.EhealthLegalEntityId));
        _read[tenantId] = value;
        return value;
    }

    private string? Simulated(string tenantId) => _o.Simulated ? EhealthClient.SimulatedLegalEntityId(tenantId) : null;

    public string? LegalEntityId(string? tenantId) =>
        string.IsNullOrEmpty(tenantId) ? null : Settings(tenantId).LegalEntityId ?? Simulated(tenantId);

    public string? ClientId(string? tenantId)
    {
        if (string.IsNullOrEmpty(tenantId)) return null;
        var s = Settings(tenantId);
        return s.ClientId ?? s.LegalEntityId ?? Simulated(tenantId);
    }
}
