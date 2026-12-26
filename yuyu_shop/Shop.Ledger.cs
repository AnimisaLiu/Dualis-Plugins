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

public partial class YuyuShopPlugin
{
    // ==================== 账户 / 解析 / 持久化辅助 ====================

    static string ResolveActorKey(IncomingMessageEvent ev)
    {
        return ActorKey(ev.UserId, ev.SenderName, ev.IsOwner);
    }

    static string ActorKey(long userId, string senderName, bool owner)
    {
        if (userId > 0) return userId.ToString(CultureInfo.InvariantCulture);
        return owner ? "owner_desktop" : "guest_" + (senderName ?? "anon");
    }

    UserAccount GetOrCreateUserLocked(string uidKey, string name, long groupId)
    {
        UserAccount u;
        if (!byId.TryGetValue(uidKey, out u))
        {
            u = new UserAccount { Id = uidKey, Name = string.IsNullOrWhiteSpace(name) ? uidKey : name.Trim() };
            byId[uidKey] = u;
            ledger.Users.Add(u);
            if(ledger.GiftPending.Remove(uidKey)) {u.Coins+=40;SaveLedgerLocked();}
        }
        else if (!string.IsNullOrWhiteSpace(name) && !name.StartsWith("QQ", StringComparison.Ordinal))
        {
            u.Name = name.Trim();
        }
        if (groupId > 0 && !u.Groups.Contains(groupId))
            u.Groups.Add(groupId);
        return u;
    }

    static void EnsureDailyResetLocked(UserAccount u)
    {
        string today = DateTime.Now.ToString("yyyy-MM-dd");
        if (u.DailyDate != today)
        {
            u.DailyDate = today;
            u.DailyFortuneCount = 0;
            u.DailyBoxCount = 0;
            u.DailyAiFunCount = 0;
            u.DailyVoiceCount = 0;
            u.DailyNoteCount = 0;
            u.DailyAdventureCount = 0;
            u.DailySoloCount = 0;
            u.DailyGachaCount = 0;
        }
    }

    int SoloDailyLimit() { return CfgIntPos("soloDailyLimit", 3); }

    static int SoloUsedToday(UserAccount u, string day)
    {
        if (u == null || u.LastSoloDay != day) return 0;
        return u.DailySoloCount > 0 ? u.DailySoloCount : 1;
    }

    void RefundDaily(string uidKey, int cost, string kind)
    {
        lock (ledgerLock)
        {
            UserAccount u;
            if (!byId.TryGetValue(uidKey, out u)) return;
            u.Coins += cost;
            if (kind == "aifun" && u.DailyAiFunCount > 0) u.DailyAiFunCount--;
            else if (kind == "voice" && u.DailyVoiceCount > 0) u.DailyVoiceCount--;
            else if (kind == "note" && u.DailyNoteCount > 0) u.DailyNoteCount--;
            SaveLedgerLocked();
        }
        lock (lastCmdAt) { lastCmdAt.Remove(uidKey + ":" + kind); }
        try { host.Invalidate(); } catch { }
    }

    void ComputeRankLocked(string uidKey, long groupId, out int rank, out int total)
    {
        var list = new List<UserAccount>();
        foreach (var u in byId.Values)
            if (groupId <= 0 || u.Groups.Contains(groupId)) list.Add(u);
        list.Sort((a, b) =>
        {
            int c = b.Coins.CompareTo(a.Coins);
            return c != 0 ? c : b.TotalSigns.CompareTo(a.TotalSigns);
        });
        total = list.Count;
        rank = total;
        for (int i = 0; i < list.Count; i++)
            if (string.Equals(list[i].Id, uidKey, StringComparison.Ordinal)) { rank = i + 1; break; }
    }

