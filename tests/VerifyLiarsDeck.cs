using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using DSDream;
using DSPlugin;

// Exercises the actual shop hook with fabricated QQ messages, isolated storage,
// and a host that captures OneBot actions without opening a network connection.
internal static class VerifyLiarsDeck
{
    public class Probe : DispatchProxy
    {
        internal readonly List<string> Actions = new List<string>();
        internal readonly List<string> Payloads = new List<string>();
        internal readonly string Dir = Path.Combine(Path.GetTempPath(), "verify-whale-" + Guid.NewGuid().ToString("N"));
        internal readonly YuyuShopPlugin Shop = new YuyuShopPlugin();
        internal bool Images, Reject, RejectGroups;
        internal long RejectPrivate;
        internal Action<string,string> BeforeSend;
        internal string Prefix = "/";
        internal int OtherSends;
        long serial;

        protected override object Invoke(MethodInfo targetMethod, object[] args)
        {
            object result = null;
            switch (targetMethod.Name)
            {
                case "get_DataDir": result = Dir; break;
                case "Config":
                    string k = (string)args[0];
                    result = k == "prefix" ? Prefix : k == "enableCardImages" ? (Images ? "true" : "false") :
                        k == "diceResultDelayMs" ? "0" : k == "disabledGroups" ? "777" : (string)args[1]; break;
                case "SendRawOneBot":
                    string action = (string)args[0], payload = (string)args[1];
                    lock (Actions) { Actions.Add(action); Payloads.Add(payload); }
                    var hook = BeforeSend;
                    if (hook != null) hook(action, payload);
                    result = !Reject && !(RejectGroups && action == "send_group_msg") &&
                        !(RejectPrivate > 0 && action == "send_private_msg" &&
                            payload.Contains("\"user_id\":" + RejectPrivate + ","));
                    break;
                case "SendTo": case "SendToWithHistory": case "Reply": OtherSends++; result = false; break;
            }
            return result;
        }

        internal IncomingMessageEvent Post(long id, long group, string text, long message = 0, bool blocked = false)
        {
            var ev = new IncomingMessageEvent { GroupId = group, UserId = id, SenderName = "同名", Text = text,
                MessageId = message != 0 ? message : ++serial, QuotaBlocked = blocked };
            Shop.OnIncomingMessage(ev);
            Require(!Secret(ev.HistoryNote), "hand in history");
            Require(!Secret(ev.ReplyText), "hand in QQ reply text");
            return ev;
        }

        internal string Go(long id, long group, string action)
        {
            var ev = Post(id, group, Prefix + "骗子酒馆 " + action);
            Require(ev.Handled, "unhandled " + action);
            return ev.ReplyText ?? "";
        }
    }

    static bool Secret(string s) { return Regex.IsMatch(s ?? "", @"暗牌 · 群|你的手牌：|[1-5]:[AQK★]"); }
    static void Require(bool ok, string what) { if (!ok) throw new Exception("LiarsDeck: " + what); }
    static IncomingMessageEvent TakeImage(Probe h, long user, long group, string command)
    {
        int sends = h.Actions.Count;
        bool saved = h.Images;
        h.Images = true;
        IncomingMessageEvent ev;
        try { ev = h.Post(user, group, command); }
        finally { h.Images = saved; }
        Require(ev.HistoryNote == "", "hand delivery does not enter chat history");
        Require(ev.Handled && (group == 0 ? string.IsNullOrEmpty(ev.ReplyText) : ev.ReplyText.Contains("私聊发送手牌图")),
            "one image and no private text");
        Require(h.Actions.Count == sends + 1 && h.Actions.Last() == "send_private_msg", "hand only goes to DM");
        CheckPrivateImage(h.Payloads.Last(), user, true);
        return ev;
    }

    static void CheckPrivateImage(string json, long user, bool numbered)
    {
        var payload = new CompatJsonSerializer().Deserialize<Dictionary<string,object>>(json);
        Require(Convert.ToInt64(payload["user_id"]) == user && !payload.ContainsKey("group_id"), "wrong hand recipient");
        var segs = ((IEnumerable)payload["message"]).Cast<Dictionary<string,object>>().ToArray();
        Require(segs.Length == 1 && (string)segs[0]["type"] == "image", "hand is a single PNG, no text segment");
        string file = (string)((Dictionary<string,object>)segs[0]["data"])["file"];
        Require(file.StartsWith("base64://iVBOR", StringComparison.Ordinal), "hand must be a PNG");
        if (!numbered) return;
        using (var data = new MemoryStream(Convert.FromBase64String(file.Substring("base64://".Length))))
        using (var bitmap = new Bitmap(data))
        {
            Require(bitmap.RawFormat.Guid == ImageFormat.Png.Guid && bitmap.Width == 760, "valid rendered hand");
            int gold = Color.FromArgb(255, 255, 206, 128).ToArgb();
            // A new-round banner in the private solo board moves the lower hand down by 52 px.
            // Demand all five real badge fills on one row, with or without that panel.
            Require(new[] { 632, 684 }.Any(y => y < bitmap.Height && Enumerable.Range(0, 5).All(i =>
                bitmap.GetPixel(136 + i * 122 + 11, y).ToArgb() == gold)), "five visible number badges");
        }
    }

    static string[] TestHand(Probe h, long group, long id)
    {
        var room = GameRoom(h, group);
        var players = (IEnumerable)room.GetType().GetField("Players").GetValue(room);
        var player = players.Cast<object>().Single(p => (long)p.GetType().GetField("Id").GetValue(p) == id);
        return ((string[])player.GetType().GetField("Hand").GetValue(player)).ToArray();
    }

    static int Turn(string board)
    {
        var turn = Regex.Match(board, @"轮到 ([1-4])·");
        Require(turn.Success, "turn missing");
        return int.Parse(turn.Groups[1].Value);
    }

