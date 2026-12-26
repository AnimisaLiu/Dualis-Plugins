using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using DSPlugin;

public partial class YuyuShopPlugin
{
    CardTableView LiarCommand(IncomingMessageEvent ev, string pf, string arg, long key,
        DateTime now, bool pull, out LiarWhisper whisper, out CardGameResult? ending)
    {
        string cmd = pf + LiarTitle;
        whisper = null;
        ending = null;
        LiarRoom room;
        liarRooms.TryGetValue(key, out room);
        LiarPlayer actor = room == null ? null : room.Players.Find(p => p.Id == ev.UserId);
        if (pull)
        {
            if (actor == null || room.Round == 0)
            {
                ev.ReplyText = "你在该群没有可查看的手牌。";
                return null;
            }
            whisper = LiarPrivateHand(room, actor, pf);
            return null;
        }
        if (arg == "规则" || arg == "帮助")
        {
            ev.ReplyText = LiarHow(pf);
            return null;
        }
        if (arg.StartsWith("单人 下注", StringComparison.Ordinal))
        {
            ev.ReplyText = "酒馆单人只玩免费局，未扣币。发「" + cmd + " 单人」对战" + AssistantName + "；下注只限 2–4 人群桌。";
            return null;
        }
        int lobbyStake = ParseCardStake(arg);
        if (lobbyStake < 0)
        {
            ev.ReplyText = CardStakeError();
            return null;
        }
        bool paidLobby = lobbyStake > 0;
        bool solo = arg == "单人" || (key <= 0 && (arg == "" || arg == "开桌"));
        bool created = room == null;
        if (paidLobby && key <= 0)
        {
            ev.ReplyText = "酒馆下注只限 2–4 人群桌，未扣币。私聊发「" + cmd + " 单人」免费玩。";
            return null;
        }
        if (created)
        {
            if (arg != "" && arg != "开桌" && !paidLobby && !solo)
            {
                LiarTimeoutReceipt timeout;
                if ((arg == "状态" || arg == "开始" || LiarLeave(arg) || arg == "结束游戏" || arg == "质疑" || LiarPlayKeyword(arg, true) != null)
                    && liarTimeouts.TryGetValue(key, out timeout))
                {
                    ev.ReplyText = timeout.Text;
                    return null;
                }
                ev.ReplyText = key <= 0 && arg == "手牌"
                    ? "想看群桌暗牌？私聊发「" + pf + "手牌 群号」。"
                    : "还没开桌或已超时散桌。发送「" + cmd + "」开桌，或「" + cmd + " 规则」。";
                return null;
            }
            if (liarRooms.Count >= 128)
            {
                ev.ReplyText = "雾港客满，请稍后再来。";
                return null;
            }
            room = new LiarRoom(lobbyStake) { Key = key, Active = now };
            actor = LiarSeat(room, ev.UserId, ev.SenderName);
            liarRooms.Add(key, room);
            liarTimeouts.Remove(key);
            if (!solo) return LiarLobby(ev, room, pf, "等待同伴 · 2–4 人", true);
        }

        if (arg == "结束游戏")
        {
            if (room.Round > 0) ev.ReplyText = "牌局已开始，不能整桌取消。只想自己离开，请发「" + pf + "离开」。";
            else if (actor != room.Players[0]) ev.ReplyText = "只有桌主可以解散未开局的酒馆桌。";
            else
            {
                liarRooms.Remove(key);
                ev.ReplyText = "已解散候场桌，没有扣任何人的鱼鱼币。";
            }
            return null;
        }

        if (LiarLeave(arg))
        {
            if (actor == null || actor.Lights <= 0)
            {
                ev.ReplyText = "你不在本桌或已经出局，不能办理离席。";
                return null;
            }
            string refund = "";
            if (room.Round > 0 && room.Paid && !TryWithdrawCardSeat(room.Ticket, actor.Id, out refund))
            {
                ev.ReplyText = refund;
                return null;
            }

            // 半退写盘成功（或本来无款）后才改座位、出牌轮次与旧快照。
            int seatIndex = room.Players.IndexOf(actor);
            bool currentLeft = actor == room.Turn;
            room.Players.RemoveAt(seatIndex);
            if (room.Players.Count == 0)
            {
                string settled = room.Round > 0 && room.Paid ? FinishCardGame(room.Ticket, null) : "";
                liarRooms.Remove(key);
                ev.ReplyText = "已离开，雾港酒馆散桌啦。" +
                    (refund.Length == 0 ? "" : "\n" + refund) + (settled.Length == 0 ? "" : "\n" + settled);
                return null;
            }
            if (room.Round == 0) return LiarLobby(ev, room, pf, actor.Label + " 离席 · 首位为桌主", false);
            if (room.Players.Count == 1)
            {
                room.Turn = room.Players[0];
                LiarClearClaims(room);
                string coin = FinishCardGame(room.Ticket, room.Turn.Id);
                liarRooms.Remove(key);
                ev.HistoryNote = "[酒馆结束] " + actor.Label + " 离席，" + room.Turn.Label + " 获胜。";
                return LiarBoard(ev, room, pf, actor.Label + " 离席 · 本桌结束", null, false,
                    (refund.Length == 0 ? "" : refund + "\n") + coin);
            }
            // 非当值者离席不能替原当值者续时；轮到的人自己离席才轮换计时。
            LiarDeal(room, currentLeft ? room.Players[seatIndex % room.Players.Count] : room.Turn);
            if (currentLeft) room.Active = now;
            return LiarBoard(ev, room, pf, actor.Label + " 离席，重新发牌", null, true, refund);
        }
        if (LiarJoin(arg))
        {
            if (room.Round != 0) { ev.ReplyText = "本桌已开局，请等下一桌。"; return null; }
            if (actor != null) { ev.ReplyText = "你已入座。"; return null; }
            int joinStake = arg == "加入" ? 0 : ParseCardStake(arg.Substring(3));
            if (joinStake < 0) { ev.ReplyText = CardStakeError(); return null; }
            if (room.Paid && joinStake != room.Stake)
            {
                ev.ReplyText = "本桌固定" + CardCoinOffer(room.Stake) + "，开局才扣。同意请发「" + LiarJoinCommand(room, pf) + "」。";
                return null;
            }
            if (!room.Paid && joinStake != 0)
            {
                ev.ReplyText = "这是免费桌。想入座请发「" + pf + "加入」。";
                return null;
            }
            if (room.Players.Count >= 4) { ev.ReplyText = "这桌已有 4 人，满座啦。"; return null; }
            actor = LiarSeat(room, ev.UserId, ev.SenderName);
            room.Active = now;
            return LiarLobby(ev, room, pf, actor.Label + " 入座 · 可以开始了", false);
        }
        if (paidLobby && room.Stake != lobbyStake)
        {
            ev.ReplyText = room.Paid ? "本桌固定" + CardCoinOffer(room.Stake) + "，不能改价。"
                : "本桌是免费桌，不能临时改为付费桌。";
            return null;
        }
        if ((!created && (arg == "" || arg == "开桌")) || arg == "状态" || paidLobby)
        {
            if (room.Round == 0) return LiarLobby(ev, room, pf, "等待开局 · 首位为桌主", false);
            return LiarBoard(ev, room, pf, "", null, false);
        }
        if (actor == null) { ev.ReplyText = "你不在本桌，不能代打或查看暗牌。"; return null; }
        if (arg == "开始" || solo)
        {
            if (room.Round > 0) { ev.ReplyText = "这桌已在进行中。发「" + cmd + " 状态」查看。"; return null; }
            if (actor != room.Players[0]) { ev.ReplyText = "只有桌主能开始。"; return null; }
            if (solo && room.Players.Count != 1) { ev.ReplyText = "已有同伴入座，不能转单人。"; return null; }
            if (solo && room.Paid)
            {
                ev.ReplyText = "不能把付费桌转成单人桌。可先离席，再发「" + cmd + " 单人」免费玩。";
                return null;
            }
            if (!solo && room.Players.Count < 2)
            {
                ev.ReplyText = room.Paid ? "下注桌至少需要两位。等同伴确认桌费后再开局。"
                    : "还差一位同伴，也可发「" + cmd + " 单人」。";
                return null;
            }
            // 房主、来客都已明确选择此桌的付费方式。开局才一次性扣除全桌入场费。
            if (!BeginCardGame(ev, "liars", room.Players.Select(p => p.Id), room.Stake, out room.Ticket))
            {
                if (created) liarRooms.Remove(key);
                return null;
            }
            LiarStartTable(room, actor, solo);
            room.Active = now;
            string openStatus = solo && room.Last != null && room.Last.Id == -1
                ? AssistantName + "先手盖了 1 张 · 轮到 " + room.Turn.Label + " 接牌或质疑"
                : "每人两盏鲸灯 · 轮到 " + room.Turn.Label + " 先出牌";
            return LiarBoard(ev, room, pf, openStatus, null, true);
        }

        if (room.Round == 0) { ev.ReplyText = "尚未发牌，请等桌主开始。"; return null; }
        if (arg == "手牌")
        {
            if (key <= 0) return LiarBoard(ev, room, pf, "按当前牌面从左编号", null, false);
            whisper = LiarPrivateHand(room, actor, pf);
            return null;
        }

        bool doubt = arg == "质疑";
        string play = LiarPlayKeyword(arg, true);
        if (!doubt && play == null)
        {
            ev.ReplyText = "发「" + cmd + " 规则」查看玩法。";
            return null;
        }
        if (room.Turn != actor) { ev.ReplyText = "还没轮到你。当前是 " + room.Turn.Label + "。"; return null; }
        LiarReveal reveal = null;
        string turnStatus = "";
        if (doubt)
        {
            if (room.Last == null) { ev.ReplyText = "本轮还没人出牌。"; return null; }
            reveal = LiarChallenge(room);
        }
        else
        {
            if (room.Last != null && room.Last.Count == 0)
            {
                ev.ReplyText = "上家已经出完，必须发「" + pf + "质疑」。";
                return null;
            }
            if (!actor.Requested)
            {
                ev.ReplyText = "请先发「" + pf + "手牌」私下看牌。";
                return null;
            }
            string digits = Regex.Replace(HalfWidth(arg.Substring(play.Length)), @"[\s,，、]", "");
            if (!Regex.IsMatch(digits, @"^[1-5]{1,3}$") || digits.Distinct().Count() != digits.Length ||
                digits.Any(d => d - '1' >= actor.Hand.Length || actor.Hand[d - '1'] == null))
            {
                ev.ReplyText = "请选 1–3 个仍在手里的不同编号。格式：「" + LiarPlayHint(pf) + "」。";
                return null;
            }
            LiarCover(room, digits.Select(d => d - '1').ToArray());
            if (room.Solo)
            {
                reveal = LiarHouse(room);
                if (reveal == null && room.Last != null && room.Last.Id == -1)
                {
                    turnStatus = room.Last.Count == 0
                        ? AssistantName + "出完最后 1 张 · 必须质疑"
                        : AssistantName + "未质疑，反手盖 1 张 · 轮到 " + room.Turn.Label;
                }
            }
        }
        room.Active = now;
        if (reveal != null)
        {
            bool final = room.Players.Count == 1;
            ev.HistoryNote = (final ? "[酒馆结束] " : "[酒馆事件] ") + reveal.PublicNote;
            if (final)
            {
                ev.HistoryNote += room.Turn.Label + " 获胜。";
                if (reveal.CoinNote != CardPending)
                    ending = !room.Solo ? CardGameResult.TavernGroup : room.Turn.Id == ev.UserId
                        ? CardGameResult.TavernWin : CardGameResult.TavernLose;
            }
        }
        return LiarBoard(ev, room, pf, turnStatus, reveal, true);
    }

