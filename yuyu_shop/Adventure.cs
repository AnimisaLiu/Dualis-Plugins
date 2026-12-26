using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using DSPlugin;

public partial class YuyuShopPlugin
{
    const int AdventureEntryCost = 20;
    const int AdventureIdleMinutes = 20;
    const int AdventureMinExtraStake = 10;
    const int AdventureMaxExtraStake = 40;
    const int AdventureQuickStake = 15;
    const string CampaignName = "深海秘航";

    const string AdventureRules = "你是鱼鱼（蓝发蓝眼、长着白色鳍状耳朵和粗壮蓝色鲸鱼尾巴、最爱吃白米饭的傲娇元气鲸鱼娘），正作为深海跑团主持人兼搭档带群友体验《深海秘航》。"
        + "请严格基于给出的「刚刚发生的真实结果」与「眼前衔接的场景与人物」，写出3~4句画面感极强、紧凑沉浸的中文口语叙事（约80~180字），先演活刚才的成败瞬间，再自然带出眼前房间氛围与压迫感，并带一句鱼鱼灵动的搭话或吐槽。"
        + "绝对禁止：每回合开头套模板写（甩了甩蓝尾巴/鳍耳抖了抖）之类的括号动作、擅自捏造场景里不存在的道具或怪物、篡改胜负结果，或输出任何血量、体力、氧气、灵光、金币数、百分比、骰子点数、第几幕/层、HP、DC、O2或@。";

    const string FreeformJudgeRules = "你是深海跑团DM规则裁判，只根据当前剧本场景、已有线索/遗物、本局已用自由行动与玩家自由行动创意返回严格单行JSON："
        + "{\"tag\":\"Scout|Lock|Talk|Force|Gamble|Safe\",\"tier\":\"bad|easy|normal|hard\",\"clever\":0,\"brief\":\"不超过24字动作概括\"}。"
        + "tag分类：Scout(侦查搜刮/观察)、Lock(撬锁/机关/潜行拆解)、Talk(交涉/嘴炮/演戏/套话)、Force(强行破门/硬抢/硬扛)、Gamble(赌运气/博弈)、Safe(仅限明确要撤离/收手退避)。"
        + "tier难度：bad(敷衍糊弄/纯装死躺平摆烂/原地发呆/重复老套路/不合理开挂无敌)、easy(合理保守试探)、normal(常规有风险)、hard(高危大胆)。"
        + "clever为-18~8整数：紧扣当前场景道具或线索的妙招给5~8；正常可行给1~4；敷衍糊弄/纯装死躺平/反复用同一招/不合常理给-18~-10。"
        + "绝对不输出金币数或额外字段，只输出一行JSON。";

    static readonly string[] AllRelics = new string[]
    {
        "磁力捞钩", "水母气囊", "回声海螺", "潮汐提灯",
        "万能铜匙", "铁锚护符", "老千筹码", "珊瑚罗盘"
    };

    static string RelicEffectDesc(string name)
    {
        switch (name)
        {
            case "磁力捞钩": return "前两次成功摸宝各额外 +2 币";
            case "水母气囊": return "单局限一次：氧气归零瞬间破壳续命 2 氧";
            case "回声海螺": return "交涉/对话判定 +7%，失手减免 1 点耗氧";
            case "潮汐提灯": return "侦查/撬锁判定 +7%";
            case "万能铜匙": return "撬锁/机关判定 +10%，失手减免 2 点扣体";
            case "铁锚护符": return "失手扣体减 1（至少扣 1）；体力≤3 免疫【力竭】且全判定 +10%";
            case "老千筹码": return "单局限一次：掷出 90+ 失手时自动翻面重判";
            case "珊瑚罗盘": return "终幕高危路线成功通关时额外 +4 币";
            case "星穹护符": return "塔罗满牌共鸣：氧气上限 +1（开局满氧 +1）";
            default: return "";
        }
    }

    static string TagDisplayName(string tag)
    {
        switch (tag)
        {
            case "Scout": return "侦查";
            case "Lock": return "撬锁";
            case "Talk": return "交涉";
            case "Force": return "强攻";
            case "Gamble": return "博弈";
            case "WalletBet": return "博大";
            case "Rest": return "休整";
            case "Safe": return "稳退";
            case "Free": return "潜行";
            default: return "应变";
        }
    }

