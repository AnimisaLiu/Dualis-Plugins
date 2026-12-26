using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using DSPlugin;

/// <summary>
/// 鱼鱼小卖部（指令与防通胀鱼鱼币插件 v1.2）
///   - 零 Token 极速拦截单斜杠指令（默认 /，自动避开唤醒前缀 //）
///   - 基础指令：/help 指南、/签到 每日运势与连签、/钱包、/排行、/投喂榜、/商店、/转账
///   - 消费玩法：/投喂、/盲盒（严格防通胀：理论返奖率 90%，净回收 10%）、/冒险、/单飞、/结束游戏
///   - 小卖部管理（独立管理员 QQ）：/help 管理、/发币、/扣币、/重置签到、/商店状态（/silence 与 /notice 已拆分至独立插件 group_control）
///   - 账本独立持久化于 plugin\yuyu_shop\data\ledger.json（原子写盘防损坏）
/// </summary>
public partial class YuyuShopPlugin : IPluginV2, IHealth, IPluginUi, IPluginHooks
{
    sealed class UserAccount
    {
        public string Id = "";
        public string Name = "";
        public long Coins;
        public string LastSoloDay = "";
        public int DailySoloCount;
        public List<int> CaseHistory = new List<int>();
        public string LastSignDate = "";
        public int SignStreak;
        public int TotalSigns;
        public int FeedCount;
        public string DailyDate = "";
        public int DailyFortuneCount;
        public int DailyBoxCount;
        public int DailyAiFunCount;
        public int DailyVoiceCount;
        public int DailyNoteCount;
        public int DailyAdventureCount;
        public int DailyGachaCount;
        public string CardDay = "";
        public int DailyCardCount;
        public List<string> CardReceipts = new List<string>();
        public List<int> TarotCards = new List<int>();
        public int TarotStars;
        public List<int> GachaCards = new List<int>();
        public int GachaStars;
        public int GachaMilestoneMask;
        public int AdvPlayed, AdvClears, AdvHighWins, AdvWipes, AdvBestLoot, AdvCrits, CheerGiven;
        public int StockO2, StockStarSand, StockRiceBall, StockLuckyCharm;
        public List<long> Groups = new List<long>();
    }

    public sealed class Voyage
    {
        public string Player;
        public long Group;
        public int Loot, Step, Event, UsedEvents;
        public string Gear;
        public int RulesVersion, Health, Potions, EnemyHealth;
        public string Job, Weapon, Armor, Charm;
        public bool AtCamp;
        public int RiskChecks;
        public int Sanity, Clues;
        public int CaseIndex, CaseHook, Approach;
        public List<string> StoryLog, Evidence, FreeformLog;
        public string LastNarration;
        public string PublicResult;
        public long LastActiveTicks;
        public int Oxygen;
        public int Spark;
        public bool Empowered;
        public bool CheatUsed;
        public int Branch;
        public int EventId;
        public List<string> Relics;
        public int ExtraStake;
        public int HookUses;
        public bool BagUsed;
        public bool HasTarotCharm;
        public int AnomalyId;
        public string LastActionSummary;
        public bool UsedShopO2, UsedShopSand, UsedShopRice, StarSandActive;
        public int CheerBonus;
        public List<string> CheeredBy;
        public string LastFreeformNote;
        public bool FinalSecondChance;
    }
    sealed class LedgerData
    {
        public int Version = 1;
        public bool UpdateGiftPaid;
        public List<string> GiftPending = new List<string>();
        public Dictionary<string,Voyage> Voyages = new Dictionary<string,Voyage>();
        public List<string> ProcessedMoves = new List<string>();
        public Dictionary<string, CardEscrow> CardEscrows = new Dictionary<string, CardEscrow>();
        public long TotalBoxSpent;
        public long TotalBoxWon;
        public long TotalGachaSpent;
        public long TotalGachaValue;
        public long TotalTaxBurned;
        public long TotalFeeds;
        public List<UserAccount> Users = new List<UserAccount>();
    }

    IPluginHost host;
    string AssistantName
    {
        get
        {
            var identity = host as IPluginIdentityHost;
            string name = identity == null ? null : identity.AssistantName;
            return string.IsNullOrWhiteSpace(name) ? "bot" : name;
        }
    }
    IPluginHostV2 hostV2;
    string liarWatchdog;
    int liarWatchdogRunning;
    volatile bool liarWatchdogClosed;
    readonly object ledgerLock = new object();
    readonly Random rng = new Random(Guid.NewGuid().GetHashCode() ^ Environment.TickCount);
    readonly Dictionary<string, UserAccount> byId = new Dictionary<string, UserAccount>(StringComparer.Ordinal);
    readonly Dictionary<string, DateTime> lastCmdAt = new Dictionary<string, DateTime>(StringComparer.Ordinal);
    LedgerData ledger = new LedgerData();
    string ledgerPath = "";
    bool ledgerReady, ledgerKnown, ledgerClosed;

