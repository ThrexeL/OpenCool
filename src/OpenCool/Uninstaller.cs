using System.Diagnostics;
using Microsoft.Win32;

namespace OpenCool;

/// <summary>
/// Removes OpenCool shortcuts, the uninstall registry entry and the install
/// folder. Shared by the app (--uninstall) and the setup executable (linked
/// source), so both always clean up the same things.
/// </summary>
internal static class Uninstaller
{
    internal const string UninstallKey =
        @"Software\Microsoft\Windows\CurrentVersion\Uninstall\OpenCool";

    /// <summary>
    /// Cleans up an installation. <paramref name="delayFolderDeletion"/> must be
    /// true when the folder contains the running executable: a detached shell
    /// then removes it after this process exits.
    /// </summary>
    public static void Cleanup(string directory, bool delayFolderDeletion)
    {
        DeleteShortcuts();

        try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); }
        catch { /* best effort */ }

        if (!Directory.Exists(directory))
            return;

        if (delayFolderDeletion)
        {
            var start = new ProcessStartInfo("cmd.exe",
                $"/c timeout /t 2 /nobreak >nul & rmdir /s /q \"{directory}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            try { Process.Start(start); }
            catch { /* the folder stays; the app is already unusable-free to reinstall */ }
            return;
        }

        try { Directory.Delete(directory, true); }
        catch { /* locked files are left behind; the registry entry is gone */ }
    }

    private static void DeleteShortcuts()
    {
        Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
            "Programs", "OpenCool.lnk"));
        Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            "OpenCool.lnk"));
    }

    private static void Delete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch { /* best effort */ }
    }
}
