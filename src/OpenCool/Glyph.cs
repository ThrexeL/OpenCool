using System.Drawing;
using System.Drawing.Drawing2D;

namespace OpenCool;

/// <summary>Small vector-style icons drawn locally (no external assets).</summary>
internal static class Glyph
{
    public static Image Get(string name, Color color, int size = 22)
    {
        var bitmap = new Bitmap(size, size);
        using Graphics g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);
        using var pen = new Pen(color, Math.Max(1.25f, size / 12f));
        pen.StartCap = LineCap.Round;
        pen.EndCap = LineCap.Round;
        pen.LineJoin = LineJoin.Round;

        switch (name)
        {
            case "brand":
                g.DrawArc(pen, 2, 3, size - 4, size - 5, 35, 290);
                g.DrawLine(pen, size * 0.5f, size * 0.54f, size * 0.72f, size * 0.29f);
                g.FillEllipse(new SolidBrush(color), size * 0.44f, size * 0.48f, size * 0.13f, size * 0.13f);
                break;
            case "dashboard":
                g.DrawLines(pen, new[]
                {
                    new PointF(size * 0.14f, size * 0.46f),
                    new PointF(size * 0.5f, size * 0.13f),
                    new PointF(size * 0.86f, size * 0.46f),
                });
                g.DrawLines(pen, new[]
                {
                    new PointF(size * 0.23f, size * 0.4f),
                    new PointF(size * 0.23f, size * 0.86f),
                    new PointF(size * 0.77f, size * 0.86f),
                    new PointF(size * 0.77f, size * 0.4f),
                });
                g.DrawRoundedRect(pen, size * 0.43f, size * 0.61f, size * 0.16f, size * 0.25f, 1);
                break;
            case "autopilot":
                g.DrawArc(pen, 3, 4, size - 6, size - 7, 180, 220);
                g.DrawLine(pen, size * 0.5f, size * 0.55f, size * 0.7f, size * 0.31f);
                g.FillEllipse(new SolidBrush(color), size * 0.45f, size * 0.5f, size * 0.1f, size * 0.1f);
                break;
            case "overlay":
                g.DrawRoundedRect(pen, 3, 4, size - 6, 5, 2);
                g.DrawRoundedRect(pen, 3, size * 0.46f, size - 6, 5, 2);
                g.DrawRoundedRect(pen, 3, size - 9, size - 6, 5, 2);
                break;
            case "settings":
                DrawGear(g, pen, size);
                break;
            case "system":
                g.DrawRoundedRect(pen, 5, 5, size - 10, size - 10, 2);
                g.DrawRectangle(pen, 8, 8, size - 16, size - 16);
                for (int i = 0; i < 3; i++)
                {
                    float p = 7 + i * (size - 14) / 2f;
                    g.DrawLine(pen, p, 1, p, 5);
                    g.DrawLine(pen, p, size - 5, p, size - 1);
                    g.DrawLine(pen, 1, p, 5, p);
                    g.DrawLine(pen, size - 5, p, size - 1, p);
                }
                break;
            case "privacy":
                g.DrawLines(pen, new[]
                {
                    new PointF(size * 0.5f, 2),
                    new PointF(size * 0.84f, size * 0.2f),
                    new PointF(size * 0.8f, size * 0.58f),
                    new PointF(size * 0.68f, size * 0.77f),
                    new PointF(size * 0.5f, size - 2),
                    new PointF(size * 0.32f, size * 0.77f),
                    new PointF(size * 0.2f, size * 0.58f),
                    new PointF(size * 0.16f, size * 0.2f),
                    new PointF(size * 0.5f, 2),
                });
                break;
            case "thermometer":
                g.DrawRoundedRect(pen, size * 0.4f, 2, size * 0.2f, size * 0.56f, size * 0.1f);
                g.DrawEllipse(pen, size * 0.29f, size * 0.51f, size * 0.42f, size * 0.42f);
                g.DrawLine(pen, size * 0.5f, size * 0.18f, size * 0.5f, size * 0.66f);
                break;
            case "snowflake":
                DrawSnowflake(g, pen, size);
                break;
            case "info":
                g.DrawEllipse(pen, 2, 2, size - 4, size - 4);
                g.FillEllipse(new SolidBrush(color), size * 0.45f, size * 0.27f, size * 0.1f, size * 0.1f);
                g.DrawLine(pen, size * 0.5f, size * 0.43f, size * 0.5f, size * 0.73f);
                break;
            case "cpu":
                g.DrawRoundedRect(pen, 4, 4, size - 8, size - 8, 2);
                g.DrawRectangle(pen, 8, 8, size - 16, size - 16);
                for (int i = 0; i < 3; i++)
                {
                    float p = 7 + i * (size - 14) / 2f;
                    g.DrawLine(pen, p, 1, p, 4);
                    g.DrawLine(pen, p, size - 4, p, size - 1);
                    g.DrawLine(pen, 1, p, 4, p);
                    g.DrawLine(pen, size - 4, p, size - 1, p);
                }
                break;
            case "drive":
                g.DrawRoundedRect(pen, 3, 5, size - 6, size - 10, 2);
                g.DrawLine(pen, 3, 9, size - 3, 9);
                g.FillEllipse(new SolidBrush(color), 6, 7, 2, 2);
                g.DrawLine(pen, size * 0.5f, size - 2, size * 0.5f, size - 5);
                break;
            case "gpu":
                g.DrawRoundedRect(pen, 2, 6, size - 4, size - 11, 2);
                g.DrawEllipse(pen, size * 0.32f, size * 0.34f, size * 0.36f, size * 0.36f);
                g.DrawLine(pen, 5, size - 2, size - 5, size - 2);
                break;
            case "memory":
                g.DrawRoundedRect(pen, 3, 5, size - 6, size - 10, 2);
                for (int i = 0; i < 4; i++)
                {
                    float x = 6 + i * (size - 12) / 3f;
                    g.DrawLine(pen, x, 9, x, size - 6);
                }
                g.DrawLine(pen, 6, size - 2, 7, size - 2);
                g.DrawLine(pen, size - 7, size - 2, size - 6, size - 2);
                break;
            case "fan":
                g.DrawEllipse(pen, size * 0.38f, size * 0.38f, size * 0.24f, size * 0.24f);
                for (int i = 0; i < 4; i++)
                {
                    double angle = i * Math.PI / 2;
                    float x1 = size * 0.5f + (float)Math.Cos(angle) * size * 0.18f;
                    float y1 = size * 0.5f + (float)Math.Sin(angle) * size * 0.18f;
                    float x2 = size * 0.5f + (float)Math.Cos(angle + 0.45) * size * 0.4f;
                    float y2 = size * 0.5f + (float)Math.Sin(angle + 0.45) * size * 0.4f;
                    g.DrawLine(pen, x1, y1, x2, y2);
                }
                break;
            case "close":
                g.DrawLine(pen, size * 0.28f, size * 0.28f, size * 0.72f, size * 0.72f);
                g.DrawLine(pen, size * 0.72f, size * 0.28f, size * 0.28f, size * 0.72f);
                break;
            case "minimize":
                g.DrawLine(pen, size * 0.3f, size * 0.55f, size * 0.7f, size * 0.55f);
                break;
        }
        return bitmap;
    }

    private static void DrawSnowflake(Graphics g, Pen pen, int size)
    {
        float center = size / 2f;
        float radius = size * 0.38f;
        for (int i = 0; i < 3; i++)
        {
            double angle = i * Math.PI / 3;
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
        var points = new PointF[32];
        float center = size / 2f;
        for (int i = 0; i < points.Length; i++)
        {
            double angle = i * Math.PI / 16 - Math.PI / 2;
            float radius = i % 4 is 1 or 2 ? size * 0.43f : size * 0.34f;
            points[i] = new PointF(center + (float)Math.Cos(angle) * radius,
                center + (float)Math.Sin(angle) * radius);
        }
        g.DrawPolygon(pen, points);
        g.DrawEllipse(pen, size * 0.37f, size * 0.37f, size * 0.26f, size * 0.26f);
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
        path.AddArc(x + w - radius, y + h - radius, radius, radius, 0, 90);
        path.AddArc(x, y + h - radius, radius, radius, 90, 90);
        path.CloseFigure();
        g.DrawPath(pen, path);
    }
}
