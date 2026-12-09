using System.Drawing.Drawing2D;

namespace PesConnector.Ui;

/// <summary>Draws the project shield, gamepad and signal mark. Vector, no external asset.</summary>
internal static class LogoMark
{
    public static void Draw(Graphics g, RectangleF bounds, bool detailed = true)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var shield = ShieldPath(bounds);
        using var outline = new LinearGradientBrush(bounds, ColorTranslator.FromHtml("#28C9FF"),
            ColorTranslator.FromHtml("#0765EF"), 45f);
        using var fill = new SolidBrush(Theme.Background);
        g.FillPath(fill, shield);
        using var pen = new Pen(outline, Math.Max(1.5f, bounds.Width * 0.035f));
        g.DrawPath(pen, shield);

        // Wi-Fi arcs above the pad.
        var cx = bounds.Left + bounds.Width / 2f;
        var cy = bounds.Top + bounds.Height * 0.40f;
        using var arcPen = new Pen(Theme.Cyan, Math.Max(1f, bounds.Width * 0.028f))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
        };
        var radius = bounds.Width * (detailed ? 0.10f : 0.12f);
        for (var i = 0; i < 2; i++)
        {
            var r = radius + i * bounds.Width * 0.075f;
            g.DrawArc(arcPen, cx - r, cy - r, r * 2, r * 2, 215, 110);
        }

        var pad = PadPath(bounds);
        using var padBrush = new LinearGradientBrush(
            new RectangleF(bounds.Left, bounds.Top + bounds.Height * 0.55f, bounds.Width, bounds.Height * 0.45f),
            ColorTranslator.FromHtml("#28C9FF"), ColorTranslator.FromHtml("#0765EF"), 90f);
        g.FillPath(padBrush, pad);

        if (!detailed) return;
        using var mark = new Pen(Theme.Background, Math.Max(1.2f, bounds.Width * 0.035f))
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
        };
        var left = bounds.Left + bounds.Width * 0.30f;
        var mid = bounds.Top + bounds.Height * 0.775f;
        var arm = bounds.Width * 0.06f;
        g.DrawLine(mark, left, mid - arm, left, mid + arm);
        g.DrawLine(mark, left - arm, mid, left + arm, mid);
        using var dot = new SolidBrush(Theme.Background);
        var dotSize = bounds.Width * 0.022f;
        g.FillEllipse(dot, bounds.Left + bounds.Width * 0.645f, bounds.Top + bounds.Height * 0.735f, dotSize, dotSize);
        g.FillEllipse(dot, bounds.Left + bounds.Width * 0.705f, bounds.Top + bounds.Height * 0.795f, dotSize, dotSize);
        g.FillEllipse(dot, bounds.Left + bounds.Width * 0.585f, bounds.Top + bounds.Height * 0.795f, dotSize, dotSize);
    }

    private static GraphicsPath ShieldPath(RectangleF b)
    {
        var path = new GraphicsPath();
        var x = b.Width;
        var y = b.Height;
        path.AddLine(b.Left + x * 0.50f, b.Top + y * 0.04f, b.Left + x * 0.89f, b.Top + y * 0.17f);
        path.AddLine(b.Left + x * 0.89f, b.Top + y * 0.17f, b.Left + x * 0.89f, b.Top + y * 0.46f);
        path.AddBezier(b.Left + x * 0.89f, b.Top + y * 0.46f, b.Left + x * 0.88f, b.Top + y * 0.72f,
            b.Left + x * 0.68f, b.Top + y * 0.89f, b.Left + x * 0.50f, b.Top + y * 0.97f);
        path.AddBezier(b.Left + x * 0.50f, b.Top + y * 0.97f, b.Left + x * 0.32f, b.Top + y * 0.89f,
            b.Left + x * 0.12f, b.Top + y * 0.72f, b.Left + x * 0.11f, b.Top + y * 0.46f);
        path.AddLine(b.Left + x * 0.11f, b.Top + y * 0.46f, b.Left + x * 0.11f, b.Top + y * 0.17f);
        path.CloseFigure();
        return path;
    }

    private static GraphicsPath PadPath(RectangleF b)
    {
        var path = new GraphicsPath();
        var x = b.Left;
        var y = b.Top;
        var w = b.Width;
        var h = b.Height;
        var body = new RectangleF(x + w * 0.16f, y + h * 0.60f, w * 0.68f, h * 0.20f);
        path.AddArc(body.Left, body.Top, body.Height, body.Height, 140, 220);
        path.AddArc(body.Right - body.Height, body.Top, body.Height, body.Height, 180, 220);
        path.CloseFigure();
        return path;
    }
}
