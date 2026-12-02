using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Ehealth;

public sealed class EhealthSubmitRequest
{
    public string? SignedData { get; set; }
    public SignerInfo? Signer { get; set; }
    public bool SimulateNetworkError { get; set; }
    public string? Reason { get; set; }
}

public sealed class EhealthMockSignRequest
{
    public string Kind { get; set; } = "submit";
    public string? Reason { get; set; }
    public string? SampleId { get; set; }
}

public sealed partial class EhealthSignService
{
    public const string CancellationReasonCode = "misspelling";

    private async Task<LabSettings> SettingsAsync() => await _db.Settings.AsNoTracking().FirstOrDefaultAsync() ?? new LabSettings();

    private async Task<LabOrder> LoadOrderAsync(string orderId) =>
        await _db.Orders.Include(o => o.Patient).Include(o => o.Items).Include(o => o.Tests).ThenInclude(t => t.Result).Include(o => o.Tests).ThenInclude(t => t.Profile)
            .Include(o => o.Tests).ThenInclude(t => t.Test)
            .FirstOrDefaultAsync(o => o.Id == orderId) ?? throw NotFoundException.For("Замовлення", orderId);

    private async Task<List<string>> ProblemsAsync(LabOrder o)
    {
        var problems = new List<string>();
        if (o.Status != OrderStatuses.Released) problems.Add("замовлення ще не видано (RELEASED)");
        if (o.DiagnosticReportId == null) problems.Add("немає медичного висновку (mis_diagnostic_report)");
        var notFinal = o.Tests.Where(t => !OrderTestStatuses.Final.Contains(t.Status)).Select(t => t.TestCode).ToList();
        if (notFinal.Count > 0) problems.Add("не валідовані показники: " + string.Join(", ", notFinal));
        if (!o.Items.Any(i => i.InterventionCode != null) && !o.Tests.Any(t => t.Profile?.EhealthServiceCatalogServiceId != null) && o.EhealthReferralId == null)
            problems.Add("послуга не має коду інтервенції ЕСОЗ");
        if (o.ReferralContext == ReferralContexts.Inpatient && !(await SettingsAsync()).EhealthSubmitInpatient)
            problems.Add("відправку внутрішніх (стаціонар) призначень вимкнено — Ehealth:SubmitInpatient (FR-SGN-013)");
        return problems;
    }

    private static string Hash(string json) => Convert.ToHexString(SHA256.HashData(new UTF8Encoding(false).GetBytes(json))).ToLowerInvariant();

    public async Task<object> PrepareAsync(string orderId)
    {
        var o = await LoadOrderAsync(orderId);
        var problems = await ProblemsAsync(o);
        if (problems.Count > 0) throw Problem(409, "report-not-ready", "Звіт не готовий до відправки", string.Join("; ", problems));
        if (o.EhealthReferralId != null && await _db.Referrals.AsNoTracking().AnyAsync(r => r.Id == o.EhealthReferralId && r.QuantityRemaining <= 0 && r.CompleteDateInEhealth == null))
            throw new ConflictException(ReferralService.AlreadyWorkedMessage);
        await RequireAuthAsync();
        var (package, buildProblems) = await _builder.BuildSubmitAsync(o, _current.EmployeeId);
        if (package == null) throw Problem(409, "report-not-ready", "Звіт не готовий до відправки", string.Join("; ", buildProblems));
        var sub = await _db.EhealthSubmissions.Where(x => x.OrderId == o.Id && x.Kind == "SUBMIT" && x.Status != EhealthSubmitStatuses.Completed && x.Status != EhealthSubmitStatuses.Annulled)
                      .OrderByDescending(x => x.CreatedOn).FirstOrDefaultAsync();
        if (sub == null) { sub = new LabEhealthSubmission { OrderId = o.Id, DiagnosticReportId = o.DiagnosticReportId }; _db.EhealthSubmissions.Add(sub); }
        if (sub.Status is EhealthSubmitStatuses.ReadyToSign or EhealthSubmitStatuses.NotSent or EhealthSubmitStatuses.Rejected)
        {
            sub.PackageJson = package.Json; sub.PackageHash = package.Hash; sub.Status = EhealthSubmitStatuses.ReadyToSign;
            sub.SignedData = null; sub.SignedBy = null; sub.SignedByName = null; sub.SignedOn = null; sub.CertSerial = null; sub.JobId = null; sub.LastError = null; sub.NextAttemptAt = null; sub.Attempts = 0;
            o.EhealthStatus = EhealthSubmitStatuses.ReadyToSign;
        }
        await _db.SaveChangesAsync();
        return Dto(o, sub);
    }

