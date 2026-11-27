// План роботи на час простою ЛІС (ISO 15189 7.6.4, ТЗ 28.16):
//  * FR-TL-022 — СОП «Робота при недоступності ЛІС» з реєстру СОП (target PROCESS/DOWNTIME) і друк порожніх паперових форм;
//  * FR-TL-023 — резервний пул штрихкодів пункту забору (видача фіксується) і реєстрація заднім числом (OrderService.ApplyBackdatedAsync);
//  * FR-TL-024 — інцидент простою: екран «Після простою» (результати буфера коннектора, замовлення заднім числом, неприв'язані результати),
//    позначка «звірено» (аудит) і запис у журнал невідповідностей (CAPA, категорія «ІТ») з тривалістю.
using System.Text;
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Core.Barcodes;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class ReserveRangeRequest
{
    public string DivisionId { get; set; } = "";
    /// <summary>Кількість номерів (1…2000).</summary>
    public int Count { get; set; } = 100;
    /// <summary>Префікс резервних штрихкодів (латиниця/цифри, 1–4 символи); типово «R».</summary>
    public string? Prefix { get; set; }
    public string? IssuedTo { get; set; }
    public string? Note { get; set; }
}

public sealed class DowntimeIncidentRequest
{
    public DateTime? StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public string? Reason { get; set; }
}

public sealed class DowntimeReconcileRequest
{
    public string? Note { get; set; }
    /// <summary>Створити запис CAPA (типово так).</summary>
    public bool CreateCapa { get; set; } = true;
}

/// <summary>Резервні штрихкоди: формат {prefix}{число з нулями до digits}; номер має належати виданому (ISSUED) діапазону й бути не використаним.</summary>
public static class ReserveBarcodePool
{
    public const string DefaultPrefix = "R";
    public const int DefaultDigits = 8;

    public static string Format(LabReserveBarcodeRange r, long n) => r.Prefix + n.ToString(new string('0', r.Digits));

    public static async Task<LabReserveBarcodeRange> ResolveAsync(LisDbContext db, string barcode)
    {
        if (string.IsNullOrWhiteSpace(barcode)) throw ValidationException.Field("reserveBarcodes", "Порожній резервний штрихкод");
        var ranges = await db.ReserveBarcodeRanges.AsNoTracking().Where(r => r.Status == "ISSUED" && r.RecordState != RecordStates.Deleted).ToListAsync();
        var range = ranges.FirstOrDefault(r => barcode.StartsWith(r.Prefix, StringComparison.Ordinal) && barcode.Length == r.Prefix.Length + r.Digits
                                               && long.TryParse(barcode[r.Prefix.Length..], out var n) && n >= r.RangeFrom && n <= r.RangeTo)
            ?? throw new ConflictException($"Штрихкод {barcode} не належить жодному виданому резервному діапазону") { Code = "RESERVE_BARCODE_UNKNOWN" };
        if (await db.Samples.AnyAsync(s => s.Barcode == barcode || s.ExternalBarcode == barcode))
            throw new ConflictException($"Резервний штрихкод {barcode} уже використано") { Code = "BARCODE_IN_USE" };
        return range;
    }
}

public sealed class DowntimeService
{
    /// <summary>Посилання СОП «Робота при недоступності ЛІС» у реєстрі СОП: target_kind=PROCESS, target_code=DOWNTIME.</summary>
    public const string SopTargetKind = "PROCESS", SopTargetCode = "DOWNTIME";
    public static readonly string[] FormKinds = { "referral", "registration-journal", "results-journal" };

    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly NonconformityService _nonconformities;

    public DowntimeService(LisDbContext db, IAuditService audit, ICurrentEmployee current, NonconformityService nonconformities)
    {
        _db = db; _audit = audit; _current = current; _nonconformities = nonconformities;
    }

