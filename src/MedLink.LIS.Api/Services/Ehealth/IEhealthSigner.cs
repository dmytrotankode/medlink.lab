using System.Collections.Concurrent;

namespace MedLink.LIS.Api.Services.Ehealth;

public static class EhealthKeySources
{
    public const string Workstation = "WORKSTATION", Cloud = "CLOUD", Diia = "DIIA";
    public static readonly string[] All = { Workstation, Cloud, Diia };

    public static string? Parse(string? value) => value?.Trim().ToUpperInvariant() switch
    {
        "WORKSTATION" or "KEP" or "TOKEN" or "FILE" => Workstation,
        "CLOUD" => Cloud,
        "DIIA" or "ДІЯ" => Diia,
        _ => null
    };

    public static string Label(string keySource) => keySource switch
    {
        Workstation => "Ключ на робочому місці (файл / токен)", Cloud => "Хмарний КЕП", Diia => "Дія.Підпис", _ => keySource
    };
}

public sealed record EhealthSignerContext(string EmployeeId, string? Drfo, string? Name);

public sealed record EhealthSignResult(string SignedData, string Profile, bool Simulated);

public sealed record EhealthSignItem(string Key, byte[] Content);

public sealed record EhealthSignedItem(string Key, string SignedData);

public enum EhealthSignSessionState { Completed, AwaitingUser, Failed, Expired }

public sealed record EhealthSignUserAction(string Kind, string? Url, string Hint);

public sealed record EhealthSignerCertificate(string? Drfo, string? Name, string? CertSerial, DateTime? ValidTo);

public sealed record EhealthSignSession(string ProviderSessionId, EhealthSignSessionState State, IReadOnlyList<EhealthSignedItem> Signed, EhealthSignUserAction? UserAction,
    DateTime? ExpiresAt, EhealthSignerCertificate? Certificate = null, string? Error = null, bool Simulated = false);

public interface IEhealthSigner
{
    string Name { get; }
    string KeySource => EhealthKeySources.Workstation;
    bool IsSimulated { get; }
    bool SupportsServerSide { get; }
    bool IsInteractive => false;

    Task<EhealthSignResult> SignAsync(byte[] content, EhealthSignerContext signer, CancellationToken ct = default);

    async Task<EhealthSignSession> BeginAsync(IReadOnlyList<EhealthSignItem> items, EhealthSignerContext signer, CancellationToken ct = default)
    {
        var signed = new List<EhealthSignedItem>();
        var simulated = false;
        foreach (var i in items)
        {
            var r = await SignAsync(i.Content, signer, ct);
            simulated |= r.Simulated;
            signed.Add(new EhealthSignedItem(i.Key, r.SignedData));
        }
        return new EhealthSignSession("local-" + Guid.NewGuid().ToString("N")[..12], EhealthSignSessionState.Completed, signed, null, null,
            new EhealthSignerCertificate(signer.Drfo, signer.Name, null, null), null, simulated);
    }

    Task<EhealthSignSession> GetSessionAsync(string providerSessionId, CancellationToken ct = default)
        => throw new EhealthException(404, "Сесію підпису не знайдено: цей спосіб підпису завершує сесію одразу", EhealthErrorKind.NotFound);
}


public sealed class EhealthMockSignSessions
{
    internal sealed class Entry
    {
        public string KeySource = "";
        public List<EhealthSignItem> Items = new();
        public EhealthSignerContext Signer = new("", null, null);
        public int PollsLeft;
        public DateTime ExpiresAt;
        public bool Rejected;
        public EhealthSignSession? Done;
    }

    internal ConcurrentDictionary<string, Entry> Sessions { get; } = new();

    public void Reject(string providerSessionId) { if (Sessions.TryGetValue(providerSessionId, out var e)) e.Rejected = true; }

    public void Expire(string providerSessionId) { if (Sessions.TryGetValue(providerSessionId, out var e)) e.ExpiresAt = DateTime.UtcNow.AddMinutes(-1); }
}

public sealed class MockEhealthSigner : IEhealthSigner
{
    private readonly EhealthMockSignSessions? _sessions;
    private readonly EhealthMockSignerOptions _o;

    public MockEhealthSigner() : this(EhealthKeySources.Workstation, null, new EhealthMockSignerOptions()) { }

    public MockEhealthSigner(string keySource, EhealthMockSignSessions? sessions, EhealthMockSignerOptions options)
    {
        KeySource = EhealthKeySources.Parse(keySource) ?? EhealthKeySources.Workstation; _sessions = sessions; _o = options;
    }

