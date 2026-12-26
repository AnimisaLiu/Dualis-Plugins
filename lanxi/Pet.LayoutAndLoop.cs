using System;
using System.Drawing;
using System.Windows.Forms;

namespace Lanxi
{
    internal sealed partial class Pet
    {
        Size TargetWindowSize()
        {
            float s = TotalScale;
            return State.HiddenOnEdge
                ? new Size(Px(EdgeLogicalW * s), Px(EdgeLogicalH * s))
                : new Size(Px(LogicalW * s), Px(LogicalH * s));
        }

        void UpdateWindowExtent()
        {
            Size target = TargetWindowSize();
            if (Size != target) Size = target;
        }

        void PlaceInitial()
        {
            Rectangle area = Screen.PrimaryScreen != null ? Screen.PrimaryScreen.WorkingArea : new Rectangle(0, 0, 1920, 1080);
            if (State.HiddenOnEdge)
            {
                PlaceAtEdge();
                return;
            }
            // Self-heal old corrupt PetY<=6 (floating stuck at top-right corner) onto taskbar floor
            bool badSaved = State.PetY <= 6 || State.PetX < area.Left || State.PetX > area.Right - 48;
            int x = !badSaved && State.PetX >= 0 ? State.PetX : area.Right - Width - Px(42 * TotalScale);
            int y = !badSaved && State.PetY > 6 ? State.PetY : area.Bottom - Height;
            Location = ClampToWorkingArea(x, y, Width, Height);
            if (badSaved)
            {
                State.PetX = Location.X;
                State.PetY = Location.Y;
                SaveState();
            }
        }

        Point ClampToWorkingArea(int x, int y, int w, int h)
        {
            Rectangle area = Screen.FromPoint(new Point(x + w / 2, y + h / 2)).WorkingArea;
            int cx = Math.Max(area.Left, Math.Min(area.Right - w, x));
            int cy = Math.Max(area.Top, Math.Min(area.Bottom - h, y));
            return new Point(cx, cy);
        }

        void PlaceAtEdge()
        {
            Rectangle area = Screen.FromHandle(Handle).WorkingArea;
            int y = State.EdgeY >= 0 ? State.EdgeY : Location.Y + (Height - Px(EdgeLogicalH * TotalScale)) / 2;
            y = Math.Max(area.Top + 20, Math.Min(area.Bottom - Height - 20, y));
            int x = State.EdgeRight ? (area.Right - Width) : area.Left;
            Location = new Point(x, y);
        }

        internal void OnMotionPositionChanged(Point pt)
        {
            State.PetX = pt.X;
            State.PetY = pt.Y;
            SaveState();
        }

        internal void ClearUnread()
        {
            if (unreadCount > 0)
            {
                unreadCount = 0;
                lastAlertPreview = "";
                RenderNow();
            }
        }

        internal void HideToEdge(bool? forceRight = null)
        {
            if (State.HiddenOnEdge || slidingToEdge) return;
            Motion.CancelAutonomous(Art);
            speech.Hide();
            if (chat != null && chat.Visible) chat.Dismiss();

            Rectangle area = Screen.FromHandle(Handle).WorkingArea;
            State.PetX = Location.X;
            State.PetY = Location.Y;
            bool right = forceRight.HasValue ? forceRight.Value : (Location.X + Width / 2 > area.Left + area.Width / 2);

            slidingToEdge = true;
            slideTargetRight = right;
            slideStartX = Location.X;
            slideTargetX = right ? (area.Right - Px(28 * TotalScale)) : (area.Left - Width + Px(28 * TotalScale));
            slideProgress = 0f;
            Art.SetFacing(!right);
        }

        void FinishHideToEdge()
        {
            slidingToEdge = false;
            State.EdgeRight = slideTargetRight;
            State.EdgeY = Location.Y + Height / 2;
            State.HiddenOnEdge = true;

            UpdateWindowExtent();
            PlaceAtEdge();
            SaveState();
            RenderNow();
        }

        internal void RestoreFromEdge(string customGreeting = null)
        {
            if (!State.HiddenOnEdge) return;
            slidingToEdge = false;
            autoDockedForFullscreen = false;
            Rectangle area = Screen.FromHandle(Handle).WorkingArea;
            int prevY = Location.Y;
            bool wasRight = State.EdgeRight;
            State.HiddenOnEdge = false;
            UpdateWindowExtent();

            int x = wasRight ? (area.Right - Width - Px(28 * TotalScale)) : (area.Left + Px(28 * TotalScale));
            int y = Math.Max(area.Top, Math.Min(area.Bottom - Height, prevY - Height / 3));
            Location = new Point(x, y);
            State.PetX = x;
            State.PetY = y;

            Art.SetFacing(!wasRight);
            Art.Impulse(1.14f, 0.86f, -12f);
            Art.SpawnBurst(0, 4, LogicalW * 0.5f, LogicalH * 0.35f);
            Interact(Act.Happy, string.IsNullOrEmpty(customGreeting) ? "呜哇~ 被主人揪着尾巴拉出来啦！" : customGreeting);
            SaveState();
            RenderNow();
        }

