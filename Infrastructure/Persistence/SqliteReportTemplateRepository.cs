using Microsoft.EntityFrameworkCore;
using WorkReportTool.Domain.Abstractions;
using WorkReportTool.Domain.Entities;

namespace WorkReportTool.Infrastructure.Persistence;

public sealed class SqliteReportTemplateRepository(IDbContextFactory<AppDbContext> contextFactory) : IReportTemplateRepository
{
    public async Task<ReportTemplate?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.ReportTemplates.FindAsync([key], cancellationToken);
    }

    public async Task UpsertAsync(ReportTemplate template, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var existing = await db.ReportTemplates.FindAsync([template.Key], cancellationToken);
        if (existing is null)
        {
            db.ReportTemplates.Add(template);
        }
        else
        {
            existing.Source = template.Source;
            existing.UpdatedAtUtc = template.UpdatedAtUtc;
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
