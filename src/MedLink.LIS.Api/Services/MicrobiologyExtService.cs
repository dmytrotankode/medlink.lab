// Мікробіологія — розширення (FR-MIC-009…013):
//  • експорт у WHONET (BacLink-сумісний плаский файл, TAB або «;», UTF-8, перший рядок — заголовки) із зіставленням кодів організму/антибіотика/біоматеріалу
//    та псевдонімізацією пацієнта (HMAC-SHA256, без ПІБ); незіставлені організми — у звіті, експорт не переривається;
//  • експертні правила EUCAST (CRUD, стартовий набір, повторне застосування, скасування лікарем з причиною);
//  • локалізація інфекції й ознака «внутрішньолікарняна» (> 48 год від госпіталізації — авто, лікар може змінити);
//  • імпорт результатів мікробіологічних приладів за профілем (CSV з мапою колонок або ASTM): ідентифікація, МІК + інтерпретація, сигнал гемокультури.
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class InfectionRequest
{
    public string? InfectionLocusCode { get; set; }
    public string? InfectionType { get; set; }
    public DateTime? AdmissionAt { get; set; }
    public DateTime? SpecimenTakenAt { get; set; }
    /// <summary>Ручне значення ознаки «внутрішньолікарняна»; null разом з resetHospitalAcquired=true — повернути автоматичне визначення.</summary>
    public bool? HospitalAcquired { get; set; }
    public bool ResetHospitalAcquired { get; set; }
}

public sealed class ExpertRuleRequest
{
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? EucastVersion { get; set; }
    public string? OrganismCodes { get; set; }
    public string? OrganismGroup { get; set; }
    public string? ConditionAntibioticCode { get; set; }
    public string? ConditionInterpretation { get; set; }
    public string? ConditionPhenotype { get; set; }
    public string? Action { get; set; }
    public string? TargetAntibioticCodes { get; set; }
    public string? TargetCategory { get; set; }
    public string? Comment { get; set; }
    public bool? InferUntested { get; set; }
    public int? Priority { get; set; }
    public bool? IsActive { get; set; }
}

public sealed class CodeMapRequest
{
    public string Kind { get; set; } = "ORGANISM";
    public string Scope { get; set; } = "WHONET";
    public string LisCode { get; set; } = "";
    public string ExternalCode { get; set; } = "";
    public string? DiskContent { get; set; }
    public string? Note { get; set; }
}

public sealed class InfectionLocusRequest { public string Code { get; set; } = ""; public string Name { get; set; } = ""; public bool IsActive { get; set; } = true; }

public sealed class InstrumentProfileRequest
{
    public string? Code { get; set; }
    public string? Name { get; set; }
    public string? Vendor { get; set; }
    public string? DataKind { get; set; }
    public string? Format { get; set; }
    public string? Delimiter { get; set; }
    public Dictionary<string, string>? Columns { get; set; }
    public double? MinScore { get; set; }
    public bool? IsActive { get; set; }
}

public sealed class InstrumentImportRequest
{
    public string ProfileCode { get; set; } = "";
    public string Content { get; set; } = "";
}

public sealed class WhonetQuery
{
    public DateTime From { get; set; }
    public DateTime To { get; set; }
    public string? DepartmentId { get; set; }
    /// <summary>Код біоматеріалу ЛІС або локус посіву.</summary>
    public string? Specimen { get; set; }
    public string? OrganismCode { get; set; }
    public bool FirstIsolateOnly { get; set; }
    /// <summary>TAB | SEMICOLON</summary>
    public string Delimiter { get; set; } = "TAB";
    public string? LabCode { get; set; }
}

public sealed class MicrobiologyExtService
{
    public const string WhonetScope = "WHONET";
    private static readonly string[] MapKinds = { "ORGANISM", "ANTIBIOTIC", "SPECIMEN", "LOCUS" };
    private static readonly string[] Vendors = { "VITEK2", "VITEK_MS", "PHOENIX", "MALDI_BIOTYPER", "BACTALERT", "GENERIC" };
    private static readonly string[] DataKinds = { "AST", "ID", "BLOOD_CULTURE" };
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly MicrobiologyService _micro;
    private readonly IConfiguration _config;
    private readonly ITenantContext _tenant;

    public MicrobiologyExtService(LisDbContext db, IAuditService audit, ICurrentEmployee current, MicrobiologyService micro, IConfiguration config, ITenantContext tenant)
    {
        _db = db; _audit = audit; _current = current; _micro = micro; _config = config; _tenant = tenant;
    }

    // ================================================================== локалізація інфекції (FR-MIC-011)

    /// <summary>Автоматичне визначення: зразок узято більше ніж через 48 год після госпіталізації → внутрішньолікарняна.</summary>
    public static bool? AutoHospitalAcquired(DateTime? admissionAt, DateTime? takenAt) =>
        admissionAt == null || takenAt == null ? null : (takenAt.Value - admissionAt.Value).TotalHours > 48;

