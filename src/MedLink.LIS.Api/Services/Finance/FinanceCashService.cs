using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed record FiscalRequest(string RegisterCode, string FiscalMode, string? FiscalNumber, string Kind, decimal Amount, string Method, string ReceiptNumber, string OrderNumber);

public sealed record FiscalResult(string Status, string? FiscalNumber = null, string? Error = null);

public interface IFiscalAdapter
{
    string Code { get; }
    string Caption { get; }
    FiscalResult Register(FiscalRequest request);
}

public sealed class ManualFiscalAdapter : IFiscalAdapter
{
    public string Code => "MANUAL";
    public string Caption => "Вручну (чек на пристрої, номер вносить касир)";
    public FiscalResult Register(FiscalRequest request) => new(FiscalReceiptStatuses.Pending);
}

public interface IFiscalAdapterRegistry
{
    IFiscalAdapter Get(string code);
    IEnumerable<IFiscalAdapter> All { get; }
}

public sealed class FiscalAdapterRegistry : IFiscalAdapterRegistry
{
    private readonly Dictionary<string, IFiscalAdapter> _map;
    public FiscalAdapterRegistry(IEnumerable<IFiscalAdapter> adapters) => _map = adapters.ToDictionary(a => a.Code, StringComparer.OrdinalIgnoreCase);
    public IEnumerable<IFiscalAdapter> All => _map.Values;
    public IFiscalAdapter Get(string code) => _map.TryGetValue(code ?? "", out var a) ? a : throw ValidationException.Field("adapterCode", $"Адаптер фіскалізації «{code}» не підключено. Доступні: {string.Join(", ", _map.Keys)}");
}

