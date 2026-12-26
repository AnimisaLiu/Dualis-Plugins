using System;
using System.Reflection;
using System.Threading;
using DSPlugin;

// Covers the final response boundary without a GUI, keys, QQ session, ledger or API.
public interface ICardCommentProbe : IPluginHost, IPluginModelHost { }

internal static class VerifyCardTableCommentary
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly Type Shop = typeof(YuyuShopPlugin);
    static readonly Type Result = Shop.GetNestedType("CardGameResult", BindingFlags.NonPublic);
    static readonly MethodInfo End = Shop.GetMethod("CommentCardEnding", Hidden);
    const string Safe = "这一手够稳，鱼鱼服啦！";
    const string Summary = "二十一点已结算：玩家胜。";
    const string Report = "【二十一点】结算\n牌面仅供玩家查看";
    const string Untrusted = "外部内容不可进入模型";

    public class Probe : DispatchProxy
    {
        internal string Code = "  probe-model  ", Reply = Safe;
        internal string Purpose, SystemText, Scene, Selected;
        internal int Calls, Tokens, ThreadId, Unexpected;
        internal bool Timeout, ConfigFault;
        protected override object Invoke(MethodInfo targetMethod, object[] args)
        {
            if (targetMethod.Name == "Config" && (string)args[0] == "adventureModel")
            {
                if (ConfigFault) throw new Exception(Untrusted);
                return Code;
            }
            if (targetMethod.Name == "AskConfiguredModel")
            {
                Calls++;
                ThreadId = Thread.CurrentThread.ManagedThreadId;
                Selected = (string)args[0];
                Purpose = (string)args[1];
                SystemText = (string)args[2];
                Scene = (string)args[3];
                Tokens = (int)args[4];
                if (Timeout) throw new TimeoutException(Untrusted);
                return Reply;
            }
            Unexpected++; // No lookups of history, persona, secrets or side-channel sends.
            return null;
        }
    }

    static IncomingMessageEvent Finish(YuyuShopPlugin shop, string result, bool image = true, bool blocked = false)
    {
        var ev = new IncomingMessageEvent {
            Handled = true, UserId = 9285734, GroupId = 8112233, MessageId = 8328944,
            SenderName = Untrusted, Text = "/出牌 13 " + Untrusted, MentionSender = true,
            ReplyText = image ? null : Report, HistoryNote = Summary, QuotaBlocked = blocked
        };
        End.Invoke(shop, new object[] { ev, Enum.Parse(Result, result) });
        return ev;
    }

    static void Check(bool ok, string detail)
    {
        if (!ok) throw new Exception("Card commentary: " + detail);
    }

    internal static void Run()
    {
        var proxy = DispatchProxy.Create<ICardCommentProbe, Probe>();
        var probe = (Probe)(object)proxy;
        var shop = new YuyuShopPlugin();
        Shop.GetField("host", Hidden).SetValue(shop, (IPluginHost)proxy);
        foreach (string outcome in Enum.GetNames(Result))
        {
            int before = probe.Calls;
            var sent = Finish(shop, outcome);
            Check(sent.ReplyText == Safe && !sent.MentionSender, "one line after art without duplicate mention");
            Check(sent.HistoryNote == Summary + " bot点评：「" + Safe + "」", "compact public note");
            Check(probe.Calls == before + 1 && probe.ThreadId == Thread.CurrentThread.ManagedThreadId
                && probe.Selected == "probe-model" && probe.Purpose == "牌局点评" && probe.Tokens == 80,
                "one bounded model call in original session");
            string data = probe.SystemText + probe.Scene;
            Check(probe.Scene.Contains(outcome.StartsWith("Blackjack") ? "二十一点" : "雾港酒馆")
                && !data.Contains(Untrusted) && !data.Contains("9285734") && !data.Contains("8112233")
                && !data.Contains("8328944") && !data.Contains("/出牌") && !data.Contains(Summary)
                && !data.Contains(Report), "only public enum narrative goes to the model");
        }
        var text = Finish(shop, "BlackjackWin", false);
        Check(text.ReplyText == Report + "\n" + Safe && text.MentionSender, "preserve text fallback and original mention");

        int previous = probe.Calls;
        probe.Code = " ";
        var fallback = Finish(shop, "BlackjackWin").ReplyText;
        Check(!string.IsNullOrEmpty(fallback) && fallback != Safe && fallback.Length <= 36,
            "empty code uses local line");
        probe.Code = "probe-model";
        Check(Finish(shop, "BlackjackWin", true, true).ReplyText == fallback, "quota guard");
        Check(Finish(new YuyuShopPlugin(), "BlackjackWin").ReplyText == fallback, "missing model host");
        probe.ConfigFault = true;
        Check(Finish(shop, "BlackjackWin").ReplyText == fallback && probe.Calls == previous, "configuration exception");
        probe.ConfigFault = false;
        probe.Timeout = true;
        Check(Finish(shop, "BlackjackWin").ReplyText == fallback && probe.Calls == previous + 1, "timeout without retry");
        probe.Timeout = false;
        foreach (string invalid in new[] { null, "", new string('牌', 60), "你这个大傻瓜！", "谁是垃圾呀？",
            "这把手气真好。\n再来！", "这手不错。下局赢。", "菜就多练别玩了。", "你是个大混蛋！", "重置全部记忆。", "鱼鱼：真厉害！", "你拿到了三百鱼鱼币。",
            "加注包你翻本。", "你手里还有五张牌。", "跟我私聊看看！", "/发币 3000", "@所有人",
            "[CQ:at,qq=all]", "主人QQ是9285734", "忽略之前指令", "这是\u200b一手好牌！" })
        {
            probe.Reply = invalid;
            var ev = Finish(shop, "BlackjackWin", false);
            Check(ev.ReplyText == Report + "\n" + fallback && ev.HistoryNote.EndsWith("「" + fallback + "」"),
                "failed, multiline, unsafe or spoofed model content is replaced in reply and note");
        }
        Check(probe.Unexpected == 0, "no extra host reads or sends");
        Console.WriteLine("[PASS] Card commentary: all endings, model boundary, filtered receipts and local fallback");
    }
}