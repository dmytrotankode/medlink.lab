// Збережені варіанти параметрів звітів і розсилка звітів за розкладом на e-mail (FR-RPT-014).
// Розклад: щодня / щотижня / щомісяця о HH:mm (UTC сервера) або лише збережені параметри (NONE). Період задається відносно:
// periodDays (типово 30) або previousMonth=true (попередній календарний місяць). Формат вкладення — будь-який із ReportFormats.
using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Data.Helpers;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class ReportScheduleRequest
{
    public string Name { get; set; } = "";
    /// <summary>Тип звіту каталогу (management, critical-notify, quality-finance, nszu…) або custom:{id} — звіт конструктора.</summary>
    public string ReportType { get; set; } = "";
    /// <summary>Параметри: поля WorkFilter + periodDays / previousMonth.</summary>
    public Dictionary<string, JsonElement>? Params { get; set; }
    public string? Frequency { get; set; }
    public string? AtTime { get; set; }
    public int? DayOfWeek { get; set; }
    public int? DayOfMonth { get; set; }
    public string? Emails { get; set; }
    public string? Format { get; set; }
}

public sealed class ReportScheduleService
{
    private static readonly string[] Frequencies = { "NONE", "DAILY", "WEEKLY", "MONTHLY" };
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly LisDbContext _db;
    private readonly IRolePolicy _policy;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;
    private readonly WorkReportsService _reports;
    private readonly ReportDesignerService _designer;
    private readonly ReportMailer _mailer;
    private readonly TimeProvider _clock;

    public ReportScheduleService(LisDbContext db, IRolePolicy policy, IAuditService audit, ICurrentEmployee current, WorkReportsService reports, ReportDesignerService designer, ReportMailer mailer, TimeProvider clock)
    { _db = db; _policy = policy; _audit = audit; _current = current; _reports = reports; _designer = designer; _mailer = mailer; _clock = clock; }

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    public static DateTime? NextRun(string frequency, string atTime, int? dayOfWeek, int? dayOfMonth, DateTime after)
    {
        if (frequency == "NONE") return null;
        if (!TimeSpan.TryParse(atTime, out var at)) at = TimeSpan.FromHours(7);
        var d = after.Date.Add(at);
        switch (frequency)
        {
            case "DAILY": return d > after ? d : d.AddDays(1);
            case "WEEKLY":
            {
                var dow = Math.Clamp(dayOfWeek ?? 1, 0, 6);
                var delta = (dow - (int)d.DayOfWeek + 7) % 7;
                var c = d.AddDays(delta);
                return c > after ? c : c.AddDays(7);
            }
            default:
            {
                var dom = Math.Clamp(dayOfMonth ?? 1, 1, 28);
                var c = new DateTime(after.Year, after.Month, dom, 0, 0, 0, DateTimeKind.Utc).Add(at);
                return c > after ? c : c.AddMonths(1);
            }
        }
    }

    private static object Dto(LabReportSchedule s) => new
    {
        s.Id, s.Name, s.ReportType, @params = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(s.ParamsJson, Json), s.Frequency, s.AtTime, s.DayOfWeek, s.DayOfMonth, s.Emails, s.Format,
        s.NextRunAt, s.LastRunAt, s.LastStatus, s.LastError, s.OwnerId
    };

    public async Task<object> ListAsync()
    {
        _policy.Require(nameof(ApplicationOperations.ReportSchedules));
        var q = _db.ReportSchedules.AsNoTracking().Where(s => s.RecordState != RecordStates.Deleted);
        if (!_policy.Can(nameof(ApplicationOperations.ReportDeliverySettings))) q = q.Where(s => s.OwnerId == _current.EmployeeId);
        return (await q.OrderBy(s => s.Name).ToListAsync()).Select(Dto).ToList();
    }

