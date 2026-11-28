// Пакетна видача й автовідправка бланків (FR-GAP-070.1…070.3, FR-TND-029/030):
//   • масовий друк за пунктом реєстрації / лікарем / організацією одним PDF із титульним аркушем (або ZIP окремих PDF);
//   • журнал доставки (lab_report_delivery): друк, портал, e-mail, вебхук; кожен друк/відправка — у журналі доступу з каналом;
//   • налаштування автовідправки на контрагенті (лікар / організація-клієнт): канал, адреса, момент (кожен результат / раз на N годин / щодня о HH:mm);
//   • акт передачі бланків кур'єру (номер, перелік, аркуші, PDF).
using System.IO.Compression;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace MedLink.LIS.Api.Services;

public sealed class BatchFilter
{
    /// <summary>Період за датою верифікації (видачі результату).</summary>
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    /// <summary>Пункт реєстрації (відділення).</summary>
    public string? DepartmentId { get; set; }
    public string? DoctorId { get; set; }
    /// <summary>Організація-клієнт (платник).</summary>
    public string? PayerId { get; set; }
    /// <summary>all | notPrinted | notSent</summary>
    public string? State { get; set; }
    public int? Take { get; set; }
}

public sealed class BatchPrintRequest
{
    public List<string>? OrderIds { get; set; }
    public BatchFilter? Filter { get; set; }
    /// <summary>pdf (один файл) | zip (окремі PDF).</summary>
    public string? Format { get; set; }
    public bool TitlePage { get; set; } = true;
    public string? Title { get; set; }
    /// <summary>Включити значення конфіденційних показників (потрібне право ConfidentialResultsRead); інакше такі замовлення пропускаються.</summary>
    public bool IncludeConfidential { get; set; }
}

public sealed class DeliverySettingRequest
{
    public string TargetType { get; set; } = "CLIENT";
    public string TargetId { get; set; } = "";
    public string Channel { get; set; } = ReportDeliveryChannels.Portal;
    public string? Mode { get; set; }
    public int? EveryHours { get; set; }
    public string? AtTime { get; set; }
    public string? Format { get; set; }
    public string? Email { get; set; }
    public string? WebhookUrl { get; set; }
    public bool? IsActive { get; set; }
}

public sealed class HandoverRequest
{
    public List<string> OrderIds { get; set; } = new();
    public string? PayerId { get; set; }
    public string RecipientName { get; set; } = "";
}

public sealed class ReportBatchService
{
    private const int MaxBatch = 300;
    public const int MaxAttempts = 3;
    private readonly LisDbContext _db;
    private readonly ReportService _reports;
    private readonly IAuditService _audit;
    private readonly IRolePolicy _policy;
    private readonly ICurrentEmployee _current;
    private readonly ReportMailer _mailer;
    private readonly TimeProvider _clock;
    private readonly IConfiguration _config;
    private readonly IHttpClientFactory _http;

    public ReportBatchService(LisDbContext db, ReportService reports, IAuditService audit, IRolePolicy policy, ICurrentEmployee current, ReportMailer mailer, TimeProvider clock, IConfiguration config, IHttpClientFactory http)
    { _db = db; _reports = reports; _audit = audit; _policy = policy; _current = current; _mailer = mailer; _clock = clock; _config = config; _http = http; }


    private async Task<TimeZoneInfo> ZoneAsync() =>
        LabClock.Zone(await _db.Tenants.AsNoTracking().Where(t => t.Id == _db.CurrentTenantId).Select(t => t.TimeZone).FirstOrDefaultAsync());

    // ------------------------------------------------------------------ кандидати

    private IQueryable<LabOrder> Eligible(BatchFilter f)
    {
        var q = _db.Orders.AsNoTracking().Where(o => o.Status == OrderStatuses.Released && o.ReleasedAt != null && o.RecordState != RecordStates.Deleted);
        if (f.From.HasValue) q = q.Where(o => o.ReleasedAt >= f.From.Value);
        if (f.To.HasValue) { var to = f.To.Value.TimeOfDay == TimeSpan.Zero ? f.To.Value.Date.AddDays(1) : f.To.Value; q = q.Where(o => o.ReleasedAt < to); }
        if (!string.IsNullOrWhiteSpace(f.DepartmentId)) q = q.Where(o => o.DepartmentId == f.DepartmentId);
        if (!string.IsNullOrWhiteSpace(f.DoctorId)) q = q.Where(o => o.DoctorId == f.DoctorId);
        if (!string.IsNullOrWhiteSpace(f.PayerId)) q = q.Where(o => o.PayerId == f.PayerId);
        return q;
    }

