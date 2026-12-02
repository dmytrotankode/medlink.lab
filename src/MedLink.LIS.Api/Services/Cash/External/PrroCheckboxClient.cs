// Клієнт ПРРО за протоколом Checkbox (api/v1): вхід касира за PIN і ключем ліцензії каси, відкриття зміни, чек продажу/повернення
// з дочитуванням фіскального номера, закриття зміни із Z-звітом. Конфігурація — Lab:Cash:Fiscal (BaseUrl, LicenseKey або Registers:{код каси},
// CashierPinCode або CashierLogin/CashierPassword). Реєструється як IFiscalRegistrar з кодом CHECKBOX (CheckboxFiscalRegistrar).
using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Services.Integrations;
using Microsoft.Extensions.Options;

namespace MedLink.LIS.Api.Services.Cash.External;

public sealed record PrroSale(string RegisterCode, string Kind, decimal Amount, string Method, string OrderNumber, string ReceiptNumber, string? PaymentId);

public sealed record PrroReceiptResult(string Status, string? FiscalCode, string? ReceiptId, string? CheckUrl, string? Error);

public sealed record PrroZReport(string? ReportId, string? FiscalCode, decimal SellSum, decimal ReturnSum, int Receipts, string? Error);

public sealed class PrroCheckboxClient
{
    private const string Service = "ПРРО";
    private static readonly ConcurrentDictionary<string, string> Tokens = new();
    private readonly IHttpClientFactory _http;
    private readonly CashFiscalOptions _o;
    private readonly LisDbContext _db;

    public PrroCheckboxClient(IHttpClientFactory http, IOptions<CashFiscalOptions> o, LisDbContext db) { _http = http; _o = o.Value; _db = db; }

    public static bool Configured(CashFiscalOptions o) =>
        Uri.TryCreate(o.BaseUrl, UriKind.Absolute, out _) && (!string.IsNullOrWhiteSpace(o.LicenseKey) || o.Registers.Values.Any(v => !string.IsNullOrWhiteSpace(v)))
        && (!string.IsNullOrWhiteSpace(o.CashierPinCode) || (!string.IsNullOrWhiteSpace(o.CashierLogin) && !string.IsNullOrWhiteSpace(o.CashierPassword)));

    public bool IsConfigured => Configured(_o);

    private string License(string? registerCode) => _o.LicenseFor(registerCode) ?? throw new ExternalServiceException($"Для каси {registerCode} не задано ключ ліцензії ПРРО");

    private async Task<string> TokenAsync(string license, CancellationToken ct)
    {
        if (Tokens.TryGetValue(license, out var t)) return t;
        var byPin = !string.IsNullOrWhiteSpace(_o.CashierPinCode);
        var r = byPin
            ? await ExternalHttp.SendAsync(_http, Service, HttpMethod.Post, ExternalHttp.Url(_o.BaseUrl!, "api/v1/cashier/signinPinCode"), Headers(license, null), new { pin_code = _o.CashierPinCode }, _o.TimeoutSeconds, ct)
            : await ExternalHttp.SendAsync(_http, Service, HttpMethod.Post, ExternalHttp.Url(_o.BaseUrl!, "api/v1/cashier/signin"), Headers(license, null), new { login = _o.CashierLogin, password = _o.CashierPassword }, _o.TimeoutSeconds, ct);
        if (r.Status is < 200 or >= 300) throw ExternalHttp.Fail(Service, r);
        var token = ExternalHttp.Str(r.Json?["access_token"]) ?? throw new ExternalServiceException("ПРРО не повернув токен касира");
        Tokens[license] = token;
        return token;
    }

    private static Action<HttpRequestHeaders> Headers(string license, string? token) => h =>
    {
        h.TryAddWithoutValidation("X-License-Key", license);
        h.TryAddWithoutValidation("X-Client-Name", "MedLink LIS");
        h.TryAddWithoutValidation("X-Client-Version", "4.0");
        if (token != null) h.Authorization = new AuthenticationHeaderValue("Bearer", token);
    };

    private async Task<JsonNode?> CallAsync(string registerCode, HttpMethod m, string path, object? body, CancellationToken ct)
    {
        if (!IsConfigured) throw new ExternalServiceException("ПРРО не налаштовано");
        var license = License(registerCode);
        for (var attempt = 0; ; attempt++)
        {
            var r = await ExternalHttp.SendAsync(_http, Service, m, ExternalHttp.Url(_o.BaseUrl!, path), Headers(license, await TokenAsync(license, ct)), body, _o.TimeoutSeconds, ct);
            if (r.Status == 401 && attempt == 0) { Tokens.TryRemove(license, out _); continue; }
            if (r.Status is < 200 or >= 300) throw ExternalHttp.Fail(Service, r);
            return r.Json;
        }
    }

    /// <summary>Відкрити зміну ПРРО (або взяти вже відкриту); повертає ідентифікатор зміни в ПРРО.</summary>
    public async Task<string?> EnsureShiftAsync(string registerCode, CancellationToken ct = default)
    {
        var shift = await CallAsync(registerCode, HttpMethod.Get, "api/v1/cashier/shift", null, ct);
        if (ExternalHttp.Str(shift?["status"]) == "OPENED") return ExternalHttp.Str(shift?["id"]);
        var opened = await CallAsync(registerCode, HttpMethod.Post, "api/v1/shifts", new { }, ct);
        var id = ExternalHttp.Str(opened?["id"]) ?? throw new ExternalServiceException("ПРРО не повернув ідентифікатор зміни");
        for (var i = 0; i < Math.Max(1, _o.PollAttempts) && ExternalHttp.Str(opened?["status"]) != "OPENED"; i++)
        {
            await Task.Delay(_o.PollDelayMs, ct);
            opened = await CallAsync(registerCode, HttpMethod.Get, $"api/v1/shifts/{id}", null, ct);
        }
        if (ExternalHttp.Str(opened?["status"]) != "OPENED") throw new ExternalServiceException("Зміна ПРРО ще відкривається — повторіть за хвилину");
        return id;
    }