    static LiarWhisper LiarPrivateHand(LiarRoom room, LiarPlayer player, string pf)
    {
        // 群桌空位保持原编号。只投影本人的手牌，绝不连带上家盖牌。
        return new LiarWhisper {
            Room = room, Round = room.Round, Player = player, Hand = player.Hand,
            View = new CardTableView {
                Theme = "liars", Title = "私人手牌",
                Subtitle = "群 " + room.Key + " · 第 " + room.Round + " 轮",
                TargetRank = room.Rank,
                LeftLabel = "本轮桌牌", LeftMeta = "★ 万能", LeftCards = new[] { room.Rank },
                RightLabel = "你的手牌", RightMeta = "余 " + player.Count + " 张 · 灯 " + player.Lights,
                RightCards = player.Hand.Select(c => c ?? "?").ToArray(), NumberRightCards = true,
                Status = player.Count == player.Hand.Length ? "本轮编号固定 · 仅自己可见" : "背面是已出的牌 · 编号不变",
                Hint = "回群：" + LiarPlayHint(pf) + " · " + pf + "质疑",
                ActionPills = new[] { "回群发 " + LiarPlayHint(pf), pf + "质疑" }
            }
        };
    }
    void LiarStartTable(LiarRoom room, LiarPlayer hostPlayer, bool solo)
    {
        room.Solo = solo;
        LiarPlayer fish = solo ? LiarSeat(room, -1, AssistantName) : null;
        LiarDeal(room, solo && liarRandom.Next(2) == 0 ? fish : hostPlayer);
    }

