using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class PreauthCreateRequest
{
    public string PayerId { get; set; } = "";
    public string PatientId { get; set; } = "";
    public string? PatientInsuranceId { get; set; }
    public string? OrderId { get; set; }
    public List<string> TestIds { get; set; } = new();
    public string? Note { get; set; }
}

public sealed class PreauthApproveRequest
{
    public string? AuthorizationNumber { get; set; }
    public DateTime? ValidTo { get; set; }
    public List<string>? ApprovedTestIds { get; set; }
    public string? Note { get; set; }
}

public sealed class PreauthApplyRequest
{
    public string OrderId { get; set; } = "";
    public bool AllowPartial { get; set; }
}

public sealed class FinancePreauthService
{
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly INumeratorService _numerators;
    private readonly BillingService _billing;

    public FinancePreauthService(LisDbContext db, IAuditService audit, ICurrentEmployee current, INumeratorService numerators, BillingService billing)
    { _db = db; _audit = audit; _current = current; _numerators = numerators; _billing = billing; }

    private static bool Expired(LabPreauth p) => p.Status == PreauthStatuses.Approved && p.ValidTo != null && p.ValidTo.Value.Date < DateTime.UtcNow.Date;

    private static object Map(LabPreauth p, IEnumerable<LabPreauthItem> items, string? payerName, string? patientName) => new
    {
        p.Id, p.Number, p.PayerId, payerName = payerName ?? p.Payer?.Name, p.PatientId, patientName, p.PatientInsuranceId, p.OrderId,
        status = p.Status, isExpired = Expired(p), p.AuthorizationNumber, p.RequestedAmount, p.ApprovedAmount, p.RequestedAt, p.DecidedAt, p.ValidTo, p.RejectReason, p.Note,
        items = items.OrderBy(i => i.Code).Select(i => new { i.Id, i.TestId, i.Code, i.Name, i.Amount, i.IsApproved })
    };

    private async Task<object> MapAsync(LabPreauth p, List<LabPreauthItem> items) => Map(p, items, null, await PatientNameAsync(p.PatientId));

    public async Task<List<object>> ListAsync(string? status, string? payerId, string? orderId, string? patientId)
    {
        var q = _db.Preauths.AsNoTracking().Include(p => p.Payer).Where(p => p.RecordState != RecordStates.Deleted);
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(p => p.Status == status);
        if (!string.IsNullOrWhiteSpace(payerId)) q = q.Where(p => p.PayerId == payerId);
        if (!string.IsNullOrWhiteSpace(orderId)) q = q.Where(p => p.OrderId == orderId);
        if (!string.IsNullOrWhiteSpace(patientId)) q = q.Where(p => p.PatientId == patientId);
        var list = await q.OrderByDescending(p => p.RequestedAt).Take(500).ToListAsync();
        var ids = list.Select(p => p.Id).ToList();
        var items = (await _db.PreauthItems.AsNoTracking().Where(i => ids.Contains(i.PreauthId)).ToListAsync()).ToLookup(i => i.PreauthId);
        var patientIds = list.Select(p => p.PatientId).Distinct().ToList();
        var names = await _db.Patients.AsNoTracking().Where(c => patientIds.Contains(c.Id)).Select(c => new { c.Id, c.Caption }).ToDictionaryAsync(c => c.Id, c => c.Caption);
        return list.Select(p => Map(p, items[p.Id], null, names.GetValueOrDefault(p.PatientId))).ToList();
    }

    public async Task<object> GetAsync(string id)
    {
        var p = await LoadAsync(id);
        return await MapAsync(p, await ItemsAsync(p.Id));
    }

    private async Task<string?> PatientNameAsync(string? patientId) => patientId == null ? null : await _db.Patients.AsNoTracking().Where(c => c.Id == patientId).Select(c => c.Caption).FirstOrDefaultAsync();

