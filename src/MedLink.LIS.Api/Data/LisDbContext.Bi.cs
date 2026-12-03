// Епідмоніторинг: правила кластерів резистентних ізолятів і сигнали.
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data;

public partial class LisDbContext
{
    public DbSet<LabEpiSignalRule> EpiSignalRules => Set<LabEpiSignalRule>();
    public DbSet<LabEpiSignal> EpiSignals => Set<LabEpiSignal>();
    public DbSet<LabKpiDaily> KpiDaily => Set<LabKpiDaily>();

    private static void ModelEpiSignals(ModelBuilder mb)
    {
        mb.Entity<LabEpiSignalRule>().HasIndex(r => r.Phenotype).IsUnique();
        mb.Entity<LabEpiSignal>().HasIndex(s => new { s.Phenotype, s.OrganismCode, s.Ward });
        mb.Entity<LabEpiSignal>().HasIndex(s => new { s.Status, s.DetectedAt });
        mb.Entity<LabKpiDaily>().HasIndex(s => new { s.Metric, s.Day });
    }
}
