// Пробірки: забір, прийом, відбраковка, редагування, заміна, видалення, етикетки
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Core.Barcodes;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class LabelDto
{
    public string Barcode { get; set; } = "";
    public string Zpl { get; set; } = "";
    public string Svg { get; set; } = "";
    public string PatientName { get; set; } = "";
    public DateTime? PatientBirthDate { get; set; }
    public string Tube { get; set; } = "";
    public string? TubeColor { get; set; }
    public string OrderNumber { get; set; } = "";
    public string? ReferralNumber { get; set; }
    public DateTime? CollectedAt { get; set; }
    public string? Symbology { get; set; }
    public List<string> TestCodes { get; set; } = new();
    /// <summary>CITO: термінове замовлення (позначка на етикетці, FR-TL-021).</summary>
    public bool IsCito { get; set; }
}

public sealed class SampleService
{
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly IRolePolicy _policy;
    private readonly ICurrentEmployee _current;
    private readonly OrderStateService _state;
    private readonly INumeratorService _numerators;
    private readonly OrderService _orders;
    private readonly SectionJournalService _journal;
    private readonly LabelPdfService _labelPdf;
    private readonly NonconformityService _nonconformities;

    public SampleService(LisDbContext db, IAuditService audit, IRolePolicy policy, ICurrentEmployee current, OrderStateService state, INumeratorService numerators, OrderService orders, SectionJournalService journal, LabelPdfService labelPdf, NonconformityService nonconformities)
    {
        _db = db; _audit = audit; _policy = policy; _current = current; _state = state; _numerators = numerators; _orders = orders; _journal = journal; _labelPdf = labelPdf; _nonconformities = nonconformities;
    }

    private IQueryable<LabOrderSample> Query() => _db.Samples
        .Include(s => s.TubeType).Include(s => s.BiomaterialType).Include(s => s.LabSection)
        .Include(s => s.Order).ThenInclude(o => o!.Patient)
        .Include(s => s.Order).ThenInclude(o => o!.Referral)
        .Include(s => s.Order).ThenInclude(o => o!.PaperReferral)
        .Include(s => s.Order).ThenInclude(o => o!.Tests);

    public async Task<LabOrderSample> LoadByBarcodeAsync(string barcode)
    {
        var s = await Query().FirstOrDefaultAsync(x => x.Barcode == barcode || x.ExternalBarcode == barcode) ?? throw NotFoundException.For("Пробірка зі штрихкодом", barcode);
        if (s.Order != null) await _db.Entry(s.Order).Collection(o => o.Samples).LoadAsync();
        return s;
    }

    public async Task<LabOrderSample> LoadAsync(string idOrBarcode)
    {
        var s = await Query().FirstOrDefaultAsync(x => x.Id == idOrBarcode || x.Barcode == idOrBarcode || x.ExternalBarcode == idOrBarcode) ?? throw NotFoundException.For("Пробірка", idOrBarcode);
        if (s.Order != null) await _db.Entry(s.Order).Collection(o => o.Samples).LoadAsync();
        return s;
    }

    public SampleDto ToDto(LabOrderSample s) => DtoMapper.ToDto(s, s.Order?.Tests ?? new List<LabOrderTest>(), _policy);

    /// <summary>Проба з ПІБ виконавців забору і прийому (картка проби на пункті забору і в прийомі).</summary>
    public async Task<SampleDto> ToDtoWithNamesAsync(LabOrderSample s)
    {
        var dto = ToDto(s);
        await SampleExecutors.FillAsync(_db, new[] { dto });
        return dto;
    }

