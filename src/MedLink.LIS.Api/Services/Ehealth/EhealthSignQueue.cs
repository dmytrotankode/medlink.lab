using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services.Ehealth;

public static class SignedPackageKinds
{
    public const string Report = "SIGNED_PACKAGE", Cancel = "SIGNED_CANCEL";
}

public sealed class SignQueuePrepareRequest
{
    public List<string> OrderIds { get; set; } = new();
}

public sealed class SignQueueSignedItem
{
    public string OrderId { get; set; } = "";
    public string? SignedData { get; set; }
    public SignerInfo? Signer { get; set; }
}

public sealed class SignQueueSubmitRequest
{
    public List<SignQueueSignedItem> Items { get; set; } = new();
}

public sealed partial class EhealthSignService
{
    public const int SignQueueBatchLimit = 100;

    private static readonly string[] UnsentSubmissionStatuses =
        { EhealthSubmitStatuses.NotSent, EhealthSubmitStatuses.AuthRequired, EhealthSubmitStatuses.Error, EhealthSubmitStatuses.Rejected, EhealthSubmitStatuses.ReadyToSign, EhealthSubmitStatuses.Signed, EhealthSubmitStatuses.Annulled };

    private static string? ReportIdOf(string? packageJson)
    {
        if (string.IsNullOrWhiteSpace(packageJson)) return null;
        try { return JsonNode.Parse(packageJson)?["diagnostic_report"]?["id"]?.GetValue<string>(); }
        catch (JsonException) { return null; }
    }

    private async Task StoreSignedPackageAsync(LabOrder order, string signedData, string kind, string reportId)
    {
        byte[] bytes;
        try { bytes = Convert.FromBase64String(signedData.Trim()); }
        catch (FormatException) { bytes = new UTF8Encoding(false).GetBytes(signedData); }
        var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        if (_db.Attachments.Local.Any(a => a.OrderId == order.Id && a.Sha256 == hash)
            || await _db.Attachments.AsNoTracking().AnyAsync(a => a.OrderId == order.Id && a.Sha256 == hash)) return;
        var prefix = kind == SignedPackageKinds.Cancel ? "dr-cancel-" : "dr-";
        var a = new LabOrderAttachment
        {
            OrderId = order.Id, Kind = kind, FileName = $"{prefix}{reportId}.p7s", ContentType = "application/pkcs7-signature", SizeBytes = bytes.Length, Sha256 = hash, Content = bytes, VisibleToPatient = false
        };
        _db.Attachments.Add(a);
        _audit.Log("ATTACH_SIGNED_PACKAGE", "lab_order_attachment", a.Id, null, new { order.OrderNumber, a.FileName, a.SizeBytes, a.Sha256, kind });
    }

    private static bool HasEhealthCode(LabOrder o) =>
        o.Items.Any(i => i.InterventionCode != null) || o.Tests.Any(t => t.Profile?.EhealthServiceCatalogServiceId != null) || o.EhealthReferralId != null;

