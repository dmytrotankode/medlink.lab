// =============================================================================
// FR-BIL-001. Знижки (ручна з причиною й правом, соціальні категорії, акції, промокоди) і ліміти страхових програм
// (річний на пацієнта, на звернення). FR-TL-027. Кредитний ліміт платника: дебіторка + нове замовлення ≤ ліміт;
// режим WARN — попередження, BLOCK — 409 CREDIT_LIMIT_EXCEEDED; дозвіл понад ліміт — право lab.payer_credit_override із причиною (аудит).
// Знижка зменшує лише частку пацієнта; ліміти програми переносять надлишок частки платника на пацієнта по рядках нарахувань,
// тож рахунки платнику й дебіторка (lab_order_charge.payer_amount) завжди узгоджені із замовленням.
// =============================================================================
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class DiscountRequest
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Kind { get; set; } = DiscountKinds.Promo;
    public decimal Percent { get; set; }
    public string? PromoCode { get; set; }
    public DateTime? ValidFrom { get; set; }
    public DateTime? ValidTo { get; set; }
    public int? MaxUses { get; set; }
    public bool RequiresDocument { get; set; }
    public bool IsActive { get; set; } = true;
    public string? Note { get; set; }
}

public sealed class OrderDiscountRequest
{
    /// <summary>Позиція довідника (соціальна категорія / акція): id або код.</summary>
    public string? DiscountId { get; set; }
    /// <summary>Промокод (альтернатива discountId).</summary>
    public string? PromoCode { get; set; }
    /// <summary>Ручна знижка: відсоток (0…100) або сума (грн) — одне з двох; причина обов'язкова.</summary>
    public decimal? Percent { get; set; }
    public decimal? Amount { get; set; }
    public string? Reason { get; set; }
    /// <summary>Номер підтвердного документа соціальної категорії.</summary>
    public string? DocumentNumber { get; set; }
}

public static class CreditLimitModes
{
    public const string Warn = "WARN", Block = "BLOCK";
    public static readonly string[] All = { Warn, Block };
}

public sealed partial class BillingService
{
    /// <summary>Доменна проблема з машинним кодом (ProblemDetails.type = …/problems/{code}).</summary>
    private static LisException Problem(int status, string code, string title, string detail) => new(status, title, detail) { Code = code };

    // ------------------------------------------------------------------ довідник знижок
    public async Task<List<object>> DiscountsAsync(bool includeInactive) =>
        (await _db.Discounts.AsNoTracking().Where(d => d.RecordState != RecordStates.Deleted && (includeInactive || d.IsActive)).OrderBy(d => d.Kind).ThenBy(d => d.Name).ToListAsync())
        .Select(DiscountDto).ToList();

    private static object DiscountDto(LabDiscount d) => new
    {
        d.Id, d.Code, d.Name, d.Kind, kindName = DiscountKinds.Label(d.Kind), d.Percent, d.PromoCode, d.ValidFrom, d.ValidTo, d.MaxUses, d.UsedCount,
        usesLeft = d.MaxUses == null ? (int?)null : Math.Max(0, d.MaxUses.Value - d.UsedCount), d.RequiresDocument, d.IsActive, d.Note, validNow = d.IsValidAt(DateTime.UtcNow)
    };

