namespace WorkReportTool.Services;

/// <summary>
/// Lets a page request a switch to another top-level page (e.g. Dashboard's
/// "...and N more" jumping to Reports) without coupling it directly to
/// AppShell, which owns the actual page-switching state.
/// </summary>
public sealed class AppNavigationState
{
    public event Action<AppPage>? NavigateRequested;

    public void RequestNavigate(AppPage page) => NavigateRequested?.Invoke(page);
}
