// Вхід пацієнта до кабінету за одноразовим кодом: код надсилається на e-mail або SMS, вказані в картці пацієнта.
// Після введення коду пацієнт отримує посилання-доступ (як у сповіщенні) лише до своїх карток з цим контактом.
using System.Security.Cryptography;
using System.Text;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Localization;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Notifications;

public sealed class PortalCodeRequest { public string Contact { get; set; } = ""; }
public sealed class PortalVerifyRequest { public string Contact { get; set; } = ""; public string Code { get; set; } = ""; }

public sealed record PortalContact(string Channel, string Normalized, string Hash);

public sealed class PortalLoginService
{
    public const int CodeLength = 6, CodeMinutes = 10, ResendSeconds = 60, MaxCodesPerHour = 5, MaxAttempts = 5;

    private readonly LisDbContext _db;
    private readonly IConfiguration _config;
    private readonly Dictionary<string, INotifyChannelProvider> _providers;
    private readonly IAuditService _audit;
    private readonly TimeProvider _clock;
    private readonly ILogger<PortalLoginService> _log;

    public PortalLoginService(LisDbContext db, IConfiguration config, IEnumerable<INotifyChannelProvider> providers, IAuditService audit, TimeProvider clock, ILogger<PortalLoginService> log)
    {
        _db = db; _config = config; _audit = audit; _clock = clock; _log = log;
        _providers = providers.ToDictionary(p => p.Channel, StringComparer.OrdinalIgnoreCase);
    }

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    private bool Ready(string channel) => _providers.TryGetValue(channel, out var p) && p.IsConfigured;

    public object Options() => new { email = Ready(NotifyChannels.Email), phone = Ready(NotifyChannels.Sms) };

    /// <summary>Телефон порівнюється за останніми 9 цифрами (номер без коду країни), e-mail — без урахування регістру.</summary>
    public static PortalContact? ParseContact(string? raw)
    {
        var v = (raw ?? "").Trim();
        if (v.Length == 0 || v.Length > 129) return null;
        if (v.Contains('@'))
        {
            var email = v.ToLowerInvariant();
            var at = email.IndexOf('@');
            if (at < 1 || at == email.Length - 1 || email.Contains(' ')) return null;
            return new PortalContact(NotifyChannels.Email, email, Hash("email|" + email));
        }
        var digits = new string(v.Where(char.IsDigit).ToArray());
        if (digits.Length < 9 || digits.Length > 15 || v.Any(ch => char.IsLetter(ch))) return null;
        var key = digits[^9..];
        return new PortalContact(NotifyChannels.Sms, "+" + digits, Hash("phone|" + key));
    }

    public static bool Matches(PortalContact c, string? email, string? phone)
    {
        if (c.Channel == NotifyChannels.Email) return !string.IsNullOrWhiteSpace(email) && string.Equals(email.Trim(), c.Normalized, StringComparison.OrdinalIgnoreCase);
        var d = new string((phone ?? "").Where(char.IsDigit).ToArray());
        return d.Length >= 9 && Hash("phone|" + d[^9..]) == c.Hash;
    }

    private static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant();

    private string CodeHash(string contactHash, string code)
    {
        var secret = _config["Lab:VerifySecret"] is { Length: > 0 } s ? s : "medlink-lis";
        using var h = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        return Convert.ToHexString(h.ComputeHash(Encoding.UTF8.GetBytes("otp|" + contactHash + "|" + code))).ToLowerInvariant();
    }

    private static LisException Unavailable() =>
        new(503, ApiText.Text("PortalLogin.Unavailable.Title"), ApiText.Text("PortalLogin.Unavailable.Detail")) { Code = "PORTAL_LOGIN_UNAVAILABLE" };

    private static LisException BadCode(string detail) => new(400, ApiText.Text("PortalLogin.BadCode.Title"), detail) { Code = "PORTAL_CODE_INVALID" };

    /// <summary>Пацієнти з цим контактом по тенантах (лише активні картки).</summary>
    private async Task<List<(string TenantId, List<OrdPatient> Patients)>> FindAsync(PortalContact c, CancellationToken ct)
    {
        var tenants = await _db.RunAsTenantEnumerationAsync(() => _db.Tenants.AsNoTracking().Select(t => t.Id).ToListAsync(ct), ct);
        var result = new List<(string, List<OrdPatient>)>();
        foreach (var tenantId in tenants)
        {
            var found = await _db.RunAsTenantAsync(tenantId, () => InTenantAsync(c, ct), ct);
            if (found.Count > 0) result.Add((tenantId, found));
        }
        return result;
    }

