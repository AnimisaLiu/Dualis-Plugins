using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using DSPlugin;

public partial class YuyuShopPlugin
{
    bool TryHandleVoyageSuppliesLocked(IncomingMessageEvent ev, Voyage voyage, UserAccount account, int choice,
        bool explicitAction, string prefix, string move, ref AdventureCardModel cardModel)
    {
        if (choice == 4)
        {
            bool fromBag = false;
            if (voyage.Potions > 0)
            {
                voyage.Potions--;
            }
            else if (!voyage.UsedShopRice && account.StockRiceBall > 0)
            {
                account.StockRiceBall--;
                voyage.UsedShopRice = true;
                fromBag = true;
            }
            else
            {
                SetInVoyageRejectCard(voyage, account, ev, "兜里和行囊里都已经没有可用的秘制饭团啦！",
                    explicitAction ? "没有可用的秘制饭团。" : null, out cardModel);
                return true;
            }
            int prevH = voyage.Health, prevO = voyage.Oxygen;
            int healHp = 4 + (voyage.AnomalyId == 3 ? 1 : 0);
            voyage.Health = Math.Min(HealthMax(voyage), voyage.Health + healHp);
            voyage.Oxygen = Math.Min(OxygenMax(voyage), voyage.Oxygen + 1);
            voyage.Sanity = voyage.Oxygen;
            voyage.PublicResult = "rest";
            voyage.LastActionSummary = fromBag ? "掏行囊备用饭团回状态" : "吃秘制饭团回体回氧";
            string mealMsg = (fromBag ? "从便携行囊摸出备用饭团！" : "啊呜啃下一大口暖呼呼的秘制饭团！") + "恢复 " + (voyage.Health - prevH) + " 体力、"
                + (voyage.Oxygen - prevO) + " 氧气。";
            ev.ReplyText = mealMsg + "\n" + DescribePortCore(voyage, account);
            if (explicitAction) ev.HistoryNote = "对方在潜水中吃了个秘制饭团恢复状态。";
            cardModel = BuildAdventureCardCore(voyage, ev.SenderName, mealMsg, "ok", false, "", "", -1, false, false, TarotDuplicateCoins, account);
            MarkMoveProcessedLocked(ev, move);
            SaveLedgerLocked();
            return true;
        }
        if (choice == 5)
        {
            if (voyage.Spark <= 0 || voyage.Empowered)
            {
                SetInVoyageRejectCard(voyage, account, ev,
                    voyage.Empowered ? "鱼鱼已经进入专注加护了，直接选行动或自由发挥即可！" : "现在没有多余的灵光点啦！",
                    explicitAction ? "灵光专注未生效。" : null, out cardModel);
                return true;
            }
            voyage.Spark--;
            voyage.Empowered = true;
            voyage.PublicResult = "spark";
            voyage.LastActionSummary = "耗灵光点亮专注加护";
            string spkMsg = "鱼鱼沉下心神点亮 ✨专注加护！下一次行动成功率大幅提升，且即便失手也只吃一半伤害！";
            ev.ReplyText = spkMsg + "\n" + DescribePortCore(voyage, account);
            if (explicitAction) ev.HistoryNote = "鱼鱼消耗1灵光进入专注加护。";
            cardModel = BuildAdventureCardCore(voyage, ev.SenderName, spkMsg, "info", false, "", "", -1, false, false, TarotDuplicateCoins, account);
            MarkMoveProcessedLocked(ev, move);
            SaveLedgerLocked();
            return true;
        }
        if (choice == 7)
        {
            if (voyage.UsedShopO2)
            {
                SetInVoyageRejectCard(voyage, account, ev, "便携氧气瓶每局只能使用 1 次哦，省着点换气~",
                    explicitAction ? "本局便携氧气瓶已使用过。" : null, out cardModel);
                return true;
            }
            if (account.StockO2 <= 0)
            {
                SetInVoyageRejectCard(voyage, account, ev, "行囊里没有便携氧气瓶啦！上浮后可发 " + prefix + "购买 氧气瓶（" + PriceShopO2 + " 币）。",
                    explicitAction ? "行囊里没有可用的氧气瓶。" : null, out cardModel);
                return true;
            }
            account.StockO2--;
            voyage.UsedShopO2 = true;
            int prevO = voyage.Oxygen;
            voyage.Oxygen = Math.Min(OxygenMax(voyage), voyage.Oxygen + 2);
            voyage.Sanity = voyage.Oxygen;
            voyage.LastActionSummary = "拧开便携氧气瓶补氧";
            string o2Msg = "拧开便携氧气瓶狠吸一口！恢复 " + (voyage.Oxygen - prevO) + " 氧气（剩余库存 " + account.StockO2 + " 个）。";
            ev.ReplyText = o2Msg + "\n" + DescribePortCore(voyage, account);
            if (explicitAction) ev.HistoryNote = "对方在潜水中使用了便携氧气瓶补氧。";
            cardModel = BuildAdventureCardCore(voyage, ev.SenderName, o2Msg, "ok", false, "", "", -1, false, false, TarotDuplicateCoins, account);
            MarkMoveProcessedLocked(ev, move);
            SaveLedgerLocked();
            return true;
        }
        if (choice == 8)
        {
            if (voyage.UsedShopSand || voyage.StarSandActive)
            {
                SetInVoyageRejectCard(voyage, account, ev, "幸运星砂单局限用 1 次（或已经在闪闪发光加持中啦）！",
                    explicitAction ? "幸运星砂暂不可再次使用。" : null, out cardModel);
                return true;
            }
            if (account.StockStarSand <= 0)
            {
                SetInVoyageRejectCard(voyage, account, ev, "行囊里没有幸运星砂啦！上浮后可发 " + prefix + "购买 星砂（" + PriceShopSand + " 币）。",
                    explicitAction ? "行囊里没有幸运星砂。" : null, out cardModel);
                return true;
            }
            account.StockStarSand--;
            voyage.UsedShopSand = true;
            voyage.StarSandActive = true;
            voyage.LastActionSummary = "撒出幸运星砂(下判+10%)";
            string sandMsg = "哗啦撒出一小撮 ✦幸运星砂！星尘护在前方，下一次判定成功率 +10%（剩余库存 " + account.StockStarSand + " 袋）。";
            ev.ReplyText = sandMsg + "\n" + DescribePortCore(voyage, account);
            if (explicitAction) ev.HistoryNote = "对方在潜水中撒出幸运星砂提升下次判定。";
            cardModel = BuildAdventureCardCore(voyage, ev.SenderName, sandMsg, "info", false, "", "", -1, false, false, TarotDuplicateCoins, account);
            MarkMoveProcessedLocked(ev, move);
            SaveLedgerLocked();
            return true;
        }
        return false;
    }

