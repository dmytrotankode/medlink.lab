// Демо-дані екрана «Інтеграції»: клієнти FHIR (ключі — лише хеш; робочий ключ видається кнопкою «Новий ключ»), вимкнені підписка FHIR
// і вебхуки подій (щоб фонова доставка не стукала на вигадані адреси). Один блок з маркером demo.integrations (ідемпотентно).
using System.Security.Cryptography;
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Seed;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Fhir;

public sealed class DemoIntegrationsSeeder
{
    public const string Marker = "demo.integrations";
    private readonly LisDbContext _db;
    public DemoIntegrationsSeeder(LisDbContext db) => _db = db;

    private static string Random(string prefix) => prefix + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public async Task SeedAsync()
    {
        if (await _db.SeedMarkers.AnyAsync(m => m.Code == SeedService.MarkerCode(Marker))) return;
        var now = DateTime.UtcNow;
        var clients = new[]
        {
            new LabFhirClient { Name = "МІС «Поліклініка №1»", Scope = FhirClientScopes.Own },
            new LabFhirClient { Name = "Регіональна МІС лікарні", Scope = FhirClientScopes.All },
            new LabFhirClient { Name = "МІС приватної клініки «Здоров'я»", Scope = FhirClientScopes.Own }
        };
        foreach (var c in clients)
        {
            _db.FhirClients.Add(c);
            var key = Random(FhirAccessService.KeyPrefix);
            _db.PartnerAccesses.Add(new LabPartnerAccess
            {
                Kind = PartnerKinds.Fhir, SubjectId = c.Id, SubjectName = c.Name, IssuedTo = c.Name,
                KeyHash = PartnerPortalService.Hash(key), KeyHint = key[^4..], ExpiresAt = now.Date.AddDays(366)
            });
        }
        _db.FhirSubscriptions.Add(new LabFhirSubscription
        {
            ClientId = clients[1].Id, Criteria = "DiagnosticReport?status=final,corrected", Reason = "Готові бланки в МІС лікарні",
            Endpoint = "https://mis.likarnia.example.ua/fhir", Payload = "application/fhir+json", HeadersJson = "[]", Status = FhirSubscriptionStatuses.Off, CursorAt = now
        });
        _db.FhirSubscriptions.Add(new LabFhirSubscription
        {
            ClientId = clients[0].Id, Criteria = "DiagnosticReport?status=partial,final", Reason = "Результати для сімейних лікарів",
            Endpoint = "https://mis.poliklinika1.example.ua/fhir/notify", HeadersJson = "[]", Status = FhirSubscriptionStatuses.Off, CursorAt = now
        });
        void Hook(string name, string url, params string[] events)
        {
            var secret = Random("whs_");
            _db.WebhookSubscriptions.Add(new LabWebhookSubscription
            {
                Name = name, Url = url, EventsJson = JsonSerializer.Serialize(events), Secret = secret, SecretHint = secret[^4..], IsActive = false, CursorAt = now
            });
        }
        Hook("МІС «Поліклініка №1» — статуси замовлень", "https://mis.poliklinika1.example.ua/lis/events", "RECEIVED", "COLLECTED", "IN_PROGRESS", "COMPLETED", "CANCELLED");
        Hook("Чергова служба — критичні результати", "https://alerts.likarnia.example.ua/lis/critical", "CRITICAL_RESULT", "SAMPLE_REJECTED");
        Hook("Регіональна МІС — результати", "https://mis.likarnia.example.ua/lis/results", "RESULT_PRELIMINARY", "RESULT_FINAL", "RESULT_CORRECTED", "RESULT_ANNULLED");
        _db.SeedMarkers.Add(new LabSeedMarker { Code = SeedService.MarkerCode(Marker), Note = "Демо-дані екрана «Інтеграції»", AppliedOn = now });
        await _db.SaveChangesAsync();
    }

    /// <summary>Вигадані адреси демо-даних (домен example.ua) — на стенді їх замінює приймач подій пісочниці МІС.</summary>
    public const string DemoDomain = ".example.ua";

    /// <summary>
    /// Стенд (П12 сухого прогону 03.12): вебхуки й підписки FHIR демо-даних із вигаданими адресами переводяться на приймач подій пісочниці МІС
    /// ({sandbox}/mis/hooks/…), тож «Надіслати тестову подію» і «Перевірити» доставляються. Стан (вимкнено/увімкнено) не змінюється. Повертає кількість змінених.
    /// </summary>
    public static async Task<int> PointToSandboxAsync(LisDbContext db, Uri sandbox)
    {
        var root = sandbox.GetLeftPart(UriPartial.Authority).TrimEnd('/');
        string? Target(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || !u.Host.EndsWith(DemoDomain, StringComparison.OrdinalIgnoreCase)) return null;
            var host = u.Host[..^DemoDomain.Length].Replace('.', '-');
            var last = u.Segments.Length > 1 ? u.Segments[^1].Trim('/') : "events";
            return $"{root}{IntegrationHttp.SandboxHooksPath}{host}-{last}".ToLowerInvariant();
        }
        var changed = 0;
        foreach (var w in await db.WebhookSubscriptions.Where(w => w.RecordState != RecordStates.Deleted).ToListAsync())
            if (Target(w.Url) is { } t) { w.Url = t; w.LastError = null; changed++; }
        foreach (var s in await db.FhirSubscriptions.ToListAsync())
            if (Target(s.Endpoint) is { } t) { s.Endpoint = t; changed++; }
        if (changed > 0) await db.SaveChangesAsync();
        return changed;
    }
}