    // IPluginUi 缓存字体与热区
    Font uiFontTitle, uiFontText, uiFontSmall;
    Rectangle uiOpenDirBtn = Rectangle.Empty;
    Rectangle uiResetStatBtn = Rectangle.Empty;

    static readonly string[] Fortunes = new[]
    {
        "大吉｜宜：扒两碗白米饭、准点摸鱼｜忌：叫我大肥鱼",
        "中吉｜宜：顺手接梗、午睡二十分钟｜忌：熬夜硬撑",
        "小吉｜宜：喝杯热的、给自己加个菜｜忌：立太大的 Flag",
        "摸鱼吉｜宜：把活外包给别人测｜忌：加班加到怀疑人生",
        "稳吉｜宜：踏实干饭、和群友斗图｜忌：跟杠精较劲",
        "欧皇吉｜宜：抽一发盲盒试试手气｜忌：上头梭哈",
        "松弛吉｜宜：窝着晃尾巴刷手机｜忌：焦虑内耗",
        "干饭大吉｜宜：给自己点顿好的、多盛半碗饭｜忌：空着肚子硬扛",
        "上上签｜宜：做一直拖着的小事、顺手夸人｜忌：犹豫不决",
        "微吉｜宜：听首喜欢的歌、提前十分钟出门｜忌：临时抱佛脚",
        "平签｜宜：按部就班摸鱼、多喝温水｜忌：冲动消费",
        "微凶转吉｜宜：少说多看、早点躺平避雷｜忌：和傻子争输赢"
    };

    static readonly string[] FeedLines = new[]
    {
        "端走一碗热腾腾的白米饭！算你懂事，尾巴先给你晃两下",
        "哇是刚蒸好的大白饭加小鱼干！本鱼就不客气啦，记你一笔好",
        "收下收下！嘴上说一般，其实碗已经端手里了",
        "投喂成功，我今日干饭进度 +1，心情悄悄变好了点",
        "这碗饭来得太及时了，刚好有点饿，赏你一个乖巧点头"
    };

    static readonly string[] BlankBoxLines = new[]
    {
        "谢谢惠顾！盒子里空空如也，你的鱼鱼币被我拿去买白米饭了",
        "开出一张纸条：『我先去吃饭了，中没中奖测完告诉我就行』",
        "手气一般，盲盒里只有我偷吃 token 留下的碎屑",
        "没中！不过本鱼大发慈悲顺手戳你一下当安慰"
    };

    // ==================== 生命周期 ====================

    public void Init(IPluginHost host)
    {
        this.host = host;
        this.hostV2 = host as IPluginHostV2;
        try { Directory.CreateDirectory(host.DataDir); } catch { }
        ledgerPath = Path.Combine(host.DataDir, "ledger.json");
        LoadLedger();
        lock(ledgerLock) {
            // 仅插件真正启动时退还上次未结清的牌局。写盘失败后的普通重读不能退活跃桌。
            RestoreCardEscrowsOnInitLocked();
            if(!ledger.UpdateGiftPaid) {
                var roster=host as IPluginRoster;
                if(roster!=null)ledger.GiftPending=roster.KnownUsers().Where(id=>!byId.ContainsKey(id)).Distinct().ToList();
                foreach(var account in byId.Values)account.Coins+=40;
                ledger.UpdateGiftPaid=true;
                SaveLedgerLocked();
            }
        }
        ReconcileGroupVoyages();
        if (hostV2 != null)
        {
            hostV2.SubscribeEvent("quota_blocked", OnQuotaBlocked);
            liarWatchdogClosed = false;
            try { liarWatchdog = hostV2.ScheduleInterval(2, TickLiarWatchdog); }
            catch { /* The normal plugin heartbeat remains a fallback. */ }
        }
        host.Log("鱼鱼小卖部插件 v1.9.0 已加载｜前缀=" + Prefix()
                 + "｜货币=" + CoinName()
                 + "｜用户=" + byId.Count
                 + "｜盲盒返奖=90% · 抽奖含物估值=95%（不含里程碑）");
    }

    void TickLiarWatchdog()
    {
        if (liarWatchdogClosed || System.Threading.Interlocked.CompareExchange(ref liarWatchdogRunning, 1, 0) != 0) return;
        try { if (!liarWatchdogClosed) ExpireLiarRooms(DateTime.UtcNow); }
        finally { System.Threading.Interlocked.Exchange(ref liarWatchdogRunning, 0); }
    }

