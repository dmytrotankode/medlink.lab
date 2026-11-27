using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Ehealth;

public sealed record EhealthReportRole(string? LocalEmployeeId, string? EhealthEmployeeId);
public sealed record EhealthReportRoles(EhealthReportRole RecordedBy, EhealthReportRole Performer, EhealthReportRole ResultsInterpreter);

public sealed class EhealthPackage
{
    public string Json { get; init; } = "";
    public string Hash { get; init; } = "";
    public string ReportId { get; init; } = "";
    public string PatientId { get; init; } = "";
    public string? ServiceRequestId { get; init; }
    public List<string> ObservationIds { get; init; } = new();
    public EhealthReportRoles? Roles { get; init; }
    public List<string> SpecimenIds { get; init; } = new();
    public byte[] Bytes => new UTF8Encoding(false).GetBytes(Json);
}

public sealed class EhealthPackageBuilder
{
    private readonly LisDbContext _db;
    private readonly EhealthOptions _options;
    private readonly EhealthIdentity _identity;
    private readonly ConclusionService _conclusion;
    private readonly IEhealthTenantIdentity _tenantIdentity;

    public EhealthPackageBuilder(LisDbContext db, EhealthOptions options, EhealthIdentity identity, IEhealthTenantIdentity tenantIdentity, ConclusionService conclusion) { _db = db; _options = options; _identity = identity; _tenantIdentity = tenantIdentity; _conclusion = conclusion; }

    private static readonly UTF8Encoding Utf8 = new(false);

    public async Task<(string PatientId, string? ServiceRequestId, string? ReferralId)> RoutingAsync(LabOrder o)
    {
        var referral = o.EhealthReferralId == null ? null : await _db.Referrals.AsNoTracking().FirstOrDefaultAsync(r => r.Id == o.EhealthReferralId);
        return (referral?.EhealthPatientId ?? referral?.PatientCardId ?? o.PatientId, referral == null ? null : referral.EhealthId ?? referral.Id, referral?.Id);
    }

    public async Task<(EhealthPackage? Package, List<string> Problems)> BuildSubmitAsync(LabOrder o, string signerEmployeeId)
    {
        var problems = new List<string>();
        var report = o.DiagnosticReportId == null ? null : await _db.DiagnosticReports.FirstOrDefaultAsync(r => r.Id == o.DiagnosticReportId);
        if (report == null) { problems.Add("немає медичного висновку (mis_diagnostic_report)"); return (null, problems); }
        var referral = o.EhealthReferralId == null ? null : await _db.Referrals.AsNoTracking().FirstOrDefaultAsync(r => r.Id == o.EhealthReferralId);
        var paper = o.PaperReferralId == null ? null : await _db.PaperReferrals.AsNoTracking().FirstOrDefaultAsync(r => r.Id == o.PaperReferralId);

        var legalEntity = _tenantIdentity.LegalEntityId(o.TenantId);
        var employee = _identity.EmployeeId(signerEmployeeId);
        if (legalEntity == null) problems.Add("не налаштовано ідентифікатор закладу в ЕСОЗ (налаштування тенанта ehealthLegalEntityId)");
        if (employee == null) problems.Add("не налаштовано ідентифікатор працівника в ЕСОЗ (Ehealth:Employees або Ehealth:DefaultEmployeeId)");

        var service = await _db.ServiceCatalog.AsNoTracking().FirstOrDefaultAsync(s => s.Id == report.EhealthServiceCatalogServiceId);
        var serviceId = service == null ? null : service.EhealthId ?? service.Id;
        if (serviceId == null || report.EhealthServiceCatalogServiceId == MedLinkEnums.EmptyGuid) problems.Add("послуга не знайдена в каталозі eHealth (code діагностичного звіту)");

        var patientId = referral?.EhealthPatientId ?? referral?.PatientCardId ?? o.PatientId;
        var drId = Uuid1.NewString();
        var issued = Iso(report.IssuedAt ?? o.ReleasedAt ?? DateTime.UtcNow);

        // FR-GAP-004.4: конфіденційні показники в ЕСОЗ — лише з дозволом зовнішньої передачі; анонімне замовлення — ніколи
        var tests = o.Tests.Where(t => (OrderTestStatuses.VerifiedAny.Contains(t.Status) || t.ReleasedAt != null) && ConfidentialPolicy.ExternalAllowed(t, o)).OrderBy(t => t.DisplayOrder).ToList();
        if (tests.Count == 0) problems.Add("немає верифікованих результатів для передачі");

        var performerLocal = tests.Select(t => PerformerOf(t.Result)).OfType<string>().GroupBy(x => x).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => g.Key).FirstOrDefault() ?? signerEmployeeId;
        var (manualConclusion, performerOverride, interpreterOverride) = await _conclusion.OverridesAsync(o.Id);
        if (performerOverride != null) performerLocal = performerOverride;
        var interpreterLocal = interpreterOverride ?? signerEmployeeId;
        var performer = _identity.EmployeeId(performerLocal) ?? employee;
        var interpreter = interpreterOverride == null ? employee : _identity.EmployeeId(interpreterOverride);
        if (performerOverride != null && _identity.EmployeeId(performerOverride) == null) problems.Add("виконавець діагностики не має ідентифікатора працівника в ЕСОЗ (Ehealth:Employees)");
        if (interpreterOverride != null && interpreter == null) problems.Add("інтерпретатор результатів не має ідентифікатора працівника в ЕСОЗ (Ehealth:Employees)");
        var roles = new EhealthReportRoles(new(signerEmployeeId, employee), new(performerLocal, performer), new(interpreterLocal, interpreter));

