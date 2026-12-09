namespace WorkReportTool.Domain.Entities;

/// <summary>
/// One revision the assignee personally made to a work item — any field,
/// not specifically hours logged (that's the narrower concept
/// <see cref="WorkItem.HoursLoggedThisDay"/> tracks for the Daily Report).
/// Mirrors Azure DevOps' own work item History panel: a timestamped,
/// human-readable line per change.
/// </summary>
public sealed record WorkItemActivity(int WorkItemId, string WorkItemTitle, DateTimeOffset Timestamp, string Description);
