using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Text;
using DSPlugin;

public partial class YuyuShopPlugin
{
    static Color RarityAccent(string rarity)
    {
        if (rarity == "UR") return Color.FromArgb(255, 224, 118);
        if (rarity == "SSR") return Color.FromArgb(250, 206, 108);
        if (rarity == "SR") return Color.FromArgb(190, 152, 255);
        return Color.FromArgb(116, 206, 255);
    }

    static void DrawWhaleTailMini(Graphics g, float cx, float cy, float scale, Color fill, Color outline)
    {
        var pts = new PointF[]
        {
            new PointF(cx, cy + 12f * scale),
            new PointF(cx - 4f * scale, cy + 2f * scale),
            new PointF(cx - 18f * scale, cy - 8f * scale),
            new PointF(cx - 22f * scale, cy - 14f * scale),
            new PointF(cx - 9f * scale, cy - 9f * scale),
            new PointF(cx, cy - 3f * scale),
            new PointF(cx + 9f * scale, cy - 9f * scale),
            new PointF(cx + 22f * scale, cy - 14f * scale),
            new PointF(cx + 18f * scale, cy - 8f * scale),
            new PointF(cx + 4f * scale, cy + 2f * scale)
        };
        using (var path = new GraphicsPath())
        {
            path.AddClosedCurve(pts, 0.35f);
            using (var br = new SolidBrush(fill)) g.FillPath(br, path);
            using (var pen = new Pen(outline, 1.4f)) g.DrawPath(pen, path);
        }
    }

