using System;
using System.IO;
using System.Linq;
using System.Reflection;
using DSDream;
using DSPlugin;

// In-memory host and throwaway wallets only. Exercise the same command path used by QQ.
internal static class VerifyShopReturns
{
    sealed class Dice : Random
    {
        internal int Slot;
        public override int Next(int maxValue) { return maxValue == 1000 ? Slot : 0; }
        public override double NextDouble() { return (Slot + .5) / 1000.0; }
    }

    sealed class State
    {
        public Account[] Users = null;
    }
    sealed class Account
    {
        public string Id = "";
        public long Coins = 0;
        public int DailyBoxCount = 0, DailyGachaCount = 0, GachaMilestoneMask = 0, StockLuckyCharm = 0;
        public int[] GachaCards = null;
    }
    static Account Wallet(string file, int user)
    {
        return new CompatJsonSerializer().Deserialize<State>(File.ReadAllText(file)).Users.Single(u => u.Id == user.ToString());
    }
    static void Must(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException("Shop returns: " + message);
    }

    static void Distribution()
    {
        // Cover all rounding residues (periods 20 / 10), all price thresholds, both extrema.
        foreach (int price in Enumerable.Range(1, 40).Concat(new[] { 99999, 100000 }))
        {
            long box = 0, gross = 0, fresh = 0;
            int[] tiers = new int[7];
            for (int i = 0; i < 1000; ++i)
            {
                string a,b,c,d,e,f,g,h;
                int amount,coin,value,kind;
                bool poke;
                YuyuShopPlugin.RollBlindBox((i + .5) / 1000.0, price, out amount, out a, out poke, out b);
                box += amount;
                YuyuShopPlugin.RollGachaTier(i, price, out kind,out a,out b,out c,out d,out coin,out value,out e,out f,out g,out h);
                Must(coin >= 0 && coin <= value && (c != "coins" || coin == value), "budget overrun");
                ++tiers[kind]; gross += value; fresh += coin;
            }
            Must(box == 900L * price && gross == 950L * price, "integer rounding drift at " + price);
            Must(tiers.SequenceEqual(new[] { 250,200,200,150,120,60,20 }), "tier probabilities changed");
            if (price == 20) Must(fresh == 8786 && gross == 19000, "cash confused with goods");
        }
        Console.WriteLine("[PASS] Blind box 90%; gacha 95% incl. goods, not cash; fresh cash 8.786/20. All 1000 slots x 42 prices.");
    }