    /// <summary>Ідентифікатор чека задає ЛІС (з оплати) — повторна відправка не створює дубля.</summary>
    public static string ReceiptId(PrroSale s) =>
        Guid.TryParse(s.PaymentId, out var g) ? g.ToString() : new Guid(MD5.HashData(Encoding.UTF8.GetBytes("prro:" + (s.PaymentId ?? s.ReceiptNumber)))).ToString();

    public async Task<PrroReceiptResult> FiscalizeAsync(PrroSale s, CancellationToken ct = default)
    {
        var refund = s.Kind == "REFUND";
        var row = new LabIntegrationExchange
        {
            System = ExchangeSystems.Prro, Operation = refund ? ExchangeOperations.FiscalReturn : ExchangeOperations.FiscalSale, EntityType = "lab_payment", EntityId = s.PaymentId, Amount = s.Amount,
            ExternalId = ReceiptId(s), RequestJson = JsonSerializer.Serialize(s)
        };
        _db.IntegrationExchanges.Add(row);
        PrroReceiptResult res;
        try
        {
            await EnsureShiftAsync(s.RegisterCode, ct);
            var kop = (long)Math.Round(s.Amount * 100m, MidpointRounding.AwayFromZero);
            var cashless = s.Method is "CARD" or "TRANSFER";
            var body = new
            {
                id = row.ExternalId,
                goods = new[] { new { good = new { code = s.OrderNumber, name = $"Лабораторні дослідження, замовлення {s.OrderNumber}", price = kop }, quantity = 1000, is_return = refund } },
                payments = new[] { new { type = cashless ? "CASHLESS" : "CASH", value = kop, label = cashless ? "Картка" : "Готівка" } }
            };
            var rc = await CallAsync(s.RegisterCode, HttpMethod.Post, "api/v1/receipts/sell", body, ct);
            for (var i = 0; i < _o.PollAttempts && ExternalHttp.Str(rc?["status"]) is not ("DONE" or "ERROR"); i++)
            {
                await Task.Delay(_o.PollDelayMs, ct);
                rc = await CallAsync(s.RegisterCode, HttpMethod.Get, $"api/v1/receipts/{row.ExternalId}", null, ct);
            }
            res = ExternalHttp.Str(rc?["status"]) switch
            {
                "DONE" => new PrroReceiptResult(FiscalReceiptStatuses.Fiscalized, ExternalHttp.Str(rc?["fiscal_code"]), row.ExternalId, ExternalHttp.Str(rc?["tax_url"]), null),
                "ERROR" => new PrroReceiptResult(FiscalReceiptStatuses.Failed, null, row.ExternalId, null, "ДПС не прийняла чек"),
                _ => new PrroReceiptResult(FiscalReceiptStatuses.Pending, null, row.ExternalId, null, null)
            };
        }
        catch (ExternalServiceException ex) { res = new PrroReceiptResult(FiscalReceiptStatuses.Failed, null, row.ExternalId, null, ex.Message); }
        row.Status = res.Status == FiscalReceiptStatuses.Fiscalized ? ExchangeStatuses.Done : res.Status == FiscalReceiptStatuses.Failed ? ExchangeStatuses.Failed : ExchangeStatuses.Pending;
        row.ExternalRef = res.FiscalCode; row.ResultText = res.Error; row.ResponseJson = JsonSerializer.Serialize(res);
        if (row.Status != ExchangeStatuses.Pending) row.CompletedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(CancellationToken.None);
        return res;
    }

    /// <summary>Закриття фіскальної зміни ПРРО (Z-звіт у ДПС).</summary>
    public async Task<PrroZReport> CloseShiftAsync(string registerCode, CancellationToken ct = default)
    {
        var row = new LabIntegrationExchange { System = ExchangeSystems.Prro, Operation = ExchangeOperations.ZReport, EntityType = "lab_cash_register", EntityId = registerCode };
        _db.IntegrationExchanges.Add(row);
        PrroZReport z;
        try
        {
            var shift = await CallAsync(registerCode, HttpMethod.Get, "api/v1/cashier/shift", null, ct);
            if (ExternalHttp.Str(shift?["status"]) != "OPENED") z = new PrroZReport(null, null, 0, 0, 0, null);
            else
            {
                var closed = await CallAsync(registerCode, HttpMethod.Post, "api/v1/shifts/close", new { }, ct);
                var rep = closed?["z_report"];
                z = new PrroZReport(ExternalHttp.Str(rep?["id"]), ExternalHttp.Str(rep?["fiscal_code"]), ExternalHttp.Dec(rep?["sell_sum"]) / 100m, ExternalHttp.Dec(rep?["return_sum"]) / 100m,
                    (int)(ExternalHttp.Dec(rep?["sell_receipts_count"]) + ExternalHttp.Dec(rep?["return_receipts_count"])), null);
            }
        }
        catch (ExternalServiceException ex) { z = new PrroZReport(null, null, 0, 0, 0, ex.Message); }
        row.Status = z.Error == null ? ExchangeStatuses.Done : ExchangeStatuses.Failed;
        row.ExternalId = z.ReportId; row.ExternalRef = z.FiscalCode; row.Amount = z.SellSum - z.ReturnSum; row.ResultText = z.Error; row.CompletedAt = DateTime.UtcNow;
        row.ResponseJson = JsonSerializer.Serialize(z);
        await _db.SaveChangesAsync(CancellationToken.None);
        return z;
    }
}