        internal void SetAct(Act next, float durationSec = 0f)
        {
            act = next;
            actStarted = DateTime.UtcNow;
            actDuration = durationSec;
        }

        void OnAnimTick(object sender, EventArgs e)
        {
            if (IsDisposed || !Visible) return;
            float dt = Math.Min(0.05f, animTimer.Interval / 1000f);
            float actElapsed = (float)(DateTime.UtcNow - actStarted).TotalSeconds;

            if (actDuration > 0f && actElapsed >= actDuration && !dragging && act != Act.Sleep)
            {
                act = Act.Idle;
                actDuration = 0f;
                actStarted = DateTime.UtcNow;
                Art.SetPokeGlass(0f, 0f);
            }

            // Bounds.Contains keeps hover toolbar visible smoothly even while cursor crosses sky gap
            Point cursorPos = Cursor.Position;
            hovered = !dragging && !slidingToEdge && Bounds.Contains(cursorPos);
            if (!pointerDown && !State.HiddenOnEdge && hovered && toolbarAlpha >= 0.25f)
            {
                int th = HitToolbar(PointToClient(cursorPos));
                if (hoverTool != th)
                {
                    hoverTool = th;
                    Cursor = th >= 0 ? Cursors.Hand : Cursors.Default;
                }
            }
            else if (!hovered && hoverTool != -1)
            {
                hoverTool = -1;
            }

            if (slidingToEdge)
            {
                slideProgress = Math.Min(1f, slideProgress + dt / 0.19f);
                float ease = slideProgress * slideProgress * (3f - 2f * slideProgress);
                int nx = (int)Math.Round(slideStartX + (slideTargetX - slideStartX) * ease);
                Location = new Point(nx, Location.Y);
                if (slideProgress >= 1f)
                {
                    FinishHideToEdge();
                    return;
                }
            }
            else if (!State.HiddenOnEdge && !dragging)
            {
                bool speakingNow = Bridge.IsVoicePlaying(Host.Form);
                bool canActFreely = !busy && act == Act.Idle && !speakingNow;
                bool canTrackGaze = !busy && act != Act.Sleep && act != Act.Flip;
                Point loc = Location;
                Motion.Update(dt, this, Art, TotalScale, WalkEnabled(), GazeEnabled(), canActFreely, canTrackGaze, hovered, ComputeSleepyLevel(), ref loc);
                if (loc != Location)
                {
                    Location = loc;
                    if (chat != null && chat.Visible) chat.Place();
                }
            }

            float targetTb = (hovered && !State.HiddenOnEdge && !dragging && !slidingToEdge && act != Act.Sleep && act != Act.PokeGlass) ? 1f : 0f;
            toolbarAlpha += (targetTb - toolbarAlpha) * Math.Min(1f, dt * 15f);
            if (Math.Abs(targetTb - toolbarAlpha) < 0.01f) toolbarAlpha = targetTb;

            Art.Update(dt, act, actElapsed);
            RenderNow();
        }

        void OnBridgeTick(object sender, EventArgs e)
        {
            if (IsDisposed || !Visible || Host == null) return;

            bool voiceNow = PetVoiceEnabled() && Bridge.IsVoicePlaying(Host.Form);
            Art.SetVoiceTalking(voiceNow);

            if (unreadCount > 0 && Bridge.IsHostWindowFocused(Host.Form))
                ClearUnread();

            // Prevent busy lockup when Dualis responds via meme_only or completes silently
            if (busy && waitingMainChat && busySince != DateTime.MinValue)
            {
                double waitSec = (DateTime.UtcNow - busySince).TotalSeconds;
                if ((waitSec > 2.2 && !Bridge.IsHostChatBusy(Host.Form)) || waitSec > 45.0)
                {
                    busy = false;
                    waitingMainChat = false;
                }
            }

            var events = Bridge.Poll(Host.Form, PetVoiceEnabled());
            for (int i = 0; i < events.Count; i++)
            {
                var ev = events[i];
                if (ev.Kind == BridgeEventKind.UserText)
                {
                    if (chat != null && chat.Visible)
                        chat.Add(true, ev.Text);
                }
                else if (ev.Kind == BridgeEventKind.BotReply)
                {
                    if (waitingMainChat && ev.SettlesPending)
                    {
                        busy = false;
                        waitingMainChat = false;
                    }
                    Art.SpawnBurst(0, 3, LogicalW * 0.5f, 70f);
                    SetAct(Act.Talk, 2.8f);
                    ReactToMindOs(ev.MindOs, ev.Text);

                    if (chat != null && chat.Visible)
                        chat.Add(false, ev.Text);
                    else if (!State.HiddenOnEdge)
                        Say(ev.Text);
                }
                else if (ev.Kind == BridgeEventKind.BotProactive)
                {
                    NotifyProactiveMessage(ev.Text, ev.AudioPath, ev.MindOs);
                }
            }
        }

