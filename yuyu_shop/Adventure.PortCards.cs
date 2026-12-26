using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using DSPlugin;

public partial class YuyuShopPlugin
{
    static string AdventureHelp(string prefix)
    {
        return AdventureHelp(prefix, 5);
    }

    static string AdventureHelp(string prefix, int dailyLimit)
    {
        return "【" + CampaignName + " · 星座跑团指南 & 指令大全】\n"
            + AdventureEntryCost + " 币开局（每日限 " + dailyLimit + " 局），8 大主题 × 6 幕剧本 + 随机 6 种深海异象。\n"
            + "三大职业：寻宝猎人（体8/氧6 · 擅侦查博弈 · 潮汐提灯）、机械潜师（体8/氧7 · 擅撬锁强攻 · 铁锚护符）、秘语学者（体7/氧6 · 擅交涉洞察 · 回声海螺）。\n"
            + "初航建议：" + prefix + "冒险 机械潜师，先不买补给、不加码。体力≤3或氧气≤2时优先用自带饭团，缺氧选休整，灵光留给终幕险境。\n"
            + "双条资源：体力扛失手负伤（体力≤2触发【⚠力竭 -6%】，归零遇险）；氧气每下潜固定 -1（仅高危/博大/第6幕/大失败额外扣氧，归零窒息）。\n"
            + "全套指令：\n"
            + "· 局外：" + prefix + "冒险 [职业]｜" + prefix + "购买 氧气瓶(8币)/星砂(8币)/饭团(7币)｜" + prefix + "行囊｜" + prefix + "牌面｜" + prefix + "战绩｜" + prefix + "助威（围观送+4%士气）\n"
            + "· 局内：1~3 选行动（支持「行动xxx」「试试xxx」「>xxx」自由破局）｜4 吃饭团(+4体+1氧)｜5 灵光加护｜6/「加注 10~40」（仅前两幕，险胜返1.8x）｜7 氧气瓶(+2氧)｜8 幸运星砂(+10%)｜0/「撤离」/「结束游戏」｜" + prefix + "状态 / " + prefix + "装备\n"
            + "结算：普通撤离或超时带回袋中财宝、退四成加码，不退门票。限额中断在绝境前退全部加码，无额外补贴；一旦进入终局绝境，撤离、超时、限额都只保55%财宝，不退加码。\n"
            + "判定与机制：d100 掷出 1~5【✦大成功】(灵光+1或回1氧)，96~100【💥大失败】；第 4~5 幕 ≥2 线索获【◆线索洞察】+4%；第 6 幕高危失手若血氧存活，可触发【🔥终局绝境】残血二搏 1 次（成则契约1.25x+65%终局赏+新塔罗）或带伤撤离保 55% 财宝；敷衍摆烂或复读老招会被降率清零收益。\n"
            + "八大遗物：磁力捞钩（前2次摸宝+2币）、水母气囊（归零续2氧）、回声海螺（交涉+7%省1氧）、潮汐提灯（侦查撬锁+7%）、万能铜匙（撬锁+10%伤-2）、铁锚护符（伤-1且体≤3免力竭+10%）、老千筹码（90+失手翻面）、珊瑚罗盘（终局胜+4币）。\n"
            + "星穹塔罗：打通第 6 幕高危路线【保底点亮未收集塔罗】（集齐后重复折 +" + TarotHighRiskDupCoins + " 币）；稳妥收手随机抽 1 张（重复 +" + TarotDuplicateCoins + " 币）。集齐 8 张出海自动获赠【星穹护符】（氧气上限 +1，发 " + prefix + "牌面 查看）。";
    }

    static string DescribePort(Voyage voyage)
    {
        return DescribePortCore(voyage, null);
    }

