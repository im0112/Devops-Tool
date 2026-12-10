namespace WorkReportTool.Domain.Entities;

/// <summary>
/// The full contents of config.json — one connection to one Azure DevOps
/// project, plus sync and report preferences. Deliberately plain-text (no
/// encryption): the user accepted that tradeoff for ease of editing, scoping
/// the PAT to Work Items (Read) as the mitigation.
/// </summary>
public sealed class AppConfig
{
    public AzureDevOpsConfig AzureDevOps { get; init; } = new();
    public SyncConfig Sync { get; init; } = new();
    public ReportsConfig Reports { get; init; } = new();
    public UiConfig Ui { get; init; } = new();
}

public sealed class UiConfig
{
    /// <summary>
    /// Only affects the live app's own UI chrome (nav labels, headers, hints,
    /// buttons) — never the generated report (.md) output, which always
    /// renders exactly as the template specifies regardless of this setting.
    /// </summary>
    public AppLanguage Language { get; init; } = AppLanguage.TraditionalChinese;
}

public enum AppLanguage
{
    TraditionalChinese,
    English,
}

public sealed class AzureDevOpsConfig
{
    /// <summary>
    /// Full base URL up to and including the project — works for both
    /// Azure DevOps Services (https://dev.azure.com/org/project) and
    /// on-premises Azure DevOps Server (https://host/Collection/Project).
    /// </summary>
    public string BaseUrl { get; init; } = "";

    public string PersonalAccessToken { get; init; } = "";
}

public sealed class SyncConfig
{
    public int IntervalMinutes { get; init; } = 15;
}

public sealed class ReportsConfig
{
    public string DefaultTemplate { get; init; } = "daily";
    public string OutputFolder { get; init; } = "";

    /// <summary>
    /// File name (without extension) for the exported .md, with "{date}"
    /// replaced by the report's date (yyyy-MM-dd). Defaults to the original
    /// hardcoded naming so existing setups keep producing the same files.
    /// </summary>
    public string FileNameTemplate { get; init; } = "daily-report-{date}";
}

/// <summary>
/// One way to compose a child item's export title from its parent's title —
/// offered as manual per-item suggestions in the Daily Report (see
/// <see cref="WorkReportTool.Services.ParentTitleComposer"/>), not applied
/// automatically; an item's title otherwise just stays its own raw ADO title.
/// </summary>
public enum ParentTitleStrategy
{
    /// <summary>Keep the item's own raw ADO title untouched.</summary>
    RawTitle,

    /// <summary>The parent's full title, as-is.</summary>
    ParentTitle,

    /// <summary>The parent's full title, followed by " - " and this item's own title.</summary>
    ParentTitlePlusChildTitle,

    /// <summary>
    /// Everything in the parent's title except its last " - "-delimited
    /// segment (the ticket/site prefix, whatever shape it is), followed by
    /// this item's own title instead of the parent's trailing description.
    /// </summary>
    ParentPrefixPlusChildTitle,
}