    public static void Run()
    {
        Distribution();
        string dir = Path.Combine(Path.GetTempPath(), "yuyu-returns-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, "ledger.json");
        var shop = new YuyuShopPlugin();
        try
        {
            File.WriteAllText(file, "{\"UpdateGiftPaid\":true,\"Users\":["
                + "{\"Id\":\"70101\",\"Coins\":500},"
                + "{\"Id\":\"70102\",\"Coins\":500,\"GachaCards\":[0,1,2,3,4,5,6,7,8,9,10,11],\"GachaMilestoneMask\":3,"
                + "\"StockO2\":3,\"StockStarSand\":3,\"StockRiceBall\":3,\"StockLuckyCharm\":3},"
                + "{\"Id\":\"70103\",\"Coins\":500,\"GachaCards\":[0,1,2,3,4]},"
                + "{\"Id\":\"70104\",\"Coins\":500,\"GachaCards\":[0,1,2,3,4,5,6,7,8,9,10],\"GachaMilestoneMask\":1},"
                + "{\"Id\":\"70105\",\"Coins\":0}]}");
            ShopHostProxy fake;
            var host = ShopHostProxy.Create(dir, out fake);
            fake.Config["enableCardImages"] = "false";
            var dice = new Dice();
            var random = typeof(YuyuShopPlugin).GetField("rng", BindingFlags.Instance | BindingFlags.NonPublic);
            shop.Init(host); random.SetValue(shop, dice);
            Func<int,string,long,int,string> send = (id,text,msg,slot) => {
                dice.Slot = slot;
                var ev = new IncomingMessageEvent { UserId = id, GroupId = 300, MessageId = msg, Text = text, SenderName = "tester" };
                shop.OnIncomingMessage(ev);
                Must(ev.Handled, text + " was not handled");
                return ev.ReplyText ?? "";
            };
            string pool = send(70101, "/抽奖 奖池", 100, 0);
            Must(pool.Contains("95%") && pool.Contains("另补 8 币") && pool.Contains("另补 16 币")
                && pool.Contains("另补 52 币") && !pool.Contains("100%"), "pool not in sync");
            send(70101, "/盲盒 规则", 101, 0); send(70101, "/盲盒 下注40", 102, 0);
            send(70101, "/抽奖 不认识", 103, 0);
            send(70105, "/盲盒", 104, 990); send(70105, "/抽奖", 105, 990);
            var start = Wallet(file, 70101); var poor = Wallet(file, 70105);
            Must(start.Coins == 500 && start.DailyBoxCount + start.DailyGachaCount == 0 &&
                poor.Coins == 0 && poor.DailyBoxCount + poor.DailyGachaCount == 0, "query/typo/insufficient charged");
            send(70101, "/盲盒", 106, 220); send(70101, "/盲盒", 106, 990);
            send(70101, "/抽奖", -107, 500); send(70101, "/抽奖", -107, 990);
            shop.Shutdown(); shop = new YuyuShopPlugin(); shop.Init(host); random.SetValue(shop, dice);
            send(70101, "/抽奖", -107, 990); send(70101, "/盲盒", 106, 990);
            var replay = Wallet(file, 70101);
            Must(replay.Coins == 475 && replay.DailyBoxCount == 1 && replay.DailyGachaCount == 1, "replay or restart");
            send(70101, "/盲盒", 108, 220); send(70101, "/盲盒", 109, 220); send(70101, "/盲盒", 110, 990);
            Must(Wallet(file, 70101).Coins == 455 && Wallet(file, 70101).DailyBoxCount == 3, "box daily limit");
            send(70101, "/抽奖", 111, 500); send(70101, "/抽奖", 112, 820);
            Must(Wallet(file, 70101).Coins == 437, "R duplicate +13 or new SR +9 credited incorrectly");
            send(70103, "/抽奖", 113, 820); send(70103, "/抽奖", 114, 500);
            var half = Wallet(file, 70103);
            Must(half.GachaCards.Length == 6 && half.GachaMilestoneMask == 1 && half.Coins == 502, "half album bonus");
            send(70104, "/抽奖", 115, 920); send(70104, "/抽奖", 116, 920);
            var all = Wallet(file, 70104);
            Must(all.GachaCards.Length == 12 && all.GachaMilestoneMask == 3 && all.Coins == 578, "full album bonus");
            Console.WriteLine("[PASS] Actual draw commands: prices, typos, limits, funds, signed ID replay across restart, 6/12 bonuses only once.");
            fake.Config["gachaDailyLimit"] = "100";
            foreach (int price in new[] { 1, 2, 10, 12, 20, 21 })
            {
                fake.Config["priceGacha"] = price.ToString();
                foreach (int index in new[] { 30,250,251,252,449,450,649,650,800,919,920,980,999 })
                {
                    string a,b,c,d,e,f,g,h;
                    int kind,coins,value;
                    YuyuShopPlugin.RollGachaTier(index, price, out kind,out a,out b,out c,out d,out coins,out value,out e,out f,out g,out h);
                    long before = Wallet(file, 70102).Coins;
                    send(70102, "/抽奖", price * 1000 + index, index);
                    Account after = Wallet(file, 70102);
                    Must(after.Coins == before - price + value && after.StockLuckyCharm == 3, "full inventory conversion price " + price + " slot " + index);
                }
            }
            Must(Wallet(file, 70102).DailyGachaCount == 78, "unexpected free / missing draws");
            fake.Config["priceGacha"] = "1";
            send(70105, "/抽奖 奖池", 998, 0);
            string cheapPool = send(70101, "/抽奖 奖池", 999, 0);
            Must(cheapPool.Contains("重复另补 3 币") && cheapPool.Contains("集满 6 张奖 1 币") &&
                cheapPool.Contains("12 张再奖 2 币") && !cheapPool.Contains("52 币"), "low price pool mismatch");
            Console.WriteLine("[PASS] Duplicate cards, full inventory and custom price fallbacks settle to exact budget (78 paid commands).");
        }
        finally
        {
            shop.Shutdown();
            if (File.Exists(file)) File.Delete(file);
            Directory.Delete(dir);
        }
    }
}
