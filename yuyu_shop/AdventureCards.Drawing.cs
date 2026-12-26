using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using DSPlugin;

public partial class YuyuShopPlugin
{
    static Bitmap NewCardBitmap(int w, int h)
    {
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        bmp.SetResolution(96f, 96f);
        return bmp;
    }

    static Font CardFont(float ptAt96Dpi, FontStyle style = FontStyle.Regular)
    {
        return new Font("Microsoft YaHei UI", ptAt96Dpi * (96f / 72f), style, GraphicsUnit.Pixel);
    }

    static void DrawClippedLine(Graphics g, string text, Font font, Brush brush, RectangleF rect, StringAlignment align = StringAlignment.Near)
    {
        using (var sf = new StringFormat())
        {
            sf.Alignment = align;
            sf.LineAlignment = StringAlignment.Center;
            sf.Trimming = StringTrimming.EllipsisCharacter;
            sf.FormatFlags = StringFormatFlags.NoWrap;
            g.DrawString(SafeCardText(text), font, brush, rect, sf);
        }
    }

    static string SafeCardText(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return s.Replace("🎲", "◈").Replace("🔥", "✦").Replace("🎉", "★").Replace("💰", "◆").Replace("🥖", "🍙")
            .Replace("📣", "♪").Replace("⚡", "★").Replace("💥", "※").Replace("⛔", "×").Replace("⚠", "!");
    }

