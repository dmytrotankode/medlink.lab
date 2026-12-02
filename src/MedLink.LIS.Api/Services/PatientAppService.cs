// Служба застосунку пацієнта (PIS, етап B): службовий ключ інтеграції kind=PATIENT_APP (lab_partner_access), прив'язка профілів застосунку до пацієнтів,
// читання кабінету /portal/{patientId}/... за ключем і короткоживуче підписане посилання на PDF. Усе — лише для явно прив'язаних пацієнтів.
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class IssuePatientAppKeyRequest
{
    public string? Name { get; set; }
    public int? Days { get; set; }
}

public sealed class RotatePatientAppKeyRequest
{
    /// <summary>Скільки годин старий ключ ще діє після випуску нового (0 — відкликати одразу; типово 24, максимум 168).</summary>
    public int? GraceHours { get; set; }
    public int? Days { get; set; }
}

public sealed class PatientAppLinkRequest
{
    public string? ExternalProfileId { get; set; }
    public string? PatientId { get; set; }
    public string? Inn { get; set; }
    public DateTime? BirthDate { get; set; }
    public bool? ConsentConfirmed { get; set; }
}

public sealed class ResolvePatientAppRequest
{
    public string? PatientId { get; set; }
    public string? Note { get; set; }
}

public sealed class RejectPatientAppRequest
{
    public string? Note { get; set; }
}

/// <summary>Результат без винятку: щоб відмову (404/409/429) можна було повернути разом із записаним аудитом і чергою ручного підтвердження (виняток відкотив би транзакцію).</summary>
public sealed record PatientAppOutcome(int Status, object? Body, string? Code = null, string? Title = null, string? Detail = null)
{
    public bool IsOk => Status < 400;
    public static PatientAppOutcome Ok(object body, int status = 200) => new(status, body);
    public static PatientAppOutcome Fail(int status, string code, string title, string detail, object? body = null) => new(status, body, code, title, detail);
}

public sealed class PatientAppService
{
    public const string Header = "X-MedLink-Patient-App-Key";
    public const string KeyPrefix = "mla_";
    public const int DefaultDays = 365, DefaultLinkAttemptsPerHour = 60, DefaultReportLinkTtlSeconds = 300;
    public const string ActionCall = "PATIENT_APP_CALL", ActionDenied = "PATIENT_APP_DENIED", ActionLinkAttempt = "PATIENT_APP_LINK_ATTEMPT";

    private readonly LisDbContext _db;
    private readonly ICurrentEmployee _current;
    private readonly IAuditService _audit;
    private readonly IConfiguration _config;

    public PatientAppService(LisDbContext db, ICurrentEmployee current, IAuditService audit, IConfiguration config)
    { _db = db; _current = current; _audit = audit; _config = config; }

    public static LisException KeyRequired() =>
        new(401, "Потрібен ключ застосунку", "Передайте службовий ключ інтеграції в заголовку X-MedLink-Patient-App-Key.") { Code = "PATIENT_APP_KEY_REQUIRED" };

    public static LisException KeyInvalid() =>
        new(403, "Ключ недійсний", "Ключ застосунку недійсний, відкликаний або його строк дії минув. Зверніться до лабораторії за новим ключем.") { Code = "PATIENT_APP_KEY_INVALID" };

    public static LisException NotLinked() =>
        new(403, "Пацієнта не прив'язано", "Цей ключ не має доступу до вказаного пацієнта: профіль застосунку не прив'язано або прив'язку відкликано.") { Code = "PATIENT_APP_NOT_LINKED" };

    public static LisException LinkInvalid() =>
        new(403, "Посилання недійсне", "Посилання на PDF недійсне, прострочене або відкликане. Отримайте нове посилання.") { Code = "PATIENT_APP_LINK_INVALID" };

    private static string NewKey() => KeyPrefix + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    // ------------------------------------------------------------------ ключі (персонал)

