using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using DSPlugin;

public partial class YuyuShopPlugin
{
    static bool TryChoice(string message, bool directed, out int choice)
    {
        if (int.TryParse(message, out choice) && choice >= 0 && choice <= 8) return true;
        if (message == "撤离" || message == "见好就收" || message == "上浮") { choice = 0; return true; }
        if (message == "饭团" || message == "吃饭团" || message == "应急包" || message == "用应急包") { choice = 4; return true; }
        if (message == "蓄力" || message == "灵光" || message == "专注") { choice = 5; return true; }
        if (message == "加注" || message == "加码" || message == "押注") { choice = 6; return true; }
        if (message == "氧气瓶" || message == "用氧气瓶" || message == "补氧") { choice = 7; return true; }
        if (message == "星砂" || message == "幸运星砂" || message == "用星砂") { choice = 8; return true; }
        if (directed && Regex.IsMatch(message, "见好就收|撤离|拉绳")) { choice = 0; return true; }
        if (directed && Regex.IsMatch(message, "饭团|回血|应急包")) { choice = 4; return true; }
        if (directed && Regex.IsMatch(message, "灵光|蓄力|专注")) { choice = 5; return true; }
        if (directed && Regex.IsMatch(message, "氧气瓶|补氧")) { choice = 7; return true; }
        if (directed && Regex.IsMatch(message, "星砂|幸运星砂")) { choice = 8; return true; }
        choice = -1;
        return false;
    }

    static bool TryParseStakeCommand(string text, out int amount, out bool badSyntax)
    {
        bool dummyQuick;
        return TryParseStakeCommand(text, out amount, out badSyntax, out dummyQuick);
    }

    static bool TryParseStakeCommand(string text, out int amount, out bool badSyntax, out bool isQuickStake)
    {
        amount = 0;
        badSyntax = false;
        isQuickStake = false;
        string s = HalfWidth((text ?? "").Trim());
        if (s.Length == 0) return false;
        if (s == "6" || s == "加注" || s == "加码" || s == "押注")
        {
            amount = AdventureQuickStake;
            isQuickStake = true;
            return true;
        }
        var m = Regex.Match(s, @"^(加注|加码|押注|押)\s*(.*)$");
        if (!m.Success) return false;
        string kw = m.Groups[1].Value;
        string tail = m.Groups[2].Value.Trim().TrimEnd('币');
        if (kw == "押")
        {
            if (tail.Length == 0 || !int.TryParse(tail, out amount)) return false;
            return true;
        }
        if (tail.Length == 0) { amount = AdventureQuickStake; isQuickStake = true; return true; }
        if (int.TryParse(tail, out amount)) return true;
        badSyntax = true;
        return true;
    }

    static bool TryExtractFreeform(string line, string command, string actionCommand, bool hasVoyage, out string freeText)
    {
        freeText = null;
        if (line == actionCommand || line.StartsWith(actionCommand + " ", StringComparison.Ordinal))
        {
            string rest = line.Substring(actionCommand.Length).Trim();
            int dummyC, dummyAmt;
            bool badStake;
            if (rest.Length >= 2 && !TryChoice(HalfWidth(rest), false, out dummyC) && !TryParseStakeCommand(rest, out dummyAmt, out badStake))
            {
                freeText = rest;
                return true;
            }
            return false;
        }
        if (!hasVoyage) return false;
        string c = (command ?? "").Trim();
        if (c.StartsWith("行动", StringComparison.Ordinal) || c.StartsWith("试试", StringComparison.Ordinal))
            freeText = c.Substring(2).Trim();
        else if (c.StartsWith(">", StringComparison.Ordinal) || c.StartsWith("＞", StringComparison.Ordinal))
            freeText = c.Substring(1).Trim();
        if (string.IsNullOrEmpty(freeText) || freeText.Length < 2) { freeText = null; return false; }
        if (Regex.IsMatch(freeText, @"^(?:看|吧|啊|呀|吗|嘛)+$")) { freeText = null; return false; }
        int tmpC, tmpAmt;
        bool tmpBad;
        if (TryChoice(HalfWidth(freeText), false, out tmpC) || TryParseStakeCommand(freeText, out tmpAmt, out tmpBad))
        {
            freeText = null;
            return false;
        }
        return true;
    }

