<#
.SYNOPSIS
    Publishes a self-contained Release build, zips it as WorkReportTool.zip,
    and creates a matching GitHub Release (tagged vX.Y.Z) with that zip
    uploaded as the release asset.

.DESCRIPTION
    Reads <Version> from WorkReportTool.csproj as the single source of truth
    for the version being released — bump it there before running this.
    AppUpdateService (in the app) expects exactly this convention: a tag
    named "v<Version>" and exactly one asset named "WorkReportTool.zip"
    containing the publish output at the zip's root (not the repo source).

    The release body becomes this version's "What's new" text in the app
    (AppUpdateService aggregates every skipped version's body together) —
    pass -Notes (or -NotesFile) with an actual changelog instead of leaving
    it generic.

    Prefer -NotesFile for any notes containing a literal `"` or multiple
    lines/bullets: passing such a string via -Notes on the command line
    means PowerShell has to re-quote it to hand off to this script's own
    process, and an embedded `"` can break that quoting and silently
    truncate everything after it (hit this for real once — the notes got
    cut off mid-sentence right before a quoted phrase, with no error).
    -NotesFile reads the text directly off disk instead, sidestepping
    command-line quoting entirely.

    Requires: the `dotnet` SDK, and a GitHub credential already available to
    `git credential fill` for github.com (the same one `git push` already
    uses) — no token needs to be passed in by hand.

.EXAMPLE
    .\scripts\release.ps1 -NotesFile ".\release-notes.txt"

.EXAMPLE
    .\scripts\release.ps1 -Notes "Fixed the update-crash bug, added a download progress bar"
    # Fine for a single short line with no embedded quotes. Use -NotesFile
    # for anything longer or with quoted phrases.

.EXAMPLE
    .\scripts\release.ps1
    # Falls back to generic "Release vX.Y.Z" text if neither is given.
#>

param(
    [string]$Notes,
    [string]$NotesFile
)

$ErrorActionPreference = 'Stop'

if ($NotesFile) {
    $Notes = [System.IO.File]::ReadAllText((Resolve-Path $NotesFile))
}

$RepoOwner = 'im0112'
$RepoName = 'Devops-Tool'
$AssetName = 'WorkReportTool.zip'

$RepoRoot = Resolve-Path (Join-Path $PSScriptRoot '..')
$CsprojPath = Join-Path $RepoRoot 'WorkReportTool.csproj'
$PublishDir = Join-Path $RepoRoot 'publish-output'
$ZipPath = Join-Path $RepoRoot $AssetName

# --- 1. Read the version to release from the csproj ---
$csprojContent = Get-Content $CsprojPath -Raw
if ($csprojContent -notmatch '<Version>([\d\.]+)</Version>') {
    throw "Couldn't find <Version>...</Version> in $CsprojPath"
}
$version = $Matches[1]
$tag = "v$version"
Write-Host "Releasing $tag ..." -ForegroundColor Cyan

# --- 2. Refuse to re-release a tag that already exists on GitHub ---
try {
    Invoke-RestMethod -Uri "https://api.github.com/repos/$RepoOwner/$RepoName/releases/tags/$tag" -Method Get | Out-Null
    throw "Release $tag already exists on GitHub. Bump <Version> in WorkReportTool.csproj first."
} catch {
    if ($_.Exception.Response -and $_.Exception.Response.StatusCode.value__ -eq 404) {
        Write-Host "$tag not yet released — proceeding." -ForegroundColor Cyan
    } else {
        throw
    }
}

# --- 3. Publish a self-contained Release build ---
if (Test-Path $PublishDir) {
    Remove-Item $PublishDir -Recurse -Force
}
Write-Host "Publishing (self-contained single-file, win-x64, Release)..." -ForegroundColor Cyan
dotnet publish $CsprojPath -c Release -r win-x64 --self-contained true -o $PublishDir
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

# --- 3b. Strip files not needed at runtime (verified the app still runs
# correctly without them — just doc comments / debug symbols / a manifest
# that BlazorWebView's own asset serving doesn't use, and the WinForms
# flavor of WebView2's control, bundled alongside the WPF one we actually
# use but never referenced by any of our own code) ---
Get-ChildItem -Path $PublishDir -Filter '*.xml' | Remove-Item -Force
Remove-Item (Join-Path $PublishDir 'WorkReportTool.pdb') -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $PublishDir 'WorkReportTool.staticwebassets.endpoints.json') -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $PublishDir 'Microsoft.Web.WebView2.WinForms.dll') -Force -ErrorAction SilentlyContinue

