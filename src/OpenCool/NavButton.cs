using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace OpenCool;

/// <summary>Bottom-navigation button with a restrained glass highlight.</summary>
internal sealed class NavButton : Button
{
    private bool hovered;

    public NavButton()
    {
        FlatStyle = FlatStyle.Flat;
        BackColor = Theme.Background;
        ForeColor = Theme.Muted;
        Font = new Font("Segoe UI", 8.5f);
        Cursor = Cursors.Hand;
        TabStop = false;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string GlyphName { get; set; } = string.Empty;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Active
    {
        get => active;
        set
        {
            if (active == value) return;
            active = value;
            Invalidate();
        }
    }
    private bool active;

    protected override void OnMouseEnter(EventArgs e)
    {
        hovered = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hovered = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Background);

        Rectangle pill = new(7, 2, Width - 14, Height - 4);
        if (Active || hovered)
        {
            if (Active)
            {
                for (int i = 3; i >= 1; i--)
                {
                    Rectangle glow = new(pill.X - i, pill.Y - i, pill.Width + i * 2, pill.Height + i * 2);
                    using var glowBrush = new SolidBrush(Color.FromArgb(10 + (3 - i) * 5, 45, 212, 191));
                    using var glowPath = Rounded(glow, 13);
                    g.FillPath(glowBrush, glowPath);
                }
            }

            using var path = Rounded(pill, 12);
            if (Active)
            {
                using var gradient = new LinearGradientBrush(pill,
                    Color.FromArgb(18, 137, 124), Color.FromArgb(9, 99, 94), 90f);
                g.FillPath(gradient, path);
                using var border = new Pen(Color.FromArgb(120, 74, 224, 207), 1f);
                g.DrawPath(border, path);
            }
            else
            {
                using var hover = new SolidBrush(Color.FromArgb(25, 36, 52));
                g.FillPath(hover, path);
            }
        }

        Color content = Active ? Color.White : Theme.Muted;
        using var icon = Glyph.Get(GlyphName, content, 18);
        g.DrawImage(icon, (Width - icon.Width) / 2, 8);

        Rectangle textRect = new(0, 28, Width, 17);
        TextRenderer.DrawText(g, Text, Font, textRect, content,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
    }

    private static GraphicsPath Rounded(Rectangle rect, int radius)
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
}
