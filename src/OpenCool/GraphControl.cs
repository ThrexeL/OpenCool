using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace OpenCool;

internal sealed class GraphControl : Control
{
    private const int AxisGutter = 46;
    private const int PadTop = 6;
    private const int PadBottom = 6;
    private const int PadLeft = 2;

    private readonly List<float> values = new();
    private readonly Font axisFont = Theme.Font(7.5f);

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int Capacity { get; set; } = 60;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Color LineColor { get; set; } = Theme.Accent;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal float Minimum { get; set; } = 30;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal float Maximum { get; set; } = 90;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool UseFahrenheit
    {
        get => useFahrenheit;
        set
        {
            if (useFahrenheit == value) return;
            useFahrenheit = value;
            Invalidate();
        }
    }
    private bool useFahrenheit;

    public GraphControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }

    public void Add(float value)
    {
        // Widen the axis (never shrink it) so readings outside the initial
        // range stay visible instead of pinning to an edge.
        if (value < Minimum)
            Minimum = MathF.Floor((value - 5f) / 10f) * 10f;
        if (value > Maximum)
            Maximum = MathF.Ceiling((value + 5f) / 10f) * 10f;

        values.Add(value);
        while (values.Count > Capacity)
            values.RemoveAt(0);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        int plotWidth = Math.Max(10, Width - AxisGutter - PadLeft);
        int plotHeight = Math.Max(10, Height - PadTop - PadBottom);
        Rectangle plot = new(PadLeft, PadTop, plotWidth, plotHeight);

        using (var grid = new Pen(Color.FromArgb(67, 91, 110)) { DashStyle = DashStyle.Dash })
        {
            grid.DashPattern = new[] { 5f, 5f };
            for (int i = 0; i <= 2; i++)
            {
                float y = plot.Top + plot.Height * i / 2f;
                g.DrawLine(grid, plot.Left, y, plot.Right, y);
            }
        }

        // Axis labels live in the right gutter, vertically centered on their
        // grid line and clamped so they never leave the control.
        var labelArea = new Rectangle(plot.Right + 6, 0, Width - plot.Right - 8, Height);
        DrawAxisLabel(g, Maximum, CenteredOn(labelArea, plot.Top));
        DrawAxisLabel(g, (Minimum + Maximum) / 2f, CenteredOn(labelArea, plot.Top + plot.Height / 2f));
        DrawAxisLabel(g, Minimum, CenteredOn(labelArea, plot.Bottom));

        if (values.Count == 0)
            return;

        const int strokeInset = 3;
        int pointCount = Math.Max(2, values.Count);
        var points = new PointF[pointCount];
        float span = Math.Max(1, Maximum - Minimum);
        float innerHeight = Math.Max(1, plot.Height - strokeInset * 2);
        for (int i = 0; i < pointCount; i++)
        {
            float value = values[values.Count == 1 ? 0 : i];
            float clamped = Math.Min(Maximum, Math.Max(Minimum, value));
            float x = plot.Left + (float)i / (pointCount - 1) * plot.Width;
            float y = plot.Bottom - strokeInset - (clamped - Minimum) / span * innerHeight;
            points[i] = new PointF(x, y);
        }

        using var curve = CreateSmoothPath(points);
        using var fillPath = CreateSmoothPath(points);
        fillPath.AddLine(points[^1], new PointF(points[^1].X, plot.Bottom));
        fillPath.AddLine(new PointF(points[^1].X, plot.Bottom), new PointF(points[0].X, plot.Bottom));
        fillPath.CloseFigure();
        using var fill = new LinearGradientBrush(plot,
            Color.FromArgb(58, LineColor.R, LineColor.G, LineColor.B),
            Color.FromArgb(7, LineColor.R, LineColor.G, LineColor.B), 90f);
        g.FillPath(fill, fillPath);

        using (var glow = new Pen(Color.FromArgb(32, LineColor.R, LineColor.G, LineColor.B), 6f))
            g.DrawPath(glow, curve);
        using var line = new Pen(LineColor, 2.2f) { LineJoin = LineJoin.Round };
        g.DrawPath(line, curve);
    }

    private Rectangle CenteredOn(Rectangle area, float centerY)
    {
        const int labelHeight = 14;
        int y = (int)Math.Round(centerY - labelHeight / 2f);
        y = Math.Clamp(y, 0, Math.Max(0, area.Bottom - labelHeight));
        return new Rectangle(area.X, y, area.Width, labelHeight);
    }

    private void DrawAxisLabel(Graphics g, float celsius, Rectangle bounds)
    {
        float shown = UseFahrenheit ? celsius * 9 / 5 + 32 : celsius;
        string label = $"{shown:0}°{(UseFahrenheit ? "F" : "C")}";
        TextRenderer.DrawText(g, label, axisFont, bounds, Theme.Muted,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
    }

    private static GraphicsPath CreateSmoothPath(PointF[] points)
    {
        var path = new GraphicsPath();
        if (points.Length < 2)
            return path;

        path.StartFigure();
        path.AddLine(points[0], points[0]);
        for (int i = 0; i < points.Length - 1; i++)
        {
            PointF p0 = points[Math.Max(0, i - 1)];
            PointF p1 = points[i];
            PointF p2 = points[i + 1];
            PointF p3 = points[Math.Min(points.Length - 1, i + 2)];
            PointF c1 = new(p1.X + (p2.X - p0.X) / 6f, p1.Y + (p2.Y - p0.Y) / 6f);
            PointF c2 = new(p2.X - (p3.X - p1.X) / 6f, p2.Y - (p3.Y - p1.Y) / 6f);
            path.AddBezier(c1, c2, p2, p2);
        }
        return path;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            axisFont.Dispose();
        base.Dispose(disposing);
    }
}
