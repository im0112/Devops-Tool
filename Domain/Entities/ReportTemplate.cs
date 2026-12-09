namespace WorkReportTool.Domain.Entities;

/// <summary>
/// A user-editable Scriban template, keyed by a stable identifier (e.g.
/// "daily-report") rather than the display name so renaming in the UI later
/// doesn't orphan the saved source.
/// </summary>
public sealed class ReportTemplate
{
    public required string Key { get; init; }
    public required string Source { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}
