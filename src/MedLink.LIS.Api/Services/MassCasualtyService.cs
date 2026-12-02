// =============================================================================
// Масове надходження постраждалих: швидка реєстрація до 50 тимчасових карток «Невідомий ДДММ-NN» зі статтю й орієнтовним віком,
// CITO-замовлення панелі «Травма» на кожну, пачка етикеток, черга з таймерами і ідентифікація тимчасової картки (злиття через PatientMergeService).
// Тимчасова картка — звичайний пацієнт ord_patient з ідентифікатором ord_patient_identifier системи TemporarySystem; після злиття
// вона стає видаленою (record_state), а історія переходить на справжню картку.
// =============================================================================
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class MassCasualtyVictim
{
    /// <summary>M | F | U.</summary>
    public string? Gender { get; set; }
    /// <summary>Орієнтовний вік, років.</summary>
    public int? ApproxAge { get; set; }
}

public sealed class MassCasualtyRequest
{
    /// <summary>Кількість постраждалих (1–50), якщо список victims не задано.</summary>
    public int Count { get; set; }
    /// <summary>Стать і вік кожного постраждалого; має пріоритет над count.</summary>
    public List<MassCasualtyVictim> Victims { get; set; } = new();
    /// <summary>Типова стать для count (M | F | U).</summary>
    public string? Gender { get; set; }
    public int? ApproxAge { get; set; }
    /// <summary>Відділення-замовник (tn_division id або код); порожньо — приймальне.</summary>
    public string? DepartmentId { get; set; }
    /// <summary>Код панелі (профіль); порожньо — «Травма».</summary>
    public string? PanelCode { get; set; }
}

public sealed class MassCasualtyIdentifyRequest
{
    /// <summary>Наявна картка пацієнта.</summary>
    public string? TargetPatientId { get; set; }
    /// <summary>Нова картка, якщо пацієнта в базі немає.</summary>
    public NewPatientRequest? NewPatient { get; set; }
}

public sealed class MassCasualtyPanelRequest
{
    public List<string> TestCodes { get; set; } = new();
}

public sealed class MassCasualtyService
{
    /// <summary>Внутрішнє направлення приймального відділення без вибору лікаря (масове надходження, події пульта показу).</summary>
    public const string EmergencyReferrer = "Черговий лікар приймального відділення";

    public const string TemporarySystem = "urn:medlink:lab:temporary-patient";
    public const string TraumaPanelCode = "PROF_TRAUMA";
    public const int MaxBatch = 50;
    public const string EmergencyDivisionCode = "EMD";

    /// <summary>Стандартний склад панелі «Травма»: група крові й резус, ЗАК, коагулограма, газ крові з лактатом, електроліти, біохімія.</summary>
    public static readonly string[] DefaultPanel =
    {
        "BLOOD_ABO", "RH_FACTOR",
        "WBC", "RBC", "HGB", "HCT", "PLT",
        "PT", "INR", "APTT", "FIBRINOGEN",
        "PH", "PCO2", "PO2", "HCO3", "BE", "LACTATE",
        "K", "NA", "CL", "ICA",
        "GLU", "CREAT", "UREA"
    };

    private static readonly string[] Closed = { OrderStatuses.Released, OrderStatuses.Cancelled };

    private readonly LisDbContext _db;
    private readonly OrderService _orders;
    private readonly SampleService _samples;
    private readonly LabelPdfService _labels;
    private readonly PatientMergeService _merge;
    private readonly IAuditService _audit;

    public MassCasualtyService(LisDbContext db, OrderService orders, SampleService samples, LabelPdfService labels, PatientMergeService merge, IAuditService audit)
    {
        _db = db; _orders = orders; _samples = samples; _labels = labels; _merge = merge; _audit = audit;
    }

    // ------------------------------------------------------------------ панель «Травма»

    /// <summary>Панель «Травма» тенанта; якщо її ще немає — створюється зі стандартного складу (лише показники, наявні в довіднику).</summary>
    public async Task<LabTestProfile> EnsurePanelAsync()
    {
        var profile = await _db.Profiles.Include(p => p.Items).FirstOrDefaultAsync(p => p.Code == TraumaPanelCode);
        if (profile != null) return profile;
        var tests = await _db.Tests.AsNoTracking().Where(t => DefaultPanel.Contains(t.Code) && t.IsActive).Select(t => new { t.Id, t.Code }).ToListAsync();
        profile = new LabTestProfile
        {
            Code = TraumaPanelCode, Name = "Травма (масове надходження)", Category = "Невідкладні панелі", TurnaroundHours = 1, FastingRequired = false, IsActive = true
        };
        var order = 0;
        foreach (var code in DefaultPanel)
        {
            var t = tests.FirstOrDefault(x => x.Code == code);
            if (t != null) profile.Items.Add(new LabTestProfileItem { ProfileId = profile.Id, TestId = t.Id, DisplayOrder = ++order, IsRequired = true, IsDefaultSelected = true });
        }
        _db.Profiles.Add(profile);
        await _db.SaveChangesAsync();
        return profile;
    }

