namespace MedLink.LIS.Api.Infrastructure;

public sealed record ConfigWarning(string Code, string Message);

public static class StartupConfigCheck
{
    private static readonly string[] Placeholders = { "change-me", "changeme", "secret", "password", "test", "default", "example" };

    public static List<ConfigWarning> Evaluate(IConfiguration config, IHostEnvironment env)
    {
        var list = new List<ConfigWarning>();
        if (env.IsDevelopment()) return list;

        var secret = config["Lab:VerifySecret"];
        if (string.IsNullOrWhiteSpace(secret) || secret.Length < 16 || Placeholders.Any(p => secret.Contains(p, StringComparison.OrdinalIgnoreCase)))
            list.Add(new("VERIFY_SECRET", "Lab:VerifySecret порожній, короткий або є заглушкою: підписи перевірки бланків (QR) можна підробити. Задайте випадковий секрет довжиною від 32 символів у змінній середовища Lab__VerifySecret."));

        var url = config["Lab:PublicBaseUrl"];
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var u) || u.IsLoopback || u.Host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase))
            list.Add(new("PUBLIC_BASE_URL", "Lab:PublicBaseUrl не задано або вказує на localhost: QR-коди бланків і посилання в сповіщеннях пацієнтам не відкриються. Вкажіть публічну адресу системи."));
        else if (u.Scheme != Uri.UriSchemeHttps)
            list.Add(new("PUBLIC_BASE_URL_HTTP", "Lab:PublicBaseUrl використовує HTTP без шифрування: посилання на результати пацієнтів передаватимуться відкрито."));

        list.AddRange(EvaluateIdentity(config));

        var origins = config.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
        if (config.GetValue<bool>("Cors:AllowAnyOrigin") || origins.Contains("*"))
            list.Add(new("CORS_ANY_ORIGIN", "Cors:AllowAnyOrigin увімкнено або Cors:AllowedOrigins містить «*»: API приймає запити з браузера з будь-якого сайту. Перелічіть лише адреси МІС/ЛІС (Cors__AllowedOrigins__0=https://…)."));
        return list;
    }

    public static List<ConfigWarning> EvaluateIdentity(IConfiguration config)
    {
        var list = new List<ConfigWarning>();
        var authority = config["Identity:Authority"];
        if (string.IsNullOrWhiteSpace(authority))
            list.Add(new("OIDC_AUTHORITY", "Identity:Authority не задано: токени неможливо перевірити, усі запити до API отримуватимуть 401."));
        else if (!authority.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            list.Add(new("OIDC_AUTHORITY_HTTP", "Identity:Authority вказує не на HTTPS: ключі підпису токенів завантажуються без шифрування."));
        if (string.IsNullOrWhiteSpace(config["Identity:JwtBearerAudience"]))
            list.Add(new("OIDC_AUDIENCE", "Identity:JwtBearerAudience не задано: очікується IdentityApiScope;MisApiScope, інакше токени з audience відхиляються."));
        return list;
    }

    public static void LogWarnings(ILogger logger, IReadOnlyCollection<ConfigWarning> warnings)
    {
        if (warnings.Count == 0) return;
        logger.LogWarning("!!! НЕБЕЗПЕЧНА КОНФІГУРАЦІЯ ВИРОБНИЧОГО СЕРЕДОВИЩА: {Count} попереджень. Система працює, але це потрібно виправити.", warnings.Count);
        foreach (var w in warnings) logger.LogWarning("!!! [{Code}] {Message}", w.Code, w.Message);
    }
}
