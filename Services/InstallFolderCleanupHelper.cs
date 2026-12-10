using System.Diagnostics;
using System.IO;

namespace WorkReportTool.Services;

/// <summary>
/// Marks every file/folder next to the exe (DLLs, wwwroot, runtimes\, the
/// json config files) as Hidden, except the exe itself — purely cosmetic,
/// so the install folder shows just one icon in Explorer's default view
/// instead of ~70 loose dependency DLLs, without actually moving anything
/// (moving them breaks .NET's dependency resolution — confirmed by testing;
/// see the AppUpdateService history). Runs on every startup rather than
/// once, so it self-heals after a fresh install or a self-update where the
/// newly-extracted files start out unhidden again.
///
/// Deliberately NOT done at release-package time: PowerShell's
/// Compress-Archive silently DROPS hidden files when zipping with a
/// wildcard path — confirmed by testing a hide-then-zip-then-extract
/// round-trip, which came back missing the hidden file entirely. Hiding
/// has to happen after extraction, on the user's own machine, not before.
/// </summary>
public static class InstallFolderCleanupHelper
{
    public static void HideSupportFiles()
    {
        try
        {
            var exePath = Process.GetCurrentProcess().MainModule!.FileName!;
            var installDir = Path.GetDirectoryName(exePath);
            if (installDir is null)
            {
                return;
            }

            var exeFileName = Path.GetFileName(exePath);

            foreach (var entry in Directory.EnumerateFileSystemEntries(installDir))
            {
                if (Path.GetFileName(entry).Equals(exeFileName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var attributes = File.GetAttributes(entry);
                if (!attributes.HasFlag(FileAttributes.Hidden))
                {
                    File.SetAttributes(entry, attributes | FileAttributes.Hidden);
                }
            }
        }
        catch
        {
            // Purely cosmetic — never worth blocking or crashing startup
            // over a locked-down permission or similar failure here.
        }
    }
}
