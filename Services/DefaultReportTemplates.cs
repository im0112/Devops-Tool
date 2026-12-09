namespace WorkReportTool.Services;

/// <summary>
/// The original built-in Scriban source, used as the starting point in the
/// Templates page and as a fallback for a key with no saved override yet.
/// </summary>
public static class DefaultReportTemplates
{
    public const string DailyReportKey = "daily-report";

    public const string DailyReport = """
        今日工作事項（{{ today }}）
        {{ for item in today_items -}}
        {{ item.index }}. {{ item.export_title }}{{ if item.percent > 0 }}（{{ item.percent }}%）{{ end }}{{ item.status }}
        {{ end }}
        交辦事項
        {{ for item in assigned_items -}}
        {{ item.index }}. {{ item.id }}{{ if item.ticket_ref }} - {{ item.ticket_ref }}{{ end }} - {{ item.site }} - {{ item.title }}{{ if item.checkin_date }}，{{ item.checkin_date }}已簽入{{ end }}（{{ item.created_date }}）
        {{ end }}
        """;
}
