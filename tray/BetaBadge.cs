using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace ZeroIDE.Mcp;

// The «✦ БЕТА» mark from the owner's reference: a pink-to-violet outlined pill with a soft glow, a four-point
// sparkle and gradient lettering. Everything is drawn with paths, so it never depends on a font having ✦.
// DrawNotice is the permanent «trial feature» plaque in the header of a beta section.
internal static class BetaBadge
{
    internal static readonly Color Pink = Color.FromArgb(0xF2, 0x63, 0x9C);
    internal static readonly Color Violet = Color.FromArgb(0x9E, 0x7C, 0xFF);
    static readonly Color PinkLight = Color.FromArgb(0xF7, 0x7E, 0xAE);

    internal static string Label => I18n.T("BETA", "БЕТА");

    /// <summary>Removes a trailing " (beta)" / " (бета)" from a title; true when there was one.</summary>
    internal static bool Strip(string title, out string plain)
    {
        foreach (var tail in new[] { " (beta)", " (бета)" })
            if (title.EndsWith(tail, StringComparison.OrdinalIgnoreCase)) { plain = title[..^tail.Length]; return true; }
        plain = title;
        return false;
    }

    static Font FontFor(float h) => PanelTypography.Get(MathF.Round(h * 0.58f * 2f) / 2f, h < 22f);

    static (float PadX, float Star, float Gap) Metrics(float h) => (h * 0.38f, h * 0.44f, h * 0.20f);

    internal static float Measure(Graphics g, float h)
    {
        var (padX, star, gap) = Metrics(h);
        return padX + star + gap + Theme.MeasureText(g, Label, FontFor(h)).Width + padX;
    }

    /// <summary>Draws the badge with its left edge at x, centred on centerY; returns its width.</summary>
    internal static float Draw(Graphics g, float x, float centerY, float h, bool glow = true)
    {
        var font = FontFor(h);
        var (padX, star, gap) = Metrics(h);
        float textW = Theme.MeasureText(g, Label, font).Width;
        var r = new RectangleF(x, centerY - h / 2f, padX + star + gap + textW + padX, h);
        float radius = h * 0.28f;
        var oldSmooth = g.SmoothingMode;
        var oldHint = g.TextRenderingHint;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (glow) Glow(g, r, radius, h * 0.24f);
        using (var path = Theme.RoundRect(r, radius))
        {
            using (var fill = new SolidBrush(Color.FromArgb(0x1C, 0x14, 0x24))) g.FillPath(fill, path);
            using (var tint = new LinearGradientBrush(r, Color.FromArgb(42, Pink), Color.FromArgb(34, Violet), 0f)) g.FillPath(tint, path);
            using var edge = new LinearGradientBrush(RectangleF.Inflate(r, 1f, 1f), Color.FromArgb(240, Pink), Color.FromArgb(230, Violet), 0f);
            using var pen = new Pen(edge, Math.Max(1.1f, h / 17f));
            g.DrawPath(pen, path);
        }
        using (var sb = new SolidBrush(PinkLight)) Sparkle(g, new PointF(r.X + padX + star / 2f, centerY), star / 2f, sb);
        var tr = new RectangleF(r.X + padX + star + gap, r.Y, textW + 4f, h);
        using (var tb = new LinearGradientBrush(new RectangleF(tr.X - 2f, tr.Y, tr.Width + 4f, tr.Height), PinkLight, Violet, 0f))
        using (var sf = new StringFormat(StringFormat.GenericTypographic)
        {
            Alignment = StringAlignment.Near,
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces
        })
        {
            // Gradient lettering needs grayscale antialiasing: ClearType only works with solid brushes.
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.DrawString(Label, font, tb, new RectangleF(tr.X, tr.Y + h * 0.03f, tr.Width, tr.Height), sf);
        }
        g.TextRenderingHint = oldHint;
        g.SmoothingMode = oldSmooth;
        return r.Width;
    }

