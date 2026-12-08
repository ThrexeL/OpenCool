using System.Drawing;
using System.Windows.Forms;

namespace OpenCool;

/// <summary>
/// Application shell: no main window. The tray icon is always present, and a
/// left-click opens the compact glass popup. Right-click shows the menu.
/// </summary>
internal sealed class TrayAppContext : ApplicationContext
{
    private readonly AppSettings settings = SettingsStore.Load();
    private readonly CoolingController cooling;
    private readonly MonitoringService monitor;
    private readonly AutopilotEngine autopilot;
    private readonly OverlayForm overlay;
    private readonly NotifyIcon tray;
    private readonly PopupForm popup;
    private readonly Icon iconOn;
    private readonly Icon iconOff;
    private readonly ToolStripMenuItem trayCooling;
    private readonly ToolStripMenuItem trayOverlay;
    private readonly ToolStripMenuItem trayAutopilot;
    private bool exiting;

    public TrayAppContext()
    {
        try { PowerScheme.CleanupOrphanedDuplicateSchemes(); }
        catch { /* cleanup is best-effort */ }
        try { StartupHelper.MigrateLegacyEntry(); }
        catch { /* startup migration is best-effort */ }

        cooling = new CoolingController(settings);
        monitor = new MonitoringService(settings);
        overlay = new OverlayForm(settings, monitor);
        autopilot = new AutopilotEngine(settings, RequestAutopilotCooling);

        iconOn = MakeIcon(true);
        iconOff = MakeIcon(false);

        var menu = new ContextMenuStrip { BackColor = Theme.Card, ForeColor = Theme.Text };
        menu.Items.Add(new ToolStripMenuItem("Open popup", null, (_, _) => TogglePopup()));
        trayCooling = new ToolStripMenuItem("Cooling Mode: OFF", null, (_, _) => SafeToggleCooling());
        trayOverlay = new ToolStripMenuItem("Overlay", null, (_, _) => OverlayChanged(!settings.OverlayEnabled));
        trayAutopilot = new ToolStripMenuItem("Autopilot", null, (_, _) =>
        {
            settings.AutopilotEnabled = !settings.AutopilotEnabled;
            SettingsStore.Save(settings);
            UpdateTray();
        });
        menu.Items.Add(trayCooling);
        menu.Items.Add(trayOverlay);
        menu.Items.Add(trayAutopilot);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Exit", null, (_, _) => ExitApp()));

        tray = new NotifyIcon
        {
            Icon = iconOff,
            Text = "OpenCool",
            Visible = true,
            ContextMenuStrip = menu,
        };
        tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                TogglePopup();
        };

        popup = new PopupForm(settings, cooling, monitor,
            ApplySettingsChanged, OverlayChanged, ClosePopup)
        {
            Icon = iconOff,
        };

        cooling.StateChanged += (_, _) => UpdateTray();
        monitor.HighTemperature += (_, temp) =>
            tray.ShowBalloonTip(4000, "High CPU temperature",
                $"CPU is at {Theme.FormatTemp(temp, settings.UseFahrenheit)}.", ToolTipIcon.Warning);

        monitor.Start();
        autopilot.Start();
        ApplyOverlay();
        UpdateTray();

        // Come straight up unless the user asked to start minimized.
        if (!settings.StartMinimized)
            ShowPopup();
    }

    private void ShowPopup()
    {
        Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
        popup.Location = new Point(area.Right - popup.Width - 14, area.Bottom - popup.Height - 12);
        popup.TopMost = settings.PinPopup;
        popup.ShowAnimated();
        popup.Activate();
    }

    private void SafeToggleCooling()
    {
        try { cooling.Toggle(); }
        catch (Exception ex)
        {
            tray.ShowBalloonTip(6000, "OpenCool error", ex.Message, ToolTipIcon.Error);
        }
    }

    private void RequestAutopilotCooling(bool enable)
    {
        if (!enable && settings.LastEnabledBy != "autopilot")
            return;
        try { cooling.Set(enable, "autopilot"); }
        catch { /* keep state unchanged */ }
    }

    private void TogglePopup()
    {
        if (popup.Visible)
        {
            popup.HideAnimated();
            return;
        }
        ShowPopup();
    }

    private void ClosePopup()
    {
        if (settings.CloseToTray)
            popup.HideAnimated();
        else
            ExitApp();
    }

    private void ApplySettingsChanged()
    {
        popup.TopMost = settings.PinPopup;
        ApplyOverlay();
        UpdateTray();
    }

    private void OverlayChanged(bool enabled)
    {
        settings.OverlayEnabled = enabled;
        ApplyOverlay();
        SettingsStore.Save(settings);
        UpdateTray();
    }

    private void ApplyOverlay()
    {
        overlay.ApplySettings();
        overlay.Visible = settings.OverlayEnabled;
        trayOverlay.Checked = settings.OverlayEnabled;
    }

    private void UpdateTray()
    {
        tray.Icon = cooling.IsActive ? iconOn : iconOff;
        popup.Icon = cooling.IsActive ? iconOn : iconOff;
        tray.Text = cooling.IsActive
            ? "OpenCool — Cooling ON (turbo off, 99% cap)"
            : "OpenCool — Cooling OFF";
        trayCooling.Text = cooling.IsActive ? "Cooling Mode: ON" : "Cooling Mode: OFF";
        trayAutopilot.Checked = settings.AutopilotEnabled;
        trayOverlay.Checked = settings.OverlayEnabled;
    }

    private void ExitApp()
    {
        if (exiting)
            return;
        exiting = true;
        tray.Visible = false;
        popup.Dispose();
        overlay.Dispose();
        monitor.Dispose();
        autopilot.Dispose();
        SettingsStore.Save(settings);
        ExitThread();
    }

    private static Icon MakeIcon(bool cooling)
    {
        using var bitmap = new Bitmap(32, 32);
        using Graphics g = Graphics.FromImage(bitmap);
        g.Clear(Color.Transparent);
        using var brush = new SolidBrush(cooling ? Theme.Accent : Color.FromArgb(118, 128, 138));
        g.FillEllipse(brush, 3, 3, 26, 26);
        using var pen = new Pen(Color.White, 2.2f)
        {
            StartCap = System.Drawing.Drawing2D.LineCap.Round,
            EndCap = System.Drawing.Drawing2D.LineCap.Round,
            LineJoin = System.Drawing.Drawing2D.LineJoin.Round,
        };
        // Same gauge geometry as the brand glyph: 240-degree arc, needle up-right.
        g.DrawArc(pen, 9, 9, 14, 14, 150, 240);
        g.DrawLine(pen, 16, 16, 20.5f, 10.6f);
        using var hub = new SolidBrush(Color.White);
        g.FillEllipse(hub, 14.4f, 14.4f, 3.2f, 3.2f);
        return Icon.FromHandle(bitmap.GetHicon());
    }
}