    private async Task<LabPreauth> LoadAsync(string id) =>
        await _db.Preauths.Include(p => p.Payer).FirstOrDefaultAsync(p => (p.Id == id || p.Number == id) && p.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Погодження страхової", id);

    private Task<List<LabPreauthItem>> ItemsAsync(string preauthId) => _db.PreauthItems.Where(i => i.PreauthId == preauthId).ToListAsync();

    public async Task<object> CreateAsync(PreauthCreateRequest req)
    {
        var payer = await _db.Payers.Include(p => p.PriceList).ThenInclude(l => l!.Items).FirstOrDefaultAsync(p => (p.Id == req.PayerId || p.Code == req.PayerId) && p.RecordState != RecordStates.Deleted)
                    ?? throw ValidationException.Field("payerId", "Платника не знайдено");
        if (payer.Kind == PayerKinds.Patient) throw ValidationException.Field("payerId", "Погодження потрібне для страхової програми, підприємства чи клініки, а не для каси");
        if (!payer.IsActive) throw new ConflictException($"Платник «{payer.Name}» неактивний");
        if (!await _db.Patients.AnyAsync(c => c.Id == req.PatientId)) throw ValidationException.Field("patientId", "Пацієнта не знайдено");
        if (req.TestIds == null || req.TestIds.Count == 0) throw ValidationException.Field("testIds", "Вкажіть послуги, на які потрібне погодження");
        if (!string.IsNullOrWhiteSpace(req.PatientInsuranceId) && !await _db.PatientInsurances.AnyAsync(i => i.Id == req.PatientInsuranceId && i.PatientCardId == req.PatientId))
            throw ValidationException.Field("patientInsuranceId", "Поліс пацієнта не знайдено");
        if (!string.IsNullOrWhiteSpace(req.OrderId) && !await _db.Orders.AnyAsync(o => o.Id == req.OrderId && o.PatientId == req.PatientId))
            throw ValidationException.Field("orderId", "Замовлення цього пацієнта не знайдено");

        var ids = req.TestIds.Distinct().ToList();
        var tests = await _db.Tests.AsNoTracking().Where(t => ids.Contains(t.Id) || ids.Contains(t.Code)).ToListAsync();
        var missing = ids.Where(i => tests.All(t => t.Id != i && t.Code != i)).ToList();
        if (missing.Count > 0) throw ValidationException.Field("testIds", $"Показник не знайдено: {string.Join(", ", missing)}");
        var payerPrices = payer.PriceList?.Items.Where(i => i.TestId != null && i.RecordState != RecordStates.Deleted).ToDictionary(i => i.TestId!, i => i.Price) ?? new Dictionary<string, decimal>();

        var now = DateTime.UtcNow;
        var p = new LabPreauth
        {
            Number = $"PA-{now:yyMM}-{await _numerators.NextCounterAsync("lab_pa:" + now.ToString("yyMM")):00000}",
            PayerId = payer.Id, PatientId = req.PatientId, PatientInsuranceId = string.IsNullOrWhiteSpace(req.PatientInsuranceId) ? null : req.PatientInsuranceId,
            OrderId = string.IsNullOrWhiteSpace(req.OrderId) ? null : req.OrderId, RequestedAt = now, RequestedById = _current.EmployeeId, Note = req.Note
        };
        var items = tests.Select(t => new LabPreauthItem { PreauthId = p.Id, TestId = t.Id, Code = t.Code, Name = t.Name, Amount = payerPrices.TryGetValue(t.Id, out var pp) ? pp : t.Price }).ToList();
        p.RequestedAmount = items.Sum(i => i.Amount);
        _db.Preauths.Add(p);
        _db.PreauthItems.AddRange(items);
        _audit.Log("PREAUTH_REQUEST", "lab_preauth", p.Id, null, new { p.Number, payer = payer.Code, items = items.Count, p.RequestedAmount });
        await _db.SaveChangesAsync();
        return Map(p, items, payer.Name, await PatientNameAsync(p.PatientId));
    }

    public async Task<object> ApproveAsync(string id, PreauthApproveRequest req)
    {
        var p = await LoadAsync(id);
        var items = await ItemsAsync(p.Id);
        if (p.Status != PreauthStatuses.Requested) throw new ConflictException($"Рішення вже внесено або запит скасовано (стан: {p.Status})");
        if (string.IsNullOrWhiteSpace(req.AuthorizationNumber)) throw ValidationException.Field("authorizationNumber", "Вкажіть номер гарантійного листа страхової");
        if (req.ValidTo != null && req.ValidTo.Value.Date < DateTime.UtcNow.Date) throw ValidationException.Field("validTo", "Строк дії погодження вже минув");
        var approved = req.ApprovedTestIds is { Count: > 0 } ? req.ApprovedTestIds.ToHashSet() : items.Select(i => i.TestId).ToHashSet();
        var unknown = approved.Where(a => items.All(i => i.TestId != a && i.Code != a)).ToList();
        if (unknown.Count > 0) throw ValidationException.Field("approvedTestIds", $"Показника немає в запиті: {string.Join(", ", unknown)}");
        foreach (var i in items) i.IsApproved = approved.Contains(i.TestId) || approved.Contains(i.Code);
        if (!items.Any(i => i.IsApproved)) throw ValidationException.Field("approvedTestIds", "Не погоджено жодної послуги — оформіть відмову");
        p.Status = PreauthStatuses.Approved;
        p.AuthorizationNumber = req.AuthorizationNumber.Trim();
        p.ValidTo = req.ValidTo;
        p.ApprovedAmount = items.Where(i => i.IsApproved).Sum(i => i.Amount);
        p.DecidedAt = DateTime.UtcNow; p.DecidedById = _current.EmployeeId;
        if (!string.IsNullOrWhiteSpace(req.Note)) p.Note = req.Note;
        _audit.Log("PREAUTH_APPROVE", "lab_preauth", p.Id, null, new { p.Number, p.AuthorizationNumber, p.ApprovedAmount, approvedItems = items.Count(i => i.IsApproved) });
        await _db.SaveChangesAsync();
        return await MapAsync(p, items);
    }

    public async Task<object> RejectAsync(string id, string? reason)
    {
        var p = await LoadAsync(id);
        var items = await ItemsAsync(p.Id);
        if (p.Status != PreauthStatuses.Requested) throw new ConflictException($"Рішення вже внесено або запит скасовано (стан: {p.Status})");
        if (string.IsNullOrWhiteSpace(reason)) throw ValidationException.Field("reason", "Вкажіть причину відмови страхової");
        p.Status = PreauthStatuses.Rejected; p.RejectReason = reason.Trim();
        foreach (var i in items) i.IsApproved = false;
        p.DecidedAt = DateTime.UtcNow; p.DecidedById = _current.EmployeeId;
        _audit.Log("PREAUTH_REJECT", "lab_preauth", p.Id, null, new { p.Number }, reason);
        await _db.SaveChangesAsync();
        return await MapAsync(p, items);
    }

    public async Task<object> CancelAsync(string id, string? reason)
    {
        var p = await LoadAsync(id);
        if (p.Status is PreauthStatuses.Rejected or PreauthStatuses.Cancelled) throw new ConflictException("Запит уже закрито");
        if (p.OrderId != null && p.Status == PreauthStatuses.Approved && await _db.Orders.AnyAsync(o => o.Id == p.OrderId && o.AuthorizationNumber == p.AuthorizationNumber))
            throw new ConflictException("Погодження застосовано до замовлення — спершу змініть платника замовлення");
        if (string.IsNullOrWhiteSpace(reason)) throw ValidationException.Field("reason", "Вкажіть причину скасування");
        p.Status = PreauthStatuses.Cancelled; p.RejectReason = reason.Trim();
        _audit.Log("PREAUTH_CANCEL", "lab_preauth", p.Id, null, new { p.Number }, reason);
        await _db.SaveChangesAsync();
        return await MapAsync(p, await ItemsAsync(p.Id));
    }

    public async Task<object> ApplyAsync(string id, PreauthApplyRequest req)
    {
        var p = await LoadAsync(id);
        var items = await ItemsAsync(p.Id);
        if (p.Status != PreauthStatuses.Approved) throw new ConflictException("Застосувати можна лише погоджений запит");
        if (Expired(p)) throw new ConflictException($"Строк дії погодження закінчився {p.ValidTo:dd.MM.yyyy}");
        var order = await _db.Orders.Include(o => o.Tests).FirstOrDefaultAsync(o => o.Id == req.OrderId && o.RecordState != RecordStates.Deleted) ?? throw ValidationException.Field("orderId", "Замовлення не знайдено");
        if (order.PatientId != p.PatientId) throw new ConflictException("Погодження оформлено на іншого пацієнта");
        var approvedIds = items.Where(i => i.IsApproved).Select(i => i.TestId).ToHashSet();
        var uncovered = order.Tests.Where(t => t.Status != OrderTestStatuses.Rejected && !approvedIds.Contains(t.TestId)).Select(t => t.TestCode).Distinct().ToList();
        if (uncovered.Count > 0 && !req.AllowPartial)
            throw new LisException(409, "Конфлікт стану", $"Послуги замовлення не входять до погоджених: {string.Join(", ", uncovered)}. Підтвердіть часткове застосування — їх оплатить пацієнт.") { Code = "PREAUTH_NOT_COVERED" };
        await _billing.SetPayerAsync(order.Id, new SetPayerRequest { PayerId = p.PayerId, PatientInsuranceId = p.PatientInsuranceId, AuthorizationNumber = p.AuthorizationNumber });
        p.OrderId = order.Id;
        _audit.Log("PREAUTH_APPLY", "lab_preauth", p.Id, null, new { p.Number, order = order.OrderNumber, uncovered });
        await _db.SaveChangesAsync();
        return new { preauth = await MapAsync(p, items), uncovered };
    }
}