    public static void ParseFreeformJudgeJson(string raw, string freeText, out string tag, out string tier, out int clever, out string brief)
    {
        tag = InferFreeformTag(freeText);
        tier = InferFreeformTier(freeText, tag);
        clever = 2;
        brief = SanitizeFreeformBrief(freeText);

        string s = (raw ?? "").Trim();
        int l = s.IndexOf('{');
        int r = s.LastIndexOf('}');
        if (l >= 0 && r > l)
        {
            try
            {
                using (var doc = JsonDocument.Parse(s.Substring(l, r - l + 1)))
                {
                    if (doc.RootElement.ValueKind == JsonValueKind.Object)
                    {
                        var root = doc.RootElement;
                        JsonElement v;
                        if (root.TryGetProperty("tag", out v) && v.ValueKind != JsonValueKind.Null)
                        {
                            string t = NormalizeTag(v.ToString());
                            if (t.Length > 0) tag = t;
                        }
                        if (root.TryGetProperty("tier", out v) && v.ValueKind != JsonValueKind.Null)
                        {
                            string tr = v.ToString().Trim().ToLowerInvariant();
                            if (tr == "bad" || tr == "easy" || tr == "normal" || tr == "hard") tier = tr;
                        }
                        if (root.TryGetProperty("clever", out v) && v.ValueKind != JsonValueKind.Null)
                        {
                            int cv;
                            if (int.TryParse(v.ToString(), out cv))
                                clever = Math.Max(-18, Math.Min(8, cv));
                        }
                        if (root.TryGetProperty("brief", out v) && v.ValueKind != JsonValueKind.Null)
                        {
                            string br = SanitizeFreeformBrief(v.ToString());
                            if (br.Length >= 2) brief = br;
                        }
                    }
                }
            }
            catch { }
        }
        if (IsLazyOrAbsurdFreeform(freeText))
        {
            tag = "Scout";
            tier = "bad";
            if (clever > -15) clever = -16;
        }
        else if (tier == "bad" && clever > -10)
        {
            clever = -12;
        }
        if (brief.Length == 0) brief = "临场应变行动";
    }

    static string NormalizeTag(string raw)
    {
        string s = (raw ?? "").Trim().ToLowerInvariant();
        if (s == "scout") return "Scout";
        if (s == "lock") return "Lock";
        if (s == "talk") return "Talk";
        if (s == "force") return "Force";
        if (s == "gamble") return "Gamble";
        if (s == "safe") return "Safe";
        return "";
    }

    static string InferFreeformTag(string text)
    {
        string t = text ?? "";
        if (Regex.IsMatch(t, "撤离|撤退|退避|退走|逃走|逃跑|上浮|回港|收手|跑路|稳妥|不赌")) return "Safe";
        if (Regex.IsMatch(t, "撬|锁|拆|密码|机关|开箱|破解")) return "Lock";
        if (Regex.IsMatch(t, "装|哄|骗|聊|嘴炮|吸引|说服|唱|演|谈|交涉|贿")) return "Talk";
        if (Regex.IsMatch(t, "砸|踹|劈|抢|硬闯|打|拍|撞|掀")) return "Force";
        if (Regex.IsMatch(t, "赌|押|猜|骰|拼手气")) return "Gamble";
        return "Scout";
    }

    static string InferFreeformTier(string text, string tag)
    {
        if (IsLazyOrAbsurdFreeform(text)) return "bad";
        if (tag == "Safe") return "easy";
        if (tag == "Force" || tag == "Gamble") return "hard";
        if (Regex.IsMatch(text ?? "", "小心|轻手|试探|边缘|悄悄")) return "easy";
        return "normal";
    }

