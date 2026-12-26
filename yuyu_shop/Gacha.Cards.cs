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
    public static byte[] RenderGachaResultCardPng(GachaResultModel m)
    {
        const int W = 700;
        const int padX = 28;
        int innerW = W - padX * 2;
        Color accent = RarityAccent(m.Rarity);
        bool isHigh = m.Rarity == "UR" || m.Rarity == "SSR";

        using (var fTitle = CardFont(13.8f, FontStyle.Bold))
        using (var fPrize = CardFont(15.5f, FontStyle.Bold))
        using (var fSub = CardFont(9.5f, FontStyle.Bold))
        using (var fBody = CardFont(9.2f, FontStyle.Regular))
        using (var fSmall = CardFont(8.6f, FontStyle.Regular))
        using (var fBadge = CardFont(8.3f, FontStyle.Bold))
        using (var measBmp = NewCardBitmap(1, 1))
        using (var mg = Graphics.FromImage(measBmp))
        {
            mg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            float rightW = innerW - 224f;
            float mottoH = !string.IsNullOrWhiteSpace(m.CardMotto)
                ? MeasureWrappedHeight(mg, "「" + m.CardMotto + "」", fSub, (int)rightW) + 6f : 0f;
            float descH = MeasureWrappedHeight(mg, m.ItemEffectDesc, fBody, (int)rightW);
            float grantH = MeasureWrappedHeight(mg, m.SupplySummary, fSub, (int)rightW);
            float mileH = !string.IsNullOrWhiteSpace(m.MilestoneText)
                ? MeasureWrappedHeight(mg, m.MilestoneText, fBadge, (int)rightW - 14) + 12f : 0f;

            float rightContentH = 44f + mottoH + descH + 10f + grantH + 10f + (mileH > 0 ? mileH + 8f : 0f) + 16f;
            float heroH = Math.Max(208f, rightContentH);

            float yuyuH = MeasureWrappedHeight(mg, "“" + m.YuyuComment + "”", fBody, innerW - 28);
            float yuyuBoxH = 26f + yuyuH + 12f;

            float totalH = 24f + 56f + heroH + 10f + yuyuBoxH + 10f + 58f + 22f;
            int H = Math.Max(340, (int)Math.Ceiling(totalH));

            using (var bmp = NewCardBitmap(W, H))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    DrawConstellationBackdrop(g, W, H, m.ThemeIndex + 2, accent);

                    float cy = 24f;
                    string dailyPill = m.PlayerName + " · 今日 " + m.DailyUsed + "/" + m.DailyLimit;
                    float dpW = g.MeasureString(SafeCardText(dailyPill), fBadge).Width + 18f;
                    string rarePill = m.Rarity == "UR" ? "★ UR 鲸海奇迹 ★" : ("✦ " + m.Rarity + " 扭蛋出货");
                    float rpW = g.MeasureString(SafeCardText(rarePill), fBadge).Width + 18f;

                    using (var brT = new SolidBrush(Color.FromArgb(248, 224, 150)))
                        DrawClippedLine(g, "✦ 鱼鱼星海扭蛋机", fTitle, brT, new RectangleF(padX, cy, innerW - dpW - rpW - 18f, 26f));

                    DrawPill(g, W - padX - dpW - rpW - 8f, cy + 2f, rarePill, fBadge,
                        isHigh ? Color.FromArgb(190, 72, 48, 16) : Color.FromArgb(180, 32, 28, 66),
                        Color.FromArgb(210, accent.R, accent.G, accent.B), accent, 22f);
                    DrawPill(g, W - padX - dpW, cy + 2f, dailyPill, fBadge,
                        Color.FromArgb(165, 22, 34, 68), Color.FromArgb(120, 148, 198, 246), Color.FromArgb(218, 236, 255), 22f);
                    cy += 30f;

                    using (var brSub = new SolidBrush(Color.FromArgb(182, 212, 246)))
                        DrawClippedLine(g, "投入 " + m.Cost + " " + m.CoinName + " · 以钱包实际到账为准 · " + m.Prefix + "卡册 查看图鉴 · " + m.Prefix + "行囊 查看道具",
                            fSmall, brSub, new RectangleF(padX, cy, innerW, 18f));
                    cy += 24f;

                    // Center hero glass card
                    DrawGlassPanel(g, new RectangleF(padX, cy, innerW, heroH),
                        isHigh ? Color.FromArgb(176, 34, 28, 48) : Color.FromArgb(164, 16, 26, 58),
                        Color.FromArgb(185, accent.R, accent.G, accent.B), 12f);

                    var artFrame = new RectangleF(padX + 14f, cy + 12f, 182f, heroH - 24f);
                    DrawGlassPanel(g, artFrame, Color.FromArgb(150, 10, 18, 42), Color.FromArgb(115, accent.R, accent.G, accent.B), 10f);
                    DrawGachaItemArt(g, artFrame, m.ArtKind, m.CardId, accent, false);

                    float rx = artFrame.Right + 16f;
                    float ry = cy + 14f;
                    string tagBadge = m.PrizeKind == "card"
                        ? (m.IsNewCard ? "★ 新卡解锁" : "◇ 重复折现 +" + m.DupCoins + "币")
                        : (m.PrizeKind == "jackpot" ? "★ 2% 奇迹" : (m.PrizeKind == "charm" ? "◈ 稀有道具" : (m.PrizeKind == "coins" ? "◈ 零钱袋" : "◈ 实用补给")));
                    float tbW = g.MeasureString(SafeCardText(tagBadge), fBadge).Width + 16f;

                    using (var brP = new SolidBrush(accent))
                        DrawClippedLine(g, m.PrizeTitle, fPrize, brP, new RectangleF(rx, ry, rightW - tbW - 8f, 28f));
                    DrawPill(g, W - padX - 14f - tbW, ry + 3f, tagBadge, fBadge,
                        Color.FromArgb(185, 36, 30, 68), Color.FromArgb(165, accent.R, accent.G, accent.B),
                        m.IsNewCard || m.PrizeKind == "jackpot" ? Color.FromArgb(255, 240, 168) : Color.FromArgb(220, 238, 255), 22f);
                    ry += 34f;

                    if (mottoH > 0f)
                    {
                        using (var brM = new SolidBrush(Color.FromArgb(248, 224, 152)))
                            g.DrawString(SafeCardText("「" + m.CardMotto + "」"), fSub, brM, new RectangleF(rx, ry, rightW, mottoH));
                        ry += mottoH;
                    }

                    using (var brD = new SolidBrush(Color.FromArgb(224, 236, 252)))
                        g.DrawString(SafeCardText(m.ItemEffectDesc), fBody, brD, new RectangleF(rx, ry, rightW, descH + 2f));
                    ry += descH + 8f;

                    using (var brG = new SolidBrush(Color.FromArgb(150, 242, 206)))
                        g.DrawString(SafeCardText("✦ 本次收获：" + m.SupplySummary), fSub, brG, new RectangleF(rx, ry, rightW, grantH + 2f));
                    ry += grantH + 8f;

                    if (mileH > 0f)
                    {
                        DrawGlassPanel(g, new RectangleF(rx, ry, rightW, mileH),
                            Color.FromArgb(185, 58, 42, 16), Color.FromArgb(200, 250, 212, 110), 7f);
                        using (var brMil = new SolidBrush(Color.FromArgb(255, 240, 170)))
                            g.DrawString(SafeCardText(m.MilestoneText), fBadge, brMil, new RectangleF(rx + 8f, ry + 6f, rightW - 14f, mileH - 8f));
                    }

                    cy += heroH + 10f;

                    // Yuyu commentary strip
                    DrawGlassPanel(g, new RectangleF(padX, cy, innerW, yuyuBoxH),
                        Color.FromArgb(160, 26, 24, 56), Color.FromArgb(135, 244, 198, 126), 10f, true);
                    using (var brYH = new SolidBrush(Color.FromArgb(248, 218, 134)))
                        DrawClippedLine(g, "◈ 现场吐槽", fBadge, brYH, new RectangleF(padX + 14f, cy + 7f, innerW - 28f, 18f));
                    using (var brYB = new SolidBrush(Color.FromArgb(252, 240, 206)))
                        g.DrawString(SafeCardText("“" + m.YuyuComment + "”"), fBody, brYB, new RectangleF(padX + 14f, cy + 26f, innerW - 28f, yuyuH + 2f));
                    cy += yuyuBoxH + 10f;

                    // Bottom bar
                    DrawGlassPanel(g, new RectangleF(padX, cy, innerW, 58f),
                        Color.FromArgb(165, 14, 24, 52), Color.FromArgb(130, 120, 186, 242), 10f);
                    string albumPill = "卡册 " + m.AlbumCount + "/" + m.AlbumTotal + " · 改运签 " + m.CharmStock + "/" + MaxShopStock;
                    float apW = g.MeasureString(SafeCardText(albumPill), fBadge).Width + 20f;
                    string topB = GachaSettlement(m);
                    using (var brBT = new SolidBrush(accent))
                        DrawClippedLine(g, topB, fSub, brBT, new RectangleF(padX + 14f, cy + 8f, innerW - apW - 28f, 20f));
                    using (var brBB = new SolidBrush(Color.FromArgb(216, 232, 250)))
                        DrawClippedLine(g, "钱包当前余额：" + m.BalanceAfter + " " + m.CoinName, fSmall, brBB, new RectangleF(padX + 14f, cy + 31f, innerW - apW - 28f, 20f));
                    DrawPill(g, W - padX - 14f - apW, cy + 16f, albumPill, fBadge,
                        Color.FromArgb(180, 24, 34, 68), Color.FromArgb(145, accent.R, accent.G, accent.B), Color.FromArgb(236, 244, 255), 26f);
                }
                using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); return ms.ToArray(); }
            }
        }
    }

    // ==================== 10. /卡册 12张鱼鱼星海拍立得收集册 PNG ====================

    public static byte[] RenderGachaAlbumCardPng(string playerName, List<int> ownedCards, int gachaStars, string prefix)
    {
        var owned = new HashSet<int>(ownedCards ?? new List<int>());
        const int W = 700, H = 640;
        const int padX = 28;
        int innerW = W - padX * 2;
        bool complete = owned.Count >= GachaCardDeck.Length;

        using (var bmp = NewCardBitmap(W, H))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                DrawConstellationBackdrop(g, W, H, 6, complete ? Color.FromArgb(250, 214, 114) : Color.FromArgb(190, 152, 255));

                using (var fTitle = CardFont(13.5f, FontStyle.Bold))
                using (var fName = CardFont(9.0f, FontStyle.Bold))
                using (var fSmall = CardFont(7.8f, FontStyle.Regular))
                using (var fBadge = CardFont(8.2f, FontStyle.Bold))
                {
                    string pill = "已点亮 " + owned.Count + " / " + GachaCardDeck.Length + (gachaStars > 0 ? (" · 重复折算×" + gachaStars) : "");
                    float pW = g.MeasureString(SafeCardText(pill), fBadge).Width + 18f;
                    using (var brT = new SolidBrush(Color.FromArgb(248, 224, 152)))
                        DrawClippedLine(g, "✦ " + playerName + " 的鱼鱼星海拍立得卡册", fTitle, brT, new RectangleF(padX, 22, innerW - pW - 10f, 26));
                    DrawPill(g, W - padX - pW, 24, pill, fBadge,
                        Color.FromArgb(180, 26, 40, 78), Color.FromArgb(165, 246, 206, 112), Color.FromArgb(250, 232, 162), 22f);

                    // 4 columns × 3 rows = 12 polaroids
                    const int cols = 4;
                    float gapX = 10f, gapY = 10f;
                    float cardW = (innerW - gapX * (cols - 1)) / cols;
                    float cardH = 166f;
                    float startY = 62f;

                    for (int i = 0; i < GachaCardDeck.Length; i++)
                    {
                        var cd = GachaCardDeck[i];
                        bool has = owned.Contains(cd.Id);
                        int row = i / cols, col = i % cols;
                        float cx = padX + col * (cardW + gapX);
                        float cy = startY + row * (cardH + gapY);

                        DrawGlassPanel(g, new RectangleF(cx, cy, cardW, cardH),
                            has ? Color.FromArgb(172, 20, 30, 66) : Color.FromArgb(132, 12, 18, 40),
                            has ? Color.FromArgb(175, cd.Accent.R, cd.Accent.G, cd.Accent.B) : Color.FromArgb(72, 110, 146, 204), 9f, !has);

                        var artRect = new RectangleF(cx + 8f, cy + 8f, cardW - 16f, 96f);
                        if (has)
                        {
                            DrawGachaItemArt(g, artRect, "polaroid", cd.Id, cd.Accent, true);
                        }
                        else
                        {
                            DrawGlassPanel(g, artRect, Color.FromArgb(120, 10, 16, 36), Color.FromArgb(56, 120, 152, 200), 6f, true);
                            using (var brQ = new SolidBrush(Color.FromArgb(95, 160, 194, 236)))
                            using (var sfC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                                g.DrawString("?", fTitle, brQ, artRect, sfC);
                        }

                        Color rareBg = cd.Rarity == "SSR" ? Color.FromArgb(175, 72, 48, 16)
                            : (cd.Rarity == "SR" ? Color.FromArgb(175, 48, 28, 78) : Color.FromArgb(165, 22, 44, 78));
                        DrawPill(g, cx + 8f, cy + 109f, cd.Rarity, fBadge, rareBg,
                            has ? Color.FromArgb(165, cd.Accent.R, cd.Accent.G, cd.Accent.B) : Color.FromArgb(80, 130, 160, 204),
                            has ? cd.Accent : Color.FromArgb(148, 174, 210), 18f);

                        using (var brN = new SolidBrush(has ? Color.FromArgb(242, 246, 255) : Color.FromArgb(136, 160, 198)))
                            DrawClippedLine(g, has ? cd.Name : "未解锁拍立得", fName, brN, new RectangleF(cx + 46f, cy + 108f, cardW - 54f, 20f));

                        using (var brM = new SolidBrush(has ? Color.FromArgb(198, 220, 248) : Color.FromArgb(118, 140, 176)))
                            g.DrawString(SafeCardText(has ? cd.Motto : ("重复折币 · 发 " + prefix + "抽奖 收集")),
                                fSmall, brM, new RectangleF(cx + 8f, cy + 131f, cardW - 16f, 30f));
                    }

                    // Bottom milestone strip
                    var foot = new RectangleF(padX, H - 54f, innerW, 34f);
                    DrawGlassPanel(g, foot,
                        complete ? Color.FromArgb(185, 26, 58, 52) : Color.FromArgb(158, 18, 26, 58),
                        complete ? Color.FromArgb(200, 128, 240, 186) : Color.FromArgb(125, 232, 196, 114), 8f);
                    string fTxt = complete
                        ? "★ 全 12 款制霸！已解锁【星海典藏家】称号！"
                        : "✦ 集满 6 张、12 张各有一次集卡奖励 · 发 " + prefix + "抽奖 奖池 查看详情";
                    using (var brF = new SolidBrush(complete ? Color.FromArgb(196, 252, 222) : Color.FromArgb(248, 226, 154)))
                        DrawClippedLine(g, fTxt, fBadge, brF, foot, StringAlignment.Center);
                }
            }
            using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); return ms.ToArray(); }
        }
    }

    // ==================== 11. /抽奖 奖池概率公示卡 PNG ====================

    public static byte[] RenderGachaPoolCardPng(int price, int dailyLim, int usedToday, string coinName, string prefix)
    {
        const int W = 680;
        var rows = GachaPoolRows(price);
        int H = 148 + rows.Length * 46;
        using (var bmp = NewCardBitmap(W, H))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                DrawConstellationBackdrop(g, W, H, 4, Color.FromArgb(190, 152, 255));

                using (var fTitle = CardFont(13.5f, FontStyle.Bold))
                using (var fSub = CardFont(9.4f, FontStyle.Bold))
                using (var fSmall = CardFont(8.7f, FontStyle.Regular))
                using (var fBadge = CardFont(8.3f, FontStyle.Bold))
                {
                    string pill = price + " " + coinName + "/抽 · 集卡不保本 · 今日 " + usedToday + "/" + dailyLim;
                    float pW = g.MeasureString(SafeCardText(pill), fBadge).Width + 18f;
                    using (var brT = new SolidBrush(Color.FromArgb(248, 224, 152)))
                        DrawClippedLine(g, "✦ 鱼鱼星海扭蛋机 · 奖池概率公示", fTitle, brT, new RectangleF(28, 22, W - 56 - pW - 10f, 26));
                    DrawPill(g, W - 28 - pW, 24, pill, fBadge,
                        Color.FromArgb(175, 44, 34, 18), Color.FromArgb(165, 246, 206, 112), Color.FromArgb(250, 232, 160), 22f);

                    using (var brH = new SolidBrush(Color.FromArgb(190, 218, 248)))
                        DrawClippedLine(g, "长期含物估值 95%，非实收币，不含一次性集卡奖励 · " + prefix + "卡册 查图鉴 · " + prefix + "行囊 看道具",
                            fSmall, brH, new RectangleF(28, 52, W - 56, 20));

                    float cy = 82f;
                    for (int i = 0; i < rows.Length; i++)
                    {
                        var r = rows[i];
                        DrawGlassPanel(g, new RectangleF(28, cy, W - 56, 40),
                            Color.FromArgb(160, 16, 26, 56), Color.FromArgb(100, r.Item5.R, r.Item5.G, r.Item5.B), 8f);
                        DrawPill(g, 38, cy + 9, r.Item1, fBadge, Color.FromArgb(180, 24, 32, 68),
                            Color.FromArgb(165, r.Item5.R, r.Item5.G, r.Item5.B), r.Item5, 22f);
                        DrawPill(g, 88, cy + 9, r.Item2, fBadge, Color.FromArgb(165, 18, 26, 52),
                            Color.FromArgb(115, 154, 194, 240), Color.FromArgb(228, 240, 255), 22f);
                        using (var brN = new SolidBrush(r.Item5))
                            DrawClippedLine(g, r.Item3, fSub, brN, new RectangleF(146, cy + 9, 148, 22));
                        using (var brD = new SolidBrush(Color.FromArgb(218, 234, 252)))
                            DrawClippedLine(g, r.Item4, fSmall, brD, new RectangleF(296, cy + 9, W - 332, 22));
                        cy += 46f;
                    }

                    var foot = new RectangleF(28, H - 52, W - 56, 32);
                    DrawGlassPanel(g, foot, Color.FromArgb(158, 22, 34, 68), Color.FromArgb(120, 246, 206, 114), 8f);
                    using (var brF = new SolidBrush(Color.FromArgb(248, 226, 152)))
                        DrawClippedLine(g, "★ " + GachaMilestonesText(price), fBadge, brF, foot, StringAlignment.Center);
                }
            }
            using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); return ms.ToArray(); }
        }
    }

    // ==================== 12. /行囊 精美道具图鉴卡 PNG ====================

    public static byte[] RenderBagCardPng(string playerName, int stockO2, int stockSand, int stockRice, int stockLuckyCharm,
        int gachaOwned, int tarotOwned, string prefix)
    {
        const int W = 680, H = 428;
        const int padX = 28;
        int innerW = W - padX * 2;

        var items = new[]
        {
            Tuple.Create("charm", "单飞改运签", stockLuckyCharm, "【" + prefix + "单飞】出海自动触发：空手保底捞 10 币，中奖额外加码 +12 币！", Color.FromArgb(250, 206, 112)),
            Tuple.Create("o2",    "便携氧气瓶", stockO2,         "【" + prefix + "冒险】局内发送 7 使用：瞬间 +2 氧气（单局限 1 次，商店 " + PriceShopO2 + " 币）", Color.FromArgb(104, 224, 255)),
            Tuple.Create("sand",  "幸运星砂",   stockSand,       "【" + prefix + "冒险】局内发送 8 使用：下一次骰点检定 +10%（单局限 1 次，商店 " + PriceShopSand + " 币）", Color.FromArgb(186, 152, 255)),
            Tuple.Create("rice",  "备用饭团",   stockRice,       "【" + prefix + "冒险】饭团吃完后发 4 使用：恢复 +4 体力 +1 氧气（单局限 1 次，商店 " + PriceShopRice + " 币）", Color.FromArgb(248, 178, 198))
        };

        using (var bmp = NewCardBitmap(W, H))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                DrawConstellationBackdrop(g, W, H, 1, Color.FromArgb(108, 220, 248));

                using (var fTitle = CardFont(13.5f, FontStyle.Bold))
                using (var fName = CardFont(10.8f, FontStyle.Bold))
                using (var fSmall = CardFont(8.5f, FontStyle.Regular))
                using (var fBadge = CardFont(8.3f, FontStyle.Bold))
                {
                    string colPill = "拍立得 " + gachaOwned + "/" + GachaCardDeck.Length + " · 塔罗 " + tarotOwned + "/" + TarotDeck.Length;
                    float cpW = g.MeasureString(SafeCardText(colPill), fBadge).Width + 18f;
                    using (var brT = new SolidBrush(Color.FromArgb(248, 224, 152)))
                        DrawClippedLine(g, "✦ " + playerName + " 的深海便携行囊", fTitle, brT, new RectangleF(padX, 22, innerW - cpW - 10f, 26));
                    DrawPill(g, W - padX - cpW, 24, colPill, fBadge,
                        Color.FromArgb(170, 26, 40, 78), Color.FromArgb(150, 128, 206, 255), Color.FromArgb(224, 240, 255), 22f);

                    float tileGap = 12f;
                    float tileW = (innerW - tileGap) / 2f;
                    float tileH = 142f;
                    float startY = 64f;

                    for (int i = 0; i < items.Length; i++)
                    {
                        var it = items[i];
                        int row = i / 2, col = i % 2;
                        float tx = padX + col * (tileW + tileGap);
                        float ty = startY + row * (tileH + tileGap);
                        Color ac = it.Item5;
                        int qty = it.Item3;

                        DrawGlassPanel(g, new RectangleF(tx, ty, tileW, tileH),
                            qty > 0 ? Color.FromArgb(166, 18, 28, 62) : Color.FromArgb(140, 12, 18, 42),
                            qty > 0 ? Color.FromArgb(150, ac.R, ac.G, ac.B) : Color.FromArgb(75, 118, 154, 208), 10f);

                        var artRect = new RectangleF(tx + 12f, ty + 14f, 88f, tileH - 28f);
                        DrawGlassPanel(g, artRect, Color.FromArgb(145, 10, 18, 42), Color.FromArgb(95, ac.R, ac.G, ac.B), 8f);
                        DrawGachaItemArt(g, artRect, it.Item1, -1, ac, false);

                        float rx = artRect.Right + 12f;
                        float rw = tileW - (rx - tx) - 12f;
                        using (var brN = new SolidBrush(ac))
                            DrawClippedLine(g, it.Item2, fName, brN, new RectangleF(rx, ty + 14f, rw, 22f));

                        string stockStr = "库存：" + qty + " / " + MaxShopStock;
                        DrawPill(g, rx, ty + 40f, stockStr, fBadge,
                            qty > 0 ? Color.FromArgb(180, 24, 52, 64) : Color.FromArgb(150, 28, 32, 54),
                            qty > 0 ? Color.FromArgb(165, ac.R, ac.G, ac.B) : Color.FromArgb(90, 134, 160, 196),
                            qty > 0 ? Color.FromArgb(230, 248, 255) : Color.FromArgb(164, 182, 210), 21f);

                        using (var brD = new SolidBrush(Color.FromArgb(216, 232, 250)))
                            g.DrawString(SafeCardText(it.Item4), fSmall, brD, new RectangleF(rx, ty + 68f, rw, 64f));
                    }

                    var foot = new RectangleF(padX, H - 52, innerW, 32);
                    DrawGlassPanel(g, foot, Color.FromArgb(158, 16, 28, 56), Color.FromArgb(115, 116, 206, 255), 8f);
                    string fTxt = "◈ 补给购买：" + prefix + "购买 氧气瓶|星砂|饭团   ·   改运签来源：" + prefix + "抽奖（可顺便集 " + prefix + "卡册）";
                    using (var brF = new SolidBrush(Color.FromArgb(204, 232, 255)))
                        DrawClippedLine(g, fTxt, fBadge, brF, foot, StringAlignment.Center);
                }
            }
            using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); return ms.ToArray(); }
        }
    }
}