    static bool HasJobBoost(Voyage v, EventOption opt)
    {
        if (v == null || opt == null || opt.BaseChance <= 0) return false;
        if (v.Job == "寻宝猎人" && (opt.Tag == "Scout" || opt.Tag == "Gamble" || opt.Tag == "WalletBet")) return true;
        if (v.Job == "机械潜师" && (opt.Tag == "Force" || opt.Tag == "Lock")) return true;
        if (v.Job == "秘语学者" && (opt.Tag == "Talk" || opt.Tag == "Scout")) return true;
        return false;
    }

    static string CompactRelicEffect(string name)
    {
        switch (name)
        {
            case "磁力捞钩": return "前2次摸宝+2币";
            case "水母气囊": return "归零续2氧1次";
            case "回声海螺": return "交涉+7%且省1氧";
            case "潮汐提灯": return "侦查撬锁+7%";
            case "万能铜匙": return "撬锁+10%且伤-2";
            case "铁锚护符": return "伤-1|体≤3免力竭+10%";
            case "老千筹码": return "90+失手翻面1次";
            case "珊瑚罗盘": return "终局胜+4币";
            case "星穹护符": return "氧气上限+1";
            default: return "";
        }
    }

    static string CompactRelicsWithDesc(Voyage v)
    {
        if (v == null || v.Relics == null || v.Relics.Count == 0) return "无";
        var parts = new List<string>();
        for (int i = 0; i < v.Relics.Count; i++)
        {
            string r = v.Relics[i];
            string eff = CompactRelicEffect(r);
            bool used = (r == "水母气囊" && v.BagUsed) || (r == "老千筹码" && v.CheatUsed);
            string tag = used ? "(已用)" : "";
            parts.Add(string.IsNullOrEmpty(eff) ? ("【" + r + tag + "】") : ("【" + r + tag + "】" + eff));
        }
        return string.Join(" ｜ ", parts.ToArray());
    }

    static string InvestigatorJob(string raw)
    {
        string job = (raw ?? "").Trim();
        switch (job)
        {
            case "寻宝猎人":
            case "猎人":
            case "领航员":
            case "游侠":
                return "寻宝猎人";
            case "机械潜师":
            case "潜师":
            case "潜水员":
            case "卫士":
                return "机械潜师";
            case "秘语学者":
            case "学者":
            case "调查员":
            case "术士":
                return "秘语学者";
            default:
                return "";
        }
    }

    static int HealthMax(Voyage v)
    {
        return v.Job == "秘语学者" ? 7 : 8;
    }

    static int OxygenMax(Voyage v)
    {
        return (v.Job == "机械潜师" ? 7 : 6) + (v.HasTarotCharm ? 1 : 0);
    }

    static bool HasRelic(Voyage v, string name)
    {
        return v != null && v.Relics != null && v.Relics.Contains(name);
    }

    static void AddRelicIfMissing(Voyage v, string name)
    {
        if (v.Relics == null) v.Relics = new List<string>();
        if (!v.Relics.Contains(name)) v.Relics.Add(name);
    }

