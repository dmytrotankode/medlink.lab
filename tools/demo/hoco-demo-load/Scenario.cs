using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Api.Services;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace HocoDemoLoad;

public sealed class ScenarioSeed
{
    public const string OrderPrefix = "HDSC";
    public const string AnalyzerHem = "HOCO_SC_HEM1", AnalyzerUrine = "HOCO_SC_URI1";
    public static readonly string[] TemplateCodes = { "HOCO-ZAK", "HOCO-ZAS", "HOCO-ABO" };
    public static readonly string[] ReferralNumbers = { "H0C0-D3M0-0001-A1B2", "H0C0-D3M0-0002-C3D4", "H0C0-D3M0-0003-E5F6", "H0C0-D3M0-0004-G7H8" };
    public const string BarcodeCbc = "90000013", BarcodeUrine = "90000020";
    public const string BloodProfileCode = "HOCO-SC-BLOOD";
    private const int ServiceCbc = 27632, ServiceUrine = 28041;

    private static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;
    private readonly LisDbContext _db;
    private readonly JsonElement _snap;
    private readonly TextWriter _out, _err;
    private DateTime _now;
    private string? _admin, _doctor, _tech;
    private Dictionary<string, LabTestDefinition> _tests = new();
    private Dictionary<string, LabAnalyzer> _analyzers = new();
    private readonly HashSet<string> _barcodes = new();

    public ScenarioSeed(LisDbContext db, JsonElement snap, TextWriter output, TextWriter error) { _db = db; _snap = snap; _out = output; _err = error; }