    public async Task<object> MockSignAsync(string orderId, EhealthMockSignRequest req)
    {
        // Тестовий серверний підпис існує лише в імітаційних режимах (Mock/Replay, автотести). В інших режимах ендпоінта немає.
        if (!_options.Simulated) throw Problem(404, "not-found", "Не знайдено", "Ресурс не знайдено");
        var o = await LoadOrderAsync(orderId);
        byte[] content;
        if (string.Equals(req.Kind, "specimen", StringComparison.OrdinalIgnoreCase))
        {
            var spec = await _db.EhealthSpecimens.AsNoTracking().Where(x => x.OrderId == o.Id && x.SampleId == req.SampleId && x.Status == EhealthSpecimenStatuses.ReadyToSign)
                           .OrderByDescending(x => x.CreatedOn).FirstOrDefaultAsync()
                       ?? throw Problem(409, "specimen-not-ready", "Зразок не підготовлено", "Спершу підготуйте пакети зразків (ehealth/specimens/prepare)");
            content = new UTF8Encoding(false).GetBytes(spec.PackageJson!);
        }
        else if (string.Equals(req.Kind, "annul", StringComparison.OrdinalIgnoreCase))
        {
            var (_, cancel, _) = await BuildCancelAsync(o, req.Reason);
            content = cancel.Bytes;
        }
        else
        {
            var sub = await LatestSubmitAsync(o.Id) ?? throw Problem(409, "report-not-ready", "Звіт не підготовлено", "Спершу підготуйте пакет для підпису (prepare)");
            if (sub.PackageJson == null) throw Problem(409, "report-not-ready", "Звіт не підготовлено", "Спершу підготуйте пакет для підпису (prepare)");
            content = new UTF8Encoding(false).GetBytes(sub.PackageJson);
        }
        var cert = await TestCertificateAsync();
        EhealthSignResult signed;
        try { signed = await _signer.SignAsync(content, new EhealthSignerContext(_current.EmployeeId, cert.Drfo, cert.Name)); }
        catch (EhealthException ex) { throw ProxyProblem(ex); }
        return new { signedData = signed.SignedData, signer = cert, mock = signed.Simulated };
    }

    private Task<LabEhealthSubmission?> LatestSubmitAsync(string orderId) =>
        _db.EhealthSubmissions.Where(x => x.OrderId == orderId && x.Kind == "SUBMIT").OrderByDescending(x => x.CreatedOn).FirstOrDefaultAsync();

