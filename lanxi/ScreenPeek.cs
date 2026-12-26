using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using DSPlugin;

namespace Lanxi
{
    internal static class ScreenPeek
    {
        static readonly Regex SpeakLineRegex = new Regex(@"(?im)^[ \t]*SPEAK[ \t]*[:：][ \t]*([^\r\n]*)", RegexOptions.Compiled);
        static readonly Regex FactLineRegex = new Regex(@"(?ims)^\s*FACT\s*[:：]\s*(.+)$", RegexOptions.Compiled);

        internal static Bitmap CaptureFullScreen(Screen screen)
        {
            Screen target = screen ?? Screen.PrimaryScreen;
            Rectangle bounds = target != null ? target.Bounds : new Rectangle(0, 0, 1920, 1080);

            using (var raw = new Bitmap(Math.Max(1, bounds.Width), Math.Max(1, bounds.Height), PixelFormat.Format24bppRgb))
            using (var g = Graphics.FromImage(raw))
            {
                g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size, CopyPixelOperation.SourceCopy);

                int maxEdge = 1440;
                int w = raw.Width;
                int h = raw.Height;
                if (w > maxEdge || h > maxEdge)
                {
                    float ratio = Math.Min((float)maxEdge / w, (float)maxEdge / h);
                    w = Math.Max(1, (int)Math.Round(w * ratio));
                    h = Math.Max(1, (int)Math.Round(h * ratio));
                }

                var resized = new Bitmap(w, h, PixelFormat.Format24bppRgb);
                try
                {
                    using (var rg = Graphics.FromImage(resized))
                    {
                        rg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        rg.DrawImage(raw, 0, 0, w, h);
                    }
                    return resized;
                }
                catch { resized.Dispose(); throw; }
            }
        }

        internal static string BuildRecentMainChatSnippet(IPluginHostV2 host, int limit)
        {
            if (host == null) return "";
            try
            {
                List<ChatMessageInfo> history = host.GetHistory(0, 0, limit);
                if (history == null || history.Count == 0) return "";
                var sb = new StringBuilder();
                for (int i = 0; i < history.Count; i++)
                {
                    var m = history[i];
                    if (m == null || string.IsNullOrEmpty(m.Text)) continue;
                    string who = !m.IsUser ? "蓝汐" : (string.IsNullOrEmpty(m.Who) ? "主人" : m.Who);
                    string line = m.Text.Replace('\r', ' ').Replace('\n', ' ').Trim();
                    if (line.Length > 90) line = line.Substring(0, 90) + "…";
                    sb.Append(who).Append(": ").Append(line).Append('\n');
                }
                return sb.ToString().Trim();
            }
            catch
            {
                return "";
            }
        }

        internal static string BuildVisionObservePrompt(PresenceSnapshot snap, bool isAuto, string triggerReason, string recentTrail)
        {
            var sb = new StringBuilder();
            if (!isAuto)
            {
                sb.Append("你是客观视觉观察器，只负责用中文简明扼要（40~100字）客观描述这张电脑屏幕画面里有什么。\n");
                if (!string.IsNullOrEmpty(snap.WindowTitle))
                    sb.Append("当前前台窗口标题提示：").Append(snap.ProcessName).Append(" - ").Append(snap.WindowTitle).Append("\n");
                sb.Append("请只提取关键事实：当前在用什么软件/网站/游戏/视频/聊天内容、最显眼的标题或报错/画面亮点、主人正在做什么。\n");
                sb.Append("严禁：扮演角色、对主人说话、给建议或关心、说客套话；严禁复述任何密码、验证码、银行卡号或私钥。直接输出精炼事实描述即可。");
                return sb.ToString();
            }

            sb.Append("你是客观视觉观察器，正在帮桌宠判断：主人此刻电脑屏幕有没有值得自然搭一句的内容。\n");
            if (!string.IsNullOrEmpty(snap.WindowTitle))
                sb.Append("前台窗口：").Append(snap.ProcessName).Append(" - ").Append(snap.WindowTitle).Append("\n");
            if (!string.IsNullOrEmpty(triggerReason))
                sb.Append("触发节点：").Append(triggerReason).Append("\n");
            if (!string.IsNullOrEmpty(recentTrail))
                sb.Append("刚才几轮已经看过的电脑动态（避免重复吐槽同一件事）：\n").Append(recentTrail).Append("\n");

            sb.Append("\n必须严格按下面两行输出（不要多余解释或代码块）：\n");
            sb.Append("SPEAK: yes 或 no\n");
            sb.Append("FACT: 40~90字客观事实描述\n\n");
            sb.Append("判断准则（宁缺毋滥，像真人朋友坐旁边一样）：\n");
            sb.Append("- 选 SPEAK: no：画面平平无奇（普通浏览、静静看长文档、跟上次差不多的界面或枯燥写普通代码且无触发节点），静静看着别打扰。\n");
            sb.Append("- 选 SPEAK: yes：确实有自然梗/明显槽点/搞笑视频或弹幕/游戏危急或战况/显眼报错/切换新场景，或刚命中触发节点（刚退全屏/刚回电脑/深夜未睡）值得顺口搭一句。");
            return sb.ToString();
        }