    public async Task<object> IssueKeyAsync(IssuePatientAppKeyRequest req)
    {
        var name = (req.Name ?? "").Trim();
        if (name.Length == 0) throw ValidationException.Field("name", "Вкажіть назву інтеграції (напр. «Шлюз PIS MedOne»)");
        if (name.Length > 256) throw ValidationException.Field("name", "Назва — до 256 символів");
        var days = req.Days ?? DefaultDays;
        if (days is < 1 or > 730) throw ValidationException.Field("days", "Строк дії ключа: від 1 до 730 діб");
        return await CreateKeyAsync(Guid.NewGuid().ToString(), name, days, "ISSUE_PATIENT_APP_KEY");
    }

    private async Task<object> CreateKeyAsync(string integrationId, string name, int days, string auditAction)
    {
        var key = NewKey();
        var a = new LabPartnerAccess
        {
            Kind = PartnerKinds.PatientApp, SubjectId = integrationId, SubjectName = name, IssuedTo = name,
            KeyHash = PartnerPortalService.Hash(key), KeyHint = key[^4..], ExpiresAt = DateTime.UtcNow.Date.AddDays(days + 1), IssuedById = _current.EmployeeId
        };
        _db.PartnerAccesses.Add(a);
        _audit.Log(auditAction, "lab_partner_access", a.Id, null, new { a.Kind, integrationId, a.SubjectName, a.ExpiresAt, a.KeyHint });
        await _db.SaveChangesAsync();
        // ключ показується один раз — у БД лише SHA-256
        return new { a.Id, integrationId, name = a.SubjectName, a.ExpiresAt, a.KeyHint, key };
    }

    public async Task<List<object>> KeysAsync()
    {
        var now = DateTime.UtcNow;
        var rows = await _db.PartnerAccesses.AsNoTracking().Where(a => a.Kind == PartnerKinds.PatientApp && a.RecordState != RecordStates.Deleted).OrderByDescending(a => a.CreatedOn).ToListAsync();
        var counts = (await _db.PatientAppLinks.AsNoTracking().Where(l => l.RevokedAt == null).GroupBy(l => l.IntegrationId).Select(g => new { g.Key, N = g.Count() }).ToListAsync()).ToDictionary(x => x.Key, x => x.N);
        return rows.Select(a => (object)new
        {
            a.Id, integrationId = a.SubjectId, name = a.SubjectName, a.KeyHint, a.CreatedOn, a.ExpiresAt, a.RevokedAt, a.LastUsedAt,
            state = a.RevokedAt != null ? "REVOKED" : a.ExpiresAt <= now ? "EXPIRED" : "ACTIVE", linkedProfiles = counts.GetValueOrDefault(a.SubjectId)
        }).ToList();
    }

