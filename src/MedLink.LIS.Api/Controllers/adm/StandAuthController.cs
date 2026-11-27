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
/// Test sign-in of a demo stand without the MedLink identity server. Issues a reference token the same way the evomis
/// identity-server does (Redis keys <c>IDS:TOKEN_BY_HASH:*</c> / <c>IDS:ACTIVE_TOKEN:*</c>), so the regular chain runs after it:
/// RedisActiveTokenAuthenticationHandler → /api/account/try-authenticate → security profile.
/// Off unless <c>Stand:LoginEnabled=true</c> (404); never enable it in production.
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

    // Redis is resolved only inside an enabled login: the provider connects when created, and a disabled stand must not need Redis.
    public StandAuthController(LisDbContext db, IConfiguration cfg, IOptions<HybridTokenAuthOptions> options)
    {
        _db = db; _cfg = cfg; _options = options.Value;
    }

    private bool Enabled => _cfg.GetValue<bool>("Stand:LoginEnabled");

    /// <summary>Lab employees of every tenant (for the stand sign-in page).</summary>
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

    /// <summary>Issues a token for the employee; the person gets an identity user id if it has none yet.</summary>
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
