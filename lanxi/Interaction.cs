using System;
using System.Drawing;
using System.Windows.Forms;

namespace Lanxi
{
    internal sealed partial class Pet
    {
        static readonly string[] PatLines = new[]
        {
            "哼哼~ 再多摸两下也不是不行啦。",
            "唔哇，头顶的呆毛都被你摸翘起来了！",
            "主人的手暖呼呼的，最喜欢摸头了~",
            "诶嘿嘿…鲸鱼耳朵被顺毛好舒服！"
        };

        static readonly string[] TailLines = new[]
        {
            "呜哇！！尾巴很敏感不能乱戳啦！",
            "哼！再捏本鲸的大尾巴就要咬人了哦！",
            "呀！偷袭尾巴犯规啦笨蛋主人！",
            "鼓起腮帮子警告一次！"
        };

        static readonly string[] BodyLines = new[]
        {
            "在呢主人，今天心情怎么样呀？",
            "需要我看一眼屏幕帮你一起琢磨吗？点上面的小屏幕就行哦~",
            "呜姆，摇摇尾巴陪在主人旁边就是最开心的事。",
            "别盯太久电脑呀，记得喝口水。"
        };

        static readonly string[] IdleChatterLines = new[]
        {
            "主人要一直这样专注下去吗？需要我的时候随时叫我哦~",
            "晃晃尾巴…今天天气好吗？记得偶尔活动一下脖子！",
            "偷偷瞄一眼主人在忙啥…算了，还是乖乖蹲着陪你吧。",
            "唔…晃晃脚丫等主人理我~"
        };

        static readonly string[] SelfEatLines = new[]
        {
            "唔…肚子咕咕叫了，蓝汐自己掏出白饭团啃啃！啊呜~",
            "主人太忙啦，本鲸自己先开饭咯，香喷喷的白饭最幸福！",
            "饿了~ 摸出藏好的海苔饭团偷吃一口，唔姆唔姆~"
        };

        internal void Say(string text, bool showEvenWhenHidden = false)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            if (State.HiddenOnEdge && !showEvenWhenHidden) return;
            string clean = DesktopBridge.StripMemeTags(text).Trim();
            if (clean.Length == 0) return;

            speechUntil = DateTime.UtcNow.AddSeconds(Math.Max(5.8, Math.Min(13.5, 4.0 + clean.Length * 0.12)));
            Rectangle area = Screen.FromHandle(Handle).WorkingArea;
            speech.Say(clean, Bounds, area, TotalScale);
        }

        internal void NotifyProactiveMessage(string text, string audioPath, string mindOs = "")
        {
            string clean = DesktopBridge.StripMemeTags(text ?? "").Trim();
            if (clean.Length == 0) return;

            if (!string.IsNullOrEmpty(audioPath) && PetVoiceEnabled())
                Bridge.EnsureVoicePlaying(Host.Form, audioPath);

            bool hostActive = Bridge.IsHostWindowFocused(Host.Form);
            if (!hostActive)
            {
                unreadCount = Math.Min(99, unreadCount + 1);
                lastAlertPreview = clean.Length > 26 ? clean.Substring(0, 26) + "…" : clean;
            }

            if (State.HiddenOnEdge)
            {
                if (!hostActive)
                {
                    Say("主对话新消息：" + lastAlertPreview, true);
                    RenderNow();
                }
                return;
            }

            Motion.CancelAutonomous(Art);
            if (act == Act.Sleep) autoSlept = false;

            Point cur = Cursor.Position;
            Art.SetFacing(cur.X >= Location.X + Width * 0.5f);
            Art.Impulse(1.12f, 0.88f, -10f);
            Art.SpawnBurst(1, 5, LogicalW * 0.5f, 52f);
            SetAct(Act.Talk, 3.2f);
            ReactToMindOs(mindOs, clean);

            if (chat != null && chat.Visible)
                chat.Add(false, clean);

            if (!hostActive)
                Say("新消息：" + clean, false);

            RenderNow();
        }

        internal void TriggerYawn()
        {
            if (busy || dragging || State.HiddenOnEdge || act == Act.Sleep) return;
            SetAct(Act.Yawn, 2.6f);
            if (PresenceMonitor.GetIdleSeconds() < 120)
                Say("唔…有点犯困了呢，主人别熬太久呀~");
        }

        internal void ReactToMindOs(string mindOs, string replyText)
        {
            if (State.HiddenOnEdge || dragging || act == Act.Sleep) return;
            string combined = ((mindOs ?? "") + " " + (replyText ?? "")).Trim();
            if (combined.Length == 0) return;

            if (ContainsAnyTerm(combined, new[] { "安慰", "心疼", "温柔", "抱抱", "发烧", "累了", "歇会儿", "靠过来", "别硬撑" }))
            {
                Motion.WalkTowardCursor(this, Art, TotalScale, Location);
                Art.SpawnBurst(0, 4, LogicalW * 0.5f, 68f);
                if (act == Act.Idle) SetAct(Act.Happy, 2.4f);
            }
            else if (ContainsAnyTerm(combined, new[] { "傲娇", "嫌弃", "调皮", "吐槽", "无语", "坏笑", "心境-", "笨蛋", "活鸡毛" }))
            {
                Art.Impulse(0.93f, 1.08f, -5f);
                SetAct(Act.Pout, 2.6f);
            }
            else if (ContainsAnyTerm(combined, new[] { "开心", "兴奋", "得意", "心境+" }))
            {
                Art.SpawnBurst(1, 4, LogicalW * 0.5f, 64f);
                if (act == Act.Idle) SetAct(Act.Happy, 2.4f);
            }
        }

