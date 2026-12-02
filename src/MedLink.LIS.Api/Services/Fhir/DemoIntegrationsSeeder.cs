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
}