    /// <param name="receivedFrom">Прийняті в лабораторії від цього моменту (будь-який подальший статус), найсвіжіші першими — список «Прийнято» на сторінці прийому.</param>
    public async Task<PagedResult<SampleDto>> ListAsync(string? status, string? barcode, string? orderId, PagingQuery paging, DateTime? receivedFrom = null)
    {
        var q = Query().AsNoTracking().Where(s => s.RecordState != RecordStates.Deleted);
        if (!string.IsNullOrWhiteSpace(status))
        {
            var statuses = status.ToUpperInvariant().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            q = q.Where(s => statuses.Contains(s.Status));
        }
        if (!string.IsNullOrWhiteSpace(barcode)) q = q.Where(s => s.Barcode.Contains(barcode));
        if (!string.IsNullOrWhiteSpace(orderId)) q = q.Where(s => s.OrderId == orderId);
        if (receivedFrom.HasValue)
        {
            var from = DateTime.SpecifyKind(receivedFrom.Value.ToUniversalTime(), DateTimeKind.Utc);
            q = q.Where(s => s.ReceivedAt != null && s.ReceivedAt >= from).OrderByDescending(s => s.ReceivedAt);
        }
        else q = q.OrderByDescending(s => s.Order!.IsUrgentCito).ThenByDescending(s => s.CreatedOn);
        var total = await q.CountAsync();
        var items = await q.Skip((paging.SafePage - 1) * paging.SafePageSize).Take(paging.SafePageSize).ToListAsync();
        var dtos = items.Select(ToDto).ToList();
        await SampleExecutors.FillAsync(_db, dtos);
        return new PagedResult<SampleDto> { Total = total, Page = paging.SafePage, PageSize = paging.SafePageSize, Items = dtos };
    }

    public async Task<SampleDto> CollectAsync(string barcode, CollectSampleRequest req)
    {
        var sample = await LoadByBarcodeAsync(barcode);
        var rule = _policy.Ensure(LisEntities.Sample, SampleActions.Collect, sample.Status, $"Пробірка {barcode}");
        if (req.Checklist != null && !req.Checklist.IdVerified) throw new ValidationException("Чек-лист забору: особу пацієнта не підтверджено");
        if (req.Checklist == null && await _db.Settings.AsNoTracking().Select(x => x.RequireCollectChecklist).FirstOrDefaultAsync())
            throw ValidationException.Field("checklist", "Чек-лист забору обов'язковий (налаштування клініки)");
        var clinic = await _db.Settings.AsNoTracking().FirstOrDefaultAsync();
        // FR-GAP-002 (ISO 15189 7.2.6): два ідентифікатори пацієнта — ПІБ + дата народження або документ; спосіб фіксується в пробі
        var idMethod = PatientIdentification.Verify(req.Checklist, sample.Order?.Patient, clinic?.RequireTwoPatientIdentifiers ?? false);
        string? collectionPointId = null;
        if (!string.IsNullOrWhiteSpace(req.CollectionPointId))
        {
            collectionPointId = req.CollectionPointId.Trim();
            if (!await _db.Divisions.AsNoTracking().AnyAsync(d => d.Id == collectionPointId)) throw ValidationException.Field("collectionPointId", "Пункт забору не знайдено");
        }
        if (clinic is { ModulePreanalytics: true })
        {
            if (!string.IsNullOrWhiteSpace(req.ExternalBarcode))
            {
                _policy.Require(nameof(ApplicationOperations.SampleExternalBarcodeBind));
                await ExternalBarcodes.BindAsync(_db, sample, req.ExternalBarcode, _current.EmployeeId);
            }
            if (clinic.PreprintedBarcodes && sample.ExternalBarcode == null)
                throw new ConflictException($"Пробірка {sample.Barcode}: у режимі попередньо надрукованих штрихкодів спершу відскануйте рулонний штрихкод пробірки") { Code = "EXTERNAL_BARCODE_REQUIRED" };
        }
        var before = sample.Status;
        sample.Status = rule.ToStatus!;
        sample.CollectedAt = req.CollectedAt ?? DateTime.UtcNow;
        sample.CollectedById = _current.EmployeeId;
        sample.VolumeMl = req.VolumeMl;
        sample.CollectChecklistJson = req.Checklist == null ? null : JsonSerializer.Serialize(req.Checklist);
        sample.PatientIdMethod = idMethod;
        // FR-PRE-001: пункт забору фіксується в пробі (з запиту забору або пункт реєстрації замовлення)
        sample.CollectionPointId = collectionPointId ?? sample.CollectionPointId ?? sample.Order?.DepartmentId;
        _state.RecomputeFromSamples(sample.Order!);
        _audit.Log("COLLECT", "lab_order_sample", sample.Id, new { status = before }, new { sample.Status, sample.CollectedAt, req.Checklist });
        await _db.SaveChangesAsync();
        return await ToDtoWithNamesAsync(sample);
    }