    public async Task<int> RunAsync(bool reload, DateTime? now = null)
    {
        _now = now ?? DateTime.UtcNow; _now = new DateTime(_now.Year, _now.Month, _now.Day, _now.Hour, _now.Minute, 0, DateTimeKind.Utc);
        if (!await PrerequisitesAsync()) return 3;
        var exists = await _db.Orders.AnyAsync(o => o.OrderNumber.StartsWith(OrderPrefix)) || await _db.Analyzers.AnyAsync(a => a.Code == AnalyzerHem || a.Code == AnalyzerUrine) || await _db.Profiles.AnyAsync(p => p.Code == BloodProfileCode);
        if (exists && !reload) { _out.WriteLine($"Сценарні дані вже є ({OrderPrefix}…). Для повторного створення: scenario --reload."); return 0; }
        if (exists) await PurgeAsync(_db, _out);
        _admin = await EmployeeOfRoleAsync(LabRoles.Admin);
        _doctor = await EmployeeOfRoleAsync(LabRoles.Doctor);
        _tech = await EmployeeOfRoleAsync(LabRoles.Technician);
        _tests = (await _db.Tests.AsNoTracking().ToListAsync()).ToDictionary(t => t.Code, StringComparer.OrdinalIgnoreCase);
        _analyzers = (await _db.Analyzers.AsNoTracking().ToListAsync()).ToDictionary(a => a.Code, StringComparer.OrdinalIgnoreCase);
        foreach (var b in await _db.Samples.AsNoTracking().Where(s => s.Barcode == BarcodeCbc || s.Barcode == BarcodeUrine).Select(s => s.Barcode).ToListAsync())
        { _err.WriteLine($"Штрихкод {b} уже зайнятий не нашими записами — змініть BarcodeCbc/BarcodeUrine у Scenario.cs."); return 3; }

        var patients = await MakePatientsAsync();
        var blood = await EnsureBloodProfileAsync();
        var cbc = await ProfileAsync(ServiceCbc);
        var cbcManual = cbc;
        var urine = await ProfileAsync(ServiceUrine);
        await MakeTemplatesAsync(cbc, urine, blood);
        var typeId = await _db.AnalyzerTypes.AsNoTracking().Select(t => t.Id).FirstAsync();
        LabAnalyzer NewAn(string code, string name) => new()
        {
            Code = code, Name = name, AnalyzerTypeId = typeId, ConnectionMode = "TCP", Kind = AnalyzerKinds.Analyzer, ServiceStatus = AnalyzerServiceStatuses.Active,
            Location = "Лабораторія", AvgTatMinutes = 30, IsActive = true, IsOnline = true
        };
        var hem = NewAn(AnalyzerHem, "Гематологічний аналізатор 1"); var uri = NewAn(AnalyzerUrine, "Аналізатор сечі 1");
        _db.Analyzers.AddRange(hem, uri); await SaveAsync();
        var man = Analyzer("MANUAL");

        var orders = new List<LabOrder>(); var msgs = new List<LabAnalyzerMessage>(); var refs = new List<EheIncomingMedicalReferral>();
        orders.Add(BuildOrder(1, patients[0], cbc, hem, State.Done, _now.AddHours(-3), BarcodeCbc, internalRef: true, msgs: msgs, outOfNorm: new[] { 1, 4 }));
        orders.Add(BuildOrder(2, patients[1], cbcManual, man, State.Received, _now.AddMinutes(-50), "90000006", internalRef: true));
        orders.Add(BuildOrder(4, patients[3], cbc, hem, State.InProgress, _now.AddMinutes(-80), "90000075", internalRef: true, msgs: msgs, outOfNorm: new[] { 2 }));
        orders.Add(BuildOrder(3, patients[2], urine, uri, State.Done, _now.AddHours(-2), BarcodeUrine, internalRef: true, msgs: msgs, outOfNorm: new[] { 3 }));
        var days = new[] { 0.3, 2, 5, 9, 14, 20 };
        var abo = new[] { "A(II)", "O(I)", "B(III)", "O(I)", "AB(IV)", "A(II)" }; var rh = new[] { "Rh+ (позитивний)", "Rh+ (позитивний)", "Rh- (негативний)", "Rh+ (позитивний)", "Rh+ (позитивний)", "Rh- (негативний)" };
        for (var i = 0; i < 6; i++)
            orders.Add(BuildOrder(10 + i, patients[i], blood, man, State.Done, _now.AddDays(-days[i]), NextBarcode(i), internalRef: true, fixedValues: new Dictionary<string, string> { ["BLOOD_ABO"] = abo[i], ["RH_FACTOR"] = rh[i] }));

        var svc = await _db.ServiceCatalog.AsNoTracking().Where(x => x.Code == "LAB-CBC").Select(x => x.Id).FirstOrDefaultAsync() ?? await _db.ServiceCatalog.AsNoTracking().Select(x => x.Id).FirstAsync();
        var category = await _db.ReferralCategoryIdAsync(MedLinkDefaults.ReferralCategoryLaboratoryCode);
        var statusActive = await _db.EnumRecordIdAsync("MedicalReferralStatus", "active");
        var statusCompleted = await _db.EnumRecordIdAsync("MedicalReferralStatus", "completed");
        var processingNew = await _db.EnumRecordIdAsync("MedicalReferralProcessingStatusInEhealth", "new");
        var processingInProgress = await _db.EnumRecordIdAsync("MedicalReferralProcessingStatusInEhealth", "in_progress");
        var processingCompleted = await _db.EnumRecordIdAsync("MedicalReferralProcessingStatusInEhealth", "completed");
        EheIncomingMedicalReferral Ref(string number, string caption, int pat, decimal issued, decimal remaining, string statusId, string processing, string ehStatus, DateTime? taken = null, DateTime? completed = null)
        {
            var r = new EheIncomingMedicalReferral
            {
                RefNumber = number, RegDate = _now.AddDays(-1), Caption = caption, PatientCardId = patients[pat].Id, PatientShortName = patients[pat].Caption,
                ServiceCatalogServiceId = svc, MedicalReferralCategoryId = category, StatusId = statusId, PriorityId = MedLinkEnums.EmptyGuid, ProcessingStatusInEhealthId = processing,
                ExpirationDate = _now.AddDays(30), EhealthStatus = ehStatus, QuantityIssued = issued, QuantityRemaining = remaining, TakeInWorkDate = taken, CompleteDateInEhealth = completed, UsedInEhealth = taken != null && completed == null, LastSyncedAt = _now
            };
            refs.Add(r); return r;
        }
        var r1 = Ref(ReferralNumbers[0], "Загальний аналіз сечі", 3, 1, 1, statusActive, processingNew, "active");
        var r2 = Ref(ReferralNumbers[1], "Клінічний аналіз крові", 4, 1, 0, statusActive, processingInProgress, "active", taken: _now.AddHours(-20));
        var r3 = Ref(ReferralNumbers[2], "Клінічний аналіз крові", 5, 1, 1, statusActive, processingInProgress, "active", taken: _now.AddHours(-5));
        var r4 = Ref(ReferralNumbers[3], "Загальний аналіз сечі", 0, 1, 0, statusCompleted, processingCompleted, "completed", taken: _now.AddDays(-2), completed: _now.AddDays(-1));
        var o4 = BuildOrder(20, patients[3], urine, uri, State.New, _now.AddMinutes(-25), "90000037", eRef: r1);
        var o5 = BuildOrder(21, patients[4], cbc, hem, State.Received, _now.AddHours(-1), "90000044", eRef: r2);
        var o6 = BuildOrder(22, patients[5], cbc, hem, State.Done, _now.AddHours(-4), "90000051", eRef: r3, outOfNorm: new[] { 2 }); o6.EhealthStatus = EhealthSubmitStatuses.ReadyToSign;
        var o7 = BuildOrder(23, patients[0], urine, uri, State.Released, _now.AddDays(-2), "90000068", eRef: r4); o7.EhealthStatus = EhealthSubmitStatuses.Completed;
        orders.AddRange(new[] { o4, o5, o6, o7 });

        _db.Referrals.AddRange(refs);
        await SaveAsync();
        _db.Orders.AddRange(orders);
        await SaveAsync();
        _db.AnalyzerMessages.AddRange(msgs);
        await SaveAsync();
        var sub = new LabEhealthSubmission
        {
            OrderId = o7.Id, Status = EhealthSubmitStatuses.Completed, Kind = "SUBMIT", SignedBy = _doctor, SignedByName = "Лікар-лаборант", SignedOn = _now.AddDays(-2).AddMinutes(5),
            EhealthReportId = "hoco-report-sc-001", CompletedAt = _now.AddDays(-1), CreatedOn = _now.AddDays(-2)
        };
        _db.EhealthSubmissions.Add(sub);
        _db.EhealthOutbox.AddRange(
            new EheOutbox { Kind = EhealthOutboxKinds.SubmitDr, EntityId = sub.Id, OrderId = o7.Id, IdempotencyKey = "hoco-sc-submit-1", Status = EhealthOutboxStatuses.Done, Attempts = 1, DoneAt = _now.AddDays(-2).AddMinutes(8), UpdatedAt = _now.AddDays(-2).AddMinutes(8), NextAttemptAt = null, CreatedOn = _now.AddDays(-2).AddMinutes(5) },
            new EheOutbox { Kind = EhealthOutboxKinds.CompleteSr, EntityId = sub.Id, OrderId = o7.Id, IdempotencyKey = "hoco-sc-complete-1", Status = EhealthOutboxStatuses.Done, Attempts = 1, DoneAt = _now.AddDays(-1), UpdatedAt = _now.AddDays(-1), NextAttemptAt = null, CreatedOn = _now.AddDays(-2).AddMinutes(9) });
        await SaveAsync();
        var tpl = await _db.ConclusionTemplates.AsNoTracking().FirstAsync(t => t.Code == TemplateCodes[1]);
        _db.ReportConclusions.Add(new LabReportConclusion { OrderId = o7.Id, Source = ConclusionSources.Template, Text = tpl.Text, TemplateId = tpl.Id, PerformerEmployeeId = _tech, InterpreterEmployeeId = _doctor, CreatedOn = _now.AddDays(-2) });
        await SaveAsync();
        _out.WriteLine($"Сценарні дані створено: пацієнтів {patients.Count}, направлень {orders.Count}, е-направлень {refs.Count}, повідомлень приладів {msgs.Count}, шаблонів висновку 3, задач вихідної черги ЄСОЗ 2.");
        _out.WriteLine($"Штрихкоди: ЗАК з приладу {BarcodeCbc}, ЗАС з приладу {BarcodeUrine}.");
        return 0;
    }