    static void Duel(Probe h)
    {
        const long a = 10001, b = 10002, g = 444;
        Require(!h.Post(a, g, "//骗子酒馆").Handled && !h.Post(a, g, "/骗子酒馆之外").Handled, "overbroad command");
        Require(!h.Post(a, 777, "/骗子酒馆").Handled, "disabled group");
        Require(h.Post(a, g, "/骗子酒馆", 0, true).ReplyText == null && h.Go(a, g, "状态").Contains("还没"), "paused start");
        Require(h.Go(a, g, "").Contains("1/4") && h.Go(a, g, "开始").Contains("还差"), "lobby");
        Require(h.Go(b, g, "加入").Contains("2/4") && h.Go(b, g, "开始").Contains("桌主"), "host binding");
        Require(h.Go(a, g, "单人").Contains("不能") && Turn(h.Go(a, g, "开始")) == 1, "solo takeover");
        Require(h.Go(a, g, "出牌 134").Contains("先发") && h.Go(a, g, "质疑").Contains("没人"), "initial turn");
        h.Images = true;
        Require(!Secret(h.Go(a, g, "手牌 " + g)) && !Secret(h.Go(10101, 0, "手牌 " + g)) &&
            !Secret(h.Go(a, 0, "手牌 999")) && !Secret(h.Go(a, 0, "手牌")) && h.Actions.Count == 0, "unauthorized pull");

        h.Reject = true;
        string declined = h.Go(b, g, "手牌");
        Require(declined.Contains("未能") && declined.Contains("加bot好友") && h.Go(b, 0, "手牌 444").Contains("未能") &&
            h.Actions.Count == 2 && h.Actions.All(s => s == "send_private_msg"), "rejected image never becomes text or group traffic");
        h.Reject = false;
        h.Images = false;
        Require(h.Go(a, g, "手牌").Contains("图片回复已关闭") && h.Actions.Count == 2, "disabled images cannot leak a hand");
        TakeImage(h, a, g, "/手牌");
        TakeImage(h, a, 0, "/手牌 444");
        TakeImage(h, b, 0, "/手牌 444");
        string[] hand = TestHand(h, g, a);
        string rank = (string)GameRoom(h, g).GetType().GetField("Rank").GetValue(GameRoom(h, g));
        const string playHint = "/出牌 对应牌的数字（可一次出多张）";
        Require(h.Go(a, g, "出牌 11").Contains(playHint) && h.Go(a, g, "出牌 1234").Contains("不同编号") &&
            h.Go(b, g, "出牌 1").Contains("没轮到"), "invalid play");
        Require(h.Post(a, g, "/骗子酒馆 出牌 13", -789).ReplyText.Contains("声称 2 张") &&
            h.Post(a, g, "/出 13", -789).ReplyText == null, "duplicate delivery across command spellings");
        Require(Turn(h.Go(b, g, "出 1")) == 1 && h.Go(a, g, "出 1").Contains("不同编号"), "used slot");
        Require(h.Go(a, g, "出 2 4 5").Contains("必须质疑") && h.Go(b, g, "出 2").Contains("必须"), "last play");
        string board = h.Go(b, g, "质疑");
        var ranks = new[] { 2, 4, 5 }.Select(i => hand[i - 1]).ToArray();
        bool trueClaim = ranks.All(c => c == rank || c == "★");
        Require(board.Contains("翻开 " + string.Join(" ", ranks)) && board.Contains(trueClaim ? "质疑失败" : "质疑成功"), "truth");
        for (int i = 0; i < 2 && !board.Contains("获胜"); i++)
        {
            int first = Turn(board);
            Require(h.Go(10000 + first, g, "出 1").Contains("先发"), "stale hand");
            TakeImage(h, 10000 + first, 0, "/手牌 444");
            int next = Turn(h.Go(10000 + first, g, "出 1"));
            board = h.Go(10000 + next, g, "质疑");
        }
        Require(board.Contains("获胜") && !Secret(h.Go(b, 0, "手牌 444")), "finish and cleanup");
    }