    static void EnsureCharacter(Voyage voyage, string defaultJob)
    {
        if (voyage.Relics == null) voyage.Relics = new List<string>();
        if (voyage.StoryLog == null) voyage.StoryLog = new List<string>();
        if (voyage.Evidence == null) voyage.Evidence = new List<string>();
        if (voyage.FreeformLog == null) voyage.FreeformLog = new List<string>();
        if (voyage.CheeredBy == null) voyage.CheeredBy = new List<string>();
        if (voyage.RulesVersion >= AbyssRulesVersion)
        {
            voyage.CaseIndex = Math.Abs(voyage.CaseIndex) % AbyssArcs.Length;
            return;
        }

        string mapped = InvestigatorJob(voyage.Job);
        if (mapped.Length == 0) mapped = InvestigatorJob(defaultJob);
        if (mapped.Length == 0) mapped = "寻宝猎人";
        voyage.Job = mapped;

        if (voyage.RulesVersion > 0)
        {
            int bonusCap = voyage.RulesVersion == 6 ? 1 : 0;
            voyage.Health = Math.Max(1, Math.Min(HealthMax(voyage), (voyage.Health > 0 ? voyage.Health + bonusCap : HealthMax(voyage))));
            int prevO2 = voyage.Oxygen > 0 ? voyage.Oxygen : voyage.Sanity;
            voyage.Oxygen = Math.Max(2, Math.Min(OxygenMax(voyage), (prevO2 > 0 ? prevO2 + bonusCap : OxygenMax(voyage))));
            voyage.Spark = Math.Max(1, Math.Min(2, voyage.Spark));
            voyage.Potions = Math.Max(1, Math.Min(2, voyage.Potions));
            voyage.Step = Math.Max(0, Math.Min(AbyssFinalStep, voyage.Step));
            voyage.CaseIndex = Math.Abs(voyage.CaseIndex) % AbyssArcs.Length;
            if (voyage.Weapon == "折光灯" || voyage.Weapon == "珊瑚刃") AddRelicIfMissing(voyage, "潮汐提灯");
            else if (voyage.Weapon == "静音靴" || voyage.Weapon == "水银长枪") AddRelicIfMissing(voyage, "珊瑚罗盘");
            if (voyage.Armor == "潜水服" || voyage.Armor == "蟹壳盾") AddRelicIfMissing(voyage, "铁锚护符");
            if (voyage.Charm == "隔音耳塞") AddRelicIfMissing(voyage, "回声海螺");
            if (voyage.Relics.Count == 0) AddRelicIfMissing(voyage, DefaultRelicForJob(mapped));
        }
        else
        {
            voyage.Health = HealthMax(voyage);
            voyage.Oxygen = OxygenMax(voyage);
            voyage.Spark = (voyage.AnomalyId == 4) ? 2 : 1;
            voyage.Potions = 1;
            AddRelicIfMissing(voyage, DefaultRelicForJob(mapped));
            if (voyage.HasTarotCharm) AddRelicIfMissing(voyage, "星穹护符");
        }
        voyage.RulesVersion = AbyssRulesVersion;
        voyage.Sanity = voyage.Oxygen;
        voyage.AtCamp = false;
    }

    static string DefaultRelicForJob(string job)
    {
        if (job == "机械潜师") return "铁锚护符";
        if (job == "秘语学者") return "回声海螺";
        return "潮汐提灯";
    }

    string GrantRandomRelic(Voyage voyage)
    {
        if (voyage.Relics == null) voyage.Relics = new List<string>();
        var missing = new List<string>();
        for (int i = 0; i < AllRelics.Length; i++)
            if (!voyage.Relics.Contains(AllRelics[i]) && !(AllRelics[i] == "水母气囊" && voyage.BagUsed)) missing.Add(AllRelics[i]);
        if (missing.Count == 0)
        {
            voyage.Potions++;
            voyage.Loot += 4;
            return "遗物全齐，折现 +4币 & 饭团+1";
        }
        string got = missing[rng.Next(missing.Count)];
        voyage.Relics.Add(got);
        return "获得遗物【" + got + "】（" + RelicEffectDesc(got) + "）";
    }

    static string DescribeGear(Voyage v)
    {
        if (v.Relics == null || v.Relics.Count == 0) return "无";
        var sb = new StringBuilder();
        for (int i = 0; i < v.Relics.Count; i++)
        {
            if (i > 0) sb.Append("；");
            string r = v.Relics[i];
            bool used = (r == "水母气囊" && v.BagUsed) || (r == "老千筹码" && v.CheatUsed);
            sb.Append("【").Append(r).Append(used ? "(已用)" : "").Append("】").Append(RelicEffectDesc(r));
        }
        return sb.ToString();
    }

    static string CompactRelics(Voyage v)
    {
        if (v.Relics == null || v.Relics.Count == 0) return "无";
        return string.Join(" / ", v.Relics.ToArray());
    }

    static bool HasRelicBoost(Voyage v, EventOption opt)
    {
        if (v == null || opt == null || opt.BaseChance <= 0) return false;
        if ((opt.Tag == "Scout" || opt.Tag == "Lock") && HasRelic(v, "潮汐提灯")) return true;
        if (opt.Tag == "Talk" && HasRelic(v, "回声海螺")) return true;
        if (opt.Tag == "Lock" && HasRelic(v, "万能铜匙")) return true;
        if (v.Health <= 3 && HasRelic(v, "铁锚护符")) return true;
        return false;
    }

