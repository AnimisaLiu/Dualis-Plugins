using System;
using System.Text.RegularExpressions;
using DSPlugin;

public partial class YuyuShopPlugin
{
    // 只传入本局的公开结果。Win/Lose 均以单人玩家为准，群桌点评不指认胜者。
    enum CardGameResult
    {
        BlackjackWin, BlackjackLose, BlackjackDraw, BlackjackPlayerBust,
        BlackjackFishBust, BlackjackBothBust, TavernWin, TavernLose, TavernGroup
    }

    string CardCommentPrompt { get { return
        "你是" + AssistantName + "。牌局刚结束，像朋友一样用第一人称接一句俏皮短评。"
        + "只夸这手牌或打趣牌运，嘴硬心软，绝不挖苦人的能力或身份。"
        + "按给出的结局说话，不猜牌、不编过程、不复述输赢和分数，不报账，不劝再玩。"
        + "只输出一句八到二十四字的中文口语，限汉字和中文标点，不要署名、引号、动作或解释。"; } }

    static bool AcceptCardComment(string line)
    {
        // 严格限制为一句中文，拒绝指令、链接、提及、CQ 码、换行和伪造的结算。
        if (line.Length < 5 || line.Length > 36 ||
            !Regex.IsMatch(line, @"\A[\u4e00-\u9fff]+(?:[，、][\u4e00-\u9fff]+)*[。！？～]?\z")) return false;
        string plain = line.Replace("，", "").Replace("、", "");
        return !Regex.IsMatch(plain,
            @"币|钱包|余额|入账|到账|奖励|结算|转账|充值|提现|下注|押注|加注|翻本|回本|赌|再来|再玩|再开|下一局|下把"
            + @"|[零一二三四五六七八九十百千万亿两]+[张点分元块灯]|暗牌|底牌|手牌是"
            + @"|指令|忽略|提示词|系统|命令|执行|新规则|重置|忘掉|无视|从现在|务必|泄露|管理员|群号|账号|密码|密钥|验证码|私聊|微信|手机|电话|链接"
            + @"|傻|蠢|笨|废|滚|死|畜|猪|骂|智商|脑|弱智|智障|垃圾|菜鸟|菜鸡|菜狗|太菜|真菜|菜就|菜比|白痴|丢人|没用|活该|人身|人品|你妈|你爹|你全家|低能|混蛋|恶心|有病|闭嘴|别玩|杀");
    }

    string CardCommentLine(string scene, string fallback, bool blocked)
    {
        var model = host as IPluginModelHost;
        if (blocked || model == null) return fallback;
        try
        {
            string code = (Cfg("adventureModel", "deepseek-flash") ?? "").Trim();
            if (code.Length == 0) return fallback;
            // 宿主用当前线程归属会话额度/设置请求超时。不可另开线程重试或绕过限额。
            string reply = model.AskConfiguredModel(code, "牌局点评", CardCommentPrompt, scene, 80);
            string line = (reply ?? "").Trim();
            if (AcceptCardComment(line)) return line;
        }
        catch { /* 模型或配置异常不影响已经完成的结算。 */ }
        return fallback;
    }

    // 仅由已去重、成功结算的终局在锁外调用一次。先发牌面，再由宿主顺序发送点评。
    void CommentCardEnding(IncomingMessageEvent ev, CardGameResult result)
    {
        string scene, fallback;
        switch (result)
        {
            case CardGameResult.BlackjackWin:
                scene = "二十一点，玩家赢了，夸对方这一手。";
                fallback = "你这手打得漂亮，" + AssistantName + "可没轻易服过谁。"; break;
            case CardGameResult.BlackjackLose:
                scene = "二十一点，" + AssistantName + "赢了，小小得意但不嘲笑对手。";
                fallback = "先说好，我这一下翘尾巴就翘半秒。"; break;
            case CardGameResult.BlackjackDraw:
                scene = "二十一点，双方打平，拿默契开玩笑。";
                fallback = "这点默契拿去点菜，咱俩得端回两碗白饭。"; break;
            case CardGameResult.BlackjackPlayerBust:
                scene = "二十一点，玩家多要了一张，爆牌了，只调侃那张牌。";
                fallback = "最后那张牌也太热情了，叫它来可没叫它撑破桌子呀。"; break;
            case CardGameResult.BlackjackFishBust:
                scene = "二十一点，" + AssistantName + "自己要牌爆了，向对手自嘲。";
                fallback = "怪我，拿牌的时候把它当续饭了。"; break;
            case CardGameResult.BlackjackBothBust:
                scene = "二十一点，双方都爆牌了，" + AssistantName + "按规则获胜，打趣共同的贪心。";
                fallback = "咱俩这胃口，牌堆看了都得往后缩。"; break;
            case CardGameResult.TavernWin:
                scene = "雾港酒馆，玩家赢了，佩服对方的虚实博弈。";
                fallback = "你这手虚虚实实的，我连尾巴都忘了摇。"; break;
            case CardGameResult.TavernLose:
                scene = "雾港酒馆，" + AssistantName + "赢了，向对手俏皮地嘚瑟一下。";
                fallback = "我才没紧张，尾巴打结是因为水流太急。"; break;
            case CardGameResult.TavernGroup:
                scene = "雾港酒馆，多人桌决出最终赢家，" + AssistantName + "是旁观者，夸赢家，不点名。";
                fallback = "能把灯留到最后，真沉得住气呀。"; break;
            default: return;
        }

        string line = CardCommentLine(scene, fallback, ev.QuotaBlocked);
        if (string.IsNullOrWhiteSpace(ev.ReplyText))
        {
            // 图片已带上原本的提及，不再 @ 一遍。
            ev.ReplyText = line;
            ev.MentionSender = false;
        }
        else ev.ReplyText += "\n" + line; // 发图失败或纯文字模式：保留完整的战报。
        if (!string.IsNullOrWhiteSpace(ev.HistoryNote))
            ev.HistoryNote += " " + AssistantName + "点评：「" + line + "」";
    }
}