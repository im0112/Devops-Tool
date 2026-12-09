namespace WorkReportTool.Domain.Entities;

/// <summary>A record of one report export, for the "Recently generated" history list.</summary>
public sealed class GeneratedReport
{
    public int Id { get; init; }
    public required string ReportType { get; init; }
    public required string RangeLabel { get; init; }
    public required DateTimeOffset GeneratedAtUtc { get; set; }
    public required string FilePath { get; init; }
}
