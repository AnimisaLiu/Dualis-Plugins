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
    public static byte[] RenderAdventureCardPng(AdventureCardModel m)
    {
        const int W = 700;
        const int padX = 28;
        int innerW = W - padX * 2;
        int contentW = innerW - 24;
        int totalActs = Math.Max(1, m.TotalActs);

        using (var fTitle = CardFont(13.5f, FontStyle.Bold))
        using (var fSub = CardFont(9.5f, FontStyle.Bold))
        using (var fBody = CardFont(10f, FontStyle.Regular))
        using (var fNar = CardFont(10.2f, FontStyle.Regular))
        using (var fSmall = CardFont(8.8f, FontStyle.Regular))
        using (var fOpt = CardFont(9.8f, FontStyle.Bold))
        using (var fBadge = CardFont(8.3f, FontStyle.Bold))
        using (var measBmp = NewCardBitmap(1, 1))
        using (var mg = Graphics.FromImage(measBmp))
        {
            mg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            float y = 26f;
            y += 28f; // Header title line
            y += 24f; // Act subtitle + N progress dots
            y += 6f;

            // Deep-sea anomaly banner
            string anomLine = !string.IsNullOrWhiteSpace(m.AnomalyName)
                ? ("◈ 本局异象【" + m.AnomalyName + "】：" + (m.AnomalyDesc ?? ""))
                : "";
            float anomH = anomLine.Length > 0
                ? (MeasureWrappedHeight(mg, anomLine, fBadge, contentW) + 12f) : 0f;
            if (anomH > 0f) y += anomH + 8f;

            // Status panel height (holds buffs, relics + concise usage + clues)
            bool hasActiveBuff = m.StarSandActive || m.CheerBonus > 0 || m.IsExhausted || m.HasIronAnchorBoost || m.IsFinalSecondChance || !string.IsNullOrWhiteSpace(m.FreeformNote);
            float buffH = hasActiveBuff ? 22f : 0f;
            float relicH = !string.IsNullOrWhiteSpace(m.Relics)
                ? MeasureWrappedHeight(mg, "遗物用法：" + m.Relics, fSmall, contentW) : 0f;
            float clueH = !string.IsNullOrWhiteSpace(m.Clues)
                ? MeasureWrappedHeight(mg, "已得线索：" + m.Clues, fSmall, contentW) : 0f;
            float statusH = 44f + (buffH > 0f ? buffH + 6f : 0f) + (relicH > 0f ? relicH + 6f : 0f) + (clueH > 0f ? clueH + 6f : 0f) + 8f;
            y += statusH + 10f;

            // Outcome banner
            float outcomeH = 0f;
            if (!string.IsNullOrWhiteSpace(m.OutcomeText))
            {
                outcomeH = MeasureWrappedHeight(mg, m.OutcomeText, fSmall, contentW) + 16f;
                y += outcomeH + 10f;
            }

            // Story / Narration + Scene panel
            float storyInnerH = 0f;
            float narH = 0f, openH = 0f, brH = 0f, sceneH = 0f;
            if (!string.IsNullOrWhiteSpace(m.Narration))
            {
                narH = MeasureWrappedHeight(mg, "✦ " + m.Narration, fNar, contentW);
                storyInnerH += narH + 8f;
            }
            if (!string.IsNullOrWhiteSpace(m.OpeningNote))
            {
                openH = MeasureWrappedHeight(mg, m.OpeningNote, fSmall, contentW);
                storyInnerH += openH + 6f;
            }
            if (!string.IsNullOrWhiteSpace(m.BranchNote))
            {
                brH = MeasureWrappedHeight(mg, "◈ " + m.BranchNote, fSmall, contentW);
                storyInnerH += brH + 6f;
            }
            if (!string.IsNullOrWhiteSpace(m.SceneText))
            {
                sceneH = MeasureWrappedHeight(mg, m.SceneText, fBody, contentW);
                storyInnerH += sceneH + 4f;
            }
            float storyBoxH = Math.Max(36f, storyInnerH + 20f);
            if (storyInnerH > 0f) y += storyBoxH + 10f;

            // Build unified option card list (OptionCards preferred, fallback OptionLines)
            var cards = new List<AdventureOptionCard>();
            if (m.OptionCards != null && m.OptionCards.Count > 0)
                cards.AddRange(m.OptionCards);
            else if (m.OptionLines != null)
            {
                for (int i = 0; i < m.OptionLines.Count; i++)
                {
                    var ol = m.OptionLines[i];
                    cards.Add(new AdventureOptionCard
                    {
                        Num = ol.Item1,
                        Label = ol.Item2,
                        RiskTag = ol.Item3,
                        RiskLevel = (ol.Item3 != null && ol.Item3.IndexOf("以小博大", StringComparison.Ordinal) >= 0) ? "bet" : "mid",
                        HintLine = ""
                    });
                }
            }

            // Ending or Rich 2-Line Option Cards
            float endingH = 0f, eTitleH = 0f, tarotBannerH = 0f;
            string tarotMsg = "";
            var optTopHeights = new List<float>();
            var optSubHeights = new List<float>();
            var optHeights = new List<float>();
            bool hasQuickDock = !m.IsFinished && m.QuickActions != null && m.QuickActions.Count > 0;
            float qaHeaderH = 22f, qaTileH = 46f, qaGapX = 8f, qaGapY = 7f, qaBoxH = 0f;
            float freeBoxH = 0f;
            if (m.IsFinished)
            {
                eTitleH = string.IsNullOrWhiteSpace(m.EndingTitle) ? 0f : MeasureWrappedHeight(mg, m.EndingTitle, fSub, contentW);
                float eBodyH = MeasureWrappedHeight(mg, m.EndingBody, fBody, contentW);
                endingH = eTitleH + (eTitleH > 0f ? 6f : 0f) + eBodyH + 24f;
                y += endingH + 10f;
                if (m.UnlockedTarotId >= 0 && m.UnlockedTarotId < TarotDeck.Length)
                {
                    var tdMeas = TarotDeck[m.UnlockedTarotId];
                    int dupC = m.UnlockedTarotDupCoins > 0 ? m.UnlockedTarotDupCoins : TarotDuplicateCoins;
                    tarotMsg = m.UnlockedTarotIsNew
                        ? ("★ 点亮塔罗星牌【" + tdMeas.Numeral + " · " + tdMeas.Name + "】！发送 /牌面 查看全图鉴" + (m.UnlockedTarotCompletedSet ? "（全套8张集齐！下次出海获【星穹护符】！）" : ""))
                        : ("✦ 抽到重复塔罗【" + tdMeas.Numeral + " · " + tdMeas.Name + "】自动折算 +" + dupC + " 币！发送 /牌面 查看图鉴");
                    tarotBannerH = Math.Max(42f, MeasureWrappedHeight(mg, tarotMsg, fBadge, innerW - 28) + 18f);
                    y += tarotBannerH + 10f;
                }
            }
            else
            {
                float relicChipW = mg.MeasureString("★ 必掉遗物", fBadge).Width + 22f;
                for (int i = 0; i < cards.Count; i++)
                {
                    var oc = cards[i];
                    float bw = string.IsNullOrEmpty(oc.RiskTag) ? 0f : (mg.MeasureString(SafeCardText(oc.RiskTag), fBadge).Width + 22f);
                    float textW = Math.Max(160f, innerW - 56f - bw);
                    float topH = Math.Max(22f, MeasureWrappedHeight(mg, oc.Label, fOpt, (int)textW));
                    float subAvailW = Math.Max(140f, innerW - 54f - (oc.DropsRelic ? relicChipW : 0f));
                    float hintTextH = !string.IsNullOrEmpty(oc.HintLine) ? MeasureWrappedHeight(mg, oc.HintLine, fBadge, (int)subAvailW) : 0f;
                    float subH = (oc.DropsRelic || hintTextH > 0f) ? Math.Max(oc.DropsRelic ? 20f : 16f, hintTextH) : 0f;
                    float oh = 12f + topH + (subH > 0f ? (4f + subH) : 0f) + 8f;
                    optTopHeights.Add(topH);
                    optSubHeights.Add(subH);
                    optHeights.Add(oh);
                    y += oh + 7f;
                }
                if (hasQuickDock)
                {
                    int qaRows = (m.QuickActions.Count + 1) / 2;
                    qaBoxH = 10f + qaHeaderH + 6f + qaRows * qaTileH + Math.Max(0, qaRows - 1) * qaGapY + 12f;
                    y += qaBoxH + 8f;
                }
                freeBoxH = 54f;
                y += freeBoxH + 8f;
            }

            float footerH = (!hasQuickDock && !string.IsNullOrWhiteSpace(m.FooterHints))
                ? Math.Max(22f, MeasureWrappedHeight(mg, m.FooterHints, fBadge, innerW) + 4f) : 0f;
            if (footerH > 0f)
                y += footerH + 8f;
            y += 18f;

            int H = Math.Max(220, (int)Math.Ceiling(y));
            using (var bmp = NewCardBitmap(W, H))
            {
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                Color themeAccent = TarotDeck[Math.Abs(m.ThemeIndex) % TarotDeck.Length].Accent;
                DrawConstellationBackdrop(g, W, H, m.ThemeIndex, themeAccent);

                float cy = 24f;
                // Header: Arc title + Job chip
                string jobBadge = m.Job + (m.HasTarotCharm ? " · ✦星穹护符" : "");
                float jbW = g.MeasureString(SafeCardText(jobBadge), fBadge).Width + 18f;
                using (var bTitle = new SolidBrush(Color.FromArgb(248, 224, 152)))
                    DrawClippedLine(g, "✦ " + m.ArcTitle, fTitle, bTitle, new RectangleF(padX, cy, innerW - jbW - 10f, 26f));

                DrawPill(g, W - padX - jbW, cy + 2f, jobBadge, fBadge,
                    Color.FromArgb(165, 28, 42, 82), Color.FromArgb(150, 232, 196, 114), Color.FromArgb(245, 226, 166), 22f);
                cy += 28f;

                // Subtitle: Act title + totalActs star dots
                string actHead = "第 " + Math.Min(totalActs, m.ActIndex + 1) + "/" + totalActs + " 幕 · " + m.ActTitle;
                float dotsTotalW = totalActs * 18f - 6f;
                float dotStartX = W - padX - dotsTotalW;
                using (var bSub = new SolidBrush(Color.FromArgb(196, 220, 250)))
                    DrawClippedLine(g, actHead, fSub, bSub, new RectangleF(padX, cy, innerW - dotsTotalW - 14f, 22f));

                for (int d = 0; d < totalActs; d++)
                {
                    float dx = dotStartX + d * 18f;
                    bool done = m.IsFinished || d < m.ActIndex;
                    bool cur = !m.IsFinished && d == m.ActIndex;
                    Color dc = cur ? Color.FromArgb(250, 214, 114) : (done ? Color.FromArgb(116, 226, 184) : Color.FromArgb(80, 120, 168));
                    using (var db = new SolidBrush(dc))
                        g.FillEllipse(db, dx, cy + 5f, cur ? 10f : 8f, cur ? 10f : 8f);
                    if (d < totalActs - 1)
                    {
                        using (var dp = new Pen(Color.FromArgb(85, 168, 196, 235), 1.2f))
                            g.DrawLine(dp, dx + 9f, cy + 9f, dx + 18f, cy + 9f);
                    }
                }
                cy += 24f;

                // Anomaly strip
                if (anomH > 0f)
                {
                    DrawGlassPanel(g, new RectangleF(padX, cy, innerW, anomH),
                        Color.FromArgb(158, 16, 24, 58), Color.FromArgb(135, m.AnomalyAccent.R, m.AnomalyAccent.G, m.AnomalyAccent.B), 8f);
                    using (var brAn = new SolidBrush(m.AnomalyAccent))
                        g.DrawString(SafeCardText(anomLine), fBadge, brAn, new RectangleF(padX + 12f, cy + 6f, contentW, anomH - 8f));
                    cy += anomH + 8f;
                }

                // Status dashboard panel
                DrawGlassPanel(g, new RectangleF(padX, cy, innerW, statusH),
                    Color.FromArgb(168, 14, 23, 52), Color.FromArgb(95, 118, 164, 228), 10f);
                float sx = padX + 12f, sy = cy + 10f;
                DrawStatBar(g, sx, sy, 118f, "♥ 体力", m.Health, m.HealthMax, Color.FromArgb(236, 98, 118), fBadge);
                DrawStatBar(g, sx + 128f, sy, 118f, "◎ 氧气", m.Oxygen, m.OxygenMax, Color.FromArgb(86, 194, 246), fBadge);

                // Pills on top right of status bar (generous spacing for 3-digit loot + stake)
                float px = sx + 258f;
                px += DrawPill(g, px, sy + 2f, "✦灵 " + m.Spark, fBadge,
                    m.Empowered ? Color.FromArgb(180, 40, 88, 128) : Color.FromArgb(150, 22, 34, 68),
                    Color.FromArgb(140, 134, 206, 255), Color.FromArgb(186, 234, 255)) + 5f;
                px += DrawPill(g, px, sy + 2f, "饭团 " + m.Potions, fBadge,
                    Color.FromArgb(150, 30, 42, 68), Color.FromArgb(110, 180, 208, 240), Color.FromArgb(228, 238, 252)) + 5f;
                px += DrawPill(g, px, sy + 2f, "袋 " + m.Loot + "币", fBadge,
                    Color.FromArgb(170, 56, 42, 16), Color.FromArgb(165, 236, 196, 102), Color.FromArgb(250, 224, 144)) + 5f;
                if (m.ExtraStake > 0)
                    DrawPill(g, px, sy + 2f, "码 " + m.ExtraStake, fBadge,
                        Color.FromArgb(170, 68, 24, 52), Color.FromArgb(165, 242, 142, 186), Color.FromArgb(255, 204, 226));

                float metaY = sy + 34f;
                if (buffH > 0f)
                {
                    float bx = sx;
                    if (m.IsFinalSecondChance)
                        bx += DrawPill(g, bx, metaY, "🔥 终局绝境·最后1次", fBadge,
                            Color.FromArgb(190, 96, 26, 22), Color.FromArgb(200, 255, 138, 96), Color.FromArgb(255, 222, 186), 20f) + 6f;
                    if (m.IsExhausted)
                        bx += DrawPill(g, bx, metaY, "⚠ 力竭(-6%)", fBadge,
                            Color.FromArgb(185, 86, 24, 38), Color.FromArgb(190, 246, 118, 136), Color.FromArgb(255, 198, 208), 20f) + 6f;
                    if (m.HasIronAnchorBoost)
                        bx += DrawPill(g, bx, metaY, "⚓ 铁锚反击(+10%)", fBadge,
                            Color.FromArgb(180, 62, 46, 16), Color.FromArgb(185, 246, 206, 110), Color.FromArgb(255, 232, 158), 20f) + 6f;
                    if (m.StarSandActive)
                        bx += DrawPill(g, bx, metaY, "✦ 幸运星砂(+10%)", fBadge,
                            Color.FromArgb(175, 42, 36, 76), Color.FromArgb(160, 198, 172, 255), Color.FromArgb(228, 212, 255), 20f) + 6f;
                    if (m.CheerBonus > 0)
                        bx += DrawPill(g, bx, metaY, "📣 群友应援(+" + m.CheerBonus + "%)", fBadge,
                            Color.FromArgb(175, 24, 56, 62), Color.FromArgb(160, 114, 232, 196), Color.FromArgb(184, 252, 228), 20f) + 6f;
                    if (!string.IsNullOrWhiteSpace(m.FreeformNote))
                    {
                        bool badN = m.FreeformNote.IndexOf("⚠", StringComparison.Ordinal) >= 0 || m.FreeformNote.IndexOf("⛔", StringComparison.Ordinal) >= 0;
                        DrawPill(g, bx, metaY, m.FreeformNote, fBadge,
                            badN ? Color.FromArgb(185, 86, 24, 38) : Color.FromArgb(175, 24, 48, 76),
                            badN ? Color.FromArgb(185, 246, 118, 136) : Color.FromArgb(160, 144, 208, 255),
                            badN ? Color.FromArgb(255, 196, 206) : Color.FromArgb(212, 236, 255), 20f);
                    }
                    metaY += buffH + 6f;
                }
                if (relicH > 0f)
                {
                    using (var brR = new SolidBrush(Color.FromArgb(216, 234, 255)))
                        g.DrawString(SafeCardText("遗物用法：" + m.Relics), fSmall, brR, new RectangleF(sx, metaY, contentW, relicH + 4f));
                    metaY += relicH + 6f;
                }
                if (clueH > 0f)
                {
                    using (var brC = new SolidBrush(Color.FromArgb(164, 226, 206)))
                        g.DrawString(SafeCardText("已得线索：" + m.Clues), fSmall, brC, new RectangleF(sx, metaY, contentW, clueH + 4f));
                }
                cy += statusH + 10f;

                // Outcome banner
                if (outcomeH > 0f)
                {
                    Color obg, obd, otx;
                    if (m.OutcomeKind == "ok") { obg = Color.FromArgb(175, 16, 56, 48); obd = Color.FromArgb(170, 92, 218, 164); otx = Color.FromArgb(184, 248, 214); }
                    else if (m.OutcomeKind == "fail" || m.OutcomeKind == "wipe") { obg = Color.FromArgb(175, 64, 20, 32); obd = Color.FromArgb(180, 238, 106, 124); otx = Color.FromArgb(255, 198, 204); }
                    else { obg = Color.FromArgb(165, 28, 38, 72); obd = Color.FromArgb(150, 234, 198, 118); otx = Color.FromArgb(246, 226, 172); }

                    DrawGlassPanel(g, new RectangleF(padX, cy, innerW, outcomeH), obg, obd, 8f);
                    using (var brO = new SolidBrush(otx))
                        g.DrawString(SafeCardText(m.OutcomeText), fSmall, brO, new RectangleF(padX + 12f, cy + 8f, contentW, outcomeH - 12f));
                    cy += outcomeH + 10f;
                }

                // Story & Scene panel
                if (storyInnerH > 0f)
                {
                    DrawGlassPanel(g, new RectangleF(padX, cy, innerW, storyBoxH),
                        Color.FromArgb(158, 16, 24, 54), Color.FromArgb(95, 218, 186, 114), 10f);
                    float ty = cy + 10f;
                    if (narH > 0f)
                    {
                        using (var brN = new SolidBrush(Color.FromArgb(252, 238, 192)))
                            g.DrawString(SafeCardText("✦ " + m.Narration), fNar, brN, new RectangleF(padX + 12f, ty, contentW, narH + 4f));
                        ty += narH + 8f;
                    }
                    if (openH > 0f)
                    {
                        using (var brOp = new SolidBrush(Color.FromArgb(178, 206, 242)))
                            g.DrawString(SafeCardText(m.OpeningNote), fSmall, brOp, new RectangleF(padX + 12f, ty, contentW, openH + 4f));
                        ty += openH + 6f;
                    }
                    if (brH > 0f)
                    {
                        using (var brBr = new SolidBrush(Color.FromArgb(158, 224, 210)))
                            g.DrawString(SafeCardText("◈ " + m.BranchNote), fSmall, brBr, new RectangleF(padX + 12f, ty, contentW, brH + 4f));
                        ty += brH + 6f;
                    }
                    if (sceneH > 0f)
                    {
                        using (var brSc = new SolidBrush(Color.FromArgb(230, 238, 252)))
                            g.DrawString(SafeCardText(m.SceneText), fBody, brSc, new RectangleF(padX + 12f, ty, contentW, sceneH + 4f));
                    }
                    cy += storyBoxH + 10f;
                }

                // Ending or Rich 2-Line Options + Freeform
                if (m.IsFinished)
                {
                    bool wipe = m.OutcomeKind == "wipe" || m.OutcomeKind == "fail";
                    Color eBg = wipe ? Color.FromArgb(180, 54, 18, 30) : Color.FromArgb(180, 22, 46, 58);
                    Color eBd = wipe ? Color.FromArgb(185, 238, 108, 126) : Color.FromArgb(195, 242, 204, 114);
                    DrawGlassPanel(g, new RectangleF(padX, cy, innerW, endingH), eBg, eBd, 10f);
                    float ey = cy + 11f;
                    if (eTitleH > 0f)
                    {
                        using (var brET = new SolidBrush(wipe ? Color.FromArgb(255, 186, 194) : Color.FromArgb(250, 224, 134)))
                            g.DrawString(SafeCardText(m.EndingTitle), fSub, brET, new RectangleF(padX + 12f, ey, contentW, eTitleH + 2f));
                        ey += eTitleH + 6f;
                    }
                    using (var brEB = new SolidBrush(Color.FromArgb(236, 244, 255)))
                        g.DrawString(SafeCardText(m.EndingBody), fBody, brEB, new RectangleF(padX + 12f, ey, contentW, cy + endingH - ey - 8f));
                    cy += endingH + 10f;

                    if (tarotBannerH > 0f)
                    {
                        var td = TarotDeck[m.UnlockedTarotId];
                        DrawGlassPanel(g, new RectangleF(padX, cy, innerW, tarotBannerH),
                            Color.FromArgb(185, 34, 26, 62), td.Accent, 10f);
                        using (var brT = new SolidBrush(Color.FromArgb(250, 232, 166)))
                        using (var sfV = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
                            g.DrawString(SafeCardText(tarotMsg), fBadge, brT, new RectangleF(padX + 14f, cy, innerW - 28f, tarotBannerH), sfV);
                        cy += tarotBannerH + 10f;
                    }
                }
                else
                {
                    for (int i = 0; i < cards.Count; i++)
                    {
                        var oc = cards[i];
                        float oh = optHeights[i];
                        float topH = optTopHeights[i];
                        float subH = optSubHeights[i];

                        Color oBg, oBd, pBg, pTx;
                        RiskPalette(oc.RiskLevel, out oBg, out oBd, out pBg, out pTx);
                        DrawGlassPanel(g, new RectangleF(padX, cy, innerW, oh), oBg, oBd, 9f);

                        // Number circle
                        var cRect = new RectangleF(padX + 10f, cy + (oh - 22f) / 2f, 22f, 22f);
                        using (var cb = new SolidBrush(oc.RiskLevel == "bet" ? Color.FromArgb(244, 154, 188) : (oc.DropsRelic ? Color.FromArgb(202, 162, 255) : Color.FromArgb(236, 200, 114))))
                            g.FillEllipse(cb, cRect);
                        using (var cText = new SolidBrush(Color.FromArgb(14, 20, 42)))
                        using (var sfC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                            g.DrawString(oc.Num.ToString(CultureInfo.InvariantCulture), fBadge, cText, cRect, sfC);

                        float bw = 0f;
                        if (!string.IsNullOrEmpty(oc.RiskTag))
                        {
                            bw = g.MeasureString(SafeCardText(oc.RiskTag), fBadge).Width + 18f;
                            DrawPill(g, W - padX - 10f - bw, cy + 9f, oc.RiskTag, fBadge,
                                pBg, Color.FromArgb(135, pTx.R, pTx.G, pTx.B), pTx, 21f);
                        }

                        float lblW = innerW - 44f - (bw > 0 ? bw + 14f : 10f);
                        using (var brLbl = new SolidBrush(Color.FromArgb(242, 246, 255)))
                            g.DrawString(SafeCardText(oc.Label), fOpt, brLbl, new RectangleF(padX + 40f, cy + 9f, lblW, topH + 2f));

                        if (subH > 0f)
                        {
                            float subY = cy + 12f + topH + 2f;
                            float hx = padX + 40f;
                            if (oc.DropsRelic)
                            {
                                float rw = DrawPill(g, hx, subY, "★ 必掉遗物", fBadge,
                                    Color.FromArgb(190, 56, 30, 88), Color.FromArgb(210, 212, 164, 255), Color.FromArgb(248, 224, 146), 19f);
                                hx += rw + 8f;
                            }
                            if (!string.IsNullOrEmpty(oc.HintLine))
                            {
                                Color hCol = oc.RiskLevel == "bet" ? Color.FromArgb(244, 186, 214)
                                    : (oc.RiskLevel == "safe" ? Color.FromArgb(164, 238, 206) : Color.FromArgb(176, 208, 242));
                                using (var brHint = new SolidBrush(hCol))
                                    g.DrawString(SafeCardText(oc.HintLine), fBadge, brHint, new RectangleF(hx, subY + 1f, W - padX - 12f - hx, subH + 2f));
                            }
                        }

                        cy += oh + 7f;
                    }

                    // Prominent Quick-Actions Dock (4 饭团 / 5 灵光 / 6 加注 / 7 氧气瓶 / 8 星砂 / 0 撤离)
                    if (hasQuickDock)
                    {
                        DrawGlassPanel(g, new RectangleF(padX, cy, innerW, qaBoxH),
                            Color.FromArgb(165, 16, 26, 58), Color.FromArgb(155, 226, 192, 118), 10f);
                        using (var brQH = new SolidBrush(Color.FromArgb(250, 222, 140)))
                            DrawClippedLine(g, "✦ 随身道具 · 加注契约 · 撤离（直接回复数字即可使用）", fBadge, brQH, new RectangleF(padX + 12f, cy + 8f, contentW, qaHeaderH));
                        float tileStartY = cy + 10f + qaHeaderH + 6f;
                        float colW = (contentW - qaGapX) / 2f;
                        int qaCnt = m.QuickActions.Count;
                        for (int qi = 0; qi < qaCnt; qi++)
                        {
                            var qa = m.QuickActions[qi];
                            int row = qi / 2;
                            int col = qi % 2;
                            bool fullRow = (qaCnt % 2 == 1) && (qi == qaCnt - 1);
                            float tx = padX + 12f + (fullRow ? 0f : col * (colW + qaGapX));
                            float ty = tileStartY + row * (qaTileH + qaGapY);
                            float tw = fullRow ? contentW : colW;

                            Color qBg, qBd, qBadge, qTitle, qSub;
                            QuickActionPalette(qa.Theme, out qBg, out qBd, out qBadge, out qTitle, out qSub);
                            DrawGlassPanel(g, new RectangleF(tx, ty, tw, qaTileH), qBg, qBd, 8f);

                            var kRect = new RectangleF(tx + 9f, ty + (qaTileH - 26f) / 2f, 26f, 26f);
                            using (var brKB = new SolidBrush(qBadge))
                                g.FillEllipse(brKB, kRect);
                            using (var brKT = new SolidBrush(Color.FromArgb(16, 20, 36)))
                            using (var sfKC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                                g.DrawString(SafeCardText(qa.Key), fOpt, brKT, kRect, sfKC);

                            float textX = tx + 42f;
                            float textW = Math.Max(40f, tw - 50f);
                            using (var brQT = new SolidBrush(qTitle))
                                DrawClippedLine(g, qa.Title, fOpt, brQT, new RectangleF(textX, ty + 5f, textW, 18f));
                            using (var brQS = new SolidBrush(qSub))
                                DrawClippedLine(g, qa.Effect, fBadge, brQS, new RectangleF(textX, ty + 23f, textW, 18f));
                        }
                        cy += qaBoxH + 8f;
                    }

                    // Highlighted Freeform DM guidance box
                    DrawGlassPanel(g, new RectangleF(padX, cy, innerW, freeBoxH),
                        Color.FromArgb(148, 24, 28, 66), Color.FromArgb(165, 232, 196, 114), 9f, true);
                    using (var brFT = new SolidBrush(Color.FromArgb(248, 218, 134)))
                        DrawClippedLine(g, "✦ 自由行动（AI 主持实时判词 · 第2~4幕高危自创也可掉遗物）", fBadge, brFT, new RectangleF(padX + 12f, cy + 7f, contentW, 18f));
                    using (var brFB = new SolidBrush(Color.FromArgb(204, 224, 248)))
                        DrawClippedLine(g, "直接发「行动 你的点子」或「试试 你的点子」（例：行动让鱼鱼装晕引开守卫我去摸钥匙）", fSmall, brFB, new RectangleF(padX + 12f, cy + 28f, contentW, 20f));
                    cy += freeBoxH + 8f;
                }

                if (footerH > 0f)
                {
                    using (var brF = new SolidBrush(Color.FromArgb(184, 208, 240)))
                    using (var sfF = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        g.DrawString(SafeCardText(m.FooterHints), fBadge, brF, new RectangleF(padX, cy, innerW, footerH), sfF);
                }
            }
            using (var ms = new MemoryStream())
            {
                bmp.Save(ms, ImageFormat.Png);
                return ms.ToArray();
            }
            }
        }
    }

    // ==================== 2. /牌面 星座塔罗图鉴卡片 PNG ====================

}
