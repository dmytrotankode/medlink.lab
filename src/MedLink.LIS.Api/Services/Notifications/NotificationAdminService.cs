using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Notifications;

public sealed class NotificationAdminService
{
    private readonly LisDbContext _db;
    private readonly MisDeliveryOptions _misOptions;
    private readonly IAuditService _audit;

    public NotificationAdminService(LisDbContext db, MisDeliveryOptions misOptions, IAuditService audit)
    { _db = db; _misOptions = misOptions; _audit = audit; }

    public async Task<object> MisListAsync(string? status, string? eventName, string? search, DateTime? from, DateTime? to, PagingQuery paging)
    {
        var q = _db.MisEvents.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(e => e.Status == status);
        if (!string.IsNullOrWhiteSpace(eventName)) q = q.Where(e => e.Event == eventName);
        if (from != null) q = q.Where(e => e.At >= from);
        if (to != null) q = q.Where(e => e.At < to.Value.Date.AddDays(1));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            var orderIds = _db.Orders.AsNoTracking().Where(o => o.OrderNumber.Contains(s)).Select(o => o.Id);
            q = q.Where(e => (e.OrderId != null && orderIds.Contains(e.OrderId)) || (e.MisReferralId != null && e.MisReferralId.Contains(s)));
        }
        var total = await q.CountAsync();
        var page = paging.SafePage; var size = paging.SafePageSize;
        var rows = await q.OrderByDescending(e => e.At).Skip((page - 1) * size).Take(size).ToListAsync();
        var oids = rows.Where(r => r.OrderId != null).Select(r => r.OrderId!).Distinct().ToList();
        var numbers = await _db.Orders.AsNoTracking().Where(o => oids.Contains(o.Id)).Select(o => new { o.Id, o.OrderNumber }).ToDictionaryAsync(x => x.Id, x => x.OrderNumber);
        return new
        {
            items = rows.Select(e => new
            {
                e.Id, e.OrderId, orderNumber = e.OrderId != null ? numbers.GetValueOrDefault(e.OrderId) : null, e.MisReferralId, e.Event, eventLabel = MisEvents.Label(e.Event),
                e.Status, statusLabel = MisDeliveryStatuses.Label(e.Status), e.Attempts, e.NextAttemptAt, e.DeliveredAt, e.HttpStatus, e.LastError, e.At,
                canRetry = MisDeliveryStatuses.CanRetry(e.Status) && (e.Status != MisDeliveryStatuses.NotConfigured || _misOptions.IsConfigured)
            }),
            total, page, pageSize = size
        };
    }

    public async Task<object> MisStatusAsync()
    {
        var byStatus = await _db.MisEvents.AsNoTracking().GroupBy(e => e.Status).Select(g => new { status = g.Key, count = g.Count() }).ToListAsync();
        var dict = byStatus.ToDictionary(x => x.status, x => x.count);
        string? host = null;
        if (_misOptions.HasValidUrl) host = new Uri(_misOptions.Url!).Authority;
        var state = _misOptions.IsConfigured ? "READY" : "NOT_CONFIGURED";
        return new
        {
            mode = _misOptions.IsWebhook ? "Webhook" : "Disabled", configured = _misOptions.IsConfigured, state,
            stateLabel = state == "READY" ? "Доставка працює" : "Доставку подій у МІС не налаштовано",
            host, signed = !string.IsNullOrWhiteSpace(_misOptions.Secret),
            configKeys = _misOptions.IsConfigured ? Array.Empty<string>() : new[] { "MisDelivery:Mode", "MisDelivery:Url", "MisDelivery:Secret" },
            total = dict.Values.Sum(), byStatus = MisDeliveryStatuses.All.Select(s => new { status = s, label = MisDeliveryStatuses.Label(s), count = dict.GetValueOrDefault(s) })
        };
    }

    public async Task<object> MisRetryAsync(string id)
    {
        var row = await _db.MisEvents.FirstOrDefaultAsync(e => e.Id == id) ?? throw new NotFoundException("Подію не знайдено");
        if (!MisDeliveryStatuses.CanRetry(row.Status)) throw new ConflictException($"Повторити можна лише події зі статусом «Помилка» або «Не налаштовано» (зараз: «{MisDeliveryStatuses.Label(row.Status)}»)");
        var now = DateTime.UtcNow;
        row.Status = MisDeliveryStatuses.Queued; row.Attempts = 0; row.NextAttemptAt = now; row.LastError = null; row.UpdatedAt = now;
        _audit.Log("MIS_EVENT_RETRY", "lab_mis_event_log", row.Id, null, new { row.Event });
        await _db.SaveChangesAsync();
        return new { row.Id, row.Status, statusLabel = MisDeliveryStatuses.Label(row.Status) };
    }
}