    void LiarDeal(LiarRoom room, LiarPlayer first)
    {
        LiarClearClaims(room);
        // A、Q、K 各六张，星牌两张。每轮重新洗牌，手牌始终保留随机顺序。
        string[] deck = Enumerable.Range(0, 20).Select(i => i < 18 ? LiarRanks[i % 3] : "★").ToArray();
        for (int i = deck.Length - 1; i > 0; i--)
        {
            int swap = liarRandom.Next(i + 1);
            string old = deck[swap]; deck[swap] = deck[i]; deck[i] = old;
        }
        room.Rank = LiarRanks[liarRandom.Next(3)];
        room.Round++;
        room.Turn = first;
        int start = 0;
        foreach (var player in room.Players)
        {
            player.Hand = deck.Skip(start).Take(5).ToArray();
            start += 5;
            player.Requested = room.Key == 0 || player.Id == -1;
            if (player.Id == -1) room.FishTruthAtDeal = player.Hand.Count(c => c == room.Rank || c == "★");
        }
        // 开局随机先手，后续轮按与多人桌相同的顺序。轮到鱼鱼先出时，无需等待玩家输入。
        if (room.Solo && first.Id == -1) LiarFishCover(room);
    }

    static void LiarClearClaims(LiarRoom room)
    {
        room.PreviousClaimCards = 0;
        room.Last = null;
        room.Down = null;
    }

