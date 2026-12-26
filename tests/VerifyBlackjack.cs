using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using DSDream;
using DSPlugin;

internal static class VerifyBlackjack
{
    // 栈顶顺序：玩家、鱼鱼、玩家、暗牌、后续补牌。脚本用尽或抽到同一张牌立即失败。
    sealed class Deck : Random
    {
        readonly Queue<int> draws;
        readonly List<int> remaining = Enumerable.Range(0, 52).ToList();
        internal Deck(int[] cards) { draws = new Queue<int>(cards); }
        public override int Next(int count)
        {
            if (remaining.Count != count) throw new Exception("Wrong deck size");
            int index = remaining.IndexOf(draws.Dequeue());
            if (index < 0) throw new Exception("Duplicate card");
            remaining.RemoveAt(index);
            return index;
        }
    }

    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    static void Deal(YuyuShopPlugin shop, params int[] cards)
    {
        typeof(YuyuShopPlugin).GetField("blackjackRandom", Private).SetValue(shop, new Deck(cards));
    }

    static void Check(bool passed, string message)
    {
        if (!passed) throw new Exception("Blackjack: " + message);
        Console.WriteLine("[PASS] Blackjack: " + message);
    }

    static IncomingMessageEvent Send(YuyuShopPlugin shop, string text, long id,
        long group = 55, long user = 10101, bool blocked = false, bool owner = false)
    {
        var ev = new IncomingMessageEvent {
            GroupId = group, UserId = user, SenderName = "同名玩家", IsOwner = owner,
            Text = text, MessageId = id, Directed = group == 0, QuotaBlocked = blocked
        };
        shop.OnIncomingMessage(ev);
        return ev;
    }