    static bool IsLazyOrAbsurdFreeform(string text)
    {
        string noSpace = Regex.Replace((text ?? "").Trim(), @"[\s\p{P}\p{S}]+", "");
        if (noSpace.Length < 2) return true;
        if (Regex.IsMatch(noSpace, "开挂|无敌|秒杀|必胜|必过|自动通关|直接通关|直接赢|全属性|改写代码|作弊码|金手指|godmode", RegexOptions.IgnoreCase))
            return true;
        string bare = Regex.Replace(noSpace, @"^(?:那?我就?|继续|接着|还是|再次|重新|又|一直|干脆|直接|顺便|躺在地上|躺在原地|原地|躺着|趴着|蹲在原地)+", "");
        bare = Regex.Replace(bare, @"(?:好了|算了|完事|混过去|蒙混过关|过关|过去|吧|啦|啊|呀|呢|了)+$", "");
        if (Regex.IsMatch(bare, @"^(?:装死|装晕|躺平|摆烂|发呆|睡觉|睡大觉|闭眼|不动|待着|挂机|摸鱼|划水|歇着|晒太阳|喝茶|等死|啥也不干|什么都不干|不干了|划水摸鱼|装作死了|假装死了|装尸体)$"))
            return true;
        if (noSpace.Length <= 10
            && Regex.IsMatch(noSpace, "装死|装晕|躺平|摆烂|发呆|睡觉|睡大觉|原地不动|闭眼等")
            && !Regex.IsMatch(noSpace, "撬|开|拿|偷|摸|引|拉|堵|拆|解|翻|换|绑|潜|绕|偷听|观察|套话|藏"))
            return true;
        return false;
    }

    static bool IsRetreatFreeform(string text)
    {
        return Regex.IsMatch(text ?? "", "撤离|撤退|退避|逃走|逃跑|上浮|回港|收手|跑路|离开|见好就收");
    }

    static string NormalizeFreeformCore(string text)
    {
        string s = Regex.Replace((text ?? "").Trim().ToLowerInvariant(), @"[\s\p{P}\p{S}]+", "");
        s = Regex.Replace(s, @"^(?:那?我就?|继续|接着|还是|再次|再|又|一直|干脆|直接|顺便|试着|试试|尝试|重新|反复|照旧|用老办法|躺在地上|躺在原地|原地)+", "");
        s = Regex.Replace(s, @"(?:好了|算了|完事|混过去|蒙混过关|过关|过去|一次|一遍|吧|啦|啊|呀|呢|了)+$", "");
        return s;
    }

    static int CountSimilarFreeform(Voyage v, string rawFreeText, string brief)
    {
        if (v == null || v.FreeformLog == null || v.FreeformLog.Count == 0) return 0;
        string a = NormalizeFreeformCore(rawFreeText);
        string b = NormalizeFreeformCore(brief);
        int count = 0;
        for (int i = 0; i < v.FreeformLog.Count; i++)
        {
            string p = NormalizeFreeformCore(v.FreeformLog[i]);
            if (p.Length < 2) continue;
            bool matched = false;
            if ((a.Length >= 2 && a == p) || (b.Length >= 2 && b == p))
            {
                matched = true;
            }
            else if (a.Length >= 2 && (a.Contains(p) || p.Contains(a)))
            {
                int shorter = Math.Min(a.Length, p.Length);
                int longer = Math.Max(a.Length, p.Length);
                if (shorter * 2 >= longer || (Regex.IsMatch(a, "装死|躺平|摆烂|发呆|睡觉") && Regex.IsMatch(p, "装死|躺平|摆烂|发呆|睡觉")))
                    matched = true;
            }
            else if (a.Length >= 4 && p.Length >= 4)
            {
                var bgA = new HashSet<string>();
                for (int k = 0; k < a.Length - 1; k++) bgA.Add(a.Substring(k, 2));
                var bgP = new HashSet<string>();
                for (int k = 0; k < p.Length - 1; k++) bgP.Add(p.Substring(k, 2));
                int inter = 0;
                foreach (string g in bgA) if (bgP.Contains(g)) inter++;
                if (inter > 0 && inter * 2 >= bgA.Count + bgP.Count) matched = true;
            }
            if (matched) count++;
        }
        return count;
    }

    static string SanitizeFreeformBrief(string raw)
    {
        string t = Regex.Replace((raw ?? "").Trim(), @"[\r\n\t@]+", " ");
        t = Regex.Replace(t, @"\d+\s*(?:币|%|点血|体力|氧气|灵光)", "");
        t = t.Trim();
        if (t.Length > 26) t = t.Substring(0, 26);
        return t;
    }

