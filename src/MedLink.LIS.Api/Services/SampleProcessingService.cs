// Етапи обробки проби та алікотування (ISO 15189 преаналітична простежуваність, CLSI): дочірні проби з похідними
// ідентифікаторами (parent-A1, S26-00123-1, S26-00123-1-HE), дерево проб, події етапів за шаблоном робочого процесу секції
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class SplitSampleRequest
{
    public int Count { get; set; } = 1;
    public double? VolumeEachMl { get; set; }
    /// <summary>ALIQUOT | CASSETTE | BLOCK | SLIDE | CULTURE_PLATE | DILUTION</summary>
    public string DerivationType { get; set; } = "ALIQUOT";
    /// <summary>Секції, тести яких переносяться на дочірні проби (i-та секція → i-та дочірня, інакше всі на першу).</summary>
    public List<string>? TargetSectionIds { get; set; }
    /// <summary>Код фарбування для скелець (суфікс), типово HE.</summary>
    public string? StainCode { get; set; }
    public string? ContainerType { get; set; }
}

public sealed class StageRequest
{
    public string StageCode { get; set; } = "";
    public string? Note { get; set; }
    public double? Temperature { get; set; }
    public string? InstrumentId { get; set; }
    public Dictionary<string, object?>? Data { get; set; }
    public int? RetentionDays { get; set; }
}

public sealed class SampleProcessingService
{
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly SampleService _samples;
    private readonly RouteControlService _route;

    public SampleProcessingService(LisDbContext db, IAuditService audit, ICurrentEmployee current, SampleService samples, RouteControlService route)
    {
        _db = db; _audit = audit; _current = current; _samples = samples; _route = route;
    }

    public static string ChildBarcode(string parentBarcode, string derivationType, int index, string? stainCode) => derivationType switch
    {
        DerivationTypes.Aliquot => $"{parentBarcode}-A{index}",
        DerivationTypes.Dilution => $"{parentBarcode}-D{index}",
        DerivationTypes.Cassette => $"{parentBarcode}-{index}",
        DerivationTypes.Block => index == 1 ? $"{parentBarcode}-B" : $"{parentBarcode}-B{index}",
        DerivationTypes.Slide => index == 1 ? $"{parentBarcode}-{(stainCode ?? "HE").ToUpperInvariant()}" : $"{parentBarcode}-{(stainCode ?? "HE").ToUpperInvariant()}{index}",
        DerivationTypes.CulturePlate => $"{parentBarcode}-P{index}",
        _ => $"{parentBarcode}-{index}"
    };

