using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace OpenCool;

/// <summary>
/// Single-window tray UI. Every setting is available here; no secondary windows.
/// </summary>
internal sealed class PopupForm : Form
{
    private const int HotkeyId = 1;
    private const int WmHotkey = 0x0312;

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private sealed record PlanItem(string Name, Guid Guid)
    {
        public override string ToString() => Name;
    }

    private readonly AppSettings settings;
    private readonly CoolingController cooling;
    private readonly MonitoringService monitor;
    private readonly Action settingsChanged;
    private readonly Action<bool> overlayChanged;
    private readonly Action closePopup;

    private readonly Dictionary<string, Panel> pages = new();
    private readonly Dictionary<string, NavButton> navButtons = new();
    private readonly Panel contentHost = new();
    private bool hotkeyRegistered;
    private System.Windows.Forms.Timer? animationTimer;
    private readonly List<(Control Control, int Radius)> roundedControls = new();
    private readonly System.Windows.Forms.ToolTip toolTip = new();
    private Button pinButton = null!;

    // Dashboard controls
    private Label cpuName = null!;
    private Label cpuSource = null!;
    private Label cpuTempValue = null!;
    private Label cpuTempUnit = null!;
    private Label cpuLive = null!;
    private GlassPanel graphCard = null!;
    private Label coolingPlan = null!;
    private Label coolingState = null!;
    private Label coolingInfo = null!;
    private GlassPanel coolingCard = null!;
    private ToggleSwitch coolingToggle = null!;
    private GraphControl graph = null!;
    private GlassPanel sensorPanel = null!;
    private readonly Dictionary<string, (Label Icon, Label Label, Label Value, Panel Divider)> sensorRows = new();

    // Other page state
    private readonly ListBox autopilotList = new();
    private readonly CheckBox autopilotEnabled = new();
    private readonly CheckBox ruleEnabled = new();
    private readonly NumericUpDown onDelay = new();
    private readonly NumericUpDown offDelay = new();
    private int selectedRule = -1;
    private bool suppressToggleEvent;
    private bool reloading;
    private CheckBox overlayEnabled = null!;
    private readonly Dictionary<string, CheckBox> overlayMetricBoxes = new();
    private readonly TrackBar opacity = new();
    private Label opacityLabel = null!;
    private readonly ComboBox units = new();
    private readonly NumericUpDown refresh = new();
    private readonly ComboBox originalPlan = new();
    private CheckBox startWithWindows = null!;
    private CheckBox startMinimized = null!;
    private CheckBox closeToTray = null!;
    private CheckBox pinPopup = null!;
    private CheckBox alertEnabled = null!;
    private Label alertThresholdLabel = null!;
    private readonly NumericUpDown alertThreshold = new();
    private readonly Label systemBody = new();
    private readonly Label privacyBody = new();

    public PopupForm(AppSettings settings, CoolingController cooling,
        MonitoringService monitor, Action settingsChanged, Action<bool> overlayChanged,
        Action closePopup)
    {
        this.settings = settings;
        this.cooling = cooling;
        this.monitor = monitor;
        this.settingsChanged = settingsChanged;
        this.overlayChanged = overlayChanged;
        this.closePopup = closePopup;

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = true;
        Text = "OpenCool";
        Icon = SystemIcons.Application;
        TopMost = settings.PinPopup;
        StartPosition = FormStartPosition.Manual;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.DoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Theme.Background;
        Opacity = 1.0;
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        Size = new Size(704, 648);
        UpdateRegion();
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(area.Right - Width - 14, area.Bottom - Height - 12);

        // ---------------- Header ----------------
        var header = new BufferedPanel
        {
            BackColor = Color.Transparent,
            Location = new Point(0, 0),
            Size = new Size(Width, 64),
        };
        Controls.Add(header);

        var brandIcon = new Label
        {
            BackColor = Theme.AccentDim,
            Image = Glyph.Get("brand", Color.White, 22),
            ImageAlign = ContentAlignment.MiddleCenter,
            Location = new Point(16, 17),
            Size = new Size(30, 30),
        };
        TrackRounded(brandIcon, 10);
        header.Controls.Add(brandIcon);
        AddLabel(header, "OpenCool", 56, 10, 180, 24, 14f, true, Theme.Text);
        AddLabel(header, "System monitor", 56, 34, 200, 18, 9f, false, Theme.Muted);

        pinButton = MakeIconButton("pin", Width - 168, 16, 32);
        pinButton.Name = "PinButton";
        pinButton.Click += (_, _) =>
        {
            settings.PinPopup = !settings.PinPopup;
            Commit();
            UpdatePinButton();
        };
        header.Controls.Add(pinButton);
        toolTip.SetToolTip(pinButton, "Pin popup above other windows");
        var gear = MakeIconButton("settings", Width - 128, 16, 32);
        gear.Name = "SettingsButton";
        gear.AccessibleName = "Settings";
        gear.Click += (_, _) => ShowPage("settings");
        header.Controls.Add(gear);
        var minimize = MakeIconButton("minimize", Width - 88, 16, 32);
        minimize.Name = "MinimizeButton";
        minimize.AccessibleName = "Minimize to tray";
        minimize.Click += (_, _) => HideAnimated();
        header.Controls.Add(minimize);
        var close = MakeIconButton("close", Width - 48, 16, 32, true);
        close.Name = "CloseButton";
        close.AccessibleName = "Close";
        close.Click += (_, _) => closePopup();
        header.Controls.Add(close);
        // ---------------- Content host ----------------
        contentHost.BackColor = Color.Transparent;
        contentHost.Location = new Point(24, 72);
        contentHost.Size = new Size(656, 528);
        Controls.Add(contentHost);

        BuildDashboard();
        BuildAutopilot();
        BuildOverlay();
        BuildSettings();
        BuildSystem();
        BuildPrivacy();

        // ---------------- Navigation ----------------
        var nav = new BufferedPanel
        {
            BackColor = Color.Transparent,
            Location = new Point(0, 596),
            Size = new Size(Width, 52),
        };
        Controls.Add(nav);
        (string Key, string Text, string Glyph)[] items =
        {
            ("dashboard", "Home", "dashboard"),
            ("autopilot", "Auto", "autopilot"),
            ("overlay", "Overlay", "overlay"),
            ("settings", "Settings", "settings"),
            ("system", "System", "system"),
            ("privacy", "Privacy", "privacy"),
        };
        int x = 0;
        foreach (var (key, text, glyph) in items)
        {
            var button = new NavButton
            {
                Text = text,
                Tag = key,
                GlyphName = glyph,
                Location = new Point(x, 2),
                Size = new Size(117, 48),
                AccessibleName = text,
            };
            button.Click += (_, _) => ShowPage(key);
            nav.Controls.Add(button);
            navButtons[key] = button;
            x += 117;
        }

        cooling.StateChanged += (_, _) => UpdateCooling();
        monitor.Updated += (_, s) => UpdateDashboard(s);
        UpdateCooling();
        UpdatePinButton();
        ShowPage("dashboard");

        // Register now so Ctrl+Shift+O works before the popup is first
        // opened; touching Handle creates the hidden window handle.
        hotkeyRegistered = RegisterHotKey(Handle, HotkeyId, 0x2 | 0x4, 0x4F);
    }

