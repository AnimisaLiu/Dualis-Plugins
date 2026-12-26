using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using DSPlugin;

public partial class YuyuShopPlugin
{
    string BuildShopText(string uidKey, string senderName, long groupId)
    {
        string pf = Prefix();
        string cn = CoinName();
        long bal;
        int fUsed, bUsed, gUsed, advUsed;
        lock (ledgerLock)
        {
            var u = GetOrCreateUserLocked(uidKey, senderName, groupId);
            EnsureDailyResetLocked(u);
            bal = u.Coins;
            fUsed = u.DailyFortuneCount;
            bUsed = u.DailyBoxCount;
            gUsed = u.DailyGachaCount;
            advUsed = u.DailyAdventureCount;
        }
        var sb = new StringBuilder();
        sb.Append("【鱼鱼小卖部】你当前有 ").Append(bal).Append(' ').Append(cn).Append('\n');
        if (CfgBool("enableFortune", true))
        {
            int lim = CfgIntPos("fortuneDailyLimit", 3);
            sb.Append("· ").Append(pf).Append("运势：").Append(CfgIntPos("priceFortune", 2)).Append(' ').Append(cn)
              .Append("（今日剩余 ").Append(Math.Max(0, lim - fUsed)).Append('/').Append(lim).Append(" 次）\n");
        }
        if (CfgBool("enableFeed", true))
            sb.Append("· ").Append(pf).Append("投喂：").Append(CfgIntPos("priceFeed", 15)).Append(' ').Append(cn).Append("（不限次）\n");
        if (CfgBool("enableBox", true))
        {
            int lim = CfgIntPos("boxDailyLimit", 3);
            sb.Append("· ").Append(pf).Append("盲盒：").Append(CfgIntPos("priceBox", 20)).Append(' ').Append(cn)
              .Append("（平均返币90%，今日剩余 ").Append(Math.Max(0, lim - bUsed)).Append('/').Append(lim).Append(" 次）\n");
        }
        if (CfgBool("enableGacha", true))
        {
            int lim = CfgIntPos("gachaDailyLimit", 5);
            sb.Append("· ").Append(pf).Append("抽奖：").Append(CfgIntPos("priceGacha", 20)).Append(' ').Append(cn)
              .Append("（集卡扭蛋，不保本，今日剩余 ").Append(Math.Max(0, lim - gUsed)).Append('/').Append(lim).Append(" 次）；")
              .Append(pf).Append("卡册\n");
        }
        int advLim = CfgIntPos("adventureDailyLimit", 5);
        sb.Append("· ").Append(pf).Append("冒险：").Append(AdventureEntryCost).Append("币（今日剩余 ")
          .Append(Math.Max(0, advLim - advUsed)).Append('/').Append(advLim).Append(" 局）；")
          .Append(pf).Append("单飞 [遗物名]：默认10币(或15~40带遗物)，每日限").Append(SoloDailyLimit()).Append("次；")
          .Append(pf).Append("牌面 / ").Append(pf).Append("战绩\n");
        sb.Append("· ").Append(pf).Append("购买 氧气瓶(").Append(PriceShopO2).Append("币) / 星砂(").Append(PriceShopSand)
          .Append("币) / 饭团(").Append(PriceShopRice).Append("币)：每类限存 ").Append(MaxShopStock).Append(" 个，局内按 7/8/4 使用；").Append(pf).Append("行囊 看改运签与补给");
        return sb.ToString().TrimEnd();
    }

