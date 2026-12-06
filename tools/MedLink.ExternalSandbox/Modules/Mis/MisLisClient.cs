using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MedLink.ExternalSandbox.Modules;

/// <summary>Організація ЛІС, з якою працює МІС (адреса ЛІС і сервісний акаунт).</summary>
public sealed record MisOrg(string Code, string Name, string? TenantId, string? BaseUrl, string? PatientId, MisLisAuthOptions Auth);

/// <summary>Послуга каталогу організації (GET api/v1/lab/mis/catalog), з якої МІС складає направлення.</summary>
public sealed record MisCatalogItem(string Code, string Name, string Mode, int MinSelected, IReadOnlyList<MisCatalogIndicator> Indicators)
{
    /// <summary>Показники, які «лікар» призначає за замовчуванням: обов'язкові й типові (не менше мінімуму) разом зі складовими розрахункових.</summary>
    public List<string> DefaultIndicators()
    {
        if (string.Equals(Mode, "FIXED", StringComparison.OrdinalIgnoreCase)) return Indicators.Select(i => i.Code).ToList();
        var chosen = Indicators.Where(i => i.IsRequired || i.IsDefault).Select(i => i.Code).ToList();
        foreach (var i in Indicators)
        {
            if (chosen.Count >= Math.Max(1, MinSelected)) break;
            if (!chosen.Contains(i.Code)) chosen.Add(i.Code);
        }
        foreach (var dep in Indicators.Where(i => chosen.Contains(i.Code)).SelectMany(i => i.DependsOn).ToList())
            if (!chosen.Contains(dep) && Indicators.Any(i => i.Code == dep)) chosen.Add(dep);
        return chosen;
    }
}

public sealed record MisCatalogIndicator(string Code, string Name, bool IsRequired, bool IsDefault, IReadOnlyList<string> DependsOn);

/// <summary>Відповідь ЛІС: код і тіло; AuthError — сервісний акаунт не отримав доступ (запит у ЛІС не надсилався).</summary>
public sealed record LisReply(int Status, string Text, string? AuthError = null)
{
    public bool Ok => Status is >= 200 and < 300;
}

/// <summary>Стан доступу МІС до організації для пульту.</summary>
public sealed record MisAuthStatus(string Mode, DateTime? ExpiresAt, string? LastError, DateTime? LastLoginAt);

/// <summary>
/// Клієнт МІС до вхідного API ЛІС. Доступ — як у справжньої МІС, сервісним акаунтом без користувача:
/// Token (статичний), StandLogin (POST api/stand/login службового співробітника + try-authenticate, оновлення до закінчення 12 год),
/// ClientCredentials (OAuth2 client_credentials сервера ідентифікації). Токен користувача з пульта показу ЛІС має перевагу.
/// На 401 від ЛІС токен сервісного акаунта оновлюється один раз.
/// </summary>
public sealed class MisLisClient
{
    private readonly SandboxOptions _o;
    private readonly IHttpClientFactory _http;
    private readonly ConcurrentDictionary<string, (string Token, DateTime RefreshAt, DateTime ExpiresAt)> _tokens = new();
    private readonly ConcurrentDictionary<string, MisAuthStatus> _status = new();
    private readonly ConcurrentDictionary<string, (List<MisCatalogItem> Items, string? ETag, DateTime FetchedAt)> _catalog = new();
    private readonly SemaphoreSlim _authGate = new(1, 1);

    public MisLisClient(SandboxOptions o, IHttpClientFactory http) { _o = o; _http = http; }

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Організації з конфігурації; без переліку — одна з Sandbox:Mis:LisBaseUrl і LisAuth (або застарілого LisAccessToken).</summary>
    public IReadOnlyList<MisOrg> Organizations
    {
        get
        {
            var m = _o.Mis;
            if (m.Organizations.Count > 0)
                return m.Organizations.Select(x => new MisOrg(x.Code, x.Name, x.TenantId, string.IsNullOrWhiteSpace(x.LisBaseUrl) ? m.LisBaseUrl : x.LisBaseUrl, x.PatientId ?? m.PatientId, Effective(x.LisAuth))).ToList();
            return new[] { new MisOrg("default", "Організація ЛІС", null, m.LisBaseUrl, m.PatientId, Effective(m.LisAuth)) };
        }
    }

    private MisLisAuthOptions Effective(MisLisAuthOptions a) =>
        a.Mode == MisAuthModes.None && !string.IsNullOrWhiteSpace(_o.Mis.LisAccessToken) ? new MisLisAuthOptions { Mode = MisAuthModes.Token, Token = _o.Mis.LisAccessToken } : a;

