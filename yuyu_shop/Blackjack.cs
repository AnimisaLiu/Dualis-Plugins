using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DSPlugin;

public partial class YuyuShopPlugin
{
    // 牌堆只存在内存里，仅显式下注时在共享账本暂存本局票据。
    const int BlackjackIdleMinutes = 15;
    const int BlackjackMaxRounds = 512;
    const int BlackjackMaxMessages = 4096;
    static readonly string[] BlackjackRanks = { "A", "2", "3", "4", "5", "6", "7", "8", "9", "10", "J", "Q", "K" };
    readonly Random blackjackRandom = new Random(Guid.NewGuid().GetHashCode() ^ Environment.TickCount);
    readonly object blackjackGate = new object();
    readonly Dictionary<string, BlackjackRound> blackjackRounds = new Dictionary<string, BlackjackRound>();
    readonly HashSet<string> blackjackSending = new HashSet<string>();
    readonly HashSet<string> blackjackMessages = new HashSet<string>();
    readonly Queue<KeyValuePair<string, DateTime>> blackjackReceipts = new Queue<KeyValuePair<string, DateTime>>();

    enum BlackjackOutcome
    {
        InProgress, PlayerNatural, DealerNatural, NaturalPush, PlayerBust,
        BothBust, DealerBust, EqualPoints, PlayerWin, DealerWin
    }

    sealed class BlackjackRound
    {
        public readonly List<int> Player = new List<int>();
        public readonly List<int> Dealer = new List<int>();
        readonly List<int> deck;
        public readonly string Actor;
        public string PlayerName;
        public DateTime LastActionUtc;
        public CardTicket Ticket;

        public BlackjackRound(string actor)
        {
            Actor = actor;
            deck = Enumerable.Range(0, 52).ToList();
        }

        BlackjackRound(BlackjackRound source)
        {
            Actor = source.Actor;
            PlayerName = source.PlayerName;
            Player.AddRange(source.Player);
            Dealer.AddRange(source.Dealer);
            deck = new List<int>(source.deck);
            LastActionUtc = source.LastActionUtc;
            Ticket = source.Ticket;
        }

        public BlackjackRound CopyForMove() { return new BlackjackRound(this); }

        public void Draw(Random random, List<int> hand)
        {
            int i = random.Next(deck.Count);
            hand.Add(deck[i]);
            deck.RemoveAt(i);
        }
    }

    static string BlackjackFace(int card)
    {
        return BlackjackRanks[card % 13] + "♠♥♦♣"[card / 13];
    }

    static int BlackjackPoints(List<int> hand)
    {
        int total = 0;
        bool ace = false;
        foreach (int card in hand)
        {
            int rank = card % 13 + 1;
            total += Math.Min(rank, 10);
            if (rank == 1) ace = true;
        }
        // 先把所有 A 算作 1；至多一张能升为 11。
        return ace && total <= 11 ? total + 10 : total;
    }

    string BlackjackRules(string command, string prefix)
    {
        return "【二十一点】单人对战" + AssistantName + "，默认免费练习，不扣币也不赚币。\n"
            + "一个群同时只开一桌二十一点，只有开局的玩家能操作。\n"
            + "双方各两张，" + AssistantName + "先亮一张。J/Q/K 算 10 点，A 自动算 1 或 11 点，其他牌按点数算。\n"
            + "你要牌后不到 21 点，" + AssistantName + "若低于 17 点，也会摸一张暗牌。她摸了几张、有没有爆牌，都等结局才揭晓。\n"
            + "起手 21 点直接赢，双方都是则平局。你超过 21 点就爆牌判负，正好 21 点自动停牌。\n"
            + "你停牌后" + AssistantName + "翻牌，不满 17 点继续补，软 17 也停。没爆牌的比大小，同点平局。\n"
            + "发「" + command + "」开局或看牌，" + BlackjackIdleMinutes + " 分钟不操作自动收桌。\n"
            + "快捷指令：" + prefix + "要牌 · " + prefix + "停牌\n"
            + command + " 后加 要牌 / 停牌 / 牌面 / 退出 / 规则 也可以。\n"
            + "如「" + command + " 下注40」开 40 币牌局；「" + command + " 下注」默认 4 币。不能给已开局加注。\n"
            + CardCoinRules() + "\n"
            + "二十一点（含天然 21）赢则净赚 1 倍，输或主动退出扣本金；平局、超时退本金。";
    }

