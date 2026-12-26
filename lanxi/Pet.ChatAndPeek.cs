using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace Lanxi
{
    internal sealed partial class Pet
    {
        readonly List<KeyValuePair<string, string>> history = new List<KeyValuePair<string, string>>();

        internal void ClearChat()
        {
            history.Clear();
        }

        // Only unanswered local user input is carried into the replacement. Never keep an
        // obsolete assistant answer, or silently lose the sentence being corrected.
        readonly List<string> pendingLocalUsers = new List<string>();

        internal void ReplaceAndSend(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            var carry = new List<string>(pendingLocalUsers);
            if (busy && waitingMainChat) Bridge.SupersedePending(Host.Form);
            ForgetRequest(null);
            SendCore(text, carry);
        }

        internal void ForgetRequest(string reason)
        {
            requestId++;
            pendingLocalUsers.Clear();
            busy = false;
            waitingMainChat = false;
            SetAct(Act.Idle, 0f);
            if (!string.IsNullOrEmpty(reason) && chat != null && chat.Visible)
            {
                chat.Add(false, reason);
                chat.Invalidate();
            }
        }

        internal static string[] PreparePetInput(List<string> pending, List<string> carry, string text)
        {
            pending.Clear();
            if (carry != null) pending.AddRange(carry);
            pending.Add(text);
            if (pending.Count > 16) pending.RemoveRange(0, pending.Count - 16);
            return pending.ToArray();
        }

        internal void Send(string text) { SendCore(text, null); }

        void SendCore(string text, List<string> carry)
        {
            if (string.IsNullOrWhiteSpace(text) || busy) return;
            pendingLocalUsers.Clear();
            Motion.CancelAutonomous(Art);

            if (chat != null && chat.Visible) chat.Add(true, text);

            if (SyncMainChatEnabled())
            {
                string err;
                if (Bridge.SendUserToMainChat(Host.Form, text, out err, delegate(string m) { Host.Log(m); }))
                {
                    busy = true;
                    waitingMainChat = true;
                    busySince = DateTime.UtcNow;
                    SetAct(Act.Talk, 2.0f);
                    State.Hearts = Math.Min(100, State.Hearts + 1);
                    SaveState();
                    return;
                }
                if (!string.IsNullOrEmpty(err))
                {
                    SetAct(Act.Pout, 2.0f);
                    if (chat != null && chat.Visible) chat.Add(false, err);
                    else Say(err);
                    return;
                }
            }

            if (!Dialogue.Online(Host.Form))
            {
                if (chat != null && chat.Visible) chat.Add(false, "Dualis 模型还没上线或未连接哦~");
                return;
            }

            int ticket = ++requestId;
            busy = true;
            waitingMainChat = false;
            busySince = DateTime.UtcNow;
            SetAct(Act.Talk, 0f);

            var snapshot = new List<KeyValuePair<string, string>>(history);
            var currentUsers = PreparePetInput(pendingLocalUsers, carry, text);
            foreach (string user in currentUsers) snapshot.Add(new KeyValuePair<string, string>("user", user));
            if (snapshot.Count > 16) snapshot.RemoveRange(0, snapshot.Count - 16);

            string sys = Dialogue.Prompt(Host.Persona(), State.Fullness, State.Hearts);
            ThreadPool.QueueUserWorkItem(delegate
            {
                string reply = "";
                try
                {
                    reply = Dialogue.Clean(Host.AskModelMessages(sys, snapshot, 0.72, 650));
                }
                catch { }

                PostToSelf(delegate
                {
                    if (ticket != requestId) return;
                    busy = false;
                    pendingLocalUsers.Clear();
                    reply = DesktopBridge.StripMemeTags(reply);
                    if (string.IsNullOrWhiteSpace(reply))
                    {
                        SetAct(Act.Pout, 2.2f);
                        string err = "信号好像卡住了，没连上模型呢…";
                        if (chat != null && chat.Visible) chat.Add(false, err);
                        else Say(err);
                        return;
                    }

                    foreach (string user in currentUsers) history.Add(new KeyValuePair<string, string>("user", user));
                    history.Add(new KeyValuePair<string, string>("assistant", reply));
                    if (history.Count > 16) history.RemoveRange(0, history.Count - 16);

                    State.Hearts = Math.Min(100, State.Hearts + 1);
                    SaveState();
                    Art.SpawnBurst(0, 3, LogicalW * 0.5f, 65f);
                    SetAct(Act.Talk, 2.8f);

                    if (chat != null && chat.Visible)
                    {
                        chat.Add(false, reply);
                        chat.Invalidate();
                    }
                    else
                    {
                        Say(reply);
                    }
                });
            });
        }

        string FormatSilentTrail()
        {
            if (recentSilentTrail.Count == 0) return "";
            return string.Join("\n", recentSilentTrail.ToArray());
        }

        void RecordSilentTrail(string fact)
        {
            string clean = (fact ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (clean.Length == 0) return;
            if (clean.Length > 60) clean = clean.Substring(0, 60) + "…";
            recentSilentTrail.Add("[" + DateTime.Now.ToString("HH:mm") + "] " + clean);
            if (recentSilentTrail.Count > 3)
                recentSilentTrail.RemoveAt(0);
        }

        internal void BeginRead(bool isAuto, string optionalQuestion = "", string triggerReason = "")
        {
            if (IsDisposed || Disposing || !Visible || (isAuto && (State.HiddenOnEdge || slidingToEdge))) return;
            if (busy || !VisionEnabled())
            {
                if (!isAuto) Say("看屏幕功能当前已关闭，可在插件配置里打开哦~");
                return;
            }
            if (!Dialogue.Online(Host.Form))
            {
                if (!isAuto) Say("先在 Dualis 开启模型连接再看屏幕哦~");
                return;
            }

            Vision v = Vision.Find(Host.Form, Host.Config("visionCode", ""));
            if (v == null)
            {
                if (!isAuto) Say("没有找到可用的视觉（图片）模型，请在主程序里配一个哦~");
                return;
            }

            PresenceSnapshot snap = PresenceMonitor.Snapshot(180, 600);
            if (!PresenceMonitor.CanCapture(snap, isAuto)) return;

            Bitmap screenBmp = null;
            try
            {
                screenBmp = ScreenPeek.CaptureFullScreen(Screen.FromHandle(Handle));
            }
            catch { }

            if (screenBmp == null)
            {
                if (!isAuto) Say("哎呀，这次没截到屏幕画面…");
                return;
            }

            if (!PresenceMonitor.CanCapture(PresenceMonitor.Snapshot(180, 600), isAuto))
            {
                screenBmp.Dispose();
                return;
            }
            Motion.CancelAutonomous(Art);
            if (isAuto) lastAutoPeekAttemptAt = DateTime.UtcNow;
            ScheduleNextAutoPeek();
            int ticket = ++requestId;
            busy = true;
            waitingMainChat = false;
            busySince = DateTime.UtcNow;
            if (!State.HiddenOnEdge) SetAct(Act.Glance, 0f);

            string prompt = ScreenPeek.BuildVisionObservePrompt(snap, isAuto, triggerReason, FormatSilentTrail());
            double idleSnap = snap.IdleSeconds;
            string qCopy = (optionalQuestion ?? "").Trim();
            string trigCopy = (triggerReason ?? "").Trim();

            ThreadPool.QueueUserWorkItem(delegate
            {
                string rawObs = "";
                try
                {
                    rawObs = (v.Ask(screenBmp, prompt, 260) ?? "").Trim();
                }
                catch { }
                finally
                {
                    screenBmp.Dispose();
                }

                PostToSelf(delegate
                {
                    if (ticket != requestId) return;
                    bool shouldSpeak;
                    string observation;
                    ScreenPeek.ParseVisionObservation(rawObs, isAuto, out shouldSpeak, out observation);
                    observation = DesktopBridge.StripMemeTags(observation);

                    if (string.IsNullOrWhiteSpace(observation))
                    {
                        busy = false;
                        waitingMainChat = false;
                        SetAct(Act.Idle, 0f);
                        if (!isAuto) Say("图片模型这次没有返回内容，待会再试试吧~");
                        return;
                    }

                    if (!VisionEnabled() || (isAuto && (!AutoPeekEnabled() || State.HiddenOnEdge || slidingToEdge
                        || !PresenceMonitor.CanCapture(PresenceMonitor.Snapshot(180, 600), true))))
                    {
                        ForgetRequest(null);
                        return;
                    }
                    Presence.MarkPeekCompleted(idleSnap);
                    RecordSilentTrail(observation);

                    if (isAuto && !shouldSpeak)
                    {
                        busy = false;
                        waitingMainChat = false;
                        Art.Impulse(1.04f, 0.96f, 0f);
                        Art.SpawnTag("…", Art.FacingRight ? 168f : 88f, 66f);
                        if (!State.HiddenOnEdge) SetAct(Act.Glance, 1.8f);
                        return;
                    }

                    State.PeekCount++;
                    State.Hearts = Math.Min(100, State.Hearts + 1);
                    SaveState();

                    string wire = ScreenPeek.BuildSplitBrainWire(observation, qCopy, isAuto, trigCopy, currentMediaTitle, ShortVoiceEnabled());
                    string raw = qCopy.Length > 0 ? qCopy : observation;
                    string err;
                    if (Bridge.TriggerScreenPeekSplitBrain(Host.Form, wire, raw, qCopy, isAuto, out err, delegate(string m) { Host.Log(m); }))
                    {
                        busy = true;
                        waitingMainChat = true;
                        busySince = DateTime.UtcNow;
                        Art.Impulse(1.06f, 0.94f, -3f);
                        if (!State.HiddenOnEdge) SetAct(Act.Talk, 2.5f);
                        if (qCopy.Length > 0 && chat != null && chat.Visible)
                        {
                            chat.Add(true, qCopy);
                            chat.Invalidate();
                        }
                        return;
                    }

                    // Fallback if host split-brain is unavailable
                    busy = false;
                    waitingMainChat = false;
                    Art.Impulse(1.08f, 0.92f, -4f);
                    Art.SpawnBurst(1, 4, LogicalW * 0.5f, 58f);
                    if (!State.HiddenOnEdge) SetAct(Act.Talk, 3.0f);

                    string shown = !string.IsNullOrEmpty(err) && !isAuto ? err : observation;
                    if (isAuto) NotifyProactiveMessage(shown, null);
                    else if (chat != null && chat.Visible) { chat.Add(false, shown); chat.Invalidate(); }
                    else Say(shown);
                });
            });
        }

        void RunIdleScheduler()
        {
            if (busy || dragging || Sleeping) return;
            DateTime now = DateTime.UtcNow;

            if (AutoPeekEnabled() && VisionEnabled() && !State.HiddenOnEdge && now >= nextAutoPeekAt)
            {
                ScheduleNextAutoPeek();
                if (!Dialogue.Online(Host.Form)) return;

                PresenceSnapshot snap;
                string skipReason;
                if (Presence.ShouldAutoPeekNow(out snap, out skipReason))
                {
                    BeginRead(true);
                    return;
                }
            }

            if (IdleChatterEnabled() && !State.HiddenOnEdge && now >= nextIdleLineAt)
            {
                nextIdleLineAt = now.AddMinutes(9 + rng.Next(10));
                if (PresenceMonitor.GetIdleSeconds() < 120)
                {
                    SetAct(Act.Talk, 2.2f);
                    Art.SpawnBurst(1, 2, LogicalW * 0.5f, 65f);
                    Say(IdleChatterLines[rng.Next(IdleChatterLines.Length)]);
                }
            }
        }

        void ScheduleNextAutoPeek()
        {
            int avgMin = PeekIntervalMinutes();
            double factor = 1.25 + rng.NextDouble() * 0.65;
            nextAutoPeekAt = DateTime.UtcNow.AddMinutes(Math.Max(8.0, avgMin * factor));
        }

        void PostToSelf(Action work)
        {
            try
            {
                if (!IsDisposed && IsHandleCreated)
                    BeginInvoke((Action)delegate
                    {
                        if (!IsDisposed && !Disposing && Visible) work();
                    });
            }
            catch { }
        }
    }
}
