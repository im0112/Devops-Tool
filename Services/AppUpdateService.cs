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

    public async Task<AppUpdateInfo?> CheckForUpdateAsync(CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest");
        // GitHub's API rejects requests with no User-Agent header.
        request.Headers.UserAgent.ParseAdd("WorkReportTool-UpdateCheck");

        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            // Covers both "no releases published yet" (404) and transient
            // API failures — either way, there's nothing to offer right now.
            return null;
        }

        var release = await response.Content.ReadFromJsonAsync<GitHubRelease>(cancellationToken: cancellationToken);
        if (release?.TagName is null)
        {
            return null;
        }

        var latestVersionText = release.TagName.TrimStart('v', 'V');
        if (!Version.TryParse(latestVersionText, out var latestVersion) ||
            !Version.TryParse(CurrentVersion, out var currentVersion) ||
            latestVersion <= currentVersion)
        {
            return null;
        }

        var asset = release.Assets?.FirstOrDefault(a => a.Name == ReleaseAssetName);
        if (asset is null)
        {
            return null;
        }

        return new AppUpdateInfo(latestVersionText, asset.BrowserDownloadUrl, release.HtmlUrl ?? "",
            string.IsNullOrWhiteSpace(release.Body) ? "No release notes provided." : release.Body);
    }

    /// <summary>
    /// Downloads the update, hands off to a helper script to apply it once
    /// this process exits, then shuts the app down. Does not return under
    /// normal operation — the app closes itself as the last step.
    /// </summary>
    public async Task DownloadAndApplyUpdateAsync(AppUpdateInfo info, CancellationToken cancellationToken = default)
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "WorkReportTool-Update-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        var zipPath = Path.Combine(tempRoot, "update.zip");
        var extractPath = Path.Combine(tempRoot, "extracted");

        await using (var sourceStream = await httpClient.GetStreamAsync(info.DownloadUrl, cancellationToken))
        await using (var fileStream = File.Create(zipPath))
        {
            await sourceStream.CopyToAsync(fileStream, cancellationToken);
        }

        ZipFile.ExtractToDirectory(zipPath, extractPath);

        var installDir = AppContext.BaseDirectory.TrimEnd('\\', '/');
        var exePath = Process.GetCurrentProcess().MainModule!.FileName!;
        var currentPid = Environment.ProcessId;
        var scriptPath = Path.Combine(tempRoot, "apply-update.ps1");

        // Waits for this process to exit (file locks on the running exe/dll
        // prevent overwriting them beforehand), copies the extracted build
        // over the install folder, relaunches, then cleans up after itself.
        var script = $$"""
            $ErrorActionPreference = 'SilentlyContinue'
            while (Get-Process -Id {{currentPid}} -ErrorAction SilentlyContinue) {
                Start-Sleep -Milliseconds 300
            }
            Start-Sleep -Milliseconds 500
            Copy-Item -Path '{{extractPath}}\*' -Destination '{{installDir}}' -Recurse -Force
            Start-Process -FilePath '{{exePath}}'
            Remove-Item -Path '{{tempRoot}}' -Recurse -Force -ErrorAction SilentlyContinue
            """;
        await File.WriteAllTextAsync(scriptPath, script, cancellationToken);

        Process.Start(new ProcessStartInfo("powershell.exe",
            $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"")
        {
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            // Explicit, rather than inheriting this process's own working
            // directory — CreateProcess can fail with a cryptic
            // "Unknown error (0xfffffffe)" if that inherited directory
            // happens to not exist/be accessible. tempRoot is guaranteed to
            // exist since it was just created above.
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
