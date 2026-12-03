// Вихідні HTTP-виклики інтеграцій (rest-hook FHIR і вебхуки подій) із захистом від SSRF: перевірка ReportWebhookGuard, з'єднання лише на перевірену IP,
// без редиректів, таймаут і ліміт відповіді. Хости з Lab:Fhir:TrustedHosts (МІС у локальній мережі закладу) дозволено адміністратором явно.
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace MedLink.LIS.Api.Services.Fhir;

public sealed record IntegrationHttpResult(int Status, string? Error);

public sealed class IntegrationHttp
{
    private readonly ReportWebhookOptions _guard;
    private readonly FhirOptions _options;

    /// <summary>Приймач подій пісочниці МІС стенду ({Lab:StandConsole:SandboxUrl}/mis/hooks/…) — лише коли пульт показу ввімкнено.</summary>
    public const string SandboxHooksPath = "/mis/hooks/";
    private readonly Uri? _sandbox;

    public IntegrationHttp(IConfiguration cfg, FhirOptions options)
    {
        _options = options;
        var baseOpt = ReportWebhookOptions.From(cfg);
        _guard = new ReportWebhookOptions
        {
            AllowHttp = options.AllowHttp ?? baseOpt.AllowHttp, AllowedHosts = baseOpt.AllowedHosts, TimeoutSeconds = baseOpt.TimeoutSeconds, MaxResponseBytes = baseOpt.MaxResponseBytes
        };
        _sandbox = SandboxBase(cfg);
    }

    /// <summary>Адреса пісочниці зовнішніх систем стенду, якщо пульт показу ввімкнено (у робочій конфігурації — null).</summary>
    public static Uri? SandboxBase(IConfiguration cfg) =>
        cfg.GetValue<bool>("Lab:StandConsole:Enabled") && Uri.TryCreate(cfg["Lab:StandConsole:SandboxUrl"], UriKind.Absolute, out var s) && (s.Scheme == Uri.UriSchemeHttp || s.Scheme == Uri.UriSchemeHttps) ? s : null;

    private bool Trusted(string host) => _options.TrustedHosts.Count > 0 && ReportWebhookGuard.HostAllowed(host, _options.TrustedHosts);

    /// <summary>Лише приймач подій пісочниці стенду: та сама схема, хост і порт, шлях /mis/hooks/… (інші адреси localhost лишаються забороненими).</summary>
    private bool SandboxHook(Uri u) =>
        _sandbox != null && u.Scheme == _sandbox.Scheme && string.Equals(u.Host, _sandbox.Host, StringComparison.OrdinalIgnoreCase) && u.Port == _sandbox.Port
        && string.IsNullOrEmpty(u.UserInfo) && u.AbsolutePath.StartsWith(SandboxHooksPath, StringComparison.Ordinal) && !u.AbsolutePath.Contains("..", StringComparison.Ordinal);

    /// <summary>Перевірка адреси приймача при збереженні (синтаксис + DNS). null — адреса прийнятна.</summary>
    public async Task<string?> ValidateAsync(string? url, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u)) return "Вкажіть повну адресу (https://…)";
        if (SandboxHook(u)) return null;
        if (Trusted(u.Host))
        {
            if (u.Scheme == Uri.UriSchemeHttp && !_guard.AllowHttp) return "Дозволено лише https";
            if (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps) return "Дозволені лише схеми https та http";
            if (!string.IsNullOrEmpty(u.UserInfo)) return "Адреса не може містити логін або пароль";
            return null;
        }
        return await ReportWebhookGuard.ValidateForSaveAsync(url, _guard, ct);
    }

    private async Task<(Uri Uri, IPAddress[] Addrs)> ResolveAsync(string url, CancellationToken ct)
    {
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u)) throw new WebhookBlockedException("Некоректна адреса приймача");
        var sandboxHook = SandboxHook(u);
        if (sandboxHook || Trusted(u.Host))
        {
            if (!sandboxHook && u.Scheme == Uri.UriSchemeHttp && !_guard.AllowHttp) throw new WebhookBlockedException("Дозволено лише https");
            var host = u.Host.Trim('[', ']');
            var addrs = IPAddress.TryParse(host, out var lit) ? new[] { lit } : await Dns.GetHostAddressesAsync(host, ct);
            if (addrs.Length == 0) throw new WebhookBlockedException("Не вдалося визначити IP-адресу хоста");
            return (u, addrs);
        }
        if (!ReportWebhookGuard.TryValidateUrl(url, _guard, out var uri, out var err)) throw new WebhookBlockedException(err!);
        return (uri!, await ReportWebhookGuard.ResolveAndCheckAsync(uri!.Host, null, ct));
    }

    /// <summary>Відправка запиту; повертає код відповіді або помилку (мережа, таймаут, блокування адреси).</summary>
    public async Task<IntegrationHttpResult> SendAsync(HttpMethod method, string url, string? body, string? contentType, IEnumerable<KeyValuePair<string, string>> headers, CancellationToken ct)
    {
        try
        {
            var (uri, addrs) = await ResolveAsync(url, ct);
            var port = uri.Port;
            using var handler = new SocketsHttpHandler
            {
                AllowAutoRedirect = false, UseProxy = false, ConnectTimeout = TimeSpan.FromSeconds(Math.Min(_guard.TimeoutSeconds, 10)),
                ConnectCallback = async (_, token) =>
                {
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
            using var http = new HttpClient(handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(_guard.TimeoutSeconds) };
            using var req = new HttpRequestMessage(method, uri);
            if (body != null)
            {
                req.Content = new StringContent(body, Encoding.UTF8);
                req.Content.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse((contentType ?? "application/json") + "; charset=utf-8");
            }
            foreach (var h in headers) req.Headers.TryAddWithoutValidation(h.Key, h.Value);
            using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            await using var s = await resp.Content.ReadAsStreamAsync(ct);
            var buf = new byte[4096]; long total = 0; int n;
            while ((n = await s.ReadAsync(buf, ct)) > 0) { total += n; if (total > _guard.MaxResponseBytes) break; }
            var code = (int)resp.StatusCode;
            return new IntegrationHttpResult(code, resp.IsSuccessStatusCode ? null : $"Приймач повернув помилку {code}");
        }
        catch (WebhookBlockedException ex) { return new IntegrationHttpResult(-1, ex.Message); }   // заблоковано політикою — без повторів
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (TaskCanceledException) { return new IntegrationHttpResult(0, "Приймач не відповів вчасно"); }
        catch (Exception ex) { return new IntegrationHttpResult(0, "Приймач недоступний: " + (ex.Message.Length > 200 ? ex.Message[..200] : ex.Message)); }
    }

    public static bool Transient(IntegrationHttpResult r) => r.Status == 0 || r.Status is 408 or 425 or 429 || r.Status >= 500;
}
