// Прийом замовлень з МІС через FHIR: POST ServiceRequest або transaction Bundle (Patient + ServiceRequest[]) → замовлення ЛІС через наявну реєстрацію
// (OrderService.BuildOrderAsync). Ідемпотентність за identifier у межах клієнта; status=revoked — скасування дослідження.
using System.Text.Json;
using Hl7.Fhir.Model;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Models;
using Microsoft.EntityFrameworkCore;
using Task = System.Threading.Tasks.Task;

namespace MedLink.LIS.Api.Services.Fhir;

public sealed class FhirOrderService
{
    private readonly LisDbContext _db;
    private readonly OrderService _orders;
    private readonly BillingService _billing;
    private readonly IAuditService _audit;
    private readonly FhirReadService _read;

    public FhirOrderService(LisDbContext db, OrderService orders, BillingService billing, IAuditService audit, FhirReadService read)
    { _db = db; _orders = orders; _billing = billing; _audit = audit; _read = read; }

    private sealed record ResolvedCode(string Code, string? ProfileId, string? TestId);

    private sealed class RequestItem
    {
        public int EntryIndex;
        public ServiceRequest Resource = null!;
        public string System = "";
        public string Value = "";
        public List<ResolvedCode> Codes = new();
        public LabFhirServiceRequest? Existing;
        public bool Revoke;
        public string PatientKey = "";
    }

    private sealed class PatientItem
    {
        public Patient? Resource;
        public string? ExistingId;
        public int? EntryIndex;
        public bool Created;
    }

    /// <summary>Результат обробки: ресурси для відповіді й коди HTTP по кожному запису.</summary>
    public sealed record EntryOutcome(string Status, Resource? Resource, string? Location);

    // ------------------------------------------------------------------ точки входу

    public async Task<Bundle> TransactionAsync(FhirCaller c, Bundle bundle)
    {
        if (bundle.Type != Bundle.BundleType.Transaction)
            throw FhirException.NotSupported("Підтримується лише Bundle типу transaction (Patient + ServiceRequest)");
        if (bundle.Entry.Count == 0) throw FhirException.Invalid("Bundle не містить записів", "Bundle.entry");
        if (bundle.Entry.Count > 200) throw FhirException.Invalid("Забагато записів у Bundle (не більше 200)", "Bundle.entry");
        var outcomes = await ProcessAsync(c, bundle.Entry.Select((e, i) => (i, e.FullUrl, e.Resource)).ToList());
        var response = new Bundle { Type = Bundle.BundleType.TransactionResponse, Id = Guid.NewGuid().ToString(), Timestamp = DateTimeOffset.UtcNow };
        for (var i = 0; i < bundle.Entry.Count; i++)
        {
            var o = outcomes[i];
            response.Entry.Add(new Bundle.EntryComponent
            {
                FullUrl = o.Resource?.Id == null ? null : $"{o.Resource.TypeName}/{o.Resource.Id}", Resource = o.Resource,
                Response = new Bundle.ResponseComponent { Status = o.Status, Location = o.Location, LastModified = DateTimeOffset.UtcNow }
            });
        }
        return response;
    }

    public async Task<EntryOutcome> CreateAsync(FhirCaller c, ServiceRequest sr)
    {
        var outcomes = await ProcessAsync(c, new() { (0, null, sr) });
        return outcomes[0];
    }

    /// <summary>PUT ServiceRequest/{id}: зміна статусу на revoked (скасування). Інші зміни не підтримуються.</summary>
    public async Task<EntryOutcome> UpdateAsync(FhirCaller c, string id, ServiceRequest sr)
    {
        if (!string.IsNullOrEmpty(sr.Id) && sr.Id != id) throw FhirException.Invalid("id у тілі не збігається з id в адресі", "ServiceRequest.id");
        var row = await _db.FhirServiceRequests.FirstOrDefaultAsync(s => s.Id == id && s.ClientId == c.Client.Id) ?? throw FhirException.NotFound("ServiceRequest", id);
        if (sr.Status != RequestStatus.Revoked)
        {
            if (sr.Status == RequestStatus.Active && row.Status == FhirRequestStatuses.Active) return new EntryOutcome("200 OK", await MapAsync(row), Location(row));
            throw FhirException.Unprocessable("Змінити можна лише статус на revoked (скасування). Нове дослідження — новий ServiceRequest", "ServiceRequest.status");
        }
        await RevokeAsync(row);
        await _db.SaveChangesAsync();
        return new EntryOutcome("200 OK", await MapAsync(row), Location(row));
    }

