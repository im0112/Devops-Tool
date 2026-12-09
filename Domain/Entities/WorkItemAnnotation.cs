namespace WorkReportTool.Domain.Entities;

/// <summary>
/// A simplified/custom title override for a work item, used in the export
/// instead of a verbose or technical raw ADO title (e.g. one naming a
/// specific code symbol) — no regex can guess the "right" simplified
/// phrasing, so this is a deliberate manual override. Keyed by the work
/// item's own ID only (not by date, unlike <see cref="WorkItemDailyAnnotation"/>)
/// since a title simplification describes what the ticket IS, not something
/// specific to a given day's report entry — it should stay the same however
/// many days the same ticket keeps showing up.
/// </summary>
public sealed class WorkItemAnnotation
{
    public required int WorkItemId { get; init; }
    public string? CustomTitle { get; set; }
}