    // ------------------------------------------------------------------ FR-TL-022: СОП і паперові форми
    /// <summary>Довідка для меню «Простій»: чинні СОП простою з реєстру, перелік форм, відкритий інцидент.</summary>
    public async Task<object> OverviewAsync()
    {
        var sops = await _db.Sops.AsNoTracking()
            .Where(s => s.RecordState != RecordStates.Deleted && s.Status != "ARCHIVED" && s.TargetKind == SopTargetKind && s.TargetCode == SopTargetCode)
            .OrderByDescending(s => s.Status == "ACTIVE").ThenByDescending(s => s.EffectiveFrom)
            .Select(s => new { s.Id, s.Code, s.Title, s.Version, s.Status, s.DocumentUrl, s.Description, s.EffectiveFrom }).ToListAsync();
        var open = await _db.DowntimeIncidents.AsNoTracking().Where(d => d.Status == "OPEN" && d.RecordState != RecordStates.Deleted).OrderByDescending(d => d.StartedAt).FirstOrDefaultAsync();
        return new
        {
            sops, sopRegistered = sops.Count > 0,
            sopHint = sops.Count > 0 ? null : "СОП «Робота при недоступності ЛІС» не зареєстровано: додайте його в реєстр СОП з прив'язкою «Процес» = DOWNTIME (текст-зразок — docs/regulations/SOP_DOWNTIME.md)",
            forms = new[]
            {
                new { kind = "referral", title = "Направлення на лабораторне дослідження (паперове)" },
                new { kind = "registration-journal", title = "Журнал реєстрації замовлень на час простою" },
                new { kind = "results-journal", title = "Журнал результатів на час простою" }
            },
            openIncident = open == null ? null : IncidentDto(open)
        };
    }

    /// <summary>Порожня паперова форма для друку заздалегідь (HTML, A4).</summary>
    public async Task<string> FormHtmlAsync(string kind, int rows = 25)
    {
        kind = (kind ?? "").Trim().ToLowerInvariant();
        if (!FormKinds.Contains(kind)) throw NotFoundException.For("Форма простою", kind);
        rows = Math.Clamp(rows, 5, 60);
        var lab = await _db.LabSettingsAsync();
        Func<string, string> h = s => System.Net.WebUtility.HtmlEncode(s);
        var sb = new StringBuilder();
        sb.Append("<!doctype html><html lang=\"uk\"><head><meta charset=\"utf-8\"><title>Форма простою</title><style>")
          .Append("body{font-family:Arial,sans-serif;font-size:12px;margin:16px}h2{margin:4px 0 8px;font-size:16px}table{border-collapse:collapse;width:100%}")
          .Append("td,th{border:1px solid #444;padding:4px;height:22px;vertical-align:top}th{background:#eee;font-size:11px}.meta{margin-bottom:8px}.box{display:inline-block;width:14px;height:14px;border:1px solid #444;margin-right:4px;vertical-align:middle}")
          .Append("@media print{.noprint{display:none}}</style></head><body>")
          .Append("<div class=\"meta\"><b>").Append(h(lab?.Name ?? "Лабораторія")).Append("</b> · ПРОСТІЙ ЛІС — заповнюється вручну, після відновлення вноситься в систему з позначкою «введено заднім числом»</div>");
        switch (kind)
        {
            case "referral":
                sb.Append("<h2>Направлення на лабораторне дослідження</h2><table>")
                  .Append("<tr><td style=\"width:35%\">ПІБ пацієнта</td><td></td></tr><tr><td>Дата народження</td><td></td></tr><tr><td>Документ / телефон</td><td></td></tr>")
                  .Append("<tr><td>Пункт забору</td><td></td></tr><tr><td>Лікар-направник, заклад</td><td></td></tr><tr><td>Діагноз (МКХ-10)</td><td></td></tr>")
                  .Append("<tr><td>CITO</td><td><span class=\"box\"></span>так</td></tr><tr><td>Дослідження</td><td style=\"height:120px\"></td></tr>")
                  .Append("<tr><td>Ідентифікація пацієнта (2 ідентифікатори)</td><td><span class=\"box\"></span>ПІБ + дата народження &nbsp; <span class=\"box\"></span>ПІБ + документ</td></tr>")
                  .Append("<tr><td>Фактичний час забору</td><td></td></tr><tr><td>Резервні штрихкоди пробірок (наклеїти)</td><td style=\"height:90px\"></td></tr>")
                  .Append("<tr><td>Медсестра (ПІБ, підпис)</td><td></td></tr></table>");
                break;
            case "registration-journal":
                sb.Append("<h2>Журнал реєстрації замовлень на час простою</h2><table><tr><th>№</th><th>Дата, час забору</th><th>ПІБ пацієнта</th><th>Дата народження</th><th>Дослідження</th><th>Резервні штрихкоди</th><th>CITO</th><th>Медсестра</th><th>Внесено в ЛІС (№ замовлення)</th></tr>");
                for (var i = 1; i <= rows; i++) sb.Append("<tr><td>").Append(i).Append("</td><td></td><td></td><td></td><td></td><td></td><td></td><td></td><td></td></tr>");
                sb.Append("</table>");
                break;
            default:
                sb.Append("<h2>Журнал результатів на час простою</h2><table><tr><th>№</th><th>Штрихкод</th><th>ПІБ пацієнта</th><th>Показник</th><th>Результат</th><th>Од.</th><th>Прилад</th><th>Час вимірювання</th><th>Виконавець</th><th>Повідомлено (критичні)</th><th>Внесено в ЛІС</th></tr>");
                for (var i = 1; i <= rows; i++) sb.Append("<tr><td>").Append(i).Append("</td><td></td><td></td><td></td><td></td><td></td><td></td><td></td><td></td><td></td><td></td></tr>");
                sb.Append("</table>");
                break;
        }
        sb.Append("<p class=\"noprint\"><button onclick=\"window.print()\">Друк</button></p></body></html>");
        return sb.ToString();
    }