public sealed class CashRegisterRequest
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string FiscalMode { get; set; } = FiscalModes.None;
    public string? FiscalNumber { get; set; }
    public string AdapterCode { get; set; } = "MANUAL";
    public string? DepartmentId { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class OpenShiftRequest { public decimal OpeningCash { get; set; } public string? Note { get; set; } }
public sealed class CloseShiftRequest { public decimal ActualCash { get; set; } public bool Force { get; set; } public string? Note { get; set; } }
public sealed class FiscalConfirmRequest { public string FiscalNumber { get; set; } = ""; }
public sealed class FiscalFailRequest { public string Reason { get; set; } = ""; }
public sealed class ExportCreateRequest { public DateTime From { get; set; } public DateTime To { get; set; } public string? Note { get; set; } }
public sealed class ExportSentRequest { public string? ExternalRef { get; set; } }

public sealed class FinanceCashService
{
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly INumeratorService _numerators;
    private readonly BillingService _billing;
    private readonly IFiscalAdapterRegistry _adapters;
    private readonly IClinicSettings _settings;

    public FinanceCashService(LisDbContext db, IAuditService audit, ICurrentEmployee current, INumeratorService numerators, BillingService billing, IFiscalAdapterRegistry adapters, IClinicSettings settings)
    { _settings = settings; _db = db; _audit = audit; _current = current; _numerators = numerators; _billing = billing; _adapters = adapters; }

    public object Adapters() => _adapters.All.Select(a => new { code = a.Code, caption = a.Caption });

    public async Task<List<object>> RegistersAsync(bool includeInactive)
    {
        var regs = await _db.CashRegisters.AsNoTracking().Where(r => r.RecordState != RecordStates.Deleted && (includeInactive || r.IsActive)).OrderBy(r => r.Code).ToListAsync();
        var open = await _db.CashShifts.AsNoTracking().Where(s => s.Status == CashShiftStatuses.Open).ToListAsync();
        return regs.Select(r => (object)new
        {
            r.Id, r.Code, r.Name, r.FiscalMode, r.FiscalNumber, r.AdapterCode, r.DepartmentId, r.IsActive,
            openShift = open.Where(s => s.RegisterId == r.Id).Select(s => new { s.Id, s.Number, s.OpenedAt, s.OpeningCash }).FirstOrDefault()
        }).ToList();
    }

    public async Task<object> SaveRegisterAsync(string? id, CashRegisterRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Code)) throw ValidationException.Field("code", "Вкажіть код каси");
        if (string.IsNullOrWhiteSpace(req.Name)) throw ValidationException.Field("name", "Вкажіть назву каси");
        var mode = (req.FiscalMode ?? FiscalModes.None).ToUpperInvariant();
        if (!FiscalModes.All.Contains(mode)) throw ValidationException.Field("fiscalMode", "NONE (без фіскалізації), RRO або PRRO");
        _adapters.Get(req.AdapterCode);
        if (mode != FiscalModes.None && string.IsNullOrWhiteSpace(req.FiscalNumber)) throw ValidationException.Field("fiscalNumber", "Для РРО/ПРРО вкажіть фіскальний номер пристрою");
        var departmentId = string.IsNullOrWhiteSpace(req.DepartmentId) ? null : req.DepartmentId;
        if (departmentId != null && !await _db.Divisions.AnyAsync(d => d.Id == departmentId)) throw ValidationException.Field("departmentId", "Підрозділ не знайдено");
        var code = req.Code.Trim().ToUpperInvariant();
        if (await _db.CashRegisters.AnyAsync(r => r.Code == code && r.Id != id)) throw new ConflictException($"Каса з кодом «{code}» уже існує");
        LabCashRegister r;
        if (id == null) { r = new LabCashRegister(); _db.CashRegisters.Add(r); }
        else
        {
            r = await _db.CashRegisters.FirstOrDefaultAsync(x => x.Id == id && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Каса", id);
            if (!req.IsActive && await _db.CashShifts.AnyAsync(s => s.RegisterId == r.Id && s.Status == CashShiftStatuses.Open)) throw new ConflictException("Спершу закрийте відкриту зміну каси");
        }
        r.Code = code; r.Name = req.Name.Trim(); r.FiscalMode = mode; r.FiscalNumber = string.IsNullOrWhiteSpace(req.FiscalNumber) ? null : req.FiscalNumber.Trim();
        r.AdapterCode = req.AdapterCode.ToUpperInvariant(); r.DepartmentId = departmentId; r.IsActive = req.IsActive;
        _audit.Log(id == null ? "CASH_REGISTER_CREATE" : "CASH_REGISTER_UPDATE", "lab_cash_register", r.Id, null, new { r.Code, r.FiscalMode, r.AdapterCode });
        await _db.SaveChangesAsync();
        return new { r.Id, r.Code, r.Name, r.FiscalMode, r.FiscalNumber, r.AdapterCode, r.DepartmentId, r.IsActive };
    }

    private async Task<LabCashRegister> RegisterAsync(string idOrCode) =>
        await _db.CashRegisters.FirstOrDefaultAsync(r => (r.Id == idOrCode || r.Code == idOrCode) && r.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Каса", idOrCode);

    public async Task<object> OpenShiftAsync(string registerId, OpenShiftRequest req)
    {
        var reg = await RegisterAsync(registerId);
        if (!reg.IsActive) throw new ConflictException("Касу вимкнено");
        if (req.OpeningCash < 0) throw ValidationException.Field("openingCash", "Готівка на початок зміни не може бути від'ємною");
        if (await _db.CashShifts.AnyAsync(s => s.RegisterId == reg.Id && s.Status == CashShiftStatuses.Open)) throw new ConflictException("На цій касі вже є відкрита зміна");
        var s = new LabCashShift
        {
            RegisterId = reg.Id, Number = $"SH-{reg.Code}-{await _numerators.NextCounterAsync("lab_shift:" + reg.Code):0000}",
            OpenedAt = DateTime.UtcNow, OpenedById = _current.EmployeeId, OpeningCash = req.OpeningCash, Note = req.Note
        };
        _db.CashShifts.Add(s);
        _audit.Log("SHIFT_OPEN", "lab_cash_shift", s.Id, null, new { s.Number, reg = reg.Code, s.OpeningCash });
        await _db.SaveChangesAsync();
        return await ShiftDtoAsync(s, reg);
    }

    public async Task<List<object>> ShiftsAsync(string? registerId, string? status)
    {
        var q = _db.CashShifts.AsNoTracking().Include(s => s.Register).Where(s => s.RecordState != RecordStates.Deleted);
        if (!string.IsNullOrWhiteSpace(registerId)) q = q.Where(s => s.RegisterId == registerId || s.Register!.Code == registerId);
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(s => s.Status == status);
        var list = await q.OrderByDescending(s => s.OpenedAt).Take(200).ToListAsync();
        var res = new List<object>();
        foreach (var s in list) res.Add(await ShiftDtoAsync(s, s.Register!));
        return res;
    }

    public async Task<object> ShiftAsync(string id)
    {
        var s = await _db.CashShifts.Include(x => x.Register).FirstOrDefaultAsync(x => x.Id == id || x.Number == id) ?? throw NotFoundException.For("Зміна каси", id);
        return await ShiftDtoAsync(s, s.Register!);
    }

    private async Task<object> ShiftDtoAsync(LabCashShift s, LabCashRegister reg)
    {
        var t = await TotalsAsync(s);
        return new
        {
            s.Id, s.Number, s.Status, s.RegisterId, registerCode = reg.Code, registerName = reg.Name, reg.FiscalMode, s.OpenedAt, s.ClosedAt, s.OpeningCash, s.ClosingCashActual, s.ZReportNumber, s.Note,
            t.SalesCash, t.SalesCard, t.SalesTransfer, t.Refunds, t.Receipts, t.Unfiscalized, t.NetTotal, expectedCash = s.OpeningCash + t.SalesCash - t.Refunds
        };
    }

    private sealed record Totals(decimal SalesCash, decimal SalesCard, decimal SalesTransfer, decimal Refunds, int Receipts, int Unfiscalized, decimal NetTotal);

    private async Task<Totals> TotalsAsync(LabCashShift shift)
    {
        var pays = await _db.Payments.AsNoTracking().Where(p => p.ShiftId == shift.Id).Select(p => new { p.Amount, p.Method }).ToListAsync();
        decimal Sales(string m) => pays.Where(p => p.Method == m && p.Amount > 0).Sum(p => p.Amount);
        var unf = await _db.FiscalReceipts.CountAsync(r => r.ShiftId == shift.Id && (r.Status == FiscalReceiptStatuses.Pending || r.Status == FiscalReceiptStatuses.Failed));
        var refund = -pays.Where(p => p.Amount < 0).Sum(p => p.Amount);
        return new Totals(Sales("CASH"), Sales("CARD"), Sales("TRANSFER"), refund, pays.Count, unf, pays.Sum(p => p.Amount));
    }

    public async Task<object> CloseShiftAsync(string id, CloseShiftRequest req)
    {
        var s = await _db.CashShifts.Include(x => x.Register).FirstOrDefaultAsync(x => x.Id == id || x.Number == id) ?? throw NotFoundException.For("Зміна каси", id);
        if (s.Status != CashShiftStatuses.Open) throw new ConflictException("Зміну вже закрито");
        if (req.ActualCash < 0) throw ValidationException.Field("actualCash", "Готівка за підрахунком не може бути від'ємною");
        var reg = s.Register!;
        var t = await TotalsAsync(s);
        if (reg.FiscalMode != FiscalModes.None && t.Unfiscalized > 0 && !req.Force)
            throw new LisException(409, "Конфлікт стану", $"У зміні {t.Unfiscalized} чек(ів) без фіскального номера. Внесіть номери або підтвердіть закриття з розбіжністю.") { Code = "UNFISCALIZED_RECEIPTS" };
        var now = DateTime.UtcNow;
        var z = (await _db.CashShifts.Where(x => x.RegisterId == reg.Id && x.ZReportNumber != null).MaxAsync(x => (int?)x.ZReportNumber) ?? 0) + 1;
        var expected = s.OpeningCash + t.SalesCash - t.Refunds;
        s.Status = CashShiftStatuses.Closed; s.ClosedAt = now; s.ClosedById = _current.EmployeeId; s.ClosingCashActual = req.ActualCash; s.ZReportNumber = z;
        if (!string.IsNullOrWhiteSpace(req.Note)) s.Note = req.Note;
        var report = new
        {
            registerCode = reg.Code, registerName = reg.Name, reg.FiscalMode, reg.FiscalNumber, shiftNumber = s.Number, zNumber = z, s.OpenedAt, closedAt = now,
            s.OpeningCash, t.SalesCash, t.SalesCard, t.SalesTransfer, salesTotal = t.SalesCash + t.SalesCard + t.SalesTransfer, refundsTotal = t.Refunds,
            netTotal = t.NetTotal, receipts = t.Receipts, unfiscalized = t.Unfiscalized, expectedCash = expected, actualCash = req.ActualCash, difference = req.ActualCash - expected,
            forcedWithUnfiscalized = t.Unfiscalized > 0
        };
        s.ZReportJson = JsonSerializer.Serialize(report);
        _audit.Log("SHIFT_CLOSE", "lab_cash_shift", s.Id, null, new { s.Number, z, expected, req.ActualCash, t.Unfiscalized });
        await _db.SaveChangesAsync();
        return report;
    }

    public async Task<object> ZReportAsync(string shiftId)
    {
        var s = await _db.CashShifts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == shiftId || x.Number == shiftId) ?? throw NotFoundException.For("Зміна каси", shiftId);
        if (s.ZReportJson == null) throw new ConflictException("Z-звіт формується під час закриття зміни — зміна ще відкрита");
        return JsonSerializer.Deserialize<JsonElement>(s.ZReportJson);
    }

    public async Task<object> PayAsync(string orderId, PaymentRequest req)
    {
        if (!await _settings.ModuleEnabledAsync(LabModules.Finance)) throw LabModules.DisabledError(LabModules.Finance);
        var reg = await RegisterAsync(req.RegisterId!);
        if (!reg.IsActive) throw new ConflictException("Касу вимкнено");
        var shift = await _db.CashShifts.FirstOrDefaultAsync(s => s.RegisterId == reg.Id && s.Status == CashShiftStatuses.Open)
                    ?? throw new LisException(409, "Конфлікт стану", $"На касі «{reg.Name}» немає відкритої зміни. Відкрийте зміну, щоб приймати оплату.") { Code = "NO_OPEN_SHIFT" };
        var adapter = _adapters.Get(reg.AdapterCode);
        var order = await _db.Orders.AsNoTracking().Where(o => o.Id == orderId).Select(o => o.OrderNumber).FirstOrDefaultAsync() ?? throw NotFoundException.For("Замовлення", orderId);
        return await _billing.AddPaymentAsync(orderId, req, p =>
        {
            p.ShiftId = shift.Id; p.RegisterId = reg.Id;
            var kind = p.Amount < 0 ? "REFUND" : "SALE";
            var fr = new LabFiscalReceipt { PaymentId = p.Id, RegisterId = reg.Id, ShiftId = shift.Id, Kind = kind, Amount = Math.Abs(p.Amount), Method = p.Method, AdapterCode = adapter.Code };
            var request = new FiscalRequest(reg.Code, reg.FiscalMode, reg.FiscalNumber, kind, fr.Amount, p.Method, p.ReceiptNumber, order);
            fr.RequestJson = JsonSerializer.Serialize(request);
            if (reg.FiscalMode == FiscalModes.None) fr.Status = FiscalReceiptStatuses.NotRequired;
            else
            {
                var res = adapter.Register(request);
                fr.Status = res.Status; fr.FiscalNumber = res.FiscalNumber; fr.ErrorText = res.Error;
                if (res.Status == FiscalReceiptStatuses.Fiscalized) fr.FiscalAt = DateTime.UtcNow;
            }
            _db.FiscalReceipts.Add(fr);
        });
    }

    public async Task<List<object>> ReceiptsAsync(string? status, string? shiftId)
    {
        var q = _db.FiscalReceipts.AsNoTracking().Where(r => r.RecordState != RecordStates.Deleted);
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(r => r.Status == status);
        if (!string.IsNullOrWhiteSpace(shiftId)) q = q.Where(r => r.ShiftId == shiftId);
        var list = await q.OrderByDescending(r => r.CreatedOn).Take(500).ToListAsync();
        var payIds = list.Select(r => r.PaymentId).ToList();
        var pays = await _db.Payments.AsNoTracking().Where(p => payIds.Contains(p.Id)).Select(p => new { p.Id, p.ReceiptNumber, p.OrderId }).ToDictionaryAsync(p => p.Id);
        return list.Select(r => (object)new { r.Id, r.PaymentId, receiptNumber = pays.GetValueOrDefault(r.PaymentId)?.ReceiptNumber, r.RegisterId, r.ShiftId, r.Kind, r.Amount, r.Method, r.Status, r.FiscalNumber, r.FiscalAt, r.AdapterCode, r.ErrorText, r.CreatedOn }).ToList();
    }

    private async Task<LabFiscalReceipt> ReceiptAsync(string id) => await _db.FiscalReceipts.FirstOrDefaultAsync(r => r.Id == id) ?? throw NotFoundException.For("Фіскальний чек", id);

    public async Task<object> ConfirmReceiptAsync(string id, FiscalConfirmRequest req)
    {
        var r = await ReceiptAsync(id);
        if (r.Status == FiscalReceiptStatuses.NotRequired) throw new ConflictException("Фіскалізація для цієї каси не потрібна");
        if (r.Status == FiscalReceiptStatuses.Fiscalized) throw new ConflictException("Чек уже фіскалізовано");
        if (string.IsNullOrWhiteSpace(req.FiscalNumber)) throw ValidationException.Field("fiscalNumber", "Вкажіть фіскальний номер чека");
        r.Status = FiscalReceiptStatuses.Fiscalized; r.FiscalNumber = req.FiscalNumber.Trim(); r.FiscalAt = DateTime.UtcNow; r.ErrorText = null;
        _audit.Log("FISCAL_CONFIRM", "lab_fiscal_receipt", r.Id, null, new { r.FiscalNumber, r.Amount });
        await _db.SaveChangesAsync();
        return new { r.Id, r.Status, r.FiscalNumber, r.FiscalAt };
    }

    public async Task<object> FailReceiptAsync(string id, FiscalFailRequest req)
    {
        var r = await ReceiptAsync(id);
        if (r.Status != FiscalReceiptStatuses.Pending) throw new ConflictException("Позначити помилку можна лише для чека, що очікує фіскалізації");
        if (string.IsNullOrWhiteSpace(req.Reason)) throw ValidationException.Field("reason", "Вкажіть причину");
        r.Status = FiscalReceiptStatuses.Failed; r.ErrorText = req.Reason.Trim();
        _audit.Log("FISCAL_FAIL", "lab_fiscal_receipt", r.Id, null, new { r.Amount }, req.Reason);
        await _db.SaveChangesAsync();
        return new { r.Id, r.Status, r.ErrorText };
    }

    public async Task<object> RetryReceiptAsync(string id)
    {
        var r = await ReceiptAsync(id);
        if (r.Status != FiscalReceiptStatuses.Failed) throw new ConflictException("Повторити можна лише чек із помилкою");
        var reg = await _db.CashRegisters.FirstAsync(x => x.Id == r.RegisterId);
        var request = JsonSerializer.Deserialize<FiscalRequest>(r.RequestJson ?? "{}") ?? throw new ConflictException("Немає даних запиту чека");
        var res = _adapters.Get(reg.AdapterCode).Register(request);
        r.Status = res.Status; r.FiscalNumber = res.FiscalNumber; r.ErrorText = res.Error; r.FiscalAt = res.Status == FiscalReceiptStatuses.Fiscalized ? DateTime.UtcNow : null;
        _audit.Log("FISCAL_RETRY", "lab_fiscal_receipt", r.Id, null, new { r.Status });
        await _db.SaveChangesAsync();
        return new { r.Id, r.Status, r.FiscalNumber, r.ErrorText };
    }

    private static object ExportDto(LabFinanceExport e) => new { e.Id, e.Number, e.PeriodFrom, e.PeriodTo, e.Status, e.ChargesCount, e.PaymentsCount, e.ChargesAmount, e.PaymentsAmount, e.SentAt, e.ConfirmedAt, e.ExternalRef, e.Note, e.CreatedOn };

    public async Task<List<object>> ExportsAsync(string? status) =>
        (await _db.FinanceExports.AsNoTracking().Where(e => e.RecordState != RecordStates.Deleted && (status == null || e.Status == status)).OrderByDescending(e => e.CreatedOn).Take(200).ToListAsync()).Select(ExportDto).ToList();

    public async Task<object> CreateExportAsync(ExportCreateRequest req)
    {
        if (req.To.Date < req.From.Date) throw ValidationException.Field("to", "Кінець періоду раніше за початок");
        var from = DateTime.SpecifyKind(req.From.Date, DateTimeKind.Utc); var to = DateTime.SpecifyKind(req.To.Date.AddDays(1), DateTimeKind.Utc);
        var charges = await _db.OrderCharges.Include(c => c.Order).Include(c => c.Payer)
            .Where(c => c.ExportBatchId == null && c.Order!.Status == OrderStatuses.Released && c.Order.ReleasedAt != null && c.Order.ReleasedAt >= from && c.Order.ReleasedAt < to).ToListAsync();
        var payments = await _db.Payments.Include(p => p.Order).Where(p => p.ExportBatchId == null && p.PaidAt >= from && p.PaidAt < to).ToListAsync();
        if (charges.Count == 0 && payments.Count == 0) throw new ConflictException("За вказаний період немає нарахувань і оплат, ще не переданих у фінмодуль");
        var regCodes = await _db.CashRegisters.AsNoTracking().ToDictionaryAsync(r => r.Id, r => r.Code);
        var shiftNums = await _db.CashShifts.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Number);
        var fiscal = await _db.FiscalReceipts.AsNoTracking().Where(f => f.FiscalNumber != null).ToDictionaryAsync(f => f.PaymentId, f => f.FiscalNumber);
        var now = DateTime.UtcNow;
        var e = new LabFinanceExport
        {
            Number = $"FX-{now:yyMM}-{await _numerators.NextCounterAsync("lab_fx:" + now.ToString("yyMM")):0000}", PeriodFrom = from, PeriodTo = to.AddDays(-1), Note = req.Note,
            ChargesCount = charges.Count, PaymentsCount = payments.Count, ChargesAmount = charges.Sum(c => c.Amount), PaymentsAmount = payments.Sum(p => p.Amount)
        };
        e.PayloadJson = JsonSerializer.Serialize(new
        {
            number = e.Number, periodFrom = e.PeriodFrom, periodTo = e.PeriodTo,
            charges = charges.Select(c => new { c.Id, orderNumber = c.Order!.OrderNumber, patientCardId = c.Order.PatientId, releasedAt = c.Order.ReleasedAt, c.Code, c.Name, payerCode = c.Payer?.Code, c.PayerKind, c.Amount, c.PayerAmount, c.PatientAmount }),
            payments = payments.Select(p => new { p.Id, p.ReceiptNumber, orderNumber = p.Order?.OrderNumber, p.Amount, p.Method, p.PaidAt, registerCode = p.RegisterId != null ? regCodes.GetValueOrDefault(p.RegisterId) : null, shiftNumber = p.ShiftId != null ? shiftNums.GetValueOrDefault(p.ShiftId) : null, fiscalNumber = fiscal.GetValueOrDefault(p.Id) })
        });
        _db.FinanceExports.Add(e);
        foreach (var c in charges) c.ExportBatchId = e.Id;
        foreach (var p in payments) p.ExportBatchId = e.Id;
        _audit.Log("FINANCE_EXPORT", "lab_finance_export", e.Id, null, new { e.Number, e.ChargesCount, e.PaymentsCount });
        await _db.SaveChangesAsync();
        return ExportDto(e);
    }

    public async Task<JsonElement> ExportPayloadAsync(string id)
    {
        var e = await LoadExportAsync(id);
        return JsonSerializer.Deserialize<JsonElement>(e.PayloadJson);
    }

    private async Task<LabFinanceExport> LoadExportAsync(string id) => await _db.FinanceExports.FirstOrDefaultAsync(e => e.Id == id || e.Number == id) ?? throw NotFoundException.For("Пакет передачі", id);

    public async Task<object> ExportMarkSentAsync(string id, ExportSentRequest req)
    {
        var e = await LoadExportAsync(id);
        if (e.Status != FinanceExportStatuses.Ready) throw new ConflictException("Позначити відправленим можна лише пакет у стані READY");
        e.Status = FinanceExportStatuses.Sent; e.SentAt = DateTime.UtcNow; e.ExternalRef = req.ExternalRef;
        _audit.Log("FINANCE_EXPORT_SENT", "lab_finance_export", e.Id, null, new { e.Number, req.ExternalRef });
        await _db.SaveChangesAsync();
        return ExportDto(e);
    }

    public async Task<object> ExportConfirmAsync(string id)
    {
        var e = await LoadExportAsync(id);
        if (e.Status != FinanceExportStatuses.Sent) throw new ConflictException("Підтвердити можна лише відправлений пакет");
        e.Status = FinanceExportStatuses.Confirmed; e.ConfirmedAt = DateTime.UtcNow;
        _audit.Log("FINANCE_EXPORT_CONFIRM", "lab_finance_export", e.Id, null, new { e.Number });
        await _db.SaveChangesAsync();
        return ExportDto(e);
    }

    public async Task<object> ExportCancelAsync(string id)
    {
        var e = await LoadExportAsync(id);
        if (e.Status is FinanceExportStatuses.Confirmed or FinanceExportStatuses.Cancelled) throw new ConflictException("Підтверджений або скасований пакет змінити не можна");
        foreach (var c in await _db.OrderCharges.Where(c => c.ExportBatchId == e.Id).ToListAsync()) c.ExportBatchId = null;
        foreach (var p in await _db.Payments.Where(p => p.ExportBatchId == e.Id).ToListAsync()) p.ExportBatchId = null;
        e.Status = FinanceExportStatuses.Cancelled;
        _audit.Log("FINANCE_EXPORT_CANCEL", "lab_finance_export", e.Id, null, new { e.Number });
        await _db.SaveChangesAsync();
        return ExportDto(e);
    }
}
