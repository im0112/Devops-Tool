using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using System.Windows;

namespace WorkReportTool.Services;

public sealed record AppUpdateInfo(string Version, string DownloadUrl, string ReleaseNotesUrl, string ReleaseNotes);

/// <summary>
/// Checks GitHub Releases for a newer build and can self-update: download
/// the release's zip asset, then hand off to a short PowerShell script that
/// waits for this process to exit, overwrites the install folder, and
/// relaunches — a running .NET app can't overwrite its own loaded files, so
/// the actual file replacement has to happen from a separate process.
///
/// Expects the published release to have exactly one asset named
/// <see cref="ReleaseAssetName"/>, containing the `dotnet publish` output
/// (the exe + its dependencies) zipped at the root — not the repo source.
/// </summary>
public sealed class AppUpdateService(HttpClient httpClient)
{
    private const string RepoOwner = "im0112";
    private const string RepoName = "Devops-Tool";
    private const string ReleaseAssetName = "WorkReportTool.zip";

    public string CurrentVersion { get; } =
        System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";

    /// <summary>
    /// Looks at every release newer than the running version (not just the
    /// latest) so someone who skipped several releases sees what changed in
    /// all of them combined, e.g. running 1.0.0 with 1.0.8 out sees 1.0.1
    /// through 1.0.8's notes, newest first — not just 1.0.8's. The download
    /// itself is still only ever the single latest release's zip, since each
    /// one is a full build, not an incremental patch.
    /// </summary>
    public async Task<AppUpdateInfo?> CheckForUpdateAsync(CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases");
        // GitHub's API rejects requests with no User-Agent header.
        request.Headers.UserAgent.ParseAdd("WorkReportTool-UpdateCheck");

        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            // Covers both "no releases published yet" (404) and transient
            // API failures — either way, there's nothing to offer right now.
            return null;
        }

        var releases = await response.Content.ReadFromJsonAsync<List<GitHubRelease>>(cancellationToken: cancellationToken);
        if (releases is null || !Version.TryParse(CurrentVersion, out var currentVersion))
        {
            return null;
        }

        var newerReleases = releases
            .Select(r => (Release: r, ParsedVersion: ParseTagVersion(r.TagName)))
            .Where(r => r.ParsedVersion is not null && r.ParsedVersion > currentVersion)
            .OrderByDescending(r => r.ParsedVersion)
            .ToList();

        if (newerReleases.Count == 0)
        {
            return null;
        }

        var latest = newerReleases[0].Release;
        var asset = latest.Assets?.FirstOrDefault(a => a.Name == ReleaseAssetName);
        if (asset is null)
        {
            return null;
        }

        var combinedNotes = string.Join("\n\n", newerReleases.Select(r =>
            $"{r.Release.TagName}\n{(string.IsNullOrWhiteSpace(r.Release.Body) ? "No release notes provided." : r.Release.Body)}"));