    private async Task<LabPartnerAccess> LoadKeyAsync(string id) =>
        await _db.PartnerAccesses.FirstOrDefaultAsync(a => a.Id == id && a.Kind == PartnerKinds.PatientApp && a.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Ключ застосунку пацієнта", id);

    /// <summary>Ротація: випускається новий ключ тієї ж інтеграції (прив'язки зберігаються), старий діє ще GraceHours годин або відкликається одразу.</summary>
    public async Task<object> RotateKeyAsync(string id, RotatePatientAppKeyRequest? req)
    {
        var old = await LoadKeyAsync(id);
        var now = DateTime.UtcNow;
        if (old.RevokedAt != null || old.ExpiresAt <= now) throw new ConflictException("Ключ уже відкликано або прострочено — випустіть новий ключ інтеграції") { Code = "KEY_NOT_ACTIVE" };
        var grace = req?.GraceHours ?? 24;
        if (grace is < 0 or > 168) throw ValidationException.Field("graceHours", "Перехідний період: від 0 до 168 годин");
        var days = req?.Days ?? DefaultDays;
        if (days is < 1 or > 730) throw ValidationException.Field("days", "Строк дії ключа: від 1 до 730 діб");
        var issued = await CreateKeyAsync(old.SubjectId, old.SubjectName, days, "ROTATE_PATIENT_APP_KEY");
        if (grace == 0) { old.RevokedAt = now; old.RevokedById = _current.EmployeeId; }
        else if (old.ExpiresAt > now.AddHours(grace)) old.ExpiresAt = now.AddHours(grace);
        old.ModifiedOn = now;
        _audit.Log("ROTATE_PATIENT_APP_KEY_OLD", "lab_partner_access", old.Id, null, new { old.KeyHint, old.ExpiresAt, old.RevokedAt, graceHours = grace });
        await _db.SaveChangesAsync();
        return new { previousKeyId = old.Id, previousExpiresAt = old.ExpiresAt, previousRevokedAt = old.RevokedAt, current = issued };
    }

    public async Task<object> RevokeKeyAsync(string id)
    {
        var a = await LoadKeyAsync(id);
        if (a.RevokedAt == null)
        {
            a.RevokedAt = DateTime.UtcNow; a.RevokedById = _current.EmployeeId; a.ModifiedOn = DateTime.UtcNow;
            _audit.Log("REVOKE_PATIENT_APP_KEY", "lab_partner_access", a.Id, null, new { a.SubjectName, a.KeyHint });
            await _db.SaveChangesAsync();
        }
        return new { a.Id, a.RevokedAt };
    }

    // ------------------------------------------------------------------ автентифікація ключа

    public async Task<LabPartnerAccess> AuthenticateAsync(string key)
    {
        var hash = PartnerPortalService.Hash(key);
        var a = await _db.PartnerAccesses.FirstOrDefaultAsync(x => x.KeyHash == hash && x.RecordState != RecordStates.Deleted);
        var now = DateTime.UtcNow;
        if (a == null || a.Kind != PartnerKinds.PatientApp || a.RevokedAt != null || a.ExpiresAt <= now) throw KeyInvalid();
        if (a.LastUsedAt == null || (now - a.LastUsedAt.Value).TotalMinutes >= 1) a.LastUsedAt = now;
        return a;
    }

    /// <summary>Запис журналу виклику службового ключа: id ключа, метод, шлях (лише GUID-и), результат; без ПІБ, значень і query-рядка.</summary>
    public async Task AuditCallAsync(LabPartnerAccess key, string action, string method, string path, string? patientId = null, string? note = null)
    {
        _db.AuditLog.Add(new LabAuditLog
        {
            UserId = "patient-app:" + key.Id, Action = action, Entity = "lab_partner_access", EntityId = key.Id, At = DateTime.UtcNow, Ip = _current.Ip,
            AfterJson = JsonSerializer.Serialize(new { integrationId = key.SubjectId, method, path, patientId }), Comment = note
        });
        await _db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ доступ до прив'язаних пацієнтів

    /// <summary>Пацієнт (у т.ч. після злиття дублікатів) має активну прив'язку до інтеграції ключа; повертає основну картку.</summary>
    public async Task<string?> LinkedPatientAsync(LabPartnerAccess key, string patientId)
    {
        var resolved = await PatientMergeService.ResolveAsync(_db, patientId);
        // тимчасова картка масового надходження (до ідентифікації) у застосунку пацієнта недоступна
        if (await MassCasualtyService.IsTemporaryAsync(_db, resolved)) return null;
        var linked = await _db.PatientAppLinks.AsNoTracking().AnyAsync(l => l.IntegrationId == key.SubjectId && l.RevokedAt == null && (l.PatientId == resolved || l.PatientId == patientId));
        return linked ? resolved : null;
    }

    // ------------------------------------------------------------------ прив'язка профілів

    private static string NormalizeProfile(string? value)
    {
        var v = (value ?? "").Trim();
        if (v.Length == 0) throw ValidationException.Field("externalProfileId", "Вкажіть externalProfileId (ідентифікатор профілю в застосунку)");
        if (v.Length > 128) throw ValidationException.Field("externalProfileId", "externalProfileId — до 128 символів");
        return v;
    }

    private static string? MaskInn(string? inn) => string.IsNullOrEmpty(inn) ? null : new string('*', Math.Max(0, inn.Length - 4)) + inn[^Math.Min(4, inn.Length)..];

    private object LinkBody(LabPatientAppLink l, string patientId) => new { linkId = l.Id, externalProfileId = l.ExternalProfile, patientId, matchedBy = l.MatchedBy, linkedAt = l.ModifiedOn ?? l.CreatedOn, consentConfirmed = l.ConsentConfirmed };

    private async Task<bool> ThrottledAsync(LabPartnerAccess key)
    {
        var limit = Math.Clamp(_config.GetValue<int?>("Lab:PatientApp:LinkAttemptsPerHour") ?? DefaultLinkAttemptsPerHour, 1, 100000);
        var since = DateTime.UtcNow.AddHours(-1);
        return await _db.AuditLog.AsNoTracking().CountAsync(a => a.Action == ActionLinkAttempt && a.EntityId == key.Id && a.At >= since) >= limit;
    }

    private async Task<LabPatientAppLinkRequest> QueueAsync(LabPartnerAccess key, string profile, string reason, string? inn, DateTime? birth, IEnumerable<string> candidates, string? requested, bool consent)
    {
        var ids = candidates.Distinct().OrderBy(x => x).ToList();
        var row = await _db.PatientAppLinkRequests.FirstOrDefaultAsync(r => r.IntegrationId == key.SubjectId && r.ExternalProfile == profile && r.Reason == reason && r.Status == PatientAppRequestStatuses.Pending);
        if (row == null)
        {
            row = new LabPatientAppLinkRequest { IntegrationId = key.SubjectId, ExternalProfile = profile, Reason = reason };
            _db.PatientAppLinkRequests.Add(row);
        }
        row.InnMasked = MaskInn(inn); row.BirthDate = birth?.Date; row.CandidatePatientIds = JsonSerializer.Serialize(ids); row.RequestedPatientId = requested; row.ConsentConfirmed = consent; row.ModifiedOn = DateTime.UtcNow;
        return row;
    }

    /// <summary>
    /// Прив'язка профілю застосунку. Збіг — лише за ІПН + датою народження (однозначний) або за підтвердженням реєстратора з правом (черга); за ПІБ — ніколи.
    /// Якщо передано і ІПН+дату, і patientId — діє збіг за ІПН+датою, patientId ігнорується. Згода пацієнта (consentConfirmed=true) обов'язкова.
    /// </summary>
    public async Task<PatientAppOutcome> LinkAsync(LabPartnerAccess key, PatientAppLinkRequest req)
    {
        var profile = NormalizeProfile(req.ExternalProfileId);
        if (req.ConsentConfirmed != true) throw ValidationException.Field("consentConfirmed", "Потрібна підтверджена згода пацієнта на прив'язку профілю застосунку (consentConfirmed=true)");
        var inn = req.Inn?.Trim();
        var hasInn = !string.IsNullOrEmpty(inn) || req.BirthDate != null;
        if (hasInn && (string.IsNullOrEmpty(inn) || req.BirthDate == null)) throw ValidationException.Field("inn", "Для збігу потрібні і ІПН, і дата народження");
        if (!hasInn && string.IsNullOrWhiteSpace(req.PatientId)) throw ValidationException.Field("patientId", "Вкажіть patientId або пару inn + birthDate");
        if (inn is { Length: > 10 }) throw ValidationException.Field("inn", "ІПН — до 10 символів");

        if (await ThrottledAsync(key))
        {
            await AuditCallAsync(key, ActionDenied, "POST", "integration/patient-app/link", note: "Перевищено ліміт спроб прив'язки за годину");
            return PatientAppOutcome.Fail(429, "PATIENT_APP_LINK_THROTTLED", "Забагато спроб", "Перевищено ліміт спроб прив'язки за годину. Повторіть пізніше.");
        }
        await AuditCallAsync(key, ActionLinkAttempt, "POST", "integration/patient-app/link", note: hasInn ? "ІПН + дата народження" : "явний patientId");

        var existing = await _db.PatientAppLinks.FirstOrDefaultAsync(l => l.IntegrationId == key.SubjectId && l.ExternalProfile == profile);
        string patientId;
        string matchedBy;
        if (hasInn)
        {
            var d0 = req.BirthDate!.Value.Date; var d1 = d0.AddDays(1);
            var cards = await _db.Patients.AsNoTracking().Where(p => p.Ipn == inn && p.Birthday != null && p.Birthday >= d0 && p.Birthday < d1 && p.RecordState != RecordStates.Deleted).Select(p => p.Id).ToListAsync();
            var resolved = new List<string>();
            foreach (var c in cards) resolved.Add(await PatientMergeService.ResolveAsync(_db, c));
            resolved = resolved.Distinct().ToList();
            if (resolved.Count == 0)
                return PatientAppOutcome.Fail(404, "PATIENT_NOT_FOUND", "Не знайдено", "Пацієнта з таким ІПН і датою народження не знайдено. Автоматичний збіг за ПІБ не виконується — зверніться до реєстратора лабораторії.");
            if (resolved.Count > 1)
            {
                var q = await QueueAsync(key, profile, PatientAppRequestReasons.Ambiguous, inn, req.BirthDate, resolved, null, true);
                await _db.SaveChangesAsync();
                return PatientAppOutcome.Fail(409, "PATIENT_LINK_AMBIGUOUS", "Неоднозначний збіг", "За ІПН і датою народження знайдено кілька карток. Запит передано реєстратору на ручне підтвердження.", new { requestId = q.Id });
            }
            patientId = resolved[0]; matchedBy = PatientAppMatch.InnBirthdate;
        }
        else
        {
            patientId = await PatientMergeService.ResolveAsync(_db, req.PatientId!.Trim());
            if (!await _db.Patients.AsNoTracking().AnyAsync(p => p.Id == patientId && p.RecordState != RecordStates.Deleted))
                return PatientAppOutcome.Fail(404, "PATIENT_NOT_FOUND", "Не знайдено", "Пацієнта не знайдено.");
            if (existing is { RevokedAt: null } && existing.PatientId == patientId) return PatientAppOutcome.Ok(LinkBody(existing, patientId));
            var q = await QueueAsync(key, profile, PatientAppRequestReasons.ExplicitPatient, null, null, new[] { patientId }, patientId, true);
            await _db.SaveChangesAsync();
            return PatientAppOutcome.Fail(409, "PATIENT_LINK_CONFIRMATION_REQUIRED", "Потрібне підтвердження реєстратора",
                "Явна прив'язка за patientId можлива лише після підтвердження реєстратором. Запит поставлено в чергу.", new { requestId = q.Id });
            // matchedBy = REGISTRAR — виставляє лише ResolveRequestAsync
        }

        if (existing is { RevokedAt: null })
        {
            if (existing.PatientId == patientId) return PatientAppOutcome.Ok(LinkBody(existing, patientId));
            return PatientAppOutcome.Fail(409, "PATIENT_LINK_EXISTS", "Профіль уже прив'язано", "Цей профіль застосунку вже прив'язано до іншого пацієнта. Відкличте прив'язку (DELETE) і повторіть.");
        }
        var now = DateTime.UtcNow;
        var created = existing == null;
        var link = existing ?? new LabPatientAppLink { IntegrationId = key.SubjectId, ExternalProfile = profile };
        link.PatientId = patientId; link.MatchedBy = matchedBy; link.ConsentConfirmed = true; link.ConsentAt = now; link.RevokedAt = null; link.RevokedById = null; link.ModifiedOn = now;
        if (created) _db.PatientAppLinks.Add(link);
        _audit.Log("PATIENT_APP_LINK", "lab_patient_app_link", link.Id, null, new { integrationId = key.SubjectId, keyId = key.Id, patientId, matchedBy, consent = true });
        await _db.SaveChangesAsync();
        return PatientAppOutcome.Ok(LinkBody(link, patientId), created ? 201 : 200);
    }

    public async Task<PatientAppOutcome> ResolveAsync(LabPartnerAccess key, string? externalProfileId)
    {
        var profile = NormalizeProfile(externalProfileId);
        var link = await _db.PatientAppLinks.AsNoTracking().FirstOrDefaultAsync(l => l.IntegrationId == key.SubjectId && l.ExternalProfile == profile && l.RevokedAt == null);
        if (link == null) return PatientAppOutcome.Fail(404, "PATIENT_LINK_NOT_FOUND", "Не знайдено", "Активної прив'язки для цього профілю немає.");
        var patientId = await PatientMergeService.ResolveAsync(_db, link.PatientId);   // після злиття дублікатів — основна картка
        return PatientAppOutcome.Ok(LinkBody(link, patientId));
    }

    public async Task<PatientAppOutcome> RevokeLinkAsync(LabPartnerAccess key, string? externalProfileId)
    {
        var profile = NormalizeProfile(externalProfileId);
        var link = await _db.PatientAppLinks.FirstOrDefaultAsync(l => l.IntegrationId == key.SubjectId && l.ExternalProfile == profile && l.RevokedAt == null);
        if (link == null) return PatientAppOutcome.Fail(404, "PATIENT_LINK_NOT_FOUND", "Не знайдено", "Активної прив'язки для цього профілю немає.");
        link.RevokedAt = DateTime.UtcNow; link.ModifiedOn = link.RevokedAt;
        _audit.Log("PATIENT_APP_UNLINK", "lab_patient_app_link", link.Id, null, new { integrationId = key.SubjectId, keyId = key.Id, link.PatientId }, "Відкликано застосунком");
        await _db.SaveChangesAsync();
        return PatientAppOutcome.Ok(new { linkId = link.Id, externalProfileId = link.ExternalProfile, revokedAt = link.RevokedAt });
    }

    // ------------------------------------------------------------------ черга ручного підтвердження (реєстратор)

    public async Task<List<object>> RequestsAsync(string? status)
    {
        var q = _db.PatientAppLinkRequests.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status)) { var s = status.Trim().ToUpperInvariant(); q = q.Where(r => r.Status == s); }
        var rows = await q.OrderByDescending(r => r.CreatedOn).Take(500).ToListAsync();
        return rows.Select(r => (object)new
        {
            r.Id, integrationId = r.IntegrationId, externalProfileId = r.ExternalProfile, r.Reason, r.InnMasked, birthDate = r.BirthDate, candidatePatientIds = JsonSerializer.Deserialize<List<string>>(r.CandidatePatientIds) ?? new(),
            requestedPatientId = r.RequestedPatientId, r.ConsentConfirmed, r.Status, resolvedPatientId = r.ResolvedPatientId, r.ResolvedAt, r.ResolutionNote, requestedAt = r.CreatedOn
        }).ToList();
    }