    internal static void Run()
    {
        string dir = Path.Combine(Path.GetTempPath(), "yuyu-21-test-" + Guid.NewGuid().ToString("N"));
        string ledger = Path.Combine(dir, "ledger.json");
        Directory.CreateDirectory(dir);
        ShopHostProxy proxy;
        var host = ShopHostProxy.Create(dir, out proxy);
        proxy.Config["enableCardImages"] = "false";
        proxy.Config["adventureModel"] = "";
        var shop = new YuyuShopPlugin();
        try
        {
            shop.Init(host);
            string before = File.ReadAllText(ledger);
            Check(!Send(shop, "要牌", 1).Handled && !Send(shop, "//二十一点", 2).Handled
                && !Send(shop, "/二十一点半", 3).Handled && !Send(shop, "//要牌", 3).Handled
                && !Send(shop, "停牌", 3).Handled && !Send(shop, "/要牌吧", 3).Handled
                && !Send(shop, "/要牌", 3).Handled && !Send(shop, "/停牌 其它", 3).Handled,
                "does not hijack chat, double slash or near matches");
            proxy.Config["disabledGroups"] = "55";
            Check(!Send(shop, "/二十一点", 4).Handled, "respects disabled groups");
            proxy.Config["disabledGroups"] = "";
            proxy.Config["prefix"] = "!";
            var rules = Send(shop, "@鱼鱼 !二十一点　规则", 5).ReplyText;
            Check(rules.Contains("!二十一点") && rules.Contains("!要牌") && rules.Contains("!停牌")
                && !Send(shop, "!要牌", 6).Handled && !Send(shop, "/要牌", 6).Handled,
                "mention, configured prefix, shortcuts and full-width space");
            Deal(shop, 9, 10, 8, 7);
            Send(shop, "@鱼鱼 !二十一点", 57);
            Check(Send(shop, "@鱼鱼 !停牌", 58).ReplyText.Contains("你赢")
                && !Send(shop, "!停牌", 59).Handled, "configured shortcut only claims an active table");
            proxy.Config["prefix"] = "/";
            Func<long, long, string> context = (group, user) => {
                var ev = new PromptBuildEvent { GroupId = group, UserId = user };
                shop.OnBeforePromptBuild(ev);
                return ev.SystemPrompt;
            };
            Send(shop, "/二十一点", 7, blocked:true);
            Check(Send(shop, "/二十一点 牌面", 8).ReplyText.Contains("没有牌局")
                && !Send(shop, "/停牌", 9).Handled, "blocked play creates no round");

            Deal(shop, 0, 8, 13, 3, 7, 5, 2, 9);
            var opening = Send(shop, "@鱼鱼/二十一点", 10);
            Check(opening.Handled && opening.MentionSender && opening.ReplyText.Contains("A♠ A♥（12 点）")
                && opening.ReplyText.Contains("9♠ ?") && !opening.ReplyText.Contains("4♠")
                && opening.ReplyText.Contains("/要牌") && opening.ReplyText.Contains("/停牌")
                && !opening.HistoryNote.Contains("4♠"), "two aces; no hole card in fallback or history");
            Check(!Send(shop, "/要牌", 51, user:20202).Handled && !Send(shop, "/停牌", 52, group:56).Handled
                && !Send(shop, "/要牌 10", 53, user:20202).Handled && !Send(shop, "/停牌", 54, user:0).Handled
                && !Send(shop, "/要牌", 55, user:20202, blocked:true).Handled,
                "same nickname spectator, wrong group, anonymous and unscoped arguments never claim shortcuts");
            Check(Send(shop, "/二十一点", 11).ReplyText.Contains("12 点")
                && Send(shop, "/二十一点 50", 12).ReplyText.Contains("规则")
                && Send(shop, "/要牌 50", 12).ReplyText.Contains("不用加参数"), "no redeal and no wager");
            var race = new IncomingMessageEvent[8];
            Parallel.For(0, race.Length, i => race[i] = Send(shop, i % 2 == 0 ? "/要牌" : "/二十一点 要牌", -13));
            Check(race.All(ev => ev.Handled) && race.Count(ev => !string.IsNullOrEmpty(ev.ReplyText)) == 1
                && Send(shop, "/二十一点 牌面", 14).ReplyText.Contains("20 点"), "concurrent redelivery across spellings hits once");
            var hit = race.Single(ev => !string.IsNullOrEmpty(ev.ReplyText));
            var active = context(55, 10101);
            Check(opening.HistoryNote == "" && hit.HistoryNote == "" && Send(shop, "/二十一点 牌面", 514).HistoryNote == ""
                && active.Contains("[二十一点] 同名玩家 目前 20 点") && active.Contains("明牌 9♠")
                && !active.Contains("4♠") && !active.Contains("6♠") && !active.Contains("10101")
                && context(55, 20202) == active && context(56, 10101) == "" && context(0, 10101) == "",
                "only one live public state for hits and views, no hole cards or other sessions");
            Check(hit.ReplyText.Contains("9♠ ?（暗牌未公开）") && !hit.ReplyText.Contains("6♠"),
                "mid-round dealer draw stays hidden in the public text");
            Check(Send(shop, "/二十一点 要牌", 15).ReplyText.Contains("13 点"), "soft total demotes an ace");
            var bust = Send(shop, "/二十一点 要牌", 16);
            Check(bust.HistoryNote.Contains("玩家爆牌") && bust.HistoryNote.Contains("bot点评") && context(55, 10101) == "",
                "settled table keeps the outcome and removes live state");
            Check(bust.ReplyText.Contains("你爆牌") && bust.ReplyText.Contains("23 点")
                && bust.ReplyText.Contains("9♠ 4♠ 6♠（19 点）") && !bust.ReplyText.Contains("?")
                && Send(shop, "/二十一点 停牌", 17).ReplyText.Contains("没有牌局"), "player bust, dealer stands down and round closes");

            Deal(shop, 5, 8, 6, 18, 1, 9, 2);
            Send(shop, "/二十一点", 18);
            var dealerBustedEarly = Send(shop, "@鱼鱼 /要牌", 19);
            Check(dealerBustedEarly.ReplyText.Contains("9♠ ?（暗牌未公开）")
                && !dealerBustedEarly.ReplyText.Contains("bot爆牌") && !dealerBustedEarly.ReplyText.Contains("10♠"),
                "dealer can bust on a regular player hit but does not end or expose the round");
            Check(Send(shop, "/要牌", 60).ReplyText.Contains("18 点"),
                "player may keep drawing after a hidden dealer bust");
            var revealed = Send(shop, "/停牌", 61);
            Check(revealed.ReplyText.Contains("9♠ 6♥ 10♠（25 点）")
                && revealed.ReplyText.Contains("bot爆牌 · 你赢"), "stand reveals the already busted dealer");
            var replay = Send(shop, "/停牌", 61);
            Check(replay.Handled && replay.ReplyText == null && !replay.MentionSender
                && !Send(shop, "/停牌", 69).Handled, "terminating shortcut replay stays silent; new unscoped command passes through");
            Deal(shop, 8, 10, 3, 5, 4, 9, 12);
            Send(shop, "/二十一点", 62);
            Send(shop, "/要牌", 63);
            Check(Send(shop, "/二十一点 要牌", 64).ReplyText.Contains("双方爆牌")
                && !Send(shop, "/停牌", 65).Handled, "player bust still loses after dealer's hidden bust");

            Deal(shop, 9, 10, 8, 5, 0);
            Send(shop, "/二十一点", 20);
            var win = Send(shop, "/二十一点 停牌", 21);
            Check(win.ReplyText.Contains("J♠ 6♠ A♠（17 点）") && win.ReplyText.Contains("你赢"), "dealer draws to 17");
            Deal(shop, 12, 0, 6, 5);
            Send(shop, "/二十一点", 22);
            Check(Send(shop, "/停牌", 23).ReplyText.Contains("平局"), "dealer stands on soft 17; push");
            Deal(shop, 8, 9, 4, 5, 10);
            Send(shop, "/二十一点", 24);
            Check(Send(shop, "/二十一点 停牌", 25).ReplyText.Contains("bot爆牌"), "dealer bust");
            Deal(shop, 9, 10, 7, 11);
            Send(shop, "/二十一点", 26);
            Check(Send(shop, "/二十一点 停牌", 27).ReplyText.Contains("bot赢了"), "dealer wins on points");
            Deal(shop, 0, 13, 12, 11);
            Check(Send(shop, "/二十一点", 30).ReplyText.Contains("双方天然 21 点")
                && string.IsNullOrEmpty(Send(shop, "/二十一点", 30).ReplyText), "simultaneous naturals; duplicate cannot restart");
            Deal(shop, 8, 13, 12, 11);
            Check(Send(shop, "/二十一点", 31).ReplyText.Contains("bot天然"), "dealer natural");
            Deal(shop, 0, 9, 12, 8);
            Check(Send(shop, "/二十一点", 32).ReplyText.Contains("天然 21 点 · 你赢"), "player natural");
            Deal(shop, 9, 10, 4, 7, 5);
            Send(shop, "/二十一点", 33);
            var auto = Send(shop, "/二十一点 要牌", 34);
            Check(auto.ReplyText.Contains("21 点") && auto.ReplyText.Contains("你赢")
                && !auto.ReplyText.Contains("天然"), "three-card 21 auto-stands but is not natural");

            Deal(shop, 4, 9, 5, 7);
            Send(shop, "/二十一点", 40);
            var occupied = Send(shop, "/二十一点", 40, user:20202);
            Check(occupied.ReplyText.Contains("本群已有一局") && occupied.HistoryNote == "",
                "a second player with the same nickname cannot open a second table");
            foreach (string action in new[] { "牌面", "要牌", "停牌", "退出" })
            {
                var spectator = Send(shop, "/二十一点 " + action, 50 + action[0], user:20202);
                Check(spectator.Handled && spectator.ReplyText.Contains("本群已有一局") &&
                    !spectator.ReplyText.Contains("5♠") && !spectator.ReplyText.Contains("11 点") &&
                    spectator.HistoryNote == "", "spectator cannot get or act on someone else's hand: " + action);
            }
            Check(Send(shop, "/二十一点", 41).ReplyText.Contains("11 点"),
                "owner's repeated free command views the hand instead of replacing it");

            Send(shop, "/骗子酒馆 开桌", 141);
            Send(shop, "/加入", 142, user:20202);
            Check(Send(shop, "/骗子酒馆 开始", 143).ReplyText.Contains("第 1 轮")
                && Send(shop, "/二十一点 牌面", 144).ReplyText.Contains("11 点"),
                "the same group can play Liars and Blackjack at the same time");

            Deal(shop, 7, 2, 8, 3);
            Send(shop, "/二十一点", 40, group:56);
            Deal(shop, 5, 9, 7, 6);
            Send(shop, "/二十一点", 40, group:0);
            Deal(shop, 6, 2, 7, 4);
            Send(shop, "/二十一点", 40, group:0, user:20202);
            Check(context(55, 10101).Contains("[酒馆状态]") && context(55, 10101).Contains("[二十一点]")
                && context(0, 10101).Contains("14 点") && context(0, 20202).Contains("15 点")
                && !context(0, 10101).Contains("[酒馆状态]") && context(0, 30303) == "",
                "tavern and blackjack coexist, private states do not cross");
            Check(Send(shop, "/二十一点 牌面", 41, group:56).ReplyText.Contains("17 点")
                && Send(shop, "/二十一点 牌面", 41, group:0).ReplyText.Contains("14 点")
                && Send(shop, "/二十一点 牌面", 41, group:0, user:20202).ReplyText.Contains("15 点"),
                "other groups and each user's private chats keep independent tables");

            Send(shop, "/二十一点 退出", 42);
            Check(Send(shop, "/二十一点 牌面", 43).ReplyText.Contains("没有牌局")
                && Send(shop, "/二十一点 牌面", 43, group:56).ReplyText.Contains("17 点"),
                "owner exit releases only the current group table");
            Deal(shop, 6, 2, 7, 4);
            Check(Send(shop, "/二十一点", 146, user:20202).ReplyText.Contains("15 点")
                && Send(shop, "/二十一点 牌面", 147).ReplyText.Contains("本群已有一局"),
                "a different player can open the group table after the owner exits");

            var rounds = (IDictionary)typeof(YuyuShopPlugin).GetField("blackjackRounds", Private).GetValue(shop);
            foreach (var round in rounds.Values)
                round.GetType().GetField("LastActionUtc").SetValue(round, DateTime.UtcNow.AddMinutes(-16));
            Check(context(56, 10101) == "" && rounds.Count > 0, "expired blackjack prompt is empty without settling");
            Check(!Send(shop, "/要牌", 44, group:56).Handled && rounds.Count == 0
                && Send(shop, "/二十一点 要牌", 45, group:56).ReplyText.Contains("没有牌局"),
                "expired rounds are pruned and only a full command gives the no-game hint");
            Deal(shop, 4, 9, 5, 7);
            Check(Send(shop, "/二十一点", 148).ReplyText.Contains("11 点"),
                "an expired table does not keep the group reserved");
            Deal(shop, 4, 9, 5, 7);
            Send(shop, "/二十一点", 0, 0, 0, owner:true);
            Check(Send(shop, "/二十一点 牌面", 0, 0, 0, owner:true).ReplyText.Contains("11 点")
                && !Send(shop, "/二十一点 牌面", 0, 0, 0).ReplyText.Contains("11 点"),
                "desktop owner can play without message IDs, anonymous cannot share the table");
            Check(before == File.ReadAllText(ledger) && proxy.Narrations == 0 && proxy.Deliveries.Count == 0,
                "play has no wallet, model or transport side effects in text mode");
        }
        finally
        {
            shop.Shutdown();
            File.Delete(ledger);
            Directory.Delete(dir);
        }
        RunPaid();
        RunVariableStakes();
        RunGroupReservations();
    }

