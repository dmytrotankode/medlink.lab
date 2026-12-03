// =============================================================================
// Клініки-замовники (lab_payer kind=CLINIC; тип: районна лікарня, комерційна клініка, інший заклад): обсяги, час доставки проб (забір → приймання), час до результату,
// брак проб і порушення температури за замовником, нараховані суми за період і акт виконаних робіт (PDF/XLSX через ReportFormats).
// Джерела: lab_order (payer_id), lab_order_sample, lab_order_test / lab_test_result, lab_order_charge, lab_invoice.
// =============================================================================
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class DistrictAnalyticsService
{
    private readonly LisDbContext _db;
    public DistrictAnalyticsService(LisDbContext db) => _db = db;

    private static (DateTime From, DateTime To) Period(DateTime? from, DateTime? to)
    {
        var t = DateTime.SpecifyKind((to ?? DateTime.UtcNow).Date.AddDays(1).AddTicks(-1), DateTimeKind.Utc);
        var f = DateTime.SpecifyKind((from ?? t.Date.AddDays(-29)).Date, DateTimeKind.Utc);
        if (t < f) throw ValidationException.Field("to", "Кінець періоду раніше за початок");
        if ((t - f).TotalDays > 400) throw ValidationException.Field("from", "Період не довший за рік");
        return (f, t);
    }

    private static double? Median(List<double> values)
    {
        if (values.Count == 0) return null;
        values.Sort();
        var m = values.Count / 2;
        return Math.Round(values.Count % 2 == 1 ? values[m] : (values[m - 1] + values[m]) / 2, 0);
    }

    public async Task<object> SummaryAsync(DateTime? from, DateTime? to)
    {
        var (f, t) = Period(from, to);
        var clients = await _db.Payers.AsNoTracking().Where(p => p.Kind == PayerKinds.Clinic && p.RecordState != RecordStates.Deleted).OrderBy(p => p.Name).ToListAsync();
        var ids = clients.Select(c => c.Id).ToList();
        var orders = await _db.Orders.AsNoTracking()
            .Where(o => o.PayerId != null && ids.Contains(o.PayerId) && o.OrderDatetime >= f && o.OrderDatetime <= t && o.RecordState != RecordStates.Deleted)
            .Select(o => new { o.Id, PayerId = o.PayerId!, o.Status, o.IsUrgentCito, o.CompletedAt, o.ReleasedAt }).ToListAsync();
        var orderIds = orders.Select(o => o.Id).ToList();
        var allOrders = await _db.Orders.AsNoTracking().CountAsync(o => o.OrderDatetime >= f && o.OrderDatetime <= t && o.RecordState != RecordStates.Deleted);
        var samples = await _db.Samples.AsNoTracking().Where(s => orderIds.Contains(s.OrderId))
            .Select(s => new { s.OrderId, s.Status, s.CollectedAt, s.ReceivedAt, s.RejectReason, s.IsColdChainViolated }).ToListAsync();
        var tests = await _db.OrderTests.AsNoTracking().Where(x => orderIds.Contains(x.OrderId))
            .Select(x => new { x.OrderId, x.Status, VerifiedAt = x.Result != null ? x.Result.VerifiedAt : null }).ToListAsync();
        var charges = await _db.OrderCharges.AsNoTracking().Where(c => ids.Contains(c.PayerId) && orderIds.Contains(c.OrderId))
            .GroupBy(c => c.PayerId).Select(g => new { g.Key, Amount = g.Sum(c => c.PayerAmount) }).ToListAsync();
        var invoices = await _db.Invoices.AsNoTracking().Where(i => ids.Contains(i.PayerId) && i.Status != "CANCELLED" && i.PeriodFrom <= t && i.PeriodTo >= f)
            .GroupBy(i => i.PayerId).Select(g => new { g.Key, Amount = g.Sum(i => i.Amount), Count = g.Count() }).ToListAsync();

        var samplesByOrder = samples.ToLookup(s => s.OrderId);
        var testsByOrder = tests.ToLookup(x => x.OrderId);
        var rows = clients.Select(c =>
        {
            var own = orders.Where(o => o.PayerId == c.Id).ToList();
            var ownSamples = own.SelectMany(o => samplesByOrder[o.Id]).ToList();
            var delivery = ownSamples.Where(s => s.CollectedAt != null && s.ReceivedAt != null && s.ReceivedAt >= s.CollectedAt)
                .Select(s => (s.ReceivedAt!.Value - s.CollectedAt!.Value).TotalMinutes).ToList();
            var turnaround = own.Select(o =>
            {
                var collected = samplesByOrder[o.Id].Where(s => s.CollectedAt != null).Select(s => s.CollectedAt).Min();
                var verified = testsByOrder[o.Id].Where(x => x.VerifiedAt != null).Select(x => x.VerifiedAt).Max();
                return collected != null && verified != null && verified > collected ? (verified.Value - collected.Value).TotalMinutes : (double?)null;
            }).Where(v => v.HasValue).Select(v => v!.Value).ToList();
            var rejected = ownSamples.Where(s => s.Status == SampleStatuses.Rejected).ToList();
            var amount = charges.FirstOrDefault(x => x.Key == c.Id)?.Amount ?? 0m;
            var inv = invoices.FirstOrDefault(x => x.Key == c.Id);
            return new
            {
                payerId = c.Id, c.Code, c.Name, c.OrganizationName, clinicType = c.ClinicType ?? ClinicTypes.Other, clinicTypeName = ClinicTypes.Label(c.ClinicType ?? ClinicTypes.Other), c.Edrpou, c.ContractNumber,
                orders = own.Count, sharePct = allOrders == 0 ? 0.0 : Math.Round(100.0 * own.Count / allOrders, 1), cito = own.Count(o => o.IsUrgentCito), tests = own.Sum(o => testsByOrder[o.Id].Count()),
                completed = own.Count(o => o.Status is OrderStatuses.Completed or OrderStatuses.Released),
                samples = ownSamples.Count, rejected = rejected.Count,
                rejectedPct = ownSamples.Count == 0 ? 0 : Math.Round(100.0 * rejected.Count / ownSamples.Count, 1),
                topRejectReason = rejected.Where(s => !string.IsNullOrWhiteSpace(s.RejectReason)).GroupBy(s => s.RejectReason).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault(),
                temperatureViolations = ownSamples.Count(s => s.IsColdChainViolated),
                deliveryMedianMinutes = Median(delivery), turnaroundMedianMinutes = Median(turnaround),
                amount, invoiced = inv?.Amount ?? 0m, acts = inv?.Count ?? 0
            };
        }).ToList();
        return new
        {
            from = f, to = t, items = rows,
            totals = new
            {
                clients = rows.Count, orders = rows.Sum(r => r.orders), tests = rows.Sum(r => r.tests), samples = rows.Sum(r => r.samples), rejected = rows.Sum(r => r.rejected),
                amount = rows.Sum(r => r.amount), invoiced = rows.Sum(r => r.invoiced), allOrders,
                sharePct = allOrders == 0 ? 0.0 : Math.Round(100.0 * rows.Sum(r => r.orders) / allOrders, 1)
            },
            byType = rows.GroupBy(r => r.clinicType).Select(g => new
            {
                type = g.Key, name = ClinicTypes.Label(g.Key), clients = g.Count(), orders = g.Sum(r => r.orders), amount = g.Sum(r => r.amount),
                sharePct = allOrders == 0 ? 0.0 : Math.Round(100.0 * g.Sum(r => r.orders) / allOrders, 1)
            }).OrderByDescending(x => x.orders).ToList()
        };
    }

    /// <summary>Акт виконаних робіт замовника за період: позиції нарахувань (послуга, кількість, ціна, сума) за виконаними замовленнями.</summary>
    public async Task<ReportTable> ActAsync(string payerId, DateTime? from, DateTime? to)
    {
        var (f, t) = Period(from, to);
        var payer = await _db.Payers.AsNoTracking().FirstOrDefaultAsync(p => (p.Id == payerId || p.Code == payerId) && p.Kind == PayerKinds.Clinic)
                    ?? throw NotFoundException.For("Замовник", payerId);
        var charges = await _db.OrderCharges.AsNoTracking()
            .Where(c => c.PayerId == payer.Id && c.PayerAmount > 0 && c.Order!.OrderDatetime >= f && c.Order.OrderDatetime <= t && c.Order.Status != OrderStatuses.Cancelled)
            .Select(c => new { c.Code, c.Name, c.PayerAmount, c.OrderId }).ToListAsync();
        var lines = charges.GroupBy(c => new { c.Code, c.Name }).OrderBy(g => g.Key.Name)
            .Select((g, i) => new Dictionary<string, object?>
            {
                ["n"] = i + 1, ["name"] = string.IsNullOrWhiteSpace(g.Key.Name) ? g.Key.Code : g.Key.Name, ["qty"] = g.Count(),
                ["price"] = Math.Round(g.Sum(x => x.PayerAmount) / g.Count(), 2), ["sum"] = g.Sum(x => x.PayerAmount)
            }).ToList();
        var requisites = await _db.Requisites.AsNoTracking().FirstOrDefaultAsync();
        var total = charges.Sum(c => c.PayerAmount);
        return new ReportTable
        {
            Type = "district-act",
            Title = $"Акт виконаних робіт за {f:dd.MM.yyyy}–{t:dd.MM.yyyy}. Замовник: {payer.OrganizationName ?? payer.Name}",
            Columns = new()
            {
                // службовий код послуги (PROF_*) в акт не виводиться — лише назва (правило B1)
                new("n", "№", true), new("name", "Послуга"), new("qty", "Кількість", true), new("price", "Ціна, грн", true), new("sum", "Сума, грн", true)
            },
            Rows = lines,
            TotalRow = new() { ["name"] = "Разом", ["qty"] = charges.Count, ["sum"] = total },
            Totals = new() { ["amount"] = total, ["orders"] = charges.Select(c => c.OrderId).Distinct().Count(), ["lines"] = charges.Count },
            Note = $"Виконавець: {requisites?.LegalName}{(string.IsNullOrWhiteSpace(requisites?.Edrpou) ? "" : ", ЄДРПОУ " + requisites!.Edrpou)}. " +
                   $"Замовник: {payer.OrganizationName ?? payer.Name}{(string.IsNullOrWhiteSpace(payer.Edrpou) ? "" : ", ЄДРПОУ " + payer.Edrpou)}" +
                   $"{(string.IsNullOrWhiteSpace(payer.ContractNumber) ? "" : ", договір № " + payer.ContractNumber)}. Замовлень: {charges.Select(c => c.OrderId).Distinct().Count()}."
        };
    }
}