    private async Task<LabPatientAppLinkRequest> LoadRequestAsync(string id) =>
        await _db.PatientAppLinkRequests.FirstOrDefaultAsync(r => r.Id == id) ?? throw NotFoundException.For("Запит на прив'язку", id);

    /// <summary>Реєстратор підтверджує прив'язку (matchedBy=REGISTRAR): обирає картку з кандидатів або будь-яку наявну; прив'язка створюється одразу.</summary>
    public async Task<object> ResolveRequestAsync(string id, ResolvePatientAppRequest req)
    {
        var r = await LoadRequestAsync(id);
        if (r.Status != PatientAppRequestStatuses.Pending) throw new ConflictException("Запит уже опрацьовано") { Code = "REQUEST_CLOSED" };
        if (string.IsNullOrWhiteSpace(req.PatientId)) throw ValidationException.Field("patientId", "Оберіть картку пацієнта для прив'язки");
        var patientId = await PatientMergeService.ResolveAsync(_db, req.PatientId.Trim());
        if (!await _db.Patients.AsNoTracking().AnyAsync(p => p.Id == patientId && p.RecordState != RecordStates.Deleted)) throw NotFoundException.For("Пацієнт", req.PatientId);
        var now = DateTime.UtcNow;
        var link = await _db.PatientAppLinks.FirstOrDefaultAsync(l => l.IntegrationId == r.IntegrationId && l.ExternalProfile == r.ExternalProfile);
        if (link is { RevokedAt: null } && link.PatientId != patientId)
            throw new ConflictException("Профіль уже прив'язано до іншого пацієнта — відкличте прив'язку й повторіть") { Code = "PATIENT_LINK_EXISTS" };
        var created = link == null;
        link ??= new LabPatientAppLink { IntegrationId = r.IntegrationId, ExternalProfile = r.ExternalProfile };
        link.PatientId = patientId; link.MatchedBy = PatientAppMatch.Registrar; link.ConsentConfirmed = r.ConsentConfirmed; link.ConsentAt = now; link.RevokedAt = null; link.RevokedById = null; link.ModifiedOn = now;
        if (created) _db.PatientAppLinks.Add(link);
        r.Status = PatientAppRequestStatuses.Approved; r.ResolvedPatientId = patientId; r.ResolvedById = _current.EmployeeId; r.ResolvedAt = now; r.ResolutionNote = Trim(req.Note); r.ModifiedOn = now;
        _audit.Log("PATIENT_APP_LINK_CONFIRM", "lab_patient_app_link", link.Id, null, new { integrationId = r.IntegrationId, requestId = r.Id, patientId, matchedBy = PatientAppMatch.Registrar }, r.ResolutionNote);
        await _db.SaveChangesAsync();
        return new { requestId = r.Id, linkId = link.Id, patientId, r.Status };
    }

