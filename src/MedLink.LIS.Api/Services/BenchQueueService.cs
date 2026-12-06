// Черга направлень робочого столу й верифікації (рішення 4, пакет WS1): групує рядки робочого листа за направленням.
// Використовує лише публічний WorklistService.QueryAsync — фільтри, права на підрозділи й маскування конфіденційних
// значень діють так само, як у плаского робочого листа.
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using MedLink.LIS.Api.Models;
using MedLink.LIS.Core.Clinical;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class BenchQueueFilter
{
    public string? Status { get; set; }
    public string? AnalyzerId { get; set; }
    public string? ProfileId { get; set; }
    public string? LabSectionId { get; set; }
    public string? Flag { get; set; }
    public bool? Cito { get; set; }
    public string? Search { get; set; }
    /// <summary>bench — робочий стіл лаборанта; verify — черга лікаря.</summary>
    public string? Scope { get; set; }
    /// <summary>bench: todo (не закриті, типово) | all. verify: todo (чекають лікаря, типово) | critical | done.</summary>
    public string? State { get; set; }
}

public sealed class BenchQueueService
{
    /// <summary>Скільки рядків робочого листа черга обробляє за один запит (≈ 150–300 направлень).</summary>
    public const int MaxRows = 3000;
    private const int Page = 500;

    private static readonly string[] Closed = OrderTestStatuses.Final;
    private static readonly string[] AwaitingDoctorStatuses = { OrderTestStatuses.Resulted, OrderTestStatuses.NeedsReview };
    private static readonly string[] AttentionFlags = { ResultFlags.Low, ResultFlags.High, ResultFlags.Abnormal };
    private static readonly string[] CriticalFlags = { ResultFlags.CritLow, ResultFlags.CritHigh };

    private readonly WorklistService _worklist;
    private readonly LisDbContext _db;
    private readonly AccessControlService _access;

    public BenchQueueService(WorklistService worklist, LisDbContext db, AccessControlService access) { _worklist = worklist; _db = db; _access = access; }

    private static bool HasValue(WorklistRowDto r) => r.NumericValue != null || !string.IsNullOrEmpty(r.StringValue) || !string.IsNullOrEmpty(r.Value) || r.ValueMasked;

    private async Task<(List<WorklistRowDto> Rows, bool Truncated)> RowsAsync(WorklistFilter f)
    {
        var all = new List<WorklistRowDto>();
        for (var page = 1; all.Count < MaxRows; page++)
        {
            var r = await _worklist.QueryAsync(f, new PagingQuery { Page = page, PageSize = Page });
            all.AddRange(r.Items);
            if (r.Items.Count < Page || all.Count >= r.Total) return (all, false);
        }
        return (all, true);
    }

    /// <summary>Лічильники направлення по всіх його показниках (у межах підрозділів користувача), без значень.</summary>
    private sealed record OrderStats(int Total, int WithResult, int Verified, int AwaitingDoctor, int Critical, int Attention);

    private async Task<Dictionary<string, OrderStats>> StatsAsync(List<string> orderIds)
    {
        if (orderIds.Count == 0) return new();
        var q = _db.OrderTests.AsNoTracking().Where(t => t.RecordState != RecordStates.Deleted && orderIds.Contains(t.OrderId));
        q = await _access.ScopeSectionsAsync(q);
        var flat = await q.Select(t => new
        {
            t.OrderId, t.Status,
            HasResult = t.Result != null && (t.Result.NumericValue != null || t.Result.StringValue != null || t.Result.ReportText != null),
            Flag = t.Result != null ? t.Result.Flag : null
        }).ToListAsync();
        return flat.GroupBy(x => x.OrderId).ToDictionary(g => g.Key, g => new OrderStats(
            g.Count(),
            g.Count(x => x.HasResult),
            g.Count(x => Closed.Contains(x.Status)),
            g.Count(x => x.HasResult && AwaitingDoctorStatuses.Contains(x.Status)),
            g.Count(x => x.Flag != null && CriticalFlags.Contains(x.Flag) && !Closed.Contains(x.Status)),
            g.Count(x => x.Flag != null && AttentionFlags.Contains(x.Flag))));
    }

