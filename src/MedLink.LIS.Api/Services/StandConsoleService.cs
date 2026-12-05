// =============================================================================
// Пульт показу (стенд): стан демо-організації, скидання до вихідного стану і сценарні події.
// Події виконуються справжніми сервісами ЛІС: направлення МІС (через пісочницю зовнішніх систем, якщо задано
// Lab:StandConsole:SandboxUrl, інакше — MisReferralService), результат з аналізатора (ConnectorService.AcceptResultsAsync
// від інсталяції коннектора ургентної лабораторії), критичне значення, масове надходження (MassCasualtyService).
// Пульт вмикається лише конфігурацією Lab:StandConsole:Enabled (у робочій конфігурації вимкнено).
// =============================================================================
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed.Hokl;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Localization;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Core.Contracts;
using Microsoft.EntityFrameworkCore;
using RecordStates = MedLink.LIS.Api.Data.Entities.RecordStates;

namespace MedLink.LIS.Api.Services;

public sealed class StandEventRequest
{
    /// <summary>Номер шаблону направлення пісочниці МІС (1…).</summary>
    public int? Template { get; set; }
    /// <summary>Кількість постраждалих для події масового надходження.</summary>
    public int? Count { get; set; }
}

public sealed class StandConsoleService
{
    /// <summary>Внутрішнє направлення приймального відділення без вибору лікаря (масове надходження, події пульта показу).</summary>
    public const string EmergencyReferrer = "Черговий лікар приймального відділення";

    private static readonly string[] AbgTests = { "PH", "PCO2", "PO2", "HCO3", "BE", "LACTATE", "K", "NA", "CL", "GLU" };
    private static readonly Dictionary<string, (double Normal, double Critical)> AbgValues = new()
    {
        ["PH"] = (7.40, 7.08), ["PCO2"] = (40, 68), ["PO2"] = (92, 48), ["HCO3"] = (24, 12), ["BE"] = (0, -14),
        ["LACTATE"] = (1.2, 8.4), ["K"] = (4.2, 7.1), ["NA"] = (140, 138), ["CL"] = (102, 101), ["GLU"] = (5.6, 6.1)
    };

    private readonly LisDbContext _db;
    private readonly IConfiguration _cfg;
    private readonly HoklDemoSeeder _hokl;
    private readonly MisReferralService _mis;
    private readonly MisCatalogService _catalog;
    private readonly OrderService _orders;
    private readonly SampleService _samples;
    private readonly ConnectorService _connector;
    private readonly MassCasualtyService _mass;
    private readonly IHttpClientFactory _http;
    private readonly IAuditService _audit;
    private readonly IHttpContextAccessor _httpContext;
    private readonly Stand.StandFreezeService _freeze;
    private readonly Random _r = new();

    public StandConsoleService(LisDbContext db, IConfiguration cfg, HoklDemoSeeder hokl, MisReferralService mis, MisCatalogService catalog, OrderService orders, SampleService samples,
        ConnectorService connector, MassCasualtyService mass, IHttpClientFactory http, IAuditService audit, IHttpContextAccessor httpContext, Stand.StandFreezeService freeze)
    {
        _db = db; _cfg = cfg; _hokl = hokl; _mis = mis; _catalog = catalog; _orders = orders; _samples = samples; _connector = connector; _mass = mass; _http = http; _audit = audit; _httpContext = httpContext;
        _freeze = freeze;
    }

    public static bool Enabled(IConfiguration cfg) => cfg.GetValue<bool>("Lab:StandConsole:Enabled");
    private string? SandboxUrl => _cfg["Lab:StandConsole:SandboxUrl"] is { Length: > 0 } u ? u.TrimEnd('/') : null;

