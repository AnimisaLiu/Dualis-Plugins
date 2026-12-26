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
    public sealed class GachaCardDef
    {
        public int Id = 0;
        public string Rarity = "R";
        public string Name = "";
        public string Subtitle = "";
        public string Motto = "";
        public int DupCoins = RCardCredit;
        public Color Accent = Color.FromArgb(120, 204, 255);
    }

    public sealed class GachaResultModel
    {
        public string PlayerName = "";
        public string CoinName = "鱼鱼币";
        public string Prefix = "/";
        public string Rarity = "R";          // R | SR | SSR | UR
        public string PrizeTitle = "";
        public string PrizeKind = "coins";   // coins | supply | card | charm | jackpot
        public string ArtKind = "coins";     // coins | o2 | sand | rice | charm | polaroid | jackpot
        public int CardId = -1;
        public string CardMotto = "";
        public string CardSubtitle = "";
        public bool IsNewCard = false;
        public int DupCoins = 0;
        public int Cost = 20;
        public int DirectCoins = 0;
        public int TotalCoinsGained = 0;
        public int EquivValue = 20;
        public int MilestoneBonus = 0;
        public string MilestoneText = "";
        public string ItemEffectDesc = "";
        public string SupplySummary = "";
        public string YuyuComment = "";
        public long BalanceAfter = 0;
        public int DailyUsed = 1;
        public int DailyLimit = 5;
        public int AlbumCount = 0;
        public int AlbumTotal = 12;
        public int CharmStock = 0;
        public int ThemeIndex = 0;
    }

    const int LuckyCharmValueCoins = 12;
    const int DefaultGachaPrice = 20;
    const int RCardCredit = 8, SrCardCredit = 16, SsrCardCredit = 52;

    static readonly GachaCardDef[] GachaCardDeck = new GachaCardDef[]
    {
        new GachaCardDef { Id = 0,  Rarity = "R",   Name = "浅滩捧饭团",     Subtitle = "R · 干饭日常",   Motto = "刚出锅的白米饭，比珊瑚还暖和", DupCoins = RCardCredit, Accent = Color.FromArgb(116, 206, 255) },
        new GachaCardDef { Id = 1,  Rarity = "R",   Name = "午后晃尾巴",     Subtitle = "R · 摸鱼午后",   Motto = "阳光斜过窗台，鱼尾摇出慢节拍", DupCoins = RCardCredit, Accent = Color.FromArgb(98, 218, 224) },
        new GachaCardDef { Id = 2,  Rarity = "R",   Name = "键盘偷打盹",     Subtitle = "R · 深夜陪跑",   Motto = "帮主人看着代码，顺便眯五分钟", DupCoins = RCardCredit, Accent = Color.FromArgb(136, 188, 255) },
        new GachaCardDef { Id = 3,  Rarity = "R",   Name = "泡泡汽水摊",     Subtitle = "R · 夏日海风",   Motto = "加双倍冰块，气泡炸在鳍耳边",   DupCoins = RCardCredit, Accent = Color.FromArgb(108, 226, 204) },
        new GachaCardDef { Id = 4,  Rarity = "R",   Name = "雨夜听海螺",     Subtitle = "R · 听潮时刻",   Motto = "窗外下着雨，螺壳里藏着晴天浪声", DupCoins = RCardCredit, Accent = Color.FromArgb(148, 198, 248) },
        new GachaCardDef { Id = 5,  Rarity = "SR",  Name = "星穹提灯夜巡",   Subtitle = "SR · 深海巡游",  Motto = "提一盏蓝火灯，替晚归的人照亮海巷", DupCoins = SrCardCredit, Accent = Color.FromArgb(178, 146, 255) },
        new GachaCardDef { Id = 6,  Rarity = "SR",  Name = "沉船黑市牌圣",   Subtitle = "SR · 筹码风云",  Motto = "微笑押上筹码，底牌永远留一手",   DupCoins = SrCardCredit, Accent = Color.FromArgb(228, 152, 232) },
        new GachaCardDef { Id = 7,  Rarity = "SR",  Name = "珊瑚礁音乐会",   Subtitle = "SR · 潮汐乐章",  Motto = "哼一首跑调小曲，水母全围来打拍子", DupCoins = SrCardCredit, Accent = Color.FromArgb(92, 230, 216) },
        new GachaCardDef { Id = 8,  Rarity = "SR",  Name = "凌晨三点热可可", Subtitle = "SR · 暖夜陪伴",  Motto = "熬夜写bug的笨蛋，先喝口热的再说", DupCoins = SrCardCredit, Accent = Color.FromArgb(245, 168, 198) },
        new GachaCardDef { Id = 9,  Rarity = "SSR", Name = "深渊星海女皇",   Subtitle = "SSR · 极星典藏", Motto = "万丈星潮臣服脚下，回头却只朝你笑", DupCoins = SsrCardCredit, Accent = Color.FromArgb(250, 214, 114) },
        new GachaCardDef { Id = 10, Rarity = "SSR", Name = "极光鲸歌礼赞",   Subtitle = "SSR · 极星典藏", Motto = "跃出极光海面的那一瞬，世界都安静了", DupCoins = SsrCardCredit, Accent = Color.FromArgb(255, 198, 128) },
        new GachaCardDef { Id = 11, Rarity = "SSR", Name = "蓝汐的秘密约章", Subtitle = "SSR · 极星典藏", Motto = "从创造那夜起，往后每个夜晚都作数", DupCoins = SsrCardCredit, Accent = Color.FromArgb(255, 228, 134) }
    };

    static readonly string[] GachaCoinComments = new[]
    {
        "锵锵~ 我给你留了个零钱袋！",
        "布袋上还绣了条小鲸鱼，看见没？",
        "我数过了，这袋里没有掺贝壳。"
    };

    // 20 币一抽：按以下七档，含物估值均值 19；全新卡册且空仓时即时入账均值 8.786。
    // 首张 R/SR 随卡给 5/9 币，重复时另补 8/16；SSR 仍给 8，重复另补 52。
    // 新卡、补给与签不能再同时领折价。一次性集卡奖不计入常规奖池。
    static readonly int[] GachaBand = { 0, 250, 450, 650, 800, 920, 980, 1000 };
    static readonly int[] GachaBudget = { 8, 12, 13, 20, 25, 60, 120 };

    // 在各档内按余数分摊零头：档宽 × 基准值均为 20 的倍数，任意票价的
    // 1000 个格子之和都恰好等于 950 × 票价。不能把每档最低收益强行设为 1。
    static int GachaValue(int tier, int price, int roll)
    {
        int width = GachaBand[tier + 1] - GachaBand[tier];
        int units = GachaBudget[tier] * price;
        int roundUp = (units % DefaultGachaPrice) * width / DefaultGachaPrice;
        return units / DefaultGachaPrice + (roll - GachaBand[tier] < roundUp ? 1 : 0);
    }

    static int GachaMilestone(int price, int basePrize)
    {
        return Math.Min(price, DefaultGachaPrice) * basePrize / DefaultGachaPrice;
    }

    static string GachaMilestonesText(int price)
    {
        return "集满 6 张奖 " + GachaMilestone(price, 20) + " 币；12 张再奖 " + GachaMilestone(price, 50)
            + " 币并解锁【星海典藏家】（各限一次）";
    }

    public static void RollGachaTier(int roll0To999, int ticketPrice,
        out int tierIndex, out string rarity, out string prizeTitle, out string prizeKind,
        out string artKind, out int directCoins, out int equivValue, out string supplyKey,
        out string cardRarity, out string summaryDesc, out string yuyuLine)
    {
        int r = roll0To999;
        if (r < 0) r = 0;
        if (r >= 1000) r = 999;
        int price = Math.Max(1, Math.Min(ticketPrice, 100000));
        tierIndex = 0;
        while (r >= GachaBand[tierIndex + 1]) tierIndex++;
        equivValue = GachaValue(tierIndex, price, r);
        int itemVal = 0;
        if (tierIndex == 0)
        {
            rarity = "R"; prizeTitle = "潮汐零钱袋";
            prizeKind = "coins"; artKind = "coins"; supplyKey = ""; cardRarity = "";
            summaryDesc = "沉甸甸的深蓝布袋里装着亮晶晶的潮汐碎币。";
            yuyuLine = GachaCoinComments[r % GachaCoinComments.Length];
        }
        else if (tierIndex == 1)
        {
            rarity = "R"; prizeKind = "supply"; cardRarity = "";
            int sub = (r - GachaBand[tierIndex]) % 3;
            if (sub == 0)
            {
                supplyKey = "o2"; artKind = "o2"; prizeTitle = "便携氧气瓶补给礼";
                itemVal = PriceShopO2;
                summaryDesc = "获得【便携氧气瓶】×1（下潜按 7 瞬间 +2 氧）。";
                yuyuLine = "氧气瓶可是深潜保命神器！多吸两口再出发~";
            }
            else if (sub == 1)
            {
                supplyKey = "sand"; artKind = "sand"; prizeTitle = "幸运星砂礼瓶";
                itemVal = PriceShopSand;
                summaryDesc = "获得【幸运星砂】×1（下潜按 8 下次检定 +10%）。";
                yuyuLine = "瓶子里晃着会发光的星砂！关键检定撒一把吧~";
            }
            else
            {
                supplyKey = "rice"; artKind = "rice"; prizeTitle = "暖呼呼海苔饭团包";
                itemVal = PriceShopRice;
                summaryDesc = "获得【备用饭团】×1（下潜按 4 回 +4体+1氧）。";
                yuyuLine = "刚捏好的海苔大饭团！饿着肚子可游不动深海呀~";
            }
        }
        else if (tierIndex == 2)
        {
            rarity = "R"; prizeTitle = "星海拍立得 [R]";
            prizeKind = "card"; artKind = "polaroid"; supplyKey = ""; cardRarity = "R";
            itemVal = RCardCredit;
            summaryDesc = "抽出 1 张珍藏【R 级鱼鱼拍立得】。";
            yuyuLine = "咔嚓！抓拍到一张日常营业的鱼鱼照片，好好夹进卡册吧！";
        }
        else if (tierIndex == 3)
        {
            rarity = "SR"; prizeTitle = "单飞改运签礼盒";
            prizeKind = "charm"; artKind = "charm"; supplyKey = ""; cardRarity = "";
            itemVal = LuckyCharmValueCoins;
            summaryDesc = "获得专属道具【单飞改运签】×1：下次 /单飞 自动触发，保底捞 10 币、中奖再 +12 币！";
            yuyuLine = "这枚红金改运签本鱼可是开过光的！下次派我去单飞保准加餐！";
        }
        else if (tierIndex == 4)
        {
            rarity = "SR"; prizeTitle = "闪耀拍立得 [SR]";
            prizeKind = "card"; artKind = "polaroid"; supplyKey = ""; cardRarity = "SR";
            itemVal = SrCardCredit;
            summaryDesc = "紫色星芒闪过！抽出【SR 级高光拍立得】（70% 优先补齐未拥有的款式）。";
            yuyuLine = "紫光出货啦！这张 SR 可是本鱼精心挑的绝美角度，不许弄丢！";
        }
        else if (tierIndex == 5)
        {
            rarity = "SSR"; prizeTitle = "星穹典藏拍立得 [SSR]";
            prizeKind = "card"; artKind = "polaroid"; supplyKey = ""; cardRarity = "SSR";
            itemVal = SsrCardCredit;
            summaryDesc = "金光破浪！抽出【SSR 级极星拍立得】（集齐前绝不重复）。";
            yuyuLine = "金色传说！！尾巴都要翘到天上去了，这张一定要镶在卡册正中间！！";
        }
        else
        {
            rarity = "UR"; prizeTitle = "★ 鲸海星辉头奖 ★";
            prizeKind = "jackpot"; artKind = "jackpot"; supplyKey = ""; cardRarity = "";
            itemVal = LuckyCharmValueCoins;
            summaryDesc = "2% 鲸海星辉头奖，获得 1 枚【单飞改运签】！";
            yuyuLine = "呜哇 2% 虹彩大秘宝！！今天全小卖部的白米饭预算都要被你掏空啦！！";
        }

        // 非卡片道具：低价档买不起道具时沿用原来的纯币替代规则，文字和图片也必须随之变化。
        if (itemVal > equivValue && prizeKind != "card")
        {
            prizeKind = artKind = "coins";
            supplyKey = "";
            itemVal = 0;
            prizeTitle = "潮汐折价币袋";
            summaryDesc = "本档按当前单价改发 " + equivValue + " 币，无附加道具。";
            yuyuLine = "这次是折价币袋，我按奖池给你结算啦。";
        }
        directCoins = Math.Max(0, equivValue - itemVal);
        if (prizeKind == "coins" && directCoins == 0)
        {
            summaryDesc = "本次按整币结算，零钱袋里没有币。";
            yuyuLine = "怎么只有一颗小贝壳……";
        }
    }

    int GrantGachaCardLocked(UserAccount account, string rarity, bool preferUnowned, int creditLimit, out GachaCardDef card, out bool isNew)
    {
        if (account.GachaCards == null) account.GachaCards = new List<int>();
        var allOfRarity = new List<int>();
        var missing = new List<int>();
        for (int i = 0; i < GachaCardDeck.Length; i++)
        {
            if (string.Equals(GachaCardDeck[i].Rarity, rarity, StringComparison.OrdinalIgnoreCase))
            {
                allOfRarity.Add(i);
                if (!account.GachaCards.Contains(i)) missing.Add(i);
            }
        }
        int pickedIdx;
        if (preferUnowned && missing.Count > 0)
            pickedIdx = missing[rng.Next(missing.Count)];
        else if (allOfRarity.Count > 0)
            pickedIdx = allOfRarity[rng.Next(allOfRarity.Count)];
        else
            pickedIdx = rng.Next(GachaCardDeck.Length);

        card = GachaCardDeck[pickedIdx];
        if (!account.GachaCards.Contains(pickedIdx))
        {
            account.GachaCards.Add(pickedIdx);
            account.GachaCards.Sort();
            isNew = true;
            return 0;
        }
        // 低价抽卡时不能按原价折现；重复卡与直接返币合计不得超过该档预算。
        int coins = Math.Min(card.DupCoins, creditLimit);
        account.Coins += coins;
        account.GachaStars++;
        isNew = false;
        return coins;
    }

    string HandleGachaDraw(IncomingMessageEvent ev, string uidKey, string senderName, long groupId, out string note, out GachaResultModel cardModel)
    {
        note = "对方想玩星海扭蛋机，" + AssistantName + "说明了原因。";
        cardModel = null;
        if (!CfgBool("enableGacha", true)) return "老板把 /抽奖 暂时关掉啦，等营业再来转扭蛋~";
        int cost = CfgIntPos("priceGacha", DefaultGachaPrice);
        int dailyLim = CfgIntPos("gachaDailyLimit", 5);
        string cn = CoinName();
        string pf = Prefix();

        lock (ledgerLock)
        {
            var u = GetOrCreateUserLocked(uidKey, senderName, groupId);
            EnsureDailyResetLocked(u);
            if (u.GachaCards == null) u.GachaCards = new List<int>();
            if (u.DailyGachaCount >= dailyLim)
                return u.Name + " 今天已经抽满 " + dailyLim + " 次星海扭蛋啦，明天再来试手气吧~（余额 " + u.Coins + " " + cn + "）";
            if (u.Coins < cost)
                return "转一次星海扭蛋需要 " + cost + " " + cn + "，你现在只有 " + u.Coins + " 枚，先去 " + pf + "签到 吧~";

            if (!BeginDrawLocked(ev, uidKey)) { note = ""; return null; }
            u.Coins -= cost;
            u.DailyGachaCount++;
            ledger.TotalGachaSpent += cost;

            int roll = rng.Next(1000);
            int tierIdx, directCoins, equivValue;
            string rarity, prizeTitle, prizeKind, artKind, supplyKey, cardRarity, summaryDesc, yuyuLine;
            RollGachaTier(roll, cost, out tierIdx, out rarity, out prizeTitle, out prizeKind,
                out artKind, out directCoins, out equivValue, out supplyKey, out cardRarity, out summaryDesc, out yuyuLine);

            u.Coins += directCoins;
            int totalCoinsGained = directCoins;
            int cardId = -1;
            string cardMotto = "";
            string cardSub = "";
            bool isNewCard = false;
            int dupCoins = 0;
            string supplySummary = "";

            if (prizeKind == "card")
            {
                bool pref = cardRarity == "SSR" || (cardRarity == "SR" && rng.Next(100) < 70);
                GachaCardDef picked;
                dupCoins = GrantGachaCardLocked(u, cardRarity, pref, equivValue - directCoins, out picked, out isNewCard);
                cardId = picked.Id;
                prizeTitle = "[" + picked.Rarity + "] " + picked.Name;
                cardMotto = picked.Motto;
                cardSub = picked.Subtitle;
                totalCoinsGained += dupCoins;
                supplySummary = isNewCard
                    ? ("★ 首次点亮「" + picked.Name + "」（" + (directCoins > 0 ? ("+" + directCoins + " " + cn + "，") : "") + "卡册 " + u.GachaCards.Count + "/" + GachaCardDeck.Length + "）")
                    : ("已收藏重复，折算 +" + dupCoins + " " + cn + "（共获 +" + totalCoinsGained + " " + cn + "）");
            }
            else if (prizeKind == "supply")
            {
                if (supplyKey == "o2")
                {
                    if (u.StockO2 < MaxShopStock) { u.StockO2++; supplySummary = "便携氧气瓶 +1（" + u.StockO2 + "/" + MaxShopStock + "）" + (directCoins > 0 ? " + " + directCoins + cn : ""); }
                    else { u.Coins += PriceShopO2; totalCoinsGained += PriceShopO2; supplySummary = "氧气瓶满仓，折现 +" + PriceShopO2 + " " + cn; }
                }
                else if (supplyKey == "sand")
                {
                    if (u.StockStarSand < MaxShopStock) { u.StockStarSand++; supplySummary = "幸运星砂 +1（" + u.StockStarSand + "/" + MaxShopStock + "）" + (directCoins > 0 ? " + " + directCoins + cn : ""); }
                    else { u.Coins += PriceShopSand; totalCoinsGained += PriceShopSand; supplySummary = "星砂满仓，折现 +" + PriceShopSand + " " + cn; }
                }
                else
                {
                    if (u.StockRiceBall < MaxShopStock) { u.StockRiceBall++; supplySummary = "备用饭团 +1（" + u.StockRiceBall + "/" + MaxShopStock + "）" + (directCoins > 0 ? " + " + directCoins + cn : ""); }
                    else { u.Coins += PriceShopRice; totalCoinsGained += PriceShopRice; supplySummary = "饭团满仓，折现 +" + PriceShopRice + " " + cn; }
                }
            }
            else if (prizeKind == "charm" || prizeKind == "jackpot")
            {
                if (u.StockLuckyCharm < MaxShopStock)
                {
                    u.StockLuckyCharm++;
                    supplySummary = "【单飞改运签】+1（" + u.StockLuckyCharm + "/" + MaxShopStock + "）" + (directCoins > 0 ? " + " + directCoins + " " + cn : "");
                }
                else
                {
                    u.Coins += LuckyCharmValueCoins;
                    totalCoinsGained += LuckyCharmValueCoins;
                    supplySummary = "改运签满仓自动折现 +" + LuckyCharmValueCoins + " " + cn + "（共获 +" + totalCoinsGained + " " + cn + "）";
                }
            }
            else
            {
                supplySummary = "直接进账 +" + totalCoinsGained + " " + cn;
            }

            int milestoneBonus = 0;
            string milestoneText = "";
            if ((u.GachaMilestoneMask & 1) == 0 && u.GachaCards.Count >= 6)
            {
                u.GachaMilestoneMask |= 1;
                int bonus = GachaMilestone(cost, 20);
                u.Coins += bonus;
                milestoneBonus += bonus;
                milestoneText = "★ 达成 6/12 卡册里程碑：额外奖励 +" + bonus + " " + cn + "！";
            }
            if ((u.GachaMilestoneMask & 2) == 0 && u.GachaCards.Count >= GachaCardDeck.Length)
            {
                u.GachaMilestoneMask |= 2;
                int bonus = GachaMilestone(cost, 50);
                u.Coins += bonus;
                milestoneBonus += bonus;
                milestoneText += "★ 12/12 全卡册制霸！额外奖励 +" + bonus + " " + cn + " 并解锁【星海典藏家】称号！";
            }

            ledger.TotalGachaValue += equivValue;
            SaveLedgerLocked();
            try { host.Invalidate(); } catch { }

            cardModel = new GachaResultModel
            {
                PlayerName = u.Name,
                CoinName = cn,
                Prefix = pf,
                Rarity = rarity,
                PrizeTitle = prizeTitle,
                PrizeKind = prizeKind,
                ArtKind = artKind,
                CardId = cardId,
                CardMotto = cardMotto,
                CardSubtitle = cardSub,
                IsNewCard = isNewCard,
                DupCoins = dupCoins,
                Cost = cost,
                DirectCoins = directCoins,
                TotalCoinsGained = totalCoinsGained,
                EquivValue = equivValue,
                MilestoneBonus = milestoneBonus,
                MilestoneText = milestoneText,
                ItemEffectDesc = summaryDesc,
                SupplySummary = supplySummary,
                YuyuComment = yuyuLine,
                BalanceAfter = u.Coins,
                DailyUsed = u.DailyGachaCount,
                DailyLimit = dailyLim,
                AlbumCount = u.GachaCards.Count,
                AlbumTotal = GachaCardDeck.Length,
                CharmStock = u.StockLuckyCharm,
                ThemeIndex = tierIdx
            };

            note = "对方在星海扭蛋机抽中了【" + rarity + "】" + prizeTitle + "。";
            var sb = new StringBuilder();
            sb.Append("【鱼鱼星海扭蛋机 · ").Append(rarity).Append("】").Append(u.Name).Append(" 抽到了 ").Append(prizeTitle).Append("！\n");
            if (!string.IsNullOrEmpty(cardMotto))
                sb.Append("「").Append(cardMotto).Append("」\n");
            sb.Append(summaryDesc).Append('\n');
            sb.Append("· 收获：").Append(supplySummary).Append('\n');
            if (!string.IsNullOrEmpty(milestoneText))
                sb.Append("· ").Append(milestoneText).Append('\n');
            sb.Append("· ").Append(GachaSettlement(cardModel)).Append('\n');
            sb.Append("· " + AssistantName + "说：").Append(yuyuLine).Append('\n');
            sb.Append("余额：").Append(u.Coins).Append(' ').Append(cn)
              .Append("｜今日 ").Append(u.DailyGachaCount).Append('/').Append(dailyLim)
              .Append("｜卡册 ").Append(u.GachaCards.Count).Append('/').Append(GachaCardDeck.Length)
              .Append("｜改运签 ").Append(u.StockLuckyCharm).Append('/').Append(MaxShopStock);
            return sb.ToString();
        }
    }

    static string GachaSettlement(GachaResultModel m)
    {
        int credited = m.TotalCoinsGained + m.MilestoneBonus;
        return "投入 " + m.Cost + " · 实收 " + credited + " · 净变动 "
            + (credited - m.Cost).ToString("+0;-0;0", CultureInfo.InvariantCulture) + " " + m.CoinName;
    }

    string BuildGachaAlbumText(string uidKey, string senderName, long groupId)
    {
        string pf = Prefix();
        lock (ledgerLock)
        {
            var u = GetOrCreateUserLocked(uidKey, senderName, groupId);
            if (u.GachaCards == null) u.GachaCards = new List<int>();
            var owned = new HashSet<int>(u.GachaCards);
            SaveLedgerLocked();
            var sb = new StringBuilder();
            sb.AppendLine("【" + u.Name + " 的鱼鱼星海拍立得卡册】(" + owned.Count + "/" + GachaCardDeck.Length
                + (u.GachaStars > 0 ? (" · 重复折算×" + u.GachaStars) : "") + ")");
            for (int i = 0; i < GachaCardDeck.Length; i++)
            {
                var c = GachaCardDeck[i];
                bool has = owned.Contains(c.Id);
                sb.AppendLine((has ? "★ " : "○ ") + "[" + c.Rarity + "] " + c.Name
                    + (has ? (" —— " + c.Motto) : "（未点亮）"));
            }
            sb.Append("里程碑：" + GachaMilestonesText(CfgIntPos("priceGacha", DefaultGachaPrice)) + "。发 " + pf + "抽奖 查看手气~");
            return sb.ToString();
        }
    }

    string BuildGachaPoolText(string uidKey, string senderName, long groupId)
    {
        string pf = Prefix();
        string cn = CoinName();
        int price = CfgIntPos("priceGacha", DefaultGachaPrice);
        int lim = CfgIntPos("gachaDailyLimit", 5);
        int used;
        lock (ledgerLock)
        {
            var u = GetOrCreateUserLocked(uidKey, senderName, groupId);
            EnsureDailyResetLocked(u);
            used = u.DailyGachaCount;
            SaveLedgerLocked();
        }
        var sb = new StringBuilder();
        sb.AppendLine("【鱼鱼星海扭蛋机 · 奖池概率公示】" + price + " " + cn + "/抽 · 今日 " + used + "/" + lim);
        sb.AppendLine("长期含物估值为票价的 95%，不是实收币，不含一次性集卡奖励。");
        foreach (var row in GachaPoolRows(price))
            sb.AppendLine("· [" + row.Item1 + " " + row.Item2 + "] " + row.Item3 + "：" + row.Item4);
        sb.AppendLine(GachaMilestonesText(price));
        sb.Append("指令：" + pf + "抽奖 / " + pf + "卡册 / " + pf + "行囊");
        return sb.ToString();
    }

    static string CoinRange(int lo, int hi)
    {
        return (lo == hi ? lo.ToString() : lo + "～" + hi) + " 币";
    }

    // 文字和图片共用同一份公示；低价档的进位、道具替代和重复补偿与实际票价同步。
    static string GachaPoolAmount(int tier, int price)
    {
        int lo = GachaValue(tier, price, GachaBand[tier + 1] - 1);
        int hi = GachaValue(tier, price, GachaBand[tier]);
        string total = CoinRange(lo, hi);
        if (tier == 0) return "直接返 " + total;
        if (tier == 1)
        {
            if (hi < PriceShopRice) return "折价只发 " + total;
            if (lo < PriceShopO2) return "共 " + total + "，氧/砂/饭抵 8/8/7，余额不足或满仓返币";
            return "氧/砂/饭团 + " + CoinRange(lo - PriceShopO2, hi - PriceShopRice) + "，满仓共 " + total;
        }
        if (tier == 3 || tier == 6)
        {
            if (hi < LuckyCharmValueCoins) return "折价只发 " + total;
            return "改运签 ×1 + " + CoinRange(lo - LuckyCharmValueCoins, hi - LuckyCharmValueCoins)
                + "，满仓共 " + total;
        }
        int cap = tier == 2 ? RCardCredit : (tier == 4 ? SrCardCredit : SsrCardCredit);
        string rule = tier == 5 ? "集齐前不重" : (tier == 4 ? "70% 优先缺卡" : "随机 1 张");
        return rule + " + " + CoinRange(Math.Max(0, lo - cap), Math.Max(0, hi - cap))
            + "，重复另补 " + CoinRange(Math.Min(lo, cap), Math.Min(hi, cap));
    }

    static Tuple<string,string,string,string,Color>[] GachaPoolRows(int price)
    {
        return new[]
        {
            Tuple.Create("UR",  "2.0%",  "鲸海星辉头奖",       GachaPoolAmount(6, price), Color.FromArgb(255, 224, 118)),
            Tuple.Create("SSR", "6.0%",  "典藏拍立得·3款",    GachaPoolAmount(5, price), Color.FromArgb(250, 206, 108)),
            Tuple.Create("SR",  "12.0%", "闪耀拍立得·4款",    GachaPoolAmount(4, price), Color.FromArgb(190, 152, 255)),
            Tuple.Create("SR",  "15.0%", "单飞改运签礼盒",     GachaPoolAmount(3, price), Color.FromArgb(245, 168, 198)),
            Tuple.Create("R",   "20.0%", "日常拍立得·5款",    GachaPoolAmount(2, price), Color.FromArgb(116, 206, 255)),
            Tuple.Create("R",   "20.0%", "深海补给礼袋",       GachaPoolAmount(1, price), Color.FromArgb(108, 226, 204)),
            Tuple.Create("R",   "25.0%", "潮汐零钱袋",         GachaPoolAmount(0, price), Color.FromArgb(148, 198, 248))
        };
    }

    byte[] BuildGachaAlbumCardBytes(string uidKey, string senderName, long groupId)
    {
        string pName;
        List<int> ownedSnap;
        int stars;
        lock (ledgerLock)
        {
            bool isNew = !byId.ContainsKey(uidKey);
            var u = GetOrCreateUserLocked(uidKey, senderName, groupId);
            if (u.GachaCards == null) u.GachaCards = new List<int>();
            pName = u.Name;
            ownedSnap = new List<int>(u.GachaCards);
            stars = u.GachaStars;
            if (isNew) SaveLedgerLocked();
        }
        return RenderGachaAlbumCardPng(pName, ownedSnap, stars, Prefix());
    }

    byte[] BuildGachaPoolCardBytes(string uidKey, string senderName, long groupId)
    {
        int price = CfgIntPos("priceGacha", DefaultGachaPrice);
        int lim = CfgIntPos("gachaDailyLimit", 5);
        int used;
        lock (ledgerLock)
        {
            var u = GetOrCreateUserLocked(uidKey, senderName, groupId);
            EnsureDailyResetLocked(u);
            used = u.DailyGachaCount;
            SaveLedgerLocked();
        }
        return RenderGachaPoolCardPng(price, lim, used, CoinName(), Prefix());
    }

    byte[] BuildBagCardBytes(string uidKey, string senderName, long groupId)
    {
        string pName;
        int o2, sand, rice, charm, gOwned, tOwned;
        lock (ledgerLock)
        {
            bool isNew = !byId.ContainsKey(uidKey);
            var u = GetOrCreateUserLocked(uidKey, senderName, groupId);
            pName = u.Name;
            o2 = u.StockO2;
            sand = u.StockStarSand;
            rice = u.StockRiceBall;
            charm = u.StockLuckyCharm;
            gOwned = u.GachaCards != null ? u.GachaCards.Count : 0;
            tOwned = u.TarotCards != null ? u.TarotCards.Count : 0;
            if (isNew) SaveLedgerLocked();
        }
        return RenderBagCardPng(pName, o2, sand, rice, charm, gOwned, tOwned, Prefix());
    }

    // ==================== GDI+ 精美物品/拍立得插画引擎 ====================

}
