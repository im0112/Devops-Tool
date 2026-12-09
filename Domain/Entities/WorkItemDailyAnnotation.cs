namespace WorkReportTool.Domain.Entities;

/// <summary>
/// User-supplied status and progress for a work item, scoped to one specific
/// report date — Status (已簽入/已擱置) is manual knowledge Azure DevOps has
/// no field for, and PercentComplete is keyed in by hand rather than derived
/// from ADO's completed/remaining hours (those don't reflect real progress).
/// Keyed by (WorkItemId, Date) rather than WorkItemId alone: the same ticket
/// can show up across multiple days as more hours get logged on it, and each
/// day's report entry describes that day's own progress — carrying a stale
/// value (e.g. 100% from an earlier day) forward into a later day's entry
/// would misrepresent it, so each date starts fresh.
/// </summary>
public sealed class WorkItemDailyAnnotation
{
    public required int WorkItemId { get; init; }
    public required DateOnly Date { get; init; }
    public string? Status { get; set; }
    public int? PercentComplete { get; set; }
}
