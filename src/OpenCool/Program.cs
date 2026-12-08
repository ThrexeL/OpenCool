using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Forms;

namespace OpenCool;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // Uninstall must never need administrator rights: the manifest is
        // asInvoker, so this path runs unelevated.
        if (args.Contains("--uninstall", StringComparer.OrdinalIgnoreCase))
        {
            Uninstaller.Cleanup(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar),
                delayFolderDeletion: true);
            return;
        }

        // Hardware sensors and power plans need administrator rights. Elevate
        // once at startup; a scheduled task at logon starts us already elevated
        // so no prompt appears there.
        if (!PowerScheme.IsElevated && !args.Contains("--elevated", StringComparer.OrdinalIgnoreCase))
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
            return;
        }

        ApplicationConfiguration.Initialize();

        // One tray instance per session. The elevated relaunch above does not
        // hold this mutex, so it cannot race the elevated child.
        using var mutex = new Mutex(true, @"Local\OpenCool.SingleInstance", out bool createdNew);
        if (!createdNew)
            return;

        Application.Run(new TrayAppContext());
    }
}
