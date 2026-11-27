using System.Security.Cryptography;
using Core.ThirdParty.Redis;
using MedLink.LIS.Api.Configuration;
using MedLink.LIS.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MedLink.LIS.Api.Controllers.adm;

/// <summary>
/// Тестовий вхід демо-стенду без сервера ідентифікації MedLink. Видає reference-токен так само, як identity-server evomis
/// (ключі Redis <c>IDS:TOKEN_BY_HASH:*</c> / <c>IDS:ACTIVE_TOKEN:*</c>), тому далі працює звичайний ланцюжок:
/// RedisActiveTokenAuthenticationHandler → /api/account/try-authenticate → профіль безпеки.
/// Вимкнено, якщо не задано <c>Stand:LoginEnabled=true</c> (404); на продуктиві не вмикати.
/// </summary>
[ApiController]
[Route("api/stand")]
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class StandAuthController : ControllerBase
{
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromHours(12);
    private readonly LisDbContext _db;
    private readonly IConfiguration _cfg;
    private readonly HybridTokenAuthOptions _options;

    // Redis береться лише всередині увімкненого входу: провайдер підключається при створенні, а вимкненому стенду Redis не потрібен.
    public StandAuthController(LisDbContext db, IConfiguration cfg, IOptions<HybridTokenAuthOptions> options)
    {
        _db = db; _cfg = cfg; _options = options.Value;
    }

    private bool Enabled => _cfg.GetValue<bool>("Stand:LoginEnabled");

    /// <summary>Співробітники лабораторії всіх організацій (для сторінки входу стенду).</summary>
    [HttpGet("users")]
    public async Task<IActionResult> UsersAsync(CancellationToken ct)
    {
        if (!Enabled) return NotFound();
        var tenants = await _db.RunAsTenantEnumerationAsync(() => _db.Tenants.AsNoTracking().Select(t => new { t.Id, t.Name }).ToListAsync(ct), ct);
        var result = new List<object>();
        foreach (var tenant in tenants)
        {
            var rows = await _db.RunAsTenantAsync(tenant.Id, async () =>
            {
                var employees = await _db.Employees.AsNoTracking().Include(e => e.LabSettings)
                    .Where(e => e.LabSettings != null && e.LabSettings.IsActive).ToListAsync(ct);
                var personIds = employees.Select(e => e.PersonId).ToList();
                var persons = await _db.Persons.AsNoTracking().Where(p => personIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
                return employees.Select(e =>
                {
                    persons.TryGetValue(e.PersonId, out var p);
                    var name = p == null ? e.Caption : string.Join(" ", new[] { p.LastName, p.Name, p.MiddleName }.Where(s => !string.IsNullOrWhiteSpace(s)));
                    return (object)new { employeeId = e.Id, name, roles = e.LabRoles, tenant = tenant.Name };
                }).ToList();
            }, ct);
            result.AddRange(rows);
        }
        return Ok(result);
    }

    public sealed record StandLoginRequest(string? EmployeeId);

    /// <summary>Видає токен співробітнику; якщо в особи ще немає ідентифікатора користувача, його буде створено.</summary>
    [HttpPost("login")]
    public async Task<IActionResult> LoginAsync([FromBody] StandLoginRequest request, CancellationToken ct)
    {
        if (!Enabled) return NotFound();
        if (string.IsNullOrWhiteSpace(request.EmployeeId)) return NotFound(new { title = "Співробітника не знайдено" });
        var tenants = await _db.RunAsTenantEnumerationAsync(() => _db.Tenants.AsNoTracking().Select(t => t.Id).ToListAsync(ct), ct);
        string? subject = null;
        foreach (var tenantId in tenants)
        {
            subject = await _db.RunAsTenantAsync(tenantId, async () =>
            {
                var employee = await _db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == request.EmployeeId, ct);
                if (employee == null) return null;
                var person = await _db.Persons.FirstOrDefaultAsync(p => p.Id == employee.PersonId, ct);
                if (person == null) return null;
                if (string.IsNullOrEmpty(person.UserId))
                {
                    person.UserId = Guid.NewGuid().ToString();
                    await _db.SaveChangesAsync(ct);
                }
                return person.UserId;
            }, ct);
            if (subject != null) break;
        }
        if (subject == null) return NotFound(new { title = "Співробітника не знайдено" });

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var hash = ActiveTokenHashHelper.Compute(token)!;
        var redis = HttpContext.RequestServices.GetRequiredService<IRedisDatabaseProvider>().Database;
        await redis.StringSetAsync(RedisActiveTokenValidator.BuildTokenByHashKey(_options, hash), subject, TokenLifetime);
        await redis.StringSetAsync(RedisActiveTokenValidator.BuildActiveTokenKey(_options, subject), hash, TokenLifetime);
        return Ok(new
        {
            access_token = token,
            token_type = "Bearer",
            expires_at = DateTimeOffset.UtcNow.Add(TokenLifetime).ToUnixTimeSeconds(),
            sub = subject
        });
    }
}
