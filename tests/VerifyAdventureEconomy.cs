using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using DSPlugin;

internal static class VerifyAdventureEconomy
{
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    sealed class FixedTide : Random
    {
        internal int Roll = 1;
        internal int SoloRoll = 0;
        public override int Next(int maxValue) { return maxValue == 100 ? SoloRoll : 0; }
        public override int Next(int minValue, int maxValue) { return minValue == 1 && maxValue == 101 ? Roll : minValue; }
        public override double NextDouble() { return 0.5; }
    }

    static void Require(bool ok, string detail)
    {
        if (!ok) throw new Exception("Adventure economy: " + detail);
    }

    static IncomingMessageEvent Move(YuyuShopPlugin p, long group, string text, bool blocked = false)
    {
        var ev = new IncomingMessageEvent { GroupId = group, UserId = 19631, SenderName = "试航",
            Directed = true, Text = text, QuotaBlocked = blocked };
        p.OnIncomingMessage(ev);
        Require(ev.Handled, "unhandled " + text);
        return ev;
    }

    static IDictionary Map(object obj, string field, BindingFlags flags)
    { return (IDictionary)obj.GetType().GetField(field, flags).GetValue(obj); }

    static YuyuShopPlugin.Voyage Dive(YuyuShopPlugin p, long group)
    {
        object ledger = typeof(YuyuShopPlugin).GetField("ledger", Private).GetValue(p);
        return (YuyuShopPlugin.Voyage)Map(ledger, "Voyages", BindingFlags.Instance | BindingFlags.Public)
            [group.ToString(CultureInfo.InvariantCulture) + "/19631"];
    }

    static object Account(YuyuShopPlugin p)
    { return Map(p, "byId", Private)["19631"]; }

    static long Coins(YuyuShopPlugin p)
    {
        var a = Account(p);
        return Convert.ToInt64(a.GetType().GetField("Coins").GetValue(a), CultureInfo.InvariantCulture);
    }

    static void SetInt(YuyuShopPlugin p, string name, int value)
    {
        var a = Account(p); a.GetType().GetField(name).SetValue(a, value);
    }

    static int Count(YuyuShopPlugin p, string name)
    {
        var a = Account(p);
        return Convert.ToInt32(a.GetType().GetField(name).GetValue(a), CultureInfo.InvariantCulture);
    }

    static void Begin(YuyuShopPlugin p, long group, int stake)
    {
        long before = Coins(p);
        Move(p, group, "/冒险 机械潜师");
        Require(Dive(p, group) != null && Coins(p) == before - 20, "one entry fee");
        Move(p, group, "/加注 " + stake);
        Require(Dive(p, group).ExtraStake == stake && Coins(p) == before - 20 - stake, "authorized stake");
    }

    static void Injury(YuyuShopPlugin p, FixedTide random, long group)
    {
        random.Roll = 1;
        Begin(p, group, 10);
        for (int i = 0; i < 5; i++) Move(p, group, "1");
        var v = Dive(p, group);
        Require(v != null && v.Step == 5 && v.Loot > 0, "real six-act progression");
        // Protect this specific fixture against later differences in arc damage.
        v.Health = 8; v.Oxygen = 7;
        random.Roll = 80;
        Move(p, group, "1");
        Require(Dive(p, group) == v && v.FinalSecondChance, "real narrow final failure");
    }

