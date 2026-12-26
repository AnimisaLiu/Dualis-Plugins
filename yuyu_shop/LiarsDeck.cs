using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using DSPlugin;

public partial class YuyuShopPlugin
{
    // 雾港鲸灯桌：群桌、私聊单人桌、桌面预览互相独立。只有明示下注且开始才暂存本金。
    sealed class LiarPlayer
    {
        public long Id;
        public int Seat;
        public string Name;
        public int Lights = 2;
        public string[] Hand = new string[0];
        public bool Requested;
        public int Count { get { return Hand.Count(c => c != null); } }
        public string Label { get { return Seat + "·" + Name; } }
    }

    sealed class LiarRoom
    {
        // 正数为群，负数为私聊 QQ，0 仅用于本机主人。
        public long Key;
        public readonly List<LiarPlayer> Players = new List<LiarPlayer>();
        public DateTime Active;
        public bool Solo;
        public readonly int Stake; // 建桌后锁定金额，成员入座不能改价。
        public bool Paid { get { return Stake > 0; } }
        public CardTicket Ticket;
        public int Round, FishTruthAtDeal, AutoHandRound;
        // 此轮更早盖过但失去质疑资格的张数，不留牌面，也不跨轮累计。
        public int PreviousClaimCards;
        public string Rank;
        public LiarPlayer Turn, Last;
        public string[] Down;

        public LiarRoom(int stake) { Stake = stake; }
    }

    sealed class LiarReveal
    {
        public string Label, Claim, Outcome, CoinNote, Rank, PublicNote;
        public string[] Faces;
    }

    // 在锁内只做游戏状态变更和快照。私聊、绘图及发包绝不持有游戏锁。
    sealed class LiarWhisper
    {
        public LiarRoom Room;
        public int Round;
        public long Key { get { return Room.Key; } }
        public LiarPlayer Player;
        public string[] Hand;
        public CardTableView View;
    }

    sealed class LiarTimeoutReceipt
    {
        public DateTime At;
        public string Text;
    }

    // 与牌桌同锁，只保存短期公开结算摘要，不保存暗牌或 QQ。
    readonly object liarLock = new object();
    readonly Dictionary<long, LiarRoom> liarRooms = new Dictionary<long, LiarRoom>();
    readonly Dictionary<long, LiarTimeoutReceipt> liarTimeouts = new Dictionary<long, LiarTimeoutReceipt>();
    readonly Queue<string> liarMessages = new Queue<string>();
    readonly Random liarRandom = new Random(Guid.NewGuid().GetHashCode());
    static readonly string[] LiarRanks = { "A", "Q", "K" };

    const int LiarIdleMinutes = 10;
    const string LiarTitle = "骗子酒馆";
    const string LiarPlayCommand = "出牌";

    static bool LiarStartsWithToken(string line, string token)
    {
        return line.StartsWith(token, StringComparison.Ordinal) &&
            (line.Length == token.Length || char.IsWhiteSpace(line[token.Length]));
    }

    static string LiarPlayKeyword(string line, bool allowCompact = false)
    {
        if (LiarStartsWithToken(line, LiarPlayCommand)) return LiarPlayCommand;
        if (LiarStartsWithToken(line, "出")) return "出"; // 不再宣传，但保留老指令。
        if (!allowCompact || !line.StartsWith("出", StringComparison.Ordinal)) return null;
        // 完整酒馆指令过去允许直接跟数字，照旧兼容，不拿去拦普通过路消息。
        string token = line.StartsWith(LiarPlayCommand, StringComparison.Ordinal) ? LiarPlayCommand : "出";
        if (line.Length <= token.Length) return null;
        char next = line[token.Length];
        return (next >= '0' && next <= '9') || (next >= '０' && next <= '９') ? token : null;
    }

    static string LiarPlayHint(string pf)
    {
        return pf + LiarPlayCommand + " 对应牌的数字（可一次出多张）";
    }

    static bool LiarJoin(string line)
    {
        return line == "加入" || line.StartsWith("加入 下注", StringComparison.Ordinal);
    }

