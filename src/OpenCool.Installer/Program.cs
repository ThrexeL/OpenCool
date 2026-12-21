using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;
using OpenCool;

namespace OpenCoolInstaller;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        bool silentInstall = args.Any(a => string.Equals(a, "--install", StringComparison.OrdinalIgnoreCase));
        bool silentUninstall = args.Any(a => string.Equals(a, "--uninstall", StringComparison.OrdinalIgnoreCase));

        if (silentInstall || silentUninstall)
        {
            try
            {
                if (silentInstall)
                    Installer.Install(Installer.DefaultDirectory, desktopShortcut: true);
                else
                    Installer.Uninstall();
                return 0;
            }
            catch (Exception ex)
            {
                LogFailure(ex);
                return 1;
            }
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new SetupForm());
        return 0;
    }

    private static void LogFailure(Exception ex)
    {
        try
        {
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "OpenCoolSetup.log"),
                $"{DateTime.Now:F} {ex}{Environment.NewLine}");
        }
        catch { /* logging is best effort */ }
    }
}

internal static class Installer
{
    public const string ProductName = "OpenCool";

    private static readonly (string Resource, string RelativePath)[] Payload =
    {
        ("OpenCool.exe", "OpenCool.exe"),
        ("ryzenadj.exe", @"RyzenAdj\ryzenadj.exe"),
        ("libryzenadj.dll", @"RyzenAdj\libryzenadj.dll"),
        ("inpoutx64.dll", @"RyzenAdj\inpoutx64.dll"),
        ("WinRing0x64.dll", @"RyzenAdj\WinRing0x64.dll"),
        ("WinRing0x64.sys", @"RyzenAdj\WinRing0x64.sys"),
        ("RyzenAdj-LGPL-3.0.txt", "RyzenAdj-LGPL-3.0.txt"),
        ("WinRing0-NOTICE.txt", "WinRing0-NOTICE.txt"),
        ("WinRing0-GPL-3.0.txt", "WinRing0-GPL-3.0.txt"),
        ("LibreHardwareMonitor-MPL-2.0.txt", "LibreHardwareMonitor-MPL-2.0.txt"),
    };

    public static string DefaultDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Programs", "OpenCool");

    public static string Version
    {
        get
        {
            Version version = typeof(Installer).Assembly.GetName().Version ?? new Version(1, 0, 0);
            return $"{version.Major}.{version.Minor}.{version.Build}";
        }
    }

    public static void Install(string? directory, bool desktopShortcut)
    {
        if (string.IsNullOrWhiteSpace(directory))
            throw new ArgumentException("Choose an install folder.");
        directory = Path.GetFullPath(directory.Trim());

        if (!Uninstaller.StopRunningApp())
            throw new InvalidOperationException(
                "OpenCool is still running and could not be closed. It runs as " +
                "administrator: close it from its tray menu (or End task in Task Manager) " +
                "and try again, or run the setup as administrator.");

        Directory.CreateDirectory(directory);
        InstallFiles(directory);

        string target = Path.Combine(directory, "OpenCool.exe");
        CreateShortcut(StartMenuShortcut, target, directory);
        if (desktopShortcut)
            CreateShortcut(DesktopShortcut, target, directory);

        WriteUninstallEntry(directory, target);
    }

    public static void Uninstall()
    {
        string directory = ReadInstallLocation() ?? DefaultDirectory;
        if (!Uninstaller.Cleanup(directory, delayFolderDeletion: false))
            throw new IOException(
                $"Some files in '{directory}' could not be removed. Close anything using them and try again.");
    }

