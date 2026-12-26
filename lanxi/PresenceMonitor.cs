using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Lanxi
{
    internal enum PresenceKind
    {
        Active,
        MediaWatching,
        IdleAfk,
        Locked
    }

    internal enum SceneEventKind
    {
        None,
        ExitedFullscreen,
        ReturnedFromAfk,
        LateNightActive,
        AppCategorySwitch,
        LongSession
    }

    internal sealed class SceneTrigger
    {
        internal SceneEventKind Kind;
        internal string Reason;
    }

    internal struct PresenceSnapshot
    {
        internal PresenceKind Kind;
        internal double IdleSeconds;
        internal bool Locked;
        internal bool Screensaver;
        internal bool IsFullscreen;
        internal string ProcessName;
        internal string WindowTitle;
        internal string Detail;
    }

    internal sealed class PresenceMonitor
    {
        [StructLayout(LayoutKind.Sequential)]
        struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        [DllImport("user32.dll")]
        static extern bool SystemParametersInfo(uint uiAction, uint uiParam, ref bool pvParam, uint fWinIni);

        [DllImport("user32.dll")]
        static extern IntPtr OpenInputDesktop(uint dwFlags, bool fInherit, uint dwDesiredAccess);

        [DllImport("user32.dll")]
        static extern bool CloseDesktop(IntPtr hDesktop);

        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetClassName(IntPtr hWnd, StringBuilder name, int size);

        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        const uint SPI_GETSCREENSAVERRUNNING = 0x0072;
        const uint DESKTOP_READOBJECTS = 0x0001;

        static readonly string[] MediaTerms = new[]
        {
            "bilibili", "youtube", "twitch", "netflix", "iqiyi", "youku", "douyin",
            "potplayer", "vlc", "mpv", "iina", "kodi", "mpc-hc",
            "哔哩哔哩", "爱奇艺", "腾讯视频", "优酷", "抖音", "直播", "电影", "番剧"
        };

        static readonly string[] CodeProcs = new[]
        {
            "code", "devenv", "rider64", "idea64", "pycharm64", "clion64", "cursor", "windsurf",
            "windowsterminal", "powershell", "pwsh", "cmd", "wt", "sublime_text"
        };

        static readonly string[] GameProcs = new[]
        {
            "javaw", "minecraft", "genshinimpact", "yuanshen", "starrail", "zenlesszonezero",
            "valorant", "cs2", "dota2", "league of legends", "eldenring", "monsterhunter",
            "steam", "epicgameslauncher", "hl2", "terraria"
        };

        static readonly string[] BrowserProcs = new[]
        {
            "chrome", "msedge", "firefox", "brave", "opera", "360chrome", "qqbrowser"
        };

        byte[] lastGrid;
        DateTime lastPeekAt = DateTime.MinValue;
        double lastPeekIdle;

        // Scene-change tracking state (pure in-memory, 0 API cost)
        DateTime lastPollAt = DateTime.MinValue;
        bool inFullscreen;
        double fullscreenSec;
        string lastFullscreenLabel = "";
        double outOfFullscreenSec;
        DateTime lastExitFsFire = DateTime.MinValue;

        double maxIdleSeen;
        double activeSinceReturnSec;
        DateTime lastReturnFire = DateTime.MinValue;

        double activeRunSec;
        DateTime lastLateNightFire = DateTime.MinValue;
        int lateNightCountTonight;
        DateTime lateNightDate = DateTime.MinValue;
        DateTime lastLongSessionFire = DateTime.MinValue;

        string curBucket = "";
        string curBucketLabel = "";
        double curBucketSec;
        string prevMajorLabel = "";
        double prevMajorSec;
        bool switchFiredForBucket;
        DateTime lastAppSwitchFire = DateTime.MinValue;

        internal double ActiveSessionMinutes { get { return activeRunSec / 60.0; } }
        internal bool IsFullscreenNow { get { return inFullscreen; } }

        internal static double GetIdleSeconds()
        {
            try
            {
                var lii = new LASTINPUTINFO();
                lii.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
                if (!GetLastInputInfo(ref lii)) return 0;
                uint tick = unchecked((uint)Environment.TickCount);
                uint diff = unchecked(tick - lii.dwTime);
                return diff / 1000.0;
            }
            catch
            {
                return 0;
            }
        }

        internal static bool IsWorkstationLocked()
        {
            try
            {
                bool saver = false;
                if (SystemParametersInfo(SPI_GETSCREENSAVERRUNNING, 0, ref saver, 0) && saver)
                    return true;
            }
            catch { }

            IntPtr desktop = IntPtr.Zero;
            try
            {
                desktop = OpenInputDesktop(0, false, DESKTOP_READOBJECTS);
                if (desktop == IntPtr.Zero) return true;
                return false;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (desktop != IntPtr.Zero)
                {
                    try { CloseDesktop(desktop); }
                    catch { }
                }
            }
        }

        internal static bool CoversScreen(Rectangle window, Rectangle bounds, string windowClass)
        {
            // 点击桌面后，桌面宿主窗口也可能是前台，且尺寸恰好覆盖整个显示器。
            if (string.Equals(windowClass, "Progman", StringComparison.OrdinalIgnoreCase)
                || string.Equals(windowClass, "WorkerW", StringComparison.OrdinalIgnoreCase)) return false;
            return window.Left <= bounds.Left + 3 && window.Top <= bounds.Top + 3
                && window.Right >= bounds.Right - 3 && window.Bottom >= bounds.Bottom - 3;
        }

        internal static bool CanCapture(PresenceSnapshot snap, bool auto)
        {
            return !snap.Locked && !snap.Screensaver && snap.Kind != PresenceKind.Locked
                && (!auto || snap.Kind != PresenceKind.IdleAfk);
        }

        internal static PresenceSnapshot Snapshot(int normalAfkSec, int mediaAfkSec)
        {
            var snap = new PresenceSnapshot();
            snap.IdleSeconds = GetIdleSeconds();
            snap.Locked = IsWorkstationLocked();
            try
            {
                bool saver = false;
                if (SystemParametersInfo(SPI_GETSCREENSAVERRUNNING, 0, ref saver, 0))
                    snap.Screensaver = saver;
            }
            catch { }

            if (snap.Locked || snap.Screensaver)
            {
                snap.Kind = PresenceKind.Locked;
                snap.Detail = snap.Screensaver ? "屏幕保护中" : "电脑已锁屏";
                return snap;
            }

            string title = "";
            string proc = "";
            bool full = false;
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg != IntPtr.Zero)
                {
                    var sb = new StringBuilder(256);
                    if (GetWindowText(fg, sb, sb.Capacity) > 0)
                        title = sb.ToString();

                    uint pid;
                    GetWindowThreadProcessId(fg, out pid);
                    if (pid != 0)
                    {
                        using (var p = Process.GetProcessById((int)pid))
                        {
                            proc = p.ProcessName ?? "";
                        }
                    }

                    RECT r;
                    if (GetWindowRect(fg, out r))
                    {
                        var sc = Screen.FromHandle(fg);
                        sb.Clear();
                        GetClassName(fg, sb, sb.Capacity);
                        full = CoversScreen(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom), sc.Bounds, sb.ToString());
                    }
                }
            }
            catch { }

            snap.WindowTitle = title;
            snap.ProcessName = proc;
            snap.IsFullscreen = full;

            string combined = (proc + " " + title).ToLowerInvariant();
            bool isMedia = full || ContainsAny(combined, MediaTerms);
            if (isMedia && snap.IdleSeconds < mediaAfkSec)
            {
                snap.Kind = snap.IdleSeconds > 45 ? PresenceKind.MediaWatching : PresenceKind.Active;
                snap.Detail = snap.Kind == PresenceKind.MediaWatching ? "主人似乎在看视频/全屏娱乐" : "主人正在电脑前";
                return snap;
            }

            if (snap.IdleSeconds >= normalAfkSec)
            {
                snap.Kind = PresenceKind.IdleAfk;
                snap.Detail = string.Format("已离开电脑 {0:0} 秒", snap.IdleSeconds);
                return snap;
            }

            snap.Kind = PresenceKind.Active;
            snap.Detail = "主人正在电脑前活跃";
            return snap;
        }

        static string ClassifyBucket(string proc, string title, bool full, out string label)
        {
            string pl = (proc ?? "").ToLowerInvariant();
            string comb = (pl + " " + (title ?? "")).ToLowerInvariant();
            if (ContainsAny(pl, GameProcs) || (full && !ContainsAny(comb, BrowserProcs) && !ContainsAny(comb, CodeProcs)))
            {
                label = string.IsNullOrEmpty(title) ? proc : ShortTitle(title, proc);
                return "game";
            }
            if (ContainsAny(comb, MediaTerms))
            {
                label = string.IsNullOrEmpty(title) ? "视频/播放器" : ShortTitle(title, proc);
                return "video";
            }
            if (ContainsAny(pl, CodeProcs))
            {
                label = "写代码/终端";
                return "code";
            }
            if (ContainsAny(pl, BrowserProcs))
            {
                label = string.IsNullOrEmpty(title) ? "浏览器" : ShortTitle(title, "浏览器");
                return "browser";
            }
            label = string.IsNullOrEmpty(proc) ? "桌面" : proc;
            return "other";
        }

        static string ShortTitle(string title, string fallback)
        {
            string t = (title ?? "").Trim();
            if (t.Length == 0) return fallback ?? "";
            return t.Length > 22 ? t.Substring(0, 22) + "…" : t;
        }

        internal SceneTrigger PollSceneTrigger()
        {
            DateTime now = DateTime.UtcNow;
            double dt = lastPollAt == DateTime.MinValue ? 2.0 : Math.Max(0.5, Math.Min(10.0, (now - lastPollAt).TotalSeconds));
            lastPollAt = now;

            PresenceSnapshot snap = Snapshot(180, 600);
            if (snap.Kind == PresenceKind.Locked || snap.Screensaver)
            {
                inFullscreen = false;
                fullscreenSec = outOfFullscreenSec = 0;
                maxIdleSeen = Math.Max(maxIdleSeen, Math.Max(snap.IdleSeconds, 950));
                activeSinceReturnSec = 0;
                activeRunSec = 0;
                return null;
            }

            if (snap.IdleSeconds > maxIdleSeen)
                maxIdleSeen = snap.IdleSeconds;

            // Update active continuous sitting clock (resets after >=5 min idle)
            if (snap.IdleSeconds >= 300)
            {
                activeRunSec = 0;
            }
            else if (snap.IdleSeconds < 45)
            {
                activeRunSec += dt;
            }

            // Do not fire any trigger during true AFK
            if (snap.Kind == PresenceKind.IdleAfk)
                return null;

            string bucketLabel;
            string bucket = ClassifyBucket(snap.ProcessName, snap.WindowTitle, snap.IsFullscreen, out bucketLabel);

            var exited = TrackFullscreen(snap.IsFullscreen, bucketLabel, dt, now);
            if (exited != null) return exited;

            // 2. Returned from >=15min AFK check (debounced 4s active)
            if (maxIdleSeen >= 900.0 && snap.IdleSeconds < 3.5)
            {
                activeSinceReturnSec += dt;
                if (activeSinceReturnSec >= 4.0)
                {
                    double awayMin = Math.Round(maxIdleSeen / 60.0);
                    maxIdleSeen = 0;
                    activeSinceReturnSec = 0;
                    if ((now - lastReturnFire).TotalMinutes >= 30.0)
                    {
                        lastReturnFire = now;
                        return new SceneTrigger
                        {
                            Kind = SceneEventKind.ReturnedFromAfk,
                            Reason = string.Format("主人离开电脑约 {0:0} 分钟后刚刚回来重新坐下动鼠标", awayMin)
                        };
                    }
                }
            }
            else if (snap.IdleSeconds > 10.0)
            {
                activeSinceReturnSec = 0;
            }

            // 3. Track major app category transitions (>=12 min in one bucket, switched >=18s)
            if (bucket != curBucket)
            {
                if (curBucketSec >= 720.0 && (curBucket == "code" || curBucket == "game" || curBucket == "video"))
                {
                    prevMajorLabel = curBucketLabel;
                    prevMajorSec = curBucketSec;
                }
                curBucket = bucket;
                curBucketLabel = bucketLabel;
                curBucketSec = dt;
                switchFiredForBucket = false;
            }
            else
            {
                curBucketSec += dt;
                if (!switchFiredForBucket && !string.IsNullOrEmpty(prevMajorLabel) && curBucketSec >= 18.0
                    && (bucket == "code" || bucket == "game" || bucket == "video"))
                {
                    switchFiredForBucket = true;
                    string fromLbl = prevMajorLabel;
                    double fromMin = Math.Round(prevMajorSec / 60.0);
                    prevMajorLabel = "";
                    prevMajorSec = 0;
                    if ((now - lastAppSwitchFire).TotalMinutes >= 22.0)
                    {
                        lastAppSwitchFire = now;
                        return new SceneTrigger
                        {
                            Kind = SceneEventKind.AppCategorySwitch,
                            Reason = string.Format("主人刚在「{0}」泡了约 {1:0} 分钟，刚切到「{2}」", fromLbl, fromMin, bucketLabel)
                        };
                    }
                }
            }

            // 4. Late night nudge (00:30..04:30 local time, active >=35min, max 2/night, cooldown 90min)
            DateTime localNow = DateTime.Now;
            if (localNow.Date != lateNightDate)
            {
                lateNightDate = localNow.Date;
                lateNightCountTonight = 0;
            }
            int hhmm = localNow.Hour * 100 + localNow.Minute;
            if (hhmm >= 30 && hhmm <= 430 && activeRunSec >= 2100.0 && lateNightCountTonight < 2 && (now - lastLateNightFire).TotalMinutes >= 90.0)
            {
                lastLateNightFire = now;
                lateNightCountTonight++;
                return new SceneTrigger
                {
                    Kind = SceneEventKind.LateNightActive,
                    Reason = string.Format("现在已经是凌晨 {0}，主人还在电脑前连续忙了约 {1:0} 分钟没去睡", localNow.ToString("HH:mm"), Math.Round(activeRunSec / 60.0))
                };
            }

            // 5. Long uninterrupted session (>=90 min active without a 5-min break)
            if (activeRunSec >= 5400.0 && (now - lastLongSessionFire).TotalMinutes >= 90.0)
            {
                lastLongSessionFire = now;
                return new SceneTrigger
                {
                    Kind = SceneEventKind.LongSession,
                    Reason = string.Format("主人已经连续盯着电脑约 {0:0} 分钟没歇过了", Math.Round(activeRunSec / 60.0))
                };
            }

            return null;
        }

        internal SceneTrigger TrackFullscreen(bool full, string bucketLabel, double dt, DateTime now)
        {
            // 1. Exited fullscreen check (debounced 4s out after >=240s inside fullscreen)
            if (full)
            {
                inFullscreen = true;
                fullscreenSec += dt;
                outOfFullscreenSec = 0;
                lastFullscreenLabel = string.IsNullOrEmpty(bucketLabel) ? "全屏窗口" : bucketLabel;
            }
            else
            {
                if (inFullscreen)
                {
                    outOfFullscreenSec += dt;
                    if (outOfFullscreenSec >= 4.0)
                    {
                        bool longSession = fullscreenSec >= 240.0;
                        double mins = Math.Max(4, Math.Round(fullscreenSec / 60.0));
                        string prevLabel = lastFullscreenLabel;
                        inFullscreen = false;
                        fullscreenSec = 0;
                        outOfFullscreenSec = 0;
                        if (longSession && (now - lastExitFsFire).TotalMinutes >= 25.0)
                        {
                            lastExitFsFire = now;
                            return new SceneTrigger
                            {
                                Kind = SceneEventKind.ExitedFullscreen,
                                Reason = string.Format("主人刚退出待了约 {0:0} 分钟的全屏应用（{1}），切回桌面了", mins, prevLabel)
                            };
                        }
                    }
                }
            }
            return null;
        }

        internal bool ShouldAutoPeekNow(out PresenceSnapshot snap, out string skipReason)
        {
            snap = Snapshot(180, 600);
            skipReason = "";

            if (snap.Kind == PresenceKind.Locked) { skipReason = snap.Detail; return false; }
            if (snap.Kind == PresenceKind.IdleAfk) { skipReason = snap.Detail; return false; }

            byte[] grid = SampleLuminanceGrid();
            if (grid != null && lastGrid != null && lastGrid.Length == grid.Length)
            {
                long sum = 0;
                for (int i = 0; i < grid.Length; i++)
                    sum += Math.Abs(grid[i] - lastGrid[i]);
                double diff = sum / (double)grid.Length;
                double sincePeek = (DateTime.UtcNow - lastPeekAt).TotalSeconds;
                if (diff < 2.2 && snap.IdleSeconds > 35 && sincePeek < 1800)
                {
                    skipReason = "画面几乎未变化，省下本次看屏额度";
                    return false;
                }
                if (diff < 1.2 && Math.Abs(snap.IdleSeconds - lastPeekIdle) > 5 && snap.IdleSeconds > 60)
                {
                    skipReason = "静态画面停留中";
                    return false;
                }
            }

            return true;
        }

        internal void MarkPeekCompleted(double idleSeconds)
        {
            lastPeekAt = DateTime.UtcNow;
            lastPeekIdle = idleSeconds;
            byte[] g = SampleLuminanceGrid();
            if (g != null) lastGrid = g;
        }

        static byte[] SampleLuminanceGrid()
        {
            try
            {
                Rectangle bounds = Screen.PrimaryScreen != null ? Screen.PrimaryScreen.Bounds : new Rectangle(0, 0, 1920, 1080);
                using (var full = new Bitmap(Math.Max(1, bounds.Width), Math.Max(1, bounds.Height), PixelFormat.Format24bppRgb))
                using (var g = Graphics.FromImage(full))
                {
                    g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size, CopyPixelOperation.SourceCopy);
                    using (var tiny = new Bitmap(24, 14, PixelFormat.Format24bppRgb))
                    using (var tg = Graphics.FromImage(tiny))
                    {
                        tg.DrawImage(full, new Rectangle(0, 0, 24, 14), 0, 0, full.Width, full.Height, GraphicsUnit.Pixel);
                        var grid = new byte[24 * 14];
                        int idx = 0;
                        for (int y = 0; y < 14; y++)
                        {
                            for (int x = 0; x < 24; x++)
                            {
                                Color c = tiny.GetPixel(x, y);
                                grid[idx++] = (byte)((c.R * 30 + c.G * 59 + c.B * 11) / 100);
                            }
                        }
                        return grid;
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        static bool ContainsAny(string haystack, string[] needles)
        {
            if (string.IsNullOrEmpty(haystack)) return false;
            for (int i = 0; i < needles.Length; i++)
            {
                if (haystack.IndexOf(needles[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }
    }
}
