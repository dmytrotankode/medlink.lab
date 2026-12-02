namespace MedLink.LIS.Api.Services.Ehealth;

public sealed class EhealthLiveOptions
{
    public EhealthOperationFlags Operations { get; set; } = new();
}

public sealed class EhealthOperationFlags
{
    public bool SearchRead { get; set; }
    public bool Use { get; set; }
    public bool Complete { get; set; }
    public bool SubmitDr { get; set; }
    public bool CancelDr { get; set; }
    public bool Specimen { get; set; }
    public bool Equipment { get; set; }
    /// <summary>Створення персони (пацієнта) в ЄСОЗ через MedLink (пакет 3.6): у контракті проксі не підтверджено, тож вимкнено за замовчуванням.</summary>
    public bool Person { get; set; }

    public bool IsEnabled(EhealthOperation op) => op switch
    {
        EhealthOperation.SearchRead => SearchRead, EhealthOperation.Use => Use, EhealthOperation.Complete => Complete, EhealthOperation.SubmitDr => SubmitDr,
        EhealthOperation.CancelDr => CancelDr, EhealthOperation.Specimen => Specimen, EhealthOperation.Equipment => Equipment, EhealthOperation.Person => Person, _ => false
    };
}

public sealed class EhealthProxyOptions
{
    public string? BaseUrl { get; set; }
    public string Role { get; set; } = "DOCTOR";
    public string? AuthPortalUrl { get; set; }
    public string? RedirectUri { get; set; }
    public string? ReturnBaseUrl { get; set; }
    public bool IsReorganized { get; set; }
    public string? ServiceUserId { get; set; }
    public EhealthOperationFlags Operations { get; set; } = new();
}

public sealed class EhealthMedLinkSdkOptions
{
    public string? BaseUrl { get; set; }
    public string? UserId { get; set; }
    public string? AuthPortalUrl { get; set; }
    public string? RedirectUri { get; set; }
    public string? ReturnBaseUrl { get; set; }
    public EhealthOperationFlags Operations { get; set; } = new();
}

public sealed class EhealthHttpOptions
{
    public int TimeoutSeconds { get; set; } = 30;
    public int MaxRetries { get; set; } = 2;
    public int RetryBaseDelayMs { get; set; } = 500;
    public int SyncJobWaitSeconds { get; set; } = 10;
    public int[] SyncJobPollDelaysMs { get; set; } = Array.Empty<int>();
}

public sealed class EhealthOutboxOptions
{
    public bool? WorkerEnabled { get; set; }
    public int PollIntervalSeconds { get; set; } = 5;
    public int MaxParallel { get; set; } = 4;
    public int MaxAttempts { get; set; } = 8;
    public int BackoffBaseSeconds { get; set; } = 30;
    public int BackoffMaxSeconds { get; set; } = 1800;
    public double BackoffJitter { get; set; } = 0.1;
    public int SendingTimeoutMinutes { get; set; } = 5;
    public int JobDeadlineHours { get; set; } = 24;
    public int[] PollDelaysSeconds { get; set; } = { 2, 5, 10, 30 };
    public int PollMaxSeconds { get; set; } = 120;
}

public sealed class EhealthReplayOptions
{
    public string? FixturesPath { get; set; }
}

public sealed class EhealthMockOptions
{
    public int JobPendingPolls { get; set; } = 1;
    public bool SeedFromMirror { get; set; } = true;
    public bool RequireSession { get; set; }
}

public sealed class EhealthMockSignerOptions
{
    public int ConfirmAfterPolls { get; set; } = 1;
    public int SessionMinutes { get; set; } = 10;
}

public sealed class EhealthOptions
{
    public string Mode { get; set; } = EhealthModes.Mock;
    public string? Provider { get; set; }
    public EhealthMedLinkSdkOptions MedLink { get; set; } = new();
    public string? Signer { get; set; }
    /// <summary>Імітація підпису — лише в режимах Mock/Replay (Simulated), незалежно від Ehealth:Signer.</summary>
    public bool UseMockSigner => Simulated && (string.IsNullOrWhiteSpace(Signer) || string.Equals(Signer, "Mock", StringComparison.OrdinalIgnoreCase));
    public string[] SignerKeySources { get; set; } = Array.Empty<string>();
    public EhealthMockSignerOptions MockSigner { get; set; } = new();
    public Dictionary<string, string> Employees { get; set; } = new();
    public Dictionary<string, string> SpecimenTypes { get; set; } = new();
    public string BaseUrl { get; set; } = "https://api.ehealth.gov.ua/api/";
    public string? AccessToken { get; set; }
    public string? ApiKey { get; set; }
    public string? CustomPsk { get; set; }
    public EhealthProxyOptions Proxy { get; set; } = new();
    public int PageSize { get; set; } = 50;

