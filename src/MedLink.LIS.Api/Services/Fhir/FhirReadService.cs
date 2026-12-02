// Читання й пошук ресурсів FHIR з урахуванням області даних клієнта (OWN / ALL): пацієнти, бланки, результати, проби, замовлення, каталог, PDF.
using System.Text.Json;
using Hl7.Fhir.Model;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Task = System.Threading.Tasks.Task;

namespace MedLink.LIS.Api.Services.Fhir;

/// <summary>Параметри сторінки пошуку (_count, _page) і базова адреса для посилань Bundle.</summary>
public sealed record FhirPage(int Count, int Page)
{
    public int Skip => (Page - 1) * Count;
}

public sealed class FhirReadService
{
    private readonly LisDbContext _db;
    private readonly ReportService _reports;
    public FhirReadService(LisDbContext db, ReportService reports) { _db = db; _reports = reports; }

    // ------------------------------------------------------------------ область даних

    public IQueryable<LabOrder> Orders(FhirCaller c)
    {
        var q = _db.Orders.Where(o => o.RecordState != RecordStates.Deleted && !o.IsAnonymous);
        if (!c.SeesAll)
        {
            var clientId = c.Client.Id;
            q = q.Where(o => _db.FhirServiceRequests.Any(s => s.ClientId == clientId && s.OrderId == o.Id));
        }
        return q;
    }

    private IQueryable<OrdPatient> Patients(FhirCaller c)
    {
        var q = _db.Patients.Where(p => p.RecordState != RecordStates.Deleted);
        if (!c.SeesAll) { var orders = Orders(c); q = q.Where(p => orders.Any(o => o.PatientId == p.Id)); }
        return q;
    }

    private IQueryable<LabOrder> WithDetails(IQueryable<LabOrder> q) => q
        .Include(o => o.Samples).ThenInclude(s => s.BiomaterialType)
        .Include(o => o.Samples).ThenInclude(s => s.TubeType)
        .Include(o => o.Tests).ThenInclude(t => t.Test)
        .Include(o => o.Tests).ThenInclude(t => t.Profile)
        .Include(o => o.Tests).ThenInclude(t => t.Result)
        .Include(o => o.Tests).ThenInclude(t => t.Sample)
        .AsSplitQuery();

    public static string ParseRef(string value, string type)
    {
        var v = value.Trim();
        var i = v.LastIndexOf(type + "/", StringComparison.Ordinal);
        if (i >= 0) v = v[(i + type.Length + 1)..];
        var h = v.IndexOf("/_history", StringComparison.Ordinal);
        return h >= 0 ? v[..h] : v;
    }

