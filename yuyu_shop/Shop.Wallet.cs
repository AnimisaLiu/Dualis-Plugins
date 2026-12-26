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
    string HandleWallet(string uidKey, string senderName, long groupId)
    {
        string cn = CoinName();
        lock (ledgerLock)
        {
            var u = GetOrCreateUserLocked(uidKey, senderName, groupId);
            EnsureDailyResetLocked(u);
            SaveLedgerLocked();
            int rank, total;
            ComputeRankLocked(u.Id, groupId, out rank, out total);
            string today = LocalGameDay();
            string signed = (u.LastSignDate == today) ? "已签" : "未签";
            int gachaCnt = u.GachaCards != null ? u.GachaCards.Count : 0;
            return "【" + u.Name + " 的钱包 · " + PlayerTitle(u) + "】\n"
                 + "· 余额：" + u.Coins + " " + cn + "（" + (groupId > 0 ? "本群" : "全服") + "第 " + rank + "/" + total + " 名）\n"
                 + "· 签到：今日" + signed + "｜连续 " + u.SignStreak + " 天｜累计 " + u.TotalSigns + " 天｜投喂 " + u.FeedCount + " 次\n"
                 + "· 收藏：塔罗 " + (u.TarotCards != null ? u.TarotCards.Count : 0) + "/" + TarotDeck.Length + "｜拍立得 " + gachaCnt + "/" + GachaCardDeck.Length + "\n"
                 + "· 行囊：改运签" + u.StockLuckyCharm + " 氧" + u.StockO2 + " 砂" + u.StockStarSand + " 饭" + u.StockRiceBall;
        }
    }

    string HandleRank(long groupId, bool byFeed)
    {
        string cn = CoinName();
        lock (ledgerLock)
        {
            var list = new List<UserAccount>();
            foreach (var u in byId.Values)
            {
                if (groupId > 0 && !u.Groups.Contains(groupId)) continue;
                if (byFeed && u.FeedCount <= 0) continue;
                list.Add(u);
            }
            if (list.Count == 0)
                return byFeed ? "本群还没有人投喂过" + AssistantName + "，快去 /投喂 抢头香吧~" : "本群还没有人签到领" + cn + "，发 /签到 开张吧~";

            list.Sort((a, b) =>
            {
                int cmp = byFeed ? b.FeedCount.CompareTo(a.FeedCount) : b.Coins.CompareTo(a.Coins);
                return cmp != 0 ? cmp : b.TotalSigns.CompareTo(a.TotalSigns);
            });

            var sb = new StringBuilder();
            sb.Append(groupId > 0 ? "【本群" : "【全服")
              .Append(byFeed ? AssistantName + "投喂榜 Top " : (cn + "富豪榜 Top "))
              .Append(Math.Min(10, list.Count)).Append("】\n");
            for (int i = 0; i < list.Count && i < 10; i++)
            {
                var u = list[i];
                sb.Append(i + 1).Append(". ").Append(u.Name).Append(" —— ");
                if (byFeed)
                    sb.Append(u.FeedCount).Append(" 碗白饭（余额 ").Append(u.Coins).Append(' ').Append(cn).Append("）\n");
                else
                    sb.Append(u.Coins).Append(' ').Append(cn).Append("（连签 ").Append(u.SignStreak).Append(" 天）\n");
            }
            return sb.ToString().TrimEnd();
        }
    }

    string HandleTransfer(IncomingMessageEvent ev, string uidKey, string senderName, string arg, out string note)
    {
        long groupId = ev.GroupId;
        note = "对方的鱼鱼币转账未完成，" + AssistantName + "已说明原因。";
        string pf = Prefix();
        string cn = CoinName();
        string targetToken;
        long amount;
        if (!ParseTargetAndAmount(arg, out targetToken, out amount) || amount <= 0)
            return "用法：" + pf + "转账 @对方或QQ号 数量（例如：" + pf + "转账 @小明 20）";

        int taxPct = TransferTaxPct();
        lock (ledgerLock)
        {
            // 宿主另存指令回执前可能中断，账本中的交易号须与余额同时生效。
            string transfer = ev.MessageId == 0 ? null :
                "transfer/" + groupId + "/" + uidKey + "/" + ev.MessageId;
            if (transfer != null && ledger.ProcessedMoves.Contains(transfer))
            {
                note = "";
                return null;
            }
            var from = GetOrCreateUserLocked(uidKey, senderName, groupId);
            string err;
            var to = ResolveTargetUserLocked(targetToken, groupId, false, out err);
            if (to == null) return err;
            if (string.Equals(from.Id, to.Id, StringComparison.Ordinal))
                return "左手倒右手？" + AssistantName + "可不会白给你免税表演~";
            if (from.Coins < amount)
                return "余额不够啦！你只有 " + from.Coins + " " + cn + "，转不出 " + amount + "。";

            long tax = 0;
            if (taxPct > 0)
            {
                tax = (long)Math.Ceiling(amount * (taxPct / 100.0));
                if (tax < 1) tax = 1;
                if (tax >= amount) tax = amount - 1;
            }
            long received = amount - tax;
            if (received <= 0) return "转账金额太小，扣完税啥都不剩啦~";

            MarkMoveProcessedLocked(ev, transfer);
            from.Coins -= amount;
            to.Coins += received;
            ledger.TotalTaxBurned += tax;
            SaveLedgerLocked();
            try { host.Invalidate(); } catch { }

            note = "对方转账成功，收款人实收 " + received + " " + cn + "。";
            string taxNote = tax > 0 ? ("（" + AssistantName + "顺手收了 " + tax + " " + cn + " 白饭税）") : "";
            return "转账成功！" + from.Name + " → " + to.Name + " 实到 " + received + " " + cn + taxNote
                 + "\n你的余额：" + from.Coins + " " + cn + "｜对方余额：" + to.Coins + " " + cn;
        }
    }

    string HandleFeed(string uidKey, string senderName, long groupId, out string note)
    {
        note = "对方的投喂未完成，" + AssistantName + "已说明原因。";
        if (!CfgBool("enableFeed", true)) return "老板把 /投喂 关掉啦，今天" + AssistantName + "自己啃白饭~";
        int cost = CfgIntPos("priceFeed", 15);
        string cn = CoinName();
        lock (ledgerLock)
        {
            var u = GetOrCreateUserLocked(uidKey, senderName, groupId);
            if (u.Coins < cost)
                return "买白米饭要 " + cost + " " + cn + "，你现在只有 " + u.Coins + " 枚，先去 /签到 攒攒吧~";
            u.Coins -= cost;
            u.FeedCount++;
            ledger.TotalFeeds++;
            string line = FeedLines[rng.Next(FeedLines.Length)];
            SaveLedgerLocked();
            try { host.Invalidate(); } catch { }
            note = "对方成功投喂了" + AssistantName + "。";
            return line + "\n（消耗 " + cost + " " + cn + "，余额 " + u.Coins + "｜已累计投喂 " + u.FeedCount + " 次）";
        }
    }

    /// <summary>
    /// 防通胀盲盒概率表（理论返奖率严格 = 90.0%，长期净回收 10.0% 通胀）：
    ///   15.0% -> 0.00x（谢谢惠顾/反戳）
    ///   24.0% -> 0.50x（安慰奖）
    ///   25.0% -> 0.80x（小回血）
    ///   25.0% -> 1.20x（小赚）
    ///    9.0% -> 2.00x（欧皇）
    ///    2.0% -> 5.00x（超级锦鲤）
    ///   EV = 0 + 0.120 + 0.200 + 0.300 + 0.180 + 0.100 = 0.900 * ticketPrice
    /// </summary>
    public static void RollBlindBox(double roll01, int ticketPrice, out int reward, out string tierName, out bool pokeUser, out string flavor)
    {
        double r = roll01;
        if (r < 0.0) r = 0.0;
        if (r >= 1.0) r = 0.999999;
        int p = Math.Max(1, ticketPrice);
        pokeUser = false;

        if (r < 0.15)
        {
            reward = 0;
            tierName = "谢谢惠顾";
            pokeUser = (r >= 0.08);
            flavor = BlankBoxLines[(int)(r * 1000) % BlankBoxLines.Length];
        }
        else if (r < 0.39)
        {
            // 24% 档内均分奇数票价的半枚；0.8/1.2 两个等概率档取整误差相消。
            reward = p / 2 + ((p % 2 != 0 && r >= 0.27) ? 1 : 0);
            tierName = "半碗白饭安慰奖";
            flavor = "翻出半碗微温的白米饭，勉强回一口血";
        }
        else if (r < 0.64)
        {
            reward = (int)Math.Round(p * 0.80, MidpointRounding.AwayFromZero);
            tierName = "两根小鱼干";
            flavor = reward == p ? "这次正好回本啦。" : "差一点点就回本了！我啃了一口剩下的退给你";
        }
        else if (r < 0.89)
        {
            reward = (int)Math.Round(p * 1.20, MidpointRounding.AwayFromZero);
            tierName = "加蛋盖浇饭";
            flavor = reward == p ? "这次正好回本啦。" : "诶赚到了！小鱼干带蛋，手气不错嘛";
        }
        else if (r < 0.98)
        {
            reward = (int)Math.Round(p * 2.00, MidpointRounding.AwayFromZero);
            tierName = "欧皇豪华礼盒";
            flavor = "欧皇出货！我都有点眼红了，分我一口饭不过分吧";
        }
        else
        {
            reward = (int)Math.Round(p * 5.00, MidpointRounding.AwayFromZero);
            tierName = "★ 鲸鱼大秘宝 ★";
            flavor = "卧槽 2% 超级锦鲤！！我的小金库被你掏了一大块，赶紧跑！";
        }
    }

    // 与冒险共用有限的消息回执；在同一锁内随奖品、余额和当日次数一次落盘。
    bool BeginDrawLocked(IncomingMessageEvent ev, string uidKey)
    {
        if (ev.MessageId == 0) return true; // 桌面消息可无 ID
        string key = ev.GroupId + "/" + uidKey + "/" + ev.MessageId;
        if (ledger.ProcessedMoves.Contains(key)) return false;
        MarkMoveProcessedLocked(ev, key);
        return true;
    }

    string HandleBlindBox(IncomingMessageEvent ev, string uidKey, string senderName, out string note)
    {
        long groupId = ev.GroupId, rawUserId = ev.UserId;
        note = "对方没能开启盲盒，" + AssistantName + "已说明原因。";
        if (!CfgBool("enableBox", true)) return "老板把 /盲盒 关掉啦，今天不营业~";
        int cost = CfgIntPos("priceBox", 20);
        int dailyLim = CfgIntPos("boxDailyLimit", 3);
        string cn = CoinName();
        bool doPoke = false;
        string reply;

        lock (ledgerLock)
        {
            var u = GetOrCreateUserLocked(uidKey, senderName, groupId);
            EnsureDailyResetLocked(u);
            if (u.DailyBoxCount >= dailyLim)
                return "今天已经抽满 " + dailyLim + " 次盲盒啦，别上头，明天再来碰运气~（当前余额 " + u.Coins + " " + cn + "）";
            if (u.Coins < cost)
                return "抽一次盲盒要 " + cost + " " + cn + "，你现在只有 " + u.Coins + " 枚，明天记得 /签到 呀~";

            if (!BeginDrawLocked(ev, uidKey)) { note = ""; return null; }
            u.Coins -= cost;
            u.DailyBoxCount++;
            ledger.TotalBoxSpent += cost;

            int reward;
            string tierName, flavor;
            RollBlindBox(rng.NextDouble(), cost, out reward, out tierName, out doPoke, out flavor);

            u.Coins += reward;
            ledger.TotalBoxWon += reward;
            SaveLedgerLocked();

            note = "对方花 " + cost + " " + cn + "开盲盒，获得 " + reward + " " + cn + "。";
            int net = reward - cost;
            string netStr = net > 0 ? ("净赚 +" + net) : (net == 0 ? "不亏不赚" : ("净亏 " + net));
            reply = "【鱼鱼盲盒 · " + tierName + "】\n"
                  + flavor + "\n"
                  + "投入 " + cost + " → 开出 " + reward + " " + cn + "（" + netStr + "）\n"
                  + "余额：" + u.Coins + " " + cn + "｜今日剩余 " + Math.Max(0, dailyLim - u.DailyBoxCount) + "/" + dailyLim + " 次";
        }

        try { host.Invalidate(); } catch { }
        if (doPoke && hostV2 != null && rawUserId > 0)
        {
            try
            {
                if (groupId > 0)
                    hostV2.SendRawOneBot("group_poke", "{\"group_id\":" + groupId + ",\"user_id\":" + rawUserId + "}");
                else
                    hostV2.SendRawOneBot("friend_poke", "{\"user_id\":" + rawUserId + "}");
            }
            catch { }
        }
        return reply;
    }

    // ==================== 小卖部管理指令 ====================

    string HandleAdminAdjustCoins(long groupId, string arg, bool isAdd, out string note)
    {
        note = isAdd ? "管理员的发币操作未完成。" : "管理员的扣币操作未完成。";
        string pf = Prefix();
        string cn = CoinName();
        string targetToken;
        long amount;
        if (!ParseTargetAndAmount(arg, out targetToken, out amount) || amount <= 0)
            return "用法：" + pf + (isAdd ? "发币" : "扣币") + " @某人或QQ号 数量";

        lock (ledgerLock)
        {
            string err;
            var u = ResolveTargetUserLocked(targetToken, groupId, isAdd, out err);
            if (u == null) return err;
            if (isAdd) u.Coins += amount;
            else u.Coins = Math.Max(0, u.Coins - amount);
            SaveLedgerLocked();
            try { host.Invalidate(); } catch { }
            note = isAdd ? "管理员已为指定钱包发放鱼鱼币。" : "管理员已从指定钱包扣除鱼鱼币。";
            return (isAdd ? "已发放 " : "已扣除 ") + u.Name + " " + amount + " " + cn + "，当前余额：" + u.Coins + " " + cn;
        }
    }

    string HandleAdminResetSign(long groupId, string arg, out string note)
    {
        note = "管理员的签到重置操作未完成。";
        string token = (arg ?? "").Trim();
        if (token.Length == 0) return "用法：" + Prefix() + "重置签到 @某人或QQ号";
        lock (ledgerLock)
        {
            string err;
            var u = ResolveTargetUserLocked(token, groupId, false, out err);
            if (u == null) return err;
            u.LastSignDate = "";
            SaveLedgerLocked();
            try { host.Invalidate(); } catch { }
            note = "管理员已重置一位玩家的今日签到。";
            return "已重置 " + u.Name + " 的今日签到状态，现在可以重新 /签到 啦~";
        }
    }

    string BuildStatusText()
    {
        int users, todaySigns;
        long totalCoins, boxSpent, boxWon;
        SnapshotStats(out users, out todaySigns, out totalCoins, out boxSpent, out boxWon);
        long feeds, taxBurned, gSpent, gVal;
        lock (ledgerLock)
        {
            feeds = ledger.TotalFeeds;
            taxBurned = ledger.TotalTaxBurned;
            gSpent = ledger.TotalGachaSpent;
            gVal = ledger.TotalGachaValue;
        }
        string cn = CoinName();
        string rtp = boxSpent > 0
            ? ((boxWon * 100.0 / boxSpent).ToString("0.0", CultureInfo.InvariantCulture) + "%（投入" + boxSpent + " / 返出" + boxWon + "）")
            : "暂无记录（理论 90.0%）";
        string gRtp = gSpent > 0
            ? ((gVal * 100.0 / gSpent).ToString("0.0", CultureInfo.InvariantCulture) + "%（投入" + gSpent + " / 含物估值" + gVal + "）")
            : "暂无记录（含物估值 95%，不含里程碑）";
        return "【鱼鱼小卖部状态】\n"
             + "· 注册玩家：" + users + " 人｜今日签到：" + todaySigns + " 人\n"
             + "· 流通总量：" + totalCoins + " " + cn + "｜累计投喂：" + feeds + " 次\n"
             + "· 盲盒实测返奖率：" + rtp + "\n"
             + "· 星海抽奖含物估值（非实发币，不含里程碑）：" + gRtp + "\n"
             + "· 转账税累计回收：" + taxBurned + " " + cn;
    }

}
