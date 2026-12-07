using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

namespace OpenCoolInstaller;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (args.Any(a => string.Equals(a, "--install", StringComparison.OrdinalIgnoreCase)))
        {
            Installer.Install(Installer.DefaultDirectory, true);
            return;
        }
        if (args.Any(a => string.Equals(a, "--uninstall", StringComparison.OrdinalIgnoreCase)))
        {
            Installer.Uninstall();
            MessageBox.Show("OpenCool has been uninstalled.", "OpenCool Setup",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        Application.Run(new SetupForm());
    }
}

internal static class Installer
{
    public static string DefaultDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Programs", "OpenCool");

    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\OpenCool";

    public static void Install(string directory, bool desktopShortcut)
    {
        Directory.CreateDirectory(directory);
        string target = Path.Combine(directory, "OpenCool.exe");
        using (Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("OpenCool.exe"))
        {
            if (stream is null)
                throw new InvalidOperationException("Embedded application was not found.");
            using FileStream file = File.Create(target);
            stream.CopyTo(file);
        }

        string ryzenDir = Path.Combine(directory, "RyzenAdj");
        Directory.CreateDirectory(ryzenDir);
        foreach (string name in new[]
                 { "ryzenadj.exe", "libryzenadj.dll", "inpoutx64.dll", "WinRing0x64.dll", "WinRing0x64.sys" })
            ExtractResource(name, Path.Combine(ryzenDir, name));
        ExtractResource("RyzenAdj-LGPL-3.0.txt", Path.Combine(directory, "RyzenAdj-LGPL-3.0.txt"));
        ExtractResource("LibreHardwareMonitor-MPL-2.0.txt", Path.Combine(directory, "LibreHardwareMonitor-MPL-2.0.txt"));

        string startMenu = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
            "Programs", "OpenCool.lnk");
        CreateShortcut(startMenu, target, directory);
        if (desktopShortcut)
        {
            string desktop = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "OpenCool.lnk");
            CreateShortcut(desktop, target, directory);
        }

        using RegistryKey key = Registry.CurrentUser.CreateSubKey(UninstallKey);
        key.SetValue("DisplayName", "OpenCool");
        key.SetValue("DisplayVersion", "0.9.2");
        key.SetValue("Publisher", "OpenCool contributors");
        key.SetValue("InstallLocation", directory);
        key.SetValue("UninstallString", $"\"{Application.ExecutablePath}\" --uninstall");
        key.SetValue("NoModify", 1);
        key.SetValue("NoRepair", 1);
    }

    private static void ExtractResource(string name, string path)
    {
        using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (stream is null)
            return;
        using FileStream file = File.Create(path);
        stream.CopyTo(file);
    }

    public static void Uninstall()
    {
        using (RegistryKey? key = Registry.CurrentUser.OpenSubKey(UninstallKey))
        {
            if (key?.GetValue("InstallLocation") is string directory && Directory.Exists(directory))
            {
                try { Directory.Delete(directory, true); }
                catch { /* best effort */ }
            }
        }
        try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); }
        catch { /* best effort */ }

        string startMenu = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
            "Programs", "OpenCool.lnk");
        string desktop = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "OpenCool.lnk");
        Delete(startMenu);
        Delete(desktop);
    }

    private static void Delete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch { /* best effort */ }
    }

    private static void CreateShortcut(string path, string target, string workingDirectory)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null)
            throw new InvalidOperationException("WScript.Shell is unavailable.");
        object shell = Activator.CreateInstance(shellType)!;
        object shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod,
            null, shell, new object[] { path })!;
        Set(shortcut, "TargetPath", target);
        Set(shortcut, "WorkingDirectory", workingDirectory);
        Set(shortcut, "IconLocation", $"{target},0");
        Set(shortcut, "Description", "OpenCool — local CPU cooling tool");
        shortcut.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
    }

    private static void Set(object obj, string property, string value) =>
        obj.GetType().InvokeMember(property, BindingFlags.SetProperty, null, obj, new object[] { value });
}

internal sealed class SetupForm : Form
{
    private readonly TextBox folder = new();
    private readonly CheckBox desktopShortcut = new();

    public SetupForm()
    {
        Text = "OpenCool Setup";
        Size = new Size(520, 300);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        BackColor = Color.FromArgb(20, 26, 34);
        ForeColor = Color.FromArgb(232, 238, 245);
        Font = new Font("Segoe UI", 10f);

        Controls.Add(MakeLabel("OpenCool 0.9.2", 20, 18, 300, 26, 16f, true,
            Color.FromArgb(0, 190, 140)));
        Controls.Add(MakeLabel("Local-only CPU cooling for Windows", 20, 48, 400, 22, 10f, false,
            Color.FromArgb(150, 165, 185)));

        Controls.Add(MakeLabel("Install folder", 20, 92, 140, 22, 10f, true));
        folder.Text = Installer.DefaultDirectory;
        folder.Location = new Point(20, 118);
        folder.Size = new Size(390, 28);
        folder.BackColor = Color.FromArgb(32, 42, 56);
        folder.ForeColor = Color.White;
        Controls.Add(folder);

        desktopShortcut.Text = "Create Desktop shortcut";
        desktopShortcut.Checked = true;
        desktopShortcut.ForeColor = Color.White;
        desktopShortcut.Location = new Point(20, 160);
        Controls.Add(desktopShortcut);

        var install = MakeButton("Install", 20, 210, 140, 40, true);
        install.Click += (_, _) =>
        {
            try
            {
                Installer.Install(folder.Text, desktopShortcut.Checked);
                MessageBox.Show("OpenCool installed. You can launch it from the Desktop or Start Menu.",
                    "OpenCool Setup", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Installation failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };
        var uninstall = MakeButton("Uninstall", 176, 210, 140, 40, false);
        uninstall.Click += (_, _) =>
        {
            if (MessageBox.Show("Uninstall OpenCool?", "OpenCool Setup",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                Installer.Uninstall();
                MessageBox.Show("OpenCool uninstalled.", "OpenCool Setup");
            }
        };
        var close = MakeButton("Close", 332, 210, 140, 40, false);
        close.Click += (_, _) => Close();
    }

    private static Label MakeLabel(string text, int x, int y, int w, int h, float size,
        bool bold, Color? color = null) => new()
    {
        Text = text,
        Location = new Point(x, y),
        Size = new Size(w, h),
        Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
        ForeColor = color ?? Color.FromArgb(232, 238, 245),
        BackColor = Color.Transparent,
    };

    private static Button MakeButton(string text, int x, int y, int w, int h, bool primary)
    {
        var button = new Button
        {
            Text = text,
            Location = new Point(x, y),
            Size = new Size(w, h),
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Color.FromArgb(0, 176, 130) : Color.FromArgb(38, 52, 70),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Cursor = Cursors.Hand,
        };
        button.FlatAppearance.BorderSize = 0;
        return button;
    }
}
