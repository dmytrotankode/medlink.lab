using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Core.Preanalytics;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class MisReferralItemRequest
{
    public string InterventionCode { get; set; } = "";
    public List<string> Indicators { get; set; } = new();
    public string? Comment { get; set; }
    public string? EhealthServiceRequestId { get; set; }
}

public sealed class MisPackageRef
{
    public string Code { get; set; } = "";
    public string? Name { get; set; }
    public bool Cito { get; set; }
    public bool ChangedByDoctor { get; set; }
}

public sealed class MisReferralRequest
{
    public string? Type { get; set; }
    public PathologyReferralRequest? Pathology { get; set; }
    public string? MisReferralId { get; set; }
    public string? ReferralNumber { get; set; }
    public string Context { get; set; } = ReferralContexts.Inpatient;
    public string? Source { get; set; }
    public string PatientId { get; set; } = "";
    public string? HospitalizationId { get; set; }
    public string? Department { get; set; }
    public string? Ward { get; set; }
    public string? Room { get; set; }
    public string? Bed { get; set; }
    public string? DoctorId { get; set; }
    public string? DoctorName { get; set; }
    public string Priority { get; set; } = "ROUTINE";
    public DateTime? PlannedCollectionAt { get; set; }
    public string? Icd10 { get; set; }
    public string? ClinicalNotes { get; set; }
    public string? EhealthReferralNumber { get; set; }
    public string? PartnerName { get; set; }
    public MisPackageRef? Package { get; set; }
    public List<MisReferralItemRequest> Items { get; set; } = new();
    public DateTime? ReceivedAt { get; set; }
    /// <summary>Планове/повторюване призначення (FR-MIS-028): окреме замовлення на кожне виконання.</summary>
    public MisScheduleRequest? Schedule { get; set; }
    /// <summary>Лікар у МІС свідомо підтвердив повтор (напр. за місячним нагадуванням): перевірка дубліката за 24 год не відхиляє замовлення, а лише пишеться в аудит (FR-MIS-043).</summary>
    public bool DuplicateConfirmed { get; set; }
    /// <summary>Причина повтору (довільний текст, до 480 символів); для аудиту.</summary>
    public string? DuplicateReason { get; set; }
    /// <summary>Ідентифікатор нагадування МІС (напр. місячного), що спричинив повтор; для аудиту.</summary>
    public string? DuplicateReminderId { get; set; }
}

/// <summary>Розклад призначення (FR-MIS-028, FR-PKG-008): перше виконання, інтервал (год), кількість виконань.</summary>
public sealed class MisScheduleRequest
{
    /// <summary>Час першого виконання (UTC або з часовим поясом), напр. «щодня о 06:00» — перша дата о 06:00.</summary>
    public DateTime FirstAt { get; set; }
    /// <summary>Інтервал між виконаннями, год: 24 — щодня, 12 — «кожні 12 год».</summary>
    public int IntervalHours { get; set; } = 24;
    /// <summary>Кількість виконань (N діб при щоденному розкладі).</summary>
    public int Count { get; set; } = 1;
}

/// <summary>Ручний вибір послуги ЛІС для неспівставленої позиції (FR-MIS-023).</summary>
public sealed class ItemServiceRequest
{
    public string ProfileId { get; set; } = "";
    public List<string> Indicators { get; set; } = new();
    public string? Reason { get; set; }
}

public sealed class ItemIndicatorsRequest
{
    public List<string> Indicators { get; set; } = new();
    public string? SelectedBy { get; set; }
    public string? Reason { get; set; }
}

public sealed class DistributionChange
{
    public string? OrderTestId { get; set; }
    public string? ItemId { get; set; }
    public string? TestCode { get; set; }
    public string AnalyzerId { get; set; } = "";
    public string? Reason { get; set; }
    /// <summary>E1: прилад поза відповідністю «послуга ↔ прилад» (прив'язка нерозподіленого показника до конкретного приладу).</summary>
    public bool AllowAny { get; set; }
}

public sealed class NoEquipmentDecision
{
    public string OrderTestId { get; set; } = "";
    public string Action { get; set; } = "MANUAL";
    public string? PerformerId { get; set; }
    public string? Reason { get; set; }
}

public sealed class DistributionConfirmRequest
{
    public List<NoEquipmentDecision> NoEquipment { get; set; } = new();
    /// <summary>RN1: реєстраційні номери вручну / з фактичним часом для журналів направлення (решта — автоматично).</summary>
    public List<RegNumberInput> RegNumbers { get; set; } = new();
}

public sealed partial class MisReferralService
{
    public static readonly string[] PendingDistribution = { "PROPOSED", "NEEDS_SELECTION" };

    private readonly LisDbContext _db;
    private readonly OrderService _orders;
    private readonly TubePlanService _tubes;
    private readonly RoutingService _routing;
    private readonly MisCatalogService _catalog;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly INumeratorService _numerators;
    private readonly RegNumberService _regNumbers;

