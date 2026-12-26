using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Lanxi
{
    internal enum GlyphId
    {
        Clock,
        Clear,
        Close,
        Food,
        Eye,
        Play,
        Moon,
        Sun,
        Send,
        Stop,
        Hide,
        Heart,
        Chat,
        Screen
    }

    internal static class UI
    {
        internal static readonly Color Paper = Color.FromArgb(248, 251, 255);
        internal static readonly Color Rim = Color.FromArgb(211, 227, 253);
        internal static readonly Color Ink = Color.FromArgb(30, 41, 59);
        internal static readonly Color Muted = Color.FromArgb(100, 116, 139);
        internal static readonly Color Blue = Color.FromArgb(37, 99, 235);
        internal static readonly Color Sky = Color.FromArgb(230, 242, 255);
        internal static readonly Color Pink = Color.FromArgb(236, 72, 153);
        internal static readonly Color Mint = Color.FromArgb(16, 185, 129);
        internal static readonly Color ToolbarBg = Color.FromArgb(236, 15, 23, 42);
        internal static readonly Color ToolbarRim = Color.FromArgb(160, 147, 197, 253);

        internal static Font Font(float size, bool bold)
        {
            return new Font("Microsoft YaHei UI", Math.Max(8f, size), bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        }

        internal static GraphicsPath Round(float x, float y, float w, float h, float r)
        {
            var p = new GraphicsPath();
            float d = Math.Max(1f, Math.Min(r * 2f, Math.Min(w, h)));
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        internal static void Box(Graphics g, float x, float y, float w, float h, float r, Color fill)
        {
            Box(g, x, y, w, h, r, fill, Color.Transparent);
        }

        internal static void Box(Graphics g, float x, float y, float w, float h, float r, Color fill, Color border)
        {
            if (w <= 0 || h <= 0) return;
            using (var p = Round(x, y, w, h, r))
            {
                if (fill.A > 0)
                {
                    using (var br = new SolidBrush(fill))
                        g.FillPath(br, p);
                }
                if (border.A > 0)
                {
                    using (var pen = new Pen(border, 1.2f))
                        g.DrawPath(pen, p);
                }
            }
        }

        internal static void Text(Graphics g, string text, float x, float y, float w, float h, float size, Color color, bool bold = false, bool center = false)
        {
            if (string.IsNullOrEmpty(text)) return;
            using (var f = Font(size, bold))
            using (var br = new SolidBrush(color))
            using (var fmt = new StringFormat())
            {
                fmt.Alignment = center ? StringAlignment.Center : StringAlignment.Near;
                fmt.LineAlignment = center ? StringAlignment.Center : StringAlignment.Near;
                fmt.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(text, f, br, new RectangleF(x, y, w, h), fmt);
            }
        }

        internal static void DrawHeart(Graphics g, float cx, float cy, float size, Color c)
        {
            var st = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(cx, cy);
            float r = size * 0.45f;
            using (var path = new GraphicsPath())
            {
                path.AddBezier(0, r * 0.6f, -r * 1.4f, -r * 0.4f, -r * 0.7f, -r * 1.35f, 0, -r * 0.4f);
                path.AddBezier(0, -r * 0.4f, r * 0.7f, -r * 1.35f, r * 1.4f, -r * 0.4f, 0, r * 0.6f);
                path.CloseFigure();
                using (var br = new SolidBrush(c))
                    g.FillPath(br, path);
            }
            g.Restore(st);
        }

        internal static void DrawSparkle(Graphics g, float cx, float cy, float size, Color c)
        {
            float r = size * 0.55f;
            float ri = r * 0.28f;
            var pts = new[]
            {
                new PointF(cx, cy - r), new PointF(cx + ri, cy - ri),
                new PointF(cx + r, cy), new PointF(cx + ri, cy + ri),
                new PointF(cx, cy + r), new PointF(cx - ri, cy + ri),
                new PointF(cx - r, cy), new PointF(cx - ri, cy - ri)
            };
            using (var br = new SolidBrush(c))
                g.FillPolygon(br, pts);
        }

        internal static void Glyph(Graphics g, GlyphId id, float cx, float cy, Color c, float sz)
        {
            float r = sz * 0.36f;
            var st = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(c, Math.Max(1.4f, sz * 0.1f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var br = new SolidBrush(c))
            {
                switch (id)
                {
                    case GlyphId.Close:
                        g.DrawLine(pen, cx - r * 0.75f, cy - r * 0.75f, cx + r * 0.75f, cy + r * 0.75f);
                        g.DrawLine(pen, cx + r * 0.75f, cy - r * 0.75f, cx - r * 0.75f, cy + r * 0.75f);
                        break;
                    case GlyphId.Clock:
                        g.DrawEllipse(pen, cx - r, cy - r, r * 2, r * 2);
                        g.DrawLine(pen, cx, cy, cx, cy - r * 0.55f);
                        g.DrawLine(pen, cx, cy, cx + r * 0.45f, cy + r * 0.2f);
                        break;
                    case GlyphId.Clear:
                        g.DrawLine(pen, cx - r * 0.8f, cy - r * 0.55f, cx + r * 0.8f, cy - r * 0.55f);
                        g.DrawRectangle(pen, cx - r * 0.55f, cy - r * 0.55f, r * 1.1f, r * 1.45f);
                        g.DrawLine(pen, cx - r * 0.3f, cy - r * 0.85f, cx + r * 0.3f, cy - r * 0.85f);
                        break;
                    case GlyphId.Food:
                        g.DrawEllipse(pen, cx - r, cy - r * 0.65f, r * 2, r * 1.55f);
                        g.DrawLine(pen, cx - r * 0.35f, cy - r * 0.9f, cx + r * 0.35f, cy - r * 0.9f);
                        break;
                    case GlyphId.Eye:
                    case GlyphId.Screen:
                        g.DrawRectangle(pen, cx - r * 1.05f, cy - r * 0.8f, r * 2.1f, r * 1.35f);
                        g.DrawLine(pen, cx - r * 0.45f, cy + r * 0.9f, cx + r * 0.45f, cy + r * 0.9f);
                        g.FillEllipse(br, cx - r * 0.25f, cy - r * 0.35f, r * 0.5f, r * 0.5f);
                        break;
                    case GlyphId.Play:
                        var tri = new[] { new PointF(cx - r * 0.5f, cy - r * 0.75f), new PointF(cx + r * 0.85f, cy), new PointF(cx - r * 0.5f, cy + r * 0.75f) };
                        g.FillPolygon(br, tri);
                        break;
                    case GlyphId.Moon:
                        g.DrawArc(pen, cx - r * 0.85f, cy - r * 0.85f, r * 1.7f, r * 1.7f, 45, 220);
                        g.DrawArc(pen, cx - r * 0.35f, cy - r * 0.9f, r * 1.35f, r * 1.35f, 70, 175);
                        break;
                    case GlyphId.Sun:
                        g.DrawEllipse(pen, cx - r * 0.5f, cy - r * 0.5f, r, r);
                        for (int k = 0; k < 4; k++)
                        {
                            float ang = k * (float)Math.PI * 0.5f;
                            g.DrawLine(pen, cx + (float)Math.Cos(ang) * r * 0.75f, cy + (float)Math.Sin(ang) * r * 0.75f,
                                cx + (float)Math.Cos(ang) * r * 1.05f, cy + (float)Math.Sin(ang) * r * 1.05f);
                        }
                        break;
                    case GlyphId.Send:
                        var arrow = new[] { new PointF(cx - r * 0.85f, cy - r * 0.75f), new PointF(cx + r * 0.9f, cy), new PointF(cx - r * 0.85f, cy + r * 0.75f), new PointF(cx - r * 0.35f, cy) };
                        g.FillPolygon(br, arrow);
                        break;
                    case GlyphId.Stop:
                        g.FillRectangle(br, cx - r * 0.65f, cy - r * 0.65f, r * 1.3f, r * 1.3f);
                        break;
                    case GlyphId.Hide:
                        g.DrawLine(pen, cx + r * 0.7f, cy - r * 0.65f, cx - r * 0.2f, cy);
                        g.DrawLine(pen, cx - r * 0.2f, cy, cx + r * 0.7f, cy + r * 0.65f);
                        g.DrawLine(pen, cx - r * 0.75f, cy - r * 0.75f, cx - r * 0.75f, cy + r * 0.75f);
                        break;
                    case GlyphId.Heart:
                        DrawHeart(g, cx, cy, sz * 0.72f, c);
                        break;
                    case GlyphId.Chat:
                        g.DrawEllipse(pen, cx - r * 1.0f, cy - r * 0.78f, r * 2.0f, r * 1.45f);
                        g.FillEllipse(br, cx - r * 0.45f, cy - r * 0.1f, r * 0.24f, r * 0.24f);
                        g.FillEllipse(br, cx - r * 0.1f, cy - r * 0.1f, r * 0.24f, r * 0.24f);
                        g.FillEllipse(br, cx + r * 0.25f, cy - r * 0.1f, r * 0.24f, r * 0.24f);
                        break;
                }
            }
            g.Restore(st);
        }
    }
}