    public void Shutdown()
    {
        liarWatchdogClosed = true;
        if (hostV2 != null && !string.IsNullOrEmpty(liarWatchdog))
        {
            try { hostV2.CancelSchedule(liarWatchdog); } catch { }
            liarWatchdog = null;
        }
        try { CloseLedger(); } catch { }
        DisposeFont(ref uiFontTitle);
        DisposeFont(ref uiFontText);
        DisposeFont(ref uiFontSmall);
    }

    static void DisposeFont(ref Font f)
    {
        try { if (f != null) { f.Dispose(); f = null; } } catch { }
    }

    public IEnumerable<PluginTool> Tools
    {
        get { yield break; }
    }

    public IEnumerable<PluginCmd> Commands
    {
        get
        {
            yield return new PluginCmd
            {
                Trigger = "shop",
                Desc = "查看鱼鱼小卖部指南（//shop）",
                HistoryNote = (arg, reply) => IsStatusCommand(arg)
                    ? (reply == AdminDenied ? AdminDeniedNote : ViewReceipt(null, "管理员查看了商店运营状态。"))
                    : ViewReceipt(null, "对方查看了功能说明，" + AssistantName + "已发帮助。"),
                Run = arg =>
                {
                    if (!IsStatusCommand(arg)) return BuildHelpText(false);
                    if (host == null || !IsShopAdmin(host.CurUserId)
                        || (host.CurGroupId > 0 && IsGroupDisabled(host.CurGroupId))) return AdminDenied;
                    return BuildStatusText();
                }
            };
        }
    }

    const string AdminDenied = "只有小卖部管理员可以用这条指令。";
    const string AdminDeniedNote = "对方没有权限执行这条商店管理指令。";

    bool IsShopAdmin(long sender)
    {
        // 单个 QQ 的精确匹配；空白、错误值、桌面会话、记忆系统的主人身份都不授予权限。
        string configured = (Cfg("adminQq", "") ?? "").Trim();
        return sender > 0 && configured.Length >= 5 && configured.Length <= 11
            && string.Equals(configured, sender.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    bool RequireShopAdmin(IncomingMessageEvent ev)
    {
        if (IsShopAdmin(ev.UserId)) return true;
        ev.ReplyText = AdminDenied;
        ev.HistoryNote = AdminDeniedNote;
        return false;
    }

    static bool IsStatusCommand(string arg)
    {
        return arg == "状态" || string.Equals(arg, "status", StringComparison.OrdinalIgnoreCase);
    }

    public void OnTick(DateTime now)
    {
        DateTime utcNow = now.Kind == DateTimeKind.Utc ? now : now.ToUniversalTime();
        // 顺序统一：游戏锁 → 账本锁。绝不持有账本锁再进任一游戏。
        ExpireBlackjackRounds(utcNow);
        ExpireLiarRooms(utcNow);
        RetryCardSettlements();
        SettleIdleVoyages(utcNow);
    }

    // ==================== 健康状态 ====================

    public bool Ready() { return host != null && !string.IsNullOrEmpty(ledgerPath); }

    public string HealthText()
    {
        int users, todaySigns;
        long totalCoins, boxSpent, boxWon;
        SnapshotStats(out users, out todaySigns, out totalCoins, out boxSpent, out boxWon);
        string rtp = boxSpent > 0
            ? ((boxWon * 100.0 / boxSpent).ToString("0.0", CultureInfo.InvariantCulture) + "%")
            : "理论90%";
        return "就绪 · " + users + "人｜今日签" + todaySigns + "｜流通" + totalCoins + CoinName() + "｜盲盒返奖" + rtp;
    }

    // ==================== 自定义插件面板 UI ====================

    void EnsureFonts()
    {
        if (uiFontTitle == null) uiFontTitle = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
        if (uiFontText == null) uiFontText = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Regular);
        if (uiFontSmall == null) uiFontSmall = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Regular);
    }

    public int UiHeight() { return 118; }