    static void LiarCover(LiarRoom room, int[] positions)
    {
        // 只增加被覆盖那手的张数，不使用实际牌面来画阴影。
        if (room.Down != null) room.PreviousClaimCards += room.Down.Length;
        var actor = room.Turn;
        room.Last = actor;
        room.Down = positions.Select(i => actor.Hand[i]).ToArray();
        var remaining = actor.Hand.ToArray();
        foreach (int pos in positions) remaining[pos] = null;
        // 私聊按最新牌面连续编号；群桌保留空位。更换引用使出牌前拍下的旧快照失效。
        actor.Hand = room.Key <= 0 ? remaining.Where(c => c != null).ToArray() : remaining;
        room.Turn = room.Players[(room.Players.IndexOf(actor) + 1) % room.Players.Count];
    }

    static void LiarFishCover(LiarRoom room)
    {
        // 鱼鱼优先打一张真牌。必须先开且没真牌时才盖一张假牌。
        string[] hand = room.Turn.Hand;
        int index = Array.FindIndex(hand, c => c == room.Rank || c == "★");
        if (index < 0) index = Array.FindIndex(hand, c => c != null);
        LiarCover(room, new[] { index });
    }

    static int LiarChoose(int n, int r)
    {
        if (r < 0 || r > n) return 0;
        int ways = 1;
        for (int i = 1; i <= r; i++) ways = ways * (n - i + 1) / i;
        return ways;
    }

    static int LiarClaimWays(int ownTruth, int count)
    {
        // 20 张中有 8 张能报真，扣除自己的 5 张。从剩余 15 张任取 5，
        // 数对方能诚实出至少 count 张的组合。只作判断线索，不代表知道对方实际牌面。
        int ways = 0;
        for (int truth = count; truth <= 5; truth++)
            ways += LiarChoose(8 - ownTruth, truth) * LiarChoose(7 + ownTruth, 5 - truth);
        return ways;
    }

    static bool LiarFishDoubts(int ownTruthNow, int ownTruthAtDeal, int claimed, int remaining)
    {
        if (remaining == 0 || ownTruthNow == 0) return true;
        int sent = 5 - remaining;
        int before = LiarClaimWays(ownTruthAtDeal, sent - claimed);
        int after = LiarClaimWays(ownTruthAtDeal, sent);
        // 单张真牌更常见。夸张张数或者真牌所剩无几时，才冒险拆穿对方。
        return before == 0 || (claimed == 1 ? 4 * after < before : 20 * after < 13 * before);
    }

    LiarReveal LiarHouse(LiarRoom room)
    {
        int matching = room.Turn.Hand.Count(c => c == room.Rank || c == "★");
        // 给判断逻辑的只有自己的真牌数、公开的报牌张数、对手余牌数量。
        if (LiarFishDoubts(matching, room.FishTruthAtDeal, room.Down.Length, room.Last.Count))
            return LiarChallenge(room);
        LiarFishCover(room);
        return null;
    }