    /// <summary>Які показники визначають, що направлення потрапляє в чергу (якщо користувач не вибрав статус сам).</summary>
    private static string? DefaultStatus(bool verify, string state) => verify
        ? state == "done" ? string.Join(',', OrderTestStatuses.VerifiedAny) : string.Join(',', AwaitingDoctorStatuses)
        : state == "all" ? null : string.Join(',', OrderTestStatuses.AllowsResultEntry);

    public async Task<BenchQueueDto> QueueAsync(BenchQueueFilter q)
    {
        var verify = string.Equals(q.Scope, "verify", StringComparison.OrdinalIgnoreCase);
        var state = (q.State ?? "todo").Trim().ToLowerInvariant();
        var f = new WorklistFilter
        {
            Status = string.IsNullOrWhiteSpace(q.Status) ? DefaultStatus(verify, state) : q.Status,
            AnalyzerId = q.AnalyzerId, ProfileId = q.ProfileId, LabSectionId = q.LabSectionId,
            Flag = q.Flag, Cito = q.Cito, Search = q.Search
        };
        // рядки робочого листа вибирають направлення й дають поля для показу; лічильники — по всіх показниках направлення
        var (rows, truncated) = await RowsAsync(f);
        var groups = rows.GroupBy(r => r.OrderId).ToList();
        var stats = await StatsAsync(groups.Select(g => g.Key).ToList());

        var items = groups.Select(g => Aggregate(g.ToList(), stats.TryGetValue(g.Key, out var st) ? st : null)).ToList();
        items = items.Where(i => verify
            ? state switch
            {
                "critical" => i.Critical > 0,
                "done" => i.Total > 0 && i.Verified == i.Total,
                _ => i.AwaitingDoctor > 0
            }
            : state switch
            {
                "all" => true,
                _ => i.ReviewState != "VERIFIED"
            }).ToList();

        items = items
            .OrderByDescending(i => i.Critical > 0)
            .ThenByDescending(i => i.IsCito)
            .ThenBy(i => i.IsCito ? i.CitoDueAt ?? DateTime.MaxValue : DateTime.MaxValue)
            .ThenByDescending(i => i.Attention > 0)
            .ThenBy(i => i.ReceivedAt ?? i.OrderDatetime)
            .ToList();
        return new BenchQueueDto { Items = items, Total = items.Count, Truncated = truncated };
    }

