using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using DSPlugin;

namespace Lanxi
{
    internal sealed partial class DesktopBridge
    {
        List<object> SnapshotTail(object form, int maxCount)
        {
            var result = new List<object>();
            if (form == null) return result;
            try
            {
                object chatLock = GetField(form, "chatLock");
                IList chat = GetField(form, "chat") as IList;
                if (chat == null) return result;

                if (chatLock != null)
                {
                    lock (chatLock)
                    {
                        int start = Math.Max(0, chat.Count - maxCount);
                        for (int i = start; i < chat.Count; i++)
                            result.Add(chat[i]);
                    }
                }
                else
                {
                    int start = Math.Max(0, chat.Count - maxCount);
                    for (int i = start; i < chat.Count; i++)
                        result.Add(chat[i]);
                }
            }
            catch { }
            return result;
        }

        static void InspectMessage(object msg, out bool divider, out bool me, out string text, out string speechText, out string mindOs, out bool isMeme, out string audioPath)
        {
            divider = false;
            me = false;
            text = "";
            speechText = "";
            mindOs = "";
            isMeme = false;
            audioPath = null;

            if (msg == null) return;
            object dv = GetField(msg, "Divider");
            divider = dv is bool && (bool)dv;
            if (divider) return;

            object m = GetField(msg, "Me");
            me = m is bool && (bool)m;
            text = (GetField(msg, "Text") as string) ?? "";
            speechText = (GetField(msg, "SpeechText") as string) ?? "";
            mindOs = (GetField(msg, "MindOs") as string) ?? "";

            bool hasImgAtt = false;
            IList atts = GetField(msg, "Atts") as IList;
            if (atts != null)
            {
                for (int i = 0; i < atts.Count; i++)
                {
                    object a = atts[i];
                    if (a == null) continue;
                    object isImgObj = GetField(a, "IsImage");
                    bool isImg = isImgObj is bool && (bool)isImgObj;
                    string path = (GetField(a, "Path") as string) ?? "";
                    if (isImg) hasImgAtt = true;
                    else if (IsAudioFile(path)) audioPath = path;
                }
            }

            if (string.IsNullOrWhiteSpace(text) && (hasImgAtt || speechText.StartsWith("[发了表情包", StringComparison.Ordinal) || speechText.StartsWith("[表情包", StringComparison.Ordinal)))
            {
                isMeme = true;
            }
        }

        List<DesktopChatEntry> SnapshotEntries(object form, int maxCount)
        {
            if (bridgeHost != null)
            {
                try { return bridgeHost.SnapshotChatTail(maxCount) ?? new List<DesktopChatEntry>(); }
                catch { return new List<DesktopChatEntry>(); }
            }
            var raw = SnapshotTail(form, maxCount);
            var list = new List<DesktopChatEntry>(raw.Count);
            for (int i = 0; i < raw.Count; i++)
            {
                object msg = raw[i];
                if (msg == null) continue;
                bool div, me, isMeme;
                string txt, spTxt, mOs, audio;
                InspectMessage(msg, out div, out me, out txt, out spTxt, out mOs, out isMeme, out audio);
                list.Add(new DesktopChatEntry
                {
                    Handle = msg,
                    Divider = div,
                    IsUser = me,
                    Text = txt,
                    SpeechText = spTxt,
                    MindOs = mOs,
                    IsMeme = isMeme,
                    AudioPath = audio ?? "",
                    DialogueRoundId = (GetField(msg, "DialogueRoundId") as string) ?? ""
                });
            }
            return list;
        }

        internal void SeedExisting(object form)
        {
            var tail = SnapshotEntries(form, 120);
            DateTime now = DateTime.UtcNow;
            for (int i = 0; i < tail.Count; i++)
            {
                var entry = tail[i];
                object msg = entry.Handle;
                if (msg == null) continue;
                bool div = entry.Divider, me = entry.IsUser, isMeme = entry.IsMeme;
                string txt = entry.Text, spTxt = entry.SpeechText, audio = entry.AudioPath;
                string clean = StripMemeTags(txt);
                if (string.IsNullOrWhiteSpace(clean) && !string.IsNullOrEmpty(audio) && !string.IsNullOrWhiteSpace(spTxt))
                    clean = StripMemeTags(spTxt);
                bool pendingBot = !me && !div && !isMeme && string.IsNullOrWhiteSpace(clean) && string.IsNullOrEmpty(audio);
                MsgTrack tr;
                if (!tracked.TryGetValue(msg, out tr))
                {
                    tr = new MsgTrack();
                    tracked[msg] = tr;
                }
                tr.LastText = clean;
                tr.ChangedAt = now;
                tr.DeliveredText = !pendingBot;
                tr.DeliveredAudio = !pendingBot;
                tr.Skip = div || isMeme;
            }
        }

