using Microsoft.Extensions.Configuration;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Ehealth;

public sealed class EhealthAuthLinkRequest
{
    public string? ReturnUrl { get; set; }
}

public sealed class EhealthAuthCallbackRequest
{
    public string Code { get; set; } = "";
    public string? Role { get; set; }
}

public sealed class SignerInfo
{
    public string? Drfo { get; set; }
    public string? Name { get; set; }
    public string? CertSerial { get; set; }
    public DateTime? ValidTo { get; set; }
}

public sealed class EhealthReferralFindRequest
{
    public string? Requisition { get; set; }
    public string? ServiceRequestId { get; set; }
    public string? PatientIpn { get; set; }
    public string? Status { get; set; }
}

public sealed partial class EhealthSignService
{
    private static readonly JsonSerializerOptions LogJson = new(JsonSerializerDefaults.Web);

    private readonly LisDbContext _db;
    private readonly ICurrentEmployee _current;
    private readonly IAuditService _audit;
    private readonly EhealthOptions _options;
    private readonly IEhealthTokenProvider _tokens;
    private readonly IEhealthGateway _client;
    private readonly EhealthPackageBuilder _builder;
    private readonly EhealthOutboxService _outbox;
    private readonly EhealthOutboxEngine _engine;
    private readonly EhealthMockState _mock;
    private readonly IEhealthSigner _signer;
    private readonly EhealthSignerFactory _signers;
    private readonly EhealthIdentity _identity;
    private readonly LaboratoryEhealthProfileResolver _profiles;
    private readonly Microsoft.Extensions.Configuration.IConfiguration _config;

    public EhealthSignService(LisDbContext db, ICurrentEmployee current, IAuditService audit, EhealthOptions options, IEhealthTokenProvider tokens, IEhealthGateway client,
        EhealthPackageBuilder builder, EhealthOutboxService outbox, EhealthOutboxEngine engine, EhealthMockState mock, IEhealthSigner signer, EhealthSignerFactory signers, EhealthIdentity identity,
        LaboratoryEhealthProfileResolver profiles, Microsoft.Extensions.Configuration.IConfiguration config)
    {
        _config = config;
        _db = db; _current = current; _audit = audit; _options = options; _tokens = tokens; _client = client;
        _builder = builder; _outbox = outbox; _engine = engine; _mock = mock; _signer = signer; _signers = signers; _identity = identity; _profiles = profiles;
    }

    private static LisException Problem(int status, string code, string title, string detail) => new(status, title, detail) { Code = code };

    private static LisException ProxyProblem(EhealthException ex) => ex.Kind switch
    {
        EhealthErrorKind.Auth => Problem(401, "ehealth-auth-required", "Потрібен вхід в ЄСОЗ", ex.Message),
        EhealthErrorKind.Config => Problem(409, "ehealth-not-configured", "Підключення до ЄСОЗ не налаштовано", ex.Message),
        EhealthErrorKind.Disabled when ex.Message == EhealthClient.ViaMedLinkMessage => Problem(409, EhealthClient.ViaMedLinkCode, "Виконується в MedLink", ex.Message),
        EhealthErrorKind.Disabled => Problem(409, "ehealth-operation-disabled", "Операцію вимкнено", ex.Message),
        EhealthErrorKind.Transient => Problem(503, "ehealth-proxy-unavailable", "Сервіс ЄСОЗ тимчасово недоступний", ex.Message),
        EhealthErrorKind.Validation when ex.StatusCode == 401 => Problem(401, "ehealth-auth-required", "Потрібен вхід в ЄСОЗ", ex.Message),
        _ => Problem(ex.StatusCode is >= 400 and < 600 ? ex.StatusCode : 502, "ehealth-error", "Помилка ЄСОЗ", ex.Message)
    };

    private bool ProxyConfigured => !_options.IsProxy || !string.IsNullOrWhiteSpace(_options.Proxy.BaseUrl);