    public async Task<object> StatusAsync()
    {
        var options = Stand.StandOptions.From(_cfg);
        var standTenant = options.TenantOf(_db.CurrentTenantId)?.Profile ?? (_hokl.IsHoklTenant ? Stand.StandProfiles.Hokl : null);
        var lastRun = await _db.StandRuns.AsNoTracking().OrderByDescending(r => r.StartedAt)
            .Select(r => new { r.RunId, r.Trigger, r.Status, r.StartedAt, r.FinishedAt, r.OrdersAdded, r.DaysFilled, r.Repaired, r.RedInvariants }).FirstOrDefaultAsync();
        return new
        {
            enabled = true,
            demoOrganization = _hokl.IsHoklTenant,
            misSandbox = SandboxUrl != null,
            standProfile = standTenant,
            freeze = await _freeze.GetAsync(),
            lastRun,
            counts = await _hokl.CountsAsync()
        };
    }

    public async Task<object> ResetAsync()
    {
        // не перетинається з нічною прокруткою і підготовкою (те саме блокування стенду)
        await using var gate = await Stand.StandRunLock.AcquireOrThrowAsync(_db);
        var counts = await _hokl.ResetAsync();
        _audit.Log("STAND_RESET", "lab_order", _db.CurrentTenantId, null, counts, "Пульт показу: дані демо-організації повернуто до вихідного стану");
        await _db.SaveChangesAsync();
        return new { counts };
    }

    public async Task<object> PrepareAsync()
    {
        await using var gate = await Stand.StandRunLock.AcquireOrThrowAsync(_db);
        var report = await _hokl.PrepareAsync();
        _audit.Log("STAND_PREPARE", "lab_order", _db.CurrentTenantId, null, report, "Пульт показу: підготовка стенду до запису");
        await _db.SaveChangesAsync();
        return report;
    }

    private async Task<OrdPatient> RandomPatientAsync()
    {
        var temp = await MassCasualtyService.TemporaryPatientIdsAsync(_db);
        var q = _db.Patients.AsNoTracking().Where(p => !temp.Contains(p.Id));
        var n = await q.CountAsync();
        if (n == 0) throw new ConflictException("Немає пацієнтів для події");
        return await q.OrderBy(p => p.Id).Skip(_r.Next(n)).FirstAsync();
    }

    private async Task<string?> EmergencyDivisionAsync() =>
        await _db.Divisions.AsNoTracking().Where(d => d.Code == MassCasualtyService.EmergencyDivisionCode).Select(d => d.Id).FirstOrDefaultAsync();

    /// <summary>
    /// Надійшло направлення з МІС. Без номера шаблону — сценарне CITO-направлення (гази крові, електроліти, ЗАК) з кодами інтервенцій
    /// каталогу поточної організації; з номером шаблону — шаблон пісочниці МІС як є (кнопки пісочниці, перевірка відмов).
    /// </summary>
    public async Task<object> MisReferralAsync(StandEventRequest req)
    {
        var patient = await RandomPatientAsync();
        var number = $"НП-{DateTime.UtcNow:yyMMdd}-{_r.Next(1000, 9999)}";
        var cito = req.Template == null ? await CitoReferralAsync(patient.Id, number) : null;

        if (SandboxUrl is { } url) return await ViaSandboxAsync(url, req, patient, number, cito);

        if (cito != null)
        {
            var created = await _mis.CreateAsync(cito);
            return new { source = "mis", referralNumber = number, patient = patient.Caption, referral = created };
        }

        var order = await _orders.CreateAsync(new CreateOrderRequest
        {
            PatientId = patient.Id, DepartmentId = await EmergencyDivisionAsync(), IsUrgentCito = true, ReferralType = ReferralTypes.Internal, ReferrerDoctorName = EmergencyReferrer,
            ClinicalNotes = "Направлення МІС " + number, TestIds = { "PH", "PCO2", "PO2", "LACTATE", "K", "NA", "WBC", "HGB", "PLT" }
        });
        return new { source = "lis", referralNumber = number, patient = patient.Caption, orderId = order.Id, orderNumber = order.OrderNumber };
    }

