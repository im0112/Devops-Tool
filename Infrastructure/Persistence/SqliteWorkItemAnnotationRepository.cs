using Microsoft.EntityFrameworkCore;
using WorkReportTool.Domain.Abstractions;
using WorkReportTool.Domain.Entities;

namespace WorkReportTool.Infrastructure.Persistence;

public sealed class SqliteWorkItemAnnotationRepository(IDbContextFactory<AppDbContext> contextFactory) : IWorkItemAnnotationRepository
{
    public async Task<WorkItemAnnotation?> GetAsync(int workItemId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.WorkItemAnnotations.FirstOrDefaultAsync(x => x.WorkItemId == workItemId, cancellationToken);
    }

    public async Task UpsertAsync(WorkItemAnnotation annotation, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var existing = await db.WorkItemAnnotations.FindAsync([annotation.WorkItemId], cancellationToken);
        if (existing is null)
        {
            db.WorkItemAnnotations.Add(annotation);
        }
        else
        {
            existing.CustomTitle = annotation.CustomTitle;
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
