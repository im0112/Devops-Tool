using System.Windows;
using Microsoft.AspNetCore.Components.WebView;
using Microsoft.AspNetCore.Components.WebView.Wpf;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Web.WebView2.Core;
using WorkReportTool.Services;
using WorkReportTool.UI.Components;

namespace WorkReportTool;

public partial class MainWindow : Window
{
    public MainWindow(IServiceProvider serviceProvider)
    {
        InitializeComponent();

        // MainWindow is a DI singleton living for the whole app run, same as
        // LocalizationService, so this subscription never needs to be torn down.
        var localization = serviceProvider.GetRequiredService<LocalizationService>();
        Title = localization.T("app.brand");
        localization.Changed += () => Dispatcher.Invoke(() => Title = localization.T("app.brand"));

        BlazorWebViewHost.Services = serviceProvider;
        BlazorWebViewHost.RootComponents.Add(new RootComponent { Selector = "#app", ComponentType = typeof(AppShell) });

        // Ghost/stale-frame rendering on startup is a known WebView2 GPU
        // compositor issue in virtualized/RDP environments (the control's
        // first paint shows leftover pixels — or, after the above fix, a
        // visible blank gap — instead of actual content). StartupOverlay (a
        // plain WPF-rendered Border, immune to WebView2's own rendering
        // timing) covers the whole surface until the page has genuinely
        // finished loading, then gets hidden to reveal it underneath.
        BlazorWebViewHost.BlazorWebViewInitializing += (_, e) =>
            e.EnvironmentOptions = new CoreWebView2EnvironmentOptions { AdditionalBrowserArguments = "--disable-gpu" };

        BlazorWebViewHost.BlazorWebViewInitialized += (_, e) =>
        {
            e.WebView.CoreWebView2InitializationCompleted += (_, initArgs) =>
            {
                if (initArgs.IsSuccess)
                {
                    e.WebView.CoreWebView2.NavigationCompleted += (_, _) =>
                        Dispatcher.Invoke(() => StartupOverlay.Visibility = Visibility.Collapsed);
                }
            };
        };

        // Safety net: never leave the overlay stuck covering the app forever
        // if NavigationCompleted doesn't fire for some reason.
        var fallbackTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        fallbackTimer.Tick += (_, _) =>
        {
            StartupOverlay.Visibility = Visibility.Collapsed;
            fallbackTimer.Stop();
        };
        fallbackTimer.Start();
    }
}