    /// <summary>Готові (верифіковані) направлення для пакетної видачі: фільтри за періодом, пунктом, лікарем, організацією; стан «не друковано / не відправлено».</summary>
    public async Task<object> CandidatesAsync(BatchFilter f)
    {
        _policy.Require(nameof(ApplicationOperations.ReportBatchIssue));
        var state = (f.State ?? "all").ToLowerInvariant();
        var orders = await Eligible(f).Include(o => o.Patient).Include(o => o.Tests).ThenInclude(t => t.Test).Include(o => o.Tests).ThenInclude(t => t.Profile)
            .OrderBy(o => o.ReleasedAt).Take(Math.Clamp(f.Take ?? 500, 1, 2000)).ToListAsync();
        var ids = orders.Select(o => o.Id).ToList();
        var deliveries = await _db.ReportDeliveries.AsNoTracking().Where(d => ids.Contains(d.OrderId)).ToListAsync();
        var payers = await _db.Payers.AsNoTracking().Where(p => orders.Select(o => o.PayerId).Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name);
        var doctors = await _db.Employees.AsNoTracking().Where(e => orders.Select(o => o.DoctorId).Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Caption ?? "");
        var rows = orders.Select(o =>
        {
            var d = deliveries.Where(x => x.OrderId == o.Id).ToList();
            var printed = d.Where(x => x.Status == ReportDeliveryStatuses.Printed).ToList();
            var sent = d.Where(x => x.Status == ReportDeliveryStatuses.Sent).ToList();
            return new
            {
                orderId = o.Id, o.OrderNumber, patientName = ConfidentialPolicy.PrintedPatientName(o), o.ReleasedAt, o.DepartmentId, o.DoctorId,
                doctorName = o.DoctorId != null ? doctors.GetValueOrDefault(o.DoctorId) : o.ReferrerDoctorName, o.PayerId,
                payerName = o.PayerId != null ? payers.GetValueOrDefault(o.PayerId) : null,
                printedAt = printed.Select(x => x.SentAt).Max(), printCount = printed.Count, sentAt = sent.Select(x => x.SentAt).Max(), sentCount = sent.Count,
                hasConfidential = ConfidentialPolicy.HasConfidential(o)
            };
        }).Where(r => state switch { "notprinted" => r.printCount == 0, "notsent" => r.sentCount == 0, _ => true }).ToList();
        return new { total = rows.Count, items = rows };
    }

    // ------------------------------------------------------------------ масовий друк

    public sealed record BatchResult(byte[] Content, string ContentType, string FileName, int Printed, int Skipped, string BatchId, List<object> SkippedOrders);

    /// <summary>Пакетний друк: один PDF з титульним аркушем (пункт/лікар/організація, період, кількість) або ZIP окремих PDF. Конфіденційні — пропуск із лічильником, якщо немає права/запиту.</summary>
    public async Task<BatchResult> PrintAsync(BatchPrintRequest req, string? host)
    {
        _policy.Require(nameof(ApplicationOperations.ReportBatchIssue));
        if (req.OrderIds is not { Count: > 0 } && req.Filter == null) throw ValidationException.Field("orderIds", "Оберіть направлення або задайте фільтр");
        var f = req.Filter ?? new BatchFilter();
        var ids = req.OrderIds is { Count: > 0 } ? req.OrderIds.Distinct().ToList() : await Eligible(f).OrderBy(o => o.ReleasedAt).Select(o => o.Id).Take(MaxBatch + 1).ToListAsync();
        if (ids.Count == 0) throw new ConflictException("Немає готових направлень за вказаними умовами") { Code = "NOTHING_TO_PRINT" };
        if (ids.Count > MaxBatch) throw new ConflictException($"Забагато направлень для одного пакета (максимум {MaxBatch}). Звузьте період або фільтр.") { Code = "BATCH_TOO_LARGE" };
        var orders = await _db.Orders.AsNoTracking().Include(o => o.Patient).Include(o => o.Tests).ThenInclude(t => t.Test).Include(o => o.Tests).ThenInclude(t => t.Profile)
            .Where(o => ids.Contains(o.Id) && o.Status == OrderStatuses.Released).OrderBy(o => o.ReleasedAt).ToListAsync();
        var canConfidential = req.IncludeConfidential && _policy.Can(nameof(ApplicationOperations.ConfidentialResultsRead));
        var payerAllow = await _db.Payers.AsNoTracking().Where(p => p.AllowConfidentialPortal).Select(p => p.Id).ToListAsync();
        var batchId = Guid.NewGuid().ToString();
        var parts = new List<(string Number, byte[] Pdf, string OrderId)>();
        var skipped = new List<object>();
        foreach (var o in orders)
        {
            var conf = ConfidentialPolicy.HasConfidential(o);
            if (conf && !canConfidential)
            {
                skipped.Add(new { orderId = o.Id, o.OrderNumber, reason = "Конфіденційне дослідження: потрібне право та прапорець «включити конфіденційні»" });
                continue;
            }
            var pdf = await _reports.PdfAsync(o.Id, host, includeConfidential: conf && canConfidential);
            if (pdf == null) { skipped.Add(new { orderId = o.Id, o.OrderNumber, reason = "PDF недоступний" }); continue; }
            parts.Add((o.OrderNumber, pdf, o.Id));
        }
        foreach (var id in ids.Where(i => orders.All(o => o.Id != i))) skipped.Add(new { orderId = id, OrderNumber = (string?)null, reason = "Направлення не готове або не знайдено" });
        if (parts.Count == 0) throw new ConflictException("Жодного бланка не сформовано: усі направлення пропущено") { Code = "NOTHING_TO_PRINT" };

        var now = _clock.GetUtcNow().UtcDateTime;
        foreach (var p in parts)
        {
            _db.ReportDeliveries.Add(new LabReportDelivery { OrderId = p.OrderId, TargetType = "PRINT", Channel = ReportDeliveryChannels.Print, Status = ReportDeliveryStatuses.Printed, BatchId = batchId, SentAt = now, ByEmployeeId = _current.EmployeeId });
            await _audit.LogAccessAsync(ResultAccessActions.Print, "batch-print", p.OrderId, null, false, $"Пакетний друк {batchId[..8]}");
        }
        _audit.Log("BATCH_PRINT", "lab_report_delivery", batchId, null, new { orders = parts.Count, skipped = skipped.Count, f.DoctorId, f.PayerId, f.DepartmentId });
        await _db.SaveChangesAsync();

        var zip = string.Equals(req.Format, "zip", StringComparison.OrdinalIgnoreCase);
        if (zip)
        {
            using var ms = new MemoryStream();
            using (var za = new ZipArchive(ms, ZipArchiveMode.Create, true))
                foreach (var p in parts) { var e = za.CreateEntry($"{p.Number}.pdf"); using var s = e.Open(); s.Write(p.Pdf); }
            return new BatchResult(ms.ToArray(), "application/zip", $"blanks-{now:yyyyMMdd-HHmm}.zip", parts.Count, skipped.Count, batchId, skipped);
        }
        var list = new List<byte[]>();
        if (req.TitlePage)
        {
            var title = await TitlePageAsync(req, f, parts.Select(p => p.Number).ToList(), now, await ZoneAsync());
            list.Add(title);
        }
        list.AddRange(parts.Select(p => p.Pdf));
        return new BatchResult(PdfMerge.Merge(list), "application/pdf", $"blanks-{now:yyyyMMdd-HHmm}.pdf", parts.Count, skipped.Count, batchId, skipped);
    }