    private async Task<(string State, string? Detail)> SessionStateAsync()
    {
        if (_options.IsLive)
            return (!string.IsNullOrEmpty(await _tokens.GetAccessTokenAsync()) ? "active" : "notConfigured", "Застарілий режим Live: використовується статичний токен");
        if (!ProxyConfigured) return ("notConfigured", "Не задано адресу проксі MedLink (Ehealth:Proxy:BaseUrl)");
        try { return (await _client.HasAccessTokenAsync() ? "active" : "none", null); }
        catch (EhealthException ex) { return (ex.Kind == EhealthErrorKind.Config ? "notConfigured" : "unavailable", ex.Message); }
    }

    public async Task<SignerInfo> TestCertificateAsync()
    {
        var e = await _db.Employees.AsNoTracking().Include(x => x.Person).FirstOrDefaultAsync(x => x.Id == _current.EmployeeId);
        var drfo = e?.Person?.Ipn;
        if (string.IsNullOrWhiteSpace(drfo))
            drfo = "3" + (BitConverter.ToUInt32(SHA256.HashData(Encoding.UTF8.GetBytes(_current.EmployeeId)), 0) % 1_000_000_000).ToString("D9");
        return new SignerInfo { Drfo = drfo, Name = e?.Caption ?? _current.FullName, CertSerial = "DEMO-" + drfo[^4..] + "-KEP", ValidTo = DateTime.UtcNow.Date.AddYears(1) };
    }

    /// <summary>Демо-стенд (ХОКЛ або пульт показу): ЄСОЗ і МІС ведуть емулятори, справжніх ключів КЕП на стенді немає.</summary>
    private bool DemoStand => _config.GetValue<bool>("Lab:Hokl:Enabled") || _config.GetValue<bool>("Lab:StandConsole:Enabled");

    /// <summary>
    /// Демонстраційний сертифікат КЕП (підписувач = поточний співробітник): у режимах імітації і на демо-стенді, де ЄСОЗ веде емулятор
    /// у режимі черги чи проксі. На робочому сервері (не імітація, не стенд) його немає — підпис лише особистим ключем у браузері.
    /// </summary>
    public bool DemoCertificateAvailable => _options.Simulated || DemoStand;

    public async Task<object> StatusAsync()
    {
        var (state, detail) = await SessionStateAsync();
        var sim = _options.Simulated;
        var active = state == "active";
        return new
        {
            mode = _options.ModeName, simulated = sim,
            // Демо-стенд (ХОКЛ або консоль стенду): сесію ЄСОЗ веде емулятор, чип входу в шапці не потрібен.
            demoStand = DemoStand,
            deprecatedDirectMode = _options.IsLive,
            level = active ? "L2" : "L0", state, detail,
            label = state switch
            {
                "active" when _options.IsQueue => "ЄСОЗ: через MedLink",
                "active" => "ЄСОЗ: сесія активна",
                "unavailable" => "ЄСОЗ: проксі недоступний",
                "notConfigured" => "ЄСОЗ: не налаштовано",
                _ => "ЄСОЗ: не підключено"
            },
            loginAvailable = _options.LoginConfigured,
            testCertificate = DemoCertificateAvailable ? await TestCertificateAsync() : null,
            operations = _options.IsReal ? _options.Operations : null,
            hasAccessToken = active
        };
    }

    private void Log(string method, string url, object? request, int status, object? response) => _db.EhealthExchangeLog.Add(new LabEhealthExchangeLog
    {
        Mode = _options.ModeName, Method = method, Url = url, StatusCode = status, DurationMs = 0,
        RequestJson = request == null ? null : JsonSerializer.Serialize(request, LogJson),
        ResponseJson = response == null ? null : JsonSerializer.Serialize(response, LogJson)
    });

    private async Task<LaboratoryEhealthProfile> CurrentEhealthProfileAsync()
    {
        if (!_current.IsResolved || _current.ProfileId == Guid.Empty) return new LaboratoryEhealthProfile();
        var typeId = await _db.SecurityProfiles!.AsNoTracking().Where(p => p.Id == _current.ProfileId).Select(p => p.TypeId).FirstOrDefaultAsync();
        return await _profiles.ResolveAsync(_current.EmployeeId, _current.ProfileId, typeId);
    }

