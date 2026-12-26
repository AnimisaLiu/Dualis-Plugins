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
    // ==================== 核心消息拦截（0 Token 秒回） ====================

    string ViewReceipt(IncomingMessageEvent ev, string note)
    {
        // //shop 由宿主命令入口执行，没有 IncomingMessageEvent。
        if (ev == null && host == null) return note;
        var key = Tuple.Create(ev == null ? host.CurGroupId : ev.GroupId,
            ev == null ? host.CurUserId : ev.UserId, note);
        lock (recentViews)
        {
            DateTime now = DateTime.UtcNow, last;
            if (recentViews.TryGetValue(key, out last) && now >= last && now < last.AddMinutes(1)) return "";
            if (recentViews.Count >= 512)
                foreach (var old in recentViews.OrderBy(pair => pair.Value).Take(128).Select(pair => pair.Key).ToArray())
                    recentViews.Remove(old);
            recentViews[key] = now;
            return note;
        }
    }

    public void OnIncomingMessage(IncomingMessageEvent ev)
    {
        if (ev == null || ev.Handled || host == null) return;
        string raw = (ev.Text ?? "").Trim();
        if (raw.Length == 0 && !ev.NoticeHasNonText) return;

        // 禁用群号检查
        if (ev.GroupId > 0 && IsGroupDisabled(ev.GroupId)) return;

        string pf = Prefix();
        if (string.IsNullOrEmpty(pf)) return;

        // 支持艾特她后紧跟指令（例如「@鱼鱼 /签到」「@小鲸鱼 /help」）
        string cmdLine = StripLeadingAtBeforePrefix(raw, pf);
        if (raw.Length == 0) return;
        // The table games claim only their exact command.
        if (HandleBlackjack(ev, cmdLine, pf) || HandleLiarsDeck(ev, cmdLine, pf)) return;
        string scene, soloScene;
        DiceRollInfo diceInfo;
        AdventureCardModel cardModel;
        SoloDiaryModel soloDiary;
        if (HandleVoyage(ev, cmdLine, pf, out scene, out diceInfo, out cardModel, out soloDiary, out soloScene))
        {
            bool canImg = CanSendCardImage(ev);
            if (soloDiary != null)
            {
                string aiDiary = NarrateSoloDiaryNote(soloScene);
                if (!string.IsNullOrWhiteSpace(aiDiary))
                {
                    soloDiary.AiNote = aiDiary;
                    if (!string.IsNullOrEmpty(ev.ReplyText))
                    {
                        ev.ReplyText = Regex.Replace(ev.ReplyText, "✎ 鱼鱼小日记：[^\n]*", "✎ 鱼鱼小日记：" + aiDiary);
                    }
                }
                if (canImg)
                {
                    try
                    {
                        if (SendCardBytes(ev, RenderSoloDiaryCardPng(soloDiary), ev.MentionSender))
                            ev.ReplyText = null;
                    }
                    catch { }
                }
                return;
            }
            Stopwatch diceSw = null;
            if (canImg && diceInfo != null)
            {
                try
                {
                    if (SendCardBytes(ev, RenderDiceRollGif(diceInfo), false))
                        diceSw = Stopwatch.StartNew();
                }
                catch { }
            }
            bool aborted;
            string narration = NarrateVoyage(ev, scene, out aborted);
            if (aborted) return;
            if (canImg && cardModel != null)
            {
                if (diceSw != null)
                {
                    int minGapMs = CfgIntRange("diceResultDelayMs", 3000, 0, 10000);
                    if (minGapMs > 0 && diceInfo != null && diceInfo.UsedCheatFlip)
                        minGapMs += 800;
                    int remainMs = minGapMs - (int)diceSw.ElapsedMilliseconds;
                    if (remainMs > 0) System.Threading.Thread.Sleep(remainMs);
                }
                cardModel.Narration = narration ?? "";
                try
                {
                    if (SendCardBytes(ev, RenderAdventureCardPng(cardModel), ev.MentionSender))
                        ev.ReplyText = null;
                    else if (!string.IsNullOrEmpty(narration) && !string.IsNullOrEmpty(ev.ReplyText))
                        ev.ReplyText = narration + "\n\n" + ev.ReplyText;
                }
                catch
                {
                    if (!string.IsNullOrEmpty(narration) && !string.IsNullOrEmpty(ev.ReplyText))
                        ev.ReplyText = narration + "\n\n" + ev.ReplyText;
                }
            }
            else if (!string.IsNullOrEmpty(narration) && !string.IsNullOrEmpty(ev.ReplyText))
            {
                ev.ReplyText = narration + "\n\n" + ev.ReplyText;
            }
            return;
        }
        if (!cmdLine.StartsWith(pf, StringComparison.Ordinal)) return;
        // 避开双斜杠唤醒前缀（例如 //sing、//唱、//测试）
        if (pf == "/" && cmdLine.StartsWith("//", StringComparison.Ordinal)) return;

        string rest = cmdLine.Substring(pf.Length).Trim();
        if (rest.Length == 0) return;

        // 拆出指令名与参数（支持中文指令直接跟空格或直接无空格，如 /help、/签到、/语音 你好）
        string cmd, arg;
        SplitCommand(rest, out cmd, out arg);
        if (cmd.Length == 0) return;
        string cl = cmd.ToLowerInvariant();

        string uidKey = ResolveActorKey(ev);
        string senderName = string.IsNullOrWhiteSpace(ev.SenderName) ? ("QQ" + ev.UserId) : ev.SenderName.Trim();

        // 仅精准拦截本插件认领的指令，绝不误伤普通聊天
        if (cl == "help" || cl == "帮助" || cl == "菜单" || cl == "指南")
        {
            ev.Handled = true;
            bool management = arg == "管理";
            if (management && !RequireShopAdmin(ev)) return;
            ev.HistoryNote = ViewReceipt(ev, management ? "小卖部管理员查看了管理指令。" : "对方查看了功能说明，" + AssistantName + "已发帮助。");
            string fallback = BuildHelpText(management);
            if (CanSendCardImage(ev))
            {
                try
                {
                    byte[] card = BuildHelpCardBytes(management);
                    if (SendCardBytes(ev, card, false)) { ev.ReplyText = null; return; }
                }
                catch { }
            }
            ev.ReplyText = fallback;
            return;
        }
        if (cl == "商店" || cl == "小卖部" || cl == "shop")
        {
            ev.Handled = true;
            ev.HistoryNote = ViewReceipt(ev, "对方查看了商店和活动价格。");
            string fallback = BuildShopText(uidKey, senderName, ev.GroupId);
            if (CanSendCardImage(ev))
            {
                try
                {
                    byte[] card = BuildShopCardBytes(uidKey, senderName, ev.GroupId);
                    if (SendCardBytes(ev, card, false)) { ev.ReplyText = null; return; }
                }
                catch { }
            }
            ev.ReplyText = fallback;
            return;
        }
        if (cl == "牌面" || cl == "塔罗" || cl == "卡罗" || cl == "图鉴" || cl == "tarot")
        {
            ev.Handled = true;
            ev.MentionSender = true;
            ev.HistoryNote = ViewReceipt(ev, "对方查看了星穹塔罗牌面图鉴。");
            string fallback = BuildTarotDeckText(uidKey, senderName, ev.GroupId);
            if (CanSendCardImage(ev))
            {
                try
                {
                    byte[] card = BuildTarotDeckCardBytes(uidKey, senderName, ev.GroupId);
                    if (SendCardBytes(ev, card, true)) { ev.ReplyText = null; return; }
                }
                catch { }
            }
            ev.ReplyText = fallback;
            return;
        }
        if (cl == "签到" || cl == "打卡" || cl == "sign")
        {
            ev.Handled = true;
            ev.ReplyText = HandleSignIn(uidKey, senderName, ev.GroupId, out ev.HistoryNote);
            return;
        }
        if (cl == "钱包" || cl == "余额" || cl == "我的" || cl == "wallet")
        {
            ev.Handled = true;
            ev.HistoryNote = ViewReceipt(ev, "对方查询了自己的鱼鱼币钱包。");
            string fallback = HandleWallet(uidKey, senderName, ev.GroupId);
            if (CanSendCardImage(ev))
            {
                try
                {
                    byte[] card = BuildWalletCardBytes(uidKey, senderName, ev.GroupId);
                    if (SendCardBytes(ev, card, false)) { ev.ReplyText = null; return; }
                }
                catch { }
            }
            ev.ReplyText = fallback;
            return;
        }
        if (cl == "排行" || cl == "富豪榜" || cl == "rank")
        {
            ev.Handled = true;
            ev.HistoryNote = ViewReceipt(ev, "对方查看了鱼鱼币排行榜。");
            string fallback = HandleRank(ev.GroupId, false);
            if (CanSendCardImage(ev))
            {
                try
                {
                    byte[] card = BuildRankCardBytes(ev.GroupId, false);
                    if (card != null && SendCardBytes(ev, card, false)) { ev.ReplyText = null; return; }
                }
                catch { }
            }
            ev.ReplyText = fallback;
            return;
        }
        if (cl == "投喂榜")
        {
            ev.Handled = true;
            ev.HistoryNote = ViewReceipt(ev, "对方查看了投喂排行榜。");
            string fallback = HandleRank(ev.GroupId, true);
            if (CanSendCardImage(ev))
            {
                try
                {
                    byte[] card = BuildRankCardBytes(ev.GroupId, true);
                    if (card != null && SendCardBytes(ev, card, false)) { ev.ReplyText = null; return; }
                }
                catch { }
            }
            ev.ReplyText = fallback;
            return;
        }
        if (cl == "转账" || cl == "打赏" || cl == "pay")
        {
            ev.Handled = true;
            ev.ReplyText = HandleTransfer(ev, uidKey, senderName, arg, out ev.HistoryNote);
            return;
        }
        if (cl == "投喂" || cl == "喂饭" || cl == "feed")
        {
            ev.Handled = true;
            ev.ReplyText = HandleFeed(uidKey, senderName, ev.GroupId, out ev.HistoryNote);
            return;
        }
        if (cl == "运势" || cl == "今日运势" || cl == "fortune")
        {
            ev.Handled = true;
            ev.ReplyText = HandleFortune(uidKey, senderName, ev.GroupId, out ev.HistoryNote);
            return;
        }
        if (cl == "盲盒" || cl == "box")
        {
            ev.Handled = true;
            if (!string.IsNullOrEmpty(arg))
            {
                ev.HistoryNote = ViewReceipt(ev, AssistantName + "说明了盲盒规则，未扣币。");
                ev.ReplyText = "【鱼鱼盲盒】" + CfgIntPos("priceBox", 20) + " " + CoinName() + "/次 · 每日限 "
                    + CfgIntPos("boxDailyLimit", 3) + " 次 · 长期平均返币 90%\n"
                    + "15% 落空，24% 返半价，25% 返 0.8 倍，25% 返 1.2 倍，9% 返 2 倍，2% 返 5 倍。\n"
                    + "按整币四舍五入，半价有零头时等概率向上或向下取整。单发 " + pf + "盲盒 才扣币。";
                return;
            }
            ev.ReplyText = HandleBlindBox(ev, uidKey, senderName, out ev.HistoryNote);
            return;
        }
        if (cl == "抽奖" || cl == "扭蛋" || cl == "抽卡" || cl == "gacha" || cl == "draw")
        {
            ev.Handled = true;
            ev.MentionSender = true;
            string gArg = (arg ?? "").Trim().ToLowerInvariant();
            if (gArg == "图鉴" || gArg == "卡册" || gArg == "拍立得" || gArg == "album" || gArg == "book")
            {
                ev.HistoryNote = ViewReceipt(ev, "对方查看了鱼鱼星海拍立得卡册。");
                string gFb = BuildGachaAlbumText(uidKey, senderName, ev.GroupId);
                if (CanSendCardImage(ev))
                {
                    try
                    {
                        byte[] card = BuildGachaAlbumCardBytes(uidKey, senderName, ev.GroupId);
                        if (SendCardBytes(ev, card, true)) { ev.ReplyText = null; return; }
                    }
                    catch { }
                }
                ev.ReplyText = gFb;
                return;
            }
            if (gArg == "奖池" || gArg == "概率" || gArg == "规则" || gArg == "pool" || gArg == "info")
            {
                ev.HistoryNote = ViewReceipt(ev, "对方查看了星海扭蛋机奖池与概率公示。");
                string pFb = BuildGachaPoolText(uidKey, senderName, ev.GroupId);
                if (CanSendCardImage(ev))
                {
                    try
                    {
                        byte[] card = BuildGachaPoolCardBytes(uidKey, senderName, ev.GroupId);
                        if (SendCardBytes(ev, card, false)) { ev.ReplyText = null; return; }
                    }
                    catch { }
                }
                ev.ReplyText = pFb;
                return;
            }
            if (gArg.Length > 0)
            {
                ev.HistoryNote = ViewReceipt(ev, AssistantName + "说明了抽奖用法，未扣币。");
                ev.ReplyText = "未扣币。单发 " + pf + "抽奖 开抽，发 " + pf + "抽奖 奖池 查概率。";
                return;
            }
            GachaResultModel gachaModel;
            string gReply = HandleGachaDraw(ev, uidKey, senderName, ev.GroupId, out ev.HistoryNote, out gachaModel);
            if (gachaModel != null && CanSendCardImage(ev))
            {
                try
                {
                    if (SendCardBytes(ev, RenderGachaResultCardPng(gachaModel), true))
                    {
                        ev.ReplyText = null;
                        return;
                    }
                }
                catch { }
            }
            ev.ReplyText = gReply;
            return;
        }
        if (cl == "卡册" || cl == "拍立得" || cl == "星海卡册" || cl == "扭蛋图鉴" || cl == "gachabook")
        {
            ev.Handled = true;
            ev.MentionSender = true;
            ev.HistoryNote = ViewReceipt(ev, "对方查看了鱼鱼星海拍立得卡册。");
            string fallback = BuildGachaAlbumText(uidKey, senderName, ev.GroupId);
            if (CanSendCardImage(ev))
            {
                try
                {
                    byte[] card = BuildGachaAlbumCardBytes(uidKey, senderName, ev.GroupId);
                    if (SendCardBytes(ev, card, true)) { ev.ReplyText = null; return; }
                }
                catch { }
            }
            ev.ReplyText = fallback;
            return;
        }
        if (cl == "购买" || cl == "买" || cl == "buy")
        {
            ev.Handled = true;
            ev.MentionSender = true;
            ev.ReplyText = HandleBuySupply(uidKey, senderName, ev.GroupId, arg, out ev.HistoryNote);
            return;
        }
        if (cl == "行囊" || cl == "背包" || cl == "bag")
        {
            ev.Handled = true;
            ev.MentionSender = true;
            ev.HistoryNote = ViewReceipt(ev, "对方查看了自己的深海便携行囊。");
            string fallback = BuildBagText(uidKey, senderName, ev.GroupId);
            if (CanSendCardImage(ev))
            {
                try
                {
                    byte[] card = BuildBagCardBytes(uidKey, senderName, ev.GroupId);
                    if (SendCardBytes(ev, card, true)) { ev.ReplyText = null; return; }
                }
                catch { }
            }
            ev.ReplyText = fallback;
            return;
        }
        if (cl == "战绩" || cl == "生涯" || cl == "档案" || cl == "stats")
        {
            ev.Handled = true;
            ev.MentionSender = true;
            ev.HistoryNote = ViewReceipt(ev, "对方查看了自己的深海生涯战绩。");
            string fallback = BuildCareerText(uidKey, senderName, ev.GroupId);
            if (CanSendCardImage(ev))
            {
                try
                {
                    byte[] card = BuildCareerCardBytes(uidKey, senderName, ev.GroupId);
                    if (SendCardBytes(ev, card, true)) { ev.ReplyText = null; return; }
                }
                catch { }
            }
            ev.ReplyText = fallback;
            return;
        }
        if (cl == "助威" || cl == "加油" || cl == "打气" || cl == "cheer")
        {
            ev.Handled = true;
            ev.MentionSender = true;
            ev.ReplyText = HandleCheer(ev, uidKey, senderName, out ev.HistoryNote);
            return;
        }
        // 仅使用小卖部自己的管理员 QQ，不改变记忆系统的身份判定。
        if (cl == "发币" || cl == "扣币" || cl == "重置签到" || cl == "商店状态")
        {
            ev.Handled = true;
            if (!RequireShopAdmin(ev)) return;
            if (cl == "商店状态")
            {
                ev.ReplyText = BuildStatusText();
                ev.HistoryNote = ViewReceipt(ev, "管理员查看了商店运营状态。");
            }
            else if (cl == "重置签到")
                ev.ReplyText = HandleAdminResetSign(ev.GroupId, arg, out ev.HistoryNote);
            else
                ev.ReplyText = HandleAdminAdjustCoins(ev.GroupId, arg, cl == "发币", out ev.HistoryNote);
            return;
        }
    }

}