    public MisOrg Org(string? code) => Organizations.FirstOrDefault(o => string.Equals(o.Code, code, StringComparison.OrdinalIgnoreCase)) ?? Organizations[0];

    public bool Configured => Organizations.Any(o => !string.IsNullOrWhiteSpace(o.BaseUrl));

    public static string ModeLabel(string mode) => mode switch
    {
        MisAuthModes.Token => "Статичний токен", MisAuthModes.StandLogin => "Сервісний акаунт (вхід стенду)", MisAuthModes.ClientCredentials => "Сервісний клієнт сервера ідентифікації",
        _ => "Без власного доступу (лише токен користувача з пульта показу)"
    };

    public MisAuthStatus Status(MisOrg org) => _status.TryGetValue(org.Code, out var s) ? s : new MisAuthStatus(org.Auth.Mode, null, null, null);

    public void Invalidate(MisOrg org) => _tokens.TryRemove(org.Code, out _);

    private string Url(MisOrg org, string path) => org.BaseUrl!.TrimEnd('/') + "/" + path.TrimStart('/');

    /// <summary>Authorization сервісного акаунта організації (кешується до RefreshBeforeMinutes до закінчення).</summary>
    public async Task<(string? Authorization, string? Error, int? Status)> AuthorizationAsync(MisOrg org, bool force, CancellationToken ct)
    {
        var a = org.Auth;
        if (a.Mode == MisAuthModes.Token) return string.IsNullOrWhiteSpace(a.Token) ? (null, null, null) : ("Bearer " + a.Token, null, null);
        if (a.Mode is not (MisAuthModes.StandLogin or MisAuthModes.ClientCredentials)) return (null, null, null);
        if (!force && _tokens.TryGetValue(org.Code, out var t) && DateTime.UtcNow < t.RefreshAt) return ("Bearer " + t.Token, null, null);
        await _authGate.WaitAsync(ct);
        try
        {
            if (!force && _tokens.TryGetValue(org.Code, out t) && DateTime.UtcNow < t.RefreshAt) return ("Bearer " + t.Token, null, null);
            var (token, expires, error, status) = a.Mode == MisAuthModes.StandLogin ? await StandLoginAsync(org, ct) : await ClientCredentialsAsync(org, ct);
            if (token == null)
            {
                _tokens.TryRemove(org.Code, out _);
                _status[org.Code] = new MisAuthStatus(a.Mode, null, error, Status(org).LastLoginAt);
                return (null, error, status);
            }
            var refresh = expires.AddMinutes(-Math.Max(0, a.RefreshBeforeMinutes));
            if (refresh <= DateTime.UtcNow) refresh = DateTime.UtcNow.AddSeconds(Math.Max(1, (expires - DateTime.UtcNow).TotalSeconds / 2));
            _tokens[org.Code] = (token, refresh, expires);
            _status[org.Code] = new MisAuthStatus(a.Mode, expires, null, DateTime.UtcNow);
            return ("Bearer " + token, null, null);
        }
        finally { _authGate.Release(); }
    }

    private HttpRequestMessage Message(HttpMethod method, string url, string operation, string source)
    {
        var m = new HttpRequestMessage(method, url).Tag("mis", operation, source);
        foreach (var (k, v) in _o.Mis.LisHeaders) m.Headers.TryAddWithoutValidation(k, v);
        return m;
    }