    // ------------------------------------------------------------------ FR-TL-023: резервний пул штрихкодів
    public async Task<object> IssueRangeAsync(ReserveRangeRequest req)
    {
        var division = await _db.Divisions.AsNoTracking().FirstOrDefaultAsync(d => d.Id == req.DivisionId) ?? throw ValidationException.Field("divisionId", "Пункт забору не знайдено");
        if (req.Count is < 1 or > 2000) throw ValidationException.Field("count", "Кількість номерів: 1…2000");
        var prefix = string.IsNullOrWhiteSpace(req.Prefix) ? ReserveBarcodePool.DefaultPrefix : req.Prefix.Trim().ToUpperInvariant();
        if (prefix.Length > 4 || !prefix.All(char.IsAsciiLetterOrDigit) || !char.IsAsciiLetter(prefix[0])) throw ValidationException.Field("prefix", "Префікс: 1–4 латинські літери/цифри, починається з літери");
        // діапазони одного префікса не перетинаються: наступний починається після максимального виданого
        var last = await _db.ReserveBarcodeRanges.Where(r => r.Prefix == prefix).MaxAsync(r => (long?)r.RangeTo) ?? 0;
        var range = new LabReserveBarcodeRange
        {
            DivisionId = division.Id, Prefix = prefix, Digits = ReserveBarcodePool.DefaultDigits, RangeFrom = last + 1, RangeTo = last + req.Count,
            IssuedAt = DateTime.UtcNow, IssuedById = _current.EmployeeId, IssuedTo = Trim(req.IssuedTo), Note = Trim(req.Note), TenantId = _db.CurrentTenantId
        };
        _db.ReserveBarcodeRanges.Add(range);
        _audit.Log("ISSUE", "lab_reserve_barcode_range", range.Id, null, new { division = division.Name, from = ReserveBarcodePool.Format(range, range.RangeFrom), to = ReserveBarcodePool.Format(range, range.RangeTo), range.IssuedTo });
        await _db.SaveChangesAsync();
        return await RangeDtoAsync(range, division.Name);
    }

    public async Task<List<object>> RangesAsync(string? divisionId)
    {
        var q = _db.ReserveBarcodeRanges.AsNoTracking().Include(r => r.Division).Where(r => r.RecordState != RecordStates.Deleted);
        if (!string.IsNullOrWhiteSpace(divisionId)) q = q.Where(r => r.DivisionId == divisionId);
        var list = await q.OrderByDescending(r => r.IssuedAt).ToListAsync();
        var result = new List<object>();
        foreach (var r in list) result.Add(await RangeDtoAsync(r, r.Division?.Name));
        return result;
    }

