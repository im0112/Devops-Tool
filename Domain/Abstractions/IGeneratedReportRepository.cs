using WorkReportTool.Domain.Entities;

namespace WorkReportTool.Domain.Abstractions;

public interface IGeneratedReportRepository
{
    Task<IReadOnlyList<GeneratedReport>> GetRecentAsync(int count = 10, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records a report export. Updates the existing entry's timestamp
    /// instead of adding a new one when a prior entry already points at the
    /// same file path (e.g. regenerating the same date overwrites the same
    /// file on disk) — otherwise the history would accumulate stale rows
    /// whose "Open" button shows content from a later regeneration, not what
    /// existed at that entry's own timestamp.
    /// </summary>
    Task UpsertAsync(GeneratedReport report, CancellationToken cancellationToken = default);
    Task<bool> ExistsForDateAsync(string reportType, DateOnly date, CancellationToken cancellationToken = default);
}
