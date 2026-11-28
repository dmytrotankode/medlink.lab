// Захист вебхуків автовідправки звітів від SSRF (пакет 3.4): схема, заборонені діапазони адрес, перевірка після DNS-резолву,
// з'єднання лише на перевірену IP (захист від DNS rebinding), без редиректів, таймаут і ліміт розміру відповіді, allow-list хостів.
// Конфігурація: Lab:Webhooks:AllowHttp, Lab:Webhooks:AllowedHosts, Lab:Webhooks:TimeoutSeconds, Lab:Webhooks:MaxResponseBytes.
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;

namespace MedLink.LIS.Api.Services;

/// <summary>Параметри вебхуків звітів (секція Lab:Webhooks).</summary>
public sealed class ReportWebhookOptions
{
    public bool AllowHttp { get; init; }
    public IReadOnlyList<string> AllowedHosts { get; init; } = Array.Empty<string>();
    public int TimeoutSeconds { get; init; } = 20;
    public int MaxResponseBytes { get; init; } = 65536;

    public static ReportWebhookOptions From(IConfiguration? cfg)
    {
        if (cfg == null) return new ReportWebhookOptions();
        var hosts = new List<string>();
        var section = cfg.GetSection("Lab:Webhooks:AllowedHosts");
        foreach (var c in section.GetChildren()) if (!string.IsNullOrWhiteSpace(c.Value)) hosts.Add(c.Value.Trim());
        if (hosts.Count == 0 && !string.IsNullOrWhiteSpace(section.Value))
            hosts.AddRange(section.Value.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        _ = bool.TryParse(cfg["Lab:Webhooks:AllowHttp"], out var allowHttp);
        var timeout = int.TryParse(cfg["Lab:Webhooks:TimeoutSeconds"], out var t) && t is >= 1 and <= 120 ? t : 20;
        var max = int.TryParse(cfg["Lab:Webhooks:MaxResponseBytes"], out var m) && m is >= 1024 and <= 10_485_760 ? m : 65536;
        return new ReportWebhookOptions { AllowHttp = allowHttp, AllowedHosts = hosts, TimeoutSeconds = timeout, MaxResponseBytes = max };
    }
}

/// <summary>Адресу вебхука заблоковано політикою безпеки; повідомлення призначене для користувача.</summary>
public sealed class WebhookBlockedException : Exception
{
    public WebhookBlockedException(string message) : base(message) { }
}

public static class ReportWebhookGuard
{
    /// <summary>true, якщо адреса loopback / link-local / private / metadata / unspecified / multicast / CGNAT / зарезервована.</summary>
    public static bool IsForbiddenAddress(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any) || ip.Equals(IPAddress.IPv6None)) return true;
        var b = ip.GetAddressBytes();
        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            return b[0] == 0 || b[0] == 10 || b[0] == 127
                || (b[0] == 100 && b[1] is >= 64 and <= 127)           // CGNAT 100.64/10
                || (b[0] == 169 && b[1] == 254)                       // link-local + metadata 169.254.169.254
                || (b[0] == 172 && b[1] is >= 16 and <= 31)
                || (b[0] == 192 && b[1] == 168)
                || (b[0] == 192 && b[1] == 0 && b[2] == 0)            // 192.0.0.0/24
                || b[0] >= 224;                                       // multicast, reserved, broadcast
        }
        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if ((b[0] & 0xFE) == 0xFC) return true;                   // fc00::/7
            if (b[0] == 0xFE && (b[1] & 0xC0) == 0x80) return true;   // fe80::/10
            if (b[0] == 0xFE && (b[1] & 0xC0) == 0xC0) return true;   // fec0::/10 (site-local)
            if (b[0] == 0xFF) return true;                            // multicast
            return false;
        }
        return true;
    }

    /// <summary>Синтаксична перевірка: абсолютна адреса, схема, без облікових даних, літеральна IP не заборонена, хост у allow-list.</summary>
    public static bool TryValidateUrl(string? url, ReportWebhookOptions opt, out Uri? uri, out string? error)
    {
        uri = null; error = null;
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u))
        { error = "Вкажіть повну адресу вебхука"; return false; }
        if (u.Scheme == Uri.UriSchemeHttp && !opt.AllowHttp)
        { error = "Дозволено лише https (http вимкнено налаштуванням Lab:Webhooks:AllowHttp)"; return false; }
        if (u.Scheme != Uri.UriSchemeHttps && u.Scheme != Uri.UriSchemeHttp)
        { error = "Дозволені лише схеми https та http"; return false; }
        if (!string.IsNullOrEmpty(u.UserInfo)) { error = "Адреса вебхука не може містити логін або пароль"; return false; }
        if (string.IsNullOrEmpty(u.Host)) { error = "Вкажіть повну адресу вебхука"; return false; }
        var host = u.Host.TrimEnd('.');
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase))
        { error = "Адреса вебхука вказує на внутрішню мережу — це заборонено"; return false; }
        if (IPAddress.TryParse(host.Trim('[', ']'), out var lit) && IsForbiddenAddress(lit))
        { error = "Адреса вебхука вказує на внутрішню мережу — це заборонено"; return false; }
        if (opt.AllowedHosts.Count > 0 && !HostAllowed(host, opt.AllowedHosts))
        { error = "Хост вебхука відсутній у дозволеному списку (Lab:Webhooks:AllowedHosts)"; return false; }
        uri = u; return true;
    }

    public static bool HostAllowed(string host, IReadOnlyList<string> allowed)
    {
        host = host.TrimEnd('.');
        foreach (var a0 in allowed)
        {
            var a = a0.Trim().TrimEnd('.');
            if (a.StartsWith("*.", StringComparison.Ordinal)) { if (host.EndsWith(a[1..], StringComparison.OrdinalIgnoreCase)) return true; }
            else if (host.Equals(a, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>Резолвить хост і перевіряє, що ВСІ адреси дозволені. Повертає перевірені адреси.</summary>
    public static async Task<IPAddress[]> ResolveAndCheckAsync(string host, Func<string, CancellationToken, Task<IPAddress[]>>? resolver, CancellationToken ct)
    {
        host = host.TrimEnd('.');
        IPAddress[] addrs;
        if (IPAddress.TryParse(host.Trim('[', ']'), out var lit)) addrs = new[] { lit };
        else
        {
            try { addrs = await (resolver ?? DefaultResolver)(host, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception) { throw new WebhookBlockedException("Не вдалося визначити IP-адресу хоста вебхука"); }
        }
        if (addrs.Length == 0) throw new WebhookBlockedException("Не вдалося визначити IP-адресу хоста вебхука");
        if (addrs.Any(IsForbiddenAddress)) throw new WebhookBlockedException("Хост вебхука вказує на внутрішню або службову адресу — це заборонено");
        return addrs;
    }

    private static Task<IPAddress[]> DefaultResolver(string host, CancellationToken ct) => Dns.GetHostAddressesAsync(host, ct);

    /// <summary>Повна перевірка при збереженні налаштування: URL + DNS.</summary>
    public static async Task<string?> ValidateForSaveAsync(string? url, ReportWebhookOptions opt, CancellationToken ct = default,
        Func<string, CancellationToken, Task<IPAddress[]>>? resolver = null)
    {
        if (!TryValidateUrl(url, opt, out var uri, out var err)) return err;
        try { await ResolveAndCheckAsync(uri!.Host, resolver, ct); }
        catch (WebhookBlockedException ex) { return ex.Message; }
        return null;
    }

    /// <summary>
    /// Відправка JSON: повторна валідація безпосередньо перед відправкою, з'єднання на перевірену IP (DNS не резолвиться вдруге),
    /// редиректи вимкнено, таймаут, ліміт розміру відповіді. Повертає код статусу.
    /// </summary>
    public static async Task<int> PostJsonAsync(string? url, object body, ReportWebhookOptions opt, CancellationToken ct,
        Func<string, CancellationToken, Task<IPAddress[]>>? resolver = null)
    {
        if (!TryValidateUrl(url, opt, out var uri, out var err)) throw new WebhookBlockedException(err!);
        var addrs = await ResolveAndCheckAsync(uri!.Host, resolver, ct);
        var port = uri.Port;
        using var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            ConnectTimeout = TimeSpan.FromSeconds(Math.Min(opt.TimeoutSeconds, 10)),
            ConnectCallback = async (ctx, token) =>
            {
                // з'єднуємось лише на адреси, перевірені вище (SNI/Host лишаються з оригінального URL)
                Exception? last = null;
                foreach (var a in addrs)
                {
                    var socket = new Socket(a.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                    try { await socket.ConnectAsync(new IPEndPoint(a, port), token); return new NetworkStream(socket, ownsSocket: true); }
                    catch (Exception ex) { socket.Dispose(); last = ex; }
                }
                throw last ?? new HttpRequestException("Не вдалося з'єднатися");
            }
        };
        using var http = new HttpClient(handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(opt.TimeoutSeconds) };
        using var content = JsonContent.Create(body);
        using var req = new HttpRequestMessage(HttpMethod.Post, uri) { Content = content };
        using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        // читаємо відповідь не більше ліміту й відкидаємо
        await using var s = await resp.Content.ReadAsStreamAsync(ct);
        var buf = new byte[4096]; long total = 0; int n;
        while ((n = await s.ReadAsync(buf, ct)) > 0)
        {
            total += n;
            if (total > opt.MaxResponseBytes) throw new WebhookBlockedException("Відповідь вебхука перевищує дозволений розмір");
        }
        return (int)resp.StatusCode;
    }
}