    public async Task<object> AuthLinkAsync(string? returnUrl = null)
    {
        try
        {
            if (_options.Simulated)
            {
                var mock = await _client.GetAuthLinkAsync();
                return new { simulated = true, url = (string?)null, code = "mock-" + Guid.NewGuid().ToString("N")[..12], mock.Scopes, laboratoryReturnUrl = LaboratoryReturnUrl(returnUrl) };
            }
            var profile = await CurrentEhealthProfileAsync();
            if (string.IsNullOrWhiteSpace(profile.RoleName))
                throw Problem(409, "ehealth-role-missing", EhealthClient.MissingRoleMessage, EhealthClient.MissingRoleMessage);
            var link = await _client.GetAuthLinkAsync(profile.RoleName, profile.OwnerType, profile.IsReorganized);
            if (string.IsNullOrWhiteSpace(_options.LoginPageUrl))
                throw Problem(409, "ehealth-auth-portal-not-configured", "Вхід в ЄСОЗ не налаштовано", "Не задано адресу сторінки авторизації ЄСОЗ");
            var redirect = !string.IsNullOrWhiteSpace(_options.RegisteredRedirectUri) ? _options.RegisteredRedirectUri! : link.RedirectUri;
            if (string.IsNullOrWhiteSpace(redirect))
                throw Problem(409, "ehealth-redirect-not-configured", "Вхід в ЄСОЗ не налаштовано", "Не задано зареєстрований redirect_uri, сервіс ЄСОЗ його не повернув");
            var url = $"{_options.LoginPageUrl!.TrimEnd('?')}?client_id={Uri.EscapeDataString(link.ClientId)}&redirect_uri={Uri.EscapeDataString(redirect)}&scope={Uri.EscapeDataString(link.Scopes)}";
            var laboratoryReturnUrl = LaboratoryReturnUrl(returnUrl);
            if (laboratoryReturnUrl != null) url += "&state=" + Uri.EscapeDataString(laboratoryReturnUrl);
            return new { simulated = false, url, code = (string?)null, link.Scopes, laboratoryReturnUrl };
        }
        catch (EhealthException ex) { throw ProxyProblem(ex); }
    }

    private string? LaboratoryReturnUrl(string? returnUrl)
    {
        var baseUrl = (_options.ReturnBaseUrl ?? string.Empty).TrimEnd('/');
        if (baseUrl.Length == 0) return null;
        var path = string.IsNullOrWhiteSpace(returnUrl) ? "/laboratory/dashboard" : returnUrl.Trim();
        if (!path.StartsWith("/laboratory/", StringComparison.OrdinalIgnoreCase)) path = "/laboratory/dashboard";
        return baseUrl + "/laboratory/ehealth-return?returnUrl=" + Uri.EscapeDataString(path);
    }