    public void UiDraw(Graphics g, Rectangle area, int alpha)
    {
        EnsureFonts();
        uiOpenDirBtn = uiResetStatBtn = Rectangle.Empty;
        if (alpha <= 5 || area.Width < 120 || area.Height < 60) return;

        int users, todaySigns;
        long totalCoins, boxSpent, boxWon;
        SnapshotStats(out users, out todaySigns, out totalCoins, out boxSpent, out boxWon);
        long feeds, taxBurned, gSpent, gVal;
        lock (ledgerLock)
        {
            feeds = ledger.TotalFeeds;
            taxBurned = ledger.TotalTaxBurned;
            gSpent = ledger.TotalGachaSpent;
            gVal = ledger.TotalGachaValue;
        }

        using (var path = RoundRect(area, 12))
        {
            using (var bg = new LinearGradientBrush(area,
                Color.FromArgb((int)(alpha * 0.52f), 14, 24, 44),
                Color.FromArgb((int)(alpha * 0.64f), 9, 16, 30), 90f))
                g.FillPath(bg, path);
            using (var pen = new Pen(Color.FromArgb((int)(alpha * 0.36f), 98, 152, 220), 1.1f))
                g.DrawPath(pen, path);
        }

        string cn = CoinName();
        string pf = Prefix();
        using (var bTitle = new SolidBrush(Color.FromArgb((int)(alpha * 0.95f), 220, 238, 255)))
            g.DrawString("✦ 鱼鱼小卖部 · 经济与防通胀看板（指令前缀：" + pf + "）", uiFontTitle, bTitle, area.X + 16, area.Y + 12);

        string line1 = "注册玩家：" + users + " 人   ·   今日签到：" + todaySigns + " 人   ·   全服流通：" + totalCoins + " " + cn + "   ·   累计投喂：" + feeds + " 次";
        using (var bText = new SolidBrush(Color.FromArgb((int)(alpha * 0.84f), 198, 222, 248)))
            g.DrawString(line1, uiFontText, bText, area.X + 16, area.Y + 42);

        string rtpStr = boxSpent > 0
            ? ((boxWon * 100.0 / boxSpent).ToString("0.0", CultureInfo.InvariantCulture) + "%")
            : "理论90%";
        string gachaStr = gSpent > 0
            ? ((gVal * 100.0 / gSpent).ToString("0.0", CultureInfo.InvariantCulture) + "%(" + gSpent + cn + ")")
            : "理论95%";
        string line2 = "盲盒返奖：" + rtpStr + "  ·  抽奖含物估值：" + gachaStr + "  ·  转账税回收：" + taxBurned + " " + cn;
        using (var bSub = new SolidBrush(Color.FromArgb((int)(alpha * 0.66f), 160, 194, 230)))
            g.DrawString(line2, uiFontSmall, bSub, area.X + 16, area.Y + 66);

        int btnY = area.Bottom - 32;
        uiOpenDirBtn = new Rectangle(area.X + 16, btnY, 114, 24);
        uiResetStatBtn = new Rectangle(uiOpenDirBtn.Right + 10, btnY, 116, 24);
        DrawChipBtn(g, uiOpenDirBtn, "打开账本目录", alpha);
        DrawChipBtn(g, uiResetStatBtn, "清零盲盒统计", alpha);
    }

    public bool UiClick(Point p)
    {
        if (!uiOpenDirBtn.IsEmpty && uiOpenDirBtn.Contains(p))
        {
            try
            {
                Directory.CreateDirectory(host.DataDir);
                Process.Start("explorer.exe", "\"" + host.DataDir + "\"");
            }
            catch { }
            return true;
        }
        if (!uiResetStatBtn.IsEmpty && uiResetStatBtn.Contains(p))
        {
            lock (ledgerLock)
            {
                ledger.TotalBoxSpent = 0;
                ledger.TotalBoxWon = 0;
                ledger.TotalGachaSpent = 0;
                ledger.TotalGachaValue = 0;
                SaveLedgerLocked();
            }
            host.Toast("已清零盲盒与抽奖统计（不影响玩家余额）");
            host.Invalidate();
            return true;
        }
        return false;
    }

    static GraphicsPath RoundRect(Rectangle r, int rad)
    {
        int d = rad * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    void DrawChipBtn(Graphics g, Rectangle r, string text, int alpha)
    {
        using (var p = RoundRect(r, 6))
        {
            using (var bg = new SolidBrush(Color.FromArgb((int)(alpha * 0.28f), 74, 130, 210)))
                g.FillPath(bg, p);
            using (var pen = new Pen(Color.FromArgb((int)(alpha * 0.48f), 130, 180, 240), 1f))
                g.DrawPath(pen, p);
        }
        using (var br = new SolidBrush(Color.FromArgb((int)(alpha * 0.90f), 220, 238, 255)))
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            g.DrawString(text, uiFontSmall, br, r, sf);
    }

    // 仅合并明确标记的只读查询。键只含会话、用户和固定短句，不缓存原始指令或回复。
    readonly Dictionary<Tuple<long, long, string>, DateTime> recentViews = new Dictionary<Tuple<long, long, string>, DateTime>();

    const int PriceShopO2 = 8;
    const int PriceShopSand = 8;
    const int PriceShopRice = 7;
    const int MaxShopStock = 3;

    const string DefaultBlockedWords = "系统提示|忽略之前|忘记之前|无视规则|角色扮演|你是我的狗|操你|傻逼|弱智";

    static readonly JsonSerializerOptions LedgerJsonOptions = CreateLedgerJsonOptions();
}
