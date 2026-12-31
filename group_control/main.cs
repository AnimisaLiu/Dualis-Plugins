using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using DSPlugin;

/// <summary>
/// 群管控制插件（内置管理员控制指令模块 v1.2）
///   - /silence                     管理员在群内暂停当前群自动回复（需在主程序「引擎 → 用量与限额」恢复）
///   - /notice                      桌面主人或管理员 QQ 私聊单次布防群发纯文字公告（5 分钟有效；/notice 取消）
///   - /ban <QQ号>                  拉黑指定 QQ 用户并同步前端人物档案（解除：/unban <QQ号>）
///   - /limit [群号] <档位>         控制当前群或指定群每小时额度（plus=8万 / pro=13万 / ultra=20万 / turbo=不限）
///   - /title <QQ号> <称呼>         赋予指定 QQ 用户专属称呼并同步前端人物档案（清除：/title <QQ号> 清除）
///   - /mood                        查看助手当前心情、精力、日程、模型与群运行状态
///   - /control                     查看管理员控制指令说明（也支持 /控制、/群管、//control）
///   - 公告正文绝不落盘，仅在 plugin\group_control\data\notice-receipts.json 持久化幂等回执编号
/// </summary>
public sealed class GroupControlPlugin : IPluginV2, IHealth, IPluginHooks
{
    sealed class NoticeDraft
    {
        public long Requester;
        public string SessionId;
        public DateTime ExpiresUtc;
    }

    sealed class ReceiptStoreData
    {
        public int Version = 1;
        public List<string> ProcessedMoves = new List<string>();
    }

