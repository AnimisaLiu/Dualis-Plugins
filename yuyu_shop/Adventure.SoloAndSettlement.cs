using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using DSPlugin;

public partial class YuyuShopPlugin
{
    sealed class SoloGearDef
    {
        public string Name;
        public string[] Aliases;
        public int Cost;
        public string StyleTag;
        public string FlavorDesc;
        public string ZoneName;
        public int[] RollCutoffs; // 0..100 ascending thresholds
        public int[] Rewards;     // matching rewards per bracket
        public string PrepLine;
        public string EncounterLine;
        public string ClimaxEmpty;
        public string ClimaxWin;
        public string ClimaxBig;
    }

    static SoloGearDef FindSoloGear(string rawGear)
    {
        string g = HalfWidth((rawGear ?? "").Trim());
        for (int i = 0; i < SoloGears.Length; i++)
        {
            var def = SoloGears[i];
            for (int a = 0; a < def.Aliases.Length; a++)
            {
                if (string.Equals(g, def.Aliases[a], StringComparison.OrdinalIgnoreCase))
                    return def;
            }
        }
        return null;
    }

    public static int SoloGearCost(string gear)
    {
        var def = FindSoloGear(gear);
        return def != null ? def.Cost : -1;
    }

    static int SoloPercent(SoloGearDef gear, Func<int, bool> include)
    {
        int percent = 0, previous = 0;
        for (int i = 0; i < gear.RollCutoffs.Length; i++)
        {
            if (include(gear.Rewards[i])) percent += gear.RollCutoffs[i] - previous;
            previous = gear.RollCutoffs[i];
        }
        return percent;
    }

    public static string SoloGearMenuText(string prefix)
    {
        return SoloGearMenuText(prefix, 3);
    }

    static string SoloGearMenuText(string prefix, int dailyLimit)
    {
        var sb = new StringBuilder();
        sb.Append("【单飞出行 · 普通掉率】\n");
        sb.Append("各装备长期平均收获等于出航费，不代表一局会回本。下面是不用改运签时的概率。\n");
        for (int i = 0; i < SoloGears.Length; i++)
        {
            var g = SoloGears[i];
            sb.Append("· ").Append(prefix).Append("单飞");
            if (i == 0) sb.Append("（默认轻装空潜");
            else sb.Append(' ').Append(g.Name).Append("（");
            sb.Append(i == 0 ? "，" : "").Append(g.Cost).Append(" 币）：")
                .Append(g.StyleTag).Append("｜亏本 ").Append(SoloPercent(g, amount => amount < g.Cost))
                .Append("%，空手 ").Append(SoloPercent(g, amount => amount == 0)).Append("%\n");
        }
        sb.Append("每日限 ").Append(dailyLimit).Append(" 次。钱不多时可先查看，不用付费。\n");
        sb.Append("有改运签时每趟自动用一枚：原本空手改为拿回 10 币，其他结果加 12 币，两项不叠加。");
        return sb.ToString();
    }


    public static int RollSoloReward(int roll0To99)
    {
        return RollSoloReward("", roll0To99);
    }

    public static int RollSoloReward(string gear, int roll0To99)
    {
        var def = FindSoloGear(gear);
        if (def == null) def = SoloGears[0];
        int r = Math.Max(0, Math.Min(99, roll0To99));
        for (int i = 0; i < def.RollCutoffs.Length; i++)
        {
            if (r < def.RollCutoffs[i]) return def.Rewards[i];
        }
        return def.Rewards[def.Rewards.Length - 1];
    }