    BlackjackOutcome AdvanceBlackjack(BlackjackRound round, bool opening, string action)
    {
        int player = BlackjackPoints(round.Player);
        int dealer = BlackjackPoints(round.Dealer);
        if (opening && (player == 21 || dealer == 21))
            return player == dealer ? BlackjackOutcome.NaturalPush
                : player == 21 ? BlackjackOutcome.PlayerNatural : BlackjackOutcome.DealerNatural;

        // 玩家爆牌立即判负，即使鱼鱼在先前一轮已暗中爆牌。
        if (player > 21) return dealer > 21 ? BlackjackOutcome.BothBust : BlackjackOutcome.PlayerBust;

        if (action == "停牌" || player == 21)
        {
            while (dealer < 17)
            {
                round.Draw(blackjackRandom, round.Dealer);
                dealer = BlackjackPoints(round.Dealer);
            }
            if (dealer > 21) return BlackjackOutcome.DealerBust;
            if (dealer == player) return BlackjackOutcome.EqualPoints;
            return dealer < player ? BlackjackOutcome.PlayerWin : BlackjackOutcome.DealerWin;
        }

        // 双方轮流摸牌，仍使用同一副牌。鱼鱼只在 <17 点时摸牌。
        // 这一阶段不公布摸牌数和点数，避免玩家靠暗牌数判断鱼鱼是否爆了。
        if (action == "要牌" && dealer < 17) round.Draw(blackjackRandom, round.Dealer);
        return BlackjackOutcome.InProgress;
    }

    string BlackjackResult(BlackjackOutcome outcome)
    {
        switch (outcome)
        {
            case BlackjackOutcome.NaturalPush: return "双方天然 21 点 · 平局";
            case BlackjackOutcome.PlayerNatural: return "天然 21 点 · 你赢啦！";
            case BlackjackOutcome.DealerNatural: return AssistantName + "天然 21 点 · " + AssistantName + "赢了";
            case BlackjackOutcome.BothBust: return "双方爆牌 · 你爆牌判负";
            case BlackjackOutcome.PlayerBust: return "你爆牌啦 · " + AssistantName + "赢了";
            case BlackjackOutcome.DealerBust: return AssistantName + "爆牌 · 你赢啦！";
            case BlackjackOutcome.EqualPoints: return "点数相同 · 平局";
            case BlackjackOutcome.PlayerWin: return "你赢啦！";
            case BlackjackOutcome.DealerWin: return AssistantName + "赢了";
            default: return "";
        }
    }

    static CardGameResult? BlackjackCommentResult(BlackjackOutcome outcome)
    {
        switch (outcome)
        {
            case BlackjackOutcome.PlayerNatural:
            case BlackjackOutcome.PlayerWin: return CardGameResult.BlackjackWin;
            case BlackjackOutcome.DealerNatural:
            case BlackjackOutcome.DealerWin: return CardGameResult.BlackjackLose;
            case BlackjackOutcome.NaturalPush:
            case BlackjackOutcome.EqualPoints: return CardGameResult.BlackjackDraw;
            case BlackjackOutcome.PlayerBust: return CardGameResult.BlackjackPlayerBust;
            case BlackjackOutcome.BothBust: return CardGameResult.BlackjackBothBust;
            case BlackjackOutcome.DealerBust: return CardGameResult.BlackjackFishBust;
            default: return null;
        }
    }

