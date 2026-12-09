using WorkReportTool.Domain.Entities;

namespace WorkReportTool.Domain.Abstractions;

public interface IAssignedItemRepository
{
    /// <summary>All items not yet marked deployed, in their saved display order.</summary>
    Task<IReadOnlyList<AssignedItem>> GetPendingAsync(CancellationToken cancellationToken = default);

    Task<AssignedItem?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    Task<AssignedItem> AddAsync(AssignedItem item, CancellationToken cancellationToken = default);

    /// <summary>Applies WorkItemId/TicketRef/Site/Description/CheckedInOn/CreatedOn from <paramref name="updated"/> onto the row matching its Id.</summary>
    Task UpdateAsync(AssignedItem updated, CancellationToken cancellationToken = default);

    Task DeleteAsync(int id, CancellationToken cancellationToken = default);

    Task MarkDeployedAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Sets or clears the checked-in date, toggled from the 交辦事項 row.</summary>
    Task SetCheckedInOnAsync(int id, DateOnly? checkedInOn, CancellationToken cancellationToken = default);

    /// <summary>Undoes a deploy mark within the toast's undo window.</summary>
    Task RestoreAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Persists the drag-and-drop order from the Daily Report ledger.</summary>
    Task UpdateSortOrderAsync(IReadOnlyList<int> orderedIds, CancellationToken cancellationToken = default);
}
