// Ресурсна модель послуги і технологічні карти (пакет 3.8, ТЗ розд. 40): набори таблиць і індекси в окремому файлі.
using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data;

public partial class LisDbContext
{
    public DbSet<LabResourceRate> ResourceRates => Set<LabResourceRate>();
    public DbSet<LabServiceResource> ServiceResources => Set<LabServiceResource>();
    public DbSet<LabRouteMap> RouteMaps => Set<LabRouteMap>();
    public DbSet<LabRouteStep> RouteSteps => Set<LabRouteStep>();
    public DbSet<LabRouteDeviation> RouteDeviations => Set<LabRouteDeviation>();

    private static void ModelRouteResources(ModelBuilder mb)
    {
        mb.Entity<LabResourceRate>().HasIndex(r => new { r.Kind, r.Code }).IsUnique();
        mb.Entity<LabServiceResource>().HasIndex(r => new { r.TestCode, r.Kind });
        mb.Entity<LabRouteMap>().HasIndex(r => r.Code).IsUnique();
        mb.Entity<LabRouteStep>().HasIndex(r => new { r.RouteId, r.Seq }).IsUnique();
        mb.Entity<LabRouteDeviation>().HasIndex(d => new { d.SampleId, d.StageCode, d.Kind });
        mb.Entity<LabRouteDeviation>().HasIndex(d => new { d.ResolvedAt, d.DetectedAt });
    }
}
