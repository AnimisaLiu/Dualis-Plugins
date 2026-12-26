using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using DSPlugin;

/// <summary>
/// 唱歌插件（商用级 AI 翻唱工作台 v1.0）
///
///   完整 6 阶段商用翻唱链路（全部内聚在 plugin\singing\ 内，解压即用，100% 离线分离模型）：
///     1) 智能选曲 / 无损音源（支持 input\ 本地无损优先 + 网易云关键词打分 + VIP 试听规避 + Top-5 自动兜底）
///     2) BS-RoFormer 人声/伴奏分离（直接加载 rvc\assets\pymss_weights\ 离线权重，零重复下载）
///     3) Mel-Band RoFormer Karaoke 主唱/和声分离（仅主唱进 RVC，原唱和声宽声场铺底）
///     4) Mel-Band RoFormer 去混响（温和 18.8 / 强力 19.2 / 关闭）
///     5) GPU FCPE 音高防跑调规划 + RVC 精修换声（干声预修 + 静音间奏门控 + soxr VHQ 48kHz 对齐）
///     6) 商用级立体声卷积混响混音 + 主动 RMS 黄金平衡 + 侧链闪避 + 双通线性 EBU R128 (-14 LUFS) 母带
/// </summary>
public class SingingPlugin : IPluginV2, IHealth, IPluginUi, IPluginHooks
{
    IPluginHost host;
    string root, songsDir, rvcDir, modelsDir, workDir, songRoot, inputDir;
    DateTime lastCleanAt = DateTime.MinValue;
    Font uiFontTitle, uiFontText, uiFontSmall, uiFontBold, uiFontMini;

    public void Init(IPluginHost host)
    {
        this.host = host;
        root = Path.Combine(host.AppDir, "plugin", "singing");
        songRoot = root;
        songsDir = Path.Combine(root, "songs");
        rvcDir = Path.Combine(root, "rvc");
        modelsDir = Path.Combine(root, "models");
        workDir = Path.Combine(root, "work");
        inputDir = Path.Combine(root, "input");
        string detectedRvc = ScanRvc(true);
        if (!string.IsNullOrEmpty(detectedRvc)) rvcDir = detectedRvc;
        foreach (var d in new[] { songsDir, modelsDir, workDir, inputDir })
        {
            try { Directory.CreateDirectory(d); } catch { }
        }
        if (string.IsNullOrEmpty(detectedRvc))
        {
            try { Directory.CreateDirectory(rvcDir); } catch { }
        }
        CleanOldWork(DateTime.Now, 2);
        CleanOldSongs(DateTime.Now, 6);
        lastCleanAt = DateTime.Now;

        string py = FindPython();
        string model = FindModel();
        string mix = Cfg("mix", "studio");
        string harm = Cfg("harmony", "keep");
        host.Log("唱歌插件 v1.0 已加载"
                 + "｜RVC：" + (py == null ? "未安装" : "就绪")
                 + "｜模型：" + (model == null ? "未选择" : Path.GetFileName(model))
                 + "｜预设：" + mix + "｜和声：" + harm
                 + "｜本地曲库：" + CountInputSongs() + " 首｜成品：" + CountSongs() + " 首");
        if (py == null)
            host.Toast("唱歌插件：还没装 RVC 环境 —— 点插件页「打开下载」，解压到 plugin\\singing\\rvc\\ 后点「重载插件」");
        else if (model == null)
            host.Toast("唱歌插件：RVC 就绪，还缺音色模型 —— 在工作台点「选音色」选择 .pth 文件即可开唱");
    }

    public void Shutdown()
    {
        DisposeFont(ref uiFontTitle);
        DisposeFont(ref uiFontText);
        DisposeFont(ref uiFontSmall);
        DisposeFont(ref uiFontBold);
        DisposeFont(ref uiFontMini);
    }

    static void DisposeFont(ref Font f)
    {
        try { if (f != null) { f.Dispose(); f = null; } } catch { }
    }

    string Cfg(string k, string def) { return host.Config(k, def); }

    /// <summary>全角数字/句点/减号转半角：输入法处于全角时写进来的 ０．４ 也能解析</summary>
    static string HalfWidth(string s)
    {
        if (string.IsNullOrEmpty(s)) return s ?? "";
        var sb = new System.Text.StringBuilder(s.Length);
        foreach (var c in s)
        {
            if (c >= '０' && c <= '９') sb.Append((char)('0' + (c - '０')));
            else if (c == '．') sb.Append('.');
            else if (c == '－' || c == '—') sb.Append('-');
            else if (c == '＋') sb.Append('+');
            else if (c == '　') sb.Append(' ');
            else sb.Append(c);
        }
        return sb.ToString();
    }

    int CfgInt(string k, int def)
    {
        int v;
        string s = HalfWidth(Cfg(k, def.ToString()) ?? "");
        return int.TryParse(s.Trim(), out v) ? v : def;
    }

    double CfgDouble(string k, double def, double min, double max)
    {
        double v;
        string s = HalfWidth(Cfg(k, def.ToString(System.Globalization.CultureInfo.InvariantCulture)) ?? "");
        if (!double.TryParse(s.Trim(), System.Globalization.NumberStyles.Float,
                             System.Globalization.CultureInfo.InvariantCulture, out v)) v = def;
        if (v < min) v = min;
        if (v > max) v = max;
        return v;
    }

    bool CfgBool(string k, bool def)
    {
        string v = (Cfg(k, def ? "true" : "false") ?? "").Trim().ToLowerInvariant();
        if (v == "true" || v == "1" || v == "on" || v == "yes" || v == "是") return true;
        if (v == "false" || v == "0" || v == "off" || v == "no" || v == "否") return false;
        return def;
    }

    readonly object uiScanLock = new object();
    DateTime uiScanAtUtc = DateTime.MinValue;
    string uiCachedModel, uiCachedIndex, uiCachedModelKey = "", uiCachedIndexKey = "", uiCachedIndexModel = "";
    int uiCachedInSongs, uiCachedOutSongs;

    void InvalidateUiScanCache()
    {
        lock (uiScanLock) { uiScanAtUtc = DateTime.MinValue; }
    }

    void RefreshUiScanCacheIfStale()
    {
        lock (uiScanLock)
        {
            string mKey = Cfg("modelname", "");
            string iKey = Cfg("indexname", "");
            double elapsed = (DateTime.UtcNow - uiScanAtUtc).TotalSeconds;
            if (elapsed >= 0 && elapsed < 2.5
                && string.Equals(mKey, uiCachedModelKey, StringComparison.Ordinal)
                && string.Equals(iKey, uiCachedIndexKey, StringComparison.Ordinal))
                return;
            uiCachedModel = FindModelUncached();
            uiCachedIndex = FindIndexUncached(uiCachedModel);
            uiCachedInSongs = CountInputSongsUncached();
            uiCachedOutSongs = CountSongsUncached();
            uiCachedModelKey = mKey;
            uiCachedIndexKey = iKey;
            uiCachedIndexModel = uiCachedModel ?? "";
            uiScanAtUtc = DateTime.UtcNow;
        }
    }

    int CountSongs()
    {
        RefreshUiScanCacheIfStale();
        lock (uiScanLock) return uiCachedOutSongs;
    }

    int CountSongsUncached()
    {
        try
        {
            if (!Directory.Exists(songsDir)) return 0;
            return Directory.GetFiles(songsDir, "*.mp3").Length
                 + Directory.GetFiles(songsDir, "*.wav").Length
                 + Directory.GetFiles(songsDir, "*.flac").Length;
        }
        catch { return 0; }
    }

    int CountInputSongs()
    {
        RefreshUiScanCacheIfStale();
        lock (uiScanLock) return uiCachedInSongs;
    }