    public async Task<object> SubmitAsync(string orderId, EhealthSubmitRequest req)
    {
        var o = await LoadOrderAsync(orderId);
        var sub = await LatestSubmitAsync(o.Id) ?? throw Problem(409, "report-not-ready", "Звіт не підготовлено", "Спершу підготуйте пакет для підпису (prepare)");
        if (sub.Status is EhealthSubmitStatuses.Completed or EhealthSubmitStatuses.Registered or EhealthSubmitStatuses.Processing)
            throw new ConflictException($"Звіт уже відправлено: {EhealthSubmitStatuses.Label(sub.Status)}");
        if (sub.Status == EhealthSubmitStatuses.Annulled) throw new ConflictException("Звіт анульовано: підготуйте новий пакет");
        try { await RequireAuthAsync(); }
        catch (LisException) when (sub.SignedData != null)
        {
            sub.Status = EhealthSubmitStatuses.AuthRequired; o.EhealthStatus = EhealthSubmitStatuses.AuthRequired;
            await _db.SaveChangesAsync();
            throw;
        }
        if (sub.PackageJson == null) throw Problem(409, "report-not-ready", "Звіт не підготовлено", "Спершу підготуйте пакет для підпису (prepare)");
        if (sub.SignedData == null || sub.Status == EhealthSubmitStatuses.ReadyToSign)
        {
            if (string.IsNullOrWhiteSpace(req.SignedData)) throw ValidationException.Field("signedData", "Підпишіть пакет КЕП (підпис КЕП — окремий крок після входу в ЄСОЗ)");
            var signer = await CheckSignerAsync(req.Signer);
            var inspection = CadesInspector.Inspect(req.SignedData, new UTF8Encoding(false).GetBytes(sub.PackageJson));
            if (!inspection.Valid) throw Problem(422, "signature-invalid", "Підпис не придатний до відправки", string.Join("; ", inspection.Errors));
            sub.SignedData = req.SignedData.Trim(); sub.SignedBy = _current.EmployeeId; sub.SignedByName = signer.Name; sub.SignedOn = DateTime.UtcNow; sub.CertSerial = signer.CertSerial;
            sub.Status = EhealthSubmitStatuses.Signed; o.EhealthStatus = EhealthSubmitStatuses.Signed;
            _audit.Log("EHEALTH_SIGN", "lab_ehealth_submission", sub.Id, null, new { sub.PackageHash, sub.CertSerial, profile = inspection.Profile });
            await StoreSignedPackageAsync(o, sub.SignedData!, SignedPackageKinds.Report, ReportIdOf(sub.PackageJson) ?? sub.Id);
            await new ResultPublicationService(_db, _audit).OnSignedAsync(o, sub.SignedOn!.Value);
        }
        await EnqueueSubmitAsync(o, sub);
        if (req.SimulateNetworkError && _options.IsMock) _mock.QueueFailure("POST", "diagnostic_report_package", 503, "ЕСОЗ не відповідає");
        _audit.Log("EHEALTH_SUBMIT_QUEUED", "lab_ehealth_submission", sub.Id, null, new { sub.PackageHash });
        await _db.SaveChangesAsync();
        return Dto(o, sub);
    }

    private async Task EnqueueSubmitAsync(LabOrder o, LabEhealthSubmission sub)
    {
        var pkg = JsonNode.Parse(sub.PackageJson!)!;
        var reportId = pkg["diagnostic_report"]!["id"]!.GetValue<string>();
        var (patientId, srId, referralId) = await _builder.RoutingAsync(o);
        await _outbox.EnqueueAsync(EhealthOutboxKinds.SubmitDr, sub.Id, o.Id, $"SUBMIT_DR:{sub.Id}:{sub.PackageHash![..16]}", new { patientId, reportId, serviceRequestId = srId, referralId, userId = _current.EmployeeId });
        sub.Status = EhealthSubmitStatuses.Processing; o.EhealthStatus = EhealthSubmitStatuses.Processing; sub.LastError = null;
    }

    public async Task<object> RetryAsync(string orderId)
    {
        var o = await LoadOrderAsync(orderId);
        await RequireAuthAsync();
        var row = await _db.EhealthOutbox.Where(x => x.OrderId == o.Id && (x.Status == EhealthOutboxStatuses.Failed || x.Status == EhealthOutboxStatuses.Dead))
                      .OrderByDescending(x => x.CreatedOn).FirstOrDefaultAsync()
                  ?? throw new ConflictException("Немає зупиненої задачі відправки в ЕСОЗ, яку можна повторити");
        await _outbox.RetryAsync(row.Id, _current.EmployeeId);
        var sub = await _db.EhealthSubmissions.FirstOrDefaultAsync(s => s.Id == row.EntityId);
        return sub == null ? await OrderStatusAsync(o.Id) : Dto(o, sub);
    }

    private async Task<(LabEhealthSubmission Sub, EhealthPackage Cancel, string PatientId)> BuildCancelAsync(LabOrder o, string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw ValidationException.Field("reason", "Вкажіть причину анулювання");
        var sub = await _db.EhealthSubmissions.Where(x => x.OrderId == o.Id && x.Kind == "SUBMIT" && (x.Status == EhealthSubmitStatuses.Completed || x.Status == EhealthSubmitStatuses.Registered))
                      .OrderByDescending(x => x.CreatedOn).FirstOrDefaultAsync() ?? throw new ConflictException("Немає зареєстрованого в ЕСОЗ звіту для анулювання");
        if (sub.PackageJson == null) throw new ConflictException("Немає збереженого пакета відправки");
        var (patientId, _, _) = await _builder.RoutingAsync(o);
        var (cancel, problems) = _builder.BuildCancel(sub.PackageJson, patientId, CancellationReasonCode, reason.Trim());
        if (cancel == null) throw Problem(409, "cancel-not-ready", "Пакет скасування не сформовано", string.Join("; ", problems));
        return (sub, cancel, patientId);
    }

