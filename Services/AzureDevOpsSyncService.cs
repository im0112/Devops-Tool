using System.IO;
using System.Text.Json;
using WorkReportTool.Domain.Abstractions;
using WorkReportTool.Domain.Entities;

namespace WorkReportTool.Services;

/// <summary>
/// The single source of ADO data every page reads from — without this,
/// Dashboard and Daily Report each independently re-fetch today's/
/// yesterday's items and the 7-day activity scan every time their component
/// re-initializes (e.g. just switching tabs), hammering the ADO server for
/// data that hasn't changed. Pages call <see cref="EnsureSyncedAsync"/> on
/// load (cheap no-op if already fresh) and read the cached properties;
/// <see cref="SyncNowAsync"/> is the explicit "Sync now" button's action.
///
/// The cache and its timestamp are persisted to disk (not just in-memory),
/// so reopening the app soon after closing it doesn't force an immediate
/// re-sync just because the process restarted — only the configured
/// interval, measured against the real last sync time, decides that.
///
/// A background timer, rescheduled to fire at the exact moment the next
/// sync is due (not a fixed poll interval), keeps the configured interval
/// enforced while the app sits idle on one page — otherwise it was only
/// ever being re-checked when a page happened to mount.
/// </summary>
public sealed class AzureDevOpsSyncService(
    DailyReportService reportService,
    IAzureDevOpsClient azureDevOpsClient,
    IAppConfigProvider configProvider)
{
    private const int RecentActivityDays = 7;
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    // Fallback retry delay if a scheduled auto-sync attempt throws (e.g. a
    // transient network error) — short enough to recover quickly without
    // spinning, used only on the error path since the normal path always
    // reschedules for the next precisely-due moment instead.
    private static readonly TimeSpan RetryDelayAfterFailure = TimeSpan.FromMinutes(1);

    private readonly SemaphoreSlim _syncLock = new(1, 1);
    private readonly string _cachePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "WorkReportTool",
        "sync-cache.json");

    private bool _loadedFromDisk;
    private Timer? _autoSyncTimer;

    // Distinct from LastSyncedAtUtc (only set on success): tracks when a sync
    // was last ATTEMPTED, success or failure, so a run of failures backs off
    // by RetryDelayAfterFailure instead of every page mount or timer tick
    // treating "never successfully synced" as "due immediately" and retrying
    // in a tight loop against a server that's still down.
    private DateTimeOffset? _lastSyncAttemptUtc;

    public DailyReportModel? TodayReport { get; private set; }
    public DailyReportModel? YesterdayReport { get; private set; }
    public IReadOnlyList<WorkItemActivity> RecentActivity { get; private set; } = [];
    public DateTimeOffset? LastSyncedAtUtc { get; private set; }

    /// <summary>
    /// Set when the most recent sync attempt threw (bad/expired PAT, no
    /// network, server unreachable, etc.) — surfaced by SyncStatusBar instead
    /// of letting the exception propagate out of EnsureSyncedAsync/SyncNowAsync.
    /// An unhandled exception there previously escaped into a page's
    /// OnInitializedAsync or a button's @onclick handler, which Blazor has no
    /// default recovery for — the renderer stops responding to further UI
    /// events entirely (every button on the app going dead), not just the one
    /// page that triggered it. Null again as soon as a sync succeeds.
    /// </summary>
    public string? LastSyncError { get; private set; }

    /// <summary>
    /// True for the duration of an actual sync (auto or manual) — pages show
    /// a loading indicator off this rather than tracking their own "is the
    /// button being clicked" flag, since an auto-sync from the background
    /// timer needs the same indicator and isn't triggered by any button.
    /// </summary>
    public bool IsSyncing { get; private set; }

    public event Action? Synced;

    /// <summary>Raised when <see cref="IsSyncing"/> flips, at both the start and end of a sync.</summary>
    public event Action? SyncStateChanged;

    /// <summary>
    /// Syncs only if there's no usable cache yet (nothing on disk from a
    /// prior run) or the configured auto-sync interval has elapsed since the
    /// real last sync. Safe to call concurrently from multiple pages mounting
    /// around the same time: the "needs a sync?" check is re-evaluated AFTER
    /// acquiring the lock (double-checked locking), so if one caller's sync
    /// already completed while another was waiting, the second sees fresh
    /// data and skips its own redundant sync instead of queuing one up.
    /// </summary>
    public async Task EnsureSyncedAsync(CancellationToken cancellationToken = default)
    {
        if (!_loadedFromDisk)
        {
            await LoadPersistedCacheAsync(cancellationToken);
            _loadedFromDisk = true;

            // A cache from a previous calendar day is stale no matter how
            // small the configured interval is — "today" now means a
            // different day than what was cached, so force a fresh sync
            // rather than letting the interval check (which only looks at
            // elapsed time) treat it as still current.
            if (LastSyncedAtUtc is { } lastSynced &&
                DateOnly.FromDateTime(lastSynced.ToLocalTime().DateTime) != DateOnly.FromDateTime(DateTime.Today))
            {
                LastSyncedAtUtc = null;
            }
        }

        if (!await NeedsSyncAsync(cancellationToken))
        {
            await ScheduleNextAutoSyncAsync(cancellationToken);
            return;
        }

        await _syncLock.WaitAsync(cancellationToken);
        try
        {
            if (!await NeedsSyncAsync(cancellationToken))
            {
                return; // another caller synced while this one waited for the lock
            }

            await RunSyncAsync(cancellationToken);
        }
        finally
        {
            _syncLock.Release();
        }

        await ScheduleNextAutoSyncAsync(cancellationToken);
    }

    /// <summary>
    /// Re-reads the configured interval and (re)arms the background timer to
    /// fire at the exact moment the next sync is due — a one-shot timer,
    /// rearmed each time it fires or whenever the schedule might have
    /// changed (after a sync, or <see cref="RescheduleAutoSyncAsync"/> when
    /// Settings saves a new interval), rather than a fixed recurring poll.
    /// That's what makes the auto-sync fire right when it's due instead of
    /// up to a minute late. No-op (timer disarmed) when set to manual-only.
    /// </summary>
    private async Task ScheduleNextAutoSyncAsync(CancellationToken cancellationToken)
    {
        var intervalMinutes = (await configProvider.LoadAsync(cancellationToken)).Sync.IntervalMinutes;
        _autoSyncTimer ??= new Timer(_ => OnAutoSyncTick(), null, Timeout.Infinite, Timeout.Infinite);

        if (intervalMinutes <= 0)
        {
            _autoSyncTimer.Change(Timeout.Infinite, Timeout.Infinite);
            return;
        }

        // The last attempt failed (bad PAT, server unreachable, etc.) without
        // ever reaching LastSyncedAtUtc — back off instead of the dueIn-below
        // calculation treating "never synced" as "due immediately", which
        // retried in a tight ~20s loop (one HttpClient timeout's worth) with
        // no gap between attempts.
        if (LastSyncError is not null)
        {
            _autoSyncTimer.Change(RetryDelayAfterFailure, Timeout.InfiniteTimeSpan);
            return;
        }

        var dueIn = LastSyncedAtUtc is { } lastSynced
            ? lastSynced.AddMinutes(intervalMinutes) - DateTimeOffset.UtcNow
            : TimeSpan.Zero;
        if (dueIn < TimeSpan.Zero)
        {
            dueIn = TimeSpan.Zero;
        }

        _autoSyncTimer.Change(dueIn, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Called when Settings saves a new sync interval, so a shortened interval takes effect immediately rather than waiting for the old schedule.</summary>
    public Task RescheduleAutoSyncAsync(CancellationToken cancellationToken = default) =>
        ScheduleNextAutoSyncAsync(cancellationToken);

    private async void OnAutoSyncTick()
    {
        try
        {
            await EnsureSyncedAsync();
        }
        catch
        {
            // EnsureSyncedAsync normally reschedules itself on every path —
            // but an exception here means it didn't reach that point, which
            // would otherwise leave the timer disarmed forever. Rearm with a
            // short fallback delay so a transient failure (e.g. a network
            // blip) still recovers on its own instead of silently stalling.
            _autoSyncTimer?.Change(RetryDelayAfterFailure, Timeout.InfiniteTimeSpan);
        }
    }

    private async Task<bool> NeedsSyncAsync(CancellationToken cancellationToken)
    {
        // A recent failed attempt (LastSyncedAtUtc never got set) shouldn't
        // mean "due immediately" to every page that mounts in the meantime —
        // back off the same as the auto-sync timer does.
        if (LastSyncError is not null && _lastSyncAttemptUtc is { } lastAttempt &&
            DateTimeOffset.UtcNow - lastAttempt < RetryDelayAfterFailure)
        {
            return false;
        }

        if (LastSyncedAtUtc is null)
        {
            return true;
        }

        var intervalMinutes = (await configProvider.LoadAsync(cancellationToken)).Sync.IntervalMinutes;
        if (intervalMinutes <= 0)
        {
            return false; // 0 = manual sync only, per the Settings "Sync frequency" control.
        }

        return DateTimeOffset.UtcNow - LastSyncedAtUtc.Value >= TimeSpan.FromMinutes(intervalMinutes);
    }

    /// <summary>Force-syncs regardless of the interval — the explicit "Sync now" button's action.</summary>
    public async Task SyncNowAsync(CancellationToken cancellationToken = default)
    {
        await _syncLock.WaitAsync(cancellationToken);
        try
        {
            await RunSyncAsync(cancellationToken);
        }
        finally
        {
            _syncLock.Release();
        }

        // A manual sync just moved LastSyncedAtUtc forward — push the next
        // auto-sync check out from this fresh timestamp instead of leaving
        // it armed for whenever the old (now stale) schedule was due.
        await ScheduleNextAutoSyncAsync(cancellationToken);
    }

    /// <summary>
    /// Toggles <see cref="IsSyncing"/> around the actual sync work (so pages
    /// can show a loading state for both auto and manual syncs alike) and
    /// raises <see cref="Synced"/> once it's done — callers must already
    /// hold <see cref="_syncLock"/>.
    /// </summary>
    private async Task RunSyncAsync(CancellationToken cancellationToken)
    {
        IsSyncing = true;
        SyncStateChanged?.Invoke();
        _lastSyncAttemptUtc = DateTimeOffset.UtcNow;
        try
        {
            await SyncCoreAsync(cancellationToken);
            LastSyncError = null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw; // app shutdown / caller-initiated cancellation, not a sync failure to report
        }
        catch (Exception ex)
        {
            LastSyncError = ex.Message;
        }
        finally
        {
            IsSyncing = false;
            SyncStateChanged?.Invoke();
        }

        Synced?.Invoke();
    }

    private async Task SyncCoreAsync(CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var yesterday = today.AddDays(-1);

        TodayReport = await reportService.BuildTodayReportAsync(today, cancellationToken);
        YesterdayReport = await reportService.BuildTodayReportAsync(yesterday, cancellationToken);
        RecentActivity = await azureDevOpsClient.GetRecentActivityAsync(RecentActivityDays, cancellationToken);
        LastSyncedAtUtc = DateTimeOffset.UtcNow;
        _loadedFromDisk = true;

        await PersistCacheAsync(cancellationToken);
    }

    /// <summary>
    /// Keeps the cached today's-report in sync with a local annotation edit
    /// (status/percent/title/check-in) made on the Daily Report page, without
    /// needing a full ADO re-fetch — those edits already hit the database
    /// directly; this just mirrors the resulting model into the cache (and
    /// persists it) so a later tab switch or app restart doesn't show stale
    /// pre-edit values.
    /// </summary>
    public async Task UpdateTodayReportAsync(DailyReportModel model, CancellationToken cancellationToken = default)
    {
        TodayReport = model;
        await PersistCacheAsync(cancellationToken);
    }

    private async Task LoadPersistedCacheAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_cachePath))
        {
            return;
        }

        try
        {
            await using var stream = File.OpenRead(_cachePath);
            var persisted = await JsonSerializer.DeserializeAsync<PersistedCache>(stream, SerializerOptions, cancellationToken);
            if (persisted is null)
            {
                return;
            }

            TodayReport = persisted.TodayReport;
            YesterdayReport = persisted.YesterdayReport;
            RecentActivity = persisted.RecentActivity;
            LastSyncedAtUtc = persisted.LastSyncedAtUtc;
        }
        catch (JsonException)
        {
            // Corrupt/outdated cache file — ignore it and fall through to a
            // fresh sync rather than failing startup over stale disk state.
        }
    }

    private async Task PersistCacheAsync(CancellationToken cancellationToken)
    {
        if (TodayReport is null || YesterdayReport is null || LastSyncedAtUtc is null)
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(_cachePath)!);
        var persisted = new PersistedCache(LastSyncedAtUtc.Value, TodayReport, YesterdayReport, RecentActivity.ToList());
        await using var stream = File.Create(_cachePath);
        await JsonSerializer.SerializeAsync(stream, persisted, SerializerOptions, cancellationToken);
    }

    private sealed record PersistedCache(
        DateTimeOffset LastSyncedAtUtc,
        DailyReportModel TodayReport,
        DailyReportModel YesterdayReport,
        List<WorkItemActivity> RecentActivity);
}