    static void DrawGachaItemArt(Graphics g, RectangleF box, string artKind, int cardId, Color accent, bool miniMode = false)
    {
        float cx = box.X + box.Width / 2f;
        float cy = box.Y + box.Height / 2f;

        // Soft glowing aura behind the artwork
        using (var aura = new GraphicsPath())
        {
            float ar = Math.Min(box.Width, box.Height) * 0.44f;
            aura.AddEllipse(cx - ar, cy - ar, ar * 2f, ar * 2f);
            using (var pgb = new PathGradientBrush(aura))
            {
                pgb.CenterColor = Color.FromArgb(90, accent.R, accent.G, accent.B);
                pgb.SurroundColors = new[] { Color.FromArgb(0, accent.R, accent.G, accent.B) };
                g.FillPath(pgb, aura);
            }
        }

        if (artKind == "polaroid")
        {
            float pw = box.Width * (miniMode ? 0.78f : 0.78f);
            float ph = box.Height * (miniMode ? 0.86f : 0.86f);
            float px = cx - pw / 2f;
            float py = cy - ph / 2f;

            var oldTr = g.Transform;
            g.TranslateTransform(cx, cy);
            g.RotateTransform(-2.2f);
            var localOuter = new RectangleF(-pw / 2f, -ph / 2f, pw, ph);
            DrawGlassPanel(g, localOuter, Color.FromArgb(245, 244, 248, 255), Color.FromArgb(220, accent.R, accent.G, accent.B), miniMode ? 6f : 9f);

            float margin = miniMode ? 5f : 10f;
            float botMargin = miniMode ? 12f : 26f;
            var photo = new RectangleF(localOuter.X + margin, localOuter.Y + margin, localOuter.Width - margin * 2f, localOuter.Height - margin - botMargin);
            using (var pBg = new LinearGradientBrush(photo, Color.FromArgb(14, 26, 58), Color.FromArgb(30, 42, 86), 65f))
                g.FillRectangle(pBg, photo);
            using (var pPen = new Pen(Color.FromArgb(150, accent.R, accent.G, accent.B), 1f))
                g.DrawRectangle(pPen, photo.X, photo.Y, photo.Width, photo.Height);

            float icx = photo.X + photo.Width / 2f;
            float icy = photo.Y + photo.Height / 2f;
            float sc = Math.Min(photo.Width, photo.Height) / 100f;

            // Draw distinct scene artwork per cardId (0..11)
            switch (Math.Max(0, cardId) % 12)
            {
                case 0: // 浅滩捧饭团 - rice bowl + chopsticks
                    using (var bowlBr = new SolidBrush(Color.FromArgb(230, 242, 255)))
                    using (var rimPen = new Pen(accent, 2f * sc))
                    {
                        g.FillPie(bowlBr, icx - 24f * sc, icy - 4f * sc, 48f * sc, 36f * sc, 0, 180);
                        g.DrawArc(rimPen, icx - 24f * sc, icy - 4f * sc, 48f * sc, 36f * sc, 0, 180);
                    }
                    using (var riceBr = new SolidBrush(Color.White))
                        g.FillEllipse(riceBr, icx - 20f * sc, icy - 14f * sc, 40f * sc, 20f * sc);
                    using (var stPen = new Pen(Color.FromArgb(200, 255, 255, 255), 1.6f * sc))
                    {
                        g.DrawArc(stPen, icx - 10f * sc, icy - 34f * sc, 10f * sc, 16f * sc, 220, 130);
                        g.DrawArc(stPen, icx + 2f * sc, icy - 36f * sc, 10f * sc, 18f * sc, 210, 130);
                    }
                    break;
                case 1: // 午后晃尾巴 - sunbeams + whale tail
                    using (var sunBr = new SolidBrush(Color.FromArgb(150, 255, 226, 128)))
                        g.FillEllipse(sunBr, icx - 28f * sc, icy - 34f * sc, 26f * sc, 26f * sc);
                    DrawWhaleTailMini(g, icx + 4f * sc, icy + 8f * sc, 1.1f * sc, Color.FromArgb(72, 164, 246), Color.FromArgb(196, 236, 255));
                    break;
                case 2: // 键盘偷打盹 - glowing keycaps + crescent
                    using (var keyBr = new SolidBrush(Color.FromArgb(180, 38, 62, 112)))
                    using (var keyPen = new Pen(accent, 1.4f * sc))
                    {
                        for (int ki = -1; ki <= 1; ki++)
                        {
                            var kr = new RectangleF(icx + ki * 18f * sc - 7f * sc, icy + 6f * sc, 14f * sc, 14f * sc);
                            g.FillRectangle(keyBr, kr);
                            g.DrawRectangle(keyPen, kr.X, kr.Y, kr.Width, kr.Height);
                        }
                    }
                    using (var mBr = new SolidBrush(Color.FromArgb(250, 228, 138)))
                        g.FillEllipse(mBr, icx - 12f * sc, icy - 30f * sc, 22f * sc, 22f * sc);
                    using (var cutBr = new SolidBrush(Color.FromArgb(22, 34, 72)))
                        g.FillEllipse(cutBr, icx - 4f * sc, icy - 33f * sc, 20f * sc, 20f * sc);
                    break;
                case 3: // 泡泡汽水摊 - cup + straw + bubbles
                    using (var cupBr = new SolidBrush(Color.FromArgb(150, 96, 222, 238)))
                    using (var cupPen = new Pen(Color.FromArgb(220, 242, 255), 1.6f * sc))
                    {
                        PointF[] cup = { new PointF(icx - 14f * sc, icy - 10f * sc), new PointF(icx + 14f * sc, icy - 10f * sc),
                                         new PointF(icx + 10f * sc, icy + 24f * sc), new PointF(icx - 10f * sc, icy + 24f * sc) };
                        g.FillPolygon(cupBr, cup);
                        g.DrawPolygon(cupPen, cup);
                        g.DrawLine(cupPen, icx + 3f * sc, icy - 8f * sc, icx + 14f * sc, icy - 28f * sc);
                    }
                    DrawFourPointStar(g, icx - 14f * sc, icy - 22f * sc, 4f * sc, accent);
                    DrawFourPointStar(g, icx + 16f * sc, icy - 6f * sc, 3.5f * sc, Color.White);
                    break;
                case 4: // 雨夜听海螺 - spiral conch + rain streaks
                    using (var cBr = new SolidBrush(Color.FromArgb(190, 250, 212, 168)))
                    using (var cPen = new Pen(accent, 1.6f * sc))
                    {
                        g.FillEllipse(cBr, icx - 18f * sc, icy - 12f * sc, 36f * sc, 26f * sc);
                        g.DrawEllipse(cPen, icx - 18f * sc, icy - 12f * sc, 36f * sc, 26f * sc);
                        g.DrawArc(cPen, icx - 8f * sc, icy - 6f * sc, 16f * sc, 14f * sc, 0, 270);
                    }
                    using (var rPen = new Pen(Color.FromArgb(140, 174, 224, 255), 1.2f * sc))
                    {
                        g.DrawLine(rPen, icx - 24f * sc, icy - 30f * sc, icx - 28f * sc, icy - 14f * sc);
                        g.DrawLine(rPen, icx + 20f * sc, icy - 32f * sc, icx + 16f * sc, icy - 16f * sc);
                    }
                    break;
                case 5: // 星穹提灯夜巡 - glowing lantern
                    using (var lPen = new Pen(Color.FromArgb(248, 220, 138), 1.8f * sc))
                    using (var lBr = new SolidBrush(Color.FromArgb(175, 114, 224, 255)))
                    {
                        g.DrawEllipse(lPen, icx - 8f * sc, icy - 32f * sc, 16f * sc, 12f * sc);
                        g.FillRectangle(lBr, icx - 14f * sc, icy - 18f * sc, 28f * sc, 34f * sc);
                        g.DrawRectangle(lPen, icx - 14f * sc, icy - 18f * sc, 28f * sc, 34f * sc);
                        g.DrawLine(lPen, icx - 18f * sc, icy + 16f * sc, icx + 18f * sc, icy + 16f * sc);
                    }
                    DrawFourPointStar(g, icx, icy - 1f * sc, 8f * sc, Color.White);
                    break;
                case 6: // 沉船黑市牌圣 - twin chips + star
                    using (var ch1 = new SolidBrush(Color.FromArgb(220, 246, 198, 96)))
                    using (var ch2 = new SolidBrush(Color.FromArgb(215, 164, 98, 232)))
                    using (var penW = new Pen(Color.White, 1.5f * sc))
                    {
                        g.FillEllipse(ch2, icx - 8f * sc, icy - 14f * sc, 30f * sc, 30f * sc);
                        g.DrawEllipse(penW, icx - 8f * sc, icy - 14f * sc, 30f * sc, 30f * sc);
                        g.FillEllipse(ch1, icx - 22f * sc, icy - 4f * sc, 30f * sc, 30f * sc);
                        g.DrawEllipse(penW, icx - 22f * sc, icy - 4f * sc, 30f * sc, 30f * sc);
                    }
                    DrawFourPointStar(g, icx - 7f * sc, icy + 11f * sc, 6f * sc, Color.FromArgb(62, 42, 16));
                    break;
                case 7: // 珊瑚礁音乐会 - glowing jellyfish + musical note
                    using (var jBr = new SolidBrush(Color.FromArgb(180, 122, 238, 224)))
                    using (var jPen = new Pen(Color.FromArgb(220, 194, 255, 246), 1.6f * sc))
                    {
                        g.FillPie(jBr, icx - 18f * sc, icy - 20f * sc, 36f * sc, 30f * sc, 180, 180);
                        g.DrawLine(jPen, icx - 10f * sc, icy - 4f * sc, icx - 12f * sc, icy + 22f * sc);
                        g.DrawLine(jPen, icx, icy - 4f * sc, icx + 2f * sc, icy + 25f * sc);
                        g.DrawLine(jPen, icx + 10f * sc, icy - 4f * sc, icx + 14f * sc, icy + 20f * sc);
                    }
                    DrawFourPointStar(g, icx + 20f * sc, icy - 20f * sc, 5f * sc, accent);
                    break;
                case 8: // 凌晨三点热可可 - cocoa mug + moon
                    using (var mBr = new SolidBrush(Color.FromArgb(236, 152, 186)))
                    using (var mPen = new Pen(Color.FromArgb(255, 226, 236), 1.8f * sc))
                    {
                        g.FillRectangle(mBr, icx - 16f * sc, icy - 4f * sc, 28f * sc, 26f * sc);
                        g.DrawRectangle(mPen, icx - 16f * sc, icy - 4f * sc, 28f * sc, 26f * sc);
                        g.DrawArc(mPen, icx + 8f * sc, icy + 1f * sc, 12f * sc, 14f * sc, -90, 180);
                    }
                    DrawFourPointStar(g, icx - 2f * sc, icy - 20f * sc, 6f * sc, Color.FromArgb(255, 232, 164));
                    break;
                case 9: // 深渊星海女皇 - crown + wave
                    using (var crBr = new SolidBrush(Color.FromArgb(255, 218, 108)))
                    using (var crPen = new Pen(Color.White, 1.5f * sc))
                    {
                        PointF[] cr = { new PointF(icx - 22f * sc, icy + 8f * sc), new PointF(icx - 24f * sc, icy - 14f * sc),
                                        new PointF(icx - 10f * sc, icy - 2f * sc), new PointF(icx, icy - 20f * sc),
                                        new PointF(icx + 10f * sc, icy - 2f * sc), new PointF(icx + 24f * sc, icy - 14f * sc),
                                        new PointF(icx + 22f * sc, icy + 8f * sc) };
                        g.FillPolygon(crBr, cr);
                        g.DrawPolygon(crPen, cr);
                    }
                    DrawFourPointStar(g, icx, icy - 28f * sc, 5.5f * sc, Color.White);
                    break;
                case 10: // 极光鲸歌礼赞 - aurora ribbon + whale tail
                    using (var auPen = new Pen(Color.FromArgb(190, 118, 250, 214), 3.4f * sc))
                    using (var auPen2 = new Pen(Color.FromArgb(170, 250, 216, 128), 2.2f * sc))
                    {
                        g.DrawBezier(auPen, icx - 28f * sc, icy - 18f * sc, icx - 8f * sc, icy - 36f * sc, icx + 8f * sc, icy - 4f * sc, icx + 28f * sc, icy - 24f * sc);
                        g.DrawBezier(auPen2, icx - 26f * sc, icy - 12f * sc, icx - 6f * sc, icy - 28f * sc, icx + 10f * sc, icy, icx + 26f * sc, icy - 16f * sc);
                    }
                    DrawWhaleTailMini(g, icx, icy + 12f * sc, 1.15f * sc, Color.FromArgb(98, 178, 255), Color.FromArgb(255, 232, 168));
                    break;
                default: // 蓝汐的秘密约章 - starry wax-sealed letter
                    using (var envBr = new SolidBrush(Color.FromArgb(240, 246, 255)))
                    using (var envPen = new Pen(accent, 1.8f * sc))
                    {
                        var er = new RectangleF(icx - 22f * sc, icy - 14f * sc, 44f * sc, 30f * sc);
                        g.FillRectangle(envBr, er);
                        g.DrawRectangle(envPen, er.X, er.Y, er.Width, er.Height);
                        g.DrawLine(envPen, er.X, er.Y, icx, icy + 4f * sc);
                        g.DrawLine(envPen, er.Right, er.Y, icx, icy + 4f * sc);
                    }
                    using (var sealBr = new SolidBrush(Color.FromArgb(236, 98, 134)))
                        g.FillEllipse(sealBr, icx - 7f * sc, icy - 1f * sc, 14f * sc, 14f * sc);
                    DrawFourPointStar(g, icx, icy + 6f * sc, 4.5f * sc, Color.FromArgb(255, 236, 152));
                    break;
            }
            if (!miniMode)
                DrawFourPointStar(g, localOuter.Right - 14f, localOuter.Bottom - 13f, 5f, accent);
            g.Transform = oldTr;
            return;
        }

        float k = Math.Min(box.Width, box.Height) / 140f;
        if (artKind == "charm")
        {
            // Ornate Omikuji / Lucky Charm talisman
            var tagRect = new RectangleF(cx - 26f * k, cy - 42f * k, 52f * k, 78f * k);
            using (var bg = new LinearGradientBrush(tagRect, Color.FromArgb(245, 198, 44, 66), Color.FromArgb(245, 138, 22, 48), 90f))
            using (var path = MakeRoundPath(tagRect, 8f * k))
            {
                g.FillPath(bg, path);
                using (var penG = new Pen(Color.FromArgb(255, 224, 126), Math.Max(1.6f, 2.2f * k)))
                    g.DrawPath(penG, path);
            }
            using (var innerPen = new Pen(Color.FromArgb(180, 255, 224, 146), Math.Max(1f, 1.2f * k)))
                g.DrawRectangle(innerPen, tagRect.X + 5f * k, tagRect.Y + 6f * k, tagRect.Width - 10f * k, tagRect.Height - 12f * k);
            DrawWhaleTailMini(g, cx, cy - 6f * k, 0.9f * k, Color.FromArgb(255, 224, 122), Color.FromArgb(255, 248, 210));
            DrawFourPointStar(g, cx, cy + 18f * k, 7f * k, Color.FromArgb(255, 238, 168));
            using (var tPen = new Pen(Color.FromArgb(255, 214, 108), Math.Max(1.5f, 2f * k)))
            {
                g.DrawEllipse(tPen, cx - 5f * k, tagRect.Y - 9f * k, 10f * k, 10f * k);
                g.DrawLine(tPen, cx, tagRect.Bottom, cx, tagRect.Bottom + 14f * k);
                g.DrawLine(tPen, cx, tagRect.Bottom, cx - 6f * k, tagRect.Bottom + 12f * k);
                g.DrawLine(tPen, cx, tagRect.Bottom, cx + 6f * k, tagRect.Bottom + 12f * k);
            }
            return;
        }
        if (artKind == "o2")
        {
            // Oxygen cylinder with brass gauge & bubbles
            var tank = new RectangleF(cx - 18f * k, cy - 22f * k, 36f * k, 64f * k);
            using (var path = MakeRoundPath(tank, 14f * k))
            using (var br = new LinearGradientBrush(tank, Color.FromArgb(98, 228, 255), Color.FromArgb(28, 118, 178), 0f))
            {
                g.FillPath(br, path);
                using (var pen = new Pen(Color.FromArgb(210, 244, 255), Math.Max(1.4f, 1.8f * k)))
                    g.DrawPath(pen, path);
            }
            using (var neck = new SolidBrush(Color.FromArgb(246, 206, 114)))
            {
                g.FillRectangle(neck, cx - 6f * k, cy - 36f * k, 12f * k, 16f * k);
                g.FillRectangle(neck, cx - 12f * k, cy - 40f * k, 24f * k, 5f * k);
            }
            using (var gaugeBr = new SolidBrush(Color.FromArgb(236, 246, 255)))
            using (var gaugePen = new Pen(Color.FromArgb(246, 206, 114), Math.Max(1.2f, 1.6f * k)))
            {
                g.FillEllipse(gaugeBr, cx + 8f * k, cy - 38f * k, 16f * k, 16f * k);
                g.DrawEllipse(gaugePen, cx + 8f * k, cy - 38f * k, 16f * k, 16f * k);
            }
            using (var bPen = new Pen(Color.FromArgb(190, 172, 244, 255), Math.Max(1.2f, 1.4f * k)))
            {
                g.DrawEllipse(bPen, cx - 30f * k, cy - 18f * k, 8f * k, 8f * k);
                g.DrawEllipse(bPen, cx - 26f * k, cy - 34f * k, 6f * k, 6f * k);
                g.DrawEllipse(bPen, cx + 22f * k, cy + 4f * k, 9f * k, 9f * k);
            }
            return;
        }
        if (artKind == "sand")
        {
            // Corked star-sand bottle glowing with four-point stars
            var jar = new RectangleF(cx - 22f * k, cy - 14f * k, 44f * k, 52f * k);
            using (var path = MakeRoundPath(jar, 14f * k))
            using (var glassBr = new LinearGradientBrush(jar, Color.FromArgb(145, 76, 86, 178), Color.FromArgb(195, 134, 96, 224), 90f))
            {
                g.FillPath(glassBr, path);
                using (var pen = new Pen(Color.FromArgb(212, 224, 255), Math.Max(1.4f, 1.8f * k)))
                    g.DrawPath(pen, path);
            }
            using (var corkBr = new SolidBrush(Color.FromArgb(212, 158, 96)))
                g.FillRectangle(corkBr, cx - 9f * k, cy - 32f * k, 18f * k, 14f * k);
            using (var neckPen = new Pen(Color.FromArgb(218, 232, 255), Math.Max(1.4f, 1.8f * k)))
                g.DrawRectangle(neckPen, cx - 11f * k, cy - 22f * k, 22f * k, 8f * k);
            using (var sandBr = new SolidBrush(Color.FromArgb(215, 255, 222, 128)))
                g.FillPie(sandBr, jar.X + 4f * k, jar.Y + 14f * k, jar.Width - 8f * k, jar.Height - 18f * k, 0, 180);
            DrawFourPointStar(g, cx - 6f * k, cy + 10f * k, 6f * k, Color.FromArgb(255, 242, 168));
            DrawFourPointStar(g, cx + 8f * k, cy + 2f * k, 4.5f * k, Color.White);
            DrawFourPointStar(g, cx, cy + 24f * k, 5f * k, Color.FromArgb(255, 226, 134));
            return;
        }
        if (artKind == "rice")
        {
            // Plump triangular onigiri wrapped in nori band
            PointF[] tri =
            {
                new PointF(cx, cy - 30f * k),
                new PointF(cx - 32f * k, cy + 26f * k),
                new PointF(cx + 32f * k, cy + 26f * k)
            };
            using (var path = new GraphicsPath())
            {
                path.AddClosedCurve(tri, 0.32f);
                using (var riceBr = new SolidBrush(Color.FromArgb(250, 252, 255)))
                    g.FillPath(riceBr, path);
                using (var rimPen = new Pen(Color.FromArgb(210, 230, 250), Math.Max(1.4f, 1.8f * k)))
                    g.DrawPath(rimPen, path);
            }
            var nori = new RectangleF(cx - 14f * k, cy + 2f * k, 28f * k, 26f * k);
            using (var nPath = MakeRoundPath(nori, 5f * k))
            using (var noriBr = new SolidBrush(Color.FromArgb(240, 24, 42, 62)))
            {
                g.FillPath(noriBr, nPath);
                using (var nPen = new Pen(Color.FromArgb(132, 206, 232), Math.Max(1f, 1.3f * k)))
                    g.DrawPath(nPen, nPath);
            }
            using (var stPen = new Pen(Color.FromArgb(170, 255, 246, 212), Math.Max(1.3f, 1.6f * k)))
            {
                g.DrawArc(stPen, cx - 14f * k, cy - 46f * k, 12f * k, 14f * k, 210, 140);
                g.DrawArc(stPen, cx + 2f * k, cy - 48f * k, 12f * k, 16f * k, 210, 140);
            }
            return;
        }
        if (artKind == "jackpot")
        {
            // Golden star chest + crown rays
            var chest = new RectangleF(cx - 32f * k, cy - 8f * k, 64f * k, 38f * k);
            using (var cPath = MakeRoundPath(chest, 8f * k))
            using (var cBr = new LinearGradientBrush(chest, Color.FromArgb(248, 198, 76), Color.FromArgb(182, 108, 28), 90f))
            {
                g.FillPath(cBr, cPath);
                using (var cPen = new Pen(Color.FromArgb(255, 242, 168), Math.Max(1.6f, 2f * k)))
                    g.DrawPath(cPen, cPath);
            }
            var lid = new RectangleF(cx - 34f * k, cy - 26f * k, 68f * k, 22f * k);
            using (var lPath = MakeRoundPath(lid, 8f * k))
            using (var lBr = new LinearGradientBrush(lid, Color.FromArgb(255, 226, 118), Color.FromArgb(214, 138, 42), 90f))
            {
                g.FillPath(lBr, lPath);
                using (var lPen = new Pen(Color.FromArgb(255, 246, 192), Math.Max(1.4f, 1.8f * k)))
                    g.DrawPath(lPen, lPath);
            }
            using (var lockBr = new SolidBrush(Color.FromArgb(255, 246, 178)))
                g.FillEllipse(lockBr, cx - 7f * k, cy - 11f * k, 14f * k, 14f * k);
            DrawFourPointStar(g, cx, cy - 38f * k, 12f * k, Color.FromArgb(255, 244, 168));
            DrawFourPointStar(g, cx - 28f * k, cy - 32f * k, 6.5f * k, Color.White);
            DrawFourPointStar(g, cx + 28f * k, cy - 30f * k, 6.5f * k, Color.FromArgb(255, 228, 134));
            return;
        }

        // Default: "coins" — tidal coin pouch + golden star coins
        var pouch = new RectangleF(cx - 24f * k, cy - 14f * k, 48f * k, 46f * k);
        using (var pPath = MakeRoundPath(pouch, 18f * k))
        using (var pBr = new LinearGradientBrush(pouch, Color.FromArgb(52, 92, 164), Color.FromArgb(24, 42, 94), 90f))
        {
            g.FillPath(pBr, pPath);
            using (var pPen = new Pen(Color.FromArgb(148, 212, 255), Math.Max(1.5f, 1.8f * k)))
                g.DrawPath(pPen, pPath);
        }
        using (var tiePen = new Pen(Color.FromArgb(248, 214, 114), Math.Max(2f, 2.6f * k)))
            g.DrawLine(tiePen, cx - 12f * k, cy - 15f * k, cx + 12f * k, cy - 15f * k);
        using (var coinBr = new SolidBrush(Color.FromArgb(250, 214, 102)))
        using (var coinPen = new Pen(Color.FromArgb(255, 244, 188), Math.Max(1.2f, 1.5f * k)))
        {
            g.FillEllipse(coinBr, cx - 18f * k, cy - 34f * k, 20f * k, 20f * k);
            g.DrawEllipse(coinPen, cx - 18f * k, cy - 34f * k, 20f * k, 20f * k);
            g.FillEllipse(coinBr, cx + 2f * k, cy - 30f * k, 18f * k, 18f * k);
            g.DrawEllipse(coinPen, cx + 2f * k, cy - 30f * k, 18f * k, 18f * k);
        }
        DrawFourPointStar(g, cx, cy + 8f * k, 9f * k, Color.FromArgb(250, 222, 132));
    }

    // ==================== 9. /抽奖 单抽星海结果卡 PNG ====================

}