    public async Task<object> CloseRangeAsync(string id)
    {
        var r = await _db.ReserveBarcodeRanges.FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Резервний діапазон", id);
        if (r.Status == "CLOSED") throw new ConflictException("Діапазон уже закрито");
        r.Status = "CLOSED";
        _audit.Log("CLOSE", "lab_reserve_barcode_range", r.Id, new { status = "ISSUED" }, new { r.Status });
        await _db.SaveChangesAsync();
        return await RangeDtoAsync(r, null);
    }

    /// <summary>Аркуш етикеток резервного діапазону (HTML, Code128) — друкується заздалегідь і зберігається на пункті забору.</summary>
    public async Task<string> RangeLabelsHtmlAsync(string id)
    {
        var r = await _db.ReserveBarcodeRanges.AsNoTracking().Include(x => x.Division).FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFoundException.For("Резервний діапазон", id);
        Func<string, string> h = s => System.Net.WebUtility.HtmlEncode(s);
        var sb = new StringBuilder("<!doctype html><html lang=\"uk\"><head><meta charset=\"utf-8\"><title>Резервні штрихкоди</title><style>body{font-family:Arial;font-size:10px}.l{display:inline-block;width:46mm;height:24mm;border:1px dashed #bbb;margin:1mm;text-align:center;overflow:hidden}.l svg{max-width:44mm;height:15mm}</style></head><body>");
        sb.Append("<p>Резерв ЛІС · ").Append(h(r.Division?.Name ?? "")).Append(" · видано ").Append(r.IssuedAt.ToLocalTime().ToString("dd.MM.yyyy")).Append(" · ").Append(h(r.IssuedTo ?? "")).Append("</p>");
        for (var n = r.RangeFrom; n <= r.RangeTo; n++)
        {
            var code = ReserveBarcodePool.Format(r, n);
            sb.Append("<div class=\"l\">").Append(Code128Svg.Render(code, 40, 1, true)).Append("<div>РЕЗЕРВ · ").Append(h(r.Division?.Name ?? "")).Append("</div></div>");
        }
        return sb.Append("</body></html>").ToString();
    }

    private async Task<object> RangeDtoAsync(LabReserveBarcodeRange r, string? divisionName)
    {
        var used = await _db.Samples.AsNoTracking().Where(s => s.IsReserveBarcode && s.Barcode.StartsWith(r.Prefix)).Select(s => s.Barcode).ToListAsync();
        var usedInRange = used.Count(b => b.Length == r.Prefix.Length + r.Digits && long.TryParse(b[r.Prefix.Length..], out var n) && n >= r.RangeFrom && n <= r.RangeTo);
        return new
        {
            r.Id, r.DivisionId, divisionName, r.Prefix, r.Digits, r.RangeFrom, r.RangeTo, first = ReserveBarcodePool.Format(r, r.RangeFrom), last = ReserveBarcodePool.Format(r, r.RangeTo),
            count = r.RangeTo - r.RangeFrom + 1, used = usedInRange, r.IssuedAt, r.IssuedById, r.IssuedTo, r.Status, r.Note
        };
    }

    // ------------------------------------------------------------------ FR-TL-024: інцидент простою і звірка
    public async Task<List<object>> IncidentsAsync() =>
        (await _db.DowntimeIncidents.AsNoTracking().Where(d => d.RecordState != RecordStates.Deleted).OrderByDescending(d => d.StartedAt).Take(200).ToListAsync()).Select(IncidentDto).ToList();

    public async Task<object> CreateIncidentAsync(DowntimeIncidentRequest req)
    {
        var started = Utc(req.StartedAt) ?? throw ValidationException.Field("startedAt", "Вкажіть початок простою");
        var ended = Utc(req.EndedAt);
        Validate(started, ended);
        var d = new LabDowntimeIncident { StartedAt = started, EndedAt = ended, Reason = Trim(req.Reason), TenantId = _db.CurrentTenantId };
        _db.DowntimeIncidents.Add(d);
        _audit.Log("CREATE", "lab_downtime_incident", d.Id, null, new { started, ended, d.Reason });
        await _db.SaveChangesAsync();
        return IncidentDto(d);
    }

