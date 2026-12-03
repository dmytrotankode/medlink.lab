using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data.Seed;

/// <summary>Демо-журнали реєстрації (потік R4): журнал направлень і проб, журнал контролю якості та журнали результатів для підрозділів.
/// Наповнюється наявними замовленнями, результатами й записами ВКЯ (час запису береться з джерела). Ідемпотентно: журнали за кодом.</summary>
public sealed class RegJournalsDemoSeeder
{
    private const int MaxSections = 6, MaxOrders = 300, MaxResults = 600, MaxQc = 200;
    private readonly LisDbContext _db;
    public RegJournalsDemoSeeder(LisDbContext db) => _db = db;

    public async Task SeedAsync()
    {
        var created = new List<LabRegJournal>();
        async Task<LabRegJournal> EnsureAsync(string code, string name, string kind, string? sectionId, string basis)
        {
            var j = await _db.RegJournals.FirstOrDefaultAsync(x => x.Code == code);
            if (j != null) return j;
            j = new LabRegJournal { Code = code, Name = name, Kind = kind, LabSectionId = sectionId, NumberMask = kind == RegJournalKinds.Referrals ? "{yyyy}-{seq6}" : "{yy}/{seq5}", ResetPeriod = JournalResetPeriods.Year, FormBasis = basis };
            _db.RegJournals.Add(j);
            created.Add(j);
            return j;
        }

        await EnsureAsync("REG-REF", "Журнал реєстрації направлень і проб", RegJournalKinds.Referrals, null, "за змістом ф. 250/о");
        await EnsureAsync("QC-ALL", "Журнал контролю якості", RegJournalKinds.Qc, null, "внутрішня форма закладу");
        var sections = await _db.Sections.AsNoTracking().Where(s => s.IsActive && s.RecordState != RecordStates.Deleted).OrderBy(s => s.Code).Take(MaxSections).ToListAsync();
        foreach (var s in sections) await EnsureAsync($"RES-{s.Code}", $"Журнал результатів: {s.Name}", RegJournalKinds.SectionResults, s.Id, "за змістом ф. 250/о, 259/о");
        if (created.Count == 0) return;
        await _db.SaveChangesAsync();

        // історія: від найстаршого до найновішого, щоб номери йшли хронологічно
        var orderIds = await _db.Orders.AsNoTracking().Where(o => o.RecordState != RecordStates.Deleted).OrderBy(o => o.OrderDatetime).Select(o => o.Id).Take(MaxOrders).ToListAsync();
        var testIds = await _db.OrderTests.AsNoTracking().Where(t => t.Result != null && t.Result.VerifiedAt != null).OrderBy(t => t.Result!.VerifiedAt).Select(t => t.Id).Take(MaxResults).ToListAsync();
        var qcIds = await _db.QcResults.AsNoTracking().OrderBy(r => r.RunAt).Select(r => r.Id).Take(MaxQc).ToListAsync();
        _db.RegBackfill = true;
        try
        {
            foreach (var id in orderIds) _db.EnqueueRegistration(Services.RegistrationJournalEngine.OrderSource, id);
            foreach (var id in testIds) _db.EnqueueRegistration(Services.RegistrationJournalEngine.ResultSource, id);
            foreach (var id in qcIds) _db.EnqueueRegistration(Services.RegistrationJournalEngine.QcSource, id);
            if (_db.PendingRegistrations.Count > 0) await _db.SaveChangesAsync();
        }
        finally { _db.RegBackfill = false; }
    }
}
