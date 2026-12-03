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
                case OrderSource: await RegisterOrderAsync(db, journals, id, ct); break;
                case ResultSource: await RegisterResultAsync(db, journals, id, ct); break;
                case QcSource: await RegisterQcAsync(db, journals, id, ct); break;
            }
        }
    }

    /// <summary>Наступний номер журналу (атомарно) і сформований рядок номера.</summary>
    public static async Task<(long Seq, string PeriodKey, string Number)> NextAsync(LisDbContext db, LabRegJournal j, DateTime at, CancellationToken ct)
    {
        var period = SectionJournalService.PeriodKey(j.ResetPeriod == JournalResetPeriods.Year ? JournalResetPeriods.Year : JournalResetPeriods.Never, at);
        var seq = await NumeratorService.NextSequenceAsync(db, SequenceKey(j.Id), period, ct);
        return (seq, period, SectionJournalService.FormatMask(j.NumberMask, at, seq, 0));
    }

    private static async Task<bool> ExistsAsync(LisDbContext db, string journalId, string source, string refId, CancellationToken ct)
        => db.RegEntries.Local.Any(e => e.JournalId == journalId && e.SourceKind == source && e.SourceRef == refId)
           || await db.RegEntries.AnyAsync(e => e.JournalId == journalId && e.SourceKind == source && e.SourceRef == refId, ct);

    private static string PatientName(LabOrder o) => ConfidentialPolicy.PrintedPatientName(o);

    /// <summary>У журнал пишеться назва показника (правило B1: без службових кодів); код — лише якщо назви немає.</summary>
    public static string TestTitle(string? name, string? code) => string.IsNullOrWhiteSpace(name) ? code ?? "" : name.Trim();

    private static string Cut(string? s, int max) => string.IsNullOrEmpty(s) ? "" : s.Length <= max ? s : s[..(max - 1)] + "…";

    private static async Task<Dictionary<string, string?>> SectionsOfAsync(LisDbContext db, IEnumerable<string> testIds, CancellationToken ct)
    {
        var ids = testIds.Distinct().ToList();
        return await db.Tests.AsNoTracking().Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.LabSectionId, ct);
    }

    private static async Task RegisterOrderAsync(LisDbContext db, List<LabRegJournal> journals, string orderId, CancellationToken ct)
    {
        var targets = journals.Where(j => j.Kind == RegJournalKinds.Referrals).ToList();
        if (targets.Count == 0) return;
        var order = await db.Orders.Include(o => o.Patient).Include(o => o.Department).Include(o => o.Tests).Include(o => o.Samples)
            .FirstOrDefaultAsync(o => o.Id == orderId, ct);
        if (order == null) return;
        var sections = await SectionsOfAsync(db, order.Tests.Select(t => t.TestId), ct);
        foreach (var j in targets)
        {
            var tests = order.Tests.Where(t => t.Status != OrderTestStatuses.Rejected
                && (j.LabSectionId == null || sections.GetValueOrDefault(t.TestId) == j.LabSectionId)).OrderBy(t => t.DisplayOrder).ToList();
            if (tests.Count == 0 || await ExistsAsync(db, j.Id, RegEntrySources.Order, order.Id, ct)) continue;
            var sampleIds = tests.Select(t => t.SampleId).Where(x => x != null).ToHashSet();
            var barcodes = order.Samples.Where(s => sampleIds.Contains(s.Id)).Select(s => s.Barcode);
            var at = db.RegBackfill ? order.OrderDatetime : DateTime.UtcNow;
            var (seq, period, number) = await NextAsync(db, j, at, ct);
            db.RegEntries.Add(new LabRegEntry
            {
                JournalId = j.Id, SequenceValue = seq, PeriodKey = period, RegNumber = number, RegisteredAt = at, SourceKind = RegEntrySources.Order, SourceRef = order.Id,
                OrderId = order.Id, OrderNumber = order.OrderNumber, PatientName = Cut(PatientName(order), 256),
                Origin = Cut(string.Join(", ", new[] { order.Department?.Name, order.ReferrerDoctorName }.Where(x => !string.IsNullOrWhiteSpace(x))), 512),
                Barcodes = Cut(string.Join(", ", barcodes), 512), TestsText = Cut(string.Join("; ", tests.Select(t => TestTitle(t.TestName, t.TestCode))), 2000),
                ExecutorName = db.Registrar.Name, RegisteredById = db.Registrar.Id
            });
        }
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
                JournalId = j.Id, SequenceValue = seq, PeriodKey = period, RegNumber = number, RegisteredAt = at, SourceKind = RegEntrySources.Result, SourceRef = t.Id,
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
                JournalId = j.Id, SequenceValue = seq, PeriodKey = period, RegNumber = number, RegisteredAt = at, SourceKind = RegEntrySources.Qc, SourceRef = r.Id,
                Origin = Cut(analyzer, 512), Barcodes = Cut($"{r.Material?.Name}, лот {r.Material?.LotNumber}", 512), TestsText = TestTitle(testDef?.Name, r.TestCode),
                ResultsText = Cut($"виміряно {r.MeasuredValue.ToString("0.###", inv)}; ціль {r.TargetMean.ToString("0.###", inv)} ± {r.TargetSd.ToString("0.###", inv)}; z = {r.ZScore.ToString("+0.00;-0.00;0.00", inv)}; {verdict}{rules}", 2000),
                ExecutorName = db.Registrar.Name, RegisteredById = db.Registrar.Id ?? r.OperatorId
            });
        }
    }
}