    public async Task<object> RejectRequestAsync(string id, RejectPatientAppRequest? req)
    {
        var r = await LoadRequestAsync(id);
        if (r.Status != PatientAppRequestStatuses.Pending) throw new ConflictException("Запит уже опрацьовано") { Code = "REQUEST_CLOSED" };
        r.Status = PatientAppRequestStatuses.Rejected; r.ResolvedById = _current.EmployeeId; r.ResolvedAt = DateTime.UtcNow; r.ResolutionNote = Trim(req?.Note); r.ModifiedOn = r.ResolvedAt;
        _audit.Log("PATIENT_APP_LINK_REJECT", "lab_patient_app_link_request", r.Id, null, new { integrationId = r.IntegrationId }, r.ResolutionNote);
        await _db.SaveChangesAsync();
        return new { requestId = r.Id, r.Status };
    }

    private static string? Trim(string? v) => string.IsNullOrWhiteSpace(v) ? null : (v.Trim().Length > 256 ? v.Trim()[..256] : v.Trim());

    public async Task<List<object>> LinksAsync(bool includeRevoked)
    {
        var q = _db.PatientAppLinks.AsNoTracking().AsQueryable();
        if (!includeRevoked) q = q.Where(l => l.RevokedAt == null);
        return (await q.OrderByDescending(l => l.CreatedOn).Take(1000).ToListAsync()).Select(l => (object)new
        {
            l.Id, integrationId = l.IntegrationId, externalProfileId = l.ExternalProfile, l.PatientId, l.MatchedBy, l.ConsentConfirmed, l.ConsentAt, linkedAt = l.CreatedOn, l.RevokedAt
        }).ToList();
    }

