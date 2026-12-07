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
        Application.Run(new TrayAppContext());
    }
}