    /// <summary>Картки поточного тенанта з цим контактом. Телефон звужується в БД за двома останніми цифрами, точний збіг — у пам'яті.</summary>
    private async Task<List<OrdPatient>> InTenantAsync(PortalContact c, CancellationToken ct)
    {
        var q = _db.Patients.AsNoTracking().Where(p => p.RecordState != RecordStates.Deleted);
        List<OrdPatient> candidates;
        if (c.Channel == NotifyChannels.Email)
            candidates = await q.Where(p => p.Email != null && p.Email.ToLower() == c.Normalized).ToListAsync(ct);
        else
        {
            var last2 = c.Normalized[^2..];
            candidates = await q.Where(p => p.Phone != null && p.Phone.EndsWith(last2)).ToListAsync(ct);
        }
        return candidates.Where(p => Matches(c, p.Email, p.Phone)).OrderBy(p => p.Caption).ToList();
    }

    public async Task<object> RequestCodeAsync(PortalCodeRequest req, CancellationToken ct = default)
    {
        var c = ParseContact(req.Contact) ?? throw ValidationException.Field("contact", ApiText.Text("PortalLogin.ContactRequired"));
        if (!Ready(c.Channel)) throw Unavailable();
        var now = Now;
        var masked = NotifyMask.Recipient(c.Channel, c.Normalized);
        var response = new { sent = true, channel = c.Channel, recipient = masked, resendAfterSeconds = ResendSeconds, expiresInSeconds = CodeMinutes * 60 };
        var matches = await FindAsync(c, ct);
        if (matches.Count == 0) return response;

        foreach (var (tenantId, _) in matches)
        {
            var recent = await _db.RunAsTenantAsync(tenantId, () => _db.PortalOtps.AsNoTracking().Where(o => o.ContactHash == c.Hash && o.CreatedOn > now.AddHours(-1)).Select(o => o.CreatedOn).ToListAsync(ct), ct);
            var last = recent.Count == 0 ? (DateTime?)null : recent.Max();
            if (last != null && last > now.AddSeconds(-ResendSeconds))
                throw new LisException(429, ApiText.Text("PortalLogin.Throttled.Title"), ApiText.Format("PortalLogin.Throttled.Wait", WaitSeconds(last.Value, now))) { Code = "PORTAL_CODE_THROTTLED" };
            if (recent.Count >= MaxCodesPerHour)
                throw new LisException(429, ApiText.Text("PortalLogin.Throttled.Title"), ApiText.Text("PortalLogin.Throttled.TooMany")) { Code = "PORTAL_CODE_THROTTLED" };
        }

        var code = RandomNumberGenerator.GetInt32(0, (int)Math.Pow(10, CodeLength)).ToString(new string('0', CodeLength));
        var codeHash = CodeHash(c.Hash, code);
        var ids = new List<(string Tenant, string Id)>();
        foreach (var (tenantId, _) in matches)
            await _db.RunAsTenantAsync(tenantId, async () =>
            {
                foreach (var old in await _db.PortalOtps.Where(o => o.ContactHash == c.Hash && o.ConsumedAt == null).ToListAsync(ct)) old.ConsumedAt = now;
                var row = new LabPortalOtp { ContactHash = c.Hash, CodeHash = codeHash, Channel = c.Channel, ExpiresAt = now.AddMinutes(CodeMinutes), CreatedOn = now };
                _db.PortalOtps.Add(row);
                await _db.SaveChangesAsync(ct);
                ids.Add((tenantId, row.Id));
            }, ct);

        var template = await _db.RunAsTenantAsync(matches[0].TenantId, () => NotifyTemplateService.ResolveAsync(_db, NotifyTemplates.PortalCode, c.Channel, ct), ct);
        var body = NotifyTemplates.Fill(template.Body, code: code);
        HtmlMailContent? html = null;
        if (c.Channel == NotifyChannels.Email)
        {
            var lab = await _db.RunAsTenantAsync(matches[0].TenantId, () => _db.LabSettingsAsync(), ct);
            html = NotifyEmailHtml.PortalCode(EmailBrand.From(lab), template.Body, template.Subject ?? "", body, code);
        }
        var result = await _providers[c.Channel].SendAsync(new NotifyMessage(ids[0].Id, c.Channel, c.Normalized, template.Subject ?? "", body, null, html), ct);
        if (!result.Ok)
        {
            _log.LogWarning("Portal login code was not sent ({Channel}): {Error}", c.Channel, result.Error);
            foreach (var (tenantId, id) in ids)
                await _db.RunAsTenantAsync(tenantId, () => _db.PortalOtps.Where(o => o.Id == id).ExecuteUpdateAsync(s => s.SetProperty(o => o.ConsumedAt, (DateTime?)now), ct), ct);
            throw new LisException(502, ApiText.Text("PortalLogin.NotSent.Title"), ApiText.Text("PortalLogin.NotSent.Detail")) { Code = "PORTAL_CODE_NOT_SENT" };
        }
        return response;
    }