    /// <summary>Послуги сценарного CITO-направлення: послуга ЛІС (профіль) і показники, які призначає лікар.</summary>
    public static readonly (string Profile, string[] Indicators)[] CitoPanel =
    {
        ("PROF_ABG", new[] { "PH", "PCO2", "PO2", "HCO3", "BE", "LACTATE" }),
        ("PROF_ELECTROLYTES", new[] { "K", "NA", "CL" }),
        ("PROF_CBC", new[] { "WBC", "RBC", "HGB", "HCT", "PLT" })
    };

    /// <summary>
    /// Сценарне направлення: CITO гази крові, електроліти й ЗАК. Коди інтервенцій беруться зі співставлень каталогу МІС організації
    /// (у кожної організації свої коди НК 025, напр. A34020 у ХОКЛ), показники — лише ті, що входять до послуги, разом з обов'язковими.
    /// Жодної співставленої послуги — null (подія йде шаблоном пісочниці або звичайним замовленням).
    /// </summary>
    private async Task<MisReferralRequest?> CitoReferralAsync(string patientId, string number)
    {
        var items = new List<MisReferralItemRequest>();
        foreach (var (profile, wanted) in CitoPanel)
        {
            var map = await _db.InterventionMaps.AsNoTracking().Include(m => m.Profile).Include(m => m.Intervention)
                .Where(m => m.IsActive && !m.IsPathology && m.Profile != null && m.Profile.Code == profile && m.Intervention != null && m.Intervention.RecordState != RecordStates.Deleted)
                .OrderByDescending(m => m.Intervention!.IsActive).ThenBy(m => m.Intervention!.Code).FirstOrDefaultAsync();
            if (map == null) continue;
            var defs = await _catalog.IndicatorsAsync(map);
            var codes = defs.Where(d => d.IsRequired || wanted.Contains(d.Test.Code, StringComparer.OrdinalIgnoreCase)).Select(d => d.Test.Code).ToList();
            if (codes.Count == 0) continue;
            items.Add(new MisReferralItemRequest { InterventionCode = map.Intervention!.Code, Indicators = codes });
        }
        if (items.Count == 0) return null;

        // у демо-організації ХОКЛ направлення — з ВАІТ хірургічної від її лікаря-анестезіолога, інакше — з приймального відділення
        var icu = _hokl.IsHoklTenant ? HoklDutySeeder.Doctors.FirstOrDefault(d => d.Division == IcuDivisionCode) : null;
        var icuName = icu == null ? null : await _db.Divisions.AsNoTracking().Where(d => d.Code == IcuDivisionCode).Select(d => d.Name).FirstOrDefaultAsync();
        var doctorId = icu == null || icuName == null ? null : HoklDutySeeder.DoctorEmployeeId(icu.Key);
        if (doctorId != null && !await _db.Employees.AsNoTracking().AnyAsync(e => e.Id == doctorId)) doctorId = null;
        return new MisReferralRequest
        {
            MisReferralId = Guid.NewGuid().ToString(), ReferralNumber = number, Context = ReferralContexts.Inpatient, PatientId = patientId,
            Department = icuName ?? "Приймальне відділення (ЕМД)", Ward = icuName == null ? "1" : "2", Bed = (1 + _r.Next(12)).ToString(),
            DoctorId = doctorId, DoctorName = icu != null && icuName != null ? $"{icu.LastName} {icu.FirstName[0]}. {icu.MiddleName[0]}." : "Черговий лікар ЕМД",
            Priority = "CITO", ClinicalNotes = "CITO: гази крові, лактат, електроліти, ЗАК", Items = items
        };
    }

    /// <summary>Відділення-замовник сценарного CITO-направлення в демо-організації ХОКЛ (ВАІТ хірургічна).</summary>
    public const string IcuDivisionCode = "ICU-S";

