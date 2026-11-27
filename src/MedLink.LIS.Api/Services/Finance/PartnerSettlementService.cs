// FR-GAP-062: взаєморозрахунки з партнерами — акт виконаних робіт референс-лабораторії за період (обсяги за показниками × вартість за прайсом виконавця,
// виставлено, сплачено, залишок) і зведення «клієнти (пункти забору, клініки-партнери) ↔ виконавці (референс-лабораторії)» з чистою позицією.
using System.Globalization;
using System.Net;
using System.Text;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class PartnerSettlementService
{
    private readonly LisDbContext _db;
    private readonly PerformerSettlementService _performers;

    public PartnerSettlementService(LisDbContext db, PerformerSettlementService performers) { _db = db; _performers = performers; }

    private static (DateTime From, DateTime To) Period(DateTime? from, DateTime? to)
    {
        var f = (from ?? DateTime.UtcNow.AddDays(-30)).Date; var t = (to ?? DateTime.UtcNow).Date.AddDays(1);
        if (t <= f) throw ValidationException.Field("to", "Кінець періоду раніше за початок");
        return (f, t);
    }

    /// <summary>Акт виконаних робіт референс-лабораторії за період: обсяги за показниками, вартість за прайсом виконавця, рахунки й залишок до сплати.</summary>
    public async Task<object> PerformerActAsync(string performerId, DateTime? from, DateTime? to)
    {
        var (f, t) = Period(from, to);
        var performer = await _db.Performers.AsNoTracking().FirstOrDefaultAsync(p => (p.Id == performerId || p.Code == performerId) && p.RecordState != RecordStates.Deleted)
            ?? throw NotFoundException.For("Виконавець (лабораторія)", performerId);
        var items = await _db.SendOutItems.AsNoTracking().Include(i => i.OrderTest).ThenInclude(o => o!.Test).Include(i => i.SendOut)
            .Where(i => i.SendOut!.PerformerId == performer.Id && i.SendOut.Status != SendOutStatuses.Cancelled
                        && (i.SendOut.DispatchedAt ?? i.SendOut.CreatedOn) >= f && (i.SendOut.DispatchedAt ?? i.SendOut.CreatedOn) < t
                        && i.Status != SendOutItemStatuses.Rejected && i.Status != SendOutItemStatuses.Recalled).ToListAsync();
        var costs = (await _db.PerformerTests.AsNoTracking().Where(p => p.PerformerId == performer.Id).ToListAsync()).GroupBy(p => p.TestId).ToDictionary(g => g.Key, g => g.First().Cost ?? 0m);
        var lines = items.Where(i => i.OrderTest != null).GroupBy(i => i.OrderTest!.TestId).Select(g =>
        {
            var test = g.First().OrderTest!;
            var cost = costs.GetValueOrDefault(g.Key);
            return new { testCode = test.TestCode, testName = test.Test?.Name ?? test.TestCode, volume = g.Count(), unitCost = cost, amount = Math.Round(cost * g.Count(), 2) };
        }).OrderBy(l => l.testCode).ToList();
        var invoices = await _db.PerformerInvoices.AsNoTracking().Where(i => i.PerformerId == performer.Id && i.RecordState != RecordStates.Deleted && i.Status != PerformerInvoiceStatuses.Cancelled
                                                                          && i.InvoiceDate >= f && i.InvoiceDate < t).OrderBy(i => i.InvoiceDate).ToListAsync();
        var total = lines.Sum(l => l.amount);
        var billed = invoices.Sum(i => i.Amount); var paid = invoices.Sum(i => i.PaidAmount);
        return new
        {
            performer = new { performer.Id, performer.Code, performer.Name }, from = f, to = t.AddDays(-1),
            lines, volume = lines.Sum(l => l.volume), amount = total,
            invoices = invoices.Select(i => new { i.Id, i.Number, i.InvoiceDate, i.Amount, i.Status, i.PaidAmount }).ToList(),
            billed, paid, outstanding = billed - paid, notYetBilled = total - invoices.Sum(i => i.ExpectedAmount)
        };
    }

    /// <summary>Друкована форма акта (HTML): реквізити сторін, таблиця обсягів і сум, підсумок розрахунків.</summary>
    public async Task<string> PerformerActHtmlAsync(string performerId, DateTime? from, DateTime? to)
    {
        dynamic act = await PerformerActAsync(performerId, from, to);
        string H(object? s) => WebUtility.HtmlEncode(Convert.ToString(s, CultureInfo.InvariantCulture) ?? "");
        string M(decimal v) => v.ToString("N2", new CultureInfo("uk-UA"));
        var sb = new StringBuilder();
        sb.Append("<!doctype html><html lang=\"uk\"><head><meta charset=\"utf-8\"><title>Акт виконаних робіт</title><style>body{font:14px Arial,sans-serif;margin:24px}table{border-collapse:collapse;width:100%}td,th{border:1px solid #444;padding:4px 8px}th{background:#eee}td.n{text-align:right}</style></head><body>");
        sb.Append($"<h2>Акт виконаних робіт (референс-лабораторія)</h2><p>Виконавець: <b>{H(act.performer.Name)}</b><br>Період: {((DateTime)act.from):dd.MM.yyyy} – {((DateTime)act.to):dd.MM.yyyy}</p>");
        sb.Append("<table><tr><th>Код</th><th>Показник</th><th>Обсяг</th><th>Ціна, грн</th><th>Сума, грн</th></tr>");
        foreach (var l in act.lines) sb.Append($"<tr><td>{H(l.testCode)}</td><td>{H(l.testName)}</td><td class=\"n\">{l.volume}</td><td class=\"n\">{M(l.unitCost)}</td><td class=\"n\">{M(l.amount)}</td></tr>");
        sb.Append($"<tr><th colspan=\"2\">Разом</th><th class=\"n\">{act.volume}</th><th></th><th class=\"n\">{M(act.amount)}</th></tr></table>");
        sb.Append($"<p>Виставлено рахунків: <b>{M(act.billed)}</b> грн; сплачено: <b>{M(act.paid)}</b> грн; залишок до сплати: <b>{M(act.outstanding)}</b> грн.</p>");
        sb.Append("<p>Замовник: ______________________ &nbsp;&nbsp; Виконавець: ______________________</p></body></html>");
        return sb.ToString();
    }

    /// <summary>Зведені взаєморозрахунки за період: клієнти (пункти забору й клініки-партнери) — дебіторка, виконавці (референс-лабораторії) — кредиторка, чиста позиція.</summary>
    public async Task<object> PartnerSettlementsAsync(DateTime? from, DateTime? to)
    {
        var (f, t) = Period(from, to);
        var clients = await _db.Payers.AsNoTracking().Where(p => p.Kind == PayerKinds.Clinic && p.RecordState != RecordStates.Deleted).OrderBy(p => p.Name).ToListAsync();
        var ids = clients.Select(c => c.Id).ToList();
        var orders = await _db.Orders.AsNoTracking().Where(o => o.PayerId != null && ids.Contains(o.PayerId) && o.OrderDatetime >= f && o.OrderDatetime < t && o.Status != OrderStatuses.Cancelled && o.RecordState != RecordStates.Deleted)
            .GroupBy(o => o.PayerId!).Select(g => new { g.Key, Orders = g.Count(), Tests = g.Sum(o => o.Tests.Count), Amount = g.Sum(o => o.PayerAmount) }).ToListAsync();
        var invoices = await _db.Invoices.AsNoTracking().Where(i => ids.Contains(i.PayerId) && i.Status != "CANCELLED" && i.IssuedAt >= f && i.IssuedAt < t).ToListAsync();
        var clientRows = clients.Select(c =>
        {
            var o = orders.FirstOrDefault(x => x.Key == c.Id); var inv = invoices.Where(i => i.PayerId == c.Id).ToList();
            var invoiced = inv.Sum(i => i.Amount); var paid = inv.Where(i => i.Status == "PAID").Sum(i => i.Amount);
            return new { payerId = c.Id, code = c.Code, name = c.Name, orders = o?.Orders ?? 0, tests = o?.Tests ?? 0, amount = o?.Amount ?? 0m, invoiced, paid, receivable = invoiced - paid, notInvoiced = (o?.Amount ?? 0m) - invoiced };
        }).Where(r => r.orders > 0 || r.invoiced > 0).ToList();

        dynamic perf = await _performers.SettlementsAsync(f, t.AddDays(-1));
        var performerRows = ((IEnumerable<dynamic>)perf.rows).Select(r => new { performerId = (string)r.performerId, name = (string)r.performerName, items = (int)r.items, byRegistry = (decimal)r.byRegistry, billed = (decimal)r.billed, paid = (decimal)r.paid, payable = (decimal)r.billed - (decimal)r.paid }).ToList();

        var receivable = clientRows.Sum(r => r.receivable); var payable = performerRows.Sum(r => r.payable);
        return new
        {
            from = f, to = t.AddDays(-1), clients = clientRows, performers = performerRows,
            totals = new { clientAmount = clientRows.Sum(r => r.amount), invoiced = clientRows.Sum(r => r.invoiced), receivable, performerByRegistry = performerRows.Sum(r => r.byRegistry), performerBilled = performerRows.Sum(r => r.billed), payable, netPosition = receivable - payable }
        };
    }
}
