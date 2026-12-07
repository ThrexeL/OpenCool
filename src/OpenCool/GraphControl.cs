using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace OpenCool;

internal sealed class GraphControl : Control
{
    private readonly List<float> values = new();
    private readonly Font axisFont = new("Segoe UI", 7.5f);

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
        Rectangle plot = new(3, 4, Math.Max(10, Width - 42), Math.Max(10, Height - 8));

        using (var grid = new Pen(Color.FromArgb(67, 91, 110)) { DashStyle = DashStyle.Dash })
        {
            grid.DashPattern = new[] { 5f, 5f };
            for (int i = 0; i <= 2; i++)
            {
                float y = plot.Top + plot.Height * i / 2f;
                g.DrawLine(grid, plot.Left, y, plot.Right, y);
            }
        }

        DrawAxisLabel(g, Maximum, new Rectangle(plot.Right + 5, plot.Top - 7, 34, 15));
        DrawAxisLabel(g, (Minimum + Maximum) / 2f, new Rectangle(plot.Right + 5,
            plot.Top + plot.Height / 2 - 7, 34, 15));
        DrawAxisLabel(g, Minimum, new Rectangle(plot.Right + 5,
            plot.Bottom - 8, 34, 15));

        if (values.Count == 0)
            return;

        int pointCount = Math.Max(2, values.Count);
        var points = new PointF[pointCount];
        float span = Math.Max(1, Maximum - Minimum);
        for (int i = 0; i < pointCount; i++)
        {
            float value = values[values.Count == 1 ? 0 : i];
            float clamped = Math.Min(Maximum, Math.Max(Minimum, value));
            float x = plot.Left + (float)i / (pointCount - 1) * plot.Width;
            float y = plot.Bottom - (clamped - Minimum) / span * plot.Height;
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
