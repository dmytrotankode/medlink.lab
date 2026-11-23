using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class FinanceReportService
{
    public static readonly string[] GroupBys = { "payer", "program", "service", "point" };
    private readonly LisDbContext _db;
    public FinanceReportService(LisDbContext db) => _db = db;

    private static (DateTime From, DateTime To) Range(DateTime? from, DateTime? to)
    {
        var f = DateTime.SpecifyKind((from ?? DateTime.UtcNow.AddDays(-30)).Date, DateTimeKind.Utc);
        var t = DateTime.SpecifyKind((to ?? DateTime.UtcNow).Date.AddDays(1), DateTimeKind.Utc);
        if (t <= f) throw ValidationException.Field("to", "Кінець періоду раніше за початок");
        if ((t - f).TotalDays > 800) throw ValidationException.Field("to", "Період звіту — не більше 800 діб");
        return (f, t);
    }

    private IQueryable<LabOrderCharge> ChargesInRange(DateTime f, DateTime t) =>
        _db.OrderCharges.AsNoTracking().Include(c => c.Order).Include(c => c.Payer)
            .Where(c => c.Order!.RecordState != RecordStates.Deleted && c.Order.Status != OrderStatuses.Cancelled && c.Order.Status != OrderStatuses.Rejected && c.Order.OrderDatetime >= f && c.Order.OrderDatetime < t);
    public async Task<object> RevenueAsync(DateTime? from, DateTime? to, string? groupBy)
    {
        var g = string.IsNullOrWhiteSpace(groupBy) ? "payer" : groupBy.Trim().ToLowerInvariant();
        if (!GroupBys.Contains(g)) throw ValidationException.Field("groupBy", $"Розріз: {string.Join(", ", GroupBys)}");
        var (f, t) = Range(from, to);
        var charges = await ChargesInRange(f, t).ToListAsync();
        var depts = g == "point" ? await _db.Divisions.AsNoTracking().ToDictionaryAsync(d => d.Id, d => string.IsNullOrWhiteSpace(d.Name) ? d.Code : d.Name) : new Dictionary<string, string>();

        (string Key, string Label) KeyOf(LabOrderCharge c) => g switch
        {
            "payer" => (c.Payer?.Edrpou ?? c.Payer?.OrganizationName ?? c.PayerId, c.Payer?.OrganizationName ?? c.Payer?.Name ?? "Без платника"),
            "program" => (c.PayerId, c.Payer?.Name ?? "Без програми"),
            "service" => (c.Code, $"{c.Code} · {c.Name}"),
            _ => (c.Order!.DepartmentId ?? "-", c.Order.DepartmentId != null ? depts.GetValueOrDefault(c.Order.DepartmentId, c.Order.DepartmentId) : "Без пункту")
        };

        var rows = charges.GroupBy(c => KeyOf(c).Key).Select(grp => new
        {
            key = grp.Key, label = KeyOf(grp.First()).Label, orders = grp.Select(c => c.OrderId).Distinct().Count(), lines = grp.Count(),
            amount = grp.Sum(c => c.Amount), payerAmount = grp.Sum(c => c.PayerAmount), patientAmount = grp.Sum(c => c.PatientAmount)
        }).OrderByDescending(r => r.amount).ToList();

        var pays = await _db.Payments.AsNoTracking().Where(p => p.RecordState != RecordStates.Deleted && p.PaidAt >= f && p.PaidAt < t).Select(p => new { p.Amount, p.Method }).ToListAsync();
        return new
        {
            from = f, to = t.AddDays(-1), groupBy = g, rows,
            totals = new { orders = charges.Select(c => c.OrderId).Distinct().Count(), amount = rows.Sum(r => r.amount), payerAmount = rows.Sum(r => r.payerAmount), patientAmount = rows.Sum(r => r.patientAmount) },
            received = new { cash = pays.Where(p => p.Method == "CASH").Sum(p => p.Amount), card = pays.Where(p => p.Method == "CARD").Sum(p => p.Amount), transfer = pays.Where(p => p.Method == "TRANSFER").Sum(p => p.Amount), refunds = -pays.Where(p => p.Amount < 0).Sum(p => p.Amount), net = pays.Sum(p => p.Amount) }
        };
    }
    public async Task<object> ReceivablesAsync(DateTime? asOf)
    {
        var at = DateTime.SpecifyKind((asOf ?? DateTime.UtcNow).Date.AddDays(1), DateTimeKind.Utc);
        var invoices = await _db.Invoices.AsNoTracking().Include(i => i.Payer).Where(i => i.RecordState != RecordStates.Deleted && i.Status != "CANCELLED" && i.IssuedAt < at).ToListAsync();
        var invoicedChargeIds = invoices.SelectMany(i => ParseIds(i.ChargeIdsJson)).ToHashSet();
        var payers = await _db.Payers.AsNoTracking().Where(p => p.Kind != PayerKinds.Patient && p.RecordState != RecordStates.Deleted).ToListAsync();
        var unbilled = await _db.OrderCharges.AsNoTracking().Include(c => c.Order)
            .Where(c => c.PayerKind != PayerKinds.Patient && c.PayerAmount > 0 && c.Order!.Status != OrderStatuses.Cancelled && c.Order.Status != OrderStatuses.Rejected && c.Order.OrderDatetime < at).ToListAsync();
        var unbilledBy = unbilled.Where(c => !invoicedChargeIds.Contains(c.Id)).GroupBy(c => c.PayerId).ToDictionary(g => g.Key, g => g.Sum(c => c.PayerAmount));

        var rows = payers.Select(p =>
        {
            var inv = invoices.Where(i => i.PayerId == p.Id).ToList();
            var open = inv.Where(i => i.Status != "PAID" || i.PaidAt >= at).ToList();
            decimal Age(int lo, int hi) => open.Where(i => { var d = (at.AddDays(-1) - i.IssuedAt.Date).TotalDays; return d >= lo && d <= hi; }).Sum(i => i.Amount);
            var invoiced = inv.Sum(i => i.Amount);
            var outstanding = open.Sum(i => i.Amount);
            return new
            {
                payerId = p.Id, payerName = p.Name, organization = p.OrganizationName, kind = p.Kind,
                invoiced, paid = invoiced - outstanding, outstanding, age0_30 = Age(0, 30), age31_60 = Age(31, 60), age61_90 = Age(61, 90), age90plus = Age(91, int.MaxValue),
                notInvoiced = unbilledBy.GetValueOrDefault(p.Id), invoicesCount = inv.Count, openInvoices = open.Count
            };
        }).Where(r => r.invoicesCount > 0 || r.notInvoiced > 0).OrderByDescending(r => r.outstanding + r.notInvoiced).ToList();

        var orders = await _db.Orders.AsNoTracking().Where(o => o.RecordState != RecordStates.Deleted && o.Status != OrderStatuses.Cancelled && o.Status != OrderStatuses.Rejected && o.PatientAmount > o.PaidAmount).Select(o => new { o.PatientAmount, o.PaidAmount }).ToListAsync();
        return new
        {
            asOf = at.AddDays(-1), rows,
            totals = new { invoiced = rows.Sum(r => r.invoiced), paid = rows.Sum(r => r.paid), outstanding = rows.Sum(r => r.outstanding), notInvoiced = rows.Sum(r => r.notInvoiced), age90plus = rows.Sum(r => r.age90plus) },
            patientDebt = new { orders = orders.Count, amount = orders.Sum(o => o.PatientAmount - o.PaidAmount) }
        };
    }

    private static IEnumerable<string> ParseIds(string json)
    {
        try { return JsonSerializer.Deserialize<List<string>>(json) ?? new(); } catch { return Array.Empty<string>(); }
    }
    public async Task<object> MarginAsync(DateTime? from, DateTime? to)
    {
        var (f, t) = Range(from, to);
        var charges = await ChargesInRange(f, t).ToListAsync();
        var orderIds = charges.Select(c => c.OrderId).Distinct().ToList();
        var performers = await _db.Performers.AsNoTracking().Where(p => p.Kind == PerformerKinds.External).ToDictionaryAsync(p => p.Id, p => p.Name);
        var externalIds = performers.Keys.ToList();
        var tests = new List<LabOrderTest>();
        foreach (var chunk in orderIds.Chunk(500))
            tests.AddRange(await _db.OrderTests.AsNoTracking().Where(x => chunk.Contains(x.OrderId) && x.PerformerId != null && externalIds.Contains(x.PerformerId) && x.Status != OrderTestStatuses.Rejected).ToListAsync());
        var perfTests = await _db.PerformerTests.AsNoTracking().ToListAsync();
        var costOf = perfTests.GroupBy(p => (p.PerformerId, p.TestId)).ToDictionary(g => g.Key, g => g.First().Cost ?? 0m);

        var costRows = tests.Select(x => new { x.OrderId, Key = x.ProfileId ?? x.TestId, x.PerformerId, Cost = costOf.GetValueOrDefault((x.PerformerId!, x.TestId)), HasPrice = costOf.ContainsKey((x.PerformerId!, x.TestId)) }).ToList();
        var byService = charges.GroupBy(c => (c.Code, c.Name, Key: c.ProfileId ?? c.TestId ?? c.PackageId ?? c.Code)).Select(grp =>
        {
            var ids = grp.Select(c => c.OrderId).ToHashSet();
            var cost = costRows.Where(r => r.Key == grp.Key.Key && ids.Contains(r.OrderId)).Sum(r => r.Cost);
            var revenue = grp.Sum(c => c.Amount);
            return new { code = grp.Key.Code, name = grp.Key.Name, lines = grp.Count(), revenue, sendOutCost = cost, margin = revenue - cost };
        }).OrderByDescending(r => r.revenue).ToList();
        var attributed = byService.Sum(r => r.sendOutCost);
        var totalCost = costRows.Sum(r => r.Cost);
        var revenueTotal = charges.Sum(c => c.Amount);
        return new
        {
            from = f, to = t.AddDays(-1), reagentCostIncluded = false,
            totals = new { revenue = revenueTotal, sendOutCost = totalCost, margin = revenueTotal - totalCost, marginPct = revenueTotal == 0 ? 0m : Math.Round((revenueTotal - totalCost) * 100m / revenueTotal, 1) },
            byService,
            unattributedSendOutCost = totalCost - attributed,
            byPerformer = costRows.GroupBy(r => r.PerformerId!).Select(g => new { performerId = g.Key, performerName = performers.GetValueOrDefault(g.Key, g.Key), tests = g.Count(), cost = g.Sum(r => r.Cost), withoutPrice = g.Count(r => !r.HasPrice) }).OrderByDescending(r => r.cost).ToList()
        };
    }
}
