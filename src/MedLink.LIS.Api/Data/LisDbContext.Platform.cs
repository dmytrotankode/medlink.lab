// Пакет 3.10 «Платформа»: набори даних і індекси моніторингу, обслуговування БД, оновлень, підтримки, обліку використання,
// звірки парку приладів і міграції з TerraLab. Окремий partial-файл, щоб не чіпати спільний LisDbContext.cs.
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data;

public partial class LisDbContext
{
    public DbSet<LabMonitoringAlert> MonitoringAlerts => Set<LabMonitoringAlert>();
    public DbSet<LabDbBackup> DbBackups => Set<LabDbBackup>();
    public DbSet<LabAuditLogArchive> AuditLogArchive => Set<LabAuditLogArchive>();
    public DbSet<LabSystemUpdate> SystemUpdates => Set<LabSystemUpdate>();
    public DbSet<LabSupportRequest> SupportRequests => Set<LabSupportRequest>();
    public DbSet<LabUsageDaily> UsageDaily => Set<LabUsageDaily>();
    public DbSet<LabMigrationRun> MigrationRuns => Set<LabMigrationRun>();
    public DbSet<LabMigrationMap> MigrationMaps => Set<LabMigrationMap>();
    public DbSet<LabSupportBotChat> SupportBotChats => Set<LabSupportBotChat>();
    public DbSet<LabSupportBotMessage> SupportBotMessages => Set<LabSupportBotMessage>();
    public DbSet<LabFleetCheck> FleetChecks => Set<LabFleetCheck>();

    private static void ConfigurePlatform(ModelBuilder mb)
    {
        mb.Entity<LabMonitoringAlert>().HasIndex(a => new { a.Kind, a.ObjectId, a.ResolvedAt });
        mb.Entity<LabMonitoringAlert>().HasIndex(a => a.RaisedAt);
        mb.Entity<LabDbBackup>().HasIndex(b => b.CreatedOn);
        mb.Entity<LabAuditLogArchive>().HasIndex(a => a.At);
        mb.Entity<LabSystemUpdate>().HasIndex(u => u.StartedAt);
        mb.Entity<LabSupportRequest>().HasIndex(r => r.Number).IsUnique();
        mb.Entity<LabSupportRequest>().HasIndex(r => new { r.Status, r.CreatedOn });
        mb.Entity<LabUsageDaily>().HasIndex(u => u.Day).IsUnique();
        mb.Entity<LabMigrationMap>().HasIndex(m => new { m.SourceSystem, m.EntityType, m.SourceKey }).IsUnique();
        mb.Entity<LabMigrationRun>().HasIndex(r => r.StartedAt);
        mb.Entity<LabSupportBotChat>().HasIndex(c => new { c.Channel, c.ExternalChatId }).IsUnique();
        mb.Entity<LabSupportBotMessage>().HasIndex(m => new { m.Channel, m.Direction, m.ExternalMessageId }).IsUnique();
        mb.Entity<LabSupportBotMessage>().HasIndex(m => m.RequestId);
    }
}
