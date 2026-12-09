using System.IO;
using Microsoft.EntityFrameworkCore;
using WorkReportTool.Domain.Entities;

namespace WorkReportTool.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<AssignedItem> AssignedItems => Set<AssignedItem>();
    public DbSet<WorkItemAnnotation> WorkItemAnnotations => Set<WorkItemAnnotation>();
    public DbSet<WorkItemDailyAnnotation> WorkItemDailyAnnotations => Set<WorkItemDailyAnnotation>();
    public DbSet<GeneratedReport> GeneratedReports => Set<GeneratedReport>();
    public DbSet<ReportTemplate> ReportTemplates => Set<ReportTemplate>();

    /// <summary>Full path to the SQLite file under %AppData%, created on first run.</summary>
    public static string DatabasePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "WorkReportTool",
        "data.db");

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AssignedItem>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedOnAdd();
            entity.HasIndex(x => x.DeployedAtUtc);
        });

        modelBuilder.Entity<WorkItemAnnotation>(entity =>
        {
            entity.HasKey(x => x.WorkItemId);
        });

        modelBuilder.Entity<WorkItemDailyAnnotation>(entity =>
        {
            entity.HasKey(x => new { x.WorkItemId, x.Date });
        });

        modelBuilder.Entity<GeneratedReport>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedOnAdd();
            entity.HasIndex(x => x.GeneratedAtUtc);
        });

        modelBuilder.Entity<ReportTemplate>(entity =>
        {
            entity.HasKey(x => x.Key);
        });
    }
}