    static long? BlackjackWinner(BlackjackOutcome outcome, long playerId)
    {
        switch (outcome)
        {
            case BlackjackOutcome.PlayerNatural:
            case BlackjackOutcome.PlayerWin:
            case BlackjackOutcome.DealerBust: return playerId;
            case BlackjackOutcome.NaturalPush:
            case BlackjackOutcome.EqualPoints: return null;
            default: return -1L; // " + AssistantName + "不是一个可收款的 QQ 账号。
        }
    }

    // OnTick 入口，锁顺序和指令路径相同：先牌桌、再账本。
    void ExpireBlackjackRounds(DateTime utcNow)
    {
        lock (blackjackGate) PruneBlackjackRounds(utcNow.AddMinutes(-BlackjackIdleMinutes));
    }

    void PruneBlackjackRounds(DateTime cutoff)
    {
        foreach (var expired in blackjackRounds.Where(p => p.Value.LastActionUtc <= cutoff).ToArray())
        {
            if (expired.Value.Ticket != null) FinishCardGame(expired.Value.Ticket, null);
            blackjackRounds.Remove(expired.Key);
        }
    }

    void PruneBlackjackReceipts(DateTime cutoff)
    {
        while (blackjackReceipts.Count > 0 && blackjackReceipts.Peek().Value <= cutoff)
            blackjackMessages.Remove(blackjackReceipts.Dequeue().Key);
    }

    void RememberBlackjackMove(string move, DateTime now)
    {
        if (move == null) return; // 桌面端没有消息号。
        if (blackjackReceipts.Count >= BlackjackMaxMessages)
            blackjackMessages.Remove(blackjackReceipts.Dequeue().Key);
        blackjackMessages.Add(move);
        blackjackReceipts.Enqueue(new KeyValuePair<string, DateTime>(move, now));
    }

    static void ClaimBlackjack(IncomingMessageEvent ev)
    {
        ev.Handled = true;
        ev.MentionSender = true;
        ev.HistoryNote = "";
    }

    static string BlackjackTableKey(long group, string actor)
    {
        string room = group.ToString(CultureInfo.InvariantCulture);
        return group > 0 ? "g:" + room : room + "/" + actor;
    }

    static string PublicCardName(string nickname)
    {
        string name = System.Text.RegularExpressions.Regex.Replace(nickname ?? "", @"[^\p{L}\p{Nd}]", "");
        if (name.Length == 0 || System.Text.RegularExpressions.Regex.IsMatch(name, @"^(?:QQ)?\d+$")) return "玩家";
        return name.Substring(0, Math.Min(8, name.Length));
    }

    string BlackjackPromptState(long group, string actor)
    {
        lock (blackjackGate)
        {
            BlackjackRound round;
            if (!blackjackRounds.TryGetValue(BlackjackTableKey(group, actor), out round) ||
                round.LastActionUtc <= DateTime.UtcNow.AddMinutes(-BlackjackIdleMinutes)) return "";
            // 只读已展示的玩家点数和第一张明牌，连庄家摸了几张也不能透露。
            return "[二十一点] " + round.PlayerName + " 目前 " + BlackjackPoints(round.Player) +
                " 点，" + AssistantName + "明牌 " + BlackjackFace(round.Dealer[0]) + "，等玩家决定要牌或停牌。";
        }
    }