    static string DescribePortCore(Voyage voyage, UserAccount account)
    {
        var arc = AbyssArcs[Math.Abs(voyage.CaseIndex) % AbyssArcs.Length];
        var act = CurrentStoryAct(voyage);
        var anom = CurrentAnomaly(voyage);

        var text = new StringBuilder();
        text.Append("── 《").Append(arc.Title).Append("》第 ").Append(voyage.Step + 1).Append('/').Append(AbyssFinalStep + 1).Append(" 幕 · ").Append(act.Title).AppendLine(" ──");
        text.Append("本局异象：【").Append(anom.Name).Append("】（").Append(anom.ShortDesc).AppendLine("）");
        text.Append(voyage.Job)
            .Append("｜体 ").Append(voyage.Health).Append('/').Append(HealthMax(voyage))
            .Append(" · 氧 ").Append(voyage.Oxygen).Append('/').Append(OxygenMax(voyage))
            .Append(" · 灵光 ").Append(voyage.Spark)
            .Append(" · 饭团 ").Append(voyage.Potions)
            .Append("｜袋中 ").Append(voyage.Loot).Append("币");
        if (voyage.ExtraStake > 0) text.Append(" · 加码 ").Append(voyage.ExtraStake).Append("币");
        if (voyage.Health <= 3 && HasRelic(voyage, "铁锚护符")) text.Append(" · ⚓铁锚反击+10%");
        else if (voyage.Health <= 2) text.Append(" · ⚠力竭-6%");
        if (voyage.FinalSecondChance) text.Append(" · 🔥终局绝境(最后1次)");
        if (voyage.Empowered) text.Append(" · ✨专注加护");
        if (voyage.StarSandActive) text.Append(" · ✦幸运星砂");
        if (voyage.CheerBonus > 0) text.Append(" · 📣应援+" + voyage.CheerBonus + "%");
        text.AppendLine();
        if (voyage.Relics != null && voyage.Relics.Count > 0)
            text.AppendLine("遗物：" + CompactRelicsWithDesc(voyage));
        if (voyage.Evidence != null && voyage.Evidence.Count > 0)
        {
            int from = Math.Max(0, voyage.Evidence.Count - 2);
            text.AppendLine("线索：" + string.Join("；", voyage.Evidence.Skip(from).ToArray()));
        }
        if (voyage.Step == 0)
            text.AppendLine(arc.Opening);
        if (voyage.Step >= AbyssFinalStep && voyage.Branch >= 1 && voyage.Branch <= arc.MidNotes.Length)
            text.AppendLine(arc.MidNotes[voyage.Branch - 1]);
        text.AppendLine(act.Scene);
        for (int i = 0; i < act.Options.Length; i++)
            text.AppendLine(FormatOptionLine(voyage, i + 1, act.Options[i]));

        var footer = new List<string>();
        if (voyage.Potions > 0) footer.Add("4 吃秘制饭团");
        else if (account != null && !voyage.UsedShopRice && account.StockRiceBall > 0) footer.Add("4 吃行囊饭团(" + account.StockRiceBall + ")");
        if (voyage.Spark > 0 && !voyage.Empowered) footer.Add("5 耗灵光专注");
        int stakeRoom = AdventureMaxExtraStake - voyage.ExtraStake;
        if (voyage.Step <= 1 && stakeRoom >= AdventureMinExtraStake)
            footer.Add("6 掏钱包加码" + Math.Min(AdventureQuickStake, stakeRoom) + "币(或发 加注 10~" + stakeRoom + ")");
        if (account != null && !voyage.UsedShopO2 && account.StockO2 > 0)
            footer.Add("7 氧气瓶(" + account.StockO2 + ")");
        if (account != null && !voyage.UsedShopSand && !voyage.StarSandActive && account.StockStarSand > 0)
            footer.Add("8 星砂(" + account.StockStarSand + ")");
        if (voyage.Step >= 1 && voyage.Step <= AbyssFinalStep)
            footer.Add("0 见好就收撤离");
        if (footer.Count > 0)
            text.AppendLine("· " + string.Join("｜", footer.ToArray()));
        text.Append("回复数字直接抉择，或发「行动让鱼鱼装晕引开守卫」/「试试撒胡椒粉」自由破局。");
        return text.ToString();
    }

