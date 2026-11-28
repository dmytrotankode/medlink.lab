// ТЗ 21.6, 21.8, 23.3 (потік mis): дублікати позиції з показниками (FR-MIS-029), ручний вибір послуги для неспівставленої
// інтервенції з пропозицією мапінгу (FR-MIS-023), планові/повторювані призначення (FR-MIS-028, FR-PKG-008) і черга критичних
// значень стаціонарних пацієнтів для відділення (FR-MIS-027).
using System.Text.Json;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

/// <summary>Наявна ідентична позиція (пацієнт + інтервенція + показники) у нескасованому замовленні за 24 год.</summary>
public sealed record MisDuplicate(string InterventionCode, string OrderId, string OrderNumber, DateTime CreatedOn);

public sealed partial class MisReferralService
{
    public const int MaxScheduleOccurrences = 90;
    /// <summary>Підрозділ замовлення для фонової генерації за розкладом (немає поточного співробітника).</summary>
    private string? _departmentOverride;
    /// <summary>Поточний співробітник; у фоновому проході його немає (null).</summary>
    private string? CurrentEmployeeOrNull => string.IsNullOrEmpty(_current.EmployeeId) ? null : _current.EmployeeId;


    /// <summary>FR-MIS-029: дубль — та сама інтервенція того ж пацієнта в нескасованому замовленні за 24 год (правило лінії feedback, набір показників не враховується).</summary>
    private async Task<List<MisDuplicate>> DuplicatesAsync(string patientId, IReadOnlyList<LabOrderItem> items, DateTime now)
    {
        var since = now.AddHours(-24);
        var codes = items.Select(i => i.InterventionCode).Where(c => c != null).ToList();
        if (codes.Count == 0) return new();
        var existing = await _db.OrderItems.AsNoTracking().Include(i => i.Order)
            .Where(i => i.Order!.PatientId == patientId && i.Order.CreatedOn >= since && i.Order.Status != OrderStatuses.Cancelled && codes.Contains(i.InterventionCode!) && i.Status != "CANCELLED")
            .ToListAsync();
        var res = new List<MisDuplicate>();
        foreach (var it in items)
            foreach (var e in existing.Where(e => e.InterventionCode == it.InterventionCode))
                res.Add(new MisDuplicate(it.InterventionCode!, e.OrderId, e.Order!.OrderNumber, e.Order.CreatedOn));
        return res.DistinctBy(d => (d.InterventionCode, d.OrderId)).ToList();
    }