    static bool LiarLeave(string line)
    {
        return line == "离开" || line == "退出"; // 保留旧命令兼容。
    }

    static string LiarJoinCommand(LiarRoom room, string pf)
    {
        return pf + (room.Paid ? "加入 下注" + room.Stake : "加入");
    }

    static bool LiarHandled(IncomingMessageEvent ev, string reply = null)
    {
        ev.Handled = true;
        ev.HistoryNote = "";
        ev.ReplyText = reply;
        return true;
    }

    // 与牌桌使用同一个会话键。只投影当前公开信息，不查找该玩家在其他群的牌桌。
    string LiarPromptState(PromptBuildEvent ev)
    {
        long key = ev.GroupId > 0 ? ev.GroupId : -ev.UserId;
        lock (liarLock)
        {
            LiarRoom room;
            // 心跳才负责清桌和结算。生成上下文不续时、不触发游戏操作。
            if (!liarRooms.TryGetValue(key, out room) ||
                room.Active <= DateTime.UtcNow.AddMinutes(-LiarIdleMinutes)) return "";

            string seats = string.Join("、", room.Players.Select(p => p.Label));
            if (room.Round == 0) return "[酒馆状态] " + seats + " 正在等骗子酒馆开局。";
            string claim = room.Last == null ? "尚未出牌" :
                room.Last.Label + " 刚盖了 " + room.Down.Length + " 张，自称是 " + room.Rank;
            return "[酒馆状态] " + seats + " 正在玩骗子酒馆。第 " + room.Round +
                " 轮，桌牌 " + room.Rank + "。" + claim + "，轮到 " + room.Turn.Label + "。";
        }
    }

