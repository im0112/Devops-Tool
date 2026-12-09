namespace WorkReportTool.Domain.Abstractions;

public interface IReportTemplateRenderer
{
    /// <summary>Renders a Scriban template source against the given model to Markdown text.</summary>
    string Render(string templateSource, object model);
}