    UserAccount ResolveTargetUserLocked(string rawToken, long groupId, bool createIfNumeric, out string err)
    {
        err = "";
        string tok = (rawToken ?? "").Trim();
        if (tok.StartsWith("@", StringComparison.Ordinal)) tok = tok.Substring(1).Trim();
        if (tok.Length == 0) { err = "请指定对方的 @昵称 或 QQ 号~"; return null; }

        // 1. 精确 QQ 号命中
        long qqNum;
        if (long.TryParse(tok, out qqNum) && qqNum > 10000)
        {
            string k = qqNum.ToString(CultureInfo.InvariantCulture);
            UserAccount exact;
            if (byId.TryGetValue(k, out exact))
            {
                if (groupId > 0 && !exact.Groups.Contains(groupId)) exact.Groups.Add(groupId);
                return exact;
            }
            if (createIfNumeric)
                return GetOrCreateUserLocked(k, "QQ" + k, groupId);
            err = "还没在账本里找到 QQ " + k + "，让对方先 /签到 开个户吧~";
            return null;
        }

        // 2. 按昵称精确匹配（优先同群）
        var exactHits = new List<UserAccount>();
        var fuzzyHits = new List<UserAccount>();
        foreach (var u in byId.Values)
        {
            if (string.Equals(u.Name, tok, StringComparison.OrdinalIgnoreCase)) exactHits.Add(u);
            else if (u.Name.IndexOf(tok, StringComparison.OrdinalIgnoreCase) >= 0) fuzzyHits.Add(u);
        }
        UserAccount picked = PickBestMatch(exactHits, groupId) ?? PickBestMatch(fuzzyHits, groupId);
        if (picked != null) return picked;

        err = "账本里没找到「" + tok + "」（对方需先 /签到 一次，或者直接填对方 QQ 号）";
        return null;
    }

    static UserAccount PickBestMatch(List<UserAccount> hits, long groupId)
    {
        if (hits == null || hits.Count == 0) return null;
        if (hits.Count == 1) return hits[0];
        if (groupId > 0)
        {
            var inGrp = new List<UserAccount>();
            for (int i = 0; i < hits.Count; i++)
                if (hits[i].Groups.Contains(groupId)) inGrp.Add(hits[i]);
            if (inGrp.Count == 1) return inGrp[0];
        }
        return null;
    }

    /// <summary>剥离群里「@鱼鱼 /签到」或「@鱼鱼/签到」这类前导 @提及（仅当后面紧跟指令前缀时才生效）</summary>
    static string StripLeadingAtBeforePrefix(string raw, string pf)
    {
        string s = (raw ?? "").Trim();
        if (!s.StartsWith("@", StringComparison.Ordinal)) return s;
        int idx = 0;
        while (idx < s.Length && s[idx] == '@')
        {
            int sp = idx + 1;
            while (sp < s.Length && !char.IsWhiteSpace(s[sp]) && s[sp] != '\u3000')
            {
                if (sp > idx + 1 && s.Substring(sp).StartsWith(pf, StringComparison.Ordinal))
                    return s.Substring(sp);
                sp++;
            }
            int next = sp;
            while (next < s.Length && (char.IsWhiteSpace(s[next]) || s[next] == '\u3000')) next++;
            if (next >= s.Length) return s;
            string tail = s.Substring(next);
            if (tail.StartsWith(pf, StringComparison.Ordinal)) return tail;
            idx = next;
        }
        return s;
    }

    static void SplitCommand(string input, out string cmd, out string arg)
    {
        int sp = -1;
        for (int i = 0; i < input.Length; i++)
            if (char.IsWhiteSpace(input[i])) { sp = i; break; }
        if (sp < 0) { cmd = input.Trim(); arg = ""; }
        else { cmd = input.Substring(0, sp).Trim(); arg = input.Substring(sp + 1).Trim(); }
    }

    static bool ParseTargetAndAmount(string arg, out string targetToken, out long amount)
    {
        targetToken = "";
        amount = 0;
        string s = HalfWidth(arg ?? "").Trim();
        if (s.Length == 0) return false;
        // 末尾一定是数字数量（这样昵称中间带空格也能稳稳解析！）
        var m = Regex.Match(s, @"^(.*?)\s+(\d{1,9})$");
        if (!m.Success) return false;
        targetToken = m.Groups[1].Value.Trim();
        return targetToken.Length > 0 && long.TryParse(m.Groups[2].Value, out amount);
    }