    /// <summary>
    /// Направлення через емулятор МІС (пісочницю): пісочниця, як справжня МІС, надсилає його у вхідний API ЛІС POST mis/referrals.
    /// Пісочниця діє від імені користувача пульта: йому передається Authorization поточного запиту, власний токен їй не потрібен.
    /// Відмову ЛІС або пісочниці повертаємо як 409 з причиною українською, недоступність пісочниці — як 503.
    /// </summary>
    private async Task<object> ViaSandboxAsync(string url, StandEventRequest req, OrdPatient patient, string number, MisReferralRequest? cito)
    {
        var body = cito == null
            ? (object)new { patientId = patient.Id, referralNumber = number }
            : new
            {
                patientId = patient.Id, referralNumber = number, context = cito.Context, department = cito.Department, ward = cito.Ward, bed = cito.Bed,
                doctorName = cito.DoctorName, priority = cito.Priority, clinicalNotes = cito.ClinicalNotes,
                items = cito.Items.Select(i => new { interventionCode = i.InterventionCode, indicators = i.Indicators })
            };
        using var msg = new HttpRequestMessage(HttpMethod.Post, $"{url}/mis/referrals/send?template={Math.Max(1, req.Template ?? 1)}") { Content = JsonContent.Create(body) };
        var auth = _httpContext.HttpContext?.Request.Headers.Authorization.ToString();
        if (!string.IsNullOrWhiteSpace(auth)) msg.Headers.TryAddWithoutValidation("Authorization", auth);

        var client = _http.CreateClient(Integrations.ExternalHttp.ClientName);
        client.Timeout = TimeSpan.FromSeconds(30);
        HttpResponseMessage resp;
        try { resp = await client.SendAsync(msg); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new LisException(503, "Пісочниця МІС недоступна", $"Емулятор МІС ({url}) не відповідає: {ex.Message}") { Code = "stand-mis-sandbox-unavailable" };
        }
        using (resp)
        {
            var text = await resp.Content.ReadAsStringAsync();
            JsonNode? node = null;
            try { node = JsonNode.Parse(text); } catch (JsonException) { }
            if (!resp.IsSuccessStatusCode)
            {
                var reason = node?["error"]?.ToString();
                throw new LisException(409, ApiText.Errors.ConflictTitle, "МІС не передала направлення: "
                    + (string.IsNullOrWhiteSpace(reason) ? $"емулятор МІС відповів {(int)resp.StatusCode}" : reason)) { Code = "stand-mis-referral-rejected" };
            }
            return new
            {
                source = "sandbox", referralNumber = node?["number"]?.ToString() ?? number, patient = patient.Caption,
                orderId = node?["orderId"]?.ToString(), orderNumber = node?["orderNumber"]?.ToString(), misReferralId = node?["misReferralId"]?.ToString()
            };
        }
    }