        internal List<BridgeEvent> ReadRecentCleanHistory(object form, int limit)
        {
            var res = new List<BridgeEvent>();
            var tail = SnapshotEntries(form, Math.Max(limit * 2, 24));
            for (int i = 0; i < tail.Count; i++)
            {
                var entry = tail[i];
                if (entry.Divider || entry.IsMeme) continue;
                string clean = StripMemeTags(entry.Text);
                if (string.IsNullOrWhiteSpace(clean) && !string.IsNullOrEmpty(entry.AudioPath) && !string.IsNullOrWhiteSpace(entry.SpeechText))
                    clean = StripMemeTags(entry.SpeechText);
                if (string.IsNullOrWhiteSpace(clean)) continue;
                res.Add(new BridgeEvent
                {
                    Kind = entry.IsUser ? BridgeEventKind.UserText : BridgeEventKind.BotReply,
                    Text = clean,
                    AudioPath = entry.AudioPath
                });
            }
            if (res.Count > limit)
                res.RemoveRange(0, res.Count - limit);
            return res;
        }

        internal List<BridgeEvent> Poll(object form, bool directVoicePlay)
        {
            var events = new List<BridgeEvent>();
            var tail = SnapshotEntries(form, 18);
            DateTime now = DateTime.UtcNow;

            for (int i = 0; i < tail.Count; i++)
            {
                var entry = tail[i];
                object msg = entry.Handle;
                if (msg == null) continue;

                bool div = entry.Divider, me = entry.IsUser, isMeme = entry.IsMeme;
                string txt = entry.Text, spTxt = entry.SpeechText, mOs = entry.MindOs, audio = entry.AudioPath;

                MsgTrack tr;
                if (!tracked.TryGetValue(msg, out tr))
                {
                    tr = new MsgTrack
                    {
                        LastText = StripMemeTags(txt),
                        ChangedAt = now,
                        Skip = div || isMeme
                    };
                    tracked[msg] = tr;
                }

                if (div || isMeme || tr.Skip) continue;

                if (me)
                {
                    if (!tr.DeliveredText)
                    {
                        lastUserTurnAt = now;
                        tr.DeliveredText = true;
                        string cleanUser = StripMemeTags(txt);
                        if (!tr.SelfSent && !string.IsNullOrWhiteSpace(cleanUser))
                            events.Add(new BridgeEvent { Kind = BridgeEventKind.UserText, Text = cleanUser });
                    }
                    continue;
                }

                // Direct voice playback as soon as an audio attachment lands
                if (!tr.DeliveredAudio && !string.IsNullOrEmpty(audio) && File.Exists(audio))
                {
                    tr.DeliveredAudio = true;
                    if (directVoicePlay)
                        EnsureVoicePlaying(form, audio);
                }

                if (tr.DeliveredText) continue;

                string cleanBot = StripMemeTags(txt);
                if (string.IsNullOrWhiteSpace(cleanBot) && !string.IsNullOrEmpty(audio) && !string.IsNullOrWhiteSpace(spTxt))
                    cleanBot = StripMemeTags(spTxt);

                if (cleanBot != tr.LastText)
                {
                    tr.LastText = cleanBot;
                    tr.ChangedAt = now;
                }

                bool hasNewerItem = i < tail.Count - 1;
                bool settled = !string.IsNullOrWhiteSpace(cleanBot) && (hasNewerItem || (now - tr.ChangedAt).TotalMilliseconds >= 450);
                if (!settled) continue;

                tr.DeliveredText = true;
                if (ConsumeSelfPushed(cleanBot)) continue;

                bool settles = MatchesPending(msg, entry.DialogueRoundId);
                bool owned = pendingPetReply != null && settles;
                bool proactive = tr.ForceProactive || (!owned && ((now <= forceProactiveUntil && (now - lastUserTurnAt).TotalSeconds > 5) || (now - lastUserTurnAt).TotalSeconds > 70));
                events.Add(new BridgeEvent
                {
                    Kind = proactive ? BridgeEventKind.BotProactive : BridgeEventKind.BotReply,
                    Text = cleanBot,
                    AudioPath = audio,
                    SettlesPending = settles,
                    MindOs = mOs
                });
            }

            if (tracked.Count > 240)
            {
                // Prune older entries not in tail
                var keepSet = new HashSet<object>(new RefComparer());
                for (int i = 0; i < tail.Count; i++) if (tail[i].Handle != null) keepSet.Add(tail[i].Handle);
                var drop = new List<object>();
                foreach (var kv in tracked)
                {
                    if (!keepSet.Contains(kv.Key)) drop.Add(kv.Key);
                }
                for (int i = 0; i < drop.Count; i++) tracked.Remove(drop[i]);
            }

            return events;
        }
    }
}
