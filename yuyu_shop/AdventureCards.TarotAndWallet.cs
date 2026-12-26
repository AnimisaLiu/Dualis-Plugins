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
    public static byte[] RenderTarotDeckCardPng(string playerName, List<int> ownedCards, int tarotStars)
    {
        const int W = 700, H = 514;
        var owned = new HashSet<int>(ownedCards ?? new List<int>());
        bool complete = owned.Count >= TarotDeck.Length;
        using (var bmp = NewCardBitmap(W, H))
        {
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            DrawConstellationBackdrop(g, W, H, 0, Color.FromArgb(236, 198, 108));

            using (var fTitle = CardFont(14f, FontStyle.Bold))
            using (var fSub = CardFont(9.2f, FontStyle.Regular))
            using (var fNum = CardFont(9f, FontStyle.Bold))
            using (var fCard = CardFont(11f, FontStyle.Bold))
            using (var fEng = CardFont(7.3f, FontStyle.Bold))
            using (var fMotto = CardFont(8.2f, FontStyle.Regular))
            using (var fFoot = CardFont(8.8f, FontStyle.Bold))
            {
                using (var brT = new SolidBrush(Color.FromArgb(248, 224, 152)))
                    DrawClippedLine(g, "✦ " + playerName + " 的深海星穹塔罗图鉴", fTitle, brT, new RectangleF(28, 22, W - 56, 26));

                string progress = "收集进度 " + owned.Count + "/" + TarotDeck.Length
                    + (tarotStars > 0 ? (" · 重复折算 ×" + tarotStars) : "")
                    + " · 每次打通第 6 幕随机抽 1 张（重复自动折算 +" + TarotDuplicateCoins + " 币）";
                using (var brS = new SolidBrush(Color.FromArgb(188, 212, 244)))
                    DrawClippedLine(g, progress, fSub, brS, new RectangleF(28, 52, W - 56, 20));

                // 2 x 4 grid
                int cols = 4, gapX = 12, gapY = 12, startX = 28, startY = 82;
                int cardW = (W - startX * 2 - gapX * (cols - 1)) / cols;
                int cardH = 174;
                using (var sfC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    for (int i = 0; i < TarotDeck.Length; i++)
                    {
                        var td = TarotDeck[i];
                        bool has = owned.Contains(td.Id);
                        int r = i / cols, c = i % cols;
                        float x = startX + c * (cardW + gapX);
                        float y = startY + r * (cardH + gapY);
                        var rect = new RectangleF(x, y, cardW, cardH);

                        if (has)
                        {
                            DrawGlassPanel(g, rect, Color.FromArgb(185, 22, 32, 68), td.Accent, 10f);
                            DrawGlassPanel(g, new RectangleF(x + 5, y + 5, cardW - 10, cardH - 10), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(80, td.Accent.R, td.Accent.G, td.Accent.B), 7f);
                            using (var brN = new SolidBrush(td.Accent))
                                g.DrawString(td.Numeral, fNum, brN, new RectangleF(x, y + 10, cardW, 18), sfC);

                            // Vector emblem center
                            DrawTarotGlyph(g, td.Id, x + cardW / 2f, y + 66f, td.Accent);

                            using (var brNm = new SolidBrush(Color.White))
                                g.DrawString(td.Name, fCard, brNm, new RectangleF(x + 6, y + 96, cardW - 12, 22), sfC);
                            using (var brEn = new SolidBrush(Color.FromArgb(190, td.Accent.R, td.Accent.G, td.Accent.B)))
                                g.DrawString(td.EngName, fEng, brEn, new RectangleF(x + 4, y + 116, cardW - 8, 14), sfC);
                            using (var brMt = new SolidBrush(Color.FromArgb(204, 222, 248)))
                                g.DrawString(td.Motto, fMotto, brMt, new RectangleF(x + 8, y + 132, cardW - 16, 34), sfC);
                        }
                        else
                        {
                            DrawGlassPanel(g, rect, Color.FromArgb(145, 10, 16, 34), Color.FromArgb(65, 126, 154, 198), 10f, true);
                            using (var brN = new SolidBrush(Color.FromArgb(110, 160, 184, 218)))
                                g.DrawString(td.Numeral, fNum, brN, new RectangleF(x, y + 12, cardW, 18), sfC);
                            using (var lockPen = new Pen(Color.FromArgb(75, 146, 178, 224), 1.4f))
                            using (var brQ = new SolidBrush(Color.FromArgb(120, 168, 194, 232)))
                            {
                                g.DrawEllipse(lockPen, x + cardW / 2f - 18f, y + 48f, 36f, 36f);
                                g.DrawString("?", fTitle, brQ, new RectangleF(x + cardW / 2f - 18f, y + 48f, 36f, 36f), sfC);
                            }
                            using (var brLk = new SolidBrush(Color.FromArgb(120, 168, 190, 224)))
                                g.DrawString(td.Name + " · 未点亮", fMotto, brLk, new RectangleF(x + 6, y + 118, cardW - 12, 26), sfC);
                        }
                    }
                }

                // Bottom full-set bonus bar
                var footRect = new RectangleF(28, H - 56, W - 56, 36);
                DrawGlassPanel(g, footRect,
                    complete ? Color.FromArgb(185, 24, 58, 52) : Color.FromArgb(155, 18, 26, 56),
                    complete ? Color.FromArgb(200, 118, 236, 182) : Color.FromArgb(115, 226, 192, 114), 9f);
                string bonusTxt = complete
                    ? "★ 满牌共鸣已激活！每次 /冒险 自动携带【星穹护符】（氧气上限 +1）"
                    : "✦ 满牌奖励：集齐全部 8 张卡牌，今后每次 /冒险 自动获赠【星穹护符】（氧气上限 +1）";
                using (var brF = new SolidBrush(complete ? Color.FromArgb(190, 250, 220) : Color.FromArgb(244, 220, 152)))
                    DrawClippedLine(g, bonusTxt, fFoot, brF, new RectangleF(36, H - 56, W - 72, 36), StringAlignment.Center);
            }
        }
        using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); return ms.ToArray(); }
        }
    }

    static void DrawTarotGlyph(Graphics g, int id, float cx, float cy, Color accent)
    {
        using (var pen = new Pen(accent, 1.8f))
        using (var fill = new SolidBrush(Color.FromArgb(65, accent.R, accent.G, accent.B)))
        {
            g.DrawEllipse(pen, cx - 22f, cy - 22f, 44f, 44f);
            switch (id)
            {
                case 0: // Fool - feather / rising star
                    DrawFourPointStar(g, cx, cy - 4f, 12f, accent);
                    g.DrawArc(pen, cx - 12f, cy + 2f, 24f, 12f, 0, 180);
                    break;
                case 1: // Magician - infinity / diamond
                    g.DrawEllipse(pen, cx - 14f, cy - 6f, 14f, 12f);
                    g.DrawEllipse(pen, cx, cy - 6f, 14f, 12f);
                    break;
                case 2: // High Priestess - crescent moon
                    g.FillEllipse(fill, cx - 10f, cy - 11f, 20f, 22f);
                    g.DrawArc(pen, cx - 10f, cy - 12f, 22f, 24f, 60, 240);
                    break;
                case 3: // Lovers - twin arcs & star
                    g.DrawEllipse(pen, cx - 13f, cy - 7f, 14f, 14f);
                    g.DrawEllipse(pen, cx - 1f, cy - 7f, 14f, 14f);
                    DrawFourPointStar(g, cx, cy - 12f, 5f, accent);
                    break;
                case 4: // Chariot - trident / spear triangle
                    PointF[] tri = { new PointF(cx, cy - 15f), new PointF(cx - 12f, cy + 10f), new PointF(cx + 12f, cy + 10f) };
                    g.FillPolygon(fill, tri);
                    g.DrawPolygon(pen, tri);
                    break;
                case 5: // Wheel of Fortune - 8-spoke wheel
                    g.DrawEllipse(pen, cx - 12f, cy - 12f, 24f, 24f);
                    for (int k = 0; k < 4; k++)
                    {
                        double a = k * Math.PI / 4.0;
                        g.DrawLine(pen, cx - (float)Math.Cos(a) * 14f, cy - (float)Math.Sin(a) * 14f,
                            cx + (float)Math.Cos(a) * 14f, cy + (float)Math.Sin(a) * 14f);
                    }
                    break;
                case 6: // Star - radiant 8-point star
                    DrawFourPointStar(g, cx, cy, 15f, accent);
                    g.DrawRectangle(pen, cx - 6f, cy - 6f, 12f, 12f);
                    break;
                default: // World - wreath + inner diamond
                    g.DrawEllipse(pen, cx - 14f, cy - 14f, 28f, 28f);
                    PointF[] dm = { new PointF(cx, cy - 10f), new PointF(cx + 9f, cy), new PointF(cx, cy + 10f), new PointF(cx - 9f, cy) };
                    g.FillPolygon(fill, dm);
                    g.DrawPolygon(pen, dm);
                    break;
            }
        }
    }

    // ==================== 3. /钱包 星座资产卡 PNG ====================

    public static byte[] RenderWalletCardPng(string playerName, long coins, string coinName, int rank, int total, bool isGroup,
        bool signedToday, int streak, int totalSigns, int feeds, int tarotCount, int tarotStars,
        int advRem, int advLim, int boxRem, int boxLim, int fortRem, int fortLim, bool soloAvail)
    {
        return RenderWalletCardPng(playerName, coins, coinName, rank, total, isGroup,
            signedToday, streak, totalSigns, feeds, tarotCount, tarotStars,
            advRem, advLim, boxRem, boxLim, fortRem, fortLim, soloAvail,
            "初入浅滩", 0, 0, 0, 0, 0, 0);
    }

    public static byte[] RenderWalletCardPng(string playerName, long coins, string coinName, int rank, int total, bool isGroup,
        bool signedToday, int streak, int totalSigns, int feeds, int tarotCount, int tarotStars,
        int advRem, int advLim, int boxRem, int boxLim, int fortRem, int fortLim, bool soloAvail,
        string titleBadge, int advPlayed, int advClears, int advHighWins, int stockO2, int stockSand, int stockRice)
    {
        return RenderWalletCardPng(playerName, coins, coinName, rank, total, isGroup,
            signedToday, streak, totalSigns, feeds, tarotCount, tarotStars,
            advRem, advLim, boxRem, boxLim, fortRem, fortLim, soloAvail,
            titleBadge, advPlayed, advClears, advHighWins, stockO2, stockSand, stockRice,
            soloAvail ? 3 : 0, 3, 5, 5, 0, 0, 0);
    }

    public static byte[] RenderWalletCardPng(string playerName, long coins, string coinName, int rank, int total, bool isGroup,
        bool signedToday, int streak, int totalSigns, int feeds, int tarotCount, int tarotStars,
        int advRem, int advLim, int boxRem, int boxLim, int fortRem, int fortLim, bool soloAvail,
        string titleBadge, int advPlayed, int advClears, int advHighWins, int stockO2, int stockSand, int stockRice,
        int soloRem, int soloLim, int gachaRem, int gachaLim, int gachaCards, int gachaStars, int stockCharm)
    {
        const int W = 660, H = 374;
        using (var bmp = NewCardBitmap(W, H))
        {
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            DrawConstellationBackdrop(g, W, H, 1, Color.FromArgb(108, 186, 255));

            using (var fTitle = CardFont(13.5f, FontStyle.Bold))
            using (var fBig = CardFont(22f, FontStyle.Bold))
            using (var fSub = CardFont(9.5f, FontStyle.Bold))
            using (var fSmall = CardFont(9f, FontStyle.Regular))
            using (var fBadge = CardFont(8.5f, FontStyle.Bold))
            {
                string rankBadge = (isGroup ? "本群第 " : "全服第 ") + rank + "/" + total + " 名";
                float rbW = g.MeasureString(rankBadge, fBadge).Width + 18f;
                string tBadge = string.IsNullOrEmpty(titleBadge) ? "初入浅滩" : titleBadge;
                float tbW = g.MeasureString(SafeCardText("✦ " + tBadge), fBadge).Width + 18f;
                using (var brT = new SolidBrush(Color.FromArgb(248, 224, 152)))
                    DrawClippedLine(g, "✦ " + playerName + " 的星穹钱包", fTitle, brT, new RectangleF(28, 22, W - 56 - rbW - tbW - 18f, 26));

                DrawPill(g, W - 28 - rbW - tbW - 8f, 24, "✦ " + tBadge, fBadge,
                    Color.FromArgb(170, 44, 28, 72), Color.FromArgb(165, 198, 156, 255), Color.FromArgb(228, 206, 255), 22f);
                DrawPill(g, W - 28 - rbW, 24, rankBadge, fBadge,
                    Color.FromArgb(170, 26, 44, 86), Color.FromArgb(160, 236, 198, 114), Color.FromArgb(248, 226, 160), 22f);

                // Balance main block
                DrawGlassPanel(g, new RectangleF(28, 62, W - 56, 94),
                    Color.FromArgb(170, 14, 24, 54), Color.FromArgb(120, 232, 196, 114), 11f);
                using (var brNum = new SolidBrush(Color.FromArgb(255, 228, 136)))
                    DrawClippedLine(g, coins.ToString("N0") + " " + coinName, fBig, brNum, new RectangleF(44, 70, W - 88, 44));

                string signMeta = "签到：" + (signedToday ? "今日已签" : "今日未签") + " · 连签 " + streak + " 天（累计 " + totalSigns + " 天） · 投喂 " + feeds + " 碗 · 冒险 " + advClears + "/" + advPlayed + " 通(险胜" + advHighWins + ")";
                using (var brM = new SolidBrush(Color.FromArgb(194, 218, 248)))
                    DrawClippedLine(g, signMeta, fSmall, brM, new RectangleF(44, 122, W - 88, 22));

                // Two info cards below: Collection (Tarot + Polaroid) & Daily quota
                DrawGlassPanel(g, new RectangleF(28, 168, 278, 138),
                    Color.FromArgb(155, 18, 26, 58), Color.FromArgb(100, 174, 146, 246), 10f);
                using (var brTT = new SolidBrush(Color.FromArgb(214, 194, 255)))
                    DrawClippedLine(g, "◈ 星穹图鉴收集", fSub, brTT, new RectangleF(42, 178, 250, 22));
                using (var brTB = new SolidBrush(Color.FromArgb(232, 238, 255)))
                {
                    DrawClippedLine(g, "塔罗牌面：" + tarotCount + " / " + TarotDeck.Length + (tarotStars > 0 ? ("（重复×" + tarotStars + "）") : ""), fSmall, brTB, new RectangleF(42, 208, 250, 22));
                    DrawClippedLine(g, "星海拍立得：" + gachaCards + " / " + GachaCardDeck.Length + (gachaStars > 0 ? ("（重复×" + gachaStars + "）") : ""), fSmall, brTB, new RectangleF(42, 236, 250, 22));
                }
                string tBonus = tarotCount >= TarotDeck.Length ? "★ 塔罗满套【星穹护符】已激活" : "发 /牌面 或 /卡册 查看详细图鉴";
                using (var brTF = new SolidBrush(tarotCount >= TarotDeck.Length ? Color.FromArgb(146, 242, 192) : Color.FromArgb(176, 202, 238)))
                    DrawClippedLine(g, tBonus, fBadge, brTF, new RectangleF(42, 268, 250, 22));

                DrawGlassPanel(g, new RectangleF(318, 168, W - 346, 138),
                    Color.FromArgb(155, 18, 26, 58), Color.FromArgb(100, 118, 184, 242), 10f);
                using (var brQT = new SolidBrush(Color.FromArgb(164, 216, 255)))
                    DrawClippedLine(g, "✦ 今日剩余行动次数", fSub, brQT, new RectangleF(332, 178, W - 374, 22));
                using (var brQB = new SolidBrush(Color.FromArgb(228, 238, 252)))
                {
                    DrawClippedLine(g, "· /冒险 剩 " + advRem + "/" + advLim + " 局", fSmall, brQB, new RectangleF(332, 208, 144, 22));
                    DrawClippedLine(g, "· /单飞 剩 " + soloRem + "/" + soloLim + " 次", fSmall, brQB, new RectangleF(480, 208, 140, 22));
                    DrawClippedLine(g, "· /抽奖 剩 " + gachaRem + "/" + gachaLim + " 次", fSmall, brQB, new RectangleF(332, 238, 144, 22));
                    DrawClippedLine(g, "· /盲盒 剩 " + boxRem + "/" + boxLim + " 次", fSmall, brQB, new RectangleF(480, 238, 140, 22));
                    DrawClippedLine(g, "· /运势 剩 " + fortRem + "/" + fortLim + " 次", fSmall, brQB, new RectangleF(332, 268, 144, 22));
                }

                // Bottom diving supply bar
                DrawGlassPanel(g, new RectangleF(28, 316, W - 56, 34),
                    Color.FromArgb(150, 14, 28, 52), Color.FromArgb(95, 84, 226, 212), 8f);
                string bagLine = "◈ 行囊：改运签 " + stockCharm + "/3 · 氧气瓶 " + stockO2 + "/3(7) · 星砂 " + stockSand + "/3(8) · 饭团 " + stockRice + "/3(4)  |  /行囊 查看";
                using (var brBag = new SolidBrush(Color.FromArgb(182, 238, 232)))
                    DrawClippedLine(g, bagLine, fBadge, brBag, new RectangleF(40, 316, W - 80, 34));
            }
        }
        using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); return ms.ToArray(); }
        }
    }

    public static byte[] RenderCareerCardPng(string playerName, string titleBadge, long coins, string coinName,
        int advPlayed, int advClears, int advHighWins, int advWipes, int advBestLoot, int advCrits, int cheerGiven, int feeds,
        int tarotCount, int tarotStars, int stockO2, int stockSand, int stockRice)
    {
        const int W = 680, H = 372;
        using (var bmp = NewCardBitmap(W, H))
        {
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            DrawConstellationBackdrop(g, W, H, 5, Color.FromArgb(196, 152, 255));

            using (var fTitle = CardFont(13.5f, FontStyle.Bold))
            using (var fBig = CardFont(17f, FontStyle.Bold))
            using (var fSmall = CardFont(8.8f, FontStyle.Regular))
            using (var fBadge = CardFont(8.4f, FontStyle.Bold))
            {
                string tBadge = "✦ 称号 · " + (string.IsNullOrEmpty(titleBadge) ? "初入浅滩" : titleBadge);
                float tbW = g.MeasureString(SafeCardText(tBadge), fBadge).Width + 18f;
                using (var brT = new SolidBrush(Color.FromArgb(248, 224, 152)))
                    DrawClippedLine(g, "✦ " + playerName + " 的深海生涯档案", fTitle, brT, new RectangleF(28, 22, W - 56 - tbW - 12f, 26));
                DrawPill(g, W - 28 - tbW, 24, tBadge, fBadge,
                    Color.FromArgb(185, 52, 28, 86), Color.FromArgb(190, 212, 168, 255), Color.FromArgb(248, 228, 162), 22f);

                string rate = advPlayed > 0 ? ((advClears * 100.0 / advPlayed).ToString("0.0", CultureInfo.InvariantCulture) + "%") : "0%";
                var metrics = new[]
                {
                    Tuple.Create("累计出海", advPlayed + " 局", "遇险沉没 " + advWipes + " 次", Color.FromArgb(132, 198, 255)),
                    Tuple.Create("通关次数", advClears + " 次", "总通关率 " + rate, Color.FromArgb(114, 232, 184)),
                    Tuple.Create("险境破局", advHighWins + " 次", "第6幕高危胜出", Color.FromArgb(246, 206, 114)),
                    Tuple.Create("单局最高", advBestLoot + " 币", "当前钱包 " + coins + " " + coinName, Color.FromArgb(250, 196, 118)),
                    Tuple.Create("命运大成功", advCrits + " 次", "骰点 1~5 惊艳时刻", Color.FromArgb(255, 228, 134)),
                    Tuple.Create("热心助威", cheerGiven + " 次", "投喂白米饭 " + feeds + " 碗", Color.FromArgb(245, 148, 188))
                };
                float tileW = (W - 56 - 20f) / 3f, tileH = 84f;
                for (int i = 0; i < metrics.Length; i++)
                {
                    int row = i / 3, col = i % 3;
                    float tx = 28f + col * (tileW + 10f);
                    float ty = 64f + row * (tileH + 10f);
                    var mt = metrics[i];
                    DrawGlassPanel(g, new RectangleF(tx, ty, tileW, tileH),
                        Color.FromArgb(165, 16, 24, 56), Color.FromArgb(115, mt.Item4.R, mt.Item4.G, mt.Item4.B), 10f);
                    using (var brK = new SolidBrush(Color.FromArgb(182, 208, 242)))
                        DrawClippedLine(g, mt.Item1, fBadge, brK, new RectangleF(tx + 12f, ty + 8f, tileW - 24f, 18f));
                    using (var brV = new SolidBrush(mt.Item4))
                        DrawClippedLine(g, mt.Item2, fBig, brV, new RectangleF(tx + 12f, ty + 28f, tileW - 24f, 28f));
                    using (var brS = new SolidBrush(Color.FromArgb(198, 218, 244)))
                        DrawClippedLine(g, mt.Item3, fSmall, brS, new RectangleF(tx + 12f, ty + 59f, tileW - 24f, 18f));
                }

                DrawGlassPanel(g, new RectangleF(28, 256, W - 56, 42),
                    Color.FromArgb(160, 22, 28, 62), Color.FromArgb(125, 232, 196, 114), 9f);
                string tLine = "★ 星穹塔罗进度：" + tarotCount + " / " + TarotDeck.Length
                    + (tarotStars > 0 ? ("（重复折算 ×" + tarotStars + "）") : "")
                    + (tarotCount >= TarotDeck.Length ? "  ·  【星穹护符】常驻激活中！" : "  ·  打通第6幕高危路线保底点亮新牌");
                using (var brTar = new SolidBrush(Color.FromArgb(248, 226, 152)))
                    DrawClippedLine(g, tLine, fBadge, brTar, new RectangleF(42, 256, W - 84, 42));

                DrawGlassPanel(g, new RectangleF(28, 308, W - 56, 40),
                    Color.FromArgb(155, 14, 28, 52), Color.FromArgb(100, 84, 226, 212), 9f);
                string bLine = "◈ 便携行囊库存：氧气瓶 " + stockO2 + "/3（局内按 7）  ·  幸运星砂 " + stockSand + "/3（局内按 8）  ·  备用饭团 " + stockRice + "/3（局内按 4）";
                using (var brBag = new SolidBrush(Color.FromArgb(182, 238, 232)))
                    DrawClippedLine(g, bLine, fBadge, brBag, new RectangleF(42, 308, W - 84, 40));
            }
        }
        using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); return ms.ToArray(); }
        }
    }

    // ==================== 4. /商店 星座价目卡 PNG ====================

}