    bool TrySolo(UserAccount account, string senderName, string gear, out string reply, out string note, out SoloDiaryModel diary, out string soloScene)
    {
        note = "鱼鱼这次未能独自出海。";
        diary = null;
        soloScene = null;
        var def = FindSoloGear(gear);
        if (def == null)
        {
            reply = SoloGearMenuText(Prefix(), SoloDailyLimit());
            return false;
        }
        string day = LocalGameDay();
        int lim = SoloDailyLimit();
        int used = SoloUsedToday(account, day);
        if (used >= lim)
        {
            reply = "鱼鱼今天已经独自出海 " + lim + " 次啦，尾巴都游酸了，明天再派她拿着新遗物去闯海沟吧~";
            return false;
        }
        if (account.Coins < def.Cost)
        {
            reply = "【" + def.Name + "】出航需要 " + def.Cost + " " + CoinName() + "，你钱包里只有 " + account.Coins + " " + CoinName() + "。\n（直接发 " + Prefix() + "单飞 只要 10 " + CoinName() + " 就能轻装出航哦~）";
            return false;
        }
        int roll = rng.Next(100);
        int baseReward = RollSoloReward(def.Name, roll);
        int reward = baseReward;
        string charmNote = "";
        string cn = CoinName();
        if (account.StockLuckyCharm > 0)
        {
            account.StockLuckyCharm--;
            if (reward == 0)
            {
                reward = 10;
                charmNote = "✦ 单飞改运签生效：避开空手劫数，保底捞回 10 " + cn + "！（余 " + account.StockLuckyCharm + "/" + MaxShopStock + "）";
            }
            else
            {
                reward += 12;
                charmNote = "✦ 单飞改运签生效：顺风显灵额外加码 +12 " + cn + "！（余 " + account.StockLuckyCharm + "/" + MaxShopStock + "）";
            }
        }
        account.LastSoloDay = day;
        account.DailySoloCount = used + 1;
        account.Coins += reward - def.Cost;
        int net = reward - def.Cost;
        int maxRew = def.Rewards[def.Rewards.Length - 1];

        string tier, climax, postscript, stamp;
        if (reward == 0)
        {
            tier = "empty";
            climax = def.ClimaxEmpty;
            postscript = "呜……甩甩尾巴上没干透的海水，今天运气全泡在礁石缝里了。不过好歹平安溜回来啦，先吃一碗热白米饭，尾巴也该歇一歇啦。";
            stamp = "💨 险象逃生";
        }
        else if (baseReward == 0)
        {
            tier = net >= 0 ? "good" : "small";
            climax = def.ClimaxEmpty;
            postscript = "好在改运签托了一把，没让这趟全落空。尾巴抖一抖，先收工！";
            stamp = "✦ 改运返航";
        }
        else if (baseReward >= maxRew && maxRew >= 100)
        {
            tier = "miracle";
            climax = def.ClimaxBig;
            postscript = "哇啊啊啊太夸张了吧！！大尾巴兴奋得差点在甲板上拍出音爆！这么多" + CoinName() + "够吃十顿加料蛋炒饭了嘿嘿~";
            stamp = "✦ 深渊奇迹";
        }
        else if (net > 0 && baseReward >= def.Cost * 2)
        {
            tier = "great";
            climax = def.ClimaxBig;
            postscript = "哼哼，本鲸鱼亲自出马还不是手到擒来！耳朵都得意得翘起来了，快夸夸鱼鱼再给多加一勺小鱼干嘛！";
            stamp = "★ 满载凯旋";
        }
        else if (net >= 0)
        {
            tier = "good";
            climax = def.ClimaxWin;
            postscript = "海底水可真够凉的，不过顺顺当当带回了货还有小赚！拍干净沙子就能准时摸鱼吃晚饭咯~";
            stamp = "◈ 小赚返航";
        }
        else
        {
            tier = "small";
            climax = def.ClimaxWin;
            postscript = "差一点点就回本啦！虽然没把这趟出航费全捞回来，不过兜里还是摸回了一点保底小零钱，下次选别的遗物试试看！";
            stamp = "◇ 保底小捡";
        }

        string[] weathers = { "碎星微澜", "晴夜涨潮", "珊瑚轻流", "深蓝静潮", "星月暗涌" };
        string weather = weathers[Math.Abs(def.Cost + roll) % weathers.Length];
        string pNm = string.IsNullOrWhiteSpace(senderName) ? (string.IsNullOrWhiteSpace(account.Name) ? "神秘群友" : account.Name) : senderName.Trim();

        diary = new SoloDiaryModel
        {
            PlayerName = pNm,
            DateText = day,
            WeatherTag = weather,
            GearName = def.Name,
            GearTag = charmNote.Length == 0 ? def.StyleTag : def.StyleTag.Replace("最高", "常规最高"),
            GearDesc = def.FlavorDesc,
            CharmNote = charmNote,
            Cost = def.Cost,
            Reward = reward,
            NetDelta = net,
            BalanceAfter = account.Coins,
            CoinName = cn,
            OutcomeTier = tier,
            ZoneName = def.ZoneName,
            AiNote = postscript,
            StampText = stamp,
            ThemeIndex = Math.Abs(def.Cost + roll) % TarotDeck.Length
        };
        diary.Stages.Add(Tuple.Create("出发 · 整备", "披挂【" + def.Name + "】潜入深水", def.PrepLine));
        diary.Stages.Add(Tuple.Create("中途 · 奇遇", "深入【" + def.ZoneName + "】", def.EncounterLine));
        diary.Stages.Add(Tuple.Create("收尾 · 归航", reward == 0 ? "突发意外·空手甩尾逃离" : (net >= 0 ? "遗物发威·收获落袋" : "勉力摸宝·涉水返航"), climax));

        soloScene = "委托人：" + pNm + "\n装备遗物：【" + def.Name + "】（费用" + def.Cost + "，结果收获" + reward + "）\n前往海域：" + def.ZoneName
            + (charmNote.Length > 0 ? ("\n加成道具：" + charmNote) : "")
            + "\n过程1：" + def.PrepLine + "\n过程2：" + def.EncounterLine + "\n结果：" + climax;

        var txt = new StringBuilder();
        txt.Append("【✦ 鱼鱼的深海单飞手账 · ").Append(day).Append("】\n");
        txt.Append("委托人：").Append(pNm).Append("｜遗物：【").Append(def.Name).Append("】（").Append(def.Cost).Append(cn).Append("）｜海域：").Append(def.ZoneName).Append('\n');
        if (charmNote.Length > 0) txt.Append(charmNote).Append('\n');
        txt.Append("01 下水整备：").Append(def.PrepLine).Append('\n');
        txt.Append("02 深海奇遇：").Append(def.EncounterLine).Append('\n');
        txt.Append("03 最终收尾：").Append(climax).Append('\n');
        txt.Append("✎ 鱼鱼小日记：").Append(postscript).Append('\n');
        txt.Append("结算：出航费 -").Append(def.Cost).Append("｜收获 ").Append(reward).Append(cn)
           .Append("（净").Append(net >= 0 ? ("+" + net) : net.ToString()).Append("）｜余额 ").Append(account.Coins).Append(cn)
           .Append("（今日 ").Append(account.DailySoloCount).Append('/').Append(lim).Append("）");
        reply = txt.ToString();
        note = "对方派鱼鱼带上【" + def.Name + "】独自出海（费" + def.Cost + "），带回 " + reward + " " + cn + "。";
        return true;
    }