    // ------------------------------------------------------------------ ручний вибір послуги (FR-MIS-023)
    /// <summary>
    /// Реєстратор обирає послугу ЛІС для неспівставленої позиції: позиція отримує тести з маршрутизацією, а вибір записується
    /// як пропозиція мапінгу в задачу LAB_ADMIN «Співставити інтервенцію» (сам мапінг не створюється).
    /// </summary>
    public async Task<object> SetServiceAsync(string idOrMisId, string itemId, ItemServiceRequest req)
    {
        var o = await LoadAsync(idOrMisId);
        var item = o.Items.FirstOrDefault(i => i.Id == itemId || i.InterventionCode == itemId) ?? throw NotFoundException.For("Позиція направлення", itemId);
        if (item.Status != "UNMAPPED") throw new ConflictException($"Позиція {item.InterventionCode} вже має послугу ЛІС — змініть показники (PUT …/indicators)");
        if (o.Status == OrderStatuses.Cancelled) throw new ConflictException("Направлення скасовано");
        var profile = await _db.Profiles.AsNoTracking().Include(p => p.Items).ThenInclude(i => i.Test).FirstOrDefaultAsync(p => (p.Id == req.ProfileId || p.Code == req.ProfileId) && p.IsActive)
                      ?? throw NotFoundException.For("Послуга ЛІС", req.ProfileId);
        var defs = profile.Items.Where(i => i.Test != null && i.Test.IsActive).OrderBy(i => i.DisplayOrder)
            .Select(i => new ServiceIndicator(i.Test!, i.IsRequired, i.IsDefaultSelected, i.DisplayOrder)).ToList();
        var temp = new LabInterventionMap { ProfileId = profile.Id, IndicatorSelectionMode = SelectionModes.Selectable, MinSelected = 1 };
        var requested = req.Indicators.Count == 0 ? defs.Where(d => d.IsDefault || d.IsRequired).Select(d => d.Test.Code).ToList() : req.Indicators;
        var (selected, auto) = Validate(temp, defs, requested, item.InterventionCode ?? "");
        var settings = await _db.Settings.AsNoTracking().FirstOrDefaultAsync() ?? new LabSettings();
        var propose = settings.RequireDistributionConfirmation && !o.IsUrgentCito && o.DistributionStatus != "CONFIRMED";
        var added = await _orders.AddPreselectedAsync(o, selected.Select(s => (s.Test, (LabTestProfile?)profile)).ToList(), _ => item.Id, propose);
        var now = DateTime.UtcNow;
        foreach (var d in defs)
        {
            var sel = selected.Contains(d);
            var ind = new LabOrderItemIndicator
            {
                ItemId = item.Id, TestId = d.Test.Id, TestCode = d.Test.Code, IsRequired = d.IsRequired, IsSelected = sel, IsAutoAdded = auto.Contains(d.Test.Code),
                SelectedBy = sel ? SelectionSources.Registrar : null, SelectedOn = sel ? now : null, OrderTestId = sel ? added.FirstOrDefault(t => t.TestId == d.Test.Id)?.Id : null
            };
            item.Indicators.Add(ind); _db.OrderItemIndicators.Add(ind);
        }
        item.ProfileId = profile.Id; item.Status = "ACTIVE"; item.SelectionSource = SelectionSources.Registrar;
        var codes = selected.Select(s => s.Test.Code).ToList();
        var proposal = await _db.InterventionMapProposals.Where(p => p.OrderItemId == item.Id && p.Status == MapProposalStatuses.Open).FirstOrDefaultAsync();
        if (proposal == null)
        {
            proposal = new LabInterventionMapProposal { InterventionId = item.InterventionId, InterventionCode = item.InterventionCode ?? "", InterventionName = item.InterventionName, OrderId = o.Id, OrderItemId = item.Id };
            _db.InterventionMapProposals.Add(proposal);
        }
        proposal.ProfileId = profile.Id; proposal.TestCodesJson = JsonSerializer.Serialize(codes); proposal.ProposedById = CurrentEmployeeOrNull; proposal.ProposedAt = now;
        Emit(o, MisEvents.ItemIndicatorsChanged, new { item.InterventionCode, added = codes, removed = Array.Empty<string>(), by = SelectionSources.Registrar, req.Reason, service = profile.Code });
        _audit.Log("ITEM_SERVICE", "lab_order_item", item.Id, null, new { profile.Code, indicators = codes, proposalId = proposal.Id }, req.Reason);
        await _db.SaveChangesAsync();
        return await GetAsync(o.Id);
    }