    public async Task<object> VerifyAsync(PortalVerifyRequest req, CancellationToken ct = default)
    {
        var c = ParseContact(req.Contact) ?? throw ValidationException.Field("contact", ApiText.Text("PortalLogin.ContactRequired"));
        var code = new string((req.Code ?? "").Where(char.IsDigit).ToArray());
        if (code.Length != CodeLength) throw ValidationException.Field("code", ApiText.Text("PortalLogin.CodeFormat"));
        var now = Now;
        var tenants = await _db.RunAsTenantEnumerationAsync(() => _db.Tenants.AsNoTracking().Select(t => t.Id).ToListAsync(ct), ct);
        var live = new List<(string TenantId, LabPortalOtp Otp)>();
        foreach (var tenantId in tenants)
        {
            var otp = await _db.RunAsTenantAsync(tenantId, () => _db.PortalOtps.AsNoTracking().Where(o => o.ContactHash == c.Hash && o.ConsumedAt == null)
                .OrderByDescending(o => o.CreatedOn).FirstOrDefaultAsync(ct), ct);
            if (otp != null) live.Add((tenantId, otp));
        }
        if (live.Count == 0 || live.All(x => x.Otp.ExpiresAt < now)) throw BadCode(ApiText.Text("PortalLogin.BadCode.Expired"));
        if (live.Any(x => x.Otp.Attempts >= MaxAttempts)) throw BadCode(ApiText.Text("PortalLogin.BadCode.TooManyAttempts"));
        var hash = CodeHash(c.Hash, code);
        var ok = live.Where(x => x.Otp.ExpiresAt >= now && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(x.Otp.CodeHash), Encoding.ASCII.GetBytes(hash))).ToList();
        if (ok.Count == 0)
        {
            foreach (var (tenantId, otp) in live)
                await _db.RunAsTenantAsync(tenantId, () => _db.PortalOtps.Where(o => o.Id == otp.Id).ExecuteUpdateAsync(s => s.SetProperty(o => o.Attempts, o => o.Attempts + 1), ct), ct);
            throw BadCode(ApiText.Text("PortalLogin.BadCode.Wrong"));
        }

        var days = Math.Clamp(_config.GetValue<int?>("Lab:PortalSessionDays") ?? 1, 1, 30);
        var patients = new List<object>();
        foreach (var (tenantId, otp) in ok)
            await _db.RunAsTenantAsync(tenantId, async () =>
            {
                await _db.PortalOtps.Where(o => o.Id == otp.Id).ExecuteUpdateAsync(s => s.SetProperty(o => o.ConsumedAt, (DateTime?)now), ct);
                var cards = await InTenantAsync(c, ct);
                foreach (var p in cards)
                {
                    var token = PortalAccess.CreateToken(_config, p.Id, now, days);
                    patients.Add(new { patientId = p.Id, name = ShortName(p), birthYear = p.Birthday?.Year, access = token, expiresAt = PortalAccess.ExpiresAt(token) });
                }
                _audit.Log("PORTAL_LOGIN", "ord_patient", cards.FirstOrDefault()?.Id, null, new { channel = c.Channel, patients = cards.Count });
                await _db.SaveChangesAsync(ct);
            }, ct);
        if (patients.Count == 0) throw BadCode(ApiText.Text("PortalLogin.BadCode.Expired"));
        return new { patients };
    }

    private static int WaitSeconds(DateTime last, DateTime now) => Math.Max(1, (int)Math.Ceiling((last.AddSeconds(ResendSeconds) - now).TotalSeconds));

    private static string ShortName(OrdPatient p)
    {
        if (string.IsNullOrWhiteSpace(p.LastName)) return p.Caption ?? "";
        var initials = string.Concat(new[] { p.Name, p.MiddleName }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => " " + x!.Trim()[0] + "."));
        return p.LastName.Trim() + initials;
    }
}
