using System.Text.Json;

namespace MedLink.LIS.Api.Services.Cash;

// Точки розширення каси ЛІС для зовнішніх систем: POS-термінал / платіжний провайдер (оплата карткою) і ПРРО (фіскалізація).
// HTTP-клієнти конкретних провайдерів живуть у Services/Cash/External/* і реєструються в DI як IPaymentTerminal / IFiscalRegistrar.
// Без налаштованого провайдера каса працює з ручним підтвердженням: код авторизації з чека термінала і фіскальний номер вносить касир.

/// <summary>Налаштування платіжного термінала / провайдера: секція <c>Lab:Cash:Pos</c>.</summary>
public sealed class CashPosOptions
{
    public const string Section = "Lab:Cash:Pos";
    /// <summary>Код реалізації <see cref="IPaymentTerminal"/>; порожньо — оплата карткою підтверджується вручну.</summary>
    public string? Provider { get; set; }
    public string? BaseUrl { get; set; }
    public string? MerchantId { get; set; }
    /// <summary>Термінал за замовчуванням (якщо для каси не задано окремий у <see cref="Registers"/>).</summary>
    public string? TerminalId { get; set; }
    public string? ApiKey { get; set; }
    /// <summary>Секрет перевірки підпису callback провайдера (HMAC-SHA256).</summary>
    public string? CallbackSecret { get; set; }
    /// <summary>Публічна адреса ЛІС для callback (напр. https://host/lab-v2). Порожньо — без callback, лише опитування стану.</summary>
    public string? CallbackBaseUrl { get; set; }
    public string Currency { get; set; } = "UAH";
    public int TimeoutSeconds { get; set; } = 30;
    /// <summary>Інтервал опитування стану транзакції, с (0 — мінімальна пауза 100 мс).</summary>
    public int StatusPollSeconds { get; set; } = 2;
    /// <summary>Скільки чекати рішення термінала (пацієнт прикладає картку), с.</summary>
    public int MaxWaitSeconds { get; set; } = 120;
    /// <summary>Код каси ЛІС → ідентифікатор термінала провайдера.</summary>
    public Dictionary<string, string> Registers { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Пауза між опитуваннями стану: не менше 100 мс.</summary>
    public TimeSpan PollDelay => TimeSpan.FromMilliseconds(Math.Max(100, Math.Clamp(StatusPollSeconds, 0, 30) * 1000));

    /// <summary>Термінал каси: окремий з <see cref="Registers"/> або типовий <see cref="TerminalId"/>.</summary>
    public string? TerminalFor(string registerCode) =>
        Registers.TryGetValue(registerCode, out var t) && !string.IsNullOrWhiteSpace(t) ? t : string.IsNullOrWhiteSpace(TerminalId) ? null : TerminalId;
}

/// <summary>Налаштування ПРРО: секція <c>Lab:Cash:Fiscal</c>.</summary>
public sealed class CashFiscalOptions
{
    public const string Section = "Lab:Cash:Fiscal";
    /// <summary>Код реалізації <see cref="IFiscalRegistrar"/>, який обирають у картці каси; порожньо — лише ручна фіскалізація (MANUAL).</summary>
    public string? Provider { get; set; }
    public string? BaseUrl { get; set; }
    public string? LicenseKey { get; set; }
    public string? CashierLogin { get; set; }
    public string? CashierPassword { get; set; }
    public string? CashierPinCode { get; set; }
    public int TimeoutSeconds { get; set; } = 30;
    /// <summary>Скільки разів дочитувати стан чека/зміни і пауза між спробами, мс.</summary>
    public int PollAttempts { get; set; } = 5;
    public int PollDelayMs { get; set; } = 700;
    /// <summary>Код каси ЛІС → ідентифікатор каси (ПРРО) у провайдера (для Checkbox — ключ ліцензії каси; інакше <see cref="LicenseKey"/>).</summary>
    public Dictionary<string, string> Registers { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public string? LicenseFor(string? registerCode) =>
        registerCode != null && Registers.TryGetValue(registerCode, out var k) && !string.IsNullOrWhiteSpace(k) ? k : string.IsNullOrWhiteSpace(LicenseKey) ? null : LicenseKey;
}

// ------------------------------------------------------------------ платіжний термінал

public static class PaymentTerminalStatuses
{
    public const string Approved = "APPROVED";
    public const string Declined = "DECLINED";
    public const string Pending = "PENDING";
    public const string Error = "ERROR";
}

/// <summary>Запит оплати: Reference — номер квитанції/замовлення ЛІС (ідемпотентність на боці провайдера).</summary>
public sealed record PaymentTerminalRequest(string RegisterCode, decimal Amount, string Currency, string Reference, string OrderNumber);

/// <summary>Запит повернення на картку: OriginalRrn / OriginalTransactionId — з оплати, яку повертаємо (якщо відомі).</summary>
public sealed record PaymentTerminalRefundRequest(string RegisterCode, decimal Amount, string Currency, string Reference, string OrderNumber, string? OriginalRrn, string? OriginalTransactionId);

public sealed record PaymentTerminalResult(string Status, string? TransactionId = null, string? AuthCode = null, string? Rrn = null, string? CardMask = null, string? TerminalId = null, string? Error = null);

/// <summary>
/// POS-термінал / платіжний провайдер для оплати карткою.
/// Виклики: <c>FinanceCashService.ConfirmCardAsync</c> (оплата CARD і повернення з refundMethod=CARD через касу).
/// </summary>
public interface IPaymentTerminal
{
    string Code { get; }
    string Caption { get; }
    bool IsConfigured { get; }
    /// <summary>Ініціювати оплату. Може одразу повернути APPROVED/DECLINED або PENDING з TransactionId.</summary>
    Task<PaymentTerminalResult> InitiateAsync(PaymentTerminalRequest request, CancellationToken ct = default);
    /// <summary>Стан транзакції (оплати чи повернення) за TransactionId.</summary>
    Task<PaymentTerminalResult> GetStatusAsync(string transactionId, CancellationToken ct = default);
    /// <summary>Повернення коштів на картку.</summary>
    Task<PaymentTerminalResult> RefundAsync(PaymentTerminalRefundRequest request, CancellationToken ct = default);
}

// ------------------------------------------------------------------ ПРРО

/// <summary>Дані чека для фіскалізації. Kind: SALE | REFUND; Method — фактичний спосіб руху коштів (CASH | CARD | TRANSFER).</summary>
public sealed record FiscalRequest(string RegisterCode, string FiscalMode, string? FiscalNumber, string Kind, decimal Amount, string Method, string ReceiptNumber, string OrderNumber, string? PaymentId = null);

/// <summary>Результат фіскалізації. ExternalId — ідентифікатор чека в ПРРО (для дочитування стану без повторної відправки).</summary>
public sealed record FiscalResult(string Status, string? FiscalNumber = null, string? Error = null, string? ExternalId = null);

public static class FiscalShiftStatuses
{
    public const string NotRequired = "NOT_REQUIRED";
    public const string Opened = "OPENED";
    public const string Closed = "CLOSED";
    public const string Failed = "FAILED";
}

/// <summary>Зміна ПРРО. ShiftNumber — номер зміни каси ЛІС; ExternalShiftId — ідентифікатор зміни в ПРРО (після відкриття).</summary>
public sealed record FiscalShiftRequest(string RegisterCode, string? FiscalNumber, string ShiftNumber, decimal OpeningCash, string? ExternalShiftId = null);

/// <summary>Результат відкриття/закриття зміни. ZReportNumber і Report — Z-звіт ПРРО під час закриття.</summary>
public sealed record FiscalShiftResult(string Status, string? ExternalShiftId = null, string? ZReportNumber = null, string? Error = null, JsonElement? Report = null);

/// <summary>
/// Фіскальний реєстратор (ПРРО/РРО). Обирається в картці каси (AdapterCode). Виклики у <c>FinanceCashService</c>:
/// OpenShiftAsync — відкриття зміни; FiscalizeAsync — після оплати/повернення та при повторі; GetReceiptStatusAsync — повтор чека, вже переданого в ПРРО;
/// CloseShiftAsync — закриття зміни (Z-звіт).
/// </summary>
public interface IFiscalRegistrar
{
    string Code { get; }
    string Caption { get; }
    bool IsConfigured { get; }
    Task<FiscalShiftResult> OpenShiftAsync(FiscalShiftRequest request, CancellationToken ct = default);
    /// <summary>Фіскалізувати чек продажу або повернення (request.Kind).</summary>
    Task<FiscalResult> FiscalizeAsync(FiscalRequest request, CancellationToken ct = default);
    Task<FiscalResult> GetReceiptStatusAsync(string externalId, FiscalRequest request, CancellationToken ct = default);
    /// <summary>Закрити зміну ПРРО з Z-звітом.</summary>
    Task<FiscalShiftResult> CloseShiftAsync(FiscalShiftRequest request, CancellationToken ct = default);
}

/// <summary>Ручна фіскалізація: чек пробивається на пристрої, фіскальний номер вносить касир.</summary>
public sealed class ManualFiscalRegistrar : IFiscalRegistrar
{
    public const string ManualCode = "MANUAL";
    public string Code => ManualCode;
    public string Caption => "Вручну (номер чека вносить касир)";
    public bool IsConfigured => true;
    public Task<FiscalShiftResult> OpenShiftAsync(FiscalShiftRequest request, CancellationToken ct = default) => Task.FromResult(new FiscalShiftResult(FiscalShiftStatuses.NotRequired));
    public Task<FiscalResult> FiscalizeAsync(FiscalRequest request, CancellationToken ct = default) => Task.FromResult(new FiscalResult(Data.Entities.FiscalReceiptStatuses.Pending));
    public Task<FiscalResult> GetReceiptStatusAsync(string externalId, FiscalRequest request, CancellationToken ct = default) => Task.FromResult(new FiscalResult(Data.Entities.FiscalReceiptStatuses.Pending, ExternalId: externalId));
    public Task<FiscalShiftResult> CloseShiftAsync(FiscalShiftRequest request, CancellationToken ct = default) => Task.FromResult(new FiscalShiftResult(FiscalShiftStatuses.NotRequired));
}

public interface IFiscalRegistrarRegistry
{
    IFiscalRegistrar Get(string code);
    IEnumerable<IFiscalRegistrar> All { get; }
}

public sealed class FiscalRegistrarRegistry : IFiscalRegistrarRegistry
{
    private readonly Dictionary<string, IFiscalRegistrar> _map;
    public FiscalRegistrarRegistry(IEnumerable<IFiscalRegistrar> registrars)
    {
        _map = new Dictionary<string, IFiscalRegistrar>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in registrars) _map[r.Code] = r;
    }
    public IEnumerable<IFiscalRegistrar> All => _map.Values;
    public IFiscalRegistrar Get(string code) => _map.TryGetValue(code ?? "", out var a) ? a
        : throw Infrastructure.ValidationException.Field("adapterCode", $"Фіскальний реєстратор «{code}» не підключено. Доступні: {string.Join(", ", _map.Keys)}");
}

/// <summary>Вибір платіжного термінала за <c>Lab:Cash:Pos:Provider</c>; null — ручне підтвердження.</summary>
public interface IPaymentTerminalResolver
{
    IPaymentTerminal? Current { get; }
}

public sealed class PaymentTerminalResolver : IPaymentTerminalResolver
{
    public PaymentTerminalResolver(IEnumerable<IPaymentTerminal> terminals, Microsoft.Extensions.Options.IOptions<CashPosOptions> options)
    {
        var provider = options.Value.Provider;
        Current = string.IsNullOrWhiteSpace(provider) ? null
            : terminals.FirstOrDefault(t => string.Equals(t.Code, provider, StringComparison.OrdinalIgnoreCase) && t.IsConfigured);
    }
    public IPaymentTerminal? Current { get; }
}