    public async Task<object> SaveInfectionAsync(string cultureId, InfectionRequest req)
    {
        var c = await _db.Cultures.FirstOrDefaultAsync(x => x.Id == cultureId && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Посів", cultureId);
        var before = new { c.InfectionLocusCode, c.InfectionType, c.AdmissionAt, c.SpecimenTakenAt, c.HospitalAcquired, c.HospitalAcquiredAuto };
        if (req.InfectionLocusCode != null)
        {
            var code = req.InfectionLocusCode.Trim();
            if (code.Length > 0 && !await _db.InfectionLoci.AnyAsync(l => l.Code == code && l.RecordState != RecordStates.Deleted))
                throw ValidationException.Field("infectionLocusCode", $"Локалізацію «{code}» не знайдено в довіднику");
            c.InfectionLocusCode = code.Length == 0 ? null : code;
        }
        if (req.InfectionType != null) c.InfectionType = string.IsNullOrWhiteSpace(req.InfectionType) ? null : req.InfectionType.Trim();
        if (req.AdmissionAt.HasValue) c.AdmissionAt = req.AdmissionAt;
        if (req.SpecimenTakenAt.HasValue) c.SpecimenTakenAt = req.SpecimenTakenAt;
        if (c.SpecimenTakenAt == null)
            c.SpecimenTakenAt = await _db.OrderTests.AsNoTracking().Where(t => t.Id == c.OrderTestId && t.Sample != null).Select(t => t.Sample!.CollectedAt).FirstOrDefaultAsync();
        if (c.AdmissionAt.HasValue && c.SpecimenTakenAt.HasValue && c.SpecimenTakenAt < c.AdmissionAt.Value.AddDays(-30))
            throw ValidationException.Field("admissionAt", "Дата госпіталізації пізніша за взяття зразка більш ніж на 30 діб — перевірте дати");
        if (req.HospitalAcquired.HasValue)
        {
            c.HospitalAcquired = req.HospitalAcquired; c.HospitalAcquiredAuto = false; c.HospitalAcquiredSetById = string.IsNullOrWhiteSpace(_current.EmployeeId) ? null : _current.EmployeeId;
        }
        else if (req.ResetHospitalAcquired || c.HospitalAcquiredAuto)
        {
            c.HospitalAcquiredAuto = true; c.HospitalAcquiredSetById = null;
            c.HospitalAcquired = AutoHospitalAcquired(c.AdmissionAt, c.SpecimenTakenAt);
        }
        _audit.Log("INFECTION", "lab_culture_order", c.Id, before, new { c.InfectionLocusCode, c.InfectionType, c.AdmissionAt, c.SpecimenTakenAt, c.HospitalAcquired, c.HospitalAcquiredAuto });
        await _db.SaveChangesAsync();
        return await _micro.GetAsync(c.Id);
    }

    public async Task<List<object>> LociAsync() =>
        (await _db.InfectionLoci.AsNoTracking().Where(l => l.RecordState != RecordStates.Deleted).OrderBy(l => l.Name).ToListAsync()).Select(l => (object)new { l.Id, l.Code, l.Name, l.IsActive }).ToList();

    public async Task<object> SaveLocusAsync(string? id, InfectionLocusRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Code) || string.IsNullOrWhiteSpace(req.Name)) throw ValidationException.Field("code", "Вкажіть код і назву локалізації");
        var code = req.Code.Trim().ToUpperInvariant();
        var l = id == null ? new LabMicroInfectionLocus() : await _db.InfectionLoci.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Локалізація", id);
        if (await _db.InfectionLoci.AnyAsync(x => x.Code == code && x.Id != l.Id && x.RecordState != RecordStates.Deleted)) throw new ConflictException($"Локалізація з кодом «{code}» уже є");
        l.Code = code; l.Name = req.Name.Trim(); l.IsActive = req.IsActive;
        if (id == null) _db.InfectionLoci.Add(l);
        await _db.SaveChangesAsync();
        return new { l.Id, l.Code, l.Name, l.IsActive };
    }

    // ================================================================== експертні правила (FR-MIC-010)

    public async Task<List<object>> RulesAsync() =>
        (await _db.ExpertRules.AsNoTracking().Where(r => r.RecordState != RecordStates.Deleted).OrderBy(r => r.Priority).ThenBy(r => r.Code).ToListAsync()).Select(RuleDto).ToList();

    public async Task<object> SaveRuleAsync(string? id, ExpertRuleRequest req)
    {
        var r = id == null ? new LabMicroExpertRule() : await _db.ExpertRules.FirstOrDefaultAsync(x => x.Id == id && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Експертне правило", id);
        var before = id == null ? null : RuleDto(r);
        if (id == null || req.Code != null)
        {
            var code = (req.Code ?? "").Trim().ToUpperInvariant();
            if (code.Length == 0) throw ValidationException.Field("code", "Вкажіть код правила");
            if (await _db.ExpertRules.AnyAsync(x => x.Code == code && x.Id != r.Id && x.RecordState != RecordStates.Deleted)) throw new ConflictException($"Правило «{code}» уже є");
            r.Code = code;
        }
        if (id == null || req.Name != null) { if (string.IsNullOrWhiteSpace(req.Name)) throw ValidationException.Field("name", "Вкажіть назву правила"); r.Name = req.Name.Trim(); }
        if (req.EucastVersion != null) r.EucastVersion = req.EucastVersion.Trim();
        if (req.OrganismCodes != null) r.OrganismCodes = Norm(req.OrganismCodes);
        if (req.OrganismGroup != null)
        {
            var g = req.OrganismGroup.Trim().ToUpperInvariant();
            if (g.Length > 0 && !MicroRulesEngine.Groups.Contains(g)) throw ValidationException.Field("organismGroup", $"Група: {string.Join(", ", MicroRulesEngine.Groups)}");
            r.OrganismGroup = g.Length == 0 ? null : g;
        }
        if (req.ConditionAntibioticCode != null) r.ConditionAntibioticCode = string.IsNullOrWhiteSpace(req.ConditionAntibioticCode) ? null : req.ConditionAntibioticCode.Trim().ToUpperInvariant();
        if (req.ConditionInterpretation != null) r.ConditionInterpretation = string.IsNullOrWhiteSpace(req.ConditionInterpretation) ? null : req.ConditionInterpretation.Trim().ToUpperInvariant();
        if (req.ConditionPhenotype != null) r.ConditionPhenotype = string.IsNullOrWhiteSpace(req.ConditionPhenotype) ? null : req.ConditionPhenotype.Trim().ToUpperInvariant();
        if (id == null || req.Action != null)
        {
            var a = (req.Action ?? "SET_R").Trim().ToUpperInvariant();
            if (!MicroRulesEngine.Actions.Contains(a)) throw ValidationException.Field("action", $"Дія: {string.Join(", ", MicroRulesEngine.Actions)}");
            r.Action = a;
        }
        if (id == null || req.TargetAntibioticCodes != null)
        {
            r.TargetAntibioticCodes = Norm(req.TargetAntibioticCodes) ?? "";
            if (r.TargetAntibioticCodes.Length == 0) throw ValidationException.Field("targetAntibioticCodes", "Вкажіть антибіотики, до яких застосовується дія");
        }
        if (req.TargetCategory != null) r.TargetCategory = string.IsNullOrWhiteSpace(req.TargetCategory) ? null : req.TargetCategory.Trim().ToUpperInvariant();
        if (r.Action == "SET_CATEGORY" && r.TargetCategory is not ("S" or "I" or "R")) throw ValidationException.Field("targetCategory", "Для дії SET_CATEGORY вкажіть категорію S, I або R");
        if (r.Action == "ADD_COMMENT" && string.IsNullOrWhiteSpace(req.Comment ?? r.Comment)) throw ValidationException.Field("comment", "Для дії ADD_COMMENT вкажіть коментар");
        if (req.Comment != null) r.Comment = string.IsNullOrWhiteSpace(req.Comment) ? null : req.Comment.Trim();
        if (req.InferUntested.HasValue) r.InferUntested = req.InferUntested.Value;
        if (req.Priority.HasValue) r.Priority = req.Priority.Value;
        if (req.IsActive.HasValue) r.IsActive = req.IsActive.Value;
        if (id == null) _db.ExpertRules.Add(r);
        _audit.Log(id == null ? "CREATE" : "UPDATE", "lab_micro_expert_rule", r.Id, before, RuleDto(r));
        await _db.SaveChangesAsync();
        return RuleDto(r);
    }

    public async Task DeleteRuleAsync(string id)
    {
        var r = await _db.ExpertRules.FirstOrDefaultAsync(x => x.Id == id && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Експертне правило", id);
        r.RecordState = RecordStates.Deleted; r.IsActive = false;
        _audit.Log("DELETE", "lab_micro_expert_rule", id, RuleDto(r), null);
        await _db.SaveChangesAsync();
    }

    /// <summary>Завантаження стартового набору правил EUCAST (лише відсутні коди).</summary>
    public async Task<object> LoadStarterRulesAsync()
    {
        var existing = (await _db.ExpertRules.Where(r => r.RecordState != RecordStates.Deleted).Select(r => r.Code).ToListAsync()).ToHashSet();
        var added = MicroRulesEngine.EucastStarter().Where(r => !existing.Contains(r.Code)).ToList();
        _db.ExpertRules.AddRange(added);
        _audit.Log("LOAD_STARTER", "lab_micro_expert_rule", null, null, added.Select(a => a.Code));
        await _db.SaveChangesAsync();
        return new { added = added.Count, codes = added.Select(a => a.Code) };
    }

    public async Task<object> ApplyRulesAsync(string isolateId)
    {
        var isolate = await _db.Isolates.AsNoTracking().FirstOrDefaultAsync(i => i.Id == isolateId) ?? throw NotFoundException.For("Ізолят", isolateId);
        var applied = await MicroRulesEngine.ApplyAsync(_db, isolate.Id);
        return new { applied, culture = await _micro.GetAsync(isolate.CultureOrderId) };
    }

    /// <summary>Скасування застосованого правила лікарем (з причиною): категорія повертається до визначеної за breakpoints; виведений рядок — прихований.</summary>
    public async Task<object> CancelRuleAsync(string susceptibilityId, string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw ValidationException.Field("reason", "Вкажіть причину скасування експертного правила");
        var s = await _db.Susceptibilities.Include(x => x.Isolate).FirstOrDefaultAsync(x => x.Id == susceptibilityId) ?? throw NotFoundException.For("Результат антибіотикограми", susceptibilityId);
        if (s.AppliedRuleCode == null) throw new ConflictException("До цього результату експертне правило не застосовано") { Code = "MICRO_RULE_NOT_APPLIED" };
        var before = new { s.Interpretation, s.AppliedRuleCode, s.RuleComment, s.HiddenOnReport };
        s.RuleCancelled = true; s.RuleCancelReason = reason.Trim();
        if (s.Method == MicroRulesEngine.InferredMethod) { s.HiddenOnReport = true; s.Interpretation = ""; }
        else { s.Interpretation = s.RawInterpretation ?? s.Interpretation; s.HiddenOnReport = false; }
        s.RuleComment = null;
        _audit.Log("RULE_CANCEL", "lab_susceptibility_result", s.Id, before, new { s.Interpretation, s.RuleCancelled }, reason.Trim());
        await _db.SaveChangesAsync();
        return await _micro.GetAsync(s.Isolate!.CultureOrderId);
    }

    private static object RuleDto(LabMicroExpertRule r) => new
    {
        r.Id, r.Code, r.Name, r.EucastVersion, r.OrganismCodes, r.OrganismGroup, r.ConditionAntibioticCode, r.ConditionInterpretation, r.ConditionPhenotype,
        r.Action, r.TargetAntibioticCodes, r.TargetCategory, r.Comment, r.InferUntested, r.Priority, r.IsActive
    };

    // ================================================================== зіставлення кодів

    public async Task<List<object>> CodeMapsAsync(string? scope, string? kind)
    {
        var q = _db.MicroCodeMaps.AsNoTracking().Where(m => m.RecordState != RecordStates.Deleted);
        if (!string.IsNullOrWhiteSpace(scope)) { var s = scope.Trim().ToUpperInvariant(); q = q.Where(m => m.Scope == s); }
        if (!string.IsNullOrWhiteSpace(kind)) { var k = kind.Trim().ToUpperInvariant(); q = q.Where(m => m.Kind == k); }
        return (await q.OrderBy(m => m.Scope).ThenBy(m => m.Kind).ThenBy(m => m.LisCode).ToListAsync())
            .Select(m => (object)new { m.Id, m.Kind, m.Scope, m.LisCode, m.ExternalCode, m.DiskContent, m.Note }).ToList();
    }

    /// <summary>Додати/оновити зіставлення (ключ — scope + kind + lisCode для WHONET; для приладу — scope + kind + externalCode).</summary>
    public async Task<object> SaveCodeMapAsync(CodeMapRequest req)
    {
        var kind = (req.Kind ?? "").Trim().ToUpperInvariant();
        if (!MapKinds.Contains(kind)) throw ValidationException.Field("kind", $"Вид: {string.Join(", ", MapKinds)}");
        var scope = string.IsNullOrWhiteSpace(req.Scope) ? WhonetScope : req.Scope.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(req.LisCode) || string.IsNullOrWhiteSpace(req.ExternalCode)) throw ValidationException.Field("externalCode", "Вкажіть код ЛІС і зовнішній код");
        var lis = req.LisCode.Trim();
        var ext = req.ExternalCode.Trim();
        var m = scope == WhonetScope
            ? await _db.MicroCodeMaps.FirstOrDefaultAsync(x => x.Scope == scope && x.Kind == kind && x.LisCode == lis && x.RecordState != RecordStates.Deleted)
            : await _db.MicroCodeMaps.FirstOrDefaultAsync(x => x.Scope == scope && x.Kind == kind && x.ExternalCode == ext && x.RecordState != RecordStates.Deleted);
        if (m == null) { m = new LabMicroCodeMap { Kind = kind, Scope = scope }; _db.MicroCodeMaps.Add(m); }
        m.LisCode = lis; m.ExternalCode = ext; m.DiskContent = string.IsNullOrWhiteSpace(req.DiskContent) ? null : req.DiskContent.Trim(); m.Note = req.Note;
        await _db.SaveChangesAsync();
        return new { m.Id, m.Kind, m.Scope, m.LisCode, m.ExternalCode, m.DiskContent, m.Note };
    }

    public async Task DeleteCodeMapAsync(string id)
    {
        var m = await _db.MicroCodeMaps.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Зіставлення коду", id);
        _db.MicroCodeMaps.Remove(m);
        await _db.SaveChangesAsync();
    }

    // ================================================================== WHONET (FR-MIC-009)

    public sealed record WhonetExport(List<string> Columns, List<List<string>> Rows, List<object> Unmapped, string Text, int Isolates);

    /// <summary>Псевдонім пацієнта: HMAC-SHA256(ключ організації, id пацієнта), 16 hex. Ключ — Whonet:PseudonymKey або похідний від організації.</summary>
    public string Pseudonym(string patientId)
    {
        var key = _config["Whonet:PseudonymKey"];
        if (string.IsNullOrWhiteSpace(key)) key = "medlink-whonet:" + (_tenant.TenantId ?? "");
        using var h = new HMACSHA256(Encoding.UTF8.GetBytes(key));
        return Convert.ToHexString(h.ComputeHash(Encoding.UTF8.GetBytes(patientId)))[..16];
    }

    public async Task<WhonetExport> WhonetAsync(WhonetQuery q)
    {
        if (q.To < q.From) throw ValidationException.Field("to", "Кінець періоду раніше початку");
        var end = q.To.TimeOfDay == TimeSpan.Zero ? q.To.Date.AddDays(1) : q.To;
        var sep = (q.Delimiter ?? "TAB").Trim().ToUpperInvariant() switch { "SEMICOLON" or ";" => ";", _ => "\t" };
        var cultures = await _db.Cultures.AsNoTracking()
            .Include(c => c.Order).ThenInclude(o => o!.Patient)
            .Include(c => c.OrderTest).ThenInclude(t => t!.Test).ThenInclude(t => t!.BiomaterialType)
            .Include(c => c.OrderTest).ThenInclude(t => t!.Sample)
            .Include(c => c.Isolates).ThenInclude(i => i.Organism)
            .Include(c => c.Isolates).ThenInclude(i => i.Susceptibilities).ThenInclude(s => s.Antibiotic)
            .Where(c => c.RecordState != RecordStates.Deleted && (c.SpecimenTakenAt ?? c.IncubationStart) >= q.From && (c.SpecimenTakenAt ?? c.IncubationStart) < end)
            .ToListAsync();
        if (!string.IsNullOrWhiteSpace(q.DepartmentId)) cultures = cultures.Where(c => c.Order?.DepartmentId == q.DepartmentId).ToList();
        var maps = await _db.MicroCodeMaps.AsNoTracking().Where(m => m.Scope == WhonetScope && m.RecordState != RecordStates.Deleted).ToListAsync();
        string? Map(string kind, string? lis) => lis == null ? null : maps.FirstOrDefault(m => m.Kind == kind && string.Equals(m.LisCode, lis, StringComparison.OrdinalIgnoreCase))?.ExternalCode;
        var divisions = await _db.Divisions.AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.Name);
        var loci = await _db.InfectionLoci.AsNoTracking().ToDictionaryAsync(l => l.Code, l => l.Name);
        var version = await _db.EucastBreakpoints.AsNoTracking().Where(b => b.RecordState != RecordStates.Deleted).Select(b => b.EucastVersion).OrderByDescending(v => v).FirstOrDefaultAsync() ?? "v14.0_2024";
        var labCode = string.IsNullOrWhiteSpace(q.LabCode) ? (_config["Whonet:LabCode"] ?? "LAB") : q.LabCode.Trim();

        var unmapped = new List<object>();
        var records = new List<(LabCultureOrder C, LabIsolate I, string Org, string? Spec, DateTime Date)>();
        foreach (var c in cultures)
        {
            var bio = c.OrderTest?.Test?.BiomaterialType?.Code;
            var spec = Map("SPECIMEN", bio) ?? Map("SPECIMEN", c.SpecimenLocus);
            if (!string.IsNullOrWhiteSpace(q.Specimen) && !string.Equals(q.Specimen, bio, StringComparison.OrdinalIgnoreCase) && !string.Equals(q.Specimen, c.SpecimenLocus, StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var i in c.Isolates.Where(i => i.IsClinicallySignificant))
            {
                if (!string.IsNullOrWhiteSpace(q.OrganismCode) && !string.Equals(i.Organism?.Code, q.OrganismCode, StringComparison.OrdinalIgnoreCase)) continue;
                var org = Map("ORGANISM", i.Organism?.Code);
                if (org == null)
                {
                    unmapped.Add(new { kind = "ORGANISM", lisCode = i.Organism?.Code, name = i.Organism?.LatinName, cultureId = c.Id, orderNumber = c.Order?.OrderNumber, reason = "не зіставлено з кодом WHONET — ізолят не вивантажено" });
                    continue;
                }
                if (spec == null) unmapped.Add(new { kind = "SPECIMEN", lisCode = bio ?? c.SpecimenLocus, name = c.SpecimenLocus, cultureId = c.Id, orderNumber = c.Order?.OrderNumber, reason = "біоматеріал не зіставлено — колонка SPEC_TYPE порожня" });
                records.Add((c, i, org, spec, c.SpecimenTakenAt ?? c.IncubationStart));
            }
        }
        if (q.FirstIsolateOnly)
            records = records.GroupBy(r => (r.C.Order?.PatientId ?? r.C.OrderId, r.Org)).Select(g => g.OrderBy(r => r.Date).ThenBy(r => r.I.IsolateNumber).First()).ToList();

        // колонки антибіотиків: <код WHONET>_ND<доза> (зона), _NM (МІК), _NE (E-тест), <код> (категорія)
        var abCols = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var reportedAntibiotics = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? AbCode(LabAntibiotic? a)
        {
            if (a == null) return null;
            var code = Map("ANTIBIOTIC", a.Code);
            if (code == null && reportedAntibiotics.Add(a.Code))
                unmapped.Add(new { kind = "ANTIBIOTIC", lisCode = a.Code, name = a.Name, cultureId = (string?)null, orderNumber = (string?)null, reason = "антибіотик не зіставлено — колонки не вивантажено" });
            return code;
        }
        string Dose(LabAntibiotic a) => maps.FirstOrDefault(m => m.Kind == "ANTIBIOTIC" && string.Equals(m.LisCode, a.Code, StringComparison.OrdinalIgnoreCase))?.DiskContent
                                        ?? a.DefaultDiskContentMcg?.ToString("0.##", CultureInfo.InvariantCulture) ?? "";
        var perRow = new List<Dictionary<string, string>>();
        foreach (var r in records)
        {
            var d = new Dictionary<string, string>();
            foreach (var s in r.I.Susceptibilities.Where(s => s.Method != MicroRulesEngine.InferredMethod || !s.RuleCancelled))
            {
                var code = AbCode(s.Antibiotic);
                if (code == null) continue;
                if (s.ZoneDiameterMm.HasValue) d[$"{code}_ND{Dose(s.Antibiotic!)}"] = s.ZoneDiameterMm.Value.ToString("0.#", CultureInfo.InvariantCulture);
                if (s.MicValueMgL.HasValue) d[s.Method == "MIC_E_TEST" ? $"{code}_NE" : $"{code}_NM"] = s.MicValueMgL.Value.ToString("0.###", CultureInfo.InvariantCulture);
                if (!string.IsNullOrEmpty(s.Interpretation)) d[code] = s.Interpretation;
            }
            foreach (var k in d.Keys) abCols[k] = 0;
            perRow.Add(d);
        }
        var columns = new List<string> { "LABORATORY", "PATIENT_ID", "SEX", "DATE_BIRTH", "AGE", "WARD", "DEPARTMENT", "WARD_TYPE", "DATE_ADMIS", "SPEC_NUM", "SPEC_DATE", "SPEC_TYPE",
            "LOCAL_SPEC", "ORGANISM", "ISOL_NUM", "INFECT_LOC", "NOSOCOMIAL", "ESBL", "MRSA", "CARBAPENEM", "GUIDELINES" };
        columns.AddRange(abCols.Keys);
        var rows = new List<List<string>>();
        for (var ix = 0; ix < records.Count; ix++)
        {
            var (c, i, org, spec, date) = records[ix];
            var p = c.Order?.Patient;
            var ph = (i.ResistancePhenotypes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
            var birth = p?.Birthday;
            var age = birth.HasValue ? (int)((date - birth.Value).TotalDays / 365.25) : (int?)null;
            var row = new List<string>
            {
                labCode, Pseudonym(c.Order?.PatientId ?? c.OrderId), Sex(p?.Gender), birth?.ToString("yyyy-MM-dd") ?? "", age?.ToString(CultureInfo.InvariantCulture) ?? "",
                c.Order?.RequestingDepartmentName ?? "", c.Order?.DepartmentId != null && divisions.TryGetValue(c.Order.DepartmentId, out var dn) ? dn : "",
                c.Order?.ReferralContext switch { "INPATIENT" => "in", "AMBULATORY" => "out", _ => "" },
                c.AdmissionAt?.ToString("yyyy-MM-dd") ?? "", c.OrderTest?.Sample?.Barcode ?? c.Order?.OrderNumber ?? "", date.ToString("yyyy-MM-dd"), spec ?? "",
                c.SpecimenLocus ?? "", org, i.IsolateNumber.ToString(CultureInfo.InvariantCulture),
                c.InfectionLocusCode != null ? (Map("LOCUS", c.InfectionLocusCode) ?? (loci.GetValueOrDefault(c.InfectionLocusCode) ?? c.InfectionLocusCode)) : "",
                c.HospitalAcquired switch { true => "Y", false => "N", _ => "" },
                ph.Contains("ESBL") ? "+" : "", ph.Contains("MRSA") ? "+" : "", ph.Contains("CRE") || ph.Contains("CR_NF") ? "+" : "", $"EUCAST {version}"
            };
            row.AddRange(abCols.Keys.Select(k => perRow[ix].GetValueOrDefault(k) ?? ""));
            rows.Add(row);
        }
        var sb = new StringBuilder();
        sb.Append(string.Join(sep, columns)).Append("\r\n");
        foreach (var row in rows) sb.Append(string.Join(sep, row.Select(v => v.Replace(sep, " ").Replace("\r", " ").Replace("\n", " ")))).Append("\r\n");
        _audit.Log("WHONET_EXPORT", "lab_culture_order", null, null, new { q.From, q.To, q.DepartmentId, q.Specimen, q.OrganismCode, q.FirstIsolateOnly, rows = rows.Count, unmapped = unmapped.Count });
        await _db.SaveChangesAsync();
        return new WhonetExport(columns, rows, unmapped, sb.ToString(), records.Count);
    }

    private static string Sex(string? g) => (g ?? "").ToUpperInvariant() switch { "M" or "MALE" or "Ч" => "m", "F" or "FEMALE" or "Ж" => "f", _ => "" };

    // ================================================================== профілі приладів і імпорт (FR-MIC-013)

    public async Task<List<object>> ProfilesAsync() =>
        (await _db.MicroInstrumentProfiles.AsNoTracking().Where(p => p.RecordState != RecordStates.Deleted).OrderBy(p => p.Name).ToListAsync()).Select(ProfileDto).ToList();

    public async Task<object> SaveProfileAsync(string? id, InstrumentProfileRequest req)
    {
        var p = id == null ? new LabMicroInstrumentProfile() : await _db.MicroInstrumentProfiles.FirstOrDefaultAsync(x => x.Id == id && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Профіль приладу", id);
        if (id == null || req.Code != null)
        {
            var code = (req.Code ?? "").Trim().ToUpperInvariant();
            if (code.Length == 0) throw ValidationException.Field("code", "Вкажіть код профілю");
            if (code == WhonetScope) throw ValidationException.Field("code", "Код WHONET зарезервовано");
            if (await _db.MicroInstrumentProfiles.AnyAsync(x => x.Code == code && x.Id != p.Id && x.RecordState != RecordStates.Deleted)) throw new ConflictException($"Профіль «{code}» уже є");
            p.Code = code;
        }
        if (id == null || req.Name != null) { if (string.IsNullOrWhiteSpace(req.Name)) throw ValidationException.Field("name", "Вкажіть назву профілю"); p.Name = req.Name.Trim(); }
        if (id == null || req.Vendor != null) p.Vendor = Pick(req.Vendor ?? "GENERIC", Vendors, "vendor", "Виробник/прилад");
        if (id == null || req.DataKind != null) p.DataKind = Pick(req.DataKind ?? (p.Vendor == "BACTALERT" ? "BLOOD_CULTURE" : p.Vendor is "VITEK_MS" or "MALDI_BIOTYPER" ? "ID" : "AST"), DataKinds, "dataKind", "Вид даних");
        if (id == null || req.Format != null) p.Format = Pick(req.Format ?? "CSV", new[] { "CSV", "ASTM" }, "format", "Формат");
        if (req.Delimiter != null) p.Delimiter = req.Delimiter.ToUpperInvariant() == "TAB" ? "\t" : req.Delimiter.Length == 0 ? ";" : req.Delimiter[..1];
        if (req.Columns != null) p.ColumnsJson = JsonSerializer.Serialize(req.Columns, JsonOpts);
        if (req.MinScore.HasValue) p.MinScore = req.MinScore;
        if (req.IsActive.HasValue) p.IsActive = req.IsActive.Value;
        if (p.Format == "CSV")
        {
            var cols = Columns(p);
            if (!cols.ContainsKey("barcode")) throw ValidationException.Field("columns", "Мапа колонок має містити поле barcode");
            if (p.DataKind != "BLOOD_CULTURE" && !cols.ContainsKey("organism")) throw ValidationException.Field("columns", "Для ідентифікації потрібна колонка organism");
            if (p.DataKind == "BLOOD_CULTURE" && !cols.ContainsKey("positive")) throw ValidationException.Field("columns", "Для гемокультур потрібна колонка positive");
        }
        if (id == null) _db.MicroInstrumentProfiles.Add(p);
        _audit.Log(id == null ? "CREATE" : "UPDATE", "lab_micro_instrument_profile", p.Id, null, ProfileDto(p));
        await _db.SaveChangesAsync();
        return ProfileDto(p);
    }

    private static object ProfileDto(LabMicroInstrumentProfile p) => new
    {
        p.Id, p.Code, p.Name, p.Vendor, p.DataKind, p.Format, delimiter = p.Delimiter == "\t" ? "TAB" : p.Delimiter, columns = Columns(p), p.MinScore, p.IsActive
    };

    private static Dictionary<string, string> Columns(LabMicroInstrumentProfile p) =>
        (JsonSerializer.Deserialize<Dictionary<string, string>>(string.IsNullOrWhiteSpace(p.ColumnsJson) ? "{}" : p.ColumnsJson, JsonOpts) ?? new())
        .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);

    private sealed record ImportRow(int Line, string Barcode, int IsolateNumber, string? Organism, double? Score, string? Antibiotic, double? Mic, string? MicText, string? Interpretation, bool? Positive, double? TtpHours);

    /// <summary>
    /// Імпорт файлу експорту приладу. Рядок зіставляється за штрихкодом пробірки з посівом замовлення; код організму/антибіотика приладу —
    /// через зіставлення (scope = код профілю), інакше як код ЛІС. Для AST МІК інтерпретується за breakpoints ЛІС, інтерпретація приладу — лише
    /// якщо breakpoints немає (з позначкою джерела). Гемокультура: позитивний флакон → ріст, попередній звіт із часом до позитивності, стан PRELIMINARY.
    /// </summary>
    public async Task<object> ImportAsync(InstrumentImportRequest req)
    {
        var profile = await _db.MicroInstrumentProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.Code == (req.ProfileCode ?? "").Trim().ToUpper() && p.IsActive && p.RecordState != RecordStates.Deleted)
                      ?? throw ValidationException.Field("profileCode", $"Профіль приладу «{req.ProfileCode}» не знайдено");
        if (string.IsNullOrWhiteSpace(req.Content)) throw ValidationException.Field("content", "Файл порожній");
        var rows = profile.Format == "ASTM" ? ParseAstm(profile, req.Content) : ParseCsv(profile, req.Content);
        var maps = await _db.MicroCodeMaps.AsNoTracking().Where(m => m.Scope == profile.Code && m.RecordState != RecordStates.Deleted).ToListAsync();
        string MapCode(string kind, string ext) => maps.FirstOrDefault(m => m.Kind == kind && string.Equals(m.ExternalCode, ext, StringComparison.OrdinalIgnoreCase))?.LisCode ?? ext;
        var unmatched = new List<object>();
        int isolatesCreated = 0, susceptibilities = 0, positives = 0, identified = 0;
        var touched = new HashSet<string>();
        foreach (var r in rows)
        {
            var culture = await CultureByBarcodeAsync(r.Barcode);
            if (culture == null) { unmatched.Add(new { line = r.Line, r.Barcode, reason = $"Посів для пробірки «{r.Barcode}» не знайдено" }); continue; }
            touched.Add(culture.Id);
            if (profile.DataKind == "BLOOD_CULTURE")
            {
                if (r.Positive != true) continue;
                var text = $"Позитивний флакон ({VendorLabel(profile.Vendor)})" + (r.TtpHours.HasValue ? $", час до позитивності {r.TtpHours.Value.ToString("0.#", CultureInfo.InvariantCulture)} год" : "") + ". Потрібна мікроскопія й пересів.";
                await _micro.UpdateAsync(culture.Id, new CultureRequest { GrowthDetected = true, PreliminaryReport = text });
                var c = await _db.Cultures.FirstAsync(x => x.Id == culture.Id);
                if (c.Status == LisStateMachine.CultureIncubating) { c.Status = LisStateMachine.CulturePreliminary; _audit.Log("BLOOD_CULTURE_POSITIVE", "lab_culture_order", c.Id, new { status = LisStateMachine.CultureIncubating }, new { c.Status }, text); await _db.SaveChangesAsync(); }
                positives++;
                continue;
            }
            if (string.IsNullOrWhiteSpace(r.Organism)) { unmatched.Add(new { line = r.Line, r.Barcode, reason = "Немає ідентифікації організму" }); continue; }
            if (profile.MinScore.HasValue && r.Score.HasValue && r.Score < profile.MinScore)
            { unmatched.Add(new { line = r.Line, r.Barcode, reason = $"Бал ідентифікації {r.Score:0.00} нижче порогу {profile.MinScore:0.00} — ізолят не створено" }); continue; }
            var orgCode = MapCode("ORGANISM", r.Organism.Trim());
            var organism = await _db.Organisms.AsNoTracking().FirstOrDefaultAsync(o => o.Code == orgCode);
            if (organism == null) { unmatched.Add(new { line = r.Line, r.Barcode, reason = $"Організм «{r.Organism}» не зіставлено з довідником ЛІС" }); continue; }
            var isolate = await _db.Isolates.AsNoTracking().FirstOrDefaultAsync(i => i.CultureOrderId == culture.Id && i.IsolateNumber == r.IsolateNumber);
            if (isolate == null)
            {
                try { await _micro.AddIsolateAsync(culture.Id, new IsolateRequest { OrganismId = organism.Id, ColonyMorphology = $"Ідентифікація: {VendorLabel(profile.Vendor)}" + (r.Score.HasValue ? $", бал {r.Score.Value.ToString("0.00", CultureInfo.InvariantCulture)}" : "") }); }
                catch (LisException ex) { unmatched.Add(new { line = r.Line, r.Barcode, reason = ex.Message }); continue; }
                isolate = await _db.Isolates.AsNoTracking().Where(i => i.CultureOrderId == culture.Id).OrderByDescending(i => i.IsolateNumber).FirstAsync();
                isolatesCreated++; identified++;
            }
            else if (isolate.OrganismId != organism.Id)
            { unmatched.Add(new { line = r.Line, r.Barcode, reason = $"Ізолят №{r.IsolateNumber} уже ідентифіковано іншим організмом — зміну виконує мікробіолог" }); continue; }
            if (profile.DataKind != "AST" || string.IsNullOrWhiteSpace(r.Antibiotic)) continue;
            var abCode = MapCode("ANTIBIOTIC", r.Antibiotic.Trim());
            var ab = await _db.Antibiotics.AsNoTracking().FirstOrDefaultAsync(a => a.Code == abCode);
            if (ab == null) { unmatched.Add(new { line = r.Line, r.Barcode, reason = $"Антибіотик «{r.Antibiotic}» не зіставлено" }); continue; }
            if (r.Mic == null && string.IsNullOrWhiteSpace(r.Interpretation)) { unmatched.Add(new { line = r.Line, r.Barcode, reason = $"{ab.Code}: немає МІК чи інтерпретації" }); continue; }
            var hasBp = await _db.EucastBreakpoints.AnyAsync(b => b.OrganismId == organism.Id && b.AntibioticId == ab.Id && b.RecordState != RecordStates.Deleted);
            var interp = (r.Interpretation ?? "").Trim().ToUpperInvariant();
            try
            {
                await _micro.AddSusceptibilityAsync(isolate.Id, new SusceptibilityRequest
                {
                    AntibioticId = ab.Id, Method = "INSTRUMENT", Mic = r.Mic,
                    OverrideInterpretation = !hasBp && interp is "S" or "I" or "R" ? interp : null,
                    OverrideReason = !hasBp && interp.Length > 0 ? $"Інтерпретація приладу {VendorLabel(profile.Vendor)} (немає breakpoints EUCAST у ЛІС)" : null
                });
                susceptibilities++;
            }
            catch (LisException ex) { unmatched.Add(new { line = r.Line, r.Barcode, reason = $"{ab.Code}: {ex.Message}" }); }
        }
        _audit.Log("MICRO_INSTRUMENT_IMPORT", "lab_micro_instrument_profile", profile.Id, null, new { rows = rows.Count, isolatesCreated, susceptibilities, positives, unmatched = unmatched.Count });
        await _db.SaveChangesAsync();
        return new { profile = profile.Code, rows = rows.Count, isolatesCreated, identified, susceptibilities, bloodCulturesPositive = positives, cultures = touched, unmatched };
    }

    private async Task<LabCultureOrder?> CultureByBarcodeAsync(string barcode)
    {
        var sample = await _db.Samples.AsNoTracking().Where(s => s.Barcode == barcode || s.ExternalBarcode == barcode).Select(s => new { s.Id, s.OrderId }).FirstOrDefaultAsync();
        if (sample == null) return null;
        return await _db.Cultures.AsNoTracking().Where(c => c.OrderId == sample.OrderId && c.RecordState != RecordStates.Deleted)
            .OrderBy(c => c.OrderTest!.SampleId == sample.Id ? 0 : 1).ThenByDescending(c => c.CreatedOn).FirstOrDefaultAsync();
    }

    private static List<ImportRow> ParseCsv(LabMicroInstrumentProfile p, string content)
    {
        var cols = Columns(p);
        var lines = content.Replace("\r\n", "\n").Split('\n').Where(l => l.Trim().Length > 0).ToList();
        if (lines.Count < 2) return new();
        var delim = string.IsNullOrEmpty(p.Delimiter) ? ';' : p.Delimiter[0];
        var header = SplitCsv(lines[0], delim);
        int Ix(string field) => cols.TryGetValue(field, out var name) ? header.FindIndex(h => string.Equals(h.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase)) : -1;
        var ix = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in new[] { "barcode", "isolate", "organism", "score", "antibiotic", "mic", "interpretation", "positive", "ttpHours" }) ix[f] = Ix(f);
        if (ix["barcode"] < 0) throw ValidationException.Field("content", $"У файлі немає колонки «{cols.GetValueOrDefault("barcode")}» (штрихкод)");
        var result = new List<ImportRow>();
        for (var n = 1; n < lines.Count; n++)
        {
            var v = SplitCsv(lines[n], delim);
            string? Get(string f) => ix[f] >= 0 && ix[f] < v.Count ? (v[ix[f]].Trim() is { Length: > 0 } s ? s : null) : null;
            var barcode = Get("barcode");
            if (barcode == null) continue;
            var micText = Get("mic");
            result.Add(new ImportRow(n + 1, barcode, int.TryParse(Get("isolate"), out var iso) && iso > 0 ? iso : 1, Get("organism"), Num(Get("score")), Get("antibiotic"),
                Num(micText), micText, Get("interpretation"), Bool(Get("positive")), Num(Get("ttpHours"))));
        }
        return result;
    }

    /// <summary>ASTM E1394: O-запис (поле 3 — ідентифікатор зразка), R-записи «^^^КОД» — КОД = organismTest (типово ORG) → організм; MIC_&lt;код&gt; → МІК, поле 7 — S/I/R.</summary>
    private static List<ImportRow> ParseAstm(LabMicroInstrumentProfile p, string content)
    {
        var cols = Columns(p);
        var orgTest = cols.GetValueOrDefault("organismTest") ?? "ORG";
        var micPrefix = cols.GetValueOrDefault("micPrefix") ?? "MIC_";
        var result = new List<ImportRow>();
        string? barcode = null; string? organism = null; var isolate = 1; var lineNo = 0;
        foreach (var raw in content.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            lineNo++;
            var line = raw.Trim();
            if (line.Length > 1 && char.IsDigit(line[0]) && line.Length > 2 && line[1] != '|') line = line[1..]; // номер кадру
            var f = line.Split('|');
            if (f.Length < 2) continue;
            switch (f[0])
            {
                case "O":
                    barcode = f.ElementAtOrDefault(2)?.Split('^')[0].Trim(); organism = null;
                    isolate = int.TryParse(f.ElementAtOrDefault(2)?.Split('^').ElementAtOrDefault(1), out var iso) && iso > 0 ? iso : 1;
                    break;
                case "R" when barcode != null:
                    var test = (f.ElementAtOrDefault(2) ?? "").Split('^').Where(x => x.Length > 0).LastOrDefault() ?? "";
                    var value = f.ElementAtOrDefault(3)?.Trim();
                    if (string.Equals(test, orgTest, StringComparison.OrdinalIgnoreCase))
                    {
                        organism = value;
                        result.Add(new ImportRow(lineNo, barcode, isolate, organism, null, null, null, null, null, null, null));
                    }
                    else if (test.StartsWith(micPrefix, StringComparison.OrdinalIgnoreCase))
                        result.Add(new ImportRow(lineNo, barcode, isolate, organism, null, test[micPrefix.Length..], Num(value), value, f.ElementAtOrDefault(6)?.Trim(), null, null));
                    break;
            }
        }
        return result;
    }

    private static List<string> SplitCsv(string line, char delim)
    {
        var res = new List<string>(); var sb = new StringBuilder(); var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (ch == '"') { if (quoted && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; } else quoted = !quoted; }
            else if (ch == delim && !quoted) { res.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(ch);
        }
        res.Add(sb.ToString());
        return res;
    }

    /// <summary>Число з приладу: «≤0.5», «&lt;=0.5», «&gt;32», «0,25» → 0.5 / 32 / 0.25.</summary>
    private static double? Num(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var t = s.Trim().TrimStart('<', '>', '=', '≤', '≥', ' ').Replace(',', '.');
        return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    private static bool? Bool(string? s) => s == null ? null : s.Trim().ToUpperInvariant() is "POS" or "POSITIVE" or "+" or "1" or "TRUE" or "YES" or "ПОЗ";

    private static string VendorLabel(string v) => v switch
    {
        "VITEK2" => "VITEK 2", "VITEK_MS" => "VITEK MS", "PHOENIX" => "BD Phoenix", "MALDI_BIOTYPER" => "MALDI Biotyper", "BACTALERT" => "BacT/ALERT", _ => "прилад"
    };

    private static string Pick(string value, string[] allowed, string field, string caption)
    {
        var v = value.Trim().ToUpperInvariant();
        if (!allowed.Contains(v)) throw ValidationException.Field(field, $"{caption}: {string.Join(", ", allowed)}");
        return v;
    }

    private static string? Norm(string? csv)
    {
        if (string.IsNullOrWhiteSpace(csv)) return null;
        var list = csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(c => c.ToUpperInvariant()).Distinct().ToList();
        return list.Count == 0 ? null : string.Join(",", list);
    }
}