    static void Rooms(Probe h)
    {
        h.Go(10101, 500, "");
        for (int i = 2; i <= 4; i++) Require(h.Go(10100 + i, 500, "加入").Contains(i + "/4"), "seat");
        Require(h.Go(10105, 500, "加入").Contains("满座"), "capacity");
        h.Go(10101, 500, "退出");
        Require(Turn(h.Go(10102, 500, "开始")) == 2, "host succession");
        h.Go(10102, 501, "单人");
        TakeImage(h, 10102, 0, "/手牌 500");
        string imageFrom500 = h.Payloads.Last();
        TakeImage(h, 10102, 0, "/手牌 501");
        Require(h.Payloads.Last() != imageFrom500, "same player, two separately keyed rooms");
        Require(h.Go(10102, 500, "退出").Contains("重新发牌") && !Secret(h.Go(10102, 0, "手牌 500")), "departed player");
        var rooms = (IDictionary)typeof(YuyuShopPlugin).GetField("liarRooms", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(h.Shop);
        object room = rooms[501L];
        room.GetType().GetField("Active").SetValue(room, DateTime.UtcNow.AddMinutes(-11));
        Require(!Secret(h.Go(10102, 0, "手牌 501")) && h.Go(10103, 500, "状态").Contains("桌牌"), "idle scope");
        h.Prefix = "#";
        Require(h.Go(10103, 500, "规则").Contains("#骗子酒馆") && h.Go(10103, 500, "退出").Contains("结束"),
            "custom prefix");
        h.Prefix = "/";
    }

    static IncomingMessageEvent Short(Probe h, long uid, long group, string raw, long message = 0)
    {
        var ev = h.Post(uid, group, raw, message);
        Require(ev.Handled, "valid shortcut " + raw);
        return ev;
    }

    static void Shortcuts(Probe h)
    {
        const long group = 625, a = 16001, b = 16002, other = 16003;
        string[] inactive = { "/加入", "/手牌", "/质疑", "/出 13", "/出牌 134", "/手牌 625", "/出门",
            "/出牌教程", "//出 13", "//出牌 134" };
        foreach (string cmd in inactive) Require(!h.Post(a, group, cmd).Handled, "stray alias " + cmd);
        Require(!h.Post(a, 0, "/手牌 625").Handled, "no private membership");

        Require(h.Go(a, group, "").Contains("/加入"), "room displays short join");
        Require(!h.Post(a, group, "/手牌").Handled && !h.Post(a, group, "/开始").Handled, "waiting scope");
        Require(Short(h, b, group, "/加入").ReplyText.Contains("2/4"), "join");
        var board = h.Go(a, group, "开始");
        Require(board.Contains("/手牌") && board.Contains("/出牌 对应牌的数字（可一次出多张）")
            && !board.Contains("/出 13") && !board.Contains("/出牌 134"), "live short hints don't teach a fixed hand");
        Require(!h.Post(other, group, "/加入").Handled && !h.Post(other, group, "/手牌").Handled &&
            !h.Post(other, 0, "/手牌 625").Handled && !h.Post(a, group, "/手牌 625").Handled &&
            !h.Post(a, group, "/手牌呢").Handled && h.Post(other, group, "/退出").ReplyText.Contains("不在本桌") &&
            !h.Post(a, group, "/出门").Handled && !h.Post(a, group, "//手牌").Handled, "alias scope");
        Require(Short(h, b, group, "/出 1").ReplyText.Contains("没轮到"), "short cannot skip");
        int sends = h.Actions.Count;
        var paused = h.Post(a, group, "/手牌", 0, true);
        Require(paused.Handled && paused.ReplyText == null && h.Actions.Count == sends, "paused alias");
        Require(TakeImage(h, a, group, "/手牌").ReplyText.Contains("/手牌 625") && h.Actions.Count == sends + 1,
            "request in a group sends private image only");
        Require(!h.Post(b, 0, "/手牌").Handled, "group hand address remains explicit");
        TakeImage(h, b, 0, "/手牌 625");

        long lastAction = 0, lastActor = 0;
        for (int i = 0; i < 3; i++)
        {
            long first = Turn(board) == 1 ? a : b;
            TakeImage(h, first, 0, "/手牌 625");
            lastActor = first == a ? b : a;
            Require(Short(h, first, group, i == 0 ? "/出牌 134" : i == 1 ? "/出牌134" : "/出牌 １３４").ReplyText.Contains("声称 3 张"),
                "short cover three chosen slots, spaced, compact and full-width");
            lastAction = -900 - i;
            board = Short(h, lastActor, group, "/质疑", lastAction).ReplyText;
            if (board.Contains("获胜")) break;
        }
        Require(board.Contains("获胜") && !h.Post(a, 0, "/手牌 625").Handled &&
            !h.Post(a, group, "/质疑").Handled, "finished scope");
        Require(Short(h, lastActor, group, "/质疑", lastAction).ReplyText == null, "terminal replay absorbed");

        h.Prefix = "#";
        TakeImage(h, other, 0, "#骗子酒馆 单人");
        TakeImage(h, other, 0, "#手牌");
        Require(!h.Post(other, 0, "/手牌").Handled, "private solo and configured prefix");
        string gate = h.Go(other, 0, "规则");
        Require(gate.Contains("#出牌 对应牌的数字（可一次出多张）") && !gate.Contains("#出 13") &&
            gate.Contains("#加入") && gate.Contains("#手牌 群号"), "prefixed help");
        h.Go(other, 0, "退出");
        h.Prefix = "/";

        h.Go(a, group, "");
        var rooms = (IDictionary)typeof(YuyuShopPlugin).GetField("liarRooms", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(h.Shop);
        object room = rooms[group];
        room.GetType().GetField("Active").SetValue(room, DateTime.UtcNow.AddMinutes(-11));
        Require(!h.Post(b, group, "/加入").Handled, "expired room does not consume a shortcut");
    }


    static long Coins(Probe h, long id)
    {
        var data = new CompatJsonSerializer().Deserialize<Dictionary<string,object>>(
            File.ReadAllText(Path.Combine(h.Dir, "ledger.json")));
        var users = ((IEnumerable)data["Users"]).Cast<Dictionary<string,object>>();
        var user = users.FirstOrDefault(u => (string)u["Id"] == id.ToString());
        return user == null ? 0 : Convert.ToInt64(user["Coins"]);
    }

    static object GameRoom(Probe h, long group)
    {
        var rooms = (IDictionary)typeof(YuyuShopPlugin).GetField("liarRooms", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(h.Shop);
        return rooms[group];
    }

    static void PaidTables(Probe h)
    {
        const long a = 17001, b = 17002, c = 17003, g = 670;
        Require(h.Post(a, g, "/签到").Handled, "isolated test funds");
        long origA = Coins(h, a);
        Require(origA >= 4 && h.Go(a, g, "").Contains("免费"), "bare table free");
        Require(h.Go(a, g, "下注").Contains("不能") && h.Go(a, g, "单人 下注").Contains("未扣币"), "no switch after free open");
        Require(Short(h, b, g, "/加入 下注").ReplyText.Contains("免费") && Coins(h, a) == origA, "paid opt-in cannot change free table");
        h.Go(a, g, "退出");

        Require(h.Go(a, g, "下注").Contains("每人4鱼鱼币"), "price disclosed");
        Require(Short(h, b, g, "/加入").ReplyText.Contains("/加入 下注") && h.Go(a, g, "状态").Contains("1/4"), "explicit guest consent");
        Require(Short(h, b, g, "/加入  下注").ReplyText.Contains("2/4") && Coins(h, a) == origA && Coins(h, b) == 0, "lobby never debits");
        Require(h.Go(b, g, "开始").Contains("桌主") && h.Go(a, g, "开始").Contains("未扣币") && Coins(h, a) == origA,
            "all funds checked before debit");
        Require(h.Post(b, g, "/签到").Handled, "second test wallet");
        long origB = Coins(h, b);
        Require(Turn(h.Go(a, g, "开始")) == 1 && Coins(h, a) == origA - 4 && Coins(h, b) == origB - 4, "atomic entry");
        var firstExit = h.Post(b, g, "/骗子酒馆 退出", -502);
        Require(firstExit.ReplyText.Contains("赢家净+2") && firstExit.ReplyText.Contains("退回2鱼鱼币") &&
            Coins(h, a) == origA + 2 && Coins(h, b) == origB - 2, "resign returns half and leaves remainder for winner");
        Require(h.Post(b, g, "/骗子酒馆 退出", -502).ReplyText == null && Coins(h, a) == origA + 2, "no duplicate payout");

        h.Go(a, g, "下注");
        h.Go(b, g, "加入 下注");
        h.Go(a, g, "开始");
        object room = GameRoom(h, g);
        room.GetType().GetField("Active").SetValue(room, DateTime.UtcNow.AddMinutes(-11));
        h.Shop.OnTick(DateTime.UtcNow);
        Require(GameRoom(h, g) == null && Coins(h, a) == origA - 2 && Coins(h, b) == origB + 2 &&
            h.Go(a, g, "状态").Contains("奖池8币"), "two players: waiting opponent gets the pot, idle seat gets nothing");

        h.Post(c, 0, "/签到");
        long origC = Coins(h, c);
        Require(h.Go(c, 0, "下注").Contains("群桌") && h.Go(c, 0, "单人 下注").Contains("免费") && Coins(h, c) == origC,
            "solo cannot bet or mint coins");
        TakeImage(h, c, 0, "/骗子酒馆 单人");
        Require(h.Go(c, 0, "退出").Contains("免费练习") && Coins(h, c) == origC,
            "the solo table and its resignation remain available without a debit");

        if (Environment.OSVersion.Platform == PlatformID.Win32NT)
            PendingSettlement(h, a, b, g, origA - 2, origB + 2);
    }

    static void VariableStakeTables(Probe h)
    {
        const long a = 18001, b = 18002, c = 18003, d = 18004, group = 671;
        string file = Path.Combine(h.Dir, "ledger.json");
        string before = File.ReadAllText(file);
        foreach (var bad in new[] { "下注3", "下注41", "下注0", "下注40.0", "下注-4", "下注4 0", "下注＋40" })
            Require(h.Go(a, group, bad).Contains("4～40") && GameRoom(h, group) == null
                && File.ReadAllText(file) == before, "invalid stake leaves no room or debit");
        Require(h.Go(a, group, "下注４０").Contains("每人40鱼鱼币"), "full-width 40 in the lobby");
        Require(h.Go(a, group, "下注29").Contains("不能改价") && h.Go(a, group, "单人").Contains("不能把付费桌") &&
            h.Go(a, group, "状态").Contains("每人40鱼鱼币"), "the agreed stake cannot change during lobby setup");
        foreach (var mismatch in new[] { "/加入", "/加入 下注", "/加入 下注４", "/加入 下注29" })
            Require(Short(h, b, group, mismatch).ReplyText.Contains("/加入 下注40")
                && h.Go(a, group, "状态").Contains("1/4"), "40 requires explicit 40 consent");
        Require(Short(h, b, group, "/加入 下注４１").ReplyText.Contains("4～40"), "malformed opt-in is not consent");
        Require(Short(h, b, group, "/加入 下注 ４０").ReplyText.Contains("2/4") &&
            h.Go(a, group, "开始").Contains("未扣币") && File.ReadAllText(file) == before, "funds checked once for the entire table");
        h.Go(b, group, "退出");
        Require(h.Go(c, group, "加入 下注40").Contains("2/4") &&
            Short(h, d, group, "/加入　下注４０").ReplyText.Contains("3/4") && File.ReadAllText(file) == before,
            "matching consent does not debit in the lobby");
        Require(h.Go(a, group, "开始").Contains("每人40鱼鱼币") && Coins(h, a) == 160
            && Coins(h, c) == 160 && Coins(h, d) == 160, "atomic 40 from each seat at start");
        h.Go(c, group, "退出");
        Require(h.Go(d, group, "退出").Contains("赢家净+40") && Coins(h, a) == 240
            && Coins(h, c) == 180 && Coins(h, d) == 180, "three-seat 40 room pays 80 after half-refunds");
        h.Go(a, group, "下注17");
        h.Go(c, group, "加入 下注17");
        h.Go(a, group, "开始");
        Require(Coins(h, a) == 223 && Coins(h, c) == 163, "non-round amount 17");
        h.Shop.OnTick(DateTime.UtcNow.AddMinutes(11));
        Require(GameRoom(h, group) == null && Coins(h, a) == 223 && Coins(h, c) == 197 &&
            h.Go(a, group, "状态").Contains("奖池34币"), "timeout distributes the exact 34-coin pot");

        Require(h.Go(d, 0, "下注40").Contains("群桌") && h.Go(d, 0, "单人　下注４０").Contains("未扣币") &&
            h.Go(d, group, "单人 下注40").Contains("未扣币") &&
            GameRoom(h, -d) == null && GameRoom(h, group) == null && Coins(h, d) == 180,
            "solo 40 is refused in private or group without charging");
        TakeImage(h, d, 0, "/骗子酒馆 单人");
        Require(Coins(h, d) == 180, "free practice is the alternative");
        h.Go(d, 0, "退出");
    }

    static FieldInfo RoomClock(object room) { return room.GetType().GetField("Active"); }

    static void TimeoutClocks(Probe h)
    {
        const long a = 19001, b = 19002, c = 19003, d = 19004, g = 676;
        int sends = h.Actions.Count;

        h.Go(a, g, "下注11");
        object lobby = GameRoom(h, g);
        DateTime old = DateTime.UtcNow.AddMinutes(-9);
        RoomClock(lobby).SetValue(lobby, old);
        h.Go(b, g, "加入 下注12");
        h.Go(a, g, "状态");
        Require((DateTime)RoomClock(lobby).GetValue(lobby) == old, "bad join and status cannot refresh lobby clock");
        h.Go(b, g, "加入 下注11");
        DateTime joined = (DateTime)RoomClock(lobby).GetValue(lobby);
        h.Go(b, g, "退出");
        Require(joined > old && (DateTime)RoomClock(lobby).GetValue(lobby) == joined, "only the actual new arrival refreshes the lobby");
        h.Shop.OnTick(joined.AddMinutes(10).AddTicks(-1));
        Require(GameRoom(h, g) != null, "lobby survives one tick before deadline");
        h.Shop.OnTick(joined.AddMinutes(10));
        Require(GameRoom(h, g) == null && Coins(h, a) == 200 && Coins(h, b) == 200 &&
            h.Go(a, g, "状态").Contains("未扣币") && h.Actions.Count == sends, "lobby auto-closes exactly on deadline without sending");

        h.Go(a, g, "下注11");
        foreach (long guest in new[] { b, c, d }) h.Go(guest, g, "加入 下注11");
        h.Go(a, g, "开始");
        var room = GameRoom(h, g);
        DateTime turn = DateTime.UtcNow.AddMinutes(-9);
        RoomClock(room).SetValue(room, turn);
        TakeImage(h, a, g, "/手牌");
        h.Go(d, g, "状态");
        h.Go(a, g, "质疑");
        h.Go(b, g, "出牌 1");
        Require((DateTime)RoomClock(room).GetValue(room) == turn, "hand, status and invalid turns don't postpone the action clock");
        Require(Short(h, a, g, "/出牌 1").ReplyText.Contains("声称 1 张") &&
            (DateTime)RoomClock(room).GetValue(room) > turn, "a legal play advances the clock for the next seat");
        RoomClock(room).SetValue(room, turn); // 轮到 2 号。
        sends = h.Actions.Count;
        h.Shop.OnTick(turn.AddMinutes(10).AddTicks(-1));
        Require(GameRoom(h, g) != null, "paid table survives until exactly ten minutes");
        Parallel.Invoke(() => h.Shop.OnTick(turn.AddMinutes(10)), () => h.Shop.OnTick(turn.AddMinutes(10)));
        string settled = h.Go(a, g, "状态");
        Require(GameRoom(h, g) == null && settled.Contains("2号位满10分钟") &&
            settled.Contains("奖池44币") && settled.Contains("座次靠前2位各多1币") && !settled.Contains("1900"),
            "rounding and which public seat timed out are disclosed on demand");
        Require(Coins(h, a) == 204 && Coins(h, b) == 189 && Coins(h, c) == 204 && Coins(h, d) == 203 &&
            h.Actions.Count == sends, "44 means 15+15+14 to seats 1,3,4 exactly once, no unsolicited traffic");

        h.Go(a, g, "下注9");
        h.Go(b, g, "加入 下注9");
        h.Go(c, g, "加入 下注9");
        h.Go(a, g, "开始");
        room = GameRoom(h, g);
        RoomClock(room).SetValue(room, turn);
        h.Go(c, g, "退出");
        Require((DateTime)RoomClock(room).GetValue(room) == turn, "a non-active quitter can't renew the active player's clock");
        if (Environment.OSVersion.Platform == PlatformID.Win32NT)
        {
            string ledger = Path.Combine(h.Dir, "ledger.json");
            string before = File.ReadAllText(ledger);
            using (File.Open(ledger, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                h.Shop.OnTick(turn.AddMinutes(10));
                Require(h.Go(a, g, "状态").Contains("超时时账本忙，将自动补结；以余额为准") && File.ReadAllText(ledger) == before &&
                    GameRoom(h, g) == null, "failed award pauses only accounting, not the timer");
            }
        }
        h.Shop.OnTick(turn.AddMinutes(10));
        h.Shop.OnTick(turn.AddMinutes(10));
        Require(Coins(h, a) == 195 && Coins(h, b) == 203 && Coins(h, c) == 199,
            "only the non-idle seat gets the remaining 23; leaver already got four back");

        h.Go(a, g, "");
        room = GameRoom(h, g);
        h.Go(b, g, "加入");
        h.Go(a, g, "开始");
        RoomClock(room).SetValue(room, DateTime.UtcNow.AddMinutes(-10));
        Require(h.Go(a, g, "出牌 1").Contains("桌已结束") && GameRoom(h, g) == null &&
            Coins(h, a) == 195 && Coins(h, b) == 203, "expired command is refused before heartbeat; practice cannot mint coins");

        long[] all = { a, b, c, d };
        var wallets = all.ToDictionary(id => id, id => Coins(h, id));
        h.Go(a, g, "下注7");
        foreach (var guest in new[] { b, c, d }) h.Go(guest, g, "加入 下注7");
        h.Go(a, g, "开始");
        room = GameRoom(h, g);
        string face = TestHand(h, g, a)[0];
        string rank = (string)room.GetType().GetField("Rank").GetValue(room);
        long eliminated = face == "★" || face == rank ? b : a;
        var playersField = room.GetType().GetField("Players");
        var outPlayer = ((IEnumerable)playersField.GetValue(room)).Cast<object>()
            .Single(p => (long)p.GetType().GetField("Id").GetValue(p) == eliminated);
        outPlayer.GetType().GetField("Lights").SetValue(outPlayer, 1);
        TakeImage(h, a, g, "/手牌");
        h.Go(a, g, "出牌 1");
        Require(h.Go(b, g, "质疑").Contains("出局"), "actual challenge eliminates the expected seat");
        var idle = room.GetType().GetField("Turn").GetValue(room);
        long idleId = (long)idle.GetType().GetField("Id").GetValue(idle);
        DateTime clock = (DateTime)RoomClock(room).GetValue(room);
        h.Shop.OnTick(clock.AddMinutes(10));
        Require(GameRoom(h, g) == null && all.All(id =>
            Coins(h, id) == wallets[id] - 7 + (id == eliminated || id == idleId ? 0 : 14)),
            "actual eliminated seat and idle seat can't receive a payout");
    }

    static void WithdrawalAndClose(Probe h)
    {
        const long a = 22001, b = 22002, c = 22003, d = 22004, g = 682;
        string path = Path.Combine(h.Dir, "ledger.json");
        string before = File.ReadAllText(path);
        h.Go(a, g, "");
        h.Go(b, g, "加入");
        Require(h.Post(b, g, "/结束游戏").ReplyText.Contains("只有桌主") && GameRoom(h, g) != null,
            "non-host cannot cancel a free lobby");
        Require(h.Post(a, g, "/结束游戏").ReplyText.Contains("已解散候场桌") &&
            GameRoom(h, g) == null && File.ReadAllText(path) == before, "host closes a free lobby without a wallet write");
        h.Go(a, g, "下注5");
        h.Go(b, g, "加入 下注5");
        Require(h.Post(a, g, "/结束游戏").ReplyText.Contains("没有扣") && File.ReadAllText(path) == before,
            "paid lobby cancel has no charged coins or daily attempt");
        Require(!h.Post(a, g, "/离开").Handled &&
            !(h.Post(a, g, "/结束游戏").ReplyText ?? "").Contains("解散候场桌"),
            "unscoped commands do not get claimed by the tavern");

        h.Go(a, g, "下注5");
        var users = new[] { a, b, c, d };
        foreach (var id in users.Skip(1)) h.Go(id, g, "加入 下注5");
        h.Go(a, g, "开始");
        Require(h.Post(a, g, "/结束游戏").ReplyText.Contains("不能整桌取消") &&
            h.Post(d, g, "/结束游戏").ReplyText.Contains("不能整桌取消") && users.All(id => Coins(h, id) == 195),
            "even the host cannot cancel a started table");
        object room = GameRoom(h, g);
        before = File.ReadAllText(path);
        if (Environment.OSVersion.Platform == PlatformID.Win32NT)
        {
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                Require(h.Post(b, g, "/离开", -988).ReplyText.Contains("未离席、未退款") &&
                    File.ReadAllText(path) == before && TestHand(h, g, b).Length == 5 && FieldInt(room, "Round") == 1,
                    "failed write does not remove/redeal or refund the seat");
            Require(h.Post(b, g, "/离开", -988).ReplyText == null && Coins(h, b) == 195,
                "same failed input is not retried behind the user's back");
        }
        Require(h.Post(b, g, "/离开", -989).ReplyText.Contains("退回2鱼鱼币") &&
            Coins(h, b) == 197 && FieldInt(room, "Round") == 2,
            "odd stake refunds floor(5/2) and the remaining seats get new hands");
        Require(h.Post(b, g, "/离开", -989).ReplyText == null &&
            h.Post(b, g, "/退出").ReplyText.Contains("不在本桌") && Coins(h, b) == 197,
            "only one credit across replay and legacy alias");
        TakeImage(h, a, g, "/手牌");
        string rank = (string)room.GetType().GetField("Rank").GetValue(room);
        string face = TestHand(h, g, a)[0];
        long eliminated = face == rank || face == "★" ? c : a;
        var playersField = room.GetType().GetField("Players");
        object outPlayer = ((IEnumerable)playersField.GetValue(room)).Cast<object>()
            .Single(p => (long)p.GetType().GetField("Id").GetValue(p) == eliminated);
        outPlayer.GetType().GetField("Lights").SetValue(outPlayer, 1);
        h.Go(a, g, "出牌 1");
        Require(h.Go(c, g, "质疑").Contains("出局") &&
            h.Post(eliminated, g, "/离开").ReplyText.Contains("已经出局") && Coins(h, eliminated) == 195,
            "a genuine elimination does not qualify for a later half-refund");
        long winner = eliminated == a ? c : a;
        Require(h.Post(d, g, "/退出").ReplyText.Contains("实收16币") && GameRoom(h, g) == null &&
            Coins(h, winner) == 211 && Coins(h, d) == 197 && Coins(h, b) == 197 && Coins(h, eliminated) == 195,
            "after two withdrawals and an elimination, winner receives 4*5 - 2*2; eliminated stake stayed in the pot");
        Require(!h.Post(winner, g, "/离开").Handled && Coins(h, winner) == 211,
            "a late last-seat message cannot pay a new refund after the terminal result");
    }

    static void PendingSettlement(Probe h, long a, long b, long group, long beforeA, long beforeB)
    {
        h.Go(a, group, "下注");
        h.Go(b, group, "加入 下注");
        h.Go(a, group, "开始");
        object room = GameRoom(h, group);
        foreach (var player in (IEnumerable)room.GetType().GetField("Players").GetValue(room))
            player.GetType().GetField("Lights").SetValue(player, 1);
        TakeImage(h, a, 0, "/手牌 " + group);
        string rank = (string)room.GetType().GetField("Rank").GetValue(room);
        string card = TestHand(h, group, a)[0];
        bool aWins = card == rank || card == "★";
        Short(h, a, group, "/出 1");
        // 模拟文件占用，仅阻止对测试账本的替换，允许旧账本回读。
        using (File.Open(Path.Combine(h.Dir, "ledger.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var end = Short(h, b, group, "/质疑", -512);
            Require(end.ReplyText.Contains("获胜") && end.ReplyText.Contains("待补结") &&
                !end.ReplyText.Contains("净+") && !end.HistoryNote.Contains("点评"), "freeze outcome and defer commentary while write pending");
            Require(GameRoom(h, group) == null && Coins(h, a) == beforeA - 4 && Coins(h, b) == beforeB - 4 &&
                !h.Post(a, group, "/出 1").Handled, "failed write keeps escrow, not the hand");
            Require(h.Post(a, group + 1, "/二十一点 下注4").ReplyText.Contains("补结"), "pending blocks new stakes in either game");
        }
        h.Shop.OnTick(DateTime.UtcNow);
        Require(Coins(h, a) == beforeA + (aWins ? 4 : -4) && Coins(h, b) == beforeB + (aWins ? -4 : 4), "retry the same winner");
        Require(Short(h, b, group, "/质疑", -512).ReplyText == null, "no paid result replay");
    }


    static string[] PrivatePacketsSince(Probe h, int before)
    {
        lock (h.Actions)
            return Enumerable.Range(before, h.Actions.Count - before)
                .Where(i => h.Actions[i] == "send_private_msg").Select(i => h.Payloads[i]).ToArray();
    }

    static void CheckFanout(Probe h, int before, params long[] users)
    {
        var packets = PrivatePacketsSince(h, before);
        Require(packets.Length == users.Length, "exactly one PNG per included seat; never auto-send to outsiders");
        for (int i = 0; i < users.Length; i++) CheckPrivateImage(packets[i], users[i], true);
    }

    static int FieldInt(object obj, string field)
    {
        return (int)obj.GetType().GetField(field).GetValue(obj);
    }

    static void AutomaticDealerAndClaims(Probe h)
    {
        const long g = 678, a = 21001, b = 21002, c = 21003;
        h.Images = true;
        h.RejectGroups = true; // Exercise fallback wording while still accepting private PNGs.
        h.RejectPrivate = b;
        h.Go(a, g, "开桌"); h.Go(b, g, "加入"); h.Go(c, g, "加入");
        int before = h.Actions.Count;
        var start = h.Post(a, g, "/骗子酒馆 开始", -9251);
        CheckFanout(h, before, a, b, c);
        Require(Regex.Matches(start.ReplyText, "已尝试私发手牌").Count == 1 &&
            start.ReplyText.StartsWith("第 1 轮开始！已尝试私发手牌", StringComparison.Ordinal) &&
            start.ReplyText.Contains("没收到可发「/手牌」补取") &&
            !start.ReplyText.Contains("手牌已私发") && !start.ReplyText.Contains("21002"),
            "partial admission uses cautious top notice once, with no private recipient info");
        before = h.Actions.Count;
        h.Post(a, g, "/骗子酒馆 开始", -9251);
        h.Go(a, g, "开始");
        h.Go(9988, g, "状态");
        CheckFanout(h, before);

        var room = GameRoom(h, g);
        string rank = (string)room.GetType().GetField("Rank").GetValue(room);
        string playA = h.Go(a, g, "出牌 13");
        Require(playA.Contains("待质疑 2 张") && !playA.Contains("轮开始") && !playA.Contains("本轮较早") && !playA.Contains("全桌声称"),
            "first live allegation is just the two newest cards");
        Require(h.Go(b, g, "出牌 1").Contains("请先发"), "failed private delivery does not unlock a hand");
        CheckFanout(h, before);
        h.RejectPrivate = 0;
        TakeImage(h, b, g, "/手牌");
        var handB = TestHand(h, g, b);
        int trueB = new[] { handB[1], handB[3] }.Count(face => face == rank || face == "★");
        string playB = h.Go(b, g, "出牌 24");
        Require(FieldInt(room, "PreviousClaimCards") == 2 && playB.Contains("待质疑 2 张") &&
            playB.Contains("本轮较早 2 张（不可质疑）") && !playB.Contains("全桌声称") &&
            !playB.Contains("翻开 " + handB[1]), "skipped claims are same-round shadows, not counts of ranks or truth");

        long loser = trueB == 2 ? c : b;
        object outPlayer = ((IEnumerable)room.GetType().GetField("Players").GetValue(room)).Cast<object>()
            .Single(p => (long)p.GetType().GetField("Id").GetValue(p) == loser);
        outPlayer.GetType().GetField("Lights").SetValue(outPlayer, 1);
        before = h.Actions.Count;
        string next = h.Go(c, g, "质疑");
        CheckFanout(h, before, a, loser == b ? c : b);
        Require(next.Contains("出局") && next.StartsWith("第 2 轮开始！手牌已私发，去 QQ 私聊看", StringComparison.Ordinal) &&
            next.Contains("没收到可发「/手牌」补取") && next.Contains("上手已翻") && next.Contains("当前无待质疑牌") &&
            !next.Contains("本轮较早") && !next.Contains("全桌声称") && FieldInt(room, "PreviousClaimCards") == 0 &&
            FieldInt(room, "Round") == 2, "accepted sends use the clear top notice; next round clears old shadows");
        before = h.Actions.Count;
        string terminal = h.Go(a, g, "退出");
        Require(GameRoom(h, g) == null && !terminal.Contains("轮开始"), "closed terminal board never starts a new round");
        CheckFanout(h, before);

        const long g2 = 679;
        h.Go(a, g2, "开桌"); h.Go(b, g2, "加入"); h.Go(c, g2, "加入");
        h.Go(a, g2, "开始");
        h.Go(a, g2, "出牌 134");
        before = h.Actions.Count;
        string leave = h.Go(c, g2, "退出");
        CheckFanout(h, before, a, b);
        Require(leave.Contains("重新发牌") && leave.Contains("当前无待质疑牌") && !leave.Contains("本轮较早"),
            "reshuffle from departure clears the previous round as well");
        h.Go(a, g2, "退出");

        const long g3 = 680;
        h.Go(a, g3, "开桌"); h.Go(b, g3, "加入");
        h.Reject = true;
        string fail = h.Go(a, g3, "开始");
        h.Reject = false;
        Require(fail.StartsWith("第 1 轮开始！手牌图暂未发出", StringComparison.Ordinal) && fail.Contains("没收到可发「/手牌」补取") &&
            !fail.Contains("手牌已私发"), "all rejected sends never sound successful");
        TakeImage(h, a, g3, "/手牌");
        h.Go(a, g3, "退出");
        h.Images = false;
        h.RejectGroups = false;
    }

    static void NoStaleFanout(Probe h)
    {
        const long g = 681, a = 21501, b = 21502;
        h.Go(a, g, "开桌");
        h.Go(b, g, "加入");
        h.Images = true;
        using (var sending = new ManualResetEventSlim(false))
        using (var resume = new ManualResetEventSlim(false))
        {
            h.BeforeSend = (action, json) => {
                if (action != "send_private_msg" || !json.Contains("\"user_id\":" + a + ",")) return;
                sending.Set();
                if (!resume.Wait(TimeSpan.FromSeconds(15))) throw new Exception("fixture stalled");
            };
            int before = h.Actions.Count;
            var start = Task.Factory.StartNew(() => h.Post(a, g, "/骗子酒馆 开始"));
            try
            {
                Require(sending.Wait(TimeSpan.FromSeconds(15)), "fake OneBot received the first hand");
                var exit = Task.Factory.StartNew(() => h.Post(b, g, "/骗子酒馆 退出"));
                Require(exit.Wait(TimeSpan.FromSeconds(7)) && GameRoom(h, g) == null,
                    "slow outbound calls do not hold the game lock or block another legal action");
            }
            finally { resume.Set(); }
            Require(start.Wait(TimeSpan.FromSeconds(10)) && string.IsNullOrWhiteSpace(start.Result.ReplyText),
                "stale fanout has no extra group notice");
            CheckFanout(h, before, a);
            h.BeforeSend = null;
        }
        h.Images = false;
    }

    static void Solo(Probe h)
    {
        const long me = 15001;
        TakeImage(h, me, 0, "/骗子酒馆");
        TakeImage(h, me, 0, "/手牌");
        int before = h.Actions.Count;
        Require(h.Go(15002, 0, "手牌").Length > 0 && h.Actions.Count == before, "private scope");
        h.Images = true;
        h.Reject = true;
        Require(h.Go(me, 0, "手牌").Contains("手牌图未能发出") && h.Actions.Last() == "send_private_msg", "solo request failure is text-safe");
        h.Reject = false;
        for (int i = 0; i < 10 && GameRoom(h, -me) != null; i++)
        {
            object room = GameRoom(h, -me);
            bool opponentPlayed = room.GetType().GetField("Last").GetValue(room) != null;
            int n = h.Actions.Count;
            string result = h.Go(me, 0, opponentPlayed ? "质疑" : "出牌 1");
            Require(h.Actions.Count > n && (result == "" || GameRoom(h, -me) == null),
                "solo act updates icons; terminal commentary is not a plaintext hand");
            if (GameRoom(h, -me) != null)
                Require(h.Actions.Count == n + 1 && h.Actions.Last() == "send_private_msg" &&
                    h.Payloads.Last().Contains("base64://iVBOR"), "refreshed private hand is only a PNG");
        }
        Require(GameRoom(h, -me) == null, "solo cannot finish");

        h.Actions.Clear(); h.Payloads.Clear();
        h.Images = true;
        Require(h.Go(me, 621, "单人") == "" && h.Actions.Count == 3 && h.Actions[0] == "send_private_msg" &&
            h.Actions.Skip(1).All(a => a == "send_group_msg") &&
            h.Payloads[1].Contains("base64://R0lGOD") && h.Payloads[2].Contains("base64://iVBOR") &&
            h.Payloads.Skip(1).All(p => p.Contains("\"group_id\":621")), "group solo deals only to its one human plus public animation/board");
        CheckPrivateImage(h.Payloads[0], me, true);
        h.Reject = true;
        Require(h.Go(me, 621, "状态").Contains("桌牌"), "public text fallback");
        h.Reject = false;
        Require(h.OtherSends == 0, "unexpected send path");
    }

    internal static void Run()
    {
        var proxy = DispatchProxy.Create<IPluginHostV2, Probe>();
        var h = (Probe)(object)proxy;
        try
        {
            Directory.CreateDirectory(h.Dir);
            File.WriteAllText(Path.Combine(h.Dir, "ledger.json"), "{\"Version\":1,\"UpdateGiftPaid\":true,\"Users\":[" +
                "{\"Id\":\"18001\",\"Coins\":200},{\"Id\":\"18002\",\"Coins\":39},{\"Id\":\"18003\",\"Coins\":200},{\"Id\":\"18004\",\"Coins\":200}," +
                "{\"Id\":\"19001\",\"Coins\":200},{\"Id\":\"19002\",\"Coins\":200},{\"Id\":\"19003\",\"Coins\":200},{\"Id\":\"19004\",\"Coins\":200}," +
                "{\"Id\":\"22001\",\"Coins\":200},{\"Id\":\"22002\",\"Coins\":200},{\"Id\":\"22003\",\"Coins\":200},{\"Id\":\"22004\",\"Coins\":200}]}");
            h.Shop.Init(proxy);
            Duel(h); Rooms(h); Shortcuts(h); PaidTables(h); VariableStakeTables(h); TimeoutClocks(h);
            WithdrawalAndClose(h); AutomaticDealerAndClaims(h); NoStaleFanout(h); Solo(h);
            YuyuShopPlugin.VerifyLiarSoloRates();
            YuyuShopPlugin.VerifyCurrentLiarProjection();
            YuyuShopPlugin.VerifyTavernContext();
            Console.WriteLine("[PASS] LiarsDeck: group/private routing, scoped shortcuts, true turns, terminal replay, escrow/retry, timeout, animation, fallback");
        }
        finally
        {
            h.Shop.Shutdown();
            if (Directory.Exists(h.Dir))
            {
                foreach (string file in Directory.GetFiles(h.Dir, "ledger.json*")) File.Delete(file);
                Directory.Delete(h.Dir);
            }
        }
    }
}

public partial class YuyuShopPlugin
{
    static void LiarRateCheck(bool ok, string reason)
    {
        if (!ok) throw new Exception("Liar solo balance: " + reason);
    }

    internal static void VerifyTavernContext()
    {
        var shop = new YuyuShopPlugin();
        const long g = 7654, a = 100101, b = 100102;
        long mid = 0;
        Func<long, string, string> play = (id, cmd) => {
            var ev = new IncomingMessageEvent { GroupId = g, UserId = id, SenderName = id == a ? "小明" : "小红",
                MessageId = ++mid, Text = "/骗子酒馆 " + cmd };
            LiarRateCheck(shop.HandleLiarsDeck(ev, ev.Text, "/") && ev.Handled, "handled " + cmd);
            return ev.HistoryNote;
        };
        Func<long, long, string> prompt = (group, user) => {
            var e = new PromptBuildEvent { GroupId = group, UserId = user, SystemPrompt = "原文" };
            shop.OnBeforePromptBuild(e);
            return e.SystemPrompt;
        };
        LiarRateCheck(play(a, "") == "" && play(b, "加入") == "" && prompt(g, a).Contains("等骗子酒馆开局")
            && play(a, "开始") == "" && play(b, "状态") == "" && play(a, "手牌") == "" && play(b, "出牌 1") == "",
            "lobby, deal, status, hand and invalid moves are quiet");
        var room = shop.liarRooms[g];
        room.Rank = "Q";
        room.Turn.Requested = true;
        room.Turn.Hand = new[] { "K", "★", "A", "K", "K" };
        LiarRateCheck(play(a, "出牌 13") == "", "cover adds no receipt");
        string active = prompt(g, 123456);
        LiarRateCheck(active.StartsWith("原文\n[酒馆状态]") && active.Contains("1·小明 刚盖了 2 张，自称是 Q")
            && active.Contains("轮到 2·小红") && !Regex.IsMatch(active, "K|A|★|100101|100102|13|手牌")
            && prompt(g, a) == active && prompt(g + 1, a) == "原文" && prompt(0, a) == "原文", "only public data for this table");
        string challenge = play(b, "质疑");
        LiarRateCheck(challenge == "[酒馆事件] 2·小红 质疑成功，1·小明 报的 2 张 Q 有假，1·小明 灭一灯。"
            && prompt(g, a).Contains("第 2 轮") && !prompt(g, b).Contains("刚盖"), "prior decision vs fresh deal");
        room.Rank = "A";
        room.Turn.Requested = true;
        room.Turn.Hand[0] = "★";
        LiarRateCheck(play(b, "出牌 1") == "", "second deal is quiet");
        string end = play(a, "质疑");
        LiarRateCheck(end.StartsWith("[酒馆结束] 1·小明 质疑失败，2·小红 报的 1 张 A 全真，1·小明 出局。2·小红 获胜。")
            && end.Contains("bot点评") && !end.Contains("★") && prompt(g, b) == "原文", "one final note and no stale state");
        Console.WriteLine("[PASS] Tavern: public state replaces routine receipts, correct challenge and winner, no hand data");

        var solo = new LiarRoom(0) { Key = -a, Active = DateTime.UtcNow };
        shop.liarRooms.Add(solo.Key, solo);
        shop.LiarStartTable(solo, LiarSeat(solo, a, "小明"), true);
        LiarRateCheck(prompt(0, a).Contains("[酒馆状态]") && prompt(0, b) == "原文" && prompt(g, a) == "原文",
            "private game is scoped to the owner");
        solo.Active = DateTime.UtcNow.AddMinutes(-LiarIdleMinutes - 1);
        LiarRateCheck(prompt(0, a) == "原文" && shop.liarRooms.ContainsKey(-a), "prompt neither prolongs nor settles expired tables");
        Console.WriteLine("[PASS] Tavern: private table isolation and read-only expiry");
    }

    internal static void VerifyCurrentLiarProjection()
    {
        var shop = new YuyuShopPlugin();
        var room = new LiarRoom(0) { Key = 7771 };
        var a = LiarSeat(room, 1, "小鲸");
        LiarSeat(room, 2, "路人");
        LiarSeat(room, 3, "旅人");
        var ev = new IncomingMessageEvent { GroupId = room.Key, UserId = a.Id };
        shop.LiarStartTable(room, a, false);
        var empty = LiarBoard(ev, room, "/", "", null, false);
        LiarRateCheck(empty.LeftCards.Length == 0 && empty.PreviousClaimCards == 0 &&
            empty.LeftMeta.Contains("无待质疑"), "first deal has no old or live card backs");
        LiarCover(room, new[] {0, 3});
        var first = LiarBoard(ev, room, "/", "", null, false);
        LiarRateCheck(first.LeftMeta == "待质疑 2 张" && first.LeftCards.Length == 2 &&
            first.LeftCards.All(e => e == "?") && first.PreviousClaimCards == 0, "exactly two latest opaque backs");
        LiarCover(room, new[] {0, 1, 2});
        LiarCover(room, new[] {2});
        var current = LiarBoard(ev, room, "/", "", null, false);
        LiarRateCheck(current.LeftMeta == "待质疑 1 张" && current.LeftCards.SequenceEqual(new[] {"?"}) &&
            current.PreviousClaimCards == 5, "older plays are counted separately, latest alone stays live");
        var reveal = shop.LiarChallenge(room);
        var next = LiarBoard(ev, room, "/", "", reveal, false);
        LiarRateCheck(next.LeftCards.Length == 0 && next.PreviousClaimCards == 0 &&
            next.LeftMeta.Contains("无待质疑") && ev.ReplyText.Contains("上手已翻") && current.PreviousClaimCards == 5,
            "revealed prior card is labeled separately and never in the live row");

        var solo = new LiarRoom(0) { Key = 7772, Solo = true };
        LiarSeat(solo, 4, "游人");
        var fish = LiarSeat(solo, -1, "鱼鱼");
        shop.LiarDeal(solo, fish);
        var fishOpens = LiarBoard(ev, solo, "/", "", reveal, false);
        LiarRateCheck(fishOpens.LeftCards.SequenceEqual(new[] {"?"}) && fishOpens.LeftMeta == "待质疑 1 张" &&
            fishOpens.PreviousClaimCards == 0 && fishOpens.TargetRank == solo.Rank &&
            fishOpens.Seats != null && fishOpens.Seats.Length == 2 &&
            fishOpens.RevealFaces != null && fishOpens.RevealFaces.Length > 0 &&
            fishOpens.ActionPills != null && fishOpens.ActionPills.Contains("/质疑"),
            "when fish immediately starts a new round the new claim wins the live slot with seats/reveal/pills");
    }

    internal static void VerifyLiarSoloRates()
    {
        // 只调用真发牌、真鱼鱼策略与真结算，跳过 I/O。随机种子固定便于复现。
        var shop = new YuyuShopPlugin();
        var r = new Random(20261215);
        typeof(YuyuShopPlugin).GetField("liarRandom", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(shop, r);
        const int n = 10000;
        string[] policies = { "单张真牌", "多张真牌", "同策略镜像", "总质疑", "随手出牌" };
        for (int policy = 0; policy < policies.Length; policy++)
        {
            int wins = 0, fishOpens = 0, swapToFish = 0;
            for (int i = 0; i < n; i++)
            {
                var room = new LiarRoom(0) { Key = -1 };
                var player = LiarSeat(room, 1, "玩家");
                shop.LiarStartTable(room, player, true);
                var fish = room.Players[1];
                if (room.Last == fish) fishOpens++;
                int moves = 0, round = 0, ownTruth = 0;
                while (room.Players.Count > 1)
                {
                    LiarRateCheck(room.Turn == player && ++moves <= 32, "a legal human turn follows a fish opener or choice");
                    var honest = Enumerable.Range(0, player.Hand.Length)
                        .Where(card => player.Hand[card] == room.Rank || player.Hand[card] == "★").ToArray();
                    if (room.Round != round) { round = room.Round; ownTruth = honest.Length; }
                    bool call = room.Last != null && (room.Last.Count == 0 ||
                        (policy == 4 ? r.Next(100) < 35 :
                            policy == 3 ? true :
                            policy == 2 ? LiarFishDoubts(honest.Length, ownTruth, room.Down.Length, room.Last.Count)
                                : honest.Length == 0));
                    int lights = player.Lights;
                    if (call) shop.LiarChallenge(room);
                    else
                    {
                        int[] positions;
                        if (policy == 4)
                        {
                            var legal = Enumerable.Range(0, player.Hand.Length).Where(card => player.Hand[card] != null).ToArray();
                            int count = r.Next(1, Math.Min(3, legal.Length) + 1);
                            positions = legal.OrderBy(_ => r.Next()).Take(count).ToArray();
                        }
                        else positions = honest.Length > 0 ? honest.Take(policy == 1 ? 3 : 1).ToArray() :
                            new[] { Array.FindIndex(player.Hand, card => card != null) };
                        LiarCover(room, positions);
                        shop.LiarHouse(room);
                    }
                    if (room.Round != round && room.Players.Count > 1)
                    {
                        bool newFishLead = player.Lights < lights;
                        LiarRateCheck((room.Last == fish) == newFishLead, "next opener follows the public loser");
                        if (newFishLead) swapToFish++;
                    }
                }
                if (room.Players[0] == player) wins++;
            }
            double p = wins / (double)n;
            LiarRateCheck(fishOpens > 4700 && fishOpens < 5300 && swapToFish > 0, "both seats really open");
            if (policy == 2) LiarRateCheck(p > .46 && p < .54, "mirror play has no first-seat advantage");
            Console.WriteLine("[PASS] Free liar solo " + policies[policy] + ": win=" + p.ToString("P2") +
                " fish opens=" + fishOpens + "/" + n);
        }
    }
}
