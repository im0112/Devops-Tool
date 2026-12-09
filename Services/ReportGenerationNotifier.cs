namespace WorkReportTool.Services;

/// <summary>
/// Lets the "Recently generated" panel refresh itself after any report tab
/// generates an export, without coupling the two sibling components
/// directly to each other.
/// </summary>
public sealed class ReportGenerationNotifier
{
    public event Action? ReportGenerated;

    public void NotifyGenerated() => ReportGenerated?.Invoke();
}