    // ------------------------------------------------------------------ планові та повторювані призначення (FR-MIS-028, FR-PKG-008)
    /// <summary>
    /// Призначення з розкладом: склад перевіряється одразу, виконання (FirstAt + n·IntervalHours) зберігаються; замовлення на виконання створюється,
    /// коли до нього лишається не більше <c>Lab:Mis:ScheduleLeadHours</c> (типово 24 год) — одразу при прийомі або фоновою службою.
    /// Кожне виконання — окреме замовлення з тим самим кодом пакета і плановим часом забору.
    /// </summary>
    public async Task<object> CreateScheduledAsync(MisReferralRequest req, int leadHours)
    {
        var sch = req.Schedule ?? throw ValidationException.Field("schedule", "Розклад не задано");
        if (sch.FirstAt == default) throw ValidationException.Field("schedule.firstAt", "Вкажіть час першого виконання");
        if (sch.Count < 1 || sch.Count > MaxScheduleOccurrences) throw ValidationException.Field("schedule.count", $"Кількість виконань: 1…{MaxScheduleOccurrences}");
        if (sch.IntervalHours < 1 || sch.IntervalHours > 24 * 7) throw ValidationException.Field("schedule.intervalHours", "Інтервал: 1…168 год");
        if (!string.IsNullOrWhiteSpace(req.MisReferralId) && !Guid.TryParse(req.MisReferralId, out _)) throw ValidationException.Field("misReferralId", "Ідентифікатор направлення МІС має бути GUID");
        if (!await _db.Patients.AnyAsync(p => p.Id == req.PatientId)) throw NotFoundException.For("Пацієнт", req.PatientId);
        var misId = string.IsNullOrWhiteSpace(req.MisReferralId) ? Guid.NewGuid().ToString() : req.MisReferralId!;
        if (await _db.MisSchedules.AnyAsync(s => s.MisReferralId == misId && s.Status != MisScheduleStatuses.Cancelled))
            throw Problem("duplicate-referral", $"Призначення МІС {misId} з розкладом вже прийнято", 409);
        if (await _db.Orders.AnyAsync(o => o.MisReferralId == misId && o.Status != OrderStatuses.Cancelled))
            throw Problem("duplicate-referral", $"Направлення МІС {misId} вже прийнято", 409);
        await ValidateTemplateAsync(req);
        var template = JsonSerializer.Deserialize<MisReferralRequest>(JsonSerializer.Serialize(req, JsonDefaults.Options), JsonDefaults.Options)!;
        template.Schedule = null; template.MisReferralId = null;
        var first = DateTime.SpecifyKind(sch.FirstAt.Kind == DateTimeKind.Local ? sch.FirstAt.ToUniversalTime() : sch.FirstAt, DateTimeKind.Utc);
        var schedule = new LabMisReferralSchedule
        {
            MisReferralId = misId, ReferralNumber = req.ReferralNumber, PatientId = req.PatientId, PackageCode = req.Package?.Code, RequestJson = JsonSerializer.Serialize(template, JsonDefaults.Options),
            FirstAt = first, IntervalHours = sch.IntervalHours, Count = sch.Count, DepartmentId = _current.DepartmentId, CreatedById = CurrentEmployeeOrNull
        };
        for (var n = 1; n <= sch.Count; n++)
            schedule.Occurrences.Add(new LabMisReferralOccurrence { ScheduleId = schedule.Id, No = n, PlannedAt = first.AddHours((n - 1) * sch.IntervalHours) });
        _db.MisSchedules.Add(schedule);
        _audit.Log("MIS_SCHEDULE", "lab_mis_referral_schedule", schedule.Id, null, new { misId, req.ReferralNumber, first, sch.IntervalHours, sch.Count, req.Package?.Code, items = req.Items.Select(i => i.InterventionCode) });
        await _db.SaveChangesAsync();
        await GenerateForScheduleAsync(schedule.Id, DateTime.UtcNow, leadHours, throwOnError: true);
        return await ScheduleAsync(schedule.Id);
    }

    /// <summary>Перевірка складу шаблону до збереження розкладу: внутрішні позиції мають бути співставлені, показники — валідні.</summary>
    private async Task ValidateTemplateAsync(MisReferralRequest req)
    {
        if (!ReferralContexts.All.Contains(req.Context)) throw ValidationException.Field("context", "Контур: AMBULATORY або INPATIENT");
        if (req.Items.Count == 0) throw ValidationException.Field("items", "Направлення має містити хоча б одну позицію");
        var source = (req.Source ?? (req.EhealthReferralNumber != null ? ReferralSources.Ehealth : req.Context == ReferralContexts.Inpatient ? ReferralSources.Inpatient : ReferralSources.Polyclinic)).ToUpperInvariant();
        if (source is ReferralSources.Ehealth or ReferralSources.Partner) throw ValidationException.Field("schedule", "Розклад приймається лише для внутрішніх призначень МІС (стаціонар, поліклініка)");
        foreach (var it in req.Items)
        {
            var code = it.InterventionCode.Trim();
            var iv = await _db.Interventions.AsNoTracking().FirstOrDefaultAsync(i => i.Code == code);
            var map = iv == null ? null : await _db.InterventionMaps.AsNoTracking().FirstOrDefaultAsync(m => m.InterventionId == iv.Id && m.IsActive && !m.IsPathology);
            if (map == null) throw Problem("intervention-unmapped", $"{code}: інтервенцію ЕСОЗ не співставлено з послугою ЛІС");
            var defs = await _catalog.IndicatorsAsync(map);
            if (map.IndicatorSelectionMode != SelectionModes.Fixed && it.Indicators.Count == 0) throw Problem("no-indicators-selected", $"{code}: оберіть показники послуги");
            Validate(map, defs, it.Indicators, code);
        }
    }

