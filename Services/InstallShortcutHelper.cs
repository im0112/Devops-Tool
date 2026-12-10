using System.Diagnostics;
using System.IO;

namespace WorkReportTool.Services;

/// <summary>
/// Keeps a "WorkReportTool.lnk" shortcut sitting one level above the
/// Binaries/ folder, so the install root looks like a typical game
/// install (small Binaries/ folder tucked away, one shortcut to launch) —
/// release.ps1 packages the exe/DLLs into Binaries/ specifically to enable
/// this. Runs best-effort on every startup rather than once, so a shortcut
/// that's missing, stale (pointing at a since-moved exe), or never existed
/// (first run after a self-update that introduced this layout) always
/// self-heals without needing its own migration step.
/// </summary>
public static class InstallShortcutHelper
{
    public static void EnsureRootShortcut()
    {
        try
        {
            var exePath = Process.GetCurrentProcess().MainModule!.FileName!;
            var binariesDir = Path.GetDirectoryName(exePath);
            if (binariesDir is null || !Path.GetFileName(binariesDir).Equals("Binaries", StringComparison.OrdinalIgnoreCase))
            {
                // Dev/debug run (bin\Debug\...) or an old flat install that
                // hasn't picked up the Binaries\ layout yet — nothing to do.
                return;
            }

            var installRoot = Path.GetDirectoryName(binariesDir);
            if (installRoot is null)
            {
                return;
            }

            var shortcutPath = Path.Combine(installRoot, "WorkReportTool.lnk");

            // Late-bound COM (no extra package needed) — the standard
            // zero-dependency way to create a .lnk from .NET.
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null)
            {
                return;
            }

            dynamic shell = Activator.CreateInstance(shellType)!;
            try
            {
                dynamic shortcut = shell.CreateShortcut(shortcutPath);
                shortcut.TargetPath = exePath;
                shortcut.WorkingDirectory = binariesDir;
                shortcut.IconLocation = exePath;
                shortcut.Save();
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);
            }
        }
        catch
        {
            // Pure convenience — the app itself is already reachable by
            // running Binaries\WorkReportTool.exe directly, so never let a
            // shortcut-creation failure (locked-down permissions, no WSH,
            // whatever) block or crash startup over this.
        }
    }
}
