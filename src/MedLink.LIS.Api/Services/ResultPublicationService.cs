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

    public static void ResetOnReopen(LabOrder order)
    {
        order.PublishPending = false; order.PublishedAt = null;
        // Повернення в роботу відкликає результати від пацієнта: тести знову відкриються при наступній видачі (PublishAsync) або верифікації.
        foreach (var t in order.Tests) t.ReleasedAt = null;
    }

    private async Task PublishAsync(LabOrder order, DateTime now, string trigger, string mode)
    {
        order.PublishPending = false;
        order.PublishedAt = now;
        var opened = new List<string>();
        var openedTests = new List<LabOrderTest>();
        foreach (var t in order.Tests.Where(t => t.ReleasedAt == null && OrderTestStatuses.VerifiedAny.Contains(t.Status)))
        {
            t.ReleasedAt = now;
            opened.Add(t.TestCode); openedTests.Add(t);
        }
        await MisLabEvents.EmitResultValuesAsync(_db, order, openedTests, trigger);
        // FR-GAP-004: анонімне замовлення або лише конфіденційні тести — автоматичної розсилки немає, видача особисто
        var active = order.Tests.Where(t => t.Status != OrderTestStatuses.Rejected).ToList();
        var confidentialIds = await ConfidentialPolicy.ConfidentialOrderTestIdsAsync(_db, active);
        var notify = !order.IsAnonymous && active.Any(t => !confidentialIds.Contains(t.Id));
        if (notify)
        {
            var patient = order.Patient ?? await _db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == order.PatientId);
            await Notifications.NotifyQueue.EnqueueAsync(_db, order.PatientId, order.Id, Notifications.NotifyQueue.PreferredChannel(patient),
                Notifications.NotifyTemplates.ResultReady, $"/portal/{order.PatientId}/orders/{order.Id}", $"result-ready:{order.Id}", now);
            foreach (var messenger in await Notifications.NotifyQueue.MessengerChannelsAsync(_db, order.PatientId))
                await Notifications.NotifyQueue.EnqueueAsync(_db, order.PatientId, order.Id, messenger,
                    Notifications.NotifyTemplates.ResultReady, $"/portal/{order.PatientId}/orders/{order.Id}", $"result-ready:{order.Id}:{messenger}", now);
        }
        else if (!order.IsAnonymous && active.Count > 0)
        {
            // FR-GAP-004.4: лише конфіденційні тести — за налаштуванням «зверніться до лікаря» (без посилання на результати) або нічого
            var notice = await _db.Settings.AsNoTracking().Select(s => s.ConfidentialPatientNotice).FirstOrDefaultAsync();
            if (notice == Notifications.NotifyTemplates.ContactDoctor)
            {
                var patient = order.Patient ?? await _db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == order.PatientId);
                await Notifications.NotifyQueue.EnqueueAsync(_db, order.PatientId, order.Id, Notifications.NotifyQueue.PreferredChannel(patient),
                    Notifications.NotifyTemplates.ContactDoctor, "", $"contact-doctor:{order.Id}", now);
            }
        }
        _audit.Log("RESULT_PUBLISHED", "lab_order", order.Id, null, new { order.OrderNumber, trigger, mode, openedTests = opened, patientNotified = notify }, "Результат опубліковано пацієнту");
    }
}
