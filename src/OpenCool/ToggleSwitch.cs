using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace OpenCool;

internal sealed class ToggleSwitch : Control
{
    private bool hovered;
    private float knobPosition;
    private System.Windows.Forms.Timer? animationTimer;

    public ToggleSwitch()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Size = new Size(62, 32);
        Cursor = Cursors.Hand;
        TabStop = true;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get => isChecked;
        set
        {
            if (isChecked == value) return;
            isChecked = value;
            StartAnimation();
            Invalidate();
        }
    }
    private bool isChecked;

    public event EventHandler? CheckedChanged;

    private void StartAnimation()
    {
        animationTimer ??= new System.Windows.Forms.Timer { Interval = 15 };
        animationTimer.Tick -= Animate;
        animationTimer.Tick += Animate;
        animationTimer.Start();
    }

    private void Animate(object? sender, EventArgs e)
    {
        float target = isChecked ? 1f : 0f;
        float delta = target - knobPosition;
        if (Math.Abs(delta) < 0.05f)
        {
            knobPosition = target;
            animationTimer!.Stop();
        }
        else
        {
            knobPosition += delta * 0.35f;
        }
        Invalidate();
    }

    protected override void OnClick(EventArgs e)
    {
        Checked = !Checked;
        CheckedChanged?.Invoke(this, EventArgs.Empty);
        base.OnClick(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter)
        {
            e.Handled = true;
            OnClick(EventArgs.Empty);
        }
        base.OnKeyDown(e);
    }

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
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle track = new(1, 1, Width - 2, Height - 2);
        using GraphicsPath path = Rounded(track, Height / 2);

        if (Checked)
        {
            for (int i = 2; i >= 1; i--)
            {
                Rectangle glow = new(1 - i, 1 - i, Width - 2 + i * 2, Height - 2 + i * 2);
                using var glowPath = Rounded(glow, Height / 2);
                using var glowBrush = new SolidBrush(Color.FromArgb(16 + (2 - i) * 8, 45, 212, 191));
                g.FillPath(glowBrush, glowPath);
            }
        }

        using var brush = new LinearGradientBrush(track,
            Checked ? Color.FromArgb(17, 145, 131) : Color.FromArgb(48, 60, 77),
            Checked ? Color.FromArgb(9, 105, 98) : Color.FromArgb(34, 44, 60), 90f);
        g.FillPath(brush, path);

        int knobX = (int)((Width - Height) * knobPosition);
        Rectangle knobRect = new(knobX + 4, 4, Height - 8, Height - 8);
        using var knob = new SolidBrush(Checked ? Color.White :
            hovered ? Color.FromArgb(122, 136, 153) : Color.FromArgb(100, 114, 133));
        g.FillEllipse(knob, knobRect);
        using var border = new Pen(Checked ? Color.FromArgb(100, 90, 224, 207) :
            Color.FromArgb(82, 97, 118), 1f);
        g.DrawPath(border, path);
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

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            animationTimer?.Stop();
            animationTimer?.Dispose();
        }
        base.Dispose(disposing);
    }
}
