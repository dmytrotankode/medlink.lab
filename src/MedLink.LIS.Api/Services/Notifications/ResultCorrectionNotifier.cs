using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Notifications;

/// <summary>
/// Виправлений бланк (версія &gt; 1, AMENDED): сповіщення пацієнту RESULT_CORRECTED і подія вебхука RESULT_CORRECTED для замовлень з МІС.
/// Один раз на факт (ключ order+version), без значень у тексті; не для анонімних замовлень і замовлень з конфіденційними показниками.
/// Згода (SubscribedToNotifications) перевіряється відправником, як для RESULT_READY.
/// </summary>
public static class ResultCorrectionNotifier
{
    public static async Task OnAmendedAsync(LisDbContext db, IConfiguration config, LabOrder order, int version, string? reason, DateTime now)
    {
        if (version < 2) return;
        // Подія вебхука без значень лише коли значення результатів вимкнено: інакше RESULT_CORRECTED зі значеннями видає MisLabEvents (одна подія на факт).
        if (config.GetValue<bool>("Lab:MedLink:Enabled") && !MisEventGate.ValuesOn(config))
            MisReferralService.EmitFor(db, order, MisEvents.ResultCorrected, new { order.OrderNumber, reportVersion = version, correctedAt = now, reason });
        if (order.IsAnonymous) return;
        var tests = await db.OrderTests.AsNoTracking().Where(t => t.OrderId == order.Id).ToListAsync();
        if ((await ConfidentialPolicy.ConfidentialOrderTestIdsAsync(db, tests)).Count > 0) return;
        var since = now - ProgressiveReleaseService.NotificationDebounce;
        var recent = db.Notifications.Local.Any(n => n.OrderId == order.Id && n.TemplateCode == NotifyTemplates.ResultCorrected && n.CreatedOn >= since)
                     || await db.Notifications.AsNoTracking().AnyAsync(n => n.OrderId == order.Id && n.TemplateCode == NotifyTemplates.ResultCorrected && n.CreatedOn >= since);
        if (recent) return;
        var patient = await db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == order.PatientId);
        await NotifyQueue.EnqueueAsync(db, order.PatientId, order.Id, NotifyQueue.PreferredChannel(patient), NotifyTemplates.ResultCorrected,
            $"/portal/{order.PatientId}/orders/{order.Id}", $"result-corrected:{order.Id}:{version}", now);
    }
}
