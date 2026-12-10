using System.IO;
using WorkReportTool.Domain.Abstractions;
using WorkReportTool.Domain.Entities;

namespace WorkReportTool.Services;

/// <summary>
/// Orchestrates the Daily Report: combines auto-synced work items (annotated
/// with a user-supplied status tag) and the manually-managed 交辦事項 list
/// into one model, then renders and exports it.
/// </summary>
public sealed class DailyReportService(
    IAzureDevOpsClient azureDevOpsClient,
    IWorkItemAnnotationRepository annotationRepository,
    IWorkItemDailyAnnotationRepository dailyAnnotationRepository,
    IAssignedItemRepository assignedItemRepository,
    IGeneratedReportRepository generatedReportRepository,
    IReportTemplateRenderer renderer,
    IAppConfigProvider configProvider,
    ReportGenerationNotifier notifier)
{
    public async Task<DailyReportModel> BuildTodayReportAsync(DateOnly date, CancellationToken cancellationToken = default)
    {
        var workItems = await azureDevOpsClient.GetTodayWorkItemsAsync(date, cancellationToken);

        var idsInList = workItems.Select(w => w.Id).ToHashSet();

        var todayItems = new List<TodayItemModel>();
        foreach (var workItem in workItems)
        {
            var titleAnnotation = await annotationRepository.GetAsync(workItem.Id, cancellationToken);
            var dailyAnnotation = await dailyAnnotationRepository.GetAsync(workItem.Id, date, cancellationToken);
            // Skip the parent hint when the parent is already its own row in
            // today's list — showing it both ways is redundant, not extra info.
            var showParent = workItem.ParentId.HasValue && !idsInList.Contains(workItem.ParentId.Value);

            // CustomTitle (a manual override, edited inline in the UI, or
            // picked from the per-item "Suggest a title" options) always
            // wins once set — otherwise just the item's own raw ADO title.
            var exportTitle = !string.IsNullOrWhiteSpace(titleAnnotation?.CustomTitle)
                ? titleAnnotation.CustomTitle
                : workItem.Title;

            todayItems.Add(new TodayItemModel(
                Index: todayItems.Count + 1,
                Id: workItem.Id,
                Title: workItem.Title,
                ExportTitle: exportTitle,
                Percent: dailyAnnotation?.PercentComplete ?? 0,
                Status: dailyAnnotation?.Status ?? "",
                Hours: workItem.CompletedHours,
                HoursToday: workItem.HoursLoggedThisDay,
                ParentId: showParent ? workItem.ParentId : null,
                ParentTitle: showParent ? workItem.ParentTitle : null));
        }

        var pending = await assignedItemRepository.GetPendingAsync(cancellationToken);

        // Read-only, pulled live from Azure DevOps (System.State on whatever
        // ticket each item links to) — not every 交辦事項 row has a
        // WorkItemId (some are ad-hoc, no ticket at all), so only look up
        // the ones that do.
        var linkedIds = pending.Where(i => i.WorkItemId.HasValue).Select(i => i.WorkItemId!.Value).Distinct().ToList();
        var states = await azureDevOpsClient.GetWorkItemStatesAsync(linkedIds, cancellationToken);

        var assignedItems = pending
            .Select((item, index) => new AssignedItemModel(
                Index: index + 1,
                LocalId: item.Id,
                Id: item.WorkItemId,
                TicketRef: item.TicketRef,
                Site: item.Site,
                Title: item.Description,
                CheckinDate: item.CheckedInOn?.ToString("MM/dd"),
                CreatedDate: item.CreatedOn?.ToString("MM/dd"),
                Status: item.WorkItemId.HasValue && states.TryGetValue(item.WorkItemId.Value, out var state) ? state : ""))
            .ToList();

        return new DailyReportModel(date.ToString("MM/dd"), todayItems, assignedItems);
    }

    public async Task<string> GenerateAndExportAsync(string templateSource, DateOnly date, CancellationToken cancellationToken = default)
    {
        var model = await BuildTodayReportAsync(date, cancellationToken);
        var markdown = renderer.Render(templateSource, model).TrimEnd('\r', '\n');

        var config = await configProvider.LoadAsync(cancellationToken);
        var outputFolder = string.IsNullOrWhiteSpace(config.Reports.OutputFolder)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "WorkReportTool")
            : config.Reports.OutputFolder;
        // {year}/{month} are optional, user-typed placeholders (same idea as
        // {date} in the file name below) — grouping into month subfolders is
        // something the user opts into by including them in the path, not
        // something imposed on every setup.
        outputFolder = outputFolder
            .Replace("{year}", date.ToString("yyyy"))
            .Replace("{month}", date.ToString("MM"));
        Directory.CreateDirectory(outputFolder);

        var fileNameTemplate = string.IsNullOrWhiteSpace(config.Reports.FileNameTemplate)
            ? "daily-report-{date}"
            : config.Reports.FileNameTemplate;
        var fileName = fileNameTemplate.Replace("{date}", date.ToString("yyyy-MM-dd"));
        foreach (var invalidChar in Path.GetInvalidFileNameChars())
        {
            fileName = fileName.Replace(invalidChar, '_');
        }

        var filePath = Path.Combine(outputFolder, $"{fileName}.md");
        await File.WriteAllTextAsync(filePath, markdown, cancellationToken);

        await generatedReportRepository.UpsertAsync(new GeneratedReport
        {
            ReportType = "Daily report",
            RangeLabel = date.ToString("MM/dd"),
            GeneratedAtUtc = DateTimeOffset.UtcNow,
            FilePath = filePath,
        }, cancellationToken);
        notifier.NotifyGenerated();

        return filePath;
    }
}