    public async Task<object> PanelAsync()
    {
        var profile = await EnsurePanelAsync();
        var ids = profile.Items.OrderBy(i => i.DisplayOrder).Select(i => i.TestId).ToList();
        var tests = await _db.Tests.AsNoTracking().Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id);
        var available = await _db.Tests.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.Name).Select(t => new { t.Code, t.Name }).ToListAsync();
        return new
        {
            profile.Id, profile.Code, profile.Name,
            tests = ids.Where(tests.ContainsKey).Select(id => new { tests[id].Code, tests[id].Name }).ToList(),
            available
        };
    }

    public async Task<object> SavePanelAsync(MassCasualtyPanelRequest req)
    {
        var codes = req.TestCodes.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (codes.Count == 0) throw ValidationException.Field("testCodes", "Оберіть хоча б один показник панелі");
        var tests = await _db.Tests.AsNoTracking().Where(t => codes.Contains(t.Code)).ToDictionaryAsync(t => t.Code, StringComparer.OrdinalIgnoreCase);
        var unknown = codes.Where(c => !tests.ContainsKey(c)).ToList();
        if (unknown.Count > 0) throw ValidationException.Field("testCodes", "Невідомі показники: " + string.Join(", ", unknown));
        var profile = await EnsurePanelAsync();
        var before = profile.Items.Count;
        _db.ProfileItems.RemoveRange(profile.Items);
        var order = 0;
        foreach (var code in codes)
            _db.ProfileItems.Add(new LabTestProfileItem { ProfileId = profile.Id, TestId = tests[code].Id, DisplayOrder = ++order, IsRequired = true, IsDefaultSelected = true });
        _audit.Log("UPDATE", "lab_test_profile", profile.Id, new { items = before }, new { items = codes }, "Склад панелі «Травма»");
        await _db.SaveChangesAsync();
        return await PanelAsync();
    }

    // ------------------------------------------------------------------ реєстрація

    public async Task<object> RegisterAsync(MassCasualtyRequest req)
    {
        var victims = req.Victims.Count > 0
            ? req.Victims
            : Enumerable.Range(0, req.Count).Select(_ => new MassCasualtyVictim { Gender = req.Gender, ApproxAge = req.ApproxAge }).ToList();
        if (victims.Count < 1 || victims.Count > MaxBatch) throw ValidationException.Field("count", $"Кількість постраждалих: від 1 до {MaxBatch}");
        if (victims.Any(v => v.ApproxAge is < 0 or > 120)) throw ValidationException.Field("approxAge", "Орієнтовний вік: від 0 до 120 років");

        var panelCode = string.IsNullOrWhiteSpace(req.PanelCode) ? TraumaPanelCode : req.PanelCode.Trim();
        if (panelCode == TraumaPanelCode) await EnsurePanelAsync();
        else if (!await _db.Profiles.AnyAsync(p => p.Code == panelCode || p.Id == panelCode)) throw ValidationException.Field("panelCode", "Панель не знайдено");
        var departmentId = await DepartmentAsync(req.DepartmentId);

        var now = DateTime.UtcNow;
        var prefix = now.ToLab(LabClock.Zone(null)).ToString("ddMM") + "-";
        var taken = await _db.PatientIdentifiers.AsNoTracking().Where(i => i.System == TemporarySystem && i.Value.StartsWith(prefix)).Select(i => i.Value).ToListAsync();
        var seq = taken.Select(v => int.TryParse(v[prefix.Length..], out var n) ? n : 0).DefaultIfEmpty(0).Max();

        var created = new List<object>();
        var orderIds = new List<string>();
        await using var tx = _db.Database.CurrentTransaction == null ? await _db.Database.BeginTransactionAsync() : null;
        foreach (var v in victims)
        {
            var number = prefix + (++seq).ToString("00");
            var gender = (v.Gender ?? "U").Trim().ToUpperInvariant() switch { "M" => "M", "F" => "F", _ => "U" };
            var patient = MedLinkPeople.NewPatient(new NewPatientRequest
            {
                LastName = gender == "F" ? "Невідома" : "Невідомий", FirstName = number, Gender = gender,
                BirthDate = v.ApproxAge.HasValue ? new DateTime(now.Year - v.ApproxAge.Value, 1, 1, 0, 0, 0, DateTimeKind.Utc) : null
            }, _db.CurrentTenantId);
            patient.Identifiers.Add(new OrdPatientIdentifier { TenantId = _db.CurrentTenantId, PatientId = patient.Id, System = TemporarySystem, Value = number });
            _db.Patients.Add(patient);
            await _db.SaveChangesAsync();

            var order = await _orders.CreateAsync(new CreateOrderRequest
            {
                PatientId = patient.Id, DepartmentId = departmentId, IsUrgentCito = true, ReferralType = ReferralTypes.Internal, ReferrerDoctorName = EmergencyReferrer,
                ClinicalNotes = "Масове надходження, тимчасова картка " + number, ProfileIds = { panelCode }
            });
            orderIds.Add(order.Id);
            created.Add(new
            {
                patientId = patient.Id, temporaryNumber = number, caption = patient.Caption, gender, approxAge = v.ApproxAge,
                orderId = order.Id, order.OrderNumber, barcodes = order.Samples.Select(s => s.Barcode).ToList()
            });
        }
        _audit.Log("MASS_CASUALTY", "ord_patient", orderIds.FirstOrDefault() ?? "", null, new { count = victims.Count, panel = panelCode, departmentId }, "Масове надходження");
        await _db.SaveChangesAsync();
        if (tx != null) await tx.CommitAsync();
        return new { count = created.Count, items = created, labelsUrl = "/api/v1/lab/mass-casualty/labels.pdf?orderIds=" + string.Join(",", orderIds) };
    }

    private async Task<string?> DepartmentAsync(string? requested)
    {
        if (!string.IsNullOrWhiteSpace(requested))
            return await _db.Divisions.Where(d => d.Id == requested || d.Code == requested).Select(d => d.Id).FirstOrDefaultAsync()
                   ?? throw ValidationException.Field("departmentId", "Відділення не знайдено");
        return await _db.Divisions.Where(d => d.Code == EmergencyDivisionCode && d.IsActive).Select(d => d.Id).FirstOrDefaultAsync();
    }

    /// <summary>Етикетки всіх пробірок переданих замовлень одним PDF.</summary>
    public async Task<byte[]> LabelsPdfAsync(IEnumerable<string> orderIds, string? size)
    {
        var ids = orderIds.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().ToList();
        if (ids.Count == 0) throw ValidationException.Field("orderIds", "Не передано замовлення");
        if (ids.Count > MaxBatch * 2) throw ValidationException.Field("orderIds", "Забагато замовлень в одній пачці");
        var labels = new List<LabelDto>();
        foreach (var id in ids) labels.AddRange(await _samples.LabelsForOrderAsync(id));
        return _labels.GenerateLabelsPdf(labels, LabelPdfService.NormalizeSize(size));
    }

    // ------------------------------------------------------------------ черга

    public static Task<List<string>> TemporaryPatientIdsAsync(LisDbContext db) =>
        db.PatientIdentifiers.AsNoTracking().Where(i => i.System == TemporarySystem).Select(i => i.PatientId).ToListAsync();

    public static async Task<bool> IsTemporaryAsync(LisDbContext db, string patientId) =>
        await db.PatientIdentifiers.AsNoTracking().AnyAsync(i => i.PatientId == patientId && i.System == TemporarySystem);

    public async Task<object> QueueAsync(bool includeClosed = false)
    {
        var now = DateTime.UtcNow;
        var temp = await _db.PatientIdentifiers.AsNoTracking().Where(i => i.System == TemporarySystem).Select(i => new { i.PatientId, i.Value }).ToListAsync();
        var tempIds = temp.Select(t => t.PatientId).ToList();
        var activePatients = await _db.Patients.AsNoTracking().Where(p => tempIds.Contains(p.Id) && p.RecordState != RecordStates.Deleted)
            .Select(p => new { p.Id, p.Caption, p.Sex, p.Birthday }).ToDictionaryAsync(p => p.Id);
        var q = _db.Orders.AsNoTracking().Include(o => o.Samples).Include(o => o.Tests).ThenInclude(t => t.Result)
            .Where(o => activePatients.Keys.Contains(o.PatientId) && o.RecordState != RecordStates.Deleted);
        if (!includeClosed) q = q.Where(o => !Closed.Contains(o.Status));
        var orders = await q.OrderBy(o => o.OrderDatetime).ToListAsync();
        var numbers = temp.GroupBy(t => t.PatientId).ToDictionary(g => g.Key, g => g.First().Value);
        var departments = await _db.Divisions.AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.Name);

        var items = orders.Select(o =>
        {
            var p = activePatients[o.PatientId];
            var live = o.Tests.Where(t => t.Status != OrderTestStatuses.Rejected).ToList();
            var collectedAt = o.Samples.Where(s => s.CollectedAt != null).Select(s => s.CollectedAt).Min();
            var receivedAt = o.Samples.Where(s => s.ReceivedAt != null).Select(s => s.ReceivedAt).Min();
            var stage = o.Status is OrderStatuses.Completed or OrderStatuses.Released ? "DONE"
                : live.Any(t => t.Result != null) ? "RESULTS"
                : receivedAt != null ? "RECEIVED"
                : collectedAt != null ? "COLLECTED" : "WAITING";
            return new
            {
                patientId = p.Id, temporaryNumber = numbers.GetValueOrDefault(p.Id), caption = p.Caption,
                gender = p.Sex switch { "male" => "M", "female" => "F", _ => "U" }, approxAge = p.Birthday.HasValue ? now.Year - p.Birthday.Value.Year : (int?)null,
                orderId = o.Id, o.OrderNumber, o.Status, stage, registeredAt = o.OrderDatetime, collectedAt, receivedAt,
                elapsedMinutes = (int)Math.Max(0, (now - o.OrderDatetime).TotalMinutes),
                department = o.DepartmentId == null ? null : departments.GetValueOrDefault(o.DepartmentId),
                tests = live.Count, resulted = live.Count(t => t.Result != null), verified = live.Count(t => OrderTestStatuses.VerifiedAny.Contains(t.Status)),
                critical = live.Count(t => t.Result != null && Core.Clinical.ResultFlags.IsCritical(t.Result.Flag)),
                barcodes = o.Samples.Select(s => s.Barcode).ToList()
            };
        }).ToList();
        return new
        {
            now, activeCards = activePatients.Count, open = items.Count(i => i.stage != "DONE"), withCritical = items.Count(i => i.critical > 0),
            items
        };
    }

    // ------------------------------------------------------------------ ідентифікація

    public async Task<object> IdentifyAsync(string temporaryPatientId, MassCasualtyIdentifyRequest req)
    {
        if (!await IsTemporaryAsync(_db, temporaryPatientId)) throw new ConflictException("Це не тимчасова картка масового надходження") { Code = "NOT_TEMPORARY" };
        if (string.IsNullOrWhiteSpace(req.TargetPatientId) && req.NewPatient == null)
            throw ValidationException.Field("targetPatientId", "Оберіть картку пацієнта або заповніть дані нової картки");
        var targetId = req.TargetPatientId;
        await using var tx = _db.Database.CurrentTransaction == null ? await _db.Database.BeginTransactionAsync() : null;
        if (string.IsNullOrWhiteSpace(targetId))
        {
            var np = req.NewPatient!;
            if (string.IsNullOrWhiteSpace(np.LastName) || string.IsNullOrWhiteSpace(np.FirstName))
                throw ValidationException.Field("newPatient.lastName", "Вкажіть прізвище та ім'я пацієнта");
            if (np.BirthDate.HasValue) np.BirthDate = DateTime.SpecifyKind(np.BirthDate.Value.Date, DateTimeKind.Utc);
            var card = MedLinkPeople.NewPatient(np, _db.CurrentTenantId);
            _db.Patients.Add(card);
            await _db.SaveChangesAsync();
            targetId = card.Id;
        }
        else if (await IsTemporaryAsync(_db, targetId))
            throw new ConflictException("Основною має бути справжня картка, а не інша тимчасова") { Code = "TARGET_TEMPORARY" };

        var result = await _merge.MergeAsync(temporaryPatientId, new PatientMergeRequest
        {
            TargetId = targetId!, Confirm = true, Reason = "Ідентифікація постраждалого: тимчасова картка масового надходження"
        });
        if (tx != null) await tx.CommitAsync();
        return result;
    }
}
