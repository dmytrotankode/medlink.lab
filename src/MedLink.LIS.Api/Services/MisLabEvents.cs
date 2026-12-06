// Події ЛІС → МІС для лабораторних замовлень (FR-MIS-040…045): значення результатів, виправлення, критичне значення з дзвінком,
// відбракована проба, «Виконується», зміна довідника. Усе через ту саму чергу lab_mis_event_log (підпис HMAC, Idempotency-Key = id події).
// ВИМКНЕНО ЗА ЗАМОВЧУВАННЯМ: події створюються лише за Lab:MedLink:Enabled=true, значення результатів — ще й за Lab:MedLink:ResultValues:Enabled=true.
// Наявні події (RECEIVED, RESULT_READY, COMPLETED, CRITICAL_RESULT стаціонару, RESULT_ANNULLED…) і їхні тіла не змінюються.
using System.Security.Cryptography;
using System.Text;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

/// <summary>Перемикачі подій МІС. Усе false, поки не налаштовано.</summary>
public static class MisEventGate
{
    public const string SchemaVersion = "1";
    /// <summary>Міст до МІС увімкнено: дозволяє нові події (COLLECTED, IN_PROGRESS, SAMPLE_REJECTED, CRITICAL_RESULT з дзвінком, DICTIONARY_CHANGED).</summary>
    public static bool On(IConfiguration? c) => c?.GetValue<bool>("Lab:MedLink:Enabled") == true;
    /// <summary>Значення показників у подіях RESULT_VALUES / RESULT_CORRECTED (потрібен і Lab:MedLink:Enabled).</summary>
    public static bool ValuesOn(IConfiguration? c) => On(c) && c!.GetValue<bool>("Lab:MedLink:ResultValues:Enabled");
    /// <summary>Конфіденційні показники з дозволом передачі назовні (ConfidentialExternalAllowed) — лише за явним прапорцем; типово не передаються.</summary>
    public static bool ConfidentialExternal(IConfiguration? c) => c?.GetValue<bool>("Lab:MedLink:ResultValues:AllowConfidentialExternal") == true;
}

public static class MisLabEvents
{
    private static string Iso(DateTime? d) => d == null ? "" : DateTime.SpecifyKind(d.Value, DateTimeKind.Utc).ToString("o");

    private static bool Delivered(LisDbContext db, string orderId, string ev, string marker) =>
        db.ChangeTracker.Entries<LabMisEventLog>().Any(e => e.Entity.OrderId == orderId && e.Entity.Event == ev && e.Entity.Payload != null && e.Entity.Payload.Contains(marker))
        || db.MisEvents.AsNoTracking().Any(e => e.OrderId == orderId && e.Event == ev && e.Payload!.Contains(marker));

    private static async Task<List<string>> PayloadsAsync(LisDbContext db, string orderId, params string[] events)
    {
        var list = db.ChangeTracker.Entries<LabMisEventLog>().Where(e => e.Entity.OrderId == orderId && events.Contains(e.Entity.Event) && e.Entity.Payload != null).Select(e => e.Entity.Payload!).ToList();
        list.AddRange(await db.MisEvents.AsNoTracking().Where(e => e.OrderId == orderId && events.Contains(e.Event) && e.Payload != null).Select(e => e.Payload!).ToListAsync());
        return list;
    }