    /// <summary>Створює замовлення для виконань, що настали (PlannedAt ≤ now + lead). Повертає кількість створених.</summary>
    public async Task<int> GenerateForScheduleAsync(string scheduleId, DateTime now, int leadHours, bool throwOnError = false)
    {
        var schedule = await _db.MisSchedules.Include(s => s.Occurrences).FirstAsync(s => s.Id == scheduleId);
        if (schedule.Status != MisScheduleStatuses.Active) return 0;
        var horizon = now.AddHours(Math.Max(0, leadHours));
        var created = 0;
        foreach (var occ in schedule.Occurrences.Where(o => o.Status == MisScheduleStatuses.Planned && o.PlannedAt <= horizon).OrderBy(o => o.No).ToList())
        {
            var req = JsonSerializer.Deserialize<MisReferralRequest>(schedule.RequestJson, JsonDefaults.Options)!;
            req.MisReferralId = DeterministicGuid.For($"mis-schedule:{schedule.MisReferralId}:{occ.No}");
            req.ReferralNumber = $"{schedule.ReferralNumber ?? "РОЗКЛАД"}/{occ.No}";
            req.PlannedCollectionAt = occ.PlannedAt;
            req.Schedule = null;
            var previous = _departmentOverride;
            _departmentOverride = _current.DepartmentId ?? schedule.DepartmentId;
            try
            {
                await CreateAsync(req);
                occ.OrderId = await _db.Orders.Where(o => o.MisReferralId == req.MisReferralId).Select(o => o.Id).FirstAsync();
                occ.Status = MisScheduleStatuses.Created; occ.GeneratedAt = DateTime.UtcNow; occ.Error = null;
                created++;
            }
            catch (LisException ex) when (!throwOnError)
            {
                _db.ChangeTracker.Clear();
                var failed = await _db.MisScheduleOccurrences.FirstAsync(o => o.Id == occ.Id);
                failed.Status = MisScheduleStatuses.Failed; failed.Error = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message; failed.GeneratedAt = DateTime.UtcNow;
                await _db.SaveChangesAsync();
                schedule = await _db.MisSchedules.Include(s => s.Occurrences).FirstAsync(s => s.Id == scheduleId);
                continue;
            }
            finally { _departmentOverride = previous; }
            await _db.SaveChangesAsync();
        }
        if (schedule.Occurrences.All(o => o.Status != MisScheduleStatuses.Planned)) schedule.Status = MisScheduleStatuses.Done;
        await _db.SaveChangesAsync();
        return created;
    }

    /// <summary>Фоновий прохід організації: усі активні розклади.</summary>
    public async Task<int> GenerateDueAsync(DateTime now, int leadHours)
    {
        var horizon = now.AddHours(Math.Max(0, leadHours));
        var ids = await _db.MisSchedules.AsNoTracking().Where(s => s.Status == MisScheduleStatuses.Active && s.Occurrences.Any(o => o.Status == MisScheduleStatuses.Planned && o.PlannedAt <= horizon))
            .Select(s => s.Id).ToListAsync();
        var n = 0;
        foreach (var id in ids) n += await GenerateForScheduleAsync(id, now, leadHours);
        return n;
    }

    public async Task<object> SchedulesAsync(string? status, string? patientId)
    {
        var q = _db.MisSchedules.AsNoTracking().Include(s => s.Occurrences).AsQueryable();
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(s => s.Status == status.Trim().ToUpperInvariant());
        if (!string.IsNullOrWhiteSpace(patientId)) q = q.Where(s => s.PatientId == patientId);
        var rows = await q.OrderByDescending(s => s.CreatedOn).Take(300).ToListAsync();
        var names = await _db.Patients.AsNoTracking().Where(p => rows.Select(r => r.PatientId).Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Caption);
        return rows.Select(s => new
        {
            s.Id, s.MisReferralId, s.ReferralNumber, s.PatientId, patientName = names.GetValueOrDefault(s.PatientId), s.PackageCode, s.FirstAt, s.IntervalHours, s.Count, s.Status,
            statusLabel = MisScheduleStatuses.Label(s.Status), created = s.Occurrences.Count(o => o.Status == MisScheduleStatuses.Created),
            planned = s.Occurrences.Count(o => o.Status == MisScheduleStatuses.Planned), nextAt = s.Occurrences.Where(o => o.Status == MisScheduleStatuses.Planned).OrderBy(o => o.PlannedAt).Select(o => (DateTime?)o.PlannedAt).FirstOrDefault()
        });
    }

