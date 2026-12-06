// Реєстраційні журнали (потік R4): набори, відкладена реєстрація в межах транзакції збереження.
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data;

public partial class LisDbContext
{
    public DbSet<LabRegJournal> RegJournals => Set<LabRegJournal>();
    public DbSet<LabRegEntry> RegEntries => Set<LabRegEntry>();
    public DbSet<LabRegNumberChange> RegNumberChanges => Set<LabRegNumberChange>();

    /// <summary>Джерела, що очікують реєстрації в журналах: (вид, ідентифікатор). Обробляються при збереженні в тій самій транзакції.</summary>
    public List<(string Kind, string Id)> PendingRegistrations { get; } = new();
    /// <summary>Хто реєструє (графа Виконавець); задається при постановці в чергу.</summary>
    public (string? Id, string? Name) Registrar { get; set; }
    /// <summary>Наповнення журналів історичними записами (демо): час запису береться з джерела.</summary>
    public bool RegBackfill { get; set; }
    private bool _registering;

    public void EnqueueRegistration(string kind, string id, Infrastructure.ICurrentEmployee? by = null)
    {
        PendingRegistrations.Add((kind, id));
        if (by is { IsResolved: true }) Registrar = (by.EmployeeId, by.FullName);
    }

    private static void ModelRegJournals(ModelBuilder mb)
    {
        mb.Entity<LabRegJournal>().HasIndex(j => j.Code).IsUnique();
        mb.Entity<LabRegJournal>().HasIndex(j => j.LabSectionId);
        // RN1: номер унікальний серед активних записів журналу в періоді (null у active_number — анульовано, не враховується)
        mb.Entity<LabRegEntry>().HasIndex(e => new { e.JournalId, e.PeriodKey, e.SequenceValue });
        mb.Entity<LabRegEntry>().HasIndex(e => new { e.JournalId, e.PeriodKey, e.ActiveNumber }).IsUnique();
        mb.Entity<LabRegEntry>().HasIndex(e => new { e.JournalId, e.PeriodKey, e.RegNumber });
        mb.Entity<LabRegNumberChange>().HasIndex(c => c.EntryId);
        mb.Entity<LabRegNumberChange>().HasIndex(c => new { c.JournalId, c.OldPeriodKey, c.OldNumber });
        mb.Entity<LabRegNumberChange>().HasOne(c => c.Entry).WithMany().HasForeignKey(c => c.EntryId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<LabRegEntry>().HasIndex(e => new { e.JournalId, e.SourceKind, e.SourceRef });
        mb.Entity<LabRegEntry>().HasIndex(e => new { e.JournalId, e.RegisteredAt });
        mb.Entity<LabRegEntry>().HasIndex(e => e.OrderId);
        mb.Entity<LabRegEntry>().HasOne(e => e.Journal).WithMany().HasForeignKey(e => e.JournalId).OnDelete(DeleteBehavior.Restrict);
        mb.Entity<LabRegJournal>().HasOne(j => j.Section).WithMany().HasForeignKey(j => j.LabSectionId).OnDelete(DeleteBehavior.Restrict);
    }

    /// <summary>
    /// RN1, страховка «не пізніше першого результату» і подія «взято в роботу»: перший результат тесту або перехід у IN_ANALYSIS
    /// ставить тест у чергу присвоєння номера журналу відділення (номер присвоюється в тій самій транзакції).
    /// </summary>
    private void CollectRegNumberTriggers()
    {
        if (RegBackfill || _registering) return;
        foreach (var e in ChangeTracker.Entries<LabTestResult>())
            if (e.State == EntityState.Added && !string.IsNullOrEmpty(e.Entity.OrderTestId)) PendingRegistrations.Add((Services.RegistrationJournalEngine.TestProgressSource, e.Entity.OrderTestId));
        foreach (var e in ChangeTracker.Entries<LabOrderTest>())
            if (e.State == EntityState.Modified && e.Entity.Status == OrderTestStatuses.InAnalysis && e.Property(nameof(LabOrderTest.Status)).IsModified)
                PendingRegistrations.Add((Services.RegistrationJournalEngine.TestProgressSource, e.Entity.Id));
        foreach (var e in ChangeTracker.Entries<LabOrder>())
            if (e.State == EntityState.Modified && e.Entity.Status == OrderStatuses.Cancelled && e.Property(nameof(LabOrder.Status)).IsModified)
                PendingRegistrations.Add((Services.RegistrationJournalEngine.OrderCancelledSource, e.Entity.Id));
    }

    /// <summary>Зберегти зміни та зареєструвати відкладені джерела в журналах однією транзакцією (номери без пропусків).</summary>
    private async Task<int> SaveWithRegistrationAsync(CancellationToken ct)
    {
        var own = Database.CurrentTransaction == null;
        await using var tx = own ? await Database.BeginTransactionAsync(ct) : null;
        _registering = true;
        try
        {
            var n = await SaveChangesAsync(ct);
            var items = PendingRegistrations.Distinct().ToList();
            PendingRegistrations.Clear();
            await Services.RegistrationJournalEngine.ProcessAsync(this, items, ct);
            n += await SaveChangesAsync(ct);
            if (tx != null) await tx.CommitAsync(ct);
            return n;
        }
        finally { _registering = false; }
    }
}