    static int CalcOptionChance(Voyage v, EventOption opt, int cleverBonus)
    {
        if (opt.RiskBadge == "彻底识破") return 15;
        if (opt.BaseChance <= 0) return 100;
        int c = opt.BaseChance;
        if (HasJobBoost(v, opt)) c += 6;

        if ((opt.Tag == "Scout" || opt.Tag == "Lock") && HasRelic(v, "潮汐提灯")) c += 7;
        if (opt.Tag == "Talk" && HasRelic(v, "回声海螺")) c += 7;
        if (opt.Tag == "Lock" && HasRelic(v, "万能铜匙")) c += 10;
        if (v.Health <= 3 && HasRelic(v, "铁锚护符")) c += 10;
        else if (v.Health <= 2) c -= 6;
        if (v.AnomalyId == 3 && (opt.Tag == "Force" || opt.Tag == "Lock")) c -= 5;
        if (v.AnomalyId == 5) c -= 4;
        if (v.Step >= 3 && v.Step < AbyssFinalStep && v.Clues >= 2 && (opt.Tag == "Scout" || opt.Tag == "Talk" || opt.Tag == "Lock")) c += 4;
        if (v.CheerBonus > 0) c += Math.Min(4, v.CheerBonus);
        if (v.StarSandActive) c += 10;
        c += Math.Max(-18, Math.Min(8, cleverBonus));

        int cap;
        if (v.Step >= AbyssFinalStep)
        {
            c += Math.Min(12, v.Clues * 4);
            if (opt.BranchMatch > 0 && v.Branch == opt.BranchMatch) c += 4;
            if (v.FinalSecondChance)
            {
                c -= 12;
                cap = 32;
                if (v.Empowered) { c += 10; cap = 36; }
                if (v.StarSandActive) cap += 5;
            }
            else
            {
                cap = 46;
                if (v.Empowered) { c += 10; cap = 52; }
                if (v.StarSandActive) cap += 5;
            }
        }
        else
        {
            cap = 75;
            if (v.Empowered) { c += 16; cap = 81; }
            if (v.StarSandActive) cap += 5;
        }
        return Math.Max(15, Math.Min(cap, c));
    }

    static bool IsSuccessfulDiveRoll(int roll, int chance) { return roll <= chance; }

    static void ClassifyOptionRisk(Voyage v, EventOption opt, out string riskTag, out string riskLevel)
    {
        if (opt.WalletCost > 0)
        {
            riskTag = "以小博大·掏" + opt.WalletCost + "币";
            riskLevel = "bet";
            return;
        }
        if (opt.BaseChance <= 0)
        {
            if (v.Step >= AbyssFinalStep && v.FinalSecondChance && opt.Tag == "Safe")
                riskTag = "必成·带伤撤离(保55%)";
            else
                riskTag = opt.Tag == "Safe" ? "必成·稳退" : (opt.Tag == "Rest" ? "必成·休整" : "必成·稳行");
            riskLevel = "safe";
            return;
        }
        if (v.Step >= AbyssFinalStep)
        {
            if (v.FinalSecondChance)
                riskTag = "绝境反扑·最后1次";
            else
                riskTag = string.IsNullOrEmpty(opt.RiskBadge) ? "终局绝险" : opt.RiskBadge;
            riskLevel = "extreme";
            return;
        }
        if (opt.BaseChance >= 60) { riskTag = "低危"; riskLevel = "low"; return; }
        if (opt.BaseChance > 50) { riskTag = "中危"; riskLevel = "mid"; return; }
        riskTag = "高危";
        riskLevel = "high";
    }