    /// <summary>_lastUpdated=geYYYY-MM-DD[THH:mm:ss] (eq/gt/ge/lt/le).</summary>
    public static List<(string Op, DateTime At)> LastUpdated(IQueryCollection q)
    {
        var list = new List<(string, DateTime)>();
        foreach (var raw in q["_lastUpdated"])
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var op = raw.Length > 2 && char.IsLetter(raw[0]) && char.IsLetter(raw[1]) ? raw[..2] : "eq";
            var text = op == "eq" && !(char.IsLetter(raw[0]) && char.IsLetter(raw[1])) ? raw : raw[2..];
            if (!DateTimeOffset.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var at))
                throw FhirException.Invalid($"Некоректне значення _lastUpdated: {raw}", "_lastUpdated");
            if (op is not ("eq" or "gt" or "ge" or "lt" or "le")) throw FhirException.Invalid($"Префікс {op} у _lastUpdated не підтримується", "_lastUpdated");
            list.Add((op, at.UtcDateTime));
        }
        return list;
    }

    private static (string? System, string Value) Token(string raw)
    {
        var i = raw.IndexOf('|');
        return i < 0 ? (null, raw.Trim()) : (raw[..i].Trim(), raw[(i + 1)..].Trim());
    }

    // ------------------------------------------------------------------ Patient

    public async Task<Patient?> PatientAsync(FhirCaller c, string id)
    {
        var p = await Patients(c).AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (p == null) return null;
        var ids = await _db.PatientIdentifiers.AsNoTracking().Where(i => i.PatientId == p.Id).ToListAsync();
        return FhirMapper.Patient(p, ids);
    }

    public async Task<(List<Resource> Items, int Total)> SearchPatientsAsync(FhirCaller c, IQueryCollection query, FhirPage page)
    {
        var q = Patients(c).AsNoTracking();
        if (query.TryGetValue("_id", out var idv)) { var ids = idv.SelectMany(v => v!.Split(',')).ToList(); q = q.Where(p => ids.Contains(p.Id)); }
        foreach (var raw in query["identifier"])
        {
            var (sys, val) = Token(raw!);
            if (sys == FhirSystems.PatientId) q = q.Where(p => p.Id == val);
            else if (FhirSystems.IsRnokpp(sys)) q = q.Where(p => p.Ipn == val);
            else if (sys == null) q = q.Where(p => p.Id == val || p.Ipn == val || _db.PatientIdentifiers.Any(i => i.PatientId == p.Id && i.Value == val));
            else q = q.Where(p => _db.PatientIdentifiers.Any(i => i.PatientId == p.Id && i.System == sys && i.Value == val));
        }
        foreach (var raw in query["family"]) { var v = raw!.Trim(); q = q.Where(p => p.LastName != null && p.LastName.StartsWith(v)); }
        foreach (var raw in query["birthdate"])
        {
            if (!DateTime.TryParse(raw, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal, out var bd)) throw FhirException.Invalid("Некоректне значення birthdate", "birthdate");
            var d = bd.Date; var next = d.AddDays(1);
            q = q.Where(p => p.Birthday >= d && p.Birthday < next);
        }
        var total = await q.CountAsync();
        var rows = await q.OrderBy(p => p.LastName).ThenBy(p => p.Id).Skip(page.Skip).Take(page.Count).ToListAsync();
        var pids = rows.Select(r => r.Id).ToList();
        var idents = await _db.PatientIdentifiers.AsNoTracking().Where(i => pids.Contains(i.PatientId)).ToListAsync();
        return (rows.Select(p => (Resource)FhirMapper.Patient(p, idents.Where(i => i.PatientId == p.Id))).ToList(), total);
    }

    // ------------------------------------------------------------------ Practitioner / Organization

    public async Task<Practitioner?> PractitionerAsync(string id)
    {
        var e = await _db.Employees.AsNoTracking().Include(x => x.Person).Include(x => x.LabSettings).FirstOrDefaultAsync(x => x.Id == id);
        return e == null ? null : FhirMapper.Practitioner(e);
    }

    public async Task<Organization?> OrganizationAsync(string id)
    {
        var tenantId = _db.CurrentTenantId;
        if (id != tenantId) return null;
        var t = await _db.Tenants.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (t == null) return null;
        var req = await _db.Requisites.AsNoTracking().FirstOrDefaultAsync();
        return FhirMapper.Organization(t, req);
    }

    // ------------------------------------------------------------------ ServiceRequest

    private async Task<Dictionary<string, (string System, string Code, string Name)>> CodeNamesAsync(IEnumerable<LabFhirServiceRequest> rows)
    {
        var codes = rows.SelectMany(r => JsonSerializer.Deserialize<List<string>>(r.Codes) ?? new()).Distinct().ToList();
        var map = new Dictionary<string, (string, string, string)>();
        foreach (var p in await _db.Profiles.AsNoTracking().Where(p => codes.Contains(p.Code)).Select(p => new { p.Code, p.Name }).ToListAsync()) map[p.Code] = (FhirSystems.ProfileCode, p.Code, p.Name);
        foreach (var t in await _db.Tests.AsNoTracking().Where(t => codes.Contains(t.Code)).Select(t => new { t.Code, t.Name }).ToListAsync()) map.TryAdd(t.Code, (FhirSystems.TestCode, t.Code, t.Name));
        return map;
    }

    private IQueryable<LabFhirServiceRequest> Requests(FhirCaller c)
    {
        var q = _db.FhirServiceRequests.AsQueryable();
        if (!c.SeesAll) { var id = c.Client.Id; q = q.Where(s => s.ClientId == id); }
        var orders = Orders(c);
        return q.Where(s => orders.Any(o => o.Id == s.OrderId));
    }

    /// <summary>
    /// Замовлення ЛІС без ServiceRequest від FHIR-клієнтів (зареєстровані в ЛІС, з МІС через міст тощо). Клієнт зі scope ALL бачить усі замовлення
    /// лабораторії, тож вони подаються як ServiceRequest з id = id замовлення (identifier — номер замовлення ЛІС). Для OWN — порожньо.
    /// </summary>
    private IQueryable<LabOrder> OrdersWithoutRequests(FhirCaller c) =>
        c.SeesAll ? Orders(c).Where(o => !_db.FhirServiceRequests.Any(s => s.OrderId == o.Id)) : Orders(c).Where(o => false);

    private async Task<List<LabFhirServiceRequest>> SyntheticRequestsAsync(List<string> orderIds)
    {
        if (orderIds.Count == 0) return new();
        var orders = await _db.Orders.AsNoTracking().Where(o => orderIds.Contains(o.Id))
            .Select(o => new
            {
                o.Id, o.TenantId, o.OrderNumber, o.PatientId, o.IsUrgentCito, o.CreatedOn, o.ModifiedOn,
                Tests = o.Tests.Select(t => new { t.Id, t.TestCode, ProfileCode = t.Profile != null ? t.Profile.Code : null }).ToList()
            }).ToListAsync();
        return orders.Select(o => new LabFhirServiceRequest
        {
            Id = o.Id, TenantId = o.TenantId, ClientId = "", OrderId = o.Id, PatientId = o.PatientId,
            IdentifierSystem = FhirSystems.OrderNumber, IdentifierValue = o.OrderNumber,
            Codes = JsonSerializer.Serialize(o.Tests.Where(t => t.ProfileCode != null).Select(t => t.ProfileCode!).Distinct()
                .Concat(o.Tests.Where(t => t.ProfileCode == null).Select(t => t.TestCode).Distinct()).ToList()),
            OrderTestIds = JsonSerializer.Serialize(o.Tests.Select(t => t.Id).ToList()),
            Status = FhirRequestStatuses.Active, Priority = o.IsUrgentCito ? "urgent" : "routine", CreatedOn = o.CreatedOn, ModifiedOn = o.ModifiedOn
        }).ToList();
    }

    public async Task<List<ServiceRequest>> MapRequestsAsync(List<LabFhirServiceRequest> rows)
    {
        if (rows.Count == 0) return new();
        var orderIds = rows.Select(r => r.OrderId).Distinct().ToList();
        var orders = await _db.Orders.AsNoTracking().Include(o => o.Tests).Where(o => orderIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id);
        var names = await CodeNamesAsync(rows);
        return rows.Where(r => orders.ContainsKey(r.OrderId)).Select(r =>
        {
            var o = orders[r.OrderId];
            var testIds = JsonSerializer.Deserialize<List<string>>(r.OrderTestIds) ?? new();
            return FhirMapper.ServiceRequest(r, o, o.Tests.Where(t => testIds.Contains(t.Id)).ToList(), names);
        }).ToList();
    }

    public async Task<ServiceRequest?> ServiceRequestAsync(FhirCaller c, string id)
    {
        var row = await Requests(c).AsNoTracking().FirstOrDefaultAsync(s => s.Id == id)
                  ?? (await OrdersWithoutRequests(c).AnyAsync(o => o.Id == id) ? (await SyntheticRequestsAsync(new() { id })).FirstOrDefault() : null);
        return row == null ? null : (await MapRequestsAsync(new() { row })).FirstOrDefault();
    }

    public async Task<(List<Resource> Items, int Total)> SearchServiceRequestsAsync(FhirCaller c, IQueryCollection query, FhirPage page)
    {
        var q = Requests(c).AsNoTracking();
        var lis = OrdersWithoutRequests(c).AsNoTracking();
        foreach (var raw in query["identifier"])
        {
            var (sys, val) = Token(raw!);
            q = sys == null ? q.Where(s => s.IdentifierValue == val) : q.Where(s => s.IdentifierSystem == sys && s.IdentifierValue == val);
            lis = sys == null || sys == FhirSystems.OrderNumber ? lis.Where(o => o.OrderNumber == val) : lis.Where(o => false);
        }
        var subject = query["subject"].FirstOrDefault() ?? query["patient"].FirstOrDefault();
        if (subject != null) { var pid = ParseRef(subject, "Patient"); q = q.Where(s => s.PatientId == pid); lis = lis.Where(o => o.PatientId == pid); }
        foreach (var raw in query["requisition"]) { var (_, val) = Token(raw!); q = q.Where(s => s.Requisition == val); lis = lis.Where(o => false); }
        if (query["status"].FirstOrDefault() is { Length: > 0 } st)
        {
            var statuses = st.Split(',');
            if (statuses.Contains("revoked") && !statuses.Contains("active"))
            {
                q = q.Where(s => s.Status == FhirRequestStatuses.Revoked);
                lis = lis.Where(o => o.Status == OrderStatuses.Cancelled || o.Status == OrderStatuses.Rejected);
            }
            else if (!statuses.Contains("revoked"))
            {
                q = q.Where(s => s.Status != FhirRequestStatuses.Revoked);
                lis = lis.Where(o => o.Status != OrderStatuses.Cancelled && o.Status != OrderStatuses.Rejected);
            }
        }
        // ServiceRequest від FHIR-клієнтів і замовлення ЛІС без них (scope ALL) — одна сторінка за часом створення
        var keys = q.Select(s => new { s.Id, s.CreatedOn }).Concat(lis.Select(o => new { o.Id, o.CreatedOn }));
        var total = await keys.CountAsync();
        var pageKeys = await keys.OrderByDescending(k => k.CreatedOn).ThenByDescending(k => k.Id).Skip(page.Skip).Take(page.Count).ToListAsync();
        var pageIds = pageKeys.Select(k => k.Id).ToList();
        var rows = await q.Where(s => pageIds.Contains(s.Id)).ToListAsync();
        rows.AddRange(await SyntheticRequestsAsync(pageIds.Except(rows.Select(r => r.Id)).ToList()));
        var order = pageKeys.Select((k, i) => (k.Id, i)).ToDictionary(x => x.Id, x => x.i);
        var mapped = (await MapRequestsAsync(rows)).OrderBy(r => order.GetValueOrDefault(r.Id, int.MaxValue)).Cast<Resource>().ToList();
        return (mapped, total);
    }

    private async Task<(Dictionary<string, List<string>> ByOrder, Dictionary<string, string> ByTest)> RequestLinksAsync(IEnumerable<string> orderIds)
    {
        var ids = orderIds.Distinct().ToList();
        var rows = await _db.FhirServiceRequests.AsNoTracking().Where(s => ids.Contains(s.OrderId)).Select(s => new { s.Id, s.OrderId, s.OrderTestIds }).ToListAsync();
        var byOrder = rows.GroupBy(r => r.OrderId).ToDictionary(g => g.Key, g => g.Select(x => x.Id).ToList());
        var byTest = new Dictionary<string, string>();
        foreach (var r in rows) foreach (var t in JsonSerializer.Deserialize<List<string>>(r.OrderTestIds) ?? new()) byTest.TryAdd(t, r.Id);
        // замовлення ЛІС без FHIR-запиту: ServiceRequest/{id замовлення} (видно клієнту зі scope ALL)
        var lisOrders = ids.Where(id => !byOrder.ContainsKey(id)).ToList();
        if (lisOrders.Count > 0)
        {
            foreach (var id in lisOrders) byOrder[id] = new List<string> { id };
            foreach (var t in await _db.OrderTests.AsNoTracking().Where(t => lisOrders.Contains(t.OrderId)).Select(t => new { t.Id, t.OrderId }).ToListAsync()) byTest.TryAdd(t.Id, t.OrderId);
        }
        return (byOrder, byTest);
    }

    // ------------------------------------------------------------------ DiagnosticReport

    private IQueryable<LabOrder> FilterReports(FhirCaller c, IQueryCollection query)
    {
        var q = Orders(c);
        if (query.TryGetValue("_id", out var idv)) { var ids = idv.SelectMany(v => v!.Split(',')).ToList(); q = q.Where(o => ids.Contains(o.Id)); }
        var subject = query["subject"].FirstOrDefault() ?? query["patient"].FirstOrDefault();
        if (subject != null) { var pid = ParseRef(subject, "Patient"); q = q.Where(o => o.PatientId == pid); }
        foreach (var raw in query["based-on"])
        {
            var srIds = raw!.Split(',').Select(v => ParseRef(v, "ServiceRequest")).ToList();
            q = q.Where(o => _db.FhirServiceRequests.Any(s => srIds.Contains(s.Id) && s.OrderId == o.Id)
                             || (srIds.Contains(o.Id) && !_db.FhirServiceRequests.Any(s => s.OrderId == o.Id)));
        }
        foreach (var raw in query["identifier"]) { var (_, val) = Token(raw!); q = q.Where(o => o.OrderNumber == val); }
        foreach (var (op, at) in LastUpdated(query))
        {
            q = op switch
            {
                "gt" => q.Where(o => (o.ModifiedOn ?? o.CreatedOn) > at || o.ReleasedAt > at || o.Tests.Any(t => t.ReleasedAt > at)),
                "ge" or "eq" => q.Where(o => (o.ModifiedOn ?? o.CreatedOn) >= at || o.ReleasedAt >= at || o.Tests.Any(t => t.ReleasedAt >= at)),
                "lt" => q.Where(o => (o.ModifiedOn ?? o.CreatedOn) < at && !o.Tests.Any(t => t.ReleasedAt >= at)),
                _ => q.Where(o => (o.ModifiedOn ?? o.CreatedOn) <= at && !o.Tests.Any(t => t.ReleasedAt > at))
            };
        }
        return q;
    }

    public async Task<List<DiagnosticReport>> MapReportsAsync(FhirCaller c, List<string> orderIds, string baseUrl, bool keepOrder = true)
    {
        var orders = await WithDetails(_db.Orders.AsNoTracking().Where(o => orderIds.Contains(o.Id))).ToListAsync();
        var (byOrder, byTest) = await RequestLinksAsync(orderIds);
        var tenantId = _db.CurrentTenantId!;
        var map = orders.ToDictionary(o => o.Id, o => FhirMapper.DiagnosticReport(o, tenantId, byOrder.GetValueOrDefault(o.Id) ?? new(), byTest, baseUrl));
        return orderIds.Where(map.ContainsKey).Select(id => map[id]).ToList();
    }

    public async Task<DiagnosticReport?> DiagnosticReportAsync(FhirCaller c, string id, string baseUrl) =>
        await Orders(c).AnyAsync(o => o.Id == id) ? (await MapReportsAsync(c, new() { id }, baseUrl)).FirstOrDefault() : null;

    public async Task<(List<Resource> Items, int Total, List<Resource> Included)> SearchReportsAsync(FhirCaller c, IQueryCollection query, FhirPage page, string baseUrl)
    {
        var q = FilterReports(c, query).AsNoTracking();
        var total = await q.CountAsync();
        var ids = await q.OrderByDescending(o => o.ModifiedOn ?? o.CreatedOn).ThenByDescending(o => o.Id).Skip(page.Skip).Take(page.Count).Select(o => o.Id).ToListAsync();
        var reports = await MapReportsAsync(c, ids, baseUrl);
        var statuses = query["status"].SelectMany(s => s!.Split(',')).Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
        if (statuses.Count > 0)
        {
            // статус бланка обчислюється з тестів — фільтр застосовується до сторінки; total рахується на всій вибірці
            var all = await MapReportsAsync(c, await q.Select(o => o.Id).ToListAsync(), baseUrl);
            var filtered = all.Where(r => statuses.Contains(FhirMapper.StatusCode(r.Status!.Value))).OrderByDescending(r => r.Meta.LastUpdated).ToList();
            total = filtered.Count;
            reports = filtered.Skip(page.Skip).Take(page.Count).ToList();
        }
        var included = new List<Resource>();
        var includes = query["_include"].Select(s => s!).ToList();
        if (includes.Contains("DiagnosticReport:result") && reports.Count > 0)
        {
            var obsIds = reports.SelectMany(r => r.Result.Select(x => ParseRef(x.Reference, "Observation"))).ToList();
            included.AddRange(await ObservationsByIdsAsync(c, obsIds));
        }
        if ((includes.Contains("DiagnosticReport:subject") || includes.Contains("DiagnosticReport:patient")) && reports.Count > 0)
            foreach (var pid in reports.Select(r => ParseRef(r.Subject.Reference, "Patient")).Distinct())
                if (await PatientAsync(c, pid) is { } p) included.Add(p);
        if (includes.Contains("DiagnosticReport:based-on") && reports.Count > 0)
        {
            var srIds = reports.SelectMany(r => r.BasedOn.Select(b => ParseRef(b.Reference, "ServiceRequest"))).Distinct().ToList();
            var srRows = await _db.FhirServiceRequests.AsNoTracking().Where(s => srIds.Contains(s.Id)).ToListAsync();
            srRows.AddRange(await SyntheticRequestsAsync(srIds.Except(srRows.Select(r => r.Id)).ToList()));
            included.AddRange(await MapRequestsAsync(srRows));
        }
        return (reports.Cast<Resource>().ToList(), total, included);
    }

    // ------------------------------------------------------------------ Observation

    private IQueryable<LabOrderTest> VisibleTests(FhirCaller c)
    {
        var orders = Orders(c);
        return _db.OrderTests.Where(t => t.ReleasedAt != null && t.Result != null && orders.Any(o => o.Id == t.OrderId)
            && !(((t.Test!.IsConfidential) || (t.Profile != null && t.Profile.IsConfidential)) && !t.Test.ConfidentialExternalAllowed));
    }

    private async Task<List<Resource>> MapObservationsAsync(List<LabOrderTest> tests)
    {
        var orderIds = tests.Select(t => t.OrderId).Distinct().ToList();
        var orders = await _db.Orders.AsNoTracking().Where(o => orderIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id);
        var (_, byTest) = await RequestLinksAsync(orderIds);
        var tenantId = _db.CurrentTenantId!;
        return tests.Where(t => orders.ContainsKey(t.OrderId))
            .Select(t => (Resource)FhirMapper.Observation(t, orders[t.OrderId], tenantId, byTest.GetValueOrDefault(t.Id))).ToList();
    }

    private IQueryable<LabOrderTest> WithResult(IQueryable<LabOrderTest> q) =>
        q.Include(t => t.Test).Include(t => t.Profile).Include(t => t.Result).Include(t => t.Sample);

    public async Task<List<Resource>> ObservationsByIdsAsync(FhirCaller c, List<string> ids) =>
        await MapObservationsAsync(await WithResult(VisibleTests(c).AsNoTracking().Where(t => ids.Contains(t.Id))).OrderBy(t => t.OrderId).ThenBy(t => t.DisplayOrder).ToListAsync());

    public async Task<Observation?> ObservationAsync(FhirCaller c, string id) =>
        (await ObservationsByIdsAsync(c, new() { id })).FirstOrDefault() as Observation;

    public async Task<(List<Resource> Items, int Total)> SearchObservationsAsync(FhirCaller c, IQueryCollection query, FhirPage page)
    {
        var q = VisibleTests(c).AsNoTracking();
        if (query.TryGetValue("_id", out var idv)) { var ids = idv.SelectMany(v => v!.Split(',')).ToList(); q = q.Where(t => ids.Contains(t.Id)); }
        var subject = query["subject"].FirstOrDefault() ?? query["patient"].FirstOrDefault();
        if (subject != null) { var pid = ParseRef(subject, "Patient"); q = q.Where(t => t.Order!.PatientId == pid); }
        foreach (var raw in query["based-on"])
        {
            var srIds = raw!.Split(',').Select(v => ParseRef(v, "ServiceRequest")).ToList();
            var testIds = (await _db.FhirServiceRequests.AsNoTracking().Where(s => srIds.Contains(s.Id)).Select(s => s.OrderTestIds).ToListAsync())
                .SelectMany(j => JsonSerializer.Deserialize<List<string>>(j) ?? new()).ToList();
            // ServiceRequest/{id замовлення} — усі тести замовлення ЛІС без FHIR-запиту
            q = q.Where(t => testIds.Contains(t.Id) || (srIds.Contains(t.OrderId) && !_db.FhirServiceRequests.Any(s => s.OrderId == t.OrderId)));
        }
        foreach (var raw in query["code"])
        {
            var parts = raw!.Split(',').Select(Token).ToList();
            var plain = parts.Where(p => p.System is null or FhirSystems.TestCode).Select(p => p.Value).ToList();
            var loinc = parts.Where(p => p.System == FhirSystems.Loinc).Select(p => p.Value).ToList();
            q = q.Where(t => plain.Contains(t.TestCode) || (t.Test!.LoincCode != null && loinc.Contains(t.Test.LoincCode)) || (t.Test!.LoincCode != null && parts.Any(p => p.System == null) && plain.Contains(t.Test.LoincCode)));
        }
        if (query["category"].FirstOrDefault() is { Length: > 0 } cat && !cat.Split(',').Any(x => x.EndsWith("laboratory"))) q = q.Where(t => false);
        foreach (var (op, at) in LastUpdated(query))
            q = op switch
            {
                "gt" => q.Where(t => t.ReleasedAt > at || t.Result!.ModifiedOn > at),
                "ge" or "eq" => q.Where(t => t.ReleasedAt >= at || t.Result!.ModifiedOn >= at),
                "lt" => q.Where(t => t.ReleasedAt < at),
                _ => q.Where(t => t.ReleasedAt <= at)
            };
        var total = await q.CountAsync();
        var rows = await WithResult(q.OrderByDescending(t => t.ReleasedAt).ThenBy(t => t.DisplayOrder).ThenBy(t => t.Id).Skip(page.Skip).Take(page.Count)).ToListAsync();
        return (await MapObservationsAsync(rows), total);
    }

    // ------------------------------------------------------------------ Specimen

    public async Task<(List<Resource> Items, int Total)> SearchSpecimensAsync(FhirCaller c, IQueryCollection query, FhirPage page)
    {
        var orders = Orders(c);
        var q = _db.Samples.AsNoTracking().Where(s => orders.Any(o => o.Id == s.OrderId));
        if (query.TryGetValue("_id", out var idv)) { var ids = idv.SelectMany(v => v!.Split(',')).ToList(); q = q.Where(s => ids.Contains(s.Id)); }
        foreach (var raw in query["identifier"].Concat(query["accession"])) { var (_, val) = Token(raw!); q = q.Where(s => s.Barcode == val || s.ExternalBarcode == val); }
        var subject = query["subject"].FirstOrDefault() ?? query["patient"].FirstOrDefault();
        if (subject != null) { var pid = ParseRef(subject, "Patient"); q = q.Where(s => s.Order!.PatientId == pid); }
        foreach (var raw in query["based-on"])
        {
            // ServiceRequest від FHIR-клієнта (пробірки його тестів) або ServiceRequest/{id замовлення ЛІС} без FHIR-запиту (scope ALL)
            var srIds = raw!.Split(',').Select(v => ParseRef(v, "ServiceRequest")).ToList();
            var testIds = (await _db.FhirServiceRequests.AsNoTracking().Where(s => srIds.Contains(s.Id)).Select(s => s.OrderTestIds).ToListAsync())
                .SelectMany(j => JsonSerializer.Deserialize<List<string>>(j) ?? new()).ToList();
            var synthetic = c.SeesAll;
            q = q.Where(s => _db.OrderTests.Any(t => t.SampleId == s.Id && testIds.Contains(t.Id))
                             || (synthetic && srIds.Contains(s.OrderId) && !_db.FhirServiceRequests.Any(r => r.OrderId == s.OrderId)));
        }
        var total = await q.CountAsync();
        var rows = await q.Include(s => s.BiomaterialType).Include(s => s.TubeType).Include(s => s.Order)
            .OrderByDescending(s => s.CreatedOn).ThenBy(s => s.Id).Skip(page.Skip).Take(page.Count).ToListAsync();
        var oids = rows.Select(s => s.OrderId).Distinct().ToList();
        var srs = await _db.FhirServiceRequests.AsNoTracking().Where(s => oids.Contains(s.OrderId)).ToListAsync();
        var tests = await _db.OrderTests.AsNoTracking().Where(t => oids.Contains(t.OrderId)).Select(t => new { t.Id, t.SampleId }).ToListAsync();
        return (rows.Select(s =>
        {
            var testIds = tests.Where(t => t.SampleId == s.Id).Select(t => t.Id).ToHashSet();
            var reqs = srs.Where(r => r.OrderId == s.OrderId && (JsonSerializer.Deserialize<List<string>>(r.OrderTestIds) ?? new()).Any(testIds.Contains)).Select(r => r.Id).ToList();
            if (c.SeesAll && srs.All(r => r.OrderId != s.OrderId)) reqs.Add(s.OrderId); // синтетичний ServiceRequest замовлення ЛІС
            return (Resource)FhirMapper.Specimen(s, s.Order!, reqs);
        }).ToList(), total);
    }

    // ------------------------------------------------------------------ каталог

    public async Task<(List<Resource> Items, int Total)> SearchObservationDefinitionsAsync(IQueryCollection query, FhirPage page)
    {
        var q = _db.Tests.AsNoTracking().Where(t => t.IsActive && t.RecordState != RecordStates.Deleted);
        if (query.TryGetValue("_id", out var idv)) { var ids = idv.SelectMany(v => v!.Split(',')).ToList(); q = q.Where(t => ids.Contains(t.Id)); }
        foreach (var raw in query["code"].Concat(query["identifier"])) { var (_, val) = Token(raw!); q = q.Where(t => t.Code == val || t.LoincCode == val); }
        var total = await q.CountAsync();
        var rows = await q.OrderBy(t => t.Code).Skip(page.Skip).Take(page.Count).ToListAsync();
        return (rows.Select(t => (Resource)FhirMapper.ObservationDefinition(t)).ToList(), total);
    }

    public const string ProfilePrefix = "profile-", TestPrefix = "test-";

    public async Task<(List<Resource> Items, int Total)> SearchActivityDefinitionsAsync(IQueryCollection query, FhirPage page)
    {
        var profiles = _db.Profiles.AsNoTracking().Where(p => p.IsActive && p.RecordState != RecordStates.Deleted);
        var tests = _db.Tests.AsNoTracking().Where(t => t.IsActive && t.RecordState != RecordStates.Deleted && t.ParentTestCode == null);
        foreach (var raw in query["code"].Concat(query["identifier"])) { var (_, val) = Token(raw!); profiles = profiles.Where(p => p.Code == val); tests = tests.Where(t => t.Code == val || t.LoincCode == val); }
        foreach (var raw in query["title"].Concat(query["title:contains"])) { var v = raw!.Trim().ToLower(); profiles = profiles.Where(p => p.Name.ToLower().Contains(v)); tests = tests.Where(t => t.Name.ToLower().Contains(v)); }
        if (query.TryGetValue("_id", out var idv))
        {
            var ids = idv.SelectMany(v => v!.Split(',')).ToList();
            var pids = ids.Where(i => i.StartsWith(ProfilePrefix)).Select(i => i[ProfilePrefix.Length..]).ToList();
            var tids = ids.Where(i => i.StartsWith(TestPrefix)).Select(i => i[TestPrefix.Length..]).ToList();
            profiles = profiles.Where(p => pids.Contains(p.Id)); tests = tests.Where(t => tids.Contains(t.Id));
        }
        var pCount = await profiles.CountAsync();
        var tCount = await tests.CountAsync();
        var result = new List<Resource>();
        var pRows = await profiles.OrderBy(p => p.Name).Skip(page.Skip).Take(page.Count).Include(p => p.Items).ToListAsync();
        foreach (var p in pRows)
            result.Add(FhirMapper.ActivityDefinition(ProfilePrefix + p.Id, FhirSystems.ProfileCode, p.Code, p.Name, p.NameEn, p.Price, p.IsActive, p.Items.OrderBy(i => i.DisplayOrder).Select(i => i.TestId), p.ModifiedOn ?? p.CreatedOn));
        var left = page.Count - pRows.Count;
        if (left > 0)
        {
            var tSkip = Math.Max(0, page.Skip - pCount);
            foreach (var t in await tests.OrderBy(t => t.Name).Skip(tSkip).Take(left).ToListAsync())
                result.Add(FhirMapper.ActivityDefinition(TestPrefix + t.Id, FhirSystems.TestCode, t.Code, t.Name, t.NameEn, t.Price, t.IsActive, new[] { t.Id }, t.ModifiedOn ?? t.CreatedOn));
        }
        return (result, pCount + tCount);
    }

    // ------------------------------------------------------------------ Binary (PDF бланка)

    public async Task<PortalReportFile?> ReportFileAsync(FhirCaller c, string orderId, string host)
    {
        var order = await Orders(c).AsNoTracking().Include(o => o.Tests).ThenInclude(t => t.Test).Include(o => o.Tests).ThenInclude(t => t.Profile).Include(o => o.Tests).ThenInclude(t => t.Result)
            .FirstOrDefaultAsync(o => o.Id == orderId);
        if (order == null || !order.Tests.Any(FhirMapper.Visible)) return null;
        return await PortalReportBuilder.BuildAsync(_db, _reports, order, null, host);
    }
}
