// Згода пацієнта на передачу даних третім сторонам (FR-REF-005, FR-GAP-003): клініці-направнику, страховій, зовнішній лабораторії.
// Згода фіксується в замовленні (lab_order_consent; відкликання зберігає історію). Якщо в налаштуваннях клініки ввімкнено
// require_transfer_consent, передача без чинної згоди відхиляється 409 CONSENT_REQUIRED:
//   CLINIC — портал лікаря/клініки (картка замовлення, бланк); INSURER — рахунок страховій; EXTERNAL_LAB — реєстр send-out.
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class OrderConsentService
{
    private readonly LisDbContext _db;
    private readonly IRolePolicy _policy;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;

    public OrderConsentService(LisDbContext db, IRolePolicy policy, IAuditService audit, ICurrentEmployee current)
    {
        _db = db; _policy = policy; _audit = audit; _current = current;
    }

    /// <summary>Згоди з запиту створення замовлення (без збереження).</summary>
    public static void AddFromRequest(LisDbContext db, IRolePolicy policy, IAuditService audit, ICurrentEmployee current, LabOrder order, IReadOnlyCollection<OrderConsentRequest>? items)
    {
        if (items == null || items.Count == 0) return;
        policy.Require(nameof(ApplicationOperations.OrderConsentManage));
        foreach (var req in items) Add(db, audit, current, order, req);
    }

    private static LabOrderConsent Add(LisDbContext db, IAuditService audit, ICurrentEmployee current, LabOrder order, OrderConsentRequest req)
    {
        var kind = NormalizeKind(req.RecipientKind);
        var method = string.IsNullOrWhiteSpace(req.Method) ? ConsentMethods.Written : req.Method.Trim().ToUpperInvariant();
        if (!ConsentMethods.All.Contains(method)) throw ValidationException.Field("method", "Спосіб згоди: WRITTEN, ELECTRONIC або VERBAL");
        var c = new LabOrderConsent
        {
            OrderId = order.Id, RecipientKind = kind, RecipientName = Trim(req.RecipientName, 256), Granted = req.Granted, Method = method,
            DocumentRef = Trim(req.DocumentRef, 128), RecordedAt = DateTime.UtcNow, RecordedById = current.EmployeeId, TenantId = order.TenantId
        };
        db.OrderConsents.Add(c);
        audit.Log(req.Granted ? "CONSENT_GRANTED" : "CONSENT_REFUSED", "lab_order", order.Id, null, new { kind, c.RecipientName, method, c.DocumentRef });
        return c;
    }

    private static string NormalizeKind(string? value)
    {
        var kind = (value ?? "").Trim().ToUpperInvariant();
        if (!ConsentRecipients.All.Contains(kind)) throw ValidationException.Field("recipientKind", "Отримувач даних: CLINIC, INSURER або EXTERNAL_LAB");
        return kind;
    }

    public async Task<List<object>> ListAsync(string orderId)
    {
        if (!await _db.Orders.AnyAsync(o => o.Id == orderId)) throw NotFoundException.For("Замовлення", orderId);
        var rows = await _db.OrderConsents.AsNoTracking().Where(c => c.OrderId == orderId).OrderByDescending(c => c.RecordedAt).ToListAsync();
        return rows.Select(Dto).ToList();
    }

    public async Task<object> RecordAsync(string orderId, OrderConsentRequest req)
    {
        var order = await _db.Orders.FirstOrDefaultAsync(o => o.Id == orderId) ?? throw NotFoundException.For("Замовлення", orderId);
        // нова згода того ж виду замінює попередню чинну (попередня позначається відкликаною — історія зберігається)
        var kind = NormalizeKind(req.RecipientKind);
        foreach (var prev in await _db.OrderConsents.Where(c => c.OrderId == orderId && c.RecipientKind == kind && c.RevokedAt == null).ToListAsync())
        { prev.RevokedAt = DateTime.UtcNow; prev.RevokedById = _current.EmployeeId; }
        var c = Add(_db, _audit, _current, order, req);
        await _db.SaveChangesAsync();
        return Dto(c);
    }

    public async Task<object> RevokeAsync(string orderId, string consentId)
    {
        var c = await _db.OrderConsents.FirstOrDefaultAsync(x => x.Id == consentId && x.OrderId == orderId) ?? throw NotFoundException.For("Згода", consentId);
        if (c.RevokedAt != null) throw new ConflictException("Згоду вже відкликано");
        c.RevokedAt = DateTime.UtcNow; c.RevokedById = _current.EmployeeId;
        _audit.Log("CONSENT_REVOKED", "lab_order", orderId, new { c.RecipientKind, c.Granted }, null);
        await _db.SaveChangesAsync();
        return Dto(c);
    }

    /// <summary>Чи дозволена передача даних замовлення отримувачу виду <paramref name="kind"/>: налаштування не вимагає згоди або є чинна надана згода.</summary>
    public static async Task<bool> AllowsAsync(LisDbContext db, string orderId, string kind)
    {
        var required = await db.Settings.AsNoTracking().Select(s => s.RequireTransferConsent).FirstOrDefaultAsync();
        if (!required) return true;
        return await db.OrderConsents.AsNoTracking().AnyAsync(c => c.OrderId == orderId && c.RecipientKind == kind && c.Granted && c.RevokedAt == null);
    }

    /// <summary>409 CONSENT_REQUIRED, якщо передача без згоди заборонена налаштуванням.</summary>
    public static async Task EnsureAsync(LisDbContext db, string orderId, string orderNumber, string kind)
    {
        if (!await AllowsAsync(db, orderId, kind))
            throw new ConflictException($"Замовлення {orderNumber}: немає згоди пацієнта на передачу даних отримувачу «{ConsentRecipients.Label(kind)}» — зафіксуйте згоду в картці замовлення") { Code = "CONSENT_REQUIRED" };
    }

    private static object Dto(LabOrderConsent c) => new
    {
        c.Id, c.OrderId, c.RecipientKind, recipientLabel = ConsentRecipients.Label(c.RecipientKind), c.RecipientName, c.Granted, c.Method, c.DocumentRef,
        c.RecordedAt, c.RecordedById, c.RevokedAt, c.RevokedById, isActive = c.RevokedAt == null && c.Granted
    };

    private static string? Trim(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : (s.Trim().Length > max ? s.Trim()[..max] : s.Trim());
}