    public async Task<object> AnnulPrepareAsync(string orderId, EhealthSubmitRequest req)
    {
        var o = await LoadOrderAsync(orderId);
        await RequireAuthAsync();
        var (_, cancel, patientId) = await BuildCancelAsync(o, req.Reason);
        return new { orderId = o.Id, packageHash = cancel.Hash, patientId, package = JsonSerializer.Deserialize<JsonElement>(cancel.Json) };
    }

    public async Task<object> AnnulAsync(string orderId, EhealthSubmitRequest req)
    {
        var o = await LoadOrderAsync(orderId);
        var (sub, cancel, patientId) = await BuildCancelAsync(o, req.Reason);
        await RequireAuthAsync();
        if (string.IsNullOrWhiteSpace(req.SignedData)) throw ValidationException.Field("signedData", "Анулювання підписується КЕП");
        var active = await _db.EhealthOutbox.AnyAsync(x => x.OrderId == o.Id && EhealthOutboxStatuses.Active.Contains(x.Status));
        if (active) throw new ConflictException("Є незавершена відправка/погашення за цим замовленням: дочекайтесь завершення або скасуйте задачу в черзі");
        var signer = await CheckSignerAsync(req.Signer);
        var inspection = CadesInspector.Inspect(req.SignedData, cancel.Bytes);
        if (!inspection.Valid) throw Problem(422, "signature-invalid", "Підпис не придатний до відправки", string.Join("; ", inspection.Errors));
        var annul = new LabEhealthSubmission
        {
            OrderId = o.Id, DiagnosticReportId = sub.DiagnosticReportId, Kind = "ANNUL", Status = EhealthSubmitStatuses.Processing, SignedData = req.SignedData.Trim(), SignedBy = _current.EmployeeId,
            SignedByName = signer.Name, SignedOn = DateTime.UtcNow, CertSerial = signer.CertSerial, EhealthReportId = sub.EhealthReportId, PackageJson = cancel.Json, PackageHash = cancel.Hash
        };
        _db.EhealthSubmissions.Add(annul);
        await StoreSignedPackageAsync(o, annul.SignedData!, SignedPackageKinds.Cancel, cancel.ReportId);
        foreach (var stale in await _db.EhealthOutbox.Where(x => x.EntityId == sub.Id && x.Kind == EhealthOutboxKinds.CompleteSr && (x.Status == EhealthOutboxStatuses.Failed || x.Status == EhealthOutboxStatuses.Dead)).ToListAsync())
        { stale.Status = EhealthOutboxStatuses.Dead; stale.ErrorCode = EhealthOutboxErrors.CancelledByUser; stale.LastError = "Звіт анульовано"; stale.NextAttemptAt = null; }
        await _outbox.EnqueueAsync(EhealthOutboxKinds.CancelDr, annul.Id, o.Id, $"CANCEL_DR:{cancel.ReportId}:{annul.Id}",
            new { patientId, reportId = cancel.ReportId, submissionId = sub.Id, reason = req.Reason!.Trim(), userId = _current.EmployeeId });
        _audit.Log("EHEALTH_ANNUL_QUEUED", "lab_ehealth_submission", annul.Id, null, new { req.Reason, annul.CertSerial });
        await _db.SaveChangesAsync();
        return Dto(o, annul);
    }