    static EventOption BuildFreeformOption(Voyage v, string rawFreeText, string tag, string tier, string brief, int repeatCount)
    {
        bool lazy = IsLazyOrAbsurdFreeform(rawFreeText);
        if (v.Step >= AbyssFinalStep)
        {
            if (repeatCount >= 2)
            {
                return new EventOption
                {
                    Label = brief, Tag = tag, RiskBadge = "彻底识破", BaseChance = 15,
                    SuccessCoins = 0, FailHp = 5, FailO2 = 3,
                    SuccessText = "老掉牙的把戏勉强糊弄过一瞬间，但守卫紧盯着你根本不给拿宝的机会。",
                    FailText = "又是这一套！终局敌手早就防死你的套路，当场迎头重创逼退！"
                };
            }
            if (!lazy && repeatCount == 0 && tag == "Safe" && IsRetreatFreeform(rawFreeText))
            {
                return new EventOption
                {
                    Label = brief, Tag = "Safe", RiskBadge = "自由稳退", BaseChance = 0,
                    SuccessText = "你稳妥收手抽身，趁局势尚未失控顺着安全路线全身而退。"
                };
            }
            if (lazy || tier == "bad" || repeatCount == 1)
            {
                return new EventOption
                {
                    Label = brief, Tag = tag, RiskBadge = repeatCount == 1 ? "老招失效" : "敷衍拖延", BaseChance = 20, BranchMatch = 1,
                    SuccessCoins = 0, FailHp = 4, FailO2 = 3,
                    SuccessText = "你敷衍拖延硬扛过了一波警戒，却错失了核心宝库的出手时机。",
                    FailText = "在终局节骨眼上摆烂/照搬老招彻底露馅！当场吃了一记猛烈反击！"
                };
            }
            if (tier == "hard")
            {
                return new EventOption
                {
                    Label = brief, Tag = tag, RiskBadge = "终局绝险", BaseChance = 26, BranchMatch = 2,
                    SuccessCoins = 24, FailHp = 5, FailO2 = 3,
                    SuccessText = "这记险棋出其不意大获全胜！硬是从死局里抢出压舱大奖！",
                    FailText = "偏锋招数差点火候，当场触发终局猛烈反噬！"
                };
            }
            return new EventOption
            {
                Label = brief, Tag = tag, RiskBadge = "终局决胜", BaseChance = 28, BranchMatch = 1,
                SuccessCoins = 21, FailHp = 5, FailO2 = 3,
                SuccessText = "临场应变与沿途线索严丝合缝咬上！漂亮拿下终局赏金！",
                FailText = "临场奇招被对手看破了破绽，遭猛烈反击逼退！"
            };
        }

        if (repeatCount >= 2)
        {
            return new EventOption
            {
                Label = brief, Tag = tag, RiskBadge = "彻底识破", BaseChance = 15,
                SuccessCoins = 0, FailHp = 4, FailO2 = 3,
                SuccessText = "又是这一招！周围全员早有防备，你狼狈闪躲才勉强逃过致命一击，半分油水也没捞到。",
                FailText = "同一招反复用到彻底穿帮！机关与守卫联手把你堵进死角狠狠揍了一顿！"
            };
        }

        if (lazy || tier == "bad")
        {
            return new EventOption
            {
                Label = brief, Tag = tag, RiskBadge = "敷衍拖延", BaseChance = 22,
                SuccessCoins = 0, FailHp = 4, FailO2 = 2,
                SuccessText = "这招糊弄差点当场露馅！你们缩着脖子侥幸熬过巡查，可半枚硬币也没摸着。",
                FailText = "深海巡查与暗流可不吃敷衍摆烂这套！当场被抓个正着狠狠撞伤！"
            };
        }

        if (repeatCount == 1)
        {
            return new EventOption
            {
                Label = brief, Tag = tag, RiskBadge = "老招失效", BaseChance = 28,
                SuccessCoins = 0, FailHp = 3, FailO2 = 2,
                SuccessText = "刚才用过的老办法威力大减，你们勉强挤过缝隙却没捞到任何战利品。",
                FailText = "对手早防着你重复这一招！刚露头就吃了结结实实一记迎头痛击！"
            };
        }

        if (tag == "Safe")
        {
            return new EventOption
            {
                Label = brief, Tag = "Free", RiskBadge = "谨慎避险", BaseChance = 64,
                SuccessCoins = 0, FailHp = 1, FailO2 = 1,
                SuccessText = "你们贴着阴影谨慎避开了正面冲突，稳妥推进但没有多余收获。",
                FailText = "退避路线还是踩滑了一脚，轻微擦伤后勉强撤出险地。"
            };
        }

        if (tier == "easy")
        {
            return new EventOption
            {
                Label = brief, Tag = tag, RiskBadge = "自由试探", BaseChance = 62,
                SuccessCoins = 3 + Math.Min(2, v.Step), SuccessClues = 1, ClueNote = "临场摸出了这一带的新破绽",
                FailHp = 2, FailO2 = 1,
                SuccessText = "这招灵巧见效！你们几乎没怎么惊动周围就得手推进。",
                FailText = "试探步子稍微踩偏了一点，蹭了点小伤撤回掩体。"
            };
        }

        if (tier == "hard")
        {
            return new EventOption
            {
                Label = brief, Tag = tag, RiskBadge = "高危", BaseChance = 44,
                SuccessCoins = 7 + Math.Min(2, v.Step), SuccessRelic = (v.Step >= 1 && v.Step <= 3),
                FailHp = 3, FailO2 = 2,
                SuccessText = "胆大心细真被你们闯开了门道！满手沉甸甸的收获让人心跳加速！",
                FailText = "险招踩到硬钉子，险些把氧气和体力交在这里！"
            };
        }

        return new EventOption
        {
            Label = brief, Tag = tag, RiskBadge = "自由应变", BaseChance = 52,
            SuccessCoins = 5 + Math.Min(2, v.Step), SuccessClues = 1, ClueNote = "你的临场主意切中了眼下要害",
            FailHp = 2 + (v.Step >= 2 ? 1 : 0), FailO2 = 1,
            SuccessText = "鱼鱼配合你的点子打了个漂亮掩护，顺顺利利捞到一笔好货！",
            FailText = "临场配合慢了半拍，挨了环境一道重击才稳住身形。"
        };
    }