    public async Task<object> SplitAsync(string barcode, SplitSampleRequest req)
    {
        if (req.Count is < 1 or > 50) throw ValidationException.Field("count", "Кількість дочірніх проб 1..50");
        if (!DerivationTypes.All.Contains(req.DerivationType) || req.DerivationType == DerivationTypes.Primary) throw ValidationException.Field("derivationType", "ALIQUOT | CASSETTE | BLOCK | SLIDE | CULTURE_PLATE | DILUTION");
        var parent = await _samples.LoadByBarcodeAsync(barcode);
        if (parent.Status is not (SampleStatuses.Received or SampleStatuses.Processing or SampleStatuses.Stored))
            throw new ConflictException($"Проба {barcode} має статус «{UkLabels.Status(LisEntities.Sample, parent.Status)}»: розділити можна тільки прийняті проби");
        if (req.VolumeEachMl.HasValue && parent.VolumeMl.HasValue && req.VolumeEachMl.Value * req.Count > parent.VolumeMl.Value + 1e-9)
            throw new ConflictException($"Недостатньо об'єму: {parent.VolumeMl} мл < {req.Count} × {req.VolumeEachMl} мл");
        var order = parent.Order!;
        var sections = new List<LabSection>();
        foreach (var sid in req.TargetSectionIds ?? new())
            sections.Add(await _db.Sections.FirstOrDefaultAsync(s => s.Id == sid || s.Code == sid) ?? throw NotFoundException.For("Підрозділ лабораторії", sid));

        var existingChildren = await _db.Samples.CountAsync(s => s.ParentSampleId == parent.Id && s.DerivationType == req.DerivationType);
        var children = new List<LabOrderSample>();
        for (var i = 1; i <= req.Count; i++)
        {
            var idx = existingChildren + i;
            var childBarcode = ChildBarcode(parent.Barcode, req.DerivationType, idx, req.StainCode);
            if (await _db.Samples.AnyAsync(s => s.Barcode == childBarcode)) throw new ConflictException($"Штрихкод {childBarcode} вже існує");
            var child = new LabOrderSample
            {
                OrderId = order.Id, Barcode = childBarcode, TubeTypeId = parent.TubeTypeId, BiomaterialTypeId = parent.BiomaterialTypeId, GroupNumb = order.Samples.Count + i,
                ParentSampleId = parent.Id, DerivationType = req.DerivationType, DerivationIndex = idx, ContainerType = req.ContainerType ?? DefaultContainer(req.DerivationType),
                LabSectionId = sections.Count > 0 ? sections[Math.Min(i - 1, sections.Count - 1)].Id : parent.LabSectionId,
                Status = SampleStatuses.Received, CollectedAt = parent.CollectedAt, CollectedById = parent.CollectedById, ReceivedAt = DateTime.UtcNow, ReceivedById = _current.EmployeeId,
                VolumeMl = req.VolumeEachMl, CurrentStage = req.DerivationType == DerivationTypes.Aliquot ? "ALIQUOTED" : null
            };
            _db.Samples.Add(child);
            children.Add(child);
        }
        if (req.VolumeEachMl.HasValue && parent.VolumeMl.HasValue) parent.VolumeMl = Math.Round(parent.VolumeMl.Value - req.VolumeEachMl.Value * req.Count, 2);
        if (parent.Status == SampleStatuses.Received) parent.Status = SampleStatuses.Processing;

        // Перенесення тестів цільових секцій на дочірні проби
        var moved = new List<object>();
        if (sections.Count > 0)
        {
            var testIds = order.Tests.Where(t => t.SampleId == parent.Id).Select(t => t.TestId).Distinct().ToList();
            var defs = await _db.Tests.AsNoTracking().Where(t => testIds.Contains(t.Id)).Select(t => new { t.Id, t.LabSectionId }).ToListAsync();
            foreach (var t in order.Tests.Where(t => t.SampleId == parent.Id && !OrderTestStatuses.Final.Contains(t.Status)))
            {
                var sid = defs.FirstOrDefault(d => d.Id == t.TestId)?.LabSectionId;
                var sIdx = sections.FindIndex(s => s.Id == sid);
                if (sIdx < 0) continue;
                var target = children[Math.Min(sIdx, children.Count - 1)];
                t.SampleId = target.Id;
                moved.Add(new { orderTestId = t.Id, t.TestCode, toBarcode = target.Barcode });
            }
        }
        _audit.Log("SPLIT", "lab_order_sample", parent.Id, new { parent.Barcode, parent.VolumeMl }, new { req.DerivationType, children = children.Select(c => c.Barcode), moved });
        await _db.SaveChangesAsync();

        var labels = new List<LabelDto>();
        foreach (var c in children) labels.Add(_samples.BuildLabel(await _samples.LoadAsync(c.Id)));
        var tubePlan = await TubePlanAfterSplitAsync(order.Id);
        return new { tubePlan, parentBarcode = parent.Barcode, parentStatus = parent.Status, parentVolumeMl = parent.VolumeMl, children = children.Select(c => new { c.Id, c.Barcode, c.DerivationType, c.DerivationIndex, c.LabSectionId, c.VolumeMl, c.Status }), movedTests = moved, labels };
    }

    /// <summary>
    /// План пробірок направлення після поділу проби: кожна діюча пробірка (первинна й похідні) з об'ємом, підрозділом і дослідженнями, що на ній лишилися.
    /// Дослідження без пробірки й первинні пробірки без досліджень (усе перенесено на похідні) виносяться окремо.
    /// </summary>
    public async Task<object> TubePlanAfterSplitAsync(string orderId)
    {
        var samples = await _db.Samples.AsNoTracking().Include(s => s.TubeType).Include(s => s.LabSection)
            .Where(s => s.OrderId == orderId && s.Status != SampleStatuses.Rejected && s.Status != SampleStatuses.Disposed && s.RecordState != RecordStates.Deleted).OrderBy(s => s.GroupNumb).ToListAsync();
        var tests = await _db.OrderTests.AsNoTracking().Where(t => t.OrderId == orderId && t.Status != OrderTestStatuses.Rejected && t.RecordState != RecordStates.Deleted).ToListAsync();
        var parents = samples.ToDictionary(s => s.Id, s => s.Barcode);
        var tubes = samples.Select(s => new
        {
            sampleId = s.Id, s.Barcode, s.Status, derivationType = s.DerivationType, parentBarcode = s.ParentSampleId != null && parents.TryGetValue(s.ParentSampleId, out var pb) ? pb : null,
            tube = s.TubeType?.Name, s.VolumeMl, labSectionName = s.LabSection?.Name,
            tests = tests.Where(t => t.SampleId == s.Id).OrderBy(t => t.DisplayOrder).Select(t => t.TestCode).ToList()
        }).ToList();
        var ids = samples.Select(s => s.Id).ToHashSet();
        return new
        {
            tubesCount = tubes.Count, derived = tubes.Count(t => t.parentBarcode != null), tubes,
            testsWithoutTube = tests.Where(t => t.SampleId == null || !ids.Contains(t.SampleId)).Select(t => t.TestCode).ToList(),
            emptyTubes = tubes.Where(t => t.tests.Count == 0 && t.derivationType == DerivationTypes.Primary).Select(t => t.Barcode).ToList()
        };
    }