    private async Task SaveAsync()
    {
        _db.ChangeTracker.DetectChanges();
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
    }

    private async Task<string?> EmployeeOfRoleAsync(string role) =>
        await _db.EmployeeSettings.AsNoTracking().Where(s => s.LabRoles.Contains(role)).OrderBy(s => s.EmployeeId).Select(s => s.EmployeeId).FirstOrDefaultAsync();

    private async Task<bool> PrerequisitesAsync()
    {
        async Task<bool> Q(string sql) => await _db.Database.SqlQueryRaw<bool>(sql).FirstAsync();
        var ok = true;
        if (!await Q("select to_regclass('lab_conclusion_template') is not null as \"Value\"")) { _err.WriteLine("Немає таблиці lab_conclusion_template: спершу міграції."); ok = false; }
        if (!await Q("select exists(select 1 from information_schema.columns where table_name='ehe_incoming_medical_referral' and column_name='quantity_issued') as \"Value\"")) { _err.WriteLine("Немає колонки quantity_issued: спершу міграції."); ok = false; }
        if (await _db.Tests.CountAsync(t => t.Code == "BLOOD_ABO" || t.Code == "RH_FACTOR") < 2) { _err.WriteLine("Немає показників BLOOD_ABO / RH_FACTOR: спершу їх додавання в тенант."); ok = false; }
        if (await FindProfileAsync(ServiceCbc) == null) { _err.WriteLine("Немає послуг «ХОЦО-демо»: спершу `load`."); ok = false; }
        return ok;
    }