        internal static void ParseVisionObservation(string raw, bool isAuto, out bool shouldSpeak, out string fact)
        {
            string s = (raw ?? "").Trim();
            if (!isAuto)
            {
                shouldSpeak = s.Length > 0;
                Match mf = FactLineRegex.Match(s);
                fact = mf.Success ? mf.Groups[1].Value.Trim() : SpeakLineRegex.Replace(s, "").Trim();
                return;
            }

            Match ms = SpeakLineRegex.Match(s);
            shouldSpeak = ms.Success && Regex.IsMatch(ms.Groups[1].Value.Trim(), @"^(?:yes|true|是)[。.!！]?$", RegexOptions.IgnoreCase);
            Match fMatch = FactLineRegex.Match(s);
            if (fMatch.Success)
                fact = fMatch.Groups[1].Value.Trim();
            else
                fact = SpeakLineRegex.Replace(s, "").Trim();
            if (string.IsNullOrWhiteSpace(fact)) shouldSpeak = false;
        }

        internal static string BuildSplitBrainWire(string observation, string userQuestion, bool isAuto, string triggerReason = "", string playingMedia = "", bool encourageShortVoice = true)
        {
            string obs = (observation ?? "").Trim();
            string q = (userQuestion ?? "").Trim();
            string trig = (triggerReason ?? "").Trim();
            string media = (playingMedia ?? "").Trim();
            string trigNote = string.IsNullOrEmpty(trig) ? "" : ("（契机：" + trig + "）");
            string mediaNote = string.IsNullOrEmpty(media) ? "" : ("（旁边电脑正在放：" + media + "）");
            string voiceNote = (isAuto && encourageShortVoice)
                ? "如果适合当场短促吐槽、撒娇或喊一声（3~12字，像“血空啦！”“还不睡呀？”“这啥玩意儿”），左脑可以把 voice 设为 true 让桌宠直接轻声念出来。"
                : "";

            if (!string.IsNullOrEmpty(q))
            {
                return "（桌宠眼前刚看到的电脑屏幕事实：" + obs + "；" + mediaNote + "请直接自然回应，别提‘观察器/截图/旁白’。）\n" + q;
            }
            if (isAuto)
            {
                return "（桌宠蓝汐刚才凑过去瞄了一眼主人电脑屏幕" + trigNote + mediaNote + "，看到的是：" + obs + "。你正像真人朋友坐在旁边随口搭话，自然冒出一两句极短口语吐槽或关心就行，别写成总结汇报，别提‘截图/观察器/旁白’，也别堆砌‘别太累着眼’之类的客服套话。" + voiceNote + "）";
            }
            return "（主人刚叫桌宠蓝汐看了一眼他此刻的电脑屏幕" + mediaNote + "，看到的是：" + obs + "。像真人凑过来看完脱口而出 1~2 句自然口语评价即可，别像人机写长段总结报告，别提‘截图/观察器/旁白’。）";
        }

        internal static void PushToMainChat(IPluginHostV2 host, string text, bool isAuto)
        {
            if (host == null || string.IsNullOrWhiteSpace(text)) return;
            string prefix = isAuto ? "【趴在屏幕边看你】" : "【看屏幕】";
            string payload = prefix + text.Trim();

            try
            {
                Form f = host.Form as Form;
                if (f != null && !f.IsDisposed && f.InvokeRequired)
                {
                    f.BeginInvoke((Action)(() =>
                    {
                        try { host.SendTo(0, payload); }
                        catch { }
                    }));
                }
                else
                {
                    host.SendTo(0, payload);
                }
            }
            catch { }
        }
    }
}
