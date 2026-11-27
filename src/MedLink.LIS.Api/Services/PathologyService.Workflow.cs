// Патоморфологія, доповнення до PathologyService (ТЗ 22.3–22.10): відповідь направника на запит (FR-PAT-002), етикетки справи (FR-PAT-006),
// дзеркалення візиту SimplexMED у перехідний період SMED-8714 (FR-PAT-009), черги етапів (FR-PAT-024), списання антитіл/реагентів
// зі складу з лотом і строком придатності (FR-PAT-027), задачі завідувачу за простроченим поверненням з архіву (FR-PAT-072),
// сторінка «Продовження п. 17/18» і джерела автозаповнення 014/о (FR-PAT-082, 083), ведення довідника МКХ-О (FR-PAT-101).
// Права перевіряються атрибутами OperationRight у PathologyController, як і решта дій модуля.
using System.Text.Json;
using System.Text.RegularExpressions;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Services.Notifications;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class PathQueryAnswerRequest
{
    public string Text { get; set; } = "";
    /// <summary>Хто відповів (лікар-направник); порожньо — направник із направлення.</summary>
    public string? Author { get; set; }
}

public sealed class PathReagentRequest
{
    /// <summary>Лот складу (lab_reagent_lot); порожньо — придатний лот з найближчим строком (FEFO) для маркера/методики скельця.</summary>
    public string? LotId { get; set; }
}

public sealed class PathArchiveTaskCloseRequest { public string? Note { get; set; } }

public sealed class PathIcdoRequest
{
    /// <summary>TOPO | MORPH</summary>
    public string Axis { get; set; } = "";
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Version { get; set; }
}

public sealed partial class PathologyService
{
    /// <summary>Кабінет SimplexMED, у якому МІС створює візит у перехідний період (FR-PAT-009).</summary>
    public const string SimplexCabinet = "Патологоанатомічне відділення";
    /// <summary>Групи послуг МІС патоморфології, що потрапляють у ЛІС у перехідний період SMED-8714.</summary>
    public static readonly string[] SimplexServiceGroups = { "21729", "21730" };
    /// <summary>Довжина тексту п. 17/18, після якої текст переноситься на сторінку «Продовження п. 17/18» (FR-PAT-082).</summary>
    public const int Form014InlineChars = 900;
    public const int Form014InlineLines = 12;

    /// <summary>Група послуг МІС справи: з довідника типів матеріалу, інакше — за видом (біопсія/консультація 21729, решта 21730).</summary>
    private static string ServiceGroupOf(LabOrder o, LabPathMaterialType? type) =>
        !string.IsNullOrWhiteSpace(type?.ServiceGroup) ? type!.ServiceGroup! : o.PathologyKind is PathKinds.Biopsy or PathKinds.Consult ? "21729" : "21730";

    /// <summary>FR-PAT-009: подія для МІС про створення візиту в кабінеті «Патологоанатомічне відділення» SimplexMED (якщо ввімкнено налаштування).</summary>
    private void MirrorToSimplex(LabOrder o, LabPathReferral r, LabSettings settings, LabPathMaterialType? type)
    {
        if (!settings.PathologyMirrorToSimplexCabinet) return;
        var group = ServiceGroupOf(o, type);
        if (!SimplexServiceGroups.Contains(group)) return;
        MisReferralService.EmitFor(_db, o, MisEvents.SimplexVisit, new
        {
            o.CaseNo, cabinet = SimplexCabinet, serviceGroup = group, patientId = o.PatientId, kind = o.PathologyKind, receivedAt = r.AcceptedAt, misReferralNumber = o.MisReferralNumber
        });
    }