    public async Task<object> UpdateIncidentAsync(string id, DowntimeIncidentRequest req)
    {
        var d = await LoadIncidentAsync(id);
        if (d.Status == "RECONCILED") throw new ConflictException("Інцидент уже звірено — період не змінюється") { Code = "DOWNTIME_RECONCILED" };
        var before = new { d.StartedAt, d.EndedAt, d.Reason };
        if (req.StartedAt.HasValue) d.StartedAt = Utc(req.StartedAt)!.Value;
        if (req.EndedAt.HasValue) d.EndedAt = Utc(req.EndedAt);
        if (req.Reason != null) d.Reason = Trim(req.Reason);
        Validate(d.StartedAt, d.EndedAt);
        _audit.Log("UPDATE", "lab_downtime_incident", d.Id, before, new { d.StartedAt, d.EndedAt, d.Reason });
        await _db.SaveChangesAsync();
        return IncidentDto(d);
    }

    /// <summary>
    /// Екран «Після простою»: результати приладів, виміряні в період простою (надійшли з офлайн-буфера коннектора), замовлення, введені заднім числом
    /// (фактичний забір у періоді), неприв'язані результати приладів за період (FR-GAP-076), і підсумок повноти.
    /// </summary>
    public async Task<object> ReconciliationAsync(string id)
    {
        var d = await LoadIncidentAsync(id);
        var from = d.StartedAt;
        var to = d.EndedAt ?? DateTime.UtcNow;
        var buffered = await _db.Results.AsNoTracking()
            .Where(r => r.AnalyzerId != null && r.MeasuredAt >= from && r.MeasuredAt <= to)
            .OrderBy(r => r.MeasuredAt)
            .Select(r => new
            {
                r.Id, r.OrderTestId, testCode = r.OrderTest!.TestCode, orderId = r.OrderTest.OrderId, orderNumber = r.OrderTest.Order!.OrderNumber, barcode = r.OrderTest.Sample!.Barcode,
                analyzerName = r.Analyzer!.Name, r.MeasuredAt, r.EnteredAt, r.Flag, status = r.OrderTest.Status
            }).Take(2000).ToListAsync();
        var backdated = await _db.Orders.AsNoTracking()
            .Where(o => o.IsBackdated && o.RecordState != RecordStates.Deleted && o.Samples.Any(s => s.CollectedAt >= from && s.CollectedAt <= to))
            .OrderBy(o => o.OrderDatetime)
            .Select(o => new
            {
                o.Id, o.OrderNumber, o.OrderDatetime, o.CreatedOn, o.Status, o.BackdatedReason, patientName = o.Patient!.Caption,
                barcodes = o.Samples.Select(s => s.Barcode).ToList(), testsTotal = o.Tests.Count, testsWithResult = o.Tests.Count(t => t.Result != null)
            }).Take(2000).ToListAsync();
        var unmatched = await _db.UnmatchedResults.AsNoTracking()
            .Where(u => (u.MeasuredAt >= from && u.MeasuredAt <= to) || (u.MeasuredAt == null && u.ReceivedAt >= from && u.ReceivedAt <= to))
            .OrderBy(u => u.MeasuredAt ?? u.ReceivedAt)
            .Select(u => new { u.Id, u.Barcode, u.AnalyzerCode, u.Value, u.Unit, u.MeasuredAt, u.ReceivedAt, u.Reason, u.IsLinked }).Take(2000).ToListAsync();
        var summary = new
        {
            durationMinutes = (int)Math.Round((to - from).TotalMinutes),
            bufferedResults = buffered.Count,
            bufferedDeliveredLate = buffered.Count(r => r.EnteredAt > (d.EndedAt ?? to)),
            backdatedOrders = backdated.Count,
            backdatedOrdersWithoutResults = backdated.Count(o => o.testsWithResult < o.testsTotal),
            unmatchedResults = unmatched.Count,
            unmatchedOpen = unmatched.Count(u => !u.IsLinked)
        };
        return new { incident = IncidentDto(d), summary, bufferedResults = buffered, backdatedOrders = backdated, unmatchedResults = unmatched, complete = summary.unmatchedOpen == 0 };
    }

