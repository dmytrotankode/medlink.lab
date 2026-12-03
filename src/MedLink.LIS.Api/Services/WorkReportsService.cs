using System.Globalization;
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class WorkFilter
{
    public string? Source { get; set; }
    public bool PackagesOnly { get; set; }
    public string? Department { get; set; }
    public bool? Cito { get; set; }
    public string? Status { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public string? Q { get; set; }
    public string? AnalyzerId { get; set; }
}

public sealed partial class WorkReportsService
{
    private static readonly JsonSerializerOptions RunParamsJson = new(JsonSerializerDefaults.Web);
    private static readonly string[] Active = { OrderTestStatuses.Pending, OrderTestStatuses.Rerun, OrderTestStatuses.InAnalysis, OrderTestStatuses.Resulted, OrderTestStatuses.NeedsReview };

    private readonly LisDbContext _db;
    private readonly RoutingService _routing;
    private readonly ICurrentEmployee _current;
    private readonly IAuditService _audit;

    private readonly AccessControlService _access;
    private readonly IRolePolicy _policy;
    public WorkReportsService(LisDbContext db, RoutingService routing, ICurrentEmployee current, IAuditService audit, AccessControlService access, IRolePolicy policy)
    { _db = db; _routing = routing; _current = current; _audit = audit; _access = access; _policy = policy; }

    public static string ViewStatus(LabOrderTest t) =>
        t.Status == OrderTestStatuses.Rejected ? "rej"
        : OrderTestStatuses.VerifiedAny.Contains(t.Status) || t.ReleasedAt != null ? "ver"
        : t.Status is OrderTestStatuses.Resulted or OrderTestStatuses.NeedsReview ? "res"
        : t.Status == OrderTestStatuses.InAnalysis ? "run"
        : t.RoutingStatus == RoutingStatuses.NoEquipment && t.AssignedAnalyzerId == null ? "none" : "queue";

    public static readonly Dictionary<string, string> ViewStatusLabels = new()
    {
        ["queue"] = "В черзі", ["run"] = "В аналізі", ["res"] = "Результат · очікує верифікації", ["ver"] = "Верифіковано", ["none"] = "Без обладнання", ["rej"] = "Відхилено"
    };

    internal static void NormalizePeriod(WorkFilter f)
    {
        if (f.To.HasValue && f.To.Value.TimeOfDay == TimeSpan.Zero) f.To = f.To.Value.Date.AddDays(1).AddTicks(-1);
    }

    private static WorkFilter WithStatus(WorkFilter f, string status) => new()
    {
        Source = f.Source, PackagesOnly = f.PackagesOnly, Department = f.Department, Cito = f.Cito, Status = status, From = f.From, To = f.To, Q = f.Q, AnalyzerId = f.AnalyzerId
    };

    private IQueryable<LabOrderTest> Base(WorkFilter f, bool includeCancelled = false)
    {
        NormalizePeriod(f);
        var q = _db.OrderTests.AsNoTracking()
            .Where(t => (includeCancelled || t.Order!.Status != OrderStatuses.Cancelled) && t.Order!.LabDepartment == null);
        if (f.Status != "all") q = q.Where(t => Active.Contains(t.Status) && t.ReleasedAt == null);
        if (f.From.HasValue) q = q.Where(t => t.Order!.OrderDatetime >= f.From.Value);
        if (f.To.HasValue) q = q.Where(t => t.Order!.OrderDatetime <= f.To.Value);
        if (f.Cito.HasValue) q = q.Where(t => t.Order!.IsUrgentCito == f.Cito.Value);
        if (f.PackagesOnly) q = q.Where(t => t.Order!.PackageCode != null);
        if (!string.IsNullOrWhiteSpace(f.Department)) q = q.Where(t => t.Order!.RequestingDepartmentName == f.Department || t.Order.Department!.Name == f.Department);
        if (!string.IsNullOrWhiteSpace(f.Q))
        {
            var s = f.Q.Trim();
            q = q.Where(t => t.Order!.OrderNumber.Contains(s) || t.TestCode == s.ToUpper() || (t.Sample != null && t.Sample.Barcode == s) || (t.Order.Patient!.Caption != null && t.Order.Patient.Caption.Contains(s)));
        }
        return q;
    }

    /// <summary>
    /// Показники вибірки з графом, потрібним звітам і роботі за направленнями (дефект П8).
    /// Раніше читався повний граф через Include, і для кожного показника створювалася окрема копія замовлення, пацієнта, відділення, проби й приладу з усіма колонками.
    /// Звіт за місяць на обсязі ХОКЛ (≈123 тис. показників) виконувався понад 30 хв і вичерпував пам'ять служби.
    /// Тепер кожна сутність читається один раз і лише з полями, які використовують звіти: показники й результати — одним запитом, замовлення, пацієнти, відділення, позиції й проби — окремими запитами за тією самою вибіркою.
    /// Довідники (прилади, профілі, показники) підставляються з пам'яті.
    /// Склад рядків і значення звітів не змінюються.
    /// </summary>
    private async Task<List<LabOrderTest>> LoadAsync(WorkFilter f, bool includeCancelled = false)
    {
        // підрозділи лабораторії співробітника (FR-TND-014): звіти не показують чужі підрозділи
        var scoped = await _access.ScopeSectionsAsync(Base(f, includeCancelled));
        var list = await scoped.Select(t => new LabOrderTest
        {
            Id = t.Id, OrderId = t.OrderId, OrderItemId = t.OrderItemId, SampleId = t.SampleId, TestId = t.TestId, ProfileId = t.ProfileId, AssignedAnalyzerId = t.AssignedAnalyzerId,
            TestCode = t.TestCode, TestName = t.TestName, Status = t.Status, ReleasedAt = t.ReleasedAt, RoutingStatus = t.RoutingStatus, RoutedBy = t.RoutedBy, DisplayOrder = t.DisplayOrder, RejectReason = t.RejectReason,
            Result = t.Result == null ? null : new LabTestResult
            {
                Id = t.Result.Id, OrderTestId = t.Result.OrderTestId, AnalyzerId = t.Result.AnalyzerId, Flag = t.Result.Flag, NumericValue = t.Result.NumericValue, StringValue = t.Result.StringValue,
                EnteredAt = t.Result.EnteredAt, Version = t.Result.Version
            }
        }).ToListAsync();
        if (list.Count == 0) return list;

        var orderIds = scoped.Select(t => t.OrderId);
        var orders = await _db.Orders.AsNoTracking().Where(o => orderIds.Contains(o.Id)).Select(o => new LabOrder
        {
            Id = o.Id, OrderNumber = o.OrderNumber, PatientId = o.PatientId, DepartmentId = o.DepartmentId, OrderDatetime = o.OrderDatetime, CreatedOn = o.CreatedOn, Status = o.Status,
            IsUrgentCito = o.IsUrgentCito, IsAnonymous = o.IsAnonymous, AnonymousCode = o.AnonymousCode, ReferralType = o.ReferralType, ReferralContext = o.ReferralContext,
            RequestingDepartmentName = o.RequestingDepartmentName, PackageCode = o.PackageCode, PackageName = o.PackageName, PackageChangedByDoctor = o.PackageChangedByDoctor,
            TotalPrice = o.TotalPrice, PlannedCollectionAt = o.PlannedCollectionAt, MisReferralId = o.MisReferralId, DistributedAt = o.DistributedAt, LabDepartment = o.LabDepartment,
            Ward = o.Ward, Bed = o.Bed, Room = o.Room
        }).ToDictionaryAsync(o => o.Id);
        var patients = await _db.Patients.AsNoTracking().Where(p => _db.Orders.Any(o => orderIds.Contains(o.Id) && o.PatientId == p.Id))
            .Select(p => new OrdPatient { Id = p.Id, Caption = p.Caption }).ToDictionaryAsync(p => p.Id);
        var departments = await _db.Divisions.AsNoTracking().Where(d => _db.Orders.Any(o => orderIds.Contains(o.Id) && o.DepartmentId == d.Id))
            .Select(d => new TnDivision { Id = d.Id, Name = d.Name }).ToDictionaryAsync(d => d.Id);
        var items = (await _db.OrderItems.AsNoTracking().Where(i => orderIds.Contains(i.OrderId))
            .Select(i => new LabOrderItem { Id = i.Id, OrderId = i.OrderId, InterventionCode = i.InterventionCode, InterventionName = i.InterventionName, Status = i.Status, SelectionSource = i.SelectionSource, DisplayOrder = i.DisplayOrder })
            .ToListAsync()).OrderBy(i => i.Id, StringComparer.Ordinal).ToLookup(i => i.OrderId);
        var sampleIds = scoped.Where(t => t.SampleId != null).Select(t => t.SampleId);
        var samples = await _db.Samples.AsNoTracking().Where(s => sampleIds.Contains(s.Id))
            .Select(s => new LabOrderSample { Id = s.Id, OrderId = s.OrderId, Barcode = s.Barcode, CollectedAt = s.CollectedAt, ReceivedAt = s.ReceivedAt }).ToDictionaryAsync(s => s.Id);
        var analyzers = await _db.Analyzers.AsNoTracking().ToDictionaryAsync(a => a.Id);
        var profiles = await _db.Profiles.AsNoTracking().ToDictionaryAsync(p => p.Id);
        var tests = await _db.Tests.AsNoTracking().ToDictionaryAsync(d => d.Id);

        foreach (var o in orders.Values)
        {
            o.Patient = patients.GetValueOrDefault(o.PatientId);
            o.Department = o.DepartmentId != null ? departments.GetValueOrDefault(o.DepartmentId) : null;
            o.Items = items[o.Id].ToList();
        }
        foreach (var t in list)
        {
            t.Order = orders.GetValueOrDefault(t.OrderId);
            t.Sample = t.SampleId != null ? samples.GetValueOrDefault(t.SampleId) : null;
            t.Profile = t.ProfileId != null ? profiles.GetValueOrDefault(t.ProfileId) : null;
            t.Test = tests.GetValueOrDefault(t.TestId);
            t.AssignedAnalyzer = t.AssignedAnalyzerId != null ? analyzers.GetValueOrDefault(t.AssignedAnalyzerId) : null;
            if (t.Result is { } r) r.Analyzer = r.AnalyzerId != null ? analyzers.GetValueOrDefault(r.AnalyzerId) : null;
        }
        if (!string.IsNullOrWhiteSpace(f.Source)) list = list.Where(t => ReferralSources.Of(t.Order!) == f.Source.ToUpperInvariant()).ToList();
        return list;
    }

    internal static string DisplayTestName(string? name, string code)
    {
        if (string.IsNullOrWhiteSpace(name)) return code;
        var n = name.Trim();
        var tail = $"({code})";
        if (n.EndsWith(tail, StringComparison.OrdinalIgnoreCase) && n.Length > tail.Length) n = n[..^tail.Length].TrimEnd();
        return n.Length == 0 ? code : n;
    }

    private static string? ServiceOf(LabOrderTest t) => t.Order!.Items.FirstOrDefault(i => i.Id == t.OrderItemId)?.InterventionCode;
    private static string ServiceName(LabOrderTest t) => t.Order!.Items.FirstOrDefault(i => i.Id == t.OrderItemId)?.InterventionName ?? t.Profile?.Name ?? t.TestName;
    private static string? Performer(LabOrderTest t) => t.Result?.AnalyzerId ?? t.AssignedAnalyzerId;

    private static object Row(LabOrderTest t, int? position = null) => new
    {
        position, orderTestId = t.Id, t.OrderId, orderNumber = t.Order!.OrderNumber, barcode = t.Sample?.Barcode, patientId = t.Order.PatientId, patientName = ConfidentialPolicy.PrintedPatientName(t.Order),
        source = ReferralSources.Of(t.Order), sourceLabel = ReferralSources.Label(ReferralSources.Of(t.Order)), packageCode = t.Order.PackageCode, department = t.Order.RequestingDepartmentName ?? t.Order.Department?.Name,
        bed = RoutingService.Bed(t.Order), service = ServiceName(t), serviceCode = ServiceOf(t), t.TestCode, t.TestName, t.Status, view = ViewStatus(t), viewLabel = ViewStatusLabels[ViewStatus(t)],
        analyzerId = Performer(t), analyzer = t.Result?.Analyzer?.Name ?? t.AssignedAnalyzer?.Name, t.RoutedBy, manual = t.RoutedBy == "MANUAL", isCito = t.Order.IsUrgentCito,
        // FR-GAP-004: у робочих звітах конфіденційні значення не показуються (масовий канал)
        value = t.Result == null ? null : ConfidentialPolicy.IsConfidential(t) ? ConfidentialPolicy.Masked : DtoMapper.FormatValue(t.Result.NumericValue, t.Result.StringValue, 2),
        flag = ConfidentialPolicy.IsConfidential(t) ? null : t.Result?.Flag, isConfidential = ConfidentialPolicy.IsConfidential(t)
    };

    public async Task<object> SummaryAsync(WorkFilter f)
    {
        var tests = await LoadAsync(f);
        var s = await _routing.SnapshotAsync();
        var testNames = (await _db.Tests.AsNoTracking().Select(t => new { t.Code, t.Name }).ToListAsync()).GroupBy(t => t.Code).ToDictionary(g => g.Key, g => g.First().Name);
        return new
        {
            analyzers = s.Analyzers.Values.OrderBy(a => a.Kind == AnalyzerKinds.Manual).ThenBy(a => a.Location).ThenBy(a => a.Name).Select(a =>
            {
                var mine = tests.Where(t => Performer(t) == a.Id).ToList();
                return new
                {
                    a.Id, a.Name, a.Kind, a.Location, a.IsOnline, longOffline = s.IsLongOffline(a), a.ServiceStatus, a.AvgTatMinutes, lastError = a.LastError,
                    lockouts = s.Lockouts.Where(l => l.AnalyzerId == a.Id).Select(l => l.TestCode).ToList(),
                    lockoutNames = s.Lockouts.Where(l => l.AnalyzerId == a.Id).Select(l => l.TestCode == null ? "усі показники" : DisplayTestName(testNames.TryGetValue(l.TestCode, out var tn) ? tn : null, l.TestCode)).Distinct().ToList(),
                    queue = mine.Count(t => ViewStatus(t) == "queue"), inAnalysis = mine.Count(t => ViewStatus(t) == "run"), results = mine.Count(t => ViewStatus(t) == "res"),
                    cito = mine.Count(t => t.Order!.IsUrgentCito && ViewStatus(t) is "queue" or "run")
                };
            }),
            noEquipment = tests.Count(t => ViewStatus(t) == "none"),
            patients = tests.Select(t => t.Order!.PatientId).Distinct().Count(),
            services = tests.Select(t => ServiceOf(t) ?? t.Profile?.Code).Distinct().Count(),
            total = tests.Count
        };
    }

    public async Task<object> ByAnalyzerAsync(string analyzerId, WorkFilter f)
    {
        var tests = await LoadAsync(f);
        var mine = analyzerId == "none" ? tests.Where(t => ViewStatus(t) == "none").ToList() : tests.Where(t => Performer(t) == analyzerId).ToList();
        var ordered = mine.OrderBy(t => ViewStatus(t) switch { "run" => 0, "queue" => 1, "res" => 2, _ => 3 }).ThenByDescending(t => t.Order!.IsUrgentCito)
            .ThenBy(t => t.Order!.PlannedCollectionAt ?? t.Order.OrderDatetime).ThenBy(t => t.Sample?.ReceivedAt).ThenBy(t => t.DisplayOrder).ToList();
        var a = analyzerId == "none" ? null : await _db.Analyzers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == analyzerId);
        return new { analyzerId, analyzer = a?.Name ?? "Без обладнання", a?.Kind, a?.Location, total = ordered.Count, items = ordered.Select((t, i) => Row(t, i + 1)) };
    }

    public async Task<object> PatientsAsync(WorkFilter f)
    {
        var tests = await LoadAsync(f);
        if (f.Status != "all")
        {
            var orderIds = tests.Select(t => t.OrderId).ToHashSet();
            tests = (await LoadAsync(WithStatus(f, "all"))).Where(t => orderIds.Contains(t.OrderId)).ToList();
        }
        return tests.GroupBy(t => t.Order!.PatientId).Select(g => new
        {
            patientId = g.Key, patientName = ConfidentialPolicy.PrintedPatientName(g.First().Order), orders = g.Select(t => t.OrderId).Distinct().Count(), total = g.Count(t => t.Status != OrderTestStatuses.Rejected), done = g.Count(t => ViewStatus(t) == "ver"),
            cito = g.Any(t => t.Order!.IsUrgentCito), sources = g.Select(t => ReferralSources.Of(t.Order!)).Distinct(), department = g.Select(t => t.Order!.RequestingDepartmentName).FirstOrDefault(d => d != null)
        }).OrderByDescending(x => x.cito).ThenBy(x => x.patientName);
    }

    public async Task<object> ByPatientAsync(string patientId, WorkFilter f)
    {
        f.Status ??= "all";
        var tests = (await LoadAsync(f)).Where(t => t.Order!.PatientId == patientId).ToList();
        var patient = await _db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == patientId) ?? throw NotFoundException.For("Пацієнт", patientId);
        return new
        {
            patientId, patientName = patient.Caption, ageGender = DtoMapper.AgeGender(patient, DateTime.UtcNow),
            orders = tests.GroupBy(t => t.OrderId).Select(g => g.First().Order!).OrderByDescending(o => o.OrderDatetime).Select(o => new
            {
                orderId = o.Id, o.OrderNumber, o.OrderDatetime, source = ReferralSources.Of(o), sourceLabel = ReferralSources.Label(ReferralSources.Of(o)), o.PackageCode, o.PackageName, isCito = o.IsUrgentCito,
                department = o.RequestingDepartmentName ?? o.Department?.Name, bed = RoutingService.Bed(o), o.Status,
                services = tests.Where(t => t.OrderId == o.Id).GroupBy(ServiceName).Select(sg => new
                {
                    service = sg.Key, done = sg.Count(t => ViewStatus(t) == "ver"), total = sg.Count(),
                    tests = sg.OrderBy(t => t.DisplayOrder).Select(t => Row(t))
                })
            })
        };
    }

    public async Task<object> ServicesAsync(WorkFilter f)
    {
        var tests = await LoadAsync(f);
        return tests.GroupBy(t => ServiceOf(t) ?? t.Profile?.Code ?? t.TestCode).Select(g => new
        {
            serviceCode = g.Key, service = ServiceName(g.First()), referrals = g.Select(t => t.OrderId).Distinct().Count(), indicators = g.Count(),
            done = g.Count(t => ViewStatus(t) == "ver"), noEquipment = g.Count(t => ViewStatus(t) == "none"),
            byAnalyzer = g.GroupBy(t => t.Result?.Analyzer?.Name ?? t.AssignedAnalyzer?.Name ?? "—").Select(x => new { analyzer = x.Key, count = x.Count() })
        }).OrderByDescending(x => x.indicators);
    }

    public async Task<object> ByServiceAsync(string serviceCode, WorkFilter f)
    {
        var tests = (await LoadAsync(f)).Where(t => (ServiceOf(t) ?? t.Profile?.Code ?? t.TestCode) == serviceCode).ToList();
        var orderIds = tests.Select(t => t.OrderId).Distinct().ToList();
        var items = await _db.OrderItems.AsNoTracking().Include(i => i.Indicators).Where(i => orderIds.Contains(i.OrderId) && i.InterventionCode == serviceCode).ToListAsync();
        var columns = items.SelectMany(i => i.Indicators.Select(x => x.TestCode)).Concat(tests.Select(t => t.TestCode)).Distinct()
            .OrderBy(c => tests.Where(t => t.TestCode == c).Select(t => (int?)t.DisplayOrder).Min() ?? int.MaxValue).ThenBy(c => c, StringComparer.Ordinal).ToList();
        return new
        {
            serviceCode, service = tests.Select(ServiceName).FirstOrDefault() ?? serviceCode, columns,
            rows = tests.GroupBy(t => t.OrderId).Select(g =>
            {
                var o = g.First().Order!;
                var item = items.FirstOrDefault(i => i.OrderId == o.Id);
                return new
                {
                    orderId = o.Id, o.OrderNumber, patientName = ConfidentialPolicy.PrintedPatientName(o), source = ReferralSources.Of(o), isCito = o.IsUrgentCito,
                    cells = columns.ToDictionary(c => c, c =>
                    {
                        var t = g.FirstOrDefault(x => x.TestCode == c);
                        if (t == null) return (object)new { notOrdered = item?.Indicators.Any(x => x.TestCode == c && !x.IsSelected) ?? true };
                        return new { notOrdered = false, analyzer = t.Result?.Analyzer?.Name ?? t.AssignedAnalyzer?.Name, view = ViewStatus(t), t.Status };
                    })
                };
            })
        };
    }

    public async Task<byte[]> ExportAsync(string view, string? key, WorkFilter f)
    {
        var tests = await LoadAsync(f);
        if (view == "analyzer" && key != null) tests = key == "none" ? tests.Where(t => ViewStatus(t) == "none").ToList() : tests.Where(t => Performer(t) == key).ToList();
        if (view == "patient" && key != null) tests = tests.Where(t => t.Order!.PatientId == key).ToList();
        if (view == "service" && key != null) tests = tests.Where(t => (ServiceOf(t) ?? t.Profile?.Code ?? t.TestCode) == key).ToList();
        var table = new ReportTable
        {
            Title = "Робота за направленнями",
            Columns = new() { new("order", "Замовлення"), new("barcode", "Штрихкод"), new("patient", "Пацієнт"), new("source", "Джерело"), new("package", "Пакет"), new("department", "Відділення"),
                new("service", "Дослідження"), new("test", "Показник"), new("analyzer", "Прилад"), new("status", "Статус"), new("cito", "Терміново") },
            Rows = tests.Select(t => new Dictionary<string, object?>
            {
                ["order"] = t.Order!.OrderNumber, ["barcode"] = t.Sample?.Barcode, ["patient"] = t.Order.Patient?.Caption, ["source"] = ReferralSources.Label(ReferralSources.Of(t.Order)),
                ["package"] = t.Order.PackageCode, ["department"] = t.Order.RequestingDepartmentName ?? t.Order.Department?.Name, ["service"] = ServiceName(t), ["test"] = t.TestCode,
                ["analyzer"] = t.Result?.Analyzer?.Name ?? t.AssignedAnalyzer?.Name, ["status"] = ViewStatusLabels[ViewStatus(t)], ["cito"] = t.Order.IsUrgentCito ? "так" : ""
            }).ToList()
        };
        return Xlsx(table);
    }

    public static readonly (string Type, string Title, string Release)[] Catalog =
    {
        ("cumulative", "Кумулятивний звіт пацієнта", "R1.2"), ("load", "Навантаження аналізаторів", "R1.2"), ("sources", "Направлення за джерелами", "R1.2"),
        ("indicators", "Використання показників у послугах", "R1.2"), ("tat", "Терміни виконання за дослідженнями й аналізаторами", "R1.2"), ("distribution", "Розподіл і перенаправлення", "R1.2"),
        ("unperformed", "Невиконані показники", "R1.2"), ("packages", "Пакети послуг", "R1.2"),
        ("workload", "Навантаження: секції та послуги", "R1.3"), ("departments", "Навантаження: відділення-замовники", "R1.3"), ("critical", "Критичні значення", "R1.3"),
        ("cito", "Термінові (CITO) за місяцями", "R1.3"), ("rejections", "Відмови та відхилення зразків", "R1.3"), ("management", "Зведення для керівництва", "R1.3"),
        ("critical-notify", "Критичні значення: час до повідомлення та ескалації за відділеннями", "W-reports"),
        ("quality-finance", "Якість і виручка з порівнянням із попереднім місяцем", "W-reports"),
        ("nszu", "Звітність НСЗУ за пакетами медичних гарантій", "W-reports"),
        ("moh-volume", "Форма МОЗ-Л1: обсяги лабораторних досліджень за підрозділами та групами показників", "W3"),
        ("moh-period", "Форма МОЗ-Л2: лабораторні дослідження за період (помісячно, за підрозділами)", "W3"),
        ("moh-payer", "Форма МОЗ-Л3: зведення за контрагентом", "W3")
    };

    private static readonly Dictionary<string, string> Descriptions = new()
    {
        ["cumulative"] = "Динаміка результатів пацієнта в одній таблиці", ["load"] = "Скільки тестів виконав кожен аналізатор і скільки в черзі",
        ["sources"] = "Направлення за джерелами: стаціонар, поліклініка, ЄСОЗ, партнери", ["indicators"] = "Які показники входять до замовлених послуг",
        ["tat"] = "Час від приймання проби до результату", ["distribution"] = "Куди направлено тести і які перенаправлено вручну",
        ["unperformed"] = "Показники, що ще не виконано", ["packages"] = "Склад і виконання пакетів послуг",
        ["workload"] = "Скільки направлень і показників по кожній секції та послузі", ["departments"] = "Звідки надходять направлення: відділення, частка термінових",
        ["critical"] = "Показники з критичними результатами і чи повідомлено лікаря", ["cito"] = "Частка термінових і час їх виконання по місяцях",
        ["rejections"] = "Відхилені проби й скасовані направлення за причинами", ["management"] = "Ключові показники лабораторії по місяцях і за період",
        ["critical-notify"] = "Скільки хвилин минає від критичного значення до повідомлення лікаря; ескалації за відділеннями",
        ["quality-finance"] = "Контроль якості та виручка за період у порівнянні з попереднім місяцем",
        ["nszu"] = "Направлення за пакетами МГ для звітності перед НСЗУ",
        ["moh-volume"] = "Типова форма зовнішньої звітності: обсяги досліджень за підрозділами й групами показників",
        ["moh-period"] = "Типова форма зовнішньої звітності: показники за період помісячно та за підрозділами",
        ["moh-payer"] = "Типова форма зовнішньої звітності: зведення за контрагентом (платником)"
    };

    /// <summary>Каталог звітів; звіти, закриті правами доступу (FR-TND-014), співробітнику не показуються.</summary>
    public async Task<object> ListAsync()
    {
        var visible = new List<(string Type, string Title, string Release)>();
        foreach (var c in Catalog) if (await _access.CanReportAsync(c.Type)) visible.Add(c);
        return visible.Select(c => new { type = c.Type, title = c.Title, description = Descriptions.GetValueOrDefault(c.Type, ""), release = c.Release }).ToList();
    }

    private async Task LogRunAsync(string type, object parameters, string format, int rows, string? patientId = null)
    {
        _db.ReportRuns.Add(new LabReportRun { ReportType = type, ParamsJson = JsonSerializer.Serialize(parameters, RunParamsJson), PatientId = patientId, RunBy = _current.EmployeeId, Format = format, Rows = rows });
        if (patientId != null) _audit.Log("REPORT_ACCESS", "ord_patient", patientId, null, new { type, format });
        await _db.SaveChangesAsync();
    }

    private static double? Median(IEnumerable<double> xs) => Percentile(xs, 0.5);
    private static double? Percentile(IEnumerable<double> xs, double p)
    {
        var a = xs.OrderBy(x => x).ToArray();
        if (a.Length == 0) return null;
        var idx = (int)Math.Ceiling(p * a.Length) - 1;
        return Math.Round(a[Math.Clamp(idx, 0, a.Length - 1)], 1);
    }
    private static double? TatMinutes(LabOrderTest t)
    {
        var start = t.Sample?.ReceivedAt ?? t.Sample?.CollectedAt;
        var end = t.Result?.EnteredAt;
        return start.HasValue && end.HasValue && end > start ? (end.Value - start.Value).TotalMinutes : null;
    }

    /// <summary>TAT за виробничим календарем (FR-GAP-053): вихідні й свята не рахуються; для CITO — календарний час.</summary>
    internal static double? WorkingTatMinutes(LabOrderTest t, ReadyDatePlanner.Context ready)
    {
        var start = t.Sample?.ReceivedAt ?? t.Sample?.CollectedAt;
        var end = t.Result?.EnteredAt;
        if (!start.HasValue || !end.HasValue || end <= start) return null;
        return t.Order?.IsUrgentCito == true || ready.Calendar == null ? (end.Value - start.Value).TotalMinutes : ready.Calendar.WorkingMinutesBetween(start.Value, end.Value, ready.Zone);
    }

    public async Task<ReportTable> BuildAsync(string type, WorkFilter f, string format = "json")
    {
        f.Status ??= "all";
        f.From ??= DateTime.UtcNow.Date.AddDays(-30);
        NormalizePeriod(f);
        f.To ??= DateTime.UtcNow;
        if (ManagementTypes.Contains(type))
        {
            _zone = LabClock.Zone(await _db.Tenants.AsNoTracking().Where(t => t.Id == _db.CurrentTenantId).Select(t => t.TimeZone).FirstOrDefaultAsync());
            var mt = await BuildManagementAsync(type, f);
            mt.Type = type;
            mt.Title = Catalog.First(c => c.Type == type).Title + $" · {f.From:dd.MM.yyyy}–{f.To:dd.MM.yyyy}";
            await DeIdentifyAsync(mt);
            await LogRunAsync(type, f, format, mt.Rows.Count);
            return mt;
        }
        var tests = await LoadAsync(f, includeCancelled: type == "unperformed");
        if (!string.IsNullOrWhiteSpace(f.AnalyzerId)) tests = tests.Where(t => Performer(t) == f.AnalyzerId).ToList();
        var analyzers = await _db.Analyzers.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Name);
        ReportTable table = type switch
        {
            "load" => await LoadReportAsync(tests, analyzers, f),
            "sources" => SourcesReport(tests),
            "indicators" => await IndicatorsReportAsync(tests),
            "tat" => TatReport(tests, analyzers, await ReadyDatePlanner.LoadContextAsync(_db)),
            "distribution" => await DistributionReportAsync(tests, analyzers, f),
            "unperformed" => UnperformedReport(tests),
            "packages" => PackagesReport(tests),
            _ => throw new NotFoundException($"Звіт '{type}' не знайдено")
        };
        table.Type = type;
        table.Title = Catalog.First(c => c.Type == type).Title + $" · {f.From:dd.MM.yyyy}–{f.To:dd.MM.yyyy}";
        await DeIdentifyAsync(table);
        await LogRunAsync(type, f, format, table.Rows.Count);
        return table;
    }

    /// <summary>
    /// FR-GAP-004.7: у звітах обсягів, термінів і фінансів для ролей без права ConfidentialResultsRead конфіденційні дослідження показуються знеособлено
    /// («Конфіденційне дослідження»), а не за кодом і назвою; кількості й суми в агрегатах зберігаються.
    /// </summary>
    private async Task DeIdentifyAsync(ReportTable t)
    {
        if (_policy.Can(nameof(Data.Helpers.ApplicationOperations.ConfidentialResultsRead))) return;
        var conf = await _db.Tests.AsNoTracking().Where(d => d.IsConfidential).Select(d => new { d.Code, d.Name }).ToListAsync();
        var profiles = await _db.Profiles.AsNoTracking().Where(p => p.IsConfidential).Select(p => p.Name).ToListAsync();
        if (conf.Count == 0 && profiles.Count == 0) return;
        var codes = conf.Select(c => c.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names = conf.Select(c => c.Name).Concat(profiles).Where(n => !string.IsNullOrWhiteSpace(n)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var hit = false;
        foreach (var r in t.Rows)
            foreach (var k in r.Keys.ToList())
                if (r[k] is string sv && (codes.Contains(sv) || names.Contains(sv) || names.Any(n => sv.StartsWith(n + " ", StringComparison.OrdinalIgnoreCase))))
                { r[k] = codes.Contains(sv) ? "***" : "Конфіденційне дослідження"; hit = true; }
        if (hit) t.Note = (t.Note == null ? "" : t.Note + ". ") + "Конфіденційні дослідження знеособлено (немає права на перегляд).";
    }

    internal static double LockoutHours(IEnumerable<LabAnalyzerLockout> lockouts, string analyzerId, WorkFilter f)
    {
        var now = DateTime.UtcNow;
        var periodEnd = f.To.HasValue && f.To.Value < now ? f.To.Value : now;
        var periodStart = f.From ?? DateTime.MinValue;
        double total = 0;
        foreach (var l in lockouts.Where(x => x.AnalyzerId == analyzerId))
        {
            var from = l.StartedAt > periodStart ? l.StartedAt : periodStart;
            var to = l.ResolvedAt.HasValue && l.ResolvedAt.Value < periodEnd ? l.ResolvedAt.Value : periodEnd;
            if (to > from) total += (to - from).TotalHours;
        }
        return Math.Round(total, 1);
    }

    private async Task<ReportTable> LoadReportAsync(List<LabOrderTest> tests, Dictionary<string, string> analyzers, WorkFilter f)
    {
        var lockouts = await _db.Lockouts.AsNoTracking().Where(l => l.StartedAt <= f.To && (l.ResolvedAt == null || l.ResolvedAt >= f.From)).ToListAsync();
        var queue = (await _routing.SnapshotAsync()).Queue;
        var rows = tests.Where(t => Performer(t) != null && t.Status != OrderTestStatuses.Rejected).GroupBy(t => Performer(t)!).Select(g => new Dictionary<string, object?>
        {
            ["analyzerId"] = g.Key, ["analyzer"] = analyzers.GetValueOrDefault(g.Key, g.Key), ["tests"] = g.Count(), ["cito"] = g.Count(t => t.Order!.IsUrgentCito),
            ["inpatient"] = g.Count(t => ReferralSources.Of(t.Order!) == ReferralSources.Inpatient), ["polyclinic"] = g.Count(t => ReferralSources.Of(t.Order!) == ReferralSources.Polyclinic),
            ["ehealth"] = g.Count(t => ReferralSources.Of(t.Order!) == ReferralSources.Ehealth), ["reruns"] = g.Count(t => (t.Result?.Version ?? 1) > 1 || t.Status == OrderTestStatuses.Rerun),
            ["manual"] = g.Count(t => t.RoutedBy == "MANUAL"), ["tatMedian"] = Median(g.Select(TatMinutes).Where(x => x.HasValue).Select(x => x!.Value)),
            ["lockoutHours"] = LockoutHours(lockouts, g.Key, f),
            ["queueNow"] = queue.GetValueOrDefault(g.Key)
        }).ToList();
        foreach (var aid in lockouts.Select(l => l.AnalyzerId).Distinct())
        {
            if (aid == null || rows.Any(r => Equals(r["analyzerId"], aid))) continue;
            rows.Add(new Dictionary<string, object?>
            {
                ["analyzerId"] = aid, ["analyzer"] = analyzers.GetValueOrDefault(aid, aid), ["tests"] = 0, ["cito"] = 0, ["inpatient"] = 0, ["polyclinic"] = 0, ["ehealth"] = 0, ["reruns"] = 0, ["manual"] = 0,
                ["tatMedian"] = null, ["lockoutHours"] = LockoutHours(lockouts, aid, f), ["queueNow"] = queue.GetValueOrDefault(aid)
            });
        }
        rows = rows.OrderByDescending(r => (int)r["tests"]!).ThenByDescending(r => (double)r["lockoutHours"]!).ToList();
        return new ReportTable
        {
            Columns = new() { new("analyzer", "Аналізатор"), new("tests", "Тестів", true), new("cito", "Термінових", true), new("inpatient", "Стаціонар", true), new("polyclinic", "Поліклініка", true),
                new("ehealth", "ЄСОЗ", true), new("reruns", "Повтори", true), new("manual", "Перенаправлено вручну", true), new("tatMedian", "Термін виконання (медіана), хв", true), new("lockoutHours", "Блокування, год", true), new("queueNow", "У черзі зараз", true) },
            Rows = rows, Note = "Тести рахуються за фактичним виконавцем з урахуванням перенаправлень"
        };
    }

    private static ReportTable SourcesReport(List<LabOrderTest> tests)
    {
        var rows = tests.GroupBy(t => ReferralSources.Of(t.Order!)).Select(g =>
        {
            var items = g.SelectMany(t => t.Order!.Items).Where(i => i.Status != "CANCELLED").DistinctBy(i => i.Id).ToList();
            return new Dictionary<string, object?>
            {
                ["source"] = ReferralSources.Label(g.Key), ["referrals"] = g.Select(t => t.OrderId).Distinct().Count(), ["packages"] = g.Where(t => t.Order!.PackageCode != null).Select(t => t.OrderId).Distinct().Count(),
                ["services"] = items.Count > 0 ? items.Count : g.Select(t => (t.OrderId, t.ProfileId)).Distinct().Count(), ["ordered"] = g.Count(t => t.Status != OrderTestStatuses.Rejected),
                ["performed"] = g.Count(t => ViewStatus(t) == "ver"), ["noIndicators"] = items.Count(i => i.SelectionSource is SelectionSources.Registrar or SelectionSources.LabDoctor),
                ["perService"] = items.Count == 0 ? null : Math.Round((double)g.Count(t => t.OrderItemId != null) / items.Count, 1)
            };
        }).OrderByDescending(r => r["referrals"]).ToList();
        return new ReportTable
        {
            Columns = new() { new("source", "Джерело"), new("referrals", "Направлень", true), new("packages", "З них пакетів", true), new("services", "Послуг", true), new("ordered", "Показників замовлено", true),
                new("performed", "Виконано", true), new("noIndicators", "Без переданих показників", true), new("perService", "Показників на послугу", true) },
            Rows = rows
        };
    }

    private async Task<ReportTable> IndicatorsReportAsync(List<LabOrderTest> tests)
    {
        var orderIds = tests.Select(t => t.OrderId).Distinct().ToList();
        var items = await _db.OrderItems.AsNoTracking().Include(i => i.Indicators).Where(i => orderIds.Contains(i.OrderId) && i.Status != "NEEDS_SELECTION" && i.Status != "UNMAPPED" && i.Status != "CANCELLED").ToListAsync();
        var analyzers = tests.Where(t => Performer(t) != null).GroupBy(t => t.TestCode).ToDictionary(g => g.Key, g => string.Join(", ", g.Select(t => t.Result?.Analyzer?.Name ?? t.AssignedAnalyzer?.Name).Distinct()));
        var rows = items.GroupBy(i => (i.InterventionCode, i.InterventionName)).SelectMany(g => g.SelectMany(i => i.Indicators).GroupBy(x => x.TestCode).Select(x => new Dictionary<string, object?>
        {
            ["service"] = g.Key.InterventionName, ["indicator"] = x.Key, ["selected"] = x.Count(y => y.IsSelected), ["items"] = g.Count(),
            ["share"] = Math.Round(100.0 * x.Count(y => y.IsSelected) / Math.Max(1, g.Count()), 1), ["required"] = x.Any(y => y.IsRequired) ? "так" : "", ["analyzers"] = analyzers.GetValueOrDefault(x.Key)
        })).OrderBy(r => r["service"]).ThenByDescending(r => r["selected"]).ToList();
        return new ReportTable
        {
            Columns = new() { new("service", "Послуга ЄСОЗ"), new("indicator", "Показник"), new("selected", "Обрано разів", true), new("items", "Позицій послуги", true), new("share", "Частка, %", true), new("required", "Обов'язковий"), new("analyzers", "Прилади") },
            Rows = rows, Note = "Для налаштування типового набору й закупівлі реагентів"
        };
    }

    private static ReportTable TatReport(List<LabOrderTest> tests, Dictionary<string, string> analyzers, ReadyDatePlanner.Context ready)
    {
        var rows = tests.Where(t => TatMinutes(t).HasValue).GroupBy(t => (Service: t.Profile?.Name ?? t.TestName, Analyzer: Performer(t))).Select(g =>
        {
            var plan = g.Where(t => !t.Order!.IsUrgentCito).Select(t => TatMinutes(t)!.Value).ToList();
            var cito = g.Where(t => t.Order!.IsUrgentCito).Select(t => TatMinutes(t)!.Value).ToList();
            var norm = (g.First().Profile?.TurnaroundHours ?? 24) * 60.0;
            return new Dictionary<string, object?>
            {
                ["service"] = g.Key.Service, ["analyzer"] = g.Key.Analyzer == null ? "—" : analyzers.GetValueOrDefault(g.Key.Analyzer, g.Key.Analyzer), ["tests"] = g.Count(),
                ["p50"] = Median(plan), ["p90"] = Percentile(plan, 0.9), ["citoP50"] = Median(cito),
                ["inNorm"] = Math.Round(100.0 * g.Count(t => WorkingTatMinutes(t, ready) <= (t.Order!.IsUrgentCito ? 60 : norm)) / g.Count(), 1)
            };
        }).OrderBy(r => r["service"]).ToList();
        return new ReportTable
        {
            Columns = new() { new("service", "Дослідження"), new("analyzer", "Аналізатор"), new("tests", "Тестів", true), new("p50", "Медіана (планові), хв", true), new("p90", "90-й процентиль (планові), хв", true),
                new("citoP50", "Медіана термінових, хв", true), new("inNorm", "У нормативі, %", true) },
            Rows = rows, Note = "Час виконання — від приймання проби до результату; «у нормативі» — за виробничим календарем (вихідні й свята не рахуються)"
        };
    }

    private async Task<ReportTable> DistributionReportAsync(List<LabOrderTest> tests, Dictionary<string, string> analyzers, WorkFilter f)
    {
        var orders = tests.Select(t => t.Order!).DistinctBy(o => o.Id).Where(o => o.MisReferralId != null).ToList();
        var confirm = orders.Where(o => o.DistributedAt.HasValue).Select(o => (o.DistributedAt!.Value - o.CreatedOn).TotalMinutes).Where(x => x >= 0).ToList();
        var testIds = tests.Select(t => t.Id).ToHashSet();
        var log = (await _db.RoutingLog.AsNoTracking().Where(l => l.At >= f.From && l.At <= f.To && (l.Event == RoutingEvents.Change || l.Event == RoutingEvents.Reroute)).ToListAsync())
            .Where(l => testIds.Contains(l.OrderTestId)).ToList();
        var settings = await _db.Settings.AsNoTracking().FirstOrDefaultAsync() ?? new LabSettings();
        var rows = log.GroupBy(l => (l.Event, Reason: l.Reason ?? "—", To: l.AnalyzerId)).Select(g => new Dictionary<string, object?>
        {
            ["event"] = g.Key.Event == RoutingEvents.Change ? "Зміна при розподілі" : "Перенаправлення", ["reason"] = g.Key.Reason,
            ["analyzer"] = g.Key.To == null ? "—" : analyzers.GetValueOrDefault(g.Key.To, g.Key.To), ["count"] = g.Count()
        }).OrderByDescending(r => r["count"]).ToList();
        var routed = tests.Count(t => t.RoutedBy != null);
        return new ReportTable
        {
            Columns = new() { new("event", "Подія"), new("reason", "Причина"), new("analyzer", "На прилад"), new("count", "Кількість", true) },
            Rows = rows,
            Totals = new()
            {
                ["referrals"] = orders.Count, ["confirmMedianMin"] = Median(confirm), ["inTargetPct"] = confirm.Count == 0 ? null : Math.Round(100.0 * confirm.Count(x => x <= settings.DistributionTargetMinutes) / confirm.Count, 1),
                ["manualSharePct"] = routed == 0 ? null : Math.Round(100.0 * tests.Count(t => t.RoutedBy == "MANUAL") / routed, 1), ["targetMinutes"] = settings.DistributionTargetMinutes
            },
            Note = $"Норматив «надходження → підтвердження розподілу» {settings.DistributionTargetMinutes} хв"
        };
    }

    private static ReportTable UnperformedReport(List<LabOrderTest> tests)
    {
        static string Reason(LabOrderTest t) =>
            t.Order!.Status == OrderStatuses.Cancelled ? "Скасування"
            : t.Status != OrderTestStatuses.Rejected ? "Без обладнання"
            : (t.RejectReason ?? "").Contains("скасовано", StringComparison.OrdinalIgnoreCase) ? "Скасування"
            : (t.RejectReason ?? "").Contains("проб", StringComparison.OrdinalIgnoreCase) || (t.RejectReason ?? "").Contains("гемоліз", StringComparison.OrdinalIgnoreCase) ? "Брак проби"
            : (t.RejectReason ?? "").Contains("знято", StringComparison.OrdinalIgnoreCase) ? "Знято лікарем" : "Відхилення";
        var rows = tests.Where(t => t.Order!.Status == OrderStatuses.Cancelled ? !OrderTestStatuses.VerifiedAny.Contains(t.Status) : t.Status == OrderTestStatuses.Rejected || ViewStatus(t) == "none")
            .GroupBy(t => (Reason: Reason(t), Service: ServiceName(t), Source: ReferralSources.Label(ReferralSources.Of(t.Order!)), Dept: t.Order!.RequestingDepartmentName ?? t.Order.Department?.Name ?? "—"))
            .Select(g => new Dictionary<string, object?> { ["reason"] = g.Key.Reason, ["service"] = g.Key.Service, ["source"] = g.Key.Source, ["department"] = g.Key.Dept, ["count"] = g.Count(), ["tests"] = string.Join(", ", g.Select(t => t.TestCode).Distinct()) })
            .OrderBy(r => r["reason"]).ThenByDescending(r => r["count"]).ToList();
        return new ReportTable
        {
            Columns = new() { new("reason", "Причина"), new("service", "Послуга"), new("source", "Джерело"), new("department", "Відділення"), new("count", "Показників", true), new("tests", "Коди") },
            Rows = rows
        };
    }

    private static ReportTable PackagesReport(List<LabOrderTest> tests)
    {
        var rows = tests.Where(t => t.Order!.PackageCode != null).GroupBy(t => (t.Order!.PackageCode, t.Order.PackageName)).Select(g =>
        {
            var orders = g.Select(t => t.Order!).DistinctBy(o => o.Id).ToList();
            return new Dictionary<string, object?>
            {
                ["package"] = g.Key.PackageCode, ["name"] = g.Key.PackageName, ["count"] = orders.Count, ["departments"] = string.Join(", ", orders.Select(o => o.RequestingDepartmentName).Where(d => d != null).Distinct()),
                ["changedPct"] = Math.Round(100.0 * orders.Count(o => o.PackageChangedByDoctor) / orders.Count, 1),
                ["completePct"] = Math.Round(100.0 * g.Count(t => ViewStatus(t) == "ver") / Math.Max(1, g.Count(t => t.Status != OrderTestStatuses.Rejected)), 1),
                ["revenue"] = orders.Sum(o => o.TotalPrice)
            };
        }).OrderByDescending(r => r["count"]).ToList();
        return new ReportTable
        {
            Columns = new() { new("package", "Код пакета"), new("name", "Пакет"), new("count", "Направлень", true), new("departments", "Відділення"), new("changedPct", "Змінено лікарем, %", true),
                new("completePct", "Повнота виконання, %", true), new("revenue", "Вартість, грн", true) },
            Rows = rows
        };
    }

    public static string Arrow(string? flag) => flag switch
    {
        ResultFlags.CritHigh => "↑↑", ResultFlags.CritLow => "↓↓", ResultFlags.High => "↑", ResultFlags.Low => "↓", _ => ""
    };

    public static string Num(double? v, int decimals) => v.HasValue ? v.Value.ToString("F" + Math.Clamp(decimals, 0, 4), Uk) : "";

    public async Task<object> CumulativeAsync(string patientId, DateTime? from, DateTime? to, string? group, bool abnormalOnly, string format = "json")
    {
        var patient = await _db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == patientId) ?? throw NotFoundException.For("Пацієнт", patientId);
        from ??= DateTime.UtcNow.Date.AddDays(-30);
        to ??= DateTime.UtcNow;
        var tests = await _db.OrderTests.AsNoTracking().Include(t => t.Order).ThenInclude(o => o!.Items).Include(t => t.Result).ThenInclude(r => r!.Analyzer).Include(t => t.Test).Include(t => t.Profile).Include(t => t.Sample)
            .Where(t => t.Order!.PatientId == patientId && t.Result != null && (t.Status == OrderTestStatuses.Verified || t.Status == OrderTestStatuses.AutoVerified || t.ReleasedAt != null)
                        && t.Order.OrderDatetime >= from && t.Order.OrderDatetime <= to)
            .ToListAsync();
        var byAnalyzer = group == "analyzer";
        var groups = tests.GroupBy(t => (Service: ServiceName(t), Analyzer: byAnalyzer ? t.Result!.Analyzer?.Name : null)).OrderBy(g => g.Key.Service).Select(g =>
        {
            var points = g.Select(t => (At: t.Sample?.CollectedAt ?? t.Order!.OrderDatetime, Analyzer: t.Result!.Analyzer?.Name ?? "—")).Distinct().OrderBy(p => p.At).ToList();
            var rows = g.GroupBy(t => t.TestCode).OrderBy(r => r.Min(t => t.DisplayOrder)).Select(r =>
            {
                var first = r.First();
                var values = points.Select(p => r.FirstOrDefault(t => (t.Sample?.CollectedAt ?? t.Order!.OrderDatetime) == p.At && (t.Result!.Analyzer?.Name ?? "—") == p.Analyzer)).ToList();
                return new
                {
                    code = r.Key, name = first.Test?.Name ?? first.TestName, unit = first.Test?.Unit ?? first.Result!.Unit,
                    reference = string.IsNullOrWhiteSpace(first.Result!.ReferenceDisplay) ? "не встановлено" : first.Result.ReferenceDisplay,
                    abnormal = r.Any(t => t.Result!.Flag != ResultFlags.Normal && t.Result.Flag != ResultFlags.None),
                    values = values.Select(t => t == null ? null : new
                    {
                        display = t.Result!.NumericValue.HasValue ? Num(t.Result.NumericValue, t.Test?.DecimalPlaces ?? 2) : t.Result.StringValue, flag = t.Result.Flag, arrow = Arrow(t.Result.Flag),
                        critical = ResultFlags.IsCritical(t.Result.Flag)
                    })
                };
            }).Where(r => !abnormalOnly || r.abnormal).ToList();
            return new { service = g.Key.Service, analyzer = g.Key.Analyzer, points = points.Select(p => new { at = p.At, p.Analyzer }), rows };
        }).Where(g => g.rows.Count > 0).ToList();
        var criticals = tests.Where(t => ResultFlags.IsCritical(t.Result!.Flag)).OrderBy(t => t.Result!.EnteredAt).Select(t => new
        {
            at = t.Sample?.CollectedAt ?? t.Order!.OrderDatetime, t.TestCode, name = t.Test?.Name ?? t.TestName, value = Num(t.Result!.NumericValue, t.Test?.DecimalPlaces ?? 2) + " " + (t.Test?.Unit ?? ""),
            arrow = Arrow(t.Result.Flag), analyzer = t.Result.Analyzer?.Name
        }).ToList();
        await LogRunAsync("cumulative", new { patientId, from, to, group, abnormalOnly }, format, groups.Sum(g => g.rows.Count), patientId);
        return new { patientId, patientName = patient.Caption, ageGender = DtoMapper.AgeGender(patient, DateTime.UtcNow), from, to, group = byAnalyzer ? "analyzer" : "service", abnormalOnly, groups, criticals };
    }

    public async Task<object> RebuildStatDailyAsync(DateTime from, DateTime to)
    {
        var f = new WorkFilter { Status = "all", From = from.Date, To = to.Date.AddDays(1) };
        var tests = await LoadAsync(f);
        var old = await _db.StatDaily.Where(s => s.Day >= f.From && s.Day < f.To).ToListAsync();
        _db.StatDaily.RemoveRange(old);
        var rows = tests.GroupBy(t => (Day: t.Order!.OrderDatetime.Date, Analyzer: Performer(t), t.ProfileId, t.TestCode, Source: ReferralSources.Of(t.Order), t.Order.PackageCode, t.Order.DepartmentId, t.Order.IsUrgentCito))
            .Select(g =>
            {
                var tats = g.Select(TatMinutes).Where(x => x.HasValue).Select(x => x!.Value).ToList();
                return new LabStatDaily
                {
                    Day = g.Key.Day, AnalyzerId = g.Key.Analyzer, ProfileId = g.Key.ProfileId, TestCode = g.Key.TestCode, Source = g.Key.Source, PackageCode = g.Key.PackageCode, DepartmentId = g.Key.DepartmentId,
                    IsCito = g.Key.IsUrgentCito, Tests = g.Count(t => t.Status != OrderTestStatuses.Rejected), Rejected = g.Count(t => t.Status == OrderTestStatuses.Rejected),
                    Reruns = g.Count(t => (t.Result?.Version ?? 1) > 1), TatP50 = Median(tats), TatP90 = Percentile(tats, 0.9)
                };
            }).ToList();
        _db.StatDaily.AddRange(rows);
        await _db.SaveChangesAsync();
        return new { from = f.From, to = f.To, rows = rows.Count };
    }

}
