using System.IO;
using System.Windows;
using Microsoft.AspNetCore.Components.WebView.Wpf;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MudBlazor.Services;
using WorkReportTool.Services;
using WorkReportTool.Domain.Abstractions;
using WorkReportTool.Infrastructure.AzureDevOps;
using WorkReportTool.Infrastructure.Configuration;
using WorkReportTool.Infrastructure.Persistence;
using WorkReportTool.Infrastructure.Templating;

namespace WorkReportTool;

public partial class App : Application
{
    private IHost? _host;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _host = Host.CreateDefaultBuilder()
            .ConfigureServices(ConfigureServices)
            .Build();

        await _host.StartAsync();

        var contextFactory = _host.Services.GetRequiredService<IDbContextFactory<AppDbContext>>();
        await using (var db = await contextFactory.CreateDbContextAsync())
        {
            await db.Database.MigrateAsync();
        }

        await _host.Services.GetRequiredService<LocalizationService>().InitializeAsync();

        var mainWindow = _host.Services.GetRequiredService<MainWindow>();
        mainWindow.Show();
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        if (_host is not null)
        {
            await _host.StopAsync();
            _host.Dispose();
        }

        base.OnExit(e);
    }

    private static void ConfigureServices(HostBuilderContext context, IServiceCollection services)
    {
        services.AddWpfBlazorWebView();
        services.AddMudServices(config =>
        {
            // Default is true: a new snackbar with identical text (e.g. two
            // "Marked as deployed" toasts for different items) reuses the
            // existing instance instead of starting a fresh one — so if the
            // first toast is already partway through its auto-dismiss timer,
            // the "reused" one inherits that remaining time instead of
            // getting its own full duration, cutting short the window to
            // click "Undo" on the second action.
            config.SnackbarConfiguration.PreventDuplicates = false;
        });

        services.AddSingleton<IAppConfigProvider, JsonAppConfigProvider>();
        services.AddSingleton<IFolderPickerService, FolderPickerService>();

        Directory.CreateDirectory(Path.GetDirectoryName(AppDbContext.DatabasePath)!);
        services.AddDbContextFactory<AppDbContext>(options =>
            options.UseSqlite($"Data Source={AppDbContext.DatabasePath}"));

        services.AddSingleton<IAssignedItemRepository, SqliteAssignedItemRepository>();
        services.AddSingleton<IWorkItemAnnotationRepository, SqliteWorkItemAnnotationRepository>();
        services.AddSingleton<IWorkItemDailyAnnotationRepository, SqliteWorkItemDailyAnnotationRepository>();
        services.AddSingleton<IGeneratedReportRepository, SqliteGeneratedReportRepository>();
        services.AddSingleton<IReportTemplateRepository, SqliteReportTemplateRepository>();

        // Default HttpClient timeout is 100s — with a bad/expired PAT against
        // a server that doesn't fail fast, a sync (which makes several
        // sequential calls) could take minutes to finally surface as an
        // error, reading as a hang even though AzureDevOpsSyncService now
        // catches and reports the failure instead of crashing the renderer.
        services.AddHttpClient<IAzureDevOpsClient, AzureDevOpsClient>(client => client.Timeout = TimeSpan.FromSeconds(20));
        services.AddHttpClient<AppUpdateService>();

        services.AddSingleton<IReportTemplateRenderer, ScribanReportRenderer>();
        services.AddSingleton<ReportGenerationNotifier>();
        services.AddSingleton<AppNavigationState>();
        services.AddSingleton<LocalizationService>();
        // Singleton, not Scoped: WPF BlazorWebView never creates a new DI
        // scope per request — it's one root scope for the entire app run —
        // so Scoped already behaved identically to Singleton here. Made
        // explicit now that AzureDevOpsSyncService (a Singleton cache) needs
        // to depend on it, which DI forbids for a Scoped service.
        services.AddSingleton<DailyReportService>();
        services.AddSingleton<AzureDevOpsSyncService>();

        services.AddSingleton<MainWindow>();
    }
}