    public async Task<object> AuthCallbackAsync(EhealthAuthCallbackRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Code)) throw ValidationException.Field("code", "Не передано код авторизації ЄСОЗ");
        var role = req.Role;
        if (string.IsNullOrWhiteSpace(role) && !_options.Simulated) role = (await CurrentEhealthProfileAsync()).RoleName;
        try { await _client.AuthByCodeAsync(req.Code.Trim(), role); }
        catch (EhealthException ex) when (ex.Kind == EhealthErrorKind.Auth) { throw Problem(422, "ehealth-invalid-code", "Код авторизації недійсний", "Код авторизації ЄСОЗ недійсний або прострочений: повторіть вхід"); }
        catch (EhealthException ex) { throw ProxyProblem(ex); }
        Log("POST", "auth (обмін коду авторизації через проксі)", new { role = req.Role ?? _options.Proxy.Role }, 200, new { signedIn = true });
        _audit.Log("EHEALTH_LOGIN", "ehealth_proxy_session", _current.EmployeeId, null, new { mode = _options.ModeName });
        await _db.SaveChangesAsync();
        return await StatusAsync();
    }

    public async Task<object> RefreshSessionAsync()
    {
        try { await _client.RefreshAccessTokenAsync(); } catch (EhealthException ex) { throw ProxyProblem(ex); }
        return await StatusAsync();
    }

    public async Task LogoutAsync()
    {
        try { await _client.LogoutAsync(); } catch (EhealthException ex) { throw ProxyProblem(ex); }
        _audit.Log("EHEALTH_LOGOUT", "ehealth_proxy_session", _current.EmployeeId, null, new { mode = _options.ModeName });
        await _db.SaveChangesAsync();
    }

    public async Task<SignerInfo> CheckSignerAsync(SignerInfo? signer)
    {
        if (signer == null || string.IsNullOrWhiteSpace(signer.Drfo)) throw ValidationException.Field("signer", "Дані підписувача з контейнера КЕП не передано");
        if (signer.ValidTo.HasValue && signer.ValidTo.Value < DateTime.UtcNow) throw Problem(422, "certificate-expired", "Сертифікат КЕП недійсний", "Строк дії сертифіката КЕП минув");
        var expected = await TestCertificateAsync();
        if (signer.Drfo.Trim() != expected.Drfo)
            throw Problem(422, "signer-mismatch", "Підписувач не збігається", "ДРФО підписувача з КЕП не збігається з обліковим записом користувача (підпис особистий, FR-SGN-011)");
        return new SignerInfo { Drfo = signer.Drfo.Trim(), Name = signer.Name ?? expected.Name, CertSerial = signer.CertSerial ?? expected.CertSerial, ValidTo = signer.ValidTo };
    }

    private async Task RequireAuthAsync()
    {
        var (state, detail) = await SessionStateAsync();
        switch (state)
        {
            case "active": return;
            case "notConfigured": throw Problem(503, "ehealth-live-not-configured", "ЄСОЗ не налаштовано", detail ?? "Підключення до проксі MedLink не налаштовано");
            case "unavailable": throw Problem(503, "ehealth-proxy-unavailable", "Сервіс ЄСОЗ тимчасово недоступний", detail ?? "Проксі MedLink не відповідає");
            default: throw Problem(401, "ehealth-auth-required", "Потрібен вхід в ЄСОЗ", "Увійдіть в ЄСОЗ (кнопка «Увійти в ЄСОЗ» у шапці), потім підпишіть звіт КЕП");
        }
    }

    public async Task<object> FindReferralsAsync(EhealthReferralFindRequest req)
    {
        var lookup = new EhealthReferralLookup(req.Requisition, req.ServiceRequestId, req.PatientIpn, string.IsNullOrWhiteSpace(req.Status) ? "active" : req.Status!.Trim());
        List<EhealthServiceRequest> list;
        try { list = await _client.FindServiceRequestsAsync(lookup); }
        catch (EhealthException ex) when (ex.Kind == EhealthErrorKind.Validation && ex.StatusCode == 400)
        { throw Problem(400, "ehealth-lookup-invalid", "Невірні критерії пошуку", ex.Message); }
        catch (EhealthException ex) { throw ProxyProblem(ex); }
        var by = !string.IsNullOrWhiteSpace(req.ServiceRequestId) ? "id" : !string.IsNullOrWhiteSpace(req.Requisition) ? "requisition" : "ipn";
        if (by == "ipn") { _audit.Log("EHEALTH_REFERRAL_SEARCH_BY_IPN", "ehe_incoming_medical_referral", _current.EmployeeId, null, new { found = list.Count, mode = _options.ModeName }); await _db.SaveChangesAsync(); }
        return new
        {
            by, mode = _options.ModeName, simulated = _options.Simulated,
            items = list.Select(sr => new
            {
                sr.Id, sr.Requisition, sr.Status, sr.Category, sr.ServiceCode, sr.ServiceName, sr.ExpiresAt, sr.ProgramId, sr.ProgramProcessingStatus, sr.RemainingQuantity, sr.Quantity,
                sr.UsedByLegalEntity, patientId = sr.PatientId, identity = new { lastName = sr.IdentityLastName, gender = sr.IdentityGender }
            })
        };
    }
}