    public string Name => "MOCK";
    public string KeySource { get; }
    public bool IsSimulated => true;
    public bool SupportsServerSide => true;
    public bool IsInteractive => KeySource != EhealthKeySources.Workstation && _sessions != null;

    public Task<EhealthSignResult> SignAsync(byte[] content, EhealthSignerContext signer, CancellationToken ct = default)
        => Task.FromResult(new EhealthSignResult(EhealthMockSigner.Sign(content), CadesInspector.ProfileXLong, true));

    public Task<EhealthSignSession> BeginAsync(IReadOnlyList<EhealthSignItem> items, EhealthSignerContext signer, CancellationToken ct = default)
    {
        if (!IsInteractive)
        {
            var signed = items.Select(i => new EhealthSignedItem(i.Key, EhealthMockSigner.Sign(i.Content))).ToList();
            return Task.FromResult(new EhealthSignSession("mock-local-" + Guid.NewGuid().ToString("N")[..12], EhealthSignSessionState.Completed, signed, null, null,
                Cert(signer, KeySource), null, true));
        }
        var id = "mock-" + KeySource.ToLowerInvariant() + "-" + Guid.NewGuid().ToString("N")[..12];
        var e = new EhealthMockSignSessions.Entry
        {
            KeySource = KeySource, Items = items.ToList(), Signer = signer, PollsLeft = Math.Max(0, _o.ConfirmAfterPolls),
            ExpiresAt = DateTime.UtcNow.AddMinutes(Math.Max(1, _o.SessionMinutes))
        };
        _sessions!.Sessions[id] = e;
        return Task.FromResult(new EhealthSignSession(id, EhealthSignSessionState.AwaitingUser, Array.Empty<EhealthSignedItem>(), Action(id), e.ExpiresAt, null, null, true));
    }

    public Task<EhealthSignSession> GetSessionAsync(string providerSessionId, CancellationToken ct = default)
    {
        if (_sessions == null || !_sessions.Sessions.TryGetValue(providerSessionId, out var e))
            throw new EhealthException(404, "Сесію підпису не знайдено (імітація)", EhealthErrorKind.NotFound);
        lock (e)
        {
            if (e.Done != null) return Task.FromResult(e.Done);
            var cert = Cert(e.Signer, e.KeySource);
            if (e.Rejected)
                return Task.FromResult(e.Done = new EhealthSignSession(providerSessionId, EhealthSignSessionState.Failed, Array.Empty<EhealthSignedItem>(), null, e.ExpiresAt, cert, "Користувач відхилив підпис", true));
            if (DateTime.UtcNow > e.ExpiresAt)
                return Task.FromResult(e.Done = new EhealthSignSession(providerSessionId, EhealthSignSessionState.Expired, Array.Empty<EhealthSignedItem>(), null, e.ExpiresAt, cert, "Час на підтвердження підпису минув", true));
            if (e.PollsLeft > 0)
            {
                e.PollsLeft--;
                return Task.FromResult(new EhealthSignSession(providerSessionId, EhealthSignSessionState.AwaitingUser, Array.Empty<EhealthSignedItem>(), Action(providerSessionId), e.ExpiresAt, null, null, true));
            }
            var signed = e.Items.Select(i => new EhealthSignedItem(i.Key, EhealthMockSigner.Sign(i.Content))).ToList();
            return Task.FromResult(e.Done = new EhealthSignSession(providerSessionId, EhealthSignSessionState.Completed, signed, null, e.ExpiresAt, cert, null, true));
        }
    }

    private static EhealthSignerCertificate Cert(EhealthSignerContext s, string keySource) =>
        new(s.Drfo, s.Name, "DEMO-" + keySource + "-" + (s.Drfo is { Length: >= 4 } d ? d[^4..] : "0000"), DateTime.UtcNow.Date.AddYears(1));

    private EhealthSignUserAction Action(string id) => KeySource == EhealthKeySources.Diia
        ? new EhealthSignUserAction("QR", "https://diia.mock.invalid/sign?request=" + id, "Відскануйте QR-код у застосунку Дія та підтвердьте підпис (імітація)")
        : new EhealthSignUserAction("PUSH", null, "Підтвердіть підпис у застосунку хмарного КЕП (імітація)");
}


public sealed class KepLibraryEhealthSigner : IEhealthSigner
{
    public string Name => "KEP";
    public string KeySource => EhealthKeySources.Workstation;
    public bool IsSimulated => false;
    public bool SupportsServerSide => false;
    public Task<EhealthSignResult> SignAsync(byte[] content, EhealthSignerContext signer, CancellationToken ct = default)
        => throw new EhealthException(501, "Бібліотеку КЕП не підключено (TODO(KEP): KepLibraryEhealthSigner.SignAsync). Підпишіть пакет у браузері віджетом КЕП і передайте signedData.", EhealthErrorKind.Config);
}

