// Звіти хвилі «звіти»: час до повідомлення про критичні значення з ескалаціями за відділеннями (FR-RPT-009),
// якість + виручка з порівнянням із попереднім місяцем (FR-RPT-010) і звітність НСЗУ за пакетами МГ (FR-GAP-061).
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed partial class WorkReportsService
{
    private async Task<ReportTable> CriticalNotifyAsync(WorkFilter f)
    {
        var orders = ScopeOrders(f);
        var alerts = await (from a in _db.CriticalAlerts.AsNoTracking()
                            join o in orders on a.OrderId equals o.Id
                            select new { a.Status, a.DetectedAt, a.DoctorNotifiedAt, a.AcknowledgedAt, a.EscalatedAt, Dep = o.RequestingDepartmentName }).ToListAsync();
        double? Min(DateTime? a, DateTime? b) => a.HasValue && b.HasValue && b >= a ? (b.Value - a.Value).TotalMinutes : null;
        Dictionary<string, object?> Row(string dep, IEnumerable<dynamic> g)
        {
            var l = g.ToList();
            var notify = l.Select(x => (double?)Min(x.DetectedAt, x.DoctorNotifiedAt)).Where(x => x.HasValue).Select(x => x!.Value).ToList();
            var ack = l.Select(x => (double?)Min(x.DetectedAt, x.AcknowledgedAt)).Where(x => x.HasValue).Select(x => x!.Value).ToList();
            var esc = l.Count(x => x.EscalatedAt != null);
            return new Dictionary<string, object?>
            {
                ["department"] = dep, ["alerts"] = l.Count, ["notified"] = notify.Count, ["notifyP50"] = Median(notify), ["notifyP90"] = Percentile(notify, 0.9),
                ["acknowledged"] = ack.Count, ["ackP50"] = Median(ack), ["escalated"] = esc, ["escalatedPct"] = Pct(esc, l.Count), ["unacknowledged"] = l.Count(x => x.AcknowledgedAt == null)
            };
        }
        var rows = alerts.GroupBy(a => string.IsNullOrWhiteSpace(a.Dep) ? NoDepartment : a.Dep!).OrderByDescending(g => g.Count()).Select(g => Row(g.Key, g.Cast<dynamic>())).ToList();
        return new ReportTable
        {
            Columns = new() { new("department", "Відділення"), new("alerts", "Критичних сповіщень", true), new("notified", "Лікаря повідомлено", true), new("notifyP50", "Час до повідомлення (медіана), хв", true),
                new("notifyP90", "Час до повідомлення (90-й перцентиль), хв", true), new("acknowledged", "Підтверджено", true), new("ackP50", "Час до підтвердження (медіана), хв", true),
                new("escalated", "Ескалацій", true), new("escalatedPct", "Ескалацій, %", true), new("unacknowledged", "Без підтвердження", true) },
            Rows = rows, TotalRow = Row("Разом", alerts.Cast<dynamic>()),
            Note = "Час — від виявлення критичного значення до повідомлення лікаря-замовника / його підтвердження; ескалація — автоматична передача завідувачу при відсутності підтвердження"
        };
    }

    private async Task<ReportTable> QualityFinanceAsync(WorkFilter f)
    {
        var from = f.From!.Value; var to = f.To!.Value;
        // порівняння з попереднім місяцем: той самий проміжок, зсунутий на місяць назад
        var pFrom = from.AddMonths(-1); var pTo = to.AddMonths(-1);
        async Task<Dictionary<string, double>> Metrics(DateTime a, DateTime b)
        {
            var m = new Dictionary<string, double>();
            var qc = await _db.QcResults.AsNoTracking().Where(r => r.RunAt >= a && r.RunAt <= b).Select(r => new { r.IsWarning, r.IsRejection, r.LockoutEnforced }).ToListAsync();
            m["qcRuns"] = qc.Count; m["qcWarnings"] = qc.Count(r => r.IsWarning); m["qcRejections"] = qc.Count(r => r.IsRejection); m["qcLockouts"] = qc.Count(r => r.LockoutEnforced);
            m["qcRejectionPct"] = qc.Count == 0 ? 0 : Math.Round(100.0 * qc.Count(r => r.IsRejection) / qc.Count, 1);
            m["lockoutsStarted"] = await _db.Set<LabAnalyzerLockout>().AsNoTracking().CountAsync(l => l.StartedAt >= a && l.StartedAt <= b);
            var o = await _db.Orders.AsNoTracking().Where(x => x.LabDepartment == null && x.OrderDatetime >= a && x.OrderDatetime <= b && x.Status != OrderStatuses.Cancelled).Select(x => x.Id).ToListAsync();
            m["orders"] = o.Count;
            var ch = await _db.Set<LabOrderCharge>().AsNoTracking().Where(c => c.Order!.LabDepartment == null && c.Order.OrderDatetime >= a && c.Order.OrderDatetime <= b && c.Order.Status != OrderStatuses.Cancelled)
                .Select(c => new { c.Amount, c.PayerAmount, c.PatientAmount }).ToListAsync();
            m["revenue"] = (double)ch.Sum(c => c.Amount); m["payerRevenue"] = (double)ch.Sum(c => c.PayerAmount); m["patientRevenue"] = (double)ch.Sum(c => c.PatientAmount);
            m["avgCheck"] = o.Count == 0 ? 0 : Math.Round(m["revenue"] / o.Count, 2);
            return m;
        }
        var cur = await Metrics(from, to); var prev = await Metrics(pFrom, pTo);
        var defs = new (string Key, string Label)[]
        {
            ("qcRuns", "Вимірювань контрольних матеріалів"), ("qcWarnings", "Попереджень правил Вестгарда"), ("qcRejections", "Відхилень (контроль не пройдено)"), ("qcRejectionPct", "Відхилень, %"),
            ("qcLockouts", "Блокувань видачі результатів"), ("lockoutsStarted", "Зупинок приладів"), ("orders", "Направлень"), ("revenue", "Виручка (нараховано), грн"),
            ("payerRevenue", "З них за платниками-організаціями, грн"), ("patientRevenue", "З них оплата пацієнтів, грн"), ("avgCheck", "Середній чек, грн")
        };
        var rows = defs.Select(d =>
        {
            var c = cur[d.Key]; var p = prev[d.Key];
            return new Dictionary<string, object?> { ["metric"] = d.Label, ["current"] = c, ["previous"] = p, ["delta"] = Math.Round(c - p, 2), ["deltaPct"] = p == 0 ? null : Math.Round((c - p) / p * 100, 1) };
        }).ToList();
        return new ReportTable
        {
            Columns = new() { new("metric", "Показник"), new("current", $"Поточний період ({from:dd.MM}–{to:dd.MM.yyyy})", true), new("previous", $"Попередній місяць ({pFrom:dd.MM}–{pTo:dd.MM.yyyy})", true), new("delta", "Зміна", true), new("deltaPct", "Зміна, %", true) },
            Rows = rows, Note = "Контроль якості — з журналу контрольних вимірювань; виручка — за нарахуваннями направлень періоду без скасованих; порівняння — з тим самим проміжком попереднього місяця"
        };
    }

    /// <summary>Звітність НСЗУ (FR-GAP-061): направлення платників НСЗУ / е-Здоров'я за пакетами медичних гарантій — кількість, виконані, на суму.</summary>
    private async Task<ReportTable> NszuAsync(WorkFilter f)
    {
        var orders = ScopeOrders(f);
        var rows = await (from o in orders
                          join p in _db.Payers.AsNoTracking() on o.PayerId equals p.Id into pj
                          from p in pj.DefaultIfEmpty()
                          where o.ReferralType == ReferralTypes.Ehealth || (p != null && p.MedicalProgramId != null)
                          select new { o.Id, o.PackageCode, o.PackageName, o.TotalPrice, o.PayerAmount, o.Status, o.ReleasedAt, Program = p != null ? p.MedicalProgramId : null, PayerName = p != null ? p.Name : null, o.PatientId }).ToListAsync();
        var names = rows.Where(r => r.PackageCode != null).GroupBy(r => r.PackageCode!).ToDictionary(g => g.Key, g => g.Select(x => x.PackageName).FirstOrDefault(n => n != null));
        string Key(string? code) => string.IsNullOrWhiteSpace(code) ? "(без пакета МГ)" : code!;
        var groups = rows.GroupBy(r => (Package: Key(r.PackageCode), Program: r.Program ?? "")).OrderBy(g => g.Key.Package).ToList();
        var table = new ReportTable
        {
            Columns = new() { new("package", "Пакет МГ (код)"), new("packageName", "Назва пакета"), new("program", "Програма МГ"), new("orders", "Направлень", true), new("patients", "Пацієнтів", true),
                new("released", "Видано результатів", true), new("amount", "Сума, грн", true), new("payerAmount", "До оплати НСЗУ, грн", true) },
            Rows = groups.Select(g => new Dictionary<string, object?>
            {
                ["package"] = g.Key.Package, ["packageName"] = names.GetValueOrDefault(g.Key.Package), ["program"] = g.Key.Program, ["orders"] = g.Count(), ["patients"] = g.Select(x => x.PatientId).Distinct().Count(),
                ["released"] = g.Count(x => x.ReleasedAt != null), ["amount"] = g.Sum(x => x.TotalPrice), ["payerAmount"] = g.Sum(x => x.PayerAmount)
            }).ToList(),
            TotalRow = new Dictionary<string, object?>
            {
                ["package"] = "Разом", ["orders"] = rows.Count, ["patients"] = rows.Select(x => x.PatientId).Distinct().Count(), ["released"] = rows.Count(x => x.ReleasedAt != null),
                ["amount"] = rows.Sum(x => x.TotalPrice), ["payerAmount"] = rows.Sum(x => x.PayerAmount)
            },
            Note = "Звіт для НСЗУ: направлення е-Здоров'я та платників із програмою медичних гарантій, згруповані за пакетами МГ. Експорт у форматі НСЗУ (CSV) — format=csv, DBF — format=dbf"
        };
        return table;
    }
}