    private static BenchQueueRowDto Aggregate(List<WorklistRowDto> g, OrderStats? st = null)
    {
        var first = g[0];
        var services = g.Select(r => r.ProfileName ?? r.LabSectionName).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().ToList();
        var item = new BenchQueueRowDto
        {
            OrderId = first.OrderId,
            OrderNumber = first.OrderNumber,
            RegNumbers = g.Select(r => r.JournalNumber).Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!).Distinct().ToList(),
            PatientName = first.PatientName,
            PatientAgeGender = first.PatientAgeGender,
            Department = first.RequestingDepartment,
            Bed = first.Bed,
            ServicesShort = string.Join(", ", services),
            ReceivedAt = g.Where(r => r.ReceivedAt != null).Select(r => r.ReceivedAt).DefaultIfEmpty(null).Min(),
            OrderDatetime = first.OrderDatetime,
            IsCito = g.Any(r => r.IsCito),
            CitoDueAt = g.Where(r => r.CitoDueAt != null).Select(r => r.CitoDueAt).DefaultIfEmpty(null).Min(),
            CitoOverdue = g.Any(r => r.CitoOverdue),
            Total = g.Count,
            WithResult = g.Count(HasValue),
            Attention = g.Count(r => AttentionFlags.Contains(r.Flag)),
            Critical = g.Count(r => CriticalFlags.Contains(r.Flag) && !Closed.Contains(r.Status)),
            Corrected = g.Count(r => r.ResultSource == "CORRECTED"),
            Manual = g.Count(r => r.ResultSource == "MANUAL"),
            AwaitingDoctor = g.Count(r => AwaitingDoctorStatuses.Contains(r.Status) && HasValue(r)),
            Verified = g.Count(r => Closed.Contains(r.Status))
        };
        if (st != null)
        {
            item.Total = st.Total; item.WithResult = st.WithResult; item.Verified = st.Verified;
            item.AwaitingDoctor = st.AwaitingDoctor; item.Critical = st.Critical; item.Attention = st.Attention;
        }
        item.ReviewState = item.Verified == item.Total ? "VERIFIED"
            : item.WithResult == item.Total ? (item.AwaitingDoctor > 0 ? "AT_DOCTOR" : "READY") : "TODO";
        return item;
    }

    public async Task<BenchOrderDetailDto> OrderAsync(string orderId)
    {
        var res = await _worklist.QueryAsync(new WorklistFilter { OrderId = orderId }, new PagingQuery { Page = 1, PageSize = Page });
        var tests = res.Items;
        if (tests.Count == 0) throw new NotFoundException("Направлення не знайдено або немає показників, доступних вам");
        var order = await _db.Orders.AsNoTracking().Where(o => o.Id == orderId)
            .Select(o => new { o.ReferrerDoctorName, Doctor = o.Doctor != null ? o.Doctor.Caption : null, o.ClinicalNotes })
            .FirstOrDefaultAsync();
        var q = Aggregate(tests);
        var header = new BenchOrderHeaderDto
        {
            OrderId = q.OrderId, OrderNumber = q.OrderNumber, RegNumbers = q.RegNumbers,
            PatientId = tests[0].PatientId, PatientName = q.PatientName, PatientAgeGender = q.PatientAgeGender,
            Department = q.Department, Bed = q.Bed,
            DoctorName = order?.ReferrerDoctorName ?? order?.Doctor,
            ClinicalNote = order?.ClinicalNotes,
            IsCito = q.IsCito, CitoDueAt = q.CitoDueAt, ReceivedAt = q.ReceivedAt,
            Total = q.Total, WithResult = q.WithResult,
            Tubes = tests.Where(t => !string.IsNullOrWhiteSpace(t.Barcode)).GroupBy(t => t.Barcode!)
                .Select(b => new BenchTubeDto
                {
                    Barcode = b.Key,
                    Warnings = b.SelectMany(t => t.SampleWarnings).Distinct().ToList(),
                    ColdChainViolated = b.Any(t => t.IsColdChainViolated)
                }).ToList()
        };
        // порядок бланка: послуга → порядок у профілі (як віддає робочий лист)
        var ordered = tests.Select((t, i) => (t, i))
            .OrderBy(x => x.t.ProfileName ?? x.t.LabSectionName ?? "")
            .ThenBy(x => x.i)
            .Select(x => x.t).ToList();
        return new BenchOrderDetailDto { Header = header, Tests = ordered };
    }

    /// <summary>Скан пробірки: направлення, до якого належить штрихкод (у межах прав користувача).</summary>
    public async Task<object> ByBarcodeAsync(string barcode)
    {
        var b = (barcode ?? "").Trim();
        if (b.Length == 0) throw ValidationException.Field("barcode", "Вкажіть штрихкод");
        var res = await _worklist.QueryAsync(new WorklistFilter { Search = b, IncludeNotReceived = true }, new PagingQuery { Page = 1, PageSize = 50 });
        var hit = res.Items.FirstOrDefault(r => string.Equals(r.Barcode, b, StringComparison.OrdinalIgnoreCase));
        if (hit == null) throw new NotFoundException("Пробірку не знайдено");
        var received = !(hit.OrderStatus == OrderStatuses.New || hit.OrderStatus == OrderStatuses.Collected || hit.OrderStatus == OrderStatuses.InTransit);
        return new { orderId = hit.OrderId, orderNumber = hit.OrderNumber, barcode = hit.Barcode, received };
    }
}
