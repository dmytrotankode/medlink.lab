// Підтвердження лікарем прочитання повідомлення про критичний результат:
//  * за посиланням із листа / SMS / Telegram (підписаний код, без входу до ЛІС) — сторінка /critical-ack/{id};
//  * у ЛІС — дзвіночок у шапці показує лікарю (і ланкам ескалації) непідтверджені критичні результати.
// Підтвердження зупиняє ескалацію; час «результат → повідомлено → підтверджено» потрапляє в журнал і звіт.
using System.Security.Cryptography;
using System.Text;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Localization;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public static class CriticalAckLink
{
    private static string Secret(IConfiguration config) => config["Lab:VerifySecret"] is { Length: > 0 } s ? s : "medlink-lis";

    public static string Token(IConfiguration config, string alertId)
    {
        using var h = new HMACSHA256(Encoding.UTF8.GetBytes(Secret(config)));
        var mac = h.ComputeHash(Encoding.UTF8.GetBytes("critical-ack|" + alertId));
        return Convert.ToBase64String(mac, 0, 12).Replace('+', '-').Replace('/', '_');
    }

    public static bool Valid(IConfiguration config, string alertId, string? token)
    {
        if (string.IsNullOrWhiteSpace(alertId) || string.IsNullOrWhiteSpace(token)) return false;
        var expected = Encoding.ASCII.GetBytes(Token(config, alertId));
        var actual = Encoding.ASCII.GetBytes(token.Trim());
        return expected.Length == actual.Length && CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    /// <summary>Шлях сторінки підтвердження (до нього додається Lab:PublicBaseUrl).</summary>
    public static string Path(IConfiguration config, string alertId) => $"/critical-ack/{Uri.EscapeDataString(alertId)}?t={Token(config, alertId)}";
}

public sealed class CriticalAckService
{
    private readonly LisDbContext _db;
    private readonly IConfiguration _config;
    private readonly ICurrentEmployee _current;
    private readonly IRolePolicy _policy;
    private readonly TimeProvider _time;

    public CriticalAckService(LisDbContext db, IConfiguration config, ICurrentEmployee current, IRolePolicy policy, TimeProvider time)
    { _db = db; _config = config; _current = current; _policy = policy; _time = time; }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    private static bool Waiting(LabCriticalAlert a) => a.Status is CriticalAlertStatuses.Open or CriticalAlertStatuses.Escalated;

    private LisException BadLink() => new(404, ApiText.Text("CriticalAck.BadLink.Title"), ApiText.Text("CriticalAck.BadLink.Detail")) { Code = "CRITICAL_ACK_INVALID" };

    /// <summary>Організація, якій належить сповіщення (посилання відкривається без входу — перебираємо організації).</summary>
    private async Task<string?> TenantOfAsync(string alertId, CancellationToken ct)
    {
        var tenants = await _db.RunAsTenantEnumerationAsync(() => _db.Tenants.AsNoTracking().Select(t => t.Id).ToListAsync(ct), ct);
        foreach (var tenantId in tenants)
            if (await _db.RunAsTenantAsync(tenantId, () => _db.CriticalAlerts.AsNoTracking().AnyAsync(a => a.Id == alertId, ct), ct)) return tenantId;
        return null;
    }

    private async Task<object> ViewAsync(LabCriticalAlert a, CancellationToken ct)
    {
        var order = await _db.Orders.AsNoTracking().Where(o => o.Id == a.OrderId).Select(o => new { o.OrderNumber }).FirstOrDefaultAsync(ct);
        var test = await _db.Tests.AsNoTracking().Where(t => t.Code == a.TestCode).Select(t => new { t.Name, t.DecimalPlaces, t.Unit }).FirstOrDefaultAsync(ct);
        var result = await _db.Results.AsNoTracking().Where(r => r.Id == a.ResultId).Select(r => new { r.NumericValue, r.StringValue, r.Unit }).FirstOrDefaultAsync(ct);
        return new
        {
            a.Id, orderNumber = order?.OrderNumber, a.TestCode, testName = test?.Name ?? a.TestCode, a.Flag, a.Status, statusLabel = CriticalAlertStatuses.Label(a.Status),
            // значення критичного результату (сторінка підтвердження лікаря показує його, а не лише час)
            value = result == null ? null : DtoMapper.FormatValue(result.NumericValue, result.StringValue, test?.DecimalPlaces ?? 2), unit = result?.Unit ?? test?.Unit,
            a.DetectedAt, a.ResultAt, a.DoctorName, a.AcknowledgedAt, a.AckSource, acknowledged = !Waiting(a) && a.AcknowledgedAt != null,
            screen = CriticalAlertEngine.ScreenLink(a.ResultId)
        };
    }

    public async Task<object> LinkInfoAsync(string alertId, string? token, CancellationToken ct = default)
    {
        if (!CriticalAckLink.Valid(_config, alertId, token)) throw BadLink();
        var tenantId = await TenantOfAsync(alertId, ct) ?? throw BadLink();
        return await _db.RunAsTenantAsync(tenantId, async () =>
        {
            var a = await _db.CriticalAlerts.AsNoTracking().FirstAsync(x => x.Id == alertId, ct);
            return await ViewAsync(a, ct);
        }, ct);
    }

    /// <summary>Лікар підтвердив прочитання за посиланням із повідомлення.</summary>
    public async Task<object> AckByLinkAsync(string alertId, string? token, CancellationToken ct = default)
    {
        if (!CriticalAckLink.Valid(_config, alertId, token)) throw BadLink();
        var tenantId = await TenantOfAsync(alertId, ct) ?? throw BadLink();
        return await _db.RunAsTenantAsync(tenantId, async () =>
        {
            var a = await _db.CriticalAlerts.FirstAsync(x => x.Id == alertId, ct);
            if (Waiting(a)) Acknowledge(a, CriticalAckSources.Link, a.DoctorEmployeeId, a.DoctorName);
            await _db.SaveChangesAsync(ct);
            return await ViewAsync(a, ct);
        }, ct);
    }

    private static IQueryable<LabCriticalAlert> AddressedTo(IQueryable<LabCriticalAlert> q, string employeeId) =>
        q.Where(a => a.DoctorEmployeeId == employeeId || (a.EscalatedToIds != null && a.EscalatedToIds.Contains(employeeId)));

    /// <summary>Внутрішні сповіщення ЛІС: непідтверджені критичні результати, адресовані поточному співробітнику.</summary>
    public async Task<object> MineAsync(CancellationToken ct = default)
    {
        var me = _current.EmployeeId;
        if (string.IsNullOrEmpty(me)) return new { count = 0, items = Array.Empty<object>() };
        var rows = await AddressedTo(_db.CriticalAlerts.AsNoTracking(), me)
            .Where(a => a.Status == CriticalAlertStatuses.Open || a.Status == CriticalAlertStatuses.Escalated)
            .OrderByDescending(a => a.DetectedAt).Take(50).ToListAsync(ct);
        var items = new List<object>();
        foreach (var a in rows) items.Add(await ViewAsync(a, ct));
        return new { count = items.Count, items };
    }

    /// <summary>Підтвердження в ЛІС: адресат сповіщення або співробітник із правом обробки критичних результатів.</summary>
    public async Task<object> AckInLisAsync(string alertId, CancellationToken ct = default)
    {
        var a = await _db.CriticalAlerts.FirstOrDefaultAsync(x => x.Id == alertId, ct) ?? throw new NotFoundException(ApiText.Text("CriticalAck.NotFound"));
        var me = _current.EmployeeId;
        var addressed = !string.IsNullOrEmpty(me) && (a.DoctorEmployeeId == me || (a.EscalatedToIds ?? "").Split(',').Contains(me));
        if (!addressed) _policy.Require(nameof(ApplicationOperations.CriticalAlertsRun));
        if (Waiting(a)) Acknowledge(a, CriticalAckSources.Lis, me, _current.FullName);
        await _db.SaveChangesAsync(ct);
        return await ViewAsync(a, ct);
    }

    private void Acknowledge(LabCriticalAlert a, string source, string? byId, string? byName)
    {
        var now = Now;
        a.Status = CriticalAlertStatuses.Acknowledged; a.AcknowledgedAt = now; a.AckSource = source; a.AckById = byId; a.AckByName = byName; a.ModifiedOn = now;
        _db.AuditLog.Add(new LabAuditLog
        {
            UserId = string.IsNullOrEmpty(byId) ? MedLinkEnums.EmptyGuid : byId, UserName = byName ?? "", Action = "CRITICAL_ACK", Entity = "lab_critical_alert", EntityId = a.Id,
            AfterJson = System.Text.Json.JsonSerializer.Serialize(new { a.ResultId, a.OrderId, a.TestCode, a.Status, a.AckSource, minutes = Math.Max(0, (int)(now - a.DetectedAt).TotalMinutes) }),
            At = now
        });
    }
}
