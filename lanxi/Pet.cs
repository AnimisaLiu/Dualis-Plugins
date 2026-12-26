using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Windows.Forms;
using DSPlugin;

namespace Lanxi
{
    public sealed class Care
    {
        public int Fullness = 80;
        public int Hearts = 64;
        public int PatCount;
        public int PeekCount;
        public int FeedCount;
        public bool HiddenOnEdge;
        public bool EdgeRight;
        public int EdgeY = -1;
        public int PetX = -1;
        public int PetY = -1;
        public int FocusTotalMin;
        public bool WalkDisabled;
    }

    internal sealed partial class Pet : Layer
    {
        const int LogicalW = 256;
        const int LogicalH = 256;
        const int EdgeLogicalW = 92;
        const int EdgeLogicalH = 98;

        internal readonly IPluginHostV2 Host;
        internal readonly string PluginDir;
        internal readonly SpriteRig Art;
        internal readonly PetMotion Motion;
        internal readonly DesktopBridge Bridge;
        internal readonly PresenceMonitor Presence;
        internal readonly Speech speech;
        internal Care State;

        internal ChatWindow chat;
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        readonly Timer animTimer = new Timer();
        readonly Timer logicTimer = new Timer();
        readonly Timer bridgeTimer = new Timer();
        readonly Random rng = new Random();

        float dpiScale = 1f;
        float sizeScale = 1f;
        float TotalScale { get { return dpiScale * sizeScale; } }

        Act act = Act.Idle;
        DateTime actStarted = DateTime.UtcNow;
        float actDuration;

        bool busy;
        bool waitingMainChat;
        DateTime busySince = DateTime.MinValue;
        int requestId;
        int focusLeft;
        bool autoSlept;
        DateTime lastAutoEatAt = DateTime.MinValue;

        // Edge dock smooth slide animation
        bool slidingToEdge;
        bool slideTargetRight;
        int slideStartX;
        int slideTargetX;
        float slideProgress;

        // Hover & quick-toolbar state
        bool hovered;
        int hoverTool = -1; // 0:Chat, 1:Peek, 2:Walk, 3:Hide
        float toolbarAlpha;

        // Proactive message unread indicator
        int unreadCount;
        string lastAlertPreview = "";

        // Smooth dragging & velocity kinematics
        bool pointerDown;
        bool dragging;
        Point dragStartScreen;
        Point dragStartForm;
        Point prevDragScreen;
        DateTime prevDragTime;

        // Pat combo & body double-click tracking
        int patCombo;
        DateTime lastPatAt = DateTime.MinValue;
        DateTime lastBodyClickAt = DateTime.MinValue;
        internal DateTime speechUntil = DateTime.MinValue;

        // Auto-peek, scene trail, media, fullscreen & idle timers
        DateTime nextAutoPeekAt = DateTime.UtcNow.AddMinutes(5);
        DateTime lastAutoPeekAttemptAt = DateTime.MinValue;
        readonly List<string> recentSilentTrail = new List<string>();
        DateTime nextIdleLineAt = DateTime.UtcNow.AddMinutes(2);
        DateTime lastShortVoiceAt = DateTime.MinValue;
        bool autoDockedForFullscreen;
        bool workstationLocked;
        int fsEnterSec;
        int fsExitSec;
        string currentMediaTitle = "";
        int tickSec;

        internal bool Busy { get { return busy; } }
        internal bool Sleeping { get { return act == Act.Sleep; } }
        internal bool Eating { get { return act == Act.Eat; } }
        internal bool Focusing { get { return focusLeft > 0; } }
        internal int UnreadCount { get { return unreadCount; } }
        internal string FocusTime { get { return string.Format("{0:00}:{1:00}", focusLeft / 60, focusLeft % 60); } }

        internal bool VisionOn
        {
            get
            {
                return VisionEnabled() && Dialogue.Online(Host.Form) && Vision.Find(Host.Form, Host.Config("visionCode", "")) != null;
            }
        }

        internal Pet(IPluginHostV2 host, string pluginDir)
        {
            Host = host;
            PluginDir = pluginDir;
            Art = new SpriteRig(pluginDir);
            Motion = new PetMotion();
            Bridge = new DesktopBridge(host as IDesktopBridgeHost);
            Presence = new PresenceMonitor();
            speech = new Speech();
            State = LoadState();

            dpiScale = Dpi(this);
            TopMost = true;
            ShowInTaskbar = false;

            ApplyConfig();
            BuildContextMenu();
            PlaceInitial();
            Bridge.SeedExisting(Host.Form);

            speech.MouseClick += delegate
            {
                speech.Hide();
                ClearUnread();
                FocusHostWindow();
            };

            animTimer.Interval = FrameIntervalMs();
            animTimer.Tick += OnAnimTick;
            animTimer.Start();

            logicTimer.Interval = 1000;
            logicTimer.Tick += OnLogicTick;
            logicTimer.Start();

            bridgeTimer.Interval = 350;
            bridgeTimer.Tick += OnBridgeTick;
            bridgeTimer.Start();
        }

