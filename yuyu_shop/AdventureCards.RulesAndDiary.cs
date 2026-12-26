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
    public static byte[] RenderAdventureRulesCardPng(string prefix, int dailyLimit)
    {
        const int W = 700;
        const int padX = 28;
        int innerW = W - padX * 2;
        int contentW = innerW - 24;

        var relicItems = new[]
        {
            Tuple.Create("磁力捞钩", "前两次成功摸宝各额外 +2 币"),
            Tuple.Create("水母气囊", "单限1次：氧气归零续命 2 氧"),
            Tuple.Create("回声海螺", "交涉/对话 +7%，失手减免 1 耗氧"),
            Tuple.Create("潮汐提灯", "侦查/撬锁检定 +7%"),
            Tuple.Create("万能铜匙", "撬锁 +10%，失手减免 2 点扣体"),
            Tuple.Create("铁锚护符", "伤-1(底1)；体≤3免力竭+10%"),
            Tuple.Create("老千筹码", "单限1次：掷出90+失手自动翻面重判"),
            Tuple.Create("珊瑚罗盘", "第6幕高危通关额外 +4 币")
        };

        var outCmds = new[]
        {
            Tuple.Create(prefix + "冒险 [职业]", "20币开局（每日限 " + dailyLimit + " 局）"),
            Tuple.Create(prefix + "购买 氧气瓶|星砂|饭团", "8/8/7币，各限存 3 个"),
            Tuple.Create(prefix + "行囊", "查便携补给与剩余库存"),
            Tuple.Create(prefix + "牌面 / " + prefix + "战绩", "8星穹塔罗与生涯称号"),
            Tuple.Create(prefix + "助威", "围观下潜送 +4% 士气加护")
        };

        var inCmds = new[]
        {
            Tuple.Create("1～3", "选择本幕路线或行动"),
            Tuple.Create("行动/试试/>+内容", "AI 实时判词自由破局"),
            Tuple.Create("4 / 5", "4 饭团(+4体+1氧) · 5 灵光"),
            Tuple.Create("6 / 加注 10~40", "前2幕加码（险胜翻1.8x）"),
            Tuple.Create("7 / 8", "7 氧气瓶(+2氧) · 8 星砂(+10%)"),
            Tuple.Create("0 / 撤离 · 状态/装备", "安全退场或查当前局势")
        };

        string intro1 = "每次下潜轮换 8 大主题×6 幕剧本，同会话限 1 位玩家下潜；体力扛失手负伤，氧气决定水下倒计时：";
        string resNotice = "♥ 体力：失手负伤主扣体力（体≤2【⚠力竭 -6%】，归零遇险）  ｜  ◎ 氧气：进下幕固定 -1 氧（仅高危/博大/第6幕/大失败额外扣氧，归零窒息）";
        string mechText = "• 选项标明动作类型、【⚡职业专精】与【★必掉遗物】；d100 掷出 1~5【✦大成功】(灵光+1 或 回1氧)，96~100【💥大失败】。\n"
            + "• 第 4~5 幕累计 ≥2 线索获【◆线索洞察】+4%；自由破局若敷衍摆烂或复读老招，将被降率并清零收益！\n"
            + "• 第 6 幕高危失手若血氧存活，触发【🔥终局绝境】：可残血二搏 1 次（成则契约1.25x+65%终局赏+新塔罗）或带伤撤离保 55% 战利品！";
        string tarotText = "打通第 6 幕高危路线【保底点亮未收集塔罗】（集齐后重复折 +" + TarotHighRiskDupCoins + " 币）；稳妥收手随机抽 1 张（重复 +" + TarotDuplicateCoins + " 币）。"
            + "集齐 8 张出海自动获赠【星穹护符】（氧气上限 +1，发 " + prefix + "牌面 查看）！";

        using (var fTitle = CardFont(13.5f, FontStyle.Bold))
        using (var fSec = CardFont(10f, FontStyle.Bold))
        using (var fJob = CardFont(9.2f, FontStyle.Bold))
        using (var fBody = CardFont(8.8f, FontStyle.Regular))
        using (var fBadge = CardFont(8.2f, FontStyle.Bold))
        using (var measBmp = NewCardBitmap(1, 1))
        using (var mg = Graphics.FromImage(measBmp))
        {
            mg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            float y = 24f + 32f;

            // Section 1: Jobs + dual-resource bar
            float intro1H = MeasureWrappedHeight(mg, intro1, fBody, contentW);
            float jobRowH = 58f;
            float resTextH = MeasureWrappedHeight(mg, resNotice, fBadge, contentW - 18);
            float resStripH = resTextH + 12f;
            float sec1H = 30f + intro1H + 8f + jobRowH + 8f + resStripH + 11f;
            y += sec1H + 9f;

            // Section 2: Full Commands & In-Game Shortcuts (2 columns)
            float cmdColW = (contentW - 10f) / 2f;
            float outBodyH = outCmds.Length * 22f;
            float inBodyH = inCmds.Length * 22f;
            float subColH = 26f + Math.Max(outBodyH, inBodyH) + 8f;
            float sec2H = 32f + subColH + 10f;
            y += sec2H + 9f;

            // Section 3: Mechanics
            float sec3BodyH = MeasureWrappedHeight(mg, mechText, fBody, contentW);
            float sec3H = 30f + sec3BodyH + 11f;
            y += sec3H + 9f;

            // Section 4: 8-Relic Grid (2x4)
            float cellH = 26f, cellGapY = 5f;
            float sec4H = 32f + 4 * cellH + 3 * cellGapY + 10f;
            y += sec4H + 9f;

            // Section 5: 6-Anomaly Grid (2x3)
            float anomCellH = 48f;
            float sec5H = 32f + 3 * anomCellH + 2 * cellGapY + 10f;
            y += sec5H + 9f;

            // Section 6: Tarot
            float sec6BodyH = MeasureWrappedHeight(mg, tarotText, fBody, contentW);
            float sec6H = 30f + sec6BodyH + 11f;
            y += sec6H + 12f;

            int H = Math.Max(320, (int)Math.Ceiling(y));
            using (var bmp = NewCardBitmap(W, H))
            {
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                DrawConstellationBackdrop(g, W, H, 2, Color.FromArgb(84, 226, 212));

                string costPill = AdventureEntryCost + " 币/局 · 每日限 " + dailyLimit + " 局";
                float cpW = g.MeasureString(SafeCardText(costPill), fBadge).Width + 18f;
                using (var brT = new SolidBrush(Color.FromArgb(248, 224, 152)))
                    DrawClippedLine(g, "✦ 深海秘航 · 全指令与冒险规则指南", fTitle, brT, new RectangleF(padX, 22, innerW - cpW - 10f, 26));
                DrawPill(g, W - padX - cpW, 24, costPill, fBadge,
                    Color.FromArgb(170, 50, 38, 16), Color.FromArgb(170, 238, 198, 108), Color.FromArgb(250, 226, 152), 22f);

                float cy = 56f;
                // Section 1: Jobs & Dual Resources
                DrawGlassPanel(g, new RectangleF(padX, cy, innerW, sec1H),
                    Color.FromArgb(158, 14, 24, 54), Color.FromArgb(115, 120, 184, 242), 10f);
                using (var brS1 = new SolidBrush(Color.FromArgb(164, 224, 255)))
                    DrawClippedLine(g, "◈ 1. 起航、三大职业与双条资源（8 大剧本 × 6 幕）", fSec, brS1, new RectangleF(padX + 12f, cy + 7f, contentW, 20f));
                using (var brI1 = new SolidBrush(Color.FromArgb(224, 236, 252)))
                    g.DrawString(SafeCardText(intro1), fBody, brI1, new RectangleF(padX + 12f, cy + 29f, contentW, intro1H + 2f));

                float jGap = 8f;
                float jW = (contentW - jGap * 2f) / 3f;
                float jY = cy + 29f + intro1H + 8f;
                var jobs = new[]
                {
                    Tuple.Create("寻宝猎人", "体8 氧6 · 擅侦查/博弈\n起手【潮汐提灯】", Color.FromArgb(246, 206, 114)),
                    Tuple.Create("机械潜师", "体8 氧7 · 擅撬锁/强攻\n起手【铁锚护符】", Color.FromArgb(134, 206, 255)),
                    Tuple.Create("秘语学者", "体7 氧6 · 擅交涉/洞察\n起手【回声海螺】", Color.FromArgb(200, 168, 255))
                };
                for (int ji = 0; ji < jobs.Length; ji++)
                {
                    float jx = padX + 12f + ji * (jW + jGap);
                    DrawGlassPanel(g, new RectangleF(jx, jY, jW, jobRowH),
                        Color.FromArgb(170, 22, 34, 70), Color.FromArgb(115, jobs[ji].Item3.R, jobs[ji].Item3.G, jobs[ji].Item3.B), 8f);
                    using (var brJN = new SolidBrush(jobs[ji].Item3))
                        DrawClippedLine(g, jobs[ji].Item1, fJob, brJN, new RectangleF(jx + 10f, jY + 5f, jW - 20f, 18f));
                    using (var brJD = new SolidBrush(Color.FromArgb(212, 228, 248)))
                        g.DrawString(SafeCardText(jobs[ji].Item2), fBadge, brJD, new RectangleF(jx + 10f, jY + 23f, jW - 20f, 32f));
                }

                float resY = jY + jobRowH + 8f;
                DrawGlassPanel(g, new RectangleF(padX + 12f, resY, contentW, resStripH),
                    Color.FromArgb(175, 40, 20, 42), Color.FromArgb(125, 240, 146, 174), 7f);
                using (var brRes = new SolidBrush(Color.FromArgb(250, 222, 232)))
                    g.DrawString(SafeCardText(resNotice), fBadge, brRes, new RectangleF(padX + 21f, resY + 6f, contentW - 18f, resTextH + 2f));
                cy += sec1H + 9f;

                // Section 2: Full Commands & Shortcuts
                DrawGlassPanel(g, new RectangleF(padX, cy, innerW, sec2H),
                    Color.FromArgb(158, 16, 26, 60), Color.FromArgb(135, 245, 162, 198), 10f);
                using (var brS2 = new SolidBrush(Color.FromArgb(248, 178, 212)))
                    DrawClippedLine(g, "✦ 2. 冒险全指令 & 局内快捷键速查", fSec, brS2, new RectangleF(padX + 12f, cy + 7f, contentW, 20f));

                float colY = cy + 32f;
                float leftX = padX + 12f;
                float rightX = leftX + cmdColW + 10f;
                DrawGlassPanel(g, new RectangleF(leftX, colY, cmdColW, subColH),
                    Color.FromArgb(165, 20, 30, 64), Color.FromArgb(95, 118, 198, 255), 8f);
                DrawGlassPanel(g, new RectangleF(rightX, colY, cmdColW, subColH),
                    Color.FromArgb(165, 20, 30, 64), Color.FromArgb(95, 246, 198, 114), 8f);

                using (var brLH = new SolidBrush(Color.FromArgb(148, 222, 255)))
                    DrawClippedLine(g, "◈ 局外与配套指令", fBadge, brLH, new RectangleF(leftX + 10f, colY + 5f, cmdColW - 20f, 18f));
                using (var brRH = new SolidBrush(Color.FromArgb(250, 224, 146)))
                    DrawClippedLine(g, "✦ 局内快捷按键", fBadge, brRH, new RectangleF(rightX + 10f, colY + 5f, cmdColW - 20f, 18f));

                for (int ci = 0; ci < outCmds.Length; ci++)
                {
                    float rowY = colY + 26f + ci * 22f;
                    using (var brK = new SolidBrush(Color.FromArgb(158, 228, 255)))
                        DrawClippedLine(g, outCmds[ci].Item1, fBadge, brK, new RectangleF(leftX + 10f, rowY, 138f, 20f));
                    using (var brV = new SolidBrush(Color.FromArgb(218, 232, 250)))
                        DrawClippedLine(g, outCmds[ci].Item2, fBadge, brV, new RectangleF(leftX + 150f, rowY, cmdColW - 158f, 20f));
                }
                for (int ci = 0; ci < inCmds.Length; ci++)
                {
                    float rowY = colY + 26f + ci * 22f;
                    using (var brK = new SolidBrush(Color.FromArgb(250, 226, 154)))
                        DrawClippedLine(g, inCmds[ci].Item1, fBadge, brK, new RectangleF(rightX + 10f, rowY, 118f, 20f));
                    using (var brV = new SolidBrush(Color.FromArgb(218, 232, 250)))
                        DrawClippedLine(g, inCmds[ci].Item2, fBadge, brV, new RectangleF(rightX + 130f, rowY, cmdColW - 138f, 20f));
                }
                cy += sec2H + 9f;

                // Section 3: Risk, Crits & Freeform
                DrawGlassPanel(g, new RectangleF(padX, cy, innerW, sec3H),
                    Color.FromArgb(158, 14, 24, 54), Color.FromArgb(120, 118, 198, 255), 10f);
                using (var brS3 = new SolidBrush(Color.FromArgb(132, 208, 255)))
                    DrawClippedLine(g, "◈ 3. 风险分级、大成功/大失败与自由破局", fSec, brS3, new RectangleF(padX + 12f, cy + 7f, contentW, 20f));
                using (var brBd3 = new SolidBrush(Color.FromArgb(228, 238, 252)))
                    g.DrawString(SafeCardText(mechText), fBody, brBd3, new RectangleF(padX + 12f, cy + 29f, contentW, sec3BodyH + 4f));
                cy += sec3H + 9f;

                // Section 4: 8 Relics 2x4 Grid
                float rColW = (contentW - 8f) / 2f;
                DrawGlassPanel(g, new RectangleF(padX, cy, innerW, sec4H),
                    Color.FromArgb(158, 18, 24, 58), Color.FromArgb(135, 198, 156, 255), 10f);
                using (var brS4 = new SolidBrush(Color.FromArgb(214, 184, 255)))
                    DrawClippedLine(g, "★ 4. 八大深海遗物速查（带 ★必掉遗物 处可获）", fSec, brS4, new RectangleF(padX + 12f, cy + 7f, contentW, 20f));
                for (int ri = 0; ri < relicItems.Length; ri++)
                {
                    int row = ri / 2, col = ri % 2;
                    float rx = padX + 12f + col * (rColW + 8f);
                    float ry = cy + 32f + row * (cellH + cellGapY);
                    DrawGlassPanel(g, new RectangleF(rx, ry, rColW, cellH),
                        Color.FromArgb(165, 22, 32, 66), Color.FromArgb(80, 174, 150, 236), 6f);
                    using (var brRN = new SolidBrush(Color.FromArgb(248, 224, 146)))
                        DrawClippedLine(g, "【" + relicItems[ri].Item1 + "】", fBadge, brRN, new RectangleF(rx + 6f, ry, 84f, cellH));
                    using (var brRD = new SolidBrush(Color.FromArgb(218, 234, 252)))
                        DrawClippedLine(g, relicItems[ri].Item2, fBadge, brRD, new RectangleF(rx + 88f, ry, rColW - 94f, cellH));
                }
                cy += sec4H + 9f;

                // Section 5: 6 Anomalies 2x3 Grid
                DrawGlassPanel(g, new RectangleF(padX, cy, innerW, sec5H),
                    Color.FromArgb(158, 14, 26, 56), Color.FromArgb(130, 84, 226, 212), 10f);
                using (var brS5 = new SolidBrush(Color.FromArgb(138, 236, 224)))
                    DrawClippedLine(g, "◈ 5. 开局随机深海异象（每局随机抽取 1 种海况规则）", fSec, brS5, new RectangleF(padX + 12f, cy + 7f, contentW, 20f));
                for (int ai = 0; ai < AbyssAnomalies.Length; ai++)
                {
                    var an = AbyssAnomalies[ai];
                    int row = ai / 2, col = ai % 2;
                    float ax = padX + 12f + col * (rColW + 8f);
                    float ay = cy + 32f + row * (anomCellH + cellGapY);
                    DrawGlassPanel(g, new RectangleF(ax, ay, rColW, anomCellH),
                        Color.FromArgb(165, 20, 30, 62), Color.FromArgb(100, an.Accent.R, an.Accent.G, an.Accent.B), 7f);
                    using (var brAN = new SolidBrush(an.Accent))
                        DrawClippedLine(g, "◈ " + an.Name, fBadge, brAN, new RectangleF(ax + 8f, ay + 4f, rColW - 16f, 15f));
                    using (var brAD = new SolidBrush(Color.FromArgb(218, 232, 250)))
                        g.DrawString(SafeCardText(an.ShortDesc), fBadge, brAD, new RectangleF(ax + 8f, ay + 19f, rColW - 16f, 28f));
                }
                cy += sec5H + 9f;

                // Section 6: Tarot
                DrawGlassPanel(g, new RectangleF(padX, cy, innerW, sec6H),
                    Color.FromArgb(158, 14, 24, 54), Color.FromArgb(135, 246, 210, 118), 10f);
                using (var brS6 = new SolidBrush(Color.FromArgb(246, 210, 118)))
                    DrawClippedLine(g, "★ 6. 星穹塔罗与满套【星穹护符】", fSec, brS6, new RectangleF(padX + 12f, cy + 7f, contentW, 20f));
                using (var brBd6 = new SolidBrush(Color.FromArgb(228, 238, 252)))
                    g.DrawString(SafeCardText(tarotText), fBody, brBd6, new RectangleF(padX + 12f, cy + 29f, contentW, sec6BodyH + 4f));
            }
            using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); return ms.ToArray(); }
            }
        }
    }

    // ==================== 8. /单飞 鱼鱼深海图文手账卡片 PNG ====================

    public static byte[] RenderSoloDiaryCardPng(SoloDiaryModel m)
    {
        const int W = 700;
        const int padX = 28;
        int innerW = W - padX * 2;
        int contentW = innerW - 24;

        Color tierBg, tierBd, tierAccent, tierTx;
        switch (m.OutcomeTier)
        {
            case "miracle":
                tierBg = Color.FromArgb(182, 54, 42, 16);
                tierBd = Color.FromArgb(220, 255, 214, 102);
                tierAccent = Color.FromArgb(255, 224, 118);
                tierTx = Color.FromArgb(255, 244, 202);
                break;
            case "great":
                tierBg = Color.FromArgb(178, 22, 48, 56);
                tierBd = Color.FromArgb(200, 118, 232, 198);
                tierAccent = Color.FromArgb(128, 242, 204);
                tierTx = Color.FromArgb(220, 255, 240);
                break;
            case "good":
                tierBg = Color.FromArgb(174, 22, 36, 68);
                tierBd = Color.FromArgb(185, 116, 194, 255);
                tierAccent = Color.FromArgb(132, 206, 255);
                tierTx = Color.FromArgb(224, 242, 255);
                break;
            case "small":
                tierBg = Color.FromArgb(172, 28, 34, 62);
                tierBd = Color.FromArgb(170, 184, 164, 246);
                tierAccent = Color.FromArgb(206, 184, 255);
                tierTx = Color.FromArgb(234, 228, 255);
                break;
            default: // empty
                tierBg = Color.FromArgb(178, 56, 22, 34);
                tierBd = Color.FromArgb(185, 238, 118, 142);
                tierAccent = Color.FromArgb(255, 164, 182);
                tierTx = Color.FromArgb(255, 214, 222);
                break;
        }

        using (var fTitle = CardFont(13.8f, FontStyle.Bold))
        using (var fSub = CardFont(9.8f, FontStyle.Bold))
        using (var fBody = CardFont(9.6f, FontStyle.Regular))
        using (var fSmall = CardFont(8.7f, FontStyle.Regular))
        using (var fBadge = CardFont(8.3f, FontStyle.Bold))
        using (var fStat = CardFont(10.8f, FontStyle.Bold))
        using (var measBmp = NewCardBitmap(1, 1))
        using (var mg = Graphics.FromImage(measBmp))
        {
            mg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            float y = 26f + 28f + 22f + 10f; // header

            // Gear banner height
            float gearDescH = !string.IsNullOrWhiteSpace(m.GearDesc) ? MeasureWrappedHeight(mg, m.GearDesc, fSmall, contentW - 10) : 0f;
            float charmH = !string.IsNullOrWhiteSpace(m.CharmNote) ? MeasureWrappedHeight(mg, m.CharmNote, fBadge, contentW - 10) : 0f;
            float gearBoxH = 38f + (gearDescH > 0f ? gearDescH + 6f : 0f) + (charmH > 0f ? charmH + 8f : 0f) + 8f;
            y += gearBoxH + 10f;

            // Timeline stages heights
            var stageTextHeights = new List<float>();
            float timelineInnerH = 26f;
            int stCount = m.Stages != null ? m.Stages.Count : 0;
            float stTextW = contentW - 44f;
            for (int i = 0; i < stCount; i++)
            {
                float th = Math.Max(22f, MeasureWrappedHeight(mg, m.Stages[i].Item3, fBody, (int)stTextW));
                stageTextHeights.Add(th);
                timelineInnerH += 22f + th + (i < stCount - 1 ? 14f : 6f);
            }
            float timelineBoxH = Math.Max(70f, timelineInnerH + 14f);
            y += timelineBoxH + 10f;

            // Fish-girl diary note box
            float noteH = 0f, noteBoxH = 0f;
            if (!string.IsNullOrWhiteSpace(m.AiNote))
            {
                noteH = MeasureWrappedHeight(mg, "“" + m.AiNote + "”", fBody, contentW - 12);
                noteBoxH = 28f + noteH + 14f;
                y += noteBoxH + 10f;
            }

            // Bottom settlement box
            float settleH = 68f;
            y += settleH + 20f;

            int H = Math.Max(320, (int)Math.Ceiling(y));
            using (var bmp = NewCardBitmap(W, H))
            {
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                DrawConstellationBackdrop(g, W, H, m.ThemeIndex, tierAccent);

                float cy = 24f;
                using (var brT = new SolidBrush(Color.FromArgb(248, 224, 146)))
                    DrawClippedLine(g, "✦ 鱼鱼的深海单飞手账", fTitle, brT, new RectangleF(padX, cy, 380f, 26f));

                string weatherPill = (string.IsNullOrEmpty(m.DateText) ? "" : m.DateText + " · ") + (m.WeatherTag ?? "微澜海流");
                float wpW = Math.Min(250f, g.MeasureString(SafeCardText(weatherPill), fBadge).Width + 20f);
                DrawPill(g, W - padX - wpW, cy + 2f, weatherPill, fBadge,
                    Color.FromArgb(180, 24, 34, 68), Color.FromArgb(150, tierAccent.R, tierAccent.G, tierAccent.B), tierAccent, 22f);
                cy += 28f;

                string subLine = "委托人：" + (string.IsNullOrEmpty(m.PlayerName) ? "神秘群友" : m.PlayerName)
                    + (string.IsNullOrEmpty(m.ZoneName) ? "" : ("  ·  前往海区：【" + m.ZoneName + "】"));
                using (var brSub = new SolidBrush(Color.FromArgb(190, 218, 248)))
                    DrawClippedLine(g, subLine, fSmall, brSub, new RectangleF(padX, cy, innerW, 20f));
                cy += 22f + 10f;

                // Gear banner
                DrawGlassPanel(g, new RectangleF(padX, cy, innerW, gearBoxH),
                    Color.FromArgb(164, 18, 28, 62), Color.FromArgb(145, tierAccent.R, tierAccent.G, tierAccent.B), 10f);
                float gx = padX + 12f;
                float gw1 = DrawPill(g, gx, cy + 10f, "出航遗物 · " + (m.GearName ?? "轻装空潜"), fBadge,
                    Color.FromArgb(190, 42, 32, 74), Color.FromArgb(185, 226, 186, 255), Color.FromArgb(250, 232, 168), 22f);
                if (!string.IsNullOrEmpty(m.GearTag))
                    DrawPill(g, gx + gw1 + 8f, cy + 10f, m.GearTag, fBadge,
                        Color.FromArgb(170, 24, 48, 68), Color.FromArgb(140, 128, 218, 255), Color.FromArgb(188, 236, 255), 22f);
                string costPill = "本次出航费 " + m.Cost + " " + m.CoinName;
                float cpW = g.MeasureString(SafeCardText(costPill), fBadge).Width + 18f;
                DrawPill(g, W - padX - 12f - cpW, cy + 10f, costPill, fBadge,
                    Color.FromArgb(180, 64, 38, 22), Color.FromArgb(180, 246, 198, 110), Color.FromArgb(255, 228, 156), 22f);
                if (gearDescH > 0f)
                {
                    using (var brGD = new SolidBrush(Color.FromArgb(216, 232, 252)))
                        g.DrawString(SafeCardText(m.GearDesc), fSmall, brGD, new RectangleF(gx + 2f, cy + 38f, contentW - 10f, gearDescH + 4f));
                }
                if (charmH > 0f)
                {
                    float chY = cy + 38f + (gearDescH > 0f ? gearDescH + 6f : 0f);
                    using (var brCh = new SolidBrush(Color.FromArgb(255, 224, 126)))
                        g.DrawString(SafeCardText(m.CharmNote), fBadge, brCh, new RectangleF(gx + 2f, chY, contentW - 10f, charmH + 4f));
                }
                cy += gearBoxH + 10f;

                // Timeline Journal Box
                DrawGlassPanel(g, new RectangleF(padX, cy, innerW, timelineBoxH),
                    Color.FromArgb(160, 14, 22, 52), Color.FromArgb(120, 152, 198, 248), 11f);
                using (var brTHdr = new SolidBrush(Color.FromArgb(248, 222, 140)))
                    DrawClippedLine(g, "◈ 潜航过程实录", fBadge, brTHdr, new RectangleF(padX + 14f, cy + 9f, contentW, 18f));

                float lineX = padX + 24f;
                float sy = cy + 34f;
                if (stCount > 1)
                {
                    float endLineY = cy + timelineBoxH - 28f;
                    using (var penRail = new Pen(Color.FromArgb(95, tierAccent.R, tierAccent.G, tierAccent.B), 2f))
                        g.DrawLine(penRail, lineX, sy + 10f, lineX, Math.Max(sy + 12f, endLineY));
                }
                for (int si = 0; si < stCount; si++)
                {
                    var st = m.Stages[si];
                    float th = stageTextHeights[si];
                    var nodeRect = new RectangleF(lineX - 10f, sy, 20f, 20f);
                    using (var brN = new SolidBrush(tierAccent))
                        g.FillEllipse(brN, nodeRect);
                    using (var brNT = new SolidBrush(Color.FromArgb(14, 20, 42)))
                    using (var sfNC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        g.DrawString("0" + (si + 1), fBadge, brNT, nodeRect, sfNC);

                    float tx = padX + 44f;
                    float tw = W - padX - 14f - tx;
                    string stHdr = (string.IsNullOrEmpty(st.Item1) ? "" : st.Item1 + " · ") + st.Item2;
                    using (var brSH = new SolidBrush(tierTx))
                        DrawClippedLine(g, stHdr, fSub, brSH, new RectangleF(tx, sy, tw, 20f));
                    using (var brSB = new SolidBrush(Color.FromArgb(228, 238, 252)))
                        g.DrawString(SafeCardText(st.Item3), fBody, brSB, new RectangleF(tx, sy + 22f, tw, th + 4f));

                    sy += 22f + th + (si < stCount - 1 ? 14f : 6f);
                }
                cy += timelineBoxH + 10f;

                // Fish-girl diary note box
                if (noteBoxH > 0f)
                {
                    DrawGlassPanel(g, new RectangleF(padX, cy, innerW, noteBoxH),
                        Color.FromArgb(164, 28, 24, 54), Color.FromArgb(145, 244, 198, 126), 10f, true);
                    using (var brNH = new SolidBrush(Color.FromArgb(248, 218, 134)))
                        DrawClippedLine(g, "✎ 鱼鱼随身小日记", fBadge, brNH, new RectangleF(padX + 14f, cy + 8f, contentW, 18f));
                    using (var brNB = new SolidBrush(Color.FromArgb(252, 240, 206)))
                        g.DrawString(SafeCardText("“" + m.AiNote + "”"), fBody, brNB, new RectangleF(padX + 16f, cy + 28f, contentW - 12f, noteH + 4f));
                    cy += noteBoxH + 10f;
                }

                // Bottom settlement strip
                DrawGlassPanel(g, new RectangleF(padX, cy, innerW, settleH), tierBg, tierBd, 10f);
                string netStr = m.NetDelta >= 0 ? ("+" + m.NetDelta) : m.NetDelta.ToString(CultureInfo.InvariantCulture);
                string topStat = "出航费 -" + m.Cost + "   ·   本次收获 " + m.Reward + " " + m.CoinName + "   ·   净盈亏 " + netStr;
                using (var brStTop = new SolidBrush(tierAccent))
                    DrawClippedLine(g, topStat, fStat, brStTop, new RectangleF(padX + 14f, cy + 10f, innerW - 170f, 22f));
                string botStat = "钱包当前余额：" + m.BalanceAfter + " " + m.CoinName;
                using (var brStBot = new SolidBrush(Color.FromArgb(218, 234, 252)))
                    DrawClippedLine(g, botStat, fSmall, brStBot, new RectangleF(padX + 14f, cy + 36f, innerW - 170f, 20f));

                if (!string.IsNullOrEmpty(m.StampText))
                {
                    float smW = Math.Min(156f, g.MeasureString(SafeCardText(m.StampText), fBadge).Width + 22f);
                    DrawPill(g, W - padX - 12f - smW, cy + (settleH - 28f) / 2f, m.StampText, fBadge,
                        Color.FromArgb(195, 16, 22, 46), tierBd, tierTx, 28f);
                }
            }
            using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); return ms.ToArray(); }
            }
        }
    }
}