    static string BuildOptionHintLine(Voyage v, EventOption opt)
    {
        var hints = new List<string>();
        hints.Add("[" + TagDisplayName(opt.Tag) + "]");
        if (v.Empowered && opt.BaseChance > 0) hints.Add("✨专注加护");
        if (v.StarSandActive && opt.BaseChance > 0) hints.Add("✦星砂加持");
        if (v.CheerBonus > 0 && opt.BaseChance > 0) hints.Add("📣助威士气");
        if (HasJobBoost(v, opt)) hints.Add("⚡职业专精");
        if (HasRelicBoost(v, opt)) hints.Add("✦遗物感应");
        if (v.Step >= 3 && v.Step < AbyssFinalStep && v.Clues >= 2 && (opt.Tag == "Scout" || opt.Tag == "Talk" || opt.Tag == "Lock"))
            hints.Add("◆线索洞察");
        if (v.Step >= AbyssFinalStep && opt.BranchMatch > 0 && v.Branch == opt.BranchMatch)
            hints.Add("◆路线契合");
        if (opt.BaseChance > 0 && v.Health <= 2 && !HasRelic(v, "铁锚护符"))
            hints.Add("⚠力竭-6%");
        if (opt.SuccessClues > 0) hints.Add("◆可得线索");
        if (opt.SuccessHp > 0 || opt.SuccessO2 > 0) hints.Add("♥回血回氧");

        if (opt.WalletCost > 0)
            hints.Add("高回报｜失手不退本");
        else if (opt.BaseChance <= 0)
            hints.Add((v.Step >= AbyssFinalStep && v.FinalSecondChance && opt.Tag == "Safe")
                ? "保住55%战利品脱身｜契约归零·不抽塔罗"
                : (opt.Tag == "Safe" ? "保底带走战利品并抽塔罗" : "零风险稳定推进"));
        else if (v.Step >= AbyssFinalStep)
            hints.Add(v.FinalSecondChance
                ? ("最后机会：成则拿65%终局赏+契约1.25x+新塔罗｜再败仅保" + (v.AnomalyId == 4 ? "一成" : "两成"))
                : "终局大奖+新塔罗保底｜失手重伤若存活可残血二搏或带伤撤离");
        else if (opt.BaseChance > 52)
            hints.Add("失手扣体(不额外耗氧)");
        else if (opt.FailHp >= 3 || opt.FailO2 >= 2)
            hints.Add("失手重伤/多耗氧");
        else
            hints.Add("失手扣体耗氧");

        return string.Join(" · ", hints.ToArray());
    }

    static string FormatOptionLine(Voyage v, int num, EventOption opt)
    {
        string riskTag, riskLevel;
        ClassifyOptionRisk(v, opt, out riskTag, out riskLevel);
        var badges = new List<string>();
        badges.Add(TagDisplayName(opt.Tag));
        if (opt.SuccessRelic) badges.Add("★必掉遗物");
        if (v.Empowered && opt.BaseChance > 0) badges.Add("✨专注加护");
        if (HasJobBoost(v, opt)) badges.Add("⚡职业专精");
        if (HasRelicBoost(v, opt)) badges.Add("遗物感应");
        if (v.Step >= 3 && v.Step < AbyssFinalStep && v.Clues >= 2 && (opt.Tag == "Scout" || opt.Tag == "Talk" || opt.Tag == "Lock"))
            badges.Add("线索洞察");
        badges.Add(riskTag);
        return "▸ " + num + " " + opt.Label + " [" + string.Join(" · ", badges.ToArray()) + "]";
    }

