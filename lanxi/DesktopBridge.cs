using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using DSPlugin;

namespace Lanxi
{
    internal enum BridgeEventKind
    {
        UserText,
        BotReply,
        BotProactive
    }

    internal sealed class BridgeEvent
    {
        internal BridgeEventKind Kind;
        internal string Text;
        internal string AudioPath;
        internal string MindOs;
        internal bool SettlesPending;
    }

    internal sealed partial class DesktopBridge
    {
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();

        sealed class MsgTrack
        {
            internal string LastText;
            internal DateTime ChangedAt;
            internal bool DeliveredText;
            internal bool DeliveredAudio;
            internal bool SelfSent;
            internal bool Skip;
            internal bool ForceProactive;
        }

        sealed class RefComparer : IEqualityComparer<object>
        {
            public new bool Equals(object x, object y) { return ReferenceEquals(x, y); }
            public int GetHashCode(object obj) { return obj == null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj); }
        }

        readonly Dictionary<object, MsgTrack> tracked = new Dictionary<object, MsgTrack>(new RefComparer());
        readonly List<KeyValuePair<string, DateTime>> selfPushes = new List<KeyValuePair<string, DateTime>>();
        readonly IDesktopBridgeHost bridgeHost;

        public DesktopBridge() : this(null) { }
        internal DesktopBridge(IDesktopBridgeHost formalHost) { bridgeHost = formalHost; }

        object pendingPetReply;
        string pendingPetRound;
        string replacedPetRound;

        // A reflected handle belongs to exactly one pet dispatch. Never cancel "the next
        // message" or use its wording to match a round; other callers share host.chat.
        internal void SupersedePending(object form)
        {
            object owner = pendingPetReply;
            pendingPetReply = null;
            replacedPetRound = !string.IsNullOrEmpty(pendingPetRound) ? pendingPetRound : (GetField(owner, "DialogueRoundId") as string);
            pendingPetRound = null;
            if (owner == null) return;
            if (bridgeHost != null)
            {
                if (!stopped) bridgeHost.SupersedePetReplyHandle(owner);
                MsgTrack row;
                if (!tracked.TryGetValue(owner, out row)) tracked[owner] = row = new MsgTrack();
                row.Skip = true;
                return;
            }
            if (form == null) return;
            Form f = form as Form;
            Action cancel = delegate {
                if (!Available(f)) return;
                CallMethod(form, "SupersedePetReply", owner);
                MsgTrack row;
                if (!tracked.TryGetValue(owner, out row)) tracked[owner] = row = new MsgTrack();
                row.Skip = true;
            };
            if (f != null && f.InvokeRequired) f.Invoke(cancel); else cancel();
        }

        bool MatchesPending(object msg, string roundId)
        {
            if (pendingPetReply == null) return true; // older hosts/terminal commands have no reply handle
            if (ReferenceEquals(pendingPetReply, msg)) return true;
            string expected = !string.IsNullOrEmpty(pendingPetRound) ? pendingPetRound : (GetField(pendingPetReply, "DialogueRoundId") as string);
            string actual = !string.IsNullOrEmpty(roundId) ? roundId : (GetField(msg, "DialogueRoundId") as string);
            return !string.IsNullOrEmpty(expected) && expected == actual;
        }

        DateTime lastUserTurnAt = DateTime.MinValue;
        DateTime forceProactiveUntil = DateTime.MinValue;
        string lastPlayedAudioPath = "";
        volatile bool stopped;
        int voicePending;

        internal void Stop() { stopped = true; }

        bool Available(Form f)
        {
            return !stopped && (f == null || (!f.IsDisposed && !f.Disposing && f.IsHandleCreated));
        }

        void PlayOnUi(Form f, Action play)
        {
            if (!Available(f)) return;
            if (f != null && f.InvokeRequired)
                f.BeginInvoke((Action)delegate { if (Available(f)) play(); });
            else play();
        }

        static readonly Regex MemeTagRegex = new Regex(@"\[(?:发了)?表情包[^\]]*\]", RegexOptions.Compiled);
        static readonly Regex MultiSpaceRegex = new Regex(@"[ \t]{2,}", RegexOptions.Compiled);

        internal static string StripMemeTags(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string cleaned = MemeTagRegex.Replace(text, "");
            cleaned = MultiSpaceRegex.Replace(cleaned, " ").Trim();
            return cleaned;
        }