    // ------------------------------------------------------------------ FR-PAT-002: відповідь направника
    /// <summary>Відповідь лікаря-направника на запит уточнення: вхідна подія QUERY_ANSWER у подіях справи (до МІС не надсилається) і запис у журнал етапів.</summary>
    public async Task<object> QueryAnswerAsync(string id, PathQueryAnswerRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Text)) throw ValidationException.Field("text", "Текст відповіді обов'язковий");
        var (o, r) = await LoadAsync(id);
        if (!await _db.MisEvents.AsNoTracking().AnyAsync(e => e.OrderId == o.Id && e.Event == MisEvents.Query))
            throw new ConflictException("Запиту уточнення направнику за цією справою не було");
        var now = DateTime.UtcNow;
        var author = string.IsNullOrWhiteSpace(req.Author) ? r.ReferringDoctor : req.Author.Trim();
        _db.MisEvents.Add(new LabMisEventLog
        {
            OrderId = o.Id, MisReferralId = o.MisReferralId, Event = MisEvents.QueryAnswer, At = now,
            Payload = JsonSerializer.Serialize(new { direction = "IN", text = req.Text.Trim(), author, recordedBy = Who() }, JsonDefaults.Options),
            // вхідна подія: доставляти в МІС нічого не потрібно
            Status = MisDeliveryStatuses.Delivered, DeliveredAt = now
        });
        Log(o, r.Stage, comment: $"Відповідь направника{(author == null ? "" : $" ({author})")}: {req.Text.Trim()}");
        _audit.Log("PATH_QUERY_ANSWER", "lab_order", o.Id, null, new { author });
        await _db.SaveChangesAsync();
        return await CaseAsync(o.Id);
    }

    // ------------------------------------------------------------------ FR-PAT-006: етикетки
    /// <summary>Етикетки справи: контейнери (PO…), касети (PB…), скельця (PS…); what = all | containers | blocks | slides.
    /// Підпис етикетки короткий (на 50×25 він не переноситься): для скелець ІГХ — маркер, назва методики — у картці справи.</summary>
    public async Task<byte[]> LabelsPdfAsync(string id, string? what, string? size)
    {
        var (o, r) = await LoadAsync(id);
        var kind = string.IsNullOrWhiteSpace(what) ? "all" : what.Trim().ToLowerInvariant();
        if (kind is not ("all" or "containers" or "blocks" or "slides")) throw ValidationException.Field("what", "Оберіть, що друкувати: усе, контейнери, касети або скельця");
        var objects = await _db.PathObjects.AsNoTracking().Include(x => x.Blocks).ThenInclude(b => b.Slides).Where(x => x.OrderId == o.Id).OrderBy(x => x.DisplayOrder).ToListAsync();
        var no = o.CaseNo ?? o.OrderNumber;
        var patient = o.Patient?.Caption ?? "";
        var labels = new List<LabelDto>();
        LabelDto L(string barcode, string tube) => new() { Barcode = barcode, PatientName = patient, PatientBirthDate = o.Patient?.Birthday, Tube = tube, OrderNumber = no, CollectedAt = r.AcceptedAt ?? o.OrderDatetime };
        if (kind is "all" or "containers") labels.AddRange(objects.Select(x => L(x.Barcode, $"Контейнер №{x.Mark}")));
        if (kind is "all" or "blocks") labels.AddRange(objects.SelectMany(x => x.Blocks).Where(b => b.Pieces > 0 || b.IsExternal).OrderBy(b => b.Code).Select(b => L(b.Barcode, $"Касета {b.Code}{(b.IsExternal ? " (зовн.)" : "")}")));
        if (kind is "all" or "slides") labels.AddRange(objects.SelectMany(x => x.Blocks).SelectMany(b => b.Slides).Where(s => s.Status != "DISPOSED").OrderBy(s => s.Code).Select(s => L(s.Barcode, s.IsIhc && s.Marker != null ? $"Скельце {s.Code} {s.Marker}" : $"Скельце {s.Code}")));
        if (labels.Count == 0) throw new ConflictException("Немає що друкувати: у справі ще немає контейнерів, касет або скелець");
        _audit.Log("PATH_LABELS", "lab_order", o.Id, null, new { o.CaseNo, what = kind, count = labels.Count });
        await _db.SaveChangesAsync();
        return new LabelPdfService().GenerateLabelsPdf(labels, size);
    }

    // ------------------------------------------------------------------ FR-PAT-024: черги етапів
    /// <summary>Окремий лічильник на кожен етап: усього, CITO, прострочені (розд. 22.4).</summary>
    private static object StageQueues(List<LabPathReferral> all, Func<LabPathReferral, bool> overdue) =>
        PathStages.All.Where(s => s != PathStages.Signed).Select(s => new
        {
            stage = s, label = PathStages.Label(s), count = all.Count(r => r.Stage == s),
            cito = all.Count(r => r.Stage == s && r.Order!.IsUrgentCito), overdue = all.Count(r => r.Stage == s && overdue(r))
        }).ToList();

    // ------------------------------------------------------------------ FR-PAT-027: списання антитіл і реагентів
    private static LisException ReagentProblem(string code, string title, string detail) => new(409, title, detail) { Code = code };

    /// <summary>Лоти складу для патоморфології (без приладу): за кодом маркера або методики; придатність і залишок.</summary>
    public async Task<object> ReagentLotsAsync(string? code)
    {
        var now = DateTime.UtcNow;
        var q = _db.ReagentLots.AsNoTracking().Where(l => l.RecordState != RecordStates.Deleted && l.IsActive && l.AnalyzerId == null);
        if (!string.IsNullOrWhiteSpace(code)) { var c = code.Trim(); q = q.Where(l => l.TestCode == c); }
        return (await q.OrderBy(l => l.TestCode).ThenBy(l => l.ExpiryDate).ToListAsync())
            .Select(l => new { l.Id, code = l.TestCode, l.ReagentName, l.LotNumber, l.Manufacturer, l.ExpiryDate, l.TestsRemaining, l.UnitsPerTest, expired = l.ExpiryDate < now, usable = l.ExpiryDate >= now && l.TestsRemaining >= Math.Max(1, l.UnitsPerTest) })
            .ToList();
    }

    /// <summary>Код позиції складу для скельця: маркер ІГХ або код методики забарвлення.</summary>
    private async Task<string?> ReagentCodeAsync(LabPathSlide s)
    {
        if (!string.IsNullOrWhiteSpace(s.Marker)) return s.Marker;
        var m = await _db.StainMethods.AsNoTracking().FirstOrDefaultAsync(x => x.Name == s.StainMethod || ("ІГХ " + x.Code) == s.StainMethod);
        return m?.Code;
    }

    /// <summary>Списання антитіла/реагенту зі складу на скельце (FR-PAT-027): лот, строк придатності, залишок; запис витрати lab_reagent_consumption.</summary>
    public async Task<object> SlideReagentAsync(string slideId, PathReagentRequest req)
    {
        var s = await _db.PathSlides.FirstOrDefaultAsync(x => x.Id == slideId || x.Barcode == slideId) ?? throw NotFoundException.For("Скельце", slideId);
        if (s.Status == "DISPOSED") throw new ConflictException($"Скельце {s.Code} утилізовано");
        if (s.ReagentLotId != null) throw new ConflictException($"Реагент на скельце {s.Code} уже списано (лот {s.AntibodyLot})");
        var (o, r) = await LoadAsync(s.OrderId);
        var code = await ReagentCodeAsync(s);
        var now = DateTime.UtcNow;
        LabReagentLot? lot;
        if (!string.IsNullOrWhiteSpace(req.LotId))
        {
            lot = await _db.ReagentLots.FirstOrDefaultAsync(l => l.Id == req.LotId && l.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Лот реагенту", req.LotId);
            if (code != null && lot.TestCode != null && !lot.TestCode.Equals(code, StringComparison.OrdinalIgnoreCase))
                throw ValidationException.Field("lotId", $"Лот {lot.LotNumber} призначений для «{lot.TestCode}», а скельце {s.Code} — «{code}»");
        }
        else
        {
            if (code == null) throw ValidationException.Field("lotId", $"Для скельця {s.Code} не визначено маркер або методику — оберіть лот вручну");
            lot = await _db.ReagentLots.Where(l => l.RecordState != RecordStates.Deleted && l.IsActive && l.AnalyzerId == null && l.TestCode == code && l.ExpiryDate >= now && l.TestsRemaining > 0)
                      .OrderBy(l => l.ExpiryDate).FirstOrDefaultAsync()
                  ?? throw ReagentProblem("reagent-lot-not-found", "Немає придатного лота", $"На складі немає придатного лота для «{code}»: оприбуткуйте лот або оберіть інший");
        }
        if (lot.ExpiryDate < now) throw ReagentProblem("reagent-expired", "Строк придатності минув", $"Лот {lot.LotNumber} «{lot.ReagentName}» прострочений ({lot.ExpiryDate:dd.MM.yyyy}) — його не можна використати");
        var units = Math.Max(1, lot.UnitsPerTest);
        if (lot.TestsRemaining < units) throw ReagentProblem("reagent-insufficient", "Недостатньо реагенту", $"У лоті {lot.LotNumber} лишилось {lot.TestsRemaining}, потрібно {units}");
        lot.TestsRemaining -= units; lot.OpenedAt ??= now;
        _db.ReagentConsumptions.Add(new LabReagentConsumption
        {
            LotId = lot.Id, TestCode = code ?? lot.TestCode, Units = units, Kind = "PATHOLOGY", ActorId = _current.EmployeeId, At = now,
            Warning = $"Справа {o.CaseNo}, скельце {s.Code}" + (lot.TestsRemaining <= lot.MinimumTests ? $"; залишок {lot.TestsRemaining} — нижче мінімуму {lot.MinimumTests}" : "")
        });
        s.ReagentLotId = lot.Id; s.AntibodyLot = lot.LotNumber; s.ReagentExpiry = lot.ExpiryDate;
        var zone = await LabZoneAsync();
        Log(o, r.Stage, s.BlockId, s.Id, comment: $"Списано зі складу: {lot.ReagentName}, лот {lot.LotNumber}, придатний до {lot.ExpiryDate.ToLab(zone):dd.MM.yyyy}, {units} од.");
        _audit.Log("PATH_REAGENT_WRITE_OFF", "lab_reagent_lot", lot.Id, null, new { slide = s.Code, lot.LotNumber, units, lot.TestsRemaining });
        await _db.SaveChangesAsync();
        return new
        {
            slideId = s.Id, s.Code, lotId = lot.Id, lot.LotNumber, lot.ReagentName, expiry = lot.ExpiryDate, units, remaining = lot.TestsRemaining,
            warning = lot.TestsRemaining <= lot.MinimumTests ? $"Залишок «{lot.ReagentName}» (лот {lot.LotNumber}) — {lot.TestsRemaining}, мінімум {lot.MinimumTests}" : null
        };
    }

    // ------------------------------------------------------------------ FR-PAT-072: задачі завідувачу
    /// <summary>Створює задачі завідувачу для виданих блоків, не повернутих у строк (одна задача на видачу). Без SaveChanges.</summary>
    private async Task<int> SweepOverdueReturnsAsync()
    {
        var now = DateTime.UtcNow;
        var overdue = await _db.PathIssues.AsNoTracking().Where(i => i.ReturnedAt == null && i.DueBack != null && i.DueBack < now).ToListAsync();
        if (overdue.Count == 0) return 0;
        var ids = overdue.Select(i => i.Id).ToList();
        var have = (await _db.PathArchiveTasks.AsNoTracking().Where(t => ids.Contains(t.IssueId)).Select(t => t.IssueId).ToListAsync()).ToHashSet();
        var fresh = overdue.Where(i => !have.Contains(i.Id)).ToList();
        if (fresh.Count == 0) return 0;
        var zone = await LabZoneAsync();
        var blockIds = fresh.Select(i => i.BlockId).ToList();
        var blocks = await _db.PathBlocks.AsNoTracking().Where(b => blockIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id);
        var orderIds = fresh.Select(i => i.OrderId).Distinct().ToList();
        var cases = await _db.Orders.AsNoTracking().Where(o => orderIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.CaseNo ?? o.OrderNumber);
        foreach (var i in fresh)
        {
            var code = blocks.TryGetValue(i.BlockId, out var b) ? b.Code : "?";
            _db.PathArchiveTasks.Add(new LabPathArchiveTask
            {
                IssueId = i.Id, BlockId = i.BlockId, OrderId = i.OrderId, DueBack = i.DueBack,
                Text = $"Не повернуто у строк: блок {code} справи {cases.GetValueOrDefault(i.OrderId)} — отримувач {i.Recipient}, мета «{i.Purpose}», повернути до {i.DueBack!.Value.ToLab(zone):dd.MM.yyyy}"
            });
            _audit.Log("PATH_ARCHIVE_TASK", "lab_path_issue", i.Id, null, new { block = code, i.Recipient, i.DueBack });
        }
        return fresh.Count;
    }

    /// <summary>Задачі завідувача архіву: status = OPEN (типово) | DONE | all. Перед видачею списку формуються нові задачі за простроченням.</summary>
    public async Task<object> ArchiveTasksAsync(string? status)
    {
        if (await SweepOverdueReturnsAsync() > 0) await _db.SaveChangesAsync();
        var st = string.IsNullOrWhiteSpace(status) ? PathArchiveTaskStatuses.Open : status.Trim().ToUpperInvariant();
        var q = _db.PathArchiveTasks.AsNoTracking().AsQueryable();
        if (st != "ALL") q = q.Where(t => t.Status == st);
        var rows = await q.OrderBy(t => t.DueBack).ToListAsync();
        var orderIds = rows.Select(t => t.OrderId).Distinct().ToList();
        var cases = await _db.Orders.AsNoTracking().Include(o => o.Patient).Where(o => orderIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id);
        return rows.Select(t => new
        {
            t.Id, t.Kind, t.AssigneeRole, t.Text, t.DueBack, t.Status, statusLabel = t.Status == PathArchiveTaskStatuses.Open ? "Відкрита" : "Виконана", t.CreatedOn, t.ClosedAt, t.CloseNote,
            t.BlockId, t.IssueId, caseId = t.OrderId, caseNo = cases.GetValueOrDefault(t.OrderId)?.CaseNo, patient = cases.GetValueOrDefault(t.OrderId)?.Patient?.Caption
        }).ToList();
    }

    public async Task<object> CloseArchiveTaskAsync(string id, PathArchiveTaskCloseRequest req)
    {
        var t = await _db.PathArchiveTasks.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Задача архіву", id);
        if (t.Status != PathArchiveTaskStatuses.Open) throw new ConflictException("Задачу вже закрито");
        if (string.IsNullOrWhiteSpace(req.Note)) throw ValidationException.Field("note", "Опишіть вжиті заходи (наприклад, «зв'язались з отримувачем, повернуть до …»)");
        t.Status = PathArchiveTaskStatuses.Done; t.ClosedAt = DateTime.UtcNow; t.ClosedById = _current.EmployeeId; t.CloseNote = req.Note.Trim();
        _audit.Log("PATH_ARCHIVE_TASK_CLOSE", "lab_path_archive_task", t.Id, null, new { t.CloseNote });
        await _db.SaveChangesAsync();
        return new { t.Id, t.Status, t.ClosedAt, t.CloseNote };
    }

    /// <summary>Повернення блока закриває відкриту задачу завідувача за цією видачею.</summary>
    private async Task CloseTaskOnReturnAsync(string issueId)
    {
        foreach (var t in await _db.PathArchiveTasks.Where(x => x.IssueId == issueId && x.Status == PathArchiveTaskStatuses.Open).ToListAsync())
        {
            t.Status = PathArchiveTaskStatuses.Done; t.ClosedAt = DateTime.UtcNow; t.ClosedById = _current.EmployeeId; t.CloseNote = "Блок повернуто в архів";
        }
    }

    // ------------------------------------------------------------------ FR-PAT-101: довідник МКХ-О
    private static readonly Regex TopoCode = new(@"^C\d{2}(\.\d)?$"), MorphCode = new(@"^\d{4}/\d$");

    public async Task<object> SaveIcdoAsync(PathIcdoRequest req)
    {
        var axis = (req.Axis ?? "").Trim().ToUpperInvariant();
        if (axis is not ("TOPO" or "MORPH")) throw ValidationException.Field("axis", "Вісь МКХ-О: TOPO (топографія) або MORPH (морфологія)");
        var code = (req.Code ?? "").Trim().ToUpperInvariant();
        if (!(axis == "TOPO" ? TopoCode : MorphCode).IsMatch(code))
            throw ValidationException.Field("code", axis == "TOPO" ? "Код топографії — у форматі C50 або C50.4" : "Код морфології — у форматі 8500/3 (код / поведінка)");
        if (string.IsNullOrWhiteSpace(req.Name)) throw ValidationException.Field("name", "Назва обов'язкова");
        var x = await _db.Icdo.FirstOrDefaultAsync(i => i.Axis == axis && i.Code == code);
        var created = x == null;
        if (x == null) { x = new LabIcdo { Axis = axis, Code = code }; _db.Icdo.Add(x); }
        x.Name = req.Name.Trim();
        if (!string.IsNullOrWhiteSpace(req.Version)) x.Version = req.Version.Trim();
        _audit.Log(created ? "PATH_ICDO_ADD" : "PATH_ICDO_EDIT", "dct_icdo", x.Id, null, new { axis, code, x.Name });
        await _db.SaveChangesAsync();
        return new { x.Axis, x.Code, x.Name, x.Version, created };
    }

    public async Task DeleteIcdoAsync(string axis, string code)
    {
        var a = (axis ?? "").Trim().ToUpperInvariant();
        var c = (code ?? "").Trim().ToUpperInvariant();
        var x = await _db.Icdo.FirstOrDefaultAsync(i => i.Axis == a && i.Code == c) ?? throw NotFoundException.For("Код МКХ-О", c);
        var used = a == "TOPO" ? await _db.PathReports.AnyAsync(p => p.IcdoTopo == c) : await _db.PathReports.AnyAsync(p => p.IcdoMorph == c);
        if (used) throw new ConflictException($"Код {c} використано у висновках — його не можна видалити (можна змінити назву)");
        _db.Icdo.Remove(x);
        _audit.Log("PATH_ICDO_DELETE", "dct_icdo", x.Id, null, new { a, c });
        await _db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ FR-PAT-082, 083: 014/о
    /// <summary>FR-PAT-083: джерело кожного автозаповненого поля (режим «Підсвітити автозаповнення»); FR-PAT-082: поля для сторінки продовження.</summary>
    private static void FillForm014Sources(Form014 form, LabPathReferral r, bool cyto)
    {
        var hasSnapshot = !string.IsNullOrWhiteSpace(r.Form014Json);
        foreach (var k in form.Side1.Keys)
            form.Sources[k] = k.StartsWith("1.") && hasSnapshot ? "МІС: знімок лицьової сторони 014/о" : k.StartsWith("3.") ? "МІС: картка пацієнта" : "МІС: направлення";
        foreach (var k in form.Side2.Keys)
            form.Sources[k] = k switch
            {
                var x when x.StartsWith("10.") || x.StartsWith("11.") => "ЛІС: прийом матеріалу",
                var x when x.StartsWith("12") => "МІС: направлення (тип матеріалу)",
                var x when x.StartsWith("15.") || x.StartsWith("16.") => cyto ? "ЛІС: приготування препаратів" : "ЛІС: вирізка і скельця",
                var x when x.StartsWith("17.") => cyto ? "ЛІС: опис препарату" : "ЛІС: макроопис (вирізка) і мікроопис",
                var x when x.StartsWith("18.") => "ЛІС: підписаний висновок і доповнення",
                "Лаборант" => "ЛІС: журнал етапів (мікротомія / фарбування)",
                _ => "ЛІС: підпис КЕП"
            };
        form.Continuation = form.Side2.Where(kv => (kv.Key.StartsWith("17.") || kv.Key.StartsWith("18.")) && NeedsContinuation(kv.Value)).Select(kv => kv.Key).ToList();
    }

    /// <summary>Поля, текст яких не вміщується на стороні 2 й переноситься на сторінку «Продовження п. 17/18».</summary>
    public static bool NeedsContinuation(string? text) =>
        !string.IsNullOrEmpty(text) && (text.Length > Form014InlineChars || text.Split('\n').Length > Form014InlineLines);

    /// <summary>Початок довгого тексту для сторони 2 (до межі слова) з посиланням на продовження.</summary>
    public static string InlinePart(string text)
    {
        var lines = text.Split('\n');
        var head = lines.Length > Form014InlineLines ? string.Join("\n", lines.Take(Form014InlineLines)) : text;
        if (head.Length > Form014InlineChars)
        {
            var cut = head.LastIndexOf(' ', Form014InlineChars);
            head = head[..(cut > Form014InlineChars / 2 ? cut : Form014InlineChars)];
        }
        return head.TrimEnd() + " … (продовження — на сторінці «Продовження п. 17/18»)";
    }
}
