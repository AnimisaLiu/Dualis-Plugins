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
    public void OnGroupJudge(GroupJudgeEvent ev) { }
    public void OnBeforePromptBuild(PromptBuildEvent ev)
    {
        if (ev == null || ev.UserId < 0 || ev.GroupId < 0 || (ev.GroupId == 0 && ev.UserId == 0 && !ev.IsOwner)) return;
        if (ev.GroupId > 0 && IsGroupDisabled(ev.GroupId)) return;
        // 逐个读取，牌桌锁和冒险账本锁不嵌套。各游戏的公开状态可同时存在。
        string actor = ActorKey(ev.UserId, ev.SenderName, ev.IsOwner);
        string tavern = LiarPromptState(ev);
        if (tavern.Length > 0) ev.SystemPrompt += "\n" + tavern;
        string blackjack = BlackjackPromptState(ev.GroupId, actor);
        if (blackjack.Length > 0) ev.SystemPrompt += "\n" + blackjack;
        lock (ledgerLock)
        {
            Voyage voyage = FindConversationVoyage(ev.GroupId, actor);
            if (voyage == null) return;
            string shortName = PublicPlayerName(voyage);
            if (shortName.Length > 10) shortName = shortName.Substring(0, 10);
            string summary = !string.IsNullOrWhiteSpace(voyage.LastActionSummary) ? voyage.LastActionSummary : PublicVoyageResult(voyage);
            summary = (summary ?? "").Replace("装备", "遗物").Trim();
            if (summary.Length > 26) summary = summary.Substring(0, 26);
            string line = "\n[冒险状态] " + shortName + " 玩《" + VoyageArcTitle(voyage) + "》第 "
                + (voyage.Step + 1) + "/6 幕：" + summary + "（日常聊别推游戏）";
            if (line.Length >= 114) line = line.Substring(0, 113);
            ev.SystemPrompt += line;
        }
    }
    public void OnAfterLlmReply(LlmReplyEvent ev) { }
    public void OnBeforeSendMessage(OutgoingMessageEvent ev) { }
    public void OnMemoryExtracted(MemoryEvent ev) { }
    public void OnPersonaChanged(string oldName, string newName) { }

    void SendSettlementNotice(long target, string playerId, string message, string historyNote)
    {
        if (target == 0 || host == null) return;
        try
        {
            var receiptHost = host as IPluginReceiptHost;
            if (receiptHost != null)
            {
                long player;
                long.TryParse(playerId, out player);
                receiptHost.SendToWithHistory(target, message, historyNote, player);
            }
            else if (target < 0)
            {
                host.SendTo(target, message);
            }
            else if (hostV2 != null)
            {
                var segments = new object[] { new { type = "at", data = new { qq = playerId } },
                    new { type = "text", data = new { text = message } } };
                hostV2.SendRawOneBot("send_group_msg", JsonSerializer.Serialize(new { group_id = target, message = segments }, LedgerJsonOptions));
            }
        }
        catch { }
    }

    void OnQuotaBlocked(object payload)
    {
        long target;if(!long.TryParse(Convert.ToString(payload),out target)||target==0)return;
        var notices = new List<Tuple<string, string, int>>();
        lock (ledgerLock)
        {
            foreach (var pair in ledger.Voyages.ToArray())
            {
                var v = pair.Value;
                if (target > 0 ? v.Group != target : (v.Group != 0 || v.Player != (-target).ToString())) continue;
                UserAccount acc;
                if (!byId.TryGetValue(v.Player, out acc)) acc = GetOrCreateUserLocked(v.Player, "", v.Group);
                int totalGot;
                string result = SettleVoyage(pair.Key, v, acc, VoyageCloseMode.QuotaInterrupted, out totalGot);
                notices.Add(Tuple.Create(v.Player, result, totalGot));
            }
            if (notices.Count > 0) SaveLedgerLocked();
        }
        foreach (var notice in notices)
        {
            SendSettlementNotice(target, notice.Item1, notice.Item2,
                "深海调查因会话限额结束，结算 " + notice.Item3 + " 个鱼鱼币。");
        }
    }

    // ==================== 各指令实现 ====================

    static List<Tuple<string, string>> TableHelpRows(string pf)
    {
        return new List<Tuple<string, string>>
        {
            Tuple.Create(pf + "二十一点", "免费开局，接着发「" + pf + "要牌」或「" + pf + "停牌」。付费局用「" + pf + "二十一点 下注40」（4–40，省略金额押4）。"),
            Tuple.Create(pf + "骗子酒馆", "单人练习免费；" + pf + "加入 · " + pf + "出牌 对应牌的数字（可一次出多张） · " + pf + "质疑 · " + pf + "手牌（每轮自动私发，手牌只私发，可用指令补看）。多人付费桌：" + pf + "骗子酒馆 下注40（4–40，省略金额押4），其他人发「" + pf + "加入 下注40」确认同额。桌主用「" + pf + "结束游戏」取消候场；「" + pf + "离开」退一半本金（向下取整），余下留奖池。候场或当前玩家超时 10 分钟结束；详见「" + pf + "骗子酒馆 规则」。")
        };
    }

    static List<Tuple<string, string>> AdminHelpRows(string pf)
    {
        return new List<Tuple<string, string>>
        {
            Tuple.Create(pf + "发币", "@某人或QQ号 数量　增加余额"),
            Tuple.Create(pf + "扣币", "@某人或QQ号 数量　扣减余额"),
            Tuple.Create(pf + "重置签到", "@某人或QQ号　允许对方今天重新签到"),
            Tuple.Create(pf + "商店状态", "查看运营统计，也可用 //shop 状态")
        };
    }

    string BuildHelpText(bool management)
    {
        string prefix = Prefix();
        string coins = CoinName();
        string header = Cfg("helpHeader", "").Trim();
        var help = new StringBuilder();
        if (management)
        {
            help.AppendLine("【鱼鱼小卖部 · 管理指令】");
            foreach (var row in AdminHelpRows(prefix)) help.AppendLine(row.Item1 + "　" + row.Item2);
            return help.ToString().TrimEnd();
        }
        help.AppendLine(header.Length > 0 ? header : "鱼鱼小卖部 · 指令手册");
        help.AppendLine("群里可直接发指令或先 @" + AssistantName + "；平时聊天、看图、点歌、查资料直接开口就行。");
        help.AppendLine();
        help.AppendLine("【钱包与日常】");
        help.AppendLine(prefix + "签到　每日领 " + SignMin() + "～" + SignMax() + " " + coins + "，连签有加成。");
        help.AppendLine(prefix + "钱包　查余额、连签和排名。");
        help.AppendLine(prefix + "排行 / " + prefix + "投喂榜　查余额榜或白米饭投喂榜。");
        int tax = TransferTaxPct();
        help.AppendLine(prefix + "转账 @对方或QQ号 数量　给已开钱包的人转币"
            + (tax > 0 ? "，扣 " + tax + "% 手续费" : "") + "。");
        help.AppendLine(prefix + "商店　查个人余额、价目与今日剩余次数。");

        bool hasFortune = CfgBool("enableFortune", true);
        bool hasFeed = CfgBool("enableFeed", true);
        bool hasBox = CfgBool("enableBox", true);
        bool hasGacha = CfgBool("enableGacha", true);
        if (hasFortune || hasFeed || hasBox || hasGacha)
        {
            help.AppendLine();
            help.AppendLine("【休闲小卖部】");
            if (hasFortune)
                help.AppendLine(prefix + "运势　抽今日运势签，" + CfgIntPos("priceFortune", 2) + " " + coins
                    + "，每日限 " + CfgIntPos("fortuneDailyLimit", 3) + " 次。");
            if (hasFeed)
                help.AppendLine(prefix + "投喂　请" + AssistantName + "吃一碗白米饭，" + CfgIntPos("priceFeed", 15) + " " + coins + "。");
            if (hasBox)
            {
                int price = CfgIntPos("priceBox", 20);
                help.AppendLine(prefix + "盲盒　" + price + " " + coins + " 一抽（平均返币90%，每日限 " + CfgIntPos("boxDailyLimit", 3)
                    + " 次，最高返 " + (5L * price) + "）。");
            }
            if (hasGacha)
            {
                int gPrice = CfgIntPos("priceGacha", 20);
                help.AppendLine(prefix + "抽奖　" + gPrice + " " + coins + " 一抽（含物估值95%，不保本，每日限 "
                    + CfgIntPos("gachaDailyLimit", 5) + " 次）；" + prefix + "抽奖 奖池 看概率，" + prefix + "卡册 看图鉴。");
            }
        }

        help.AppendLine();
        help.AppendLine("【深海冒险与单飞】");
        help.AppendLine(prefix + "冒险 [寻宝猎人/机械潜师/秘语学者]　" + AdventureEntryCost + " " + coins + " 开局，每日限 " + CfgIntPos("adventureDailyLimit", 5) + " 局 · 8剧本×6幕深海跑团。");
        help.AppendLine(prefix + "冒险规则　一站式攻略：全部冒险与局内指令（购买、行囊、加注、助威、牌面、战绩、状态、撤离）、职业体氧、8遗物与6异象。");
        help.AppendLine(prefix + "单飞 [遗物名]　默认10 " + coins + "轻装出海，或带八大遗物（15~40" + coins + "，如 " + prefix + "单飞 老千筹码），带回手账图文，每日限 " + SoloDailyLimit() + " 次。");
        help.AppendLine();
        help.AppendLine("【星海牌桌 · 默认免费】");
        foreach (var row in TableHelpRows(prefix)) help.AppendLine(row.Item1 + "　" + row.Item2);
        return help.ToString().TrimEnd();
    }

    byte[] BuildHelpCardBytes(bool management)
    {
        string prefix = Prefix();
        string coins = CoinName();
        string header = Cfg("helpHeader", "").Trim();
        string title = header.Length > 0 ? header : "鱼鱼小卖部 · 指令手册";
        string subtitle = "群里可直接发指令或先 @" + AssistantName + "；平时聊天、看图、点歌、查资料直接开口就行。";

        var sections = new List<Tuple<string, List<Tuple<string, string>>>>();
        if (management)
        {
            sections.Add(Tuple.Create("★ 管理员专用", AdminHelpRows(prefix)));
            return RenderHelpCardPng("鱼鱼小卖部 · 管理指令", "仅限小卖部管理员（暂停与群公告已独立为 group_control 插件）。", prefix, sections);
        }

        var wallet = new List<Tuple<string, string>>
        {
            Tuple.Create(prefix + "签到", "每日领 " + SignMin() + "～" + SignMax() + " " + coins + "，连签有额外奖励"),
            Tuple.Create(prefix + "钱包", "星座资产卡：查看余额、排名与今日剩余次数"),
            Tuple.Create(prefix + "排行 / " + prefix + "投喂榜", "查看本群" + coins + "富豪榜或白米饭投喂榜"),
            Tuple.Create(prefix + "转账 @对方 数量", "给已开钱包的人转币" + (TransferTaxPct() > 0 ? ("（扣 " + TransferTaxPct() + "% 白饭税）") : "")),
            Tuple.Create(prefix + "商店", "查个人余额、价目表与各项每日剩余额度")
        };
        sections.Add(Tuple.Create("◈ 钱包与日常", wallet));

        var leisure = new List<Tuple<string, string>>();
        if (CfgBool("enableFortune", true))
            leisure.Add(Tuple.Create(prefix + "运势", CfgIntPos("priceFortune", 2) + " " + coins + " · 抽今日运势签，每日限 " + CfgIntPos("fortuneDailyLimit", 3) + " 次"));
        if (CfgBool("enableFeed", true))
            leisure.Add(Tuple.Create(prefix + "投喂", CfgIntPos("priceFeed", 15) + " " + coins + " · 给" + AssistantName + "端一碗热腾腾的白米饭"));
        if (CfgBool("enableBox", true))
        {
            int price = CfgIntPos("priceBox", 20);
            leisure.Add(Tuple.Create(prefix + "盲盒", price + " " + coins + " 一抽（平均返币90%，每日限 " + CfgIntPos("boxDailyLimit", 3) + " 次，最高返 " + (5L * price) + "）"));
        }
        if (CfgBool("enableGacha", true))
        {
            int gPrice = CfgIntPos("priceGacha", 20);
            leisure.Add(Tuple.Create(prefix + "抽奖 / " + prefix + "卡册", gPrice + " " + coins + " 一抽（不保本，" + prefix + "抽奖 奖池 查概率，每日限 " + CfgIntPos("gachaDailyLimit", 5) + " 次）"));
        }
        if (leisure.Count > 0)
            sections.Add(Tuple.Create("◈ 休闲小卖部", leisure));

        var adv = new List<Tuple<string, string>>
        {
            Tuple.Create(prefix + "冒险 [职业]", AdventureEntryCost + " " + coins + " 开局，每日限 " + CfgIntPos("adventureDailyLimit", 5) + " 局 · 8剧本×6幕深海互动跑团"),
            Tuple.Create(prefix + "冒险规则", "一站式攻略：全部冒险与局内指令（购买、行囊、加注、助威、牌面、战绩、状态、撤离）、体氧与8遗物"),
            Tuple.Create(prefix + "单飞 [遗物名]", "默认10 " + coins + "轻装出海，或带八大遗物(15~40币，例 " + prefix + "单飞 老千筹码)，每日限 " + SoloDailyLimit() + " 次")
        };
        sections.Add(Tuple.Create("✦ 深海冒险与单飞", adv));

        sections.Add(Tuple.Create("✦ 星海牌桌 · 默认免费", TableHelpRows(prefix)));

        return RenderHelpCardPng(title, subtitle, prefix, sections);
    }

}