    /// <summary>Позначка «звірено» (аудит RECONCILE) і запис інциденту в журнал невідповідностей (CAPA, «ІТ») з тривалістю простою.</summary>
    public async Task<object> ReconcileAsync(string id, DowntimeReconcileRequest req)
    {
        var d = await LoadIncidentAsync(id);
        if (d.Status == "RECONCILED") throw new ConflictException("Інцидент уже звірено") { Code = "DOWNTIME_RECONCILED" };
        if (d.EndedAt == null) throw new ConflictException("Вкажіть час відновлення роботи ЛІС (кінець простою) перед звіркою") { Code = "DOWNTIME_OPEN" };
        var rec = JsonSerializer.SerializeToElement(await ReconciliationAsync(id), JsonDefaults.Options);
        var summary = rec.GetProperty("summary");
        var minutes = summary.GetProperty("durationMinutes").GetInt32();
        d.Status = "RECONCILED"; d.ReconciledAt = DateTime.UtcNow; d.ReconciledById = _current.EmployeeId; d.ReconcileNote = Trim(req.Note);
        d.SummaryJson = summary.GetRawText();
        _audit.Log("RECONCILE", "lab_downtime_incident", d.Id, new { status = "OPEN" }, new { d.Status, summary = d.SummaryJson, d.ReconcileNote });
        if (req.CreateCapa)
        {
            var desc = $"[ІТ] Простій ЛІС {d.StartedAt.ToLocalTime():dd.MM.yyyy HH:mm}–{d.EndedAt.Value.ToLocalTime():dd.MM.yyyy HH:mm}, тривалість {minutes} хв. "
                       + $"Причина: {d.Reason ?? "не вказано"}. Результатів з буфера коннектора: {summary.GetProperty("bufferedResults").GetInt32()}, "
                       + $"замовлень заднім числом: {summary.GetProperty("backdatedOrders").GetInt32()}, неприв'язаних результатів: {summary.GetProperty("unmatchedResults").GetInt32()}.";
            await _nonconformities.CreateAsync(new NonconformityRequest
            {
                DetectedAt = d.StartedAt, Source = NonconformitySources.Other, Stage = NonconformityStages.Management,
                Severity = minutes >= 120 ? NonconformitySeverities.High : NonconformitySeverities.Medium, Description = desc,
                ImmediateCorrection = "Робота за СОП простою: паперові форми, резервні штрихкоди, офлайн-буфер коннектора; після відновлення — звірка «Після простою»"
            });
            d.NonconformityId = _db.Nonconformities.Local.Where(n => n.Description == desc).Select(n => n.Id).FirstOrDefault();
        }
        await _db.SaveChangesAsync();
        return IncidentDto(d);
    }

    private async Task<LabDowntimeIncident> LoadIncidentAsync(string id) =>
        await _db.DowntimeIncidents.FirstOrDefaultAsync(x => x.Id == id && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Інцидент простою", id);

    private static void Validate(DateTime started, DateTime? ended)
    {
        if (started > DateTime.UtcNow.AddMinutes(5)) throw ValidationException.Field("startedAt", "Початок простою не може бути в майбутньому");
        if (ended.HasValue && ended.Value <= started) throw ValidationException.Field("endedAt", "Кінець простою має бути пізніше за початок");
    }

    private static object IncidentDto(LabDowntimeIncident d) => new
    {
        d.Id, d.StartedAt, d.EndedAt, d.Reason, d.Status, d.ReconciledAt, d.ReconciledById, d.ReconcileNote, d.NonconformityId,
        durationMinutes = d.EndedAt == null ? (int?)null : (int)Math.Round((d.EndedAt.Value - d.StartedAt).TotalMinutes),
        summary = d.SummaryJson == null ? (JsonElement?)null : JsonSerializer.Deserialize<JsonElement>(d.SummaryJson)
    };

    private static DateTime? Utc(DateTime? t) => t == null ? null : t.Value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(t.Value, DateTimeKind.Utc) : t.Value.ToUniversalTime();
    private static string? Trim(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
