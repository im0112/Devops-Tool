using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using WorkReportTool.Domain.Abstractions;
using WorkReportTool.Domain.Entities;

namespace WorkReportTool.Infrastructure.AzureDevOps;

/// <summary>
/// Talks to Azure DevOps (Services or on-prem Server — both expose the same
/// wit/* REST surface) to pull today's assigned work items.
///
/// Field mapping was confirmed against a real on-prem instance, not guessed:
/// Site and Status have no backing ADO field at all on task-level items (not
/// Tags, not Board Column — those only populate on parent Requirement items,
/// and Status values like "已簽入" don't exist as a System.State value on a
/// task). Both are deliberately left out of <see cref="WorkItem"/> and tagged
/// manually via <see cref="IWorkItemAnnotationRepository"/> instead.
/// System.State IS meaningful on whatever ticket 交辦事項 links to (usually a
/// Requirement, not a task) — see <see cref="GetWorkItemStatesAsync"/>, used
/// read-only there rather than tagged manually. Completed hours come from a
/// custom field, not the native (unused) CompletedWork field.
/// </summary>
public sealed class AzureDevOpsClient : IAzureDevOpsClient
{
    // This org's process template logs actual hours in a custom field
    // ("執行此工作之累計時數") rather than the native CompletedWork field.
    private const string CompletedHoursFieldReference = "Custom.25dd372a-b534-40e8-ab83-50624d6e0121";

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly HttpClient _httpClient;
    private readonly IAppConfigProvider _configProvider;

    public AzureDevOpsClient(HttpClient httpClient, IAppConfigProvider configProvider)
    {
        _httpClient = httpClient;
        _configProvider = configProvider;
    }

    public async Task<IReadOnlyList<WorkItem>> GetTodayWorkItemsAsync(DateOnly date, CancellationToken cancellationToken = default)
    {
        var ids = await QueryChangedWorkItemIdsAsync(date, cancellationToken);
        if (ids.Count == 0)
        {
            return [];
        }

        var records = await FetchWorkItemsAsync(ids, cancellationToken);
        var deltas = await Task.WhenAll(
            records.Select(r => GetHoursLoggedOnDateAsync(r.Item, r.AssignedToUniqueName, date, cancellationToken)));

        var filtered = new List<WorkItem>();
        for (var i = 0; i < records.Count; i++)
        {
            if (deltas[i] is { } delta)
            {
                filtered.Add(records[i].Item with { HoursLoggedThisDay = delta });
            }
        }

        return await EnrichWithParentTitlesAsync(filtered, cancellationToken);
    }

    // Fields that are metadata about the revision itself, not a meaningful
    // content change — always present, never worth a line in the activity
    // log. Known content fields get a friendly display name; anything else
    // falls back to its raw field reference rather than being hidden.
    private static readonly HashSet<string> NonContentFields =
    [
        "System.ChangedBy", "System.ChangedDate", "System.Rev", "System.RevisedDate",
        "System.AuthorizedDate", "System.Watermark", "System.AuthorizedAs",
    ];

    private static readonly Dictionary<string, string> FieldDisplayNames = new()
    {
        [CompletedHoursFieldReference] = "執行此工作之累計時數（小時）",
        ["System.State"] = "狀態",
        ["System.Title"] = "標題",
        ["System.AssignedTo"] = "指派對象",
        ["System.IterationPath"] = "迭代",
        ["Microsoft.VSTS.Scheduling.RemainingWork"] = "剩餘工作",
    };

    public async Task<IReadOnlyList<WorkItemActivity>> GetRecentActivityAsync(int days, CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var startDate = today.AddDays(-(days - 1));

        var ids = await QueryChangedWorkItemIdsAsync(startDate, cancellationToken);
        if (ids.Count == 0)
        {
            return [];
        }

        var records = await FetchWorkItemsAsync(ids, cancellationToken);
        var activity = new List<WorkItemActivity>();

        foreach (var (item, assignedToUniqueName) in records)
        {
            activity.AddRange(await GetActivityEventsAsync(item, assignedToUniqueName, startDate, today, cancellationToken));
        }

        return activity.OrderByDescending(a => a.Timestamp).ToList();
    }