    bool HandleLiarsDeck(IncomingMessageEvent ev, string cmdLine, string pf)
    {
        string cmd = pf + LiarTitle;
        if (!cmdLine.StartsWith(pf, StringComparison.Ordinal)) return false;
        bool full = LiarStartsWithToken(cmdLine, cmd);
        string arg = Regex.Replace(cmdLine.Substring(full ? cmd.Length : pf.Length).Trim(), @"\s+", " ");
        if (!full && !LiarJoin(arg) && !LiarLeave(arg) && arg != "结束游戏" && arg != "质疑" && LiarPlayKeyword(arg, true) == null &&
            !LiarStartsWithToken(arg, "手牌")) return false;

        if (ev.GroupId < 0 || ev.UserId < 0 || (ev.UserId == 0 && (ev.GroupId != 0 || !ev.IsOwner)))
            return full && LiarHandled(ev, ev.QuotaBlocked ? null : "请用自己的 QQ 入座。");

        bool dm = ev.GroupId == 0 && ev.UserId > 0;
        long key = ev.GroupId > 0 ? ev.GroupId : -ev.UserId;
        // 只有明确的私聊拉取可跨桌，群里发“手牌 群号”不走这个分支。
        bool pull = arg.Length > 2 && LiarStartsWithToken(arg, "手牌");
        if (pull)
        {
            if (!dm || !long.TryParse(arg.Substring(2).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out key)
                || key <= 0 || IsGroupDisabled(key))
                return full && LiarHandled(ev, ev.QuotaBlocked ? null :
                    "请私聊" + AssistantName + "发送「" + pf + "手牌 群号」，只可查看自己的手牌。");
            arg = "手牌";
        }

        CardTableView view;
        LiarWhisper whisper;
        LiarWhisper[] autoHands = null;
        CardGameResult? ending;
        lock (liarLock)
        {
            // 已处理的短指令即使重放时牌桌已散，也不会落到其他插件或聊天模型。
            string receipt = ev.MessageId == 0 ? null : ev.GroupId + "/" + ev.UserId + "/" + ev.MessageId;
            if (receipt != null && liarMessages.Contains(receipt)) return LiarHandled(ev);

            DateTime now = DateTime.UtcNow;
            // 心跳负责自动清桌；恰好在心跳前到达的旧操作也不能越过截止时间。
            ExpireLiarRoomsLocked(now);
            if (!full)
            {
                LiarRoom current;
                if (!liarRooms.TryGetValue(key, out current))
                {
                    if (dm && (arg == "质疑" || LiarPlayKeyword(arg, true) != null))
                    {
                        var groupGame = liarRooms.Values.FirstOrDefault(r =>
                            r.Key > 0 && r.Round > 0 && r.Players.Any(p => p.Id == ev.UserId));
                        if (groupGame != null)
                            return LiarHandled(ev, ev.QuotaBlocked ? null :
                                "你正在群 " + groupGame.Key + " 玩骗子酒馆，请回到群里发送「" +
                                (arg == "质疑" ? pf + "质疑" : LiarPlayHint(pf)) + "」。");
                    }
                    return false;
                }
                if (LiarJoin(arg))
                {
                    if (ev.GroupId <= 0 || current.Round != 0) return false;
                }
                else if (!LiarLeave(arg) && arg != "结束游戏" &&
                    (current.Round == 0 || !current.Players.Any(p => p.Id == ev.UserId))) return false;
            }

            LiarHandled(ev);
            if (ev.QuotaBlocked) return true;
            if (receipt != null)
            {
                liarMessages.Enqueue(receipt);
                if (liarMessages.Count > 1024) liarMessages.Dequeue();
            }
            // 普通操作沿用 LiarHandled 的空回执，只让质疑结果和终局进入历史。
            LiarRoom roundBefore;
            int priorRound = liarRooms.TryGetValue(key, out roundBefore) ? roundBefore.Round : 0;
            view = LiarCommand(ev, pf, arg, key, now, pull, out whisper, out ending);
            LiarRoom roundAfter;
            if (view != null && liarRooms.TryGetValue(key, out roundAfter) &&
                roundAfter.Round > priorRound && roundAfter.Round > 0)
            {
                view.PrivateHandNotice = "第 " + roundAfter.Round + " 轮开始";
                if (ev.GroupId <= 0) ev.ReplyText = view.PrivateHandNotice + "！\n" + ev.ReplyText;
            }
            if (whisper == null && dm && view != null && view.NumberRightCards)
            {
                // 私聊单人刚发或更新过的手牌也只送一张编号 PNG；不走群牌桌 GIF 路径。
                LiarRoom current;
                if (liarRooms.TryGetValue(key, out current))
                {
                    var player = current.Players.Find(p => p.Id == ev.UserId);
                    if (player != null) whisper = new LiarWhisper {
                        Room = current, Round = current.Round, Player = player, Hand = player.Hand, View = view
                    };
                }
                view = null;
            }
            // 只有 LiarDeal 会推进 Round。锁内一次认领整轮，网络失败只留手动补取，不再自动重发。
            LiarRoom groupRoom;
            if (view != null && ev.GroupId > 0 && key == ev.GroupId && liarRooms.TryGetValue(key, out groupRoom) &&
                groupRoom.Round > groupRoom.AutoHandRound)
            {
                groupRoom.AutoHandRound = groupRoom.Round;
                autoHands = groupRoom.Players.Where(p => p.Id > 0 && p.Lights > 0)
                    .OrderBy(p => p.Seat).Select(p => LiarPrivateHand(groupRoom, p, pf)).ToArray();
            }
        }

        if (whisper != null)
        {
            bool queued = TrySendLiarHand(whisper);
            if (dm && queued) ev.ReplyText = null;
            else
            {
                string retry = pf + "手牌" + (whisper.Key > 0 ? " " + whisper.Key : "");
                bool images = CfgBool("enableCardImages", true);
                string note = queued ? "已尝试私聊发送手牌图。没收到？" : !images
                    ? "图片回复已关闭，手牌不发文字。开启后" : "手牌图未能发出。";
                ev.ReplyText = (string.IsNullOrWhiteSpace(ev.ReplyText) ? "" : ev.ReplyText + "\n") + note +
                    "请私聊" + AssistantName + "发送「" + retry + "」。" +
                    (ev.GroupId > 0 && images ? "打不开私聊的话，可先加" + AssistantName + "好友再试。手牌不会发群。" : "");
            }
        }
        if (autoHands != null && autoHands.Length != 0)
        {
            int queued = 0;
            foreach (var hand in autoHands)
                if (TrySendLiarHand(hand)) queued++;
            var first = autoHands[0];
            lock (liarLock)
            {
                // 慢传输不能让已经结束或换轮的旧画面再次刷到群里。
                if (!LiarRoundIsCurrentLocked(first))
                {
                    view = null;
                    ev.ReplyText = null;
                }
            }
            if (view != null)
            {
                string help = "没收到可发「" + pf + "手牌」补取。";
                // OneBot 的 true 仅说明已排队，不代表 QQ 用户已收到。
                string note = queued == autoHands.Length ? "手牌已私发，去 QQ 私聊看。"
                    : queued > 0 ? "已尝试私发手牌，去 QQ 私聊看。"
                    : "手牌图暂未发出。";
                if (queued == 0 && !CfgBool("enableCardImages", true))
                {
                    note = "图片回复已关闭。";
                    help = "开启后可发「" + pf + "手牌」补取。";
                }
                string roundStart = view.PrivateHandNotice;
                string top = queued == autoHands.Length ? "手牌已私发，去 QQ 私聊看 · 补取 " + pf + "手牌"
                    : queued > 0 ? "已尝试私发手牌 · 补取 " + pf + "手牌"
                    : "手牌未发出 · 补取 " + pf + "手牌";
                view.PrivateHandNotice = roundStart + " · " + top;
                ev.ReplyText = roundStart + "！" + note + help + "\n" + ev.ReplyText;
            }
        }
        if (view != null) ReplyCardTable(ev, view);
        if (ending.HasValue) CommentCardEnding(ev, ending.Value);
        return true;
    }

