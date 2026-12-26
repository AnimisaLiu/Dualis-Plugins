using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DSPlugin;

public partial class YuyuShopPlugin
{
    // 练习局根本不进账本。付费局只存托管金额、去重号和小卖部账号；不存牌面或聊天内容。
    const int CardMinStake = 4, CardMaxStake = 40, CardDailyLimit = 5;
    const string CardPending = "账本忙，待补结";
    sealed class CardTicket
    {
        public readonly string Key;
        public readonly int Stake;
        public string Hint { get { return CardCoinOffer(Stake); } }

        public CardTicket(string key, int stake) { Key = key; Stake = stake; }
    }

    sealed class CardEscrow
    {
        public string[] Players;
        public int Stake;
        // 已按半价退出的席位；同退款原子写盘。保留原名单以区分正常出局和主动离席。
        public string[] Withdrawn = new string[0];

        public bool CanReceive(string id)
        {
            return id != null && Players.Contains(id) && !Withdrawn.Contains(id);
        }

        public int RemainingPool()
        {
            return Players.Length == 1 ? Stake * 2 : Stake * Players.Length - (Stake / 2) * Withdrawn.Length;
        }
    }

    sealed class CardSettlementPlan
    {
        public readonly string Winner;
        public readonly string[] Split;

        // Null Split signals the traditional winner or refund. An empty split
        // is distinct while pending and still resolves to a refund.
        public CardSettlementPlan(string winner, string[] split)
        {
            Winner = winner;
            Split = split;
        }
    }

    // 仅在 ledgerLock 内访问。写盘失败也不重抽、不改判；原结果保留至成功或进程退出。
    readonly Dictionary<string, CardSettlementPlan> cardPending = new Dictionary<string, CardSettlementPlan>();
    bool cardStartupDone;

    static bool IsCardStake(int amount)
    {
        return amount >= CardMinStake && amount <= CardMaxStake;
    }