    // ------------------------------------------------------------------ FR-MIS-040/041: значення результатів
    /// <summary>
    /// Подія RESULT_VALUES (перша передача показника) або RESULT_CORRECTED (показник уже передавався) з ЗНАЧЕННЯМИ для лабораторного замовлення МІС.
    /// Потрапляють лише верифіковані й видані (released) показники з результатом; не анульовані; конфіденційні — ні (крім дозволених прапорцем);
    /// критичні — лише після дзвінка з підтвердженим read-back. Часткова видача — окрема подія на готові показники.
    /// Ідемпотентність: ключ (замовлення, версія бланка, набір показників з версіями/значеннями/прапорцями) у тілі події.
    /// </summary>
    public static async Task EmitResultValuesAsync(LisDbContext db, LabOrder order, IEnumerable<LabOrderTest> candidates, string trigger)
    {
        var cfg = db.Configuration;
        if (!MisEventGate.ValuesOn(cfg) || order.MisReferralId == null || order.IsAnonymous || order.Status == OrderStatuses.Cancelled) return;
        var ids = candidates.Select(t => t.Id).Distinct().ToList();
        if (ids.Count == 0) return;
        var tests = await db.OrderTests.Include(t => t.Test).Include(t => t.Profile).Include(t => t.Result).Where(t => ids.Contains(t.Id)).ToListAsync();
        var resultIds = tests.Where(t => t.Result != null).Select(t => t.Result!.Id).ToList();
        var calls = resultIds.Count == 0 ? new() : await db.PanicCalls.AsNoTracking().Where(p => resultIds.Contains(p.ResultId) && p.RecordState != RecordStates.Deleted && p.ReadbackConfirmed).ToListAsync();
        var allowConf = MisEventGate.ConfidentialExternal(cfg);

        var sendable = new List<LabOrderTest>();
        var withheldConfidential = 0;
        foreach (var t in tests.OrderBy(t => t.DisplayOrder))
        {
            var r = t.Result;
            if (r == null || t.ReleasedAt == null || !OrderTestStatuses.VerifiedAny.Contains(t.Status) || r.AnnulledAt != null) continue;
            if (ConfidentialPolicy.IsConfidential(t, order) && !(allowConf && ConfidentialPolicy.ExternalAllowed(t, order))) { withheldConfidential++; continue; }
            if (ResultFlags.IsCritical(r.Flag) && !calls.Any(c => c.ResultId == r.Id)) continue; // критичне — лише після дзвінка з read-back
            sendable.Add(t);
        }
        if (sendable.Count == 0) return;

        var allTests = await db.OrderTests.Where(t => t.OrderId == order.Id).ToListAsync();
        var pending = allTests.Count(t => t.Status != OrderTestStatuses.Rejected && t.ReleasedAt == null);
        var version = await db.ReportArchive.AsNoTracking().Where(a => a.OrderId == order.Id && a.RecordState != RecordStates.Deleted).MaxAsync(a => (int?)a.VersionNo) ?? 1;
        var prior = await PayloadsAsync(db, order.Id, MisEvents.ResultValues, MisEvents.ResultCorrected);
        static string Fp(LabOrderTest t) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{t.Id}|{t.Result!.Version}|{t.Result.Flag}|{t.Result.NumericValue?.ToString(System.Globalization.CultureInfo.InvariantCulture)}|{t.Result.StringValue}"))).ToLowerInvariant()[..24];
        sendable = sendable.Where(t => !prior.Any(p => p.Contains($"\"fingerprint\":\"{Fp(t)}\""))).ToList(); // той самий стан показника вже передано
        if (sendable.Count == 0) return;
        var itemIds = sendable.Where(t => t.OrderItemId != null).Select(t => t.OrderItemId!).Distinct().ToList();
        var interventions = itemIds.Count == 0 ? new Dictionary<string, string?>() : await db.OrderItems.AsNoTracking().Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.InterventionCode);

