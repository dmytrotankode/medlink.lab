// =============================================================================
// Вивантаження даних пацієнта (FR-GAP-073): усе, що лабораторія зберігає про пацієнта, одним JSON-файлом — для запиту суб'єкта
// персональних даних і перенесення. Лише поточна організація (RLS). Кожне вивантаження пишеться в аудит.
// =============================================================================
using MedLink.LIS.Api.Data;
using MedLink.LIS.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Services;

public sealed class PatientExportService
{
    private readonly LisDbContext _db;
    private readonly IAuditService _audit;
    public PatientExportService(LisDbContext db, IAuditService audit) { _db = db; _audit = audit; }

    public async Task<object> ExportAsync(string id)
    {
        var patient = await _db.Patients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id) ?? throw NotFoundException.For("Пацієнт", id);
        var identifiers = await _db.PatientIdentifiers.AsNoTracking().Where(x => x.PatientId == id).ToListAsync();
        var consents = await _db.PatientConsents.AsNoTracking().Where(x => x.PatientId == id).ToListAsync();
        var orders = await _db.Orders.AsNoTracking().Where(o => o.PatientId == id).OrderBy(o => o.OrderDatetime).ToListAsync();
        var orderIds = orders.Select(o => o.Id).ToList();
        var samples = await _db.Samples.AsNoTracking().Where(s => orderIds.Contains(s.OrderId)).ToListAsync();
        var tests = await _db.OrderTests.AsNoTracking().Where(t => orderIds.Contains(t.OrderId)).ToListAsync();
        var testIds = tests.Select(t => t.Id).ToList();
        var results = await _db.Results.AsNoTracking().Where(r => testIds.Contains(r.OrderTestId)).ToListAsync();
        var history = await _db.ResultHistory.AsNoTracking().Where(h => testIds.Contains(h.OrderTestId)).ToListAsync();
        var notifications = await _db.Notifications.AsNoTracking().Where(n => n.PatientId == id).ToListAsync();
        var insurances = await _db.PatientInsurances.AsNoTracking().Where(i => i.PatientCardId == id).ToListAsync();

        _audit.Log("PATIENT_EXPORT", "ord_patient", id, null, new { orders = orders.Count, results = results.Count }, "Вивантаження даних пацієнта");
        await _db.SaveChangesAsync();
        return new
        {
            exportedAt = DateTime.UtcNow,
            format = "medlink-lis-patient-export/1",
            patient,
            identifiers,
            consents,
            orders,
            samples,
            orderTests = tests,
            results,
            resultHistory = history,
            notifications,
            insurances,
            counts = new { orders = orders.Count, samples = samples.Count, tests = tests.Count, results = results.Count, notifications = notifications.Count }
        };
    }
}