    byte[] BuildShopCardBytes(string uidKey, string senderName, long groupId)
    {
        string pf = Prefix();
        string cn = CoinName();
        long bal;
        int fUsed, bUsed, gUsed, advUsed;
        int sO2, sSand, sRice, sCharm;
        int soloLim = SoloDailyLimit(), soloRem;
        string day = LocalGameDay();
        lock (ledgerLock)
        {
            var u = GetOrCreateUserLocked(uidKey, senderName, groupId);
            EnsureDailyResetLocked(u);
            bal = u.Coins;
            fUsed = u.DailyFortuneCount;
            bUsed = u.DailyBoxCount;
            gUsed = u.DailyGachaCount;
            advUsed = u.DailyAdventureCount;
            sO2 = u.StockO2;
            sSand = u.StockStarSand;
            sRice = u.StockRiceBall;
            sCharm = u.StockLuckyCharm;
            soloRem = Math.Max(0, soloLim - SoloUsedToday(u, day));
        }
        var list = new List<Tuple<string, string, string, string>>();
        if (CfgBool("enableFortune", true))
        {
            int lim = CfgIntPos("fortuneDailyLimit", 3);
            list.Add(Tuple.Create(pf + "运势", CfgIntPos("priceFortune", 2) + " " + cn, "剩 " + Math.Max(0, lim - fUsed) + "/" + lim, "零Token秒抽今日运势与宜忌"));
        }
        if (CfgBool("enableFeed", true))
            list.Add(Tuple.Create(pf + "投喂", CfgIntPos("priceFeed", 15) + " " + cn, "不限次", "请" + AssistantName + "吃热腾腾的白米饭加小鱼干"));
        if (CfgBool("enableBox", true))
        {
            int lim = CfgIntPos("boxDailyLimit", 3);
            list.Add(Tuple.Create(pf + "盲盒", CfgIntPos("priceBox", 20) + " " + cn, "剩 " + Math.Max(0, lim - bUsed) + "/" + lim, "平均返币90%，最高开出5倍"));
        }
        if (CfgBool("enableGacha", true))
        {
            int lim = CfgIntPos("gachaDailyLimit", 5);
            list.Add(Tuple.Create(pf + "抽奖", CfgIntPos("priceGacha", 20) + " " + cn, "剩 " + Math.Max(0, lim - gUsed) + "/" + lim, "集卡扭蛋，不保本：出12款拍立得卡、改运签(存" + sCharm + ")与补给"));
        }
        int advLim = CfgIntPos("adventureDailyLimit", 5);
        list.Add(Tuple.Create(pf + "冒险", AdventureEntryCost + " " + cn, "剩 " + Math.Max(0, advLim - advUsed) + "/" + advLim, "8剧本×6幕+随机异象，险胜必得未收集塔罗"));
        list.Add(Tuple.Create(pf + "单飞 [遗物名]", "默认10 " + cn, "剩 " + soloRem + "/" + soloLim, "轻装10币，或选八大遗物出战(15~40币)带回过程图文手账"));
        list.Add(Tuple.Create(pf + "购买 氧气瓶", PriceShopO2 + " " + cn, "库存 " + sO2 + "/" + MaxShopStock, "便携补给：下潜中发 7 瞬间 +2 氧气（单局限1次）"));
        list.Add(Tuple.Create(pf + "购买 星砂", PriceShopSand + " " + cn, "库存 " + sSand + "/" + MaxShopStock, "便携补给：下潜中发 8 下一次检定 +10%（单局限1次）"));
        list.Add(Tuple.Create(pf + "购买 饭团", PriceShopRice + " " + cn, "库存 " + sRice + "/" + MaxShopStock, "便携补给：下潜中发 4 回 +4体+1氧（单局限1次）"));
        list.Add(Tuple.Create(pf + "卡册 / " + pf + "行囊", "免费", "", "查看拍立得图鉴(" + pf + "抽奖 奖池)、改运签与补给图标"));
        return RenderShopCardPng(senderName, bal, cn, pf, list);
    }