    LiarReveal LiarChallenge(LiarRoom room)
    {
        bool truth = room.Down.All(c => c == room.Rank || c == "★");
        LiarPlayer loser = truth ? room.Turn : room.Last;
        loser.Lights--;
        var reveal = new LiarReveal {
            Label = room.Last.Label,
            Rank = room.Rank,
            Claim = "报 " + room.Down.Length + " 张 " + room.Rank,
            // 换轮前记录本次公开判定，单人桌的质疑者也可能是鱼鱼。不要拼接 Faces 或手牌。
            PublicNote = room.Turn.Label + " 质疑" + (truth ? "失败" : "成功") + "，" +
                room.Last.Label + " 报的 " + room.Down.Length + " 张 " + room.Rank +
                (truth ? " 全真，" : " 有假，") + loser.Label + (loser.Lights == 0 ? " 出局。" : " 灭一灯。"),
            Faces = room.Down,
            Outcome = (truth ? "全真 · 质疑失败" : "有假 · 质疑成功") + " · " + loser.Label +
                (loser.Lights == 0 ? " 出局" : " 灭一灯")
        };
        LiarPlayer first = room.Players[(room.Players.IndexOf(loser) + 1) % room.Players.Count];
        // 揭开的牌面只在 reveal 里，不混进下一轮可质疑的牌背。
        LiarClearClaims(room);
        if (loser.Lights == 0) room.Players.Remove(loser);
        if (room.Players.Count == 1)
        {
            liarRooms.Remove(room.Key);
            room.Turn = room.Players[0];
            reveal.CoinNote = FinishCardGame(room.Ticket, room.Turn.Id);
        }
        else LiarDeal(room, first);
        return reveal;
    }

    static CardTableView LiarLobby(IncomingMessageEvent ev, LiarRoom room, string pf, string status, bool animate)
    {
        string seats = string.Join(" · ", room.Players.Select(p => p.Label));
        string join = LiarJoinCommand(room, pf);
        string start = pf + LiarTitle + " 开始";
        string fee = CardCoinOffer(room.Stake);
        ev.ReplyText = "【骗子酒馆 · 雾港候船厅】" + room.Players.Count + "/4 人\n" +
            seats + "（首位为桌主）\n" + status + "\n" + fee + (room.Paid ? " · 同意后入座，开始时才扣。" : "") +
            "\n" + join + " · " + start + "（桌主）\n" +
            "开牌后会尝试私发手牌图，没收到随时用「" + pf + "手牌」。发「" + pf + LiarTitle + " 规则」看玩法。";
        return new CardTableView {
            Theme = "liars", Title = "骗子酒馆", Subtitle = "雾港候船厅 · " + room.Players.Count + "/4 人",
            LeftLabel = "雾港牌组", LeftMeta = "★ 万能", LeftCards = new[] { "A", "Q", "K", "★" },
            RightLabel = "桌主 " + room.Players[0].Label, RightMeta = fee,
            RightCards = Enumerable.Repeat("?", room.Players.Count).ToArray(),
            Status = status, Hint = join + " · " + start + (room.Paid ? " 才扣币" : "（桌主）") +
                "\n开牌时会尝试私发手牌图。",
            Animate = animate
        };
    }

