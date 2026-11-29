using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MedLink.LIS.Api.Infrastructure;

namespace MedLink.LIS.Api.Services.Identity;

/// <summary>Дані облікового запису, які лабораторія передає на сервер ідентифікації.</summary>
public sealed record IdentityAccountDraft(
    string Login,
    string? Password,
    string? Email,
    string? Phone,
    string? FirstName,
    string? LastName,
    string? MiddleName,
    string SubjectId,
    string SubjectName,
    string? SubjectEmail);

/// <summary>Результат прив'язки: id користувача identity і дані, які можна дописати в картку, якщо їх не вказали.</summary>
public sealed record IdentityAccountLink(
    string UserId,
    bool AlreadyExisted,
    string? Email,
    string? Phone,
    string? LastName,
    string? FirstName,
    string? MiddleName);

public interface IIdentityAccountDirectory
{
    Task<IdentityAccountLink> EnsureAsync(IdentityAccountDraft draft, CancellationToken cancellationToken = default);

    /// <summary>
    /// Логін наявного облікового запису за його ідентифікатором. Порожньо, якщо сервер ідентифікації
    /// не знає такого користувача або не повернув логін.
    /// </summary>
    Task<string?> LoginOfAsync(string userId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Той самий обмін, що в МІС: MisUsers/Create, а якщо логін уже є — GetIdByLogin і SetOwnerUser.
/// Другий фактор тут не вмикається: його вирішує сервер ідентифікації для клієнта входу.
/// </summary>
public sealed class IdentityAccountDirectory : IIdentityAccountDirectory
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true };
    private static readonly SemaphoreSlim TokenLock = new(1, 1);
    private static string? CachedToken;
    private static DateTimeOffset TokenExpiresAt = DateTimeOffset.MinValue;

    private readonly HttpClient _http;
    private readonly IConfiguration _configuration;
    private readonly IHttpContextAccessor _httpContext;
    private readonly ILogger<IdentityAccountDirectory> _logger;

    public IdentityAccountDirectory(HttpClient http, IConfiguration configuration, IHttpContextAccessor httpContext, ILogger<IdentityAccountDirectory> logger)
    {
        _http = http;
        _configuration = configuration;
        _httpContext = httpContext;
        _logger = logger;
    }

    public async Task<IdentityAccountLink> EnsureAsync(IdentityAccountDraft draft, CancellationToken cancellationToken = default)
    {
        var login = draft.Login.Trim();
        if (login.Length == 0) throw ValidationException.Field("identityLogin", "Логін користувача є обов'язковим");
        var subjectId = draft.SubjectId.Trim();
        if (subjectId.Length == 0) throw ValidationException.Field("identityLogin", "У реквізитах закладу не вказано ЄДРПОУ");

        await EnsureOwnerSubjectAsync(draft, subjectId, cancellationToken);

        var userId = await GetIdByLoginAsync(login, cancellationToken);
        var created = false;
        if (string.IsNullOrEmpty(userId))
        {
            ValidateNewAccount(draft);
            try
            {
                userId = await CreateAsync(draft, login, subjectId, cancellationToken);
                created = true;
            }
            catch (LisException ex) when (IsExistingAccount(ex))
            {
                userId = await GetIdByLoginAsync(login, cancellationToken);
                if (string.IsNullOrEmpty(userId)) throw;
                _logger.LogInformation("Identity already has login {Login}. Linking existing user {IdentityUserId}", login, userId);
            }
        }
        else
        {
            _logger.LogInformation("Linking existing Identity login {Login} as user {IdentityUserId}", login, userId);
        }

        if (string.IsNullOrEmpty(userId))
            throw new LisException(502, "Сервер ідентифікації", "Сервер ідентифікації не повернув ідентифікатор користувача");

        try
        {
            await EnsureBelongsToSubjectAsync(login, userId, subjectId, cancellationToken);
            await SetOwnerUserAsync(subjectId, userId, cancellationToken);
        }
        catch
        {
            if (created) await DeleteUnboundAsync(userId, cancellationToken);
            throw;
        }

        var profile = await TryGetProfileAsync(userId, cancellationToken);
        return new IdentityAccountLink(userId, !created, profile?.Email, profile?.Phone, profile?.LastName, profile?.FirstName, profile?.MiddleName);
    }

