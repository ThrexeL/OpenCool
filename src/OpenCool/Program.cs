using System.Windows.Forms;

namespace OpenCool;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Contains("--uninstall", StringComparer.OrdinalIgnoreCase))
        {
            Uninstaller.Cleanup(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar),
                delayFolderDeletion: true);
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayAppContext());
    }
}
