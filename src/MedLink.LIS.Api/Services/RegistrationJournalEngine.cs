// Автоматична реєстрація в реєстраційних журналах. Викликається з LisDbContext при збереженні в тій самій транзакції:
// номер береться з окремої послідовності журналу (tn_sequence, ключ reg_journal:{id}) — без дублів при паралельній роботі,
// а відкат транзакції повертає й лічильник (без пропусків).
using System.Globalization;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public static class RegistrationJournalEngine
{
    public const string OrderSource = "ORDER", ResultSource = "RESULT", QcSource = "QC";
    /// <summary>RN1: події процесу для журналів направлень/відділень (ідентифікатор — замовлення).</summary>
    public const string DistributedSource = "DISTRIBUTED", SampleReceivedSource = "SAMPLE_RECEIVED";
    /// <summary>RN1: перший результат або «взято в роботу» (ідентифікатор — тест замовлення).</summary>
    public const string TestProgressSource = "TEST_PROGRESS";
    /// <summary>RN1: направлення скасовано — номери анулюються (рядок лишається в друку, номер звільняється).</summary>
    public const string OrderCancelledSource = "ORDER_CANCELLED";

    public static string SequenceKey(string journalId) => $"reg_journal:{journalId}";

    public static async Task ProcessAsync(LisDbContext db, List<(string Kind, string Id)> items, CancellationToken ct)
    {
        if (items.Count == 0) return;
        var journals = await db.RegJournals.Where(j => j.IsActive && j.RecordState != RecordStates.Deleted).ToListAsync(ct);
        if (journals.Count == 0) return;
        foreach (var (kind, id) in items)
        {
            switch (kind)
            {
                case OrderSource: await RegisterOrderAsync(db, journals, id, RegAssignOn.OrderCreated, ct); break;
                case DistributedSource: await RegisterOrderAsync(db, journals, id, RegAssignOn.Distributed, ct); break;
                case SampleReceivedSource: await RegisterOrderAsync(db, journals, id, RegAssignOn.SampleReceived, ct); break;
                case TestProgressSource: await RegisterOnProgressAsync(db, journals, id, ct); break;
                case OrderCancelledSource: await AnnulOrderAsync(db, id, ct); break;
                case ResultSource: await RegisterResultAsync(db, journals, id, ct); break;
                case QcSource: await RegisterQcAsync(db, journals, id, ct); break;
            }
        }
    }

    /// <summary>Наступний номер журналу (атомарно) і сформований рядок номера. Номери, зайняті вручну чи звільнені, генератор пропускає.</summary>
    public static async Task<(long Seq, string PeriodKey, string Number)> NextAsync(LisDbContext db, LabRegJournal j, DateTime at, CancellationToken ct)
    {
        var period = PeriodKeyOf(j, at);
        for (var guard = 0; ; guard++)
        {
            var seq = await NumeratorService.NextSequenceAsync(db, SequenceKey(j.Id), period, ct);
            var daySeq = j.NumberMask.Contains("{dayseq") ? await NumeratorService.NextSequenceAsync(db, SequenceKey(j.Id) + ":day", SectionJournalService.PeriodKey(JournalResetPeriods.Day, at), ct) : 0;
            var number = Format(j, at, seq, daySeq);
            if (guard >= 10000 || !await IsUsedAsync(db, j.Id, period, number, ct)) return (seq, period, number);
        }
    }

    public static string PeriodKeyOf(LabRegJournal j, DateTime at) =>
        SectionJournalService.PeriodKey(JournalResetPeriods.All.Contains(j.ResetPeriod) ? j.ResetPeriod : JournalResetPeriods.Year, at);

    public static string Format(LabRegJournal j, DateTime at, long seq, long daySeq) =>
        SectionJournalService.FormatMask(j.NumberMask.Replace("{code}", j.Code), at, seq, daySeq);

    /// <summary>Номер уже використовувався в журналі й періоді: зайнятий (будь-який запис, зокрема анульований) або звільнений зміною номера.</summary>
    public static async Task<bool> IsUsedAsync(LisDbContext db, string journalId, string period, string number, CancellationToken ct)
        => db.RegEntries.Local.Any(e => e.JournalId == journalId && e.PeriodKey == period && e.RegNumber == number)
           || await db.RegEntries.AnyAsync(e => e.JournalId == journalId && e.PeriodKey == period && e.RegNumber == number, ct)
           || await db.RegNumberChanges.AnyAsync(c => c.JournalId == journalId && c.OldPeriodKey == period && c.OldNumber == number, ct);

    private static async Task<bool> ExistsAsync(LisDbContext db, string journalId, string source, string refId, CancellationToken ct)
        => db.RegEntries.Local.Any(e => e.JournalId == journalId && e.SourceKind == source && e.SourceRef == refId)
           || await db.RegEntries.AnyAsync(e => e.JournalId == journalId && e.SourceKind == source && e.SourceRef == refId, ct);

    /// <summary>Активний номер направлення в журналі (одна позиція на направлення).</summary>
    public static async Task<LabRegEntry?> ActiveOrderEntryAsync(LisDbContext db, string journalId, string orderId, CancellationToken ct)
        => db.RegEntries.Local.FirstOrDefault(e => e.JournalId == journalId && e.OrderId == orderId && e.SourceKind == RegEntrySources.Order && e.Status == RegEntryStatuses.Active)
           ?? await db.RegEntries.FirstOrDefaultAsync(e => e.JournalId == journalId && e.OrderId == orderId && e.SourceKind == RegEntrySources.Order && e.Status == RegEntryStatuses.Active, ct);

    private static string PatientName(LabOrder o) => ConfidentialPolicy.PrintedPatientName(o);

    /// <summary>У журнал пишеться назва показника (правило B1: без службових кодів); код — лише якщо назви немає.</summary>
    public static string TestTitle(string? name, string? code) => string.IsNullOrWhiteSpace(name) ? code ?? "" : name.Trim();

    private static string Cut(string? s, int max) => string.IsNullOrEmpty(s) ? "" : s.Length <= max ? s : s[..(max - 1)] + "…";

    public static async Task<Dictionary<string, string?>> SectionsOfAsync(LisDbContext db, IEnumerable<string> testIds, CancellationToken ct)
    {
        var ids = testIds.Distinct().ToList();
        return await db.Tests.AsNoTracking().Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.LabSectionId, ct);
    }

    /// <summary>Чи присвоює подія номер у журналі: журнал направлень — лише на своїй події; журнал відділення — на своїй або пізнішій (страховка).</summary>
    private static bool Fires(LabRegJournal j, string ev) => j.Kind == RegJournalKinds.Section
        ? RegAssignOn.Rank(ev) >= RegAssignOn.Rank(j.AssignOn)
        : j.AssignOn == ev;

    /// <summary>Замовлення без кроку розподілу (звичайна реєстрація) вважається розподіленим у момент створення.</summary>
    private static bool DistributedAtCreation(LabOrder o) => o.DistributionStatus is "NONE" or "CONFIRMED" or "" || o.DistributedAt != null;

    public static async Task<LabOrder?> LoadOrderAsync(LisDbContext db, string orderId, CancellationToken ct) =>
        await db.Orders.Include(o => o.Patient).Include(o => o.Department).Include(o => o.Tests).Include(o => o.Samples).FirstOrDefaultAsync(o => o.Id == orderId, ct);

    private static async Task RegisterOrderAsync(LisDbContext db, List<LabRegJournal> journals, string orderId, string ev, CancellationToken ct)
    {
        var targets = journals.Where(j => RegJournalKinds.OrderLevel.Contains(j.Kind)).ToList();
        if (targets.Count == 0) return;
        var order = await LoadOrderAsync(db, orderId, ct);
        if (order == null) return;
        var created = ev == RegAssignOn.OrderCreated;
        if (created && DistributedAtCreation(order)) ev = RegAssignOn.Distributed;
        var sections = await SectionsOfAsync(db, order.Tests.Select(t => t.TestId), ct);
        foreach (var j in targets)
        {
            var fires = Fires(j, ev) || (created && j.Kind == RegJournalKinds.Referrals && j.AssignOn == RegAssignOn.OrderCreated);
            if (!fires) continue;
            await AssignAsync(db, j, order, sections, RegNumberSources.Auto, ct);
        }
    }

    /// <summary>Перший результат / взято в роботу: номер журналу відділення, якщо його ще немає (страховка «не пізніше першого результату»).</summary>
    private static async Task RegisterOnProgressAsync(LisDbContext db, List<LabRegJournal> journals, string orderTestId, CancellationToken ct)
    {
        var targets = journals.Where(j => j.Kind == RegJournalKinds.Section && j.LabSectionId != null).ToList();
        if (targets.Count == 0) return;
        var t = db.OrderTests.Local.FirstOrDefault(x => x.Id == orderTestId) ?? await db.OrderTests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == orderTestId, ct);
        if (t == null) return;
        var section = await db.Tests.AsNoTracking().Where(x => x.Id == t.TestId).Select(x => x.LabSectionId).FirstOrDefaultAsync(ct);
        var j = targets.FirstOrDefault(x => x.LabSectionId == section);
        if (j == null || await ActiveOrderEntryAsync(db, j.Id, t.OrderId, ct) != null) return;
        var order = await LoadOrderAsync(db, t.OrderId, ct);
        if (order == null) return;
        var sections = await SectionsOfAsync(db, order.Tests.Select(x => x.TestId), ct);
        // взяття в роботу (тест у статусі «В аналізі») — штатне присвоєння; перший результат без цього кроку — страхувальна сітка
        var regular = j.AssignOn == RegAssignOn.WorkStarted && t.Status == OrderTestStatuses.InAnalysis;
        await AssignAsync(db, j, order, sections, regular ? RegNumberSources.Auto : RegNumberSources.AutoOnResult, ct);
    }

    /// <summary>Тести направлення, що належать журналу (журнал без підрозділу — усі).</summary>
    public static List<LabOrderTest> TestsOf(LabRegJournal j, LabOrder order, IReadOnlyDictionary<string, string?> sections) =>
        order.Tests.Where(t => t.Status != OrderTestStatuses.Rejected && (j.LabSectionId == null || sections.GetValueOrDefault(t.TestId) == j.LabSectionId)).OrderBy(t => t.DisplayOrder).ToList();

    /// <summary>Присвоїти автоматичний номер направленню в журналі (якщо активного номера ще немає).</summary>
    public static async Task<LabRegEntry?> AssignAsync(LisDbContext db, LabRegJournal j, LabOrder order, IReadOnlyDictionary<string, string?> sections, string source, CancellationToken ct)
    {
        var tests = TestsOf(j, order, sections);
        if (tests.Count == 0 || await ActiveOrderEntryAsync(db, j.Id, order.Id, ct) != null) return null;
        // повторна реєстрація того самого направлення в журналі направлень не створює нового номера (історична поведінка R4)
        if (j.Kind == RegJournalKinds.Referrals && await ExistsAsync(db, j.Id, RegEntrySources.Order, order.Id, ct)) return null;
        var at = db.RegBackfill ? order.OrderDatetime : DateTime.UtcNow;
        var (seq, period, number) = await NextAsync(db, j, at, ct);
        var e = await NewOrderEntryAsync(db, j, order, tests, at, ct);
        e.SequenceValue = seq; e.PeriodKey = period; e.RegNumber = number; e.ActiveNumber = number; e.NumberSource = source;
        db.RegEntries.Add(e);
        if (j.Kind == RegJournalKinds.Section) await ProjectAsync(db, j, e, ct);
        return e;
    }

    /// <summary>Новий запис журналу для направлення (без номера): графи пацієнт, звідки, штрихкоди, біоматеріал, дослідження.</summary>
    public static async Task<LabRegEntry> NewOrderEntryAsync(LisDbContext db, LabRegJournal j, LabOrder order, List<LabOrderTest> tests, DateTime at, CancellationToken ct)
    {
        var sampleIds = tests.Select(t => t.SampleId).Where(x => x != null).ToHashSet();
        var samples = order.Samples.Where(s => sampleIds.Contains(s.Id)).ToList();
        var bioIds = samples.Select(s => s.BiomaterialTypeId).Distinct().ToList();
        var bio = bioIds.Count == 0 ? new List<string>() : await db.BiomaterialTypes.AsNoTracking().Where(b => bioIds.Contains(b.Id)).Select(b => b.Name).ToListAsync(ct);
        return new LabRegEntry
        {
            JournalId = j.Id, RegisteredAt = at, RecordedAt = DateTime.UtcNow, SourceKind = RegEntrySources.Order, SourceRef = order.Id,
            OrderId = order.Id, OrderNumber = order.OrderNumber, PatientName = Cut(PatientName(order), 256),
            Origin = Cut(string.Join(", ", new[] { order.Department?.Name, order.ReferrerDoctorName }.Where(x => !string.IsNullOrWhiteSpace(x))), 512),
            Barcodes = Cut(string.Join(", ", samples.Select(s => s.Barcode)), 512), Biomaterial = Cut(string.Join(", ", bio.Distinct()), 512),
            TestsText = Cut(string.Join("; ", tests.Select(t => TestTitle(t.TestName, t.TestCode))), 2000),
            ExecutorName = db.Registrar.Name, RegisteredById = db.Registrar.Id
        };
    }

    /// <summary>Проєкція номера журналу відділення в позиції руху направлення (lab_section_journal_entry.journal_number).</summary>
    public static async Task ProjectAsync(LisDbContext db, LabRegJournal j, LabRegEntry e, CancellationToken ct)
    {
        if (j.LabSectionId == null || e.OrderId == null) return;
        var rows = db.JournalEntries.Local.Where(x => x.OrderId == e.OrderId && x.LabSectionId == j.LabSectionId).ToList();
        foreach (var r in await db.JournalEntries.Where(x => x.OrderId == e.OrderId && x.LabSectionId == j.LabSectionId).ToListAsync(ct))
            if (!rows.Contains(r)) rows.Add(r);
        foreach (var r in rows.Where(r => r.RegEntryId == null || r.RegEntryId == e.Id))
        {
            r.RegEntryId = e.Id; r.JournalNumber = e.RegNumber; r.SequenceValue = e.SequenceValue; r.PeriodKey = e.PeriodKey;
        }
    }

    private static async Task AnnulOrderAsync(LisDbContext db, string orderId, CancellationToken ct)
    {
        var reason = await db.Orders.AsNoTracking().Where(o => o.Id == orderId).Select(o => o.CancelReason).FirstOrDefaultAsync(ct);
        foreach (var e in await db.RegEntries.Where(e => e.OrderId == orderId && e.SourceKind == RegEntrySources.Order && e.Status == RegEntryStatuses.Active).ToListAsync(ct))
        {
            e.Status = RegEntryStatuses.Annulled; e.ActiveNumber = null; e.AnnulledAt = DateTime.UtcNow; e.AnnulledById = db.Registrar.Id;
            e.AnnulReason = string.IsNullOrWhiteSpace(reason) ? "Направлення скасовано" : "Направлення скасовано: " + reason;
        }
    }

    /// <summary>Встановити лічильник журналу на період (onlyRaise — лише підняти, не знижувати).</summary>
    public static async Task SetSequenceAsync(LisDbContext db, string key, string scope, long value, bool onlyRaise, CancellationToken ct)
    {
        var tenantId = Guid.Parse(db.CurrentTenantId);
        if (onlyRaise)
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO tn_sequence (tenant_id, key, scope_key, value) VALUES ({tenantId}, {key}, {scope}, {value}) ON CONFLICT (tenant_id, key, scope_key) DO UPDATE SET value = CASE WHEN tn_sequence.value > excluded.value THEN tn_sequence.value ELSE excluded.value END", ct);
        else
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO tn_sequence (tenant_id, key, scope_key, value) VALUES ({tenantId}, {key}, {scope}, {value}) ON CONFLICT (tenant_id, key, scope_key) DO UPDATE SET value = excluded.value", ct);
    }

    /// <summary>
    /// Журнал відділення (вид SECTION) для підрозділу — одна модель номерів (RN1). Якщо журналу ще немає, він створюється з маскою
    /// й обнуленням підрозділу, лічильник продовжує нумерацію підрозділу, наявні номери журналу відділення переносяться в lab_reg_entry.
    /// </summary>
    public static async Task<LabRegJournal> EnsureSectionJournalAsync(LisDbContext db, LabSection section, CancellationToken ct)
    {
        var j = db.RegJournals.Local.FirstOrDefault(x => x.Kind == RegJournalKinds.Section && x.LabSectionId == section.Id && x.RecordState != RecordStates.Deleted)
                ?? await db.RegJournals.FirstOrDefaultAsync(x => x.Kind == RegJournalKinds.Section && x.LabSectionId == section.Id && x.RecordState != RecordStates.Deleted, ct);
        if (j != null) return j;
        var code = section.Code.Length > 30 ? section.Code[..30] : section.Code;
        if (await db.RegJournals.AnyAsync(x => x.Code == code, ct)) code = ("S-" + section.Id.Replace("-", "")[..10]).ToUpperInvariant();
        j = new LabRegJournal
        {
            Code = code, Name = "Журнал: " + section.Name, Kind = RegJournalKinds.Section, LabSectionId = section.Id, NumberMask = section.JournalMask,
            ResetPeriod = JournalResetPeriods.All.Contains(section.JournalResetPeriod) ? section.JournalResetPeriod : JournalResetPeriods.Year,
            AssignOn = RegAssignOn.SampleReceived, IsActive = true
        };
        db.RegJournals.Add(j);
        // лічильник продовжує нумерацію журналу підрозділу (ключ journal:{код}) у кожному періоді
        var counters = await db.Sequences.AsNoTracking().Where(x => x.Key == "journal:" + section.Code).ToListAsync(ct);
        foreach (var c in counters) await SetSequenceAsync(db, SequenceKey(j.Id), c.ScopeKey, c.Value, true, ct);
        // наявні номери журналу відділення стають записами журналу (одна позиція на номер)
        var old = await db.JournalEntries.Include(x => x.Order).ThenInclude(o => o!.Patient).Include(x => x.Sample)
            .Where(x => x.LabSectionId == section.Id && x.RegEntryId == null && x.JournalNumber != "").OrderBy(x => x.RegisteredAt).ToListAsync(ct);
        var byNumber = new Dictionary<(string, string), LabRegEntry>();
        foreach (var o in old)
        {
            if (!byNumber.TryGetValue((o.PeriodKey, o.JournalNumber), out var e))
            {
                e = new LabRegEntry
                {
                    JournalId = j.Id, SequenceValue = o.SequenceValue, PeriodKey = o.PeriodKey, RegNumber = o.JournalNumber, ActiveNumber = o.JournalNumber, RegisteredAt = o.RegisteredAt, RecordedAt = o.RegisteredAt,
                    SourceKind = RegEntrySources.Order, SourceRef = o.OrderId, OrderId = o.OrderId, OrderNumber = o.Order?.OrderNumber,
                    PatientName = o.Order == null ? null : Cut(PatientName(o.Order), 256), Barcodes = o.Sample?.Barcode, RegisteredById = o.RegisteredById,
                    Status = o.Status == "CANCELLED" ? RegEntryStatuses.Annulled : RegEntryStatuses.Active
                };
                if (e.Status == RegEntryStatuses.Annulled) { e.ActiveNumber = null; e.AnnulReason = o.StatusReason ?? "Позицію журналу скасовано"; }
                byNumber[(o.PeriodKey, o.JournalNumber)] = e;
                db.RegEntries.Add(e);
            }
            o.RegEntryId = e.Id;
        }
        return j;
    }

    private static async Task RegisterResultAsync(LisDbContext db, List<LabRegJournal> journals, string orderTestId, CancellationToken ct)
    {
        var targets = journals.Where(j => j.Kind == RegJournalKinds.SectionResults).ToList();
        if (targets.Count == 0) return;
        var t = await db.OrderTests.Include(x => x.Result).Include(x => x.Sample).Include(x => x.Test).Include(x => x.Profile).Include(x => x.Order).ThenInclude(o => o!.Patient).Include(x => x.Order).ThenInclude(o => o!.Department)
            .FirstOrDefaultAsync(x => x.Id == orderTestId, ct);
        if (t?.Order == null || t.Result == null) return;
        var section = (await SectionsOfAsync(db, new[] { t.TestId }, ct)).GetValueOrDefault(t.TestId);
        foreach (var j in targets.Where(j => j.LabSectionId == null || j.LabSectionId == section))
        {
            if (await ExistsAsync(db, j.Id, RegEntrySources.Result, t.Id, ct)) continue;
            var r = t.Result;
            var value = r.NumericValue.HasValue ? $"{r.NumericValue.Value.ToString(CultureInfo.InvariantCulture)} {r.Unit}".Trim() : r.StringValue ?? "";
            var norm = string.IsNullOrEmpty(r.ReferenceDisplay) ? "" : $" (норма {r.ReferenceDisplay})";
            var flag = r.Flag is null or "" or "NONE" or "NORMAL" ? "" : $" [{WorklistDisplay.FlagText(r.Flag)}]";
            if (ConfidentialPolicy.IsConfidential(t, t.Order)) { value = "конфіденційно"; norm = ""; flag = ""; }
            var at = db.RegBackfill ? r.VerifiedAt ?? t.Order.OrderDatetime : DateTime.UtcNow;
            var (seq, period, number) = await NextAsync(db, j, at, ct);
            db.RegEntries.Add(new LabRegEntry
            {
                JournalId = j.Id, SequenceValue = seq, PeriodKey = period, RegNumber = number, ActiveNumber = number, RecordedAt = DateTime.UtcNow, RegisteredAt = at, SourceKind = RegEntrySources.Result, SourceRef = t.Id,
                OrderId = t.OrderId, OrderNumber = t.Order.OrderNumber, PatientName = Cut(PatientName(t.Order), 256), Origin = Cut(t.Order.Department?.Name, 512),
                Barcodes = t.Sample?.Barcode, TestsText = Cut(TestTitle(t.TestName, t.TestCode), 2000),
                ResultsText = Cut($"{value}{norm}{flag}", 2000),
                ExecutorName = db.Registrar.Name, RegisteredById = db.Registrar.Id ?? r.VerifiedById
            });
        }
    }

    private static async Task RegisterQcAsync(LisDbContext db, List<LabRegJournal> journals, string qcResultId, CancellationToken ct)
    {
        var targets = journals.Where(j => j.Kind == RegJournalKinds.Qc).ToList();
        if (targets.Count == 0) return;
        var r = await db.QcResults.Include(x => x.Material).FirstOrDefaultAsync(x => x.Id == qcResultId, ct);
        if (r == null) return;
        var analyzer = await db.Analyzers.AsNoTracking().Where(a => a.Id == r.AnalyzerId).Select(a => a.Name).FirstOrDefaultAsync(ct);
        var testDef = await db.Tests.AsNoTracking().Where(t => t.Code == r.TestCode).Select(t => new { t.LabSectionId, t.Name }).FirstOrDefaultAsync(ct);
        var testSection = testDef?.LabSectionId;
        var inv = CultureInfo.InvariantCulture;
        foreach (var j in targets.Where(j => j.LabSectionId == null || j.LabSectionId == testSection))
        {
            if (await ExistsAsync(db, j.Id, RegEntrySources.Qc, r.Id, ct)) continue;
            var verdict = r.IsRejection ? "відхилено" : r.IsWarning ? "попередження" : "у межах";
            var rules = r.ViolatedRules.Count > 0 ? $"; правила: {string.Join(", ", r.ViolatedRules)}" : "";
            var at = db.RegBackfill ? r.RunAt : DateTime.UtcNow;
            var (seq, period, number) = await NextAsync(db, j, at, ct);
            db.RegEntries.Add(new LabRegEntry
            {
                JournalId = j.Id, SequenceValue = seq, PeriodKey = period, RegNumber = number, ActiveNumber = number, RecordedAt = DateTime.UtcNow, RegisteredAt = at, SourceKind = RegEntrySources.Qc, SourceRef = r.Id,
                Origin = Cut(analyzer, 512), Barcodes = Cut($"{r.Material?.Name}, лот {r.Material?.LotNumber}", 512), TestsText = TestTitle(testDef?.Name, r.TestCode),
                ResultsText = Cut($"виміряно {r.MeasuredValue.ToString("0.###", inv)}; ціль {r.TargetMean.ToString("0.###", inv)} ± {r.TargetSd.ToString("0.###", inv)}; z = {r.ZScore.ToString("+0.00;-0.00;0.00", inv)}; {verdict}{rules}", 2000),
                ExecutorName = db.Registrar.Name, RegisteredById = db.Registrar.Id ?? r.OperatorId
            });
        }
    }
}
