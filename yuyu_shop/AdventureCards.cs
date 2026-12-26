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
    public sealed class TarotCardDef
    {
        public int Id = 0;
        public string Numeral = "";
        public string Name = "";
        public string EngName = "";
        public string Motto = "";
        public Color Accent = Color.Gold;
    }

    static readonly TarotCardDef[] TarotDeck = new TarotCardDef[]
    {
        new TarotCardDef { Id = 0, Numeral = "0", Name = "愚者", EngName = "THE FOOL", Motto = "跃入深海的第一道星光", Accent = Color.FromArgb(238, 198, 108) },
        new TarotCardDef { Id = 1, Numeral = "I", Name = "魔术师", EngName = "THE MAGICIAN", Motto = "掌心潮汐皆听号令", Accent = Color.FromArgb(104, 184, 255) },
        new TarotCardDef { Id = 2, Numeral = "II", Name = "女祭司", EngName = "HIGH PRIESTESS", Motto = "月影下藏着未读密卷", Accent = Color.FromArgb(182, 146, 255) },
        new TarotCardDef { Id = 3, Numeral = "VI", Name = "恋人", EngName = "THE LOVERS", Motto = "双尾并游共赴深渊", Accent = Color.FromArgb(245, 142, 184) },
        new TarotCardDef { Id = 4, Numeral = "VII", Name = "战车", EngName = "THE CHARIOT", Motto = "巨尾破浪直捣禁域", Accent = Color.FromArgb(246, 166, 98) },
        new TarotCardDef { Id = 5, Numeral = "X", Name = "命运之轮", EngName = "WHEEL OF FORTUNE", Motto = "星盘一转乾坤逆袭", Accent = Color.FromArgb(84, 226, 212) },
        new TarotCardDef { Id = 6, Numeral = "XVII", Name = "星星", EngName = "THE STAR", Motto = "暗沟尽头永不熄灭的灯", Accent = Color.FromArgb(128, 214, 255) },
        new TarotCardDef { Id = 7, Numeral = "XXI", Name = "世界", EngName = "THE WORLD", Motto = "沧海尽头万象归航", Accent = Color.FromArgb(98, 224, 168) }
    };

    const int TarotDuplicateCoins = 2;
    const int TarotHighRiskDupCoins = 3;

    void GrantTarotCardLocked(UserAccount account, out int cardId, out bool isNew, out bool completedNow)
    {
        GrantTarotCardLocked(account, false, TarotDuplicateCoins, out cardId, out isNew, out completedNow);
    }

    void GrantTarotCardLocked(UserAccount account, bool preferUnowned, int dupCoins, out int cardId, out bool isNew, out bool completedNow)
    {
        if (account.TarotCards == null) account.TarotCards = new List<int>();
        if (preferUnowned)
        {
            var missing = new List<int>();
            for (int i = 0; i < TarotDeck.Length; i++)
                if (!account.TarotCards.Contains(i)) missing.Add(i);
            cardId = missing.Count > 0 ? missing[rng.Next(missing.Count)] : rng.Next(TarotDeck.Length);
        }
        else
        {
            cardId = rng.Next(TarotDeck.Length);
        }
        completedNow = false;
        if (!account.TarotCards.Contains(cardId))
        {
            account.TarotCards.Add(cardId);
            account.TarotCards.Sort();
            isNew = true;
            if (account.TarotCards.Count >= TarotDeck.Length)
                completedNow = true;
        }
        else
        {
            account.Coins += dupCoins;
            account.TarotStars++;
            isNew = false;
        }
    }

    public sealed class DiceRollInfo
    {
        public int Roll = 1;
        public int Chance = 50;
        public int FlippedRoll = 0;
        public bool Success = false;
        public bool UsedCheatFlip = false;
        public bool WasEmpowered = false;
        public bool UsedStarSand = false;
        public bool UsedCheer = false;
        public bool IsCritSuccess = false;
        public bool IsCritFail = false;
        public string FreeformBadge = "";
        public string ActionLabel = "";
    }

    public sealed class AdventureOptionCard
    {
        public int Num = 1;
        public string Label = "";
        public string RiskTag = "";
        public string RiskLevel = "mid"; // safe | low | mid | high | extreme | bet
        public string HintLine = "";
        public bool DropsRelic = false;
    }

    public sealed class AdventureQuickAction
    {
        public string Key = "";
        public string Title = "";
        public string Effect = "";
        public string Theme = "gold"; // rice | spark | stake | o2 | sand | retreat
    }

    public sealed class AdventureCardModel
    {
        public string ArcTitle = "";
        public int ActIndex = 0;
        public int TotalActs = 6;
        public string ActTitle = "";
        public string AnomalyName = "";
        public string AnomalyDesc = "";
        public Color AnomalyAccent = Color.FromArgb(132, 198, 255);
        public string Job = "";
        public string PlayerName = "";
        public int Health = 0;
        public int HealthMax = 1;
        public int Oxygen = 0;
        public int OxygenMax = 1;
        public int Spark = 0;
        public int Potions = 0;
        public int Loot = 0;
        public int ExtraStake = 0;
        public bool Empowered = false;
        public bool HasTarotCharm = false;
        public bool IsExhausted = false;
        public bool HasIronAnchorBoost = false;
        public bool IsFinalSecondChance = false;
        public bool StarSandActive = false;
        public int CheerBonus = 0;
        public string FreeformNote = "";
        public string Relics = "";
        public string Clues = "";
        public string OutcomeText = "";
        public string OutcomeKind = "info"; // ok | fail | info | wipe
        public string Narration = "";
        public string OpeningNote = "";
        public string BranchNote = "";
        public string SceneText = "";
        public readonly List<Tuple<int, string, string>> OptionLines = new List<Tuple<int, string, string>>();
        public readonly List<AdventureOptionCard> OptionCards = new List<AdventureOptionCard>();
        public readonly List<AdventureQuickAction> QuickActions = new List<AdventureQuickAction>();
        public string FooterHints = "";
        public bool IsFinished = false;
        public string EndingTitle = "";
        public string EndingBody = "";
        public int UnlockedTarotId = -1;
        public bool UnlockedTarotIsNew = false;
        public bool UnlockedTarotCompletedSet = false;
        public int UnlockedTarotDupCoins = TarotDuplicateCoins;
        public int ThemeIndex = 0;
    }

    public sealed class SoloDiaryModel
    {
        public string PlayerName = "";
        public string DateText = "";
        public string WeatherTag = "";
        public string GearName = "";
        public string GearTag = "";
        public string GearDesc = "";
        public string CharmNote = "";
        public int Cost = 10;
        public int Reward = 0;
        public int NetDelta = -10;
        public long BalanceAfter = 0;
        public string CoinName = "鱼鱼币";
        public string OutcomeTier = "empty"; // empty | small | good | great | miracle
        public string ZoneName = "";
        public readonly List<Tuple<string, string, string>> Stages = new List<Tuple<string, string, string>>();
        public string AiNote = "";
        public string StampText = "";
        public int ThemeIndex = 0;
    }

    bool CanSendCardImage(IncomingMessageEvent ev)
    {
        if (ev == null || hostV2 == null) return false;
        if (!CfgBool("enableCardImages", true)) return false;
        return ev.GroupId > 0 || ev.UserId > 0;
    }

    static readonly JsonSerializerOptions CardOneBotJsonOptions = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    bool SendCardBytes(IncomingMessageEvent ev, byte[] bytes, bool mentionSender)
    {
        if (ev == null || hostV2 == null || bytes == null || bytes.Length == 0) return false;
        try
        {
            string b64 = "base64://" + Convert.ToBase64String(bytes);
            var segs = new List<object>();
            if (ev.GroupId > 0 && ev.UserId > 0 && mentionSender)
                segs.Add(new { type = "at", data = new { qq = ev.UserId.ToString(CultureInfo.InvariantCulture) } });
            segs.Add(new { type = "image", data = new { file = b64 } });
            string action = ev.GroupId > 0 ? "send_group_msg" : "send_private_msg";
            string json = ev.GroupId > 0
                ? JsonSerializer.Serialize(new { group_id = ev.GroupId, message = segs }, CardOneBotJsonOptions)
                : JsonSerializer.Serialize(new { user_id = ev.UserId, message = segs }, CardOneBotJsonOptions);
            return hostV2.SendRawOneBot(action, json);
        }
        catch { return false; }
    }

    // ==================== GIF89a 多帧编码器 & 1-100 动态骰子 ====================

    static byte[] EncodeAnimatedGif(List<Tuple<Bitmap, int>> frames)
    {
        if (frames == null || frames.Count == 0) return new byte[0];
        using (var output = new MemoryStream())
        {
            for (int fi = 0; fi < frames.Count; fi++)
            {
                var bmp = frames[fi].Item1;
                int delayCs = Math.Max(2, frames[fi].Item2);
                byte[] raw;
                using (var ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Gif);
                    raw = ms.ToArray();
                }
                if (raw.Length < 20) continue;

                byte lsdPacked = raw[10];
                bool hasGct = (lsdPacked & 0x80) != 0;
                int gctPow = lsdPacked & 0x07;
                int gctBytes = hasGct ? (3 * (1 << (gctPow + 1))) : 0;
                int pos = 13 + gctBytes;

                if (fi == 0)
                {
                    output.Write(Encoding.ASCII.GetBytes("GIF89a"), 0, 6);
                    output.Write(raw, 6, 7);
                    if (gctBytes > 0) output.Write(raw, 13, gctBytes);
                    byte[] netscape = new byte[]
                    {
                        0x21, 0xFF, 0x0B,
                        (byte)'N',(byte)'E',(byte)'T',(byte)'S',(byte)'C',(byte)'A',(byte)'P',(byte)'E',(byte)'2',(byte)'.',(byte)'0',
                        0x03, 0x01, 0x00, 0x00, 0x00
                    };
                    output.Write(netscape, 0, netscape.Length);
                }

                // Skip any extensions before 0x2C image descriptor
                while (pos < raw.Length && raw[pos] != 0x2C)
                {
                    if (raw[pos] == 0x21)
                    {
                        pos += 2;
                        while (pos < raw.Length && raw[pos] != 0x00) pos += 1 + raw[pos];
                        pos++;
                    }
                    else if (raw[pos] == 0x3B) break;
                    else pos++;
                }
                if (pos + 10 >= raw.Length || raw[pos] != 0x2C) continue;

                // 8-byte Graphic Control Extension (no disposal flicker)
                byte[] gce = new byte[]
                {
                    0x21, 0xF9, 0x04, 0x04,
                    (byte)(delayCs & 0xFF), (byte)((delayCs >> 8) & 0xFF),
                    0x00, 0x00
                };
                output.Write(gce, 0, gce.Length);

                // Write Image Descriptor with Local Color Table so every frame retains crisp colors
                output.WriteByte(0x2C);
                output.Write(raw, pos + 1, 8);
                byte imgPacked = raw[pos + 9];
                if (hasGct && gctBytes > 0)
                {
                    byte patched = (byte)((imgPacked & 0x40) | 0x80 | gctPow);
                    output.WriteByte(patched);
                    output.Write(raw, 13, gctBytes);
                }
                else
                {
                    output.WriteByte(imgPacked);
                }

                int lzwPos = pos + 10;
                if (lzwPos < raw.Length)
                {
                    output.WriteByte(raw[lzwPos]); // LZW Minimum Code Size
                    lzwPos++;
                    while (lzwPos < raw.Length)
                    {
                        int subLen = raw[lzwPos];
                        output.WriteByte((byte)subLen);
                        lzwPos++;
                        if (subLen == 0) break;
                        int take = Math.Min(subLen, raw.Length - lzwPos);
                        if (take > 0) output.Write(raw, lzwPos, take);
                        lzwPos += take;
                    }
                }
            }
            output.WriteByte(0x3B);
            return output.ToArray();
        }
    }

    public static byte[] RenderDiceRollGif(DiceRollInfo info)
    {
        if (info == null) return new byte[0];
        const int W = 340, H = 176;
        var frames = new List<Tuple<Bitmap, int>>();
        var spinRng = new Random((info.Roll * 7919) ^ (info.Chance * 104729) ^ 0x5A17);
        int[] seq = new int[11];
        for (int i = 0; i < seq.Length; i++) seq[i] = spinRng.Next(1, 101);
        seq[10] = info.Roll;

        var subParts = new List<string>();
        if (info.WasEmpowered) subParts.Add("✨灵光");
        if (info.UsedStarSand) subParts.Add("✦星砂");
        if (info.UsedCheer) subParts.Add("📣应援");
        string buffLine = subParts.Count > 0 ? string.Join(" · ", subParts.ToArray()) + " 加持中" : "骰点 ≤ 目标即刻过关";

        try
        {
            int[] spinDelays = new int[] { 7, 7, 7, 8, 8, 9, 10, 11, 13, 16, 22 };
            for (int i = 0; i < spinDelays.Length; i++)
            {
                bool slow = i >= 8;
                frames.Add(Tuple.Create(DrawDiceFrame(W, H, i * 24f, seq[i], info.Chance, false, false, false, slow ? "即将落定…" : "命运星盘转动中", info.WasEmpowered, false, false, buffLine), spinDelays[i]));
            }

            if (info.UsedCheatFlip)
            {
                frames.Add(Tuple.Create(DrawDiceFrame(W, H, 275f, info.Roll, info.Chance, true, false, false, "老千筹码触发！正在翻面…", info.WasEmpowered, false, false, buffLine), 55));
                frames.Add(Tuple.Create(DrawDiceFrame(W, H, 320f, info.FlippedRoll, info.Chance, true, info.Success, true, "翻面 " + info.Roll + " -> " + info.FlippedRoll + (info.IsCritSuccess ? " · ✦大成功逆袭！" : (info.Success ? " · 逆袭成！" : " · 仍差一步")), info.WasEmpowered, info.IsCritSuccess, false, buffLine), 14));
                frames.Add(Tuple.Create(DrawDiceFrame(W, H, 360f, info.FlippedRoll, info.Chance, true, info.Success, false, "翻面 " + info.Roll + " -> " + info.FlippedRoll + " / 目标≤" + info.Chance, info.WasEmpowered, info.IsCritSuccess, false, buffLine), 340));
            }
            else
            {
                string tag = info.IsCritSuccess ? "✦ 惊天大成功！星辰开路" : (info.IsCritFail ? "💥 命运反噬 · 大失败！" : (info.Success ? "成！命运站在你们这边" : "败！暗流突发"));
                frames.Add(Tuple.Create(DrawDiceFrame(W, H, 300f, info.Roll, info.Chance, true, info.Success, true, tag, info.WasEmpowered, info.IsCritSuccess, info.IsCritFail, buffLine), 12));
                frames.Add(Tuple.Create(DrawDiceFrame(W, H, 360f, info.Roll, info.Chance, true, info.Success, false, "判定 " + info.Roll + " / 目标≤" + info.Chance + (info.IsCritSuccess ? " · ✦大成功" : (info.IsCritFail ? " · 💥大失败" : (info.Success ? " · 成功" : " · 失手"))), info.WasEmpowered, info.IsCritSuccess, info.IsCritFail, buffLine), 340));
            }
            return EncodeAnimatedGif(frames);
        }
        finally
        {
            for (int i = 0; i < frames.Count; i++)
                try { frames[i].Item1.Dispose(); } catch { }
        }
    }

    static Bitmap DrawDiceFrame(int w, int h, float angleDeg, int shownNum, int chance, bool landed, bool success, bool flash, string footer, bool empowered, bool critOk, bool critFail, string extraSub)
    {
        var bmp = NewCardBitmap(w, h);
        try
        {
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            Color bgTop = flash
                ? (critOk ? Color.FromArgb(62, 50, 18) : (critFail ? Color.FromArgb(84, 18, 28) : (success ? Color.FromArgb(24, 54, 62) : Color.FromArgb(62, 22, 34))))
                : Color.FromArgb(10, 16, 36);
            Color bgBot = Color.FromArgb(16, 26, 56);
            using (var bg = new LinearGradientBrush(new Rectangle(0, 0, w, h), bgTop, bgBot, 60f))
                g.FillRectangle(bg, 0, 0, w, h);

            // Subtle starry points
            using (var starBr = new SolidBrush(Color.FromArgb(130, 215, 232, 255)))
            {
                int[] sx = { 18, 42, 74, 240, 286, 316, 30, 294, 212, 146 };
                int[] sy = { 22, 118, 24, 20, 48, 114, 78, 86, 126, 28 };
                for (int i = 0; i < sx.Length; i++)
                    g.FillEllipse(starBr, sx[i], sy[i], (i % 2) + 1, (i % 2) + 1);
            }

            Color rim = landed
                ? (critOk ? Color.FromArgb(255, 226, 110) : (critFail ? Color.FromArgb(255, 86, 108) : (success ? Color.FromArgb(244, 206, 110) : Color.FromArgb(240, 102, 118))))
                : Color.FromArgb(170, 214, 178, 92);
            using (var framePen = new Pen(rim, (critOk || critFail) ? 2.4f : (landed ? 2f : 1.4f)))
                g.DrawRectangle(framePen, 4, 4, w - 9, h - 9);

            // Rotating astrolabe / d100 polyhedron on left-center
            float cx = 76f, cy = 72f, rad = 39f;
            using (var ringPen = new Pen(critOk ? Color.FromArgb(190, 255, 224, 110) : Color.FromArgb(90, 226, 192, 110), critOk ? 1.8f : 1.2f))
                g.DrawEllipse(ringPen, cx - rad - 7, cy - rad - 7, (rad + 7) * 2, (rad + 7) * 2);

            if (critOk)
            {
                DrawFourPointStar(g, cx - rad - 10, cy - rad + 2, 5.5f, Color.FromArgb(230, 255, 228, 126));
                DrawFourPointStar(g, cx + rad + 10, cy + rad - 2, 5.5f, Color.FromArgb(230, 255, 228, 126));
            }

            var poly = new PointF[10];
            for (int k = 0; k < 10; k++)
            {
                double a = (angleDeg + k * 36.0) * Math.PI / 180.0;
                float r = (k % 2 == 0) ? rad : rad * 0.84f;
                poly[k] = new PointF(cx + (float)(Math.Cos(a) * r), cy + (float)(Math.Sin(a) * r));
            }
            Color gemFill = landed
                ? (critOk ? Color.FromArgb(235, 68, 52, 16) : (critFail ? Color.FromArgb(235, 86, 18, 28) : (success ? Color.FromArgb(225, 22, 62, 64) : Color.FromArgb(225, 68, 22, 36))))
                : Color.FromArgb(225, 20, 34, 74);
            using (var gb = new SolidBrush(gemFill)) g.FillPolygon(gb, poly);
            using (var gp = new Pen(rim, 1.8f)) g.DrawPolygon(gp, poly);

            // Inner facet lines
            using (var facetPen = new Pen(Color.FromArgb(70, 240, 214, 150), 1f))
            {
                for (int k = 0; k < 10; k += 2)
                    g.DrawLine(facetPen, cx, cy, poly[k].X, poly[k].Y);
            }

            // Big rolled number in crystal center (fits 1..100 cleanly)
            using (var fNum = CardFont(shownNum >= 100 ? 18.5f : 22f, FontStyle.Bold))
            using (var bNum = new SolidBrush(landed ? (critOk ? Color.FromArgb(255, 244, 138) : (success ? Color.FromArgb(255, 242, 166) : Color.FromArgb(255, 146, 158))) : Color.White))
            using (var sfC = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(shownNum.ToString(CultureInfo.InvariantCulture), fNum, bNum, new RectangleF(cx - 42, cy - 26, 84, 52), sfC);

            // Right side readout
            float rx = 136f, rw = w - rx - 14f;
            using (var fHead = CardFont(9.8f, FontStyle.Bold))
            using (var bGold = new SolidBrush(Color.FromArgb(236, 204, 128)))
                DrawClippedLine(g, "✦ d100 深海占卜骰", fHead, bGold, new RectangleF(rx, 20, rw, 22));

            using (var fTarget = CardFont(11.5f, FontStyle.Bold))
            using (var bTarget = new SolidBrush(Color.FromArgb(220, 234, 252)))
                DrawClippedLine(g, "判定目标 ≤ " + chance, fTarget, bTarget, new RectangleF(rx, 48, rw, 24));

            using (var fSub = CardFont(8.8f, empowered ? FontStyle.Bold : FontStyle.Regular))
            using (var bSub = new SolidBrush(empowered || extraSub.Contains("加持") ? Color.FromArgb(146, 224, 255) : Color.FromArgb(168, 192, 228)))
                DrawClippedLine(g, extraSub, fSub, bSub, new RectangleF(rx, 76, rw, 20));

            using (var fPill = CardFont(8.2f, FontStyle.Bold))
            {
                string statusPill = !landed ? "星盘转动中…"
                    : (critOk ? "★ 惊天大成功！"
                    : (critFail ? "💥 遭遇大失败"
                    : (success ? "★ 判定通过" : "✕ 判定失手")));
                Color pBg = !landed ? Color.FromArgb(165, 24, 38, 78)
                    : (critOk ? Color.FromArgb(205, 84, 62, 14)
                    : (critFail ? Color.FromArgb(205, 102, 18, 34)
                    : (success ? Color.FromArgb(180, 18, 62, 54) : Color.FromArgb(180, 74, 22, 36))));
                Color pBd = !landed ? Color.FromArgb(120, 144, 188, 244)
                    : (critOk ? Color.FromArgb(220, 255, 218, 102)
                    : (critFail ? Color.FromArgb(220, 255, 102, 122)
                    : (success ? Color.FromArgb(170, 98, 228, 174) : Color.FromArgb(175, 242, 114, 132))));
                Color pTx = !landed ? Color.FromArgb(212, 228, 250)
                    : (critOk ? Color.FromArgb(255, 244, 174)
                    : (success ? Color.FromArgb(172, 250, 214) : Color.FromArgb(255, 192, 200)));
                DrawPill(g, rx, 102, statusPill, fPill, pBg, pBd, pTx, 21f);
            }

            // Bottom status strip
            var footRect = new RectangleF(12, h - 38, w - 24, 26);
            DrawGlassPanel(g, footRect,
                Color.FromArgb(160, 14, 22, 48),
                landed ? (critOk ? Color.FromArgb(180, 250, 212, 104) : (success ? Color.FromArgb(120, 98, 224, 174) : Color.FromArgb(120, 236, 106, 126))) : Color.FromArgb(75, 120, 166, 222),
                7f);
            using (var fFoot = CardFont(8.8f, FontStyle.Bold))
            using (var bFoot = new SolidBrush(landed ? (critOk ? Color.FromArgb(255, 236, 148) : (success ? Color.FromArgb(156, 246, 204) : Color.FromArgb(255, 174, 184))) : Color.FromArgb(204, 220, 244)))
                DrawClippedLine(g, footer, fFoot, bFoot, new RectangleF(20, h - 38, w - 40, 26));
        }
        return bmp;
        }
        catch
        {
            try { bmp.Dispose(); } catch { }
            throw;
        }
    }

    // ==================== 星座主题公共绘图原语 ====================

}
