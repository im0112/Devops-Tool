using WorkReportTool.Domain.Abstractions;
using WorkReportTool.Domain.Entities;

namespace WorkReportTool.Services;

/// <summary>
/// Translates the app's own UI chrome (nav labels, headers, hints, buttons)
/// between Traditional Chinese and English — never the generated report
/// (.md) output, which always renders from its template regardless of this
/// setting. Backed by a flat key -> (zh, en) dictionary rather than .resx +
/// IStringLocalizer: this app has no per-request culture (it's a desktop
/// BlazorWebView, not an ASP.NET Core host), so the usual resx/localizer
/// machinery would add ceremony without buying anything a plain dictionary
/// doesn't already give for a toggle this app controls itself.
/// </summary>
public sealed class LocalizationService(IAppConfigProvider configProvider)
{
    public event Action? Changed;

    public AppLanguage Language { get; private set; } = AppLanguage.TraditionalChinese;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var config = await configProvider.LoadAsync(cancellationToken);
        Language = config.Ui.Language;
    }

    public async Task SetLanguageAsync(AppLanguage language, CancellationToken cancellationToken = default)
    {
        if (Language == language)
        {
            return;
        }

        Language = language;

        var config = await configProvider.LoadAsync(cancellationToken);
        await configProvider.SaveAsync(new AppConfig
        {
            AzureDevOps = config.AzureDevOps,
            Sync = config.Sync,
            Reports = config.Reports,
            Ui = new UiConfig { Language = language },
        }, cancellationToken);

        Changed?.Invoke();
    }

    /// <summary>Looks up a UI string by key — returns the key itself if missing, so a typo shows up as visibly wrong instead of silently blank.</summary>
    public string T(string key) =>
        Strings.TryGetValue(key, out var pair) ? (Language == AppLanguage.English ? pair.En : pair.Zh) : key;

    /// <summary>
    /// Translates the manual status tag for a 今日工作事項 item (已簽入/已擱置)
    /// for DISPLAY ONLY — the stored/compared value passed to SetStatusAsync
    /// and exposed to report templates as {{ item.status }} always stays the
    /// original Chinese text regardless of UI language, since report output
    /// is out of scope and other code compares against the raw value.
    /// </summary>
    public string TranslateManualStatus(string status)
    {
        if (Language == AppLanguage.TraditionalChinese || string.IsNullOrEmpty(status))
        {
            return status;
        }

        return ManualStatuses.GetValueOrDefault(status, status);
    }

    private static readonly Dictionary<string, string> ManualStatuses = new()
    {
        ["已簽入"] = "Checked in",
        ["已擱置"] = "On hold",
    };

    /// <summary>
    /// Translates a 交辦事項 site code — including the combined codes
    /// CombineSites/DecomposeSites in DailyReportPanel produce (e.g. "山35",
    /// "山海") — by decomposing to individual site codes, translating each,
    /// and joining. Falls back to the raw code untranslated if it's not one
    /// of the known combinations (e.g. legacy free-typed site text).
    /// </summary>
    public string TranslateSite(string site)
    {
        if (Language == AppLanguage.TraditionalChinese || string.IsNullOrEmpty(site))
        {
            return site;
        }

        var parts = DecomposeSiteCode(site);
        return parts.Count == 0 ? site : string.Join(" + ", parts.Select(p => SiteNames.GetValueOrDefault(p, p)));
    }

    private static IReadOnlyList<string> DecomposeSiteCode(string combined) => combined switch
    {
        "山海" => ["山3", "山5", "海1"],
        "山35" => ["山3", "山5"],
        "山3海1" => ["山3", "海1"],
        "山5海1" => ["山5", "海1"],
        "山3" => ["山3"],
        "山5" => ["山5"],
        "海1" => ["海1"],
        _ => [],
    };

    private static readonly Dictionary<string, string> SiteNames = new()
    {
        ["山3"] = "Mountain 3",
        ["山5"] = "Mountain 5",
        ["海1"] = "Sea 1",
    };

    /// <summary>
    /// Translates a 交辦事項 item's live Azure DevOps status (System.State on
    /// the linked ticket) — arbitrary text from an external system, so this
    /// is a best-effort lookup of the values actually seen in this org's
    /// board; anything unrecognized is shown as-is rather than guessed at.
    /// </summary>
    public string TranslateAdoStatus(string status)
    {
        if (Language == AppLanguage.TraditionalChinese || string.IsNullOrEmpty(status))
        {
            return status;
        }

        return AdoStatuses.GetValueOrDefault(status, status);
    }

    private static readonly Dictionary<string, string> AdoStatuses = new()
    {
        ["待处理"] = "Pending",
        ["正在进行"] = "In Progress",
        ["已完成待確認(測試)"] = "Completed, Pending Verification (Testing)",
        ["完成"] = "Done",
    };

    private static readonly Dictionary<string, (string Zh, string En)> Strings = new()
    {
        // --- AppShell: brand, nav + page title/subtitle ---
        ["app.brand"] = ("DevOps小工具", "DevOps Tools"),
        ["nav.dashboard"] = ("儀表板", "Dashboard"),
        ["nav.reports"] = ("報表", "Reports"),
        ["nav.templates"] = ("範本", "Templates"),
        ["nav.settings"] = ("設定", "Settings"),
        ["page.dashboard.title"] = ("儀表板", "Dashboard"),
        ["page.dashboard.subtitle"] = ("個人摘要 — 團隊檢視功能規劃中", "Your personal summary — team view is on the roadmap"),
        ["page.reports.title"] = ("報表", "Reports"),
        ["page.reports.subtitle"] = ("從目前看板資料產生報表，匯出為 Markdown", "Generate a report from the current board data, export it as Markdown"),
        ["page.templates.title"] = ("報表範本", "Report templates"),
        ["page.templates.subtitle"] = ("自訂報表產生結果的樣式，即時預覽 Markdown 輸出", "Customize what a generated report looks like, preview the Markdown output live"),
        ["page.settings.title"] = ("設定", "Settings"),
        ["page.settings.subtitle"] = ("Azure DevOps 連線與報表輸出位置", "Connection to Azure DevOps and report output location"),

        // --- Dashboard ---
        ["dashboard.tab.personal"] = ("個人", "Personal"),
        ["dashboard.tab.team"] = ("團隊", "Team"),
        ["dashboard.stat.todayitems"] = ("今日工作事項", "Today's work items"),
        ["dashboard.stat.hourstoday"] = ("今日已記錄工時", "Hours logged today"),
        ["dashboard.stat.pendingassigned"] = ("待處理交辦事項", "Pending assigned items"),
        ["dashboard.stat.reportsgenerated"] = ("已產生報表", "Reports generated"),
        ["dashboard.stat.vsyesterday"] = ("與昨日相比", "vs yesterday"),
        ["dashboard.stat.sameas"] = ("與昨日相同", "same as"),
        ["dashboard.stat.awaitingcheckin"] = ("等待簽入", "awaiting check-in"),
        ["dashboard.stat.last7days"] = ("過去 7 天", "last 7 days"),
        ["dashboard.panel.pendingbysite"] = ("待處理交辦事項（依站點）", "Pending assigned items by site"),
        ["dashboard.panel.pendingassigned"] = ("待處理交辦事項", "Pending assigned items"),
        ["dashboard.panel.recentactivity"] = ("近期活動", "Recent activity"),
        ["dashboard.panel.total"] = ("項，共計", "total"),
        ["dashboard.panel.notcheckedin"] = ("尚未簽入", "Not yet checked in"),
        ["dashboard.panel.recentactivitysub"] = ("過去 7 天內變更的工作項目", "Work items you changed, last 7 days"),
        ["dashboard.empty.nopending"] = ("目前沒有待處理項目。", "Nothing pending."),
        ["dashboard.empty.noactivity"] = ("過去 7 天沒有任何活動。", "No activity in the last 7 days."),
        ["dashboard.donut.pending"] = ("待處理", "pending"),
        ["dashboard.more"] = ("更多", "more"),
        ["dashboard.and"] = ("… 還有", "… and"),
        ["dashboard.recentactivity.showing"] = ("僅顯示最近", "Showing the most recent"),
        ["dashboard.recentactivity.entries"] = ("筆紀錄。", "entries."),
        ["dashboard.notwiredup"] = ("尚未串接。", "Not wired up yet."),
        ["dashboard.today"] = ("今天", "Today"),
        ["dashboard.yesterday"] = ("昨天", "Yesterday"),

        // --- Reports page ---
        ["reports.tab.sprint"] = ("Sprint 狀態報表", "Sprint status report"),
        ["reports.tab.time"] = ("工時追蹤摘要", "Time tracking summary"),
        ["reports.tab.export"] = ("工作項目匯出", "Work item export"),
        ["reports.notwiredup"] = ("尚未串接。", "Not wired up yet."),
        ["reports.recentlygenerated"] = ("近期產生的報表", "Recently generated"),
        ["reports.nothinggenerated"] = ("尚未產生任何報表。", "Nothing generated yet."),
        ["reports.col.report"] = ("報表", "Report"),
        ["reports.col.date"] = ("日期", "Date"),
        ["reports.col.generated"] = ("產生時間", "Generated"),
        ["reports.col.filename"] = ("檔案名稱", "File name"),
        ["reports.col.location"] = ("位置", "Location"),
        ["reports.open"] = ("開啟", "Open"),
        ["reports.couldntopenfile"] = ("無法開啟檔案", "Couldn't open file"),

        // --- Settings ---
        ["settings.language"] = ("語言", "Language"),
        ["settings.language.hint"] = ("僅影響應用程式本身的介面 — 產生的報表內容不受影響", "Only changes the app's own UI — generated reports are unaffected"),
        ["settings.adoconnection"] = ("Azure DevOps 連線", "Azure DevOps connection"),
        ["settings.orgurl"] = ("組織網址", "Organization URL"),
        ["settings.orgurl.hint"] = ("包含 collection 與 project，例如 https://host/Collection/Project", "Includes the collection and project, e.g. https://host/Collection/Project"),
        ["settings.pat"] = ("個人存取權杖", "Personal access token"),
        ["settings.pat.hint"] = ("僅授予 Work Items (Read) 權限 — 以純文字儲存於 config.json", "Scope it to Work Items (Read) only — stored as plain text in config.json"),
        ["settings.testconnection"] = ("測試連線", "Test connection"),
        ["settings.testing"] = ("測試中...", "Testing..."),
        ["settings.sync"] = ("同步", "Sync"),
        ["settings.sync.hint"] = ("儀表板與每日報表自動從 Azure DevOps 重新整理的頻率 —「手動」僅在按下立即同步時才更新", "How often Dashboard and Daily Report automatically refresh from Azure DevOps — \"Manual\" only refreshes when you click Sync now"),
        ["settings.sync.5min"] = ("5 分鐘", "5 min"),
        ["settings.sync.15min"] = ("15 分鐘", "15 min"),
        ["settings.sync.1hr"] = ("1 小時", "1 hr"),
        ["settings.sync.manual"] = ("手動", "Manual"),
        ["settings.reports"] = ("報表", "Reports"),
        ["settings.outputfolder"] = ("輸出資料夾", "Output folder"),
        ["settings.outputfolder.hint"] = ("留空則使用預設的文件資料夾。可在路徑中加入 {year}/{month} 以依月份分類報表，例如 ...\\WorkReportTool\\{year}\\{month}", "Leave blank to use the default Documents folder. Add {year}/{month} anywhere in the path to group reports by month, e.g. ...\\WorkReportTool\\{year}\\{month}"),
        ["settings.browse"] = ("瀏覽…", "Browse…"),
        ["settings.filename"] = ("檔案名稱", "File name"),
        ["settings.filename.hint"] = ("{date} 會替換為報表日期，例如 daily-report-2026-11-03.md", "{date} is replaced with the report's date, e.g. daily-report-2026-11-03.md"),
        ["settings.save"] = ("儲存", "Save"),
        ["settings.about"] = ("關於", "About"),
        ["settings.version"] = ("版本", "Version"),
        ["settings.versionavailable"] = ("版本可供更新。", "is available."),
        ["settings.whatsnew"] = ("最新消息", "What's new"),
        ["settings.checkforupdates"] = ("檢查更新", "Check for updates"),
        ["settings.checking"] = ("檢查中…", "Checking…"),
        ["settings.uptodate"] = ("目前已是最新版本。", "You're up to date."),
        ["settings.updateto"] = ("更新並重新啟動至", "Update to"),
        ["settings.updateandrestart"] = ("並重新啟動", "& restart"),
        ["settings.updating"] = ("更新中…", "Updating…"),
        ["settings.downloading"] = ("下載中…", "Downloading…"),
        ["settings.saved"] = ("設定已儲存", "Settings saved"),
        ["settings.couldntcheckupdates"] = ("無法檢查更新", "Couldn't check for updates"),
        ["settings.updatefailed"] = ("更新失敗", "Update failed"),

        // --- Daily Report panel ---
        ["dailyreport.header"] = ("每日報表", "Daily report"),
        ["dailyreport.headersub"] = ("今日工作事項與目前交辦清單", "Today's work items and your running assigned list"),
        ["dailyreport.todayitems.header"] = ("今日工作事項", "Today's work items"),
        ["dailyreport.todayitems.hint"] = ("ID 會自動同步 — 點擊標題可編輯，進度與狀態需手動設定", "ID syncs automatically — click the title to edit it, set % and status by hand"),
        ["dailyreport.suggesttitle"] = ("建議標題", "Suggest a title"),
        ["dailyreport.suggest.parenttitle"] = ("父項標題", "Parent title"),
        ["dailyreport.suggest.parenttitlepluschild"] = ("父項標題 + 本項標題", "Parent title + this title"),
        ["dailyreport.suggest.parentprefixpluschild"] = ("父項前綴 + 本項標題", "Parent prefix + this title"),
        ["dailyreport.suggest.titleonly"] = ("僅本項標題", "This title only"),
        ["dailyreport.clicktoedit"] = ("點擊以編輯匯出時使用的標題", "Click to edit the title used in the export"),
        ["dailyreport.hours.today"] = ("今日+", "today +"),
        ["dailyreport.hours.cumulative"] = ("h（累計", "h (cumulative "),
        ["dailyreport.hours.suffix"] = ("h）", "h)"),
        ["dailyreport.addstatus"] = ("+ 狀態", "+ status"),
        ["dailyreport.parenthint"] = ("↳ 需求", "↳ Requirement"),
        ["dailyreport.openinado"] = ("在 Azure DevOps 中開啟", "Open in Azure DevOps"),
        ["dailyreport.assigned.header"] = ("交辦事項", "Assigned items"),
        ["dailyreport.assigned.hint"] = ("已簽入但尚未確認上線 — 部署完成後請勾選", "Checked in but not yet confirmed live — tick off once deployed to production"),
        ["dailyreport.dragtoreorder"] = ("拖曳以調整順序", "Drag to reorder"),
        ["dailyreport.checkedin"] = ("已簽入", "Checked in"),
        ["dailyreport.notcheckedin"] = ("未簽入", "Not checked in"),
        ["dailyreport.adostatus.tooltip"] = ("關聯 Azure DevOps 票證的目前狀態", "Current status of the linked Azure DevOps ticket"),
        ["dailyreport.workitemid"] = ("工作項目 ID", "Work item ID"),
        ["dailyreport.ticketref"] = ("票證編號", "Ticket ref"),
        ["dailyreport.site"] = ("站點", "Site"),
        ["dailyreport.description"] = ("描述", "Description"),
        ["dailyreport.createdon"] = ("建立日期", "Ticket created on"),
        ["dailyreport.checkedinon"] = ("簽入日期", "Checked in on"),
        ["dailyreport.save"] = ("儲存", "Save"),
        ["dailyreport.cancel"] = ("取消", "Cancel"),
        ["dailyreport.add"] = ("新增", "Add"),
        ["dailyreport.additem"] = ("新增項目", "Add item"),
        ["dailyreport.generateexport"] = ("產生並匯出 .md", "Generate & export .md"),
        ["dailyreport.markeddeployed"] = ("已標記為已部署", "Marked as deployed"),
        ["dailyreport.undo"] = ("復原", "Undo"),
        ["dailyreport.deleted"] = ("已刪除", "Deleted"),
        ["dailyreport.checkindatevalidation"] = ("簽入日期不可早於建立日期", "Checked-in date can't be before the created date"),
        ["dailyreport.exportedto"] = ("已匯出至", "Exported to"),
        ["dailyreport.couldntopenticket"] = ("無法開啟票證", "Couldn't open ticket"),
        ["dailyreport.couldntloadtoday"] = ("無法載入今日項目", "Couldn't load today's items"),

        // --- Site dropdown labels (edit/add forms) ---
        ["site.mountain3.label"] = ("山3（簡站）站", "Mountain 3 (Simple Station)"),
        ["site.mountain5.label"] = ("山5（繁站）站", "Mountain 5 (Complex Station)"),
        ["site.sea1.label"] = ("海1站", "Sea 1 Station"),

        // --- Sync status bar ---
        ["sync.syncing"] = ("同步中…", "Syncing…"),
        ["sync.syncnow"] = ("立即同步", "Sync now"),
        ["sync.notsyncedyet"] = ("尚未同步", "Not synced yet"),
        ["sync.syncedjustnow"] = ("剛剛已同步", "Synced just now"),
        ["sync.manualonly"] = ("僅手動同步", "manual sync only"),
        ["sync.pendingfirstsync"] = ("等待首次同步", "next sync pending first sync"),
        ["sync.duenow"] = ("下次同步即將開始", "next sync due now"),
        ["sync.nextsyncin"] = ("下次同步於", "next sync in"),

        // --- Release notes dialog ---
        ["update.available"] = ("有可用更新：", "Update available:"),
        ["update.notnow"] = ("稍後再說", "Not now"),
        ["update.updateto"] = ("更新至", "Update to"),
        ["update.updating"] = ("更新中…", "Updating…"),
        ["update.failed"] = ("更新失敗", "Update failed"),
    };
}
