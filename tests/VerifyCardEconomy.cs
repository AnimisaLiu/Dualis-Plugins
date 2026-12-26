using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DSPlugin;

internal static class VerifyCardEconomy
{
    internal static void Run()
    {
        YuyuShopPlugin.VerifyCardEconomyInIsolation();
        YuyuShopPlugin.VerifyVariableCardStakes();
        YuyuShopPlugin.VerifyCardPrizeSplits();
        YuyuShopPlugin.VerifyCardWithdrawals();
    }
}

public partial class YuyuShopPlugin
{
    static IncomingMessageEvent CoinEvent(long id, long group, long message)
    {
        return new IncomingMessageEvent { UserId = id, GroupId = group, MessageId = message, IsOwner = id == 0 };
    }

    static void CardCheck(bool ok, string label)
    {
        if (!ok) throw new Exception("[card ledger] " + label);
    }

    internal static void VerifyCardWithdrawals()
    {
        string dir = Path.Combine(Path.GetTempPath(), "fish-card-withdrawal-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "ledger.json");
        try
        {
            File.WriteAllText(path, "{\"Version\":1,\"UpdateGiftPaid\":true,\"Users\":[" +
                "{\"Id\":\"1\",\"Coins\":200},{\"Id\":\"2\",\"Coins\":200},{\"Id\":\"3\",\"Coins\":200},{\"Id\":\"4\",\"Coins\":200}]}");
            Func<YuyuShopPlugin> boot = () => {
                var instance = new YuyuShopPlugin();
                instance.Init(ShopHostProxy.Create(dir, out _));
                return instance;
            };
            var s = boot();
            CardTicket t;
            string receipt;
            CardCheck(s.BeginCardGame(CoinEvent(1, 6, 51), "blackjack", new long[] {1}, 5, out t), "blackjack control");
            CardCheck(!s.TryWithdrawCardSeat(t, 1, out receipt) && s.byId["1"].Coins == 195, "no half-refund in blackjack");
            s.FinishCardGame(t, null);

            CardCheck(s.BeginCardGame(CoinEvent(1, 6, 52), "liars", new long[] {1,2}, 5, out t), "two-seat half-refund setup");
            CardCheck(!s.TryWithdrawCardSeat(t, 3, out receipt) && s.byId["3"].Coins == 200, "only original seats can withdraw");
            var replayed = new bool[6];
            Parallel.For(0, replayed.Length, i => {
                string note;
                replayed[i] = s.TryWithdrawCardSeat(t, 2, out note) && note.Contains("退回2鱼鱼币");
            });
            CardCheck(replayed.All(x => x) && s.byId["2"].Coins == 197 &&
                s.ledger.CardEscrows[t.Key].Withdrawn.SequenceEqual(new[] {"2"}), "six replays write one half-refund");
            CardCheck(s.FinishCardGame(t, 1).Contains("实收8币") && s.byId["1"].Coins == 203 && s.byId["2"].Coins == 197,
                "two-person genuine pot is five plus the three left behind");

            CardCheck(s.BeginCardGame(CoinEvent(1, 6, 53), "liars", new long[] {1,2,3}, 7, out t) &&
                s.TryWithdrawCardSeat(t, 2, out receipt), "three-seat half-refund setup");
            CardCheck(s.FinishCardGame(t, 2).Contains("未主动离席者各退回7") && s.byId["1"].Coins == 203
                && s.byId["2"].Coins == 193 && s.byId["3"].Coins == 200, "plain cancellation or invalid winner cannot pay a leaver again");

            CardCheck(s.BeginCardGame(CoinEvent(1, 6, 54), "liars", new long[] {1,2,3,4}, 7, out t) &&
                s.TryWithdrawCardSeat(t, 2, out receipt), "four-seat half-refund setup");
            string split = s.FinishCardPrizeSplit(t, new long[] {2,4,3});
            CardCheck(split.Contains("奖池25币") && split.Contains("座次靠前1位") &&
                s.byId["1"].Coins == 196 && s.byId["2"].Coins == 189 && s.byId["3"].Coins == 205 && s.byId["4"].Coins == 206,
                "timeout excludes leaver and preserves their unrefunded stake, including indivisible coin");

            CardCheck(s.BeginCardGame(CoinEvent(1, 6, 55), "liars", new long[] {1,2,3}, 11, out t) &&
                s.TryWithdrawCardSeat(t, 2, out receipt) && receipt.Contains("退回5鱼鱼币"), "reboot recovery setup");
            s.Shutdown();
            s = boot();
            s.Shutdown();
            s = boot();
            CardCheck(s.byId["1"].Coins == 196 && s.byId["2"].Coins == 183 && s.byId["3"].Coins == 205 &&
                s.ledger.CardEscrows.Count == 0 && !s.TryWithdrawCardSeat(t, 2, out receipt),
                "restart refunds only still-funded principal and refuses post-reboot double credit");

            CardCheck(s.BeginCardGame(CoinEvent(3, 7, 56), "liars", new long[] {3,4}, 5, out t) &&
                s.TryWithdrawCardSeat(t, 3, out receipt) && s.TryWithdrawCardSeat(t, 4, out receipt) &&
                s.FinishCardPrizeSplit(t, new long[0]).Contains("没有待退") &&
                s.byId["3"].Coins == 202 && s.byId["4"].Coins == 203,
                "if nobody remains, no new winner or second refund can be manufactured");
            s.Shutdown();
            Console.WriteLine("[PASS] Voluntary card withdrawals: half-floor, replay, residual pool, split and restart");
        }
        finally
        {
            foreach (var file in Directory.GetFiles(dir, "ledger.json*")) File.Delete(file);
            Directory.Delete(dir);
        }
    }

    internal static void VerifyVariableCardStakes()
    {
        string dir = Path.Combine(Path.GetTempPath(), "fish-card-stakes-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "ledger.json");
        try
        {
            string legacy = Guid.NewGuid().ToString("N");
            // 旧版固定 4 币的未决牌桌，沿用同一个 Stake 字段，打开即退。
            const string prefix = "{\"Version\":1,\"UpdateGiftPaid\":true,\"Users\":[";
            string seed = prefix + "{\"Id\":\"1\",\"Coins\":236,\"CardReceipts\":[\"" + legacy + "\"]}," +
                "{\"Id\":\"2\",\"Coins\":240},{\"Id\":\"3\",\"Coins\":39},{\"Id\":\"4\",\"Coins\":240}," +
                "{\"Id\":\"5\",\"Coins\":240},{\"Id\":\"6\",\"Coins\":9223372036854775768}]," +
                "\"CardEscrows\":{\"" + legacy + "\":{\"Players\":[\"1\"],\"Stake\":4}}}";
            File.WriteAllText(path, seed);
            Func<YuyuShopPlugin> boot = () => {
                var instance = new YuyuShopPlugin();
                instance.Init(ShopHostProxy.Create(dir, out _));
                return instance;
            };
            var s = boot();
            CardCheck(s.byId["1"].Coins == 240 && s.ledger.CardEscrows.Count == 0, "legacy escrow refunded");
            var one = new long[] {1};
            var quad = new long[] {1, 2, 4, 5};
            CardTicket first, second, third;
            foreach (int invalid in new[] {-1, 1, 3, 41, int.MaxValue})
                CardCheck(!s.BeginCardGame(CoinEvent(1, 9, 1), "blackjack", one, invalid, out first), "invalid amount refused");
            string before = File.ReadAllText(path);
            CardCheck(!s.BeginCardGame(CoinEvent(1, 9, 2), "liars", one, 40, out first) &&
                File.ReadAllText(path) == before, "paid solo tavern is also blocked at the ledger boundary");
            CardCheck(!s.BeginCardGame(CoinEvent(1, 9, 2), "liars", new long[] {1, 3}, 40, out first)
                && File.ReadAllText(path) == before && s.byId["3"].Coins == 39, "all seats need the exact fee");
            CardCheck(!s.BeginCardGame(CoinEvent(6, 9, 3), "blackjack", new long[] {6}, 40, out first)
                && File.ReadAllText(path) == before, "maximum stake respects the payout overflow reserve");

            CardCheck(s.BeginCardGame(CoinEvent(1, 9, 4), "liars", quad, 40, out first)
                && first.Hint == "每人40鱼鱼币" && quad.All(id => s.byId[id.ToString()].Coins == 200), "40 per seat is reserved");
            CardCheck(s.FinishCardGame(first, 2).Contains("净+120")
                && s.byId["2"].Coins == 360 && quad.Sum(id => s.byId[id.ToString()].Coins) == 960,
                "40-stake, four-seat payout: winner gets 160 total and net 120, no new coins");

            var orphan = CoinEvent(1, 11, 6);
            CardCheck(s.BeginCardGame(CoinEvent(1, 10, 5), "blackjack", one, 4, out first)
                && s.BeginCardGame(orphan, "liars", new long[] {1, 2}, 40, out second)
                && s.BeginCardGame(CoinEvent(1, 12, 7), "blackjack", one, 17, out third), "mixed-stake rooms persist");
            s.Shutdown();
            s = boot();
            CardCheck(s.byId["1"].Coins == 200 && s.byId["2"].Coins == 360 && s.ledger.CardEscrows.Count == 0,
                "restart returns 4 + 40 + 17 separately, not three times the default");
            CardCheck(!s.BeginCardGame(orphan, "liars", new long[] {1, 2}, 17, out first), "changing amount cannot replay a settled opening");

            CardCheck(s.BeginCardGame(CoinEvent(1, 13, 8), "blackjack", one, 40, out first), "fifth paid entry");
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                CardCheck(s.FinishCardGame(first, 1) == CardPending && s.FinishCardGame(first, -1) == CardPending &&
                    s.byId["1"].Coins == 160 && s.ledger.CardEscrows.Single().Value.Stake == 40,
                    "locked settlement persists the agreed amount and cannot advance");
            }
            s.OnTick(DateTime.UtcNow);
            s.OnTick(DateTime.UtcNow);
            CardCheck(s.FinishCardGame(first, 1) == "本局已结算" && s.byId["1"].Coins == 240,
                "40 stake retries and pays +40 net exactly once");
            var capped = CoinEvent(1, 14, 9);
            CardCheck(!s.BeginCardGame(capped, "liars", new long[] {1, 2}, 4, out first) && capped.ReplyText.Contains("上限"),
                "single shared cap across games and stake sizes");
            s.Shutdown();

            string badStake = seed.Replace("\"Stake\":4", "\"Stake\":41");
            File.WriteAllText(path, badStake);
            var reject = new YuyuShopPlugin();
            bool invalidSavedStake = false;
            try { reject.Init(ShopHostProxy.Create(dir, out _)); }
            catch (IOException) { invalidSavedStake = true; }
            reject.Shutdown();
            CardCheck(invalidSavedStake && File.ReadAllText(path) == badStake, "out-of-bounds escrow fails closed");
            Console.WriteLine("[PASS] 4–40 coin stakes: exact four-seat pot, mixed/legacy refunds, caps, rollback and replay");
        }
        finally
        {
            foreach (var file in Directory.GetFiles(dir, "ledger.json*")) File.Delete(file);
            Directory.Delete(dir);
        }
    }

    internal static void VerifyCardPrizeSplits()
    {
        string dir = Path.Combine(Path.GetTempPath(), "fish-card-splits-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "ledger.json");
        try
        {
            string users = string.Join(",", Enumerable.Range(1, 49).Select(i => "{\"Id\":\"" + i + "\",\"Coins\":500}"));
            File.WriteAllText(path, "{\"Version\":1,\"UpdateGiftPaid\":true,\"Users\":[" + users + "]}");
            var s = new YuyuShopPlugin();
            s.Init(ShopHostProxy.Create(dir, out _));
            long message = 1000;
            Func<long[], int, CardTicket> open = (ids, stake) =>
            {
                CardTicket result;
                CardCheck(s.BeginCardGame(CoinEvent(ids[0], 987, ++message),
                    ids.Length == 1 ? "blackjack" : "liars", ids, stake, out result), "split fixture");
                return result;
            };
            Func<int, long> coins = id => s.byId[id.ToString()].Coins;

            var pair = open(new long[] {1, 2}, 7);
            CardCheck(s.FinishCardPrizeSplit(pair, new long[] {1, 2}).Contains("2人均分各7币") &&
                coins(1) == 500 && coins(2) == 500, "two-seat even distribution");

            // QQ numbers are not seat numbers. The caller's earliest eligible seat
            // must receive the odd coin, even if their number is larger.
            var tri = open(new long[] {5, 4, 3}, 5);
            string uneven = s.FinishCardPrizeSplit(tri, new long[] {49, 5, 5, -1, 3, 0, 49, 999});
            CardCheck(uneven.Contains("奖池15币") && uneven.Contains("2人均分各7币") && uneven.Contains("靠前1位各多1币") &&
                coins(5) == 503 && coins(4) == 495 && coins(3) == 502 && coins(49) == 500 && !s.byId.ContainsKey("999"),
                "exclude eliminated/idle/outsiders, dedupe and give the remainder to the first eligible seat");
            CardCheck(s.FinishCardPrizeSplit(tri, new long[] {4}) == "本局已结算" &&
                s.FinishCardGame(tri, null) == "本局已结算" && coins(4) == 495, "no second split or refund");

            var quad = open(new long[] {8, 6, 9, 7}, 7);
            CardCheck(s.FinishCardPrizeSplit(quad, new long[] {8, 6, 9}).Contains("3人均分各9币") &&
                coins(8) == 503 && coins(6) == 502 && coins(9) == 502 && coins(7) == 493 &&
                new[] {8, 6, 9, 7}.Sum(coins) == 2000, "four-seat variable stake conserved exactly");

            var singleEligible = open(new long[] {10, 11}, 11);
            CardCheck(s.FinishCardPrizeSplit(singleEligible, new long[] {11, 49}).Contains("均分各22币") &&
                coins(10) == 489 && coins(11) == 511, "only qualifying seat gets full group pot");
            var nobody = open(new long[] {12, 13}, 6);
            CardCheck(s.FinishCardPrizeSplit(nobody, new long[] {49, 999, 0, -1}) == "每人退回6鱼鱼币" &&
                coins(12) == 500 && coins(13) == 500, "no qualifying participants means refund");
            var solo = open(new long[] {14}, 13);
            CardCheck(s.FinishCardPrizeSplit(solo, new long[] {14, 49}) == "每人退回13鱼鱼币" &&
                coins(14) == 500, "one-seat escrow refunds instead of paying a two-stake win");
            string beforeFree = File.ReadAllText(path);
            var free = open(new long[] {15, 16}, 0);
            CardCheck(s.FinishCardPrizeSplit(free, new long[] {15}) == "免费练习" &&
                coins(15) == 500 && File.ReadAllText(path) == beforeFree, "practice never writes wallet");

            var split = open(new long[] {17, 18, 19}, 5);
            var win = open(new long[] {20, 21}, 8);
            var refund = open(new long[] {22, 23}, 9);
            string beforeLock = File.ReadAllText(path);
            var requested = new long[] {17, 19};
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                CardCheck(s.FinishCardPrizeSplit(split, requested) == CardPending, "failed split write is pending");
                requested[0] = 18;
                CardCheck(s.FinishCardPrizeSplit(split, requested) == CardPending &&
                    s.FinishCardGame(split, 18) == CardPending && s.FinishCardGame(split, null) == CardPending,
                    "first split survives mutation of input, alternate splits, wins and refunds");
                CardCheck(s.FinishCardGame(win, 20) == CardPending &&
                    s.FinishCardPrizeSplit(win, new long[] {21}) == CardPending, "first winner cannot be replaced by split");
                CardCheck(s.FinishCardGame(refund, null) == CardPending &&
                    s.FinishCardPrizeSplit(refund, new long[] {22}) == CardPending, "first refund cannot be replaced by split");
                CardCheck(coins(17) == 495 && coins(19) == 495 && coins(20) == 492 && coins(22) == 491 &&
                    File.ReadAllText(path) == beforeLock, "failed writes advance no balance");
            }
            s.OnTick(DateTime.UtcNow);
            s.OnTick(DateTime.UtcNow);
            s.LoadLedger();
            CardCheck(coins(17) == 503 && coins(18) == 495 && coins(19) == 502 && coins(20) == 508 && coins(21) == 492 &&
                coins(22) == 500 && coins(23) == 500 && s.ledger.CardEscrows.Count == 0, "replay all first plans once and persist");

            var overflow = open(new long[] {30, 31, 32}, 9);
            string beforeOverflow = File.ReadAllText(path);
            s.byId["31"].Coins = long.MaxValue - 12;
            CardCheck(s.FinishCardPrizeSplit(overflow, new long[] {30, 31}) == CardPending &&
                coins(30) == 491 && coins(31) == long.MaxValue - 12 && coins(32) == 491 &&
                File.ReadAllText(path) == beforeOverflow, "later recipient overflow prevents any write");
            s.byId["31"].Coins = 491;
            s.OnTick(DateTime.UtcNow);
            CardCheck(coins(30) == 505 && coins(31) == 504 && coins(32) == 491, "overflow recovery honors the same split");
            s.Shutdown();
            Console.WriteLine("[PASS] Card prize split: 2–4 seats, odd coins, eligible only, no minting, atomic retry and legacy behavior");
        }
        finally
        {
            foreach (var file in Directory.GetFiles(dir, "ledger.json*")) File.Delete(file);
            Directory.Delete(dir);
        }
    }


    internal static void VerifyCardEconomyInIsolation()
    {
        string dir = Path.Combine(Path.GetTempPath(), "fish-card-ledger-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "ledger.json");
        try
        {
            // 旧版小卖部账本；并非用户的真实配置、数据或消息。
            const string seed = "{\"Version\":1,\"UpdateGiftPaid\":true,\"Users\":[" +
                "{\"Id\":\"1\",\"Coins\":40},{\"Id\":\"2\",\"Coins\":20},{\"Id\":\"3\",\"Coins\":20}," +
                "{\"Id\":\"4\",\"Coins\":3},{\"Id\":\"5\",\"Coins\":4},{\"Id\":\"owner_desktop\",\"Coins\":4}," +
                "{\"Id\":\"6\",\"Coins\":9223372036854775807}]}";
            File.WriteAllText(path, seed);
            Func<YuyuShopPlugin> boot = () => {
                var instance = new YuyuShopPlugin();
                instance.Init(ShopHostProxy.Create(dir, out _));
                return instance;
            };
            var s = boot();
            var one = new long[] { 1 };
            var players = new long[] { 1, 2, 3 };
            CardTicket t, other;
            CardCheck(s.BeginCardGame(CoinEvent(1, 9, 1), "blackjack", one, 0, out t), "practice starts");
            s.FinishCardGame(t, 1);
            CardCheck(!s.BeginCardGame(CoinEvent(1, 9, 2), "liars", new long[] {1, 4}, 4, out t), "insufficient seat");
            CardCheck(!s.BeginCardGame(CoinEvent(1, 9, 3), "liars", new long[] {1, 1}, 4, out t), "duplicate seat");
            CardCheck(!s.BeginCardGame(CoinEvent(6, 9, 4), "blackjack", new long[] {6}, 4, out t), "overflow guard");
            CardCheck(!s.BeginCardGame(CoinEvent(1, 9, 0), "blackjack", one, 4, out t), "QQ needs a receipt");
            CardCheck(!s.BeginCardGame(CoinEvent(0, 9, 5), "blackjack", new long[] {0}, 4, out t), "no group owner fallback");
            CardCheck(File.ReadAllText(path) == seed && s.byId["1"].Coins == 40 && s.byId["1"].DailyCardCount == 0,
                "practice/no opt-in/no funds/invalid orders cannot debit or consume an entry");

            var first = CoinEvent(1, 9, 6);
            CardCheck(s.BeginCardGame(first, "blackjack", one, 4, out t) && s.byId["1"].Coins == 36, "escrow");
            s.FinishCardGame(t, 1);
            s.FinishCardGame(t, -1);
            CardCheck(s.byId["1"].Coins == 44 && !s.BeginCardGame(first, "blackjack", one, 4, out other),
                "winner receives principal plus four, old result and opening cannot replay");
            CardCheck(s.BeginCardGame(CoinEvent(1, 10, 7), "liars", players, 4, out t), "three seats");
            s.FinishCardGame(t, 2);
            CardCheck(s.byId["1"].Coins == 40 && s.byId["2"].Coins == 28 && s.byId["3"].Coins == 16,
                "winner takes full pot and leavers lose stake, no net minting");
            CardCheck(s.BeginCardGame(CoinEvent(1, 0, 8), "blackjack", one, 4, out t), "single-player");
            s.FinishCardGame(t, -1);
            CardCheck(s.byId["1"].Coins == 36, "house win or surrender costs one stake");
            CardCheck(s.BeginCardGame(CoinEvent(1, 9, 9), "blackjack", one, 4, out t), "draw");
            s.FinishCardGame(t, null);
            var orphan = CoinEvent(1, 11, 10);
            CardCheck(s.BeginCardGame(orphan, "liars", players, 4, out t), "fifth paid entry");
            s.LoadLedger();
            CardCheck(s.byId["1"].Coins == 32 && s.ledger.CardEscrows.Count == 1, "ordinary reload cannot refund a live desk");
            s = boot();
            s = boot();
            s.FinishCardGame(t, 2);
            CardCheck(s.byId["1"].Coins == 36 && s.byId["2"].Coins == 28 && s.byId["3"].Coins == 16 &&
                s.byId["1"].DailyCardCount == 5 && s.ledger.CardEscrows.Count == 0, "reboot refunds everyone exactly once");
            CardCheck(!s.BeginCardGame(CoinEvent(1, 42, 11), "blackjack", one, 4, out t), "shared daily cap includes refunds");
            s.byId["1"].CardDay = "2000-01-01";
            CardCheck(!s.BeginCardGame(orphan, "liars", players, 4, out t), "rebooted opening cannot replay");
            CardCheck(s.BeginCardGame(CoinEvent(1, 42, 12), "blackjack", one, 4, out t) &&
                s.byId["1"].DailyCardCount == 1, "new local day resets limit");
            string held = File.ReadAllText(path);
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                CardCheck(!s.BeginCardGame(CoinEvent(1, 10, 13), "liars", players, 4, out other), "locked opening fails");
                CardCheck(s.byId["1"].Coins == 32 && s.byId["1"].DailyCardCount == 1 && s.ledger.CardEscrows.Count == 1,
                    "failed opening rolls back all seats without refunding other rooms");
                CardCheck(s.FinishCardGame(t, 1) == CardPending && s.FinishCardGame(t, -1) == CardPending,
                    "failed terminal write does not assert a payment or reroll a result");
                var pending = CoinEvent(1, 10, 14);
                CardCheck(!s.BeginCardGame(pending, "blackjack", one, 4, out other) && pending.ReplyText.Contains("补结"),
                    "pending blocks new debit before checking funds");
                CardCheck(s.BeginCardGame(pending, "blackjack", one, 0, out other), "pending allows practice");
            }
            CardCheck(File.ReadAllText(path) == held, "failed write preserves durable balances");
            s.OnTick(DateTime.UtcNow);
            s.OnTick(DateTime.UtcNow);
            s = boot();
            CardCheck(s.byId["1"].Coins == 40 && s.ledger.CardEscrows.Count == 0, "retry applies first requested outcome once");

            CardCheck(s.BeginCardGame(CoinEvent(0, 0, 0), "blackjack", new long[] {0}, 4, out t), "owner desktop only");
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
                CardCheck(s.FinishCardGame(t, null) == CardPending, "exclusive lock cannot replace the ledger");
            s.OnTick(DateTime.UtcNow);
            CardCheck(s.byId["owner_desktop"].Coins == 4 && s.ledger.CardEscrows.Count == 0, "exclusive lock recovery");

            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
                CardCheck(!s.BeginCardGame(CoinEvent(1, 11, 15), "blackjack", one, 4, out t), "failed opening cannot commit");
            s.OnTick(DateTime.UtcNow);
            CardCheck(s.byId["1"].Coins == 40 && s.byId["1"].DailyCardCount == 1, "wallet recovers with no pending result");
            CardCheck(s.BeginCardGame(CoinEvent(1, 11, 16), "liars", players, 4, out t), "winner validation setup");
            s.FinishCardGame(t, 5);
            CardCheck(s.byId["1"].Coins == 40 && s.byId["2"].Coins == 28 && s.byId["5"].Coins == 4,
                "no payout to a nonparticipant");
            var races = new CardTicket[2];
            Parallel.For(0, 2, i => {
                s.BeginCardGame(CoinEvent(5, 100+i, 20+i), i == 0 ? "liars" : "blackjack",
                    i == 0 ? new long[] {5, 2} : new long[] {5}, 4, out races[i]);
            });
            CardCheck(races.Count(x => x != null) == 1 && s.byId["5"].Coins == 0, "two simultaneous plays cannot overdraw");
            var only = races.First(x => x != null);
            Parallel.For(0, 4, i => s.FinishCardGame(only, 5));
            CardCheck(s.byId["5"].Coins == 8 && s.byId["5"].DailyCardCount == 1, "parallel settlement credited once");
            long beforeReload = 28 - (races[0] != null ? 4 : 0);
            CardCheck(s.byId["2"].Coins == beforeReload &&
                s.BeginCardGame(CoinEvent(2, 12, 30), "blackjack", new long[] {2}, 4, out t), "reload setup");
            var previous = s;
            previous.Shutdown();
            s = boot();
            string afterReload = File.ReadAllText(path);
            previous.FinishCardGame(t, 2);
            previous.OnTick(DateTime.UtcNow);
            previous.Shutdown();
            CardCheck(s.byId["2"].Coins == beforeReload && File.ReadAllText(path) == afterReload,
                "callbacks from an unloaded instance cannot overwrite the new wallet");
            s.Shutdown();

            foreach (string invalid in new[] { "null", "{broken:", "{\"CardEscrows\":{\"fake\":{\"Players\":[\"1\"],\"Stake\":4}}}" })
            {
                File.WriteAllText(path, invalid);
                var fail = new YuyuShopPlugin();
                bool rejected = false;
                try { fail.Init(ShopHostProxy.Create(dir, out _)); }
                catch (IOException) { rejected = true; }
                fail.Shutdown();
                CardCheck(rejected && File.ReadAllText(path) == invalid, "invalid ledger cannot be overwritten on shutdown");
            }
            Console.WriteLine("[PASS] Fish-coin practice, escrow, payout, daily cap, crash recovery, idempotency, locks and races");
        }
        finally
        {
            foreach (var file in Directory.GetFiles(dir, "ledger.json*")) File.Delete(file);
            Directory.Delete(dir);
        }
    }
}