    private async Task EnsureOwnerSubjectAsync(IdentityAccountDraft draft, string subjectId, CancellationToken cancellationToken)
    {
        var exists = await SendAsync(HttpMethod.Get, "OwnerSubjects/GetOwnerBySubject?subjectId=" + Uri.EscapeDataString(subjectId), null, cancellationToken);
        if (exists.Status == HttpStatusCode.OK) return;
        if (exists.Status != HttpStatusCode.BadRequest && exists.Status != HttpStatusCode.NotFound)
            throw IdentityFailed("Не вдалося перевірити організацію на сервері ідентифікації", exists);

        var authority = Authority();
        var body = JsonSerializer.Serialize(new
        {
            subjectId,
            subjectUnique = string.IsNullOrWhiteSpace(draft.SubjectName) ? subjectId : draft.SubjectName.Trim(),
            subjectName = string.IsNullOrWhiteSpace(draft.SubjectName) ? subjectId : draft.SubjectName.Trim(),
            subjectEmail = draft.SubjectEmail,
            subjectUrl = _configuration["Lab:PublicBaseUrl"] ?? authority,
            subjectAuthorityUrl = authority
        }, Json);
        var created = await SendAsync(HttpMethod.Post, "OwnerSubjects/CreateSubjectOwner", body, cancellationToken);
        if (created.Status == HttpStatusCode.OK || IsExistingAccount(created.Body)) return;
        throw IdentityFailed("Не вдалося зареєструвати організацію на сервері ідентифікації", created);
    }

    private async Task<string> GetIdByLoginAsync(string login, CancellationToken cancellationToken)
    {
        var response = await SendAsync(HttpMethod.Get, "MisUsers/GetIdByLogin?login=" + Uri.EscapeDataString(login), null, cancellationToken);
        if (response.Status == HttpStatusCode.NotFound) return "";
        if (response.Status != HttpStatusCode.OK) throw IdentityFailed("Не вдалося знайти користувача на сервері ідентифікації", response);
        return ReadId(response.Body);
    }

    private async Task<string> CreateAsync(IdentityAccountDraft draft, string login, string subjectId, CancellationToken cancellationToken)
    {
        long? numericSubject = long.TryParse(subjectId, out var parsed) ? parsed : null;
        var body = JsonSerializer.Serialize(new
        {
            login,
            password = IdentityPasswordCipher.Encrypt(draft.Password!),
            email = draft.Email?.Trim(),
            phone = draft.Phone?.Trim(),
            firstName = draft.FirstName?.Trim(),
            secondName = draft.LastName?.Trim(),
            middleName = draft.MiddleName?.Trim(),
            updateInformation = false,
            subjectId = numericSubject,
            fromEvomis = true
        }, Json);
        var response = await SendAsync(HttpMethod.Post, "MisUsers/Create", body, cancellationToken);
        if (response.Status != HttpStatusCode.OK) throw IdentityFailed("Не вдалося створити користувача на сервері ідентифікації", response);
        var id = ReadId(response.Body);
        if (string.IsNullOrEmpty(id)) throw new LisException(502, "Сервер ідентифікації", "Сервер ідентифікації повернув порожній ідентифікатор користувача");
        _logger.LogInformation("Created Identity user {IdentityUserId} for login {Login}", id, login);
        return id;
    }

