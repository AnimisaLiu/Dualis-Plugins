using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Lanxi
{
    internal sealed class MediaState
    {
        internal bool Playing;
        internal string AppName;
        internal string TrackTitle;
    }

    internal static class MediaDetector
    {
        delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        static readonly string[] MusicProcs = new[]
        {
            "cloudmusic", "qqmusic", "kugou", "kwmusic", "spotify", "applemusic", "foobar2000", "music.ui"
        };

        static readonly string[] PlayerProcs = new[]
        {
            "potplayermini64", "potplayermini", "vlc", "mpv", "mpc-hc64"
        };

        static readonly string[] IdleTitles = new[]
        {
            "网易云音乐", "qq音乐", "酷狗音乐", "酷我音乐", "spotify", "spotify premium", "spotify free",
            "apple music", "foobar2000", "potplayer", "vlc media player"
        };

        static readonly string[] BrowserMediaHints = new[]
        {
            "网易云音乐", "qq音乐", "music.163.com", "y.qq.com", "youtube", "bilibili", "哔哩哔哩"
        };

        internal static MediaState Detect()
        {
            var found = new MediaState { Playing = false, AppName = "", TrackTitle = "" };
            var procCache = new Dictionary<uint, string>();

            try
            {
                EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                {
                    if (!IsWindowVisible(hWnd)) return true;
                    int len = GetWindowTextLength(hWnd);
                    if (len <= 2 || len > 240) return true;

                    var sb = new StringBuilder(len + 1);
                    if (GetWindowText(hWnd, sb, sb.Capacity) <= 0) return true;
                    string title = sb.ToString().Trim();
                    if (string.IsNullOrEmpty(title)) return true;

                    uint pid;
                    GetWindowThreadProcessId(hWnd, out pid);
                    if (pid == 0) return true;

                    string proc;
                    if (!procCache.TryGetValue(pid, out proc))
                    {
                        try
                        {
                            using (var p = Process.GetProcessById((int)pid))
                                proc = (p.ProcessName ?? "").ToLowerInvariant();
                        }
                        catch { proc = ""; }
                        procCache[pid] = proc;
                    }
                    if (string.IsNullOrEmpty(proc)) return true;

                    if (MatchesAny(proc, MusicProcs))
                    {
                        if (!IsIdleTitle(title))
                        {
                            found.Playing = true;
                            found.AppName = FriendlyAppName(proc);
                            found.TrackTitle = CleanTrackTitle(title);
                            return false;
                        }
                    }
                    else if (MatchesAny(proc, PlayerProcs))
                    {
                        if (!IsIdleTitle(title) && title.IndexOf(".", StringComparison.Ordinal) >= 0 || title.Length > 8)
                        {
                            if (!IsIdleTitle(title))
                            {
                                found.Playing = true;
                                found.AppName = FriendlyAppName(proc);
                                found.TrackTitle = CleanTrackTitle(title);
                                return false;
                            }
                        }
                    }
                    else if (proc == "chrome" || proc == "msedge" || proc == "firefox")
                    {
                        if (ContainsMediaHint(title))
                        {
                            found.Playing = true;
                            found.AppName = "浏览器媒体";
                            found.TrackTitle = CleanTrackTitle(title);
                            return false;
                        }
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }

            return found;
        }

        static bool MatchesAny(string value, string[] list)
        {
            for (int i = 0; i < list.Length; i++)
            {
                if (string.Equals(value, list[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        static bool IsIdleTitle(string title)
        {
            string t = (title ?? "").Trim().ToLowerInvariant();
            for (int i = 0; i < IdleTitles.Length; i++)
            {
                if (t == IdleTitles[i]) return true;
            }
            return false;
        }

        static bool ContainsMediaHint(string title)
        {
            for (int i = 0; i < BrowserMediaHints.Length; i++)
            {
                if (title.IndexOf(BrowserMediaHints[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        static string FriendlyAppName(string proc)
        {
            if (proc == "cloudmusic") return "网易云音乐";
            if (proc == "qqmusic") return "QQ音乐";
            if (proc == "spotify") return "Spotify";
            if (proc == "kugou") return "酷狗音乐";
            if (proc.StartsWith("potplayer", StringComparison.Ordinal)) return "PotPlayer";
            return proc;
        }

        static string CleanTrackTitle(string title)
        {
            string t = (title ?? "").Trim();
            string[] suffixes = new[] { " - Google Chrome", " - Microsoft Edge", " - Mozilla Firefox", " - 个人", " - Personal" };
            for (int i = 0; i < suffixes.Length; i++)
            {
                int idx = t.IndexOf(suffixes[i], StringComparison.OrdinalIgnoreCase);
                if (idx > 0) t = t.Substring(0, idx).Trim();
            }
            if (t.Length > 48) t = t.Substring(0, 48) + "…";
            return t;
        }
    }
}
