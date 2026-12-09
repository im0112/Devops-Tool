using Microsoft.EntityFrameworkCore;
using WorkReportTool.Domain.Abstractions;
using WorkReportTool.Domain.Entities;

namespace WorkReportTool.Infrastructure.Persistence;

public sealed class SqliteAssignedItemRepository(IDbContextFactory<AppDbContext> contextFactory) : IAssignedItemRepository
{
    public async Task<IReadOnlyList<AssignedItem>> GetPendingAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.AssignedItems
            .Where(x => x.DeployedAtUtc == null)
            .OrderBy(x => x.SortOrder)
            .ToListAsync(cancellationToken);
    }

    public async Task<AssignedItem?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.AssignedItems.FindAsync([id], cancellationToken);
    }

    public async Task<AssignedItem> AddAsync(AssignedItem item, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var maxSortOrder = await db.AssignedItems.MaxAsync(x => (int?)x.SortOrder, cancellationToken) ?? 0;
        item.SortOrder = maxSortOrder + 1;

        db.AssignedItems.Add(item);
        await db.SaveChangesAsync(cancellationToken);
        return item;
    }

    public async Task UpdateAsync(AssignedItem updated, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var item = await db.AssignedItems.FindAsync([updated.Id], cancellationToken);
        if (item is null)
        {
            return;
        }

        item.WorkItemId = updated.WorkItemId;
        item.TicketRef = updated.TicketRef;
        item.Site = updated.Site;
        item.Description = updated.Description;
        item.CheckedInOn = updated.CheckedInOn;
        item.CreatedOn = updated.CreatedOn;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var item = await db.AssignedItems.FindAsync([id], cancellationToken);
        if (item is null)
        {
            return;
        }

        db.AssignedItems.Remove(item);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task MarkDeployedAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var item = await db.AssignedItems.FindAsync([id], cancellationToken);
        if (item is null)
        {
            return;
        }

        item.DeployedAtUtc = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task SetCheckedInOnAsync(int id, DateOnly? checkedInOn, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var item = await db.AssignedItems.FindAsync([id], cancellationToken);
        if (item is null)
        {
            return;
        }

        item.CheckedInOn = checkedInOn;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task RestoreAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var item = await db.AssignedItems.FindAsync([id], cancellationToken);
        if (item is null)
        {
            return;
        }

        item.DeployedAtUtc = null;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateSortOrderAsync(IReadOnlyList<int> orderedIds, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        for (var index = 0; index < orderedIds.Count; index++)
        {
            var item = await db.AssignedItems.FindAsync([orderedIds[index]], cancellationToken);
            if (item is not null)
            {
                item.SortOrder = index;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