    static long Coins(string ledger, string user = "91919")
    {
        var data = new CompatJsonSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(ledger));
        return Convert.ToInt64(((IEnumerable)data["Users"]).Cast<Dictionary<string, object>>()
            .Single(u => (string)u["Id"] == user)["Coins"]);
    }

    static void RunGroupReservations()
    {
        string dir = Path.Combine(Path.GetTempPath(), "yuyu-21-group-test-" + Guid.NewGuid().ToString("N"));
        string ledger = Path.Combine(dir, "ledger.json");
        Directory.CreateDirectory(dir);
        File.WriteAllText(ledger, "{\"Version\":1,\"UpdateGiftPaid\":true,\"Users\":[{\"Id\":\"91919\",\"Coins\":100},{\"Id\":\"83838\",\"Coins\":100}]}");
        ShopHostProxy proxy;
        var host = ShopHostProxy.Create(dir, out proxy);
        proxy.Config["enableCardImages"] = "false";
        proxy.Config["adventureModel"] = "";
        var shop = new YuyuShopPlugin();
        try
        {
            shop.Init(host);
            Deal(shop, 9, 10, 8, 7); // 19 against 18; only one caller may consume this deal.
            var r = new IncomingMessageEvent[8];
            Parallel.For(0, r.Length, i => r[i] = Send(shop, "/二十一点 下注40", 301 + i, group:71,
                user:i % 2 == 0 ? 91919L : 83838L));
            var accepted = r.Where(ev => ev.Handled && (ev.ReplyText ?? "").Contains("每人40鱼鱼币")).ToArray();
            var rounds = (IDictionary)typeof(YuyuShopPlugin).GetField("blackjackRounds", Private).GetValue(shop);
            Check(accepted.Length == 1 && rounds.Count == 1 && Coins(ledger) + Coins(ledger, "83838") == 160,
                "concurrent opening by two funded group members creates one table and debits only one stake");
            long winner = accepted[0].UserId;
            long waiting = winner == 91919L ? 83838L : 91919L;

            // A different group is independent even while the first wager is ongoing.
            Deal(shop, 4, 9, 5, 7);
            Check(Send(shop, "/二十一点 下注17", 312, group:72, user:waiting).ReplyText.Contains("每人17鱼鱼币")
                && rounds.Count == 2 && Coins(ledger, waiting.ToString()) == 83,
                "a separate group can open its own paid game concurrently");
            Check(Send(shop, "/停牌", 313, group:71, user:winner).ReplyText.Contains("净+40")
                && Coins(ledger, winner.ToString()) == 140, "only the original player can settle and receive their own payout");
            Deal(shop, 4, 9, 5, 7);
            Check(Send(shop, "/二十一点 下注4", 314, group:71, user:waiting).ReplyText.Contains("每人4鱼鱼币")
                && rounds.Count == 2 && Coins(ledger, waiting.ToString()) == 79,
                "normal settlement reopens the group to another player");

            shop.OnTick(DateTime.UtcNow.AddMinutes(16));
            shop.OnTick(DateTime.UtcNow.AddMinutes(16));
            Check(rounds.Count == 0 && Coins(ledger, waiting.ToString()) == 100 &&
                Coins(ledger, winner.ToString()) == 140,
                "expiry releases tables, refunds their original stakes, and keeps completed payouts unchanged");
            Deal(shop, 4, 9, 5, 7);
            Check(Send(shop, "/二十一点 下注17", 315, group:71, user:winner).ReplyText.Contains("每人17鱼鱼币")
                && rounds.Count == 1 && Coins(ledger, winner.ToString()) == 123,
                "an expiry refund does not prevent a valid new stake in the same group");
            Send(shop, "/二十一点 退出", 316, group:71, user:winner);
            Check(rounds.Count == 0 && Coins(ledger, winner.ToString()) == 123 && proxy.Narrations == 0
                && proxy.Deliveries.Count == 0, "paid exit frees the table with no repeat debit or real outbound calls");
        }
        finally
        {
            shop.Shutdown();
            File.Delete(ledger);
            Directory.Delete(dir);
        }
    }

    static void RunVariableStakes()
    {
        string dir = Path.Combine(Path.GetTempPath(), "yuyu-21-amount-test-" + Guid.NewGuid().ToString("N"));
        string ledger = Path.Combine(dir, "ledger.json");
        Directory.CreateDirectory(dir);
        const string initial = "{\"Version\":1,\"UpdateGiftPaid\":true,\"Users\":[{\"Id\":\"91919\",\"Coins\":100},{\"Id\":\"82828\",\"Coins\":39}]}";
        File.WriteAllText(ledger, initial);
        ShopHostProxy proxy;
        var host = ShopHostProxy.Create(dir, out proxy);
        proxy.Config["enableCardImages"] = "false";
        proxy.Config["adventureModel"] = "";
        var shop = new YuyuShopPlugin();
        try
        {
            shop.Init(host);
            long id = 1000;
            foreach (string bad in new[] { "下注０", "下注3", "下注４１", "下注-4", "下注4.5", "下注4 0", "下注4e1",
                "下注99999999999999999", "下注40币" })
                Check(Send(shop, "/二十一点 " + bad, ++id, user:91919).ReplyText.Contains("4～40")
                    && File.ReadAllText(ledger) == initial, "bad amount cannot start: " + bad);
            Deal(shop, 4, 9, 5, 7);
            Check(Send(shop, "/二十一点 下注40", ++id, user:82828).ReplyText.Contains("余额不足") &&
                Coins(ledger, "82828") == 39, "39 cannot fund a 40-coin hand");
            Check(Send(shop, "/二十一点 下注40", ++id, user:91919, blocked:true).ReplyText.Contains("额度") &&
                File.ReadAllText(ledger) == initial, "quota block does not charge a valid stake");

            Deal(shop, 12, 0, 6, 5);
            Check(Send(shop, "/二十一点 下注４０", ++id, user:91919).ReplyText.Contains("每人40鱼鱼币") &&
                Coins(ledger) == 60, "40 full-width digits are actually charged");
            Check(Send(shop, "/二十一点 下注 4", ++id, user:91919).ReplyText.Contains("不能中途") &&
                Coins(ledger) == 60, "an open hand keeps its original stake");
            Check(Send(shop, "/停牌", ++id, user:91919).ReplyText.Contains("退回40鱼鱼币") && Coins(ledger) == 100,
                "push returns the full 40");
            Deal(shop, 0, 9, 12, 8);
            Check(Send(shop, "/二十一点　下注 40", ++id, user:91919).ReplyText.Contains("净+40") && Coins(ledger) == 140,
                "spaced 40, natural pays 1:1");
            Deal(shop, 4, 9, 5, 7);
            Check(Send(shop, "/二十一点 下注17", ++id, user:91919).ReplyText.Contains("每人17鱼鱼币") &&
                Coins(ledger) == 123, "every integer within range works");
            shop.OnTick(DateTime.UtcNow.AddMinutes(16));
            Check(Coins(ledger) == 140 && !Send(shop, "/停牌", ++id, user:91919).Handled, "timeout refunds the original 17");
            Deal(shop, 4, 9, 5, 7);
            Send(shop, "/二十一点 下注4", ++id, user:91919);
            Check(Send(shop, "/二十一点 退出", ++id, user:91919).ReplyText.Contains("你−4鱼鱼币") && Coins(ledger) == 136,
                "minimum explicit 4 works; resigning does not debit the stake twice");
        }
        finally
        {
            shop.Shutdown();
            File.Delete(ledger);
            Directory.Delete(dir);
        }
    }

    static void RunPaid()
    {
        string dir = Path.Combine(Path.GetTempPath(), "yuyu-21-stakes-test-" + Guid.NewGuid().ToString("N"));
        string ledger = Path.Combine(dir, "ledger.json");
        Directory.CreateDirectory(dir);
        File.WriteAllText(ledger, "{\"Version\":1,\"UpdateGiftPaid\":true,\"Users\":[{\"Id\":\"91919\",\"Coins\":20},{\"Id\":\"82828\",\"Coins\":3},{\"Id\":\"83838\",\"Coins\":20}]}");
        ShopHostProxy proxy;
        var host = ShopHostProxy.Create(dir, out proxy);
        proxy.Config["enableCardImages"] = "false";
        proxy.Config["adventureModel"] = "";
        var shop = new YuyuShopPlugin();
        try
        {
            shop.Init(host);
            Deal(shop, 9, 10, 8, 7);
            Send(shop, "/二十一点", 71, user:91919);
            Check(Send(shop, "/二十一点 下注", 72, user:91919).ReplyText.Contains("不能中途")
                && Coins(ledger) == 20, "a free table cannot be converted to a paid table");
            Send(shop, "/二十一点 退出", 73, user:91919);

            Deal(shop, 9, 10, 8, 7);
            var r = new IncomingMessageEvent[8];
            Parallel.For(0, r.Length, i => r[i] = Send(shop, "/二十一点 下注", 74, user:91919));
            Check(r.Count(ev => !string.IsNullOrEmpty(ev.ReplyText)) == 1 && Coins(ledger) == 16,
                "replayed paid deal debits only 4 fish coins");
            Check(Send(shop, "/二十一点 下注", 75, user:91919).ReplyText.Contains("不能中途") && Coins(ledger) == 16,
                "a different message cannot double-charge an open game");
            var win = Send(shop, "/停牌", 76, user:91919);
            Check(win.ReplyText.Contains("你赢") && Coins(ledger) == 24, "paid win returns stake and four profit");
            Send(shop, "/停牌", 76, user:91919);
            Check(Coins(ledger) == 24, "repeat settlement produces no second payout");

            shop.Shutdown();
            shop = new YuyuShopPlugin();
            shop.Init(host);
            Deal(shop, 9, 10, 8, 7);
            Send(shop, "/二十一点 下注", 74, user:91919);
            Check(Coins(ledger) == 24 && Send(shop, "/二十一点 牌面", 77, user:91919).ReplyText.Contains("没有牌局"),
                "paid open message stays idempotent after plugin restart");

            Deal(shop, 0, 9, 12, 8);
            Check(Send(shop, "/二十一点 下注", 78, user:91919).ReplyText.Contains("天然 21 点")
                && Coins(ledger) == 28, "paid natural settles immediately with the same 1:1 payout");

            Deal(shop, 12, 0, 6, 5);
            Send(shop, "/二十一点 下注", 79, user:91919);
            Check(Send(shop, "/停牌", 80, user:91919).ReplyText.Contains("平局")
                && Coins(ledger) == 28, "paid push refunds the stake once");

            Deal(shop, 4, 9, 5, 7);
            Send(shop, "/二十一点 下注", 81, user:91919);
            var rounds = (IDictionary)typeof(YuyuShopPlugin).GetField("blackjackRounds", Private).GetValue(shop);
            foreach (var round in rounds.Values)
                round.GetType().GetField("LastActionUtc").SetValue(round, DateTime.UtcNow.AddMinutes(-16));
            shop.OnTick(DateTime.UtcNow);
            shop.OnTick(DateTime.UtcNow);
            Check(rounds.Count == 0 && Coins(ledger) == 28, "idle paid game refunds even without a new chat message");

            Deal(shop, 4, 9, 5, 7);
            Send(shop, "/二十一点 下注", 82, user:91919);
            Check(Send(shop, "/二十一点 退出", 83, user:91919).ReplyText.Contains("判给bot")
                && Coins(ledger) == 24, "explicit exit forfeits the paid stake");

            Deal(shop, 4, 9, 5, 7);
            Send(shop, "/二十一点 下注", 84, group:56, user:91919);
            Check(Coins(ledger) == 24 && Send(shop, "/二十一点 牌面", 85, group:56, user:91919).ReplyText.Contains("没有牌局"),
                "sixth paid game fails closed even in a different group");

            Deal(shop, 4, 9, 5, 7);
            Send(shop, "/二十一点 下注", 86, user:82828);
            Check(Coins(ledger, "82828") == 3 && Send(shop, "/二十一点 牌面", 87, user:82828).ReplyText.Contains("没有牌局"),
                "insufficient fish coins leave the wallet unchanged and open no paid game");

            Deal(shop, 9, 10, 8, 7);
            Send(shop, "/二十一点 下注", 89, user:83838);
            Check(Coins(ledger, "83838") == 16, "pending test reserves stake before play");
            var ledgerPathField = typeof(YuyuShopPlugin).GetField("ledgerPath", Private);
            try
            {
                ledgerPathField.SetValue(shop, Path.Combine(dir, "temporarily-missing.json"));
                var pending = Send(shop, "/停牌", 90, user:83838);
                Check(pending.ReplyText.Contains("账本忙，待补结")
                    && !pending.ReplyText.Contains("你这手打得漂亮")
                    && !pending.HistoryNote.Contains("点评") && Coins(ledger, "83838") == 16,
                    "when ledger is temporarily unavailable, keep one pending result and suppress commentary");
                Check(!Send(shop, "/停牌", 91, user:83838).Handled
                    && Send(shop, "/二十一点 停牌", 92, user:83838).ReplyText.Contains("没有牌局"),
                    "pending settlement does not allow the player to change the outcome");
            }
            finally { ledgerPathField.SetValue(shop, ledger); }
            shop.OnTick(DateTime.UtcNow);
            shop.OnTick(DateTime.UtcNow);
            Check(Coins(ledger, "83838") == 24, "pending result is retried and paid once");
            Check(proxy.Narrations == 0 && proxy.Deliveries.Count == 0, "stake tests do not use a real model or QQ transport");
        }
        finally
        {
            shop.Shutdown();
            File.Delete(ledger);
            Directory.Delete(dir);
        }
    }
}
