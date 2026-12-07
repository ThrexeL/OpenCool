using System.Drawing;
using System.Windows.Forms;

namespace OpenCool;

internal static class Theme
{
    public static readonly Color Background = Color.FromArgb(14, 19, 31);
    public static readonly Color Sidebar = Color.FromArgb(20, 24, 31);
    public static readonly Color Card = Color.FromArgb(24, 33, 47);
    public static readonly Color CardBorder = Color.FromArgb(41, 52, 68);
    public static readonly Color Accent = Color.FromArgb(45, 212, 191);
    public static readonly Color AccentDim = Color.FromArgb(10, 118, 109);
    public static readonly Color Danger = Color.FromArgb(226, 86, 86);
    public static readonly Color Text = Color.FromArgb(209, 224, 235);
    public static readonly Color Muted = Color.FromArgb(149, 164, 177);

    private static readonly string UiFontFamily = ResolveUiFont();

    /// <summary>Segoe UI Variable when available (Windows 11), else Segoe UI.</summary>
    private static string ResolveUiFont()
    {
        foreach (string family in new[] { "Segoe UI Variable Text", "Segoe UI" })
        {
            try
            {
                using var font = new Font(family, 9f);
                if (string.Equals(font.FontFamily.Name, family, StringComparison.OrdinalIgnoreCase))
                    return family;
            }
            catch { /* not installed */ }
        }
        return "Segoe UI";
    }

    public static Font Font(float size, bool bold = false) =>
        new(UiFontFamily, size, bold ? FontStyle.Bold : FontStyle.Regular);

    public static void StyleButton(Button button, bool primary = false)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.BackColor = primary ? Accent : Card;
        button.ForeColor = primary ? Color.White : Text;
        button.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
        button.Cursor = Cursors.Hand;
        button.Padding = new Padding(10, 6, 10, 6);
    }

    public static void StyleNav(Button button)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.BackColor = Color.Transparent;
        button.ForeColor = Muted;
        button.Font = new Font("Segoe UI", 10.5f);
        button.TextAlign = ContentAlignment.MiddleLeft;
        button.Padding = new Padding(18, 0, 8, 0);
        button.Cursor = Cursors.Hand;
    }

    public static Label MakeLabel(string text, float size = 10f, bool bold = false, Color? color = null)
    {
        return new Label
        {
            Text = text,
            Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
            ForeColor = color ?? Text,
            AutoSize = true,
            BackColor = Color.Transparent,
        };
    }

    public static Panel MakeCard()
    {
        return new Panel
        {
            BackColor = Card,
            Padding = new Padding(16),
        };
    }

    public static string FormatTemp(float? value, bool fahrenheit)
    {
        if (value is null)
            return "--";
        float shown = fahrenheit ? value.Value * 9 / 5 + 32 : value.Value;
        return $"{shown:0.#}°{(fahrenheit ? "F" : "C")}";
    }

    public static string FormatNumber(float? value, string unit = "") =>
        value is null ? "--" : $"{value:0.#}{unit}";
}
