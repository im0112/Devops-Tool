using WorkReportTool.Domain.Entities;

namespace WorkReportTool.Domain.Abstractions;

public interface IWorkItemDailyAnnotationRepository
{
    Task<WorkItemDailyAnnotation?> GetAsync(int workItemId, DateOnly date, CancellationToken cancellationToken = default);
    Task UpsertAsync(WorkItemDailyAnnotation annotation, CancellationToken cancellationToken = default);
}