    public async Task<object> SaveAsync(string? id, ReportScheduleRequest r)
    {
        _policy.Require(nameof(ApplicationOperations.ReportSchedules));
        if (string.IsNullOrWhiteSpace(r.Name)) throw ValidationException.Field("name", "Вкажіть назву");
        var type = (r.ReportType ?? "").Trim();
        if (type.StartsWith("custom:"))
        {
            var defId = type[7..];
            if (!await _db.ReportDefinitions.AnyAsync(d => d.Id == defId && d.RecordState != RecordStates.Deleted)) throw NotFoundException.For("Звіт конструктора", defId);
        }
        else if (!WorkReportsService.Catalog.Any(c => c.Type == type) || type == "cumulative") throw ValidationException.Field("reportType", "Невідомий тип звіту");
        var freq = (r.Frequency ?? "NONE").ToUpperInvariant();
        if (!Frequencies.Contains(freq)) throw ValidationException.Field("frequency", "Періодичність: NONE, DAILY, WEEKLY, MONTHLY");
        var at = string.IsNullOrWhiteSpace(r.AtTime) ? "07:00" : r.AtTime!;
        if (!TimeSpan.TryParse(at, out _)) throw ValidationException.Field("atTime", "Час у форматі HH:mm");
        var fmt = ReportFormats.Normalize(string.IsNullOrWhiteSpace(r.Format) ? "xlsx" : r.Format);
        if (fmt == "json") throw ValidationException.Field("format", "Для розсилки оберіть файловий формат");
        if (freq != "NONE")
        {
            var emails = Emails(r.Emails);
            if (emails.Count == 0) throw ValidationException.Field("emails", "Вкажіть адреси одержувачів через кому");
            if (emails.Any(e => !e.Contains('@'))) throw ValidationException.Field("emails", "Некоректна адреса електронної пошти");
        }
        LabReportSchedule s;
        if (id == null) { s = new LabReportSchedule { OwnerId = _current.EmployeeId }; _db.ReportSchedules.Add(s); }
        else
        {
            s = await _db.ReportSchedules.FirstOrDefaultAsync(x => x.Id == id && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Розсилка звіту", id);
            if (s.OwnerId != _current.EmployeeId) _policy.Require(nameof(ApplicationOperations.ReportDeliverySettings));
        }
        s.Name = r.Name.Trim(); s.ReportType = type; s.ParamsJson = JsonSerializer.Serialize(r.Params ?? new(), Json); s.Frequency = freq; s.AtTime = at; s.DayOfWeek = r.DayOfWeek; s.DayOfMonth = r.DayOfMonth;
        s.Emails = string.IsNullOrWhiteSpace(r.Emails) ? null : string.Join(", ", Emails(r.Emails)); s.Format = fmt;
        s.NextRunAt = NextRun(freq, at, r.DayOfWeek, r.DayOfMonth, Now);
        _audit.Log(id == null ? "CREATE" : "UPDATE", "lab_report_schedule", s.Id, null, new { s.Name, s.ReportType, s.Frequency });
        await _db.SaveChangesAsync();
        return Dto(s);
    }

    public async Task DeleteAsync(string id)
    {
        _policy.Require(nameof(ApplicationOperations.ReportSchedules));
        var s = await _db.ReportSchedules.FirstOrDefaultAsync(x => x.Id == id && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Розсилка звіту", id);
        if (s.OwnerId != _current.EmployeeId) _policy.Require(nameof(ApplicationOperations.ReportDeliverySettings));
        s.RecordState = RecordStates.Deleted; s.NextRunAt = null;
        _audit.Log("DELETE", "lab_report_schedule", s.Id, null, null);
        await _db.SaveChangesAsync();
    }

    private static List<string> Emails(string? s) => (s ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    // ------------------------------------------------------------------ формування

    /// <summary>Таблиця звіту за збереженими параметрами (період — відносний до моменту запуску).</summary>
    public async Task<ReportTable> BuildAsync(LabReportSchedule s, DateTime now)
    {
        var p = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(s.ParamsJson, Json) ?? new();
        DateTime from, to;
        if (p.TryGetValue("previousMonth", out var pm) && pm.ValueKind == JsonValueKind.True)
        {
            var first = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
            from = first.AddMonths(-1); to = first.AddTicks(-1);
        }
        else
        {
            var days = p.TryGetValue("periodDays", out var pd) && pd.TryGetInt32(out var n) && n > 0 ? n : 30;
            to = now; from = now.Date.AddDays(-days);
        }
        if (s.ReportType.StartsWith("custom:"))
        {
            var filters = new List<DesignerFilter>();
            return await _designer.RunForScheduleAsync(s.ReportType[7..], new ReportRunRequest { From = from, To = to, Filters = filters });
        }
        var f = new WorkFilter { From = from, To = to };
        foreach (var (k, v) in p)
        {
            if (v.ValueKind != JsonValueKind.String && v.ValueKind != JsonValueKind.True && v.ValueKind != JsonValueKind.False) continue;
            switch (k.ToLowerInvariant())
            {
                case "source": f.Source = v.GetString(); break;
                case "department": f.Department = v.GetString(); break;
                case "analyzerid": f.AnalyzerId = v.GetString(); break;
                case "cito": f.Cito = v.ValueKind == JsonValueKind.True ? true : v.ValueKind == JsonValueKind.False ? false : null; break;
                case "packagesonly": f.PackagesOnly = v.ValueKind == JsonValueKind.True; break;
            }
        }
        return await _reports.BuildAsync(s.ReportType, f, s.Format);
    }

    public sealed record RunResult(string Status, string? Error, int Rows);

    /// <summary>Відправити звіт одержувачам зараз (ручний запуск або за розкладом).</summary>
    public async Task<RunResult> SendAsync(LabReportSchedule s, CancellationToken ct = default)
    {
        var now = Now;
        ReportTable table;
        try { table = await BuildAsync(s, now); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        { s.LastRunAt = now; s.LastStatus = "FAILED"; s.LastError = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message; return new RunResult("FAILED", s.LastError, 0); }
        var output = ReportFormats.Render(table, s.Format);
        var zone = LabClock.Zone(await _db.Tenants.AsNoTracking().Where(t => t.Id == _db.CurrentTenantId).Select(t => t.TimeZone).FirstOrDefaultAsync(ct));
        var res = await _mailer.SendAsync(Emails(s.Emails), $"{s.Name} — {table.Title}", $"Звіт «{table.Title}» у вкладенні ({output.Extension}). Сформовано автоматично {now.ToLab(zone):dd.MM.yyyy HH:mm}.\nРядків: {table.Rows.Count}.",
            new[] { new MailAttachment($"{s.Name}.{output.Extension}", output.Content, output.ContentType) }, ct);
        s.LastRunAt = now;
        s.LastStatus = res.Ok ? "SENT" : res.NotConfigured ? "NOT_CONFIGURED" : "FAILED";
        s.LastError = res.Ok ? null : res.Error;
        return new RunResult(s.LastStatus, s.LastError, table.Rows.Count);
    }

    /// <summary>Ручна відправка «зараз» (кнопка в розкладі).</summary>
    public async Task<RunResult> RunNowAsync(string id)
    {
        _policy.Require(nameof(ApplicationOperations.ReportSchedules));
        var s = await _db.ReportSchedules.FirstOrDefaultAsync(x => x.Id == id && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Розсилка звіту", id);
        if (s.OwnerId != _current.EmployeeId) _policy.Require(nameof(ApplicationOperations.ReportDeliverySettings));
        if (Emails(s.Emails).Count == 0) throw ValidationException.Field("emails", "Вкажіть адреси одержувачів");
        var r = await SendAsync(s);
        _audit.Log("REPORT_MAILED", "lab_report_schedule", s.Id, null, new { r.Status, r.Rows, manual = true });
        await _db.SaveChangesAsync();
        return r;
    }

    /// <summary>Попередній перегляд звіту за збереженими параметрами без відправки.</summary>
    public async Task<ReportTable> PreviewAsync(string id)
    {
        _policy.Require(nameof(ApplicationOperations.ReportSchedules));
        var s = await _db.ReportSchedules.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Розсилка звіту", id);
        return await BuildAsync(s, Now);
    }

    /// <summary>Прохід фонового процесу: надсилає розсилки, строк яких настав. Невдалі (не налаштовано пошту / помилка) не повторюються до наступного строку.</summary>
    public async Task<int> RunDueAsync(CancellationToken ct = default)
    {
        var now = Now;
        var due = await _db.ReportSchedules.Where(s => s.RecordState != RecordStates.Deleted && s.Frequency != "NONE" && s.NextRunAt != null && s.NextRunAt <= now).ToListAsync(ct);
        foreach (var s in due)
        {
            var r = await SendAsync(s, ct);
            s.NextRunAt = NextRun(s.Frequency, s.AtTime, s.DayOfWeek, s.DayOfMonth, now);
            _audit.Log("REPORT_MAILED", "lab_report_schedule", s.Id, null, new { r.Status, r.Rows, manual = false });
            await _db.SaveChangesAsync(ct);
        }
        return due.Count;
    }
}