        internal void ApplyConfig()
        {
            string sz = Host.Config("size", "标准");
            float nextScale = 1.0f;
            if (sz == "迷你") nextScale = 0.78f;
            else if (sz == "大号") nextScale = 1.25f;
            else if (sz == "特大") nextScale = 1.50f;

            int nextInterval = FrameIntervalMs();
            if (animTimer.Interval != nextInterval)
                animTimer.Interval = nextInterval;

            bool scaleChanged = Math.Abs(sizeScale - nextScale) > 0.001f;
            sizeScale = nextScale;
            Size expected = TargetWindowSize();
            if (!dragging && !slidingToEdge && (scaleChanged || Size != expected))
            {
                UpdateWindowExtent();
                RenderNow();
            }
        }

        int FrameIntervalMs()
        {
            string m = Host.Config("motion", "流畅 (60fps)");
            if (m.IndexOf("减少", StringComparison.Ordinal) >= 0) return 66;
            if (m.IndexOf("节能", StringComparison.Ordinal) >= 0) return 33;
            return 16;
        }

        internal bool WalkEnabled()
        {
            if (State.WalkDisabled) return false;
            return Host.Config("behavior", "自由走动+转头看我") == "自由走动+转头看我";
        }

        internal bool GazeEnabled()
        {
            return Host.Config("behavior", "自由走动+转头看我") != "安静待机";
        }

        internal bool SyncMainChatEnabled()
        {
            return Host.Config("syncMainChat", "全部同步进主对话") == "全部同步进主对话";
        }

        internal bool PetVoiceEnabled()
        {
            return Host.Config("petVoice", "直接播放语音") != "关闭桌宠播音";
        }

        internal bool VisionEnabled()
        {
            return Host.Config("vision", "一键看全屏") != "关闭";
        }

        internal bool AutoPeekEnabled()
        {
            string val = Host.Config("idle", "智能场景+闲时看屏(可静默)");
            return val == "智能场景+闲时看屏(可静默)" || val == "闲时自动看屏+搭话";
        }

        internal bool IdleChatterEnabled()
        {
            return Host.Config("idle", "智能场景+闲时看屏(可静默)") != "安静陪伴";
        }

        internal bool PushMainEnabled()
        {
            return true;
        }

        internal bool AutoFsHideEnabled()
        {
            return Host.Config("autoFsHide", "全屏自动退边") != "保持桌面显示";
        }

        internal bool ShortVoiceEnabled()
        {
            return Host.Config("shortVoice", "开启短语音偷袭") != "仅主对话触发语音";
        }

        internal float ComputeSleepyLevel()
        {
            int hr = DateTime.Now.Hour;
            bool late = (hr >= 0 && hr < 5);
            double sitMin = Presence.ActiveSessionMinutes;
            float sitFactor = sitMin >= 120.0 ? (float)Math.Min(1.0, 0.55 + (sitMin - 120.0) / 60.0) : 0f;
            return Math.Max(late ? 0.65f : 0f, sitFactor);
        }

        internal int PeekIntervalMinutes()
        {
            string s = Host.Config("peekInterval", "适中 (约20分钟)");
            if (s.IndexOf("12", StringComparison.Ordinal) >= 0) return 12;
            if (s.IndexOf("35", StringComparison.Ordinal) >= 0) return 35;
            return 20;
        }

        static readonly JsonSerializerOptions CareJsonOptions = new JsonSerializerOptions
        {
            IncludeFields = true,
            PropertyNameCaseInsensitive = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        Care LoadState()
        {
            try
            {
                string raw = Host.ReadData("lanxi_state.json");
                if (!string.IsNullOrWhiteSpace(raw))
                {
                    var s = JsonSerializer.Deserialize<Care>(raw, CareJsonOptions);
                    if (s != null) return s;
                }
            }
            catch { }
            return new Care();
        }

        internal void SaveState()
        {
            try
            {
                Host.WriteData("lanxi_state.json", JsonSerializer.Serialize(State, CareJsonOptions));
            }
            catch { }
        }

        internal string StatusSummary()
        {
            string pos = State.HiddenOnEdge ? (State.EdgeRight ? "躲在右边缘摇尾巴" : "躲在左边缘摇尾巴") :
                (Motion.IsWalking ? "正在桌面散步" :
                (Motion.IsPokingGlass ? "凑近戳屏幕中" :
                (Eating ? "自己吃白饭团中" :
                (Sleeping ? "正在小睡" : "桌面陪伴中"))));
            string alert = unreadCount > 0 ? string.Format(" · 🔔 {0} 条新消息", unreadCount) : "";
            return string.Format("{0} · 饱腹 {1}% · 亲密 {2}%{3}", pos, State.Fullness, State.Hearts, alert);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                requestId++;
                Bridge.Stop();
                animTimer.Stop();
                animTimer.Dispose();
                logicTimer.Stop();
                logicTimer.Dispose();
                bridgeTimer.Stop();
                bridgeTimer.Dispose();
                menu.Dispose();
                if (chat != null && !chat.IsDisposed) chat.Dispose();
                speech.Dispose();
                Art.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
