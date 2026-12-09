namespace WorkReportTool.Domain.Entities;

/// <summary>
/// A work item pulled from Azure DevOps for today's activity. Fields here are
/// limited to what Azure DevOps actually tracks reliably — Site and Status are
/// deliberately not part of this type because the board doesn't carry them;
/// see <see cref="WorkItemAnnotation"/> for the user-supplied counterpart.
/// </summary>
public sealed record WorkItem
{
    public required int Id { get; init; }
    public required string Title { get; init; }
    public required string AssignedTo { get; init; }
    public required DateTimeOffset ChangedDate { get; init; }
    public double CompletedHours { get; init; }
    public double RemainingHours { get; init; }

    /// <summary>
    /// Hours logged specifically on the queried date (end-of-day value minus
    /// start-of-day value, both read from revision history) — not the same
    /// as CompletedHours, which is the item's all-time cumulative total.
    /// </summary>
    public double HoursLoggedThisDay { get; init; }

    /// <summary>
    /// The parent requirement/story this task belongs to, if any — this org's
    /// workflow often splits "the original ticket" (parent) from "the task
    /// detail actually worked on" (this item), so both are worth recording.
    /// </summary>
    public int? ParentId { get; init; }
    public string? ParentTitle { get; init; }
}
