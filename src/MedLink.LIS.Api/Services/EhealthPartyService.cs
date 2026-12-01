// =============================================================================
// FR-TND-037: зіставлення лікаря й організації з е-направлення (ідентифікатори ЄСОЗ) з довідниками ЛІС із пам'яттю ручного вибору;
// створення персони (пацієнта) в ЄСОЗ через MedLink, якщо її там немає (самозвернення).
// =============================================================================
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Ehealth;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class EhealthPartyService
{
    public const string PersonSystem = "eHealth/person";
    private readonly LisDbContext _db;
    private readonly IEhealthGateway _gateway;
    private readonly IAuditService _audit;

    public EhealthPartyService(LisDbContext db, IEhealthGateway gateway, IAuditService audit) { _db = db; _gateway = gateway; _audit = audit; }

    private static string KindOf(string? kind)
    {
        var k = (kind ?? "").Trim().ToUpperInvariant();
        if (k is not (PartyKinds.Doctor or PartyKinds.Organization)) throw ValidationException.Field("kind", "Тип: DOCTOR або ORGANIZATION");
        return k;
    }

    /// <summary>
    /// Результат зіставлення: збережене (MANUAL/AUTO) → інакше автозіставлення за збігом ідентифікатора з довідником ЛІС (запам'ятовується як AUTO) →
    /// інакше matched=false: потрібне ручне зіставлення.
    /// </summary>
    public async Task<object> ResolveAsync(string kind, string? ehealthId, string? displayName = null)
    {
        kind = KindOf(kind);
        if (string.IsNullOrWhiteSpace(ehealthId)) return new { kind, ehealthId, matched = false, localId = (string?)null, name = displayName, matchedBy = (string?)null };
        var id = ehealthId.Trim();
        var map = await _db.PartyMaps.FirstOrDefaultAsync(m => m.Kind == kind && m.EhealthId == id);
        if (map == null)
        {
            string? localName = null;
            if (kind == PartyKinds.Doctor) localName = await _db.Employees.AsNoTracking().Where(e => e.Id == id).Select(e => e.Caption).FirstOrDefaultAsync();
            else localName = await _db.Payers.AsNoTracking().Where(p => p.Id == id).Select(p => p.Name).FirstOrDefaultAsync();
            if (localName != null)
            {
                map = new LabEhealthPartyMap { Kind = kind, EhealthId = id, LocalId = id, DisplayName = localName, MatchedBy = "AUTO" };
                _db.PartyMaps.Add(map);
                await _db.SaveChangesAsync();
            }
        }
        return map == null
            ? new { kind, ehealthId = id, matched = false, localId = (string?)null, name = displayName, matchedBy = (string?)null }
            : new { kind, ehealthId = id, matched = true, localId = (string?)map.LocalId, name = map.DisplayName ?? displayName, matchedBy = (string?)map.MatchedBy };
    }

    /// <summary>Ручне зіставлення (запам'ятовується для всіх наступних е-направлень того ж лікаря/організації).</summary>
    public async Task<object> RememberAsync(string kind, string ehealthId, string localId, string? displayName)
    {
        kind = KindOf(kind);
        if (string.IsNullOrWhiteSpace(ehealthId)) throw ValidationException.Field("ehealthId", "Вкажіть ідентифікатор ЄСОЗ");
        if (string.IsNullOrWhiteSpace(localId)) throw ValidationException.Field("localId", "Оберіть запис довідника ЛІС");
        string? name = kind == PartyKinds.Doctor
            ? await _db.Employees.AsNoTracking().Where(e => e.Id == localId).Select(e => e.Caption).FirstOrDefaultAsync()
            : await _db.Payers.AsNoTracking().Where(p => p.Id == localId).Select(p => p.Name).FirstOrDefaultAsync();
        if (name == null) throw NotFoundException.For(kind == PartyKinds.Doctor ? "Співробітник" : "Контрагент", localId);
        var id = ehealthId.Trim();
        var map = await _db.PartyMaps.FirstOrDefaultAsync(m => m.Kind == kind && m.EhealthId == id);
        if (map == null) _db.PartyMaps.Add(map = new LabEhealthPartyMap { Kind = kind, EhealthId = id });
        map.LocalId = localId; map.DisplayName = displayName ?? name; map.MatchedBy = "MANUAL";
        _audit.Log("EHEALTH_PARTY_MAP", "lab_ehealth_party_map", map.Id, null, new { kind, ehealthId = id, localId });
        await _db.SaveChangesAsync();
        return new { map.Id, map.Kind, map.EhealthId, map.LocalId, name = map.DisplayName, map.MatchedBy };
    }

    /// <summary>
    /// Лікарі організації з ЄСОЗ id у MedLink (ehd_employee: затверджений, діючий) потрапляють у мапінг як AUTO.
    /// Ручні записи не змінюються. Повертає кількість доданих або оновлених записів.
    /// </summary>
    public async Task<int> SyncFromMedLinkAsync()
    {
        var source = await _db.EhdEmployees.AsNoTracking()
            .Where(e => e.EhealthId != null && e.EhealthId != "" && e.EmployeeId != null && e.EndDate == null && e.Status == (int)EhealthEmployeeStatus.APPROVED && e.RecordState == RecordStates.Active)
            .Select(e => new { e.EhealthId, e.EmployeeId }).ToListAsync();
        if (source.Count == 0) return 0;
        var employeeIds = source.Select(s => s.EmployeeId!).Distinct().ToList();
        var names = await _db.Employees.AsNoTracking().Where(e => employeeIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Caption);
        var ehealthIds = source.Select(s => s.EhealthId!).Distinct().ToList();
        var existing = await _db.PartyMaps.Where(m => m.Kind == PartyKinds.Doctor && ehealthIds.Contains(m.EhealthId)).ToDictionaryAsync(m => m.EhealthId);
        var changed = 0;
        foreach (var s in source.Where(s => names.ContainsKey(s.EmployeeId!)).GroupBy(s => s.EhealthId!).Select(g => g.First()))
        {
            if (existing.TryGetValue(s.EhealthId!, out var map))
            {
                if (map.MatchedBy == "MANUAL" || map.LocalId == s.EmployeeId) continue;
                map.LocalId = s.EmployeeId!; map.DisplayName = names[s.EmployeeId!];
            }
            else _db.PartyMaps.Add(new LabEhealthPartyMap { Kind = PartyKinds.Doctor, EhealthId = s.EhealthId!, LocalId = s.EmployeeId!, DisplayName = names[s.EmployeeId!], MatchedBy = "AUTO" });
            changed++;
        }
        if (changed > 0) await _db.SaveChangesAsync();
        return changed;
    }

    public async Task<object> ListAsync(string? kind)
    {
        await SyncFromMedLinkAsync();
        var q = _db.PartyMaps.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(kind)) q = q.Where(m => m.Kind == kind.Trim().ToUpperInvariant());
        return (await q.OrderBy(m => m.Kind).ThenBy(m => m.DisplayName).ToListAsync()).Select(m => new { m.Id, m.Kind, m.EhealthId, m.LocalId, name = m.DisplayName, m.MatchedBy });
    }

    public async Task DeleteAsync(string id)
    {
        var m = await _db.PartyMaps.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Зіставлення", id);
        _db.PartyMaps.Remove(m);
        await _db.SaveChangesAsync();
    }

    /// <summary>
    /// Створення персони в ЄСОЗ для пацієнта ЛІС (самозвернення): запит до MedLink (POST persons → job). Ідентифікатор персони зберігається в картці пацієнта,
    /// повторний виклик ідемпотентний. Без прапорця Ehealth:…:Operations:Person у реальних режимах — 409 з поясненням.
    /// </summary>
    public async Task<object> EnsurePersonAsync(string patientId)
    {
        var p = await _db.Patients.Include(x => x.Identifiers).FirstOrDefaultAsync(x => x.Id == patientId) ?? throw NotFoundException.For("Пацієнт", patientId);
        var known = p.Identifiers.FirstOrDefault(i => i.System == PersonSystem)?.Value;
        if (!string.IsNullOrWhiteSpace(known)) return new { patientId, personId = known, created = false };
        var person = new JsonObject
        {
            ["first_name"] = p.Name, ["last_name"] = p.LastName, ["second_name"] = p.MiddleName,
            ["birth_date"] = p.Birthday?.ToString("yyyy-MM-dd"), ["gender"] = p.Sex == "female" ? "FEMALE" : p.Sex == "male" ? "MALE" : null,
            ["tax_id"] = p.Ipn
        };
        EhealthJob job;
        try { job = await _gateway.WaitForJobAsync(await _gateway.CreatePersonAsync(person)); }
        catch (EhealthException ex) { throw new LisException(409, "Не вдалося створити персону в ЄСОЗ", ex.Message) { Code = "EHEALTH_PERSON_FAILED" }; }
        if (!job.IsProcessed || string.IsNullOrWhiteSpace(job.EntityId))
            throw new LisException(409, "Не вдалося створити персону в ЄСОЗ", job.Error ?? "MedLink не повернув ідентифікатор персони") { Code = "EHEALTH_PERSON_FAILED" };
        _db.Set<OrdPatientIdentifier>().Add(new OrdPatientIdentifier { PatientId = p.Id, System = PersonSystem, Value = job.EntityId });
        _audit.Log("EHEALTH_PERSON_CREATE", "ord_patient", p.Id, null, new { personId = job.EntityId });
        await _db.SaveChangesAsync();
        return new { patientId, personId = job.EntityId, created = true };
    }
}
