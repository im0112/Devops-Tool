using WorkReportTool.Domain.Entities;

namespace WorkReportTool.Domain.Abstractions;

public interface IAzureDevOpsClient
{
    /// <summary>Work items assigned to the configured user, changed on the given date.</summary>
    Task<IReadOnlyList<WorkItem>> GetTodayWorkItemsAsync(DateOnly date, CancellationToken cancellationToken = default);

    /// <summary>
    /// Every day in the last <paramref name="days"/> days on which the
    /// assignee personally touched one of their work items — any field, not
    /// just hours logged. Unlike <see cref="GetTodayWorkItemsAsync"/>, this
    /// isn't scoped to a single date and doesn't require an hours delta.
    /// </summary>
    Task<IReadOnlyList<WorkItemActivity>> GetRecentActivityAsync(int days, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks that the given (not-yet-saved) URL/token can actually reach
    /// and authenticate against the server — for the Settings page's "Test
    /// connection" button, before the user commits unverified values.
    /// </summary>
    Task<(bool Success, string Message)> TestConnectionAsync(string baseUrl, string personalAccessToken, CancellationToken cancellationToken = default);
}