    public async Task<object> OrderStatusAsync(string orderId)
    {
        var o = await LoadOrderAsync(orderId);
        var subs = await _db.EhealthSubmissions.AsNoTracking().Where(x => x.OrderId == o.Id).OrderByDescending(x => x.CreatedOn).ToListAsync();
        var rows = await _db.EhealthOutbox.AsNoTracking().Where(x => x.OrderId == o.Id).OrderByDescending(x => x.CreatedOn).ToListAsync();
        var problems = await ProblemsAsync(o);
        var cancelPending = rows.Any(r => r.Kind == EhealthOutboxKinds.CancelDr && EhealthOutboxStatuses.Active.Contains(r.Status));
        return new
        {
            orderId = o.Id, o.OrderNumber, status = o.EhealthStatus, label = EhealthSubmitStatuses.Label(o.EhealthStatus), mode = _options.ModeName, simulated = _options.Simulated,
            canSubmit = problems.Count == 0 && (EhealthSubmitStatuses.CanSubmit.Contains(o.EhealthStatus) || o.EhealthStatus == EhealthSubmitStatuses.Annulled),
            canAnnul = o.EhealthStatus is EhealthSubmitStatuses.Completed or EhealthSubmitStatuses.Registered && !cancelPending, cancelPending,
            canRetry = rows.Any(r => EhealthOutboxService.CanRetry(r)), problems,
            specimens = await SpecimensDtoAsync(o.Id),
            submissions = subs.Select(s => new { s.Id, s.Kind, s.Status, label = EhealthSubmitStatuses.Label(s.Status), s.PackageHash, s.SignedByName, s.SignedOn, s.CertSerial, s.JobId, s.EhealthReportId, s.Attempts, s.LastError, s.NextAttemptAt, s.CompletedAt, s.CreatedOn }),
            outbox = rows.Select(r => OutboxDto(r))
        };
    }

    private static object OutboxDto(EheOutbox r) => new
    {
        r.Id, r.Kind, kindLabel = EhealthOutboxKinds.Label(r.Kind), r.Status, statusLabel = EhealthOutboxStatuses.Label(r.Status), r.Attempts, r.PollAttempts, r.NextAttemptAt,
        r.LastError, r.ErrorCode, r.JobId, r.CreatedOn, r.UpdatedAt, r.DoneAt, canRetry = EhealthOutboxService.CanRetry(r), canCancel = EhealthOutboxService.CanCancel(r)
    };

    public async Task<object> SubmissionsAsync(string? status, DateTime? from, DateTime? to, string? search, string? kind)
    {
        var st = status?.Trim().ToUpperInvariant();
        var q = from x in _db.EhealthOutbox.AsNoTracking()
                join o in _db.Orders.AsNoTracking() on x.OrderId equals o.Id into og
                from o in og.DefaultIfEmpty()
                select new { x, o };
        if (!string.IsNullOrEmpty(st) && st != "NOT_SENT") q = q.Where(t => t.x.Status == st);
        if (!string.IsNullOrWhiteSpace(kind)) { var k = kind.Trim().ToUpperInvariant(); q = q.Where(t => t.x.Kind == k); }
        if (from.HasValue) q = q.Where(t => t.x.CreatedOn >= from.Value);
        if (to.HasValue) { var end = to.Value.Date.AddDays(1); q = q.Where(t => t.x.CreatedOn < end); }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(t => t.o != null && (t.o.OrderNumber.Contains(s) || (t.o.Patient!.Caption != null && t.o.Patient.Caption.Contains(s))
                             || (t.o.Referral != null && t.o.Referral.RefNumber != null && t.o.Referral.RefNumber.Contains(s))
                             || (t.o.PaperReferral != null && t.o.PaperReferral.RefNumber != null && t.o.PaperReferral.RefNumber.Contains(s))));
        }
        var rows = st == "NOT_SENT" ? new() : await q.OrderByDescending(t => t.x.CreatedOn).Take(500)
            .Select(t => new
            {
                t.x, orderNumber = t.o == null ? null : t.o.OrderNumber, patientName = t.o == null ? null : t.o.Patient!.Caption,
                referralNumber = t.o == null ? null : (t.o.Referral != null && t.o.Referral.RefNumber != null ? t.o.Referral.RefNumber : t.o.PaperReferral != null && t.o.PaperReferral.RefNumber != null ? t.o.PaperReferral.RefNumber
                    : t.o.MisReferralNumber != null ? t.o.MisReferralNumber : t.o.ReferrerNumber)
            }).ToListAsync();
        var subIds = rows.Select(r => r.x.EntityId).Distinct().ToList();
        var subs = await _db.EhealthSubmissions.AsNoTracking().Where(s => subIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id);