    bool LiarRoundIsCurrentLocked(LiarWhisper hand)
    {
        LiarRoom live;
        return liarRooms.TryGetValue(hand.Key, out live) && live == hand.Room && live.Round == hand.Round &&
            live.Active > DateTime.UtcNow.AddMinutes(-LiarIdleMinutes);
    }

    bool LiarHandIsCurrentLocked(LiarWhisper hand)
    {
        return LiarRoundIsCurrentLocked(hand) && hand.Room.Players.Contains(hand.Player) &&
            hand.Player.Id > 0 && hand.Player.Lights > 0 && hand.Player.Hand == hand.Hand;
    }

    bool TrySendLiarHand(LiarWhisper whisper)
    {
        // 明确绑定本人 QQ 私聊；不把 GDI 渲染、发送操作塞进游戏锁或账本锁。
        var target = new IncomingMessageEvent { GroupId = 0, UserId = whisper.Player.Id };
        if (target.UserId <= 0 || !CanSendCardImage(target) || (whisper.Key > 0 && IsGroupDisabled(whisper.Key))) return false;
        lock (liarLock) { if (!LiarHandIsCurrentLocked(whisper)) return false; }
        try
        {
            byte[] png = TableArt.Result(whisper.View);
            // 渲染期间可能已散桌、换轮或离席。临出包再检一次；已进入传输的包不能撤回。
            lock (liarLock) { if (!LiarHandIsCurrentLocked(whisper)) return false; }
            if (!SendCardBytes(target, png, false)) return false;
            lock (liarLock)
            {
                if (LiarHandIsCurrentLocked(whisper)) whisper.Player.Requested = true;
            }
            return true;
        }
        catch { return false; }
    }

    void ExpireLiarRooms(DateTime utcNow)
    {
        lock (liarLock) ExpireLiarRoomsLocked(utcNow);
    }