    // Voyage mutations and reads go through ledgerLock.
    Voyage FindConversationVoyage(long group, string actor)
    {
        if (group > 0) return ledger.Voyages.Values.FirstOrDefault(v => v.Group == group);
        Voyage privateVoyage;
        return ledger.Voyages.TryGetValue("0/" + actor, out privateVoyage) ? privateVoyage : null;
    }

    string PublicPlayerName(Voyage voyage)
    {
        UserAccount player;
        string name = byId.TryGetValue(voyage.Player, out player) ? player.Name : "";
        name = Regex.Replace(name ?? "", @"[^\p{L}\p{N}_ ·-]", "").Trim();
        return name.Length == 0 ? "一位玩家" : name.Length > 24 ? name.Substring(0, 24) : name;
    }

    static string PublicVoyageResult(Voyage voyage)
    {
        switch (voyage.PublicResult)
        {
            case "loot": return "上一幕刚捞到一笔好货。";
            case "relic": return "刚刚摸到一件新遗物。";
            case "rest": return "刚刚顺了口气补好了状态。";
            case "spark": return "鱼鱼正集中精神准备帮上一把。";
            case "stake": return "刚刚掏出私房币下了加码契约。";
            case "setback": return "刚才稍微挨了点碰擦，继续往深处摸。";
            case "branch": return "刚决定了核心剧情分支。";
            default: return "";
        }
    }

    void ReconcileGroupVoyages()
    {
        lock (ledgerLock)
        {
            int closed = 0;
            bool touched = false;
            long nowTicks = DateTime.UtcNow.Ticks;
            var duplicates = ledger.Voyages.Where(pair => pair.Value.Group > 0)
                .GroupBy(pair => pair.Value.Group).Where(group => group.Count() > 1).ToArray();
            foreach (var group in duplicates)
            {
                foreach (var former in group.OrderByDescending(pair => pair.Value.Step)
                    .ThenBy(pair => pair.Key, StringComparer.Ordinal).Skip(1))
                {
                    UserAccount account;
                    if (!byId.TryGetValue(former.Value.Player, out account)) continue;
                    int got;
                    SettleVoyage(former.Key, former.Value, account, VoyageCloseMode.LegacyDuplicate, out got);
                    closed++;
                }
            }
            foreach (var pair in ledger.Voyages)
            {
                if (pair.Value != null && pair.Value.LastActiveTicks <= 0)
                {
                    pair.Value.LastActiveTicks = nowTicks;
                    touched = true;
                }
            }
            if (closed > 0 || touched)
            {
                SaveLedgerLocked();
                if (closed > 0)
                    host.Log("已结算 " + closed + " 局旧版同群重复冒险，并退回门票与加码。");
            }
        }
    }

