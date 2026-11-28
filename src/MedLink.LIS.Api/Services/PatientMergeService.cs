using System.Text.Json;
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Data.Entities;
using MedLink.LIS.Api.Domain;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class PatientMergeRequest
{
    public string TargetId { get; set; } = "";
    public string? Reason { get; set; }
    public bool Confirm { get; set; }
    public bool ConfirmDifferentIpn { get; set; }
}

public sealed class PatientMergeService
{
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    private readonly ICurrentEmployee _current;

    public PatientMergeService(LisDbContext db, IAuditService audit, ICurrentEmployee current) { _db = db; _audit = audit; _current = current; }

    public static async Task<string> ResolveAsync(LisDbContext db, string patientId)
    {
        var id = patientId;
        for (var i = 0; i < 10; i++)
        {
            var next = await db.PatientMerges.AsNoTracking().Where(m => m.SourcePatientId == id).Select(m => m.TargetPatientId).FirstOrDefaultAsync();
            if (next == null) return id;
            id = next;
        }
        return id;
    }

    private static string? Ipn(OrdPatient p) => string.IsNullOrWhiteSpace(p.Ipn) ? null : p.Ipn.Trim();

    private async Task<(OrdPatient Source, OrdPatient Target)> LoadPairAsync(string sourceId, string targetId)
    {
        if (!await _db.Patients.AnyAsync(p => p.Id == sourceId)) throw NotFoundException.For("Пацієнт (дублікат)", sourceId);
        if (string.IsNullOrWhiteSpace(targetId)) throw ValidationException.Field("targetId", "Оберіть основну картку, у яку перенести історію");
        if (sourceId == targetId) throw new ConflictException("Картку не можна об'єднати саму з собою") { Code = "MERGE_SAME" };
        if (await _db.PatientMerges.AnyAsync(m => m.SourcePatientId == sourceId))
            throw new ConflictException("Цю картку вже об'єднано з іншою — повторне об'єднання неможливе") { Code = "MERGE_ALREADY" };
        if (await _db.PatientMerges.AnyAsync(m => m.SourcePatientId == targetId))
            throw new ConflictException("Основна картка сама була об'єднана з іншою (дублікат). Оберіть актуальну картку пацієнта") { Code = "MERGE_CYCLE" };
        var source = await _db.Patients.FirstOrDefaultAsync(p => p.Id == sourceId && p.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Пацієнт (дублікат)", sourceId);
        var target = await _db.Patients.FirstOrDefaultAsync(p => p.Id == targetId && p.RecordState != RecordStates.Deleted) ?? throw NotFoundException.For("Пацієнт (основна картка)", targetId);
        return (source, target);
    }

    private async Task<Dictionary<string, int>> CountsAsync(string sourceId) => new()
    {
        ["orders"] = await _db.Orders.CountAsync(o => o.PatientId == sourceId),
        ["results"] = await _db.Results.CountAsync(r => r.OrderTest!.Order!.PatientId == sourceId),
        ["notifications"] = await _db.Notifications.CountAsync(n => n.PatientId == sourceId),
        ["consents"] = await _db.PatientConsents.CountAsync(c => c.PatientId == sourceId),
        ["insurances"] = await _db.PatientInsurances.CountAsync(i => i.PatientCardId == sourceId),
        ["referrals"] = await _db.Referrals.CountAsync(r => r.PatientCardId == sourceId),
        ["paperReferrals"] = await _db.PaperReferrals.CountAsync(r => r.PatientCardId == sourceId),
        ["diagnosticReports"] = await _db.DiagnosticReports.CountAsync(r => r.PatientCardId == sourceId),
        ["criticalAlerts"] = await _db.CriticalAlerts.CountAsync(a => a.PatientId == sourceId)
    };

    private static object Card(OrdPatient p) => new
    {
        id = p.Id, caption = p.Caption, birthday = p.Birthday, phone = p.Phone,
        ipn = PersonalDataAccess.MaskTaxId(p.Ipn, PersonalDataAccess.Level)
    };

    public async Task<object> PreviewAsync(string sourceId, string targetId)
    {
        var (source, target) = await LoadPairAsync(sourceId, targetId);
        var warnings = new List<string>();
        var ipnDiffers = Ipn(source) != null && Ipn(target) != null && Ipn(source) != Ipn(target);
        if (ipnDiffers) warnings.Add("У картках різні ІПН — можливо, це різні люди. Об'єднання можливе лише з окремим підтвердженням.");
        var bs = source.Birthday?.Date; var bt = target.Birthday?.Date;
        if (bs != null && bt != null && bs != bt) warnings.Add("У картках різні дати народження.");
        if (!string.Equals((source.LastName ?? "").Trim(), (target.LastName ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) warnings.Add("У картках різні прізвища.");
        return new { source = Card(source), target = Card(target), moves = await CountsAsync(sourceId), ipnDiffers, warnings, irreversible = true };
    }

    public async Task<object> MergeAsync(string sourceId, PatientMergeRequest req)
    {
        var (source, target) = await LoadPairAsync(sourceId, req.TargetId);
        if (string.IsNullOrWhiteSpace(req.Reason)) throw ValidationException.Field("reason", "Вкажіть причину об'єднання карток");
        if (!req.Confirm) throw new ValidationException("Об'єднання незворотне: підтвердьте, що відкат неможливий (confirm=true)");
        var ipnDiffers = Ipn(source) != null && Ipn(target) != null && Ipn(source) != Ipn(target);
        if (ipnDiffers && !req.ConfirmDifferentIpn)
            throw new ConflictException("У картках різні ІПН — можливо, це різні люди. Якщо ви перевірили документи й це та сама особа, підтвердьте об'єднання попри різні ІПН.") { Code = "IPN_MISMATCH" };

        var moved = await CountsAsync(sourceId);
        var now = DateTime.UtcNow;
        LabPatientMerge? merge = null;
        var own = _db.Database.CurrentTransaction == null ? await _db.Database.BeginTransactionAsync() : null;
        try
        {
            var tid = target.Id;
            await _db.Orders.Where(o => o.PatientId == sourceId).ExecuteUpdateAsync(s => s.SetProperty(o => o.PatientId, tid));
            await _db.Notifications.Where(n => n.PatientId == sourceId).ExecuteUpdateAsync(s => s.SetProperty(n => n.PatientId, tid));
            await _db.CriticalAlerts.Where(a => a.PatientId == sourceId).ExecuteUpdateAsync(s => s.SetProperty(a => a.PatientId, tid));
            await _db.PatientAppLinks.Where(l => l.PatientId == sourceId).ExecuteUpdateAsync(s => s.SetProperty(l => l.PatientId, tid));   // профілі застосунку переходять на основну картку
            await _db.PatientInsurances.Where(i => i.PatientCardId == sourceId).ExecuteUpdateAsync(s => s.SetProperty(i => i.PatientCardId, tid));
            await _db.Referrals.Where(r => r.PatientCardId == sourceId).ExecuteUpdateAsync(s => s.SetProperty(r => r.PatientCardId, (string?)tid));
            await _db.PaperReferrals.Where(r => r.PatientCardId == sourceId).ExecuteUpdateAsync(s => s.SetProperty(r => r.PatientCardId, tid));
            await _db.DiagnosticReports.Where(r => r.PatientCardId == sourceId).ExecuteUpdateAsync(s => s.SetProperty(r => r.PatientCardId, (string?)tid));
            var targetKinds = await _db.PatientConsents.Where(c => c.PatientId == tid).Select(c => c.Kind).ToListAsync();
            var consentsKept = 0;
            foreach (var c in await _db.PatientConsents.Where(c => c.PatientId == sourceId).ToListAsync())
            {
                if (targetKinds.Contains(c.Kind)) { _db.PatientConsents.Remove(c); _audit.Log("DELETE", "lab_patient_consent", c.Id, new { c.PatientId, c.Kind, c.IsGranted }, null, "Об'єднання карток: діє згода основної картки"); }
                else { c.PatientId = tid; consentsKept++; }
            }
            moved["consents"] = consentsKept;
            if (source.SubscribedToNotifications && !target.SubscribedToNotifications) target.SubscribedToNotifications = true;
            source.RecordState = RecordStates.Deleted;
            source.ModifiedOn = now; source.ModifiedBy = _current.IsResolved ? _current.EmployeeId : MedLinkEnums.EmptyGuid;
            merge = new LabPatientMerge
            {
                SourcePatientId = sourceId, TargetPatientId = tid, SourceCaption = source.Caption, TargetCaption = target.Caption,
                Reason = req.Reason!.Trim(), DifferentIpnConfirmed = ipnDiffers, MovedJson = JsonSerializer.Serialize(moved), MergedById = _current.IsResolved ? _current.EmployeeId : null, MergedAt = now
            };
            _db.PatientMerges.Add(merge);
            _audit.Log("MERGE_PATIENT", "ord_patient", sourceId, new { sourceId, source = merge.SourceCaption }, new { targetId = tid, target = merge.TargetCaption, moved, ipnDiffers }, req.Reason);
            await _db.SaveChangesAsync();
            if (own != null) await own.CommitAsync();
        }
        finally
        {
            if (own != null) await own.DisposeAsync();
        }
        return new { merge!.Id, sourcePatientId = sourceId, targetPatientId = target.Id, moved, merge.MergedAt, differentIpnConfirmed = ipnDiffers };
    }

    public async Task<object> JournalAsync(string? patientId)
    {
        var q = _db.PatientMerges.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(patientId)) q = q.Where(m => m.SourcePatientId == patientId || m.TargetPatientId == patientId);
        var rows = await q.OrderByDescending(m => m.MergedAt).Take(500).ToListAsync();
        var ids = rows.Where(r => r.MergedById != null).Select(r => r.MergedById!).Distinct().ToList();
        var names = await _db.Employees.AsNoTracking().Where(e => ids.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Caption ?? "");
        return rows.Select(m => new
        {
            m.Id, m.SourcePatientId, m.SourceCaption, m.TargetPatientId, m.TargetCaption, m.Reason, m.DifferentIpnConfirmed, m.MergedAt,
            mergedBy = m.MergedById == null ? null : names.GetValueOrDefault(m.MergedById), moved = JsonSerializer.Deserialize<Dictionary<string, int>>(m.MovedJson)
        }).ToList();
    }
}
