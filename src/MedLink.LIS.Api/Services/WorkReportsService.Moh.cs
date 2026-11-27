// Форми зовнішньої звітності МОЗ (FR-TND-019, п. 2.3.2.10 тендеру) — типові лабораторні форми-шаблони на основі статистики ЛІС:
//  moh-volume — обсяги лабораторних досліджень за підрозділами та групами показників;
//  moh-period — форма за період (помісячно, за підрозділами: направлення, пацієнти, дослідження, видані, термінові, відхилені);
//  moh-payer  — зведення за контрагентом (платником): направлення, дослідження, суми, патологічні результати.
// Експорт — у всіх форматах звітів (XLSX, XLS, CSV, DOCX, DOC, PDF, DBF тощо). Назви й коди форм не вигадані: тендерна документація не називає
// конкретних номерів форм, тож це шаблони «МОЗ-Л1…Л3» з нумерацією рядків; відповідність затвердженій формі уточнює методист лабораторії.
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed partial class WorkReportsService
{
    public static readonly string[] MohTypes = { "moh-volume", "moh-period", "moh-payer" };
    private const string NoGroup = "Окремі показники";
    private const string NoSection = "Без підрозділу";
    private const string NoPayer = "Без контрагента (пацієнти)";
    /// <summary>Часова зона організації для групування за місяцями (встановлюється на початку побудови звіту).</summary>
    private TimeZoneInfo _zone = LabClock.Zone(null);

    private async Task<ReportTable> MohAsync(string type, WorkFilter f) => type switch
    {
        "moh-volume" => await MohVolumeAsync(f),
        "moh-period" => await MohPeriodAsync(f),
        _ => await MohPayerAsync(f)
    };

    private static List<Dictionary<string, object?>> Numbered(List<Dictionary<string, object?>> rows)
    {
        for (var i = 0; i < rows.Count; i++) rows[i]["nr"] = i + 1;
        return rows;
    }

    private sealed record MohTest(string Section, string Group, string OrderId, string Status, bool HasResult, string? Flag, bool Cito);

    private async Task<ReportTable> MohVolumeAsync(WorkFilter f)
    {
        var raw = (await ScopeTests(f).Select(t => new
        {
            Section = t.Test != null && t.Test.LabSection != null ? t.Test.LabSection.Name : NoSection,
            Group = t.Profile != null ? t.Profile.Name : NoGroup,
            t.OrderId, t.Status, HasResult = t.Result != null, Flag = t.Result != null ? t.Result.Flag : null, Cito = t.Order!.IsUrgentCito
        }).ToListAsync()).Select(x => new MohTest(x.Section, x.Group, x.OrderId, x.Status, x.HasResult, x.Flag, x.Cito)).ToList();
        var cmp = StringComparer.Create(Uk, true);
        Dictionary<string, object?> Row(string section, string group, List<MohTest> l) => new()
        {
            ["section"] = section, ["group"] = group, ["orders"] = l.Select(x => x.OrderId).Distinct().Count(), ["tests"] = l.Count, ["results"] = l.Count(x => x.HasResult),
            ["verified"] = l.Count(x => Verified(x.Status)), ["abnormal"] = l.Count(x => x.Flag != null && AbnormalFlags.Contains(x.Flag)),
            ["critical"] = l.Count(x => x.Flag != null && CriticalFlags.Contains(x.Flag)), ["cito"] = l.Count(x => x.Cito), ["rejected"] = l.Count(x => x.Status == OrderTestStatuses.Rejected)
        };
        var rows = raw.GroupBy(r => (r.Section, r.Group)).OrderBy(g => g.Key.Section, cmp).ThenByDescending(g => g.Count()).ThenBy(g => g.Key.Group, cmp)
            .Select(g => Row(g.Key.Section, g.Key.Group, g.ToList())).ToList();
        var sections = raw.Select(r => r.Section).Distinct().Count();
        return new ReportTable
        {
            Columns = new() { new("nr", "№ з/п", true), new("section", "Підрозділ"), new("group", "Група показників (послуга)"), new("orders", "Направлень", true), new("tests", "Досліджень", true),
                new("results", "З результатом", true), new("verified", "Верифіковано", true), new("abnormal", "Патологічних", true), new("critical", "Критичних", true), new("cito", "Термінових", true), new("rejected", "Відхилено", true) },
            Rows = Numbered(rows), TotalRow = Row("Разом", "", raw),
            Note = $"Шаблон форми МОЗ-Л1: обсяги лабораторних досліджень за підрозділами ({sections}) і групами показників. Область: нескасовані направлення за період; «Направлень» — унікальні в межах рядка. Нумерація й склад граф налаштовуються методистом"
        };
    }

    private sealed record MohPeriodTest(string Month, string Section, string OrderId, string? PatientId, string Status, bool HasResult, bool Cito, bool Released);

    private async Task<ReportTable> MohPeriodAsync(WorkFilter f)
    {
        var raw = (await ScopeTests(f).Select(t => new
        {
            t.Order!.OrderDatetime, Section = t.Test != null && t.Test.LabSection != null ? t.Test.LabSection.Name : NoSection,
            t.OrderId, t.Order.PatientId, t.Status, HasResult = t.Result != null, Cito = t.Order.IsUrgentCito, Released = t.Order.ReleasedAt != null
        }).ToListAsync()).Select(x => new MohPeriodTest(x.OrderDatetime.ToLab(_zone).ToString("yyyy-MM"), x.Section, x.OrderId, x.PatientId, x.Status, x.HasResult, x.Cito, x.Released)).ToList();
        var cmp = StringComparer.Create(Uk, true);
        Dictionary<string, object?> Row(string period, string section, List<MohPeriodTest> l) => new()
        {
            ["period"] = period, ["section"] = section, ["orders"] = l.Select(x => x.OrderId).Distinct().Count(), ["patients"] = l.Select(x => x.PatientId).Distinct().Count(),
            ["tests"] = l.Count, ["results"] = l.Count(x => x.HasResult), ["released"] = l.Where(x => x.Released).Select(x => x.OrderId).Distinct().Count(),
            ["cito"] = l.Where(x => x.Cito).Select(x => x.OrderId).Distinct().Count(), ["rejected"] = l.Count(x => x.Status == OrderTestStatuses.Rejected)
        };
        var rows = raw.GroupBy(r => (r.Month, r.Section)).OrderBy(g => g.Key.Month, StringComparer.Ordinal).ThenBy(g => g.Key.Section, cmp)
            .Select(g => Row(MonthLabel(int.Parse(g.Key.Month[..4]), int.Parse(g.Key.Month[5..])), g.Key.Section, g.ToList())).ToList();
        return new ReportTable
        {
            Columns = new() { new("nr", "№ з/п", true), new("period", "Місяць"), new("section", "Підрозділ"), new("orders", "Направлень", true), new("patients", "Пацієнтів", true), new("tests", "Досліджень", true),
                new("results", "З результатом", true), new("released", "Направлень із виданими результатами", true), new("cito", "Термінових направлень", true), new("rejected", "Відхилено", true) },
            Rows = Numbered(rows), TotalRow = Row("Разом", "", raw),
            Note = "Шаблон форми МОЗ-Л2: показники за період помісячно й за підрозділами (місяць — за датою направлення, київський час). Пацієнти й направлення в підсумку — унікальні за весь період"
        };
    }

    private sealed record MohPayerTest(string? PayerId, string OrderId, string? PatientId, string? Flag, decimal Price, decimal PayerAmount);

    private async Task<ReportTable> MohPayerAsync(WorkFilter f)
    {
        var payers = await _db.Payers.AsNoTracking().ToDictionaryAsync(p => p.Id, p => new { p.Name, p.Kind, p.Edrpou, p.ContractNumber });
        var raw = (await ScopeTests(f).Select(t => new
        {
            t.Order!.PayerId, t.OrderId, t.Order.PatientId, Flag = t.Result != null ? t.Result.Flag : null, Price = t.Order.TotalPrice, PayerAmount = t.Order.PayerAmount
        }).ToListAsync()).Select(x => new MohPayerTest(x.PayerId, x.OrderId, x.PatientId, x.Flag, x.Price, x.PayerAmount)).ToList();
        var cmp = StringComparer.Create(Uk, true);
        Dictionary<string, object?> Row(string name, string kind, string edrpou, string contract, List<MohPayerTest> l)
        {
            // суми — по одному разу на направлення (направлення має кілька показників)
            var orders = l.GroupBy(x => x.OrderId).Select(x => x.First()).ToList();
            return new Dictionary<string, object?>
            {
                ["payer"] = name, ["kind"] = kind, ["edrpou"] = edrpou, ["contract"] = contract, ["orders"] = orders.Count, ["patients"] = l.Select(x => x.PatientId).Distinct().Count(), ["tests"] = l.Count,
                ["abnormal"] = l.Count(x => x.Flag != null && AbnormalFlags.Contains(x.Flag)), ["critical"] = l.Count(x => x.Flag != null && CriticalFlags.Contains(x.Flag)),
                ["amount"] = orders.Sum(x => x.Price), ["payerAmount"] = orders.Sum(x => x.PayerAmount)
            };
        }
        var rows = raw.GroupBy(r => r.PayerId ?? "").Select(g =>
        {
            var p = g.Key != "" && payers.TryGetValue(g.Key, out var v) ? v : null;
            return Row(p?.Name ?? NoPayer, p?.Kind ?? "", p?.Edrpou ?? "", p?.ContractNumber ?? "", g.ToList());
        }).OrderByDescending(r => (int)r["tests"]!).ThenBy(r => (string)r["payer"]!, cmp).ToList();
        return new ReportTable
        {
            Columns = new() { new("nr", "№ з/п", true), new("payer", "Контрагент (платник)"), new("kind", "Тип"), new("edrpou", "ЄДРПОУ"), new("contract", "Договір"), new("orders", "Направлень", true), new("patients", "Пацієнтів", true),
                new("tests", "Досліджень", true), new("abnormal", "Патологічних", true), new("critical", "Критичних", true), new("amount", "Сума, грн", true), new("payerAmount", "До оплати контрагентом, грн", true) },
            Rows = Numbered(rows), TotalRow = Row("Разом", "", "", "", raw),
            Note = "Шаблон форми МОЗ-Л3: зведення за контрагентом (платником). Суми — по одному разу на направлення; у підсумку пацієнти унікальні за весь період"
        };
    }
}
