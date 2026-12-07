using System.Diagnostics;
using System.Text.Json;
using Microsoft.Win32;

namespace OpenCool;

/// <summary>
/// Removes OpenCool shortcuts, startup entry, uninstall registry entry, user
/// settings and the install folder. Shared by the app (--uninstall) and the
/// setup executable (linked source), so both always clean up the same things.
/// </summary>
internal static class Uninstaller
{
    internal const string UninstallKey =
        @"Software\Microsoft\Windows\CurrentVersion\Uninstall\OpenCool";

    private static string SettingsDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenCool");

    /// <summary>
    /// Cleans up an installation. <paramref name="delayFolderDeletion"/> must be
    /// true when the folder contains the running executable: a detached shell
    /// then removes it after this process exits.
    /// Returns false when files could not be removed.
    /// </summary>
    public static bool Cleanup(string directory, bool delayFolderDeletion)
    {
        directory = Path.GetFullPath(directory);

        RestorePowerPlan();
        DeleteShortcuts();
        DisableStartup();
        try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); }
        catch { /* best effort */ }
        DeleteSettings();

        if (!Directory.Exists(directory))
            return true;
        if (!IsSafeToDelete(directory))
            return false;

        if (delayFolderDeletion)
        {
            // ping is used as the delay: `timeout` fails when its input is
            // redirected, which would start rmdir while the exe is still exiting.
            var start = new ProcessStartInfo("cmd.exe",
                $"/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"{directory}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            try
            {
                Process.Start(start);
                return true;
            }
            catch
            {
                return false;
            }
        }

        try
        {
            Directory.Delete(directory, true);
        }
        catch
        {
            // Locked files are left behind; the caller reports the failure.
        }
        return !Directory.Exists(directory);
    }

    /// <summary>Never delete a drive root or an unrelated folder.</summary>
    private static bool IsSafeToDelete(string directory)
    {
        string trimmed = directory.TrimEnd(Path.DirectorySeparatorChar);
        string? root = Path.GetPathRoot(directory)?.TrimEnd(Path.DirectorySeparatorChar);
        if (string.IsNullOrEmpty(root) || string.Equals(trimmed, root, StringComparison.OrdinalIgnoreCase))
            return false;
        return File.Exists(Path.Combine(directory, "OpenCool.exe")) ||
               string.Equals(Path.GetFileName(trimmed), "OpenCool", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Puts the user's original power plan back and removes the cooling plan,
    /// so uninstalling never leaves the machine capped at 99%.
    /// </summary>
    private static void RestorePowerPlan()
    {
        try
        {
            string settingsFile = Path.Combine(SettingsDirectory, "settings.json");
            if (!File.Exists(settingsFile))
                return;
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(settingsFile));
            string? original = Read(document.RootElement, "OriginalSchemeGuid");
            string? cooling = Read(document.RootElement, "CustomSchemeGuid");
            if (Guid.TryParse(original, out _))
                RunPowercfg($"/setactive {original}");
            if (Guid.TryParse(cooling, out _))
                RunPowercfg($"/delete {cooling}");
        }
        catch { /* best effort */ }
    }

    private static string? Read(JsonElement element, string property) =>
        element.TryGetProperty(property, out JsonElement value) ? value.GetString() : null;

    private static void RunPowercfg(string arguments)
    {
        try
        {
            using Process? process = Process.Start(new ProcessStartInfo("powercfg.exe", arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });
            process?.WaitForExit(10000);
        }
        catch { /* best effort */ }
    }

    private static void DisableStartup()
    {
        try { StartupHelper.Set(false); }
        catch { /* no startup entry or no access */ }
    }

    private static void DeleteSettings()
    {
        try
        {
            if (Directory.Exists(SettingsDirectory))
                Directory.Delete(SettingsDirectory, true);
        }
        catch { /* best effort */ }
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