    public async Task<SampleDto> UncollectAsync(string barcode)
    {
        var sample = await LoadByBarcodeAsync(barcode);
        var rule = _policy.Ensure(LisEntities.Sample, SampleActions.Uncollect, sample.Status, $"Пробірка {barcode}");
        sample.Status = rule.ToStatus!;
        sample.CollectedAt = null; sample.CollectedById = null;
        if (sample.Order!.Status == OrderStatuses.Collected && sample.Order.Samples.All(s => s.Status == SampleStatuses.Pending)) sample.Order.Status = OrderStatuses.New;
        _audit.Log("UNCOLLECT", "lab_order_sample", sample.Id, null, new { sample.Status });
        await _db.SaveChangesAsync();
        return ToDto(sample);
    }

    public async Task<SampleDto> ReceiveAsync(string barcode, ReceiveSampleRequest req)
    {
        var sample = await LoadByBarcodeAsync(barcode);
        // F1: прийом одним скануванням із PENDING (забір + прийом) — якщо ввімкнено в налаштуваннях або для джерела направлення пропускається прийом
        if (sample.Status == SampleStatuses.Pending && await AllowsUncollectedAsync(sample.Order!)) CollectOnReceive(sample, "прийом одним скануванням");
        var rule = _policy.Ensure(LisEntities.Sample, SampleActions.Receive, sample.Status, $"Пробірка {barcode}");
        var before = sample.Status;
        sample.Status = rule.ToStatus!;
        sample.ReceivedAt = DateTime.UtcNow;
        sample.ReceivedById = _current.EmployeeId;
        sample.IsHemolyzed = req.IsHemolyzed; sample.IsLipemic = req.IsLipemic; sample.IsIcteric = req.IsIcteric; sample.IsClotted = req.IsClotted; sample.IsInsufficientVolume = req.IsInsufficientVolume;
        // FR-LOG-002: температура пробірки й порушення холодового ланцюга при прийомі (порушення не блокує прийом)
        if (req.TemperatureC.HasValue) sample.ReceiptTemperatureC = req.TemperatureC;
        if (req.IsColdChainViolated) SampleColdChain.Mark(sample, req.TemperatureC, ColdChainNoteOrThrow(req.ColdChainNote));
        _state.RecomputeFromSamples(sample.Order!);
        await _journal.RegisterSampleAsync(sample, sample.Order!);
        _audit.Log("RECEIVE", "lab_order_sample", sample.Id, new { status = before }, new { sample.Status, sample.ReceivedAt, req });
        await _db.SaveChangesAsync();
        return await ToDtoWithNamesAsync(sample);
    }

    /// <summary>F1: забір відмічається разом із прийомом (час — поточний, виконавець — відділення).</summary>
    private void CollectOnReceive(LabOrderSample sample, string how)
    {
        sample.Status = SampleStatuses.Collected;
        sample.CollectedAt ??= DateTime.UtcNow;
        _audit.Log("COLLECT_ON_RECEIVE", "lab_order_sample", sample.Id, new { status = SampleStatuses.Pending }, new { sample.Status, sample.CollectedAt }, how);
    }

    /// <summary>Джерела направлень, для яких етап прийому пропускається (F1).</summary>
    public static bool SkipsReception(LabSettings? s, LabOrder o) =>
        !string.IsNullOrWhiteSpace(s?.SkipReceptionSources) && s!.SkipReceptionSources!.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Contains(ReferralSources.Of(o));

    private async Task<bool> AllowsUncollectedAsync(LabOrder o)
    {
        var s = await _db.Settings.AsNoTracking().FirstOrDefaultAsync();
        return s is { ReceiveAllowsUncollected: true } || SkipsReception(s, o);
    }

    /// <summary>Технічний прийом (результат з аналізатора прийшов раніше за сканування прийому).
    /// F1: для джерела з пропуском етапу прийому — і з PENDING (забір + прийом у момент результату, з реальним часом).</summary>
    public void SystemReceive(LabOrderSample sample)
    {
        if (sample.Status == SampleStatuses.Pending && sample.Order != null && SkipsReception(_db.Settings.AsNoTracking().FirstOrDefault(), sample.Order))
            CollectOnReceive(sample, "етап прийому пропускається для джерела направлення");
        if (sample.Status is SampleStatuses.Collected or SampleStatuses.InTransit)
        {
            sample.Status = SampleStatuses.Received;
            sample.ReceivedAt ??= DateTime.UtcNow;
            if (sample.Order != null)
            {
                _state.RecomputeFromSamples(sample.Order);
                _journal.RegisterSampleAsync(sample, sample.Order).GetAwaiter().GetResult();
            }
        }
    }