    /// <summary>
    /// One human-readable line per revision <paramref name="assignedToUniqueName"/>
    /// personally authored on this item within [<paramref name="startDate"/>,
    /// <paramref name="endDate"/>] — mirroring Azure DevOps' own History panel,
    /// unlike the hours-specific scan in <see cref="GetHoursLoggedOnDateAsync"/>.
    /// Same carry-forward authorship tracking: ADO only restates
    /// "System.ChangedBy" in a revision's diff when the author actually
    /// differs from the previous revision.
    /// </summary>
    private async Task<List<WorkItemActivity>> GetActivityEventsAsync(WorkItem workItem, string? assignedToUniqueName, DateOnly startDate, DateOnly endDate, CancellationToken cancellationToken)
    {
        if (assignedToUniqueName is null)
        {
            return [];
        }

        using var response = await SendAsync(HttpMethod.Get,
            $"_apis/wit/workitems/{workItem.Id}/updates?api-version=6.0", null, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return [];
        }

        var result = await response.Content.ReadFromJsonAsync<WorkItemUpdatesResult>(JsonOptions, cancellationToken);
        if (result?.Value is null)
        {
            return [];
        }

        var events = new List<WorkItemActivity>();
        string? currentAuthor = null;

        foreach (var update in result.Value)
        {
            if (update.Fields?.TryGetValue("System.ChangedBy", out var changedByDiff) == true &&
                changedByDiff.TryGetProperty("newValue", out var changedByNewValue) &&
                changedByNewValue.TryGetProperty("uniqueName", out var changedByUniqueName))
            {
                currentAuthor = changedByUniqueName.GetString();
            }

            if (update.Fields?.TryGetValue("System.ChangedDate", out var changedDateDiff) != true ||
                !changedDateDiff.TryGetProperty("newValue", out var newValueElement) ||
                newValueElement.ValueKind != JsonValueKind.String ||
                !newValueElement.TryGetDateTimeOffset(out var changedAt))
            {
                continue;
            }

            if (changedAt.UtcDateTime < startDate.ToDateTime(TimeOnly.MinValue) ||
                changedAt.UtcDateTime >= endDate.AddDays(1).ToDateTime(TimeOnly.MinValue))
            {
                continue;
            }

            if (!string.Equals(currentAuthor, assignedToUniqueName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var description = DescribeRevision(update);
            if (description is not null)
            {
                events.Add(new WorkItemActivity(workItem.Id, workItem.Title, changedAt, description));
            }
        }

        return events;
    }

    /// <summary>
    /// Builds one summary line for a revision, e.g. "changed 狀態 to 完成" or
    /// "added 1 link" — joining multiple changes in the same revision with
    /// ", ", matching how ADO's own History panel bundles e.g. a link being
    /// added and another removed into a single row. Returns null if nothing
    /// in the revision is a real content change (just metadata).
    /// </summary>
    private static string? DescribeRevision(WorkItemUpdateRecord update)
    {
        var parts = new List<string>();

        if (update.Fields is not null)
        {
            foreach (var (fieldRef, diff) in update.Fields)
            {
                if (NonContentFields.Contains(fieldRef) || !diff.TryGetProperty("newValue", out var newValueEl))
                {
                    continue;
                }

                var displayName = FieldDisplayNames.GetValueOrDefault(fieldRef, fieldRef);
                parts.Add($"changed {displayName} to {FormatFieldValue(newValueEl)}");
            }
        }

        if (update.Relations?.Added is { Count: > 0 } added)
        {
            parts.Add($"added {added.Count} link{(added.Count == 1 ? "" : "s")}");
        }

        if (update.Relations?.Removed is { Count: > 0 } removed)
        {
            parts.Add($"removed {removed.Count} link{(removed.Count == 1 ? "" : "s")}");
        }

        return parts.Count == 0 ? null : string.Join(", ", parts);
    }

    private static string FormatFieldValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString() ?? "",
        JsonValueKind.Object when value.TryGetProperty("displayName", out var name) => name.GetString() ?? "",
        JsonValueKind.True or JsonValueKind.False => value.GetBoolean().ToString(),
        _ => value.ToString(),
    };

    /// <summary>
    /// Fills in ParentTitle for items that have a ParentId — a task's own
    /// title is just "what I did"; the parent requirement usually carries the
    /// site/ticket-ref/original-ask context the user wants recorded too.
    /// </summary>
    private async Task<IReadOnlyList<WorkItem>> EnrichWithParentTitlesAsync(List<WorkItem> items, CancellationToken cancellationToken)
    {
        var parentIds = items.Where(i => i.ParentId.HasValue).Select(i => i.ParentId!.Value).Distinct().ToList();
        if (parentIds.Count == 0)
        {
            return items;
        }

        using var response = await SendAsync(HttpMethod.Get,
            $"_apis/wit/workitems?ids={string.Join(',', parentIds)}&fields=System.Id,System.Title&api-version=6.0",
            null, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return items;
        }

        var result = await response.Content.ReadFromJsonAsync<WorkItemBatchResult>(JsonOptions, cancellationToken);
        var titlesById = result?.Value.ToDictionary(r => r.Id, r => GetString(r.Fields, "System.Title") ?? "") ?? [];

        return items
            .Select(item => item.ParentId.HasValue && titlesById.TryGetValue(item.ParentId.Value, out var title)
                ? item with { ParentTitle = title }
                : item)
            .ToList();
    }

    /// <summary>
    /// Hours logged specifically on <paramref name="date"/> — end-of-day
    /// value minus start-of-day value, both read from revision history —
    /// returned only if that net change is positive AND at least one of the
    /// contributing revisions was authored by the assignee; null otherwise
    /// (meaning: don't include this item for this date).
    ///
    /// Deliberately does NOT compare against the item's current live hours
    /// value: a later query for a past date (e.g. "yesterday") must not be
    /// affected by changes made on OTHER days — if it used the live value,
    /// logging more hours today would silently wipe out yesterday's entry by
    /// making yesterday's "current vs start-of-yesterday" comparison look
    /// unrelated to what actually happened yesterday. Both endpoints come
    /// from the revision history within this date's own window only.
    ///
    /// Checking each revision's delta in isolation would also wrongly count a
    /// value that goes up and back down within the day (typo entered as 3,
    /// corrected to 2) — only the net change across the whole day represents
    /// real logged work. Authorship is tracked with carry-forward, since ADO
    /// only records "System.ChangedBy" in a revision's diff when the author
    /// actually differs from the previous revision — a teammate's unrelated
    /// later edit (e.g. re-parenting) overwrites the item's overall ChangedBy
    /// snapshot to someone else even though the assignee's own hours-logging
    /// revision earlier that day is still in the history.
    ///
    /// Fails open (returns the live CompletedHours) if the history can't be
    /// read, so a lookup hiccup never silently hides work.
    /// </summary>
    private async Task<double?> GetHoursLoggedOnDateAsync(WorkItem workItem, string? assignedToUniqueName, DateOnly date, CancellationToken cancellationToken)
    {
        var nextDay = date.AddDays(1);

        using var response = await SendAsync(HttpMethod.Get,
            $"_apis/wit/workitems/{workItem.Id}/updates?api-version=6.0", null, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return workItem.CompletedHours;
        }

        var result = await response.Content.ReadFromJsonAsync<WorkItemUpdatesResult>(JsonOptions, cancellationToken);
        if (result?.Value is null)
        {
            return workItem.CompletedHours;
        }

        // Updates come back oldest-first. currentAuthor carries forward
        // across revisions where ChangedBy wasn't re-stated.
        double? hoursAtStartOfDay = null;
        double? hoursAtEndOfDay = null;
        var hoursChangedByAssignee = false;
        string? currentAuthor = null;

        foreach (var update in result.Value)
        {
            if (update.Fields is null)
            {
                continue;
            }

            if (update.Fields.TryGetValue("System.ChangedBy", out var changedByDiff) &&
                changedByDiff.TryGetProperty("newValue", out var changedByNewValue) &&
                changedByNewValue.TryGetProperty("uniqueName", out var changedByUniqueName))
            {
                currentAuthor = changedByUniqueName.GetString();
            }

            if (!update.Fields.TryGetValue("System.ChangedDate", out var changedDateDiff) ||
                !changedDateDiff.TryGetProperty("newValue", out var newValueElement) ||
                newValueElement.ValueKind != JsonValueKind.String ||
                !newValueElement.TryGetDateTimeOffset(out var changedAt))
            {
                continue;
            }

            if (changedAt.UtcDateTime < date.ToDateTime(TimeOnly.MinValue) ||
                changedAt.UtcDateTime >= nextDay.ToDateTime(TimeOnly.MinValue))
            {
                continue;
            }

            if (!update.Fields.TryGetValue(CompletedHoursFieldReference, out var hoursDiff))
            {
                continue;
            }

            var oldValue = hoursDiff.TryGetProperty("oldValue", out var oldElement) && oldElement.ValueKind == JsonValueKind.Number
                ? oldElement.GetDouble()
                : 0;
            var newValue = hoursDiff.TryGetProperty("newValue", out var newElement) && newElement.ValueKind == JsonValueKind.Number
                ? newElement.GetDouble()
                : 0;

            hoursAtStartOfDay ??= oldValue;
            hoursAtEndOfDay = newValue;

            if (assignedToUniqueName is not null && string.Equals(currentAuthor, assignedToUniqueName, StringComparison.OrdinalIgnoreCase))
            {
                hoursChangedByAssignee = true;
            }
        }

        if (hoursAtStartOfDay is null || hoursAtEndOfDay is null || !hoursChangedByAssignee)
        {
            return null;
        }

        var delta = hoursAtEndOfDay.Value - hoursAtStartOfDay.Value;
        return delta > 0 ? delta : null;
    }

    public async Task<IReadOnlyDictionary<int, string>> GetWorkItemStatesAsync(IReadOnlyList<int> ids, CancellationToken cancellationToken = default)
    {
        if (ids.Count == 0)
        {
            return new Dictionary<int, string>();
        }

        using var response = await SendAsync(HttpMethod.Get,
            $"_apis/wit/workitems?ids={string.Join(',', ids)}&fields=System.Id,System.State&api-version=6.0",
            null, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return new Dictionary<int, string>();
        }

        var result = await response.Content.ReadFromJsonAsync<WorkItemBatchResult>(JsonOptions, cancellationToken);
        return result?.Value.ToDictionary(r => r.Id, r => GetString(r.Fields, "System.State") ?? "") ?? new Dictionary<int, string>();
    }

    public async Task<ConnectionTestResult> TestConnectionAsync(string baseUrl, string personalAccessToken, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            return new ConnectionTestResult(false, ConnectionTestReason.NoUrl, null);
        }

        // A standalone HttpClient, not the injected _httpClient: that one is
        // configured once from saved config and never re-touched (see
        // EnsureConfiguredAsync), but this needs to test whatever unsaved
        // values are currently typed into the Settings form.
        using var client = new HttpClient { BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/") };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes($":{personalAccessToken}")));

        try
        {
            using var response = await client.GetAsync("_apis/wit/workitemtypes?api-version=6.0", cancellationToken);
            return response.IsSuccessStatusCode
                ? new ConnectionTestResult(true, ConnectionTestReason.Success, null)
                : new ConnectionTestResult(false, ConnectionTestReason.HttpError, $"{(int)response.StatusCode} {response.ReasonPhrase}");
        }
        catch (Exception ex)
        {
            return new ConnectionTestResult(false, ConnectionTestReason.Exception, ex.Message);
        }
    }

    /// <summary>
    /// Builds and sends a request with the URL/auth read fresh from config on
    /// every call, rather than caching them on <see cref="_httpClient"/>.
    /// <see cref="_httpClient"/> lives for the whole app session (it's
    /// injected into the Scoped <c>DailyReportService</c>, but WPF
    /// BlazorWebView never creates a new DI scope per request — it's one root
    /// scope for the entire run), and HttpClient throws once BaseAddress or
    /// DefaultRequestHeaders are touched after its first request has already
    /// gone out. Attaching the base URL and auth per-request instead sidesteps
    /// that entirely, so Settings changes take effect immediately.
    /// </summary>
    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string relativeUrl, object? jsonBody, CancellationToken cancellationToken)
    {
        var config = (await _configProvider.LoadAsync(cancellationToken)).AzureDevOps;
        var baseUri = new Uri(config.BaseUrl.TrimEnd('/') + "/");

        using var request = new HttpRequestMessage(method, new Uri(baseUri, relativeUrl));
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes($":{config.PersonalAccessToken}")));
        if (jsonBody is not null)
        {
            request.Content = JsonContent.Create(jsonBody);
        }

        return await _httpClient.SendAsync(request, cancellationToken);
    }

    private async Task<List<int>> QueryChangedWorkItemIdsAsync(DateOnly date, CancellationToken cancellationToken)
    {
        // AssignedTo = @me, and ChangedDate with NO upper bound. Both
        // ChangedBy and ChangedDate are snapshots of the LATEST revision
        // only — an item touched again on a later day (even by the assignee
        // themselves, e.g. logging more hours tomorrow) has its overall
        // ChangedDate pushed forward, so a bounded "< tomorrow-of-date" upper
        // limit would make that item silently vanish from every earlier
        // day's report forever. The open lower bound alone is enough to keep
        // the candidate list from growing unbounded over time; true
        // relevance to this specific date is verified per-revision in
        // GetHoursLoggedOnDateAsync, which can see historical activity on
        // this date regardless of what happened afterward.
        var query = $"""
            SELECT [System.Id] FROM WorkItems
            WHERE [System.TeamProject] = @project
            AND [System.AssignedTo] = @me
            AND [System.ChangedDate] >= '{date:yyyy-MM-dd}'
            ORDER BY [System.ChangedDate] DESC
            """;

        using var response = await SendAsync(HttpMethod.Post, "_apis/wit/wiql?api-version=6.0", new { query }, cancellationToken);
        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<WiqlResult>(JsonOptions, cancellationToken);
        return result?.WorkItems.Select(w => w.Id).ToList() ?? [];
    }

    private async Task<List<(WorkItem Item, string? AssignedToUniqueName)>> FetchWorkItemsAsync(List<int> ids, CancellationToken cancellationToken)
    {
        var fields = string.Join(',',
            "System.Id", "System.Title", "System.AssignedTo", "System.ChangedDate", "System.Parent",
            "Microsoft.VSTS.Scheduling.RemainingWork", CompletedHoursFieldReference);

        using var response = await SendAsync(HttpMethod.Get,
            $"_apis/wit/workitems?ids={string.Join(',', ids)}&fields={fields}&api-version=6.0",
            null, cancellationToken);
        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<WorkItemBatchResult>(JsonOptions, cancellationToken);
        return result?.Value
            .Select(record => (MapToWorkItem(record), GetAssignedToUniqueName(record.Fields)))
            .ToList() ?? [];
    }

    private static WorkItem MapToWorkItem(WorkItemRecord record) => new()
    {
        Id = record.Id,
        Title = GetString(record.Fields, "System.Title") ?? "",
        AssignedTo = GetAssignedToDisplayName(record.Fields),
        ChangedDate = GetDateTimeOffset(record.Fields, "System.ChangedDate") ?? DateTimeOffset.MinValue,
        RemainingHours = GetDouble(record.Fields, "Microsoft.VSTS.Scheduling.RemainingWork"),
        CompletedHours = GetDouble(record.Fields, CompletedHoursFieldReference),
        ParentId = GetInt(record.Fields, "System.Parent"),
    };

    private static string? GetString(Dictionary<string, JsonElement> fields, string key) =>
        fields.TryGetValue(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int? GetInt(Dictionary<string, JsonElement> fields, string key) =>
        fields.TryGetValue(key, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetInt32() : null;

    private static double GetDouble(Dictionary<string, JsonElement> fields, string key) =>
        fields.TryGetValue(key, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : 0;

    private static DateTimeOffset? GetDateTimeOffset(Dictionary<string, JsonElement> fields, string key) =>
        fields.TryGetValue(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetDateTimeOffset() : null;

    private static string GetAssignedToDisplayName(Dictionary<string, JsonElement> fields)
    {
        if (!fields.TryGetValue("System.AssignedTo", out var value))
        {
            return "";
        }

        return value.ValueKind switch
        {
            JsonValueKind.Object when value.TryGetProperty("displayName", out var name) => name.GetString() ?? "",
            JsonValueKind.String => value.GetString() ?? "",
            _ => "",
        };
    }

    /// <summary>
    /// The assignee's login identity (e.g. "DOMAIN\user"), used to verify
    /// which revisions in the item's history were authored by the assignee —
    /// see <see cref="HasMeaningfulChangeAsync"/>. Since this query already
    /// filtered to AssignedTo = @me, this is simply "my own identity",
    /// obtained for free without a separate whoami lookup.
    /// </summary>
    private static string? GetAssignedToUniqueName(Dictionary<string, JsonElement> fields) =>
        fields.TryGetValue("System.AssignedTo", out var value) && value.ValueKind == JsonValueKind.Object &&
        value.TryGetProperty("uniqueName", out var uniqueName)
            ? uniqueName.GetString()
            : null;
}