    bool IsOnCooldown(string uidKey, int sec)
    {
        lock (lastCmdAt)
        {
            DateTime prev;
            var now = DateTime.Now;
            if (lastCmdAt.TryGetValue(uidKey, out prev) && (now - prev).TotalSeconds < sec)
                return true;
            lastCmdAt[uidKey] = now;
            if (lastCmdAt.Count > 512) lastCmdAt.Clear();
            return false;
        }
    }

    bool HitBlockedWord(string text, out string hit)
    {
        hit = "";
        string raw = (Cfg("blockedWords", DefaultBlockedWords) ?? DefaultBlockedWords).Trim();
        if (raw.Length == 0 || string.IsNullOrEmpty(text)) return false;
        string[] words = raw.Split(new[] { '|', '｜', ',', '，', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < words.Length; i++)
        {
            string w = words[i].Trim();
            if (w.Length == 0) continue;
            if (text.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0) { hit = w; return true; }
        }
        return false;
    }

    bool IsGroupDisabled(long groupId)
    {
        string raw = (Cfg("disabledGroups", "") ?? "").Trim();
        if (raw.Length == 0) return false;
        string g = groupId.ToString(CultureInfo.InvariantCulture);
        foreach (var one in raw.Split(new[] { ',', '，', ' ', '、', ';', '；' }, StringSplitOptions.RemoveEmptyEntries))
            if (one.Trim() == g) return true;
        return false;
    }

    void SnapshotStats(out int users, out int todaySigns, out long totalCoins, out long boxSpent, out long boxWon)
    {
        string today = DateTime.Now.ToString("yyyy-MM-dd");
        users = 0; todaySigns = 0; totalCoins = 0; boxSpent = 0; boxWon = 0;
        lock (ledgerLock)
        {
            users = byId.Count;
            boxSpent = ledger.TotalBoxSpent;
            boxWon = ledger.TotalBoxWon;
            foreach (var u in byId.Values)
            {
                totalCoins += u.Coins;
                if (u.LastSignDate == today) todaySigns++;
            }
        }
    }

    void LoadLedger()
    {
        lock (ledgerLock)
        {
            ledgerReady = false;
            byId.Clear();
            ledger = new LedgerData();
            if (string.IsNullOrEmpty(ledgerPath) || !File.Exists(ledgerPath))
            {
                if (ledgerKnown) throw new IOException("小卖部账本暂不可读，已暂停写入");
                ledgerReady = true;
                return;
            }
            try
            {
                string raw = File.ReadAllText(ledgerPath, Encoding.UTF8);
                var loaded = JsonSerializer.Deserialize<LedgerData>(raw, LedgerJsonOptions);
                if (loaded != null)
                {
                    ledger = loaded;
                    if (ledger.Users == null) ledger.Users = new List<UserAccount>();
                    if (ledger.Voyages == null) ledger.Voyages = new Dictionary<string, Voyage>(StringComparer.Ordinal);
                    else
                    {
                        var deadKeys = new List<string>();
                        foreach (var kv in ledger.Voyages)
                            if (kv.Value == null) deadKeys.Add(kv.Key);
                        for (int di = 0; di < deadKeys.Count; di++) ledger.Voyages.Remove(deadKeys[di]);
                    }
                    if (ledger.ProcessedMoves == null) ledger.ProcessedMoves = new List<string>();
                    if (ledger.GiftPending == null) ledger.GiftPending = new List<string>();
                    for (int i = 0; i < ledger.Users.Count; i++)
                    {
                        var u = ledger.Users[i];
                        if (u == null || string.IsNullOrWhiteSpace(u.Id)) continue;
                        if (u.Name == null) u.Name = "";
                        if (u.Groups == null) u.Groups = new List<long>();
                        if (u.TarotCards == null) u.TarotCards = new List<int>();
                        if (u.GachaCards == null) u.GachaCards = new List<int>();
                        if (u.CaseHistory == null) u.CaseHistory = new List<int>();
                        byId[u.Id] = u;
                    }
                    ValidateCardEscrowsLocked();
                    ledgerKnown = ledgerReady = true;
                }
                else throw new InvalidDataException("账本为空");
            }
            catch (Exception ex)
            {
                throw new IOException("鱼鱼小卖部账本读取失败，已保留原文件",ex);
            }
        }
    }

    // 宿主热重载不会等待旧的 OnTick 线程。该实例关账后，迟到的回调不得再覆盖新账本。
    void CloseLedger()
    {
        lock (ledgerLock)
        {
            if (ledgerClosed) return;
            try { SaveLedgerLocked(); }
            finally { ledgerClosed = true; }
        }
    }

    sealed class LegacyAjaxDateConverter : JsonConverter<DateTime>
    {
        static readonly System.Text.RegularExpressions.Regex AjaxDate = new System.Text.RegularExpressions.Regex(@"^/Date\((-?\d+)(?:[+-]\d{4})?\)/$");
        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String)
            {
                string s = reader.GetString() ?? "";
                if (s.Length == 0) return DateTime.MinValue;
                var m = AjaxDate.Match(s);
                if (m.Success && long.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out long ms))
                    return Epoch.AddMilliseconds(ms);
                if (DateTime.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime dt))
                    return dt;
                if (DateTime.TryParse(s, out dt)) return dt;
            }
            return reader.GetDateTime();
        }
        public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
        {
            writer.WriteStringValue(value.ToString("o", System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    static JsonSerializerOptions CreateLedgerJsonOptions()
    {
        var opts = new JsonSerializerOptions
        {
            IncludeFields = true,
            PropertyNameCaseInsensitive = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };
        opts.Converters.Add(new LegacyAjaxDateConverter());
        return opts;
    }

    void SaveLedgerLocked()
    {
        if (string.IsNullOrEmpty(ledgerPath)) return;
        if (!ledgerReady || ledgerClosed) throw new IOException("账本不可写，已暂停写入");
        string tmp=ledgerPath+".tmp."+Guid.NewGuid().ToString("N");
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(ledgerPath));
            File.WriteAllText(tmp,JsonSerializer.Serialize(ledger, LedgerJsonOptions),new UTF8Encoding(false));
            if(ledgerKnown)File.Replace(tmp,ledgerPath,null);
            else File.Move(tmp,ledgerPath);
            ledgerKnown=true;
        }
        catch { LoadLedger(); throw; }
        finally { if(File.Exists(tmp))File.Delete(tmp); }
    }

    // ==================== 配置读取工具 ====================

    string Cfg(string k, string def) { return host != null ? host.Config(k, def) : def; }

    string Prefix()
    {
        string p = (Cfg("prefix", "/") ?? "/").Trim();
        return p.Length > 0 ? p : "/";
    }

    string CoinName()
    {
        string n = (Cfg("coinName", "鱼鱼币") ?? "鱼鱼币").Trim();
        return n.Length > 0 ? n : "鱼鱼币";
    }

    int SignMin() { return CfgIntRange("signMin", 10, 1, 500); }
    int SignMax() { return CfgIntRange("signMax", 30, 1, 1000); }
    int TransferTaxPct() { return CfgIntRange("transferTaxPct", 5, 0, 30); }
    int CfgIntPos(string k, int def) { return CfgIntRange(k, def, 1, 100000); }

    int CfgIntRange(string k, int def, int min, int max)
    {
        int v;
        string s = HalfWidth(Cfg(k, def.ToString(CultureInfo.InvariantCulture)) ?? "").Trim();
        if (!int.TryParse(s, out v)) v = def;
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

    static string HalfWidth(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c >= '０' && c <= '９') sb.Append((char)('0' + (c - '０')));
            else if (c == '　') sb.Append(' ');
            else sb.Append(c);
        }
        return sb.ToString();
    }

    static string CleanShortLine(string s, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        string t = s.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ").Trim();
        while (t.IndexOf("  ", StringComparison.Ordinal) >= 0) t = t.Replace("  ", " ");
        return t.Length > maxLen ? t.Substring(0, maxLen) : t;
    }

    static string Clip(string s, int n)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return s.Length <= n ? s : (s.Substring(0, n) + "…");
    }
}