    public static async Task PurgeAsync(LisDbContext db, TextWriter output)
    {
        async Task Delete(string table, Func<Task<int>> delete) { var n = await delete(); if (n > 0) output.WriteLine($"  {table,-28} −{n}"); }
        var orderIds = await db.Orders.Where(o => o.OrderNumber.StartsWith(OrderPrefix)).Select(o => o.Id).ToListAsync();
        var patientIds = await db.Orders.Where(o => o.OrderNumber.StartsWith(OrderPrefix)).Select(o => o.PatientId).Distinct().ToListAsync();
        var analyzerIds = await db.Analyzers.Where(a => a.Code == AnalyzerHem || a.Code == AnalyzerUrine).Select(a => a.Id).ToListAsync();
        await Delete("ehe_outbox", () => db.EhealthOutbox.Where(x => x.OrderId != null && orderIds.Contains(x.OrderId)).ExecuteDeleteAsync());
        await Delete("lab_ehealth_submission", () => db.EhealthSubmissions.Where(x => orderIds.Contains(x.OrderId)).ExecuteDeleteAsync());
        await Delete("lab_report_conclusion", () => db.ReportConclusions.Where(x => orderIds.Contains(x.OrderId)).ExecuteDeleteAsync());
        await Delete("lab_conclusion_template", () => db.ConclusionTemplates.Where(x => TemplateCodes.Contains(x.Code)).ExecuteDeleteAsync());
        await Delete("lab_test_result", () => db.Results.Where(x => orderIds.Contains(x.OrderTest!.OrderId)).ExecuteDeleteAsync());
        await Delete("lab_order_item_indicator", () => db.OrderItemIndicators.Where(x => db.OrderItems.Any(i => i.Id == x.ItemId && orderIds.Contains(i.OrderId))).ExecuteDeleteAsync());
        await Delete("lab_order_test", () => db.OrderTests.Where(x => orderIds.Contains(x.OrderId)).ExecuteDeleteAsync());
        await Delete("lab_order_sample", () => db.Samples.Where(x => orderIds.Contains(x.OrderId)).ExecuteDeleteAsync());
        await Delete("lab_order_item", () => db.OrderItems.Where(x => orderIds.Contains(x.OrderId)).ExecuteDeleteAsync());
        await Delete("lab_order", () => db.Orders.Where(x => orderIds.Contains(x.Id)).ExecuteDeleteAsync());
        await Delete("lab_test_profile_item", () => db.ProfileItems.Where(x => db.Profiles.Any(p => p.Id == x.ProfileId && p.Code == BloodProfileCode)).ExecuteDeleteAsync());
        await Delete("lab_test_profile", () => db.Profiles.Where(x => x.Code == BloodProfileCode).ExecuteDeleteAsync());
        await Delete("ehe_incoming_medical_referral", () => db.Referrals.Where(x => x.RefNumber != null && ReferralNumbers.Contains(x.RefNumber)).ExecuteDeleteAsync());
        await Delete("lab_analyzer_message", () => db.AnalyzerMessages.Where(x => analyzerIds.Contains(x.AnalyzerId)).ExecuteDeleteAsync());
        await Delete("lab_analyzer", () => db.Analyzers.Where(x => analyzerIds.Contains(x.Id)).ExecuteDeleteAsync());
        await Delete("ord_patient", () => db.Patients.Where(x => patientIds.Contains(x.Id) && !db.Orders.Any(o => o.PatientId == x.Id)).ExecuteDeleteAsync());
    }

