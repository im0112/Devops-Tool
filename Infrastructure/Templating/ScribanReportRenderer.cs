using Scriban;
using WorkReportTool.Domain.Abstractions;

namespace WorkReportTool.Infrastructure.Templating;

public sealed class ScribanReportRenderer : IReportTemplateRenderer
{
    public string Render(string templateSource, object model)
    {
        var template = Template.Parse(templateSource);
        if (template.HasErrors)
        {
            throw new InvalidOperationException(
                $"Template parse error: {string.Join("; ", template.Messages)}");
        }

        return template.Render(model);
    }
}
