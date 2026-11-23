using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class PerformerInvoiceLineRequest
{
    public string? SendOutItemId { get; set; }
    public string? ExternalOrderNumber { get; set; }
    public string? ExternalCode { get; set; }
    public string? Description { get; set; }
    public decimal Amount { get; set; }
}

public sealed class PerformerInvoiceRequest
{
    public string PerformerId { get; set; } = "";
    public string Number { get; set; } = "";
    public DateTime? InvoiceDate { get; set; }
    public DateTime? PeriodFrom { get; set; }
    public DateTime? PeriodTo { get; set; }
    public decimal Amount { get; set; }
    public string? Note { get; set; }
    public List<PerformerInvoiceLineRequest> Lines { get; set; } = new();
}

public sealed class PerformerInvoiceResolveRequest { public string Reason { get; set; } = ""; }
public sealed class PerformerInvoicePayRequest { public DateTime? PaidAt { get; set; } public string? Reference { get; set; } }

public sealed class PerformerEvaluationRequest
{
    public string PerformerId { get; set; } = "";
    public int Year { get; set; }
    public int TatScore { get; set; }
    public int QualityScore { get; set; }
    public int ServiceScore { get; set; }
    public int PriceScore { get; set; }
    public string? Decision { get; set; }
    public string? Note { get; set; }
    public DateTime? NextReviewAt { get; set; }
}

public sealed class PerformerSettlementService
{
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;

    public PerformerSettlementService(LisDbContext db, IAuditService audit, ICurrentEmployee current)
    { _db = db; _audit = audit; _current = current; }

    private static object Map(LabPerformerInvoice i, List<LabPerformerInvoiceLine> lines, bool withLines) => new
    {
        i.Id, i.PerformerId, performerName = i.Performer?.Name, i.Number, i.InvoiceDate, i.PeriodFrom, i.PeriodTo, i.Amount, i.Status, i.ExpectedAmount, i.Difference,
        i.ReconciledAt, i.ResolveReason, i.PaidAmount, i.PaidAt, i.PaymentRef, i.Note, linesCount = lines.Count,
        lines = withLines ? lines.OrderBy(l => l.CreatedOn).Select(l => new { l.Id, l.SendOutItemId, l.ExternalOrderNumber, l.ExternalCode, l.Description, l.Amount, l.ExpectedAmount, l.MatchStatus }) : null
    };

    private Task<List<LabPerformerInvoiceLine>> LinesAsync(string invoiceId) => _db.PerformerInvoiceLines.Where(l => l.InvoiceId == invoiceId).ToListAsync();

    public async Task<List<object>> InvoicesAsync(string? performerId, string? status)
    {
        var q = _db.PerformerInvoices.AsNoTracking().Include(i => i.Performer).Where(i => i.RecordState != RecordStates.Deleted);
        if (!string.IsNullOrWhiteSpace(performerId)) q = q.Where(i => i.PerformerId == performerId);
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(i => i.Status == status);
        var list = await q.OrderByDescending(i => i.InvoiceDate).Take(500).ToListAsync();
        var ids = list.Select(i => i.Id).ToList();
        var lines = (await _db.PerformerInvoiceLines.AsNoTracking().Where(l => ids.Contains(l.InvoiceId)).ToListAsync()).ToLookup(l => l.InvoiceId);
        return list.Select(i => Map(i, lines[i.Id].ToList(), false)).ToList();
    }

