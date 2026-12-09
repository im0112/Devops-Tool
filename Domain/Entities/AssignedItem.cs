namespace WorkReportTool.Domain.Entities;

/// <summary>
/// An entry in 交辦事項 — work that has been checked in but isn't confirmed
/// deployed to production yet. Entirely user-managed: added by hand when
/// something is checked in, removed by hand once it's live, since the team's
/// Azure DevOps has no pipeline/release tracking to automate either step.
/// </summary>
public sealed class AssignedItem
{
    public int Id { get; init; }
    public int? WorkItemId { get; set; }
    public string? TicketRef { get; set; }
    public required string Site { get; set; }
    public required string Description { get; set; }
    public DateOnly? CheckedInOn { get; set; }
    public DateOnly? CreatedOn { get; set; }
    public DateTimeOffset? DeployedAtUtc { get; set; }
    public int SortOrder { get; set; }

    public bool IsPending => DeployedAtUtc is null;
}