    /// <summary>
    /// Extracts every payload file into a staging folder, then swaps it into
    /// place while keeping the previous files as a backup. Any failure rolls
    /// the installation back to the previous version.
    /// </summary>
    private static void InstallFiles(string directory)
    {
        string staging = Path.Combine(directory, ".staging");
        string backup = Path.Combine(directory, ".backup");
        var swapped = new List<(string Target, string Backup)>();
        try
        {
            foreach (string leftover in new[] { staging, backup })
                if (Directory.Exists(leftover))
                    Directory.Delete(leftover, true);
            Directory.CreateDirectory(staging);
            Directory.CreateDirectory(backup);
            foreach (var (resource, relativePath) in Payload)
                ExtractResource(resource, Path.Combine(staging, relativePath));

            VerifyEmbeddedAppVersion(Path.Combine(staging, "OpenCool.exe"));

            foreach (var (_, relativePath) in Payload)
            {
                string target = Path.Combine(directory, relativePath);
                string backupPath = Path.Combine(backup, relativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                Directory.CreateDirectory(Path.GetDirectoryName(backupPath)!);
                if (File.Exists(target))
                    File.Move(target, backupPath);
                File.Move(Path.Combine(staging, relativePath), target);
                swapped.Add((target, backupPath));
            }
        }
        catch
        {
            foreach (var (target, backupPath) in Enumerable.Reverse(swapped))
            {
                try
                {
                    if (!File.Exists(backupPath))
                        continue;
                    File.Delete(target);
                    File.Move(backupPath, target);
                }
                catch { /* restore is best effort */ }
            }
            throw;
        }
        finally
        {
            foreach (string leftover in new[] { staging, backup })
            {
                try
                {
                    if (Directory.Exists(leftover))
                        Directory.Delete(leftover, true);
                }
                catch { /* cleanup is best effort */ }
            }
        }
    }

    /// <summary>
    /// Refuses to install an embedded app that does not match the installer's
    /// version: that means the published exe was not refreshed after a change.
    /// </summary>
    private static void VerifyEmbeddedAppVersion(string path)
    {
        Version? embedded = null;
        try
        {
            string? text = FileVersionInfo.GetVersionInfo(path).FileVersion;
            if (!string.IsNullOrWhiteSpace(text))
                embedded = new Version(text);
        }
        catch { /* handled below */ }

        Version expected = typeof(Installer).Assembly.GetName().Version ?? new Version(1, 0);
        if (embedded is null)
            throw new InvalidOperationException(
                "Could not read the embedded OpenCool app version. " +
                "Re-publish the app before rebuilding the installer.");
        if (embedded.Major != expected.Major || embedded.Minor != expected.Minor ||
            embedded.Build != expected.Build)
        {
            throw new InvalidOperationException(
                $"The embedded OpenCool app is {embedded} but this installer is " +
                $"{expected.Major}.{expected.Minor}.{expected.Build}. " +
                "Re-publish the app before rebuilding the installer.");
        }
    }

    private static string StartMenuShortcut => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs", "OpenCool.lnk");

    private static string DesktopShortcut => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "OpenCool.lnk");