        var nq = _db.Orders.AsNoTracking().Include(o => o.Patient).Include(o => o.Referral).Include(o => o.PaperReferral)
            .Where(o => o.Status == OrderStatuses.Released && o.EhealthStatus == EhealthSubmitStatuses.NotSent && o.DiagnosticReportId != null);
        if (from.HasValue) nq = nq.Where(o => o.ReleasedAt >= from.Value);
        if (to.HasValue) { var end = to.Value.Date.AddDays(1); nq = nq.Where(o => o.ReleasedAt < end); }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            nq = nq.Where(o => o.OrderNumber.Contains(s) || (o.Patient!.Caption != null && o.Patient.Caption.Contains(s)) || (o.Referral != null && o.Referral.RefNumber != null && o.Referral.RefNumber.Contains(s))
                               || (o.PaperReferral != null && o.PaperReferral.RefNumber != null && o.PaperReferral.RefNumber.Contains(s)));
        }
        var notSent = string.IsNullOrEmpty(st) || st == "NOT_SENT"
            ? await nq.OrderByDescending(o => o.ReleasedAt).Take(200).Select(o => new { o.Id, o.OrderNumber, patientName = o.Patient!.Caption, o.ReleasedAt, o.ReferralContext,
                referralNumber = o.Referral != null && o.Referral.RefNumber != null ? o.Referral.RefNumber : o.PaperReferral != null && o.PaperReferral.RefNumber != null ? o.PaperReferral.RefNumber : o.MisReferralNumber != null ? o.MisReferralNumber : o.ReferrerNumber }).ToListAsync()
            : null;

        var summary = await _db.EhealthOutbox.AsNoTracking().GroupBy(x => x.Status).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count);
        return new
        {
            items = rows.Select(r =>
            {
                subs.TryGetValue(r.x.EntityId, out var sub);
                return new
                {
                    r.x.Id, r.x.OrderId, r.orderNumber, r.patientName, r.referralNumber, r.x.Kind, kindLabel = EhealthOutboxKinds.Label(r.x.Kind), r.x.Status, statusLabel = EhealthOutboxStatuses.Label(r.x.Status),
                    submissionStatus = sub?.Status, submissionLabel = sub == null ? null : EhealthSubmitStatuses.Label(sub.Status), r.x.Attempts, r.x.PollAttempts, r.x.NextAttemptAt, r.x.LastError, r.x.ErrorCode, r.x.JobId,
                    ehealthReportId = sub?.EhealthReportId, signedByName = sub?.SignedByName, signedOn = sub?.SignedOn, r.x.CreatedOn, r.x.UpdatedAt,
                    canRetry = EhealthOutboxService.CanRetry(r.x), canCancel = EhealthOutboxService.CanCancel(r.x)
                };
            }),
            notSent,
            summary,
            mode = _options.ModeName
        };
    }

    public async Task<object> RunNowAsync()
    {
        var n = await _engine.RunDueAsync(null, default, _db.CurrentTenantId);
        return new { processed = n };
    }

    public async Task<object> RetryTaskAsync(string id)
    {
        await RequireAuthAsync();
        var r = await _outbox.RetryAsync(id, _current.EmployeeId);
        return OutboxDto(r);
    }

    public async Task<object> CancelTaskAsync(string id)
    {
        var r = await _outbox.CancelAsync(id);
        return OutboxDto(r);
    }

    private static object Dto(LabOrder o, LabEhealthSubmission s) => new
    {
        orderId = o.Id, o.OrderNumber, ehealthStatus = o.EhealthStatus, label = EhealthSubmitStatuses.Label(o.EhealthStatus),
        submission = new { s.Id, s.Kind, s.Status, s.PackageHash, package = s.PackageJson == null ? (JsonElement?)null : JsonSerializer.Deserialize<JsonElement>(s.PackageJson), s.SignedByName, s.SignedOn, s.CertSerial, s.JobId, s.EhealthReportId, s.Attempts, s.LastError, s.NextAttemptAt }
    };
}