    void SettleIdleVoyages(DateTime utcNow)
    {
        long cutoff = utcNow.AddMinutes(-AdventureIdleMinutes).Ticks;
        var notices = new List<Tuple<long, string, string, int>>();
        bool dirty = false;
        lock (ledgerLock)
        {
            foreach (var pair in ledger.Voyages.ToArray())
            {
                var v = pair.Value;
                if (v == null)
                {
                    ledger.Voyages.Remove(pair.Key);
                    dirty = true;
                    continue;
                }
                if (v.LastActiveTicks <= 0)
                {
                    v.LastActiveTicks = utcNow.Ticks;
                    dirty = true;
                    continue;
                }
                if (v.LastActiveTicks > cutoff) continue;
                UserAccount acc;
                if (!byId.TryGetValue(v.Player, out acc)) acc = GetOrCreateUserLocked(v.Player, "", v.Group);
                long uidNum;
                long.TryParse(v.Player, out uidNum);
                long target = v.Group > 0 ? v.Group : (uidNum > 0 ? -uidNum : 0);
                int totalGot;
                string settleText = "超过 " + AdventureIdleMinutes + " 分钟未行动，已自动结束本局《"
                    + VoyageArcTitle(v) + "》。" + SettleVoyage(pair.Key, v, acc, VoyageCloseMode.Retreat, out totalGot);
                notices.Add(Tuple.Create(target, v.Player, settleText, totalGot));
            }
            if (notices.Count > 0 || dirty) SaveLedgerLocked();
        }
        foreach (var n in notices)
        {
            SendSettlementNotice(n.Item1, n.Item2, n.Item3,
                "深海秘航因超时未行动自动结算，获得 " + n.Item4 + " 个鱼鱼币。");
        }
    }

    string JudgeFreeformWithModel(Voyage snapshot, string freeText, out string tag, out string tier, out int clever, out string brief)
    {
        ParseFreeformJudgeJson("", freeText, out tag, out tier, out clever, out brief);

        var judgeHost = host as IPluginModelHost;
        if (judgeHost == null) return "";
        var arc = AbyssArcs[Math.Abs(snapshot.CaseIndex) % AbyssArcs.Length];
        var act = CurrentStoryAct(snapshot);
        string relicsText = (snapshot.Relics != null && snapshot.Relics.Count > 0) ? string.Join("、", snapshot.Relics.ToArray()) : "无";
        string clueText = (snapshot.Evidence != null && snapshot.Evidence.Count > 0) ? string.Join("；", snapshot.Evidence.ToArray()) : "暂无";
        string usedFree = (snapshot.FreeformLog != null && snapshot.FreeformLog.Count > 0) ? string.Join("；", snapshot.FreeformLog.ToArray()) : "无";
        string userMsg = "剧本：《" + arc.Title + "》\n当前幕：" + act.Title + "（" + act.Location + "）\n在场角色：" + act.Npc
            + "\n环境：" + act.Scene
            + "\n携带遗物：" + relicsText
            + "\n已知线索：" + clueText
            + "\n本局已用自由行动：" + usedFree
            + "\n玩家点子：" + freeText;
        try
        {
            string raw = judgeHost.AskConfiguredModel(Cfg("adventureModel", "deepseek-flash").Trim(), "冒险", FreeformJudgeRules, userMsg, 120);
            ParseFreeformJudgeJson(raw, freeText, out tag, out tier, out clever, out brief);
            return raw ?? "";
        }
        catch { return ""; }
    }

    static void SetInVoyageRejectCard(Voyage voyage, UserAccount account, IncomingMessageEvent ev, string warnMsg, string histNote, out AdventureCardModel cardModel)
    {
        ev.ReplyText = warnMsg + "\n" + DescribePortCore(voyage, account);
        if (!string.IsNullOrEmpty(histNote)) ev.HistoryNote = histNote;
        cardModel = BuildAdventureCardCore(voyage, ev.SenderName, warnMsg, "fail", false, "", "", -1, false, false, TarotDuplicateCoins, account);
    }

}