    /// <summary>Permanent «trial feature» plaque for the header of a beta section.</summary>
    internal static void DrawNotice(Graphics g, RectangleF r)
    {
        var oldSmooth = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        const float radius = 12f;
        Glow(g, r, radius, 5f);
        using (var path = Theme.RoundRect(r, radius))
        {
            using (var fill = new SolidBrush(Color.FromArgb(0x18, 0x15, 0x21))) g.FillPath(fill, path);
            using (var tint = new LinearGradientBrush(r, Color.FromArgb(30, Pink), Color.FromArgb(12, Violet), 0f)) g.FillPath(tint, path);
            using var edge = new LinearGradientBrush(RectangleF.Inflate(r, 1f, 1f), Color.FromArgb(150, Pink), Color.FromArgb(105, Violet), 0f);
            using var pen = new Pen(edge, 1.1f);
            g.DrawPath(pen, path);
        }
        float tile = Math.Min(32f, r.Height - 14f);
        var tileRect = new RectangleF(r.X + 12f, r.Y + (r.Height - tile) / 2f, tile, tile);
        using (var tp = Theme.RoundRect(tileRect, 9f))
        {
            using (var tf = new LinearGradientBrush(tileRect, Color.FromArgb(64, Pink), Color.FromArgb(64, Violet), 45f)) g.FillPath(tf, tp);
            using var te = new LinearGradientBrush(RectangleF.Inflate(tileRect, 1f, 1f), Color.FromArgb(170, Pink), Color.FromArgb(150, Violet), 45f);
            using var tpen = new Pen(te, 1f);
            g.DrawPath(tpen, tp);
        }
        Flask(g, RectangleF.Inflate(tileRect, -tile * 0.25f, -tile * 0.21f));

        float tx = tileRect.Right + 12f, tw = r.Right - 14f - tx;
        var titleFont = PanelTypography.Get(13.5f, true);
        var bodyFont = PanelTypography.Get(12.5f);
        string title = I18n.T("Trial feature", "Пробный запуск");
        string body = I18n.T("This tool is just being introduced and may behave unpredictably.",
                             "Инструмент только вводится и может работать непредсказуемо.");
        if (Theme.MeasureText(g, body, bodyFont).Width > tw) body = I18n.T("It may behave unpredictably.", "Может работать непредсказуемо.");
        float cy = r.Y + r.Height / 2f;
        Theme.DrawText(g, title, titleFont, Theme.TextPrimary, new RectangleF(tx, cy - 19f, tw, 19f));
        Theme.DrawText(g, body, bodyFont, Theme.TextSecondary, new RectangleF(tx, cy + 1f, tw, 18f));
        g.SmoothingMode = oldSmooth;
    }

    // Soft halo: a few widening, fading fills (GDI+ has no blur).
    static void Glow(Graphics g, RectangleF r, float radius, float spread)
    {
        for (int i = 4; i >= 1; i--)
        {
            float d = spread * i / 4f;
            var gr = RectangleF.Inflate(r, d, d);
            using var p = Theme.RoundRect(gr, radius + d);
            using var b = new LinearGradientBrush(RectangleF.Inflate(gr, 1f, 1f), Color.FromArgb(16, Pink), Color.FromArgb(12, Violet), 0f);
            g.FillPath(b, p);
        }
    }

    // Four-point sparkle (✦): concave sides between the tips.
    static void Sparkle(Graphics g, PointF c, float r, Brush b)
    {
        float k = r * 0.16f;
        using var p = new GraphicsPath();
        p.AddBezier(c.X, c.Y - r, c.X + k, c.Y - k, c.X + k, c.Y - k, c.X + r, c.Y);
        p.AddBezier(c.X + r, c.Y, c.X + k, c.Y + k, c.X + k, c.Y + k, c.X, c.Y + r);
        p.AddBezier(c.X, c.Y + r, c.X - k, c.Y + k, c.X - k, c.Y + k, c.X - r, c.Y);
        p.AddBezier(c.X - r, c.Y, c.X - k, c.Y - k, c.X - k, c.Y - k, c.X, c.Y - r);
        p.CloseFigure();
        g.FillPath(b, p);
    }

    // Lab flask with gradient liquid and two bubbles: «experiment in progress».
    static void Flask(Graphics g, RectangleF b)
    {
        float cx = b.X + b.Width / 2f, neck = b.Width * 0.34f, shoulder = b.Y + b.Height * 0.36f;
        using var p = new GraphicsPath();
        p.AddLines(new[]
        {
            new PointF(cx - neck / 2f, b.Y), new PointF(cx - neck / 2f, shoulder), new PointF(b.X, b.Bottom),
            new PointF(b.Right, b.Bottom), new PointF(cx + neck / 2f, shoulder), new PointF(cx + neck / 2f, b.Y),
        });
        p.CloseFigure();
        float level = b.Y + b.Height * 0.62f;
        var state = g.Save();
        g.SetClip(p, CombineMode.Intersect);
        using (var lb = new LinearGradientBrush(new RectangleF(b.X - 1f, level, b.Width + 2f, b.Bottom - level + 2f), PinkLight, Violet, 0f))
            g.FillRectangle(lb, b.X - 1f, level, b.Width + 2f, b.Bottom - level + 2f);
        g.Restore(state);
        using var pen = new Pen(Color.FromArgb(0xF6, 0xEA, 0xF3), 1.6f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawPath(pen, p);
        g.DrawLine(pen, cx - neck / 2f - 2f, b.Y, cx + neck / 2f + 2f, b.Y);
        using var bubble = new SolidBrush(Color.FromArgb(225, 255, 255, 255));
        g.FillEllipse(bubble, cx - 2.8f, level - 4.4f, 2.4f, 2.4f);
        g.FillEllipse(bubble, cx + 1.2f, level - 7.4f, 1.8f, 1.8f);
    }
}