public sealed class CloudKepEhealthSigner : IEhealthSigner
{
    public string Name => "CLOUD";
    public string KeySource => EhealthKeySources.Cloud;
    public bool IsSimulated => false;
    public bool SupportsServerSide => false;
    public bool IsInteractive => true;
    private static EhealthException NotConnected(string op) => new(501, $"Хмарний КЕП не підключено: {op} (TODO(KEP): CloudKepEhealthSigner)", EhealthErrorKind.Config);
    public Task<EhealthSignResult> SignAsync(byte[] content, EhealthSignerContext signer, CancellationToken ct = default) => throw NotConnected("підпис документа");
    public Task<EhealthSignSession> BeginAsync(IReadOnlyList<EhealthSignItem> items, EhealthSignerContext signer, CancellationToken ct = default) => throw NotConnected("створення сесії підпису");
    public Task<EhealthSignSession> GetSessionAsync(string providerSessionId, CancellationToken ct = default) => throw NotConnected("стан сесії підпису");
}

public sealed class DiiaEhealthSigner : IEhealthSigner
{
    public string Name => "DIIA";
    public string KeySource => EhealthKeySources.Diia;
    public bool IsSimulated => false;
    public bool SupportsServerSide => false;
    public bool IsInteractive => true;
    private static EhealthException NotConnected(string op) => new(501, $"Дія.Підпис не підключено: {op} (TODO(KEP): DiiaEhealthSigner)", EhealthErrorKind.Config);
    public Task<EhealthSignResult> SignAsync(byte[] content, EhealthSignerContext signer, CancellationToken ct = default) => throw NotConnected("підпис документа");
    public Task<EhealthSignSession> BeginAsync(IReadOnlyList<EhealthSignItem> items, EhealthSignerContext signer, CancellationToken ct = default) => throw NotConnected("створення запиту на підпис");
    public Task<EhealthSignSession> GetSessionAsync(string providerSessionId, CancellationToken ct = default) => throw NotConnected("стан запиту на підпис");
}


public sealed class EhealthSignerFactory
{
    private readonly EhealthOptions _o;
    private readonly EhealthMockSignSessions _mockSessions;
    public EhealthSignerFactory(EhealthOptions o, EhealthMockSignSessions mockSessions) { _o = o; _mockSessions = mockSessions; }

    /// <summary>
    /// Хмарний КЕП і Дія.Підпис не підключено: поза імітацією (Mock/Replay) їх немає в переліку, щоб користувач не обирав спосіб,
    /// який завершиться помилкою. Робочий спосіб — ключ на робочому місці (підпис у браузері).
    /// </summary>
    private bool Connected(string keySource) => _o.UseMockSigner || keySource == EhealthKeySources.Workstation;

    public string DefaultKeySource => EhealthKeySources.Parse(_o.Signer) is { } k && Connected(k) ? k : EhealthKeySources.Workstation;

    public IReadOnlyList<string> Available
    {
        get
        {
            var list = new List<string> { DefaultKeySource };
            var extra = _o.UseMockSigner && _o.SignerKeySources.Length == 0 ? EhealthKeySources.All : _o.SignerKeySources.Select(EhealthKeySources.Parse).OfType<string>();
            foreach (var k in extra) if (!list.Contains(k) && Connected(k)) list.Add(k);
            return list;
        }
    }

    public IEhealthSigner Resolve(string? keySource = null)
    {
        var k = string.IsNullOrWhiteSpace(keySource) ? DefaultKeySource : EhealthKeySources.Parse(keySource)
            ?? throw new EhealthException(400, $"Невідомий спосіб підпису «{keySource}»: очікується WORKSTATION, CLOUD або DIIA", EhealthErrorKind.Validation);
        if (!Available.Contains(k))
            throw new EhealthException(400, $"Спосіб підпису «{EhealthKeySources.Label(k)}» не увімкнено (Ehealth:SignerKeySources)", EhealthErrorKind.Validation);
        if (_o.UseMockSigner) return new MockEhealthSigner(k, _mockSessions, _o.MockSigner);
        return k switch
        {
            EhealthKeySources.Cloud => new CloudKepEhealthSigner(),
            EhealthKeySources.Diia => new DiiaEhealthSigner(),
            _ => new KepLibraryEhealthSigner()
        };
    }
}
