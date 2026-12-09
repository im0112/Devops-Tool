using Microsoft.EntityFrameworkCore;
using WorkReportTool.Domain.Abstractions;
using WorkReportTool.Domain.Entities;

namespace WorkReportTool.Infrastructure.Persistence;

public sealed class SqliteGeneratedReportRepository(IDbContextFactory<AppDbContext> contextFactory) : IGeneratedReportRepository
{
    public async Task<IReadOnlyList<GeneratedReport>> GetRecentAsync(int count = 10, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var reports = await db.GeneratedReports.ToListAsync(cancellationToken);
        return reports
            .OrderByDescending(x => x.GeneratedAtUtc)
            .Take(count)
            .ToList();
    }

    public async Task UpsertAsync(GeneratedReport report, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var existing = await db.GeneratedReports.FirstOrDefaultAsync(x => x.FilePath == report.FilePath, cancellationToken);
        if (existing is null)
        {
            db.GeneratedReports.Add(report);
        }
        else
        {
            existing.GeneratedAtUtc = report.GeneratedAtUtc;
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> ExistsForDateAsync(string reportType, DateOnly date, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var reports = await db.GeneratedReports
            .Where(x => x.ReportType == reportType)
            .ToListAsync(cancellationToken);
        return reports.Any(x => DateOnly.FromDateTime(x.GeneratedAtUtc.ToLocalTime().Date) == date);
    }
}