        void OnLogicTick(object sender, EventArgs e)
        {
            if (IsDisposed || !Visible) return;
            tickSec++;

            if (focusLeft > 0)
            {
                focusLeft--;
                if (focusLeft == 0)
                {
                    State.FocusTotalMin += 25;
                    State.Hearts = Math.Min(100, State.Hearts + 4);
                    SaveState();
                    Art.SpawnBurst(0, 5, LogicalW * 0.5f, 80f);
                    Interact(Act.Happy, "25 分钟专注完成啦~ 喝口水伸个懒腰吧！");
                }
                if (chat != null && chat.Visible) chat.Invalidate();
            }

            // Gentle awake hunger clock (~1% every 75s -> triggers autonomous snack at <=45%)
            if (tickSec % 75 == 0 && act != Act.Sleep && act != Act.Eat && State.Fullness > 15)
            {
                State.Fullness = Math.Max(15, State.Fullness - 1);
                SaveState();
                if (chat != null && chat.Visible) chat.Invalidate();
            }

            double idleSec = PresenceMonitor.GetIdleSeconds();
            if (tickSec % 5 == 0 || autoSlept) workstationLocked = PresenceMonitor.IsWorkstationLocked();
            bool locked = workstationLocked;
            if ((idleSec >= 600 || locked) && act != Act.Sleep && !dragging && !busy && !Motion.IsFalling)
            {
                Motion.CancelAutonomous(Art);
                autoSlept = true;
                SetAct(Act.Sleep, 0f);
                speech.Hide();
            }
            else if (autoSlept && act == Act.Sleep && idleSec < 2.0 && !locked)
            {
                autoSlept = false;
                SetAct(Act.Talk, 2.2f);
                Art.Impulse(1.08f, 0.92f, -6f);
                Say("主人回来啦~ 刚才蓝汐差点睡着了呢。");
            }

            if (speech.Visible && DateTime.UtcNow >= speechUntil)
                speech.Hide();

            // Late-night & 2h continuous fatigue coupling
            float sleepy = ComputeSleepyLevel();
            Art.SetSleepy(sleepy);

            // Media / music groove coupling
            if (tickSec % 4 == 0)
            {
                MediaState ms = MediaDetector.Detect();
                currentMediaTitle = ms.Playing ? (ms.AppName + "：" + ms.TrackTitle) : "";
                Art.SetMusicGroove(ms.Playing && !Sleeping && !busy && !State.HiddenOnEdge);
            }

            if (tickSec % 2 == 0)
            {
                // Auto fullscreen retreat & graceful return ("全屏游戏/视频自动识趣退边")
                if (AutoFsHideEnabled() && !dragging && !busy)
                {
                    PresenceSnapshot fsSnap = PresenceMonitor.Snapshot(180, 600);
                    if (fsSnap.Kind != PresenceKind.Locked)
                    {
                        if (!State.HiddenOnEdge && fsSnap.IsFullscreen)
                        {
                            fsEnterSec += 2;
                            fsExitSec = 0;
                            if (fsEnterSec >= 4)
                            {
                                fsEnterSec = 0;
                                autoDockedForFullscreen = true;
                                HideToEdge();
                                return;
                            }
                        }
                        else if (State.HiddenOnEdge && autoDockedForFullscreen && !fsSnap.IsFullscreen)
                        {
                            fsExitSec += 2;
                            fsEnterSec = 0;
                            if (fsExitSec >= 3)
                            {
                                fsExitSec = 0;
                                RestoreFromEdge("打完啦？蓝汐悄悄探头回来咯~");
                                return;
                            }
                        }
                        else
                        {
                            if (!fsSnap.IsFullscreen) fsEnterSec = 0;
                            else fsExitSec = 0;
                        }
                    }
                }

                if (AutoPeekEnabled() && VisionEnabled() && !busy && !dragging && !Sleeping && !State.HiddenOnEdge)
                {
                    SceneTrigger trig = Presence.PollSceneTrigger();
                    if (trig != null && trig.Kind != SceneEventKind.None && Dialogue.Online(Host.Form))
                    {
                        if ((DateTime.UtcNow - lastAutoPeekAttemptAt).TotalMinutes >= 10.0)
                        {
                            BeginRead(true, "", trig.Reason);
                            return;
                        }
                    }
                }
            }

            if (tickSec % 12 == 0)
                RunIdleScheduler();
        }
    }
}
