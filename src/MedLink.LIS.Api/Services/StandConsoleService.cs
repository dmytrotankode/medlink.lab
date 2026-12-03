// =============================================================================
// Пульт показу (стенд): стан демо-організації, скидання до вихідного стану і сценарні події.
// Події виконуються справжніми сервісами ЛІС: направлення МІС (через пісочницю зовнішніх систем, якщо задано
// Lab:StandConsole:SandboxUrl, інакше — MisReferralService), результат з аналізатора (ConnectorService.AcceptResultsAsync
// від інсталяції коннектора ургентної лабораторії), критичне значення, масове надходження (MassCasualtyService).
// Пульт вмикається лише конфігурацією Lab:StandConsole:Enabled (у робочій конфігурації вимкнено).
// =============================================================================
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed.Hokl;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Core.Contracts;
using Microsoft.EntityFrameworkCore;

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
    private readonly OrderService _orders;
    private readonly SampleService _samples;
    private readonly ConnectorService _connector;
    private readonly MassCasualtyService _mass;
    private readonly IHttpClientFactory _http;
    private readonly IAuditService _audit;
    private readonly Random _r = new();

    public StandConsoleService(LisDbContext db, IConfiguration cfg, HoklDemoSeeder hokl, MisReferralService mis, OrderService orders, SampleService samples,
        ConnectorService connector, MassCasualtyService mass, IHttpClientFactory http, IAuditService audit)
    {
        _db = db; _cfg = cfg; _hokl = hokl; _mis = mis; _orders = orders; _samples = samples; _connector = connector; _mass = mass; _http = http; _audit = audit;
    }

    public static bool Enabled(IConfiguration cfg) => cfg.GetValue<bool>("Lab:StandConsole:Enabled");
    private string? SandboxUrl => _cfg["Lab:StandConsole:SandboxUrl"] is { Length: > 0 } u ? u.TrimEnd('/') : null;

    public async Task<object> StatusAsync() => new
    {
        enabled = true,
        demoOrganization = _hokl.IsHoklTenant,
        misSandbox = SandboxUrl != null,
        counts = await _hokl.CountsAsync()
    };

    public async Task<object> ResetAsync()
    {
        var counts = await _hokl.ResetAsync();
        _audit.Log("STAND_RESET", "lab_order", _db.CurrentTenantId, null, counts, "Пульт показу: дані демо-організації повернуто до вихідного стану");
        await _db.SaveChangesAsync();
        return new { counts };
    }

    public async Task<object> PrepareAsync()
    {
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

    /// <summary>Надійшло направлення з МІС.</summary>
    public async Task<object> MisReferralAsync(StandEventRequest req)
    {
        if (SandboxUrl is { } url)
        {
            var client = _http.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(30);
            using var resp = await client.PostAsync($"{url}/mis/referrals/send?template={Math.Max(1, req.Template ?? 1)}", null);
            var body = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode) throw new ConflictException($"Пісочниця МІС відповіла {(int)resp.StatusCode}");
            return new { source = "sandbox", response = body.Length > 2000 ? body[..2000] : body };
        }

        var patient = await RandomPatientAsync();
        var number = $"НП-{DateTime.UtcNow:yyMMdd}-{_r.Next(1000, 9999)}";
        if (await _db.Interventions.AnyAsync(i => i.Code == "DEMO-LAB-ABG"))
        {
            var created = await _mis.CreateAsync(new MisReferralRequest
            {
                MisReferralId = Guid.NewGuid().ToString(), ReferralNumber = number, Context = ReferralContexts.Inpatient, PatientId = patient.Id,
                Department = "Приймальне відділення (ЕМД)", Ward = "1", Bed = (1 + _r.Next(12)).ToString(), DoctorName = "Черговий лікар ЕМД", Priority = "CITO",
                Items =
                {
                    new MisReferralItemRequest { InterventionCode = "DEMO-LAB-ABG", Indicators = { "PH", "PCO2", "PO2", "HCO3", "BE", "LACTATE" } },
                    new MisReferralItemRequest { InterventionCode = "DEMO-LAB-ELEC", Indicators = { "K", "NA", "CL" } },
                    new MisReferralItemRequest { InterventionCode = "DEMO-LAB-CBC", Indicators = { "WBC", "RBC", "HGB", "HCT", "PLT" } }
                }
            });
            return new { source = "mis", referralNumber = number, patient = patient.Caption, referral = created };
        }

        var order = await _orders.CreateAsync(new CreateOrderRequest
        {
            PatientId = patient.Id, DepartmentId = await EmergencyDivisionAsync(), IsUrgentCito = true, ReferralType = ReferralTypes.Internal, ReferrerDoctorName = EmergencyReferrer,
            ClinicalNotes = "Направлення МІС " + number, TestIds = { "PH", "PCO2", "PO2", "LACTATE", "K", "NA", "WBC", "HGB", "PLT" }
        });
        return new { source = "lis", referralNumber = number, patient = patient.Caption, orderId = order.Id, orderNumber = order.OrderNumber };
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

        var barcodes = await _db.OrderTests.AsNoTracking().Where(t => t.OrderId == order.Id && t.Sample != null).Select(t => new { t.TestCode, t.Sample!.Barcode }).ToListAsync();
        var now = DateTime.UtcNow;
        var batch = new AnalyzerResultsBatchDto { AnalyzerId = analyzer.Id, ReceivedAt = now, RawMessageId = "STAND-" + now.ToString("yyyyMMddHHmmss"), ValuesConverted = false };
        foreach (var b in barcodes)
        {
            if (!channels.TryGetValue(b.TestCode, out var ch) || !AbgValues.TryGetValue(b.TestCode, out var v)) continue;
            var value = critical ? v.Critical : v.Normal * (1 + (_r.NextDouble() - 0.5) * 0.04);
            batch.Results.Add(new AnalyzerResultItemDto
            {
                Barcode = b.Barcode, AnalyzerCode = ch, Value = Math.Round(value, b.TestCode == "PH" ? 2 : 1).ToString(System.Globalization.CultureInfo.InvariantCulture), MeasuredAt = now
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