    public async Task<object> RevokeLinkByStaffAsync(string id)
    {
        var l = await _db.PatientAppLinks.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Прив'язка профілю", id);
        if (l.RevokedAt == null)
        {
            l.RevokedAt = DateTime.UtcNow; l.RevokedById = _current.EmployeeId; l.ModifiedOn = l.RevokedAt;
            _audit.Log("PATIENT_APP_UNLINK", "lab_patient_app_link", l.Id, null, new { l.IntegrationId, l.PatientId }, "Відкликано співробітником");
            await _db.SaveChangesAsync();
        }
        return new { l.Id, l.RevokedAt };
    }

    // ------------------------------------------------------------------ підписане посилання на PDF

    /// <summary>Lab:PatientApp:PublicApiBaseUrl — зовнішня адреса API для абсолютного посилання (за зворотним проксі); порожньо — з поточного запиту.</summary>
    public string? PublicApiBase() => _config["Lab:PatientApp:PublicApiBaseUrl"] is { Length: > 0 } u ? u.TrimEnd('/') : null;

    private int LinkTtlSeconds() => Math.Clamp(_config.GetValue<int?>("Lab:PatientApp:ReportLinkTtlSeconds") ?? DefaultReportLinkTtlSeconds, 30, 3600);

    private string Secret(LabPartnerAccess key) => (_config["Lab:VerifySecret"] is { Length: > 0 } s ? s : "medlink-lis") + "|" + key.KeyHash;

