using WorkReportTool.Domain.Entities;

namespace WorkReportTool.Domain.Abstractions;

public interface IWorkItemAnnotationRepository
{
    Task<WorkItemAnnotation?> GetAsync(int workItemId, CancellationToken cancellationToken = default);
    Task UpsertAsync(WorkItemAnnotation annotation, CancellationToken cancellationToken = default);
}