    private LabAnalyzer Analyzer(string code) => _analyzers.TryGetValue(code, out var a) ? a : _analyzers.TryGetValue("MANUAL", out var m) ? m : _analyzers.Values.First();

    private async Task<List<OrdPatient>> MakePatientsAsync()
    {
        var def = new[]
        {
            ("Петренко", "Ірина", "Михайлівна", 1968, false), ("Мельник", "Олег", "Васильович", 1957, true), ("Коваленко", "Марія", "Іванівна", 1974, false),
            ("Савченко", "Андрій", "Петрович", 1949, true), ("Лисенко", "Тетяна", "Юріївна", 1982, false), ("Гриценко", "Віктор", "Олексійович", 1963, true)
        };
        var list = new List<OrdPatient>();
        for (var i = 0; i < def.Length; i++)
        {
            var (last, first, mid, year, male) = def[i];
            list.Add(MedLinkPeople.NewPatient(new NewPatientRequest
            {
                LastName = last, FirstName = first, SecondName = mid, BirthDate = new DateTime(year, 3 + i, 10 + i, 0, 0, 0, DateTimeKind.Utc), Gender = male ? "M" : "F"
            }, _db.CurrentTenantId));
        }
        _db.Patients.AddRange(list); await SaveAsync();
        return list;
    }

    private async Task<LabTestProfile> EnsureBloodProfileAsync()
    {
        var abo = _tests.GetValueOrDefault("BLOOD_ABO") ?? await _db.Tests.AsNoTracking().FirstAsync(t => t.Code == "BLOOD_ABO");
        var rh = await _db.Tests.AsNoTracking().FirstAsync(t => t.Code == "RH_FACTOR");
        var p = new LabTestProfile
        {
            Code = BloodProfileCode, Name = "Група крові та резус-фактор", Category = "Гематологія", TurnaroundHours = 4, FastingRequired = false,
            DefaultBiomaterialTypeId = abo.BiomaterialTypeId, DefaultTubeTypeId = abo.TubeTypeId, IsActive = true, Price = 0
        };
        p.Items = new List<LabTestProfileItem>
        {
            new() { ProfileId = p.Id, TestId = abo.Id, DisplayOrder = 1, IsRequired = true, IsDefaultSelected = true },
            new() { ProfileId = p.Id, TestId = rh.Id, DisplayOrder = 2, IsRequired = true, IsDefaultSelected = true }
        };
        _db.Profiles.Add(p); await SaveAsync();
        return await _db.Profiles.AsNoTracking().Include(x => x.Items).FirstAsync(x => x.Id == p.Id);
    }

    private async Task MakeTemplatesAsync(LabTestProfile cbc, LabTestProfile urine, LabTestProfile blood)
    {
        _db.ConclusionTemplates.AddRange(
            new LabConclusionTemplate { Code = TemplateCodes[0], Name = "Клінічний аналіз крові: без відхилень / помірні відхилення", ProfileId = cbc.Id, IsActive = true, Text = "Клінічний аналіз крові: показники в межах референтних значень, окрім зазначених у таблиці результатів. Рекомендовано оцінку лікарем-клініцистом з урахуванням клінічної картини." },
            new LabConclusionTemplate { Code = TemplateCodes[1], Name = "Загальний аналіз сечі: орієнтовний висновок", ProfileId = urine.Id, IsActive = true, Text = "Загальний аналіз сечі: фізико-хімічні властивості та мікроскопія осаду без суттєвих відхилень. Відхилення (за наявності) вказано в таблиці результатів." },
            new LabConclusionTemplate { Code = TemplateCodes[2], Name = "Група крові та резус-приналежність", ProfileId = blood.Id, IsActive = true, Text = "Групу крові за системою ABO та резус-приналежність визначено двічі; результати збігаються. Рекомендовано підтвердити перед гемотрансфузією за чинним протоколом." });
        await SaveAsync();
    }