        static bool IsAudioFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string ext = Path.GetExtension(path);
            return string.Equals(ext, ".wav", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ext, ".mp3", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ext, ".ogg", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ext, ".m4a", StringComparison.OrdinalIgnoreCase);
        }

        static object GetField(object target, string name)
        {
            if (target == null) return null;
            FieldInfo fi = target.GetType().GetField(name, Flags);
            return fi != null ? fi.GetValue(target) : null;
        }

        static void SetField(object target, string name, object value)
        {
            if (target == null) return;
            FieldInfo fi = target.GetType().GetField(name, Flags);
            if (fi != null) fi.SetValue(target, value);
        }

        static object CallMethod(object target, string name, params object[] args)
        {
            if (target == null) return null;
            MethodInfo mi = target.GetType().GetMethod(name, Flags);
            return mi != null ? mi.Invoke(target, args) : null;
        }

        internal void MarkSelfPushed(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            DateTime now = DateTime.UtcNow;
            selfPushes.Add(new KeyValuePair<string, DateTime>(text.Trim(), now));
            for (int i = selfPushes.Count - 1; i >= 0; i--)
            {
                if ((now - selfPushes[i].Value).TotalSeconds > 20)
                    selfPushes.RemoveAt(i);
            }
        }

        bool ConsumeSelfPushed(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            string t = text.Trim();
            DateTime now = DateTime.UtcNow;
            for (int i = selfPushes.Count - 1; i >= 0; i--)
            {
                if ((now - selfPushes[i].Value).TotalSeconds > 20)
                {
                    selfPushes.RemoveAt(i);
                    continue;
                }
                if (t == selfPushes[i].Key || t.EndsWith(selfPushes[i].Key, StringComparison.Ordinal))
                {
                    selfPushes.RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        internal bool SpeakShortLineAsync(object form, string text, Action<string> log = null)
        {
            if ((bridgeHost == null && form == null) || string.IsNullOrWhiteSpace(text)) return false;
            try
            {
                int vm;
                if (bridgeHost != null) vm = bridgeHost.VoiceMode;
                else
                {
                    object vmObj = GetField(form, "voiceMode");
                    vm = vmObj is int ? (int)vmObj : 0;
                }
                if (vm <= 0) return false;
            }
            catch { return false; }

            string line = text.Trim();
            Form f = form as Form;
            if (!Available(f) || System.Threading.Interlocked.CompareExchange(ref voicePending, 1, 0) != 0) return false;
            var worker = new System.Threading.Thread((System.Threading.ThreadStart)delegate
            {
                try
                {
                    if (!Available(f)) return;
                    string wav = bridgeHost != null ? bridgeHost.SynthesizeVoiceWav(line) : (CallMethod(form, "VoiceWav", line) as string);
                    if (string.IsNullOrEmpty(wav) || !File.Exists(wav)) return;
                    if (bridgeHost != null)
                    {
                        if (!stopped) bridgeHost.PlayVoiceBar(wav, true);
                        return;
                    }
                    Action play = delegate
                    {
                        try { CallMethod(form, "StartVoiceBarOnUi", wav, true); }
                        catch { }
                    };
                    PlayOnUi(f, play);
                }
                catch (Exception ex)
                {
                    if (log != null) { try { log("[Lanxi] SpeakShortLine error: " + ex.GetType().Name); } catch { } }
                }
                finally { System.Threading.Interlocked.Exchange(ref voicePending, 0); }
            }) { IsBackground = true };
            try { worker.Start(); return true; }
            catch { System.Threading.Interlocked.Exchange(ref voicePending, 0); return false; }
        }

        internal bool IsHostChatBusy(object form)
        {
            if (bridgeHost != null) return bridgeHost.IsChatBusy;
            if (form == null) return false;
            try
            {
                object v = GetField(form, "chatBusy");
                return v is int && (int)v > 0;
            }
            catch { return false; }
        }

        internal bool IsVoicePlaying(object form)
        {
            if (bridgeHost != null) return bridgeHost.IsVoicePlaying;
            if (form == null) return false;
            try
            {
                object v = GetField(form, "voiceBarPlaying");
                return v is bool && (bool)v;
            }
            catch { return false; }
        }

        internal void EnsureVoicePlaying(object form, string audioPath)
        {
            if ((bridgeHost == null && form == null) || string.IsNullOrEmpty(audioPath) || !File.Exists(audioPath)) return;
            if (string.Equals(lastPlayedAudioPath, audioPath, StringComparison.OrdinalIgnoreCase)) return;

            if (bridgeHost != null)
            {
                if (stopped) return;
                if (bridgeHost.IsVoicePlaying && string.Equals(bridgeHost.CurrentVoicePath, audioPath, StringComparison.OrdinalIgnoreCase))
                {
                    lastPlayedAudioPath = audioPath;
                    return;
                }
                lastPlayedAudioPath = audioPath;
                bridgeHost.PlayVoiceBar(audioPath, true);
                return;
            }

            Form f = form as Form;
            Action play = delegate
            {
                try
                {
                    string curPath = (GetField(form, "voiceBarPath") as string) ?? "";
                    bool playing = IsVoicePlaying(form);
                    if (playing && string.Equals(curPath, audioPath, StringComparison.OrdinalIgnoreCase))
                    {
                        lastPlayedAudioPath = audioPath;
                        return;
                    }
                    lastPlayedAudioPath = audioPath;
                    CallMethod(form, "StartVoiceBarOnUi", audioPath, true);
                }
                catch { }
            };

            try
            {
                PlayOnUi(f, play);
            }
            catch { }
        }

        internal bool IsHostWindowFocused(object form)
        {
            Form f = form as Form;
            if (f == null || f.IsDisposed || !f.Visible || f.WindowState == FormWindowState.Minimized)
                return false;
            try
            {
                return GetForegroundWindow() == f.Handle;
            }
            catch { return false; }
        }
    }
}
