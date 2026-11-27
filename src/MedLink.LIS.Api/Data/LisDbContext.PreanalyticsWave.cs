// Преаналітика-хвиля (пакет 3.5): набори даних і індекси. Окремий partial, щоб не чіпати основний контекст.
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data;

public partial class LisDbContext
{
    // --- преаналітика-хвиля: пункти забору, PWA кур'єра, резервні штрихкоди, простій, штативи, офлайн-синхронізація (FR-PRE-001, FR-GAP-071, FR-TL-023/024, FR-TND-006/025) ---
    public DbSet<LabCollectionPointProfile> CollectionPointProfiles => Set<LabCollectionPointProfile>();
    public DbSet<LabCourierScan> CourierScans => Set<LabCourierScan>();
    public DbSet<LabReserveBarcodeRange> ReserveBarcodeRanges => Set<LabReserveBarcodeRange>();
    public DbSet<LabDowntimeIncident> DowntimeIncidents => Set<LabDowntimeIncident>();
    public DbSet<LabWorkRack> WorkRacks => Set<LabWorkRack>();
    public DbSet<LabWorkRackPosition> WorkRackPositions => Set<LabWorkRackPosition>();
    public DbSet<LabOfflineSync> OfflineSyncs => Set<LabOfflineSync>();
    // --- політика зберігання зразків і акти утилізації (FR-GAP-050) ---
    public DbSet<LabSampleRetentionPolicy> RetentionPolicies => Set<LabSampleRetentionPolicy>();
    public DbSet<LabSampleDisposalAct> DisposalActs => Set<LabSampleDisposalAct>();

    private static void ConfigurePreanalyticsWave(ModelBuilder mb)
    {
        mb.Entity<LabCollectionPointProfile>().HasIndex(p => p.DivisionId).IsUnique();
        mb.Entity<LabCourierScan>().HasIndex(c => c.ClientEventId).IsUnique();
        mb.Entity<LabCourierScan>().HasIndex(c => c.ScannedAt);
        mb.Entity<LabReserveBarcodeRange>().HasIndex(r => new { r.Prefix, r.RangeFrom });
        mb.Entity<LabDowntimeIncident>().HasIndex(d => d.StartedAt);
        mb.Entity<LabWorkRack>().HasIndex(r => r.Code).IsUnique();
        mb.Entity<LabWorkRackPosition>().HasIndex(p => new { p.RackId, p.Position, p.ReleasedAt });
        mb.Entity<LabWorkRackPosition>().HasIndex(p => p.SampleId);
        mb.Entity<LabOfflineSync>().HasIndex(s => s.ClientId).IsUnique();
        mb.Entity<LabOfflineSync>().HasIndex(s => new { s.Status, s.ReceivedAt });
        mb.Entity<LabSampleRetentionPolicy>().HasIndex(p => new { p.SectionId, p.BiomaterialTypeId });
        mb.Entity<LabSampleDisposalAct>().HasIndex(a => a.Number);
        // нові обов'язкові колонки наявних таблиць: значення для наявних рядків задає БД
        mb.Entity<LabOrder>().Property(o => o.IsBackdated).HasDefaultValue(false);
        mb.Entity<LabOrderSample>().Property(s => s.IsReserveBarcode).HasDefaultValue(false);
    }
}
