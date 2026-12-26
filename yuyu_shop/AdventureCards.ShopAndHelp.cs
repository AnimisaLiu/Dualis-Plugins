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
    public static byte[] RenderShopCardPng(string playerName, long coins, string coinName, string prefix,
        List<Tuple<string, string, string, string>> items)
    {
        const int W = 660;
        int H = 132 + items.Count * 58;
        using (var bmp = NewCardBitmap(W, H))
        {
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            DrawConstellationBackdrop(g, W, H, 2, Color.FromArgb(84, 226, 212));

            using (var fTitle = CardFont(13.5f, FontStyle.Bold))
            using (var fSub = CardFont(9.5f, FontStyle.Bold))
            using (var fSmall = CardFont(8.8f, FontStyle.Regular))
            using (var fBadge = CardFont(8.6f, FontStyle.Bold))
            {
                string balTxt = SafeCardText(playerName) + " · 余额 " + coins + " " + SafeCardText(coinName);
                float bW = g.MeasureString(balTxt, fBadge).Width + 18f;
                using (var brT = new SolidBrush(Color.FromArgb(248, 224, 152)))
                    DrawClippedLine(g, "✦ 鱼鱼星海小卖部", fTitle, brT, new RectangleF(28, 22, W - 56 - bW - 10f, 26));
                DrawPill(g, W - 28 - bW, 24, balTxt, fBadge,
                    Color.FromArgb(170, 50, 38, 16), Color.FromArgb(170, 238, 198, 108), Color.FromArgb(250, 226, 152), 22f);

                using (var brHint = new SolidBrush(Color.FromArgb(180, 208, 244)))
                    DrawClippedLine(g, "指令前缀：" + prefix + "   ·   " + prefix + "卡册 看拍立得   ·   " + prefix + "牌面 看塔罗   ·   " + prefix + "行囊 看道具", fSmall, brHint, new RectangleF(28, 53, W - 56, 20));

                float cy = 84f;
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    DrawGlassPanel(g, new RectangleF(28, cy, W - 56, 50),
                        Color.FromArgb(160, 16, 26, 56), Color.FromArgb(90, 120, 174, 232), 9f);

                    float priceW = g.MeasureString(SafeCardText(it.Item2), fBadge).Width + 18f;
                    float statusW = !string.IsNullOrEmpty(it.Item3) ? (g.MeasureString(SafeCardText(it.Item3), fBadge).Width + 16f) : 0f;
                    float pillsLeft = W - 40 - priceW - (statusW > 0f ? (8f + statusW) : 0f);
                    float textW = Math.Max(140f, pillsLeft - 52f);

                    using (var brN = new SolidBrush(Color.FromArgb(248, 228, 162)))
                        DrawClippedLine(g, it.Item1, fSub, brN, new RectangleF(42, cy + 5, textW, 20));
                    using (var brD = new SolidBrush(Color.FromArgb(204, 222, 248)))
                        DrawClippedLine(g, it.Item4, fSmall, brD, new RectangleF(42, cy + 26, textW, 19));

                    DrawPill(g, W - 40 - priceW, cy + 14,
                        it.Item2, fBadge, Color.FromArgb(165, 24, 52, 76), Color.FromArgb(130, 118, 214, 246), Color.FromArgb(196, 242, 255), 22f);
                    if (statusW > 0f)
                    {
                        DrawPill(g, pillsLeft, cy + 14, it.Item3, fBadge,
                            Color.FromArgb(160, 24, 34, 66), Color.FromArgb(110, 168, 198, 236), Color.FromArgb(218, 232, 250), 22f);
                    }
                    cy += 58f;
                }
            }
        }
        using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); return ms.ToArray(); }
        }
    }

    // ==================== 5. /排行 & /投喂榜 星座榜单卡 PNG ====================

    public static byte[] RenderRankCardPng(string title, string subtitle, bool byFeed, string coinName,
        List<Tuple<string, long, string>> rows)
    {
        const int W = 660;
        int showCount = Math.Max(1, rows.Count);
        int H = 104 + showCount * 42;
        using (var bmp = NewCardBitmap(W, H))
        {
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            DrawConstellationBackdrop(g, W, H, byFeed ? 3 : 0, byFeed ? Color.FromArgb(245, 142, 184) : Color.FromArgb(238, 198, 108));

            using (var fTitle = CardFont(13.5f, FontStyle.Bold))
            using (var fRow = CardFont(10f, FontStyle.Bold))
            using (var fSmall = CardFont(8.8f, FontStyle.Regular))
            using (var fBadge = CardFont(8.5f, FontStyle.Bold))
            using (var sfC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                using (var brT = new SolidBrush(Color.FromArgb(248, 224, 152)))
                    DrawClippedLine(g, "✦ " + title, fTitle, brT, new RectangleF(28, 22, W - 56, 26));
                using (var brS = new SolidBrush(Color.FromArgb(182, 208, 242)))
                    DrawClippedLine(g, subtitle, fSmall, brS, new RectangleF(28, 50, W - 56, 20));

                float cy = 80f;
                for (int i = 0; i < rows.Count; i++)
                {
                    var r = rows[i];
                    bool top3 = i < 3;
                    Color rBd = i == 0 ? Color.FromArgb(190, 248, 206, 102)
                        : (i == 1 ? Color.FromArgb(165, 194, 214, 238)
                        : (i == 2 ? Color.FromArgb(165, 226, 158, 108) : Color.FromArgb(75, 120, 166, 222)));
                    DrawGlassPanel(g, new RectangleF(28, cy, W - 56, 35),
                        top3 ? Color.FromArgb(172, 22, 32, 68) : Color.FromArgb(145, 14, 22, 48), rBd, 8f);

                    var numRect = new RectangleF(36, cy + 6.5f, 22, 22);
                    using (var nb = new SolidBrush(top3 ? rBd : Color.FromArgb(120, 74, 104, 154)))
                        g.FillEllipse(nb, numRect);
                    using (var nt = new SolidBrush(top3 ? Color.FromArgb(14, 20, 42) : Color.White))
                        g.DrawString((i + 1).ToString(CultureInfo.InvariantCulture), fBadge, nt, numRect, sfC);

                    string valStr = r.Item2.ToString("N0") + (byFeed ? " 碗白饭" : (" " + SafeCardText(coinName)));
                    float vw = g.MeasureString(valStr, fBadge).Width + 16f;
                    float pillX = W - 38 - vw;

                    float subW = 132f;
                    float subX = Math.Max(220f, pillX - subW - 10f);
                    float nameW = Math.Max(120f, subX - 72f);

                    using (var brNm = new SolidBrush(Color.FromArgb(236, 242, 255)))
                        DrawClippedLine(g, r.Item1, fRow, brNm, new RectangleF(66, cy + 3, nameW, 29));

                    using (var brSub = new SolidBrush(Color.FromArgb(170, 198, 234)))
                        DrawClippedLine(g, r.Item3, fSmall, brSub, new RectangleF(subX, cy + 3, subW, 29));

                    DrawPill(g, pillX, cy + 6.5f, valStr, fBadge,
                        Color.FromArgb(170, 44, 34, 18), Color.FromArgb(145, 232, 196, 114), Color.FromArgb(250, 228, 152), 22f);

                    cy += 42f;
                }
            }
        }
        using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); return ms.ToArray(); }
        }
    }

    // ==================== 6. /help 星座手册卡 PNG ====================

    public static byte[] RenderHelpCardPng(string title, string subtitle, string prefix,
        List<Tuple<string, List<Tuple<string, string>>>> sections)
    {
        const int W = 680;
        const int padX = 28;
        int innerW = W - padX * 2;
        const float cmdW = 192f;
        int descW = (int)(innerW - 32f - cmdW);

        using (var fTitle = CardFont(13.5f, FontStyle.Bold))
        using (var fSec = CardFont(10.2f, FontStyle.Bold))
        using (var fCmd = CardFont(9.2f, FontStyle.Bold))
        using (var fSmall = CardFont(8.8f, FontStyle.Regular))
        using (var fBadge = CardFont(8.5f, FontStyle.Bold))
        using (var measBmp = NewCardBitmap(1, 1))
        using (var mg = Graphics.FromImage(measBmp))
        {
            mg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            float y = 24f + 28f;
            float subH = !string.IsNullOrWhiteSpace(subtitle)
                ? MeasureWrappedHeight(mg, subtitle, fSmall, innerW) : 0f;
            if (subH > 0f) y += subH + 12f;

            var secHeights = new List<float>();
            var rowHeights = new List<List<float>>();
            for (int si = 0; si < sections.Count; si++)
            {
                var sec = sections[si];
                var rhs = new List<float>();
                float sh = 34f;
                for (int ri = 0; ri < sec.Item2.Count; ri++)
                {
                    float rh = Math.Max(22f, MeasureWrappedHeight(mg, sec.Item2[ri].Item2, fSmall, descW) + 6f);
                    rhs.Add(rh);
                    sh += rh + (ri < sec.Item2.Count - 1 ? 6f : 2f);
                }
                sh += 10f;
                secHeights.Add(sh);
                rowHeights.Add(rhs);
                y += sh + 11f;
            }
            y += 14f;

            int H = Math.Max(220, (int)Math.Ceiling(y));
            using (var bmp = NewCardBitmap(W, H))
            {
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                DrawConstellationBackdrop(g, W, H, 1, Color.FromArgb(108, 186, 255));

                string pfPill = "指令前缀：" + prefix;
                float pfW = g.MeasureString(SafeCardText(pfPill), fBadge).Width + 18f;
                using (var brT = new SolidBrush(Color.FromArgb(248, 224, 152)))
                    DrawClippedLine(g, "✦ " + title, fTitle, brT, new RectangleF(padX, 22, innerW - pfW - 10f, 26));
                DrawPill(g, W - padX - pfW, 24, pfPill, fBadge,
                    Color.FromArgb(170, 26, 44, 86), Color.FromArgb(150, 232, 196, 114), Color.FromArgb(248, 226, 160), 22f);

                float cy = 54f;
                if (subH > 0f)
                {
                    using (var brS = new SolidBrush(Color.FromArgb(190, 216, 248)))
                        g.DrawString(SafeCardText(subtitle), fSmall, brS, new RectangleF(padX, cy, innerW, subH + 2f));
                    cy += subH + 12f;
                }

                for (int si = 0; si < sections.Count; si++)
                {
                    var sec = sections[si];
                    float sh = secHeights[si];
                    bool isOwnerSec = sec.Item1.IndexOf("主人", StringComparison.Ordinal) >= 0;
                    bool isAdvSec = sec.Item1.IndexOf("冒险", StringComparison.Ordinal) >= 0;
                    Color panelBg = isOwnerSec ? Color.FromArgb(164, 42, 22, 48) : (isAdvSec ? Color.FromArgb(162, 16, 28, 62) : Color.FromArgb(158, 14, 24, 54));
                    Color panelBd = isOwnerSec ? Color.FromArgb(150, 240, 152, 184) : (isAdvSec ? Color.FromArgb(130, 96, 214, 212) : Color.FromArgb(95, 118, 174, 232));
                    Color secCol = isOwnerSec ? Color.FromArgb(255, 206, 224) : (isAdvSec ? Color.FromArgb(148, 238, 226) : Color.FromArgb(248, 224, 148));

                    DrawGlassPanel(g, new RectangleF(padX, cy, innerW, sh), panelBg, panelBd, 10f);
                    using (var brSec = new SolidBrush(secCol))
                        DrawClippedLine(g, sec.Item1, fSec, brSec, new RectangleF(padX + 14f, cy + 8f, innerW - 28f, 22f));

                    float ry = cy + 34f;
                    var rhs = rowHeights[si];
                    for (int ri = 0; ri < sec.Item2.Count; ri++)
                    {
                        var row = sec.Item2[ri];
                        float rh = rhs[ri];
                        using (var brCmd = new SolidBrush(isAdvSec ? Color.FromArgb(170, 244, 234) : Color.FromArgb(156, 224, 255)))
                            DrawClippedLine(g, row.Item1, fCmd, brCmd, new RectangleF(padX + 14f, ry + 1f, cmdW, 20f));
                        using (var brDesc = new SolidBrush(Color.FromArgb(224, 236, 252)))
                            g.DrawString(SafeCardText(row.Item2), fSmall, brDesc, new RectangleF(padX + 14f + cmdW + 8f, ry + 1f, descW, rh + 2f));
                        if (ri < sec.Item2.Count - 1)
                        {
                            using (var penDiv = new Pen(Color.FromArgb(36, 160, 204, 248), 1f))
                                g.DrawLine(penDiv, padX + 14f, ry + rh + 2.5f, W - padX - 14f, ry + rh + 2.5f);
                            ry += rh + 6f;
                        }
                        else
                        {
                            ry += rh + 2f;
                        }
                    }
                    cy += sh + 11f;
                }
            }
            using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); return ms.ToArray(); }
            }
        }
    }

    // ==================== 7. /冒险规则 星座指南卡 PNG ====================

}