    public async Task<object> SignQueueAsync(string? search, DateTime? from, DateTime? to)
    {
        var q = _db.Orders.AsNoTracking().Include(o => o.Patient).Include(o => o.Items).Include(o => o.Tests).ThenInclude(t => t.Profile)
            .Where(o => o.Status == OrderStatuses.Released && o.DiagnosticReportId != null && UnsentSubmissionStatuses.Contains(o.EhealthStatus));
        if (from.HasValue) q = q.Where(o => o.ReleasedAt >= from.Value);
        if (to.HasValue) q = q.Where(o => o.ReleasedAt < to.Value.Date.AddDays(1));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(o => o.OrderNumber.Contains(s) || (o.Patient != null && o.Patient.Caption != null && o.Patient.Caption.Contains(s)));
        }
        var orders = (await q.OrderBy(o => o.ReleasedAt).Take(500).ToListAsync()).Where(HasEhealthCode).ToList();
        var settings = await SettingsAsync();
        var now = DateTime.UtcNow;
        var rows = new List<object>();
        var readyCount = 0;
        foreach (var o in orders)
        {
            var problems = new List<string>();
            if (o.ReferralContext == ReferralContexts.Inpatient && !settings.EhealthSubmitInpatient) problems.Add("відправку внутрішніх (стаціонар) призначень вимкнено");
            if (problems.Count == 0) readyCount++;
            rows.Add(new
            {
                orderId = o.Id, o.OrderNumber, patientName = o.Patient?.Caption, releasedAt = o.ReleasedAt,
                waitingDays = o.ReleasedAt.HasValue ? Math.Max(0, (int)(now - o.ReleasedAt.Value).TotalDays) : 0,
                ehealthStatus = o.EhealthStatus, ehealthLabel = EhealthSubmitStatuses.Label(o.EhealthStatus), ready = problems.Count == 0, problems
            });
        }
        return new { total = rows.Count, ready = readyCount, items = rows, batchLimit = SignQueueBatchLimit, serverSideSigning = _signer.SupportsServerSide, signer = _signer.Name, simulated = _options.Simulated };
    }

    private static List<string> CheckBatch(IReadOnlyCollection<string> ids)
    {
        var distinct = ids.Where(i => !string.IsNullOrWhiteSpace(i)).Select(i => i.Trim()).Distinct().ToList();
        if (distinct.Count == 0) throw ValidationException.Field("orderIds", "Оберіть хоча б одне замовлення");
        if (distinct.Count > SignQueueBatchLimit) throw new LisException(413, "Завелика пачка", $"У пачці {distinct.Count} замовлень, дозволено не більше {SignQueueBatchLimit}");
        return distinct;
    }

    private static string Reason(Exception ex) => ex is LisException le ? le.Message : ex.Message;

    public async Task<object> SignQueuePrepareAsync(SignQueuePrepareRequest req)
    {
        var results = new List<object>();
        int okCount = 0;
        foreach (var id in CheckBatch(req.OrderIds))
        {
            try
            {
                var dto = await PrepareAsync(id);
                okCount++;
                results.Add(new { orderId = id, ok = true, error = (string?)null, prepared = dto });
            }
            catch (Exception ex) when (ex is LisException)
            {
                _db.ChangeTracker.Clear();
                results.Add(new { orderId = id, ok = false, error = Reason(ex), prepared = (object?)null });
            }
        }
        return new { results, ok = okCount, failed = results.Count - okCount };
    }

    public async Task<object> SignQueueSubmitAsync(SignQueueSubmitRequest req)
    {
        CheckBatch(req.Items.Select(i => i.OrderId).ToList());
        var results = new List<object>();
        int okCount = 0;
        foreach (var item in req.Items)
        {
            try
            {
                await SubmitAsync(item.OrderId, new EhealthSubmitRequest { SignedData = item.SignedData, Signer = item.Signer });
                okCount++;
                results.Add(new { orderId = item.OrderId, ok = true, error = (string?)null });
            }
            catch (Exception ex) when (ex is LisException)
            {
                _db.ChangeTracker.Clear();
                results.Add(new { orderId = item.OrderId, ok = false, error = Reason(ex) });
            }
        }
        return new { results, ok = okCount, failed = results.Count - okCount };
    }

    public async Task<object> SignQueueSignAsync(SignQueuePrepareRequest req)
    {
        if (!_signer.SupportsServerSide)
            throw Problem(409, "server-signing-disabled", "Серверний підпис недоступний", "Підпишіть пачку у браузері віджетом КЕП (кнопка «Підписати КЕП»), потім відправте підписані пакети");
        var cert = await TestCertificateAsync();
        var results = new List<object>();
        int okCount = 0;
        foreach (var id in CheckBatch(req.OrderIds))
        {
            try
            {
                await PrepareAsync(id);
                var sub = await LatestSubmitAsync(id) ?? throw new ConflictException("Пакет не підготовлено");
                var signed = await _signer.SignAsync(new UTF8Encoding(false).GetBytes(sub.PackageJson!), new EhealthSignerContext(_current.EmployeeId, cert.Drfo, cert.Name));
                await SubmitAsync(id, new EhealthSubmitRequest { SignedData = signed.SignedData, Signer = cert });
                okCount++;
                results.Add(new { orderId = id, ok = true, error = (string?)null });
            }
            catch (Exception ex) when (ex is LisException or EhealthException)
            {
                _db.ChangeTracker.Clear();
                results.Add(new { orderId = id, ok = false, error = Reason(ex) });
            }
        }
        return new { results, ok = okCount, failed = results.Count - okCount, simulated = _signer.IsSimulated };
    }
}