    bool HandleBlackjack(IncomingMessageEvent ev, string cmdLine, string pf)
    {
        if (!cmdLine.StartsWith(pf, StringComparison.Ordinal)) return false;
        string cmd, arg;
        SplitCommand(cmdLine.Substring(pf.Length).Trim(), out cmd, out arg);
        bool shortcut = cmd == "要牌" || cmd == "停牌";
        if (cmd != "二十一点" && !shortcut) return false;

        string command = pf + "二十一点";
        string action = shortcut ? cmd : arg;
        int stake = shortcut ? 0 : ParseCardStake(action);
        bool paid = stake > 0;
        bool identified = ev.UserId > 0 || (ev.GroupId == 0 && ev.UserId == 0 && ev.IsOwner);

        // 完整指令可以查规则和收到「未开局」的提示。通用短指令只有本人有活跃牌局才认领。
        if (!shortcut)
        {
            ClaimBlackjack(ev);
            if (ev.QuotaBlocked && action != "退出")
            {
                ev.ReplyText = "等会话额度恢复后再来打牌吧。";
                return true;
            }
            if (action == "规则" || action == "帮助")
            {
                ev.ReplyText = BlackjackRules(command, pf);
                return true;
            }
            if (stake < 0)
            {
                ev.ReplyText = CardStakeError();
                return true;
            }
            if (!paid && action != "" && action != "要牌" && action != "停牌" && action != "牌面" && action != "退出")
            {
                ev.ReplyText = "发「" + command + "」开局，或在指令后加空格和「要牌、停牌、牌面、退出、规则、下注」。";
                return true;
            }
            if (!identified)
            {
                ev.ReplyText = "没认出你的账号，暂时不能操作牌局。";
                return true;
            }
        }
        else if (!identified) return false;

        // 群聊共享一张桌，私聊/桌面按各自会话独立。操作者和消息去重仍以账号为准。
        string actor = ResolveActorKey(ev);
        string room = ev.GroupId.ToString(CultureInfo.InvariantCulture);
        string actorInRoom = room + "/" + actor;
        string table = BlackjackTableKey(ev.GroupId, actor);
        string move = ev.MessageId == 0 ? null : actorInRoom + "/" + ev.MessageId.ToString(CultureInfo.InvariantCulture);
        CardTableView view;
        CardGameResult? ending;
        lock (blackjackGate)
        {
            DateTime now = DateTime.UtcNow;
            DateTime cutoff = now.AddMinutes(-BlackjackIdleMinutes);
            PruneBlackjackReceipts(cutoff);
            if (move != null && blackjackMessages.Contains(move))
            {
                // 即使牌局已结束，已处理的消息再次投递也静默拦截。
                ClaimBlackjack(ev);
                ev.ReplyText = null;
                ev.MentionSender = false;
                return true;
            }
            PruneBlackjackRounds(cutoff);

            BlackjackRound round;
            bool opening = !blackjackRounds.TryGetValue(table, out round);
            bool hasOwnRound = !opening && round.Actor == actor;
            if (shortcut)
            {
                if (!hasOwnRound) return false;
                ClaimBlackjack(ev);
                if (arg.Length != 0)
                {
                    ev.ReplyText = "直接发「" + pf + cmd + "」就好，不用加参数。";
                    return true;
                }
                if (ev.QuotaBlocked)
                {
                    ev.ReplyText = "等会话额度恢复后再来打牌吧。";
                    return true;
                }
            }
            RememberBlackjackMove(move, now);
            if (!opening && !hasOwnRound)
            {
                ev.ReplyText = "本群已有一局二十一点。只有开局的玩家能操作，等这局结束再开吧。";
                return true;
            }
            if (blackjackSending.Contains(table))
            {
                ev.ReplyText = "上一手还在发牌，等牌面出来再试一次吧。";
                return true;
            }
            if (opening && action != "" && !paid)
            {
                ev.ReplyText = "当前没有牌局，发「" + command + "」开局。";
                return true;
            }
            if (!opening && paid)
            {
                ev.ReplyText = "这局已经开牌，不能中途改金额或改成下注局。打完再发「" + command + " 下注 金额」。";
                return true;
            }
            if (action == "退出")
            {
                string settlement = round.Ticket == null ? "" : FinishCardGame(round.Ticket, -1L);
                blackjackRounds.Remove(table);
                ev.ReplyText = round.Ticket == null ? "这局收好啦，发「" + command + "」再开一局。"
                    : "你退出了下注局，本局判给" + AssistantName + "。" + (string.IsNullOrWhiteSpace(settlement) ? "" : "\n" + settlement);
                ev.HistoryNote = "对方退出了二十一点。";
                return true;
            }
            if (opening)
            {
                if (blackjackRounds.Count >= BlackjackMaxRounds)
                {
                    ev.ReplyText = "牌桌都坐满啦，稍后再来吧。";
                    return true;
                }
                round = new BlackjackRound(actor) { PlayerName = PublicCardName(ev.SenderName) };
                for (int i = 0; i < 2; ++i)
                {
                    round.Draw(blackjackRandom, round.Player);
                    round.Draw(blackjackRandom, round.Dealer);
                }
            }

            // 付费局行动用拷贝准备。完成消费/结算前不改原牌局；未能开局不保存临时牌堆。
            if (!opening && round.Ticket != null && (action == "要牌" || action == "停牌"))
                round = round.CopyForMove();
            if (action == "要牌") round.Draw(blackjackRandom, round.Player);
            BlackjackOutcome outcome = AdvanceBlackjack(round, opening, action);
            if (paid && !BeginCardGame(ev, "blackjack", new[] { ev.UserId }, stake, out round.Ticket)) return true;
            bool over = outcome != BlackjackOutcome.InProgress;
            string result = BlackjackResult(outcome);
            string coin = round.Ticket == null ? "免费练习"
                : over ? FinishCardGame(round.Ticket, BlackjackWinner(outcome, ev.UserId)) : round.Ticket.Hint;
            ending = coin == CardPending ? null : BlackjackCommentResult(outcome);
            if (over) blackjackRounds.Remove(table);
            else
            {
                round.LastActionUtc = now;
                blackjackRounds[table] = round;
            }
            // 未翻牌时，发图、文字兜底与历史回执均不得泄露暗牌、摸牌数或庄家总点数。
            view = new CardTableView
            {
                Theme = "blackjack",
                Title = "二十一点",
                Subtitle = over ? "潮汐牌桌 · 本局结束" : action == "要牌"
                    ? "潮汐牌桌 · " + AssistantName + "同步行动" : "潮汐牌桌 · " + AssistantName + "满 17 点停牌",
                LeftLabel = AssistantName,
                RightLabel = "你的手牌",
                LeftMeta = over ? BlackjackPoints(round.Dealer) + " 点" : "暗牌未公开",
                RightMeta = BlackjackPoints(round.Player) + " 点",
                LeftCards = over ? round.Dealer.Select(BlackjackFace).ToArray()
                    : new[] { BlackjackFace(round.Dealer[0]), "?" },
                RightCards = round.Player.Select(BlackjackFace).ToArray(),
                Animate = opening || action == "要牌" || action == "停牌",
                Status = over ? result : opening ? "发牌完毕 · 轮到你啦" : action == "要牌"
                    ? "抽到 " + BlackjackFace(round.Player.Last()) + " · 还要吗？" : "继续这局 · 轮到你啦",
                Hint = (string.IsNullOrWhiteSpace(coin) ? "" : coin + "  ·  ")
                    + (over ? "再来一局： " + command : pf + "要牌  ·  " + pf + "停牌")
            };
            if (over) ev.HistoryNote = "二十一点已结算：" + result.Replace("你", "玩家");
            ev.ReplyText = "【" + view.Title + "】" + view.Status
                + "\n" + AssistantName + "：" + string.Join(" ", view.LeftCards) + "（" + view.LeftMeta + "）"
                + "\n你：" + string.Join(" ", view.RightCards) + "（" + view.RightMeta + "）"
                + (!over && action == "要牌" ? "\n" + AssistantName + "的行动等结局揭晓。" : "")
                + "\n" + view.Hint;
            blackjackSending.Add(table);
        }
        // 发图、请求点评都在锁外，保证慢请求不堵住其他桌。严格先出结算图，再给点评。
        try
        {
            ReplyCardTable(ev, view);
            if (ending.HasValue) CommentCardEnding(ev, ending.Value);
        }
        finally { lock (blackjackGate) blackjackSending.Remove(table); }
        return true;
    }
}