    private static string DefaultContainer(string derivationType) => derivationType switch
    {
        DerivationTypes.Aliquot => "Мікропробірка 1.5 мл", DerivationTypes.Cassette => "Гістологічна касета", DerivationTypes.Block => "Парафіновий блок",
        DerivationTypes.Slide => "Предметне скло", DerivationTypes.CulturePlate => "Чашка Петрі", DerivationTypes.Dilution => "Мікропробірка (розведення)", _ => "Контейнер"
    };

    public async Task<object> TreeAsync(string barcode)
    {
        var sample = await _samples.LoadByBarcodeAsync(barcode);
        var root = sample;
        while (root.ParentSampleId != null) root = await _samples.LoadAsync(root.ParentSampleId);
        var all = await _db.Samples.AsNoTracking().Include(s => s.TubeType).Include(s => s.LabSection).Where(s => s.OrderId == root.OrderId).ToListAsync();
        var tests = await _db.OrderTests.AsNoTracking().Where(t => t.OrderId == root.OrderId).Select(t => new { t.Id, t.SampleId, t.TestCode, t.Status }).ToListAsync();
        object Node(LabOrderSample s) => new
        {
            s.Id, s.Barcode, s.DerivationType, s.DerivationIndex, s.ContainerType, s.Status, s.CurrentStage, s.VolumeMl, s.LabSectionId, labSectionName = s.LabSection?.Name, tubeType = s.TubeType?.Name,
            tests = tests.Where(t => t.SampleId == s.Id).Select(t => new { t.Id, t.TestCode, t.Status }),
            children = all.Where(c => c.ParentSampleId == s.Id).OrderBy(c => c.DerivationIndex).Select(Node)
        };
        return new { orderId = root.OrderId, requestedBarcode = barcode, root = Node(root) };
    }

    // ------------------------------------------------------------------ stages
    public static readonly string[] StorageStages = { "STORED", "ARCHIVED" };

    public static int DefaultRetentionDays(string? sectionType) => sectionType switch
    {
        "PATHOLOGY" or "CYTOLOGY" => 3650,
        "GENETICS" => 365,
        "MICROBIOLOGY" => 30,
        _ => 7
    };