    void MarkMoveProcessedLocked(IncomingMessageEvent ev, string move)
    {
        if (ev == null || ev.MessageId == 0 || string.IsNullOrEmpty(move)) return;
        ledger.ProcessedMoves.Add(move);
        if (ledger.ProcessedMoves.Count > 1024) ledger.ProcessedMoves.RemoveAt(0);
    }

    string ResolveOptionOutcome(Voyage v, UserAccount account, EventOption opt, int choice, int cleverBonus, out bool success, out string factBeat, out DiceRollInfo diceInfo)
    {
        diceInfo = null;
        if (opt.WalletCost > 0) account.Coins = Math.Max(0, account.Coins - opt.WalletCost);
        if (opt.CoinCost > 0) v.Loot = Math.Max(0, v.Loot - opt.CoinCost);
        if (opt.HpCost > 0) v.Health = Math.Max(0, v.Health - opt.HpCost);
        if (opt.O2Cost > 0) { v.Oxygen = Math.Max(0, v.Oxygen - opt.O2Cost); v.Sanity = v.Oxygen; }

        bool wasEmpowered = v.Empowered;
        bool wasStarSand = v.StarSandActive;
        int usedCheer = v.CheerBonus;
        if (opt.BaseChance > 0)
        {
            if (wasEmpowered) v.Empowered = false;
        }

        var sb = new StringBuilder();
        bool critOk = false, critFail = false;
        if (!string.IsNullOrEmpty(v.LastFreeformNote))
            sb.Append("【").Append(v.LastFreeformNote).Append("】");

        if (opt.BaseChance <= 0)
        {
            success = true;
            sb.Append(opt.SuccessText);
        }
        else
        {
            v.Empowered = wasEmpowered;
            int chance = CalcOptionChance(v, opt, cleverBonus);
            v.Empowered = false;
            v.StarSandActive = false;
            v.CheerBonus = 0;
            int roll = rng.Next(1, 101);
            success = IsSuccessfulDiveRoll(roll, chance);
            bool usedFlip = false;
            int flippedVal = 0;
            if (wasEmpowered) sb.Append("【✨专注加护】");
            if (wasStarSand) sb.Append("【✦幸运星砂】");
            if (usedCheer > 0) sb.Append("【📣群友应援】");
            if (!success && roll >= 90 && HasRelic(v, "老千筹码") && !v.CheatUsed)
            {
                v.CheatUsed = true;
                usedFlip = true;
                flippedVal = 101 - roll;
                bool flipOk = IsSuccessfulDiveRoll(flippedVal, chance);
                success = flipOk;
                int effRoll = flippedVal;
                bool badFf = (opt.RiskBadge == "敷衍拖延" || opt.RiskBadge == "老招失效" || opt.RiskBadge == "彻底识破");
                critOk = success && effRoll <= 5 && !badFf;
                sb.Append(critOk ? "【🎲老千筹码翻面 → ✦大成功！】" : "【🎲老千筹码翻面】").Append(roll).Append(" 翻成 ").Append(flippedVal)
                  .Append("（需≤").Append(chance).Append("），").Append(flipOk ? "翻盘成功！" : "依然失手！").Append(' ');
            }
            else
            {
                bool badFf = (opt.RiskBadge == "敷衍拖延" || opt.RiskBadge == "老招失效" || opt.RiskBadge == "彻底识破");
                critOk = success && roll <= 5 && !badFf;
                critFail = !success && roll >= 96;
                if (critOk) sb.Append("【✦大成功！】");
                else if (critFail) sb.Append("【💥大失败！】");
                sb.Append("判定 ").Append(roll).Append('/').Append(chance).Append("，")
                  .Append(success ? "成！" : "败！").Append(' ');
            }
            diceInfo = new DiceRollInfo
            {
                Roll = roll,
                Chance = chance,
                FlippedRoll = flippedVal,
                Success = success,
                UsedCheatFlip = usedFlip,
                WasEmpowered = wasEmpowered,
                UsedStarSand = wasStarSand,
                UsedCheer = usedCheer > 0,
                IsCritSuccess = critOk,
                IsCritFail = critFail,
                FreeformBadge = v.LastFreeformNote ?? "",
                ActionLabel = opt.Label
            };
            sb.Append(success ? opt.SuccessText : opt.FailText);
        }

        factBeat = "玩家选择了「" + opt.Label + "」，结果"
            + (critOk ? "大成功：" : (critFail ? "大失败：" : (success ? "成功：" : "失败：")))
            + (success ? opt.SuccessText : opt.FailText);

        if (success)
        {
            var gains = new List<string>();
            if (critOk)
            {
                if (v.Spark < 2) { v.Spark++; gains.Add("大成功灵光+1"); }
                else if (v.Oxygen < OxygenMax(v)) { v.Oxygen++; v.Sanity = v.Oxygen; gains.Add("顺风氧气+1"); }
            }
            int coinsGain = opt.SuccessCoins;
            if (coinsGain > 0 && v.Step < AbyssFinalStep) coinsGain += 1;
            else if (coinsGain > 0 && v.Step >= AbyssFinalStep && v.FinalSecondChance)
                coinsGain = (int)Math.Round(coinsGain * 0.65, MidpointRounding.AwayFromZero);
            if (coinsGain > 0 && v.AnomalyId == 2) coinsGain += 1;
            if (coinsGain > 0 && v.AnomalyId == 1 && opt.BaseChance > 0 && opt.BaseChance <= 50) coinsGain += 2;
            if (coinsGain > 0 && HasRelic(v, "磁力捞钩") && v.HookUses < 2)
            {
                coinsGain += 2;
                v.HookUses++;
            }
            if (coinsGain > 0)
            {
                v.Loot += coinsGain;
                gains.Add("+" + coinsGain + "币");
            }
            if (opt.SuccessClues > 0)
            {
                v.Clues += opt.SuccessClues;
                if (!string.IsNullOrWhiteSpace(opt.ClueNote) && !v.Evidence.Contains(opt.ClueNote))
                    v.Evidence.Add(opt.ClueNote);
                gains.Add("线索+" + opt.SuccessClues);
            }
            if (opt.SuccessRelic)
            {
                string relicMsg = GrantRandomRelic(v);
                gains.Add(relicMsg);
                v.PublicResult = "relic";
            }
            else if (coinsGain > 0)
            {
                v.PublicResult = "loot";
            }
            if (opt.SuccessPotion)
            {
                v.Potions++;
                gains.Add("饭团+1");
            }
            int addHp = opt.SuccessHp + (v.AnomalyId == 3 && opt.Tag == "Rest" ? 1 : 0);
            if (addHp > 0)
            {
                int prev = v.Health;
                v.Health = Math.Min(HealthMax(v), v.Health + addHp);
                if (v.Health > prev) gains.Add("体力+" + (v.Health - prev));
            }
            if (opt.SuccessO2 > 0)
            {
                int prev = v.Oxygen;
                v.Oxygen = Math.Min(OxygenMax(v), v.Oxygen + opt.SuccessO2);
                v.Sanity = v.Oxygen;
                if (v.Oxygen > prev) gains.Add("氧气+" + (v.Oxygen - prev));
            }
            if (opt.SuccessSpark > 0)
            {
                v.Spark += opt.SuccessSpark;
                gains.Add("灵光+" + opt.SuccessSpark);
            }
            if (v.Step == 2)
            {
                v.Branch = Math.Max(1, Math.Min(3, choice));
                v.PublicResult = "branch";
            }
            if (gains.Count > 0) sb.Append(" 收获：").Append(string.Join("、", gains.ToArray()));
        }
        else
        {
            v.PublicResult = "setback";
            var losses = new List<string>();
            int dmg = opt.FailHp;
            int o2Loss = opt.FailO2;
            bool badFreeform = (opt.RiskBadge == "彻底识破" || opt.RiskBadge == "敷衍拖延" || opt.RiskBadge == "老招失效");
            if (v.Step < AbyssFinalStep && !badFreeform)
            {
                if (dmg > 0) dmg += 1;
                if (opt.BaseChance > 52 && opt.WalletCost == 0) o2Loss = 0;
            }
            if (critFail && dmg > 0) dmg += 1;
            if (critFail) o2Loss += 1;
            if (v.AnomalyId == 2 && dmg > 0) dmg += 1;
            if (v.AnomalyId == 1 && v.Step >= 2 && o2Loss > 0) o2Loss += 1;
            if (wasEmpowered)
            {
                dmg = dmg > 0 ? (dmg + 1) / 2 : 0;
                o2Loss = o2Loss > 0 ? Math.Max(1, o2Loss / 2) : 0;
            }
            if (HasRelic(v, "铁锚护符") && dmg > 0) dmg = Math.Max(1, dmg - 1);
            if (opt.Tag == "Lock" && HasRelic(v, "万能铜匙") && dmg > 0) dmg = Math.Max(0, dmg - 2);
            if (opt.Tag == "Talk" && HasRelic(v, "回声海螺") && o2Loss > 0) o2Loss = Math.Max(0, o2Loss - 1);

            if (dmg > 0)
            {
                v.Health = Math.Max(0, v.Health - dmg);
                losses.Add("体力-" + dmg);
            }
            if (o2Loss > 0)
            {
                v.Oxygen = Math.Max(0, v.Oxygen - o2Loss);
                v.Sanity = v.Oxygen;
                losses.Add("氧气-" + o2Loss);
            }
            int coinDrop = opt.FailCoinsLoss + (critFail && v.Loot >= 3 ? 3 : (critFail ? v.Loot : 0));
            if (coinDrop > 0 && v.Loot > 0)
            {
                int lost = Math.Min(v.Loot, coinDrop);
                v.Loot -= lost;
                losses.Add((critFail && opt.FailCoinsLoss == 0) ? ("大失败滑落-" + lost + "币") : ("战利品-" + lost + "币"));
            }
            if (losses.Count > 0) sb.Append(" 损失：").Append(string.Join("、", losses.ToArray()));
        }
        return sb.ToString().Trim();
    }

}