    enum VoyageCloseMode { Retreat, QuotaInterrupted, LegacyDuplicate }

    // 止损规则只按局面结算，不能靠等待、触发限额或换撤离命令避开绝境惩罚。
    string SettleVoyage(string key, Voyage voyage, UserAccount account, VoyageCloseMode mode, out int total)
    {
        bool legacy = mode == VoyageCloseMode.LegacyDuplicate;
        bool battered = voyage.FinalSecondChance && !legacy;
        int kept = battered ? (int)(voyage.Loot * 55L / 100) : voyage.Loot;
        int stakeBack = battered ? 0 : mode == VoyageCloseMode.Retreat
            ? (int)(voyage.ExtraStake * 40L / 100) : voyage.ExtraStake;
        int feeBack = legacy ? AdventureEntryCost : 0;
        total = kept + stakeBack + feeBack;
        ledger.Voyages.Remove(key);
        account.Coins += total;

        if (battered)
            return "带伤撤离结算：契约归零，保住五成半袋中财宝 " + kept + " 币。余额 " + account.Coins + " 币。";
        string extra = "";
        if (stakeBack > 0) extra += " + 加码退还 " + stakeBack + "币";
        if (feeBack > 0) extra += " + 重复开局退回门票 " + feeBack + "币";
        return "返航结算：战利品 " + kept + "币" + extra + "，共入账 " + total + "币。余额 " + account.Coins + "币。";
    }


