// Прогресивна видача результатів пацієнту: тест відкривається одразу після верифікації (autoReleaseVerified секції),
// сповіщення — одне на замовлення за 10 хвилин (debounce). Портал бачить лише released тести + прогрес.
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class ProgressiveReleaseService
{
    public static readonly TimeSpan NotificationDebounce = TimeSpan.FromMinutes(10);
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ResultPublicationService _publication;

    public ProgressiveReleaseService(LisDbContext db, IAuditService audit, ResultPublicationService publication) { _db = db; _audit = audit; _publication = publication; }

    /// <summary>
    /// Викликається після VERIFIED/AUTO_VERIFIED. Без секції — автовидача увімкнена за замовчуванням.
    /// Назовні йде лише людський VERIFIED або AUTO_VERIFIED, отриманий в ефективному режимі FULL (verification_mode = AUTO_RULES).
    /// Критичне значення (рішення 2 наради з ХОКЛ): лікар-ініціатор у МІС отримує його одразу після верифікації, а кабінет пацієнта — лише після запису сповіщення.
    /// </summary>
    /// <param name="misAlreadySent">Значення вже передано в МІС під час верифікації (відкриття для пацієнта після запису сповіщення).</param>
    public async Task<bool> ReleaseVerifiedTestAsync(LabOrderTest test, LabOrder order, bool misAlreadySent = false)
    {
        if (test.ReleasedAt != null) return false;
        var result = test.Result;
        if (test.Status == OrderTestStatuses.AutoVerified && result?.VerificationMode != Core.Clinical.VerificationModes.AutoRules) return false;
        if (!await _publication.ProgressiveAllowedAsync()) return false;
        var sectionId = test.Test?.LabSectionId ?? await _db.Tests.AsNoTracking().Where(t => t.Id == test.TestId).Select(t => t.LabSectionId).FirstOrDefaultAsync();
        var autoRelease = true;
        if (sectionId != null)
        {
            var section = _db.Sections.Local.FirstOrDefault(s => s.Id == sectionId) ?? await _db.Sections.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sectionId);
            autoRelease = section?.AutoReleaseVerified ?? true;
        }
        if (!autoRelease) return false;
        if (result != null && Core.Clinical.ResultFlags.IsCritical(result.Flag) && !await HasConfirmedPanicCallAsync(_db, result.Id))
        {
            if (!misAlreadySent) await MisLabEvents.EmitResultValuesAsync(_db, order, new[] { test }, "VERIFIED");
            return false;
        }
        var now = DateTime.UtcNow;
        test.ReleasedAt = now;
        _audit.Log("TEST_RELEASED", "lab_order_test", test.Id, null, new { test.TestCode, releasedAt = now }, "Прогресивна видача результату пацієнту");
        if (!misAlreadySent) await MisLabEvents.EmitResultValuesAsync(_db, order, new[] { test }, "VERIFIED");
        // FR-GAP-004: анонімне замовлення і конфіденційний тест — без сповіщення пацієнту про готовність окремого результату
        if (!order.IsAnonymous && (await ConfidentialPolicy.ConfidentialOrderTestIdsAsync(_db, new[] { test })).Count == 0) await QueueNotificationAsync(order, test, now);
        return true;
    }

    /// <summary>
    /// Сповіщення про критичне значення записано: телефоном — з повторенням значення (read-back), іншим способом (особисто, МІС, у ЛІС…) — сам запис.
    /// </summary>
    public static Task<bool> HasConfirmedPanicCallAsync(LisDbContext db, string resultId) =>
        db.PanicCalls.AsNoTracking().AnyAsync(p => p.ResultId == resultId && p.RecordState != RecordStates.Deleted && (p.ReadbackConfirmed || p.Method != Core.Clinical.CriticalNoticeMethods.Phone));

    private async Task QueueNotificationAsync(LabOrder order, LabOrderTest test, DateTime now)
    {
        var since = now - NotificationDebounce;
        var recent = _db.Notifications.Local.Any(n => n.OrderId == order.Id && n.CreatedOn >= since && n.RecipientType == Notifications.NotifyRecipients.Patient)
                     || await _db.Notifications.AsNoTracking().AnyAsync(n => n.OrderId == order.Id && n.CreatedOn >= since && n.RecipientType == Notifications.NotifyRecipients.Patient);
        if (recent) return;
        var patient = order.Patient ?? await _db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == order.PatientId);
        await Notifications.NotifyQueue.EnqueueAsync(_db, order.PatientId, order.Id, Notifications.NotifyQueue.PreferredChannel(patient),
            Notifications.NotifyTemplates.ResultPartial, $"/portal/{order.PatientId}/orders/{order.Id}", $"result-partial:{order.Id}:{now.Ticks / NotificationDebounce.Ticks}", now);
    }

    // ------------------------------------------------------------------ portal projection
    public static object Progress(LabOrder order)
    {
        var tests = order.Tests.Where(t => t.Status != OrderTestStatuses.Rejected).ToList();
        var released = tests.Count(t => t.ReleasedAt != null);
        return new { totalTests = tests.Count, releasedTests = released, pendingTests = tests.Count - released, percent = tests.Count == 0 ? 0 : (int)Math.Round(100.0 * released / tests.Count) };
    }

    public static string PortalStatus(LabOrder order)
    {
        if (ResultPublicationService.IsPublished(order)) return "RELEASED";
        if (OrderStatuses.Terminal.Contains(order.Status)) return order.Status;
        var tests = order.Tests.Where(t => t.Status != OrderTestStatuses.Rejected).ToList();
        var released = tests.Count(t => t.ReleasedAt != null);
        if (released == 0) return order.Status is OrderStatuses.New or OrderStatuses.Collected ? "REGISTERED" : "IN_PROGRESS";
        return released == tests.Count ? "COMPLETED" : "PARTIALLY_COMPLETED";
    }

    /// <summary>
    /// Поетапна картина за підрозділами лабораторії (FR-PORT-024): скільки показників підрозділу видано, і хто ще виконує роботу.
    /// Однакова для кабінету пацієнта й порталу лікаря-замовника.
    /// </summary>
    public static List<SectionProgress> SectionsProgress(LabOrder order) => order.Tests.Where(t => t.Status != OrderTestStatuses.Rejected)
        .GroupBy(t => (Id: t.Test?.LabSectionId, Name: t.Test?.LabSection?.Name ?? (t.PerformerId != null ? "Зовнішня лабораторія" : "Лабораторія")))
        .Select(g =>
        {
            var total = g.Count(); var released = g.Count(t => t.ReleasedAt != null);
            var verified = g.Count(t => t.Status is OrderTestStatuses.Verified or OrderTestStatuses.AutoVerified);
            var stage = released == total ? "DONE" : verified == total ? "VERIFIED" : g.Any(t => t.Result != null) ? "IN_WORK" : "WAITING";
            return new SectionProgress(g.Key.Id, g.Key.Name, total, released, stage, released < total);
        }).OrderBy(x => x.StillWorking ? 0 : 1).ThenBy(x => x.Section).ToList();

    public sealed record SectionProgress(string? SectionId, string Section, int Total, int Released, string Stage, bool StillWorking);

    /// <param name="ready">Виробничий календар і часовий пояс закладу для обіцяного терміну (FR-GAP-053); без нього термін не показується.</param>
    /// <param name="revealConfidential">Показати значення конфіденційних тестів (портал партнера з дозволом платника AllowConfidentialPortal, FR-GAP-004).</param>
    public static object PortalOrder(LabOrder order, bool includeTests, ReadyDatePlanner.Context? ready = null, bool revealConfidential = false)
    {
        var sections = SectionsProgress(order);
        var releasedTests = order.Tests.Where(t => t.ReleasedAt != null && t.Status != OrderTestStatuses.Rejected).OrderBy(t => t.DisplayOrder).ToList();
        return new
        {
            id = order.Id, orderNumber = order.OrderNumber, orderDatetime = order.OrderDatetime, status = PortalStatus(order), labStatus = order.Status, isUrgentCito = order.IsUrgentCito,
            releasedAt = ResultPublicationService.IsPublished(order) ? order.ReleasedAt : null, progress = Progress(order),
            sections, workingSections = sections.Where(x => x.StillWorking).Select(x => x.Section),
            promisedReadyAt = ready?.Calendar == null || ResultPublicationService.IsPublished(order) || OrderStatuses.Terminal.Contains(order.Status) ? null : ready.Calendar.PromisedReadyAt(order, ready.Zone),
            profiles = order.Tests.Select(t => t.Profile?.Name).Where(n => n != null).Distinct(),
            // FR-GAP-004: конфіденційний результат у порталах не показується — лише «отримайте особисто»
            tests = includeTests ? releasedTests.Select(t => !revealConfidential && ConfidentialPolicy.IsConfidential(t, order) ? (object)new
            {
                t.Id, t.TestCode, t.TestName, status = t.Status, t.ReleasedAt, profile = t.Profile?.Name, value = ConfidentialPolicy.PatientMessage, isConfidential = true,
                unit = (string?)null, referenceDisplay = (string?)null, flag = (string?)null, isAbnormal = false, verifiedAt = t.Result?.VerifiedAt,
                refLow = (decimal?)null, refHigh = (decimal?)null, criticalLow = (decimal?)null, criticalHigh = (decimal?)null   // конфіденційний тест — без меж
            } : new
            {
                t.Id, t.TestCode, t.TestName, status = t.Status, t.ReleasedAt, profile = t.Profile?.Name,
                value = t.Result == null ? null : DtoMapper.FormatValue(t.Result.NumericValue, t.Result.StringValue, t.Test?.DecimalPlaces ?? 2),
                unit = t.Result?.Unit ?? t.Test?.Unit, referenceDisplay = t.Result?.ReferenceDisplay, flag = t.Result?.Flag, isAbnormal = Core.Clinical.ResultFlags.IsAbnormal(t.Result?.Flag),
                refLow = PortalBounds.For(t.Result).RefLow, refHigh = PortalBounds.For(t.Result).RefHigh, criticalLow = PortalBounds.For(t.Result).CriticalLow, criticalHigh = PortalBounds.For(t.Result).CriticalHigh,
                previousValue = t.Result?.PreviousValue, previousAt = t.Result?.PreviousAt, deltaPercent = t.Result?.DeltaPercent, comment = t.Result?.VerificationComment, reportText = t.Result?.ReportText, verifiedAt = t.Result?.VerifiedAt
            }) : null,
            pendingTests = includeTests ? order.Tests.Where(t => t.ReleasedAt == null && t.Status != OrderTestStatuses.Rejected).Select(t =>
            {
                // Межі норми й паніки віддаються і до видачі (зокрема критичного до read-back): це не значення. Конфіденційні й якісні — без меж.
                var hidden = !revealConfidential && ConfidentialPolicy.IsConfidential(t, order);
                var b = hidden ? PortalBoundsValues.None : PortalBounds.For(t.Result);
                var unit = hidden || t.Result?.NumericValue == null ? null : t.Result.Unit ?? t.Test?.Unit;
                return new { t.Id, t.TestCode, t.TestName, status = "PENDING", t.PlannedReadyAt, unit, refLow = b.RefLow, refHigh = b.RefHigh, criticalLow = b.CriticalLow, criticalHigh = b.CriticalHigh };
            }) : null
        };
    }
}