# --- 3c. Nest the exe/DLLs/wwwroot under Binaries\ so the install root
# stays clean (just Binaries\ + a shortcut), like a typical game install —
# the app itself (InstallShortcutHelper) creates/repairs a WorkReportTool.lnk
# at the install root pointing into here on every startup, so there's
# nothing else to wire up here at package time. ---
$BinariesDir = Join-Path $PublishDir 'Binaries'
New-Item -ItemType Directory -Path $BinariesDir -Force | Out-Null
Get-ChildItem -Path $PublishDir -Force | Where-Object { $_.Name -ne 'Binaries' } | ForEach-Object {
    Move-Item -Path $_.FullName -Destination $BinariesDir -Force
}

# --- 4. Zip the publish output (contents at the zip root) ---
if (Test-Path $ZipPath) {
    Remove-Item $ZipPath -Force
}
Write-Host "Zipping to $AssetName ..." -ForegroundColor Cyan
Compress-Archive -Path (Join-Path $PublishDir '*') -DestinationPath $ZipPath -CompressionLevel Optimal

# --- 5. Get a GitHub token the same way `git push` already does ---
# Piping a multi-line string straight to a native command (`$x | git ...`)
# is unreliable in Windows PowerShell 5.1 — it can mangle the line endings
# git-credential expects. Routing through a temp file + `cmd /c <` instead
# avoids that entirely.
Push-Location $RepoRoot
try {
    $credInputPath = [System.IO.Path]::GetTempFileName()
    "protocol=https`nhost=github.com`n`n" | Out-File -FilePath $credInputPath -Encoding ascii -NoNewline
    $credOutput = cmd /c "git credential fill < `"$credInputPath`""
    Remove-Item $credInputPath -Force

    $tokenLine = $credOutput | Where-Object { $_ -match '^password=(.*)$' }
    if (-not $tokenLine) {
        throw "Couldn't get a GitHub credential from 'git credential fill' — make sure 'git push' already works in this repo."
    }
    $token = $Matches[1]
} finally {
    Pop-Location
}

$headers = @{
    Authorization = "token $token"
    Accept        = 'application/vnd.github+json'
}

# --- 6. Create the release ---
Write-Host "Creating GitHub release $tag ..." -ForegroundColor Cyan
$releaseNotes = if ([string]::IsNullOrWhiteSpace($Notes)) { "Release $tag" } else { $Notes }
$releaseBody = @{
    tag_name   = $tag
    name       = $tag
    body       = $releaseNotes
    draft      = $false
    prerelease = $false
} | ConvertTo-Json

# Windows PowerShell 5.1's Invoke-RestMethod encodes a plain string -Body
# using the system's default (non-Unicode) codepage unless told otherwise,
# which silently mangles any non-ASCII text (e.g. Chinese) into "?????" on
# the wire — hit this for real once, a published release's notes came out
# garbled even though the notes file itself was correct UTF-8. Converting
# to raw UTF-8 bytes ourselves sidesteps that codepage guessing entirely.
$releaseBodyBytes = [System.Text.Encoding]::UTF8.GetBytes($releaseBody)
$release = Invoke-RestMethod -Uri "https://api.github.com/repos/$RepoOwner/$RepoName/releases" `
    -Method Post -Headers $headers -Body $releaseBodyBytes -ContentType 'application/json; charset=utf-8'

# --- 7. Upload the zip as the release's one asset ---
Write-Host "Uploading $AssetName ($([math]::Round((Get-Item $ZipPath).Length / 1MB, 1)) MB)..." -ForegroundColor Cyan
$uploadHeaders = @{
    Authorization = "token $token"
    'Content-Type' = 'application/zip'
}
$uploadUrl = "https://uploads.github.com/repos/$RepoOwner/$RepoName/releases/$($release.id)/assets?name=$AssetName"
$asset = Invoke-RestMethod -Uri $uploadUrl -Method Post -Headers $uploadHeaders -InFile $ZipPath

$token = $null

# --- 8. Keep a local copy of the zip in scripts/, clean up everything else ---
$ZipBackupPath = Join-Path $PSScriptRoot $AssetName
Copy-Item $ZipPath -Destination $ZipBackupPath -Force
Remove-Item $PublishDir -Recurse -Force
Remove-Item $ZipPath -Force

Write-Host "Done: $($asset.browser_download_url)" -ForegroundColor Green
Write-Host "Local copy saved to: $ZipBackupPath" -ForegroundColor Green
