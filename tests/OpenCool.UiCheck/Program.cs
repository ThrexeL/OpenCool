using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using OpenCool;

internal static class Program
{
    [DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

    [STAThread]
    private static void Main()
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        static string FindRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
                if (Directory.Exists(Path.Combine(dir.FullName, "camomile-analysis")))
                    return dir.FullName;
            return AppContext.BaseDirectory;
        }
        string root = FindRoot();
        string logPath = Path.Combine(root, "camomile-analysis", "uilive-log.txt");
        var logWriter = new StreamWriter(logPath, false);
        Console.SetOut(logWriter);
        string shotDir = Path.Combine(root, "camomile-analysis", "pages");
        Directory.CreateDirectory(shotDir);

        var settings = SettingsStore.Load();
        var cooling = new CoolingController(settings);
        var monitor = new MonitoringService(settings);
        SensorSnapshot? real = null;
        monitor.Updated += (_, s) => real = s;
        monitor.Start();
        Console.WriteLine($"real CPU temp={Theme.FormatTemp(real?.CpuTemp, false)}, " +
                          $"clock={real?.CpuClock:0}/{real?.CpuMaxClock:0} MHz, " +
                          $"sensors={real?.Temperatures.Count}");
        Console.WriteLine("live devices: " + string.Join(", ",
            (real?.DeviceTemperatures ?? new()).Select(t => $"{t.Name}={t.Value:0.0}")));

        PopupForm? popup = null;
        popup = new PopupForm(settings, cooling, monitor,
            () => { }, enabled => { }, () => popup!.Hide());
        popup.Show();
        popup.Activate();
        var wait = System.Diagnostics.Stopwatch.StartNew();
        while (wait.ElapsedMilliseconds < 3000)
        {
            Application.DoEvents();
            System.Threading.Thread.Sleep(30);
        }

        Console.WriteLine($"size={popup.Size}, taskbar={popup.ShowInTaskbar}");

        MethodInfo showPage = typeof(PopupForm).GetMethod("ShowPage",
            BindingFlags.NonPublic | BindingFlags.Instance)!;
        foreach (string page in new[] { "dashboard", "autopilot", "overlay", "settings", "system", "privacy" })
        {
            showPage.Invoke(popup, new object[] { page });
            Application.DoEvents();
            string path = Path.Combine(shotDir, page + ".png");
            using var bitmap = new Bitmap(popup.Width, popup.Height);
            using Graphics graphics = Graphics.FromImage(bitmap);
            IntPtr hdc = graphics.GetHdc();
            PrintWindow(popup.Handle, hdc, 0);
            graphics.ReleaseHdc(hdc);
            bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            Console.WriteLine($"page {page,-10} -> {path}");
        }

        // Live cooling toggle: ON then OFF, verify rollback. Needs admin.
        if (!PowerScheme.IsElevated)
        {
            Console.WriteLine("cooling live toggle skipped: not elevated");
        }
        else
        {
            FieldInfo toggleField = typeof(PopupForm).GetField("coolingToggle",
                BindingFlags.NonPublic | BindingFlags.Instance)!;
            var toggle = (ToggleSwitch)toggleField.GetValue(popup)!;
            Guid before = PowerScheme.GetActiveScheme();
            cooling.Toggle();
            Application.DoEvents();
            Guid on = PowerScheme.GetActiveScheme();
            string buttonOn = toggle.Checked ? "ON" : "OFF";
            cooling.Toggle();
            Application.DoEvents();
            Guid off = PowerScheme.GetActiveScheme();
            string buttonOff = toggle.Checked ? "ON" : "OFF";
            Console.WriteLine($"cooling live: before={PowerScheme.GetFriendlyName(before)}, " +
                              $"on={PowerScheme.GetFriendlyName(on)} (button {buttonOn}), " +
                              $"off={PowerScheme.GetFriendlyName(off)} (button {buttonOff}), " +
                              $"restored={off == before || cooling.OriginalScheme == off}");
        }

        var closeButton = popup.Controls.Find("CloseButton", true).OfType<Button>().FirstOrDefault();
        closeButton?.PerformClick();
        Application.DoEvents();
        Console.WriteLine($"after X click: popup visible={popup.Visible}, open forms={Application.OpenForms.Count}");
        popup.Dispose();
        monitor.Dispose();
        logWriter.Flush();
        logWriter.Dispose();
    }
}