    public string? DivisionId { get; set; }
    public string? DefaultEmployeeId { get; set; }
    public string DiagnosticReportCategoryCode { get; set; } = "laboratory_procedure";
    public bool UseWithoutProgram { get; set; }

    public EhealthLiveOptions Live { get; set; } = new();
    public EhealthHttpOptions Http { get; set; } = new();
    public EhealthOutboxOptions Outbox { get; set; } = new();
    public EhealthReplayOptions Replay { get; set; } = new();
    public EhealthMockOptions Mock { get; set; } = new();

    public string EffectiveMode
    {
        get
        {
            if (string.Equals(Provider, EhealthModes.Mock, StringComparison.OrdinalIgnoreCase)) return EhealthModes.Mock;
            if (string.Equals(Provider, EhealthModes.Replay, StringComparison.OrdinalIgnoreCase)) return EhealthModes.Replay;
            if (string.Equals(Provider, EhealthModes.MedLinkSdk, StringComparison.OrdinalIgnoreCase)) return EhealthModes.MedLinkSdk;
            if (string.Equals(Provider, EhealthModes.MedLinkQueue, StringComparison.OrdinalIgnoreCase)) return EhealthModes.MedLinkQueue;
            return Mode;
        }
    }

    public bool IsLive => string.Equals(EffectiveMode, EhealthModes.Live, StringComparison.OrdinalIgnoreCase);
    public bool IsProxy => string.Equals(EffectiveMode, EhealthModes.MedLinkProxy, StringComparison.OrdinalIgnoreCase);
    public bool IsReplay => string.Equals(EffectiveMode, EhealthModes.Replay, StringComparison.OrdinalIgnoreCase);
    public bool IsSdk => string.Equals(EffectiveMode, EhealthModes.MedLinkSdk, StringComparison.OrdinalIgnoreCase);
    /// <summary>Передача пакетів шлюзу MedLink через чергу ehe_outbox: ЛІС не робить HTTP-викликів ЄСОЗ.</summary>
    public bool IsQueue => string.Equals(EffectiveMode, EhealthModes.MedLinkQueue, StringComparison.OrdinalIgnoreCase);
    public bool IsMock => !IsLive && !IsProxy && !IsReplay && !IsSdk && !IsQueue;
    public bool Simulated => IsMock || IsReplay;
    public bool IsReal => IsLive || IsProxy || IsSdk;
    public bool UsesProxyContract => !IsLive;
    public string ModeName => IsQueue ? "MEDLINK_QUEUE" : IsLive ? "LIVE" : IsProxy ? "PROXY" : IsSdk ? "MEDLINK" : IsReplay ? "REPLAY" : "MOCK";

    public EhealthOperationFlags Operations => IsSdk ? MedLink.Operations : IsProxy ? Proxy.Operations : Live.Operations;

    public string? ServiceUserIdValue => IsSdk ? MedLink.UserId : Proxy.ServiceUserId;

    public string? LoginPageUrl => IsSdk ? MedLink.AuthPortalUrl : Proxy.AuthPortalUrl;

    public string? RegisteredRedirectUri => IsSdk ? MedLink.RedirectUri : Proxy.RedirectUri;

    public string? ReturnBaseUrl => IsSdk ? MedLink.ReturnBaseUrl : Proxy.ReturnBaseUrl;

    public string? ServiceBaseUrl => IsSdk ? MedLink.BaseUrl : IsProxy ? Proxy.BaseUrl : null;

    public bool LoginConfigured => Simulated || ((IsProxy || IsSdk) && !string.IsNullOrWhiteSpace(ServiceBaseUrl) && !string.IsNullOrWhiteSpace(LoginPageUrl));

    public bool IsAllowed(EhealthOperation op) => IsQueue ? QueueOperations.Contains(op) : !IsReal || Operations.IsEnabled(op);

    /// <summary>Операції, які в режимі черги виконує шлюз MedLink. Пошук, створення персони, довідники в ЛІС у цьому режимі недоступні.</summary>
    public static readonly EhealthOperation[] QueueOperations = { EhealthOperation.SubmitDr, EhealthOperation.CancelDr, EhealthOperation.Complete, EhealthOperation.Specimen };
}
