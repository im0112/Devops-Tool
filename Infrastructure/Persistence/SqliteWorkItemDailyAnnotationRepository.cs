using Microsoft.EntityFrameworkCore;
using WorkReportTool.Domain.Abstractions;
using WorkReportTool.Domain.Entities;

namespace WorkReportTool.Infrastructure.Persistence;

public sealed class SqliteWorkItemDailyAnnotationRepository(IDbContextFactory<AppDbContext> contextFactory) : IWorkItemDailyAnnotationRepository
{
    public async Task<WorkItemDailyAnnotation?> GetAsync(int workItemId, DateOnly date, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.WorkItemDailyAnnotations.FindAsync([workItemId, date], cancellationToken);
    }

    public async Task UpsertAsync(WorkItemDailyAnnotation annotation, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var existing = await db.WorkItemDailyAnnotations.FindAsync([annotation.WorkItemId, annotation.Date], cancellationToken);
        if (existing is null)
        {
            db.WorkItemDailyAnnotations.Add(annotation);
        }
        else
        {
            existing.Status = annotation.Status;
            existing.PercentComplete = annotation.PercentComplete;
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