        return new AppUpdateInfo(latest.TagName!.TrimStart('v', 'V'), asset.BrowserDownloadUrl, latest.HtmlUrl ?? "", combinedNotes);
    }

    private static Version? ParseTagVersion(string? tagName) =>
        tagName is not null && Version.TryParse(tagName.TrimStart('v', 'V'), out var v) ? v : null;

    /// <summary>
    /// Downloads the update, hands off to a helper script to apply it once
    /// this process exits, then shuts the app down. Does not return under
    /// normal operation — the app closes itself as the last step.
    /// </summary>
    /// <param name="progress">Reports download progress as a 0-100 percentage, based on the response's Content-Length.</param>
    public async Task DownloadAndApplyUpdateAsync(AppUpdateInfo info, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "WorkReportTool-Update-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        var zipPath = Path.Combine(tempRoot, "update.zip");
        var extractPath = Path.Combine(tempRoot, "extracted");

        using (var response = await httpClient.GetAsync(info.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
        {
            response.EnsureSuccessStatusCode();
            var totalBytes = response.Content.Headers.ContentLength;

            await using var sourceStream = await response.Content.ReadAsStreamAsync(cancellationToken);
            await using var fileStream = File.Create(zipPath);

            var buffer = new byte[81920];
            long totalRead = 0;
            int bytesRead;
            while ((bytesRead = await sourceStream.ReadAsync(buffer, cancellationToken)) > 0)
            {
                await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
                totalRead += bytesRead;
                if (totalBytes is > 0)
                {
                    progress?.Report(totalRead * 100.0 / totalBytes.Value);
                }
            }
        }

        ZipFile.ExtractToDirectory(zipPath, extractPath);

        var currentBaseDir = AppContext.BaseDirectory.TrimEnd('\\', '/');
        // release.ps1 nests the exe/DLLs under Binaries\ (see
        // InstallShortcutHelper) — every release's zip has Binaries\ as its
        // one top-level entry, so mirroring the whole extracted zip onto
        // whatever's ONE LEVEL ABOVE Binaries\ keeps working whether this
        // is a routine update (already running from .../Binaries) or the
        // one-time migration off an older, flat-layout install (running
        // directly from the install root, no Binaries\ yet).
        var installRoot = Path.GetFileName(currentBaseDir).Equals("Binaries", StringComparison.OrdinalIgnoreCase)
            ? Path.GetDirectoryName(currentBaseDir)!
            : currentBaseDir;
        var newExePath = Path.Combine(installRoot, "Binaries", "WorkReportTool.exe");
        var currentExePath = Process.GetCurrentProcess().MainModule!.FileName!;
        var currentPid = Environment.ProcessId;
        var scriptPath = Path.Combine(tempRoot, "apply-update.ps1");

        // Waits for this process to exit (file locks on the running exe/dll
        // prevent overwriting them beforehand), mirrors the extracted build
        // over the install folder, relaunches, then cleans up after itself.
        // robocopy /MIR (not Copy-Item) so a file removed or renamed in the
        // new version (e.g. a wwwroot asset) actually disappears from the
        // install folder instead of lingering as an orphan forever.
        //
        // Hit this for real once: Get-Process reporting the old PID gone
        // doesn't guarantee its exe file's handle is actually released yet
        // (AV scanning, slow OS cleanup) — robocopy silently skipped
        // deleting a stale old-layout exe because of this, then relaunched
        // that same stale version since it was still sitting there. Poll
        // until the file can actually be opened for write (or give up and
        // proceed anyway) before mirroring, retry the mirror itself a few
        // times via /R /W, and fall back to relaunching the old exe (rather
        // than leaving the user with nothing open) if the new one somehow
        // still isn't there afterward.
        var script = $$"""
            $ErrorActionPreference = 'SilentlyContinue'
            while (Get-Process -Id {{currentPid}} -ErrorAction SilentlyContinue) {
                Start-Sleep -Milliseconds 300
            }

            $oldExePath = '{{currentExePath}}'
            for ($i = 0; $i -lt 15; $i++) {
                if (-not (Test-Path $oldExePath)) { break }
                try {
                    $stream = [System.IO.File]::Open($oldExePath, 'Open', 'ReadWrite', 'None')
                    $stream.Close()
                    break
                } catch {
                    Start-Sleep -Milliseconds 300
                }
            }

            robocopy '{{extractPath}}' '{{installRoot}}' /MIR /R:5 /W:1 /NFL /NDL /NJH /NJS /NC /NS /NP | Out-Null

            if (Test-Path '{{newExePath}}') {
                Start-Process -FilePath '{{newExePath}}'
            } elseif (Test-Path $oldExePath) {
                Start-Process -FilePath $oldExePath
            }
            Remove-Item -Path '{{tempRoot}}' -Recurse -Force -ErrorAction SilentlyContinue
            """;
        await File.WriteAllTextAsync(scriptPath, script, cancellationToken);

        // UseShellExecute=true (ShellExecuteEx) kept failing here with a
        // cryptic "Unknown error (0xfffffffe)" even with a guaranteed-valid
        // WorkingDirectory — that error text is just .NET's generic Win32
        // exception template (it always names the working directory,
        // whether or not that's the actual cause). ShellExecuteEx has known
        // reliability issues launching child processes from self-contained
        // single-file apps; going through CreateProcess directly instead
        // (UseShellExecute=false) with an absolute exe path sidesteps both
        // that and any PATH-resolution ambiguity around "powershell.exe".
        var powershellPath = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        Process.Start(new ProcessStartInfo(powershellPath,
            $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = tempRoot,
        });

        Application.Current.Dispatcher.Invoke(() => Application.Current.Shutdown());
    }

    private sealed record GitHubRelease(
        [property: JsonPropertyName("tag_name")] string? TagName,
        [property: JsonPropertyName("html_url")] string? HtmlUrl,
        [property: JsonPropertyName("body")] string? Body,
        [property: JsonPropertyName("assets")] List<GitHubReleaseAsset>? Assets);

    private sealed record GitHubReleaseAsset(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("browser_download_url")] string BrowserDownloadUrl);
}