    void ExpireLiarRoomsLocked(DateTime utcNow)
    {
        DateTime cutoff = utcNow.AddMinutes(-LiarIdleMinutes);
        foreach (var stale in liarTimeouts.Where(p => p.Value.At <= cutoff).Select(p => p.Key).ToArray())
            liarTimeouts.Remove(stale);
        foreach (var room in liarRooms.Values.Where(r => r.Active <= cutoff).ToArray())
        {
            string text;
            if (room.Round == 0)
                text = "候场已满" + LiarIdleMinutes + "分钟没有新玩家入座，已散桌，未扣币。";
            else
            {
                string seat = room.Turn == null ? "当前行动位" : room.Turn.Seat + "号位";
                text = seat + "满" + LiarIdleMinutes + "分钟未行动，桌已结束。";
                if (room.Paid && room.Ticket != null)
                {
                    var remaining = room.Players.Where(p => p != room.Turn && p.Lights > 0 && p.Id > 0)
                        .OrderBy(p => p.Seat).ToArray();
                    string settled = FinishCardPrizeSplit(room.Ticket, remaining.Select(p => p.Id));
                    if (remaining.Length > 0)
                        text += "\n参与均分：" + string.Join("、", remaining.Select(p => p.Seat + "号位")) + "。";
                    text += "\n" + (settled == CardPending
                        ? "超时时账本忙，将自动补结；以余额为准。" : settled);
                }
                else text += "\n练习局不结算鱼鱼币。";
            }
            liarRooms.Remove(room.Key);
            if (liarTimeouts.Count >= 128 && !liarTimeouts.ContainsKey(room.Key))
                liarTimeouts.Remove(liarTimeouts.OrderBy(p => p.Value.At).First().Key);
            liarTimeouts[room.Key] = new LiarTimeoutReceipt { At = utcNow, Text = text };
        }
    }

    string LiarHow(string pf)
    {
        string cmd = pf + LiarTitle;
        return "【骗子酒馆 · 雾港鲸灯】默认免费。虚拟鱼鱼币不能提现。\n" +
            "群里发 " + cmd + " 开桌，2–4 人入座；也能私聊" + AssistantName + "单人对战。\n" +
            "仅多人群桌可以下注：发「" + cmd + " 下注40」，同伴发「" + pf + "加入 下注40」同意桌费。超过 4 币须带金额确认。\n" +
            "发「" + cmd + " 单人」免费对战" + AssistantName + "，不扣币也不发币。\n" +
            "群桌发「" + pf + "加入」入座；桌主发「" + cmd + " 开始」。候场仅桌主可用「" +
            pf + "结束游戏」关桌，开局后不能整桌取消。\n" +
            "群桌每轮自动尝试私发编号手牌图；可随时发「" + pf + "手牌」补取，或私聊「" + pf + "手牌 群号」。\n" +
            "每人 5 张。桌牌随机 A、Q 或 K；★ 万能。每次盖 1–3 张，默认全报桌牌，可以说谎。\n" +
            "发「" + LiarPlayHint(pf) + "」盖 1–3 张。群桌本轮编号固定；私聊单人按最新牌面从左编号。\n" +
            pf + "质疑：只翻上家刚出的牌。有假则上家灭一灯，全真则质疑者灭一灯。上家出完必须质疑。\n" +
            "只显示本轮：最前面是现在可质疑的盖牌，后面的阴影是更早盖过、已不能质疑的牌；重发新轮就清空。\n" +
            "开局单人桌随机先手，翻牌后重发并从输家的下一位出牌；两灯全灭出局，最后一人获胜。\n" +
            "发「" + pf + "离开」退出本人。付费局退本金的一半（向下取整），余款留在奖池；离席者不再分钱。正常出局不退。\n" +
            "候场" + LiarIdleMinutes + "分钟无人新入座会散桌；开牌后当前座位" + LiarIdleMinutes +
            "分钟未有效出牌或质疑，对局结束。看牌、查状态不续时。\n" +
            "付费桌超时：还在桌上的非挂机者均分剩余奖池，余币按座位从小到大补；无人合格只退未主动离席者本金。发「" +
            cmd + " 状态」可查看结算。\n" + CardCoinRules();
    }

    static LiarPlayer LiarSeat(LiarRoom room, long id, string nickname)
    {
        string name = Regex.Replace(nickname ?? "", @"[^\p{L}\p{Nd}]", "");
        if (name.Length == 0) name = "旅人";
        var player = new LiarPlayer {
            Id = id, Seat = Enumerable.Range(1, 4).First(n => !room.Players.Any(p => p.Seat == n)),
            Name = name.Substring(0, Math.Min(4, name.Length))
        };
        room.Players.Add(player);
        return player;
    }

}