        static bool ContainsAnyTerm(string src, string[] terms)
        {
            for (int i = 0; i < terms.Length; i++)
            {
                if (src.IndexOf(terms[i], StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        internal void Interact(Act next, string line)
        {
            Motion.CancelAutonomous(Art);
            SetAct(next, next == Act.Flip ? 0.78f : 2.3f);
            Say(line);
        }

        internal void StartAutoEat()
        {
            if (busy || dragging || State.HiddenOnEdge || act == Act.Sleep) return;
            if ((DateTime.UtcNow - lastAutoEatAt).TotalSeconds < 90.0) return;
            lastAutoEatAt = DateTime.UtcNow;

            Motion.CancelAutonomous(Art);
            State.Fullness = 96;
            State.FeedCount++;
            SaveState();

            Art.Impulse(1.12f, 0.88f, -4f);
            Art.SpawnBurst(0, 3, LogicalW * 0.5f, 75f);
            Art.SpawnBurst(2, 6, LogicalW * 0.5f, 138f);
            SetAct(Act.Eat, 6.2f);
            Say(SelfEatLines[rng.Next(SelfEatLines.Length)]);
            if (chat != null && chat.Visible) chat.Invalidate();
        }

        internal void StartPokeGlass()
        {
            if (busy || dragging || State.HiddenOnEdge || act == Act.Sleep) return;
            autoSlept = false;
            Motion.TriggerPokeGlass(this, Art);
            SetAct(Act.PokeGlass, 4.35f);

            if (PetVoiceEnabled() && ShortVoiceEnabled() && (DateTime.UtcNow - lastShortVoiceAt).TotalSeconds >= 180.0 && rng.NextDouble() < 0.65)
            {
                lastShortVoiceAt = DateTime.UtcNow;
                string[] whispers = new[] { "戳戳你~", "这啥玩意儿？", "歇会儿嘛", "盯上你咯！" };
                Bridge.SpeakShortLineAsync(Host.Form, whispers[rng.Next(whispers.Length)], delegate(string m) { Host.Log(m); });
            }
        }

        internal void PatHead()
        {
            double since = (DateTime.UtcNow - lastPatAt).TotalSeconds;
            lastPatAt = DateTime.UtcNow;
            patCombo = since < 3.0 ? patCombo + 1 : 1;

            State.PatCount++;
            if (patCombo % 2 == 1) State.Hearts = Math.Min(100, State.Hearts + 1);
            SaveState();

            if (patCombo >= 5)
            {
                patCombo = 0;
                Art.Impulse(0.92f, 1.09f, -5f);
                Art.SpawnBurst(1, 3, LogicalW * 0.5f, 52f);
                Interact(Act.Pout, "好、好啦！一直摸本鲸，发型都要变成海胆了啦！");
                return;
            }

            Art.Impulse(1.13f, 0.87f, 0f);
            Art.SpawnBurst(0, 4, LogicalW * 0.5f, 54f);
            string msg = patCombo >= 3
                ? "哇啊…被连续摸头了…笨蛋主人，会害羞到冒泡泡的！"
                : PatLines[rng.Next(PatLines.Length)];
            Interact(Act.Happy, msg);
        }

        internal void PokeTail()
        {
            State.PatCount++;
            SaveState();
            Art.Impulse(0.90f, 1.12f, -10f);
            Art.SpawnBurst(1, 4, Art.FacingRight ? LogicalW * 0.35f : LogicalW * 0.65f, LogicalH * 0.72f);
            Interact(Act.Pout, TailLines[rng.Next(TailLines.Length)]);
        }

        internal void PokeBody()
        {
            Art.Impulse(1.07f, 0.94f, -4f);
            Art.SpawnBurst(1, 2, LogicalW * 0.5f, LogicalH * 0.45f);
            Interact(Act.Talk, BodyLines[rng.Next(BodyLines.Length)]);
        }

        internal void Nap()
        {
            Motion.CancelAutonomous(Art);
            autoSlept = false;
            if (Sleeping)
            {
                Art.Impulse(1.08f, 0.92f, -6f);
                Interact(Act.Talk, "揉揉眼睛醒来啦~ 刚才有错过什么好玩的吗？");
            }
            else
            {
                speech.Hide();
                SetAct(Act.Sleep, 0f);
            }
            if (chat != null && chat.Visible) chat.Invalidate();
        }

        internal void StartFocus()
        {
            if (focusLeft > 0)
            {
                focusLeft = 0;
                Interact(Act.Talk, "好哒，提前结束这轮专注~ 辛苦啦！");
            }
            else
            {
                focusLeft = 25 * 60;
                Art.SpawnBurst(1, 4, LogicalW * 0.5f, 65f);
                Interact(Act.Happy, "25 分钟专注开始！蓝汐乖乖在桌边陪着你~");
            }
            if (chat != null && chat.Visible) chat.Invalidate();
        }
    }
}