    private async Task EnsureBelongsToSubjectAsync(string login, string userId, string subjectId, CancellationToken cancellationToken)
    {
        var response = await SendAsync(HttpMethod.Get, "MisUsers/GetUserOwners?userId=" + Uri.EscapeDataString(userId), null, cancellationToken);
        if (response.Status != HttpStatusCode.OK) throw IdentityFailed("Не вдалося перевірити організації користувача на сервері ідентифікації", response);
        if (!TryReadOwnerSubjects(response.Body, out var owners))
        {
            _logger.LogWarning("Identity login {Login} owner list is not an organization array. IdentityUserId={IdentityUserId}", login, userId);
            throw new ConflictException("Обліковий запис Identity належить іншій організації");
        }

        foreach (var ownerSubject in owners)
        {
            if (!string.IsNullOrWhiteSpace(ownerSubject) && !string.Equals(ownerSubject.Trim(), subjectId, StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning("Identity login {Login} belongs to another organization. IdentityUserId={IdentityUserId}", login, userId);
                throw new ConflictException("Обліковий запис Identity належить іншій організації");
            }
        }
    }

    private static bool TryReadOwnerSubjects(string? body, out List<string?> owners)
    {
        owners = new List<string?>();
        if (string.IsNullOrWhiteSpace(body)) return false;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return false;
            foreach (var owner in doc.RootElement.EnumerateArray())
                owners.Add(StringProp(owner, "subjectId"));
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private async Task SetOwnerUserAsync(string subjectId, string userId, CancellationToken cancellationToken)
    {
        var path = "MisUsers/SetOwnerUser?subjectId=" + Uri.EscapeDataString(subjectId) + "&userId=" + Uri.EscapeDataString(userId);
        var response = await SendAsync(HttpMethod.Get, path, null, cancellationToken);
        if (response.Status != HttpStatusCode.OK) throw IdentityFailed("Не вдалося прив'язати користувача до організації на сервері ідентифікації", response);
    }

    private async Task DeleteUnboundAsync(string userId, CancellationToken cancellationToken)
    {
        try
        {
            var owners = await SendAsync(HttpMethod.Get, "MisUsers/GetUserOwners?userId=" + Uri.EscapeDataString(userId), null, cancellationToken);
            if (owners.Status != HttpStatusCode.OK) return;
            if (!string.IsNullOrWhiteSpace(owners.Body))
            {
                using var doc = JsonDocument.Parse(owners.Body);
                if (doc.RootElement.ValueKind == JsonValueKind.Array && doc.RootElement.GetArrayLength() > 0) return;
            }
            await SendAsync(HttpMethod.Post, "MisUsers/Delete", JsonSerializer.Serialize(userId), cancellationToken);
            _logger.LogInformation("Deleted unbound Identity user created in this request. IdentityUserId={IdentityUserId}", userId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to delete unbound Identity user. IdentityUserId={IdentityUserId}", userId);
        }
    }

    /// <summary>
    /// Логін наявного облікового запису. GetUserInfo віддає UserLogin, але місце в ньому могло змінитися,
    /// тому передбачено запасний пошук через MisUsers/Get за id.
    /// </summary>
    public async Task<string?> LoginOfAsync(string userId, CancellationToken cancellationToken = default)
    {
        var id = userId?.Trim() ?? "";
        if (id.Length == 0) return null;
        var response = await SendAsync(HttpMethod.Get, "MisUsers/GetUserInfo?userId=" + Uri.EscapeDataString(id), null, cancellationToken);
        if (response.Status == HttpStatusCode.OK && TryReadLogin(response.Body, out var login) && login.Length > 0) return login;
        var byId = await SendAsync(HttpMethod.Get, "MisUsers/Get?id=" + Uri.EscapeDataString(id), null, cancellationToken);
        if (byId.Status == HttpStatusCode.OK && TryReadLoginFromArray(byId.Body, out var found)) return found;
        return null;
    }

    private static bool TryReadLogin(string? body, out string login)
    {
        login = "";
        if (string.IsNullOrWhiteSpace(body)) return false;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return false;
            var value = StringProp(doc.RootElement, "userLogin") ?? StringProp(doc.RootElement, "login");
            login = value?.Trim() ?? "";
            return login.Length > 0;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool TryReadLoginFromArray(string? body, out string login)
    {
        login = "";
        if (string.IsNullOrWhiteSpace(body)) return false;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0) return false;
            var first = doc.RootElement[0];
            if (first.ValueKind != JsonValueKind.Object) return false;
            login = (StringProp(first, "login") ?? StringProp(first, "userLogin") ?? "").Trim();
            return login.Length > 0;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private async Task<IdentityProfile?> TryGetProfileAsync(string userId, CancellationToken cancellationToken)    {
        try
        {
            var response = await SendAsync(HttpMethod.Get, "MisUsers/GetUserInfo?userId=" + Uri.EscapeDataString(userId), null, cancellationToken);
            if (response.Status != HttpStatusCode.OK || string.IsNullOrWhiteSpace(response.Body)) return null;
            using var doc = JsonDocument.Parse(response.Body);
            var root = doc.RootElement;
            var (last, first, middle) = SplitName(StringProp(root, "fullName"));
            return new IdentityProfile(StringProp(root, "email"), StringProp(root, "phoneNumber"), last, first, middle);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "MisUsers/GetUserInfo failed. IdentityUserId={IdentityUserId}", userId);
            return null;
        }
    }

    private async Task<(HttpStatusCode Status, string Body)> SendAsync(HttpMethod method, string path, string? json, CancellationToken cancellationToken)
    {
        using var response = await SendWithAuthAsync(() =>
        {
            var request = new HttpRequestMessage(method, path);
            if (json != null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            return request;
        }, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        return (response.StatusCode, body);
    }

    private async Task<HttpResponseMessage> SendWithAuthAsync(Func<HttpRequestMessage> requestFactory, CancellationToken cancellationToken)
    {
        var token = await ClientTokenAsync(cancellationToken);
        var request = requestFactory();
        ApplyAuthorization(request, token);
        var response = await _http.SendAsync(request, cancellationToken);
        if (response.StatusCode != HttpStatusCode.Unauthorized) return response;
        response.Dispose();
        InvalidateToken(token);
        token = await ClientTokenAsync(cancellationToken);
        request = requestFactory();
        ApplyAuthorization(request, token);
        return await _http.SendAsync(request, cancellationToken);
    }

    private void ApplyAuthorization(HttpRequestMessage request, string? clientToken)
    {
        if (!string.IsNullOrWhiteSpace(clientToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", clientToken);
            return;
        }
        var header = _httpContext.HttpContext?.Request.Headers.Authorization.ToString();
        if (!string.IsNullOrWhiteSpace(header) && AuthenticationHeaderValue.TryParse(header, out var parsed))
            request.Headers.Authorization = parsed;
    }

    private async Task<string?> ClientTokenAsync(CancellationToken cancellationToken)
    {
        var secret = _configuration["Identity:ClientSecret"];
        if (string.IsNullOrWhiteSpace(secret)) return null;
        if (!string.IsNullOrEmpty(CachedToken) && DateTimeOffset.UtcNow < TokenExpiresAt.AddSeconds(-30)) return CachedToken;

        await TokenLock.WaitAsync(cancellationToken);
        try
        {
            if (!string.IsNullOrEmpty(CachedToken) && DateTimeOffset.UtcNow < TokenExpiresAt.AddSeconds(-30)) return CachedToken;
            var clientId = _configuration["Identity:ClientId"];
            if (string.IsNullOrWhiteSpace(clientId)) clientId = "MisApi";
            var scope = _configuration["Identity:ClientScope"];
            if (string.IsNullOrWhiteSpace(scope)) scope = "MisApiScope IdentityApiScope openid offline_access";
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = clientId,
                ["client_secret"] = secret,
                ["scope"] = scope
            });
            using var response = await _http.PostAsync("connect/token", form, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Identity client credentials failed. StatusCode={StatusCode}", (int)response.StatusCode);
                return null;
            }
            using var doc = JsonDocument.Parse(body);
            CachedToken = doc.RootElement.TryGetProperty("access_token", out var token) ? token.GetString() : null;
            var expires = doc.RootElement.TryGetProperty("expires_in", out var seconds) && seconds.TryGetInt32(out var value) ? value : 300;
            TokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(expires);
            return CachedToken;
        }
        finally
        {
            TokenLock.Release();
        }
    }

    private static void InvalidateToken(string? failed)
    {
        if (!string.IsNullOrEmpty(failed) && CachedToken == failed)
        {
            CachedToken = null;
            TokenExpiresAt = DateTimeOffset.MinValue;
        }
    }

    private string Authority()
    {
        if (_http.BaseAddress != null) return _http.BaseAddress.ToString().TrimEnd('/');
        var authority = _configuration["Identity:Authority"];
        if (string.IsNullOrWhiteSpace(authority)) throw new LisException(500, "Сервер ідентифікації", "Identity:Authority не налаштовано");
        return authority.TrimEnd('/');
    }

    private static void ValidateNewAccount(IdentityAccountDraft draft)
    {
        var password = draft.Password ?? "";
        if (password.Length == 0) throw ValidationException.Field("identityPassword", "Пароль є обов'язковим для нового облікового запису");
        if (password.Length < 6 || !password.Any(char.IsDigit) || !password.Any(char.IsLower) || !password.Any(char.IsUpper))
            throw ValidationException.Field("identityPassword", "Пароль має містити щонайменше 6 символів, цифру, велику та малу літеру");
        var email = draft.Email?.Trim() ?? "";
        if (email.Length == 0 || !email.Contains('@') || email.StartsWith('@') || email.EndsWith('@'))
            throw ValidationException.Field("email", "Електронна адреса є обов'язковою для нового облікового запису Identity");
        if (string.IsNullOrWhiteSpace(draft.FirstName) || string.IsNullOrWhiteSpace(draft.LastName))
            throw new ValidationException("Прізвище та ім'я співробітника є обов'язковими");
    }

    private static bool IsExistingAccount(LisException ex) => IsExistingAccount(ex.Message);

    private static bool IsExistingAccount(string? text) =>
        text != null && (text.Contains("already exists", StringComparison.OrdinalIgnoreCase)
            || text.Contains("уже існує", StringComparison.Ordinal)
            || text.Contains("вже існує", StringComparison.Ordinal)
            || text.Contains("DuplicateUserName", StringComparison.OrdinalIgnoreCase));

    private static LisException IdentityFailed(string title, (HttpStatusCode Status, string Body) response)
    {
        var detail = response.Body.Trim().Trim('"');
        if (detail.StartsWith('{')) detail = "";
        var message = string.IsNullOrWhiteSpace(detail) ? $"{title}." : $"{title}: {detail}";
        var status = response.Status == HttpStatusCode.BadRequest ? 400 : 502;
        return new LisException(status, "Сервер ідентифікації", message);
    }

    private static string ReadId(string body)
    {
        var text = body.Trim();
        if (text.Length == 0) return "";
        if (text[0] == '"')
        {
            try { return JsonSerializer.Deserialize<string>(text)?.Trim() ?? ""; }
            catch (JsonException) { return text.Trim('"'); }
        }
        return text.Trim('"');
    }

    private static string? StringProp(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object) return null;
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase) && property.Value.ValueKind == JsonValueKind.String)
                return property.Value.GetString();
        }
        return null;
    }