    public async Task<object> ScheduleAsync(string idOrMisId)
    {
        var s = await _db.MisSchedules.AsNoTracking().Include(x => x.Occurrences).Where(x => x.Id == idOrMisId || x.MisReferralId == idOrMisId).OrderByDescending(x => x.CreatedOn).FirstOrDefaultAsync()
                ?? throw NotFoundException.For("Розклад призначення", idOrMisId);
        var orderIds = s.Occurrences.Where(o => o.OrderId != null).Select(o => o.OrderId!).ToList();
        var orders = await _db.Orders.AsNoTracking().Where(o => orderIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => new { o.OrderNumber, o.Status, o.PackageCode, o.PlannedCollectionAt });
        return new
        {
            scheduleId = s.Id, s.MisReferralId, s.ReferralNumber, s.PatientId, s.PackageCode, s.FirstAt, s.IntervalHours, s.Count, s.Status, statusLabel = MisScheduleStatuses.Label(s.Status), s.CancelReason, s.CancelledAt,
            occurrences = s.Occurrences.OrderBy(o => o.No).Select(o => new
            {
                o.Id, o.No, o.PlannedAt, o.Status, statusLabel = MisScheduleStatuses.Label(o.Status), o.OrderId, o.Error, o.GeneratedAt,
                orderNumber = o.OrderId == null ? null : orders.GetValueOrDefault(o.OrderId)?.OrderNumber, orderStatus = o.OrderId == null ? null : orders.GetValueOrDefault(o.OrderId)?.Status,
                packageCode = o.OrderId == null ? null : orders.GetValueOrDefault(o.OrderId)?.PackageCode
            })
        };
    }

    /// <summary>Скасування розкладу в МІС: майбутні виконання скасовуються; створені замовлення до початку роботи — скасовуються (cancelOrders), у роботі — лишаються.</summary>
    public async Task<object> CancelScheduleAsync(string idOrMisId, string? reason, bool cancelOrders)
    {
        var s = await _db.MisSchedules.Include(x => x.Occurrences).Where(x => x.Id == idOrMisId || x.MisReferralId == idOrMisId).OrderByDescending(x => x.CreatedOn).FirstOrDefaultAsync()
                ?? throw NotFoundException.For("Розклад призначення", idOrMisId);
        if (s.Status == MisScheduleStatuses.Cancelled) throw new ConflictException("Розклад уже скасовано");
        var now = DateTime.UtcNow;
        s.Status = MisScheduleStatuses.Cancelled; s.CancelReason = string.IsNullOrWhiteSpace(reason) ? "Скасовано в МІС" : reason.Trim(); s.CancelledAt = now;
        foreach (var o in s.Occurrences.Where(o => o.Status == MisScheduleStatuses.Planned)) o.Status = MisScheduleStatuses.Cancelled;
        _audit.Log("MIS_SCHEDULE_CANCEL", "lab_mis_referral_schedule", s.Id, null, new { s.MisReferralId, reason = s.CancelReason, cancelOrders });
        await _db.SaveChangesAsync();
        var kept = new List<object>();
        if (cancelOrders)
            foreach (var o in s.Occurrences.Where(o => o.Status == MisScheduleStatuses.Created && o.OrderId != null).ToList())
            {
                try { await CancelAsync(o.OrderId!, s.CancelReason); }
                catch (LisException ex) when (ex.StatusCode == 409) { kept.Add(new { o.No, o.OrderId, reason = ex.Message }); }
            }
        return new { schedule = await ScheduleAsync(s.Id), keptInWork = kept };
    }