    byte[] BuildWalletCardBytes(string uidKey, string senderName, long groupId)
    {
        string cn = CoinName();
        string pName, title;
        long pCoins;
        int rank, total, streak, totalSigns, feeds, tarotCnt, tarotStars, advRem, advLim, boxRem, boxLim, fortRem, fortLim, advPlayed, advClears, advHighWins, sO2, sSand, sRice;
        int soloRem, soloLim, gachaRem, gachaLim, gachaCnt, gachaStars, sCharm;
        bool signedToday, soloAvail;
        lock (ledgerLock)
        {
            bool isNew = !byId.ContainsKey(uidKey);
            var u = GetOrCreateUserLocked(uidKey, senderName, groupId);
            string prevDaily = u.DailyDate;
            EnsureDailyResetLocked(u);
            if (isNew || prevDaily != u.DailyDate) SaveLedgerLocked();
            ComputeRankLocked(u.Id, groupId, out rank, out total);
            string today = LocalGameDay();
            pName = u.Name; pCoins = u.Coins;
            signedToday = (u.LastSignDate == today);
            streak = u.SignStreak; totalSigns = u.TotalSigns; feeds = u.FeedCount;
            tarotCnt = u.TarotCards != null ? u.TarotCards.Count : 0;
            tarotStars = u.TarotStars;
            gachaCnt = u.GachaCards != null ? u.GachaCards.Count : 0;
            gachaStars = u.GachaStars;
            advLim = CfgIntPos("adventureDailyLimit", 5);
            boxLim = CfgIntPos("boxDailyLimit", 3);
            fortLim = CfgIntPos("fortuneDailyLimit", 3);
            soloLim = SoloDailyLimit();
            gachaLim = CfgIntPos("gachaDailyLimit", 5);
            advRem = Math.Max(0, advLim - u.DailyAdventureCount);
            boxRem = Math.Max(0, boxLim - u.DailyBoxCount);
            fortRem = Math.Max(0, fortLim - u.DailyFortuneCount);
            soloRem = Math.Max(0, soloLim - SoloUsedToday(u, today));
            gachaRem = Math.Max(0, gachaLim - u.DailyGachaCount);
            soloAvail = soloRem > 0;
            title = PlayerTitle(u);
            advPlayed = u.AdvPlayed; advClears = u.AdvClears; advHighWins = u.AdvHighWins;
            sO2 = u.StockO2; sSand = u.StockStarSand; sRice = u.StockRiceBall; sCharm = u.StockLuckyCharm;
        }
        return RenderWalletCardPng(pName, pCoins, cn, rank, total, groupId > 0, signedToday,
            streak, totalSigns, feeds, tarotCnt, tarotStars,
            advRem, advLim, boxRem, boxLim, fortRem, fortLim, soloAvail,
            title, advPlayed, advClears, advHighWins, sO2, sSand, sRice,
            soloRem, soloLim, gachaRem, gachaLim, gachaCnt, gachaStars, sCharm);
    }

    byte[] BuildRankCardBytes(long groupId, bool byFeed)
    {
        string cn = CoinName();
        var rows = new List<Tuple<string, long, string>>();
        string title, subLine;
        lock (ledgerLock)
        {
            var list = new List<UserAccount>();
            foreach (var u in byId.Values)
            {
                if (groupId > 0 && !u.Groups.Contains(groupId)) continue;
                if (byFeed && u.FeedCount <= 0) continue;
                list.Add(u);
            }
            if (list.Count == 0) return null;
            list.Sort((a, b) =>
            {
                int cmp = byFeed ? b.FeedCount.CompareTo(a.FeedCount) : b.Coins.CompareTo(a.Coins);
                return cmp != 0 ? cmp : b.TotalSigns.CompareTo(a.TotalSigns);
            });
            for (int i = 0; i < list.Count && i < 10; i++)
            {
                var u = list[i];
                long val = byFeed ? u.FeedCount : u.Coins;
                string sub = byFeed ? ("余额 " + u.Coins + " " + cn) : ("连签 " + u.SignStreak + " 天");
                rows.Add(Tuple.Create(u.Name, val, sub));
            }
            title = (groupId > 0 ? "本群" : "全服") + (byFeed ? AssistantName + "投喂榜 Top " : (cn + "富豪榜 Top ")) + rows.Count;
            subLine = byFeed ? "按投喂白米饭累计次数排名" : "按当前持有 " + cn + " 余额排名";
        }
        return RenderRankCardPng(title, subLine, byFeed, cn, rows);
    }

