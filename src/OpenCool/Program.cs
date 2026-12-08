using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Forms;

namespace OpenCool;

internal static class Program
{
    private const string InstanceMutexName = @"Local\OpenCool.SingleInstance";

    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Contains("--uninstall", StringComparer.OrdinalIgnoreCase))
        {
            Uninstall();
            return;
        }

        bool requestedElevated = args.Contains("--elevated", StringComparer.OrdinalIgnoreCase);
        if (!PowerScheme.IsElevated && !requestedElevated)
        {
            // Already running? Exit without prompting for UAC again.
            if (Mutex.TryOpenExisting(InstanceMutexName, out Mutex? running))
            {
                running.Dispose();
                return;
            }
            RelaunchElevated();
            return;
        }

        ApplicationConfiguration.Initialize();

        // One tray instance per session. The unelevated launcher above does
        // not hold this mutex, so it cannot race the elevated child.
        using var mutex = new Mutex(true, InstanceMutexName, out bool createdNew);
        if (!createdNew)
            return;

        Application.Run(new TrayAppContext());
    }

    private static void RelaunchElevated()
    {
        try
        {
            Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--elevated")
            {
                UseShellExecute = true,
                Verb = "runas",
            });
        }
        catch (Win32Exception)
        {
            MessageBox.Show(
                "OpenCool needs administrator permission to read hardware sensors and change power plans.",
                "OpenCool", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static void Uninstall()
    {
        // Uninstall itself needs no admin rights, but a running elevated tray
        // app can only be stopped from an elevated process.
        if (!PowerScheme.IsElevated && AnotherInstanceRunning())
        {
            try
            {
                Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--uninstall")
                {
                    UseShellExecute = true,
                    Verb = "runas",
                });
                return;
            }
            catch (Win32Exception) { /* declined: fall back to best effort */ }
        }

        bool removed = Uninstaller.Cleanup(
            AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar),
            delayFolderDeletion: true);
        if (!removed)
            MessageBox.Show(
                "Some OpenCool files could not be removed. Close OpenCool and run the uninstaller again.",
                "OpenCool", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private static bool AnotherInstanceRunning()
    {
        int self = Environment.ProcessId;
        foreach (Process process in Process.GetProcessesByName("OpenCool"))
        {
            using (process)
            {
                if (process.Id != self)
                    return true;
            }
        }
        return false;
    }
}