    private sealed record Attr(string Code, string Name, string Unit, double? Low, double? High, List<string> Options, string RefDisplay, string TestId);

    private string? ServiceCode(int serviceId) =>
        _snap.GetProperty("services").EnumerateArray().Where(s => s.GetProperty("service_id").GetInt32() == serviceId).Select(s => (s.GetProperty("code").GetString() ?? "").Trim()).FirstOrDefault();

    private async Task<LabTestProfile?> FindProfileAsync(int serviceId)
    {
        var own = "HOCO-S" + serviceId;
        var code = ServiceCode(serviceId);
        return await _db.Profiles.AsNoTracking().Include(p => p.Items).FirstOrDefaultAsync(p => p.Code == own)
               ?? (string.IsNullOrEmpty(code) ? null : await _db.Profiles.AsNoTracking().Include(p => p.Items).FirstOrDefaultAsync(p => p.Code == code));
    }

    private async Task<LabTestProfile> ProfileAsync(int serviceId) =>
        await FindProfileAsync(serviceId) ?? throw new InvalidOperationException($"Послугу ХОЦО {serviceId} не знайдено (спершу `load`).");

    private int ServiceIdOf(LabTestProfile p) =>
        p.Code.StartsWith("HOCO-S") ? int.Parse(p.Code["HOCO-S".Length..], Inv)
            : _snap.GetProperty("services").EnumerateArray().First(s => (s.GetProperty("code").GetString() ?? "").Trim() == p.Code).GetProperty("service_id").GetInt32();

    private List<Attr> AttrsOf(LabTestProfile p, int max)
    {
        var sid = ServiceIdOf(p);
        var list = new List<Attr>();
        foreach (var a in _snap.GetProperty("attributes").EnumerateArray().Where(a => a.GetProperty("service_id").GetInt32() == sid).OrderBy(a => a.GetProperty("ord").GetInt32()))
        {
            var typeId = a.GetProperty("type_id").GetInt32();
            var rawCode = (a.GetProperty("code").GetString() ?? "").Trim();
            var name = (a.GetProperty("name").GetString() ?? "").Trim();
            if (typeId is 4 or 17 || rawCode is "Notes" or "date_delivery_material" or "likar" || name.Length == 0) continue;
            var code = rawCode.Length > 0 && rawCode.Length <= 60 ? rawCode : "HOCO_A" + a.GetProperty("attribute_id").GetInt32();
            if (!_tests.TryGetValue(code, out var t) || !p.Items.Any(i => i.TestId == t.Id)) continue;
            JsonElement? norm = null;
            foreach (var n in a.GetProperty("norms").EnumerateArray()) { norm = n; break; }
            double? low = norm.HasValue && norm.Value.GetProperty("norm_low").ValueKind == JsonValueKind.Number ? norm.Value.GetProperty("norm_low").GetDouble() : null;
            double? high = norm.HasValue && norm.Value.GetProperty("norm_high").ValueKind == JsonValueKind.Number ? norm.Value.GetProperty("norm_high").GetDouble() : null;
            var normText = norm.HasValue && norm.Value.GetProperty("norm_text").ValueKind == JsonValueKind.String ? norm.Value.GetProperty("norm_text").GetString() : null;
            var vals = a.GetProperty("vals").ValueKind == JsonValueKind.String ? a.GetProperty("vals").GetString()! : "";
            var options = vals.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            var numeric = low.HasValue && high.HasValue;
            if (!numeric && options.Count == 0 && normText == null) continue;
            var unit = a.GetProperty("unit").ValueKind == JsonValueKind.String ? a.GetProperty("unit").GetString()! : (t.Unit ?? "");
            list.Add(new Attr(code, name.Length > 250 ? name[..250] : name, unit, low, high, numeric ? new() : options.Count > 0 ? options : new() { normText! },
                normText ?? (numeric ? low!.Value.ToString("0.##", Inv) + " – " + high!.Value.ToString("0.##", Inv) : ""), t.Id));
            if (list.Count >= max) break;
        }
        return list;
    }

    private enum State { New, Received, InProgress, Done, Released }