    string BuildTarotDeckText(string uidKey, string senderName, long groupId)
    {
        lock (ledgerLock)
        {
            var u = GetOrCreateUserLocked(uidKey, senderName, groupId);
            var owned = new HashSet<int>(u.TarotCards ?? new List<int>());
            var sb = new StringBuilder();
            sb.AppendLine("【" + u.Name + " 的深海星穹塔罗图鉴】(" + owned.Count + "/" + TarotDeck.Length
                + (u.TarotStars > 0 ? (" · 重复折算×" + u.TarotStars) : "") + ")");
            for (int i = 0; i < TarotDeck.Length; i++)
            {
                var td = TarotDeck[i];
                sb.AppendLine((owned.Contains(td.Id) ? "★ " : "○ ") + td.Numeral + "·" + td.Name
                    + (owned.Contains(td.Id) ? (" —— " + td.Motto) : "（未点亮）"));
            }
            sb.Append(owned.Count >= TarotDeck.Length
                ? "★ 已集齐8张！每次 /冒险 自动获赠【星穹护符】（氧气上限+1）。每次打通第 6 幕随机抽 1 张，重复自动折算 +2 币。"
                : "每次打通第 6 幕随机抽 1 张，重复自动折算 +2 币；集齐全部8张后，每次 /冒险 自动获赠【星穹护符】（氧气上限+1）。");
            return sb.ToString();
        }
    }

    byte[] BuildTarotDeckCardBytes(string uidKey, string senderName, long groupId)
    {
        string pName;
        List<int> cardsSnap;
        int stars;
        lock (ledgerLock)
        {
            bool isNew = !byId.ContainsKey(uidKey);
            var u = GetOrCreateUserLocked(uidKey, senderName, groupId);
            if (isNew) SaveLedgerLocked();
            pName = u.Name;
            cardsSnap = u.TarotCards != null ? new List<int>(u.TarotCards) : new List<int>();
            stars = u.TarotStars;
        }
        return RenderTarotDeckCardPng(pName, cardsSnap, stars);
    }

    string HandleSignIn(string uidKey, string senderName, long groupId, out string note)
    {
        note = "对方今天已经签过到了。";
        string cn = CoinName();
        string today = DateTime.Now.ToString("yyyy-MM-dd");
        string yesterday = DateTime.Now.AddDays(-1).ToString("yyyy-MM-dd");
        int minC = SignMin();
        int maxC = SignMax();
        if (maxC < minC) maxC = minC;

        lock (ledgerLock)
        {
            var u = GetOrCreateUserLocked(uidKey, senderName, groupId);
            if (u.LastSignDate == today)
            {
                return senderName + " 今天已经签过到啦，明天再来摸鱼吧~ 当前余额：" + u.Coins + " " + cn + "（连签 " + u.SignStreak + " 天）";
            }

            int baseCoins = rng.Next(minC, maxC + 1);
            u.SignStreak = (u.LastSignDate == yesterday) ? (u.SignStreak + 1) : 1;
            u.LastSignDate = today;
            u.TotalSigns++;

            int streakBonus = 0;
            if (u.SignStreak >= 14) streakBonus = 25;
            else if (u.SignStreak >= 7) streakBonus = 15;
            else if (u.SignStreak >= 3) streakBonus = 5;

            bool crit = rng.NextDouble() < 0.05;
            int critBonus = crit ? 15 : 0;
            int totalGain = baseCoins + streakBonus + critBonus;
            u.Coins += totalGain;

            SaveLedgerLocked();
            try { host.Invalidate(); } catch { }

            var sb = new StringBuilder();
            note = "对方签到成功，获得 " + totalGain + " " + cn + "。";
            sb.Append("签到成功！").Append(senderName).Append(" 获得 ").Append(totalGain).Append(' ').Append(cn);
            if (streakBonus > 0 || crit)
            {
                sb.Append("（基础 ").Append(baseCoins);
                if (streakBonus > 0) sb.Append(" + 连签").Append(u.SignStreak).Append("天奖 ").Append(streakBonus);
                if (crit) sb.Append(" + " + AssistantName + "心情暴击 ").Append(critBonus);
                sb.Append("）");
            }
            sb.Append("\n当前余额：").Append(u.Coins).Append(' ').Append(cn)
              .Append("｜连签 ").Append(u.SignStreak).Append(" 天（累计 ").Append(u.TotalSigns).Append(" 天）");
            return sb.ToString();
        }
    }