    private static string Location(LabFhirServiceRequest r) => $"ServiceRequest/{r.Id}/_history/1";

    private async Task<ServiceRequest> MapAsync(LabFhirServiceRequest row) => (await _read.MapRequestsAsync(new() { row })).First();

    // ------------------------------------------------------------------ обробка

    private async Task<List<EntryOutcome>> ProcessAsync(FhirCaller c, List<(int Index, string? FullUrl, Resource? Resource)> entries)
    {
        var outcomes = new EntryOutcome?[entries.Count];
        var patients = new Dictionary<string, PatientItem>();
        var practitioners = new Dictionary<string, Resource>();
        var requests = new List<RequestItem>();

        foreach (var (index, fullUrl, resource) in entries)
        {
            switch (resource)
            {
                case null: throw FhirException.Invalid("Запис Bundle без ресурсу", $"Bundle.entry[{index}]");
                case Patient p:
                    ValidateSdk(p, $"Bundle.entry[{index}].resource");
                    patients[fullUrl ?? $"Patient/{p.Id}"] = new PatientItem { Resource = p, EntryIndex = index };
                    break;
                case Practitioner or PractitionerRole or Organization:
                    ValidateSdk(resource, $"Bundle.entry[{index}].resource");
                    practitioners[fullUrl ?? $"{resource.TypeName}/{resource.Id}"] = resource;
                    outcomes[index] = new EntryOutcome("200 OK", null, null);
                    break;
                case ServiceRequest sr:
                    ValidateSdk(sr, $"Bundle.entry[{index}].resource");
                    requests.Add(new RequestItem { EntryIndex = index, Resource = sr });
                    break;
                default:
                    throw FhirException.NotSupported($"Ресурс {resource.TypeName} у Bundle не підтримується: очікуються Patient, ServiceRequest, Practitioner, Organization");
            }
        }
        if (requests.Count == 0) throw FhirException.Invalid("Bundle має містити хоча б один ServiceRequest", "Bundle.entry");

        // ідентифікатори, коди, пацієнт, ідемпотентність
        foreach (var item in requests)
        {
            var sr = item.Resource;
            var path = $"Bundle.entry[{item.EntryIndex}].resource";
            var ident = sr.Identifier.FirstOrDefault(i => !string.IsNullOrWhiteSpace(i.Value) && !string.IsNullOrWhiteSpace(i.System)) ?? sr.Identifier.FirstOrDefault(i => !string.IsNullOrWhiteSpace(i.Value));
            if (ident == null) throw FhirException.Invalid("ServiceRequest.identifier обов'язковий: за ним ЛІС розпізнає повторну передачу", path + ".identifier");
            item.System = (ident.System ?? "").Trim(); item.Value = ident.Value.Trim();
            if (item.System.Length > 256 || item.Value.Length > 256) throw FhirException.Invalid("identifier довший за 256 символів", path + ".identifier");
            if (sr.Intent is not (RequestIntent.Order or RequestIntent.OriginalOrder or RequestIntent.InstanceOrder or RequestIntent.FillerOrder))
                throw FhirException.Unprocessable("ServiceRequest.intent має бути order", path + ".intent");
            item.Revoke = sr.Status is RequestStatus.Revoked or RequestStatus.EnteredInError;
            if (!item.Revoke && sr.Status is not (RequestStatus.Active or RequestStatus.Draft))
                throw FhirException.Unprocessable("ServiceRequest.status: active (нове замовлення) або revoked (скасування)", path + ".status");
            if (requests.Count(r => r.System == item.System && r.Value == item.Value) > 1) throw FhirException.Invalid($"identifier {item.System}|{item.Value} повторюється в Bundle", path + ".identifier");
            item.Existing = await _db.FhirServiceRequests.FirstOrDefaultAsync(s => s.ClientId == c.Client.Id && s.IdentifierSystem == item.System && s.IdentifierValue == item.Value);
            if (item.Revoke)
            {
                if (item.Existing == null) throw FhirException.NotFound("ServiceRequest", $"{item.System}|{item.Value}");
                continue;
            }
            if (item.Existing != null) continue;
            item.Codes = await ResolveCodesAsync(sr.Code, path + ".code");
            item.PatientKey = await PatientKeyAsync(c, sr.Subject, patients, path + ".subject");
        }

        // скасування
        foreach (var item in requests.Where(r => r.Revoke))
        {
            await RevokeAsync(item.Existing!);
            outcomes[item.EntryIndex] = new EntryOutcome("200 OK", null, Location(item.Existing!));
        }
        // повторна передача — без змін
        foreach (var item in requests.Where(r => !r.Revoke && r.Existing != null))
            outcomes[item.EntryIndex] = new EntryOutcome("200 OK", null, Location(item.Existing!));

        // нові: одне замовлення ЛІС на пацієнта й номер направлення (requisition)
        var created = new List<(RequestItem Item, LabFhirServiceRequest Row)>();
        // Ключ інтеграції не має відділення співробітника: замовлення МІС належить лабораторному підрозділу закладу (потрібен для висновку mis_diagnostic_report)
        var labDivisionId = await _db.Divisions.AsNoTracking().Where(d => d.Type == DivisionTypes.Laboratory && d.IsActive && d.RecordState != RecordStates.Deleted)
            .OrderBy(d => d.Code).Select(d => d.Id).FirstOrDefaultAsync();
        foreach (var group in requests.Where(r => !r.Revoke && r.Existing == null).GroupBy(r => (r.PatientKey, Requisition: r.Resource.Requisition?.Value ?? "")))
        {
            var items = group.ToList();
            var patient = patients[group.Key.PatientKey];
            var req = new CreateOrderRequest
            {
                PatientId = patient.ExistingId, PayerId = c.Client.PayerId, DepartmentId = labDivisionId,
                IsUrgentCito = items.Any(i => i.Resource.Priority is RequestPriority.Urgent or RequestPriority.Asap or RequestPriority.Stat),
                ReferrerNumber = Trim(string.IsNullOrEmpty(group.Key.Requisition) ? items[0].Value : group.Key.Requisition, 64),
                ClinicalNotes = string.Join("\n", items.SelectMany(i => i.Resource.Note).Select(n => n.Text).Where(t => !string.IsNullOrWhiteSpace(t)).Distinct()) is { Length: > 0 } notes ? notes : null,
                Icd10Code = Trim(items.SelectMany(i => i.Resource.ReasonCode).SelectMany(r => r.Coding).FirstOrDefault(cd => cd.System == FhirSystems.Icd10 || (cd.System ?? "").Contains("icd-10", StringComparison.OrdinalIgnoreCase))?.Code, 16),
                ProfileIds = items.SelectMany(i => i.Codes).Where(x => x.ProfileId != null).Select(x => x.ProfileId!).Distinct().ToList(),
                TestIds = items.SelectMany(i => i.Codes).Where(x => x.ProfileId == null).Select(x => x.TestId!).Distinct().ToList()
            };
            ApplyRequester(req, items[0].Resource.Requester, practitioners);
            if (patient.ExistingId == null) req.NewPatient = NewPatient(patient.Resource!, $"Bundle.entry[{patient.EntryIndex}].resource");
            var order = await _orders.BuildOrderAsync(req);
            patient.ExistingId = order.PatientId;
            await AddIdentifiersAsync(order.PatientId, patient.Resource);

            var taken = new HashSet<string>();
            foreach (var item in items)
            {
                var profileIds = item.Codes.Where(x => x.ProfileId != null).Select(x => x.ProfileId!).ToHashSet();
                var testIds = item.Codes.Where(x => x.ProfileId == null).Select(x => x.TestId!).ToHashSet();
                var tests = order.Tests.Where(t => !taken.Contains(t.Id) && ((t.ProfileId != null && profileIds.Contains(t.ProfileId)) || (t.ProfileId == null && testIds.Contains(t.TestId)))).Select(t => t.Id).ToList();
                taken.UnionWith(tests);
                var row = new LabFhirServiceRequest
                {
                    ClientId = c.Client.Id, IdentifierSystem = item.System, IdentifierValue = item.Value, Requisition = Trim(item.Resource.Requisition?.Value, 256),
                    OrderId = order.Id, PatientId = order.PatientId, Codes = JsonSerializer.Serialize(item.Codes.Select(x => x.Code).Distinct()),
                    OrderTestIds = JsonSerializer.Serialize(tests), Status = FhirRequestStatuses.Active,
                    Priority = item.Resource.Priority switch { RequestPriority.Urgent => "urgent", RequestPriority.Asap => "asap", RequestPriority.Stat => "stat", _ => "routine" }
                };
                _db.FhirServiceRequests.Add(row);
                created.Add((item, row));
            }
            _audit.Log("FHIR_ORDER_CREATE", "lab_order", order.Id, null, new { client = c.Client.Name, order.OrderNumber, requests = items.Select(i => $"{i.System}|{i.Value}") });
        }
        await _db.SaveChangesAsync();

        foreach (var (item, row) in created) outcomes[item.EntryIndex] = new EntryOutcome("201 Created", await MapAsync(row), Location(row));
        foreach (var item in requests.Where(r => r.Existing != null)) outcomes[item.EntryIndex] = outcomes[item.EntryIndex]! with { Resource = await MapAsync(item.Existing!) };
        foreach (var (key, p) in patients.Where(x => x.Value.EntryIndex != null))
        {
            var res = p.ExistingId == null ? null : await _read.PatientAsync(c, p.ExistingId);
            outcomes[p.EntryIndex!.Value] = new EntryOutcome(p.Created ? "201 Created" : "200 OK", res, p.ExistingId == null ? null : $"Patient/{p.ExistingId}/_history/1");
        }
        return outcomes.Select(o => o ?? new EntryOutcome("200 OK", null, null)).ToList();
    }