    // 0 是没写「下注」；-1 是写了错误金额。数字可全角，允许一个或多个空白分隔，绝不截断或钳位。
    static int ParseCardStake(string arg)
    {
        if (!arg.StartsWith("下注", StringComparison.Ordinal)) return 0;
        string digits = HalfWidth(arg.Substring(2)).Trim();
        if (digits.Length == 0) return CardMinStake;
        int amount;
        return digits.All(c => c >= '0' && c <= '9') &&
            int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out amount) && IsCardStake(amount)
                ? amount : -1;
    }

    static string CardStakeError()
    {
        return "下注额须是" + CardMinStake + "～" + CardMaxStake + "的整数；不写金额默认" + CardMinStake + "鱼鱼币。未扣币。";
    }

    static string CardCoinOffer(int stake)
    {
        return stake > 0 ? "每人" + stake + "鱼鱼币" : "免费练习";
    }

    static string CardCoinRules()
    {
        return "练习局不扣币也不发币。明确下注才扣，每人" + CardMinStake + "～" + CardMaxStake +
            "鱼鱼币，省略金额默认" + CardMinStake + "币。二十一点胜净赚等额、败扣本金；酒馆仅多人桌可下注，赢家拿剩余奖池。酒馆主动离席退本金一半（向下取整），余款留池；离席者不再分账。\n" +
            "两款游戏每人每天共可下注" + CardDailyLimit + "局。开局计次，不因退款退次数。二十一点平局或超时退本；酒馆超时由合格剩余者均分。重启、无人可分或异常退本时，只退未主动离席者的本金。";
    }

    // QQ 事件去重号不含明文群号。每人保留最近两天满额的开局回执，重启和退款都不能重放。
    static string CardReceipt(IncomingMessageEvent ev, string game)
    {
        if (ev.MessageId == 0) return Guid.NewGuid().ToString("N"); // 本机桌面无消息号。
        string source = string.Format(CultureInfo.InvariantCulture, "{0}/{1}/{2}/{3}",
            game, ev.GroupId, ev.UserId, ev.MessageId);
        using (var sha = SHA256.Create())
            return new Guid(sha.ComputeHash(Encoding.UTF8.GetBytes(source)).Take(16).ToArray()).ToString("N");
    }

    // 只在游戏已核实所有座位明确选择了同一付费模式后调用，旁观、查牌、候场都不会经过扣款。
    bool BeginCardGame(IncomingMessageEvent ev, string game, IEnumerable<long> humanIds, int stake, out CardTicket ticket)
    {
        ticket = null;
        if (stake == 0)
        {
            ticket = new CardTicket(null, 0);
            return true;
        }
        if (!IsCardStake(stake))
        {
            ev.ReplyText = CardStakeError();
            return false;
        }
        var ids = humanIds.ToArray();
        bool desktop = ev.GroupId == 0 && ev.UserId == 0 && ev.IsOwner && ids.Length == 1;
        if (ev.QuotaBlocked || ev.GroupId < 0 || ids.Length < 1 || ids.Length > 4 ||
            (game != "blackjack" && game != "liars") || (game == "blackjack" && ids.Length != 1) ||
            (game == "liars" && ids.Length < 2) ||
            (ids.Length > 1 && ev.GroupId == 0) || ids[0] != ev.UserId || ids.Distinct().Count() != ids.Length ||
            (!desktop && (ev.MessageId == 0 || ids.Any(id => id <= 0))))
        {
            ev.ReplyText = "无法核实本次下注，未扣币。";
            return false;
        }
        string receipt = CardReceipt(ev, game);
        string[] keys = ids.Select(id => ActorKey(id, null, desktop)).ToArray();
        lock (ledgerLock)
        {
            if (!CardLedgerReadyLocked())
            {
                ev.ReplyText = "账本暂不可用，未扣币。";
                return false;
            }
            string today = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            foreach (string id in keys)
            {
                if (cardPending.Keys.Any(k => ledger.CardEscrows.ContainsKey(k) && ledger.CardEscrows[k].CanReceive(id)))
                {
                    ev.ReplyText = "上局还在补结，暂不能下注。可免费练习。";
                    return false;
                }
                UserAccount u;
                if (!byId.TryGetValue(id, out u) || u.Coins < stake)
                {
                    ev.ReplyText = "余额不足（" + CardCoinOffer(stake) + "），未扣币。可先签到或免费练习。";
                    return false;
                }
                if (ledger.CardEscrows.ContainsKey(receipt) || u.CardReceipts.Contains(receipt))
                {
                    ev.ReplyText = "这次开局已经处理过，不会重复扣币。";
                    return false;
                }
                if (u.CardDay == today && u.DailyCardCount >= CardDailyLimit)
                {
                    ev.ReplyText = "每天两款牌局合计最多下注" + CardDailyLimit + "局，已达上限，未扣币。仍可免费练习。";
                    return false;
                }
                // 预留最大奖池的入账空间，不能让极端余额绕成负数。
                long reserve = (long)stake * (Math.Max(2, keys.Length) - 1);
                foreach (var table in ledger.CardEscrows.Values)
                    if (table.CanReceive(id)) reserve += table.RemainingPool();
                if (u.Coins > long.MaxValue - reserve)
                {
                    ev.ReplyText = "余额超出可结算范围，未扣币。";
                    return false;
                }
            }

            foreach (string id in keys)
            {
                var u = byId[id];
                if (u.CardDay != today) { u.CardDay = today; u.DailyCardCount = 0; }
                u.DailyCardCount++;
                u.Coins -= stake;
                u.CardReceipts.Add(receipt);
                if (u.CardReceipts.Count > 2 * CardDailyLimit) u.CardReceipts.RemoveAt(0);
            }
            ledger.CardEscrows.Add(receipt, new CardEscrow { Players = keys, Stake = stake });
            try { SaveLedgerLocked(); }
            catch { ev.ReplyText = "账本写入失败，未开局、未扣币。"; return false; }
            ticket = new CardTicket(receipt, stake);
            return true;
        }
    }

    // 酒馆调用者仍持有牌桌锁；整次动作在 shared ledgerLock 内检查并同时持久化半退和离席标记。
    // 失败时不将退款列入异步计划，玩家原座仍保留，可用新消息重试，也不可改变正常结算结果。
    bool TryWithdrawCardSeat(CardTicket ticket, long userId, out string note)
    {
        note = "";
        if (ticket == null || ticket.Key == null) return true; // 候场或练习没有账本。
        string id = ActorKey(userId, null, false);
        lock (ledgerLock)
        {
            CardEscrow table;
            if (!CardLedgerReadyLocked())
            {
                note = "账本暂不可用，未离席、未退款。请稍后重试。";
                return false;
            }
            if (!ledger.CardEscrows.TryGetValue(ticket.Key, out table) || table.Players.Length < 2 ||
                table.Stake != ticket.Stake || userId <= 0 || !table.Players.Contains(id) || cardPending.ContainsKey(ticket.Key))
            {
                note = "暂不能办理这笔离席退款，请查看牌桌状态。";
                return false;
            }

            int refund = table.Stake / 2;
            if (!table.Withdrawn.Contains(id))
            {
                UserAccount account;
                if (!byId.TryGetValue(id, out account) || account.Coins < 0 || account.Coins > long.MaxValue - refund)
                {
                    note = "余额无法安全入账，未离席、未退款。";
                    return false;
                }

                account.Coins += refund;
                table.Withdrawn = table.Withdrawn.Concat(new[] { id }).ToArray();
                try { SaveLedgerLocked(); }
                catch
                {
                    // 失败边缘只承认磁盘标记（不可误用写入前已变动的内存）。
                    try { LoadLedger(); } catch { }
                    if (!ledgerReady || !ledger.CardEscrows.TryGetValue(ticket.Key, out table) ||
                        !table.Withdrawn.Contains(id))
                    {
                        note = "账本写入失败，未离席、未退款。请稍后重试。";
                        return false;
                    }
                }
            }

            note = "离席退回" + refund + "鱼鱼币 · 余" + (table.Stake - refund) + "币留在奖池";
            return true;
        }
    }

    // winnerId: null=和局/散桌；-1=鱼鱼；0=本机主人；正数=QQ 账号。
    string FinishCardGame(CardTicket ticket, long? winnerId)
    {
        if (ticket == null) return "";
        if (ticket.Key == null) return CardCoinOffer(0);
        lock (ledgerLock)
        {
            if (!cardPending.ContainsKey(ticket.Key))
            {
                string winner = !winnerId.HasValue ? null : winnerId.Value == -1
                    ? "fish" : ActorKey(winnerId.Value, null, winnerId.Value == 0);
                cardPending[ticket.Key] = new CardSettlementPlan(winner, null);
            }
            return ApplyCardSettlementLocked(ticket.Key);
        }
    }

    // Caller supplies eligible players in original seat order. Freeze that order
    // on the first request; the ledger below checks each recipient against escrow.
    string FinishCardPrizeSplit(CardTicket ticket, IEnumerable<long> eligibleBySeat)
    {
        if (ticket == null) return "";
        if (ticket.Key == null) return CardCoinOffer(0);
        lock (ledgerLock)
        {
            if (!cardPending.ContainsKey(ticket.Key))
            {
                var eligible = new List<string>();
                var seen = new HashSet<long>();
                if (eligibleBySeat != null)
                    foreach (long id in eligibleBySeat)
                        if (id > 0 && seen.Add(id)) eligible.Add(ActorKey(id, null, false));
                cardPending[ticket.Key] = new CardSettlementPlan(null, eligible.ToArray());
            }
            return ApplyCardSettlementLocked(ticket.Key);
        }
    }

    string ApplyCardSettlementLocked(string key)
    {
        if (!CardLedgerReadyLocked()) return CardPending;
        CardEscrow table;
        if (!ledger.CardEscrows.TryGetValue(key, out table))
        {
            cardPending.Remove(key);
            return "本局已结算";
        }
        CardSettlementPlan plan = cardPending[key];
        bool solo = table.Players.Length == 1;
        var eligible = solo || plan.Split == null ? new string[0]
            : plan.Split.Where(table.CanReceive).ToArray();
        var credits = new int[table.Players.Length];
        string text;

        if (eligible.Length > 0)
        {
            // 普通淘汰的本金不减少奖池；主动离席只减已退一半，不给离席者再分。
            int pool = table.RemainingPool();
            int each = pool / eligible.Length, remainder = pool % eligible.Length;
            for (int i = 0; i < eligible.Length; i++)
                credits[Array.IndexOf(table.Players, eligible[i])] = each + (i < remainder ? 1 : 0);
            text = "奖池" + pool + "币，" + eligible.Length + "人均分各" + each + "币" +
                (remainder > 0 ? "；座次靠前" + remainder + "位各多1币" : "（无余数）");
        }
        else
        {
            // Invalid winner or an empty split (including single-player) refunds principal.
            string winner = plan.Winner;
            if (!table.CanReceive(winner) && !(solo && winner == "fish")) winner = null;
            int pot = table.RemainingPool();
            for (int i = 0; i < credits.Length; i++)
                if (table.CanReceive(table.Players[i]))
                    credits[i] = winner == null ? table.Stake : table.Players[i] == winner ? pot : 0;
            text = winner == null
                ? table.Withdrawn.Length == table.Players.Length ? "没有待退的本金"
                    : (table.Withdrawn.Length > 0 ? "未主动离席者各退回" : "每人退回") + table.Stake + "鱼鱼币"
                : !solo ? "赢家净+" + (pot - table.Stake) + "币 · 实收" + pot + "币"
                : (winner == "fish" ? "你−" : "你净+") + table.Stake + "鱼鱼币";
        }

        // Check every balance before mutating any of them; persist all together.
        for (int i = 0; i < credits.Length; i++)
        {
            if (credits[i] == 0) continue;
            UserAccount account;
            if (!byId.TryGetValue(table.Players[i], out account) ||
                account.Coins < 0 || account.Coins > long.MaxValue - credits[i]) return CardPending;
        }
        for (int i = 0; i < credits.Length; i++)
            if (credits[i] != 0) byId[table.Players[i]].Coins += credits[i];
        ledger.CardEscrows.Remove(key);
        try { SaveLedgerLocked(); }
        catch { return CardPending; }
        cardPending.Remove(key);
        return text;
    }


    void RetryCardSettlements()
    {
        lock (ledgerLock)
        {
            // 打开文件失败时，就算失败的是开局且没有待补结记录，也应恢复钱包。
            if (!ledgerReady && !CardLedgerReadyLocked()) return;
            foreach (var key in cardPending.Keys.ToArray())
            {
                ApplyCardSettlementLocked(key);
                if (!ledgerReady) break;
            }
        }
    }

    bool CardLedgerReadyLocked()
    {
        if (ledgerClosed || !ledgerKnown || string.IsNullOrEmpty(ledgerPath)) return false;
        if (!ledgerReady)
        {
            try { LoadLedger(); }
            catch { return false; }
        }
        return ledgerReady && File.Exists(ledgerPath);
    }

    void ValidateCardEscrowsLocked()
    {
        foreach (var u in byId.Values)
        {
            if (u.CardReceipts == null) u.CardReceipts = new List<string>();
            if (u.DailyCardCount < 0 || u.DailyCardCount > CardDailyLimit)
                throw new InvalidDataException("牌局计次异常");
        }
        if (ledger.CardEscrows == null) throw new InvalidDataException("牌局托管记录为空");
        foreach (var kv in ledger.CardEscrows)
        {
            Guid id;
            var t = kv.Value;
            if (!Guid.TryParseExact(kv.Key, "N", out id) || t == null || !IsCardStake(t.Stake) ||
                t.Players == null || t.Players.Length < 1 || t.Players.Length > 4 ||
                t.Players.Distinct().Count() != t.Players.Length ||
                t.Players.Any(p => string.IsNullOrWhiteSpace(p) || !byId.ContainsKey(p) ||
                    byId[p].Coins < 0 || !byId[p].CardReceipts.Contains(kv.Key)) ||
                t.Withdrawn == null || (t.Players.Length == 1 && t.Withdrawn.Length != 0) ||
                t.Withdrawn.Distinct().Count() != t.Withdrawn.Length || t.Withdrawn.Any(p => !t.Players.Contains(p)))
                throw new InvalidDataException("牌局托管记录异常");
        }
    }

    void RestoreCardEscrowsOnInitLocked()
    {
        if (cardStartupDone) return;
        if (ledger.CardEscrows.Count > 0)
        {
            // 手牌不持久化。非主动离席席位退全额；注明半退的席位不再发任何币，也不返次数。
            var amounts = ledger.CardEscrows.Values.SelectMany(t => t.Players.Where(t.CanReceive).Select(id => new { Id = id, t.Stake }))
                .GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.Sum(p => (long)p.Stake));
            foreach (var p in amounts)
                if (byId[p.Key].Coins > long.MaxValue - p.Value) throw new InvalidDataException("牌局退款金额异常");
            foreach (var p in amounts) byId[p.Key].Coins += p.Value;
            ledger.CardEscrows.Clear();
            SaveLedgerLocked();
        }
        cardStartupDone = true;
    }
}