    string HandleFortune(string uidKey, string senderName, long groupId, out string note)
    {
        note = "对方想测运势，" + AssistantName + "说明了当前无法测算。";
        if (!CfgBool("enableFortune", true)) return "老板把 /运势 关掉啦，今天全凭自己发挥~";
        int cost = CfgIntPos("priceFortune", 2);
        int dailyLim = CfgIntPos("fortuneDailyLimit", 3);
        string cn = CoinName();
        lock (ledgerLock)
        {
            var u = GetOrCreateUserLocked(uidKey, senderName, groupId);
            EnsureDailyResetLocked(u);
            if (u.DailyFortuneCount >= dailyLim)
                return senderName + " 今天已经测满 " + dailyLim + " 次运势啦，别再摇签筒了，明天再来~";
            if (u.Coins < cost)
                return "测一次今日运势要 " + cost + " " + cn + "，你现在只有 " + u.Coins + " 枚，先去 /签到 吧~";
            u.Coins -= cost;
            u.DailyFortuneCount++;
            string fortune = Fortunes[rng.Next(Fortunes.Length)];
            SaveLedgerLocked();
            try { host.Invalidate(); } catch { }
            note = AssistantName + "给对方抽了一签今日运势。";
            return "【" + senderName + " 的今日运势】\n"
                 + fortune + "\n"
                 + "（消耗 " + cost + " " + cn + "，余额 " + u.Coins + "｜今日剩余 " + Math.Max(0, dailyLim - u.DailyFortuneCount) + "/" + dailyLim + " 次）";
        }
    }

    static string LocalGameDay() { return DateTime.Now.ToString("yyyy-MM-dd"); }

    static string PlayerTitle(UserAccount u)
    {
        if (u == null) return "初入浅滩";
        bool fullTarot = u.TarotCards != null && u.TarotCards.Count >= TarotDeck.Length;
        bool fullGacha = u.GachaCards != null && u.GachaCards.Count >= GachaCardDeck.Length;
        if (fullTarot && u.AdvHighWins >= 5) return "星穹航海王";
        if (fullGacha) return "星海典藏家";
        if (u.AdvHighWins >= 5) return "深渊破局者";
        if (fullTarot) return "星盘收集家";
        if (u.AdvClears >= 5) return "沉船寻宝客";
        if (u.AdvPlayed >= 3) return "潮汐潜行者";
        if (u.FeedCount >= 10) return "御用干饭官";
        return "初入浅滩";
    }

    string HandleBuySupply(string uidKey, string senderName, long groupId, string arg, out string note)
    {
        note = "对方询问了便携深海补给的购买方法。";
        string pf = Prefix();
        string cn = CoinName();
        string tok = (arg ?? "").Trim().ToLowerInvariant();
        int kind = 0; // 1=O2, 2=StarSand, 3=RiceBall
        string itemName = "";
        int price = 0;
        if (tok == "氧气瓶" || tok == "氧气" || tok == "备用氧气" || tok == "o2" || tok == "1")
        { kind = 1; itemName = "便携氧气瓶"; price = PriceShopO2; }
        else if (tok == "星砂" || tok == "幸运星砂" || tok == "沙" || tok == "2")
        { kind = 2; itemName = "幸运星砂"; price = PriceShopSand; }
        else if (tok == "饭团" || tok == "秘制饭团" || tok == "备用饭团" || tok == "3")
        { kind = 3; itemName = "备用饭团"; price = PriceShopRice; }

        lock (ledgerLock)
        {
            var u = GetOrCreateUserLocked(uidKey, senderName, groupId);
            if (kind == 0)
            {
                return "【深海便携行囊补给】（局内按数字使用，每类限存 " + MaxShopStock + " 个）\n"
                    + "· " + pf + "购买 氧气瓶（" + PriceShopO2 + " " + cn + "）：局内发 7 回 2 氧（持 " + u.StockO2 + " 个）\n"
                    + "· " + pf + "购买 星砂（" + PriceShopSand + " " + cn + "）：局内发 8 下次检定 +10%（持 " + u.StockStarSand + " 袋）\n"
                    + "· " + pf + "购买 饭团（" + PriceShopRice + " " + cn + "）：局内发 4 多吃 1 口回 +4体+1氧（持 " + u.StockRiceBall + " 个）";
            }
            int cur = kind == 1 ? u.StockO2 : (kind == 2 ? u.StockStarSand : u.StockRiceBall);
            if (cur >= MaxShopStock)
            {
                note = "对方的深海便携补给已达库存上限。";
                return itemName + " 已经塞满 " + MaxShopStock + "/" + MaxShopStock + " 个啦，等下潜用掉再来买吧~";
            }
            if (u.Coins < price)
            {
                note = "对方买深海补给时鱼鱼币不够。";
                return itemName + " 需要 " + price + " " + cn + "，你钱包里只有 " + u.Coins + " 枚~";
            }
            u.Coins -= price;
            if (kind == 1) u.StockO2++;
            else if (kind == 2) u.StockStarSand++;
            else u.StockRiceBall++;
            SaveLedgerLocked();
            try { host.Invalidate(); } catch { }
            int after = cur + 1;
            string useHint = kind == 1 ? "下潜时发 7 立即 +2 氧" : (kind == 2 ? "下潜时发 8 下一次检定 +10%" : "下潜自带饭团吃完后发 4 再补一次(+4体+1氧)");
            note = "对方购买了一个" + itemName + "放进行囊。";
            return "购买成功！放进 1 个【" + itemName + "】（当前 " + after + "/" + MaxShopStock + "，" + useHint + "）。消耗 " + price + " " + cn + "，钱包余 " + u.Coins + " " + cn + "。";
        }
    }