    private async Task<LabPerformerInvoice> LoadAsync(string id) =>
        await _db.PerformerInvoices.Include(i => i.Performer).FirstOrDefaultAsync(i => i.Id == id && i.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Рахунок виконавця", id);

    public async Task<object> GetInvoiceAsync(string id)
    {
        var inv = await LoadAsync(id);
        return Map(inv, await LinesAsync(inv.Id), true);
    }

    public async Task<object> CreateInvoiceAsync(PerformerInvoiceRequest req)
    {
        var performer = await _db.Performers.FirstOrDefaultAsync(p => p.Id == req.PerformerId && p.RecordState != RecordStates.Deleted) ?? throw ValidationException.Field("performerId", "Лабораторію-виконавця не знайдено");
        if (performer.Kind != PerformerKinds.External) throw ValidationException.Field("performerId", "Рахунки ведуться лише для зовнішніх лабораторій");
        if (string.IsNullOrWhiteSpace(req.Number)) throw ValidationException.Field("number", "Вкажіть номер рахунку виконавця");
        if (req.Amount < 0) throw ValidationException.Field("amount", "Сума не може бути від'ємною");
        if (req.PeriodFrom != null && req.PeriodTo != null && req.PeriodTo < req.PeriodFrom) throw ValidationException.Field("periodTo", "Кінець періоду раніше за початок");
        var number = req.Number.Trim();
        if (await _db.PerformerInvoices.AnyAsync(i => i.PerformerId == performer.Id && i.Number == number && i.Status != PerformerInvoiceStatuses.Cancelled && i.RecordState != RecordStates.Deleted))
            throw new ConflictException($"Рахунок № {number} виконавця «{performer.Name}» уже зареєстровано");
        if (req.Lines.Count > 0 && req.Lines.Sum(l => l.Amount) != req.Amount)
            throw ValidationException.Field("amount", $"Сума рахунку ({req.Amount:0.00}) не дорівнює сумі рядків ({req.Lines.Sum(l => l.Amount):0.00})");
        var itemIds = req.Lines.Where(l => !string.IsNullOrWhiteSpace(l.SendOutItemId)).Select(l => l.SendOutItemId!).Distinct().ToList();
        var knownItems = await _db.SendOutItems.Where(i => itemIds.Contains(i.Id)).Select(i => i.Id).ToListAsync();
        if (knownItems.Count != itemIds.Count) throw ValidationException.Field("lines", $"Пробу реєстру не знайдено: {string.Join(", ", itemIds.Except(knownItems))}");
        var inv = new LabPerformerInvoice
        {
            PerformerId = performer.Id, Number = number, InvoiceDate = req.InvoiceDate ?? DateTime.UtcNow, PeriodFrom = req.PeriodFrom?.Date, PeriodTo = req.PeriodTo?.Date, Amount = req.Amount, Note = req.Note
        };
        var createdOn = DateTime.UtcNow;
        var lines = req.Lines.Select((l, n) => new LabPerformerInvoiceLine { CreatedOn = createdOn.AddTicks(n * 10), InvoiceId = inv.Id, SendOutItemId = string.IsNullOrWhiteSpace(l.SendOutItemId) ? null : l.SendOutItemId, ExternalOrderNumber = l.ExternalOrderNumber?.Trim(), ExternalCode = l.ExternalCode?.Trim(), Description = l.Description, Amount = l.Amount }).ToList();
        _db.PerformerInvoices.Add(inv);
        _db.PerformerInvoiceLines.AddRange(lines);
        _audit.Log("PERFORMER_INVOICE", "lab_performer_invoice", inv.Id, null, new { performer = performer.Code, inv.Number, inv.Amount, lines = lines.Count });
        await _db.SaveChangesAsync();
        inv.Performer = performer;
        return Map(inv, lines, true);
    }

    public async Task<object> ReconcileAsync(string id)
    {
        var inv = await LoadAsync(id);
        var lines = await LinesAsync(inv.Id);
        if (inv.Status is PerformerInvoiceStatuses.Paid or PerformerInvoiceStatuses.Cancelled) throw new ConflictException("Оплачений або анульований рахунок не звіряється");
        if (lines.Count == 0) throw new ConflictException("У рахунку немає рядків — додайте рядки (проби/показники), щоб звірити з реєстрами");

        var items = await _db.SendOutItems.AsNoTracking().Include(i => i.OrderTest).Include(i => i.SendOut)
            .Where(i => i.SendOut!.PerformerId == inv.PerformerId && i.SendOut.Status != SendOutStatuses.Cancelled).ToListAsync();
        var cost = (await _db.PerformerTests.AsNoTracking().Where(p => p.PerformerId == inv.PerformerId).ToListAsync()).GroupBy(p => p.TestId).ToDictionary(g => g.Key, g => g.First().Cost);
        var otherBilled = (await _db.PerformerInvoiceLines.AsNoTracking().Include(l => l.Invoice)
            .Where(l => l.SendOutItemId != null && l.InvoiceId != inv.Id && l.Invoice!.PerformerId == inv.PerformerId && l.Invoice.Status != PerformerInvoiceStatuses.Cancelled).Select(l => l.SendOutItemId!).ToListAsync()).ToHashSet();

        var used = new HashSet<string>();
        foreach (var l in lines)
        {
            LabSendOutItem? it = null;
            if (!string.IsNullOrWhiteSpace(l.SendOutItemId)) it = items.FirstOrDefault(x => x.Id == l.SendOutItemId);
            else if (!string.IsNullOrWhiteSpace(l.ExternalOrderNumber))
                it = items.FirstOrDefault(x => x.ExternalOrderNumber == l.ExternalOrderNumber && (string.IsNullOrWhiteSpace(l.ExternalCode) || x.ExternalCode == l.ExternalCode) && !used.Contains(x.Id))
                     ?? items.FirstOrDefault(x => x.ExternalOrderNumber == l.ExternalOrderNumber && (string.IsNullOrWhiteSpace(l.ExternalCode) || x.ExternalCode == l.ExternalCode));
            if (it == null) { l.SendOutItemId = null; l.ExpectedAmount = 0; l.MatchStatus = PerformerLineMatch.NotInRegistry; continue; }
            l.SendOutItemId = it.Id;
            if (!used.Add(it.Id) || otherBilled.Contains(it.Id)) { l.ExpectedAmount = 0; l.MatchStatus = PerformerLineMatch.Duplicate; continue; }
            if (it.Status is SendOutItemStatuses.Rejected or SendOutItemStatuses.Recalled) { l.ExpectedAmount = 0; l.MatchStatus = PerformerLineMatch.NotPayable; continue; }
            var expected = it.OrderTest != null ? cost.GetValueOrDefault(it.OrderTest.TestId) ?? 0m : 0m;
            l.ExpectedAmount = expected;
            l.MatchStatus = Math.Abs(expected - l.Amount) < 0.005m ? PerformerLineMatch.Matched : PerformerLineMatch.AmountDiff;
        }
        inv.ExpectedAmount = lines.Sum(l => l.ExpectedAmount);
        inv.Difference = inv.Amount - inv.ExpectedAmount;
        inv.ReconciledAt = DateTime.UtcNow; inv.ReconciledById = _current.EmployeeId; inv.ResolveReason = null;
        inv.Status = inv.Difference == 0 && lines.All(l => l.MatchStatus == PerformerLineMatch.Matched) ? PerformerInvoiceStatuses.Reconciled : PerformerInvoiceStatuses.Disputed;

        var billed = (await _db.PerformerInvoiceLines.AsNoTracking().Include(l => l.Invoice).Where(l => l.SendOutItemId != null && l.Invoice!.PerformerId == inv.PerformerId && l.Invoice.Status != PerformerInvoiceStatuses.Cancelled && l.InvoiceId != inv.Id).Select(l => l.SendOutItemId!).ToListAsync()).ToHashSet();
        var inThis = lines.Where(l => l.SendOutItemId != null).Select(l => l.SendOutItemId!).ToHashSet();
        var from = inv.PeriodFrom; var to = inv.PeriodTo?.AddDays(1);
        var unbilled = items.Where(i => i.Status is SendOutItemStatuses.Sent or SendOutItemStatuses.Accepted or SendOutItemStatuses.Resulted
                                        && !billed.Contains(i.Id) && !inThis.Contains(i.Id)
                                        && (from == null || (i.SendOut!.DispatchedAt ?? i.SendOut.CreatedOn) >= from) && (to == null || (i.SendOut!.DispatchedAt ?? i.SendOut.CreatedOn) < to))
            .Select(i => new { itemId = i.Id, externalOrderNumber = i.ExternalOrderNumber, externalCode = i.ExternalCode, testCode = i.OrderTest?.TestCode, expected = i.OrderTest != null ? cost.GetValueOrDefault(i.OrderTest.TestId) ?? 0m : 0m }).ToList();

        _audit.Log("PERFORMER_INVOICE_RECONCILE", "lab_performer_invoice", inv.Id, null, new { inv.Number, inv.Status, inv.Amount, inv.ExpectedAmount, inv.Difference });
        await _db.SaveChangesAsync();
        return new { invoice = Map(inv, lines, true), unbilled, unbilledExpected = unbilled.Sum(u => u.expected) };
    }

    public async Task<object> ResolveAsync(string id, PerformerInvoiceResolveRequest req)
    {
        var inv = await LoadAsync(id);
        if (inv.Status != PerformerInvoiceStatuses.Disputed) throw new ConflictException("Прийняти розбіжність можна лише для рахунку з розбіжностями");
        if (string.IsNullOrWhiteSpace(req.Reason)) throw ValidationException.Field("reason", "Вкажіть причину прийняття розбіжності");
        inv.Status = PerformerInvoiceStatuses.Reconciled; inv.ResolveReason = req.Reason.Trim();
        _audit.Log("PERFORMER_INVOICE_RESOLVE", "lab_performer_invoice", inv.Id, null, new { inv.Number, inv.Difference }, req.Reason);
        await _db.SaveChangesAsync();
        return Map(inv, await LinesAsync(inv.Id), true);
    }

    public async Task<object> PayAsync(string id, PerformerInvoicePayRequest req)
    {
        var inv = await LoadAsync(id);
        if (inv.Status == PerformerInvoiceStatuses.Paid) throw new ConflictException("Рахунок уже оплачено");
        if (inv.Status != PerformerInvoiceStatuses.Reconciled)
            throw new LisException(409, "Конфлікт стану", "Оплата можлива після звірки з реєстрами без розбіжностей (або після їх прийняття).") { Code = "NOT_RECONCILED" };
        inv.Status = PerformerInvoiceStatuses.Paid; inv.PaidAmount = inv.Amount; inv.PaidAt = req.PaidAt ?? DateTime.UtcNow; inv.PaymentRef = req.Reference;
        _audit.Log("PERFORMER_INVOICE_PAY", "lab_performer_invoice", inv.Id, null, new { inv.Number, inv.Amount, req.Reference });
        await _db.SaveChangesAsync();
        return Map(inv, await LinesAsync(inv.Id), true);
    }

    public async Task<object> CancelAsync(string id, string? reason)
    {
        var inv = await LoadAsync(id);
        if (inv.Status == PerformerInvoiceStatuses.Paid) throw new ConflictException("Оплачений рахунок анулювати не можна");
        if (inv.Status == PerformerInvoiceStatuses.Cancelled) throw new ConflictException("Рахунок уже анульовано");
        if (string.IsNullOrWhiteSpace(reason)) throw ValidationException.Field("reason", "Вкажіть причину анулювання");
        inv.Status = PerformerInvoiceStatuses.Cancelled; inv.Note = string.IsNullOrWhiteSpace(inv.Note) ? reason : inv.Note + " | " + reason;
        _audit.Log("PERFORMER_INVOICE_CANCEL", "lab_performer_invoice", inv.Id, null, new { inv.Number }, reason);
        await _db.SaveChangesAsync();
        return Map(inv, await LinesAsync(inv.Id), true);
    }

    private static (DateTime From, DateTime To) Period(DateTime? from, DateTime? to, int days)
    {
        var f = DateTime.SpecifyKind((from ?? DateTime.UtcNow.AddDays(-days)).Date, DateTimeKind.Utc);
        var t = DateTime.SpecifyKind((to ?? DateTime.UtcNow).Date.AddDays(1), DateTimeKind.Utc);
        if (t <= f) throw ValidationException.Field("to", "Кінець періоду раніше за початок");
        return (f, t);
    }

    public async Task<object> SettlementsAsync(DateTime? from, DateTime? to)
    {
        var (f, t) = Period(from, to, 90);
        var performers = await _db.Performers.AsNoTracking().Where(p => p.Kind == PerformerKinds.External && p.RecordState != RecordStates.Deleted).OrderBy(p => p.Name).ToListAsync();
        var items = await _db.SendOutItems.AsNoTracking().Include(i => i.OrderTest).Include(i => i.SendOut)
            .Where(i => i.SendOut!.Status != SendOutStatuses.Cancelled && (i.SendOut.DispatchedAt ?? i.SendOut.CreatedOn) >= f && (i.SendOut.DispatchedAt ?? i.SendOut.CreatedOn) < t).ToListAsync();
        var costs = (await _db.PerformerTests.AsNoTracking().ToListAsync()).GroupBy(p => (p.PerformerId, p.TestId)).ToDictionary(g => g.Key, g => g.First().Cost ?? 0m);
        var invoices = await _db.PerformerInvoices.AsNoTracking().Where(i => i.RecordState != RecordStates.Deleted && i.Status != PerformerInvoiceStatuses.Cancelled && i.InvoiceDate >= f && i.InvoiceDate < t).ToListAsync();
        var rows = performers.Select(p =>
        {
            var its = items.Where(i => i.SendOut!.PerformerId == p.Id && i.Status is not (SendOutItemStatuses.Rejected or SendOutItemStatuses.Recalled)).ToList();
            var inv = invoices.Where(i => i.PerformerId == p.Id).ToList();
            var byRegistry = its.Sum(i => i.OrderTest != null ? costs.GetValueOrDefault((p.Id, i.OrderTest.TestId)) : 0m);
            return new
            {
                performerId = p.Id, performerName = p.Name, items = its.Count, byRegistry, billed = inv.Sum(i => i.Amount), paid = inv.Sum(i => i.PaidAmount),
                outstanding = inv.Where(i => i.Status != PerformerInvoiceStatuses.Paid).Sum(i => i.Amount), disputed = inv.Count(i => i.Status == PerformerInvoiceStatuses.Disputed),
                notYetBilled = byRegistry - inv.Sum(i => i.ExpectedAmount)
            };
        }).Where(r => r.items > 0 || r.billed > 0).ToList();
        return new { from = f, to = t.AddDays(-1), rows, totals = new { byRegistry = rows.Sum(r => r.byRegistry), billed = rows.Sum(r => r.billed), paid = rows.Sum(r => r.paid), outstanding = rows.Sum(r => r.outstanding) } };
    }

    public async Task<List<object>> QualityAsync(DateTime? from, DateTime? to, string? performerId)
    {
        var (f, t) = Period(from, to, 365);
        var q = _db.Performers.AsNoTracking().Where(p => p.Kind == PerformerKinds.External && p.RecordState != RecordStates.Deleted);
        if (!string.IsNullOrWhiteSpace(performerId)) q = q.Where(p => p.Id == performerId);
        var performers = await q.OrderBy(p => p.Name).ToListAsync();
        var res = new List<object>();
        foreach (var p in performers) res.Add(await QualityDictAsync(p, f, t));
        return res;
    }

    private async Task<Dictionary<string, object>> QualityDictAsync(LabPerformer p, DateTime f, DateTime t)
    {
        var now = DateTime.UtcNow;
        var items = await _db.SendOutItems.AsNoTracking().Include(i => i.SendOut)
            .Where(i => i.SendOut!.PerformerId == p.Id && i.SendOut.Status != SendOutStatuses.Cancelled && (i.SendOut.DispatchedAt ?? i.SendOut.CreatedOn) >= f && (i.SendOut.DispatchedAt ?? i.SendOut.CreatedOn) < t).ToListAsync();
        var resulted = items.Where(i => i.Status == SendOutItemStatuses.Resulted && i.ResultReceivedAt != null).ToList();
        var tat = resulted.Select(i => (i.ResultReceivedAt!.Value - (i.SendOut!.DispatchedAt ?? i.SendOut.CreatedOn)).TotalHours).OrderBy(x => x).ToList();
        double? Median() => tat.Count == 0 ? null : tat.Count % 2 == 1 ? tat[tat.Count / 2] : (tat[tat.Count / 2 - 1] + tat[tat.Count / 2]) / 2;
        var withDue = resulted.Where(i => i.DueAt != null).ToList();
        var open = items.Where(i => SendOutItemStatuses.Open.Contains(i.Status)).ToList();
        var inv = await _db.PerformerInvoices.AsNoTracking().Where(i => i.PerformerId == p.Id && i.Status != PerformerInvoiceStatuses.Cancelled && i.InvoiceDate >= f && i.InvoiceDate < t).ToListAsync();
        var invIds = inv.Select(i => i.Id).ToList();
        var invLines = await _db.PerformerInvoiceLines.AsNoTracking().Where(l => invIds.Contains(l.InvoiceId)).ToListAsync();
        var total = items.Count;
        return new Dictionary<string, object>
        {
            ["performerId"] = p.Id, ["performerName"] = p.Name, ["from"] = f, ["to"] = t.AddDays(-1),
            ["items"] = total, ["resulted"] = resulted.Count, ["rejected"] = items.Count(i => i.Status == SendOutItemStatuses.Rejected), ["recalled"] = items.Count(i => i.Status == SendOutItemStatuses.Recalled),
            ["open"] = open.Count, ["overdueOpen"] = open.Count(i => i.DueAt != null && i.DueAt < now),
            ["rejectRatePct"] = total == 0 ? 0m : Math.Round(items.Count(i => i.Status == SendOutItemStatuses.Rejected) * 100m / total, 1),
            ["tatAvgHours"] = tat.Count == 0 ? null! : Math.Round(tat.Average(), 1), ["tatMedianHours"] = Median() is { } m ? Math.Round(m, 1) : null!,
            ["onTimePct"] = withDue.Count == 0 ? null! : Math.Round(withDue.Count(i => i.ResultReceivedAt <= i.DueAt) * 100m / withDue.Count, 1),
            ["invoices"] = inv.Count, ["disputedInvoices"] = inv.Count(i => i.Status == PerformerInvoiceStatuses.Disputed || (i.Difference != 0 && i.ReconciledAt != null)),
            ["discrepancyLines"] = invLines.Count(l => l.MatchStatus is PerformerLineMatch.AmountDiff or PerformerLineMatch.NotInRegistry or PerformerLineMatch.NotPayable or PerformerLineMatch.Duplicate),
            ["discrepancyAmount"] = inv.Where(i => i.ReconciledAt != null).Sum(i => Math.Abs(i.Difference))
        };
    }

    public async Task<List<object>> EvaluationsAsync(string? performerId, int? year)
    {
        var q = _db.PerformerEvaluations.AsNoTracking().Include(e => e.Performer).Where(e => e.RecordState != RecordStates.Deleted);
        if (!string.IsNullOrWhiteSpace(performerId)) q = q.Where(e => e.PerformerId == performerId);
        if (year != null) q = q.Where(e => e.Year == year);
        return (await q.OrderByDescending(e => e.Year).ThenBy(e => e.Performer!.Name).ToListAsync()).Select(e => (object)new
        {
            e.Id, e.PerformerId, performerName = e.Performer?.Name, e.Year, e.TatScore, e.QualityScore, e.ServiceScore, e.PriceScore, e.TotalScore, e.Decision, e.EvaluatedAt, e.NextReviewAt, e.Note,
            metrics = JsonSerializer.Deserialize<JsonElement>(e.MetricsJson)
        }).ToList();
    }

    public async Task<object> EvaluateAsync(PerformerEvaluationRequest req)
    {
        var p = await _db.Performers.FirstOrDefaultAsync(x => x.Id == req.PerformerId && x.Kind == PerformerKinds.External && x.RecordState != RecordStates.Deleted) ?? throw ValidationException.Field("performerId", "Зовнішню лабораторію не знайдено");
        if (req.Year < 2000 || req.Year > DateTime.UtcNow.Year) throw ValidationException.Field("year", "Вкажіть рік оцінки (не пізніше поточного)");
        foreach (var (name, v) in new[] { ("tatScore", req.TatScore), ("qualityScore", req.QualityScore), ("serviceScore", req.ServiceScore), ("priceScore", req.PriceScore) })
            if (v is < 1 or > 5) throw ValidationException.Field(name, "Бал — від 1 до 5");
        var total = Math.Round((req.TatScore + req.QualityScore + req.ServiceScore + req.PriceScore) / 4m, 2);
        var decision = string.IsNullOrWhiteSpace(req.Decision) ? (total >= 4 ? PerformerDecisions.Approved : total >= 3 ? PerformerDecisions.Conditional : PerformerDecisions.NotApproved) : req.Decision.Trim().ToUpperInvariant();
        if (!PerformerDecisions.All.Contains(decision)) throw ValidationException.Field("decision", string.Join(" | ", PerformerDecisions.All));
        if (decision != PerformerDecisions.Approved && string.IsNullOrWhiteSpace(req.Note)) throw ValidationException.Field("note", "Для рішення «умовно» або «не схвалено» вкажіть обґрунтування");
        var metrics = await QualityDictAsync(p, new DateTime(req.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(req.Year + 1, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var e = await _db.PerformerEvaluations.FirstOrDefaultAsync(x => x.PerformerId == p.Id && x.Year == req.Year);
        if (e == null) { e = new LabPerformerEvaluation { PerformerId = p.Id, Year = req.Year }; _db.PerformerEvaluations.Add(e); }
        e.TatScore = req.TatScore; e.QualityScore = req.QualityScore; e.ServiceScore = req.ServiceScore; e.PriceScore = req.PriceScore; e.TotalScore = total; e.Decision = decision;
        e.MetricsJson = JsonSerializer.Serialize(metrics); e.EvaluatedById = _current.EmployeeId; e.EvaluatedAt = DateTime.UtcNow; e.NextReviewAt = req.NextReviewAt ?? new DateTime(req.Year + 1, 12, 31, 0, 0, 0, DateTimeKind.Utc); e.Note = req.Note; e.RecordState = RecordStates.Active;
        _audit.Log("PERFORMER_EVALUATION", "lab_performer_evaluation", e.Id, null, new { performer = p.Code, req.Year, total, decision });
        await _db.SaveChangesAsync();
        return new { e.Id, e.PerformerId, performerName = p.Name, e.Year, e.TatScore, e.QualityScore, e.ServiceScore, e.PriceScore, e.TotalScore, e.Decision, e.NextReviewAt, e.Note, metrics };
    }
}