    private static string? ReadInstallLocation()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(Uninstaller.UninstallKey);
            return key?.GetValue("InstallLocation") as string;
        }
        catch
        {
            return null;
        }
    }

    private static void ExtractResource(string name, string path)
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            ?? throw new InvalidOperationException(
                $"Embedded resource '{name}' is missing from the installer build.");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using FileStream file = File.Create(path);
        stream.CopyTo(file);
    }

    private static void WriteUninstallEntry(string directory, string target)
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(Uninstaller.UninstallKey)
            ?? throw new InvalidOperationException("Cannot create the uninstall registry entry.");
        key.SetValue("DisplayName", ProductName);
        key.SetValue("DisplayVersion", Version);
        key.SetValue("Publisher", "OpenCool contributors");
        key.SetValue("InstallLocation", directory);
        key.SetValue("DisplayIcon", target);
        key.SetValue("UninstallString", $"\"{target}\" --uninstall");
        key.SetValue("QuietUninstallString", $"\"{target}\" --uninstall");
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        key.SetValue("EstimatedSize", EstimateSizeKb(directory), RegistryValueKind.DWord);
    }

    private static int EstimateSizeKb(string directory)
    {
        try
        {
            long bytes = new DirectoryInfo(directory)
                .EnumerateFiles("*", SearchOption.AllDirectories)
                .Sum(file => file.Length);
            return (int)Math.Min(int.MaxValue, bytes / 1024);
        }
        catch
        {
            return 0;
        }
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
    private static readonly Color Background = Color.FromArgb(20, 26, 34);
    private static readonly Color TextColor = Color.FromArgb(232, 238, 245);
    private static readonly Color MutedColor = Color.FromArgb(150, 165, 185);
    private static readonly Color AccentColor = Color.FromArgb(0, 190, 140);
    private static readonly Color FieldColor = Color.FromArgb(32, 42, 56);

    private readonly TextBox folder = new();
    private readonly CheckBox desktopShortcut = new();
    private readonly Label status = new();
    private readonly Button installButton;
    private readonly Button uninstallButton;
    private readonly Button closeButton;
    private bool busy;

    public SetupForm()
    {
        Text = "OpenCool Setup";
        ClientSize = new Size(560, 336);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = true;
        ShowIcon = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Background;
        ForeColor = TextColor;
        Font = new Font("Segoe UI", 10f);
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;

        // Never close the window in the middle of an install or uninstall.
        FormClosing += (_, e) =>
        {
            if (busy)
                e.Cancel = true;
        };

        Controls.Add(MakeLabel($"OpenCool {Installer.Version}", 24, 20, 420, 34, 18f, true, AccentColor));
        Controls.Add(MakeLabel("Local-only CPU cooling and hardware monitoring for Windows",
            24, 56, 500, 22, 10f, false, MutedColor));

        Controls.Add(MakeLabel("Install folder", 24, 96, 200, 20, 9.5f, true, TextColor));
        folder.Text = Installer.DefaultDirectory;
        folder.Location = new Point(24, 120);
        folder.Size = new Size(400, 27);
        folder.BackColor = FieldColor;
        folder.ForeColor = Color.White;
        folder.BorderStyle = BorderStyle.FixedSingle;
        folder.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        Controls.Add(folder);

        var browse = MakeButton("Browse…", 432, 119, 104, 29, primary: false);
        browse.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        browse.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = "Choose where OpenCool should be installed",
                SelectedPath = folder.Text,
                UseDescriptionForTitle = true,
            };
            if (dialog.ShowDialog(this) == DialogResult.OK)
                folder.Text = dialog.SelectedPath;
        };
        Controls.Add(browse);

        desktopShortcut.Text = "Create a Desktop shortcut";
        desktopShortcut.AutoSize = false;
        desktopShortcut.Size = new Size(360, 26);
        desktopShortcut.Location = new Point(24, 164);
        desktopShortcut.ForeColor = TextColor;
        desktopShortcut.Checked = true;
        Controls.Add(desktopShortcut);

        status.Text = "Ready.";
        status.Location = new Point(24, 200);
        status.Size = new Size(512, 40);
        status.ForeColor = MutedColor;
        status.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        Controls.Add(status);

        installButton = MakeButton("Install", 24, 266, 160, 42, primary: true);
        installButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        installButton.Click += async (_, _) => await InstallAsync();
        Controls.Add(installButton);

        uninstallButton = MakeButton("Uninstall", 196, 266, 160, 42, primary: false);
        uninstallButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        uninstallButton.Click += async (_, _) => await UninstallAsync();
        Controls.Add(uninstallButton);

        closeButton = MakeButton("Close", 368, 266, 168, 42, primary: false);
        closeButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        closeButton.Click += (_, _) => Close();
        Controls.Add(closeButton);

        AcceptButton = installButton;
    }

    private async Task InstallAsync()
    {
        string directory = folder.Text;
        bool shortcut = desktopShortcut.Checked;
        SetBusy(true, "Installing…");
        try
        {
            await Task.Run(() => Installer.Install(directory, shortcut));
            status.Text = "Installed successfully.";
            MessageBox.Show(this,
                "OpenCool installed. Launch it from the Desktop or Start Menu.",
                "OpenCool Setup", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            status.Text = "Installation failed.";
            MessageBox.Show(this, ex.Message, "Installation failed",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            SetBusy(false, status.Text);
        }
    }

    private async Task UninstallAsync()
    {
        if (MessageBox.Show(this, "Uninstall OpenCool?", "OpenCool Setup",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        SetBusy(true, "Uninstalling…");
        try
        {
            await Task.Run(Installer.Uninstall);
            status.Text = "Uninstalled.";
            MessageBox.Show(this, "OpenCool uninstalled.", "OpenCool Setup",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            status.Text = "Uninstall failed.";
            MessageBox.Show(this, ex.Message, "Uninstall failed",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            SetBusy(false, status.Text);
        }
    }

    private void SetBusy(bool isBusy, string message)
    {
        busy = isBusy;
        status.Text = message;
        installButton.Enabled = !isBusy;
        uninstallButton.Enabled = !isBusy;
        closeButton.Enabled = !isBusy;
        folder.Enabled = !isBusy;
        desktopShortcut.Enabled = !isBusy;
        UseWaitCursor = isBusy;
    }

    private static Label MakeLabel(string text, int x, int y, int w, int h, float size,
        bool bold, Color color) => new()
    {
        Text = text,
        Location = new Point(x, y),
        Size = new Size(w, h),
        Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
        ForeColor = color,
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
            BackColor = primary ? AccentColor : Color.FromArgb(38, 52, 70),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = primary
            ? Color.FromArgb(0, 215, 160)
            : Color.FromArgb(56, 76, 100);
        return button;
    }
}