        var specimens = await _db.EhealthSpecimens.AsNoTracking().Where(x => x.OrderId == o.Id && x.Status == EhealthSpecimenStatuses.Registered)
            .Select(x => new { x.SampleId, x.EhealthId }).ToListAsync();
        var specimenBySample = specimens.GroupBy(x => x.SampleId).ToDictionary(g => g.Key, g => g.First().EhealthId);

        var observations = new JsonArray();
        var obsIds = new List<string>();
        foreach (var t in tests)
        {
            var res = t.Result;
            var def = t.Test ?? await _db.Tests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == t.TestId);
            var loinc = string.IsNullOrWhiteSpace(def?.LoincCode) ? (_options.Simulated ? "MOCK-" + t.TestCode : null) : def!.LoincCode;
            if (loinc == null) { problems.Add($"показник {t.TestCode} не має коду LOINC"); continue; }
            if (res == null || (res.NumericValue == null && string.IsNullOrWhiteSpace(res.StringValue))) { problems.Add($"показник {t.TestCode} без значення"); continue; }
            var obsId = Uuid1.NewString();
            obsIds.Add(obsId);
            var unit = string.IsNullOrWhiteSpace(res.Unit) ? def!.Unit : res.Unit;
            var ob = new JsonObject
            {
                ["id"] = obsId, ["status"] = EhealthPackageContract.ObservationValid,
                ["diagnostic_report"] = EhealthRef.Identifier("diagnostic_report", drId),
                ["categories"] = new JsonArray(EhealthRef.Coding("eHealth/observation_categories", "laboratory")),
                ["code"] = EhealthRef.Coding("eHealth/LOINC/observation_codes", loinc),
                ["issued"] = Iso(res.VerifiedAt ?? res.EnteredAt),
                ["effective_date_time"] = Iso(res.MeasuredAt ?? res.EnteredAt),
                ["primary_source"] = true,
                ["performer"] = (_identity.EmployeeId(PerformerOf(res)) ?? employee) is { } obsPerformer ? EhealthRef.Identifier("employee", obsPerformer) : null
            };
            if (t.SampleId != null && specimenBySample.TryGetValue(t.SampleId, out var spId)) ob["specimen"] = EhealthRef.Identifier("specimen", spId);
            if (res.NumericValue != null)
            {
                ob["value_quantity"] = new JsonObject { ["value"] = res.NumericValue, ["comparator"] = "=", ["unit"] = unit, ["system"] = "eHealth/ucum/units", ["code"] = string.IsNullOrWhiteSpace(unit) ? "1" : unit };
                if (res.NormLow != null || res.NormHigh != null)
                {
                    var range = new JsonObject();
                    if (res.NormLow != null) range["low"] = Quantity(res.NormLow.Value, unit, ">=");
                    if (res.NormHigh != null) range["high"] = Quantity(res.NormHigh.Value, unit, "<=");
                    ob["reference_ranges"] = new JsonArray(range);
                }
            }
            else ob["value_string"] = res.StringValue;
            var interpretation = res.Flag switch { "NORMAL" => "N", "LOW" => "L", "HIGH" => "H", "CRIT_LOW" => "LL", "CRIT_HIGH" => "HH", "ABNORMAL" => "A", _ => null };
            if (interpretation != null) ob["interpretation"] = EhealthRef.Coding("eHealth/observation_interpretations", interpretation);
            if (!string.IsNullOrWhiteSpace(res.OperatorComment)) ob["comment"] = res.OperatorComment;
            observations.Add(ob);
        }

        var dr = new JsonObject
        {
            ["id"] = drId, ["status"] = EhealthPackageContract.StatusFinal,
            ["code"] = serviceId == null ? null : EhealthRef.Identifier("service", serviceId),
            ["category"] = new JsonArray(EhealthRef.Coding("eHealth/diagnostic_report_categories", _options.DiagnosticReportCategoryCode)),
            ["effective_period"] = new JsonObject
            {
                ["start"] = Iso(report.EffectiveDateTimeStart ?? report.EffectiveDateTimeEnd ?? o.OrderDatetime),
                ["end"] = Iso(report.EffectiveDateTimeEnd ?? report.EffectiveDateTimeStart ?? o.OrderDatetime)
            },
            ["issued"] = issued, ["primary_source"] = true,
            ["performer"] = performer != null ? new JsonObject { ["reference"] = EhealthRef.Identifier("employee", performer) }
                : new JsonObject { ["text"] = report.PerformerString ?? "Лаборант" },
            ["recorded_by"] = employee == null ? null : EhealthRef.Identifier("employee", employee),
            ["results_interpreter"] = interpreter == null ? null : new JsonObject { ["reference"] = EhealthRef.Identifier("employee", interpreter) },
            ["managing_organization"] = legalEntity == null ? null : EhealthRef.Identifier("legal_entity", legalEntity)
        };
        var conclusion = manualConclusion ?? report.Description;
        if (!string.IsNullOrWhiteSpace(conclusion)) dr["conclusion"] = conclusion!.Length > 4000 ? conclusion[..4000] : conclusion;
        if (_identity.DivisionId() is { } div) dr["division"] = EhealthRef.Identifier("division", div);
        var specimenIds = specimenBySample.Values.Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        if (specimenIds.Count > 0) dr["specimens"] = new JsonArray(specimenIds.Select(id => (JsonNode)EhealthRef.Identifier("specimen", id)).ToArray());

        string? srId = null;
        if (referral != null)
        {
            srId = referral.EhealthId ?? referral.Id;
            dr["based_on"] = EhealthRef.Identifier("service_request", srId);
        }
        else if (paper != null)
        {
            if (string.IsNullOrWhiteSpace(paper.RequesterLegalEntityEdrpou)) problems.Add("паперове направлення: не вказано ЄДРПОУ закладу-направника");
            if (string.IsNullOrWhiteSpace(paper.RequesterEmployeeName)) problems.Add("паперове направлення: не вказано ПІБ лікаря-направника");
            dr["paper_referral"] = new JsonObject
            {
                ["requisition"] = paper.RefNumber, ["requester_legal_entity_name"] = paper.RequesterLegalEntityName,
                ["requester_legal_entity_edrpou"] = paper.RequesterLegalEntityEdrpou, ["requester_employee_name"] = paper.RequesterEmployeeName,
                ["service_request_date"] = paper.RegDate.ToString("yyyy-MM-dd"), ["note"] = paper.Description
            };
        }

        var package = new JsonObject { ["diagnostic_report"] = dr, ["observations"] = observations };
        StripNulls(package);
        problems.AddRange(EhealthPackageContract.Validate(package).Select(x => "схема пакета: " + x));
        if (problems.Count > 0) return (null, problems);

        var json = package.ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        return (new EhealthPackage
        {
            Json = json, Hash = Convert.ToHexString(SHA256.HashData(Utf8.GetBytes(json))).ToLowerInvariant(), ReportId = drId, PatientId = patientId,
            ServiceRequestId = srId, ObservationIds = obsIds, Roles = roles, SpecimenIds = specimenIds
        }, problems);
    }

    public (EhealthPackage? Package, List<string> Problems) BuildCancel(string submittedPackageJson, string patientId, string reasonCode, string? explanatoryLetter)
    {
        var problems = new List<string>();
        JsonNode? node;
        try { node = JsonNode.Parse(submittedPackageJson); } catch (JsonException) { return (null, new List<string> { "збережений пакет відправки пошкоджено" }); }
        var dr = node?["diagnostic_report"] as JsonObject; var obs = node?["observations"] as JsonArray;
        if (dr == null || obs == null) return (null, new List<string> { "збережений пакет відправки не містить звіту/спостережень" });
        dr["status"] = EhealthPackageContract.StatusEnteredInError;
        dr["cancellation_reason"] = EhealthRef.Coding("eHealth/cancellation_reasons", reasonCode);
        if (!string.IsNullOrWhiteSpace(explanatoryLetter)) dr["explanatory_letter"] = explanatoryLetter;
        foreach (var o in obs.OfType<JsonObject>()) o["status"] = EhealthPackageContract.StatusEnteredInError;
        problems.AddRange(EhealthPackageContract.Validate(node, cancel: true).Select(x => "схема пакета скасування: " + x));
        if (problems.Count > 0) return (null, problems);
        var json = node!.ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        return (new EhealthPackage
        {
            Json = json, Hash = Convert.ToHexString(SHA256.HashData(Utf8.GetBytes(json))).ToLowerInvariant(), ReportId = dr["id"]!.GetValue<string>(), PatientId = patientId,
            ObservationIds = obs.OfType<JsonObject>().Select(o => o["id"]!.GetValue<string>()).ToList()
        }, problems);
    }

    public static void StripNulls(JsonNode? n)
    {
        if (n is JsonObject o)
        {
            foreach (var k in o.Where(kv => kv.Value == null).Select(kv => kv.Key).ToList()) o.Remove(k);
            foreach (var v in o.Select(kv => kv.Value).ToList()) StripNulls(v);
        }
        else if (n is JsonArray a) foreach (var v in a) StripNulls(v);
    }

    private static JsonObject Quantity(double v, string? unit, string comparator) =>
        new() { ["value"] = v, ["comparator"] = comparator, ["unit"] = unit, ["system"] = "eHealth/ucum/units", ["code"] = string.IsNullOrWhiteSpace(unit) ? "1" : unit };

    private static string? PerformerOf(LabTestResult? r) =>
        r?.EnteredById is { Length: > 0 } e && e != MedLinkEnums.EmptyGuid ? e : r?.VerifiedById is { Length: > 0 } v && v != MedLinkEnums.EmptyGuid ? v : null;

    internal static string Iso(DateTime d) => DateTime.SpecifyKind(d, d.Kind == DateTimeKind.Unspecified ? DateTimeKind.Utc : d.Kind).ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'");
}