    /// <summary>Надійшов результат з аналізатора газів крові (за потреби — з критичним значенням калію/лактату/pH).</summary>
    public async Task<object> AnalyzerResultAsync(bool critical)
    {
        var analyzer = await _db.Analyzers.Include(a => a.ParameterMap).FirstOrDefaultAsync(a => a.Code == "OKL-ABL800-URG")
                       ?? await _db.Analyzers.Include(a => a.ParameterMap).Where(a => a.ConnectorId != null && a.ParameterMap.Any()).OrderBy(a => a.Code).FirstOrDefaultAsync()
                       ?? throw new ConflictException("Немає аналізатора, підключеного через коннектор");
        var connector = await _db.Connectors.FirstOrDefaultAsync(c => c.Id == analyzer.ConnectorId) ?? throw new ConflictException("Коннектор аналізатора не знайдено");
        var channels = analyzer.ParameterMap.Where(m => m.IsEnabled).GroupBy(m => m.TestCode, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().AnalyzerCode, StringComparer.OrdinalIgnoreCase);
        var codes = AbgTests.Where(channels.ContainsKey).Where(c => _db.Tests.Any(t => t.Code == c)).ToList();
        if (codes.Count == 0) throw new ConflictException("Для аналізатора не налаштовано відповідність параметрів");

        var patient = await RandomPatientAsync();
        var order = await _orders.CreateAsync(new CreateOrderRequest
        {
            PatientId = patient.Id, DepartmentId = await EmergencyDivisionAsync(), IsUrgentCito = true, ReferralType = ReferralTypes.Internal, ReferrerDoctorName = EmergencyReferrer,
            ClinicalNotes = critical ? "Політравма, шоковий стан" : "Контроль газів крові", TestIds = codes
        });
        foreach (var s in order.Samples)
        {
            await _samples.CollectAsync(s.Barcode, new CollectSampleRequest { Checklist = new CollectChecklist(), VolumeMl = 1.5 });
            await _samples.ReceiveAsync(s.Barcode, new ReceiveSampleRequest());
        }
        // ургентна проба йде на аналізатор газів крові поруч із відділенням
        await _db.OrderTests.Where(t => t.OrderId == order.Id && codes.Contains(t.TestCode)).ExecuteUpdateAsync(s => s.SetProperty(t => t.AssignedAnalyzerId, analyzer.Id));
        _db.ChangeTracker.Clear();

        // U3: результат приходить зараз, а замовлення, забір і прийом відбулися раніше — хвилини етапів, як у справжньому CITO
        // (інакше всі етапи в одну секунду, і медіани TAT на дашборді — 0 хв)
        var now = DateTime.UtcNow;
        var analysisMin = 4 + _r.NextDouble() * 6;
        var receivedAt = now.AddMinutes(-analysisMin);
        var collectedAt = receivedAt.AddMinutes(-(3 + _r.NextDouble() * 6));
        var orderedAt = collectedAt.AddMinutes(-(2 + _r.NextDouble() * 5));
        var stamped = await _db.Orders.Include(o => o.Samples).FirstAsync(o => o.Id == order.Id);
        if (stamped.SlaDueAt.HasValue) stamped.SlaDueAt += orderedAt - stamped.OrderDatetime;
        stamped.OrderDatetime = orderedAt;
        foreach (var s in stamped.Samples) { s.CollectedAt = collectedAt; s.ReceivedAt = receivedAt; }
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        var barcodes = await _db.OrderTests.AsNoTracking().Where(t => t.OrderId == order.Id && t.Sample != null).Select(t => new { t.TestCode, t.Sample!.Barcode }).ToListAsync();
        var batch = new AnalyzerResultsBatchDto { AnalyzerId = analyzer.Id, ReceivedAt = now, RawMessageId = "STAND-" + now.ToString("yyyyMMddHHmmss"), ValuesConverted = false };
        foreach (var b in barcodes)
        {
            if (!channels.TryGetValue(b.TestCode, out var ch) || !AbgValues.TryGetValue(b.TestCode, out var v)) continue;
            var value = critical ? v.Critical : v.Normal * (1 + (_r.NextDouble() - 0.5) * 0.04);
            batch.Results.Add(new AnalyzerResultItemDto
            {
                Barcode = b.Barcode, AnalyzerCode = ch, Value = Math.Round(value, b.TestCode == "PH" ? 2 : 1).ToString(System.Globalization.CultureInfo.InvariantCulture), MeasuredAt = now,
                StartedAt = now.AddMinutes(-analysisMin * 0.6)
            });
        }
        var accepted = await _connector.AcceptResultsAsync(connector, batch);
        _db.ChangeTracker.Clear();
        var flags = await _db.OrderTests.AsNoTracking().Where(t => t.OrderId == order.Id && t.Result != null)
            .Select(t => new { t.TestCode, t.Result!.NumericValue, t.Result.Flag, t.Status }).ToListAsync();
        return new
        {
            orderId = order.Id, orderNumber = order.OrderNumber, patient = patient.Caption, analyzer = analyzer.Name,
            accepted = accepted.Accepted, unmatched = accepted.Unmatched.Count, results = flags,
            critical = flags.Count(f => MedLink.LIS.Core.Clinical.ResultFlags.IsCritical(f.Flag))
        };
    }

    /// <summary>Масове надходження постраждалих (тимчасові картки і CITO-панель «Травма»).</summary>
    public Task<object> MassCasualtyAsync(StandEventRequest req) =>
        _mass.RegisterAsync(new MassCasualtyRequest { Count = Math.Clamp(req.Count ?? 5, 1, MassCasualtyService.MaxBatch) });
}