    static bool IsAcceptableNarration(string story)
    {
        if (string.IsNullOrEmpty(story) || story.Length > 340) return false;
        return !Regex.IsMatch(story,
            @"@|鱼鱼币|(?<![A-Za-z])(?:HP|DC|O2)(?![A-Za-z])|\d+\s*%|(?:血量|体力|氧气|灵光|理智|线索|战利品|余额|成功率|掷出|检定)\s*[:：+\-]?\s*\d+|\d+\s*(?:币|点血|血量|体力|氧气|点氧|灵光|理智|点理智|线索|幕|层)|[+\-]\s*\d+",
            RegexOptions.IgnoreCase);
    }

    string NarrateVoyage(IncomingMessageEvent ev, string scene, out bool aborted)
    {
        aborted = false;
        var narrator = host as IPluginModelHost;
        if (narrator == null || String.IsNullOrEmpty(scene)) return "";
        string key = ev.GroupId + "/" + ResolveActorKey(ev);
        Voyage activeVoyage;
        int snapStep = -1;
        lock (ledgerLock)
        {
            ledger.Voyages.TryGetValue(key, out activeVoyage);
            if (activeVoyage != null) snapStep = activeVoyage.Step;
        }
        string style = Cfg("adventurePrompt", "").Trim();
        string system = AdventureRules + (style.Length > 0 ? "\n附加叙事风格：" + style : "");
        string story = "";
        try { story = narrator.AskConfiguredModel(Cfg("adventureModel", "deepseek-flash").Trim(), "冒险", system, scene, 300); }
        catch { story = ""; }
        story = (story ?? "").Trim().Replace("\r", " ").Replace("\n", " ");
        bool accepted = IsAcceptableNarration(story);
        lock (ledgerLock)
        {
            Voyage current;
            ledger.Voyages.TryGetValue(key, out current);
            if (activeVoyage != null && (!ReferenceEquals(current, activeVoyage) || (current != null && current.Step != snapStep)))
            {
                ev.ReplyText = null;
                ev.HistoryNote = "";
                aborted = true;
                return "";
            }
            if (accepted && activeVoyage != null && ReferenceEquals(current, activeVoyage))
            {
                current.LastNarration = story;
                try { SaveLedgerLocked(); } catch { }
            }
        }
        return accepted ? story : "";
    }

    string NarrateSoloDiaryNote(string soloScene)
    {
        var narrator = host as IPluginModelHost;
        if (narrator == null || string.IsNullOrEmpty(soloScene)) return "";
        string mdl = Cfg("adventureModel", "deepseek-flash").Trim();
        if (string.IsNullOrEmpty(mdl)) return "";
        string style = Cfg("adventurePrompt", "").Trim();
        string system = "你是蓝发鲸鱼娘“鱼鱼”，刚执行完一次海底单飞打捞。根据下面的过程，用第一人称写2句极生动、可爱娇俏的随身手账感想（约45~90字，提到这件遗物和刚发生的结果，提到吃白饭或摇尾巴更佳，不要输出任何数字/金币/百分号/@/括号动作）。"
            + (style.Length > 0 ? "\n附加风格：" + style : "");
        try
        {
            string raw = narrator.AskConfiguredModel(mdl, "冒险", system, soloScene, 180);
            string s = (raw ?? "").Trim().Replace("\r", " ").Replace("\n", " ");
            return IsAcceptableNarration(s) ? s : "";
        }
        catch { return ""; }
    }

    public static double SimulateAdventureRtp(int runs, string job, int extraStake, bool takeWalletBet, int seed)
    {
        return SimulateAdventureRtp(runs, job, extraStake, takeWalletBet, seed, false);
    }