    static readonly SoloGearDef[] SoloGears = new SoloGearDef[]
    {
        new SoloGearDef
        {
            Name = "轻装空潜",
            Aliases = new[] { "", "轻装", "轻装空潜", "默认", "空手" },
            Cost = 10,
            StyleTag = "轻装溜达 · 最高38币",
            FlavorDesc = "什么重家伙都不带，揣着小竹篓轻轻松松去浅滩礁石缝里摸几把。",
            ZoneName = "浅滩珊瑚礁群",
            RollCutoffs = new[] { 25, 70, 95, 100 },
            Rewards = new[] { 0, 8, 18, 38 },
            PrepLine = "鱼鱼咬着发绳把长发扎好，背上轻飘飘的小竹篓，光着尾巴哒哒踩上浅水栈桥噗通入海。",
            EncounterLine = "穿过晃眼的蓝绿色浅海日光柱，鱼鱼钻进涨潮冲出的碎贝壳巷子，顺着水母游过的痕迹翻找礁石夹层。",
            ClimaxEmpty = "刚摸到一只亮晶晶的海螺盖子，突然被一只暴躁大螃蟹挟住了尾巴尖！鱼鱼吓得扑腾着丢掉篓子一溜烟蹿回岸边。",
            ClimaxWin = "鱼鱼凭着灵活的小尾巴钻进窄石缝，顺利摸出几袋泡涨却还能换钱的旧港口零钱。",
            ClimaxBig = "退潮石窟深处竟卡着一只落单的镀银怀表小匣！鱼鱼两眼放光抱进竹篓，哼着小曲飘回海面。"
        },
        new SoloGearDef
        {
            Name = "磁力捞钩",
            Aliases = new[] { "磁力捞钩", "捞钩", "磁力" },
            Cost = 15,
            StyleTag = "稳健吸宝 · 最高43币",
            FlavorDesc = "拖着沉甸甸的强磁爪在泥沙沉船堆里来回扫荡，铁器宝藏逃不出掌心。",
            ZoneName = "铁锈沉船坟场",
            RollCutoffs = new[] { 12, 60, 94, 100 },
            Rewards = new[] { 0, 11, 21, 43 },
            PrepLine = "鱼鱼哼哧哼哧把沉甸甸的【磁力捞钩】系在腰带扣上，试着甩了两圈链条，溅起一片大水花后扎进暗蓝海水。",
            EncounterLine = "在倾斜半埋的旧商船龙骨附近，鱼鱼像遛小狗一样甩着磁力捞钩贴沙扫过，链条在静谧海底发出叮当脆响。",
            ClimaxEmpty = "磁钩吸住了一块看起来像宝箱的铁坨……用力一拽才发现是百吨锈铁锚！鱼鱼生怕被拖下去，只好忍痛松钩空手逃命。",
            ClimaxWin = "磁钩咔哒吸住几串铜钥匙与防水小铁盒，鱼鱼掂了掂重量，美滋滋地拴在腰后带回海面。",
            ClimaxBig = "咔嚓一声脆响！强磁爪正正吸住泥底一只封蜡航海铁罐，晃一晃里面哗啦作响全是足色金银扣。"
        },
        new SoloGearDef
        {
            Name = "水母气囊",
            Aliases = new[] { "水母气囊", "气囊", "水母" },
            Cost = 15,
            StyleTag = "超稳护航 · 最高40币",
            FlavorDesc = "揣着柔光微颤的水母气囊护体，就算乱流突然炸开也能从容换气。",
            ZoneName = "荧光水母长廊",
            RollCutoffs = new[] { 10, 60, 95, 100 },
            Rewards = new[] { 0, 12, 20, 40 },
            PrepLine = "鱼鱼怀里紧紧搂着粉蓝发光的【水母气囊】，感觉软乎乎像抱了只大果冻，信心满满地滑进微光海流。",
            EncounterLine = "四周漂浮着成群慢悠悠的灯笼水母，鱼鱼借着气囊的浮力和微弱柔光钻进海底火山气泡带摸索。",
            ClimaxEmpty = "冷不防一股地热乱流贴脸吹来，气囊噗嗤提前鼓成大气球，像放烟花一样把鱼鱼直接弹飞回水面。",
            ClimaxWin = "遇到急流时气囊及时送出一口清凉活氧，鱼鱼稳住尾巴从容在岩架上拣回一兜值钱海矿晶。",
            ClimaxBig = "有气囊护着换气，鱼鱼一直游到乱流正眼下方，轻松摘走那簇平时根本不敢靠近的夜光珊瑚。"
        },
        new SoloGearDef
        {
            Name = "回声海螺",
            Aliases = new[] { "回声海螺", "海螺", "回声" },
            Cost = 20,
            StyleTag = "听潮寻宝 · 最高84币",
            FlavorDesc = "贴在鳍耳边倾听深海回响，从潮汐歌谣和海怪低语里套出宝库方位。",
            ZoneName = "回音钟乳海底",
            RollCutoffs = new[] { 20, 60, 95, 100 },
            Rewards = new[] { 0, 15, 28, 84 },
            PrepLine = "鱼鱼把会自己哼唱的【回声海螺】小心地扣在左侧白色鳍耳上，晃晃大尾巴潜入深邃的水下溶洞。",
            EncounterLine = "洞穴水声层层叠叠回荡，海螺里传来老旧的渔夫歌谣，鱼鱼捂住嘴顺着共鸣最强的水道悄悄摸过去。",
            ClimaxEmpty = "海螺突然把鱼鱼肚子饿咕噜叫的声音放大了十倍回响出去，吓醒洞底守财海鳗，鱼鱼抱着海螺光速开溜。",
            ClimaxWin = "顺着海螺辨出的清脆敲击声，鱼鱼在回音壁夹缝里摸到几卷密封良好的声呐航图与旧钱袋。",
            ClimaxBig = "海螺与溶洞尽头的古老钟磬共振出一串密码旋律，隐蔽暗格应声滑开，满满一兜银辉贝币映入眼帘！"
        },
        new SoloGearDef
        {
            Name = "潮汐提灯",
            Aliases = new[] { "潮汐提灯", "提灯", "灯" },
            Cost = 20,
            StyleTag = "稳健探照 · 最高64币",
            FlavorDesc = "幽蓝冷火照亮伸手不见五指的黑泥海沟，不放过任何一处暗格反光。",
            ZoneName = "沉没灯塔暗巷",
            RollCutoffs = new[] { 15, 60, 95, 100 },
            Rewards = new[] { 0, 14, 30, 64 },
            PrepLine = "鱼鱼挑起缀着海藻流苏的【潮汐提灯】，幽蓝火苗映得蓝眼睛亮晶晶的，尾巴一甩钻进了无光海巷。",
            EncounterLine = "提灯冷光扫过倒塌的塔楼雕花窗棂，惊散几条透明幽灵小鱼，照出石阶底下若隐若现的金属反光。",
            ClimaxEmpty = "灯火太亮反而引来一群专啃发光物的灯笼小鱼围观，鱼鱼被蹭得痒酥酥慌乱捂灯撤退，战利品全撒了。",
            ClimaxWin = "提灯细光精准照出三块松动的砖缝，鱼鱼一根手指抠开砖块，掏出油布包得严严实实的补贴金币。",
            ClimaxBig = "灯芯忽然跃成金色！光束直射向废墟塔尖暗格，鱼鱼踩着石柱一跃而上，整把抱走失落灯塔长的金徽宝盒。"
        },
        new SoloGearDef
        {
            Name = "铁锚护符",
            Aliases = new[] { "铁锚护符", "铁锚", "护符" },
            Cost = 25,
            StyleTag = "硬闯暗流 · 最高70币",
            FlavorDesc = "沉稳厚重的玄铁小锚压住身形，专挑别人站都站不住的激流禁区冲。",
            ZoneName = "黑潮涡流断崖",
            RollCutoffs = new[] { 25, 60, 90, 100 },
            Rewards = new[] { 0, 18, 39, 70 },
            PrepLine = "鱼鱼把冰凉厚实的【铁锚护符】挂在胸口，拍拍肚子给自己打完气，一头扎进翻涌的暗黑涡流边缘。",
            EncounterLine = "断崖水流猛得像刮台风，小鱼裙摆被吹得啪啪响，护符沉稳的微光帮鱼鱼死死钉在礁石壁上横移前进。",
            ClimaxEmpty = "半途迎面撞上一波横冲直撞的暗潮滚石，护符替鱼鱼硬扛了闷响保住平安，只是背篓早就散在激流里了。",
            ClimaxWin = "护符镇住翻滚的水压，鱼鱼稳稳从急流石台缝隙里抠出两捆被绳索卡住多年的沉船银锭。",
            ClimaxBig = "鱼鱼贴着崖壁一直冲进涡流暴风眼中心！护符发出低沉嗡鸣逼退暗涌，稳稳捧出完整无缺的皇家航海仪表箱！"
        },
        new SoloGearDef
        {
            Name = "万能铜匙",
            Aliases = new[] { "万能铜匙", "铜匙", "钥匙" },
            Cost = 30,
            StyleTag = "开舱撬锁 · 最高100币",
            FlavorDesc = "摸锁如摸鱼的神奇黄铜密钥，专挑上了重锁的船长金库与密码暗柜下手。",
            ZoneName = "禁闭船长密舱群",
            RollCutoffs = new[] { 35, 60, 85, 95, 100 },
            Rewards = new[] { 0, 20, 48, 80, 100 },
            PrepLine = "鱼鱼把叮当轻响的【万能铜匙】串在手腕上，眯起蓝眼睛露出“今天必须开个大箱子”的自信笑容潜入船骸区。",
            EncounterLine = "顺着倾斜船廊一路摸到上锁严密的红木船长室，铜匙刚凑近锁孔就自己微微震动着找准了弹簧咬合位。",
            ClimaxEmpty = "啪哒一声，居然是最晦气的老式机关防盗锁！锁没拧开反而喷出一大团乌贼墨雾，呛得鱼鱼挥着尾巴灰溜溜窜回海面。",
            ClimaxWin = "咔哒轻响开开第一只侧柜，鱼鱼翻出几排保存尚可的船员俸禄袋与黄铜算盘珠。",
            ClimaxBig = "铜匙连续弹开三道暗锁，保险铁门缓缓掀起！鱼鱼看着整叠密封的金色船票与镀金仪，开心得原地转了个圈！"
        },
        new SoloGearDef
        {
            Name = "珊瑚罗盘",
            Aliases = new[] { "珊瑚罗盘", "罗盘", "珊瑚" },
            Cost = 35,
            StyleTag = "深渊寻珍 · 最高200币",
            FlavorDesc = "指尖永远指向稀有宝脉的血珊瑚罗盘，敢不敢跟它去海沟最深处搏一波？",
            ZoneName = "星陨深渊海沟",
            RollCutoffs = new[] { 45, 65, 85, 95, 100 },
            Rewards = new[] { 0, 20, 55, 100, 200 },
            PrepLine = "鱼鱼双手捧起指尖泛着微红星芒的【珊瑚罗盘】，看清指针死死压向墨色海沟底部后，深吸一口气径直往下俯冲。",
            EncounterLine = "越往下越安静冷冽，只有罗盘针尖持续在黑水里画着淡淡的红线，引导鱼鱼绕过沉睡巨兽直抵古老海床祭坛。",
            ClimaxEmpty = "刚摸到海沟祭坛边缘，罗盘突然被深渊地磁搅得疯狂打转！鱼鱼不敢贪恋，赶紧收起罗盘顺着气泡柱飞快上浮。",
            ClimaxWin = "罗盘指针在黑沙前骤然停下，鱼鱼拨开淤泥挖出一只镶满碎珊瑚的古港钱匣。",
            ClimaxBig = "赤红指针直指千年星陨沉匣正心！鱼鱼抱起沉甸甸的大宝箱冲出海面那一刻，只觉得今晚白米饭能直接吃三碗！！"
        },
        new SoloGearDef
        {
            Name = "老千筹码",
            Aliases = new[] { "老千筹码", "老千", "筹码" },
            Cost = 40,
            StyleTag = "豪赌翻盘 · 最高280币",
            FlavorDesc = "一面印笑脸一面印白骨的深渊赌徒筹码，要么空手而归，要么把海沟赌桌掀翻！",
            ZoneName = "沉船黑市赌坊",
            RollCutoffs = new[] { 48, 63, 83, 95, 100 },
            Rewards = new[] { 0, 20, 55, 100, 280 },
            PrepLine = "鱼鱼指尖咔哒转着两枚【老千筹码】，尾巴尖不安分地甩出小旋涡，坏笑着一头扎进霓虹海葵映亮的水下黑市。",
            EncounterLine = "黑市老章鱼荷官正守着沉金赌台，鱼鱼拍上筹码坐上高脚贝壳凳，眯起眼睛在幽蓝水光里翻开最刺激的深海牌局。",
            ClimaxEmpty = "章鱼荷官八条腕足同时按住牌盒：这次连老千筹码的机关都被看穿啦！鱼鱼吐吐舌头趁章鱼没发火一个猛子溜回水上。",
            ClimaxWin = "眼看点数差点翻车，鱼鱼指尖暗劲一抖用老千筹码悄无声息偷换底牌，稳稳赢回一袋筹码兑换券才大摇大摆游走。",
            ClimaxBig = "★ 绝境翻面大顺！！老千筹码在聚光灯下划出金弧，底牌翻成满分绝杀！整个黑市水底炸开一片惊呼，鱼鱼扛着沉金皇家赔付大袋凯旋而归！！"
        }
    };

}