    /// <summary>HMAC-SHA256 над інтеграцією, ключем, пацієнтом, замовленням, версією й терміном; секрет містить хеш ключа — ротація/відкликання ключа знецінює посилання.</summary>
    public string Sign(LabPartnerAccess key, string patientId, string orderId, int version, long exp)
    {
        using var h = new HMACSHA256(Encoding.UTF8.GetBytes(Secret(key)));
        var mac = h.ComputeHash(Encoding.UTF8.GetBytes(string.Join('|', "pa-report", key.SubjectId, key.Id, patientId.ToLowerInvariant(), orderId.ToLowerInvariant(), version.ToString(CultureInfo.InvariantCulture), exp.ToString(CultureInfo.InvariantCulture))));
        return Convert.ToBase64String(mac).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public async Task<PatientAppOutcome> ReportLinkAsync(LabPartnerAccess key, string orderId, int? version, string apiRoot)
    {
        var order = await _db.Orders.AsNoTracking().Include(o => o.Tests).FirstOrDefaultAsync(o => o.Id == orderId && !o.IsAnonymous);
        if (order == null) return PatientAppOutcome.Fail(404, "ORDER_NOT_FOUND", "Не знайдено", "Замовлення не знайдено.");
        var patientId = await LinkedPatientAsync(key, order.PatientId);
        if (patientId == null) throw NotLinked();
        if (version != null && !await _db.ReportArchive.AsNoTracking().AnyAsync(a => a.OrderId == orderId && a.VersionNo == version.Value))
            return PatientAppOutcome.Fail(404, "REPORT_VERSION_NOT_FOUND", "Не знайдено", "Такої версії бланка немає.");
        if (version == null && !order.Tests.Any(t => t.ReleasedAt != null))
            return PatientAppOutcome.Fail(409, "RESULTS_NOT_RELEASED", "Конфлікт стану", "Результати ще не відкрито пацієнту.");
        var expires = DateTime.UtcNow.AddSeconds(LinkTtlSeconds());
        var exp = new DateTimeOffset(expires, TimeSpan.Zero).ToUnixTimeSeconds();
        var sig = Sign(key, patientId, orderId, version ?? 0, exp);
        var url = $"{apiRoot.TrimEnd('/')}/integration/patient-app/orders/{orderId}/report.pdf?p={patientId}&k={key.Id}&v={version ?? 0}&exp={exp}&sig={sig}";
        return PatientAppOutcome.Ok(new { url, expiresAt = DateTime.SpecifyKind(expires, DateTimeKind.Utc), version });
    }

    /// <summary>Перевірка підписаного посилання; викликається у контексті організації пацієнта. Повертає ключ і основну картку або кидає LinkInvalid.</summary>
    public async Task<(LabPartnerAccess Key, string PatientId)> ValidateReportLinkAsync(string orderId, string patientId, string keyId, int version, long exp, string sig)
    {
        if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() > exp) throw LinkInvalid();
        var key = await _db.PartnerAccesses.AsNoTracking().FirstOrDefaultAsync(a => a.Id == keyId && a.Kind == PartnerKinds.PatientApp && a.RecordState != RecordStates.Deleted);
        if (key == null || key.RevokedAt != null || key.ExpiresAt <= DateTime.UtcNow) throw LinkInvalid();
        var expected = Encoding.ASCII.GetBytes(Sign(key, patientId, orderId, version, exp));
        var actual = Encoding.ASCII.GetBytes(sig ?? "");
        if (expected.Length != actual.Length || !CryptographicOperations.FixedTimeEquals(expected, actual)) throw LinkInvalid();
        var resolved = await LinkedPatientAsync(key, patientId) ?? throw LinkInvalid();
        return (key, resolved);
    }
}