    private async Task<byte[]> TitlePageAsync(BatchPrintRequest req, BatchFilter f, List<string> numbers, DateTime now, TimeZoneInfo zone)
    {
        var lab = await _db.LabSettingsAsync();
        string? payer = null, doctor = null;
        if (!string.IsNullOrWhiteSpace(f.PayerId)) payer = await _db.Payers.AsNoTracking().Where(p => p.Id == f.PayerId).Select(p => p.Name).FirstOrDefaultAsync();
        if (!string.IsNullOrWhiteSpace(f.DoctorId)) doctor = await _db.Employees.AsNoTracking().Where(e => e.Id == f.DoctorId).Select(e => e.Caption).FirstOrDefaultAsync();
        var title = string.IsNullOrWhiteSpace(req.Title) ? "Пакет бланків результатів" : req.Title!;
        return Document.Create(c => c.Page(p =>
        {
            p.Size(PageSizes.A4); p.Margin(20, Unit.Millimetre); p.DefaultTextStyle(x => x.FontSize(11).FontFamily("Lato"));
            p.Content().Column(col =>
            {
                col.Spacing(6);
                col.Item().Text(lab?.Name ?? "Лабораторія").FontSize(14).Bold();
                col.Item().PaddingTop(30).Text(title).FontSize(20).Bold();
                col.Item().Text($"Сформовано: {now.ToLab(zone):dd.MM.yyyy HH:mm}");
                if (payer != null) col.Item().Text($"Організація: {payer}");
                if (doctor != null) col.Item().Text($"Лікар: {doctor}");
                if (!string.IsNullOrWhiteSpace(f.DepartmentId)) col.Item().Text($"Пункт реєстрації: {f.DepartmentId}");
                if (f.From.HasValue || f.To.HasValue) col.Item().Text($"Період: {(f.From?.ToString("dd.MM.yyyy") ?? "…")} – {(f.To?.ToString("dd.MM.yyyy") ?? "…")}");
                col.Item().Text($"Бланків у пакеті: {numbers.Count}").Bold();
                col.Item().PaddingTop(12).Text("Перелік направлень: " + string.Join(", ", numbers)).FontSize(9);
            });
        })).GeneratePdf();
    }