    private static void ValidateSdk(Resource r, string path)
    {
        var issues = FhirJson.Validate(r);
        if (issues.Count > 0) throw FhirException.Invalid($"Ресурс {r.TypeName} не відповідає специфікації FHIR R4: {string.Join("; ", issues.Take(5))}", path);
    }

    private static string? Trim(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim().Length > max ? s.Trim()[..max] : s.Trim();

    // ------------------------------------------------------------------ коди досліджень

    private async Task<List<ResolvedCode>> ResolveCodesAsync(CodeableConcept? code, string path)
    {
        var codings = code?.Coding.Where(cd => !string.IsNullOrWhiteSpace(cd.Code)).ToList() ?? new();
        if (codings.Count == 0) throw FhirException.Invalid("ServiceRequest.code.coding обов'язковий: код дослідження з каталогу ЛІС (ActivityDefinition), LOINC або послуги ЄСОЗ", path);
        foreach (var cd in codings)
        {
            var c = cd.Code.Trim();
            var sys = cd.System ?? "";
            if (sys != FhirSystems.TestCode && sys != FhirSystems.Loinc)
            {
                var profile = sys == FhirSystems.EhealthServices
                    ? await _db.Profiles.AsNoTracking().Where(p => p.IsActive && p.EhealthService != null && p.EhealthService.Code == c).Select(p => new { p.Id, p.Code }).FirstOrDefaultAsync()
                    : await _db.Profiles.AsNoTracking().Where(p => p.IsActive && p.Code == c).Select(p => new { p.Id, p.Code }).FirstOrDefaultAsync();
                if (profile != null) return new() { new ResolvedCode(profile.Code, profile.Id, null) };
            }
            if (sys != FhirSystems.ProfileCode && sys != FhirSystems.EhealthServices)
            {
                var test = sys == FhirSystems.Loinc
                    ? await _db.Tests.AsNoTracking().Where(t => t.IsActive && t.LoincCode == c).Select(t => new { t.Id, t.Code }).FirstOrDefaultAsync()
                    : await _db.Tests.AsNoTracking().Where(t => t.IsActive && t.Code == c).Select(t => new { t.Id, t.Code }).FirstOrDefaultAsync();
                if (test != null) return new() { new ResolvedCode(test.Code, null, test.Id) };
            }
        }
        throw FhirException.Unprocessable($"Невідомий код дослідження: {string.Join(", ", codings.Select(cd => $"{cd.System}|{cd.Code}"))}. Перелік — ActivityDefinition", path);
    }

    // ------------------------------------------------------------------ пацієнт

    private async Task<string> PatientKeyAsync(FhirCaller c, ResourceReference? subject, Dictionary<string, PatientItem> patients, string path)
    {
        if (subject == null) throw FhirException.Invalid("ServiceRequest.subject обов'язковий", path);
        if (!string.IsNullOrWhiteSpace(subject.Reference))
        {
            var reference = subject.Reference.Trim();
            if (patients.TryGetValue(reference, out var item))
            {
                item.ExistingId ??= await MatchPatientAsync(item.Resource!);
                if (item.ExistingId == null) item.Created = true;
                return reference;
            }
            if (reference.StartsWith("urn:", StringComparison.OrdinalIgnoreCase)) throw FhirException.Invalid($"Посилання {reference} не знайдено серед записів Bundle", path);
            var id = FhirReadService.ParseRef(reference, "Patient");
            if (!await _db.Patients.AnyAsync(p => p.Id == id && p.RecordState != RecordStates.Deleted)) throw FhirException.Unprocessable($"Пацієнта Patient/{id} не знайдено", path);
            var key = "Patient/" + id;
            patients.TryAdd(key, new PatientItem { ExistingId = id });
            return key;
        }
        if (subject.Identifier != null && !string.IsNullOrWhiteSpace(subject.Identifier.Value))
        {
            var probe = new Patient(); probe.Identifier.Add(subject.Identifier);
            var id = await MatchPatientAsync(probe) ?? throw FhirException.Unprocessable("Пацієнта за ідентифікатором не знайдено — передайте Patient у transaction Bundle", path);
            var key = "Patient/" + id;
            patients.TryAdd(key, new PatientItem { ExistingId = id });
            return key;
        }
        throw FhirException.Invalid("ServiceRequest.subject: посилання на Patient (urn:uuid з Bundle або Patient/{id}) або identifier", path);
    }

    /// <summary>Пошук картки: ідентифікатор ЛІС → РНОКПП → інші ідентифікатори (ord_patient_identifier) → ПІБ + дата народження.</summary>
    private async Task<string?> MatchPatientAsync(Patient p)
    {
        foreach (var i in p.Identifier.Where(i => !string.IsNullOrWhiteSpace(i.Value)))
        {
            var v = i.Value.Trim();
            string? id = null;
            if (i.System == FhirSystems.PatientId) id = await _db.Patients.Where(x => x.Id == v).Select(x => x.Id).FirstOrDefaultAsync();
            else if (FhirSystems.IsRnokpp(i.System)) id = await _db.Patients.Where(x => x.Ipn == v && x.RecordState != RecordStates.Deleted).OrderBy(x => x.CreatedOn).Select(x => x.Id).FirstOrDefaultAsync();
            else if (!string.IsNullOrWhiteSpace(i.System)) id = await _db.PatientIdentifiers.Where(x => x.System == i.System && x.Value == v).Select(x => x.PatientId).FirstOrDefaultAsync();
            if (id != null) return id;
        }
        var name = p.Name.FirstOrDefault(n => n.Use is null or HumanName.NameUse.Official) ?? p.Name.FirstOrDefault();
        var family = name?.Family?.Trim();
        var given = name?.Given.FirstOrDefault()?.Trim();
        if (string.IsNullOrEmpty(family) || string.IsNullOrEmpty(given) || BirthDate(p) is not { } bdo) return null;
        var bd = bdo.Date; var next = bd.AddDays(1);
        return await _db.Patients.Where(x => x.LastName == family && x.Name == given && x.Birthday >= bd && x.Birthday < next && x.RecordState != RecordStates.Deleted)
            .OrderBy(x => x.CreatedOn).Select(x => x.Id).FirstOrDefaultAsync();
    }

    /// <summary>birthDate пацієнта (YYYY-MM-DD; неповна дата — не приймається для зіставлення).</summary>
    private static DateTimeOffset? BirthDate(Patient p) =>
        DateTime.TryParseExact(p.BirthDate ?? "", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d)
            ? new DateTimeOffset(d, TimeSpan.Zero) : null;

    private static NewPatientRequest NewPatient(Patient p, string path)
    {
        var name = p.Name.FirstOrDefault(n => n.Use is null or HumanName.NameUse.Official) ?? p.Name.FirstOrDefault();
        var family = name?.Family?.Trim();
        var given = name?.Given.ToList() ?? new();
        if (string.IsNullOrEmpty(family) || given.Count == 0 || string.IsNullOrWhiteSpace(given[0]))
            throw FhirException.Unprocessable("Для нового пацієнта потрібні прізвище (name.family) та ім'я (name.given)", path + ".name");
        if (BirthDate(p) is not { } bd) throw FhirException.Unprocessable("Для нового пацієнта потрібна дата народження (birthDate)", path + ".birthDate");
        return new NewPatientRequest
        {
            LastName = family, FirstName = given[0].Trim(), SecondName = given.Count > 1 ? given[1]?.Trim() : null,
            BirthDate = DateTime.SpecifyKind(bd.Date, DateTimeKind.Utc),
            Gender = p.Gender switch { AdministrativeGender.Male => "M", AdministrativeGender.Female => "F", _ => "U" },
            Phone = p.Telecom.FirstOrDefault(t => t.System == ContactPoint.ContactPointSystem.Phone)?.Value,
            Email = p.Telecom.FirstOrDefault(t => t.System == ContactPoint.ContactPointSystem.Email)?.Value,
            TaxId = p.Identifier.FirstOrDefault(i => FhirSystems.IsRnokpp(i.System))?.Value?.Trim(),
            Address = p.Address.FirstOrDefault()?.Text
        };
    }

    /// <summary>Ідентифікатори пацієнта з МІС (номер картки тощо) зберігаються в ord_patient_identifier для пошуку й повторних замовлень.</summary>
    private async Task AddIdentifiersAsync(string patientId, Patient? p)
    {
        if (p == null) return;
        foreach (var i in p.Identifier.Where(i => !string.IsNullOrWhiteSpace(i.System) && !string.IsNullOrWhiteSpace(i.Value) && i.System != FhirSystems.PatientId && !FhirSystems.IsRnokpp(i.System)))
        {
            var sys = i.System.Trim(); var val = i.Value.Trim();
            if (sys.Length > 128 || val.Length > 256) continue;
            if (_db.PatientIdentifiers.Local.Any(x => x.PatientId == patientId && x.System == sys && x.Value == val)) continue;
            if (await _db.PatientIdentifiers.AnyAsync(x => x.PatientId == patientId && x.System == sys && x.Value == val)) continue;
            _db.PatientIdentifiers.Add(new OrdPatientIdentifier { PatientId = patientId, System = sys, Value = val, TenantId = _db.CurrentTenantId! });
        }
    }

    private static void ApplyRequester(CreateOrderRequest req, ResourceReference? requester, Dictionary<string, Resource> refs)
    {
        if (requester == null) return;
        Resource? res = requester.Reference != null && refs.TryGetValue(requester.Reference, out var r) ? r : null;
        switch (res)
        {
            case Practitioner pr:
                req.ReferrerDoctorName = Trim(pr.Name.FirstOrDefault() is { } n ? n.Text ?? string.Join(" ", new[] { n.Family }.Concat(n.Given)) : null, 256);
                break;
            case Organization org:
                req.ReferrerOrganizationName = Trim(org.Name, 256);
                req.ReferrerOrganizationEdrpou = Trim(org.Identifier.FirstOrDefault(i => i.System == FhirSystems.Edrpou)?.Value, 16);
                req.ReferralType = ReferralTypes.ExternalClinic;
                break;
            case PractitionerRole role:
                if (role.Organization?.Reference != null && refs.TryGetValue(role.Organization.Reference, out var o2) && o2 is Organization org2)
                { req.ReferrerOrganizationName = Trim(org2.Name, 256); req.ReferrerOrganizationEdrpou = Trim(org2.Identifier.FirstOrDefault(i => i.System == FhirSystems.Edrpou)?.Value, 16); req.ReferralType = ReferralTypes.ExternalClinic; }
                if (role.Practitioner?.Reference != null && refs.TryGetValue(role.Practitioner.Reference, out var p2) && p2 is Practitioner pr2)
                    req.ReferrerDoctorName = Trim(pr2.Name.FirstOrDefault() is { } n2 ? n2.Text ?? string.Join(" ", new[] { n2.Family }.Concat(n2.Given)) : null, 256);
                break;
            default:
                req.ReferrerDoctorName ??= Trim(requester.Display, 256);
                break;
        }
    }

    // ------------------------------------------------------------------ скасування

    /// <summary>Скасування ServiceRequest: його тести відхиляються, якщо робота ще не почалася; усі тести замовлення скасовано — замовлення скасовано.</summary>
    private async Task RevokeAsync(LabFhirServiceRequest row)
    {
        if (row.Status == FhirRequestStatuses.Revoked) return;
        var order = await _db.Orders.Include(o => o.Tests).ThenInclude(t => t.Result).Include(o => o.Samples).Include(o => o.Charges).FirstAsync(o => o.Id == row.OrderId);
        var ids = JsonSerializer.Deserialize<List<string>>(row.OrderTestIds) ?? new();
        var tests = order.Tests.Where(t => ids.Contains(t.Id)).ToList();
        var started = tests.Where(t => t.Status != OrderTestStatuses.Rejected && (t.Result != null || t.Status is not (OrderTestStatuses.Pending or OrderTestStatuses.InAnalysis) || t.ReleasedAt != null)).ToList();
        if (started.Count > 0)
            throw FhirException.Conflict($"Скасування неможливе: дослідження вже виконується або має результат ({string.Join(", ", started.Select(t => t.TestCode))})");
        const string reason = "Скасовано в МІС";
        foreach (var t in tests) { t.Status = OrderTestStatuses.Rejected; t.RejectReason = reason; }
        row.Status = FhirRequestStatuses.Revoked; row.RevokedAt = DateTime.UtcNow; row.ModifiedOn = DateTime.UtcNow;
        if (order.Tests.All(t => t.Status == OrderTestStatuses.Rejected) && order.Status is not (OrderStatuses.Cancelled or OrderStatuses.Rejected))
        {
            var before = order.Status;
            order.Status = OrderStatuses.Cancelled; order.CancelReason = reason;
            foreach (var s in order.Samples.Where(s => s.Status is SampleStatuses.Pending or SampleStatuses.Collected)) { s.Status = SampleStatuses.Rejected; s.RejectReason = "Замовлення скасовано"; }
            _audit.Log("CANCEL", "lab_order", order.Id, new { status = before }, new { status = order.Status, reason });
        }
        await _billing.RecalculateAsync(order);
        _audit.Log("FHIR_ORDER_REVOKE", "lab_order", order.Id, null, new { request = $"{row.IdentifierSystem}|{row.IdentifierValue}", tests = tests.Select(t => t.TestCode) });
    }
}
