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
    /// Current Azure DevOps state (System.State) for arbitrary work item IDs —
    /// used for 交辦事項 items that link to a ticket, read-only display only
    /// (not every linked ticket is a task; parent/requirement-level tickets
    /// do carry a meaningful state, unlike the task-level items this app
    /// otherwise deals with — see the comment on AzureDevOpsClient). IDs with
    /// no result (deleted, or the lookup failed) are simply absent from the
    /// returned dictionary rather than throwing.
    /// </summary>
    Task<IReadOnlyDictionary<int, string>> GetWorkItemStatesAsync(IReadOnlyList<int> ids, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks that the given (not-yet-saved) URL/token can actually reach
    /// and authenticate against the server — for the Settings page's "Test
    /// connection" button, before the user commits unverified values. The
    /// reason is returned separately from any raw technical detail so the
    /// UI layer can localize the former while leaving the latter (HTTP
    /// status text, exception messages) untranslated.
    /// </summary>
    Task<ConnectionTestResult> TestConnectionAsync(string baseUrl, string personalAccessToken, CancellationToken cancellationToken = default);
}

public enum ConnectionTestReason
{
    NoUrl,
    Success,
    HttpError,
    Exception,
}

public readonly record struct ConnectionTestResult(bool Success, ConnectionTestReason Reason, string? Detail);