        foreach (var correction in new[] { false, true })
        {
            var group = sendable.Where(t => prior.Any(p => p.Contains($"\"orderTestId\":\"{t.Id}\"")) == correction).ToList();
            if (group.Count == 0) continue;
            var ev = correction ? MisEvents.ResultCorrected : MisEvents.ResultValues;
            var sig = string.Join(";", group.OrderBy(t => t.Id).Select(t => $"{t.Id}:{t.Result!.Version}:{t.Result.Flag}:{t.Result.NumericValue?.ToString(System.Globalization.CultureInfo.InvariantCulture)}:{t.Result.StringValue}"));
            var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{order.Id}|{ev}|{version}|{sig}"))).ToLowerInvariant()[..32];
            if (Delivered(db, order.Id, ev, $"\"idempotencyKey\":\"{key}\"")) continue;
            var groupIds = group.Select(t => t.Id).ToList();
            string? reason = null;
            if (correction)
                reason = await db.ResultHistory.AsNoTracking().Where(h => groupIds.Contains(h.OrderTestId) && (h.Action == "REOPENED" || h.Action == "FLAG_OVERRIDDEN" || h.Action == "CORRECTED") && (h.Comment != null || h.ReasonText != null))
                    .OrderByDescending(h => h.At).Select(h => h.ReasonText ?? h.Comment).FirstOrDefaultAsync();
            var correctionNo = correction ? prior.Count(p => p.Contains("\"kind\":\"CORRECTION\"")) + 1 : (int?)null;
            var results = group.Select(t =>
            {
                var r = t.Result!;
                var call = calls.Where(c => c.ResultId == r.Id).OrderByDescending(c => c.NotifiedAt).FirstOrDefault();
                return (object)new
                {
                    orderTestId = t.Id, code = t.TestCode, name = t.TestName, loinc = t.Test?.LoincCode, interventionCode = t.OrderItemId != null ? interventions.GetValueOrDefault(t.OrderItemId) : null,
                    profile = t.Profile?.Name, value = DtoMapper.FormatValue(r.NumericValue, r.StringValue, t.Test?.DecimalPlaces ?? 2), valueNumeric = r.NumericValue, valueText = r.StringValue,
                    unit = string.IsNullOrEmpty(r.Unit) ? t.Test?.Unit : r.Unit, reference = new { low = r.NormLow, high = r.NormHigh, text = r.ReferenceDisplay },
                    flag = r.Flag, isAbnormal = ResultFlags.IsAbnormal(r.Flag), isCritical = ResultFlags.IsCritical(r.Flag),
                    critical = call == null ? null : new { calledAt = call.NotifiedAt, readBack = call.ReadbackConfirmed, notifiedPerson = call.DoctorNotifiedName },
                    methodCode = r.MethodCode, verifiedAt = r.VerifiedAt, releasedAt = t.ReleasedAt, resultVersion = r.Version, fingerprint = Fp(t), isConfidential = ConfidentialPolicy.IsConfidential(t, order)
                };
            }).ToList();
            MisReferralService.EmitFor(db, order, ev, new
            {
                schemaVersion = MisEventGate.SchemaVersion, kind = correction ? "CORRECTION" : pending == 0 ? "FINAL" : "PARTIAL", order.OrderNumber, orderId = order.Id, misReferralId = order.MisReferralId,
                misReferralNumber = order.MisReferralNumber, context = order.ReferralContext, reportVersion = version, isFinal = pending == 0, pendingTests = pending,
                withheld = new { confidential = withheldConfidential }, diagnosticReportId = order.DiagnosticReportId, trigger, correctionNo, reason, idempotencyKey = key, results
            });
        }
    }

    // ------------------------------------------------------------------ FR-MIS-041: критичне значення з дзвінком (будь-який контур)
    /// <summary>
    /// CRITICAL_RESULT для лабораторного замовлення МІС після зареєстрованого дзвінка лікарю (phase = CALLED): хто прийняв, коли, чи був read-back.
    /// Значення — лише з Lab:MedLink:ResultValues:Enabled і якщо показник не конфіденційний. Одна подія на дзвінок.
    /// </summary>
    public static async Task EmitCriticalCalledAsync(LisDbContext db, LabPanicCall call)
    {
        var cfg = db.Configuration;
        if (!MisEventGate.On(cfg)) return;
        var result = await db.Results.AsNoTracking().FirstOrDefaultAsync(r => r.Id == call.ResultId);
        if (result == null || !ResultFlags.IsCritical(result.Flag)) return;
        var test = await db.OrderTests.AsNoTracking().Include(t => t.Test).Include(t => t.Profile).Include(t => t.Order).FirstOrDefaultAsync(t => t.Id == result.OrderTestId);
        var order = test?.Order;
        if (test == null || order?.MisReferralId == null || order.IsAnonymous || order.Status == OrderStatuses.Cancelled) return;
        if (Delivered(db, order.Id, MisEvents.CriticalResult, $"\"panicCallId\":\"{call.Id}\"")) return;
        var alertId = await db.CriticalAlerts.AsNoTracking().Where(a => a.ResultId == result.Id).OrderByDescending(a => a.DetectedAt).Select(a => a.Id).FirstOrDefaultAsync();
        var withValue = MisEventGate.ValuesOn(cfg) && (!ConfidentialPolicy.IsConfidential(test, order) || (MisEventGate.ConfidentialExternal(cfg) && ConfidentialPolicy.ExternalAllowed(test, order)));
        MisReferralService.EmitFor(db, order, MisEvents.CriticalResult, new
        {
            schemaVersion = MisEventGate.SchemaVersion, phase = "CALLED", orderTestId = test.Id, order.OrderNumber, test.TestCode, test.TestName, flag = result.Flag, department = order.RequestingDepartmentName,
            order.Ward, order.Bed, context = order.ReferralContext, acknowledgeRequired = false, alertId = string.IsNullOrEmpty(alertId) ? null : alertId, panicCallId = call.Id,
            call = new { calledAt = call.NotifiedAt, notifiedPerson = call.DoctorNotifiedName, department = call.Department, readBack = call.ReadbackConfirmed },
            value = withValue ? DtoMapper.FormatValue(result.NumericValue, result.StringValue, test.Test?.DecimalPlaces ?? 2) : null, unit = withValue ? (string.IsNullOrEmpty(result.Unit) ? test.Test?.Unit : result.Unit) : null
        });
    }

    // ------------------------------------------------------------------ FR-MIS-042: відбракована проба
    /// <summary>SAMPLE_REJECTED для лабораторної заявки МІС: причина, код і категорія, час, які показники постраждали, чи потрібен повторний забір.</summary>
    public static async Task EmitSampleRejectedAsync(LisDbContext db, LabOrder order, LabOrderSample sample, IReadOnlyCollection<LabOrderTest> affected, string? reasonCode, string reason, string? repeatOrderId)
    {
        if (!MisEventGate.On(db.Configuration) || order.MisReferralId == null) return;
        if (Delivered(db, order.Id, MisEvents.SampleRejected, $"\"sampleId\":\"{sample.Id}\"")) return;
        var category = reasonCode == null ? null : await db.RejectionReasons.AsNoTracking().Where(r => r.Code == reasonCode).Select(r => r.Category).FirstOrDefaultAsync();
        var repeatNumber = repeatOrderId == null ? null : db.Orders.Local.Where(o => o.Id == repeatOrderId).Select(o => o.OrderNumber).FirstOrDefault();
        var itemIds = affected.Where(t => t.OrderItemId != null).Select(t => t.OrderItemId!).Distinct().ToList();
        var codes = itemIds.Count == 0 ? new List<string?>() : await db.OrderItems.AsNoTracking().Where(i => itemIds.Contains(i.Id)).Select(i => i.InterventionCode).ToListAsync();
        MisReferralService.EmitFor(db, order, MisEvents.SampleRejected, new
        {
            schemaVersion = MisEventGate.SchemaVersion, order.OrderNumber, sampleId = sample.Id, barcode = sample.Barcode, reasonCode, reason, category, rejectedAt = DateTime.UtcNow,
            recollectionRequired = affected.Count > 0, repeatOrderId, repeatOrderNumber = repeatNumber, tests = affected.Select(t => new { orderTestId = t.Id, code = t.TestCode, name = t.TestName }),
            interventionCodes = codes.Where(c => c != null).Distinct()
        });
    }

    // ------------------------------------------------------------------ FR-MIS-045: «Виконується»
    public static void EmitInProgress(LisDbContext db, LabOrder order, LabOrderTest? firstTest)
    {
        if (!MisEventGate.On(db.Configuration) || order.MisReferralId == null) return;
        if (Delivered(db, order.Id, MisEvents.InProgress, "\"schemaVersion\"")) return;
        var started = order.Tests.Where(t => t.AnalysisStartedAt != null).Select(t => t.AnalysisStartedAt).Min();
        MisReferralService.EmitFor(db, order, MisEvents.InProgress, new
        {
            schemaVersion = MisEventGate.SchemaVersion, order.OrderNumber, status = OrderStatuses.InProgress, startedAt = DateTime.UtcNow, analysisStartedAt = started,
            firstTest = firstTest == null ? null : new { orderTestId = firstTest.Id, code = firstTest.TestCode, name = firstTest.TestName }
        });
    }
}

