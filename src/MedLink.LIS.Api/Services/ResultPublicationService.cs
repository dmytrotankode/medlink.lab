using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public static class ResultPublishModes
{
    public const string Released = "RELEASED";
    public const string Signed = "SIGNED";
    public static readonly string[] All = { Released, Signed };

    public static string Normalize(string value)
    {
        var v = (value ?? "").Trim().ToUpperInvariant();
        return v switch
        {
            Released or "ВИКОНАНО" => Released,
            Signed or "ПІДПИСАНО" => Signed,
            _ => throw ValidationException.Field("resultPublishOn", "Момент публікації результату пацієнту: RELEASED (виконано) або SIGNED (підписано)")
        };
    }
}

public sealed class ResultPublicationService
{
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;

    public ResultPublicationService(LisDbContext db, IAuditService audit) { _db = db; _audit = audit; }

    public async Task<string> ModeAsync()
    {
        var mode = await _db.Settings.AsNoTracking().Select(s => s.ResultPublishOn).FirstOrDefaultAsync();
        return mode == ResultPublishModes.Signed ? ResultPublishModes.Signed : ResultPublishModes.Released;
    }

    public async Task<bool> ProgressiveAllowedAsync() =>
        await ModeAsync() == ResultPublishModes.Released && await _db.Settings.AsNoTracking().Select(s => (bool?)s.ProgressiveRelease).FirstOrDefaultAsync() != false;

    public static bool HasEhealthCode(LabOrder o) =>
        o.Items.Any(i => i.InterventionCode != null) || o.Tests.Any(t => t.Profile?.EhealthServiceCatalogServiceId != null) || o.EhealthReferralId != null;

    public static bool IsPublished(LabOrder o) => o.Status == OrderStatuses.Released && !o.PublishPending;

    public async Task<bool> OnReleasedAsync(LabOrder order, DateTime now)
    {
        var mode = await ModeAsync();
        if (mode == ResultPublishModes.Signed && HasEhealthCode(order))
        {
            order.PublishPending = true;
            _audit.Log("RESULT_PUBLISH_DEFERRED", "lab_order", order.Id, null, new { order.OrderNumber, mode }, "Публікацію пацієнту відкладено до підпису звіту КЕП");
            return false;
        }
        await PublishAsync(order, now, ResultPublishModes.Released, mode);
        return true;
    }

    public async Task<bool> OnSignedAsync(LabOrder order, DateTime now)
    {
        if (order.Status != OrderStatuses.Released || !order.PublishPending) return false;
        await PublishAsync(order, now, ResultPublishModes.Signed, await ModeAsync());
        return true;
    }

    public static void ResetOnReopen(LabOrder order) { order.PublishPending = false; order.PublishedAt = null; }

    private async Task PublishAsync(LabOrder order, DateTime now, string trigger, string mode)
    {
        order.PublishPending = false;
        order.PublishedAt = now;
        var opened = new List<string>();
        foreach (var t in order.Tests.Where(t => t.ReleasedAt == null && OrderTestStatuses.VerifiedAny.Contains(t.Status)))
        {
            t.ReleasedAt = now;
            opened.Add(t.TestCode);
        }
        var patient = order.Patient ?? await _db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == order.PatientId);
        _db.Notifications.Add(new LabPatientNotification
        {
            PatientId = order.PatientId, OrderId = order.Id, Channel = !string.IsNullOrWhiteSpace(patient?.Email) ? "EMAIL" : "SMS", Status = "QUEUED",
            Payload = $"Результати дослідження №{order.OrderNumber} готові. Перегляд: /portal/{order.PatientId}/orders/{order.Id}"
        });
        _audit.Log("RESULT_PUBLISHED", "lab_order", order.Id, null, new { order.OrderNumber, trigger, mode, openedTests = opened }, "Результат опубліковано пацієнту");
    }
}