    private async Task<(string? Token, DateTime Expires, string? Error, int? Status)> StandLoginAsync(MisOrg org, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(org.BaseUrl)) return (null, default, "Адресу ЛІС не налаштовано (Sandbox:Mis:LisBaseUrl)", null);
        if (string.IsNullOrWhiteSpace(org.Auth.EmployeeId)) return (null, default, "Не вказано службового співробітника МІС (Sandbox:Mis:LisAuth:EmployeeId)", null);
        var c = _http.CreateClient(Outbound.ClientName);
        using var login = Message(HttpMethod.Post, Url(org, "api/stand/login"), "auth.login", "auth");
        login.Content = new StringContent(JsonSerializer.Serialize(new { employeeId = org.Auth.EmployeeId }), Encoding.UTF8, "application/json");
        using var resp = await c.SendAsync(login, ct);
        var text = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
            return (null, default, resp.StatusCode == HttpStatusCode.NotFound
                ? "ЛІС не видала токен сервісному акаунту МІС (404): вхід стенду вимкнено (Stand:LoginEnabled) або співробітника не знайдено"
                : $"ЛІС не видала токен сервісному акаунту МІС ({(int)resp.StatusCode})", (int)resp.StatusCode);
        var node = JsonNode.Parse(text);
        var token = node?["access_token"]?.ToString();
        if (string.IsNullOrWhiteSpace(token)) return (null, default, "ЛІС відповіла на вхід без access_token", (int)resp.StatusCode);
        var expires = long.TryParse(node?["expires_at"]?.ToString(), out var unix) ? DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime : DateTime.UtcNow.AddHours(12);
        var err = await TryAuthenticateAsync(org, token, ct);
        return err == null ? (token, expires, null, null) : (null, default, err, 401);
    }

    private async Task<(string? Token, DateTime Expires, string? Error, int? Status)> ClientCredentialsAsync(MisOrg org, CancellationToken ct)
    {
        var a = org.Auth;
        if (string.IsNullOrWhiteSpace(a.TokenUrl) || string.IsNullOrWhiteSpace(a.ClientId)) return (null, default, "Не налаштовано сервісного клієнта МІС (Sandbox:Mis:LisAuth:TokenUrl, ClientId, ClientSecret)", null);
        var form = new Dictionary<string, string> { ["grant_type"] = "client_credentials", ["client_id"] = a.ClientId!, ["client_secret"] = a.ClientSecret ?? "" };
        if (!string.IsNullOrWhiteSpace(a.Scope)) form["scope"] = a.Scope!;
        using var req = Message(HttpMethod.Post, a.TokenUrl!, "auth.token", "auth");
        req.Content = new FormUrlEncodedContent(form);
        using var resp = await _http.CreateClient(Outbound.ClientName).SendAsync(req, ct);
        var text = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode) return (null, default, $"Сервер ідентифікації не видав токен сервісному клієнту МІС ({(int)resp.StatusCode})", (int)resp.StatusCode);
        var node = JsonNode.Parse(text);
        var token = node?["access_token"]?.ToString();
        if (string.IsNullOrWhiteSpace(token)) return (null, default, "Сервер ідентифікації відповів без access_token", (int)resp.StatusCode);
        var expires = DateTime.UtcNow.AddSeconds(int.TryParse(node?["expires_in"]?.ToString(), out var s) ? s : 3600);
        if (!string.IsNullOrWhiteSpace(org.BaseUrl)) { var err = await TryAuthenticateAsync(org, token, ct); if (err != null) return (null, default, err, 401); }
        return (token, expires, null, null);
    }

    /// <summary>Як SPA ЛІС: першим запитом із новим токеном — try-authenticate (сесія профілю безпеки).</summary>
    private async Task<string?> TryAuthenticateAsync(MisOrg org, string token, CancellationToken ct)
    {
        using var req = Message(HttpMethod.Post, Url(org, "api/account/try-authenticate/"), "auth.session", "auth");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var resp = await _http.CreateClient(Outbound.ClientName).SendAsync(req, ct);
        return resp.IsSuccessStatusCode ? null : $"ЛІС не прийняла токен сервісного акаунта МІС ({(int)resp.StatusCode})";
    }

    /// <summary>
    /// Запит до ЛІС від імені МІС. callerAuthorization (токен користувача з пульта показу) має перевагу над сервісним акаунтом.
    /// Недоступність ЛІС — виняток HttpRequestException/TaskCanceledException.
    /// </summary>
    public async Task<LisReply> SendAsync(MisOrg org, HttpMethod method, string path, object? body, string? callerAuthorization, string operation, string source, CancellationToken ct, IDictionary<string, string>? headers = null)
    {
        var own = string.IsNullOrWhiteSpace(callerAuthorization);
        string? auth = callerAuthorization;
        if (own)
        {
            var (a, error, status) = await AuthorizationAsync(org, false, ct);
            if (error != null) return new LisReply(status ?? 401, "", error);
            auth = a;
        }
        for (var attempt = 0; ; attempt++)
        {
            using var m = Message(method, Url(org, path), operation, source);
            if (!string.IsNullOrWhiteSpace(auth)) m.Headers.TryAddWithoutValidation("Authorization", auth);
            if (headers != null) foreach (var (k, v) in headers) m.Headers.TryAddWithoutValidation(k, v);
            if (body != null) m.Content = new StringContent(JsonSerializer.Serialize(body, Json), Encoding.UTF8, "application/json");
            using var resp = await _http.CreateClient(Outbound.ClientName).SendAsync(m, ct);
            var text = await resp.Content.ReadAsStringAsync(ct);
            if (resp.StatusCode == HttpStatusCode.Unauthorized && own && attempt == 0 && org.Auth.Mode is MisAuthModes.StandLogin or MisAuthModes.ClientCredentials)
            {
                var (a, error, status) = await AuthorizationAsync(org, true, ct);
                if (error != null) return new LisReply(status ?? 401, "", error);
                auth = a;
                continue;
            }
            return new LisReply((int)resp.StatusCode, text);
        }
    }

    /// <summary>Каталог послуг організації, готових до призначення (без патоморфології). Кешується на CatalogCacheMinutes, далі перевіряється з ETag.</summary>
    public async Task<(IReadOnlyList<MisCatalogItem> Items, string? Error)> CatalogAsync(MisOrg org, string? callerAuthorization, CancellationToken ct, bool refresh = false)
    {
        if (string.IsNullOrWhiteSpace(org.BaseUrl)) return (Array.Empty<MisCatalogItem>(), "Адресу ЛІС не налаштовано");
        _catalog.TryGetValue(org.Code, out var cached);
        if (!refresh && cached.Items != null && DateTime.UtcNow - cached.FetchedAt < TimeSpan.FromMinutes(Math.Max(0, _o.Mis.CatalogCacheMinutes))) return (cached.Items, null);
        var headers = cached.ETag != null && cached.Items != null ? new Dictionary<string, string> { ["If-None-Match"] = cached.ETag } : null;
        LisReply reply;
        try { reply = await SendAsync(org, HttpMethod.Get, "api/v1/lab/mis/catalog", null, callerAuthorization, "catalog", "mis", ct, headers); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return (cached.Items ?? new List<MisCatalogItem>(), "ЛІС недоступна: " + ex.Message); }
        if (reply.Status == 304 && cached.Items != null) { _catalog[org.Code] = (cached.Items, cached.ETag, DateTime.UtcNow); return (cached.Items, null); }
        if (!reply.Ok) return (cached.Items ?? new List<MisCatalogItem>(), reply.AuthError ?? $"ЛІС не віддала каталог послуг ({reply.Status})");
        List<MisCatalogItem> items;
        try { items = ParseCatalog(reply.Text); }
        catch (JsonException) { return (cached.Items ?? new List<MisCatalogItem>(), "Каталог ЛІС не відповідає контракту"); }
        var version = (JsonNode.Parse(reply.Text) as JsonObject)?["catalogVersion"]?.ToString();
        _catalog[org.Code] = (items, version == null ? null : $"\"{version}\"", DateTime.UtcNow);
        return (items, null);
    }

    /// <summary>Останній отриманий каталог організації без звернення до ЛІС (для сторінки пульту).</summary>
    public IReadOnlyList<MisCatalogItem>? CachedCatalog(MisOrg org) => _catalog.TryGetValue(org.Code, out var c) ? c.Items : null;

    public static List<MisCatalogItem> ParseCatalog(string text)
    {
        var root = JsonNode.Parse(text);
        var services = root as JsonArray ?? root?["services"] as JsonArray ?? new JsonArray();
        var list = new List<MisCatalogItem>();
        foreach (var s in services.OfType<JsonObject>())
        {
            if (Bool(s["isPathology"])) continue;
            if (s["orderable"] is JsonValue ov && ov.TryGetValue<bool>(out var orderable) && !orderable) continue;
            var code = s["interventionCode"]?.ToString();
            if (string.IsNullOrWhiteSpace(code)) continue;
            var indicators = (s["indicators"] as JsonArray ?? new JsonArray()).OfType<JsonObject>().Select(i => new MisCatalogIndicator(
                i["code"]?.ToString() ?? "", i["name"]?.ToString() ?? "", Bool(i["isRequired"]), Bool(i["isDefault"]),
                (i["dependsOn"] as JsonArray ?? new JsonArray()).Select(d => d is JsonObject o ? o["code"]?.ToString() : d?.ToString()).Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d!).ToList()))
                .Where(i => i.Code != "").ToList();
            list.Add(new MisCatalogItem(code!, s["name"]?.ToString() ?? code!, s["mode"]?.ToString() ?? "FIXED", int.TryParse(s["minSelected"]?.ToString(), out var min) ? min : 1, indicators));
        }
        return list;
    }

    private static bool Bool(JsonNode? n) => n is JsonValue v && v.TryGetValue<bool>(out var b) && b;
}
