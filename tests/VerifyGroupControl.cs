using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using DSPlugin;

public interface ITestControlHost : IPluginHostV2, IPluginNoticeHost { }

internal static class VerifyGroupControl
{
    const long ControlAdmin = 6060606, MemoryOwner = 7070707;
    public class FakeHost : DispatchProxy
    {
        internal string Folder;
        internal readonly List<Tuple<long, string>> Queued = new List<Tuple<long, string>>();
        internal bool CanQueue = true;
        internal int ModelCalls, UnexpectedSends;
        internal string Admin = ControlAdmin.ToString(CultureInfo.InvariantCulture);
        internal string DisabledGroups = "";
        internal string Prefix = "/";

        protected override object Invoke(MethodInfo targetMethod, object[] args)
        {
            object result = null;
            switch (targetMethod.Name)
            {
                case "get_DataDir": result = Folder; break;
                case "Config":
                    string key = (string)args[0];
                    if (key == "adminQq") result = Admin;
                    else if (key == "disabledGroups") result = DisabledGroups;
                    else if (key == "prefix") result = Prefix;
                    else result = args[1];
                    break;
                case "TryQueueNotice":
                    if (CanQueue) Queued.Add(Tuple.Create((long)args[1], (string)args[0]));
                    args[2] = CanQueue ? "" : "QQ 框架未连接，公告未提交。";
                    return CanQueue;
                case "AskModel": case "AskModelEx": case "AskModelFull": case "AskModelMessages":
                    ModelCalls++; result = ""; break;
                case "Reply": case "SendTo": case "SendRawOneBot": case "SendImage": case "SendFile":
                    UnexpectedSends++; result = false; break;
            }
            return result;
        }
    }

    static void Must(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException("GroupControl: " + message);
    }

    static IncomingMessageEvent Send(GroupControlPlugin ctl, string text, long qq, long group, long msg,
        bool owner = false, bool quota = false, bool nonText = false, string session = null)
    {
        var ev = new IncomingMessageEvent
        {
            UserId = qq,
            GroupId = group,
            IsOwner = owner,
            SenderName = "主人",
            MessageId = msg,
            Text = text,
            QuotaBlocked = quota,
            NoticeHasNonText = nonText,
            NoticeSessionId = session ?? (qq == 0 ? "desktop" : "bridge-A")
        };
        ctl.OnIncomingMessage(ev);
        return ev;
    }