    string BuildBagText(string uidKey, string senderName, long groupId)
    {
        string pf = Prefix();
        lock (ledgerLock)
        {
            var u = GetOrCreateUserLocked(uidKey, senderName, groupId);
            if (u.GachaCards == null) u.GachaCards = new List<int>();
            SaveLedgerLocked();
            return "【" + u.Name + " 的深海行囊】\n"
                + "· 单飞改运签：" + u.StockLuckyCharm + "/" + MaxShopStock + " 枚（" + pf + "单飞 自动触发：空手保底 10 币 / 中奖 +12 币）\n"
                + "· 便携氧气瓶：" + u.StockO2 + "/" + MaxShopStock + " 个（" + pf + "冒险 局内发 7 回 2 氧）\n"
                + "· 幸运星砂：" + u.StockStarSand + "/" + MaxShopStock + " 袋（" + pf + "冒险 局内发 8 下次检定 +10%）\n"
                + "· 备用饭团：" + u.StockRiceBall + "/" + MaxShopStock + " 个（" + pf + "冒险 饭团用空后再发 4 使用，+4体+1氧）\n"
                + "· 星海拍立得卡册：" + u.GachaCards.Count + "/" + GachaCardDeck.Length + " 张（发 " + pf + "卡册 查看）\n"
                + "想补充补给：" + pf + "购买 氧气瓶 / 星砂 / 饭团；改运签与拍立得出自 " + pf + "抽奖";
        }
    }

    string BuildCareerText(string uidKey, string senderName, long groupId)
    {
        lock (ledgerLock)
        {
            var u = GetOrCreateUserLocked(uidKey, senderName, groupId);
            SaveLedgerLocked();
            int tarotCnt = u.TarotCards != null ? u.TarotCards.Count : 0;
            string rate = u.AdvPlayed > 0 ? ((u.AdvClears * 100.0 / u.AdvPlayed).ToString("0.0", CultureInfo.InvariantCulture) + "%") : "0%";
            return "【" + u.Name + " · " + PlayerTitle(u) + "】\n"
                + "· 出海总计：" + u.AdvPlayed + " 局｜通关：" + u.AdvClears + " 次（通关率 " + rate + "｜险境破局 " + u.AdvHighWins + " 次｜遇险 " + u.AdvWipes + " 次）\n"
                + "· 单局最高收获：" + u.AdvBestLoot + " " + CoinName() + "｜大成功：" + u.AdvCrits + " 次｜为友助威：" + u.CheerGiven + " 次\n"
                + "· 星穹塔罗：" + tarotCnt + "/" + TarotDeck.Length + " 张｜投喂" + AssistantName + "：" + u.FeedCount + " 次｜行囊：氧" + u.StockO2 + "/砂" + u.StockStarSand + "/饭" + u.StockRiceBall;
        }
    }