    public async Task<object> SaveDiscountAsync(string? id, DiscountRequest req)
    {
        _policy.Require(nameof(ApplicationOperations.DiscountManage));
        var kind = (req.Kind ?? "").Trim().ToUpperInvariant();
        if (!DiscountKinds.Dictionary.Contains(kind)) throw ValidationException.Field("kind", "Вид знижки: SOCIAL (соціальна категорія), PROMO (акція) або PROMOCODE (промокод)");
        if (string.IsNullOrWhiteSpace(req.Code) || string.IsNullOrWhiteSpace(req.Name)) throw new ValidationException("Код і назва знижки обов'язкові");
        if (req.Percent <= 0 || req.Percent > 100) throw ValidationException.Field("percent", "Знижка — від 0,01 до 100 %");
        if (req.ValidFrom != null && req.ValidTo != null && req.ValidTo.Value.Date < req.ValidFrom.Value.Date) throw ValidationException.Field("validTo", "Кінець дії раніше за початок");
        if (req.MaxUses is < 1) throw ValidationException.Field("maxUses", "Ліміт використань — щонайменше 1 (порожньо — без обмеження)");
        var promo = string.IsNullOrWhiteSpace(req.PromoCode) ? null : req.PromoCode.Trim().ToUpperInvariant();
        if (kind == DiscountKinds.PromoCode && promo == null) throw ValidationException.Field("promoCode", "Для промокоду вкажіть сам код");
        if (kind != DiscountKinds.PromoCode) promo = null;
        var code = req.Code.Trim().ToUpperInvariant();
        if (await _db.Discounts.AnyAsync(d => d.Code == code && d.Id != id && d.RecordState != RecordStates.Deleted)) throw new ConflictException($"Знижка з кодом {code} вже існує");
        if (promo != null && await _db.Discounts.AnyAsync(d => d.PromoCode == promo && d.Id != id && d.RecordState != RecordStates.Deleted)) throw new ConflictException($"Промокод {promo} вже використовується іншою знижкою");
        LabDiscount d;
        if (id == null) { d = new LabDiscount(); _db.Discounts.Add(d); }
        else d = await _db.Discounts.FirstOrDefaultAsync(x => (x.Id == id || x.Code == id) && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Знижка", id);
        d.Code = code; d.Name = req.Name.Trim(); d.Kind = kind; d.Percent = req.Percent; d.PromoCode = promo; d.ValidFrom = req.ValidFrom; d.ValidTo = req.ValidTo;
        d.MaxUses = req.MaxUses; d.RequiresDocument = kind == DiscountKinds.Social && req.RequiresDocument; d.IsActive = req.IsActive; d.Note = req.Note;
        _audit.Log(id == null ? "CREATE" : "UPDATE", "lab_discount", d.Id, null, new { d.Code, d.Kind, d.Percent, d.PromoCode, d.ValidFrom, d.ValidTo, d.MaxUses });
        await _db.SaveChangesAsync();
        return DiscountDto(d);
    }

    public async Task<object> DeleteDiscountAsync(string id)
    {
        _policy.Require(nameof(ApplicationOperations.DiscountManage));
        var d = await _db.Discounts.FirstOrDefaultAsync(x => (x.Id == id || x.Code == id) && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Знижка", id);
        // застосовані знижки лишаються в замовленнях — позиція лише архівується
        d.IsActive = false;
        _audit.Log("DEACTIVATE", "lab_discount", d.Id, null, new { d.Code });
        await _db.SaveChangesAsync();
        return new { d.Id, deactivated = true };
    }

    // ------------------------------------------------------------------ знижка замовлення
    public async Task<object> ApplyOrderDiscountAsync(string orderId, OrderDiscountRequest req)
    {
        var order = await LoadOrderAsync(orderId);
        if (order.Status is OrderStatuses.Cancelled or OrderStatuses.Rejected) throw new ConflictException("Замовлення скасовано — знижку застосувати не можна");
        if (await _db.Invoices.AnyAsync(i => i.OrderId == order.Id && i.Status != "CANCELLED")) throw new ConflictException("За замовленням виставлено рахунок платнику — спершу анулюйте рахунок");
        var now = DateTime.UtcNow;
        LabOrderDiscount od;
        LabDiscount? dict = null;
        var manual = req.Percent != null || req.Amount != null;
        if (manual)
        {
            _policy.Require(nameof(ApplicationOperations.OrderDiscountManual));
            if (string.IsNullOrWhiteSpace(req.Reason)) throw ValidationException.Field("reason", "Для ручної знижки вкажіть причину");
            if (req.Percent != null && req.Amount != null) throw new ValidationException("Ручна знижка — або відсоток, або сума");
            if (req.Percent is <= 0 or > 100) throw ValidationException.Field("percent", "Знижка — від 0,01 до 100 %");
            if (req.Amount is <= 0) throw ValidationException.Field("amount", "Сума знижки має бути більшою за 0");
            od = new LabOrderDiscount { Kind = DiscountKinds.Manual, Name = "Ручна знижка", Percent = req.Percent, FixedAmount = req.Amount, Reason = req.Reason!.Trim() };
        }
        else
        {
            _policy.Require(nameof(ApplicationOperations.OrderDiscountApply));
            if (!string.IsNullOrWhiteSpace(req.PromoCode))
            {
                var code = req.PromoCode.Trim().ToUpperInvariant();
                dict = await _db.Discounts.FirstOrDefaultAsync(d => d.PromoCode == code && d.Kind == DiscountKinds.PromoCode && d.RecordState != RecordStates.Deleted)
                       ?? throw Problem(422, "PROMO_CODE_UNKNOWN", "Невідомий промокод", $"Промокод {code} не знайдено");
            }
            else if (!string.IsNullOrWhiteSpace(req.DiscountId))
                dict = await _db.Discounts.FirstOrDefaultAsync(d => (d.Id == req.DiscountId || d.Code == req.DiscountId) && d.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Знижка", req.DiscountId);
            else throw new ValidationException("Оберіть знижку зі списку, введіть промокод або задайте ручну знижку з причиною");
            if (!dict.IsValidAt(order.OrderDatetime) && !dict.IsValidAt(now))
                throw Problem(409, "DISCOUNT_NOT_VALID", "Знижка не діє", $"«{dict.Name}» не діє на дату замовлення ({(dict.IsActive ? $"період {dict.ValidFrom:dd.MM.yyyy}–{dict.ValidTo:dd.MM.yyyy}" : "архівна")})");
            if (dict.MaxUses != null && dict.UsedCount >= dict.MaxUses)
                throw Problem(409, "DISCOUNT_EXHAUSTED", "Ліміт використань вичерпано", $"«{dict.Name}»: використано {dict.UsedCount} з {dict.MaxUses}");
            if (dict.RequiresDocument && string.IsNullOrWhiteSpace(req.DocumentNumber)) throw ValidationException.Field("documentNumber", $"«{dict.Name}»: вкажіть номер підтвердного документа");
            od = new LabOrderDiscount { DiscountId = dict.Id, Kind = dict.Kind, Code = dict.PromoCode ?? dict.Code, Name = dict.Name, Percent = dict.Percent, DocumentNumber = req.DocumentNumber?.Trim(), Reason = req.Reason?.Trim() };
        }
        var previous = await _db.OrderDiscounts.Where(x => x.OrderId == order.Id && x.IsActive).ToListAsync();
        foreach (var p in previous) p.IsActive = false;
        od.OrderId = order.Id; od.GrantedById = _current.EmployeeId; od.GrantedAt = now;
        _db.OrderDiscounts.Add(od);
        if (dict != null) dict.UsedCount++;
        await RecalculateAsync(order);
        if (order.PaidAmount > order.PatientAmount)
            throw new ConflictException($"Пацієнт уже сплатив {order.PaidAmount:0.00} грн, а після знижки до сплати {order.PatientAmount:0.00} грн — спершу оформіть повернення");
        _audit.Log("ORDER_DISCOUNT", "lab_order", order.Id, previous.Count == 0 ? null : new { previous = previous.Select(p => new { p.Kind, p.Code, p.Amount }) },
            new { od.Kind, od.Code, od.Percent, od.FixedAmount, od.Amount, od.DocumentNumber }, od.Reason);
        await _db.SaveChangesAsync();
        return await BillingAsync(order.Id);
    }

    public async Task<object> RemoveOrderDiscountAsync(string orderId)
    {
        _policy.Require(nameof(ApplicationOperations.OrderDiscountApply));
        var order = await LoadOrderAsync(orderId);
        var active = await _db.OrderDiscounts.Where(x => x.OrderId == order.Id && x.IsActive).ToListAsync();
        if (active.Count == 0) throw new ConflictException("На замовленні немає знижки");
        foreach (var a in active) a.IsActive = false;
        await RecalculateAsync(order);
        _audit.Log("ORDER_DISCOUNT_REMOVED", "lab_order", order.Id, new { active = active.Select(a => new { a.Kind, a.Code, a.Amount }) }, null);
        await _db.SaveChangesAsync();
        return await BillingAsync(order.Id);
    }

    /// <summary>Ліміти програми (FR-BIL-001): надлишок над лімітом на звернення та над річним залишком на пацієнта переходить на пацієнта по рядках.</summary>
    private async Task ApplyPayerLimitsAsync(LabOrder order, LabPayer payer)
    {
        order.LimitExcessAmount = 0;
        if (payer.Kind == PayerKinds.Patient || (payer.VisitLimitAmount == null && payer.AnnualLimitAmount == null)) return;
        var cap = decimal.MaxValue;
        if (payer.VisitLimitAmount != null) cap = Math.Max(0, payer.VisitLimitAmount.Value);
        if (payer.AnnualLimitAmount != null)
        {
            var from = new DateTime(order.OrderDatetime.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var to = from.AddYears(1);
            var spent = (await _db.Orders.AsNoTracking()
                .Where(o => o.Id != order.Id && o.PatientId == order.PatientId && o.PayerId == payer.Id && o.RecordState != RecordStates.Deleted
                            && o.Status != OrderStatuses.Cancelled && o.Status != OrderStatuses.Rejected && o.OrderDatetime >= from && o.OrderDatetime < to)
                .Select(o => o.PayerAmount).ToListAsync()).Sum();
            cap = Math.Min(cap, Math.Max(0, payer.AnnualLimitAmount.Value - spent));
        }
        var payerTotal = order.Charges.Sum(c => c.PayerAmount);
        if (payerTotal <= cap) return;
        var excess = payerTotal - cap;
        order.LimitExcessAmount = excess;
        foreach (var c in order.Charges.Where(c => c.PayerAmount > 0).OrderByDescending(c => c.PayerAmount).ThenBy(c => c.Code))
        {
            var move = Math.Min(c.PayerAmount, excess);
            c.PayerAmount -= move; c.PatientAmount += move; excess -= move;
            if (excess <= 0) break;
        }
        order.PayerAmount = order.Charges.Sum(c => c.PayerAmount);
        order.PatientAmount = order.Charges.Sum(c => c.PatientAmount);
    }

    /// <summary>Чинна знижка замовлення зменшує частку пацієнта (після лімітів програми).</summary>
    private async Task ApplyDiscountAsync(LabOrder order)
    {
        order.DiscountAmount = 0;
        var d = _db.OrderDiscounts.Local.FirstOrDefault(x => x.OrderId == order.Id && x.IsActive && _db.Entry(x).State != EntityState.Deleted)
                ?? await _db.OrderDiscounts.FirstOrDefaultAsync(x => x.OrderId == order.Id && x.IsActive);
        if (d == null || !d.IsActive) return;
        var basis = order.PatientAmount;
        var amount = d.Percent != null ? Math.Round(basis * d.Percent.Value / 100m, 2, MidpointRounding.AwayFromZero) : Math.Min(d.FixedAmount ?? 0m, basis);
        d.Amount = amount;
        order.DiscountAmount = amount;
        order.PatientAmount = basis - amount;
    }

    // ------------------------------------------------------------------ кредитний ліміт (FR-TL-027)
    /// <summary>Дебіторка платника: відкриті рахунки + нараховане й ще не виставлене (без замовлення exceptOrderId).</summary>
    public async Task<decimal> PayerDebtAsync(string payerId, string? exceptOrderId = null)
    {
        var invoices = await _db.Invoices.AsNoTracking().Where(i => i.PayerId == payerId && i.RecordState != RecordStates.Deleted && i.Status != "CANCELLED").ToListAsync();
        var invoiced = invoices.SelectMany(i => System.Text.Json.JsonSerializer.Deserialize<List<string>>(i.ChargeIdsJson) ?? new()).ToHashSet();
        var open = invoices.Where(i => i.Status != "PAID").Sum(i => i.Amount);
        var unbilled = (await _db.OrderCharges.AsNoTracking()
            .Where(c => c.PayerId == payerId && c.PayerAmount > 0 && c.OrderId != exceptOrderId && c.Order!.Status != OrderStatuses.Cancelled && c.Order.Status != OrderStatuses.Rejected && c.Order.RecordState != RecordStates.Deleted)
            .Select(c => new { c.Id, c.PayerAmount }).ToListAsync()).Where(c => !invoiced.Contains(c.Id)).Sum(c => c.PayerAmount);
        return open + unbilled;
    }

    /// <summary>Картка договору: ліміт, режим, борг, залишок.</summary>
    public async Task<object> PayerCreditAsync(string payerId)
    {
        var p = await _db.Payers.AsNoTracking().FirstOrDefaultAsync(x => (x.Id == payerId || x.Code == payerId) && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Платник", payerId);
        var debt = await PayerDebtAsync(p.Id);
        return new
        {
            payerId = p.Id, p.Code, p.Name, creditLimit = p.CreditLimitAmount, creditLimitMode = p.CreditLimitMode, debt,
            remaining = p.CreditLimitAmount == null ? (decimal?)null : p.CreditLimitAmount.Value - debt,
            annualLimit = p.AnnualLimitAmount, visitLimit = p.VisitLimitAmount
        };
    }

    /// <summary>
    /// Перевірка при створенні замовлення: борг платника + частка платника нового замовлення ≤ ліміт.
    /// Повертає попередження (WARN або дозволене перевищення) або кидає 409 CREDIT_LIMIT_EXCEEDED (BLOCK без дозволу).
    /// </summary>
    public async Task<string?> CheckCreditLimitAsync(LabOrder order, string? overrideReason)
    {
        if (order.PayerId == null || order.PayerAmount <= 0) return null;
        var payer = await _db.Payers.AsNoTracking().FirstOrDefaultAsync(p => p.Id == order.PayerId);
        if (payer?.CreditLimitAmount == null || payer.Kind == PayerKinds.Patient) return null;
        var debt = await PayerDebtAsync(payer.Id, order.Id);
        var limit = payer.CreditLimitAmount.Value;
        if (debt + order.PayerAmount <= limit) return null;
        var detail = $"Кредитний ліміт «{payer.Name}» {limit:0.00} грн: борг {debt:0.00} грн + замовлення {order.PayerAmount:0.00} грн = {debt + order.PayerAmount:0.00} грн (залишок {Math.Max(0, limit - debt):0.00} грн)";
        if (!string.Equals(payer.CreditLimitMode, CreditLimitModes.Block, StringComparison.OrdinalIgnoreCase))
        {
            _audit.Log("CREDIT_LIMIT_WARNING", "lab_order", order.Id, null, new { payer = payer.Code, limit, debt, order.PayerAmount });
            return "Перевищено кредитний ліміт: " + detail;
        }
        if (string.IsNullOrWhiteSpace(overrideReason))
            throw Problem(409, "CREDIT_LIMIT_EXCEEDED", "Перевищено кредитний ліміт платника", detail + ". Замовлення понад ліміт дозволяє співробітник з правом фінансів із зазначенням причини.");
        if (!_policy.Can(nameof(ApplicationOperations.PayerCreditOverride)))
            throw Problem(409, "CREDIT_LIMIT_EXCEEDED", "Перевищено кредитний ліміт платника", detail + ". Дозвіл понад ліміт — лише з правом «Платник: замовлення понад кредитний ліміт».");
        _audit.Log("CREDIT_LIMIT_OVERRIDE", "lab_order", order.Id, null, new { payer = payer.Code, limit, debt, order.PayerAmount }, overrideReason.Trim());
        return "Замовлення понад кредитний ліміт дозволено: " + detail;
    }
}