    static CardTableView LiarBoard(IncomingMessageEvent ev, LiarRoom room, string pf,
        string status, LiarReveal reveal, bool animate, string coinNote = null)
    {
        LiarPlayer next = room.Turn;
        bool final = room.Players.Count == 1;
        bool forced = room.Last != null && room.Last.Count == 0;
        // 私聊单人局只允许展示请求者自己的牌。公屏只允许桌牌、背面、已经质疑翻开的上一手。
        bool own = !final && room.Key <= 0 && ev.GroupId == 0 && next.Id == ev.UserId;
        string title = final ? next.Label + " 获胜！" : "第 " + room.Round + " 轮 · 桌牌 " + room.Rank + " · ★ 万能";
        if (!final && room.Paid && room.Ticket != null) title += " · " + room.Ticket.Hint;
        bool hasLiveClaim = !final && room.Last != null && room.Down != null;
        int liveCount = hasLiveClaim ? room.Down.Length : 0;
        int previous = hasLiveClaim ? room.PreviousClaimCards : 0;
        string label = hasLiveClaim ? room.Last.Label : "桌牌";
        string claim = hasLiveClaim ? "待质疑 " + liveCount + " 张" : "当前无待质疑牌";
        string[] cards = Enumerable.Repeat("?", liveCount).ToArray();
        if (reveal != null) status = reveal.Outcome; // 手牌真伪是上手已公开的行动结果，不用本轮牌位显示。
        if (status.Length == 0) status = forced ? "上家已出完，必须质疑" :
            room.Last == null ? "轮到 " + next.Label + " 先出牌" : "轮到 " + next.Label + " · 接牌或质疑";
        string coin = coinNote ?? (reveal == null ? "" : reveal.CoinNote) ?? "";
        string hint = final ? (coin.Length > 0 ? coin : pf + LiarTitle + " 再开一桌") :
            forced ? (own ? "" : pf + "手牌（私发） · ") + pf + "质疑 · 翻开上家的牌" :
            (own ? "" : pf + "手牌（私发） · ") + LiarPlayHint(pf) +
            (room.Last == null ? "" : " · " + pf + "质疑");
        if (!final && !string.IsNullOrEmpty(coinNote)) hint = coinNote + "\n" + hint;
        string[] lower = final ? new string[0] :
            own ? next.Hand.ToArray() : Enumerable.Repeat("?", next.Count).ToArray();
        bool qqPrivate = ev.GroupId == 0 && ev.UserId > 0;
        string result = reveal == null ? "" : "上手已翻 · " + reveal.Label + " " + reveal.Claim +
            (qqPrivate ? "" : " · 翻开 " + string.Join(" ", reveal.Faces)) + "\n";
        if (hasLiveClaim) result += label + " 声称 " + liveCount + " 张 " + room.Rank + " · " + claim + "\n";
        string summary = string.Join("  ", room.Players.Select(p => p.Label + " " + p.Lights + "灯/" + p.Count + "张"));
        ev.ReplyText = "【骗子酒馆】" + title + "\n" + result + status + "\n" + summary + "\n" +
            (final ? "" : "轮到 " + next.Label + "。\n") +
            (own && !qqPrivate ? "你的手牌：" + string.Join("  ", lower.Select((c, i) => (i + 1) + ":" + c)) + "\n" : "") +
            (!final && !hasLiveClaim ? claim + "\n" : "") +
            (previous > 0 ? "本轮较早 " + previous + " 张（不可质疑）\n" : "") + hint;
        string imageSubtitle = final ? title : "第" + room.Round + "轮 · " + room.Rank + "桌 · ★万能" +
            (room.Paid ? " · " + room.Stake + "币" : "");
        // 质疑后已当众翻开的内容只进结果条，不占当前的可质疑牌位。
        string imageStatus = reveal == null ? status : status + " · 已翻 " + string.Join(" ", reveal.Faces);
        var seats = room.Players.OrderBy(p => p.Seat).Select(p => new CardSeatInfo {
            Label = p.Label, Lights = p.Lights, MaxLights = 2, Cards = p.Count,
            Active = !final && p == next, LastActor = hasLiveClaim && p == room.Last
        }).ToArray();
        var pills = new List<string>();
        if (final)
        {
            if (coin.Length > 0) pills.Add(coin);
            else pills.Add(pf + LiarTitle + " 再开一桌");
        }
        else
        {
            if (!string.IsNullOrEmpty(coinNote)) pills.Add(coinNote);
            if (!forced) pills.Add(LiarPlayHint(pf));
            if (room.Last != null) pills.Add(pf + "质疑");
            if (!own) pills.Add(pf + "手牌");
        }
        return new CardTableView {
            Theme = "liars", Title = "骗子酒馆", Subtitle = imageSubtitle, Status = imageStatus, Hint = hint,
            TargetRank = final ? "" : room.Rank,
            LeftLabel = label, LeftMeta = claim, LeftCards = cards,
            RightLabel = (final ? "胜者 " : "轮到 ") + next.Label,
            RightMeta = final ? "余 " + next.Lights + " 灯" : "余 " + next.Count + " 张 · 灯 " + next.Lights,
            RightCards = lower, NumberRightCards = own, Animate = animate,
            PreviousClaimCards = previous,
            Seats = seats,
            RevealFaces = reveal == null ? null : reveal.Faces,
            RevealRank = reveal == null ? "" : reveal.Rank,
            RevealOutcome = reveal == null ? "" : reveal.Outcome,
            ActionPills = pills.ToArray()
        };
    }
}
