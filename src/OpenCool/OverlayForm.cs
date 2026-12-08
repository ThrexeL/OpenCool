using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace OpenCool;

internal sealed class OverlayForm : Form
{
    private readonly AppSettings settings;
    private readonly Label cpuTemp;
    private readonly Label cpuLoad;
    private readonly Label gpuTemp;
    private readonly Label gpuLoad;
    private readonly Label fan;
    private readonly Label clock;
    private bool dragging;
    private Point dragOffset;

    public OverlayForm(AppSettings settings, MonitoringService monitor)
    {
        this.settings = settings;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(18, 22, 28);
        TransparencyKey = BackColor;
        Opacity = settings.OverlayOpacity;
        Location = new Point(settings.OverlayX, settings.OverlayY);
        Size = new Size(176, 168);
        Region = RoundedRegion(new Rectangle(0, 0, Width, Height), 12);

        cpuTemp = MakeLine(8);
        cpuLoad = MakeLine(34);
        gpuTemp = MakeLine(60);
        gpuLoad = MakeLine(86);
        fan = MakeLine(112);
        clock = MakeLine(138);

        var menu = new ContextMenuStrip();
        menu.BackColor = Theme.Card;
        menu.ForeColor = Theme.Text;
        menu.Items.Add(new ToolStripMenuItem("Hide overlay", null, (_, _) => Hide()));
        ContextMenuStrip = menu;

        MouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                dragging = true;
                dragOffset = PointToClient(Cursor.Position);
            }
        };
        MouseMove += (_, _) =>
        {
            if (dragging)
                Location = new Point(Cursor.Position.X - dragOffset.X,
                                     Cursor.Position.Y - dragOffset.Y);
        };
        MouseUp += (_, _) =>
        {
            if (!dragging) return;
            dragging = false;
            settings.OverlayX = Location.X;
            settings.OverlayY = Location.Y;
            SettingsStore.Save(settings);
        };

        monitor.Updated += (_, s) => UpdateReadings(s);
        ApplySettings();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var path = RoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), 11);
        using var border = new Pen(Color.FromArgb(70, 83, 104), 1f);
        e.Graphics.DrawPath(border, path);
    }

    private static GraphicsPath RoundedPath(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        int r = Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2);
        path.AddArc(rect.X, rect.Y, r, r, 180, 90);
        path.AddArc(rect.Right - r, rect.Y, r, r, 270, 90);
        path.AddArc(rect.Right - r, rect.Bottom - r, r, r, 0, 90);
        path.AddArc(rect.X, rect.Bottom - r, r, r, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static Region RoundedRegion(Rectangle rect, int radius)
    {
        using GraphicsPath path = RoundedPath(rect, radius);
        return new Region(path);
    }

    private Label MakeLine(int y)
    {
        var label = new Label
        {
            Location = new Point(10, y),
            Size = new Size(156, 24),
            ForeColor = Theme.Text,
            BackColor = Color.Transparent,
            Font = Theme.Font(10f, true),
            Text = "--",
        };
        Controls.Add(label);
        return label;
    }

    private void UpdateReadings(SensorSnapshot s)
    {
        cpuTemp.Text = $"CPU  {Theme.FormatTemp(s.CpuTemp, settings.UseFahrenheit)}";
        cpuLoad.Text = $"LOAD {Theme.FormatNumber(s.CpuLoad, "%")}";
        gpuTemp.Text = $"GPU  {Theme.FormatTemp(s.GpuTemp, settings.UseFahrenheit)}";
        gpuLoad.Text = $"GPU  {Theme.FormatNumber(s.GpuLoad, "%")}";
        fan.Text = $"FAN  {Theme.FormatNumber(s.FanRpm, " RPM")}";
        clock.Text = $"CLK  {Theme.FormatNumber(s.CpuClock, " MHz")}";
        cpuTemp.ForeColor = s.CpuTemp > settings.HighTempThresholdC ? Theme.Danger : Theme.Text;
    }

    public void ApplySettings()
    {
        Opacity = Math.Min(1, Math.Max(0.3, settings.OverlayOpacity));
        Location = new Point(settings.OverlayX, settings.OverlayY);
        cpuTemp.Visible = settings.OverlayShowCpuTemp;
        cpuLoad.Visible = settings.OverlayShowCpuLoad;
        gpuTemp.Visible = settings.OverlayShowGpuTemp;
        gpuLoad.Visible = settings.OverlayShowGpuLoad;
        fan.Visible = settings.OverlayShowFan;
        clock.Visible = settings.OverlayShowClock;
    }
}