    private string NextBarcode(int i) { var b = "9100" + (100 + i * 7).ToString("D3"); var sum = 0; for (var k = 0; k < 7; k++) sum += (b[k] - '0') * (k % 2 == 0 ? 3 : 1); var code = b + ((10 - sum % 10) % 10); _barcodes.Add(code); return code; }

    private LabOrder BuildOrder(int n, OrdPatient patient, LabTestProfile profile, LabAnalyzer analyzer, State state, DateTime t0, string barcode, bool internalRef = false,
        EheIncomingMedicalReferral? eRef = null, List<LabAnalyzerMessage>? msgs = null, int[]? outOfNorm = null, Dictionary<string, string>? fixedValues = null)
    {
        var ym = t0.ToString("yyMM");
        var order = new LabOrder
        {
            OrderNumber = $"{OrderPrefix}{ym}-{n:D4}", PatientId = patient.Id, DoctorId = _doctor, OrderDatetime = t0, CreatedById = _admin, CreatedOn = t0, ClinicalNotes = null,
            ReferralType = eRef != null ? ReferralTypes.Ehealth : ReferralTypes.Internal, ReferralContext = ReferralContexts.Ambulatory, EhealthStatus = EhealthSubmitStatuses.NotSent,
            ReferrerDoctorName = eRef != null ? null : "Бондар Андрій Сергійович", RequestingDepartmentName = eRef != null ? null : "Хірургічне відділення"
        };
        var oid = order.Id;
        if (eRef != null)
        {
            order.EhealthReferralId = eRef.Id; order.MisReferralId = eRef.Id; order.MisReferralNumber = eRef.RefNumber; order.DistributionStatus = "CONFIRMED";
            order.ReferrerDoctorName = "Бондар Андрій Сергійович";
        }
        var attrs = fixedValues != null
            ? profile.Items.OrderBy(i => i.DisplayOrder).Select(i => { var t = _tests.Values.First(x => x.Id == i.TestId); return new Attr(t.Code, t.Name, t.Unit ?? "", null, null, new() { fixedValues[t.Code] }, "", t.Id); }).ToList()
            : AttrsOf(profile, profile.Name.Contains("сечі") ? 12 : 14);
        var tubeId = profile.DefaultTubeTypeId ?? throw new InvalidOperationException($"Послуга {profile.Code}: не задано пробірку");
        var bioId = profile.DefaultBiomaterialTypeId ?? throw new InvalidOperationException($"Послуга {profile.Code}: не задано біоматеріал");
        var collected = t0.AddMinutes(8); var received = t0.AddMinutes(20);
        var sample = new LabOrderSample
        {
            OrderId = oid, Barcode = barcode, TubeTypeId = tubeId, BiomaterialTypeId = bioId, GroupNumb = 1, Status = state == State.New ? SampleStatuses.Pending : SampleStatuses.Received,
            VolumeMl = 3.0, CreatedOn = t0, CollectedAt = state == State.New ? null : collected, CollectedById = state == State.New ? null : _admin, ReceivedAt = state == State.New ? null : received, ReceivedById = state == State.New ? null : _admin
        };
        _barcodes.Add(barcode);
        order.Samples.Add(sample);
        var item = new LabOrderItem
        {
            OrderId = oid, InterventionCode = profile.Code, InterventionName = profile.Name, ProfileId = profile.Id, SelectionSource = SelectionSources.Registrar, SelectionMode = SelectionModes.Fixed,
            Status = state is State.Done or State.Released ? "DONE" : "ACTIVE", DisplayOrder = 1, CreatedOn = t0
        };
        order.Items.Add(item);
        var resultAt = t0.AddMinutes(45); var done = state is State.Done or State.Released or State.InProgress;
        var raw = new List<string>();
        var k = 0;
        foreach (var a in attrs)
        {
            k++;
            var test = new LabOrderTest
            {
                OrderId = oid, SampleId = sample.Id, ProfileId = profile.Id, TestId = a.TestId, TestCode = a.Code, TestName = a.Name, Status = OrderTestStatuses.Pending, AssignedAnalyzerId = analyzer.Id,
                RoutingStatus = analyzer.Kind == AnalyzerKinds.Manual ? RoutingStatuses.Manual : RoutingStatuses.Routed, RoutedBy = "AUTO", EnqueuedOn = t0, OrderItemId = item.Id, DisplayOrder = k, CreatedOn = t0
            };
            order.Tests.Add(test);
            item.Indicators.Add(new LabOrderItemIndicator { ItemId = item.Id, TestId = a.TestId, TestCode = a.Code, IsRequired = false, IsSelected = true, SelectedBy = "REGISTRAR", SelectedOn = t0, OrderTestId = test.Id });
            if (state == State.Received) test.Status = OrderTestStatuses.InAnalysis;
            if (!done) continue;
            var res = new LabTestResult
            {
                OrderTestId = test.Id, Unit = a.Unit, ReferenceDisplay = a.RefDisplay, AnalyzerId = analyzer.Id, EnteredAt = resultAt, MeasuredAt = resultAt.AddMinutes(-1),
                EnteredById = analyzer.Kind == AnalyzerKinds.Manual ? _tech : null, Flag = ResultFlags.None, CreatedOn = resultAt, VerifiedAt = resultAt.AddMinutes(10), VerifiedById = _doctor
            };
            if (a.Low.HasValue && a.High.HasValue)
            {
                var range = Math.Max(a.High.Value - a.Low.Value, 0.01);
                var off = outOfNorm?.Contains(k) == true;
                var above = off && (outOfNorm![0] == k);
                var v = off ? (above ? a.High.Value + range * 0.25 : Math.Max(a.Low.Value - range * 0.2, a.Low.Value * 0.6)) : a.Low.Value + range * (0.35 + 0.3 * ((k * 37 % 10) / 10.0));
                v = Math.Abs(v) >= 100 ? Math.Round(v, 0) : Math.Abs(v) >= 10 ? Math.Round(v, 1) : Math.Round(v, 2);
                res.NumericValue = v; res.NormLow = a.Low; res.NormHigh = a.High;
                res.Flag = v > a.High.Value ? ResultFlags.High : v < a.Low.Value ? ResultFlags.Low : ResultFlags.Normal;
                raw.Add($"R|{k}|^^^{a.Code}|{v.ToString(Inv)}|{a.Unit}|{a.RefDisplay}|{(res.Flag == ResultFlags.High ? "H" : res.Flag == ResultFlags.Low ? "L" : "N")}||F");
            }
            else
            {
                res.StringValue = fixedValues != null ? fixedValues[a.Code] : a.Options[0];
                res.Flag = ResultFlags.None;
                raw.Add($"R|{k}|^^^{a.Code}|{res.StringValue}|||N||F");
            }
            test.Result = res; test.Status = state == State.InProgress ? OrderTestStatuses.Resulted : OrderTestStatuses.Verified;
            if (state == State.InProgress) { res.VerifiedAt = null; res.VerifiedById = null; }
        }
        if (done && msgs != null && analyzer.Kind != AnalyzerKinds.Manual)
        {
            var msg = new LabAnalyzerMessage
            {
                AnalyzerId = analyzer.Id, Direction = "IN", Protocol = "ASTM", ParsedOk = true, ReceivedAt = resultAt, ResultsCount = raw.Count, CreatedOn = resultAt,
                RawText = $"H|\\^&|||ANALYZER^1.0|||||||P|1\rP|1||{patient.Id}\rO|1|{barcode}||^^^{profile.Code}||{resultAt:yyyyMMddHHmmss}|||||||||||||||F\r" + string.Join("\r", raw) + "\rL|1|N"
            };
            msgs.Add(msg);
            foreach (var t in order.Tests) if (t.Result != null) t.Result.RawMessageId = msg.Id;
        }
        order.Status = state switch { State.New => OrderStatuses.New, State.Received => OrderStatuses.Received, State.InProgress => OrderStatuses.InProgress, State.Done => OrderStatuses.Completed, _ => OrderStatuses.Released };
        if (done && state != State.InProgress) { order.CompletedAt = resultAt.AddMinutes(10); }
        if (state == State.Released) { order.ReleasedAt = resultAt.AddMinutes(30); order.ReleasedById = _doctor; foreach (var t in order.Tests) t.ReleasedAt = order.ReleasedAt; }
        order.SlaDueAt = t0.AddHours(4);
        return order;
    }
}
