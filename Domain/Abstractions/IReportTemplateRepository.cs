using WorkReportTool.Domain.Entities;

namespace WorkReportTool.Domain.Abstractions;

public interface IReportTemplateRepository
{
    Task<ReportTemplate?> GetAsync(string key, CancellationToken cancellationToken = default);
    Task UpsertAsync(ReportTemplate template, CancellationToken cancellationToken = default);
}