    private async Task<LabSection?> SectionForSampleAsync(LabOrderSample sample)
    {
        var sectionId = sample.LabSectionId;
        if (sectionId == null)
        {
            var testIds = await _db.OrderTests.AsNoTracking().Where(t => t.SampleId == sample.Id).Select(t => t.TestId).ToListAsync();
            sectionId = await _db.Tests.AsNoTracking().Where(t => testIds.Contains(t.Id) && t.LabSectionId != null).Select(t => t.LabSectionId).FirstOrDefaultAsync();
        }
        return sectionId == null ? null : await _db.Sections.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sectionId);
    }

    public async Task<LabWorkflowTemplate> TemplateForSampleAsync(LabOrderSample sample)
    {
        var code = (await SectionForSampleAsync(sample))?.WorkflowTemplateCode ?? "CLINICAL";
        return await _db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Code == code)
               ?? await _db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Code == "CLINICAL")
               ?? throw new ConflictException("Шаблони робочих процесів не налаштовано");
    }

    public async Task<object> AddStageAsync(string barcode, StageRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.StageCode)) throw ValidationException.Field("stageCode", "Вкажіть код етапу");
        var sample = await _samples.LoadByBarcodeAsync(barcode);
        if (sample.Status is SampleStatuses.Disposed or SampleStatuses.Rejected)
            throw new ConflictException($"Проба {sample.Barcode} {(sample.Status == SampleStatuses.Disposed ? "утилізована" : "відбракована")} — нові етапи не фіксуються");
        var section = await SectionForSampleAsync(sample);
        var template = await TemplateForSampleAsync(sample);
        var stages = template.Stages;
        var code = req.StageCode.Trim().ToUpperInvariant();
        var newIdx = stages.FindIndex(s => s.Code == code);
        if (newIdx < 0) throw new ValidationException($"Етап '{code}' відсутній у шаблоні {template.Code}. Доступні: {string.Join(" → ", stages.Select(s => s.Code))}");
        if (req.RetentionDays is <= 0) throw ValidationException.Field("retentionDays", "Термін зберігання — додатна кількість діб");
        if (sample.CurrentStage == null)
        {
            var skipped = stages.Skip(1).Take(Math.Max(0, newIdx - 1)).Where(s => s.IsRequired).Select(s => s.Code).ToList();
            if (skipped.Count > 0 && stages[0].AllowedNext.Count == 0) throw new ConflictException($"Пропущено обов'язкові етапи: {string.Join(", ", skipped)}");
        }
        else
        {
            var curIdx = stages.FindIndex(s => s.Code == sample.CurrentStage);
            if (curIdx >= 0)
            {
                if (newIdx <= curIdx) throw new ConflictException($"Етап {code} не може йти після {sample.CurrentStage} (рух лише вперед за шаблоном {template.Code})");
                var cur = stages[curIdx];
                if (cur.AllowedNext.Count > 0 && !cur.AllowedNext.Contains(code)) throw new ConflictException($"Після {sample.CurrentStage} дозволені етапи: {string.Join(", ", cur.AllowedNext)}");
                var skippedRequired = stages.Skip(curIdx + 1).Take(newIdx - curIdx - 1).Where(s => s.IsRequired).Select(s => s.Code).ToList();
                if (skippedRequired.Count > 0 && cur.AllowedNext.Count == 0) throw new ConflictException($"Пропущено обов'язкові етапи: {string.Join(", ", skippedRequired)}");
            }
        }
        var now = DateTime.UtcNow;
        var data = req.Data == null ? new Dictionary<string, object?>() : new Dictionary<string, object?>(req.Data);
        DateTime? retainUntil = null;
        if (StorageStages.Contains(code))
        {
            var days = req.RetentionDays ?? DefaultRetentionDays(section?.SectionType);
            retainUntil = now.Date.AddDays(days);
            data["retentionDays"] = days; data["retainUntil"] = retainUntil;
        }
        var ev = new LabSampleStageEvent { SampleId = sample.Id, StageCode = code, At = now, ById = _current.EmployeeId, Note = req.Note, Temperature = req.Temperature, InstrumentId = req.InstrumentId, DataJson = data.Count == 0 ? null : JsonSerializer.Serialize(data) };
        _db.StageEvents.Add(ev);
        var before = sample.CurrentStage;
        sample.CurrentStage = code;
        // Синхронізація статусу проби з етапом
        if (code is "STORED") sample.Status = SampleStatuses.Stored;
        else if (code is "DISPOSED") sample.Status = SampleStatuses.Disposed;
        else if (code is "ARCHIVED") sample.Status = SampleStatuses.Stored;
        else if (sample.Status == SampleStatuses.Received && newIdx > 0) sample.Status = SampleStatuses.Processing;
        _audit.Log("STAGE", "lab_sample_stage_event", ev.Id, new { stage = before }, new { sample.Barcode, code, req.Note, req.Temperature, req.InstrumentId, retainUntil });
        // FR-ROU: контроль за технологічною картою (пропуски, порядок, прилад, допуск, прострочення попереднього етапу); фіксацію етапу не блокує
        var deviationReason = req.Data != null && req.Data.TryGetValue("deviationReason", out var dr) ? dr?.ToString() : null;
        await _route.OnStageRecordedAsync(sample, ev, deviationReason);
        await _db.SaveChangesAsync();
        return new { sampleId = sample.Id, sample.Barcode, template = template.Code, currentStage = sample.CurrentStage, sampleStatus = sample.Status, eventId = ev.Id, at = ev.At, retainUntil,
            nextStages = stages.Skip(newIdx + 1).Where(s => stages[newIdx].AllowedNext.Count == 0 || stages[newIdx].AllowedNext.Contains(s.Code)).Select(s => new { s.Code, s.Name, s.IsRequired }) };
    }

    public async Task<object> StagesAsync(string barcode)
    {
        var sample = await _samples.LoadByBarcodeAsync(barcode);
        var template = await TemplateForSampleAsync(sample);
        var events = await _db.StageEvents.AsNoTracking().Where(e => e.SampleId == sample.Id).OrderBy(e => e.At).ToListAsync();
        var employees = await _db.Employees.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.Caption ?? "");
        return new
        {
            sampleId = sample.Id, sample.Barcode, currentStage = sample.CurrentStage, template = new { template.Code, template.Name, stages = template.Stages },
            events = events.Select(e => new { e.Id, e.StageCode, stageName = template.Stages.FirstOrDefault(s => s.Code == e.StageCode)?.Name, e.At, e.ById, byName = e.ById != null && employees.TryGetValue(e.ById, out var n) ? n : null, e.Note, e.Temperature, e.InstrumentId, data = e.DataJson == null ? null : JsonSerializer.Deserialize<object>(e.DataJson) }),
            timeline = Timeline(template.Stages, events, sample.ReceivedAt),
            totalMinutes = sample.ReceivedAt.HasValue && events.Count > 0 ? Math.Round((events[^1].At - sample.ReceivedAt.Value).TotalMinutes, 1) : (double?)null
        };
    }

    internal static List<object> Timeline(List<WorkflowStage> stages, List<LabSampleStageEvent> events, DateTime? receivedAt)
    {
        var result = new List<object>();
        var prev = receivedAt;
        foreach (var s in stages)
        {
            var at = events.FirstOrDefault(e => e.StageCode == s.Code)?.At;
            double? minutes = at.HasValue && prev.HasValue && at >= prev ? Math.Round((at.Value - prev.Value).TotalMinutes, 1) : null;
            result.Add(new { s.Code, s.Name, s.IsRequired, done = at.HasValue, at, minutesFromPrevious = minutes });
            if (at.HasValue) prev = at;
        }
        return result;
    }

    public async Task DeleteStageEventAsync(string eventId)
    {
        var ev = await _db.StageEvents.Include(e => e.Sample).FirstOrDefaultAsync(e => e.Id == eventId) ?? throw NotFoundException.For("Подія етапу", eventId);
        _db.StageEvents.Remove(ev);
        if (ev.Sample != null && ev.Sample.CurrentStage == ev.StageCode)
            ev.Sample.CurrentStage = await _db.StageEvents.Where(e => e.SampleId == ev.SampleId && e.Id != eventId).OrderByDescending(e => e.At).Select(e => e.StageCode).FirstOrDefaultAsync();
        _audit.Log("DELETE", "lab_sample_stage_event", eventId, new { ev.StageCode }, null);
        await _db.SaveChangesAsync();
    }

    public async Task<List<LabWorkflowTemplate>> TemplatesAsync() => await _db.WorkflowTemplates.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.Code).ToListAsync();

    public async Task<LabWorkflowTemplate> UpsertTemplateAsync(string code, string name, List<WorkflowStage> stages)
    {
        if (string.IsNullOrWhiteSpace(code)) throw ValidationException.Field("code", "Вкажіть код шаблону");
        if (string.IsNullOrWhiteSpace(name)) throw ValidationException.Field("name", "Вкажіть назву шаблону");
        if (stages.Count == 0) throw ValidationException.Field("stages", "Шаблон має містити хоча б один етап");
        foreach (var st in stages)
        {
            if (string.IsNullOrWhiteSpace(st.Code) || string.IsNullOrWhiteSpace(st.Name)) throw ValidationException.Field("stages", "Кожен етап має код і назву");
            st.Code = st.Code.Trim().ToUpperInvariant(); st.Name = st.Name.Trim();
            st.AllowedNext = (st.AllowedNext ?? new()).Select(x => x.Trim().ToUpperInvariant()).Where(x => x.Length > 0).Distinct().ToList();
        }
        var dup = stages.GroupBy(x => x.Code).FirstOrDefault(g => g.Count() > 1)?.Key;
        if (dup != null) throw ValidationException.Field("stages", $"Етап {dup} повторюється");
        for (var i = 0; i < stages.Count; i++)
        {
            var bad = stages[i].AllowedNext.FirstOrDefault(x => stages.FindIndex(s => s.Code == x) <= i);
            if (bad != null) throw ValidationException.Field("stages", $"Етап {stages[i].Code}: дозволений наступний {bad} відсутній у шаблоні або стоїть раніше (рух лише вперед)");
        }
        var t = await _db.WorkflowTemplates.FirstOrDefaultAsync(x => x.Code == code.ToUpperInvariant());
        if (t == null) { t = new LabWorkflowTemplate { Code = code.ToUpperInvariant() }; _db.WorkflowTemplates.Add(t); }
        t.Name = name; t.Stages = stages; t.IsActive = true;
        _audit.Log("UPSERT", "lab_workflow_template", t.Code, null, new { name, stages = stages.Select(s => s.Code) });
        await _db.SaveChangesAsync();
        return t;
    }
}