/// <summary>
/// FR-MIS-044: DICTIONARY_CHANGED — довідники ЛІС (показники, послуги, референтні діапазони, одиниці, причини відбракування) змінено.
/// Подія без значень норм: лише тип, коди та вид зміни (CREATED/UPDATED/DELETED) і назви змінених полів; одна подія на тип довідника за збереження.
/// Збирається в SaveChanges контексту; працює лише за Lab:MedLink:Enabled=true.
/// </summary>
public static class MisDictionaryEvents
{
    private const int MaxCodes = 200;

    public static void Collect(LisDbContext db)
    {
        if (!MisEventGate.On(db.Configuration)) return;
        var changes = new Dictionary<string, List<(string Code, string Op, string[] Fields)>>();
        foreach (var e in db.ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToList())
        {
            var (type, code) = e.Entity switch
            {
                LabTestDefinition t => ("TEST", t.Code),
                LabTestProfile p => ("PROFILE", p.Code),
                LabReferenceLayer l => ("REFERENCE_RANGE", l.TestCode),
                LabUnit u => ("UNIT", u.Code),
                LabRejectionReason r => ("REJECTION_REASON", r.Code),
                _ => ("", "")
            };
            if (type == "") continue;
            var op = e.State == EntityState.Added ? "CREATED" : e.State == EntityState.Deleted ? "DELETED" : "UPDATED";
            string[] fields = e.State == EntityState.Modified
                ? e.Properties.Where(p => p.IsModified && p.Metadata.Name is not ("ModifiedOn" or "ModifiedBy")).Select(p => p.Metadata.Name).ToArray() : Array.Empty<string>();
            if (e.State == EntityState.Modified && fields.Length == 0) continue;
            if (e.State == EntityState.Modified && e.Metadata.FindProperty("RecordState") != null && e.Property("RecordState").IsModified && Equals(e.Property("RecordState").CurrentValue, RecordStates.Deleted)) op = "DELETED";
            if (!changes.TryGetValue(type, out var list)) changes[type] = list = new();
            list.Add((code, op, fields));
        }
        foreach (var (type, list) in changes)
            db.MisEvents.Add(new LabMisEventLog
            {
                Event = MisEvents.DictionaryChanged,
                Payload = System.Text.Json.JsonSerializer.Serialize(new
                {
                    schemaVersion = MisEventGate.SchemaVersion, dictionary = type, total = list.Count, truncated = list.Count > MaxCodes,
                    items = list.Take(MaxCodes).Select(c => new { code = c.Code, op = c.Op, fields = c.Fields })
                }, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))
            });
    }
}