    /// <summary>Журнал доставки бланків: за замовленням або за період/каналом.</summary>
    public async Task<object> DeliveriesAsync(string? orderId, string? channel, string? status, DateTime? from, DateTime? to, int take = 200)
    {
        _policy.Require(nameof(ApplicationOperations.ReportBatchIssue));
        var q = _db.ReportDeliveries.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(orderId)) q = q.Where(d => d.OrderId == orderId);
        if (!string.IsNullOrWhiteSpace(channel)) q = q.Where(d => d.Channel == channel);
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(d => d.Status == status);
        if (from.HasValue) q = q.Where(d => d.CreatedOn >= from.Value);
        if (to.HasValue) q = q.Where(d => d.CreatedOn < to.Value);
        var rows = await q.OrderByDescending(d => d.CreatedOn).Take(Math.Clamp(take, 1, 1000)).ToListAsync();
        var oids = rows.Select(r => r.OrderId).Distinct().ToList();
        var nums = await _db.Orders.AsNoTracking().Where(o => oids.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.OrderNumber);
        return rows.Select(d => new
        {
            d.Id, d.OrderId, orderNumber = nums.GetValueOrDefault(d.OrderId), d.TargetType, d.TargetId, d.Channel, channelLabel = ReportDeliveryChannels.Label(d.Channel),
            d.Status, statusLabel = ReportDeliveryStatuses.Label(d.Status), d.BatchId, d.Attempts, d.SentAt, d.LastError, d.RecipientMasked, d.NextAttemptAt, createdOn = d.CreatedOn
        }).ToList();
    }

    // ------------------------------------------------------------------ налаштування автовідправки

    private static readonly string[] Modes = { "EACH", "EVERY_N_HOURS", "AT_TIME" };

    public async Task<object> SettingsAsync()
    {
        _policy.Require(nameof(ApplicationOperations.ReportDeliverySettings));
        var rows = await _db.ReportDeliverySettings.AsNoTracking().Where(s => s.RecordState != RecordStates.Deleted).OrderBy(s => s.TargetType).ThenBy(s => s.CreatedOn).ToListAsync();
        var payerIds = rows.Where(r => r.TargetType == "CLIENT").Select(r => r.TargetId).ToList();
        var docIds = rows.Where(r => r.TargetType == "DOCTOR").Select(r => r.TargetId).ToList();
        var payers = await _db.Payers.AsNoTracking().Where(p => payerIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name);
        var docs = await _db.Employees.AsNoTracking().Where(e => docIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Caption ?? "");
        return rows.Select(s => Dto(s, s.TargetType == "CLIENT" ? payers.GetValueOrDefault(s.TargetId) : docs.GetValueOrDefault(s.TargetId))).ToList();
    }

    private static object Dto(LabReportDeliverySetting s, string? target) => new
    {
        s.Id, s.TargetType, s.TargetId, targetName = target, s.Channel, channelLabel = ReportDeliveryChannels.Label(s.Channel), s.Mode, s.EveryHours, s.AtTime, s.Format, s.Email, s.WebhookUrl, s.IsActive, s.LastRunAt
    };

    public async Task<object> SaveSettingAsync(string? id, DeliverySettingRequest r)
    {
        _policy.Require(nameof(ApplicationOperations.ReportDeliverySettings));
        var type = (r.TargetType ?? "").ToUpperInvariant();
        if (type is not ("CLIENT" or "DOCTOR")) throw ValidationException.Field("targetType", "Контрагент: CLIENT (організація) або DOCTOR (лікар)");
        if (string.IsNullOrWhiteSpace(r.TargetId)) throw ValidationException.Field("targetId", "Оберіть контрагента");
        var channel = (r.Channel ?? "").ToUpperInvariant();
        if (!ReportDeliveryChannels.Auto.Contains(channel)) throw ValidationException.Field("channel", "Канал: PORTAL, EMAIL_LINK, EMAIL_ZIP, WEBHOOK");
        var mode = (r.Mode ?? "EACH").ToUpperInvariant();
        if (!Modes.Contains(mode)) throw ValidationException.Field("mode", "Момент відправки: EACH, EVERY_N_HOURS, AT_TIME");
        if (mode == "AT_TIME" && !TimeSpan.TryParse(r.AtTime, out _)) throw ValidationException.Field("atTime", "Вкажіть час у форматі HH:mm");
        if (mode == "EVERY_N_HOURS" && (r.EveryHours ?? 0) is < 1 or > 168) throw ValidationException.Field("everyHours", "Інтервал: від 1 до 168 годин");
        if (channel is ReportDeliveryChannels.EmailLink or ReportDeliveryChannels.EmailZip && !string.IsNullOrWhiteSpace(r.Email) && !r.Email.Contains('@')) throw ValidationException.Field("email", "Некоректна адреса");
        if (channel == ReportDeliveryChannels.Webhook)
        {
            var whErr = await ReportWebhookGuard.ValidateForSaveAsync(r.WebhookUrl, ReportWebhookOptions.From(_config));
            if (whErr != null) throw ValidationException.Field("webhookUrl", whErr);
        }
        if (type == "CLIENT" ? !await _db.Payers.AnyAsync(p => p.Id == r.TargetId) : !await _db.Employees.AnyAsync(e => e.Id == r.TargetId)) throw NotFoundException.For("Контрагент", r.TargetId);
        LabReportDeliverySetting s;
        if (id == null)
        {
            if (await _db.ReportDeliverySettings.AnyAsync(x => x.TargetType == type && x.TargetId == r.TargetId && x.RecordState != RecordStates.Deleted))
                throw new ConflictException("Для цього контрагента налаштування вже є — відредагуйте його") { Code = "SETTING_EXISTS" };
            s = new LabReportDeliverySetting { TargetType = type, TargetId = r.TargetId };
            _db.ReportDeliverySettings.Add(s);
        }
        else s = await _db.ReportDeliverySettings.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Налаштування автовідправки", id);
        s.Channel = channel; s.Mode = mode; s.EveryHours = r.EveryHours ?? s.EveryHours; s.AtTime = r.AtTime; s.Format = (r.Format ?? s.Format).ToUpperInvariant() == "COMBINED" ? "COMBINED" : "SEPARATE";
        s.Email = string.IsNullOrWhiteSpace(r.Email) ? null : r.Email.Trim(); s.WebhookUrl = string.IsNullOrWhiteSpace(r.WebhookUrl) ? null : r.WebhookUrl.Trim(); s.IsActive = r.IsActive ?? s.IsActive;
        _audit.Log(id == null ? "CREATE" : "UPDATE", "lab_report_delivery_setting", s.Id, null, new { s.TargetType, s.TargetId, s.Channel, s.Mode });
        await _db.SaveChangesAsync();
        return Dto(s, null);
    }

    public async Task DeleteSettingAsync(string id)
    {
        _policy.Require(nameof(ApplicationOperations.ReportDeliverySettings));
        var s = await _db.ReportDeliverySettings.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Налаштування автовідправки", id);
        s.RecordState = RecordStates.Deleted; s.IsActive = false;
        _audit.Log("DELETE", "lab_report_delivery_setting", s.Id, null, null);
        await _db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ рушій автовідправки

    /// <summary>Один прохід: за кожним активним налаштуванням відбирає готові бланки, що ще не відправлялися, і відправляє їх у момент, заданий налаштуванням.</summary>
    public async Task<int> RunDeliveriesAsync(CancellationToken ct = default)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var settings = await _db.ReportDeliverySettings.Where(s => s.IsActive && s.RecordState != RecordStates.Deleted).ToListAsync(ct);
        var processed = 0;
        foreach (var s in settings)
        {
            var due = s.Mode switch
            {
                "EVERY_N_HOURS" => s.LastRunAt == null || now - s.LastRunAt.Value >= TimeSpan.FromHours(Math.Max(1, s.EveryHours)),
                "AT_TIME" => TimeSpan.TryParse(s.AtTime, out var at) && now.TimeOfDay >= at && (s.LastRunAt == null || s.LastRunAt.Value.Date < now.Date),
                _ => true
            };
            var q = _db.Orders.Where(o => o.Status == OrderStatuses.Released && o.ReleasedAt != null && o.RecordState != RecordStates.Deleted && !o.IsAnonymous);
            q = s.TargetType == "DOCTOR" ? q.Where(o => o.DoctorId == s.TargetId) : q.Where(o => o.PayerId == s.TargetId);
            var done = _db.ReportDeliveries.Where(d => d.SettingId == s.Id && (d.Status == ReportDeliveryStatuses.Sent || d.Status == ReportDeliveryStatuses.Failed || d.Status == ReportDeliveryStatuses.Skipped
                || (d.NextAttemptAt != null && d.NextAttemptAt > now))).Select(d => d.OrderId);
            // не в строк — лише повтори (Queued/NotConfigured із настанням NextAttemptAt)
            if (!due)
            {
                var retry = _db.ReportDeliveries.Where(d => d.SettingId == s.Id && (d.Status == ReportDeliveryStatuses.Queued || d.Status == ReportDeliveryStatuses.NotConfigured)).Select(d => d.OrderId);
                q = q.Where(o => retry.Contains(o.Id));
            }
            var orders = await q.Where(o => !done.Contains(o.Id)).OrderBy(o => o.ReleasedAt).Take(200).ToListAsync(ct);
            if (orders.Count > 0) processed += await DeliverAsync(s, orders, now, ct);
            if (!due) { await _db.SaveChangesAsync(ct); continue; }
            if (s.Mode != "EACH") s.LastRunAt = now;
            await _db.SaveChangesAsync(ct);
        }
        return processed;
    }

    private async Task<int> DeliverAsync(LabReportDeliverySetting s, List<LabOrder> orders, DateTime now, CancellationToken ct)
    {
        var payerAllows = s.TargetType == "CLIENT" && await _db.Payers.AsNoTracking().AnyAsync(p => p.Id == s.TargetId && p.AllowConfidentialPortal, ct);
        var ids = orders.Select(o => o.Id).ToList();
        var existing = await _db.ReportDeliveries.Where(d => d.SettingId == s.Id && ids.Contains(d.OrderId)).ToListAsync(ct);
        var rows = new List<(LabOrder Order, LabReportDelivery Row)>();
        foreach (var o in orders)
        {
            var row = existing.FirstOrDefault(d => d.OrderId == o.Id) ?? _db.ReportDeliveries.Add(new LabReportDelivery
            { OrderId = o.Id, TargetType = s.TargetType, TargetId = s.TargetId, Channel = s.Channel, SettingId = s.Id, Status = ReportDeliveryStatuses.Queued }).Entity;
            rows.Add((o, row));
        }
        // конфіденційні замовлення — не автовідправляємо без дозволу договору клієнта
        var withTests = await _db.Orders.AsNoTracking().Include(o => o.Tests).ThenInclude(t => t.Test).Include(o => o.Tests).ThenInclude(t => t.Profile).Where(o => ids.Contains(o.Id)).ToListAsync(ct);
        var conf = withTests.Where(ConfidentialPolicy.HasConfidential).Select(o => o.Id).ToHashSet();
        var ready = new List<(LabOrder Order, LabReportDelivery Row, byte[] Pdf)>();
        foreach (var (o, row) in rows)
        {
            if (conf.Contains(o.Id) && !payerAllows)
            { row.Status = ReportDeliveryStatuses.Skipped; row.LastError = "Конфіденційне дослідження: автовідправка заборонена (немає дозволу в договорі клієнта)"; continue; }
            var pdf = await _reports.PdfAsync(o.Id, null, includeConfidential: conf.Contains(o.Id), confidentialAuthorized: conf.Contains(o.Id));
            if (pdf == null) { row.Status = ReportDeliveryStatuses.Failed; row.LastError = "PDF недоступний"; continue; }
            ready.Add((o, row, pdf));
        }
        if (ready.Count > 0) await SendGroupAsync(s, ready, now, ct);
        return ready.Count;
    }

    private async Task SendGroupAsync(LabReportDeliverySetting s, List<(LabOrder Order, LabReportDelivery Row, byte[] Pdf)> ready, DateTime now, CancellationToken ct)
    {
        // одержувач: налаштована адреса, інакше e-mail організації / лікаря
        var to = s.Email;
        if (string.IsNullOrWhiteSpace(to) && s.Channel is ReportDeliveryChannels.EmailLink or ReportDeliveryChannels.EmailZip)
            to = s.TargetType == "CLIENT" ? await _db.Payers.AsNoTracking().Where(p => p.Id == s.TargetId).Select(p => p.Email).FirstOrDefaultAsync(ct) : null; // e-mail лікаря — лише з налаштування
        var batch = Guid.NewGuid().ToString();
        var numbers = ready.Select(r => r.Order.OrderNumber).ToList();
        MailResult? res = null;
        string? webhookError = null; var webhookOk = false;
        switch (s.Channel)
        {
            case ReportDeliveryChannels.Portal:
                // кабінет лікаря/клініки читає готові результати напряму; фіксуємо факт публікації
                foreach (var r in ready) Mark(r.Row, ReportDeliveryStatuses.Sent, now, "портал", batch);
                return;
            case ReportDeliveryChannels.EmailLink:
            {
                var link = (_config["Lab:PublicBaseUrl"] ?? "").TrimEnd('/') + "/partner";
                res = await _mailer.SendAsync(Split(to), $"Результати досліджень готові ({numbers.Count})", $"Готові результати за направленнями: {string.Join(", ", numbers)}.\nПереглянути й роздрукувати бланки: {link}\nЦей лист сформовано автоматично.", null, ct);
                break;
            }
            case ReportDeliveryChannels.EmailZip:
            {
                IEnumerable<MailAttachment> att;
                if (s.Format == "COMBINED") att = new[] { new MailAttachment($"blanks-{now:yyyyMMdd}.pdf", PdfMerge.Merge(ready.Select(r => r.Pdf)), "application/pdf") };
                else
                {
                    using var ms = new MemoryStream();
                    using (var za = new ZipArchive(ms, ZipArchiveMode.Create, true)) foreach (var r in ready) { var e = za.CreateEntry($"{r.Order.OrderNumber}.pdf"); using var st = e.Open(); st.Write(r.Pdf); }
                    att = new[] { new MailAttachment($"blanks-{now:yyyyMMdd}.zip", ms.ToArray(), "application/zip") };
                }
                res = await _mailer.SendAsync(Split(to), $"Бланки результатів ({numbers.Count})", $"У вкладенні бланки за направленнями: {string.Join(", ", numbers)}.\nЦей лист сформовано автоматично.", att, ct);
                break;
            }
            case ReportDeliveryChannels.Webhook:
                try
                {
                    var payload = ready.Select(r => new { orderId = r.Order.Id, orderNumber = r.Order.OrderNumber, releasedAt = r.Order.ReleasedAt, pdfBase64 = Convert.ToBase64String(r.Pdf) });
                    var code = await ReportWebhookGuard.PostJsonAsync(s.WebhookUrl, new { kind = "report-delivery", batchId = batch, items = payload }, ReportWebhookOptions.From(_config), ct);
                    webhookOk = code is >= 200 and < 300; webhookError = webhookOk ? null : $"Вебхук повернув {code}";
                }
                catch (WebhookBlockedException ex) { webhookError = ex.Message; }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception ex) { webhookError = "Вебхук недоступний: " + (ex.Message.Length > 200 ? ex.Message[..200] : ex.Message); }
                break;
        }
        var ok = res?.Ok ?? webhookOk;
        var notConfigured = res?.NotConfigured == true;
        var transient = res?.Transient ?? !webhookOk;
        var error = res?.Error ?? webhookError;
        var masked = s.Channel == ReportDeliveryChannels.Webhook ? "вебхук" : string.Join(", ", Split(to).Select(ReportMailer.Mask));
        foreach (var r in ready)
        {
            r.Row.Attempts++;
            r.Row.RecipientMasked = masked;
            if (ok) { r.Row.Status = ReportDeliveryStatuses.Sent; r.Row.SentAt = now; r.Row.BatchId = batch; r.Row.LastError = null; r.Row.NextAttemptAt = null; }
            else if (notConfigured) { r.Row.Status = ReportDeliveryStatuses.NotConfigured; r.Row.LastError = error; r.Row.NextAttemptAt = now.AddMinutes(30); }
            else if (!transient || r.Row.Attempts >= MaxAttempts) { r.Row.Status = ReportDeliveryStatuses.Failed; r.Row.LastError = error; r.Row.NextAttemptAt = null; }
            else { r.Row.Status = ReportDeliveryStatuses.Queued; r.Row.LastError = error; r.Row.NextAttemptAt = now.AddMinutes(15 * r.Row.Attempts); }
        }
    }

    private static void Mark(LabReportDelivery row, string status, DateTime now, string recipient, string batch)
    { row.Status = status; row.SentAt = now; row.RecipientMasked = recipient; row.BatchId = batch; row.Attempts++; }

    private static IEnumerable<string> Split(string? s) => (s ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    // ------------------------------------------------------------------ акт передачі

    public async Task<LabReportHandoverAct> CreateHandoverAsync(HandoverRequest r, string? host)
    {
        _policy.Require(nameof(ApplicationOperations.ReportBatchIssue));
        if (r.OrderIds.Count == 0) throw ValidationException.Field("orderIds", "Оберіть направлення для передачі");
        if (string.IsNullOrWhiteSpace(r.RecipientName)) throw ValidationException.Field("recipientName", "Вкажіть, кому передаються бланки (ПІБ кур'єра/представника)");
        var orders = await _db.Orders.AsNoTracking().Include(o => o.Patient).Where(o => r.OrderIds.Contains(o.Id) && o.Status == OrderStatuses.Released).OrderBy(o => o.OrderNumber).ToListAsync();
        if (orders.Count == 0) throw new ConflictException("Серед обраних немає готових направлень") { Code = "NOTHING_TO_PRINT" };
        var now = _clock.GetUtcNow().UtcDateTime;
        var zone = await ZoneAsync();
        var seq = await _db.ReportHandoverActs.CountAsync() + 1;
        var number = $"АП-{now.ToLab(zone):yyyyMM}-{seq:D4}";
        while (await _db.ReportHandoverActs.AnyAsync(a => a.Number == number)) number = $"АП-{now.ToLab(zone):yyyyMM}-{++seq:D4}";
        var sheets = 0;
        foreach (var o in orders)
        {
            var pdf = await _reports.PdfAsync(o.Id, host);
            sheets += pdf == null ? 1 : Math.Max(1, PdfMerge.CountPages(pdf));
        }
        var payer = r.PayerId == null ? null : await _db.Payers.AsNoTracking().Where(p => p.Id == r.PayerId).Select(p => p.Name).FirstOrDefaultAsync();
        var lab = await _db.LabSettingsAsync();
        var by = _current.FullName ?? _current.EmployeeId;
        var pdfAct = Document.Create(c => c.Page(p =>
        {
            p.Size(PageSizes.A4); p.Margin(15, Unit.Millimetre); p.DefaultTextStyle(x => x.FontSize(10).FontFamily("Lato"));
            p.Content().Column(col =>
            {
                col.Spacing(6);
                col.Item().Text(lab?.Name ?? "Лабораторія").Bold().FontSize(12);
                col.Item().Text($"Акт передачі бланків результатів № {number}").Bold().FontSize(15);
                col.Item().Text($"Дата: {now.ToLab(zone):dd.MM.yyyy HH:mm}");
                if (payer != null) col.Item().Text($"Організація: {payer}");
                col.Item().Text($"Передав: {by}    Прийняв: {r.RecipientName}");
                col.Item().Text($"Направлень: {orders.Count}, аркушів: {sheets}").Bold();
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(cd => { cd.ConstantColumn(28); cd.RelativeColumn(2); cd.RelativeColumn(4); cd.RelativeColumn(2); });
                    t.Header(h => { foreach (var x in new[] { "№", "Направлення", "Пацієнт", "Видано" }) h.Cell().Border(0.5f).Padding(3).Text(x).Bold(); });
                    var i = 0;
                    foreach (var o in orders)
                    {
                        i++;
                        t.Cell().Border(0.5f).Padding(3).Text(i.ToString());
                        t.Cell().Border(0.5f).Padding(3).Text(o.OrderNumber);
                        t.Cell().Border(0.5f).Padding(3).Text(ConfidentialPolicy.PrintedPatientName(o));
                        t.Cell().Border(0.5f).Padding(3).Text(o.ReleasedAt?.ToLab(zone).ToString("dd.MM.yyyy HH:mm") ?? "");
                    }
                });
                col.Item().PaddingTop(30).Row(row => { row.RelativeItem().Text("Передав: ____________________"); row.RelativeItem().Text("Прийняв: ____________________"); });
            });
        })).GeneratePdf();
        var act = new LabReportHandoverAct
        {
            Number = number, ActDate = now, PayerId = r.PayerId, RecipientName = r.RecipientName.Trim(), HandedById = _current.EmployeeId,
            OrderIdsJson = JsonSerializer.Serialize(orders.Select(o => o.Id)), OrdersCount = orders.Count, Sheets = sheets, Pdf = pdfAct,
            Sha256 = Convert.ToHexString(SHA256.HashData(pdfAct)).ToLowerInvariant()
        };
        _db.ReportHandoverActs.Add(act);
        foreach (var o in orders)
            _db.ReportDeliveries.Add(new LabReportDelivery { OrderId = o.Id, TargetType = "HANDOVER", TargetId = act.Id, Channel = ReportDeliveryChannels.Print, Status = ReportDeliveryStatuses.Printed, BatchId = act.Id, SentAt = now, ByEmployeeId = _current.EmployeeId, RecipientMasked = r.RecipientName.Trim() });
        _audit.Log("HANDOVER_ACT", "lab_report_handover_act", act.Id, null, new { number, orders = orders.Count, sheets, r.RecipientName });
        await _db.SaveChangesAsync();
        return act;
    }

    public async Task<object> HandoverActsAsync(DateTime? from, DateTime? to)
    {
        _policy.Require(nameof(ApplicationOperations.ReportBatchIssue));
        var q = _db.ReportHandoverActs.AsNoTracking().AsQueryable();
        if (from.HasValue) q = q.Where(a => a.ActDate >= from.Value);
        if (to.HasValue) q = q.Where(a => a.ActDate < to.Value);
        return await q.OrderByDescending(a => a.ActDate).Take(200).Select(a => new { a.Id, a.Number, a.ActDate, a.PayerId, a.RecipientName, a.OrdersCount, a.Sheets, a.Sha256 }).ToListAsync();
    }

    public async Task<LabReportHandoverAct> HandoverActAsync(string id)
    {
        _policy.Require(nameof(ApplicationOperations.ReportBatchIssue));
        return await _db.ReportHandoverActs.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id || a.Number == id) ?? throw NotFoundException.For("Акт передачі", id);
    }

    // ------------------------------------------------------------------ журнал друку бланків (FR-TND-029)

    /// <summary>Журнал друку/вивантаження бланків направлення: дата й час, користувач, канал, версія бланка (архів) — для картки направлення.</summary>
    public async Task<object> PrintLogAsync(string orderId)
    {
        if (!_policy.Can(nameof(ApplicationOperations.ResultAccessLogRead))) _policy.Require(nameof(ApplicationOperations.ReportBatchIssue));
        var order = await _db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == orderId || o.OrderNumber == orderId) ?? throw NotFoundException.For("Замовлення", orderId);
        var acts = new[] { ResultAccessActions.Print, ResultAccessActions.Export, ResultAccessActions.Issue };
        var log = await _db.ResultAccessLog.AsNoTracking().Where(a => a.OrderId == order.Id && acts.Contains(a.Action)).ToListAsync();
        var versions = await _db.ReportArchive.AsNoTracking().Where(a => a.OrderId == order.Id).OrderBy(a => a.VersionNo).Select(a => new { a.VersionNo, a.CreatedOn, a.TemplateVersion }).ToListAsync();
        var deliveries = await _db.ReportDeliveries.AsNoTracking().Where(d => d.OrderId == order.Id && (d.Status == ReportDeliveryStatuses.Sent || d.Status == ReportDeliveryStatuses.Printed)).ToListAsync();
        var emp = await _db.Employees.AsNoTracking().ToDictionaryAsync(e => e.Id, e => e.Caption ?? "");
        int? VersionAt(DateTime at) => versions.Where(v => v.CreatedOn <= at).Select(v => (int?)v.VersionNo).LastOrDefault() ?? versions.Select(v => (int?)v.VersionNo).FirstOrDefault();
        var rows = log.Select(a => new { at = a.At, employee = a.EmployeeName ?? a.EmployeeId, channel = a.Channel, action = ResultAccessActions.Label(a.Action), version = VersionAt(a.At), comment = a.Comment })
            .Concat(deliveries.Select(d => new { at = d.SentAt ?? d.CreatedOn, employee = d.ByEmployeeId != null ? emp.GetValueOrDefault(d.ByEmployeeId) : "автоматично", channel = d.Channel, action = ReportDeliveryChannels.Label(d.Channel), version = VersionAt(d.SentAt ?? d.CreatedOn), comment = d.RecipientMasked }))
            .OrderByDescending(r => r.at).ToList();
        return new { orderId = order.Id, order.OrderNumber, items = rows };
    }
}