    private static (string? Last, string? First, string? Middle) SplitName(string? fullName)
    {
        var parts = (fullName ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return (null, null, null);
        return (parts[0], parts.ElementAtOrDefault(1), parts.Length > 2 ? string.Join(" ", parts.Skip(2)) : null);
    }

    private sealed record IdentityProfile(string? Email, string? Phone, string? LastName, string? FirstName, string? MiddleName);
}

internal static class IdentityPasswordCipher
{
    private const string PasswordHash = "}{Qwerty_123_";
    private const string SaltKey = "{!Qwerty_1}";
    private const string ViKey = "HX$2pIjHZ$3pKj22";

    public static string Encrypt(string plainText)
    {
        var plain = Encoding.UTF8.GetBytes(plainText);
        using var derive = new Rfc2898DeriveBytes(PasswordHash, Encoding.ASCII.GetBytes(SaltKey), 1000, HashAlgorithmName.SHA1);
        using var aes = Aes.Create();
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.Zeros;
        aes.Key = derive.GetBytes(32);
        aes.IV = Encoding.ASCII.GetBytes(ViKey);
        using var encryptor = aes.CreateEncryptor();
        using var memory = new MemoryStream();
        using (var crypto = new CryptoStream(memory, encryptor, CryptoStreamMode.Write))
        {
            crypto.Write(plain, 0, plain.Length);
            crypto.FlushFinalBlock();
        }
        return Convert.ToBase64String(memory.ToArray());
    }
}
