using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace OpenCool;

/// <summary>Flat rounded card used by the tray UI.</summary>
internal sealed class GlassPanel : BufferedPanel
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int FillAlpha { get; set; } = 242;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool AccentActive
    {
        get => accentActive;
        set
        {
            if (accentActive == value) return;
            accentActive = value;
            Invalidate();
        }
    }
    private bool accentActive;

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle rect = new(0, 0, ClientRectangle.Width - 1, ClientRectangle.Height - 1);

        Rectangle shadow = new(2, 3, rect.Width - 2, rect.Height - 3);
        using (var shadowPath = Rounded(shadow, 13))
        using (var shadowBrush = new SolidBrush(Color.FromArgb(38, 0, 0, 0)))
            g.FillPath(shadowBrush, shadowPath);

        using GraphicsPath path = Rounded(rect, 13);
        Color top = Color.FromArgb(FillAlpha,
            Math.Min(255, BackColor.R + 9), Math.Min(255, BackColor.G + 13), Math.Min(255, BackColor.B + 18));
        Color bottom = Color.FromArgb(FillAlpha,
            Math.Max(0, BackColor.R - 3), Math.Max(0, BackColor.G - 4), Math.Max(0, BackColor.B - 5));
        using var brush = new LinearGradientBrush(rect, top, bottom, 90f);
        g.FillPath(brush, path);

        using (var border = new Pen(AccentActive ? Color.FromArgb(120, 45, 212, 191) :
                   Color.FromArgb(72, 83, 104), 1f))
            g.DrawPath(border, path);
        using (var highlight = new Pen(Color.FromArgb(32, 255, 255, 255), 1f))
            g.DrawLine(highlight, 15, 1, rect.Width - 15, 1);
        using (var inner = new Pen(AccentActive ? Color.FromArgb(24, 45, 212, 191) :
                   Color.FromArgb(14, 120, 160, 200), 3f))
            g.DrawPath(inner, path);
    }

    private static GraphicsPath Rounded(Rectangle rect, int radius)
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
}
