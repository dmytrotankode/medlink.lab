// Проєкція замовлення для застосунку/кабінету пацієнта (етап A інтеграції з PIS): адитивні поля поверх ProgressiveReleaseService.PortalOrder.
// Поле status не змінюється; нові поля — stage, часи переходів, ознака критичного (без значення), версія й виправлення бланка, анульовані показники.
using System.Text.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public static class PatientPortalStages
{
    public const string Ordered = "ORDERED", Collected = "COLLECTED", InProgress = "IN_PROGRESS", Partial = "PARTIAL", Ready = "READY", Cancelled = "CANCELLED", Rejected = "REJECTED";
}

/// <summary>Дані з БД для одного замовлення: версії бланка та тести з критичним сповіщенням.</summary>
public sealed record PortalOrderExtras(int? ReportVersion, DateTime? CorrectedAt, int CorrectionCount, bool HasCritical, DateTime? ReopenedAt = null);

public static class PatientPortalProjection
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Етап для застосунку: ORDERED → COLLECTED → IN_PROGRESS → PARTIAL → READY (або CANCELLED/REJECTED). READY — лише після повної видачі (status RELEASED).</summary>
    public static string Stage(LabOrder order)
    {
        if (order.Status == OrderStatuses.Cancelled) return PatientPortalStages.Cancelled;
        if (order.Status == OrderStatuses.Rejected) return PatientPortalStages.Rejected;
        if (ResultPublicationService.IsPublished(order)) return PatientPortalStages.Ready;
        if (order.Tests.Any(t => t.ReleasedAt != null && t.Status != OrderTestStatuses.Rejected)) return PatientPortalStages.Partial;
        return order.Status switch
        {
            OrderStatuses.New => PatientPortalStages.Ordered,
            OrderStatuses.Collected or OrderStatuses.InTransit => PatientPortalStages.Collected,
            _ => PatientPortalStages.InProgress
        };
    }

    public static DateTime? CollectedAt(LabOrder order) => order.Samples.Where(s => s.CollectedAt != null).Select(s => s.CollectedAt).Min();

    /// <summary>Момент останньої зміни, видимої пацієнту (з наявних полів: аудит-колонки замовлення й тестів, час видачі, версії бланка).</summary>
    public static DateTime StatusChangedAt(LabOrder order, PortalOrderExtras? x)
    {
        var m = order.CreatedOn;
        void Up(DateTime? d) { if (d != null && d > m) m = d.Value; }
        Up(order.ModifiedOn); Up(order.CompletedAt); Up(order.PublishedAt); Up(order.ReleasedAt); Up(CollectedAt(order)); Up(x?.CorrectedAt);
        foreach (var t in order.Tests) { Up(t.ModifiedOn); Up(t.ReleasedAt); Up(t.Result?.AnnulledAt); }
        return m;
    }

    public static async Task<Dictionary<string, PortalOrderExtras>> LoadExtrasAsync(LisDbContext db, IReadOnlyCollection<LabOrder> orders)
    {
        var ids = orders.Select(o => o.Id).ToList();
        if (ids.Count == 0) return new();
        var archive = await db.ReportArchive.AsNoTracking().Where(a => ids.Contains(a.OrderId) && a.RecordState != RecordStates.Deleted)
            .Select(a => new { a.OrderId, a.VersionNo, a.Kind, a.CreatedOn }).ToListAsync();
        var alerts = await db.CriticalAlerts.AsNoTracking().Where(c => ids.Contains(c.OrderId)).Select(c => new { c.OrderId, c.OrderTestId }).ToListAsync();
        // reopenedAt — час останнього REOPEN замовлення з журналу аудиту (історія, не обнуляється після повторної видачі); один запит на сторінку
        var reopens = await db.AuditLog.AsNoTracking().Where(a => a.Entity == "lab_order" && a.Action == "REOPEN" && a.EntityId != null && ids.Contains(a.EntityId))
            .GroupBy(a => a.EntityId!).Select(g => new { Id = g.Key, At = g.Max(a => a.At) }).ToDictionaryAsync(g => g.Id, g => g.At);
        var result = new Dictionary<string, PortalOrderExtras>();
        foreach (var o in orders)
        {
            var arch = archive.Where(a => a.OrderId == o.Id).ToList();
            var published = ResultPublicationService.IsPublished(o);
            int? version = arch.Count > 0 ? arch.Max(a => a.VersionNo) : published ? 1 : null;
            var amended = arch.Where(a => a.Kind == "AMENDED").ToList();
            // критичне — лише прапорець за наявними сповіщеннями; тести анульовані, відхилені й конфіденційні не враховуються
            var visible = o.Tests.Where(t => t.Status != OrderTestStatuses.Rejected && !ConfidentialPolicy.IsConfidential(t, o)).Select(t => t.Id).ToHashSet();
            var hasCritical = alerts.Any(a => a.OrderId == o.Id && visible.Contains(a.OrderTestId));
            result[o.Id] = new PortalOrderExtras(version, amended.Count == 0 ? null : amended.Max(a => a.CreatedOn), amended.Count, hasCritical, reopens.TryGetValue(o.Id, out var ro) ? ro : null);
        }
        return result;
    }

    public static JsonObject Project(LabOrder order, bool includeTests, ReadyDatePlanner.Context? ready, PortalOrderExtras? x, string? reportUrl)
    {
        var node = JsonSerializer.SerializeToNode(ProgressiveReleaseService.PortalOrder(order, includeTests, ready), Json)!.AsObject();
        var anyReleased = order.Tests.Any(t => t.ReleasedAt != null && t.Status != OrderTestStatuses.Rejected);
        node["stage"] = Stage(order);
        node["collectedAt"] = Node(CollectedAt(order));
        node["completedAt"] = Node(order.CompletedAt);
        node["publishedAt"] = Node(ResultPublicationService.IsPublished(order) ? order.PublishedAt ?? order.ReleasedAt : null);
        node["statusChangedAt"] = Node(StatusChangedAt(order, x));
        node["hasCritical"] = x?.HasCritical ?? false;
        node["reportVersion"] = x?.ReportVersion;
        node["correctedAt"] = Node(x?.CorrectedAt);
        node["reopenedAt"] = Node(x?.ReopenedAt);
        node["correctionCount"] = x?.CorrectionCount ?? 0;
        // анульовані показники — без значень; конфіденційні не показуються
        node["annulledTests"] = new JsonArray(order.Tests.Where(t => t.Status == OrderTestStatuses.Rejected && t.Result?.AnnulledAt != null && !ConfidentialPolicy.IsConfidential(t, order))
            .OrderBy(t => t.Result!.AnnulledAt).Select(t => (JsonNode)new JsonObject
            {
                ["testCode"] = t.TestCode, ["testName"] = t.TestName, ["reason"] = t.Result!.AnnulReason, ["annulledAt"] = Node(t.Result.AnnulledAt)
            }).ToArray());
        node["reportUrl"] = anyReleased ? reportUrl : null;
        return node;
    }

    private static JsonNode? Node(DateTime? d) => d == null ? null : JsonSerializer.SerializeToNode(d.Value, Json);
}