    byte[] BuildCareerCardBytes(string uidKey, string senderName, long groupId)
    {
        string cn = CoinName();
        string pName, title;
        long pCoins;
        int advPlayed, advClears, advHighWins, advWipes, advBestLoot, advCrits, cheerGiven, feeds, tarotCnt, tarotStars, sO2, sSand, sRice;
        lock (ledgerLock)
        {
            bool isNew = !byId.ContainsKey(uidKey);
            var u = GetOrCreateUserLocked(uidKey, senderName, groupId);
            if (isNew) SaveLedgerLocked();
            pName = u.Name; title = PlayerTitle(u); pCoins = u.Coins;
            advPlayed = u.AdvPlayed; advClears = u.AdvClears; advHighWins = u.AdvHighWins; advWipes = u.AdvWipes;
            advBestLoot = u.AdvBestLoot; advCrits = u.AdvCrits; cheerGiven = u.CheerGiven; feeds = u.FeedCount;
            tarotCnt = u.TarotCards != null ? u.TarotCards.Count : 0;
            tarotStars = u.TarotStars;
            sO2 = u.StockO2; sSand = u.StockStarSand; sRice = u.StockRiceBall;
        }
        return RenderCareerCardPng(pName, title, pCoins, cn,
            advPlayed, advClears, advHighWins, advWipes,
            advBestLoot, advCrits, cheerGiven, feeds,
            tarotCnt, tarotStars, sO2, sSand, sRice);
    }

    string HandleCheer(IncomingMessageEvent ev, string uidKey, string senderName, out string note)
    {
        note = "对方试图给正在冒险的群友助威。";
        string pf = Prefix();
        if (ev.GroupId <= 0)
        {
            note = "助威指令仅在群聊观战中可用。";
            return "助威要喊群友一起才热闹哦~ 在群里有人下潜时发 " + pf + "助威 即可！";
        }
        lock (ledgerLock)
        {
            Voyage voyage = FindConversationVoyage(ev.GroupId, uidKey);
            if (voyage == null)
            {
                note = "当前群里没有正在进行的深海冒险。";
                return "当前群里还没人下潜冒险呢，先喊人发 " + pf + "冒险 下水再助威吧~";
            }
            if (string.Equals(voyage.Player, uidKey, StringComparison.Ordinal))
            {
                note = "玩家自己不能给自己助威。";
                return "哪有自己站在海底给自己敲锣打鼓的呀！喊旁边围观的群友发 " + pf + "助威 吧~";
            }
            if (voyage.CheeredBy == null) voyage.CheeredBy = new List<string>();
            if (voyage.CheeredBy.Contains(uidKey))
            {
                note = "同一位群友本局已经助威过了。";
                return "你这局已经帮 " + PublicPlayerName(voyage) + " 加过油啦，省点嗓子看他操作吧~";
            }
            var cheerer = GetOrCreateUserLocked(uidKey, senderName, ev.GroupId);
            cheerer.CheerGiven++;
            voyage.CheeredBy.Add(uidKey);
            bool addedBuff = voyage.CheerBonus <= 0;
            if (addedBuff)
            {
                voyage.CheerBonus = 4;
                voyage.LastActionSummary = "群友来助威打气(+4%士气)";
            }
            SaveLedgerLocked();
            try { host.Invalidate(); } catch { }
            note = addedBuff ? "群友助威成功，冒险者下次掷骰获士气加护。" : "群友热情欢呼，士气继续高涨。";
            string targetName = PublicPlayerName(voyage);
            return addedBuff
                ? ("📣 收到来自 " + cheerer.Name + " 的深海助威！「" + targetName + "，稳住别慌呀~」下一次判定获得 +4% 士气加护！")
                : ("📣 " + cheerer.Name + " 也加入了岸边应援团！（本局士气加护已达 +4% 上限，" + targetName + " 冲鸭！）");
        }
    }

}