    // ------------------------------------------------------------------ pages

    private void BuildDashboard()
    {
        var page = MakePage("dashboard");

        // Temperature card with graph
        graphCard = MakeCard(page, 0, 0, 656, 166);
        graphCard.Controls.Add(AddIconTile(graphCard, "thermometer", 20, 16, 32));
        graphCard.Controls.Add(AddLabel(graphCard, "CPU TEMPERATURE", 62, 16, 240, 18,
            8f, true, Theme.Muted));
        cpuName = AddLabel(graphCard, "Detecting CPU…", 62, 42, 340, 22, 10f, false, Theme.Text);
        cpuSource = AddLabel(graphCard, "", 62, 66, 340, 16, 8f, false, Theme.Muted);
        cpuLive = AddLabel(graphCard, "● Live", 572, 16, 64, 22, 7.5f, true, Theme.Accent);
        cpuLive.TextAlign = ContentAlignment.MiddleCenter;
        cpuLive.BackColor = Color.FromArgb(17, 57, 56);
        TrackRounded(cpuLive, 11);
        cpuTempValue = AddLabel(graphCard, "--", 428, 22, 172, 60, 34f, true, Theme.Text);
        cpuTempValue.TextAlign = ContentAlignment.MiddleRight;
        cpuTempUnit = AddLabel(graphCard, "°C", 606, 40, 30, 26, 12f, true, Theme.Accent);
        cpuTempUnit.TextAlign = ContentAlignment.MiddleLeft;
        graph = new GraphControl
        {
            Location = new Point(20, 92),
            Size = new Size(616, 66),
            Minimum = 30,
            Maximum = 90,
            LineColor = Theme.Accent,
        };
        graphCard.Controls.Add(graph);

        // Cooling Mode card with switch
        coolingCard = MakeCard(page, 0, 174, 656, 86);
        coolingCard.Controls.Add(AddIconTile(coolingCard, "snowflake", 20, 26, 36));
        coolingCard.Controls.Add(AddLabel(coolingCard, "Cooling Mode", 68, 12, 260, 24,
            12f, true, Theme.Text));
        coolingPlan = AddLabel(coolingCard, "", 68, 38, 360, 20, 9.5f, false, Theme.Muted);
        coolingInfo = AddIcon(coolingCard, "info", 235, 41, 14);
        toolTip.SetToolTip(coolingInfo, "Your original plan is restored when Cooling Mode is off.");
        coolingState = AddLabel(coolingCard, "", 68, 60, 44, 18, 8f, true, Theme.Muted);
        coolingState.TextAlign = ContentAlignment.MiddleCenter;
        coolingState.BackColor = Color.FromArgb(42, 54, 72);
        TrackRounded(coolingState, 9);
        coolingToggle = new ToggleSwitch { Location = new Point(574, 28), Size = new Size(62, 32) };
        coolingToggle.AccessibleName = "Cooling Mode";
        coolingToggle.CheckedChanged += (_, _) =>
        {
            if (suppressToggleEvent) return;
            try { cooling.Toggle(); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "OpenCool", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        };
        coolingCard.Controls.Add(coolingToggle);

        // Hardware card
        sensorPanel = MakeCard(page, 0, 272, 656, 250);
        sensorPanel.Controls.Add(AddIcon(sensorPanel, "cpu", 20, 14, 16));
        sensorPanel.Controls.Add(AddLabel(sensorPanel, "HARDWARE", 44, 16, 160, 18,
            8f, true, Theme.Muted));
        var live = AddLabel(sensorPanel, "● Live", 576, 14, 60, 20, 8f, true, Theme.Accent);
        live.TextAlign = ContentAlignment.MiddleRight;
        string[] keys = { "CPU", "TEMP1", "TEMP2", "TEMP3", "TEMP4", "MEMORY", "FAN" };
        for (int i = 0; i < keys.Length; i++)
            sensorRows[keys[i]] = AddRow(sensorPanel, keys[i], "—", "—", 46 + i * 34);
    }

    private void BuildAutopilot()
    {
        var page = MakePage("autopilot");
        page.Controls.Add(AddLabel(page, "AUTOPILOT", 16, 12, 260, 22, 13f, true, Theme.Text));

        autopilotEnabled.Text = "Enable automatic cooling";
        autopilotEnabled.Checked = settings.AutopilotEnabled;
        Check(page, autopilotEnabled, 16, 44);
        autopilotEnabled.CheckedChanged += (_, _) =>
        {
            if (reloading) return;
            settings.AutopilotEnabled = autopilotEnabled.Checked;
            Commit();
        };

        autopilotList.Location = new Point(16, 82);
        autopilotList.Size = new Size(266, 232);
        autopilotList.BackColor = Color.FromArgb(30, 41, 55);
        autopilotList.ForeColor = Theme.Text;
        autopilotList.BorderStyle = BorderStyle.FixedSingle;
        autopilotList.SelectedIndexChanged += (_, _) => LoadRule();
        page.Controls.Add(autopilotList);

        var editor = MakeCard(page, 292, 82, 144, 232);
        ruleEnabled.Text = "Rule active";
        Check(editor, ruleEnabled, 12, 12);
        ruleEnabled.BackColor = Color.Transparent;
        editor.Controls.Add(AddLabel(editor, "ON delay (s)", 12, 46, 120, 18, 8f, false, Theme.Muted));
        Numeric(editor, onDelay, 12, 68, 120, 3600);
        editor.Controls.Add(AddLabel(editor, "OFF delay (s)", 12, 108, 120, 18, 8f, false, Theme.Muted));
        Numeric(editor, offDelay, 12, 130, 120, 3600);
        ruleEnabled.CheckedChanged += EditorChanged;
        onDelay.ValueChanged += EditorChanged;
        offDelay.ValueChanged += EditorChanged;

        var add = MakeButton(page, "+ Add program", 16, 330, 130, 38, 9f, true);
        add.Click += (_, _) => AddProgram();
        var remove = MakeButton(page, "Remove", 156, 330, 126, 38, 9f, false);
        remove.Click += (_, _) => RemoveProgram();

        page.Controls.Add(AddLabel(page,
            "Cooling turns on when a configured program is running, then turns off after the delay.",
            16, 386, 420, 40, 8.5f, false, Theme.Muted));

        RefreshRules();
    }

    private void BuildOverlay()
    {
        var page = MakePage("overlay");
        page.Controls.Add(AddLabel(page, "OVERLAY", 16, 12, 260, 22, 13f, true, Theme.Text));

        var enabled = Check(page, "Show overlay on screen", 16, 48);
        overlayEnabled = enabled;
        enabled.Checked = settings.OverlayEnabled;
        enabled.CheckedChanged += (_, _) =>
        {
            if (reloading) return;
            settings.OverlayEnabled = enabled.Checked;
            overlayChanged(enabled.Checked);
            Commit();
        };

        page.Controls.Add(AddLabel(page, "Opacity", 16, 92, 100, 20, 9f, false, Theme.Muted));
        opacity.Minimum = 30;
        opacity.Maximum = 100;
        opacity.TickStyle = TickStyle.None;
        opacity.BackColor = Theme.Background;
        opacity.Value = (int)(settings.OverlayOpacity * 100);
        opacity.Location = new Point(16, 116);
        opacity.Size = new Size(300, 40);
        page.Controls.Add(opacity);
        opacityLabel = AddLabel(page, $"{opacity.Value}%", 330, 124, 80, 24, 10f, true, Theme.Accent);
        opacity.ValueChanged += (_, _) =>
        {
            if (reloading) return;
            settings.OverlayOpacity = opacity.Value / 100.0;
            opacityLabel.Text = $"{opacity.Value}%";
            overlayChanged(settings.OverlayEnabled);
            Commit();
        };

        (string Label, string Key)[] metrics =
        {
            ("CPU temperature", nameof(AppSettings.OverlayShowCpuTemp)),
            ("CPU load", nameof(AppSettings.OverlayShowCpuLoad)),
            ("GPU temperature", nameof(AppSettings.OverlayShowGpuTemp)),
            ("GPU load", nameof(AppSettings.OverlayShowGpuLoad)),
            ("Fan speed", nameof(AppSettings.OverlayShowFan)),
            ("Clock", nameof(AppSettings.OverlayShowClock)),
        };
        for (int i = 0; i < metrics.Length; i++)
        {
            var (label, key) = metrics[i];
            var box = Check(page, label, 16 + (i / 3) * 210, 180 + (i % 3) * 34);
            overlayMetricBoxes[key] = box;
            box.Checked = (bool)typeof(AppSettings).GetProperty(key)!.GetValue(settings)!;
            box.CheckedChanged += (_, _) =>
            {
                if (reloading) return;
                typeof(AppSettings).GetProperty(key)!.SetValue(settings, box.Checked);
                overlayChanged(settings.OverlayEnabled);
                Commit();
            };
        }

        page.Controls.Add(AddLabel(page, "Hotkey: Ctrl + Shift + O", 16, 320, 300, 24,
            9f, true, Theme.Accent));
        page.Controls.Add(AddLabel(page,
            "Drag the overlay to reposition it. Metrics are read locally from your hardware.",
            16, 356, 420, 50, 8.5f, false, Theme.Muted));
    }

    private void BuildSettings()
    {
        var page = MakePage("settings");
        page.Controls.Add(AddLabel(page, "SETTINGS", 16, 12, 260, 22, 13f, true, Theme.Text));

        units.DropDownStyle = ComboBoxStyle.DropDownList;
        units.Items.AddRange(new object[] { "Celsius (°C)", "Fahrenheit (°F)" });
        units.SelectedIndex = settings.UseFahrenheit ? 1 : 0;
        units.Location = new Point(16, 50);
        units.Size = new Size(200, 28);
        units.SelectedIndexChanged += (_, _) =>
        {
            if (reloading) return;
            settings.UseFahrenheit = units.SelectedIndex == 1;
            ApplyThresholdControl();
            Commit();
        };
        page.Controls.Add(units);

        page.Controls.Add(AddLabel(page, "Refresh interval (ms)", 16, 92, 200, 20, 9f, false, Theme.Muted));
        Numeric(page, refresh, 16, 116, 200, 10000);
        refresh.Minimum = 500;
        refresh.Value = settings.RefreshIntervalMs;
        refresh.ValueChanged += (_, _) =>
        {
            if (reloading) return;
            settings.RefreshIntervalMs = (int)refresh.Value;
            monitor.SetInterval((int)refresh.Value);
            Commit();
        };

        page.Controls.Add(AddLabel(page, "Original power plan", 232, 92, 200, 20, 9f, false, Theme.Muted));
        originalPlan.DropDownStyle = ComboBoxStyle.DropDownList;
        originalPlan.Location = new Point(232, 116);
        originalPlan.Size = new Size(204, 28);
        foreach (Guid scheme in PowerScheme.EnumerateSchemes())
            originalPlan.Items.Add(new PlanItem(PowerScheme.GetFriendlyName(scheme), scheme));
        Guid? original = cooling.OriginalScheme;
        if (original is Guid id)
        {
            for (int i = 0; i < originalPlan.Items.Count; i++)
                if (originalPlan.Items[i] is PlanItem item && item.Guid == id)
                { originalPlan.SelectedIndex = i; break; }
        }
        originalPlan.SelectedIndexChanged += (_, _) =>
        {
            if (reloading) return;
            if (originalPlan.SelectedItem is PlanItem item)
            {
                cooling.SetOriginal(item.Guid);
                Commit();
            }
        };
        page.Controls.Add(originalPlan);

        startWithWindows = Check(page, "Start with Windows", 16, 172);
        startWithWindows.Checked = settings.StartWithWindows || StartupHelper.IsEnabled();
        startWithWindows.CheckedChanged += (_, _) =>
        {
            if (reloading) return;
            try { StartupHelper.Set(startWithWindows.Checked); settings.StartWithWindows = startWithWindows.Checked; }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
            Commit();
        };
        startMinimized = Check(page, "Start minimized to tray", 16, 206);
        startMinimized.Checked = settings.StartMinimized;
        startMinimized.CheckedChanged += (_, _) => { if (reloading) return; settings.StartMinimized = startMinimized.Checked; Commit(); };
        closeToTray = Check(page, "Close button minimizes to tray", 16, 240);
        closeToTray.Checked = settings.CloseToTray;
        closeToTray.CheckedChanged += (_, _) => { if (reloading) return; settings.CloseToTray = closeToTray.Checked; Commit(); };
        alertEnabled = Check(page, "High temperature alerts", 16, 274);
        alertEnabled.Checked = settings.HighTempAlertEnabled;
        alertEnabled.CheckedChanged += (_, _) => { if (reloading) return; settings.HighTempAlertEnabled = alertEnabled.Checked; Commit(); };
        pinPopup = Check(page, "Pin popup above other windows", 16, 308);
        pinPopup.Checked = settings.PinPopup;
        pinPopup.CheckedChanged += (_, _) => { if (reloading) return; settings.PinPopup = pinPopup.Checked; Commit(); };

        alertThresholdLabel = AddLabel(page, "Alert threshold (°C)", 240, 274, 180, 20, 9f, false, Theme.Muted);
        Numeric(page, alertThreshold, 240, 298, 140, 200);
        alertThreshold.ValueChanged += (_, _) =>
        {
            if (reloading) return;
            settings.HighTempThresholdC = FromDisplay((double)alertThreshold.Value);
            Commit();
        };
        ApplyThresholdControl();

        var export = MakeButton(page, "Export", 16, 360, 132, 36, 9f, false);
        export.Click += (_, _) => ExportSettings();
        var import = MakeButton(page, "Import", 158, 360, 132, 36, 9f, false);
        import.Click += (_, _) => ImportSettings();
        var reset = MakeButton(page, "Reset", 300, 360, 136, 36, 9f, false);
        reset.Click += (_, _) => ResetSettings();

        page.Controls.Add(AddLabel(page, SettingsStore.FilePath, 16, 420, 420, 40,
            8f, false, Theme.Muted));
    }

    private void BuildSystem()
    {
        var page = MakePage("system");
        page.Controls.Add(AddLabel(page, "SYSTEM INFORMATION", 16, 12, 300, 22, 13f, true, Theme.Text));
        systemBody.Font = new Font("Consolas", 10f);
        systemBody.ForeColor = Theme.Text;
        systemBody.BackColor = Color.Transparent;
        systemBody.Location = new Point(16, 48);
        systemBody.Size = new Size(420, 400);
        page.Controls.Add(systemBody);
        monitor.Updated += (_, s) =>
        {
            systemBody.Text =
                $"CPU       {s.CpuName}\n" +
                $"Cores     {Environment.ProcessorCount}\n" +
                $"Clock     {s.CpuClock:0} / {s.CpuMaxClock:0} MHz\n" +
                $"Temp      {Theme.FormatTemp(s.CpuTemp, settings.UseFahrenheit)}\n" +
                $"Source    {s.CpuTemperatureSource}\n" +
                $"Load      {Theme.FormatNumber(s.CpuLoad, "%")}\n" +
                $"Power     {Theme.FormatNumber(s.CpuPower, " W")}\n\n" +
                $"GPU       {s.GpuName}\n" +
                $"GPU temp  {Theme.FormatTemp(s.GpuTemp, settings.UseFahrenheit)}\n" +
                $"GPU load  {Theme.FormatNumber(s.GpuLoad, "%")}\n\n" +
                $"Memory    {s.MemoryUsedGb:0.0} / {s.MemoryTotalGb:0.0} GB\n" +
                $"Fan       {Theme.FormatNumber(s.FanRpm, " RPM")}\n" +
                $"OS        {FriendlyOs()}";
        };
    }

    private static string FriendlyOs()
    {
        Version os = Environment.OSVersion.Version;
        string name = os.Major >= 10
            ? os.Build >= 22000 ? "Windows 11" : "Windows 10"
            : Environment.OSVersion.VersionString;
        return $"{name} (build {os.Build})";
    }

    private void BuildPrivacy()
    {
        var page = MakePage("privacy");
        page.Controls.Add(AddLabel(page, "PRIVACY & SECURITY", 16, 12, 340, 22, 13f, true, Theme.Text));
        privacyBody.Text =
            "Local-only by design.\n\n" +
            "• No telemetry, analytics, accounts or license servers.\n" +
            "• No network requests of any kind.\n" +
            "• Settings stay in a JSON file in your user profile.\n" +
            "• No kernel driver is installed persistently.\n" +
            "• CPU temperature is read in-process via libryzenadj (read-only);\n" +
            "   no helper process is spawned.\n" +
            "• Administrator rights are used for hardware sensors and\n" +
            "   power-plan changes; uninstall runs unelevated.\n" +
            "• Power changes are reversible.\n\n" +
            "Third-party: LibreHardwareMonitorLib (MPL-2.0).\n" +
            "OpenCool is MIT licensed.";
        privacyBody.Font = new Font("Segoe UI", 10f);
        privacyBody.ForeColor = Theme.Text;
        privacyBody.BackColor = Color.Transparent;
        privacyBody.Location = new Point(16, 48);
        privacyBody.Size = new Size(420, 320);
        page.Controls.Add(privacyBody);
        var open = MakeButton(page, "Open settings folder", 16, 392, 200, 38, 9f, false);
        open.Click += (_, _) =>
        {
            try { System.Diagnostics.Process.Start("explorer.exe", SettingsStore.SettingsDirectory); }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        };
    }

    // ------------------------------------------------------------------ helpers

    private Panel MakePage(string key)
    {
        var page = new BufferedPanel { BackColor = Color.Transparent, Dock = DockStyle.Fill, Visible = false };
        contentHost.Controls.Add(page);
        pages[key] = page;
        return page;
    }

    private static GlassPanel MakeCard(Panel parent, int x, int y, int w, int h, int alpha = 255)
    {
        var card = new GlassPanel
        {
            BackColor = Theme.Card,
            FillAlpha = alpha,
            Location = new Point(x, y),
            Size = new Size(w, h),
        };
        parent.Controls.Add(card);
        return card;
    }

    private static Label AddLabel(Panel parent, string text, int x, int y, int w, int h,
        float size, bool bold, Color color)
    {
        var label = new Label
        {
            Text = text,
            Font = Theme.Font(size, bold),
            ForeColor = color,
            BackColor = Color.Transparent,
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleLeft,
            Location = new Point(x, y),
            Size = new Size(w, h),
        };
        parent.Controls.Add(label);
        return label;
    }

    private static Label AddIcon(Panel parent, string glyph, int x, int y, int size)
    {
        var icon = new Label
        {
            Image = Glyph.Get(glyph, Theme.Muted, size),
            ImageAlign = ContentAlignment.MiddleCenter,
            BackColor = Color.Transparent,
            Location = new Point(x, y),
            Size = new Size(size, size),
        };
        parent.Controls.Add(icon);
        return icon;
    }

    private Label AddIconTile(Panel parent, string glyph, int x, int y, int size)
    {
        var icon = new Label
        {
            Image = Glyph.Get(glyph, Theme.Accent, Math.Max(16, size - 10)),
            ImageAlign = ContentAlignment.MiddleCenter,
            BackColor = Color.FromArgb(15, 59, 58),
            Location = new Point(x, y),
            Size = new Size(size, size),
        };
        TrackRounded(icon, Math.Min(11, size / 3));
        parent.Controls.Add(icon);
        return icon;
    }

    private static CheckBox Check(Panel parent, string text, int x, int y)
    {
        var box = new CheckBox
        {
            Text = text,
            ForeColor = Theme.Text,
            Location = new Point(x, y),
            AutoSize = true,
            Cursor = Cursors.Hand,
        };
        parent.Controls.Add(box);
        return box;
    }

    private static void Check(Panel parent, CheckBox box, int x, int y)
    {
        box.Location = new Point(x, y);
        parent.Controls.Add(box);
    }

    private Button MakeButton(Panel parent, string text, int x, int y, int w, int h,
        float size, bool primary)
    {
        var button = new Button
        {
            Text = text,
            Location = new Point(x, y),
            Size = new Size(w, h),
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Theme.Accent : Color.FromArgb(38, 54, 72),
            ForeColor = Color.White,
            Font = Theme.Font(size, true),
            Cursor = Cursors.Hand,
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = primary
            ? Color.FromArgb(0, 200, 148) : Color.FromArgb(56, 84, 114);
        TrackRounded(button, Math.Min(12, h / 2));
        parent.Controls.Add(button);
        return button;
    }

    private Button MakeIconButton(string glyph, int x, int y, int size, bool closeButton = false)
    {
        var button = new Button
        {
            Image = Glyph.Get(glyph, Theme.Muted, 18),
            ImageAlign = ContentAlignment.MiddleCenter,
            Location = new Point(x, y),
            Size = new Size(size, size),
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.Background,
            Cursor = Cursors.Hand,
            TabStop = false,
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = closeButton
            ? Color.FromArgb(94, 43, 56) : Color.FromArgb(28, 39, 55);
        TrackRounded(button, 9);
        return button;
    }

    private static void Numeric(Panel parent, NumericUpDown numeric, int x, int y, int w, int maximum)
    {
        numeric.Location = new Point(x, y);
        numeric.Size = new Size(w, 28);
        numeric.Minimum = 0;
        numeric.Maximum = maximum;
        numeric.BackColor = Color.FromArgb(30, 41, 55);
        numeric.ForeColor = Theme.Text;
        parent.Controls.Add(numeric);
        numeric.BringToFront();
    }

    private static (Label Icon, Label Label, Label Value, Panel Divider) AddRow(
        Panel parent, string key, string label, string value, int y)
    {
        string glyph = key switch
        {
            "CPU" => "cpu",
            "MEMORY" => "memory",
            "FAN" => "fan",
            "TEMP3" => "gpu",
            _ => "drive",
        };
        var icon = AddIcon(parent, glyph, 20, y + 2, 18);
        var l = AddLabel(parent, label, 48, y + 2, 300, 22, 9.5f, false, Theme.Text);
        var box = new Label
        {
            Text = value,
            Location = new Point(360, y),
            Size = new Size(276, 22),
            BackColor = Color.Transparent,
            ForeColor = Theme.Text,
            Font = Theme.Font(9.5f),
            TextAlign = ContentAlignment.MiddleRight,
        };
        parent.Controls.Add(box);
        var divider = new Panel
        {
            Location = new Point(48, y + 28),
            Size = new Size(588, 1),
            BackColor = Color.FromArgb(39, 52, 70),
        };
        parent.Controls.Add(divider);
        return (icon, l, box, divider);
    }

    private static string RowGlyph(string label)
    {
        if (label.Contains("CPU Speed", StringComparison.OrdinalIgnoreCase)) return "cpu";
        if (label.Contains("Memory", StringComparison.OrdinalIgnoreCase)) return "memory";
        if (label.Contains("Fan", StringComparison.OrdinalIgnoreCase)) return "fan";
        if (label.Contains("GPU", StringComparison.OrdinalIgnoreCase) ||
            label.Contains("Radeon", StringComparison.OrdinalIgnoreCase) ||
            label.Contains("GeForce", StringComparison.OrdinalIgnoreCase)) return "gpu";
        return "drive";
    }

    private void ShowPage(string key)
    {
        foreach (var page in pages.Values)
            page.Visible = false;
        pages[key].Visible = true;
        pages[key].BringToFront();
        foreach (var (name, button) in navButtons)
        {
            button.Active = name == key;
        }
    }

    private void Commit()
    {
        SettingsStore.Save(settings);
        settingsChanged();
    }

    private void UpdateCooling()
    {
        if (coolingToggle.Checked != cooling.IsActive)
        {
            suppressToggleEvent = true;
            coolingToggle.Checked = cooling.IsActive;
            suppressToggleEvent = false;
        }
        coolingPlan.Text = cooling.OriginalName;
        coolingState.Text = cooling.IsActive ? "ON" : "OFF";
        coolingState.ForeColor = cooling.IsActive ? Theme.Accent : Theme.Muted;
        coolingState.BackColor = cooling.IsActive ? Color.FromArgb(17, 57, 56) : Color.FromArgb(42, 54, 72);
        coolingCard.AccentActive = cooling.IsActive;
        int planWidth = TextRenderer.MeasureText(coolingPlan.Text, coolingPlan.Font).Width;
        coolingInfo.Location = new Point(Math.Min(540, 68 + planWidth + 8), 41);
    }

    private void UpdatePinButton()
    {
        Image? previous = pinButton.Image;
        pinButton.Image = Glyph.Get("pin",
            settings.PinPopup ? Theme.Accent : Theme.Muted, 18);
        pinButton.BackColor = settings.PinPopup
            ? Color.FromArgb(17, 57, 56)
            : Theme.Background;
        pinButton.AccessibleName = settings.PinPopup
            ? "Unpin popup"
            : "Pin popup above other windows";
        previous?.Dispose();
    }

    private void UpdateDashboard(SensorSnapshot s)
    {
        SuspendLayout();
        try
        {
            if (cpuName.Text != s.CpuName)
                cpuName.Text = s.CpuName;
            string sourceText = s.CpuTemp is null
                ? "Source unavailable"
                : $"Source: {s.CpuTemperatureSource}";
            if (cpuSource.Text != sourceText)
                cpuSource.Text = sourceText;

            // CpuTemp already went through the full selection chain
            // (die sensor, RyzenAdj, ACPI); do not substitute an arbitrary
            // "CPU ..." sensor such as "Distance to TjMax" here.
            float? displayTemp = s.CpuTemp;
            string number = displayTemp is null ? "--" :
                (settings.UseFahrenheit
                    ? (displayTemp.Value * 9 / 5 + 32).ToString("0.0")
                    : displayTemp.Value.ToString("0.0"));
            string unit = settings.UseFahrenheit ? "°F" : "°C";
            if (cpuTempValue.Text != number)
                cpuTempValue.Text = number;
            if (cpuTempUnit.Text != unit)
                cpuTempUnit.Text = unit;
            cpuTempValue.ForeColor = displayTemp > settings.HighTempThresholdC ? Theme.Danger : Theme.Text;
            graph.UseFahrenheit = settings.UseFahrenheit;
            if (displayTemp is not null)
                graph.Add(displayTemp.Value);

            string speed = s.CpuClock is > 0
                ? (s.CpuMaxClock is > 0 ? $"{s.CpuClock:0} / {s.CpuMaxClock:0} MHz" : $"{s.CpuClock:0} MHz")
                : "—";
            SetRow("CPU", "CPU Speed", speed);

            for (int i = 1; i <= 4; i++)
                SetRowVisible($"TEMP{i}", false);
            var temps = s.DeviceTemperatures.Take(3).ToList();
            for (int i = 0; i < temps.Count; i++)
            {
                string key = $"TEMP{i + 1}";
                SetRowVisible(key, true);
                SetRow(key, temps[i].Name,
                    Theme.FormatTemp(temps[i].Value, settings.UseFahrenheit));
            }
            SetRow("MEMORY", "Memory", $"{s.MemoryUsedGb:0.0} / {s.MemoryTotalGb:0.0} GB");
            SetRowVisible("FAN", s.FanRpm is > 0);
            SetRow("FAN", "Fan Speed", Theme.FormatNumber(s.FanRpm, " RPM"));
            LayoutRows();
        }
        finally { ResumeLayout(); }
    }

    private void SetRow(string key, string label, string value)
    {
        if (!sensorRows.TryGetValue(key, out var row)) return;
        if (row.Label.Text != label)
        {
            row.Label.Text = label;
            Image? previous = row.Icon.Image;
            row.Icon.Image = Glyph.Get(RowGlyph(label), Theme.Muted, 18);
            previous?.Dispose();
        }
        if (row.Value.Text != value) row.Value.Text = value;
    }

    private void SetRowVisible(string key, bool visible)
    {
        if (!sensorRows.TryGetValue(key, out var row)) return;
        if (row.Label.Visible != visible)
        {
            row.Icon.Visible = visible;
            row.Label.Visible = visible;
            row.Value.Visible = visible;
            row.Divider.Visible = visible;
        }
    }

    private void LayoutRows()
    {
        int y = 46;
        string[] order = { "CPU", "TEMP1", "TEMP2", "TEMP3", "TEMP4", "MEMORY", "FAN" };
        foreach (string key in order)
        {
            if (!sensorRows.TryGetValue(key, out var row) || !row.Label.Visible) continue;
            row.Icon.Location = new Point(20, y + 2);
            row.Label.Location = new Point(48, y + 2);
            row.Value.Location = new Point(360, y);
            row.Divider.Location = new Point(48, y + 28);
            y += 34;
        }
    }

    // -------------------------------------------------------------- autopilot

    private void RefreshRules()
    {
        autopilotList.Items.Clear();
        foreach (ProgramRule rule in settings.Programs)
            autopilotList.Items.Add($"{rule.Name}  ·  ON {rule.CoolOnDelaySeconds}s / OFF {rule.CoolOffDelaySeconds}s");
        if (settings.Programs.Count > 0)
            autopilotList.SelectedIndex = Math.Min(Math.Max(selectedRule, 0), settings.Programs.Count - 1);
    }

    private void LoadRule()
    {
        if (autopilotList.SelectedIndex < 0 || autopilotList.SelectedIndex >= settings.Programs.Count) return;
        selectedRule = autopilotList.SelectedIndex;
        ProgramRule rule = settings.Programs[selectedRule];
        ruleEnabled.CheckedChanged -= EditorChanged;
        onDelay.ValueChanged -= EditorChanged;
        offDelay.ValueChanged -= EditorChanged;
        ruleEnabled.Checked = rule.Enabled;
        onDelay.Value = rule.CoolOnDelaySeconds;
        offDelay.Value = rule.CoolOffDelaySeconds;
        ruleEnabled.CheckedChanged += EditorChanged;
        onDelay.ValueChanged += EditorChanged;
        offDelay.ValueChanged += EditorChanged;
    }

    private void EditorChanged(object? sender, EventArgs e)
    {
        if (selectedRule < 0 || selectedRule >= settings.Programs.Count) return;
        ProgramRule rule = settings.Programs[selectedRule];
        rule.Enabled = ruleEnabled.Checked;
        rule.CoolOnDelaySeconds = (int)onDelay.Value;
        rule.CoolOffDelaySeconds = (int)offDelay.Value;
        RefreshRules();
        Commit();
    }

    private void AddProgram()
    {
        using var dialog = new OpenFileDialog { Filter = "Executable (*.exe)|*.exe", CheckFileExists = true };
        if (dialog.ShowDialog() != DialogResult.OK) return;
        if (settings.Programs.Any(r => string.Equals(r.Path, dialog.FileName, StringComparison.OrdinalIgnoreCase))) return;
        settings.Programs.Add(new ProgramRule
        {
            Name = Path.GetFileName(dialog.FileName),
            Path = dialog.FileName,
            Enabled = true,
        });
        selectedRule = settings.Programs.Count - 1;
        RefreshRules();
        Commit();
    }

    private void RemoveProgram()
    {
        if (autopilotList.SelectedIndex < 0) return;
        settings.Programs.RemoveAt(autopilotList.SelectedIndex);
        selectedRule = -1;
        RefreshRules();
        Commit();
    }

    // ---------------------------------------------------------------- settings

    private void ExportSettings()
    {
        using var dialog = new SaveFileDialog { Filter = "JSON (*.json)|*.json", FileName = "opencool-settings.json" };
        if (dialog.ShowDialog() != DialogResult.OK) return;
        try
        {
            File.WriteAllText(dialog.FileName, System.Text.Json.JsonSerializer.Serialize(settings,
                new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(ex.Message, "Export failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ImportSettings()
    {
        using var dialog = new OpenFileDialog { Filter = "JSON (*.json)|*.json" };
        if (dialog.ShowDialog() != DialogResult.OK) return;
        try
        {
            var imported = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(dialog.FileName));
            if (imported is null) return;
            foreach (var property in typeof(AppSettings).GetProperties())
                if (property.CanWrite) property.SetValue(settings, property.GetValue(imported));
            ReloadControlsFromSettings();
            Commit();
            MessageBox.Show("Settings imported.", "OpenCool");
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(ex.Message, "Invalid settings", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ResetSettings()
    {
        if (MessageBox.Show("Reset all settings to defaults?", "OpenCool",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        var fresh = new AppSettings();
        foreach (var property in typeof(AppSettings).GetProperties())
            if (property.CanWrite) property.SetValue(settings, property.GetValue(fresh));
        ReloadControlsFromSettings();
        Commit();
        MessageBox.Show("Settings reset.", "OpenCool");
    }

    /// <summary>
    /// Shows the alert threshold in the selected unit. The setting itself is
    /// always stored in °C. Callers do not need to manage the reload guard.
    /// </summary>
    private void ApplyThresholdControl()
    {
        bool previous = reloading;
        reloading = true;
        try
        {
            bool fahrenheit = settings.UseFahrenheit;
            alertThresholdLabel.Text = fahrenheit ? "Alert threshold (°F)" : "Alert threshold (°C)";
            alertThreshold.Minimum = fahrenheit ? 122 : 50;
            alertThreshold.Maximum = fahrenheit ? 230 : 110;
            decimal shown = fahrenheit
                ? (decimal)(settings.HighTempThresholdC * 9 / 5 + 32)
                : (decimal)settings.HighTempThresholdC;
            alertThreshold.Value = Math.Clamp(shown, alertThreshold.Minimum, alertThreshold.Maximum);
        }
        finally
        {
            reloading = previous;
        }
    }

    private double FromDisplay(double shown) =>
        settings.UseFahrenheit ? (shown - 32) * 5 / 9 : shown;

    /// <summary>
    /// Re-applies the settings object to every popup control after Import or
    /// Reset. Event handlers are suppressed while the controls are updated so
    /// none of them writes a half-applied state back into the settings.
    /// </summary>
    private void ReloadControlsFromSettings()    {
        reloading = true;
        try
        {
            units.SelectedIndex = settings.UseFahrenheit ? 1 : 0;
            refresh.Value = Math.Clamp(settings.RefreshIntervalMs, (int)refresh.Minimum, (int)refresh.Maximum);
            startWithWindows.Checked = settings.StartWithWindows || StartupHelper.IsEnabled();
            startMinimized.Checked = settings.StartMinimized;
            closeToTray.Checked = settings.CloseToTray;
            pinPopup.Checked = settings.PinPopup;
            UpdatePinButton();
            alertEnabled.Checked = settings.HighTempAlertEnabled;
            ApplyThresholdControl();
            autopilotEnabled.Checked = settings.AutopilotEnabled;
            overlayEnabled.Checked = settings.OverlayEnabled;
            opacity.Value = Math.Clamp((int)Math.Round(settings.OverlayOpacity * 100),
                opacity.Minimum, opacity.Maximum);
            opacityLabel.Text = $"{opacity.Value}%";
            foreach (var (key, box) in overlayMetricBoxes)
                box.Checked = (bool)typeof(AppSettings).GetProperty(key)!.GetValue(settings)!;

            originalPlan.Items.Clear();
            foreach (Guid scheme in PowerScheme.EnumerateSchemes())
                originalPlan.Items.Add(new PlanItem(PowerScheme.GetFriendlyName(scheme), scheme));
            if (Guid.TryParse(settings.OriginalSchemeGuid, out Guid original))
            {
                for (int i = 0; i < originalPlan.Items.Count; i++)
                    if (originalPlan.Items[i] is PlanItem item && item.Guid == original)
                    {
                        originalPlan.SelectedIndex = i;
                        break;
                    }
            }

            RefreshRules();
            cooling.RefreshState();
        }
        finally
        {
            reloading = false;
        }

        monitor.SetInterval(settings.RefreshIntervalMs);
        overlayChanged(settings.OverlayEnabled);
    }

    // ------------------------------------------------------------------ chrome

    private void UpdateRegion()
    {
        using GraphicsPath path = RoundedPath(new Rectangle(0, 0, Width, Height), 18);
        Region? previous = Region;
        Region = new Region(path);
        previous?.Dispose();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Width > 0 && Height > 0)
        {
            UpdateRegion();
            RefreshRoundedRegions();
        }
    }

    /// <summary>Fades and slides the popup in from below.</summary>
    public void ShowAnimated()
    {
        if (Visible)
            return;
        StopAnimation();
        int targetY = Location.Y;
        Opacity = 0;
        Location = new Point(Location.X, targetY + 14);
        Show();
        int step = 0;
        animationTimer = new System.Windows.Forms.Timer { Interval = 15 };
        animationTimer.Tick += (_, _) =>
        {
            step++;
            Opacity = Math.Min(1.0, step / 8.0);
            Location = new Point(Location.X, targetY + Math.Max(0, 14 - step * 2));
            if (step < 8)
                return;
            StopAnimation();
            Opacity = 1;
            Location = new Point(Location.X, targetY);
        };
        animationTimer.Start();
    }

    /// <summary>Fades the popup out and hides it.</summary>
    public void HideAnimated()
    {
        if (!Visible)
        {
            Hide();
            return;
        }
        StopAnimation();
        int startY = Location.Y;
        int step = 8;
        animationTimer = new System.Windows.Forms.Timer { Interval = 15 };
        animationTimer.Tick += (_, _) =>
        {
            step--;
            Opacity = Math.Max(0.0, step / 8.0);
            if (step > 0)
                return;
            StopAnimation();
            Hide();
            Opacity = 1;
            Location = new Point(Location.X, startY);
        };
        animationTimer.Start();
    }

    private void StopAnimation()
    {
        animationTimer?.Stop();
        animationTimer?.Dispose();
        animationTimer = null;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Alt+F4 or the taskbar Close must not dispose the popup: the tray
        // keeps it alive and reopens it. Hide instead.
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            HideAnimated();
            return;
        }
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        StopAnimation();
        if (hotkeyRegistered) UnregisterHotKey(Handle, HotkeyId);
        base.OnFormClosed(e);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey && m.WParam.ToInt32() == HotkeyId)
        {
            bool enabled = !settings.OverlayEnabled;
            overlayChanged(enabled);
            reloading = true;
            try { overlayEnabled.Checked = enabled; }
            finally { reloading = false; }
            return;
        }
        base.WndProc(ref m);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Background);

        using (var background = new LinearGradientBrush(ClientRectangle,
                   Color.FromArgb(20, 30, 47), Color.FromArgb(9, 14, 23), 75f))
            g.FillRectangle(background, ClientRectangle);

        var tealGlowBounds = new Rectangle(-100, -120, 470, 340);
        using (var tealGlowPath = new GraphicsPath())
        {
            tealGlowPath.AddEllipse(tealGlowBounds);
            using var tealGlow = new PathGradientBrush(tealGlowPath)
            {
                CenterColor = Color.FromArgb(30, 45, 212, 191),
                SurroundColors = new[] { Color.Transparent },
            };
            g.FillPath(tealGlow, tealGlowPath);
        }
        var blueGlowBounds = new Rectangle(Width - 330, Height - 260, 430, 330);
        using (var blueGlowPath = new GraphicsPath())
        {
            blueGlowPath.AddEllipse(blueGlowBounds);
            using var blueGlow = new PathGradientBrush(blueGlowPath)
            {
                CenterColor = Color.FromArgb(24, 66, 110, 170),
                SurroundColors = new[] { Color.Transparent },
            };
            g.FillPath(blueGlow, blueGlowPath);
        }

        DrawSoftShadow(g, new Rectangle(24, 72, 656, 166), 15);
        DrawSoftShadow(g, new Rectangle(24, 246, 656, 86), 15);
        DrawSoftShadow(g, new Rectangle(24, 344, 656, 250), 15);
        DrawSoftShadow(g, new Rectangle(12, 592, Width - 24, 56), 16);

        using (var separator = new Pen(Color.FromArgb(30, 43, 60), 1f))
            g.DrawLine(separator, 18, 63, Width - 18, 63);

        using (var outerGlow = new Pen(Color.FromArgb(10, 45, 212, 191), 2f))
        using (var glowPath = RoundedPath(new Rectangle(2, 2, Width - 5, Height - 5), 18))
            g.DrawPath(outerGlow, glowPath);
        using var border = new Pen(Color.FromArgb(58, 75, 96), 1f);
        using GraphicsPath outline = RoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), 18);
        g.DrawPath(border, outline);
        using (var shine = new Pen(Color.FromArgb(28, 255, 255, 255), 1f))
            g.DrawLine(shine, 22, 1, Width - 22, 1);
    }

    private static void DrawSoftShadow(Graphics g, Rectangle rect, int radius)
    {
        for (int i = 5; i >= 1; i--)
        {
            Rectangle layer = new(rect.X - i * 2, rect.Y + 4 - i, rect.Width + i * 4, rect.Height + i * 3);
            using var brush = new SolidBrush(Color.FromArgb(3 + (5 - i) * 3, 0, 0, 0));
            using var path = RoundedPath(layer, radius + i);
            g.FillPath(brush, path);
        }
    }

    private static GraphicsPath RoundedPath(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        int r = Math.Min(radius, rect.Height / 2);
        path.AddArc(rect.X, rect.Y, r, r, 180, 90);
        path.AddArc(rect.Right - r, rect.Y, r, r, 270, 90);
        path.AddArc(rect.Right - r, rect.Bottom - r, r, r, 0, 90);
        path.AddArc(rect.X, rect.Bottom - r, r, r, 90, 90);
        path.CloseFigure();
        return path;
    }

    private void TrackRounded(Control control, int radius)
    {
        roundedControls.Add((control, radius));
        ApplyRoundedRegion(control, radius);
    }

    private static void ApplyRoundedRegion(Control control, int radius)
    {
        Region? previous = control.Region;
        if (control.Width > 0 && control.Height > 0)
            control.Region = RoundedRegion(new Rectangle(0, 0, control.Width, control.Height), radius);
        previous?.Dispose();
    }

    private void RefreshRoundedRegions()
    {
        foreach (var (control, radius) in roundedControls)
            ApplyRoundedRegion(control, radius);
    }

    private static Region RoundedRegion(Rectangle rect, int radius)
    {
        using GraphicsPath path = RoundedPath(rect, radius);
        return new Region(path);
    }
}