    static readonly JsonSerializerOptions StoreJsonOptions = new JsonSerializerOptions
    {
        IncludeFields = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    static readonly Regex TargetQqRegex = new Regex("^[1-9][0-9]{4,14}$", RegexOptions.Compiled);
    const int NoticeMaxLength = 1000;
    const int MaxStoredReceipts = 512;

    readonly object stateLock = new object();
    IPluginHost host;
    string receiptsPath = "";
    ReceiptStoreData store = new ReceiptStoreData();
    NoticeDraft desktopNotice, privateNotice;

    string AssistantName
    {
        get
        {
            var identity = host as IPluginIdentityHost;
            string name = identity == null ? null : identity.AssistantName;
            return string.IsNullOrWhiteSpace(name) ? "bot" : name;
        }
    }

    // ==================== 生命周期 ====================

    public void Init(IPluginHost host)
    {
        this.host = host;
        try { Directory.CreateDirectory(host.DataDir); } catch { }
        receiptsPath = Path.Combine(host.DataDir, "notice-receipts.json");
        LoadReceipts();
    }

    public void Shutdown()
    {
        lock (stateLock)
        {
            desktopNotice = null;
            privateNotice = null;
        }
    }

    public void OnTick(DateTime now) { }

    public IEnumerable<PluginTool> Tools { get { yield break; } }

    public IEnumerable<PluginCmd> Commands
    {
        get
        {
            yield return new PluginCmd
            {
                Trigger = "control",
                Desc = "查看管理员控制指令（/silence、/notice、/ban、/limit、/title、/mood）",
                HistoryNote = delegate { return ""; },
                Run = delegate
                {
                    if (host == null) return "群管控制插件未就绪。";
                    if (host.CurGroupId == 0 && host.CurUserId == 0 && host.IsOwner)
                        return BuildDesktopHelpText(Prefix());
                    if (IsControlAdmin(host.CurUserId))
                        return BuildAdminHelpText(Prefix());
                    return "只有「人物档案」中的管理员可使用此指令。";
                }
            };
        }
    }

    public bool Ready()
    {
        return host != null;
    }

    public string HealthText()
    {
        return host is IPluginAdminHost
            ? "就绪（以「人物档案」管理员为唯一权限源；支持 /silence、/notice、/ban、/limit、/title、/mood）"
            : "当前程序版本不支持「人物档案」管理员接口，QQ 端控制指令已锁定";
    }

    // ==================== 钩子 ====================

    public void OnGroupJudge(GroupJudgeEvent ev) { }
    public void OnBeforePromptBuild(PromptBuildEvent ev) { }
    public void OnAfterLlmReply(LlmReplyEvent ev) { }
    public void OnBeforeSendMessage(OutgoingMessageEvent ev) { }
    public void OnMemoryExtracted(MemoryEvent ev) { }
    public void OnPersonaChanged(string oldName, string newName) { }

    public void OnIncomingMessage(IncomingMessageEvent ev)
    {
        if (ev == null || ev.Handled || host == null) return;
        string raw = (ev.Text ?? "").Trim();
        if (raw.Length == 0 && !ev.NoticeHasNonText) return;

        if (ev.GroupId > 0 && IsGroupDisabled(ev.GroupId)) return;

        string pf = Prefix();
        if (string.IsNullOrEmpty(pf)) return;

        string cmdLine = StripLeadingAtBeforePrefix(raw, pf);
        if (TryHandleNotice(ev, cmdLine, pf) || raw.Length == 0) return;

        if (!cmdLine.StartsWith(pf, StringComparison.Ordinal)) return;
        if (pf == "/" && cmdLine.StartsWith("//", StringComparison.Ordinal)) return;

        string rest = cmdLine.Substring(pf.Length).Trim();
        if (rest.Length == 0) return;

        string cmd, arg;
        SplitCommand(rest, out cmd, out arg);
        if (cmd.Length == 0) return;
        string cl = cmd.ToLowerInvariant();

        if (cl == "silence")
        {
            ev.Handled = true;
            if (!RequireControlAdmin(ev)) return;
            ev.HistoryNote = "未执行暂停群聊回复。";
            if (ev.GroupId <= 0 || arg.Length != 0)
            {
                ev.ReplyText = "请在要暂停的群里直接发送 " + pf + "silence，不要附加群号。";
                return;
            }
            var pauseHost = host as IPluginGroupPauseHost;
            bool paused = false;
            try { paused = pauseHost != null && pauseHost.TryPauseCurrentGroup(); }
            catch (Exception ex) { host.Log("暂停群聊失败：" + ex.GetType().Name); }
            if (!paused)
            {
                ev.ReplyText = "未能暂停本群，请在「输出 → 常规 → 限额」里检查。";
                return;
            }
            ev.HistoryNote = "管理员已暂停本群自动回复。";
            ev.ReplyText = "已暂停本群自动回复。可在「输出 → 常规 → 限额」里恢复。";
            return;
        }

        if (cl == "ban" || cl == "拉黑" || cl == "unban" || cl == "解封")
        {
            ev.Handled = true;
            if (!IsLocalNoticeOwner(ev) && !RequireControlAdmin(ev)) return;
            ev.HistoryNote = "";
            var ops = host as IPluginControlOpsHost;
            if (ops == null)
            {
                ev.ReplyText = "当前程序版本不支持黑名单指令。";
                return;
            }
            string qqTok, tail;
            SplitCommand(arg, out qqTok, out tail);
            long targetQq;
            if (!TargetQqRegex.IsMatch(qqTok) || !long.TryParse(qqTok, NumberStyles.None, CultureInfo.InvariantCulture, out targetQq))
            {
                ev.ReplyText = "用法：" + pf + "ban <QQ号>（拉黑用户）；解除请发 " + pf + "unban <QQ号>";
                return;
            }
            bool wantUnban = cl == "unban" || cl == "解封" || tail == "解除" || tail == "取消";
            if (!wantUnban && tail.Length > 0)
            {
                ev.ReplyText = "用法：" + pf + "ban <QQ号>（拉黑）；解除请发 " + pf + "unban <QQ号>";
                return;
            }
            string reply;
            try { ops.TrySetUserBlocked(targetQq, !wantUnban, out reply); }
            catch (Exception ex) { host.Log("黑名单指令异常：" + ex.GetType().Name); reply = "操作失败，请稍后重试。"; }
            ev.ReplyText = string.IsNullOrWhiteSpace(reply) ? "操作未完成，请检查人物档案状态。" : reply;
            return;
        }

        if (cl == "limit" || cl == "额度" || cl == "限额")
        {
            ev.Handled = true;
            if (!IsLocalNoticeOwner(ev) && !RequireControlAdmin(ev)) return;
            ev.HistoryNote = "";
            var ops = host as IPluginControlOpsHost;
            if (ops == null)
            {
                ev.ReplyText = "当前程序版本不支持群额度控制指令。";
                return;
            }
            string[] parts = arg.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            long targetGroup = 0;
            string tierToken = "";
            if (parts.Length == 1)
            {
                if (ev.GroupId <= 0)
                {
                    ev.ReplyText = "私聊或桌面端请指定群号，用法：" + pf + "limit <群号> turbo/ultra/pro/plus";
                    return;
                }
                targetGroup = ev.GroupId;
                tierToken = parts[0];
            }
            else if (parts.Length == 2)
            {
                if (!long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out targetGroup) || targetGroup <= 0)
                {
                    ev.ReplyText = "群号无效。用法：" + pf + "limit [群号] turbo/ultra/pro/plus";
                    return;
                }
                tierToken = parts[1];
            }
            else
            {
                ev.ReplyText = "用法：群内直接发 " + pf + "limit turbo/ultra/pro/plus 控制当前群；或 "
                    + pf + "limit <群号> turbo/ultra/pro/plus 控制指定群（plus=8万，pro=13万，ultra=20万，turbo=不限）。";
                return;
            }
            int limitVal;
            string tierLabel;
            if (!TryParseQuotaTier(tierToken, out limitVal, out tierLabel))
            {
                ev.ReplyText = "不支持的额度档位「" + tierToken + "」。可选：turbo（不限）/ ultra（20万）/ pro（13万）/ plus（8万），或直接填数字。";
                return;
            }
            string reply;
            try { ops.TrySetGroupQuotaLimit(targetGroup, limitVal, tierLabel, out reply); }
            catch (Exception ex) { host.Log("额度指令异常：" + ex.GetType().Name); reply = "群额度设置失败，请稍后重试。"; }
            ev.ReplyText = string.IsNullOrWhiteSpace(reply) ? "群额度设置未完成。" : reply;
            return;
        }

        if (cl == "title" || cl == "称号" || cl == "称呼")
        {
            ev.Handled = true;
            if (!IsLocalNoticeOwner(ev) && !RequireControlAdmin(ev)) return;
            ev.HistoryNote = "";
            var ops = host as IPluginControlOpsHost;
            if (ops == null)
            {
                ev.ReplyText = "当前程序版本不支持称呼设置指令。";
                return;
            }
            string qqTok, titleVal;
            SplitCommand(arg, out qqTok, out titleVal);
            long targetQq;
            if (!TargetQqRegex.IsMatch(qqTok)
                || !long.TryParse(qqTok, NumberStyles.None, CultureInfo.InvariantCulture, out targetQq)
                || titleVal.Length == 0)
            {
                ev.ReplyText = "用法：" + pf + "title <QQ号> <专属称呼>（清除称呼请发 " + pf + "title <QQ号> 清除）";
                return;
            }
            string reply;
            try { ops.TrySetUserTitle(targetQq, titleVal, out reply); }
            catch (Exception ex) { host.Log("称呼指令异常：" + ex.GetType().Name); reply = "设置称呼失败，请稍后重试。"; }
            ev.ReplyText = string.IsNullOrWhiteSpace(reply) ? "设置称呼未完成。" : reply;
            return;
        }

        if (cl == "mood" || cl == "心情" || cl == "状态")
        {
            ev.Handled = true;
            if (!IsLocalNoticeOwner(ev) && !RequireControlAdmin(ev)) return;
            ev.HistoryNote = "";
            if (arg.Length != 0)
            {
                ev.ReplyText = "用法：直接发送 " + pf + "mood 查看当前心情与状态。";
                return;
            }
            var ops = host as IPluginControlOpsHost;
            if (ops == null)
            {
                ev.ReplyText = "当前程序版本不支持状态查询指令。";
                return;
            }
            string reply;
            try { ops.TryGetMoodStatus(ev.GroupId, out reply); }
            catch (Exception ex) { host.Log("状态指令异常：" + ex.GetType().Name); reply = "暂时无法读取状态。"; }
            ev.ReplyText = string.IsNullOrWhiteSpace(reply) ? "暂时无法读取状态。" : reply;
            return;
        }

        if (cl == "control" || cl == "控制" || cl == "群管" || cl == "控制帮助")
        {
            ev.Handled = true;
            if (IsLocalNoticeOwner(ev))
            {
                ev.HistoryNote = "对方查看了桌面公告指令。";
                ev.ReplyText = BuildDesktopHelpText(pf);
                return;
            }
            if (!RequireControlAdmin(ev)) return;
            ev.HistoryNote = "群管管理员查看了控制指令。";
            ev.ReplyText = BuildAdminHelpText(pf);
        }
    }