    static void RetreatTests(YuyuShopPlugin p, FixedTide random, ShopHostProxy proof)
    {
        Move(p, 901, "/签到");
        long funded = Coins(p);
        Require(funded == 500, "isolated test budget");
        Begin(p, 901, 35);
        string port = Move(p, 901, "/状态").ReplyText;
        Require(!port.Contains("加注 10~5") && !port.Contains("掏钱包加码15币"), "impossible stake shortcut hidden");
        Move(p, 901, "0");
        Require(Dive(p, 901).Step == 0 && Coins(p) == funded - 55, "start-and-idle cannot harvest");
        Move(p, 901, "/撤离");
        Require(Dive(p, 901) == null && Coins(p) == funded - 55 + 14, "ordinary retreat keeps 40% stake only");

        Begin(p, 902, 10);
        long before = Coins(p);
        proof.Quota(902L);
        Require(Dive(p, 902) == null && Coins(p) == before + 10, "quota interruption before final returns just stake");

        // Compare all actual exit paths with the same policy after a terminal setback.
        string[] actions = { "0", "3", "/撤离", "/结束游戏", "idle", "quota", "blocked" };
        for (int i = 0; i < actions.Length; i++)
        {
            long group = 910 + i;
            Injury(p, random, group);
            long loot = Dive(p, group).Loot;
            before = Coins(p);
            if (actions[i] == "idle") p.OnTick(DateTime.UtcNow.AddMinutes(21));
            else if (actions[i] == "quota") proof.Quota(group);
            else Move(p, group, actions[i] == "blocked" ? "/行动 3" : actions[i], actions[i] == "blocked");
            Require(Dive(p, group) == null && Coins(p) == before + loot * 55L / 100, "genuine final loss not bypassed with " + actions[i]);
            proof.Quota(group);
            p.OnTick(DateTime.UtcNow.AddMinutes(22));
            Require(Coins(p) == before + loot * 55L / 100, "no double payout " + actions[i]);
        }
    }

    static void SoloTests(YuyuShopPlugin p, FixedTide random)
    {
        foreach (string gear in new[] { "", "磁力捞钩", "水母气囊", "回声海螺", "潮汐提灯", "万能铜匙", "铁锚护符", "珊瑚罗盘", "老千筹码" })
            Require(Enumerable.Range(0, 100).Sum(i => YuyuShopPlugin.RollSoloReward(gear, i)) == 100 * YuyuShopPlugin.SoloGearCost(gear),
                "unchanged no-charm EV for " + gear);
        long b = Coins(p);
        string odds = Move(p, 901, "/单飞 概率").ReplyText;
        Require(odds.Contains("亏本 70%，空手 25%") && odds.Contains("亏本 63%，空手 48%") &&
            odds.Contains("每日限 2 次") && Coins(p) == b && Count(p, "DailySoloCount") == 0, "free real odds including configured limit");
        SetInt(p, "StockLuckyCharm", 3);
        random.SoloRoll = 0;
        var rescued = Move(p, 901, "/单飞 老千筹码").ReplyText;
        Require(Coins(p) == b - 40 + 10 && Count(p, "StockLuckyCharm") == 2 &&
            rescued.Contains("保底捞回 10") && !rescued.Contains("顺风显灵额外加码 +12"), "empty floor and bonus are exclusive");
        random.SoloRoll = 99;
        var jackpot = Move(p, 901, "/单飞 老千筹码").ReplyText;
        Require(Coins(p) == b - 40 + 10 - 40 + 280 + 12 && Count(p, "StockLuckyCharm") == 1 &&
            jackpot.Contains("顺风显灵额外加码 +12"), "one charm and one jackpot, only +12");
        b = Coins(p);
        Require(Move(p, 901, "/单飞").ReplyText.Contains("2 次") && Coins(p) == b && Count(p, "StockLuckyCharm") == 1,
            "daily limit cannot consume charm");
    }

    internal static void Run()
    {
        var dir = Path.Combine(Path.GetTempPath(), "verify-adventure-economy-" + Guid.NewGuid().ToString("N"));
        try
        {
            ShopHostProxy proof;
            var proofHost = ShopHostProxy.Create(dir, out proof);
            proof.Config["enableCardImages"] = "false";
            proof.Config["adventureDailyLimit"] = "20";
            proof.Config["soloDailyLimit"] = "2";
            proof.Config["signMin"] = "500";
            proof.Config["signMax"] = "500";
            var shop = new YuyuShopPlugin();
            var dice = new FixedTide();
            typeof(YuyuShopPlugin).GetField("rng", Private).SetValue(shop, dice);
            shop.Init(proofHost);
            RetreatTests(shop, dice, proof);
            SoloTests(shop, dice);
            shop.Shutdown();
            Console.WriteLine("[PASS] Adventure economy: all real exit paths, cliff, solo odds/charm/limit");
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                foreach (string f in Directory.GetFiles(dir, "ledger.json*")) File.Delete(f);
                Directory.Delete(dir);
            }
        }
    }
}