    public MisReferralService(LisDbContext db, OrderService orders, TubePlanService tubes, RoutingService routing, MisCatalogService catalog, IAuditService audit, ICurrentEmployee current, INumeratorService numerators, RegNumberService regNumbers)
    {
        _db = db; _orders = orders; _tubes = tubes; _routing = routing; _catalog = catalog; _audit = audit; _current = current; _numerators = numerators; _regNumbers = regNumbers;
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static LisException Problem(string code, string detail, int status = 422) => new(status, code switch
    {
        "intervention-unmapped" => "Інтервенцію не співставлено",
        "no-indicators-selected" => "Не обрано показників",
        "required-indicator-missing" => "Бракує обов'язкового показника",
        "unknown-indicator" => "Невідомий показник",
        "duplicate-referral" => "Направлення вже прийнято",
        "referral-in-progress" => "Направлення вже в роботі",
        _ => "Помилка направлення"
    }, detail) { Code = code };

    public static (List<ServiceIndicator> Selected, List<string> AutoAdded) Validate(LabInterventionMap map, List<ServiceIndicator> defs, IEnumerable<string> requested, string interventionCode)
    {
        if (map.IndicatorSelectionMode == SelectionModes.Fixed) return (defs, new());
        var codes = requested.Select(c => c.Trim().ToUpperInvariant()).Where(c => c != "").Distinct().ToList();
        var byCode = defs.ToDictionary(d => d.Test.Code.ToUpperInvariant());
        var unknown = codes.Where(c => !byCode.ContainsKey(c)).ToList();
        if (unknown.Count > 0) throw Problem("unknown-indicator", $"{interventionCode}: показники {string.Join(", ", unknown)} не входять до складу послуги");
        if (codes.Count < Math.Max(1, map.MinSelected)) throw Problem("no-indicators-selected", $"{interventionCode}: оберіть щонайменше {Math.Max(1, map.MinSelected)} показник(и)");
        var missing = defs.Where(d => d.IsRequired && !codes.Contains(d.Test.Code.ToUpperInvariant())).Select(d => d.Test.Code).ToList();
        if (missing.Count > 0) throw Problem("required-indicator-missing", $"{interventionCode}: обов'язкові показники не можна зняти — {string.Join(", ", missing)}");
        var selected = codes.Select(c => byCode[c]).ToList();
        var auto = new List<string>();
        foreach (var d in selected.ToList().Where(d => !string.IsNullOrWhiteSpace(d.Test.Formula)))
            foreach (var dep in defs.Where(x => x.Test.Code != d.Test.Code && System.Text.RegularExpressions.Regex.IsMatch(d.Test.Formula!, $@"\b{x.Test.Code}\b")))
                if (!selected.Contains(dep)) { selected.Add(dep); auto.Add(dep.Test.Code); }
        return (selected.OrderBy(s => s.DisplayOrder).ToList(), auto);
    }

    public async Task<object> CreateAsync(MisReferralRequest req)
    {
        if (!ReferralContexts.All.Contains(req.Context)) throw ValidationException.Field("context", "Контур: AMBULATORY або INPATIENT");
        if (req.Items.Count == 0) throw ValidationException.Field("items", "Направлення має містити хоча б одну позицію");
        if (!await _db.Patients.AnyAsync(p => p.Id == req.PatientId)) throw NotFoundException.For("Пацієнт", req.PatientId);
        if (!string.IsNullOrWhiteSpace(req.MisReferralId) && !Guid.TryParse(req.MisReferralId, out _)) throw ValidationException.Field("misReferralId", "Ідентифікатор направлення МІС має бути GUID");
        if (!string.IsNullOrWhiteSpace(req.HospitalizationId) && !Guid.TryParse(req.HospitalizationId, out _)) throw ValidationException.Field("hospitalizationId", "Ідентифікатор госпіталізації МІС має бути GUID");
        if (!string.IsNullOrWhiteSpace(req.MisReferralId) && await _db.Orders.AnyAsync(o => o.MisReferralId == req.MisReferralId && o.Status != OrderStatuses.Cancelled))
            throw Problem("duplicate-referral", $"Направлення МІС {req.MisReferralId} вже прийнято", 409);

        var source = (req.Source ?? (req.EhealthReferralNumber != null ? ReferralSources.Ehealth : req.Context == ReferralContexts.Inpatient ? ReferralSources.Inpatient : ReferralSources.Polyclinic)).ToUpperInvariant();
        var external = source is ReferralSources.Ehealth or ReferralSources.Partner;
        var cito = req.Priority.Equals("CITO", StringComparison.OrdinalIgnoreCase) || req.Package?.Cito == true;
        var settings = await _db.Settings.AsNoTracking().FirstOrDefaultAsync() ?? new LabSettings();
        var warnings = new List<string>();
        var now = DateTime.UtcNow;

        var items = new List<LabOrderItem>();
        var pairs = new List<(LabTestDefinition Test, LabTestProfile? Profile, LabOrderItem Item)>();
        var no = 0;
        foreach (var it in req.Items)
        {
            var code = it.InterventionCode.Trim();
            var iv = await _db.Interventions.AsNoTracking().FirstOrDefaultAsync(i => i.Code == code);
            var map = iv == null ? null : await _db.InterventionMaps.AsNoTracking().Include(m => m.Profile).FirstOrDefaultAsync(m => m.InterventionId == iv.Id && m.IsActive);
            var item = new LabOrderItem
            {
                InterventionId = iv?.Id, InterventionCode = code, InterventionName = iv?.Name ?? code, ProfileId = map?.ProfileId, Comment = it.Comment, IsCito = cito,
                EhealthServiceRequestId = it.EhealthServiceRequestId, DisplayOrder = ++no, PackageItemNo = req.Package == null ? null : no,
                SelectionMode = map?.IndicatorSelectionMode ?? SelectionModes.Selectable
            };
            items.Add(item);
            if (map == null || map.IsPathology)
            {
                if (!external) throw Problem("intervention-unmapped", map?.IsPathology == true
                    ? $"{code}: патоморфологічна послуга — направлення приймає модуль «Патоморфологія» (POST /pathology/referrals)"
                    : $"{code}: інтервенцію ЕСОЗ не співставлено з послугою ЛІС");
                item.Status = "UNMAPPED";
                warnings.Add($"{code}: інтервенцію не співставлено — реєстратор обирає послугу вручну, LAB_ADMIN отримав задачу «Співставити інтервенцію»");
                // FR-MIS-023: задача LAB_ADMIN (lab_intervention_map_proposal); вибір реєстратора доповнить її пропозицією мапінгу
                _db.InterventionMapProposals.Add(new LabInterventionMapProposal { InterventionId = iv?.Id, InterventionCode = code, InterventionName = iv?.Name, OrderItemId = item.Id, ProposedById = CurrentEmployeeOrNull });
                _audit.Log("MAPPING_TASK", "lab_ehealth_intervention", iv?.Id, null, new { code, assignee = LabRoles.Admin });
                continue;
            }
            var defs = await _catalog.IndicatorsAsync(map);
            if (map.IndicatorSelectionMode != SelectionModes.Fixed && it.Indicators.Count == 0)
            {
                if (!external) throw Problem("no-indicators-selected", $"{code}: оберіть показники послуги");
                item.Status = "NEEDS_SELECTION";
                warnings.Add($"{code}: показники не передано — потрібен вибір показників (типовий набір: {string.Join(", ", defs.Where(d => d.IsDefault).Select(d => d.Test.Code))})");
                foreach (var d in defs) item.Indicators.Add(new LabOrderItemIndicator { ItemId = item.Id, TestId = d.Test.Id, TestCode = d.Test.Code, IsRequired = d.IsRequired, IsSelected = false });
                continue;
            }
            var (selected, auto) = Validate(map, defs, it.Indicators, code);
            item.SelectionSource = map.IndicatorSelectionMode == SelectionModes.Fixed ? SelectionSources.Fixed : SelectionSources.ReferringDoctor;
            foreach (var d in defs)
            {
                var sel = selected.Contains(d);
                item.Indicators.Add(new LabOrderItemIndicator
                {
                    ItemId = item.Id, TestId = d.Test.Id, TestCode = d.Test.Code, IsRequired = d.IsRequired, IsSelected = sel, IsAutoAdded = auto.Contains(d.Test.Code),
                    SelectedBy = sel ? item.SelectionSource : null, SelectedOn = sel ? now : null
                });
                if (sel) pairs.Add((d.Test, map.Profile, item));
            }
            if (auto.Count > 0) warnings.Add($"{code}: додано автоматично складові розрахункових показників — {string.Join(", ", auto)}");
        }

        // Дублювання (FR-MIS-029): той самий пацієнт і інтервенція в нескасованому замовленні за 24 год — попередження з посиланням
        var duplicates = await DuplicatesAsync(req.PatientId, items, now);
        object? duplicateConfirmation = null;
        if (duplicates.Count > 0 && req.DuplicateConfirmed)
        {
            // FR-MIS-043: підтверджений повтор — не відхиляємо й не блокуємо, лише аудит; відповідь повертає ознаку підтвердження
            var reason = (req.DuplicateReason ?? "").Trim();
            if (reason.Length > 480) throw ValidationException.Field("duplicateReason", "Причина повтору — до 480 символів");
            duplicateConfirmation = new { confirmed = true, reason = reason.Length == 0 ? null : reason, reminderId = req.DuplicateReminderId, orders = duplicates.Select(d => d.OrderNumber).Distinct() };
            foreach (var d in duplicates) warnings.Add($"{d.InterventionCode}: повтор підтверджено в МІС (замовлення {d.OrderNumber} за останні 24 год)");
            _audit.Log("MIS_DUPLICATE_CONFIRMED", "mis_referral", req.MisReferralId, null, new { req.MisReferralId, req.DuplicateReminderId, duplicates = duplicates.Select(d => new { d.InterventionCode, d.OrderNumber }) }, reason.Length == 0 ? "Повтор підтверджено лікарем у МІС" : reason);
        }
        else if (duplicates.Count > 0 && string.Equals(_db.Configuration?.GetValue<string>("Lab:Mis:DuplicateMode"), "BLOCK", StringComparison.OrdinalIgnoreCase))
            throw Problem("duplicate-order-24h", $"Ідентична позиція вже є в замовленні {duplicates[0].OrderNumber} за останні 24 год ({string.Join(", ", duplicates.Select(d => d.InterventionCode).Distinct())}). Підтвердьте повтор прапорцем duplicateConfirmed", 409);
        else
            foreach (var d in duplicates) warnings.Add($"{d.InterventionCode}: ідентична позиція вже є в замовленні {d.OrderNumber} за останні 24 год");

        var doctorId = !string.IsNullOrWhiteSpace(req.DoctorId) && await _db.Employees.AnyAsync(e => e.Id == req.DoctorId) ? req.DoctorId : null;
        var create = new CreateOrderRequest
        {
            PatientId = req.PatientId, DoctorId = doctorId, IsUrgentCito = cito, DepartmentId = _departmentOverride, ClinicalNotes = req.ClinicalNotes, Icd10Code = req.Icd10,
            ReferralType = source == ReferralSources.Ehealth && req.EhealthReferralNumber != null ? ReferralTypes.Ehealth : source == ReferralSources.Partner ? ReferralTypes.ExternalClinic : ReferralTypes.Internal,
            EhealthReferralNumber = req.EhealthReferralNumber, ReferrerOrganizationName = source == ReferralSources.Partner ? req.PartnerName ?? req.Department : null,
            ReferrerDoctorName = req.DoctorName, ReferrerNumber = req.ReferralNumber, OrderDatetime = req.ReceivedAt
        };
        var selectedTests = await _tubes.SelectAsync(pairs.Select(p => (p.Test, p.Profile)), new HashSet<string>());
        var itemByTest = pairs.GroupBy(p => p.Test.Id).ToDictionary(g => g.Key, g => g.First().Item.Id);
        var needsSelection = items.Any(i => i.Status == "NEEDS_SELECTION");
        var propose = settings.RequireDistributionConfirmation && !cito;
        var order = await _orders.BuildOrderAsync(create, null, new OrderService.BuildOptions
        {
            Preselected = selectedTests, ItemOf = s => itemByTest.GetValueOrDefault(s.Test.Id), Propose = propose,
            Configure = o =>
            {
                o.ReferralContext = req.Context; o.MisReferralId = req.MisReferralId ?? Guid.NewGuid().ToString(); o.MisReferralNumber = req.ReferralNumber;
                o.MisHospitalizationId = req.HospitalizationId; o.RequestingDepartmentName = req.Department; o.Ward = req.Ward; o.Room = req.Room; o.Bed = req.Bed;
                o.PlannedCollectionAt = req.PlannedCollectionAt; o.PackageCode = req.Package?.Code; o.PackageName = req.Package?.Name; o.PackageChangedByDoctor = req.Package?.ChangedByDoctor ?? false;
                if (source == ReferralSources.Polyclinic && o.ReferralContext == ReferralContexts.Ambulatory) o.ReferralContext = ReferralContexts.Ambulatory;
                o.DistributionStatus = needsSelection ? "NEEDS_SELECTION" : propose ? "PROPOSED" : "CONFIRMED";
                if (!propose && !needsSelection) { o.DistributedAt = now; }
                foreach (var i in items) { i.OrderId = o.Id; o.Items.Add(i); }
            }
        });
        foreach (var t in order.Tests)
        {
            var ind = order.Items.SelectMany(i => i.Indicators).FirstOrDefault(x => x.TestId == t.TestId && x.IsSelected);
            if (ind != null) ind.OrderTestId = t.Id;
        }
        var noEq = order.Tests.Where(t => t.RoutingStatus == RoutingStatuses.NoEquipment).Select(t => t.TestCode).ToList();
        if (noEq.Count > 0) warnings.Add($"Без обладнання: {string.Join(", ", noEq)} — send-out, ручне виконання або відхилення з причиною (FR-PKG-006)");
        if (!propose && !needsSelection) Emit(order, MisEvents.Received, new { order.OrderNumber });
        foreach (var p in _db.ChangeTracker.Entries<LabInterventionMapProposal>().Where(e => e.State == EntityState.Added).Select(e => e.Entity).Where(p => p.OrderId == null)) p.OrderId = order.Id;
        _audit.Log("MIS_REFERRAL", "lab_order", order.Id, null, new { req.MisReferralId, req.Context, source, req.Package?.Code, items = req.Items.Select(i => i.InterventionCode) });
        await _db.SaveChangesAsync();
        return await GetAsync(order.Id, warnings, duplicates, duplicateConfirmation);
    }

    private void Emit(LabOrder order, string ev, object? payload) => _db.MisEvents.Add(new LabMisEventLog
    {
        OrderId = order.Id, MisReferralId = order.MisReferralId, Event = ev, Payload = payload == null ? null : JsonSerializer.Serialize(payload, Json), Status = "QUEUED"
    });

    public static void EmitFor(LisDbContext db, LabOrder order, string ev, object? payload)
    {
        if (order.MisReferralId == null) return;
        db.MisEvents.Add(new LabMisEventLog { OrderId = order.Id, MisReferralId = order.MisReferralId, Event = ev, Payload = payload == null ? null : JsonSerializer.Serialize(payload, Json) });
    }

    private async Task<LabOrder> LoadAsync(string idOrMisId)
    {
        var id = await _db.Orders.AsNoTracking().Where(o => o.Id == idOrMisId || o.MisReferralId == idOrMisId || o.OrderNumber == idOrMisId || o.MisReferralNumber == idOrMisId).OrderByDescending(o => o.CreatedOn).Select(o => o.Id).FirstOrDefaultAsync()
                 ?? throw NotFoundException.For("Направлення МІС", idOrMisId);
        return await _orders.LoadAsync(id);
    }

    public async Task<object> GetAsync(string idOrMisId, List<string>? warnings = null, List<MisDuplicate>? duplicates = null, object? duplicateConfirmation = null)
    {
        var o = await LoadAsync(idOrMisId);
        var positions = await _routing.PositionsAsync(o.Tests);
        return new
        {
            orderId = o.Id, o.OrderNumber, o.Status, o.MisReferralId, referralNumber = o.MisReferralNumber, context = o.ReferralContext, source = ReferralSources.Of(o),
            o.DistributionStatus, o.IsUrgentCito, o.PackageCode, o.PackageName, o.PackageChangedByDoctor, department = o.RequestingDepartmentName, o.Ward, o.Room, o.Bed, o.PlannedCollectionAt,
            misStatus = o.Status == OrderStatuses.Released ? "Виконано" : o.Status == OrderStatuses.Cancelled ? "Скасовано" : "В роботі",
            items = o.Items.OrderBy(i => i.DisplayOrder).Select(i => new
            {
                itemId = i.Id, i.InterventionCode, i.InterventionName, i.ProfileId, profile = o.Tests.FirstOrDefault(t => t.ProfileId == i.ProfileId && i.ProfileId != null)?.Profile?.Name,
                i.Status, i.SelectionSource, i.SelectionMode, i.PackageItemNo,
                tests = o.Tests.Where(t => t.OrderItemId == i.Id).OrderBy(t => t.DisplayOrder).Select(t => new
                {
                    orderTestId = t.Id, code = t.TestCode, name = t.TestName, t.Status, analyzerId = t.AssignedAnalyzerId, analyzer = t.AssignedAnalyzer?.Name,
                    queuePosition = positions.TryGetValue(t.Id, out var p) ? p : (int?)null, routedBy = t.RoutedBy, routingStatus = t.RoutingStatus
                }),
                notOrdered = i.Indicators.Where(x => !x.IsSelected).Select(x => x.TestCode),
                autoAdded = i.Indicators.Where(x => x.IsAutoAdded).Select(x => x.TestCode)
            }),
            warnings = warnings ?? new List<string>(),
            duplicates = duplicates ?? new List<MisDuplicate>(),
            duplicateConfirmation,
            events = await _db.MisEvents.AsNoTracking().Where(e => e.OrderId == o.Id).OrderBy(e => e.At).Select(e => new { e.Event, e.At, e.Status }).ToListAsync()
        };
    }

    public async Task<object> ListAsync(int take = 100)
    {
        var rows = await _db.Orders.AsNoTracking().Include(o => o.Patient).Include(o => o.Items)
            .Where(o => o.MisReferralId != null).OrderByDescending(o => o.CreatedOn).Take(Math.Clamp(take, 1, 500)).ToListAsync();
        return rows.Select(o => new
        {
            orderId = o.Id, o.OrderNumber, o.MisReferralId, referralNumber = o.MisReferralNumber, o.CreatedOn, patientName = o.Patient?.Caption, context = o.ReferralContext,
            source = ReferralSources.Of(o), o.PackageCode, o.PackageName, o.Status, o.DistributionStatus, department = o.RequestingDepartmentName,
            misStatus = o.Status == OrderStatuses.Released ? "Виконано" : o.Status == OrderStatuses.Cancelled ? "Скасовано" : "В роботі",
            items = o.Items.OrderBy(i => i.DisplayOrder).Select(i => i.InterventionCode),
            services = o.Items.OrderBy(i => i.DisplayOrder).Select(i => i.InterventionName ?? i.InterventionCode)
        });
    }

    public async Task<object> CancelAsync(string idOrMisId, string? reason)
    {
        var o = await LoadAsync(idOrMisId);
        var busy = o.Tests.Where(t => t.Status != OrderTestStatuses.Pending && t.Status != OrderTestStatuses.Rejected || t.Result != null).Select(t => $"{t.TestCode} ({t.Status})").ToList();
        if (busy.Count > 0)
            throw new LisException(409, "Направлення вже в роботі",
                $"Скасування неможливе: тести вже в роботі — {string.Join(", ", busy)}. Рішення приймає лікар-лаборант", new Dictionary<string, string[]> { ["tests"] = busy.ToArray() }) { Code = "referral-in-progress" };
        await _orders.CancelAsync(o.Id, string.IsNullOrWhiteSpace(reason) ? "Скасовано в МІС" : reason);
        o = await _orders.LoadAsync(o.Id);
        foreach (var i in o.Items) i.Status = "CANCELLED";
        Emit(o, MisEvents.Cancelled, new { reason });
        await _db.SaveChangesAsync();
        return await GetAsync(o.Id);
    }

    public async Task<object> SetIndicatorsAsync(string idOrMisId, string itemId, ItemIndicatorsRequest req)
    {
        var o = await LoadAsync(idOrMisId);
        var item = o.Items.FirstOrDefault(i => i.Id == itemId || i.InterventionCode == itemId) ?? throw NotFoundException.For("Позиція направлення", itemId);
        var map = await _db.InterventionMaps.AsNoTracking().Include(m => m.Profile).FirstOrDefaultAsync(m => m.InterventionId == item.InterventionId && m.IsActive)
                  ?? throw Problem("intervention-unmapped", $"{item.InterventionCode}: інтервенцію не співставлено");
        var defs = await _catalog.IndicatorsAsync(map);
        var (selected, auto) = Validate(map, defs, req.Indicators, item.InterventionCode ?? "");
        var by = (req.SelectedBy ?? (item.Status == "NEEDS_SELECTION" ? SelectionSources.Registrar : SelectionSources.LabDoctor)).ToUpperInvariant();
        var wasNeedsSelection = item.Status == "NEEDS_SELECTION";
        var now = DateTime.UtcNow;
        var current = o.Tests.Where(t => t.OrderItemId == item.Id && t.Status != OrderTestStatuses.Rejected).ToList();
        var removed = current.Where(t => !selected.Any(s => s.Test.Id == t.TestId)).ToList();
        var blocked = removed.Where(t => t.Status != OrderTestStatuses.Pending || t.Result != null).Select(t => t.TestCode).ToList();
        if (blocked.Count > 0) throw new ConflictException($"Зняти показники {string.Join(", ", blocked)} неможливо — вони вже в аналізі (FR-MIS-035)");
        foreach (var t in removed) { t.Status = OrderTestStatuses.Rejected; t.RejectReason = "Знято лікарем"; }
        var toAdd = selected.Where(s => !current.Any(t => t.TestId == s.Test.Id)).ToList();
        if (!wasNeedsSelection && toAdd.Count > 0 && by != SelectionSources.ReferringDoctor && string.IsNullOrWhiteSpace(req.Reason))
            throw ValidationException.Field("reason", "Вкажіть причину дозамовлення показника (FR-SVA-015)");
        var settings = await _db.Settings.AsNoTracking().FirstOrDefaultAsync() ?? new LabSettings();
        var propose = settings.RequireDistributionConfirmation && !o.IsUrgentCito && o.DistributionStatus != "CONFIRMED";
        var added = await _orders.AddPreselectedAsync(o, toAdd.Select(s => (s.Test, map.Profile)).ToList(), _ => item.Id, propose);
        foreach (var d in defs)
        {
            var ind = item.Indicators.FirstOrDefault(x => x.TestId == d.Test.Id);
            if (ind == null) { ind = new LabOrderItemIndicator { ItemId = item.Id, TestId = d.Test.Id, TestCode = d.Test.Code, IsRequired = d.IsRequired }; item.Indicators.Add(ind); _db.OrderItemIndicators.Add(ind); }
            var sel = selected.Contains(d);
            if (sel && !ind.IsSelected) { ind.SelectedBy = by; ind.SelectedOn = now; }
            ind.IsSelected = sel; ind.IsAutoAdded = auto.Contains(d.Test.Code);
            ind.OrderTestId = sel ? added.Concat(current).FirstOrDefault(t => t.TestId == d.Test.Id)?.Id : null;
        }
        item.Status = "ACTIVE";
        if (wasNeedsSelection) item.SelectionSource = by;
        if (o.DistributionStatus == "NEEDS_SELECTION" && !o.Items.Any(i => i.Status == "NEEDS_SELECTION")) o.DistributionStatus = propose ? "PROPOSED" : "CONFIRMED";
        Emit(o, MisEvents.ItemIndicatorsChanged, new { item.InterventionCode, added = toAdd.Select(s => s.Test.Code), removed = removed.Select(t => t.TestCode), by, req.Reason });
        _audit.Log("ITEM_INDICATORS", "lab_order_item", item.Id, current.Select(t => t.TestCode), selected.Select(s => s.Test.Code), req.Reason);
        await _db.SaveChangesAsync();
        return await GetAsync(o.Id);
    }

    private static string StateLabel(LabOrder o)
    {
        if (o.DistributionStatus == "NEEDS_SELECTION") return "Потрібен вибір показників";
        var active = o.Tests.Where(t => t.Status != OrderTestStatuses.Rejected).ToList();
        if (active.Any(t => t.RoutingStatus == RoutingStatuses.NoEquipment)) return "Є показники без обладнання";
        if (o.DistributionStatus == "PROPOSED")
        {
            var n = active.Where(t => t.AssignedAnalyzerId != null).Select(t => t.AssignedAnalyzerId).Distinct().Count();
            var m100 = n % 100; var m10 = n % 10;
            var word = m100 is > 10 and < 20 ? "аналізаторів" : m10 == 1 ? "аналізатор" : m10 is > 1 and < 5 ? "аналізатори" : "аналізаторів";
            return $"Запропоновано: {n} {word}";
        }
        return "Підтверджено";
    }

    public async Task<object> InboxAsync(string? state, string? source)
    {
        var q = _db.Orders.AsNoTracking().Include(o => o.Patient).Include(o => o.Items).Include(o => o.Tests).Include(o => o.Referral)
            .Where(o => o.MisReferralId != null && o.Status != OrderStatuses.Cancelled && o.LabDepartment == null);
        if (state != "all") q = q.Where(o => PendingDistribution.Contains(o.DistributionStatus) || o.Tests.Any(t => t.RoutingStatus == RoutingStatuses.NoEquipment && t.Status == OrderTestStatuses.Pending) || o.CreatedOn >= DateTime.UtcNow.AddHours(-24));
        var rows = await q.OrderByDescending(o => o.IsUrgentCito).ThenByDescending(o => o.CreatedOn).Take(300).ToListAsync();
        var settings = await _db.Settings.AsNoTracking().FirstOrDefaultAsync() ?? new LabSettings();
        var list = rows.Select(o => new
        {
            orderId = o.Id, o.OrderNumber, referralNumber = o.MisReferralNumber ?? o.OrderNumber, receivedAt = o.CreatedOn, patientId = o.PatientId, patientName = o.Patient?.Caption,
            source = ReferralSources.Of(o), sourceLabel = ReferralSources.Label(ReferralSources.Of(o)), o.PackageCode, o.PackageName, department = o.RequestingDepartmentName, bed = RoutingService.Bed(o),
            isCito = o.IsUrgentCito, services = o.Items.OrderBy(i => i.DisplayOrder).Select(i => i.InterventionName), indicators = o.Tests.Count(t => t.Status != OrderTestStatuses.Rejected),
            o.DistributionStatus, state = StateLabel(o), pending = PendingDistribution.Contains(o.DistributionStatus),
            quantityIssued = o.Referral?.QuantityIssued, quantityRemaining = o.Referral?.QuantityRemaining, worked = o.Referral?.QuantityRemaining is <= 0 && o.Referral.CompleteDateInEhealth == null,
            workedMessage = o.Referral?.QuantityRemaining is <= 0 && o.Referral.CompleteDateInEhealth == null ? ReferralService.AlreadyWorkedMessage : null,
            overdue = PendingDistribution.Contains(o.DistributionStatus) && (DateTime.UtcNow - o.CreatedOn).TotalMinutes > settings.DistributionTargetMinutes
        }).Where(r => string.IsNullOrWhiteSpace(source) || r.source == source.ToUpperInvariant()).ToList();
        return new { total = list.Count, pending = list.Count(r => r.pending), targetMinutes = settings.DistributionTargetMinutes, items = list };
    }

    public async Task<object> ProposalAsync(string orderId)
    {
        var o = await LoadAsync(orderId);
        var s = await _routing.SnapshotAsync();
        var settings = s.Settings;
        return new
        {
            orderId = o.Id, o.OrderNumber, referralNumber = o.MisReferralNumber, patientName = o.Patient?.Caption, source = ReferralSources.Of(o), o.PackageCode, o.PackageName, o.IsUrgentCito,
            department = o.RequestingDepartmentName, bed = RoutingService.Bed(o), o.DistributionStatus, state = StateLabel(o), settings.RequireDistributionConfirmation,
            items = o.Items.OrderBy(i => i.DisplayOrder).Select(i =>
            {
                var tests = o.Tests.Where(t => t.OrderItemId == i.Id && t.Status != OrderTestStatuses.Rejected).OrderBy(t => t.DisplayOrder).ToList();
                var split = tests.Where(t => t.AssignedAnalyzerId != null).Select(t => t.AssignedAnalyzerId).Distinct().Count() > 1;
                var allCands = tests.SelectMany(t => RoutingService.Candidates(s, t.TestCode, t.ProfileId)).GroupBy(c => c.AnalyzerId).ToList();
                return new
                {
                    itemId = i.Id, i.InterventionCode, i.InterventionName, i.Status, i.SelectionSource, split,
                    splitWarning = split ? "Показники послуги розподілено між приладами — потрібна аліквота або окрема пробірка" : null,
                    wholeServiceAnalyzers = allCands.Where(g => g.Count() == tests.Count && g.All(c => c.Available)).Select(g => new { analyzerId = g.Key, g.First().Name }),
                    tests = tests.Select(t => new
                    {
                        orderTestId = t.Id, code = t.TestCode, name = t.TestName, t.Status, isRequired = i.Indicators.Any(x => x.TestId == t.TestId && x.IsRequired),
                        analyzerId = t.AssignedAnalyzerId, analyzer = t.AssignedAnalyzerId == null ? null : s.Analyzers.GetValueOrDefault(t.AssignedAnalyzerId)?.Name,
                        t.RoutingStatus, t.RoutedBy, candidates = RoutingService.Candidates(s, t.TestCode, t.ProfileId)
                    }),
                    notOrdered = i.Indicators.Where(x => !x.IsSelected).Select(x => x.TestCode),
                    // FR-DST-006: пробірку вже забрано — окремої тари не буде, потрібна аліквота
                    aliquotRequired = split && tests.Any(t => t.Sample != null && t.Sample.Status != SampleStatuses.Pending)
                };
            }),
            tubePlan = TubePlanOf(o, s),
            // E1: усі активні прилади — для прив'язки показника до приладу поза відповідністю й «Усю послугу на…»
            analyzers = s.Analyzers.Values.OrderBy(a => a.Name).Select(a => new { analyzerId = a.Id, name = a.Name }),
            regNumbers = await _regNumbers.ForOrderAsync(o)
        };
    }

    /// <summary>Поточний план пробірок направлення (FR-DST-006): тара, штрихкод, показники та прилади кожної пробірки.</summary>
    private static object TubePlanOf(LabOrder o, RoutingService.Snapshot s)
    {
        var active = o.Tests.Where(t => t.Status != OrderTestStatuses.Rejected).ToList();
        var tubes = o.Samples.Where(x => x.ParentSampleId == null && x.Status != SampleStatuses.Rejected && x.Status != SampleStatuses.Disposed).OrderBy(x => x.GroupNumb).Select(x =>
        {
            var reasons = string.IsNullOrEmpty(x.PlanReasons) ? new List<string>() : x.PlanReasons.Split(',').ToList();
            var tt = active.Where(t => t.SampleId == x.Id).OrderBy(t => t.DisplayOrder).ToList();
            return new
            {
                sampleId = x.Id, x.Barcode, x.Status, tubeTypeId = x.TubeTypeId, tubeName = x.TubeType?.Name, colorCode = x.TubeType?.ColorCode,
                reasons, reasonTexts = reasons.Select(r => TubePlanService.ReasonTexts.GetValueOrDefault(r, r)),
                tests = tt.Select(t => t.TestCode),
                analyzers = tt.Where(t => t.AssignedAnalyzerId != null).Select(t => t.AssignedAnalyzerId!).Distinct().Select(a => s.Analyzers.GetValueOrDefault(a)?.Name ?? a)
            };
        }).ToList();
        return new { tubesCount = tubes.Count, splitTubes = tubes.Count(t => t.reasons.Contains(TubePlanReasons.AnalyzerSplit)), tubes };
    }

    /// <summary>
    /// FR-DST-006: якщо показники однієї послуги розподілено між приладами, показники іншого приладу переходять в окрему пробірку
    /// (поки тару ще не забрано — статус PENDING); після повернення на один прилад окрема пробірка прибирається, показники повертаються.
    /// Пробірку вже забрано — план не змінюється, панель показує «потрібна аліквота».
    /// </summary>
    private async Task RebalanceTubesAsync(LabOrder o)
    {
        var active = o.Tests.Where(t => t.Status != OrderTestStatuses.Rejected && t.SampleId != null).ToList();
        static bool IsSplit(LabOrderSample x) => (x.PlanReasons ?? "").Contains(TubePlanReasons.AnalyzerSplit);
        LabOrderSample SampleOf(LabOrderTest t) => o.Samples.First(x => x.Id == t.SampleId);
        void Move(LabOrderTest t, LabOrderSample target) { t.SampleId = target.Id; t.Sample = target; }
        foreach (var item in o.Items)
        {
            var tests = active.Where(t => t.OrderItemId == item.Id && t.Result == null).ToList();
            if (tests.Count == 0) continue;
            var routed = tests.Where(t => t.AssignedAnalyzerId != null).ToList();
            var split = routed.Select(t => t.AssignedAnalyzerId).Distinct().Count() > 1;
            if (split)
            {
                var main = routed.GroupBy(t => t.AssignedAnalyzerId!).OrderByDescending(g => g.Count()).ThenBy(g => g.Min(t => t.DisplayOrder)).First().Key;
                foreach (var t in routed.Where(t => t.AssignedAnalyzerId != main))
                {
                    var src = SampleOf(t);
                    if (src.Status != SampleStatuses.Pending) continue; // вже забрано — потрібна аліквота
                    if (IsSplit(src) && active.Where(x => x.SampleId == src.Id).All(x => x.AssignedAnalyzerId == t.AssignedAnalyzerId)) continue;
                    var target = o.Samples.FirstOrDefault(x => IsSplit(x) && x.Status == SampleStatuses.Pending && x.TubeTypeId == src.TubeTypeId && x.Id != src.Id
                                                             && active.Where(y => y.SampleId == x.Id).All(y => y.AssignedAnalyzerId == t.AssignedAnalyzerId));
                    if (target == null)
                    {
                        target = new LabOrderSample
                        {
                            OrderId = o.Id, Barcode = await _numerators.NextSampleBarcodeAsync(o), TubeTypeId = src.TubeTypeId, BiomaterialTypeId = src.BiomaterialTypeId,
                            GroupNumb = o.Samples.Count + 1, Status = SampleStatuses.Pending, PlanReasons = TubePlanReasons.AnalyzerSplit
                        };
                        o.Samples.Add(target);
                    }
                    Move(t, target);
                    _audit.Log("TUBE_PLAN_SPLIT", "lab_order_sample", target.Id, new { from = src.Barcode }, new { to = target.Barcode, t.TestCode, analyzerId = t.AssignedAnalyzerId });
                }
            }
            // показники, що повернулись на прилад основної пробірки (або послуга більше не розщеплена), повертаються в основну тару
            foreach (var t in tests.Where(t => IsSplit(SampleOf(t)) && SampleOf(t).Status == SampleStatuses.Pending).ToList())
            {
                var tube = SampleOf(t);
                var home = tests.Select(SampleOf).FirstOrDefault(x => !IsSplit(x) && x.Status == SampleStatuses.Pending && x.TubeTypeId == tube.TubeTypeId);
                if (home == null) continue;
                var homeAnalyzers = tests.Where(x => x.SampleId == home.Id).Select(x => x.AssignedAnalyzerId).Distinct().ToList();
                if (!split || homeAnalyzers.Contains(t.AssignedAnalyzerId)) Move(t, home);
            }
        }
        foreach (var empty in o.Samples.Where(x => IsSplit(x) && x.Status == SampleStatuses.Pending && !o.Tests.Any(t => t.SampleId == x.Id)).ToList())
        {
            o.Samples.Remove(empty);
            _db.Samples.Remove(empty);
            _audit.Log("TUBE_PLAN_MERGE", "lab_order_sample", empty.Id, new { empty.Barcode }, null, "Показники послуги повернуто на один прилад — окрема пробірка не потрібна");
        }
    }

    public async Task<object> ChangeAsync(string orderId, List<DistributionChange> changes)
    {
        var o = await LoadAsync(orderId);
        foreach (var c in changes)
        {
            var t = c.OrderTestId != null ? o.Tests.FirstOrDefault(x => x.Id == c.OrderTestId)
                : o.Tests.FirstOrDefault(x => x.OrderItemId == c.ItemId && x.TestCode == c.TestCode && x.Status != OrderTestStatuses.Rejected);
            if (t == null) throw NotFoundException.For("Тест направлення", c.OrderTestId ?? c.TestCode);
            await _routing.ReassignAsync(t.Id, c.AnalyzerId, c.Reason ?? "Зміна приладу при розподілі", distribution: true, allowAny: c.AllowAny);
            if (t.RoutingStatus == RoutingStatuses.NoEquipment) t.RoutingStatus = o.DistributionStatus == "CONFIRMED" ? RoutingStatuses.Routed : RoutingStatuses.Proposed;
        }
        await RebalanceTubesAsync(o);
        await _db.SaveChangesAsync();
        return await ProposalAsync(o.Id);
    }

    public async Task<object> AutoAsync(string orderId)
    {
        var o = await LoadAsync(orderId);
        var tests = o.Tests.Where(t => (t.Status == OrderTestStatuses.Pending || t.Status == OrderTestStatuses.Rerun) && t.Result == null && t.PerformerId == null
                                       && t.RoutingStatus is RoutingStatuses.Proposed or RoutingStatuses.Routed or RoutingStatuses.NoEquipment).ToList();
        await _routing.RouteAsync(o, tests, o.DistributionStatus != "CONFIRMED");
        await RebalanceTubesAsync(o);
        await _db.SaveChangesAsync();
        return await ProposalAsync(o.Id);
    }

    public async Task<object> ConfirmAsync(string orderId, DistributionConfirmRequest req)
    {
        var o = await LoadAsync(orderId);
        if (o.DistributionStatus == "NEEDS_SELECTION") throw new ConflictException("Спершу оберіть показники для позицій без переданого складу (FR-MIS-022)");
        var now = DateTime.UtcNow;
        foreach (var d in req.NoEquipment)
        {
            var t = o.Tests.FirstOrDefault(x => x.Id == d.OrderTestId) ?? throw NotFoundException.For("Тест направлення", d.OrderTestId);
            switch (d.Action.ToUpperInvariant())
            {
                case "SENDOUT":
                    var performerId = d.PerformerId ?? await _db.PerformerTests.AsNoTracking().Where(p => p.TestId == t.TestId && p.IsActive).Select(p => p.PerformerId).FirstOrDefaultAsync()
                                      ?? await _db.Performers.AsNoTracking().Where(p => p.IsActive && p.Kind == PerformerKinds.External).Select(p => p.Id).FirstOrDefaultAsync()
                                      ?? throw new ConflictException("Немає зовнішньої лабораторії для send-out");
                    t.PerformerId = performerId; t.RoutingStatus = RoutingStatuses.SendOut;
                    break;
                case "MANUAL":
                    var manual = await _db.Analyzers.AsNoTracking().Where(a => a.Kind == AnalyzerKinds.Manual && a.IsActive).Select(a => a.Id).FirstOrDefaultAsync();
                    t.AssignedAnalyzerId = manual; t.RoutingStatus = RoutingStatuses.Manual; t.RoutedBy = "MANUAL";
                    break;
                case "REJECT":
                    if (string.IsNullOrWhiteSpace(d.Reason)) throw ValidationException.Field("reason", $"Вкажіть причину відхилення показника {t.TestCode}");
                    t.Status = OrderTestStatuses.Rejected; t.RejectReason = d.Reason;
                    break;
                default: throw ValidationException.Field("action", "Дія: SENDOUT, MANUAL або REJECT");
            }
            _db.RoutingLog.Add(new LabRoutingLog { OrderTestId = t.Id, OrderId = o.Id, TestCode = t.TestCode, Event = RoutingEvents.Confirm, AnalyzerId = t.AssignedAnalyzerId, RoutedBy = "MANUAL", Rule = d.Action.ToUpperInvariant(), Reason = d.Reason, ActorId = _current.EmployeeId });
        }
        foreach (var t in o.Tests.Where(t => t.RoutingStatus == RoutingStatuses.Proposed))
        {
            t.RoutingStatus = RoutingStatuses.Routed; t.EnqueuedOn = now; t.DistributedById = _current.EmployeeId; t.DistributedAt = now;
            _db.RoutingLog.Add(new LabRoutingLog { OrderTestId = t.Id, OrderId = o.Id, TestCode = t.TestCode, Event = RoutingEvents.Confirm, AnalyzerId = t.AssignedAnalyzerId, RoutedBy = t.RoutedBy ?? "AUTO", ActorId = _current.EmployeeId, At = now });
        }
        await RebalanceTubesAsync(o); // після ручних рішень (прилад «вручну», send-out, відхилення) план пробірок перераховується
        var pendingNoEq = o.Tests.Where(t => t.RoutingStatus == RoutingStatuses.NoEquipment && t.Status != OrderTestStatuses.Rejected).Select(t => t.TestCode).ToList();
        o.DistributionStatus = "CONFIRMED"; o.DistributedById = _current.EmployeeId; o.DistributedAt = now;
        // RN1: номери вручну / з фактичним часом — одразу; решта журналів з моментом «при розподілі» — автоматично в тій самій транзакції
        await using var regTx = _db.Database.CurrentTransaction == null ? await _db.Database.BeginTransactionAsync() : null;
        await _regNumbers.ApplyInputsAsync(await RegistrationJournalEngine.LoadOrderAsync(_db, o.Id, CancellationToken.None) ?? o, req.RegNumbers);
        _db.EnqueueRegistration(RegistrationJournalEngine.DistributedSource, o.Id, _current);
        Emit(o, MisEvents.Received, new { o.OrderNumber, noEquipment = pendingNoEq });
        _audit.Log("DISTRIBUTION_CONFIRM", "lab_order", o.Id, null, new { decisions = req.NoEquipment, pendingNoEq });
        await _db.SaveChangesAsync();
        if (regTx != null) await regTx.CommitAsync();
        var res = await ProposalAsync(o.Id);
        return new { proposal = res, warnings = pendingNoEq.Count == 0 ? new List<string>() : new List<string> { $"Без обладнання (рішення не прийнято): {string.Join(", ", pendingNoEq)}" } };
    }
}
