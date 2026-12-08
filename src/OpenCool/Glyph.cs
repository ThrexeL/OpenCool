using System.Drawing;
using System.Drawing.Drawing2D;

namespace OpenCool;

/// <summary>
/// Small vector-style icons drawn locally on a 24-unit grid (no external
/// assets). Coordinates are expressed as fractions of the requested size so
/// every icon stays optically consistent from 14px row icons to the header.
/// </summary>
internal static class Glyph
{
    public static Image Get(string name, Color color, int size = 22)
    {
        var bitmap = new Bitmap(size, size);
        using Graphics g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);
        using var pen = new Pen(color, Math.Max(1.3f, size / 11f));
        pen.StartCap = LineCap.Round;
        pen.EndCap = LineCap.Round;
        pen.LineJoin = LineJoin.Round;
        using var brush = new SolidBrush(color);

        float F(float fraction) => fraction * size;
        PointF P(float x, float y) => new(F(x), F(y));

        switch (name)
        {
            case "brand":
            {
                // Gauge: 240-degree arc opening at the bottom, needle up-right, hub centred.
                g.DrawArc(pen, F(0.14f), F(0.14f), F(0.72f), F(0.72f), 150, 240);
                double angle = -50 * Math.PI / 180;
                var tip = new PointF(
                    F(0.5f) + F(0.30f) * (float)Math.Cos(angle),
                    F(0.5f) + F(0.30f) * (float)Math.Sin(angle));
                g.DrawLine(pen, F(0.5f), F(0.5f), tip.X, tip.Y);
                g.FillEllipse(brush, F(0.45f), F(0.45f), F(0.10f), F(0.10f));
                break;
            }
            case "dashboard":
            {
                // House outline with a door.
                g.DrawLines(pen, new[]
                {
                    P(0.50f, 0.20f), P(0.82f, 0.48f), P(0.73f, 0.48f),
                    P(0.73f, 0.82f), P(0.27f, 0.82f), P(0.27f, 0.48f),
                    P(0.18f, 0.48f), P(0.50f, 0.20f),
                });
                g.DrawLines(pen, new[]
                {
                    P(0.42f, 0.82f), P(0.42f, 0.60f), P(0.58f, 0.60f), P(0.58f, 0.82f),
                });
                break;
            }
            case "autopilot":
            {
                // Orbit arrow around a centre dot.
                const float start = -30f;
                const float sweep = 270f;
                g.DrawArc(pen, F(0.20f), F(0.20f), F(0.60f), F(0.60f), start, sweep);
                double end = (start + sweep) * Math.PI / 180;
                var tip = new PointF(
                    F(0.5f) + F(0.30f) * (float)Math.Cos(end),
                    F(0.5f) + F(0.30f) * (float)Math.Sin(end));
                // Arrowhead: two short strokes swept back from the tip.
                foreach (double back in new[] { -55d, 55d })
                {
                    double a = end + Math.PI + back * Math.PI / 180;
                    var wing = new PointF(
                        tip.X + F(0.13f) * (float)Math.Cos(a),
                        tip.Y + F(0.13f) * (float)Math.Sin(a));
                    g.DrawLine(pen, tip, wing);
                }
                g.FillEllipse(brush, F(0.44f), F(0.44f), F(0.12f), F(0.12f));
                break;
            }
            case "overlay":
            {
                // Stacked layers.
                g.DrawPolygon(pen, new[]
                {
                    P(0.50f, 0.18f), P(0.84f, 0.36f), P(0.50f, 0.54f), P(0.16f, 0.36f), P(0.50f, 0.18f),
                });
                g.DrawLines(pen, new[] { P(0.24f, 0.55f), P(0.50f, 0.69f), P(0.76f, 0.55f) });
                g.DrawLines(pen, new[] { P(0.24f, 0.69f), P(0.50f, 0.83f), P(0.76f, 0.69f) });
                break;
            }
            case "settings":
            {
                DrawGear(g, pen, size);
                break;
            }
            case "system":
            case "cpu":
            {
                DrawChip(g, pen, brush, size, filledCenter: name == "cpu");
                break;
            }
            case "privacy":
            {
                g.DrawPolygon(pen, new[]
                {
                    P(0.50f, 0.14f), P(0.80f, 0.26f), P(0.78f, 0.58f),
                    P(0.50f, 0.86f), P(0.22f, 0.58f), P(0.20f, 0.26f), P(0.50f, 0.14f),
                });
                g.DrawLines(pen, new[] { P(0.38f, 0.51f), P(0.47f, 0.60f), P(0.64f, 0.41f) });
                break;
            }
            case "thermometer":
            {
                g.DrawRoundedRect(pen, F(0.40f), F(0.10f), F(0.20f), F(0.54f), F(0.10f));
                g.DrawEllipse(pen, F(0.30f), F(0.56f), F(0.40f), F(0.34f));
                g.DrawLine(pen, F(0.50f), F(0.30f), F(0.50f), F(0.72f));
                g.FillEllipse(brush, F(0.43f), F(0.66f), F(0.14f), F(0.14f));
                break;
            }
            case "snowflake":
                DrawSnowflake(g, pen, size);
                break;
            case "info":
                g.DrawEllipse(pen, F(0.16f), F(0.16f), F(0.68f), F(0.68f));
                g.FillEllipse(brush, F(0.46f), F(0.32f), F(0.08f), F(0.08f));
                g.DrawLine(pen, F(0.50f), F(0.46f), F(0.50f), F(0.68f));
                break;
            case "drive":
            {
                // SSD stick: body, label line, screw dot, edge fingers.
                g.DrawRoundedRect(pen, F(0.14f), F(0.34f), F(0.72f), F(0.30f), F(0.06f));
                g.DrawLine(pen, F(0.24f), F(0.49f), F(0.52f), F(0.49f));
                g.FillEllipse(brush, F(0.74f), F(0.45f), F(0.07f), F(0.07f));
                foreach (float x in new[] { 0.30f, 0.42f, 0.54f, 0.66f })
                    g.DrawLine(pen, F(x), F(0.64f), F(x), F(0.74f));
                break;
            }
            case "gpu":
            {
                // Graphics card: body, fan ring with hub, bracket and fingers.
                g.DrawRoundedRect(pen, F(0.30f), F(0.34f), F(0.58f), F(0.30f), F(0.05f));
                g.DrawEllipse(pen, F(0.44f), F(0.40f), F(0.20f), F(0.18f));
                g.FillEllipse(brush, F(0.50f), F(0.46f), F(0.08f), F(0.08f));
                g.DrawLine(pen, F(0.22f), F(0.28f), F(0.22f), F(0.70f));
                g.DrawLine(pen, F(0.22f), F(0.28f), F(0.30f), F(0.28f));
                g.DrawLine(pen, F(0.22f), F(0.70f), F(0.30f), F(0.70f));
                foreach (float x in new[] { 0.38f, 0.54f, 0.70f })
                    g.DrawLine(pen, F(x), F(0.64f), F(x), F(0.72f));
                break;
            }
            case "memory":
            {
                // RAM stick: body, chip dividers, contact pins.
                g.DrawRoundedRect(pen, F(0.14f), F(0.34f), F(0.72f), F(0.32f), F(0.05f));
                foreach (float x in new[] { 0.32f, 0.46f, 0.60f, 0.74f })
                    g.DrawLine(pen, F(x), F(0.34f), F(x), F(0.52f));
                foreach (float x in new[] { 0.22f, 0.34f, 0.46f, 0.58f, 0.70f, 0.80f })
                    g.DrawLine(pen, F(x), F(0.66f), F(x), F(0.76f));
                break;
            }
            case "fan":
            {
                // Hub with three curved blades.
                g.DrawEllipse(pen, F(0.41f), F(0.41f), F(0.18f), F(0.18f));
                g.FillEllipse(brush, F(0.46f), F(0.46f), F(0.08f), F(0.08f));
                foreach (double degrees in new[] { -90d, 30d, 150d })
                {
                    double a = degrees * Math.PI / 180;
                    PointF At(double radius, double angle) => new(
                        F(0.5f) + F((float)radius) * (float)Math.Cos(angle),
                        F(0.5f) + F((float)radius) * (float)Math.Sin(angle));
                    g.DrawBezier(pen, At(0.10, a), At(0.24, a + 0.7), At(0.34, a + 0.9), At(0.36, a + 0.35));
                }
                break;
            }
            case "pin":
            {
                // Pushpin viewed from the side.
                g.DrawRoundedRect(pen, F(0.34f), F(0.14f), F(0.32f), F(0.22f), F(0.07f));
                g.DrawLine(pen, F(0.34f), F(0.50f), F(0.66f), F(0.50f));
                g.DrawLine(pen, F(0.50f), F(0.50f), F(0.50f), F(0.86f));
                break;
            }
            case "minimize":
                g.DrawLine(pen, F(0.30f), F(0.54f), F(0.70f), F(0.54f));
                break;
            case "close":
                g.DrawLine(pen, F(0.30f), F(0.30f), F(0.70f), F(0.70f));
                g.DrawLine(pen, F(0.70f), F(0.30f), F(0.30f), F(0.70f));
                break;
        }
        return bitmap;
    }

    private static void DrawChip(Graphics g, Pen pen, Brush brush, int size, bool filledCenter)
    {
        float F(float fraction) => fraction * size;
        g.DrawRoundedRect(pen, F(0.30f), F(0.30f), F(0.40f), F(0.40f), F(0.07f));
        if (filledCenter)
            g.FillRectangle(brush, F(0.44f), F(0.44f), F(0.12f), F(0.12f));
        else
            g.DrawRectangle(pen, F(0.42f), F(0.42f), F(0.16f), F(0.16f));
        foreach (float p in new[] { 0.39f, 0.50f, 0.61f })
        {
            g.DrawLine(pen, F(p), F(0.18f), F(p), F(0.30f));
            g.DrawLine(pen, F(p), F(0.70f), F(p), F(0.82f));
            g.DrawLine(pen, F(0.18f), F(p), F(0.30f), F(p));
            g.DrawLine(pen, F(0.70f), F(p), F(0.82f), F(p));
        }
    }

    private static void DrawSnowflake(Graphics g, Pen pen, int size)
    {
        float center = size / 2f;
        float radius = size * 0.38f;
        for (int i = 0; i < 3; i++)
        {
            double angle = i * Math.PI / 3 - Math.PI / 2;
            float dx = (float)Math.Cos(angle) * radius;
            float dy = (float)Math.Sin(angle) * radius;
            g.DrawLine(pen, center - dx, center - dy, center + dx, center + dy);
            for (int side = -1; side <= 1; side += 2)
            {
                float bx = center + dx * 0.62f * side;
                float by = center + dy * 0.62f * side;
                float branch = size * 0.14f;
                g.DrawLine(pen, bx, by,
                    bx + (float)Math.Cos(angle + Math.PI / 2) * branch,
                    by + (float)Math.Sin(angle + Math.PI / 2) * branch);
                g.DrawLine(pen, bx, by,
                    bx + (float)Math.Cos(angle - Math.PI / 2) * branch,
                    by + (float)Math.Sin(angle - Math.PI / 2) * branch);
            }
        }
    }

    private static void DrawGear(Graphics g, Pen pen, int size)
    {
        float F(float fraction) => fraction * size;
        float center = F(0.5f);
        for (int i = 0; i < 8; i++)
        {
            double angle = (i * 45 + 22) * Math.PI / 180;
            float cos = (float)Math.Cos(angle);
            float sin = (float)Math.Sin(angle);
            g.DrawLine(pen,
                center + F(0.21f) * cos, center + F(0.21f) * sin,
                center + F(0.33f) * cos, center + F(0.33f) * sin);
        }
        g.DrawEllipse(pen, F(0.31f), F(0.31f), F(0.38f), F(0.38f));
        g.DrawEllipse(pen, F(0.44f), F(0.44f), F(0.12f), F(0.12f));
    }
}

internal static class GraphicsExtensions
{
    public static void DrawRoundedRect(this Graphics g, Pen pen, float x, float y, float w, float h, float r)
    {
        using var path = new GraphicsPath();
        float radius = Math.Min(r, Math.Min(w, h) / 2);
        path.AddArc(x, y, radius, radius, 180, 90);
        path.AddArc(x + w - radius, y, radius, radius, 270, 90);
        path.AddArc(x, y + h - radius, radius, radius, 0, 90);
        path.AddArc(x + w - radius, y + h - radius, radius, radius, 90, 90);
        path.CloseFigure();
        g.DrawPath(pen, path);
    }
}