    static float MeasureWrappedHeight(Graphics g, string text, Font font, int maxWidth)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0f;
        using (var sf = new StringFormat(StringFormat.GenericDefault))
        {
            sf.Trimming = StringTrimming.None;
            SizeF sz = g.MeasureString(SafeCardText(text), font, Math.Max(40, maxWidth), sf);
            return (float)Math.Ceiling(sz.Height) + 2f;
        }
    }

    static GraphicsPath MakeRoundPath(RectangleF r, float rad)
    {
        float d = rad * 2f;
        var p = new GraphicsPath();
        if (d > r.Width) d = r.Width;
        if (d > r.Height) d = r.Height;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static void DrawConstellationBackdrop(Graphics g, int w, int h, int themeIdx, Color accent)
    {
        Color topBg, botBg;
        switch (Math.Abs(themeIdx) % 8)
        {
            case 1: topBg = Color.FromArgb(10, 18, 44); botBg = Color.FromArgb(20, 16, 46); break;
            case 2: topBg = Color.FromArgb(8, 20, 42); botBg = Color.FromArgb(12, 30, 58); break;
            case 3: topBg = Color.FromArgb(14, 14, 38); botBg = Color.FromArgb(22, 22, 52); break;
            case 4: topBg = Color.FromArgb(10, 24, 38); botBg = Color.FromArgb(14, 38, 52); break;
            case 5: topBg = Color.FromArgb(18, 12, 38); botBg = Color.FromArgb(30, 18, 54); break;
            case 6: topBg = Color.FromArgb(18, 18, 34); botBg = Color.FromArgb(32, 24, 42); break;
            case 7: topBg = Color.FromArgb(8, 24, 44); botBg = Color.FromArgb(14, 40, 56); break;
            default: topBg = Color.FromArgb(10, 15, 38); botBg = Color.FromArgb(18, 24, 54); break;
        }
        using (var bg = new LinearGradientBrush(new Rectangle(0, 0, w, h), topBg, botBg, 75f))
            g.FillRectangle(bg, 0, 0, w, h);

        // Soft nebula aura top-right and bottom-left
        using (var nebula = new GraphicsPath())
        {
            nebula.AddEllipse(w - 240, -90, 320, 280);
            using (var pgb = new PathGradientBrush(nebula))
            {
                pgb.CenterColor = Color.FromArgb(46, accent.R, accent.G, accent.B);
                pgb.SurroundColors = new[] { Color.FromArgb(0, accent.R, accent.G, accent.B) };
                g.FillPath(pgb, nebula);
            }
        }
        using (var nebula2 = new GraphicsPath())
        {
            nebula2.AddEllipse(-110, h - 200, 300, 260);
            using (var pgb2 = new PathGradientBrush(nebula2))
            {
                pgb2.CenterColor = Color.FromArgb(34, 72, 134, 238);
                pgb2.SurroundColors = new[] { Color.FromArgb(0, 72, 134, 238) };
                g.FillPath(pgb2, nebula2);
            }
        }

        // Astrolabe celestial rings (top-right watermark)
        float acx = w - 64f, acy = 66f;
        using (var ring1 = new Pen(Color.FromArgb(32, 236, 202, 120), 1.2f))
        using (var ring2 = new Pen(Color.FromArgb(22, 160, 204, 255), 1f) { DashStyle = DashStyle.Dash })
        {
            g.DrawEllipse(ring1, acx - 58, acy - 58, 116, 116);
            g.DrawEllipse(ring2, acx - 42, acy - 42, 84, 84);
            g.DrawEllipse(ring1, acx - 22, acy - 22, 44, 44);
        }

        // Starfield + golden zodiac constellation lines
        var sr = new Random(1907 + themeIdx * 313 + h);
        for (int i = 0; i < 62; i++)
        {
            float sx = sr.Next(18, w - 18);
            float sy = sr.Next(18, h - 18);
            int alpha = sr.Next(45, 165);
            float sz = (i % 7 == 0) ? 2.4f : 1.4f;
            using (var sb = new SolidBrush(Color.FromArgb(alpha, 224, 236, 255)))
                g.FillEllipse(sb, sx, sy, sz, sz);
        }

        // Two zodiac constellations in header & mid margin
        PointF[] c1 = new PointF[]
        {
            new PointF(w - 190, 28), new PointF(w - 152, 46), new PointF(w - 116, 34),
            new PointF(w - 86, 62), new PointF(w - 48, 48), new PointF(w - 30, 82)
        };
        using (var cPen = new Pen(Color.FromArgb(46, 238, 204, 126), 1f))
            g.DrawLines(cPen, c1);
        for (int i = 0; i < c1.Length; i++)
            DrawFourPointStar(g, c1[i].X, c1[i].Y, 3.2f, Color.FromArgb(135, 244, 214, 138));

        if (h > 260)
        {
            PointF[] c2 = new PointF[]
            {
                new PointF(28, h - 92), new PointF(56, h - 72), new PointF(92, h - 84), new PointF(126, h - 56)
            };
            using (var cPen2 = new Pen(Color.FromArgb(38, 168, 208, 255), 1f))
                g.DrawLines(cPen2, c2);
            for (int i = 0; i < c2.Length; i++)
                DrawFourPointStar(g, c2[i].X, c2[i].Y, 2.5f, Color.FromArgb(110, 196, 226, 255));
        }

        // Outer & inner Tarot double-gold border
        using (var pOuter = MakeRoundPath(new RectangleF(8, 8, w - 16, h - 16), 14))
        using (var penOut = new Pen(Color.FromArgb(145, 226, 192, 114), 1.6f))
            g.DrawPath(penOut, pOuter);
        using (var pInner = MakeRoundPath(new RectangleF(14, 14, w - 28, h - 28), 10))
        using (var penIn = new Pen(Color.FromArgb(52, 226, 192, 114), 1f))
            g.DrawPath(penIn, pInner);

        Color cornerGold = Color.FromArgb(190, 238, 206, 130);
        DrawFourPointStar(g, 20, 20, 4.5f, cornerGold);
        DrawFourPointStar(g, w - 20, 20, 4.5f, cornerGold);
        DrawFourPointStar(g, 20, h - 20, 4.5f, cornerGold);
        DrawFourPointStar(g, w - 20, h - 20, 4.5f, cornerGold);
    }

    static void DrawFourPointStar(Graphics g, float cx, float cy, float r, Color c)
    {
        float inner = r * 0.34f;
        var pts = new PointF[]
        {
            new PointF(cx, cy - r), new PointF(cx + inner, cy - inner),
            new PointF(cx + r, cy), new PointF(cx + inner, cy + inner),
            new PointF(cx, cy + r), new PointF(cx - inner, cy + inner),
            new PointF(cx - r, cy), new PointF(cx - inner, cy - inner)
        };
        using (var b = new SolidBrush(c)) g.FillPolygon(b, pts);
    }

    static void DrawGlassPanel(Graphics g, RectangleF r, Color fill, Color border, float rad, bool dashed = false)
    {
        using (var path = MakeRoundPath(r, rad))
        {
            using (var bg = new SolidBrush(fill)) g.FillPath(bg, path);
            using (var pen = new Pen(border, 1.15f))
            {
                if (dashed) pen.DashStyle = DashStyle.Dash;
                g.DrawPath(pen, path);
            }
        }
    }

    static float DrawPill(Graphics g, float x, float y, string text, Font font, Color bgCol, Color borderCol, Color textCol, float h = 22f)
    {
        string safe = SafeCardText(text);
        float tw = g.MeasureString(safe, font).Width;
        float w = tw + 16f;
        var rect = new RectangleF(x, y, w, h);
        DrawGlassPanel(g, rect, bgCol, borderCol, h / 2f);
        using (var br = new SolidBrush(textCol))
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            g.DrawString(safe, font, br, rect, sf);
        return w;
    }

    static void DrawStatBar(Graphics g, float x, float y, float w, string label, int cur, int max, Color barCol, Font f)
    {
        using (var brL = new SolidBrush(Color.FromArgb(215, 228, 248)))
            g.DrawString(label + " " + cur + "/" + max, f, brL, x, y);
        float barY = y + 18f;
        var track = new RectangleF(x, barY, w, 8f);
        DrawGlassPanel(g, track, Color.FromArgb(140, 8, 14, 30), Color.FromArgb(70, 140, 178, 225), 4f);
        float ratio = max > 0 ? Math.Max(0f, Math.Min(1f, (float)cur / max)) : 0f;
        if (ratio > 0f)
        {
            float fw = Math.Max(6f, w * ratio);
            using (var fillPath = MakeRoundPath(new RectangleF(x, barY, fw, 8f), 4f))
            using (var fb = new SolidBrush(barCol))
                g.FillPath(fb, fillPath);
        }
    }

    // ==================== 1. 冒险回合主卡片 PNG ====================

    static void RiskPalette(string level, out Color bg, out Color border, out Color pillBg, out Color pillTx)
    {
        switch (level)
        {
            case "safe":
                bg = Color.FromArgb(162, 16, 44, 48);
                border = Color.FromArgb(135, 96, 224, 174);
                pillBg = Color.FromArgb(180, 18, 64, 52);
                pillTx = Color.FromArgb(174, 250, 214);
                break;
            case "low":
                bg = Color.FromArgb(160, 18, 32, 66);
                border = Color.FromArgb(125, 118, 198, 252);
                pillBg = Color.FromArgb(170, 24, 58, 86);
                pillTx = Color.FromArgb(186, 236, 255);
                break;
            case "high":
                bg = Color.FromArgb(166, 44, 22, 40);
                border = Color.FromArgb(155, 242, 128, 146);
                pillBg = Color.FromArgb(185, 96, 30, 44);
                pillTx = Color.FromArgb(255, 196, 204);
                break;
            case "extreme":
                bg = Color.FromArgb(175, 58, 18, 34);
                border = Color.FromArgb(185, 248, 102, 126);
                pillBg = Color.FromArgb(195, 114, 24, 42);
                pillTx = Color.FromArgb(255, 192, 200);
                break;
            case "bet":
                bg = Color.FromArgb(170, 52, 26, 48);
                border = Color.FromArgb(170, 240, 152, 184);
                pillBg = Color.FromArgb(180, 96, 36, 76);
                pillTx = Color.FromArgb(255, 212, 230);
                break;
            default: // mid
                bg = Color.FromArgb(160, 22, 32, 66);
                border = Color.FromArgb(130, 234, 198, 114);
                pillBg = Color.FromArgb(175, 62, 48, 20);
                pillTx = Color.FromArgb(250, 228, 160);
                break;
        }
    }

    static void QuickActionPalette(string theme, out Color bg, out Color bd, out Color badgeBg, out Color titleCol, out Color subCol)
    {
        switch (theme)
        {
            case "rice":
                bg = Color.FromArgb(182, 54, 34, 18);
                bd = Color.FromArgb(190, 255, 168, 82);
                badgeBg = Color.FromArgb(255, 168, 82);
                titleCol = Color.FromArgb(255, 238, 206);
                subCol = Color.FromArgb(248, 208, 152);
                break;
            case "spark":
                bg = Color.FromArgb(182, 50, 44, 18);
                bd = Color.FromArgb(195, 255, 224, 102);
                badgeBg = Color.FromArgb(255, 224, 102);
                titleCol = Color.FromArgb(255, 246, 200);
                subCol = Color.FromArgb(246, 228, 154);
                break;
            case "stake":
                bg = Color.FromArgb(186, 62, 22, 46);
                bd = Color.FromArgb(205, 255, 120, 180);
                badgeBg = Color.FromArgb(255, 120, 180);
                titleCol = Color.FromArgb(255, 226, 240);
                subCol = Color.FromArgb(250, 184, 214);
                break;
            case "o2":
                bg = Color.FromArgb(180, 18, 44, 62);
                bd = Color.FromArgb(190, 98, 220, 255);
                badgeBg = Color.FromArgb(98, 220, 255);
                titleCol = Color.FromArgb(224, 248, 255);
                subCol = Color.FromArgb(164, 230, 252);
                break;
            case "sand":
                bg = Color.FromArgb(180, 40, 28, 66);
                bd = Color.FromArgb(190, 196, 150, 255);
                badgeBg = Color.FromArgb(196, 150, 255);
                titleCol = Color.FromArgb(242, 230, 255);
                subCol = Color.FromArgb(212, 186, 255);
                break;
            default: // retreat
                bg = Color.FromArgb(180, 18, 52, 46);
                bd = Color.FromArgb(190, 94, 224, 168);
                badgeBg = Color.FromArgb(94, 224, 168);
                titleCol = Color.FromArgb(222, 255, 240);
                subCol = Color.FromArgb(164, 238, 206);
                break;
        }
    }

}