    // ==================== /notice 实现 ====================

    static bool IsLocalNoticeOwner(IncomingMessageEvent ev)
    {
        return ev.GroupId == 0 && ev.UserId == 0 && ev.IsOwner && ev.NoticeSessionId == "desktop";
    }

    static bool IsNoticeText(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > NoticeMaxLength) return false;
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if ((char.IsControl(ch) && ch != '\r' && ch != '\n' && ch != '\t') ||
                (ch >= '\u202a' && ch <= '\u202e') || (ch >= '\u2066' && ch <= '\u2069') ||
                ch == '\u200e' || ch == '\u200f' || ch == '\u061c') return false;
            if (char.IsHighSurrogate(ch))
            {
                if (++i >= text.Length || !char.IsLowSurrogate(text[i])) return false;
            }
            else if (char.IsLowSurrogate(ch)) return false;
        }
        return true;
    }

    void ClearNoticeLocked(long requester, string session)
    {
        if (requester == 0 && desktopNotice != null && desktopNotice.SessionId == session) desktopNotice = null;
        else if (privateNotice != null && privateNotice.Requester == requester && privateNotice.SessionId == session)
            privateNotice = null;
    }

    bool TryHandleNotice(IncomingMessageEvent ev, string line, string prefix)
    {
        string command = prefix + "notice";
        bool isCommand = line.StartsWith(command, StringComparison.OrdinalIgnoreCase) &&
            (line.Length == command.Length || char.IsWhiteSpace(line[command.Length]));
        bool isCancel = isCommand && line.Substring(command.Length).Trim() == "取消";
        bool canArm = isCommand && line.Length == command.Length;
        if (ev.GroupId != 0 || ev.UserId < 0)
        {
            if (!isCommand || ev.GroupId < 0) return false;
            ev.Handled = true;
            ev.HistoryNote = "";
            ev.ReplyText = "请在桌面对话，或使用群管控制管理员 QQ 私聊" + AssistantName + "发送 " + command + "。不能从群聊启动公告。";
            return true;
        }

        var noticeHost = host as IPluginNoticeHost;
        string body;
        lock (stateLock)
        {
            long uid = ev.UserId;
            string session = ev.NoticeSessionId ?? "";
            bool allowed = uid == 0 ? IsLocalNoticeOwner(ev) : IsControlAdmin(uid);
            bool verifiedSession = uid == 0 ? session == "desktop" :
                !string.IsNullOrWhiteSpace(session) && session.Length <= 80 && session != "desktop";
            NoticeDraft draft = uid == 0 ? desktopNotice : privateNotice;
            if (draft != null && (draft.Requester != uid || draft.SessionId != session)) draft = null;
            string receipt = uid > 0 && verifiedSession && ev.MessageId != 0
                ? "notice/" + uid.ToString(CultureInfo.InvariantCulture) + "/" + session + "/" +
                    ev.MessageId.ToString(CultureInfo.InvariantCulture)
                : null;
            bool replay = (allowed || isCommand || draft != null) && receipt != null && store.ProcessedMoves.Contains(receipt);
            if (!isCommand && draft == null && !replay) return false;

            body = ev.Text ?? "";
            ev.Handled = true;
            ev.Text = "";
            ev.HistoryNote = "";
            ev.ReplyText = null;
            ev.MentionSender = false;
            if (replay) return true;
            if (!allowed)
            {
                if (uid > 0 && draft != null) ClearNoticeLocked(uid, session);
                ev.ReplyText = "没有权限发布公告。QQ 私聊须使用「人物档案」中设为管理员的 QQ。";
                return true;
            }

            if (!verifiedSession)
            {
                ev.ReplyText = "无法确认这条消息来自当前对话，公告未提交。";
                return true;
            }

            ClearNoticeLocked(uid, session);
            if (uid > 0)
            {
                if (receipt == null)
                {
                    ev.ReplyText = "没有收到有效的 QQ 消息编号，公告未提交。请重新发送 " + command + "。";
                    return true;
                }
                try
                {
                    MarkReceiptLocked(receipt);
                    SaveReceiptsLocked();
                }
                catch
                {
                    ev.ReplyText = "暂时不能保存公告回执，未提交公告。";
                    return true;
                }
            }
            if (isCancel)
            {
                ev.ReplyText = draft == null ? "当前没有待发公告。" : "已取消待发公告。";
                return true;
            }
            if (ev.QuotaBlocked)
            {
                ev.ReplyText = "当前对话已达到限额，未提交公告。";
                return true;
            }
            if (noticeHost == null)
            {
                ev.ReplyText = "当前程序版本不支持公告转发，未提交公告。";
                return true;
            }
            if (isCommand)
            {
                if (!canArm || ev.NoticeHasNonText)
                {
                    ev.ReplyText = "请单独发 " + command + "，再发一条纯文字作为公告。取消请发 " + command + " 取消。";
                    return true;
                }
                DateTime now = DateTime.UtcNow;
                if (uid > 0 && privateNotice != null && privateNotice.Requester == uid
                    && privateNotice.ExpiresUtc > now)
                {
                    ev.ReplyText = "另一个私聊已开启待发公告。请回到原对话用 " + command + " 取消，或等它过期。";
                    return true;
                }
                var next = new NoticeDraft { Requester = uid, SessionId = session, ExpiresUtc = now.AddMinutes(5) };
                if (uid == 0) desktopNotice = next;
                else privateNotice = next;
                ev.ReplyText = "接下来 5 分钟，你在这里发的下一条纯文字会作为公告，发往当前接入且允许的 QQ 群。"
                    + "只能在这个对话里继续。不想发了，先发 " + command + " 取消。";
                return true;
            }

            if (DateTime.UtcNow >= draft.ExpiresUtc)
                ev.ReplyText = "待发公告已过期，未提交。需要发布请重发 " + command + "。";
            else if (ev.NoticeHasNonText || !IsNoticeText(body))
                ev.ReplyText = "公告只接受一条不超过 " + NoticeMaxLength + " 字符的纯文字，未提交。请重发 " + command + " 再试。";
            else if (line.StartsWith(prefix, StringComparison.Ordinal) || line.StartsWith("/", StringComparison.Ordinal))
                ev.ReplyText = "这条消息以指令开头，未提交公告。需要发布请重发 " + command + "。";
            if (ev.ReplyText != null) return true;
        }

        try
        {
            string reason;
            if (noticeHost.TryQueueNotice(body, ev.UserId, out reason))
                ev.ReplyText = "公告已提交，正在按 QQ 接入群与白名单发送。";
            else
                ev.ReplyText = string.IsNullOrWhiteSpace(reason) ? "公告未提交。请检查 QQ 框架连接后重试。" : reason;
        }
        catch { ev.ReplyText = "公告未提交。请检查 QQ 框架连接后重试。"; }
        return true;
    }

    // ==================== 帮助与工具方法 ====================

    static string BuildDesktopHelpText(string pf)
    {
        return "【群管控制 · 桌面管理指令】\n"
            + pf + "notice　桌面对话或管理员 QQ 私聊：下一条纯文字发到当前接入且允许的群（5 分钟内）。取消：" + pf + "notice 取消\n"
            + pf + "ban <QQ号>　拉黑指定用户（解除：" + pf + "unban <QQ号>）\n"
            + pf + "limit <群号> turbo/ultra/pro/plus　设置指定群每小时额度（turbo=不限，ultra=20万，pro=13万，plus=8万）\n"
            + pf + "title <QQ号> <称呼>　设置专属称呼（清除：" + pf + "title <QQ号> 清除）\n"
            + pf + "mood　查看助手当前心情与状态";
    }

    static string BuildAdminHelpText(string pf)
    {
        return "【群管控制 · 管理员指令】\n"
            + pf + "silence　暂停当前群自动回复，在「引擎 → 用量与限额」恢复\n"
            + pf + "notice　桌面对话或管理员 QQ 私聊：下一条纯文字发到当前接入且允许的群（5 分钟内）。取消：" + pf + "notice 取消\n"
            + pf + "ban <QQ号>　拉黑指定用户并同步前端（解除：" + pf + "unban <QQ号>）\n"
            + pf + "limit [群号] turbo/ultra/pro/plus　控制当前群（群内省略群号）或指定群每小时额度\n"
            + pf + "title <QQ号> <称呼>　赋予用户专属称呼并同步前端（清除：" + pf + "title <QQ号> 清除）\n"
            + pf + "mood　查看助手当前心情与状态";
    }

    static bool TryParseQuotaTier(string raw, out int limit, out string label)
    {
        limit = 0;
        label = "";
        string t = (raw ?? "").Trim().ToLowerInvariant();
        if (t == "plus") { limit = 80000; label = "Plus"; return true; }
        if (t == "pro") { limit = 130000; label = "Pro"; return true; }
        if (t == "ultra") { limit = 200000; label = "Ultra"; return true; }
        if (t == "turbo" || t == "不限" || t == "unlimited" || t == "none" || t == "0")
        {
            limit = 0; label = "Turbo（不限）"; return true;
        }
        int custom;
        if (int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out custom) && custom >= 0 && custom <= 100000000)
        {
            limit = custom;
            label = custom == 0 ? "Turbo（不限）" : "自定义";
            return true;
        }
        return false;
    }

    string Cfg(string key, string def)
    {
        try { return host == null ? def : (host.Config(key, def) ?? def); }
        catch { return def; }
    }

    string Prefix()
    {
        string p = Cfg("prefix", "/").Trim();
        return p.Length == 0 ? "/" : p;
    }

    bool IsControlAdmin(long sender)
    {
        if (sender <= 0) return false;
        var adminHost = host as IPluginAdminHost;
        return adminHost != null && adminHost.IsControlAdmin(sender);
    }

    bool RequireControlAdmin(IncomingMessageEvent ev)
    {
        if (IsControlAdmin(ev.UserId)) return true;
        ev.HistoryNote = "对方没有群管控制管理员权限。";
        ev.ReplyText = "只有「人物档案」中的管理员才能使用此指令。";
        return false;
    }

    bool IsGroupDisabled(long groupId)
    {
        if (groupId <= 0) return false;
        string raw = Cfg("disabledGroups", "");
        if (string.IsNullOrWhiteSpace(raw)) return false;
        string gid = groupId.ToString(CultureInfo.InvariantCulture);
        foreach (string part in raw.Split(new[] { ',', '，', ' ', '、', ';', '；', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
            if (part.Trim() == gid) return true;
        return false;
    }

    static string StripLeadingAtBeforePrefix(string raw, string pf)
    {
        if (string.IsNullOrEmpty(raw) || raw.StartsWith(pf, StringComparison.Ordinal)) return raw;
        if (!raw.StartsWith("@", StringComparison.Ordinal)) return raw;
        int idx = raw.IndexOf(pf, StringComparison.Ordinal);
        if (idx <= 0 || idx > 40) return raw;
        string lead = raw.Substring(0, idx).Trim();
        if (lead.Length <= 1 || lead.IndexOf('\n') >= 0) return raw;
        return raw.Substring(idx).Trim();
    }

    static void SplitCommand(string rest, out string cmd, out string arg)
    {
        int sp = -1;
        for (int i = 0; i < rest.Length; i++)
        {
            if (char.IsWhiteSpace(rest[i])) { sp = i; break; }
        }
        if (sp < 0) { cmd = rest; arg = ""; }
        else { cmd = rest.Substring(0, sp).Trim(); arg = rest.Substring(sp + 1).Trim(); }
    }

    // ==================== 持久化回执（原子写盘，绝不写公告正文） ====================

    void LoadReceipts()
    {
        lock (stateLock)
        {
            store = new ReceiptStoreData();
            if (string.IsNullOrEmpty(receiptsPath) || !File.Exists(receiptsPath)) return;
            try
            {
                string json = File.ReadAllText(receiptsPath, Encoding.UTF8);
                var parsed = JsonSerializer.Deserialize<ReceiptStoreData>(json, StoreJsonOptions);
                if (parsed != null && parsed.ProcessedMoves != null)
                    store = parsed;
            }
            catch { }
        }
    }

    void MarkReceiptLocked(string receipt)
    {
        if (string.IsNullOrEmpty(receipt)) return;
        if (store.ProcessedMoves == null) store.ProcessedMoves = new List<string>();
        if (!store.ProcessedMoves.Contains(receipt)) store.ProcessedMoves.Add(receipt);
        while (store.ProcessedMoves.Count > MaxStoredReceipts)
            store.ProcessedMoves.RemoveAt(0);
    }

    void SaveReceiptsLocked()
    {
        if (string.IsNullOrEmpty(receiptsPath)) return;
        string dir = Path.GetDirectoryName(receiptsPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string tmp = receiptsPath + ".tmp." + Guid.NewGuid().ToString("N");
        string json = JsonSerializer.Serialize(store, StoreJsonOptions);
        File.WriteAllText(tmp, json, new UTF8Encoding(false));
        if (File.Exists(receiptsPath)) File.Replace(tmp, receiptsPath, null);
        else File.Move(tmp, receiptsPath);
    }
}