    int CountInputSongsUncached()
    {
        try
        {
            if (!Directory.Exists(inputDir)) return 0;
            int n = 0;
            foreach (var f in Directory.GetFiles(inputDir))
            {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext == ".mp3" || ext == ".wav" || ext == ".flac" || ext == ".m4a" || ext == ".ogg") n++;
            }
            return n;
        }
        catch { return 0; }
    }

    public IEnumerable<PluginTool> Tools
    {
        get
        {
            yield return new PluginTool
            {
                Name = "sing",
                Desc = "这是商用级唱歌翻唱工具。别人说想听歌、点歌名、或者让你唱时调用。"
                     + "song 填对方说出来的完整歌名，若对方指定了歌手名、版本或语种（如「周深 大鱼」「四凤版雨爱」「俄语版摇篮曲」「Live版某某」），"
                     + "必须完整保留歌手名和所有限定词，千万不要删掉！对方没点具体歌名就先问一句想听什么，不要自己编歌名。",
                Params = "{\"type\":\"object\",\"properties\":{\"song\":{\"type\":\"string\",\"description\":\"完整歌名（务必保留用户提到的歌手名/版本/语种限定词）\"}},\"required\":[\"song\"]}",
                Run = args =>
                {
                    string song = args.ContainsKey("song") ? args["song"] : "";
                    if (string.IsNullOrWhiteSpace(song)) return "要唱哪首？";
                    return Sing(song);
                }
            };
        }
    }

    public IEnumerable<PluginCmd> Commands
    {
        get
        {
            yield return new PluginCmd
            {
                Trigger = "sing",
                Desc = "直接点歌翻唱：//sing 歌名（支持版本/歌手关键词或本地曲库）",
                HistoryNote = SingCommandReceipt,
                Run = arg => string.IsNullOrWhiteSpace(arg) ? "用法：//sing 歌名（例如 //sing 四凤版雨爱）" : Sing(arg, command: true)
            };
            yield return new PluginCmd
            {
                Trigger = "唱",
                Desc = "直接点歌翻唱：//唱 歌名",
                HistoryNote = SingCommandReceipt,
                Run = arg => string.IsNullOrWhiteSpace(arg) ? "用法：//唱 歌名" : Sing(arg, command: true)
            };
        }
    }

    static string SingCommandReceipt(string arg, string reply)
    {
        if (string.IsNullOrWhiteSpace(arg)) return "对方查看了点歌用法。";
        if (reply.StartsWith("已开始在后台录制", StringComparison.Ordinal)) return "对方点了歌，鱼鱼开始录制。";
        if (reply.StartsWith("已经在录", StringComparison.Ordinal) || reply.StartsWith("现在正在录", StringComparison.Ordinal))
            return "对方点歌时，鱼鱼正在录制。";
        return "鱼鱼暂时无法接下点歌。";
    }

    public void OnTick(DateTime now)
    {
        if (lastCleanAt != DateTime.MinValue && (now - lastCleanAt).TotalMinutes < 10) return;
        lastCleanAt = now;
        CleanOldWork(now, 2);
        CleanOldSongs(now, 6);
    }

    // ---------------- IPluginHooks：让模型实时知道自己是不是在录歌，绝不误把闲聊当催歌 ----------------

    public void OnIncomingMessage(IncomingMessageEvent ev) { }
    public void OnGroupJudge(GroupJudgeEvent ev) { }
    public void OnAfterLlmReply(LlmReplyEvent ev) { }
    public void OnBeforeSendMessage(OutgoingMessageEvent ev) { }
    public void OnMemoryExtracted(MemoryEvent ev) { }
    public void OnPersonaChanged(string oldName, string newName) { }

    public void OnBeforePromptBuild(PromptBuildEvent ev)
    {
        if (ev == null) return;
        bool busy;
        string cur, st, prev;
        DateTime since, doneAt;
        lock (singLock)
        {
            busy = busySinging;
            cur = busySong;
            st = busyStage;
            since = busySince;
            prev = lastSong;
            doneAt = lastSongDoneAt;
        }
        if (busy)
        {
            int elapsed = (int)Math.Max(0, (DateTime.Now - since).TotalSeconds);
            string stInfo = string.IsNullOrWhiteSpace(st) ? "处理中" : st;
            ev.SystemPrompt += "\n【唱歌后台实时状态】你当前正在后台异步录制《" + cur + "》（当前阶段：" + stInfo
                             + "，已耗时 " + elapsed + " 秒；唱完后系统会自动把语音发出去）。\n"
                             + "1. 此刻群里/私聊里别人跟你聊别的话题、发表情、日常互动，都只是正常聊天，绝不要把正常对话当成在催你唱歌，像平时一样自然聊天即可；\n"
                             + "2. 只有当对方明确问「歌好了没/怎么还没唱完」或点名催歌时，才顺口自然地提一句进度，不要重复调用 sing 工具；\n"
                             + "3. 歌曲还没录完前，绝不要说「已经唱完/已发送」，也不要模仿「（我刚唱完……）」这种系统日志括号格式。";
        }
        else if (!string.IsNullOrEmpty(prev) && doneAt != DateTime.MinValue)
        {
            double mins = (DateTime.Now - doneAt).TotalMinutes;
            if (mins >= 0 && mins <= 5.0)
            {
                int secAgo = (int)Math.Max(1, (DateTime.Now - doneAt).TotalSeconds);
                ev.SystemPrompt += "\n【唱歌后台实时状态】目前空闲（没有在录歌）。上一首《" + prev + "》已在 "
                                 + secAgo + " 秒前唱完发出，不要说还在录制中，也不要输出「（我刚唱完……）」这种系统括号格式。";
            }
        }
    }

    void CleanOldWork(DateTime now, int hours)
    {
        try
        {
            if (!Directory.Exists(workDir)) return;
            int n = 0;
            foreach (var d in Directory.GetDirectories(workDir))
            {
                try
                {
                    if ((now - Directory.GetLastWriteTime(d)).TotalHours <= hours) continue;
                    Directory.Delete(d, true);
                    n++;
                }
                catch { }
            }
            if (n > 0) host.Log("清理过期临时工作目录 " + n + " 个");
        }
        catch { }
    }

    // ---------------- 主流程状态 ----------------

    volatile bool busySinging;
    string busySong = "";
    string busyStage = "";
    DateTime busySince = DateTime.MinValue;
    long activeRunId;
    long nextRunId;
    string lastSong = "";
    DateTime lastSongDoneAt = DateTime.MinValue;
    readonly object singLock = new object();

    void SetStage(long runId, string stage)
    {
        lock (singLock)
        {
            if (activeRunId != runId) return;
            busyStage = stage ?? "";
        }
        try { host.Invalidate(); } catch { }
    }

    bool TryBeginSing(string song, out long runId)
    {
        runId = 0;
        lock (singLock)
        {
            bool stale = busySinging && (DateTime.Now - busySince).TotalMinutes > 25;
            if (busySinging && !stale) return false;
            runId = ++nextRunId;
            activeRunId = runId;
            busySinging = true;
            busySong = song;
            busyStage = "1/6 准备音源";
            busySince = DateTime.Now;
        }
        try { host.Invalidate(); } catch { }
        return true;
    }

    string BusyText(string wantSong)
    {
        string cur, st;
        DateTime since;
        lock (singLock) { cur = busySong; st = busyStage; since = busySince; }
        if (string.IsNullOrWhiteSpace(cur)) cur = "另一首歌";
        int elapsed = (int)Math.Max(0, (DateTime.Now - since).TotalSeconds);
        int est = 135;
        int left = Math.Max(0, est - elapsed);
        string stageNote = string.IsNullOrWhiteSpace(st) ? "" : ("（当前：" + st + "）");
        if (string.Equals(cur, wantSong, StringComparison.OrdinalIgnoreCase))
        {
            if (left <= 5) return "已经在录《" + cur + "》了" + stageNote + "，马上就好，唱完会自动发出去。";
            return "已经在录《" + cur + "》了" + stageNote + "，大概还剩 " + left + " 秒，唱完会自动发出去。";
        }
        if (left <= 5)
            return "现在正在录《" + cur + "》" + stageNote + "，马上就好了；同一时间只能录一首，等这首唱完再点《" + wantSong + "》吧。";
        return "现在正在录《" + cur + "》" + stageNote + "（还剩约 " + left + " 秒）；同一时间只能录一首，等这首唱完再点《" + wantSong + "》吧。";
    }

    void EndSing(long runId)
    {
        lock (singLock)
        {
            if (activeRunId != runId) return;
            busySinging = false;
            busySong = "";
            busyStage = "";
        }
        InvalidateUiScanCache();
        try { host.Invalidate(); } catch { }
    }

    void SendTxt(long target, string text, string note)
    {
        if (string.IsNullOrEmpty(text)) return;
        try
        {
            var receiptHost = host as IPluginReceiptHost;
            if (note != null && receiptHost != null) receiptHost.SendToWithHistory(target, text, note);
            else if (target != 0) host.SendTo(target, text);
            else host.Reply(text);
        }
        catch { }
    }

    string Sing(string song, string forcedLocalPath = null, bool command = false)
    {
        song = (song ?? "").Trim();
        if (song.Length == 0 && !string.IsNullOrWhiteSpace(forcedLocalPath))
            song = Path.GetFileNameWithoutExtension(forcedLocalPath);
        if (song.Length == 0) return "要唱哪首？";

        // 已取消“短时间内拒绝重唱同一首歌”限制，方便连续反复测试与对比不同参数

        if (FindPython() == null) return "我这儿的唱歌工具还没装好，等我装完再唱给你听";
        if (FindModel() == null) return "还没选我的音色模型，主人先去插件工作台选一个 .pth 吧";

        long runId;
        if (!TryBeginSing(song, out runId))
            return BusyText(song);

        long target = string.IsNullOrEmpty(forcedLocalPath)
            ? (host.CurGroupId > 0 ? host.CurGroupId : -host.CurUserId)
            : 0; // 界面本地试唱直接发到桌面聊天
        string s2 = song;
        string localOverride = forcedLocalPath;

        var th = new System.Threading.Thread(() =>
        {
            try
            {
                string r = Cover(s2, target, localOverride, runId);
                host.Log("sing 完成：" + r);
                bool finished = r != null && r.StartsWith("唱好啦", StringComparison.Ordinal);
                if (finished)
                {
                    lock (singLock)
                    {
                        if (activeRunId == runId)
                        {
                            lastSong = s2;
                            lastSongDoneAt = DateTime.Now;
                        }
                    }
                    // 唱完只发语音条，不再额外发“唱好啦”文字或音频文件
                }
                else
                {
                    SendTxt(target, r, command ? "鱼鱼这次未能完成点歌。" : null);
                }
            }
            catch (Exception ex)
            {
                host.Log("唱歌线程异常：" + ex.GetType().Name + " " + ex.Message);
                SendTxt(target, "这次没唱成，等会儿再试一次？", command ? "鱼鱼这次未能完成点歌。" : null);
            }
            finally { EndSing(runId); }
        });
        th.IsBackground = true;
        th.Start();
        return "已开始在后台录制《" + song + "》（大约 1~3 分钟，唱完后系统会自动发出语音；现在只是刚开始录，请用你平时的口吻简短说一句开始录了，绝不要说已经唱完或模仿系统括号日志）。";
    }

    // ---------------- 本机扫描：找现成的 RVC ----------------

    readonly object rvcScanLock = new object();
    string cachedRvc;
    string lastRvcCfg = "";
    bool scannedOnce;

    static bool LooksLikeRvc(string dir)
    {
        try
        {
            return File.Exists(Path.Combine(dir, "runtime", "python.exe"))
                || File.Exists(Path.Combine(dir, "runtime", "python3.exe"));
        }
        catch { return false; }
    }

    static string TrimDirSlash(string s)
    {
        if (string.IsNullOrEmpty(s)) return s;
        s = s.Trim();
        while (s.Length > 3 && (s[s.Length - 1] == '\\' || s[s.Length - 1] == '/'))
            s = s.Substring(0, s.Length - 1);
        return s;
    }

    string ScanRvc(bool force)
    {
        lock (rvcScanLock)
        {
            string cfg = TrimDirSlash(Cfg("rvcPath", "") ?? "");
            if (!force && scannedOnce && string.Equals(cfg, lastRvcCfg, StringComparison.Ordinal))
                return cachedRvc;
            lastRvcCfg = cfg;
            scannedOnce = true;

            if (cfg.Length > 0)
            {
                string cfgFound = LooksLikeRvc(cfg) ? cfg : FindRvcDir(cfg, 2);
                if (!string.IsNullOrEmpty(cfgFound)) { cachedRvc = TrimDirSlash(cfgFound); return cachedRvc; }
            }

            string localRvc = Path.Combine(root, "rvc");
            string found = FindRvcDir(localRvc, 4);
            if (string.IsNullOrEmpty(found))
            {
                string extRvc = ExternalRvcDir();
                if (!string.IsNullOrEmpty(extRvc)) found = FindRvcDir(extRvc, 4);
            }
            if (string.IsNullOrEmpty(found) && !string.Equals(rvcDir, localRvc, StringComparison.OrdinalIgnoreCase))
                found = FindRvcDir(rvcDir, 4);
            cachedRvc = string.IsNullOrEmpty(found) ? null : TrimDirSlash(found);
            return cachedRvc;
        }
    }

    string ExternalRvcDir()
    {
        try
        {
            string appDir = TrimDirSlash(host != null ? host.AppDir : AppDomain.CurrentDomain.BaseDirectory);
            var parent = Directory.GetParent(appDir);
            if (parent != null) return Path.Combine(parent.FullName, "runtime", "singing-rvc");
        }
        catch { }
        return "";
    }

    string FindRvcDir(string dir, int depth)
    {
        if (depth < 0 || string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;
        if (LooksLikeRvc(dir)) return dir;
        if (depth == 0) return null;
        string[] subs;
        try { subs = Directory.GetDirectories(dir); } catch { return null; }
        foreach (var sub in subs)
        {
            string nm = Path.GetFileName(sub).ToLowerInvariant();
            if (nm == "work" || nm == "songs" || nm == "input" || nm == "__pycache__"
                || nm == "_tmp_model" || nm == "logs" || nm == "trained") continue;
            string r = FindRvcDir(sub, depth - 1);
            if (r != null) return r;
        }
        return null;
    }

    // ---------------- 工具定位 ----------------

    string FindPython()
    {
        string sc = ScanRvc(false);
        if (sc == null) return null;
        string p = Path.Combine(sc, "runtime", "python.exe");
        if (File.Exists(p)) return p;
        p = Path.Combine(sc, "runtime", "python3.exe");
        return File.Exists(p) ? p : null;
    }

    string FindFfmpeg()
    {
        string sc = ScanRvc(false);
        if (sc == null) return null;
        foreach (var sub in new[] { sc, Path.Combine(sc, "runtime"), Path.Combine(sc, "tools") })
        {
            string p = Path.Combine(sub, "ffmpeg.exe");
            if (File.Exists(p)) return p;
        }
        return null;
    }

    string FindInfer()
    {
        string p = Path.Combine(root, "rvc_cli.py");
        return File.Exists(p) ? p : null;
    }

    string FindStudioDsp()
    {
        string p = Path.Combine(root, "studio_dsp.py");
        return File.Exists(p) ? p : null;
    }

    bool HasBundledWeight(string fileName)
    {
        string sc = ScanRvc(false);
        if (sc == null) return false;
        return File.Exists(Path.Combine(sc, "assets", "pymss_weights", fileName));
    }

    // ---- IHealth：插件设置页状态灯 ----
    public bool Ready() { return FindPython() != null && FindInfer() != null && FindModel() != null; }

    public string HealthText()
    {
        bool isBusy;
        string cs, st;
        lock (singLock) { isBusy = busySinging; cs = busySong; st = busyStage; }
        if (isBusy)
            return "录制中：《" + cs + "》 · " + st;
        string dl = DownloadingText();
        if (dl != null) return dl;

        string sc = ScanRvc(false);
        string model = FindModel();
        if (sc == null)
            return "还没装 RVC：点下方「打开下载」获取 2026 整合包，解压到 plugin\\singing\\rvc\\ → 重载插件";
        if (model == null)
            return "RVC 已就绪｜还差一步：点下方「选音色」选择 .pth 音色模型";
        string mix = NormalizeMix(Cfg("mix", "studio"));
        string harm = NormalizeHarmony(Cfg("harmony", "keep"));
        return "商用翻唱棚就绪｜音色：" + Path.GetFileName(model) + "｜混音：" + MixLabel(mix) + "｜和声：" + HarmonyLabel(harm);
    }

    const long RvcTotalBytes = 1095693351;
    static string FmtMB(long b) { return (b / 1024.0 / 1024.0).ToString("0") + " MB"; }

    string DownloadingText()
    {
        try
        {
            string dir = Path.Combine(root, "rvc");
            if (!Directory.Exists(dir)) return null;
            string lockFile = Path.Combine(dir, "_downloading.lock");
            string part = Path.Combine(dir, "_rvc_download.pkg");
            bool locked = File.Exists(lockFile);
            long have = File.Exists(part) ? new FileInfo(part).Length : 0;

            if (locked)
            {
                try
                {
                    DateTime t1 = File.GetLastWriteTime(lockFile);
                    DateTime t2 = File.Exists(part) ? File.GetLastWriteTime(part) : t1;
                    DateTime last = t1 > t2 ? t1 : t2;
                    if ((DateTime.Now - last).TotalMinutes > 10) locked = false;
                }
                catch { }
            }
            if (!locked && have <= 0) return null;

            int pct = (int)Math.Min(100, Math.Round(have * 100.0 / RvcTotalBytes));
            if (locked && have <= 0) return "正在下载 RVC：准备中…";
            if (locked) return "正在下载 RVC：" + pct + "%（" + FmtMB(have) + " / " + FmtMB(RvcTotalBytes) + "）";
            return "发现未完成的下载：" + FmtMB(have);
        }
        catch { return null; }
    }

    string FindModel()
    {
        RefreshUiScanCacheIfStale();
        lock (uiScanLock) return uiCachedModel;
    }

    string FindModelUncached()
    {
        string cfg = Cfg("modelname", "");
        if (cfg.Length > 0 && File.Exists(cfg)) return cfg;
        try
        {
            string effRvc = ScanRvc(false) ?? rvcDir;
            foreach (var dir in new[] { modelsDir, Path.Combine(effRvc, "weights"), Path.Combine(effRvc, "assets", "weights") })
            {
                if (!Directory.Exists(dir)) continue;
                var files = Directory.GetFiles(dir, "*.pth", SearchOption.AllDirectories);
                if (files.Length > 0) return files[0];
            }
        }
        catch { }
        return null;
    }

    string FindIndex(string model)
    {
        RefreshUiScanCacheIfStale();
        lock (uiScanLock)
        {
            if (string.Equals(model ?? "", uiCachedIndexModel, StringComparison.Ordinal))
                return uiCachedIndex;
        }
        return FindIndexUncached(model);
    }

    string FindIndexUncached(string model)
    {
        string cfg = Cfg("indexname", "");
        if (cfg.Length > 0 && File.Exists(cfg)) return cfg;
        try
        {
            if (model != null)
            {
                string mStem = Path.GetFileNameWithoutExtension(model);
                var near = Directory.GetFiles(Path.GetDirectoryName(model), "*.index");
                foreach (var f in near)
                    if (Path.GetFileName(f).IndexOf(mStem, StringComparison.OrdinalIgnoreCase) >= 0) return f;
                if (near.Length > 0) return near[0];
            }
            if (Directory.Exists(modelsDir))
            {
                var all = Directory.GetFiles(modelsDir, "*.index", SearchOption.AllDirectories);
                if (all.Length > 0) return all[0];
            }
        }
        catch { }
        return null;
    }

    // ---------------- 成品与本地曲库 ----------------

    void CleanOldSongs(DateTime now, int hours = 6)
    {
        try
        {
            if (!Directory.Exists(songsDir)) return;
            int n = 0;
            foreach (var f in Directory.GetFiles(songsDir))
            {
                try
                {
                    if ((now - File.GetLastWriteTime(f)).TotalHours <= hours) continue;
                    File.Delete(f); n++;
                }
                catch { }
            }
            if (n > 0) host.Log("清理旧成品 " + n + " 个（超过 " + hours + " 小时）");
        }
        catch { }
    }

    /// <summary>input\ 里智能关键词匹配本地无损/高清音频（如「四凤版雨爱」可匹配「四凤 - 雨爱.flac」）</summary>
    string FindInInput(string song)
    {
        try
        {
            if (!Directory.Exists(inputDir)) return null;
            string want = Sanitize(song).ToLowerInvariant();
            var tokens = ExtractQueryTokens(song);
            string best = null;
            int bestScore = 0;

            foreach (var f in Directory.GetFiles(inputDir))
            {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext != ".mp3" && ext != ".wav" && ext != ".flac" && ext != ".m4a" && ext != ".ogg") continue;
                string name = HalfWidth(Path.GetFileNameWithoutExtension(f)).ToLowerInvariant();
                int sc = 0;
                if (Sanitize(name) == want) sc = 200;
                else if (want.Length >= 2 && (name.Contains(want) || want.Contains(name))) sc = 100;
                else if (tokens.Count > 0)
                {
                    int hits = 0;
                    foreach (var tk in tokens)
                        if (name.IndexOf(tk, StringComparison.Ordinal) >= 0) hits++;
                    if (hits == tokens.Count) sc = 150 + hits * 10;
                    else if (hits > 0 && tokens.Count == 1) sc = 80;
                }
                // 无损优先作为平局加分
                if (sc > 0 && (ext == ".flac" || ext == ".wav")) sc += 5;
                if (sc > bestScore) { bestScore = sc; best = f; }
            }
            return best;
        }
        catch { return null; }
    }

    string SaveToCache(string fromPath, string title)
    {
        try
        {
            Directory.CreateDirectory(songsDir);
            string ext = Path.GetExtension(fromPath);
            if (string.IsNullOrEmpty(ext)) ext = ".wav";
            string target = Path.Combine(songsDir, Sanitize(title) + ext);
            if (File.Exists(target)) { try { File.Delete(target); } catch { } }
            File.Copy(fromPath, target, true);
            host.Log("已存入成品目录：" + Path.GetFileName(target) + "（" + (new FileInfo(target).Length / 1024) + " KB）");
            return target;
        }
        catch (Exception ex) { host.Log("存成品失败：" + ex.GetType().Name); return null; }
    }

    static string Sanitize(string s)
    {
        if (string.IsNullOrEmpty(s)) return "song";
        var bad = Path.GetInvalidFileNameChars();
        var sb = new System.Text.StringBuilder();
        foreach (var ch in s)
        {
            bool ok = true;
            foreach (var b in bad) if (ch == b) { ok = false; break; }
            sb.Append(ok ? ch : '_');
        }
        string r = sb.ToString().Trim().Trim('.');
        return r.Length == 0 ? "song" : (r.Length > 60 ? r.Substring(0, 60) : r);
    }

    static string SanitizeArg(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        return System.Text.RegularExpressions.Regex.Replace(s.Trim(), "[^0-9A-Za-z._:\\-]", "");
    }

    // ---------------- 配置规范化与展示标签 ----------------

    static string NormalizeMix(string v)
    {
        string s = (v ?? "studio").Trim().ToLowerInvariant();
        if (s == "clear" || s == "live" || s == "raw" || s == "studio") return s;
        return "studio";
    }

    static string NormalizeHarmony(string v)
    {
        string s = (v ?? "keep").Trim().ToLowerInvariant();
        if (s == "keep" || s == "lead_only" || s == "off") return s;
        return "keep";
    }

    static string NormalizeDereverb(string v)
    {
        string s = (v ?? "gentle").Trim();
        string lo = s.ToLowerInvariant();
        if (lo.Length == 0 || lo == "gentle" || lo == "on" || lo == "true" || lo == "1") return "gentle";
        if (lo == "strong" || lo == "aggressive" || lo.IndexOf("19.1729", StringComparison.Ordinal) >= 0) return "strong";
        if (lo == "off" || lo == "none" || lo == "false" || lo == "0") return "off";
        if (lo.IndexOf("18.8050", StringComparison.Ordinal) >= 0) return "gentle";
        return SanitizeArg(s); // 保留用户手填自定义模型名
    }

    static string NormalizeQuality(string v)
    {
        string s = (v ?? "lossless").Trim().ToLowerInvariant();
        if (s == "lossless" || s == "exhigh" || s == "higher") return s;
        return "lossless";
    }

    static string NormalizeF0(string v)
    {
        string s = SanitizeArg(v).ToLowerInvariant();
        if (s == "harvest") return "fcpe"; // RVC 2026 已移除 harvest，自动升级为 fcpe
        if (s == "rmvpe" || s == "fcpe" || s == "pm") return s;
        return "rmvpe";
    }

    static string NormalizeQqFile(string v)
    {
        string s = (v ?? "off").Trim().ToLowerInvariant();
        if (s == "mp3_320" || s == "mp3" || s == "320k") return "mp3_320";
        if (s == "flac" || s == "lossless") return "flac";
        if (s == "wav") return "wav";
        if (s == "off" || s == "none" || s == "false" || s == "0") return "off";
        return "off";
    }

    static string QqFileLabel(string qf)
    {
        if (qf == "flac") return "无损FLAC";
        if (qf == "wav") return "无损WAV";
        if (qf == "off") return "仅语音条";
        return "320k MP3";
    }

    static string MixLabel(string m)
    {
        if (m == "clear") return "清透流行";
        if (m == "live") return "现场氛围";
        if (m == "raw") return "原声直出";
        return "商用母带";
    }

    static string HarmonyLabel(string h)
    {
        if (h == "lead_only") return "仅留主唱";
        if (h == "off") return "关闭";
        return "留原和声";
    }

    static string DereverbLabel(string d)
    {
        if (d == "strong") return "强力19.2";
        if (d == "off") return "关闭";
        if (d == "gentle") return "温和18.8";
        return Clip(d, 12);
    }

    static string QualityLabel(string q)
    {
        if (q == "exhigh") return "极高320k";
        if (q == "higher") return "高品192k";
        return "无损优先";
    }

    static string PitchLabel(string p)
    {
        string s = HalfWidth(p ?? "auto").Trim().ToLowerInvariant();
        if (s == "auto" || s.Length == 0) return "智能八度";
        if (s == "auto_key") return "伴奏随转";
        if (s == "0") return "保持原调";
        return s + " 半音";
    }

    // ---------------- 商用级 6 阶段翻唱主流程 ----------------

    string Cover(string song, long target, string forcedLocalPath = null, long runId = 0)
    {
        string py = FindPython();
        string rvcRoot = ScanRvc(false);
        if (py == null || rvcRoot == null) return "RVC 还没装：点插件页的「打开下载」，解压到 plugin\\singing\\rvc\\";

        string dsp = FindStudioDsp();
        string ff = FindFfmpeg();
        string infer = FindInfer();
        string model = FindModel();
        if (infer == null) return "找不到 rvc_cli.py（插件目录不完整，请重新解压插件）";
        if (model == null) return "还没选音色模型：在插件工作台点「选音色」选一个 .pth";

        string title = song;
        string err = "";
        string localFile = (!string.IsNullOrEmpty(forcedLocalPath) && File.Exists(forcedLocalPath))
            ? forcedLocalPath
            : FindInInput(song);

        string dir = Path.Combine(workDir, "sing_" + DateTime.Now.ToString("MMdd_HHmmss") + "_" + Guid.NewGuid().ToString("N").Substring(0, 6));
        Directory.CreateDirectory(dir);
        bool keepDirBriefly = false;
        var swTotal = Stopwatch.StartNew();
        try
        {
            // ========== 阶段 1/6：获取音源（本地无损优先，否则网易云智能匹配 + 无损优先 + 规避试听） ==========
            SetStage(runId, "1/6 获取音源");
            string srcAudio = null;

            if (localFile != null)
            {
                string ext = Path.GetExtension(localFile);
                if (string.IsNullOrEmpty(ext)) ext = ".wav";
                srcAudio = Path.Combine(dir, "src" + ext);
                File.Copy(localFile, srcAudio, true);
                title = Path.GetFileNameWithoutExtension(localFile);
                host.Log("使用本地高清音频：" + Path.GetFileName(localFile) + "（" + (new FileInfo(srcAudio).Length / 1024) + " KB）");
            }
            else
            {
                string cookie = Cfg("cookie", "");
                if (cookie.Length == 0) return "这首歌我这儿搜不到呀，你把音频丢进 plugin\\singing\\input\\ 我再唱（或者填个网易云 Cookie）";
                var cands = SearchCandidates(song, out err);
                if (cands == null || cands.Count == 0) return string.IsNullOrEmpty(err) ? ("搜不到《" + song + "》") : err;

                string qualityPref = NormalizeQuality(Cfg("quality", "lossless"));
                bool downloaded = false;
                bool anyUrl = false;
                NcmCandidate fallbackTrialCand = null;
                string fallbackTrialUrl = null;
                string fallbackTrialExt = ".mp3";

                int maxTry = Math.Min(6, cands.Count);
                for (int ci = 0; ci < maxTry; ci++)
                {
                    var cand = cands[ci];
                    string durStr = cand.DurationMs > 0
                        ? ((cand.DurationMs / 60000) + ":" + ((cand.DurationMs / 1000) % 60).ToString("00"))
                        : "未知";
                    host.Log("候选 #" + (ci + 1) + "（得分 " + cand.Score + "，时长 " + durStr + "）：《" + cand.Name + "》 - " + cand.Artists
                             + (string.IsNullOrEmpty(cand.Alias) ? "" : " [" + cand.Alias + "]") + " (id=" + cand.Id + ")");
                    bool isTrial;
                    string dlExt;
                    string gotLevel;
                    long urlTimeMs;
                    string url = SongUrl(cand.Id, cookie, qualityPref, cand.DurationMs, out isTrial, out dlExt, out gotLevel, out urlTimeMs);
                    if (string.IsNullOrWhiteSpace(url))
                    {
                        host.Log("候选 #" + (ci + 1) + " 无可用直链（版权/VIP限制），顺延下一首…");
                        continue;
                    }
                    anyUrl = true;
                    // 若是 VIP 试听或实际返回音频明显短于整曲（例如 30~60s 试听切条），先留作最后兜底，继续找完整版！
                    if (isTrial && cand.DurationMs > 60000)
                    {
                        host.Log("候选 #" + (ci + 1) + " 仅返回试听片段（" + (urlTimeMs / 1000) + "s / 整曲 " + durStr + "），顺延查找完整版…");
                        if (fallbackTrialCand == null)
                        {
                            fallbackTrialCand = cand;
                            fallbackTrialUrl = url;
                            fallbackTrialExt = dlExt;
                        }
                        continue;
                    }
                    string dst = Path.Combine(dir, "src" + dlExt);
                    if (Download(url, dst))
                    {
                        srcAudio = dst;
                        title = cand.Name;
                        downloaded = true;
                        host.Log("下载完整音源成功：《" + title + "》 [" + gotLevel + " " + dlExt + "，时长 " + durStr + "] " + (new FileInfo(dst).Length / 1024) + " KB");
                        break;
                    }
                    host.Log("候选 #" + (ci + 1) + " 下载失败，重取直链再试一次…");
                    string url2 = SongUrl(cand.Id, cookie, qualityPref, cand.DurationMs, out isTrial, out dlExt, out gotLevel, out urlTimeMs);
                    if (!string.IsNullOrWhiteSpace(url2))
                    {
                        dst = Path.Combine(dir, "src" + dlExt);
                        if (Download(url2, dst))
                        {
                            srcAudio = dst;
                            title = cand.Name;
                            downloaded = true;
                            host.Log("重试下载成功：《" + title + "》 [" + gotLevel + " " + dlExt + "，时长 " + durStr + "] " + (new FileInfo(dst).Length / 1024) + " KB");
                            break;
                        }
                    }
                }

                // 如果全部候选都只给了 VIP 试听，则明确记日志并退回最佳候选试听
                if (!downloaded && fallbackTrialCand != null && !string.IsNullOrWhiteSpace(fallbackTrialUrl))
                {
                    string dst = Path.Combine(dir, "src" + fallbackTrialExt);
                    if (Download(fallbackTrialUrl, dst))
                    {
                        srcAudio = dst;
                        title = fallbackTrialCand.Name;
                        downloaded = true;
                        host.Log("提示：所有候选均受 VIP 限制，已使用最佳候选试听片段：《" + title + "》（填 VIP Cookie 或本地拖入无损可唱完整版）");
                    }
                }

                if (!downloaded || srcAudio == null)
                {
                    if (!anyUrl) return "这首我这儿播不了（前 " + maxTry + " 条结果均受版权限制），你把文件放进 plugin\\singing\\input\\ 我就能唱";
                    return "这首歌没下载下来（网易云那边连接被掐了），过几分钟再点一次；或者把音频放进 plugin\\singing\\input\\ 我就能唱";
                }
            }

            // ========== 阶段 2/6：BS-RoFormer 人声/伴奏分离（100% 离线优先） ==========
            SetStage(runId, "2/6 BS-RoFormer 人声分离");
            string sepOut = Path.Combine(dir, "sep");
            string sepModel = SanitizeArg(Cfg("separate", ""));
            if (sepModel.Length == 0) sepModel = DefaultSeparator;
            int r1 = RunSeparate(py, dsp, rvcRoot, sepModel, srcAudio, sepOut);
            if (r1 != 0) return "这段伴奏我拆不出来，等我修一下（人声分离组件）";
            string vocals = FindStem(sepOut, true);
            string inst = FindStem(sepOut, false);
            if (vocals == null) return "伴奏拆出来是空的，这首歌可能没有能唱的人声轨";
            host.Log("人声分离完成（人声=" + Path.GetFileName(vocals) + "｜伴奏=" + (inst == null ? "无" : Path.GetFileName(inst)) + "）");

            // ========== 阶段 3/6：Mel-Band RoFormer Karaoke 主唱/和声分离 ==========
            string harmMode = NormalizeHarmony(Cfg("harmony", "keep"));
            string backingHarmony = null;
            if (harmMode != "off" && HasBundledWeight(DefaultKaraoke))
            {
                SetStage(runId, "3/6 主唱与和声拆分");
                string karOut = Path.Combine(dir, "karaoke");
                int rKar = RunSeparate(py, dsp, rvcRoot, "karaoke", vocals, karOut);
                string leadStem = FindBySuffix(karOut, "_karaoke") ?? FindStem(karOut, true);
                string backStem = FindBySuffix(karOut, "_other") ?? FindStem(karOut, false);
                if (rKar == 0 && leadStem != null)
                {
                    vocals = leadStem;
                    if (harmMode == "keep" && backStem != null) backingHarmony = backStem;
                    host.Log("主唱和声分离完成（主唱=" + Path.GetFileName(leadStem)
                             + "｜和声=" + (backingHarmony != null ? "已保留铺底" : (harmMode == "lead_only" ? "已剔除仅留主唱" : "无")) + "）");
                }
                else host.Log("主唱和声分离未成功（退出码 " + rKar + "），使用全人声轨继续");
            }

            // ========== 阶段 4/6：Mel-Band RoFormer 去混响 ==========
            string dvMode = NormalizeDereverb(Cfg("dereverb", "gentle"));
            if (dvMode != "off" && dvMode.Length > 0)
            {
                SetStage(runId, "4/6 人声去混响（" + DereverbLabel(dvMode) + "）");
                string dvOut = Path.Combine(dir, "dereverb");
                int rDv = RunSeparate(py, dsp, rvcRoot, dvMode, vocals, dvOut);
                string dry = FindBySuffix(dvOut, "_noreverb");
                if (rDv == 0 && dry != null)
                {
                    vocals = dry;
                    host.Log("去混响完成（" + Path.GetFileName(dry) + "）");
                }
                else host.Log("去混响未跑成（退出码 " + rDv + "），使用当前干声继续");
            }

            // ========== 阶段 5/6：GPU 音高防跑调分析 + RVC 商用精修换声 ==========
            SetStage(runId, "5/6 音高规划 & RVC 换声");
            int vocalPitch, instPitch;
            PlanMusicalPitch(py, dsp, rvcRoot, vocals, out vocalPitch, out instPitch);

            string outVocal = Path.Combine(dir, "vocal_conv.wav");
            string index = FindIndex(model);
            string f0 = NormalizeF0(Cfg("f0method", "rmvpe"));
            string dev = SanitizeArg(Cfg("device", ""));
            double ir = CfgDouble("indexRate", 0.35, 0.0, 1.0);
            double protect = CfgDouble("protect", 0.33, 0.0, 0.5);
            double rms = CfgDouble("rms", 0.25, 0.0, 1.0);

            Func<string, int> runConvert = method =>
            {
                if (File.Exists(outVocal)) { try { File.Delete(outVocal); } catch { } }
                string a = "\"" + infer + "\" --rvc \"" + rvcRoot + "\""
                         + " --input \"" + vocals + "\" --output \"" + outVocal + "\""
                         + " --model \"" + model + "\" --pitch " + vocalPitch + " --f0method " + method
                         + " --protect " + protect.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                         + " --rms " + rms.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                         + " --target-sr 48000";
                if (dev.Length > 0) a += " --device " + dev;
                if (index != null)
                    a += " --index \"" + index + "\" --index-rate " + ir.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
                return RunEx(py, a, Path.GetDirectoryName(infer), 900000);
            };

            int r2 = runConvert(f0);
            if ((r2 != 0 || !File.Exists(outVocal)) && f0 != "fcpe")
            {
                host.Log("f0=" + f0 + " 未跑通（退出码 " + r2 + "），自动回退 fcpe 重试…");
                r2 = runConvert("fcpe");
                if (r2 == 0 && File.Exists(outVocal)) f0 = "fcpe";
            }
            if ((r2 != 0 || !File.Exists(outVocal)) && f0 != "pm")
            {
                host.Log("f0=" + f0 + " 仍未跑通，兜底回退 pm 重试…");
                r2 = runConvert("pm");
                if (r2 == 0 && File.Exists(outVocal)) f0 = "pm";
            }
            if (r2 != 0 || !File.Exists(outVocal)) return "唱到一半卡住了，等我修一下（换声组件）";
            host.Log("RVC 精修换声完成（人声变调 " + (vocalPitch > 0 ? "+" : "") + vocalPitch
                     + "｜伴奏同步 " + (instPitch > 0 ? "+" : "") + instPitch
                     + "｜f0=" + f0 + "｜index=" + ir.ToString("0.00") + "｜protect=" + protect.ToString("0.00") + "）");

            // ========== 阶段 6/6：商用级立体声卷积混音 & 双通线性 EBU R128 母带 ==========
            string mixPreset = NormalizeMix(Cfg("mix", "studio"));
            SetStage(runId, "6/6 " + MixLabel(mixPreset) + "母带混音");
            double vocalGainDb = CfgDouble("vocalGain", 0.0, -9.0, 9.0);
            int maxSec = CfgInt("maxsec", 55);
            if (maxSec > 0)
            {
                if (maxSec < 5) maxSec = 5;
                if (maxSec > 3600) maxSec = 3600;
            }
            else maxSec = 0;

            bool needFullForQqFile = false;
            string finalFull = Path.Combine(dir, "final_full.wav");
            string finalCut = Path.Combine(dir, "final_cut.wav");
            bool mixedOk = false;

            if (dsp != null && ff != null)
            {
                string mArgs = "\"" + dsp + "\" mix"
                             + " --lead \"" + outVocal + "\""
                             + " --preset " + mixPreset
                             + " --vocal-gain-db " + vocalGainDb.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                             + " --inst-pitch " + instPitch
                             + " --max-sec " + maxSec
                             + " --ffmpeg \"" + ff + "\""
                             + " --output \"" + finalFull + "\"";
                if (needFullForQqFile && maxSec > 0) mArgs += " --cut-output \"" + finalCut + "\"";
                if (inst != null) mArgs += " --inst \"" + inst + "\"";
                if (backingHarmony != null) mArgs += " --backing \"" + backingHarmony + "\"";

                int rMix = RunEx(py, mArgs, dir, 360000);
                if (rMix == 0 && File.Exists(finalFull))
                {
                    mixedOk = true;
                    host.Log("商用混音母带完成（预设=" + mixPreset
                             + "｜和声铺底=" + (backingHarmony != null ? "开" : "关")
                             + "｜人声微调=" + vocalGainDb.ToString("+0.0;-0.0;0.0") + "dB"
                             + "｜总耗时 " + Math.Round(swTotal.Elapsed.TotalSeconds) + "s）");
                }
                else
                {
                    host.Log("studio_dsp 混音未通过（退出码 " + rMix + "），回退基础 FFmpeg 混音");
                }
            }

            if (!mixedOk)
            {
                if (inst != null && ff != null)
                {
                    string cutFlag = (!needFullForQqFile && maxSec > 0) ? (" -t " + maxSec) : "";
                    int rFb = RunEx(ff, "-y -i \"" + outVocal + "\" -i \"" + inst + "\"" + cutFlag
                                      + " -filter_complex \"[0:a][1:a]amix=inputs=2:duration=shortest:dropout_transition=0,alimiter=limit=0.95\" -c:a pcm_s16le -ar 48000 -ac 2 \"" + finalFull + "\"", dir, 300000);
                    if (rFb != 0 || !File.Exists(finalFull)) return "录完合不起来，等我修一下（混音）";
                    if (needFullForQqFile && maxSec > 0)
                        RunEx(ff, "-y -i \"" + finalFull + "\" -t " + maxSec + " -c:a pcm_s16le -ar 48000 -ac 2 \"" + finalCut + "\"", dir, 120000);
                }
                else
                {
                    finalFull = outVocal;
                }
            }

            // 仅发送语音条，不再额外发送高清音频文件或“唱好啦”文本播报
            string voiceFile = finalFull;
            string cached = CfgBool("cache", true) ? SaveToCache(voiceFile, title) : null;
            string sendPath = (!string.IsNullOrEmpty(cached) && File.Exists(cached)) ? cached : voiceFile;
            if (sendPath == voiceFile) keepDirBriefly = true;

            bool voiceSent = host.SendVoiceTo(target, sendPath);
            if (voiceSent) return "唱好啦～";
            if (target != 0) return "歌录好了，但语音没发出去。";
            return "成品在 " + sendPath + "，发送失败了";
        }
        finally
        {
            string dClean = dir;
            if (keepDirBriefly)
                host.Later(60000, () => { try { if (Directory.Exists(dClean)) Directory.Delete(dClean, true); } catch { } });
            else
                try { if (Directory.Exists(dClean)) Directory.Delete(dClean, true); } catch { }
        }
    }

    /// <summary>导出 QQ 高清整首音频文件（320k MP3 / 无损 FLAC / 无损 WAV），落盘至 songs\ 防止临时目录提前清理</summary>
    string ExportQqHdFile(string ff, string fullWav, string title, string mode, string workSubDir)
    {
        try
        {
            Directory.CreateDirectory(songsDir);
            string baseName = Sanitize(title) + "_高清母带";
            if (mode == "wav")
            {
                string dst = Path.Combine(songsDir, baseName + ".wav");
                File.Copy(fullWav, dst, true);
                return dst;
            }
            if (ff == null) return null;
            if (mode == "flac")
            {
                string dst = Path.Combine(songsDir, baseName + ".flac");
                int rc = RunEx(ff, "-y -i \"" + fullWav + "\" -c:a flac -compression_level 5 -ar 48000 -ac 2 \"" + dst + "\"", workSubDir, 180000);
                return (rc == 0 && File.Exists(dst)) ? dst : null;
            }
            // 默认 mp3_320（320kbps CBR 48kHz 立体声，手机/电脑 QQ 点开直接播放）
            string mp3Dst = Path.Combine(songsDir, baseName + ".mp3");
            int rc2 = RunEx(ff, "-y -i \"" + fullWav + "\" -c:a libmp3lame -b:a 320k -ar 48000 -ac 2 \"" + mp3Dst + "\"", workSubDir, 180000);
            return (rc2 == 0 && File.Exists(mp3Dst)) ? mp3Dst : null;
        }
        catch (Exception ex)
        {
            host.Log("导出高清音频失败：" + ex.GetType().Name);
            return null;
        }
    }

    /// <summary>向指定 QQ 群或私聊发送文件（后台线程安全，不依赖 ThreadStatic 会话上下文）</summary>
    bool SendFileTo(long target, string filePath)
    {
        if (target == 0 || string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return false;
        long groupId = target > 0 ? target : 0;
        long userId = target < 0 ? Math.Abs(target) : 0;
        try
        {
            var v2 = host as IPluginHostV2;
            if (v2 != null)
            {
                string uri = "file:///" + filePath.Replace('\\', '/');
                string name = Path.GetFileName(filePath);
                string action = groupId > 0 ? "send_group_msg" : "send_private_msg";
                string idKey = groupId > 0 ? "group_id" : "user_id";
                long idVal = groupId > 0 ? groupId : userId;
                string pJson = "{\"" + idKey + "\":" + idVal
                             + ",\"message\":[{\"type\":\"file\",\"data\":{\"file\":\"" + Esc(uri)
                             + "\",\"name\":\"" + Esc(name) + "\"}}]}";
                return v2.SendRawOneBot(action, pJson);
            }
            if (host != null && host.Form != null)
            {
                var mi = host.Form.GetType().GetMethod("PluginSendFile",
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (mi != null)
                    return (bool)mi.Invoke(host.Form, new object[] { groupId, userId, filePath });
            }
        }
        catch (Exception ex) { host.Log("发送 QQ 文件失败：" + ex.GetType().Name); }
        return false;
    }

    int RunSeparate(string py, string dsp, string rvcRoot, string modelName, string inputWav, string outDir)
    {
        if (dsp != null)
        {
            string a = "\"" + dsp + "\" separate --rvc \"" + rvcRoot + "\" --model \"" + modelName
                     + "\" --input \"" + inputWav + "\" --output \"" + outDir + "\" --device auto";
            int rc = RunEx(py, a, rvcRoot, 1800000);
            if (rc == 0) return 0;
            host.Log("离线分离引擎退出 " + rc + "，尝试回退 pymss.cli…");
        }
        string cliModel = modelName;
        if (cliModel == "bs_roformer_317") cliModel = DefaultSeparator;
        else if (cliModel == "bs_roformer_368") cliModel = "model_bs_roformer_ep_368_sdr_12.9628.ckpt";
        else if (cliModel == "karaoke") cliModel = DefaultKaraoke;
        else if (cliModel == "gentle") cliModel = DefaultDereverb;
        else if (cliModel == "strong") cliModel = DefaultDereverbStrong;
        return RunEx(py, "-m tools.pymss.cli infer " + cliModel + " -i \"" + inputWav + "\" -o \"" + outDir + "\" --device auto", rvcRoot, 1800000);
    }

    /// <summary>
    /// 音乐学防跑调音高规划：
    ///   - auto     → GPU FCPE 测能量加权中位音高，严格对齐纯八度（-12 / 0 / +12），伴奏不动，100% 绝不跑调
    ///   - auto_key → 纯八度 + 伴奏柔和转调（±3 半音内），精准落入最佳音区且 100% 同调和谐
    ///   - 手动数字 → 如填 +3 / -2 等非八度半音，自动同步给伴奏与和声加上相同转调，杜绝跑调
    /// </summary>
    void PlanMusicalPitch(string py, string dsp, string rvcRoot, string vocals, out int vocalPitch, out int instPitch)
    {
        vocalPitch = 0;
        instPitch = 0;
        string raw = HalfWidth(Cfg("pitch", "auto") ?? "auto").Trim().ToLowerInvariant();
        if (raw.Length == 0) raw = "auto";
        double target = CfgDouble("targetF0", 260.0, 120.0, 520.0);

        // 手动纯八度（0 / +12 / -12）无需跑音高检测，直接秒过
        int fixedVal;
        if (raw != "auto" && raw != "auto_key" && int.TryParse(raw, out fixedVal))
        {
            if (fixedVal > 18) fixedVal = 18;
            if (fixedVal < -18) fixedVal = -18;
            vocalPitch = fixedVal;
            int rem = ((fixedVal + 6) % 12 + 12) % 12 - 6;
            instPitch = rem;
            host.Log("变调（手动）：人声 " + (vocalPitch > 0 ? "+" : "") + vocalPitch
                     + " 半音｜伴奏同步 " + (instPitch > 0 ? "+" : "") + instPitch + " 半音");
            return;
        }

        if (dsp != null)
        {
            string stdout, stderr;
            string a = "\"" + dsp + "\" analyze-pitch --rvc \"" + rvcRoot + "\" --input \"" + vocals
                     + "\" --mode " + SanitizeArg(raw)
                     + " --target-f0 " + target.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            int rc = RunCapture(py, a, rvcRoot, 180000, out stdout, out stderr);
            if (rc == 0 && !string.IsNullOrEmpty(stdout))
            {
                foreach (var line in stdout.Split('\n'))
                {
                    string ln = line.Trim();
                    if (!ln.StartsWith("PITCH_JSON:")) continue;
                    try
                    {
                        var d = ParseJsonObject(ln.Substring("PITCH_JSON:".Length));
                        if (d != null)
                        {
                            object vp, ip, mf, md;
                            if (d.TryGetValue("vocal_pitch", out vp) && vp != null)
                                vocalPitch = Convert.ToInt32(vp, System.Globalization.CultureInfo.InvariantCulture);
                            if (d.TryGetValue("inst_pitch", out ip) && ip != null)
                                instPitch = Convert.ToInt32(ip, System.Globalization.CultureInfo.InvariantCulture);
                            double med = (d.TryGetValue("median_f0", out mf) && mf != null)
                                ? Convert.ToDouble(mf, System.Globalization.CultureInfo.InvariantCulture) : 0;
                            string meth = (d.TryGetValue("method", out md) && md != null) ? Convert.ToString(md) : "fcpe";
                            host.Log("智能防跑调规划（" + meth + "）：原唱中位 " + Math.Round(med) + " Hz → 目标 " + Math.Round(target)
                                     + " Hz → 人声 " + (vocalPitch > 0 ? "+" : "") + vocalPitch
                                     + "｜伴奏 " + (instPitch > 0 ? "+" : "") + instPitch + " 半音");
                            return;
                        }
                    }
                    catch { }
                }
            }
            host.Log("音高分析未返回结果（退出码 " + rc + "），保持原调 0 半音");
        }
    }

    // ---------------- 网易云 weapi（AES-128-CBC + 无填充 RSA） ----------------

    static string Esc(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new System.Text.StringBuilder(s.Length + 8);
        foreach (var c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append(@"\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default: if (c < ' ') sb.Append(' '); else sb.Append(c); break;
            }
        }
        return sb.ToString();
    }

    const string NCM_MOD =
        "e0b509f6259df8642dbc35662901477df22677ec152b5ff68ace615bb7b725152b3ab17a876aea8a5aa76d2e417629ec4" +
        "ee341f56135fccf695280104e0312ecbda92557c93870114af6c9d05c4f7f0c3685b7a46bee255932575cce10b424d81" +
        "3cfe4875d3e82047b97ddef52741d546b8e289dc6935b3ece0462db0a22b8e7";
    const string NCM_NONCE = "0CoJUm6Qyw8W8jud";
    const string NCM_IV = "0102030405060708";
    const string NCM_CHARS = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";

    static string NcmRandomKey16()
    {
        var buf = new byte[16];
        using (var rng = new System.Security.Cryptography.RNGCryptoServiceProvider())
            rng.GetBytes(buf);
        var sb = new System.Text.StringBuilder(16);
        for (int i = 0; i < 16; i++) sb.Append(NCM_CHARS[buf[i] % NCM_CHARS.Length]);
        return sb.ToString();
    }

    static string NcmAesB64(string text, string key)
    {
        using (var aes = System.Security.Cryptography.Aes.Create())
        {
            aes.Mode = System.Security.Cryptography.CipherMode.CBC;
            aes.Padding = System.Security.Cryptography.PaddingMode.PKCS7;
            aes.Key = System.Text.Encoding.UTF8.GetBytes(key);
            aes.IV = System.Text.Encoding.UTF8.GetBytes(NCM_IV);
            using (var enc = aes.CreateEncryptor())
            {
                var b = System.Text.Encoding.UTF8.GetBytes(text);
                return Convert.ToBase64String(enc.TransformFinalBlock(b, 0, b.Length));
            }
        }
    }

    static string NcmRsaHex(string key16)
    {
        var bytes = System.Text.Encoding.ASCII.GetBytes(key16);
        Array.Reverse(bytes);
        var mod = NcmHexToBytes(NCM_MOD);
        var res = NcmModPow(NcmTrim(bytes), new byte[] { 0x01, 0x00, 0x01 }, mod);
        var sb = new System.Text.StringBuilder();
        foreach (var b in res) sb.Append(b.ToString("x2"));
        return sb.ToString().TrimStart('0').PadLeft(256, '0');
    }

    static byte[] NcmHexToBytes(string hex)
    {
        if ((hex.Length & 1) == 1) hex = "0" + hex;
        var r = new byte[hex.Length / 2];
        for (int i = 0; i < r.Length; i++) r[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
        return r;
    }

    static byte[] NcmModPow(byte[] b, byte[] e, byte[] m)
    {
        var result = new byte[m.Length]; result[m.Length - 1] = 1;
        var bas = NcmMod(b, m);
        for (int i = e.Length - 1; i >= 0; i--)
            for (int bit = 0; bit < 8; bit++)
            {
                if (((e[i] >> bit) & 1) == 1) result = NcmMod(NcmMul(result, bas), m);
                bas = NcmMod(NcmMul(bas, bas), m);
            }
        return result;
    }

    static byte[] NcmMul(byte[] a, byte[] b)
    {
        var r = new int[a.Length + b.Length];
        for (int i = a.Length - 1; i >= 0; i--)
        {
            int carry = 0;
            for (int j = b.Length - 1; j >= 0; j--)
            {
                int cur = r[i + j + 1] + a[i] * b[j] + carry;
                r[i + j + 1] = cur & 0xFF;
                carry = cur >> 8;
            }
            r[i] += carry;
        }
        var res = new byte[r.Length];
        for (int i = 0; i < r.Length; i++) res[i] = (byte)r[i];
        return NcmTrim(res);
    }

    static byte[] NcmTrim(byte[] v)
    {
        int i = 0;
        while (i < v.Length - 1 && v[i] == 0) i++;
        if (i == 0) return v;
        var r = new byte[v.Length - i];
        Array.Copy(v, i, r, 0, r.Length);
        return r;
    }

    static byte[] NcmMod(byte[] a, byte[] m)
    {
        a = NcmTrim(a);
        if (NcmLess(a, m)) return NcmPad(a, m.Length);
        byte[] rem = new byte[0];
        for (int i = 0; i < a.Length; i++)
        {
            var t = new byte[rem.Length + 1];
            Array.Copy(rem, t, rem.Length); t[rem.Length] = a[i];
            rem = NcmTrim(t);
            while (!NcmLess(rem, m) && rem.Length >= m.Length)
            {
                int borrow = 0, off = rem.Length - m.Length;
                var tmp = new byte[rem.Length];
                for (int k = rem.Length - 1; k >= 0; k--)
                {
                    int sub = (k - off >= 0 ? m[k - off] : 0) + borrow;
                    int cur = rem[k] - sub;
                    if (cur < 0) { cur += 256; borrow = 1; } else borrow = 0;
                    tmp[k] = (byte)cur;
                }
                rem = NcmTrim(tmp);
            }
        }
        return NcmPad(rem, m.Length);
    }

    static byte[] NcmPad(byte[] a, int len)
    {
        if (a.Length == len) return a;
        var r = new byte[len];
        Array.Copy(a, 0, r, len - a.Length, a.Length);
        return r;
    }

    static bool NcmLess(byte[] a, byte[] b)
    {
        if (a.Length != b.Length) return a.Length < b.Length;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return a[i] < b[i];
        return false;
    }

    string NcmWeapi(string path, string json)
    {
        try
        {
            string key = NcmRandomKey16();
            string p2 = NcmAesB64(NcmAesB64(json, NCM_NONCE), key);
            string body = "params=" + Uri.EscapeDataString(p2) + "&encSecKey=" + NcmRsaHex(key);

            var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create("https://music.163.com/weapi/" + path + "?csrf_token=");
            req.Method = "POST";
            req.ContentType = "application/x-www-form-urlencoded";
            req.Headers.Add("Origin", "https://music.163.com");
            req.Referer = "https://music.163.com";
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Safari/537.36";
            string ck = (Cfg("cookie", "") ?? "").Replace("\r", "").Replace("\n", "").Trim();
            if (ck.Length > 0) req.Headers.Add(System.Net.HttpRequestHeader.Cookie, ck);
            req.Timeout = 25000;
            req.ReadWriteTimeout = 25000;
            try { req.ServicePoint.Expect100Continue = false; } catch { }
            var bytes = System.Text.Encoding.UTF8.GetBytes(body);
            using (var s = req.GetRequestStream()) s.Write(bytes, 0, bytes.Length);
            using (var resp = (System.Net.HttpWebResponse)req.GetResponse())
            using (var st = resp.GetResponseStream())
            using (var sr = new StreamReader(st, System.Text.Encoding.UTF8))
                return sr.ReadToEnd();
        }
        catch (Exception ex)
        {
            var wex = ex as System.Net.WebException;
            if (wex != null && wex.Response != null) { try { wex.Response.Close(); } catch { } }
            host.Log("网易云 weapi 失败：" + ex.GetType().Name + " " + path);
            return "";
        }
    }

    /// <summary>精确读取播放 URL，杜绝 "url":null 串到下一个字段（供单测与内部共用）</summary>
    static string NcmPickUrl(string json)
    {
        bool dummyTrial;
        string dummyExt;
        long dummyTime;
        return NcmPickUrlDetail(json, out dummyTrial, out dummyExt, out dummyTime);
    }

    static string NcmPickUrlDetail(string json, out bool isTrial, out string ext, out long timeMs)
    {
        isTrial = false;
        ext = ".mp3";
        timeMs = 0;
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var root = ParseJsonObject(json);
            if (root != null)
            {
                object dataObj;
                if (root.TryGetValue("data", out dataObj))
                {
                    var arr = dataObj as object[];
                    if (arr != null)
                    {
                        for (int i = 0; i < arr.Length; i++)
                        {
                            var item = arr[i] as Dictionary<string, object>;
                            object uo;
                            if (item != null && item.TryGetValue("url", out uo))
                            {
                                string u = uo as string;
                                if (!string.IsNullOrWhiteSpace(u)
                                    && (u.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                                        || u.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                                {
                                    object ft;
                                    if (item.TryGetValue("freeTrialInfo", out ft) && ft != null)
                                        isTrial = true;
                                    object tmObj;
                                    if (item.TryGetValue("time", out tmObj) && tmObj != null)
                                        try { timeMs = Convert.ToInt64(tmObj, System.Globalization.CultureInfo.InvariantCulture); } catch { }
                                    object tp;
                                    string tStr = (item.TryGetValue("type", out tp) && tp != null) ? Convert.ToString(tp).Trim().ToLowerInvariant() : "";
                                    if (tStr == "flac" || u.IndexOf(".flac", StringComparison.OrdinalIgnoreCase) >= 0) ext = ".flac";
                                    else if (tStr == "m4a" || u.IndexOf(".m4a", StringComparison.OrdinalIgnoreCase) >= 0) ext = ".m4a";
                                    else if (tStr == "wav" || u.IndexOf(".wav", StringComparison.OrdinalIgnoreCase) >= 0) ext = ".wav";
                                    else ext = ".mp3";
                                    return u;
                                }
                            }
                        }
                    }
                }
            }
        }
        catch { }
        return null;
    }

    sealed class NcmCandidate
    {
        public long Id;
        public string Name = "";
        public string Alias = "";
        public string Artists = "";
        public string Album = "";
        public long DurationMs;
        public int Popularity;
        public int OriginCoverType; // 1=官方原曲, 2=翻唱, 3=片段/其他
        public int Rank;
        public int Score;
    }

    static string StripStudioEditionSuffix(string title)
    {
        if (string.IsNullOrEmpty(title)) return "";
        string s = HalfWidth(title).ToLowerInvariant().Trim();
        // 去掉官方专辑/录音室无害后缀，让《大鱼 (唱片版)》与《大鱼》享受同等精确匹配权重
        s = System.Text.RegularExpressions.Regex.Replace(
            s, @"\s*[\(\（](唱片版|完整版|原版|正式版|官方版|专辑版|录音室版|原声版|单曲版|album\s*version|studio\s*version|original)[\)\）]\s*",
            " ").Trim();
        return s;
    }

    static bool QueryWantsShortOrSpecial(string qLow)
    {
        if (string.IsNullOrEmpty(qLow)) return false;
        string[] allow = { "片段", "铃声", "鬼畜", "高潮", "剪辑", "短视频", "short", "cut", "dj", "remix", "降速", "加速", "纯音乐", "伴奏", "钢琴", "轻音乐" };
        foreach (var w in allow) if (qLow.IndexOf(w, StringComparison.Ordinal) >= 0) return true;
        return false;
    }

    static bool IsShortOrNonSong(NcmCandidate c, string qLow)
    {
        if (QueryWantsShortOrSpecial(qLow)) return false;
        // 屏蔽所有 < 90 秒的短视频切条、铃声、高潮片段（网易云大量 38s/59s 假单曲）
        if (c.DurationMs > 0 && c.DurationMs < 90000) return true;
        string allMeta = HalfWidth((c.Name ?? "") + " " + (c.Alias ?? "") + " " + (c.Artists ?? "") + " " + (c.Album ?? "")).ToLowerInvariant();
        string[] hardBlock = {
            "伴奏", "纯音乐", "钢琴版", "(钢琴)", "（钢琴）", "轻音乐", "instrumental", "karaoke", "off vocal", "bgm", "消音",
            "铃声", "片段", "短视频", "高潮版", "剪辑", "鬼畜", "串烧"
        };
        foreach (var w in hardBlock)
            if (qLow.IndexOf(w, StringComparison.Ordinal) < 0 && allMeta.IndexOf(w, StringComparison.Ordinal) >= 0)
                return true;
        return false;
    }

    static List<string> ExtractQueryTokens(string raw)
    {
        var tokens = new List<string>();
        if (string.IsNullOrWhiteSpace(raw)) return tokens;
        string s = HalfWidth(raw).ToLowerInvariant().Trim();
        string[] seps = { "版本", "版", "唱的", "翻唱的", "翻唱", "的", " - ", "—", "/", "｜", "|", "（", "）", "(", ")", "《", "》", " ", "\t", "、", ",", "，" };
        var parts = s.Split(seps, StringSplitOptions.RemoveEmptyEntries);
        foreach (var p in parts)
        {
            string t = p.Trim();
            if (t.Length == 0) continue;
            if (!tokens.Contains(t)) tokens.Add(t);
        }
        return tokens;
    }

    static int ScoreCandidate(NcmCandidate c, string rawQuery, List<string> tokens)
    {
        string qLow = HalfWidth(rawQuery ?? "").ToLowerInvariant().Trim();
        string nameLow = HalfWidth(c.Name ?? "").ToLowerInvariant();
        string cleanName = StripStudioEditionSuffix(c.Name ?? "");
        string artLow = HalfWidth(c.Artists ?? "").ToLowerInvariant();
        string aliasLow = HalfWidth(c.Alias ?? "").ToLowerInvariant();
        string albLow = HalfWidth(c.Album ?? "").ToLowerInvariant();
        string allMeta = nameLow + " " + aliasLow + " " + artLow + " " + albLow;

        int score = Math.Max(0, 20 - c.Rank) * 2;
        if (qLow.Length > 0 && (nameLow == qLow || cleanName == qLow)) score += 50;

        int matchedTokens = 0;
        for (int i = 0; i < tokens.Count; i++)
        {
            string tk = tokens[i];
            bool hitName = nameLow.IndexOf(tk, StringComparison.Ordinal) >= 0;
            bool hitArt = artLow.IndexOf(tk, StringComparison.Ordinal) >= 0;
            bool hitAlias = aliasLow.IndexOf(tk, StringComparison.Ordinal) >= 0;
            bool hitAlb = albLow.IndexOf(tk, StringComparison.Ordinal) >= 0;
            if (hitName || hitArt || hitAlias || hitAlb)
            {
                matchedTokens++;
                if (hitArt) score += 45;
                if (hitName) score += 40;
                if (hitAlias) score += 32;
                if (hitAlb && !hitName && !hitAlias) score += 16;
                if (nameLow == tk || cleanName == tk) score += 22;
            }
        }
        if (tokens.Count > 1 && matchedTokens == tokens.Count) score += 65;

        // 官方正规完整歌曲加分（热度 + 官方原曲标识 + 正规专辑 + >=2.5分钟完整时长）
        if (c.Popularity > 0) score += (int)Math.Round(Math.Min(100, c.Popularity) * 0.28);
        bool askCover = qLow.IndexOf("翻唱", StringComparison.Ordinal) >= 0
                     || qLow.IndexOf("cover", StringComparison.Ordinal) >= 0
                     || qLow.IndexOf("版", StringComparison.Ordinal) >= 0;
        if (c.OriginCoverType == 1 && !askCover) score += 32;
        else if (c.OriginCoverType == 3 && !QueryWantsShortOrSpecial(qLow)) score -= 40;
        if (!string.IsNullOrWhiteSpace(c.Album)) score += 12;

        string[] badInst = { "伴奏", "纯音乐", "钢琴版", "(钢琴)", "（钢琴）", "轻音乐", "instrumental", "karaoke", "off vocal", "bgm", "消音" };
        foreach (var w in badInst)
            if (qLow.IndexOf(w, StringComparison.Ordinal) < 0 && allMeta.IndexOf(w, StringComparison.Ordinal) >= 0)
            { score -= 140; break; }

        string[] badRemix = { "dj", "电音", "remix", "0.8x", "0.85x", "0.9x", "降速", "加速", "sped up", "nightcore", "抖音", "片段", "高潮", "剪辑", "铃声", "串烧", "鬼畜" };
        foreach (var w in badRemix)
            if (qLow.IndexOf(w, StringComparison.Ordinal) < 0 && allMeta.IndexOf(w, StringComparison.Ordinal) >= 0)
            { score -= 65; break; }

        string[] badLive = { "live", "现场", "演唱会" };
        foreach (var w in badLive)
            if (qLow.IndexOf(w, StringComparison.Ordinal) < 0 && allMeta.IndexOf(w, StringComparison.Ordinal) >= 0)
            { score -= 30; break; }

        string[] badCover = { "翻唱", "cover" };
        foreach (var w in badCover)
            if (qLow.IndexOf(w, StringComparison.Ordinal) < 0 && !askCover && allMeta.IndexOf(w, StringComparison.Ordinal) >= 0)
            { score -= 22; break; }

        if (c.DurationMs > 0 && !QueryWantsShortOrSpecial(qLow))
        {
            if (c.DurationMs < 55000) score -= 150;
            else if (c.DurationMs < 105000) score -= 95;
            else if (c.DurationMs >= 150000) score += 24;
        }
        return score;
    }

    static object ConvertJsonElement(System.Text.Json.JsonElement el)
    {
        switch (el.ValueKind)
        {
            case System.Text.Json.JsonValueKind.Object:
                var dict = new Dictionary<string, object>(StringComparer.Ordinal);
                foreach (var prop in el.EnumerateObject()) dict[prop.Name] = ConvertJsonElement(prop.Value);
                return dict;
            case System.Text.Json.JsonValueKind.Array:
                var arr = new object[el.GetArrayLength()];
                int i = 0;
                foreach (var item in el.EnumerateArray()) arr[i++] = ConvertJsonElement(item);
                return arr;
            case System.Text.Json.JsonValueKind.String: return el.GetString();
            case System.Text.Json.JsonValueKind.True: return true;
            case System.Text.Json.JsonValueKind.False: return false;
            case System.Text.Json.JsonValueKind.Number:
                if (el.TryGetInt32(out int i32)) return i32;
                if (el.TryGetInt64(out long i64)) return i64;
                if (el.TryGetDecimal(out decimal dec)) return dec;
                return el.GetDouble();
            default: return null;
        }
    }

    static Dictionary<string, object> ParseJsonObject(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        using (var doc = System.Text.Json.JsonDocument.Parse(json))
            return ConvertJsonElement(doc.RootElement) as Dictionary<string, object>;
    }

    List<NcmCandidate> ParseSearchSongs(string json, string key)
    {
        var list = new List<NcmCandidate>();
        if (string.IsNullOrWhiteSpace(json)) return list;
        try
        {
            var root = ParseJsonObject(json);
            object resObj;
            if (root != null && root.TryGetValue("result", out resObj))
            {
                var res = resObj as Dictionary<string, object>;
                object songsObj;
                if (res != null && res.TryGetValue("songs", out songsObj))
                {
                    var songs = songsObj as object[];
                    if (songs != null && songs.Length > 0)
                    {
                        var tokens = ExtractQueryTokens(key);
                        for (int i = 0; i < songs.Length; i++)
                        {
                            var item = songs[i] as Dictionary<string, object>;
                            if (item == null) continue;
                            object idObj, nameObj, durObj, aliasObj, tnsObj, arObj, alObj, popObj, origObj;
                            if (!item.TryGetValue("id", out idObj) || idObj == null) continue;
                            long sid = Convert.ToInt64(idObj, System.Globalization.CultureInfo.InvariantCulture);
                            if (sid <= 0) continue;

                            string sname = (item.TryGetValue("name", out nameObj) && nameObj != null) ? Convert.ToString(nameObj) : key;
                            long dur = 0;
                            if ((item.TryGetValue("dt", out durObj) || item.TryGetValue("duration", out durObj)) && durObj != null)
                                dur = Convert.ToInt64(durObj, System.Globalization.CultureInfo.InvariantCulture);

                            int pop = 0;
                            if (item.TryGetValue("pop", out popObj) && popObj != null)
                                try { pop = (int)Math.Round(Convert.ToDouble(popObj, System.Globalization.CultureInfo.InvariantCulture)); } catch { }

                            int origType = 0;
                            if (item.TryGetValue("originCoverType", out origObj) && origObj != null)
                                try { origType = Convert.ToInt32(origObj, System.Globalization.CultureInfo.InvariantCulture); } catch { }

                            var aliasList = new List<string>();
                            if ((item.TryGetValue("alia", out aliasObj) || item.TryGetValue("alias", out aliasObj)) && aliasObj is object[])
                                foreach (var ao in (object[])aliasObj)
                                    if (ao != null && !string.IsNullOrWhiteSpace(Convert.ToString(ao)))
                                        aliasList.Add(Convert.ToString(ao));
                            if (item.TryGetValue("tns", out tnsObj) && tnsObj is object[])
                                foreach (var to in (object[])tnsObj)
                                    if (to != null && !string.IsNullOrWhiteSpace(Convert.ToString(to)))
                                        aliasList.Add(Convert.ToString(to));

                            var artList = new List<string>();
                            if ((item.TryGetValue("ar", out arObj) || item.TryGetValue("artists", out arObj)) && arObj is object[])
                                foreach (var aro in (object[])arObj)
                                {
                                    var ad = aro as Dictionary<string, object>;
                                    object an;
                                    if (ad != null && ad.TryGetValue("name", out an) && an != null)
                                        artList.Add(Convert.ToString(an));
                                }

                            string albName = "";
                            if ((item.TryGetValue("al", out alObj) || item.TryGetValue("album", out alObj)) && alObj is Dictionary<string, object>)
                            {
                                object aln;
                                if (((Dictionary<string, object>)alObj).TryGetValue("name", out aln) && aln != null)
                                    albName = Convert.ToString(aln);
                            }

                            var cand = new NcmCandidate
                            {
                                Id = sid,
                                Name = sname,
                                Alias = string.Join(" ", aliasList.ToArray()),
                                Artists = string.Join("/", artList.ToArray()),
                                Album = albName,
                                DurationMs = dur,
                                Popularity = pop,
                                OriginCoverType = origType,
                                Rank = i,
                            };
                            cand.Score = ScoreCandidate(cand, key, tokens);
                            list.Add(cand);
                        }
                    }
                }
            }
        }
        catch { }
        return list;
    }

    List<NcmCandidate> SearchCandidates(string key, out string err)
    {
        err = null;
        // 优先走 cloudsearch/get/web（含精确热度 pop、官方原曲标识 originCoverType、译名 tns、专辑 al），失败再退旧版 search/get
        string body = "{\"s\":\"" + Esc(key) + "\",\"type\":\"1\",\"limit\":\"20\",\"offset\":\"0\",\"total\":\"true\",\"csrf_token\":\"\"}";
        string json = NcmWeapi("cloudsearch/get/web", body);
        var list = ParseSearchSongs(json, key);
        if (list.Count == 0)
        {
            string json2 = NcmWeapi("search/get", body);
            list = ParseSearchSongs(json2, key);
        }

        if (list.Count == 0)
        {
            err = "搜不到《" + key + "》（没有匹配的歌曲，检查歌名或 Cookie）";
            return list;
        }

        // 硬过滤：彻底屏蔽短视频切条（<90s）、铃声、纯音乐/钢琴伴奏等非完整歌曲（若过滤后仍有完整歌）
        string qLow = HalfWidth(key ?? "").ToLowerInvariant().Trim();
        var clean = new List<NcmCandidate>();
        foreach (var c in list)
            if (!IsShortOrNonSong(c, qLow)) clean.Add(c);
        if (clean.Count > 0)
        {
            int dropped = list.Count - clean.Count;
            if (dropped > 0) host.Log("已自动屏蔽 " + dropped + " 条短视频/铃声/纯音乐杂项结果");
            list = clean;
        }

        list.Sort((a, b) => b.Score != a.Score ? b.Score.CompareTo(a.Score) : a.Rank.CompareTo(b.Rank));
        return list;
    }

    string SongUrl(long id, string cookie, string preferLevel, long expectedDurationMs, out bool isTrial, out string ext, out string gotLevel, out long urlTimeMs)
    {
        isTrial = false;
        ext = ".mp3";
        gotLevel = preferLevel;
        urlTimeMs = 0;

        string[] levels;
        if (preferLevel == "higher") levels = new[] { "higher" };
        else if (preferLevel == "exhigh") levels = new[] { "exhigh", "higher" };
        else levels = new[] { "lossless", "exhigh", "higher" };

        string trialFallback = null;
        string trialExt = ".mp3";
        string trialLvl = "";
        long trialTime = 0;

        Func<bool, long, bool> checkTrial = (trFlag, tm) =>
            trFlag || (tm > 0 && expectedDurationMs > 90000 && tm < (long)(expectedDurationMs * 0.65));

        foreach (var lv in levels)
        {
            string enc = lv == "lossless" ? "flac" : "aac";
            string body = "{\"ids\":\"[" + id + "]\",\"level\":\"" + lv + "\",\"encodeType\":\"" + enc + "\",\"csrf_token\":\"\"}";
            bool tr;
            string e1;
            long tm1;
            string u = NcmPickUrlDetail(NcmWeapi("song/enhance/player/url/v1", body), out tr, out e1, out tm1);
            if (!string.IsNullOrWhiteSpace(u))
            {
                bool reallyTrial = checkTrial(tr, tm1);
                if (!reallyTrial) { isTrial = false; ext = e1; gotLevel = lv; urlTimeMs = tm1; return u; }
                if (trialFallback == null) { trialFallback = u; trialExt = e1; trialLvl = lv; trialTime = tm1; }
            }
        }

        string body2 = "{\"ids\":\"[" + id + "]\",\"br\":320000,\"csrf_token\":\"\"}";
        bool tr2;
        string e2;
        long tm2;
        string u2 = NcmPickUrlDetail(NcmWeapi("song/enhance/player/url", body2), out tr2, out e2, out tm2);
        bool reallyTrial2 = checkTrial(tr2, tm2);
        if (!string.IsNullOrWhiteSpace(u2) && !reallyTrial2)
        {
            isTrial = false; ext = e2; gotLevel = "320k"; urlTimeMs = tm2; return u2;
        }
        if (trialFallback != null) { isTrial = true; ext = trialExt; gotLevel = trialLvl + "(试听)"; urlTimeMs = trialTime; return trialFallback; }
        if (!string.IsNullOrWhiteSpace(u2)) { isTrial = reallyTrial2; ext = e2; gotLevel = "320k(试听)"; urlTimeMs = tm2; return u2; }
        return null;
    }

    bool Download(string url, string path)
    {
        var hardDeadline = DateTime.Now.AddSeconds(75);
        for (int attempt = 1; attempt <= 2; attempt++)
        {
            if (DateTime.Now >= hardDeadline) break;
            long got = 0, expect = -1;
            try
            {
                var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(url);
                req.Referer = "https://music.163.com";
                req.UserAgent = "Mozilla/5.0";
                req.Timeout = 30000;
                req.ReadWriteTimeout = 60000;
                req.KeepAlive = false;
                req.AutomaticDecompression = System.Net.DecompressionMethods.None;
                using (var resp = (System.Net.HttpWebResponse)req.GetResponse())
                using (var st = resp.GetResponseStream())
                using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write))
                {
                    expect = resp.ContentLength;
                    var buf = new byte[64 * 1024];
                    int n;
                    while ((n = st.Read(buf, 0, buf.Length)) > 0)
                    {
                        if (DateTime.Now >= hardDeadline) throw new TimeoutException("下载超时");
                        fs.Write(buf, 0, n); got += n;
                    }
                }
                long size = new FileInfo(path).Length;
                bool ok = size >= 150 * 1024 && (expect <= 0 || got >= expect - 1024);
                host.Log("下载" + (ok ? "完成" : "不完整") + "：" + (size / 1024) + " KB"
                         + "（收到 " + (got / 1024) + " KB，服务器声明 " + (expect > 0 ? (expect / 1024).ToString() : "未知") + " KB）");
                if (ok) return true;
                try { File.Delete(path); } catch { }
            }
            catch (System.Net.WebException wex)
            {
                string code = "";
                try { if (wex.Response != null) code = ((System.Net.HttpWebResponse)wex.Response).StatusCode.ToString(); } catch { }
                host.Log("下载失败（第 " + attempt + " 次）：" + wex.Status + " " + code);
                try { if (wex.Response != null) wex.Response.Close(); } catch { }
            }
            catch (Exception ex)
            {
                host.Log("下载异常（第 " + attempt + " 次）：" + ex.GetType().Name + " " + ex.Message);
            }
            System.Threading.Thread.Sleep(1500);
        }
        return false;
    }

    // ---------------- 外部进程 ----------------

    int RunCapture(string exe, string args, string cwd, int timeoutMs, out string stdout, out string stderr)
    {
        stdout = "";
        stderr = "";
        try
        {
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
                StandardErrorEncoding = System.Text.Encoding.UTF8,
            };
            if (!string.IsNullOrWhiteSpace(cwd) && Directory.Exists(cwd)) psi.WorkingDirectory = cwd;
            try
            {
                string effRvc = ScanRvc(false) ?? rvcDir;
                string th = Path.Combine(effRvc, "torch");
                if (Directory.Exists(th) && psi.EnvironmentVariables != null)
                    psi.EnvironmentVariables["TORCH_HOME"] = th;
            }
            catch { }
            using (var pr = Process.Start(psi))
            {
                try { pr.StandardInput.Close(); } catch { }
                var sbOut = new System.Text.StringBuilder();
                var sbErr = new System.Text.StringBuilder();
                pr.OutputDataReceived += (s, e) => { if (e.Data != null) lock (sbOut) sbOut.AppendLine(e.Data); };
                pr.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (sbErr) sbErr.AppendLine(e.Data); };
                pr.BeginOutputReadLine();
                pr.BeginErrorReadLine();
                if (!pr.WaitForExit(timeoutMs))
                {
                    try { pr.Kill(); } catch { }
                    host.Log("超时：" + Path.GetFileName(exe));
                    return -9;
                }
                try { pr.WaitForExit(); } catch { }
                lock (sbOut) stdout = sbOut.ToString();
                lock (sbErr) stderr = sbErr.ToString();
                return pr.ExitCode;
            }
        }
        catch (Exception ex)
        {
            host.Log("起进程失败 " + Path.GetFileName(exe) + "：" + ex.GetType().Name);
            return -1;
        }
    }

    int RunEx(string exe, string args, string cwd, int timeoutMs)
    {
        string o, e2;
        int rc = RunCapture(exe, args, cwd, timeoutMs, out o, out e2);
        if (rc != 0)
        {
            string all = (e2 + "\n" + o).Trim();
            string head = Clip(all, 300);
            host.Log(Path.GetFileName(exe) + " 退出 " + rc + "：头部[" + head + "]");
            if (all.Length > 300)
            {
                string tail = all.Substring(Math.Max(0, all.Length - 700));
                host.Log("…" + Path.GetFileName(exe) + " 错误尾部[" + tail.Replace("\r", "").Replace("\n", " ⏎ ") + "]");
            }
        }
        return rc;
    }

    static string FindStem(string dir, bool wantVocals)
    {
        if (!Directory.Exists(dir)) return null;
        string[] files;
        try { files = Directory.GetFiles(dir, "*.wav", SearchOption.AllDirectories); } catch { return null; }

        string[] vocalSuffix = { "_vocals", "_vocal", "_karaoke" };
        string[] instSuffix = { "_no_vocals", "_instrumental", "_instrument", "_inst", "_other" };

        foreach (var f in files)
        {
            string nm = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
            if (wantVocals)
            {
                if (nm.EndsWith("_no_vocals")) continue;
                foreach (var k in vocalSuffix) if (nm.EndsWith(k)) return f;
            }
            else
            {
                foreach (var k in instSuffix) if (nm.EndsWith(k)) return f;
            }
        }
        return null;
    }

    static string FindBySuffix(string dir, string suffix)
    {
        if (!Directory.Exists(dir)) return null;
        try
        {
            foreach (var f in Directory.GetFiles(dir, "*.wav", SearchOption.AllDirectories))
                if (Path.GetFileNameWithoutExtension(f).ToLowerInvariant().EndsWith(suffix.ToLowerInvariant()))
                    return f;
        }
        catch { }
        return null;
    }

    static string Clip(string s, int n)
    {
        if (string.IsNullOrEmpty(s)) return "";
        s = s.Replace("\r", " ").Replace("\n", " ");
        return s.Length <= n ? s : s.Substring(0, n) + "…";
    }

    // ================= 前端控制页：商用级 AI 翻唱工作台（IPluginUi） =================

    Rectangle uiDownloadBtn, uiModelBtn, uiLocalSingBtn, uiSongsBtn, uiInputBtn;
    readonly Rectangle[] uiPresetRects = new Rectangle[4];
    readonly Rectangle[] uiPillRects = new Rectangle[6];
    static readonly string[] PresetKeys = { "studio", "clear", "live", "raw" };
    static readonly string[] PresetTitles = { "商用母带", "清透流行", "现场氛围", "原声直出" };
    static readonly string[] PresetSubs = {
        "卷积板式混响 · 黄金平衡 · -14 LUFS",
        "亮丽通透 · 紧凑空间 · 极致咬字",
        "宽阔大厅混响 · 温暖低频 · 饱满和声",
        "无后期特效 · 仅自动平衡纯直混"
    };

    static System.Drawing.Drawing2D.GraphicsPath RoundRect(Rectangle r, int rad)
    {
        int d = Math.Max(2, Math.Min(rad * 2, Math.Min(r.Width, r.Height)));
        var p = new System.Drawing.Drawing2D.GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    void EnsureFonts()
    {
        if (uiFontTitle == null) uiFontTitle = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold, GraphicsUnit.Pixel);
        if (uiFontBold == null) uiFontBold = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold, GraphicsUnit.Pixel);
        if (uiFontText == null) uiFontText = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Regular, GraphicsUnit.Pixel);
        if (uiFontSmall == null) uiFontSmall = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular, GraphicsUnit.Pixel);
        if (uiFontMini == null) uiFontMini = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular, GraphicsUnit.Pixel);
    }

    /// <summary>同步刷新宿主插件配置弹窗下方的字段列表，让自绘工作台的改动实时可见</summary>
    void SyncHostConfigUi()
    {
        try
        {
            if (host != null && host.Form != null)
            {
                var mi = host.Form.GetType().GetMethod("RefreshPluginCfgValues",
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (mi != null) mi.Invoke(host.Form, null);
            }
        }
        catch { }
        try { host.Invalidate(); } catch { }
    }

    public int UiHeight()
    {
        return FindPython() != null ? 234 : 158;
    }

    public void UiDraw(Graphics g, Rectangle area, int alpha)
    {
        EnsureFonts();
        // 重置命中热区
        uiDownloadBtn = uiModelBtn = uiLocalSingBtn = uiSongsBtn = uiInputBtn = Rectangle.Empty;
        for (int i = 0; i < uiPresetRects.Length; i++) uiPresetRects[i] = Rectangle.Empty;
        for (int i = 0; i < uiPillRects.Length; i++) uiPillRects[i] = Rectangle.Empty;

        string rvc = ScanRvc(false);
        bool py = rvc != null && FindPython() != null;
        string model = FindModel();

        // 未安装 RVC 时：简洁引导卡片
        if (!py)
        {
            int y0 = area.Y;
            using (var br = new SolidBrush(Color.FromArgb((int)(alpha * 0.72f), 196, 218, 248)))
                g.DrawString("首次配置只要两步（解压即用）", uiFontTitle, br, area.X, y0);
            y0 += 26;
            DrawSetupRow(g, area, ref y0, 46, "1", "安装 RVC 2026 整合包（解压到 plugin\\singing\\rvc\\）",
                         Directory.Exists(rvcDir) ? "未检测到 runtime\\python.exe，请检查解压目录" : "点击右侧打开下载页，解压后点「重载插件」",
                         false, alpha, "打开下载", out uiDownloadBtn);
            DrawSetupRow(g, area, ref y0, 46, "2", "选择音色模型（.pth，同名 .index 会自动绑定）",
                         model != null ? "已选：" + Path.GetFileName(model) : "点击右侧选择 .pth 模型文件",
                         model != null, alpha, model != null ? "换模型" : "选音色", out uiModelBtn);
            using (var br = new SolidBrush(Color.FromArgb((int)(alpha * 0.50f), 156, 178, 212)))
                g.DrawString("装好 RVC 后，这里会自动切换为「商用级 AI 翻唱工作台」面板", uiFontSmall, br, area.X, y0 + 2);
            return;
        }

        // ========== 已就绪：商用级 AI 翻唱工作台 (Studio Console) ==========
        int y = area.Y;

        // 1) 顶部状态与快捷操作栏
        var topBar = new Rectangle(area.X, y, area.Width, 48);
        using (var p = RoundRect(topBar, 10))
        {
            using (var br = new SolidBrush(Color.FromArgb((int)(alpha * 0.24f), 22, 32, 48)))
                g.FillPath(br, p);
            using (var pen = new Pen(Color.FromArgb((int)(alpha * 0.36f),
                       busySinging ? Color.FromArgb(245, 190, 90)
                                   : (model != null ? Color.FromArgb(90, 210, 165) : Color.FromArgb(225, 130, 120))), 1.1f))
                g.DrawPath(pen, p);
        }

        // 状态圆点
        var dot = new Rectangle(topBar.X + 14, topBar.Y + 17, 13, 13);
        bool isBusyUi;
        string uiSong, uiStage;
        lock (singLock) { isBusyUi = busySinging; uiSong = busySong; uiStage = busyStage; }
        Color dotCol = isBusyUi ? Color.FromArgb(250, 192, 76)
                     : (model != null ? Color.FromArgb(84, 224, 152) : Color.FromArgb(236, 118, 118));
        using (var br = new SolidBrush(Color.FromArgb((int)(alpha * 0.95f), dotCol)))
            g.FillEllipse(br, dot);

        string mainTitle, subLine;
        if (isBusyUi)
        {
            mainTitle = "正在录制《" + Clip(uiSong, 24) + "》 · " + uiStage;
            subLine = "商用链路运行中，唱完自动发语音到聊天窗口";
        }
        else if (model == null)
        {
            mainTitle = "商用翻唱棚 · 待选音色模型";
            subLine = "请点击右侧「选音色」绑定 .pth 模型后即可开唱";
        }
        else
        {
            mainTitle = "音色：" + Clip(Path.GetFileName(model), 30);
            string idx = FindIndex(model);
            subLine = "索引：" + (idx != null ? Clip(Path.GetFileName(idx), 24) : "未绑定")
                    + " · 本地曲库 " + CountInputSongs() + " 首 · 成品 " + CountSongs() + " 首";
        }

        int btnW = 78, btnGap = 8;
        int btnsTotal = btnW * 4 + btnGap * 3 + 12;
        int textMaxW = Math.Max(140, topBar.Width - 42 - btnsTotal);
        using (var br = new SolidBrush(Color.FromArgb((int)(alpha * 0.94f), 232, 244, 255)))
            g.DrawString(mainTitle, uiFontBold, br, new RectangleF(topBar.X + 36, topBar.Y + 7, textMaxW, 18));
        using (var br = new SolidBrush(Color.FromArgb((int)(alpha * 0.58f), 168, 192, 224)))
            g.DrawString(subLine, uiFontMini, br, new RectangleF(topBar.X + 36, topBar.Y + 26, textMaxW, 16));

        int bx = topBar.Right - 12 - btnW;
        uiInputBtn = new Rectangle(bx, topBar.Y + 10, btnW, 28);
        DrawActionBtn(g, uiInputBtn, "曲库input", alpha, false);
        bx -= (btnW + btnGap);
        uiSongsBtn = new Rectangle(bx, topBar.Y + 10, btnW, 28);
        DrawActionBtn(g, uiSongsBtn, "成品目录", alpha, false);
        bx -= (btnW + btnGap);
        uiLocalSingBtn = new Rectangle(bx, topBar.Y + 10, btnW, 28);
        DrawActionBtn(g, uiLocalSingBtn, busySinging ? "录制中…" : "本地试唱", alpha, !busySinging && model != null);
        bx -= (btnW + btnGap);
        uiModelBtn = new Rectangle(bx, topBar.Y + 10, btnW, 28);
        DrawActionBtn(g, uiModelBtn, model != null ? "换音色" : "选音色", alpha, model == null);

        y += 56;

        // 2) 四大商用出片风格预设卡片
        using (var br = new SolidBrush(Color.FromArgb((int)(alpha * 0.56f), 174, 196, 228)))
            g.DrawString("一键出片风格（点选立即生效）", uiFontMini, br, area.X + 2, y);
        y += 17;

        string curMix = NormalizeMix(Cfg("mix", "studio"));
        int gap = 10;
        int cardW = (area.Width - gap * 3) / 4;
        int cardH = 54;
        for (int i = 0; i < 4; i++)
        {
            var cr = new Rectangle(area.X + i * (cardW + gap), y, cardW, cardH);
            uiPresetRects[i] = cr;
            bool active = string.Equals(curMix, PresetKeys[i], StringComparison.OrdinalIgnoreCase);
            using (var p = RoundRect(cr, 9))
            {
                var bg = active ? Color.FromArgb((int)(alpha * 0.36f), 36, 98, 92)
                                : Color.FromArgb((int)(alpha * 0.18f), 24, 32, 46);
                var bd = active ? Color.FromArgb((int)(alpha * 0.88f), 112, 232, 188)
                                : Color.FromArgb((int)(alpha * 0.28f), 108, 136, 178);
                using (var br = new SolidBrush(bg)) g.FillPath(br, p);
                using (var pen = new Pen(bd, active ? 1.4f : 1.0f)) g.DrawPath(pen, p);
            }
            using (var br = new SolidBrush(Color.FromArgb((int)(alpha * (active ? 0.98f : 0.86f)),
                       active ? Color.FromArgb(228, 255, 244) : Color.FromArgb(216, 230, 248))))
                g.DrawString((active ? "● " : "") + PresetTitles[i], uiFontBold, br, cr.X + 12, cr.Y + 8);
            using (var br = new SolidBrush(Color.FromArgb((int)(alpha * (active ? 0.78f : 0.48f)),
                       active ? Color.FromArgb(170, 238, 212) : Color.FromArgb(160, 182, 214))))
                g.DrawString(PresetSubs[i], uiFontMini, br, new RectangleF(cr.X + 12, cr.Y + 28, cr.Width - 20, 20));
        }

        y += cardH + 12;

        // 3) 六大核心链路快捷切换胶囊
        string curQual = NormalizeQuality(Cfg("quality", "lossless"));
        string curHarm = NormalizeHarmony(Cfg("harmony", "keep"));
        string curDv = NormalizeDereverb(Cfg("dereverb", "gentle"));
        string curPit = HalfWidth(Cfg("pitch", "auto") ?? "auto").Trim();
        string curF0 = NormalizeF0(Cfg("f0method", "rmvpe"));
        string curQqFile = NormalizeQqFile(Cfg("qqFile", "off"));

        string[] pillLabels = { "音源品质", "主唱和声", "去混响", "防跑调变调", "音高引擎", "QQ高清文件" };
        string[] pillVals = {
            QualityLabel(curQual),
            HarmonyLabel(curHarm),
            DereverbLabel(curDv),
            PitchLabel(curPit),
            curF0.ToUpperInvariant(),
            QqFileLabel(curQqFile)
        };
        bool[] pillOn = {
            curQual == "lossless",
            curHarm != "off",
            curDv != "off",
            true,
            curF0 == "rmvpe" || curF0 == "fcpe",
            curQqFile != "off"
        };

        int pGap = 8;
        int pillW = (area.Width - pGap * 5) / 6;
        int pillH = 44;
        for (int i = 0; i < 6; i++)
        {
            var pr = new Rectangle(area.X + i * (pillW + pGap), y, pillW, pillH);
            uiPillRects[i] = pr;
            using (var p = RoundRect(pr, 8))
            {
                var bg = pillOn[i] ? Color.FromArgb((int)(alpha * 0.24f), 28, 52, 74)
                                   : Color.FromArgb((int)(alpha * 0.16f), 32, 36, 46);
                var bd = pillOn[i] ? Color.FromArgb((int)(alpha * 0.50f), 116, 178, 236)
                                   : Color.FromArgb((int)(alpha * 0.26f), 110, 122, 146);
                using (var br = new SolidBrush(bg)) g.FillPath(br, p);
                using (var pen = new Pen(bd, 1.0f)) g.DrawPath(pen, p);
            }
            using (var br = new SolidBrush(Color.FromArgb((int)(alpha * 0.56f), 166, 190, 222)))
                g.DrawString(pillLabels[i], uiFontMini, br, pr.X + 10, pr.Y + 6);
            using (var br = new SolidBrush(Color.FromArgb((int)(alpha * 0.94f),
                       pillOn[i] ? Color.FromArgb(180, 226, 255) : Color.FromArgb(182, 190, 206))))
                g.DrawString(pillVals[i] + " ↻", uiFontText, br, pr.X + 10, pr.Y + 22);
        }

        y += pillH + 10;

        // 4) 底部离线引擎健康徽章 & 使用提示
        bool hasBs = HasBundledWeight(DefaultSeparator);
        bool hasKar = HasBundledWeight(DefaultKaraoke);
        bool hasDv = HasBundledWeight(DefaultDereverb);
        bool hasDsp = FindStudioDsp() != null && FindFfmpeg() != null;
        string badges = "离线商用组件：BS-RoFormer " + (hasBs ? "✓" : "○")
                      + " · Karaoke主唱 " + (hasKar ? "✓" : "○")
                      + " · Dereverb " + (hasDv ? "✓" : "○")
                      + " · 卷积母带 " + (hasDsp ? "✓" : "○")
                      + "   ｜支持 //sing 歌名 直接开唱，或拖入无损 FLAC/WAV 到 input\\";
        using (var br = new SolidBrush(Color.FromArgb((int)(alpha * 0.56f), 156, 186, 218)))
            g.DrawString(badges, uiFontMini, br, new RectangleF(area.X + 2, y, area.Width - 4, 20));
    }

    void DrawActionBtn(Graphics g, Rectangle r, string label, int alpha, bool accent)
    {
        using (var p = RoundRect(r, 7))
        {
            using (var br = new SolidBrush(accent
                       ? Color.FromArgb((int)(alpha * 0.44f), 46, 128, 102)
                       : Color.FromArgb((int)(alpha * 0.28f), 42, 62, 92)))
                g.FillPath(br, p);
            using (var pen = new Pen(accent
                       ? Color.FromArgb((int)(alpha * 0.80f), 126, 232, 188)
                       : Color.FromArgb((int)(alpha * 0.45f), 132, 174, 224), 1.0f))
                g.DrawPath(pen, p);
        }
        using (var br = new SolidBrush(Color.FromArgb((int)(alpha * 0.94f), 232, 246, 255)))
        {
            var sz = g.MeasureString(label, uiFontSmall);
            g.DrawString(label, uiFontSmall, br, r.X + (r.Width - sz.Width) / 2f, r.Y + (r.Height - sz.Height) / 2f);
        }
    }

    void DrawSetupRow(Graphics g, Rectangle area, ref int y, int rowH, string no, string title, string sub,
                      bool ok, int alpha, string btnLabel, out Rectangle btn)
    {
        var row = new Rectangle(area.X, y, area.Width, rowH);
        using (var p = RoundRect(row, 9))
        using (var br = new SolidBrush(Color.FromArgb((int)(alpha * 0.18f), 26, 34, 48)))
            g.FillPath(br, p);

        var cc = new Rectangle(row.X + 14, row.Y + 12, 22, 22);
        using (var br = new SolidBrush(Color.FromArgb((int)(alpha * (ok ? 0.75f : 0.45f)),
                   ok ? Color.FromArgb(70, 196, 136) : Color.FromArgb(90, 114, 148))))
            g.FillEllipse(br, cc);
        using (var br = new SolidBrush(Color.FromArgb(alpha, 240, 248, 255)))
        {
            var sz = g.MeasureString(no, uiFontSmall);
            g.DrawString(no, uiFontSmall, br, cc.X + (cc.Width - sz.Width) / 2f, cc.Y + (cc.Height - sz.Height) / 2f);
        }

        using (var br = new SolidBrush(Color.FromArgb((int)(alpha * 0.92f), 228, 240, 254)))
            g.DrawString(title, uiFontText, br, row.X + 46, row.Y + 6);
        using (var br = new SolidBrush(Color.FromArgb((int)(alpha * 0.56f), 160, 182, 214)))
            g.DrawString(sub, uiFontSmall, br, row.X + 46, row.Y + 25);

        btn = new Rectangle(row.Right - 110, row.Y + 9, 96, 28);
        DrawActionBtn(g, btn, btnLabel, alpha, !ok);
        y += rowH + 8;
    }

    public bool UiClick(Point p)
    {
        if (!uiDownloadBtn.IsEmpty && uiDownloadBtn.Contains(p)) { OpenDownloadPage(); return true; }
        if (!uiModelBtn.IsEmpty && uiModelBtn.Contains(p)) { PickModel(); return true; }
        if (!uiSongsBtn.IsEmpty && uiSongsBtn.Contains(p)) { OpenFolder(songsDir); return true; }
        if (!uiInputBtn.IsEmpty && uiInputBtn.Contains(p)) { OpenFolder(inputDir); return true; }
        if (!uiLocalSingBtn.IsEmpty && uiLocalSingBtn.Contains(p))
        {
            if (busySinging) { host.Toast(BusyText("")); return true; }
            PickAndSingLocal();
            return true;
        }

        // 预设卡片点击
        for (int i = 0; i < uiPresetRects.Length; i++)
        {
            if (!uiPresetRects[i].IsEmpty && uiPresetRects[i].Contains(p))
            {
                host.SetConfig("mix", PresetKeys[i]);
                SyncHostConfigUi();
                host.Toast("出片风格已切换：" + PresetTitles[i] + "（" + PresetKeys[i] + "）");
                return true;
            }
        }

        // 五大链路快捷开关点击
        if (!uiPillRects[0].IsEmpty && uiPillRects[0].Contains(p))
        {
            string cur = NormalizeQuality(Cfg("quality", "lossless"));
            string next = cur == "lossless" ? "exhigh" : (cur == "exhigh" ? "higher" : "lossless");
            host.SetConfig("quality", next);
            SyncHostConfigUi();
            host.Toast("网易云优先音质：" + QualityLabel(next));
            return true;
        }
        if (!uiPillRects[1].IsEmpty && uiPillRects[1].Contains(p))
        {
            string cur = NormalizeHarmony(Cfg("harmony", "keep"));
            string next = cur == "keep" ? "lead_only" : (cur == "lead_only" ? "off" : "keep");
            host.SetConfig("harmony", next);
            SyncHostConfigUi();
            host.Toast("主唱和声分离：" + HarmonyLabel(next));
            return true;
        }
        if (!uiPillRects[2].IsEmpty && uiPillRects[2].Contains(p))
        {
            string cur = NormalizeDereverb(Cfg("dereverb", "gentle"));
            string next = cur == "gentle" ? "strong" : (cur == "strong" ? "off" : "gentle");
            host.SetConfig("dereverb", next);
            SyncHostConfigUi();
            host.Toast("人声去混响：" + DereverbLabel(next));
            return true;
        }
        if (!uiPillRects[3].IsEmpty && uiPillRects[3].Contains(p))
        {
            string cur = HalfWidth(Cfg("pitch", "auto") ?? "auto").Trim().ToLowerInvariant();
            string next = cur == "auto" ? "auto_key" : (cur == "auto_key" ? "0" : (cur == "0" ? "+12" : "auto"));
            host.SetConfig("pitch", next);
            SyncHostConfigUi();
            host.Toast("变调防跑调模式：" + PitchLabel(next));
            return true;
        }
        if (!uiPillRects[4].IsEmpty && uiPillRects[4].Contains(p))
        {
            string cur = NormalizeF0(Cfg("f0method", "rmvpe"));
            string next = cur == "rmvpe" ? "fcpe" : (cur == "fcpe" ? "pm" : "rmvpe");
            host.SetConfig("f0method", next);
            SyncHostConfigUi();
            host.Toast("音高提取引擎：" + next.ToUpperInvariant());
            return true;
        }
        if (!uiPillRects[5].IsEmpty && uiPillRects[5].Contains(p))
        {
            string cur = NormalizeQqFile(Cfg("qqFile", "off"));
            string next = cur == "mp3_320" ? "flac" : (cur == "flac" ? "wav" : (cur == "wav" ? "off" : "mp3_320"));
            host.SetConfig("qqFile", next);
            SyncHostConfigUi();
            host.Toast("QQ 同步发高清整首文件：" + QqFileLabel(next));
            return true;
        }
        return false;
    }

    const string DefaultSeparator = "model_bs_roformer_ep_317_sdr_12.9755.ckpt";
    const string DefaultKaraoke = "model_mel_band_roformer_karaoke_aufr33_viperx_sdr_10.1956.ckpt";
    const string DefaultDereverb = "dereverb_mel_band_roformer_less_aggressive_anvuew_sdr_18.8050.ckpt";
    const string DefaultDereverbStrong = "dereverb_mel_band_roformer_anvuew_sdr_19.1729.ckpt";

    void OpenFolder(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = true });
        }
        catch (Exception ex) { host.Toast("打开目录失败：" + ex.GetType().Name); }
    }

    void PickAndSingLocal()
    {
        string p = host.PickFile("选择本地音频直接试唱（推荐无损 FLAC / WAV）",
                                 "音频文件|*.flac;*.wav;*.mp3;*.m4a;*.ogg|所有文件|*.*");
        if (string.IsNullOrWhiteSpace(p) || !File.Exists(p)) return;
        string name = Path.GetFileNameWithoutExtension(p);
        string msg = Sing(name, p);
        host.Toast(msg);
    }

    List<string> ReadDownloadUrls()
    {
        var list = new List<string>();
        try
        {
            string f = Path.Combine(root, "下载地址.txt");
            if (!File.Exists(f)) return list;
            foreach (var ln in File.ReadAllLines(f))
            {
                string s = (ln ?? "").Trim();
                if (s.Length == 0 || s.StartsWith("#")) continue;
                list.Add(s);
            }
        }
        catch { }
        return list;
    }

    void OpenDownloadPage()
    {
        try
        {
            var urls = ReadDownloadUrls();
            if (urls.Count == 0) { host.Toast("插件目录里还没有 下载地址.txt，或者里面没填网址"); return; }
            Process.Start(new ProcessStartInfo(urls[0]) { UseShellExecute = true });
            host.Toast("下好 2026 版整合包 → 解压到 plugin\\singing\\rvc\\ → 回来点「重载插件」");
        }
        catch (Exception ex) { host.Toast("打开链接失败：" + ex.GetType().Name); }
    }

    void PickModel()
    {
        string p = host.PickFile("选 RVC 音色模型（.pth）", "RVC 模型|*.pth|所有文件|*.*");
        if (string.IsNullOrWhiteSpace(p)) return;
        host.SetConfig("modelname", p);
        InvalidateUiScanCache();
        try
        {
            string dir = Path.GetDirectoryName(p);
            string stem = Path.GetFileNameWithoutExtension(p);
            foreach (var f in Directory.GetFiles(dir, "*.index"))
            {
                if (Path.GetFileName(f).IndexOf(stem, StringComparison.OrdinalIgnoreCase) >= 0)
                { host.SetConfig("indexname", f); break; }
            }
        }
        catch { }
        SyncHostConfigUi();
        host.Toast("已选音色模型：" + Path.GetFileName(p));
    }
}