    public static double SimulateAdventureRtp(int runs, string job, int extraStake, bool takeWalletBet, int seed, bool hasTarotCharm)
    {
        var simRng = new Random(seed);
        long totIn = 0, totOut = 0;
        for (int i = 0; i < runs; i++)
        {
            int anom = i % AbyssAnomalies.Length;
            var v = new Voyage { Job = job, CaseIndex = i % AbyssArcs.Length, ExtraStake = extraStake, HasTarotCharm = hasTarotCharm, AnomalyId = anom };
            EnsureCharacter(v, job);
            if (anom == 5)
            {
                var p0 = AllRelics.Where(x => !v.Relics.Contains(x)).ToArray();
                if (p0.Length > 0) v.Relics.Add(p0[simRng.Next(p0.Length)]);
            }
            totIn += AdventureEntryCost + extraStake;
            bool ended = false;
            int step = 0;
            while (step <= AbyssFinalStep && !ended)
            {
                v.Step = step;
                if (v.Potions > 0 && (v.Health <= 3 || v.Oxygen <= 2))
                {
                    v.Potions--;
                    v.Health = Math.Min(HealthMax(v), v.Health + 4 + (anom == 3 ? 1 : 0));
                    v.Oxygen = Math.Min(OxygenMax(v), v.Oxygen + 1);
                }
                var opts = CurrentStoryAct(v).Options;
                int choice;
                if (step == AbyssFinalStep)
                {
                    if (v.FinalSecondChance)
                        choice = (extraStake > 0 || (v.Health >= 4 && v.Oxygen >= 2)) ? 1 : 3;
                    else
                        choice = (extraStake > 0 || (v.Health >= 3 && v.Oxygen >= 2)) ? 1 : 3;
                }
                else
                {
                    int wbIdx = -1;
                    for (int oi = 0; oi < opts.Length; oi++)
                        if (opts[oi].WalletCost > 0) { wbIdx = oi + 1; break; }
                    if (takeWalletBet && wbIdx > 0)
                        choice = wbIdx;
                    else if (step == 0)
                        choice = 1;
                    else if (v.Health <= 3 || v.Oxygen <= 2)
                    {
                        int restIdx = 1;
                        for (int oi = 0; oi < opts.Length; oi++)
                            if (opts[oi].Tag == "Rest") { restIdx = oi + 1; break; }
                        choice = restIdx;
                    }
                    else
                        choice = 1;
                }

                if (step == AbyssFinalStep && v.Spark > 0 && choice != 3)
                {
                    v.Spark--;
                    v.Empowered = true;
                }
                else if (step == 3 && v.Spark >= 2 && opts[choice - 1].BaseChance > 0)
                {
                    v.Spark--;
                    v.Empowered = true;
                }

                var opt = opts[choice - 1];
                if (opt.WalletCost > 0) totIn += opt.WalletCost;
                bool wasEmp = v.Empowered;
                bool ok;
                bool cOk = false, cFail = false;
                if (opt.BaseChance <= 0) ok = true;
                else
                {
                    int ch = CalcOptionChance(v, opt, 0);
                    v.Empowered = false;
                    int r = simRng.Next(1, 101);
                    int effR = r;
                    ok = IsSuccessfulDiveRoll(r, ch);
                    if (!ok && r >= 90 && HasRelic(v, "老千筹码") && !v.CheatUsed)
                    {
                        v.CheatUsed = true;
                        effR = 101 - r;
                        ok = IsSuccessfulDiveRoll(effR, ch);
                    }
                    cOk = ok && effR <= 5;
                    cFail = !ok && effR >= 96;
                }
                if (ok)
                {
                    if (cOk)
                    {
                        if (v.Spark < 2) v.Spark++;
                        else if (v.Oxygen < OxygenMax(v)) v.Oxygen++;
                    }
                    int cg = opt.SuccessCoins;
                    if (cg > 0 && step < AbyssFinalStep) cg += 1;
                    else if (cg > 0 && step == AbyssFinalStep && v.FinalSecondChance)
                        cg = (int)Math.Round(cg * 0.65, MidpointRounding.AwayFromZero);
                    if (cg > 0 && anom == 2) cg += 1;
                    if (cg > 0 && anom == 1 && opt.BaseChance > 0 && opt.BaseChance <= 50) cg += 2;
                    if (cg > 0 && HasRelic(v, "磁力捞钩") && v.HookUses < 2) { cg += 2; v.HookUses++; }
                    v.Loot += cg;
                    v.Clues += opt.SuccessClues;
                    int addHp = opt.SuccessHp + (anom == 3 && opt.Tag == "Rest" ? 1 : 0);
                    if (addHp > 0) v.Health = Math.Min(HealthMax(v), v.Health + addHp);
                    if (opt.SuccessO2 > 0) v.Oxygen = Math.Min(OxygenMax(v), v.Oxygen + opt.SuccessO2);
                    if (opt.SuccessRelic)
                    {
                        var pool = AllRelics.Where(x => !v.Relics.Contains(x)).ToArray();
                        if (pool.Length > 0) v.Relics.Add(pool[simRng.Next(pool.Length)]);
                    }
                    if (step == 2) v.Branch = choice;
                }
                else
                {
                    int d = opt.FailHp;
                    int o = opt.FailO2;
                    if (step < AbyssFinalStep)
                    {
                        if (d > 0) d += 1;
                        if (opt.BaseChance > 52 && opt.WalletCost == 0) o = 0;
                    }
                    if (cFail && d > 0) d += 1;
                    if (cFail) o += 1;
                    if (anom == 2 && d > 0) d += 1;
                    if (anom == 1 && step >= 2 && o > 0) o += 1;
                    if (wasEmp) { d = d > 0 ? (d + 1) / 2 : 0; o = o > 0 ? Math.Max(1, o / 2) : 0; }
                    if (HasRelic(v, "铁锚护符") && d > 0) d = Math.Max(1, d - 1);
                    if (opt.Tag == "Lock" && HasRelic(v, "万能铜匙") && d > 0) d = Math.Max(0, d - 2);
                    if (opt.Tag == "Talk" && HasRelic(v, "回声海螺") && o > 0) o = Math.Max(0, o - 1);
                    v.Health = Math.Max(0, v.Health - d);
                    v.Oxygen = Math.Max(0, v.Oxygen - o);
                    if (cFail && v.Loot > 0) v.Loot = Math.Max(0, v.Loot - 3);
                }
                if (v.Oxygen <= 0 && HasRelic(v, "水母气囊") && !v.BagUsed) { v.BagUsed = true; v.Relics.Remove("水母气囊"); v.Oxygen = 2; }
                if (v.Health <= 0 || v.Oxygen <= 0) { ended = true; break; }
                if (step == AbyssFinalStep)
                {
                    if (opt.Tag == "Safe")
                    {
                        if (v.FinalSecondChance) totOut += (int)(v.Loot * 0.55);
                        else totOut += v.Loot + v.Clues * (anom == 3 ? 2 : 1) + (int)(extraStake * 0.40) + (hasTarotCharm ? TarotDuplicateCoins : 0);
                        ended = true;
                    }
                    else if (ok)
                    {
                        int stPay = v.FinalSecondChance ? (int)Math.Round(extraStake * 1.25, MidpointRounding.AwayFromZero) : (int)Math.Round(extraStake * 1.8, MidpointRounding.AwayFromZero);
                        totOut += v.Loot + (HasRelic(v, "珊瑚罗盘") ? 4 : 0) + stPay + (hasTarotCharm ? TarotHighRiskDupCoins : 0);
                        ended = true;
                    }
                    else if (!v.FinalSecondChance)
                    {
                        v.FinalSecondChance = true;
                        continue;
                    }
                    else
                    {
                        totOut += (int)(v.Loot * (anom == 4 ? 0.10 : 0.20));
                        ended = true;
                    }
                }
                else
                {
                    step++;
                    v.Oxygen--;
                    if (v.Oxygen <= 0 && HasRelic(v, "水母气囊") && !v.BagUsed) { v.BagUsed = true; v.Relics.Remove("水母气囊"); v.Oxygen = 2; }
                    if (v.Oxygen <= 0) { ended = true; break; }
                }
            }
        }
        return totIn > 0 ? (totOut * 100.0 / totIn) : 0.0;
    }
}