    // ------------------------------------------------------------------ критичні значення відділення (FR-MIS-027)
    /// <summary>Черга критичних значень стаціонарних пацієнтів (направлення МІС) для відділення: результат, час, підтвердження повідомлення, подія для МІС.</summary>
    public async Task<object> DepartmentCriticalsAsync(string? department, int hours)
    {
        var since = DateTime.UtcNow.AddHours(-Math.Clamp(hours, 1, 24 * 14));
        var crit = new[] { ResultFlags.CritLow, ResultFlags.CritHigh };
        var tests = await _db.OrderTests.AsNoTracking().Include(t => t.Order).ThenInclude(o => o!.Patient).Include(t => t.Result)
            .Where(t => t.Order!.MisReferralId != null && t.Order.ReferralContext == ReferralContexts.Inpatient && t.Result != null && crit.Contains(t.Result.Flag) && t.Result.EnteredAt >= since
                        && t.Status != OrderTestStatuses.Rejected)
            .OrderByDescending(t => t.Result!.EnteredAt).Take(500).ToListAsync();
        if (!string.IsNullOrWhiteSpace(department)) tests = tests.Where(t => (t.Order!.RequestingDepartmentName ?? "").Contains(department.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        var resultIds = tests.Select(t => t.Result!.Id).ToList();
        var calls = await _db.PanicCalls.AsNoTracking().Where(p => resultIds.Contains(p.ResultId) && p.RecordState != RecordStates.Deleted).Select(p => p.ResultId).ToListAsync();
        var orderIds = tests.Select(t => t.OrderId).Distinct().ToList();
        var events = await _db.MisEvents.AsNoTracking().Where(e => e.Event == MisEvents.CriticalResult && orderIds.Contains(e.OrderId!)).Select(e => new { e.OrderId, e.Payload, e.Status }).ToListAsync();
        var items = tests.Select(t => new
        {
            t.OrderId, t.Order!.OrderNumber, patientName = t.Order.Patient?.Caption, department = t.Order.RequestingDepartmentName, t.Order.Ward, bed = RoutingService.Bed(t.Order),
            orderTestId = t.Id, t.TestCode, t.TestName, value = t.Result!.NumericValue?.ToString() ?? t.Result.StringValue, t.Result.Unit, t.Result.Flag, at = t.Result.EnteredAt,
            acknowledged = calls.Contains(t.Result.Id), misEvent = events.FirstOrDefault(e => e.OrderId == t.OrderId && e.Payload != null && e.Payload.Contains($"\"{t.Id}\""))?.Status
        }).ToList();
        return new { total = items.Count, unacknowledged = items.Count(i => !i.acknowledged), items };
    }

    /// <summary>
    /// Подія CRITICAL_RESULT для МІС (FR-MIS-027): критичне значення стаціонарного пацієнта з направлення МІС; одна подія на тест.
    /// Значення в події немає (FR-GAP-004) — лише факт, показник і прапорець; МІС показує його в черзі відділення.
    /// </summary>
    public static void EmitCritical(Data.LisDbContext db, LabOrder order, LabOrderTest test, string flag)
    {
        if (order.MisReferralId == null || !ResultFlags.IsCritical(flag)) return;
        // стаціонар — завжди (FR-MIS-027); амбулаторний контур і решта лабораторних замовлень МІС — лише за Lab:MedLink:Enabled (FR-MIS-041)
        if (order.ReferralContext != ReferralContexts.Inpatient && !MisEventGate.On(db.Configuration)) return;
        var marker = $"\"orderTestId\":\"{test.Id}\"";
        if (db.ChangeTracker.Entries<LabMisEventLog>().Any(e => e.Entity.Event == MisEvents.CriticalResult && e.Entity.Payload != null && e.Entity.Payload.Contains(marker))) return;
        if (db.MisEvents.AsNoTracking().Any(e => e.OrderId == order.Id && e.Event == MisEvents.CriticalResult && e.Payload!.Contains(marker))) return;
        EmitFor(db, order, MisEvents.CriticalResult, new { orderTestId = test.Id, test.TestCode, test.TestName, flag, department = order.RequestingDepartmentName, order.Ward, order.Bed, acknowledgeRequired = true, phase = "DETECTED", context = order.ReferralContext });
    }
}
