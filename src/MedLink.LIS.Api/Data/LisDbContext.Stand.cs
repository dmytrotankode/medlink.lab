// Стенд показу: журнал прогонів прокрутки вперед і глобальний стан стенду (заморозка).
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data;

public partial class LisDbContext
{
    public DbSet<LabStandRun> StandRuns => Set<LabStandRun>();
    public DbSet<LabStandState> StandStates => Set<LabStandState>();

    private static void ModelStand(ModelBuilder mb)
    {
        mb.Entity<LabStandRun>().HasIndex(r => r.StartedAt);
        mb.Entity<LabStandRun>().HasIndex(r => r.RunId);
    }
}