    public async Task<object> RejectAsync(string barcode, RejectSampleRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Reason)) throw ValidationException.Field("reason", "Вкажіть причину відбраковки");
        var (reasonCode, reasonText) = await ReasonCatalog.ResolveRejectionAsync(_db, req.Reason);
        req.Reason = reasonText;
        var sample = await LoadByBarcodeAsync(barcode);
        var rule = _policy.Ensure(LisEntities.Sample, SampleActions.Reject, sample.Status, $"Пробірка {barcode}");
        var before = sample.Status;
        sample.Status = rule.ToStatus!;
        sample.RejectReason = req.Reason;
        sample.RejectReasonCode = reasonCode;
        var order = sample.Order!;
        var affected = order.Tests.Where(t => t.SampleId == sample.Id && !OrderTestStatuses.Final.Contains(t.Status)).ToList();
        foreach (var t in affected) { t.Status = OrderTestStatuses.Rejected; t.RejectReason = "Пробірку відбраковано: " + req.Reason; }
        _state.RecomputeFromSamples(order);
        _state.RecomputeCompletion(order);

        string? repeatOrderId = null;
        if (req.CreateRepeatOrder && affected.Count > 0)
        {
            var repeat = await _orders.BuildOrderAsync(new CreateOrderRequest
            {
                PatientId = order.PatientId, DoctorId = order.DoctorId, DepartmentId = order.DepartmentId, IsUrgentCito = order.IsUrgentCito, IsAnonymous = order.IsAnonymous,
                ClinicalNotes = $"Повторний забір (відбраковано пробірку {barcode}: {req.Reason}). Первинне замовлення {order.OrderNumber}",
                IsPregnant = order.IsPregnant, PregnancyWeek = order.PregnancyWeek, MenstrualPhase = order.MenstrualPhase, Icd10Code = order.Icd10Code,
                TestIds = affected.Select(t => t.TestId).Distinct().ToList()
            }, order.Id);
            repeatOrderId = repeat.Id;
        }
        _audit.Log("REJECT", "lab_order_sample", sample.Id, new { status = before }, new { sample.Status, req.Reason, repeatOrderId });
        // FR-GAP-034: відбраковка — невідповідність преаналітичного етапу (за налаштуванням NcRejectionMode); зберігається тим самим SaveChanges
        var nonconformity = await _nonconformities.RegisterSampleRejectionAsync(sample, req.Reason, reasonCode);
        await MisLabEvents.EmitSampleRejectedAsync(_db, order, sample, affected, reasonCode, req.Reason, repeatOrderId);
        await _db.SaveChangesAsync();
        return new { sample = ToDto(sample), repeatOrderId, rejectedTests = affected.Select(t => t.TestCode), nonconformityId = nonconformity?.Id, nonconformityNumber = nonconformity?.Number };
    }

    public async Task<SampleDto> UpdateAsync(string idOrBarcode, SampleFlagsRequest req)
    {
        var sample = await LoadAsync(idOrBarcode);
        if (sample.Status == SampleStatuses.Pending)
            _policy.Ensure(LisEntities.Sample, SampleActions.Replace, sample.Status, $"Пробірка {sample.Barcode}");
        else
            _policy.Ensure(LisEntities.Sample, SampleActions.EditFlags, sample.Status, $"Пробірка {sample.Barcode}");
        var before = new { sample.IsHemolyzed, sample.IsLipemic, sample.IsIcteric, sample.IsClotted, sample.IsInsufficientVolume, sample.IsColdChainViolated, sample.ColdChainNote, sample.VolumeMl, sample.TubeTypeId, sample.BiomaterialTypeId };
        if (req.IsHemolyzed.HasValue) sample.IsHemolyzed = req.IsHemolyzed.Value;
        if (req.IsLipemic.HasValue) sample.IsLipemic = req.IsLipemic.Value;
        if (req.IsIcteric.HasValue) sample.IsIcteric = req.IsIcteric.Value;
        if (req.IsClotted.HasValue) sample.IsClotted = req.IsClotted.Value;
        if (req.IsInsufficientVolume.HasValue) sample.IsInsufficientVolume = req.IsInsufficientVolume.Value;
        if (req.IsColdChainViolated == true) SampleColdChain.Mark(sample, null, ColdChainNoteOrThrow(req.ColdChainNote));
        else if (req.IsColdChainViolated == false && sample.IsColdChainViolated)
        {
            // зняття позначки — лише з причиною (журнал аудиту зберігає попереднє пояснення)
            if (string.IsNullOrWhiteSpace(req.ColdChainNote)) throw ValidationException.Field("coldChainNote", "Вкажіть причину зняття позначки порушення холодового ланцюга");
            sample.IsColdChainViolated = false;
            sample.ColdChainNote = null;
        }
        if (req.VolumeMl.HasValue) sample.VolumeMl = req.VolumeMl;
        if (req.TubeTypeId.HasValue || req.BiomaterialTypeId.HasValue)
        {
            if (sample.Status != SampleStatuses.Pending) throw new ConflictException("Тип пробірки/біоматеріалу можна змінити лише до забору");
            if (req.TubeTypeId.HasValue) sample.TubeTypeId = req.TubeTypeId.Value;
            if (req.BiomaterialTypeId.HasValue) sample.BiomaterialTypeId = req.BiomaterialTypeId.Value;
        }
        _audit.Log("UPDATE", "lab_order_sample", sample.Id, before, req);
        await _db.SaveChangesAsync();
        return ToDto(await LoadAsync(sample.Id));
    }

    /// <summary>Позначка порушення холодового ланцюга вручну потребує пояснення (що сталося, яка температура).</summary>
    private static string ColdChainNoteOrThrow(string? note) => string.IsNullOrWhiteSpace(note)
        ? throw ValidationException.Field("coldChainNote", "Опишіть порушення холодового ланцюга (температура, тривалість, обставини)")
        : note.Trim();

    /// <summary>Заміна пробірки: новий штрихкод, статус PENDING, тести лишаються прив'язаними.</summary>
    public async Task<SampleDto> ReplaceAsync(string idOrBarcode)
    {
        var sample = await LoadAsync(idOrBarcode);
        _policy.Ensure(LisEntities.Sample, SampleActions.Replace, sample.Status, $"Пробірка {sample.Barcode}");
        var oldBarcode = sample.Barcode;
        sample.Barcode = await _numerators.NextSampleBarcodeAsync(sample.Order!);
        sample.Status = SampleStatuses.Pending;
        sample.CollectedAt = null; sample.CollectedById = null; sample.ReceivedAt = null; sample.RejectReason = null;
        sample.IsHemolyzed = sample.IsLipemic = sample.IsIcteric = sample.IsClotted = sample.IsInsufficientVolume = false;
        SampleColdChain.Clear(sample);
        foreach (var t in sample.Order!.Tests.Where(t => t.SampleId == sample.Id && t.Status == OrderTestStatuses.Rejected)) { t.Status = OrderTestStatuses.Pending; t.RejectReason = null; }
        if (sample.Order.Status == OrderStatuses.Rejected) sample.Order.Status = OrderStatuses.New;
        _audit.Log("REPLACE", "lab_order_sample", sample.Id, new { barcode = oldBarcode }, new { sample.Barcode });
        await _db.SaveChangesAsync();
        return ToDto(sample);
    }

    public async Task DeleteAsync(string idOrBarcode)
    {
        var sample = await LoadAsync(idOrBarcode);
        _policy.Ensure(LisEntities.Sample, SampleActions.Delete, sample.Status, $"Пробірка {sample.Barcode}");
        var tests = sample.Order!.Tests.Where(t => t.SampleId == sample.Id).ToList();
        if (tests.Count > 0) throw new ConflictException($"Пробірка містить тести ({string.Join(", ", tests.Select(t => t.TestCode))}) — спочатку перенесіть їх на іншу пробірку");
        _db.Samples.Remove(sample);
        _audit.Log("DELETE", "lab_order_sample", sample.Id, new { sample.Barcode }, null);
        await _db.SaveChangesAsync();
    }

    public async Task<SampleDto> TransitionAsync(string idOrBarcode, string action)
    {
        var sample = await LoadAsync(idOrBarcode);
        var rule = _policy.Ensure(LisEntities.Sample, action.ToUpperInvariant(), sample.Status, $"Пробірка {sample.Barcode}");
        if (rule.ToStatus == null) throw new ValidationException($"Дія {action} не є переходом статусу");
        var before = sample.Status;
        sample.Status = rule.ToStatus;
        if (rule.ToStatus == SampleStatuses.Disposed)
        {
            foreach (var cell in await _db.Cells.Where(c => c.SampleId == sample.Id && !c.IsDisposed).ToListAsync())
            { cell.IsDisposed = true; cell.DisposedAt = DateTime.UtcNow; cell.DisposalReason = "Утилізовано"; }
        }
        _state.RecomputeFromSamples(sample.Order!);
        _audit.Log(action.ToUpperInvariant(), "lab_order_sample", sample.Id, new { status = before }, new { sample.Status });
        await _db.SaveChangesAsync();
        return ToDto(sample);
    }

    public LabelDto BuildLabel(LabOrderSample sample)
    {
        var patientName = ConfidentialPolicy.PrintedPatientName(sample.Order); // FR-GAP-004: анонімне замовлення — на етикетці лише код
        var tube = sample.TubeType?.Name ?? "";
        var at = sample.CollectedAt ?? sample.Order?.OrderDatetime ?? DateTime.UtcNow;
        var referralNumber = sample.Order?.Referral?.RefNumber ?? sample.Order?.PaperReferral?.RefNumber;
        var sym = TubeBarcodeGenerator.DefaultSymbology;
        return new LabelDto
        {
            Barcode = sample.Barcode,
            Zpl = ZplLabelBuilder.Build(sample.Barcode, patientName, tube, at.ToLocalTime(), sample.Order?.OrderNumber, referralNumber, sym),
            Svg = TubeBarcodeGenerator.RenderSvg(sample.Barcode, sym),
            PatientName = patientName,
            PatientBirthDate = sample.Order?.IsAnonymous == true ? null : sample.Order?.Patient?.Birthday,
            Tube = tube,
            TubeColor = sample.TubeType?.ColorCode,
            OrderNumber = sample.Order?.OrderNumber ?? "",
            ReferralNumber = referralNumber,
            CollectedAt = sample.CollectedAt,
            Symbology = sym,
            TestCodes = sample.Order?.Tests.Where(t => t.SampleId == sample.Id).Select(t => t.TestCode).ToList() ?? new(),
            IsCito = sample.Order?.IsUrgentCito ?? false
        };
    }

    public async Task<LabelDto> LabelAsync(string barcode) => BuildLabel(await LoadByBarcodeAsync(barcode));

    public async Task<List<LabelDto>> LabelsForOrderAsync(string orderId)
    {
        var samples = await Query().AsNoTracking().Where(s => s.OrderId == orderId).OrderBy(s => s.GroupNumb).ToListAsync();
        if (samples.Count == 0 && !await _db.Orders.AnyAsync(o => o.Id == orderId)) throw NotFoundException.For("Замовлення", orderId);
        return samples.Select(BuildLabel).ToList();
    }

    public async Task<byte[]> LabelPdfAsync(string barcode, string? size = null)
    {
        var label = await LabelAsync(barcode);
        return _labelPdf.GenerateLabelsPdf(new[] { label }, size);
    }

    public async Task<byte[]> LabelsPdfForOrderAsync(string orderId, string? size = null)
    {
        var labels = await LabelsForOrderAsync(orderId);
        return _labelPdf.GenerateLabelsPdf(labels, size);
    }
}

/// <summary>ПІБ виконавців забору і прийому для проб (один запит до довідника співробітників).</summary>
public static class SampleExecutors
{
    public static async Task FillAsync(LisDbContext db, IEnumerable<SampleDto> samples)
    {
        var list = samples.ToList();
        var ids = list.SelectMany(s => new[] { s.CollectedById, s.ReceivedById }).Where(id => !string.IsNullOrEmpty(id)).Select(id => id!).Distinct().ToList();
        if (ids.Count == 0) return;
        var names = await db.Employees.AsNoTracking().Where(e => ids.Contains(e.Id)).Select(e => new { e.Id, e.Caption }).ToDictionaryAsync(e => e.Id, e => e.Caption ?? "");
        foreach (var s in list)
        {
            if (s.CollectedById != null && names.TryGetValue(s.CollectedById, out var c) && c.Length > 0) s.CollectedByName = c;
            if (s.ReceivedById != null && names.TryGetValue(s.ReceivedById, out var r) && r.Length > 0) s.ReceivedByName = r;
        }
    }
}