    public static void Run()
    {
        string folder = Path.Combine(Path.GetTempPath(), "group-control-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var host = DispatchProxy.Create<ITestControlHost, FakeHost>();
        var mock = (FakeHost)(object)host;
        mock.Folder = folder;
        var ctl = new GroupControlPlugin();
        const string command = "/notice";
        const string marker = "只在公告正文出现_7287";
        try
        {
            ctl.Init(host);
            // Help and permission scoping
            Must(!Send(ctl, "/help", ControlAdmin, 0, 101).Handled, "control plugin never hijacks /help");
            string adminHelp = Send(ctl, "/control", ControlAdmin, 0, 102).ReplyText;
            Must(adminHelp.Contains(command) && adminHelp.Contains("/silence") && !adminHelp.Contains(ControlAdmin.ToString()),
                "admin control help scope");
            Must(Send(ctl, "/control", MemoryOwner, 0, 103, true).ReplyText.Contains("管理员"),
                "memory owner rejected from QQ control help");
            string desktopHelp = Send(ctl, "/control", 0, 0, 0, true).ReplyText;
            Must(desktopHelp.Contains(command) && !desktopHelp.Contains("/silence"), "desktop help shows only /notice");

            // /silence validation and fail-closed adminQq
            foreach (var bad in new[] { "", " ", "0", "-10101", "+10101", "010101", "10101,20202", "10101abc", "1010", "123456789012" })
            {
                mock.Admin = bad;
                long sender = bad == "1010" ? 1010L : bad == "123456789012" ? 123456789012L : 10101L;
                Must(Send(ctl, "/silence", sender, 100, 1031, true).HistoryNote.Contains("没有")
                    && Send(ctl, "/control", sender, 100, 1032, true).HistoryNote.Contains("没有"),
                    "malformed adminQq fails closed: " + bad);
            }
            mock.Admin = ControlAdmin.ToString(CultureInfo.InvariantCulture);
            Must(Send(ctl, "/silence", ControlAdmin, 0, 1033).ReplyText.Contains("群里")
                && Send(ctl, "/silence 8888", ControlAdmin, 100, 1034).ReplyText.Contains("不要附加群号")
                && !Send(ctl, "//silence", ControlAdmin, 100, 1035).Handled
                && !Send(ctl, "/silenceX", ControlAdmin, 100, 1036).Handled
                && Send(ctl, "/silence", ControlAdmin, 100, 1037).ReplyText.Contains("未能暂停"),
                "silence boundaries and unsupported host fallback");
            mock.DisabledGroups = "100";
            Must(!Send(ctl, "/silence", ControlAdmin, 100, 1038).Handled, "disabled group ignores /silence");
            mock.DisabledGroups = "";

            // /notice authentication, arming, scoping, idempotence, restart replay
            Must(Send(ctl, command, ControlAdmin, 200, 104).ReplyText.Contains("不能从群聊") &&
                Send(ctl, command, MemoryOwner, 0, 105, true).ReplyText.Contains("没有权限") &&
                Send(ctl, command, 0, 0, 0).ReplyText.Contains("没有权限"),
                "desktop/owner/group authentication");
            Must(Send(ctl, command + " " + marker, ControlAdmin, 0, 106).ReplyText.Contains("单独发") &&
                !Send(ctl, "未布防的普通聊天", ControlAdmin, 0, 107).Handled,
                "inline body armed or broadcast");
            Must(Send(ctl, command, ControlAdmin, 0, -110).ReplyText.Contains("5 分钟") &&
                mock.Queued.Count == 0, "arming dispatched a notice");
            Must(!Send(ctl, "别的私聊", MemoryOwner, 0, 111, true).Handled &&
                !Send(ctl, "同人群聊消息", ControlAdmin, 222, 112).Handled &&
                !Send(ctl, "另一会话", 0, 0, 0, true).Handled &&
                !Send(ctl, "同一QQ另一个桥", ControlAdmin, 0, 112, session: "bridge-B").Handled &&
                Send(ctl, command + " 取消", ControlAdmin, 0, -113, session: "bridge-B").ReplyText.Contains("没有待发") &&
                Send(ctl, command, ControlAdmin, 0, 113, session: "bridge-B").ReplyText.Contains("另一个私聊"),
                "pending notice consumed/cancelled outside originating conversation");
            const string body = marker + " [CQ:at,qq=all] @全体\n第二行 [face:1] 😀";
            var ack = Send(ctl, body, ControlAdmin, 0, -113);
            Must(mock.Queued.Count == 1 && mock.Queued[0].Item1 == ControlAdmin && mock.Queued[0].Item2 == body &&
                ack.Handled && ack.Text == "" && ack.HistoryNote == "" && !ack.MentionSender &&
                ack.ReplyText.Contains("已提交") && !ack.ReplyText.Contains("已送达") && !ack.ReplyText.Contains(marker),
                "queued body altered, leaked, mentioned, or reported as delivered");
            Must(Send(ctl, body, ControlAdmin, 0, -113).Handled &&
                Send(ctl, command, ControlAdmin, 0, -110).Handled &&
                !Send(ctl, "不能被乱序重放再次布防", ControlAdmin, 0, 114).Handled &&
                mock.Queued.Count == 1, "event replay within session");
            string receiptsFile = Path.Combine(folder, "notice-receipts.json");
            Must(!File.ReadAllText(receiptsFile).Contains(marker), "body stored in receipts file");
            Send(ctl, command, 0, 0, 0, true);
            ctl.Shutdown(); ctl = new GroupControlPlugin(); ctl.Init(host);
            Send(ctl, command, ControlAdmin, 0, -110);
            Send(ctl, body, ControlAdmin, 0, -113);
            Must(mock.Queued.Count == 1 && !Send(ctl, "重启不会继承桌面待发", 0, 0, 0, true).Handled &&
                !Send(ctl, "也不会再次布防", ControlAdmin, 0, 115).Handled, "restart replay");
            Must(Send(ctl, command, ControlAdmin, 0, 116, session: "").ReplyText.Contains("无法确认") &&
                !Send(ctl, marker, ControlAdmin, 0, 117, session: "").Handled &&
                mock.Queued.Count == 1, "unverified bridge armed a broadcast");
            Console.WriteLine("[PASS] group_control /silence, /control, and /notice are isolated, text-only, and idempotent across restarts.");

            // Cancel, independent desktop/private slots, expiry, revocation, quota, safety, queue failure
            Send(ctl, command, ControlAdmin, 0, 201);
            Send(ctl, command, 0, 0, 0, true);
            Send(ctl, command + " 取消", ControlAdmin, 0, 202);
            Must(!Send(ctl, "取消后不再发", ControlAdmin, 0, 203).Handled, "cancel did not disarm");
            Send(ctl, "桌面独立待发", 0, 0, 0, true);
            Must(mock.Queued.Count == 2 && mock.Queued[1].Item1 == 0, "desktop slot bound incorrectly");
            Send(ctl, command, ControlAdmin, 0, 204);
            var draft = typeof(GroupControlPlugin).GetField("privateNotice", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(ctl);
            draft.GetType().GetField("ExpiresUtc").SetValue(draft, DateTime.UtcNow.AddSeconds(-1));
            Must(Send(ctl, "晚到的正文", ControlAdmin, 0, 205).ReplyText.Contains("已过期"), "expiry bypass");
            Send(ctl, command, ControlAdmin, 0, 206);
            mock.Admin = MemoryOwner.ToString(CultureInfo.InvariantCulture);
            Must(!Send(ctl, "新管理员不继承旧待发", MemoryOwner, 0, 207).Handled &&
                Send(ctl, "撤换后旧权限不能用", ControlAdmin, 0, 208).ReplyText.Contains("没有权限"),
                "configuration change did not revoke arming");
            mock.Admin = ControlAdmin.ToString(CultureInfo.InvariantCulture);
            Must(!Send(ctl, "旧待发已经清除", ControlAdmin, 0, 209).Handled &&
                mock.Queued.Count == 2, "revoked slot stayed armed");

            Must(Send(ctl, command, ControlAdmin, 0, 210, quota: true).ReplyText.Contains("限额") &&
                !Send(ctl, "限额后不能直接发", ControlAdmin, 0, 211).Handled, "quota arm bypass");
            Send(ctl, command, ControlAdmin, 0, 212);
            Must(Send(ctl, marker, ControlAdmin, 0, 213, quota: true).ReplyText.Contains("限额"),
                "quota body bypass");
            Send(ctl, command, 0, 0, 0, true);
            Must(Send(ctl, "", 0, 0, 0, true, nonText: true).ReplyText.Contains("纯文字"), "desktop attachment used as notice");
            Send(ctl, command, ControlAdmin, 0, 214);
            Must(Send(ctl, marker, ControlAdmin, 0, 215, nonText: true).ReplyText.Contains("纯文字"), "mixed body sent");
            Send(ctl, command, ControlAdmin, 0, 216);
            Must(Send(ctl, new string('字', 1001), ControlAdmin, 0, 217).ReplyText.Contains("1000"), "length bound");
            Send(ctl, command, ControlAdmin, 0, 218);
            Must(Send(ctl, "字\u202e伪装", ControlAdmin, 0, 219).ReplyText.Contains("纯文字"), "bidi controls");
            Send(ctl, command, ControlAdmin, 0, 220);
            Must(Send(ctl, "/发币 123456 20", ControlAdmin, 0, 221).ReplyText.Contains("指令开头"), "action command inadvertently broadcast");
            Send(ctl, command, ControlAdmin, 0, 222);
            Must(Send(ctl, marker, ControlAdmin, 0, 0).ReplyText.Contains("消息编号"), "announcement without replay ID");
            Must(mock.Queued.Count == 2 && !Send(ctl, marker, ControlAdmin, 0, 223).Handled, "rejected notice left draft armed");

            mock.CanQueue = false;
            Send(ctl, command, ControlAdmin, 0, 224);
            Must(Send(ctl, marker, ControlAdmin, 0, 225).ReplyText.Contains("未连接") &&
                !Send(ctl, "提交失败也必须重新开始", ControlAdmin, 0, 226).Handled, "failed queue claimed delivery or retried next text");
            mock.CanQueue = true;
            Send(ctl, command, ControlAdmin, 0, 227);
            string max = new string('字', 1000);
            Send(ctl, max, ControlAdmin, 0, 228);
            Must(mock.Queued.Count == 3 && mock.Queued[2].Item2 == max && mock.UnexpectedSends == 0 && mock.ModelCalls == 0 &&
                !File.ReadAllText(receiptsFile).Contains(marker), "exact limit, narrow transport, or privacy");
            Console.WriteLine("[PASS] group_control cancel, independent slots, expiry, revocation, quota, attachment/bidi/length safety, and queue failure.");
        }
        finally
        {
            ctl.Shutdown();
            string file = Path.Combine(folder, "notice-receipts.json");
            if (File.Exists(file)) File.Delete(file);
            Directory.Delete(folder);
        }
    }
}