    static AdventureCardModel BuildAdventureCard(Voyage v, string playerName, string outcomeText, string outcomeKind,
        bool isFinished, string endingTitle, string endingBody, int unlockedTarotId, bool unlockedIsNew, bool unlockedCompleted)
    {
        return BuildAdventureCardCore(v, playerName, outcomeText, outcomeKind, isFinished, endingTitle, endingBody,
            unlockedTarotId, unlockedIsNew, unlockedCompleted, TarotDuplicateCoins, null);
    }

    static AdventureCardModel BuildAdventureCardCore(Voyage v, string playerName, string outcomeText, string outcomeKind,
        bool isFinished, string endingTitle, string endingBody, int unlockedTarotId, bool unlockedIsNew, bool unlockedCompleted,
        int unlockedDupCoins, UserAccount account)
    {
        var arc = AbyssArcs[Math.Abs(v.CaseIndex) % AbyssArcs.Length];
        var act = CurrentStoryAct(v);
        var anom = CurrentAnomaly(v);
        int clampedStep = Math.Max(0, Math.Min(AbyssFinalStep, v.Step));
        var model = new AdventureCardModel
        {
            ArcTitle = arc.Title,
            ActIndex = clampedStep,
            TotalActs = AbyssFinalStep + 1,
            ActTitle = act.Title,
            AnomalyName = anom.Name,
            AnomalyDesc = anom.ShortDesc,
            AnomalyAccent = anom.Accent,
            Job = v.Job,
            PlayerName = playerName ?? "",
            Health = Math.Max(0, v.Health),
            HealthMax = HealthMax(v),
            Oxygen = Math.Max(0, v.Oxygen),
            OxygenMax = OxygenMax(v),
            Spark = v.Spark,
            Potions = v.Potions,
            Loot = v.Loot,
            ExtraStake = v.ExtraStake,
            Empowered = v.Empowered,
            HasTarotCharm = v.HasTarotCharm,
            IsExhausted = (v.Health <= 2 && !HasRelic(v, "铁锚护符")),
            HasIronAnchorBoost = (v.Health <= 3 && HasRelic(v, "铁锚护符")),
            IsFinalSecondChance = v.FinalSecondChance,
            StarSandActive = v.StarSandActive,
            CheerBonus = v.CheerBonus,
            FreeformNote = v.LastFreeformNote ?? "",
            Relics = (v.Relics != null && v.Relics.Count > 0) ? CompactRelicsWithDesc(v) : "",
            Clues = (v.Evidence != null && v.Evidence.Count > 0) ? string.Join("；", v.Evidence.Skip(Math.Max(0, v.Evidence.Count - 2)).ToArray()) : "",
            OutcomeText = outcomeText ?? "",
            OutcomeKind = outcomeKind ?? "info",
            OpeningNote = (!isFinished && v.Step == 0) ? arc.Opening : "",
            BranchNote = (!isFinished && v.Step >= AbyssFinalStep && v.Branch >= 1 && v.Branch <= arc.MidNotes.Length) ? arc.MidNotes[v.Branch - 1] : "",
            SceneText = isFinished ? "" : act.Scene,
            IsFinished = isFinished,
            EndingTitle = endingTitle ?? "",
            EndingBody = endingBody ?? "",
            UnlockedTarotId = unlockedTarotId,
            UnlockedTarotIsNew = unlockedIsNew,
            UnlockedTarotCompletedSet = unlockedCompleted,
            UnlockedTarotDupCoins = unlockedDupCoins > 0 ? unlockedDupCoins : TarotDuplicateCoins,
            ThemeIndex = Math.Abs(v.CaseIndex) % TarotDeck.Length
        };
        if (!isFinished)
        {
            for (int i = 0; i < act.Options.Length; i++)
            {
                var opt = act.Options[i];
                string rTag, rLevel;
                ClassifyOptionRisk(v, opt, out rTag, out rLevel);
                string hLine = BuildOptionHintLine(v, opt);
                model.OptionLines.Add(Tuple.Create(i + 1, opt.Label, (opt.SuccessRelic ? "★必掉遗物 · " : "") + rTag));
                model.OptionCards.Add(new AdventureOptionCard
                {
                    Num = i + 1,
                    Label = opt.Label,
                    RiskTag = rTag,
                    RiskLevel = rLevel,
                    HintLine = hLine,
                    DropsRelic = opt.SuccessRelic
                });
            }
            var foot = new List<string>();
            if (v.Potions > 0)
            {
                foot.Add("4 吃秘制饭团");
                model.QuickActions.Add(new AdventureQuickAction
                {
                    Key = "4",
                    Title = "吃秘制饭团",
                    Effect = "+" + (4 + (v.AnomalyId == 3 ? 1 : 0)) + "体 +1氧 · 兜里剩" + v.Potions,
                    Theme = "rice"
                });
            }
            else if (account != null && !v.UsedShopRice && account.StockRiceBall > 0)
            {
                foot.Add("4 吃行囊饭团(" + account.StockRiceBall + ")");
                model.QuickActions.Add(new AdventureQuickAction
                {
                    Key = "4",
                    Title = "吃行囊饭团",
                    Effect = "+" + (4 + (v.AnomalyId == 3 ? 1 : 0)) + "体 +1氧 · 行囊剩" + account.StockRiceBall,
                    Theme = "rice"
                });
            }
            if (v.Spark > 0 && !v.Empowered)
            {
                foot.Add("5 耗灵光专注");
                model.QuickActions.Add(new AdventureQuickAction
                {
                    Key = "5",
                    Title = "耗灵光专注",
                    Effect = "下掷提权+失手半伤 · 剩" + v.Spark + "点",
                    Theme = "spark"
                });
            }
            int room = AdventureMaxExtraStake - v.ExtraStake;
            if (v.Step <= 1 && room >= AdventureMinExtraStake)
            {
                int qAmt = Math.Min(AdventureQuickStake, room);
                foot.Add("6 掏钱包加码" + qAmt + "币(或发加注10~" + room + ")");
                model.QuickActions.Add(new AdventureQuickAction
                {
                    Key = "6",
                    Title = "掏钱包加注",
                    Effect = "发6加" + qAmt + "币/「加注10~" + room + "」· 赢1.8x",
                    Theme = "stake"
                });
            }
            if (account != null && !v.UsedShopO2 && account.StockO2 > 0)
            {
                foot.Add("7 氧气瓶(" + account.StockO2 + ")");
                model.QuickActions.Add(new AdventureQuickAction
                {
                    Key = "7",
                    Title = "便携氧气瓶",
                    Effect = "瞬间 +2氧 · 行囊剩" + account.StockO2,
                    Theme = "o2"
                });
            }
            if (account != null && !v.UsedShopSand && !v.StarSandActive && account.StockStarSand > 0)
            {
                foot.Add("8 星砂(" + account.StockStarSand + ")");
                model.QuickActions.Add(new AdventureQuickAction
                {
                    Key = "8",
                    Title = "撒幸运星砂",
                    Effect = "下掷 +10% · 行囊剩" + account.StockStarSand,
                    Theme = "sand"
                });
            }
            if (v.Step >= 1 && v.Step <= AbyssFinalStep)
            {
                foot.Add(v.FinalSecondChance ? "0 带伤紧急撤离(保55%)" : "0 见好就收撤离");
                model.QuickActions.Add(new AdventureQuickAction
                {
                    Key = "0",
                    Title = v.FinalSecondChance ? "带伤紧急撤离" : "见好就收撤离",
                    Effect = v.FinalSecondChance ? "保住55%袋中战利品 · 契约归零" : "安全返航 · 带走袋中战利品",
                    Theme = "retreat"
                });
            }
            model.FooterHints = string.Join("  ·  ", foot.ToArray());
        }
        return model;
    }

}
