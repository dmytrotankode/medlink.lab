using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Ehealth;

public sealed class EhealthIdentity
{
    private readonly EhealthOptions _o;
    private readonly LisDbContext? _db;
    private readonly Dictionary<string, string?> _known = new();

    public EhealthIdentity(EhealthOptions o, LisDbContext? db = null) { _o = o; _db = db; }

    public string? DivisionId() => string.IsNullOrWhiteSpace(_o.DivisionId) ? null : _o.DivisionId;

    /// <summary>
    /// ЄСОЗ id співробітника: конфігурація Ehealth:Employees → мапінг lab_ehealth_party_map (DOCTOR) → ehd_employee MedLink (затверджений, діючий)
    /// → Ehealth:DefaultEmployeeId. Детермінований id лише в імітаційних режимах (автотести).
    /// </summary>
    public string? EmployeeId(string? localEmployeeId) =>
        localEmployeeId != null && _o.Employees.TryGetValue(localEmployeeId, out var mapped) && !string.IsNullOrWhiteSpace(mapped) ? mapped
        : Stored(localEmployeeId) is { } stored ? stored
        : !string.IsNullOrWhiteSpace(_o.DefaultEmployeeId) ? _o.DefaultEmployeeId : _o.Simulated ? DeterministicGuid.For("ehealth-employee:" + (localEmployeeId ?? MedLinkEnums.EmptyGuid)) : null;

    private string? Stored(string? localEmployeeId)
    {
        if (_db == null || string.IsNullOrEmpty(localEmployeeId) || _db.Tenant.TenantId == null) return null;
        if (_known.TryGetValue(localEmployeeId, out var known)) return known;
        using var own = _db.Database.CurrentTransaction == null ? _db.Database.BeginTransaction() : null;
        var value = _db.PartyMaps.AsNoTracking().Where(m => m.Kind == PartyKinds.Doctor && m.LocalId == localEmployeeId && m.EhealthId != "")
                        .OrderBy(m => m.MatchedBy == "MANUAL" ? 0 : 1).Select(m => m.EhealthId).FirstOrDefault()
                    ?? _db.EhdEmployees.AsNoTracking().Where(e => e.EmployeeId == localEmployeeId && e.EhealthId != null && e.EhealthId != "" && e.EndDate == null
                            && e.Status == (int)EhealthEmployeeStatus.APPROVED && e.RecordState == RecordStates.Active)
                        .Select(e => e.EhealthId).FirstOrDefault();
        own?.Commit();
        _known[localEmployeeId] = value;
        return value;
    }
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
        // Юрособа в ЄСОЗ (API_CONTRACT 19.5): ehd_organization.ehealth_id з MedLink, а якщо її немає — налаштування організації ЛІС.
        var legalEntity = Value(_db.EhdOrganizations.AsNoTracking()
            .Where(o => o.OrganizationId == tenantId && o.RecordState == RecordStates.Active && o.EhealthId != null && o.EhealthId != "")
            .OrderByDescending(o => o.CreatedOn).Select(o => o.EhealthId).FirstOrDefault()) ?? Value(row?.EhealthLegalEntityId);
        own?.Commit();
        var value = (Value(row?.EhealthClientId), legalEntity);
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
