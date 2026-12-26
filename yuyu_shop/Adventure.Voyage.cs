using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using DSPlugin;

public partial class YuyuShopPlugin
{
    bool HandleVoyage(IncomingMessageEvent ev, string line, string prefix, out string scene, out DiceRollInfo diceInfo, out AdventureCardModel cardModel, out SoloDiaryModel soloDiary, out string soloScene)
    {
        scene = null;
        diceInfo = null;
        cardModel = null;
        soloDiary = null;
        soloScene = null;
        string command = line.Trim();
        if (ev.Directed) command = Regex.Replace(command, @"^(?:@\S+\s+)+", "").Trim();
        string jobCommand = prefix + "冒险";
        bool start = line == jobCommand || line.StartsWith(jobCommand + " ", StringComparison.Ordinal);
        if (line == prefix + "冒险规则")
        {
            ev.Handled = true;
            ev.MentionSender = true;
            ev.HistoryNote = ViewReceipt(ev, "对方查看了《深海秘航》玩法说明。");
            int dLim = CfgIntPos("adventureDailyLimit", 5);
            string fallback = AdventureHelp(prefix, dLim);
            if (CanSendCardImage(ev))
            {
                try
                {
                    byte[] card = RenderAdventureRulesCardPng(prefix, dLim);
                    if (SendCardBytes(ev, card, true)) { ev.ReplyText = null; return true; }
                }
                catch { }
            }
            ev.ReplyText = fallback;
            return true;
        }
        string actionCommand = prefix + "行动";
        bool explicitAction = line == actionCommand || line.StartsWith(actionCommand + " ", StringComparison.Ordinal);
        string stakeCmdPrefix = prefix + "加注";
        bool explicitStakeCmd = line == stakeCmdPrefix || line.StartsWith(stakeCmdPrefix + " ", StringComparison.Ordinal);
        bool stop = line == prefix + "结束游戏" || line == prefix + "撤离";
        bool sheet = line == prefix + "状态" || line == prefix + "装备";
        string soloCommand = prefix + "单飞";
        bool solo = line == soloCommand || line.StartsWith(soloCommand + " ", StringComparison.Ordinal);
        string uid = ResolveActorKey(ev), key = ev.GroupId + "/" + uid;

        // First phase check & optional freeform DM classification outside ledgerLock
        string pendingFreeText = null;
        Voyage freeformSnapshot = null;
        Voyage freeformCopy = null;
        int freeformStepSnapshot = -1;
        lock (ledgerLock)
        {
            string move = key + "/" + ev.MessageId;
            if (ev.MessageId != 0 && ledger.ProcessedMoves.Contains(move)) { ev.Handled = true; ev.HistoryNote = ""; return true; }
            Voyage existing;
            ledger.Voyages.TryGetValue(key, out existing);
            string extracted;
            if (TryExtractFreeform(line, command, actionCommand, existing != null, out extracted))
            {
                Voyage occ = FindConversationVoyage(ev.GroupId, uid);
                if (existing != null && (occ == null || ReferenceEquals(occ, existing)) && !ev.QuotaBlocked)
                {
                    pendingFreeText = extracted;
                    freeformSnapshot = existing;
                    freeformStepSnapshot = existing.Step;
                    freeformCopy = new Voyage
                    {
                        CaseIndex = existing.CaseIndex,
                        Step = existing.Step,
                        Relics = existing.Relics != null ? new List<string>(existing.Relics) : new List<string>(),
                        Evidence = existing.Evidence != null ? new List<string>(existing.Evidence) : new List<string>(),
                        FreeformLog = existing.FreeformLog != null ? new List<string>(existing.FreeformLog) : new List<string>()
                    };
                }
            }
        }

        string judgedTag = "", judgedTier = "", judgedBrief = "";
        int judgedClever = 0;
        if (pendingFreeText != null && freeformCopy != null)
            JudgeFreeformWithModel(freeformCopy, pendingFreeText, out judgedTag, out judgedTier, out judgedClever, out judgedBrief);

        lock (ledgerLock)
        {
            string move = key + "/" + ev.MessageId;
            if (ev.MessageId != 0 && ledger.ProcessedMoves.Contains(move)) { ev.Handled = true; ev.HistoryNote = ""; return true; }
            Voyage voyage;
            ledger.Voyages.TryGetValue(key, out voyage);

            if (pendingFreeText != null && (voyage == null || !ReferenceEquals(voyage, freeformSnapshot) || voyage.Step != freeformStepSnapshot))
            {
                pendingFreeText = null;
            }

            bool leave = voyage != null && Regex.IsMatch(command,
                @"^(?:鱼鱼[，, ]*)?(?:我)?(?:不想继续玩了?|不想玩了?|不玩了|不玩啦|先不玩了?|先到这[里吧]?|回港|结束游戏|撤退|撤离|见好就收|上浮)[吧啦了。！!~～ ]*$");

            int stakeAmt = 0;
            bool stakeBadSyntax = false;
            bool stakeQuick = false;
            string stakeInput = explicitStakeCmd ? ("加注 " + line.Substring(stakeCmdPrefix.Length).Trim()) : command;
            if (!explicitStakeCmd && explicitAction)
            {
                string actTail = line.Substring(actionCommand.Length).Trim();
                int tmpA; bool tmpB; bool tmpQ;
                if (TryParseStakeCommand(actTail, out tmpA, out tmpB, out tmpQ)) stakeInput = actTail;
            }
            bool isStakeAction = (voyage != null || explicitStakeCmd) && TryParseStakeCommand(stakeInput, out stakeAmt, out stakeBadSyntax, out stakeQuick);

            string actionText = explicitAction ? line.Substring(actionCommand.Length).Trim() : command;
            int choice = -1;
            bool chose = explicitAction
                ? (TryChoice(HalfWidth(actionText), true, out choice) || pendingFreeText != null)
                : ((Regex.IsMatch(actionText, @"^[0-8０-８]$") && TryChoice(HalfWidth(actionText), false, out choice))
                    || isStakeAction || pendingFreeText != null);

            if (!start && !solo && !sheet && !stop && !leave && !explicitAction && !explicitStakeCmd && (voyage == null || !chose))
                return false;

            Voyage occupied = FindConversationVoyage(ev.GroupId, uid);
            if (!solo && occupied != null && !ReferenceEquals(occupied, voyage))
            {
                if (!start && !stop && !sheet && !explicitAction && !explicitStakeCmd) return false;
                ev.Handled = true;
                ev.MentionSender = true;
                ev.ReplyText = "这段会话里 " + PublicPlayerName(occupied) + " 正在下潜，等这一局上浮后再开新局。";
                ev.HistoryNote = "本会话已有玩家，未接受对方的冒险指令。";
                return true;
            }

            ev.Handled = true;
            ev.MentionSender = true;
            ev.HistoryNote = "";
            if (voyage == null && (stop || sheet || explicitAction || explicitStakeCmd))
            {
                ev.ReplyText = "你现在没有进行中的冒险。";
                ev.HistoryNote = "对方当前没有进行中的冒险。";
                return true;
            }
            if (explicitAction && !chose)
            {
                ev.ReplyText = "请回复 0～8，或发送「" + actionCommand + " 你的点子」自由行动。";
                ev.HistoryNote = "冒险行动未执行，鱼鱼提示了操作格式。";
                return true;
            }
            if ((start || solo) && ev.QuotaBlocked)
            {
                ev.ReplyText = "额度恢复后再出海。";
                ev.HistoryNote = "会话额度已用完，暂时无法出海冒险。";
                return true;
            }

            var account = GetOrCreateUserLocked(uid, ev.SenderName, ev.GroupId);
            EnsureDailyResetLocked(account);
            if (voyage != null && (sheet || start) && !ev.QuotaBlocked)
            {
                EnsureCharacter(voyage, "寻宝猎人");
                voyage.LastActiveTicks = DateTime.UtcNow.Ticks;
                SaveLedgerLocked();
                if (line == prefix + "装备")
                {
                    ev.ReplyText = "【当前遗物配置】\n" + DescribeGear(voyage) + "\n秘制饭团：" + voyage.Potions + " 个\n" + DescribePortCore(voyage, account);
                    ev.HistoryNote = ViewReceipt(ev, "对方查看了本局冒险遗物。");
                    cardModel = BuildAdventureCardCore(voyage, ev.SenderName, "当前遗物：\n" + DescribeGear(voyage), "info", false, "", "", -1, false, false, TarotDuplicateCoins, account);
                }
                else
                {
                    ev.ReplyText = DescribePortCore(voyage, account);
                    ev.HistoryNote = ViewReceipt(ev, "对方查看了本局冒险状态。");
                    cardModel = BuildAdventureCardCore(voyage, ev.SenderName, "", "info", false, "", "", -1, false, false, TarotDuplicateCoins, account);
                }
                return true;
            }

            if (solo)
            {
                string gear = line.Substring(soloCommand.Length).Trim();
                if (!TrySolo(account, ev.SenderName, gear, out ev.ReplyText, out ev.HistoryNote, out soloDiary, out soloScene)) return true;
                if (host != null) { try { host.Invalidate(); } catch { } }
            }
            else if (start)
            {
                int advLim = CfgIntPos("adventureDailyLimit", 5);
                if (account.DailyAdventureCount >= advLim)
                {
                    ev.ReplyText = "今天已经出海冒险 " + advLim + " 局啦，歇口气明天再来吧~（今日还可试试 " + prefix + "单飞）";
                    ev.HistoryNote = "对方今日冒险次数已达上限。";
                    return true;
                }
                string requested = line.Substring(jobCommand.Length).Trim();
                string job = requested.Length == 0 ? "寻宝猎人" : InvestigatorJob(requested);
                if (job.Length == 0)
                {
                    ev.ReplyText = "可选职业：寻宝猎人（擅侦查/博弈，起手潮汐提灯）、机械潜师（厚血氧/擅撬锁，起手铁锚护符）、秘语学者（擅交涉/洞察，起手回声海螺）。";
                    ev.HistoryNote = "对方的冒险未开始，鱼鱼介绍了可选职业。";
                    return true;
                }
                if (account.Coins < AdventureEntryCost)
                {
                    ev.ReplyText = "下海需要 " + AdventureEntryCost + " 币，钱包里只有 " + account.Coins + " 币。可先 " + prefix + "签到 攒够；规则免费查 " + prefix + "冒险规则。";
                    ev.HistoryNote = "对方的鱼鱼币不足，冒险未开始。";
                    return true;
                }
                account.Coins -= AdventureEntryCost;
                account.DailyAdventureCount++;
                account.AdvPlayed++;
                bool hasTarot = account.TarotCards != null && account.TarotCards.Count >= TarotDeck.Length;
                int anomalyId = rng.Next(AbyssAnomalies.Length);
                voyage = new Voyage { Player = uid, Group = ev.GroupId, LastActiveTicks = DateTime.UtcNow.Ticks, HasTarotCharm = hasTarot, AnomalyId = anomalyId, LastActionSummary = "刚下潜开启新航程" };
                AssignArc(account, voyage);
                EnsureCharacter(voyage, job);
                string driftRelicNote = "";
                if (anomalyId == 5)
                    driftRelicNote = " · 漂流带" + GrantRandomRelic(voyage);
                ledger.Voyages[key] = voyage;
                var firstAct = CurrentStoryAct(voyage);
                var anomDef = CurrentAnomaly(voyage);
                string startBanner = "花费 " + AdventureEntryCost + " 币开航（今日第 " + account.DailyAdventureCount + "/" + advLim
                    + " 局｜前两幕可加注）"
                    + (anomalyId > 0 ? (" · 异象【" + anomDef.Name + "】") : "")
                    + driftRelicNote
                    + (hasTarot ? " · ★ 满套塔罗触发【星穹护符】氧气上限+1！" : "");
                if (account.AdvPlayed == 1) startBanner += "\n初航：不用先买补给或加码，体≤3/氧≤2可用自带饭团 4，灵光 5 留给终幕险境。";
                ev.ReplyText = startBanner + "\n" + DescribePortCore(voyage, account);
                ev.HistoryNote = "对方花" + AdventureEntryCost + "币开启《" + VoyageArcTitle(voyage) + "》深海秘航。";
                cardModel = BuildAdventureCardCore(voyage, ev.SenderName, startBanner, "info", false, "", "", -1, false, false, TarotDuplicateCoins, account);
                scene = BuildCaseScene(voyage,
                    "刚付完入场费穿戴好潜水装束跳进冰凉深水，正式开启《" + VoyageArcTitle(voyage) + "》。",
                    firstAct.Title + "（" + firstAct.Location + "），在场：" + firstAct.Npc + "。" + firstAct.Scene);
            }
            else if (ev.QuotaBlocked)
            {
                int totalGot;
                ev.ReplyText = SettleVoyage(key, voyage, account, VoyageCloseMode.QuotaInterrupted, out totalGot);
                ev.HistoryNote = "深海秘航因会话限额结束，结算 " + totalGot + " 币。";
                cardModel = BuildAdventureCardCore(voyage, ev.SenderName, ev.ReplyText, "info", true, "会话限额提前结算", ev.ReplyText, -1, false, false, TarotDuplicateCoins, account);
            }
            else if (stop || leave || choice == 0)
            {
                if (choice == 0 && voyage.Step == 0 && !stop && !leave)
                {
                    SetInVoyageRejectCard(voyage, account, ev, "第 1 幕刚入水还没摸过手呢，至少走过第一关再见好就收吧~",
                        explicitAction ? "刚入水尚未解锁撤离。" : null, out cardModel);
                    return true;
                }
                int totalGot;
                string settleMsg = SettleVoyage(key, voyage, account, VoyageCloseMode.Retreat, out totalGot);
                if (totalGot > account.AdvBestLoot) account.AdvBestLoot = totalGot;
                if (voyage.FinalSecondChance)
                {
                    ev.ReplyText = "【带伤强行撤离】鱼鱼架起负伤的你冲出海面！\n" + settleMsg;
                    ev.HistoryNote = "对方在终局绝境中带伤撤离，保住 " + totalGot + " 币。";
                    cardModel = BuildAdventureCardCore(voyage, ev.SenderName, "带伤撤离·保住五成半财宝", "info", true, "带伤撤离 · 止损脱身", settleMsg, -1, false, false, TarotDuplicateCoins, account);
                }
                else
                {
                    ev.ReplyText = "见好就收！鱼鱼拽紧缆绳把你们顺利拖回甲板。\n" + settleMsg;
                    ev.HistoryNote = "对方见好就收结束了深海秘航，带回 " + totalGot + " 币。";
                    cardModel = BuildAdventureCardCore(voyage, ev.SenderName, "见好就收·安全撤离", "ok", true, "见好就收 · 安全返航", settleMsg, -1, false, false, TarotDuplicateCoins, account);
                }
            }
            else if (isStakeAction || choice == 6)
            {
                EnsureCharacter(voyage, "寻宝猎人");
                voyage.LastActiveTicks = DateTime.UtcNow.Ticks;
                if (voyage.Step >= 2)
                {
                    SetInVoyageRejectCard(voyage, account, ev, "深海加码契约只在前两幕开放，现在已经深入核心险境啦！",
                        (explicitAction || explicitStakeCmd) ? "第3幕起已停止加码，维持原契约。" : null, out cardModel);
                    SaveLedgerLocked();
                    return true;
                }
                int room = AdventureMaxExtraStake - voyage.ExtraStake;
                if (room < AdventureMinExtraStake)
                {
                    SetInVoyageRejectCard(voyage, account, ev, "本局加码契约已达 " + AdventureMaxExtraStake + " 币封顶，无法继续加注。", null, out cardModel);
                    SaveLedgerLocked();
                    return true;
                }
                if (stakeBadSyntax)
                {
                    SetInVoyageRejectCard(voyage, account, ev, "加注格式：发「加注 数字」（可加 " + AdventureMinExtraStake + "～" + room + " 币），或直接发 6 快速加码 " + AdventureQuickStake + " 币。", null, out cardModel);
                    return true;
                }
                int amt = (choice == 6 || stakeQuick) ? AdventureQuickStake : stakeAmt;
                if ((choice == 6 || stakeQuick) && room < AdventureQuickStake) amt = room;
                if (amt < AdventureMinExtraStake || amt > room)
                {
                    SetInVoyageRejectCard(voyage, account, ev, "本次可加注范围为 " + AdventureMinExtraStake + "～" + room + " 币（单局上限 " + AdventureMaxExtraStake + " 币）。", null, out cardModel);
                    return true;
                }
                if (account.Coins < amt)
                {
                    SetInVoyageRejectCard(voyage, account, ev, "钱包里只有 " + account.Coins + " 币，不够掏出 " + amt + " 币加码契约。", null, out cardModel);
                    return true;
                }
                account.Coins -= amt;
                voyage.ExtraStake += amt;
                voyage.PublicResult = "stake";
                voyage.LastActionSummary = "加码契约+" + amt + "币(累" + voyage.ExtraStake + ")";
                string stakeNotice = "掏钱包加码 " + amt + " 币（契约累计 " + voyage.ExtraStake + " 币｜钱包余 " + account.Coins + " 币）。终幕险胜返 1.8 倍，绝境反扑成功返 1.25 倍；普通撤离退四成，遇险或带伤撤离不返。";
                ev.ReplyText = stakeNotice + "\n" + DescribePortCore(voyage, account);
                if (explicitAction || explicitStakeCmd) ev.HistoryNote = "对方掏钱包加码 " + amt + " 币签约以小博大。";
                cardModel = BuildAdventureCardCore(voyage, ev.SenderName, stakeNotice, "info", false, "", "", -1, false, false, TarotDuplicateCoins, account);
                MarkMoveProcessedLocked(ev, move);
                SaveLedgerLocked();
                return true;
            }
            else
            {
                EnsureCharacter(voyage, "寻宝猎人");
                voyage.LastActiveTicks = DateTime.UtcNow.Ticks;

                if (TryHandleVoyageSuppliesLocked(ev, voyage, account, choice, explicitAction, prefix, move, ref cardModel)) return true;

                var arc = AbyssArcs[Math.Abs(voyage.CaseIndex) % AbyssArcs.Length];
                var curAct = CurrentStoryAct(voyage);
                EventOption opt;
                int cleverBonus = 0;
                int effectiveChoice = choice;
                voyage.LastFreeformNote = "";
                if (pendingFreeText != null)
                {
                    int freeRepeat = CountSimilarFreeform(voyage, pendingFreeText, judgedBrief);
                    opt = BuildFreeformOption(voyage, pendingFreeText, judgedTag, judgedTier, judgedBrief, freeRepeat);
                    cleverBonus = judgedClever;
                    if (freeRepeat >= 2) cleverBonus = -18;
                    else if (freeRepeat == 1 && cleverBonus > -8) cleverBonus = -10;
                    if (freeRepeat >= 2) voyage.LastFreeformNote = "自由判词·⛔彻底识破(15%封顶)";
                    else if (freeRepeat == 1) voyage.LastFreeformNote = "自由判词·⚠老招失效";
                    else if (IsLazyOrAbsurdFreeform(pendingFreeText) || judgedTier == "bad") voyage.LastFreeformNote = "自由判词·⚠敷衍拖延";
                    else if (cleverBonus >= 5) voyage.LastFreeformNote = "自由判词·★妙招+" + cleverBonus + "%";
                    else if (cleverBonus > 0) voyage.LastFreeformNote = "自由判词·灵巧+" + cleverBonus + "%";
                    else voyage.LastFreeformNote = "自由判词·常规判定";
                    effectiveChoice = (judgedTier == "hard") ? 2 : 1;
                }
                else
                {
                    if (choice < 1 || choice > curAct.Options.Length)
                    {
                        SetInVoyageRejectCard(voyage, account, ev, "请选择 1～" + curAct.Options.Length + "，或发「行动让鱼鱼装晕引开守卫」/「试试撒胡椒粉」自由破局！", null, out cardModel);
                        return true;
                    }
                    opt = curAct.Options[choice - 1];
                }

                if (opt.WalletCost > 0 && account.Coins < opt.WalletCost)
                {
                    SetInVoyageRejectCard(voyage, account, ev, "当前钱包只有 " + account.Coins + " 币，不够掏钱包 " + opt.WalletCost + " 币以小博大，先换个行动吧！",
                        explicitAction ? "钱包余额不足以支付以小博大费用。" : null, out cardModel);
                    return true;
                }
                if (opt.CoinCost > 0 && voyage.Loot < opt.CoinCost)
                {
                    SetInVoyageRejectCard(voyage, account, ev, "袋中战利品只有 " + voyage.Loot + " 币，不够支付 " + opt.CoinCost + " 币！",
                        explicitAction ? "战利品不足，改选其他行动。" : null, out cardModel);
                    return true;
                }

                bool checkOk;
                string factBeat;
                string resultLine = ResolveOptionOutcome(voyage, account, opt, effectiveChoice, cleverBonus, out checkOk, out factBeat, out diceInfo);
                if (pendingFreeText != null)
                {
                    if (voyage.FreeformLog == null) voyage.FreeformLog = new List<string>();
                    voyage.FreeformLog.Add(SanitizeFreeformBrief(pendingFreeText));
                }

                if (diceInfo != null && diceInfo.IsCritSuccess) account.AdvCrits++;

                if (voyage.Health <= 0 && voyage.Oxygen > 0) voyage.Health = 0;
                if (voyage.Oxygen <= 0 && HasRelic(voyage, "水母气囊") && !voyage.BagUsed)
                {
                    voyage.BagUsed = true;
                    voyage.Oxygen = 2;
                    voyage.Sanity = 2;
                    resultLine += "\n【水母气囊爆开救命！】氧气归零瞬间炸出一口救命气，保住一命！";
                    factBeat += " 水母气囊紧急爆开救了一命。";
                }

                if (voyage.Health <= 0 || voyage.Oxygen <= 0)
                {
                    ledger.Voyages.Remove(key);
                    account.AdvWipes++;
                    string reason = voyage.Health <= 0 ? "体力彻底耗尽" : "氧气完全见底";
                    string wipeBody = reason + "！鱼鱼拼命把昏沉的你拖回海面，袋中财宝与加码契约全部沉进海沟，带回 0 币。钱包余额 " + account.Coins + " 币。";
                    ev.ReplyText = resultLine + "\n【深海遇险·血本无归】" + wipeBody;
                    ev.HistoryNote = "深海秘航遇险沉没，空手脱险。";
                    voyage.StoryLog.Add(curAct.Title + "试图「" + opt.Label + "」遭遇致命反噬");
                    cardModel = BuildAdventureCardCore(voyage, ev.SenderName, resultLine, "wipe", true, "【深海遇险 · 血本无归】", wipeBody, -1, false, false, TarotDuplicateCoins, account);
                    scene = BuildCaseScene(voyage, factBeat, "鱼鱼刚拼死把昏迷的搭档拖出海面喘息，财宝全都沉在深水里了。");
                }
                else
                {
                    if (voyage.Step >= AbyssFinalStep)
                    {
                        if (opt.Tag == "Safe")
                        {
                            if (voyage.FinalSecondChance)
                            {
                                int kept;
                                string endBody = SettleVoyage(key, voyage, account, VoyageCloseMode.Retreat, out kept);
                                if (kept > account.AdvBestLoot) account.AdvBestLoot = kept;
                                ev.ReplyText = resultLine + "\n【带伤强行撤离】鱼鱼架起负伤的你冲出海面！\n" + endBody;
                                ev.HistoryNote = "对方在终局绝境中带伤撤离，保住 " + kept + " 币。";
                                cardModel = BuildAdventureCardCore(voyage, ev.SenderName, resultLine, "info", true, "【带伤撤离 · 止损脱身】", endBody, -1, false, false, TarotDuplicateCoins, account);
                                scene = BuildCaseScene(voyage, factBeat, "绝境中护住过半财宝强行撤回水面。");
                            }
                            else
                            {
                                ledger.Voyages.Remove(key);
                                account.AdvClears++;
                                int clueBonus = voyage.Clues * (voyage.AnomalyId == 3 ? 2 : 1);
                                int stakeBack = (int)(voyage.ExtraStake * 0.40);
                                int won = voyage.Loot + clueBonus + stakeBack;
                                account.Coins += won;
                                int tId; bool tNew, tDone;
                                GrantTarotCardLocked(account, false, TarotDuplicateCoins, out tId, out tNew, out tDone);
                                int dupBonus = tNew ? 0 : TarotDuplicateCoins;
                                int totalWon = won + dupBonus;
                                if (totalWon > account.AdvBestLoot) account.AdvBestLoot = totalWon;
                                string tarotNote = tNew
                                    ? ("★ 点亮塔罗星牌【" + TarotDeck[tId].Numeral + "·" + TarotDeck[tId].Name + "】" + (tDone ? "（已集齐8张！下次出海获【星穹护符】）" : "（发 " + prefix + "牌面 查看）"))
                                    : ("✦ 抽到重复塔罗【" + TarotDeck[tId].Numeral + "·" + TarotDeck[tId].Name + "】自动折算 +" + TarotDuplicateCoins + " 币！");
                                string stakeMsg = stakeBack > 0 ? (" + 契约安全退四成 " + stakeBack + "币") : "";
                                string clueMsg = clueBonus > 0 ? (" + 线索折算 " + clueBonus + "币") : "";
                                string dupMsg = dupBonus > 0 ? (" + 重复塔罗折算 " + dupBonus + "币") : "";
                                string endBody = "安全返航：袋中 " + voyage.Loot + "币" + clueMsg + stakeMsg + dupMsg + "，共入账 " + totalWon + " 币！余额 " + account.Coins + " 币。";
                                ev.ReplyText = resultLine + "\n" + arc.EpilogueSafe + "\n" + endBody + "\n" + tarotNote;
                                ev.HistoryNote = "深海秘航稳健收兵，带回 " + totalWon + " 币。";
                                cardModel = BuildAdventureCardCore(voyage, ev.SenderName, resultLine, "ok", true, arc.EpilogueSafe, endBody, tId, tNew, tDone, TarotDuplicateCoins, account);
                                scene = BuildCaseScene(voyage, factBeat, "结局：" + arc.EpilogueSafe);
                            }
                        }
                        else if (checkOk)
                        {
                            ledger.Voyages.Remove(key);
                            account.AdvClears++;
                            account.AdvHighWins++;
                            int compass = HasRelic(voyage, "珊瑚罗盘") ? 4 : 0;
                            int stakePay = voyage.FinalSecondChance
                                ? (int)Math.Round(voyage.ExtraStake * 1.25, MidpointRounding.AwayFromZero)
                                : (int)Math.Round(voyage.ExtraStake * 1.8, MidpointRounding.AwayFromZero);
                            int won = voyage.Loot + compass + stakePay;
                            account.Coins += won;
                            int tId; bool tNew, tDone;
                            GrantTarotCardLocked(account, true, TarotHighRiskDupCoins, out tId, out tNew, out tDone);
                            int dupBonus = tNew ? 0 : TarotHighRiskDupCoins;
                            int totalWon = won + dupBonus;
                            if (totalWon > account.AdvBestLoot) account.AdvBestLoot = totalWon;
                            string tarotNote = tNew
                                ? ("★ 险胜保底点亮新塔罗【" + TarotDeck[tId].Numeral + "·" + TarotDeck[tId].Name + "】" + (tDone ? "（已集齐8张！下次出海获【星穹护符】）" : "（发 " + prefix + "牌面 查看）"))
                                : ("✦ 满套塔罗重复折算 +" + TarotHighRiskDupCoins + " 币【" + TarotDeck[tId].Numeral + "·" + TarotDeck[tId].Name + "】！");
                            string baseEpilogue = effectiveChoice == 1 ? arc.EpilogueWin : arc.EpilogueHeist;
                            string epilogue = voyage.FinalSecondChance ? ("【绝境翻盘！】" + baseEpilogue) : baseEpilogue;
                            string extraNote = (compass > 0 ? " + 珊瑚罗盘 4币" : "")
                                + (stakePay > 0 ? (voyage.FinalSecondChance ? (" + 契约翻1.25倍 " + stakePay + "币") : (" + 契约翻1.8倍 " + stakePay + "币")) : "")
                                + (dupBonus > 0 ? (" + 重复塔罗折算 " + dupBonus + "币") : "");
                            string endBody = (voyage.FinalSecondChance ? "残血绝境翻盘！袋中 " : "深海大丰收！袋中 ") + voyage.Loot + "币" + extraNote + "，共斩获 " + totalWon + " 币！余额 " + account.Coins + " 币。";
                            ev.ReplyText = resultLine + "\n" + epilogue + "\n" + endBody + "\n" + tarotNote;
                            ev.HistoryNote = voyage.FinalSecondChance
                                ? ("深海秘航绝境翻盘破关，斩获 " + totalWon + " 币。")
                                : ("深海秘航险境破关，斩获 " + totalWon + " 币。");
                            cardModel = BuildAdventureCardCore(voyage, ev.SenderName, resultLine, "ok", true, epilogue, endBody, tId, tNew, tDone, TarotHighRiskDupCoins, account);
                            scene = BuildCaseScene(voyage, factBeat, (voyage.FinalSecondChance ? "绝境翻盘胜利结局：" : "大胜利结局：") + epilogue);
                        }
                        else if (!voyage.FinalSecondChance)
                        {
                            voyage.FinalSecondChance = true;
                            voyage.LastActionSummary = "终局失手残血幸存·最后二选一";
                            string secondBanner = resultLine + "\n【🔥 终局绝境 · 残血幸存！】你硬扛重创还没倒下！可先吃补给再做最后抉择：选 1/2 绝境反扑（成则契约1.25x+65%终局赏+新塔罗），或选 3/0 带伤撤离（保住 55% 战利品）！";
                            ev.ReplyText = secondBanner + "\n" + DescribePortCore(voyage, account);
                            if (explicitAction || pendingFreeText != null)
                                ev.HistoryNote = "对方终局失手但硬扛存活，进入残血二选一。";
                            voyage.StoryLog.Add(curAct.Title + "「" + opt.Label + "」失手重伤但咬牙稳住");
                            cardModel = BuildAdventureCardCore(voyage, ev.SenderName, secondBanner, "fail", false, "", "", -1, false, false, TarotDuplicateCoins, account);
                            scene = BuildCaseScene(voyage, factBeat, "你硬吃终局反击却没倒下，眼前宝库警报狂响，还剩最后一次反扑强抢或带伤撤离的机会！");
                        }
                        else
                        {
                            ledger.Voyages.Remove(key);
                            double keepRate = (voyage.AnomalyId == 4) ? 0.10 : 0.20;
                            int kept = (int)(voyage.Loot * keepRate);
                            if (kept > account.AdvBestLoot) account.AdvBestLoot = kept;
                            account.Coins += kept;
                            string endBody = "绝境反扑依然失手，力竭逃回海面：契约归零，仅从破包里保住" + (voyage.AnomalyId == 4 ? "一成" : "两成") + "财宝 " + kept + " 币。余额 " + account.Coins + " 币。";
                            ev.ReplyText = resultLine + "\n" + arc.EpilogueBattered + "\n" + endBody;
                            ev.HistoryNote = "深海秘航绝境反扑失手重伤突围，仅保住 " + kept + " 币。";
                            cardModel = BuildAdventureCardCore(voyage, ev.SenderName, resultLine, "fail", true, arc.EpilogueBattered, endBody, -1, false, false, TarotDuplicateCoins, account);
                            scene = BuildCaseScene(voyage, factBeat, "溃逃结局：" + arc.EpilogueBattered);
                        }
                    }
                    else
                    {
                        voyage.Step++;
                        // Diving deeper into next act always costs 1 O2
                        voyage.Oxygen--;
                        voyage.Sanity = voyage.Oxygen;
                        if (voyage.Oxygen <= 0 && HasRelic(voyage, "水母气囊") && !voyage.BagUsed)
                        {
                            voyage.BagUsed = true;
                            voyage.Oxygen = 2;
                            voyage.Sanity = 2;
                            resultLine += "\n【水母气囊爆开救命！】下潜换气失压瞬间，气囊炸出一口救命氧！";
                            factBeat += " 下潜途中水母气囊爆开救命。";
                        }

                        if (voyage.Oxygen <= 0)
                        {
                            ledger.Voyages.Remove(key);
                            account.AdvWipes++;
                            string wipeBody = "继续下潜时氧气彻底归零！鱼鱼拼死把你拖回水面，袋中财宝与加码契约全部沉没，带回 0 币。余额 " + account.Coins + " 币。";
                            ev.ReplyText = resultLine + "\n【深海窒息·血本无归】" + wipeBody;
                            ev.HistoryNote = "深海秘航下潜途中耗尽氧气沉没，空手逃生。";
                            voyage.StoryLog.Add(curAct.Title + "继续下潜时氧气耗尽");
                            cardModel = BuildAdventureCardCore(voyage, ev.SenderName, resultLine, "wipe", true, "【深海窒息 · 血本无归】", wipeBody, -1, false, false, TarotDuplicateCoins, account);
                            scene = BuildCaseScene(voyage, factBeat, "下潜瞬间氧气耗尽，鱼鱼拼命拖拽搭档冲出海面，财宝遗落水底。");
                        }
                        else
                        {
                            string actSummaryPrefix = (diceInfo != null && diceInfo.IsCritSuccess) ? "大成功:"
                                : ((diceInfo != null && diceInfo.IsCritFail) ? "大失败:"
                                : ((diceInfo != null && diceInfo.UsedCheatFlip && checkOk) ? "老千翻盘:"
                                : (checkOk ? "成功:" : "失手:")));
                            string lbl = opt.Label ?? "";
                            if (lbl.Length > 12) lbl = lbl.Substring(0, 12);
                            voyage.LastActionSummary = actSummaryPrefix + lbl;
                            var nextAct = CurrentStoryAct(voyage);
                            ev.ReplyText = resultLine + "\n" + DescribePortCore(voyage, account);
                            if (explicitAction || pendingFreeText != null)
                                ev.HistoryNote = "对方执行了冒险行动。" + PublicVoyageResult(voyage);
                            voyage.StoryLog.Add(curAct.Title + "「" + opt.Label + "」" + (checkOk ? "成功" : "失手"));
                            cardModel = BuildAdventureCardCore(voyage, ev.SenderName, resultLine, checkOk ? "ok" : "fail", false, "", "", -1, false, false, TarotDuplicateCoins, account);
                            string nextBeat = nextAct.Title + "（" + nextAct.Location + "），在场：" + nextAct.Npc + "。" + nextAct.Scene;
                            if (voyage.Step >= AbyssFinalStep && voyage.Branch >= 1 && voyage.Branch <= arc.MidNotes.Length)
                                nextBeat = arc.MidNotes[voyage.Branch - 1] + " " + nextBeat;
                            scene = BuildCaseScene(voyage, factBeat, nextBeat);
                        }
                    }
                }
            }

            MarkMoveProcessedLocked(ev, move);
            SaveLedgerLocked();
            return true;
        }
    }

}
