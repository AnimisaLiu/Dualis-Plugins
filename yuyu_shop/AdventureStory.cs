using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;

public partial class YuyuShopPlugin
{
    const int AbyssRulesVersion = 7;
    const int AbyssFinalStep = 5; // 6 acts total: Step 0..5

    sealed class EventOption
    {
        public string Label, Tag, RiskBadge, SuccessText, FailText, ClueNote;
        public int BaseChance; // 0 = deterministic (no roll)
        public int WalletCost = 0, CoinCost = 0, HpCost = 0, O2Cost = 0;
        public int SuccessCoins = 0, SuccessClues = 0, SuccessHp = 0, SuccessO2 = 0, SuccessSpark = 0;
        public bool SuccessRelic = false, SuccessPotion = false;
        public int FailHp = 0, FailO2 = 0, FailCoinsLoss = 0;
        public int BranchMatch = 0;
    }

    sealed class StoryAct
    {
        public string Title, Location, Npc, Scene;
        public EventOption[] Options;
    }

    sealed class AbyssArc
    {
        public string Title, Opening, Goal;
        public StoryAct[] Acts;
        public string[] MidNotes;
        public string EpilogueWin, EpilogueHeist, EpilogueSafe, EpilogueBattered;
    }

    sealed class AbyssAnomalyDef
    {
        public int Id = 0;
        public string Name = "";
        public string ShortDesc = "";
        public Color Accent = Color.FromArgb(132, 198, 255);
    }

    static readonly AbyssAnomalyDef[] AbyssAnomalies = new AbyssAnomalyDef[]
    {
        new AbyssAnomalyDef { Id = 0, Name = "平静星海", ShortDesc = "海况平稳，所有检定与消耗维持标准规则", Accent = Color.FromArgb(132, 198, 255) },
        new AbyssAnomalyDef { Id = 1, Name = "暗流加速", ShortDesc = "第3幕起失手额外-1氧；高危/极危成功额外+2币", Accent = Color.FromArgb(84, 226, 212) },
        new AbyssAnomalyDef { Id = 2, Name = "黄金潮汐", ShortDesc = "每次成功摸宝额外+1币；失手扣体额外+1", Accent = Color.FromArgb(246, 206, 114) },
        new AbyssAnomalyDef { Id = 3, Name = "高压失温", ShortDesc = "强攻/撬锁检定-5%；休整/饭团额外+1体，稳退线索×2", Accent = Color.FromArgb(164, 188, 255) },
        new AbyssAnomalyDef { Id = 4, Name = "星辉顺流", ShortDesc = "开局多带1点灵光(共2点)；终局失手仅保10%战利品", Accent = Color.FromArgb(204, 162, 255) },
        new AbyssAnomalyDef { Id = 5, Name = "遗物漂流带", ShortDesc = "开局额外获赠1件随机遗物；全非休整检定-4%", Accent = Color.FromArgb(245, 148, 188) }
    };

    static readonly AbyssArc[] AbyssArcs = BuildCoreArcs().Concat(BuildExtraArcs()).ToArray();

    static AbyssArc[] BuildCoreArcs()
    {
        return new AbyssArc[]
        {
            // ==================== 剧本 0：沉船大厨的黄金菜单（均衡双分支） ====================
            new AbyssArc
            {
                Title = "沉船大厨的黄金菜单",
                Opening = "百年前载着皇家御厨与整船金餐具的游轮沉进海沟，谁能穿过幽灵厨房走上终席，就能打开主厨身后的黄金储藏室。",
                Goal = "穿过游轮六道舱室，通过或智取骷髅大厨的试菜盛宴！",
                Acts = new StoryAct[]
                {
                    new StoryAct
                    {
                        Title = "沉没头等舱走廊",
                        Location = "挂满褪色菜单铜牌的斜倾走廊",
                        Npc = "举着残破托盘的发光门童水母",
                        Scene = "浑浊海水在倾斜的红毯上方缓缓打旋，头等舱迎宾台的铜铃随着暗流发哑地轻晃，一道通往餐饮区的圆拱门半掩在珊瑚枝后面。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "拆下墙上的晚宴铜牌对暗号路线", Tag = "Scout", RiskBadge = "低危", BaseChance = 64,
                                SuccessCoins = 3, SuccessClues = 1, ClueNote = "头等舱贵宾席忌口甜腻酱汁",
                                SuccessText = "门童水母认出铜牌徽记，乖乖让开侧道，顺手塞回一枚生锈银餐叉与几枚小费硬币。",
                                FailHp = 2, FailO2 = 1,
                                FailText = "门童水母觉得你们没穿正装，甩开触手把人狠狠抽退回走廊柱旁。"
                            },
                            new EventOption
                            {
                                Label = "直接扒开贵宾候餐室的小费铜箱", Tag = "Force", RiskBadge = "中危", BaseChance = 52,
                                SuccessCoins = 5,
                                SuccessText = "箱锁哗啦崩开，沉在底层的纯银小费币丁零当啷滑进防水袋。",
                                FailHp = 3, FailO2 = 1,
                                FailText = "老式铜箱合叶猛然回弹，铁边重重磕青了小臂，水泡也被撞散一串。"
                            },
                            new EventOption
                            {
                                Label = "贴着踢脚线阴影悄声绕进下一层", Tag = "Free", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1,
                                SuccessText = "你们踩着绒毯边缘静静滑进暗门，顺手从侍应生衣兜里摸出碎银小费。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "倾斜的红酒品鉴室",
                        Location = "陈年橡木酒架倒成迷宫的深海酒窖",
                        Npc = "仍在擦拭空高脚杯的无头幽灵侍酒师",
                        Scene = "一排排百年封蜡酒瓶随船体倾角微微咯吱作响，吧台后那只镶银酒窖柜挂着铜锁，空气里仿佛还飘着陈酒与海盐混杂的气味。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "撬开吧台后方的镶银陈酿柜", Tag = "Lock", RiskBadge = "中危", BaseChance = 58,
                                SuccessCoins = 4, SuccessRelic = true,
                                SuccessText = "酒柜卡簧清脆弹开！里面除了零散银币，还压着一件带海运封签的稀有遗物。",
                                FailHp = 2, FailO2 = 1,
                                FailText = "酒柜整排玻璃瓶倾倒碎裂，碎瓷碴顺着水流割破了手套。"
                            },
                            new EventOption
                            {
                                Label = "跟幽灵侍酒师赌一瓶百年年份酒", Tag = "Gamble", RiskBadge = "高危", BaseChance = 50,
                                SuccessCoins = 7,
                                SuccessText = "侍酒师掀开木塞直呼懂行，从腰袋抓出一把金质品酒徽章作奖。",
                                FailHp = 2, FailO2 = 1,
                                FailText = "酒瓶早就灌满腐水！侍酒师冷笑一声举托盘敲在肩头。"
                            },
                            new EventOption
                            {
                                Label = "找回一罐密封汽水歇口气调呼吸", Tag = "Rest", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1, SuccessHp = 2, SuccessO2 = 1,
                                SuccessText = "躲进吧台死角舒缓一下急促的心跳，顺手拾走一枚垫桌角的旧币。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "幽灵后厨冷库",
                        Location = "结满莹白海霜的巨大冷链冷库",
                        Npc = "趴在砧板上打瞌睡的幽灵帮厨",
                        Scene = "冰壁背后泛着冷蓝幽光，一串串金海带与秘传香料挂在霜钩上，半掩的冷库登记本就压在帮厨胳膊底下。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "猫腰顺走主厨秘方笔记与金香料", Tag = "Scout", RiskBadge = "中危", BaseChance = 56,
                                SuccessCoins = 4, SuccessClues = 1, ClueNote = "冷库笔记标明主厨最怕甜味点心",
                                SuccessText = "指尖抽走油纸笔记，上面居然记着骷髅主厨怕甜食的致命习惯。",
                                FailHp = 2, FailO2 = 1,
                                FailText = "帮厨猛然挥勺砸在冰台上，飞溅的碎冰片划伤手臂还呛了一口冷水。"
                            },
                            new EventOption
                            {
                                Label = "硬抢帮厨锁在冰柜最深处的传家匣", Tag = "Force", RiskBadge = "高危", BaseChance = 50,
                                SuccessCoins = 6, SuccessRelic = true,
                                SuccessText = "冰柜大门被鱼鱼的鲸尾拍开，冷光中躺着金币和一件珍稀遗物！",
                                FailHp = 3, FailO2 = 1,
                                FailText = "冷库霜锁弹回，冻气顺着护目镜缝隙猛灌进来，浑身打了个冷颤。"
                            },
                            new EventOption
                            {
                                Label = "掏钱包10币贿赂帮厨套取金库暗格", Tag = "WalletBet", RiskBadge = "以小博大", BaseChance = 54,
                                WalletCost = 10, SuccessCoins = 23, SuccessClues = 1, ClueNote = "帮厨悄悄塞来主厨试菜暗号",
                                SuccessText = "帮厨见钱眼开，立刻掀起冰砖底座掏出偷藏的沉重金餐币袋，还低声说出主厨口令！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "帮厨收下硬币刚要开口，主厨查房铃声陡然响起！它把钱袋一揣躲进冰雾，血亏！"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "沉没甜品冷房",
                        Location = "缀满糖霜雕花但早已结成水晶礁的冰点间",
                        Npc = "正捧着融化奶油雕像垂泪的透明糕点师",
                        Scene = "长条大理石台上摆着整排失传的皇家蜜饯模具，甜品师正发愁最后那道试菜点心摆盘顺序。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "帮糕点师复原禁忌甜点摆盘套出菜单盲区", Tag = "Talk", RiskBadge = "中危", BaseChance = 58,
                                SuccessCoins = 4, SuccessClues = 1, ClueNote = "主厨遇到柑橘酸甜酱会当场打喷嚏失衡",
                                SuccessText = "糕点师感动地抹抹透明眼泪，把主厨的味觉弱点连同几枚银糖罐币塞进你兜里。",
                                FailHp = 2, FailO2 = 1,
                                FailText = "不小心碰倒冰糖塔，脆甜碎渣炸开砸得肩膀生疼！"
                            },
                            new EventOption
                            {
                                Label = "直接掀开陈列柜摸走整盘纯金翻糖模具", Tag = "Lock", RiskBadge = "高危", BaseChance = 50,
                                SuccessCoins = 7,
                                SuccessText = "玻璃罩被灵巧卸开，金闪闪的雕花模具叮当落入战利品囊！",
                                FailHp = 3, FailO2 = 1,
                                FailText = "糕点师尖叫着甩出冰冻奶油铲，正中面罩砸散一串气泡。"
                            },
                            new EventOption
                            {
                                Label = "啃一口冷藏完好的海盐蜂蜜曲奇补气", Tag = "Rest", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1, SuccessHp = 2, SuccessO2 = 1,
                                SuccessText = "居然还没坏！趁甜品师背身偷偷喘足气息，顺走一枚台角零钱。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "传菜升降井与火炉回廊",
                        Location = "仍在冒出诡异地热气泡的铜质火炉通道",
                        Npc = "自动巡逻的锈蚀铜锅盖傀儡",
                        Scene = "再往前就是皇家宴会厅了，但窄窄的传菜通道里排满左右晃动的传菜钩，滚烫的海底热泉从炉口一喷一吐。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "算准传菜钩节拍摸清宴会厅布防", Tag = "Lock", RiskBadge = "中危", BaseChance = 52,
                                SuccessCoins = 5, SuccessClues = 1, ClueNote = "宴会厅红帘后金库靠左第三格没上暗栓",
                                SuccessText = "趁傀儡转身躲进升降箱，摸到银制餐券，还看清了前面宴会厅的死角位置。",
                                FailHp = 3, FailO2 = 1,
                                FailText = "传菜铁钩擦肩而过把潜水服撕出一道口子，憋着气滚进角落。"
                            },
                            new EventOption
                            {
                                Label = "趁地热停歇抢下灶台上的纯金汤勺", Tag = "Force", RiskBadge = "高危", BaseChance = 46,
                                SuccessCoins = 8,
                                SuccessText = "硬顶着热浪把一串沉甸甸的金汤勺揣进战利品袋！",
                                FailHp = 3, FailO2 = 2,
                                FailText = "炉灶突然喷出一大股滚水柱，呛了好几口浑水才狼狈退回。"
                            },
                            new EventOption
                            {
                                Label = "躲进传菜暗箱原地调匀气息准备决战", Tag = "Rest", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1, SuccessHp = 2, SuccessO2 = 1,
                                SuccessText = "在木箱里稍微修整稳住呼吸，捡走箱角一枚小金币准备压轴硬仗。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "皇家黄金宴会厅",
                        Location = "吊灯熄灭却金光刺眼的百年主宴会厅",
                        Npc = "戴高厨帽、双爪敲着金勺的骷髅大厨",
                        Scene = "长桌尽头的红丝绒帘后便是沉船金库！骷髅大厨正把银盖一字排开，空洞眼窝直勾勾盯住闯入长厅的你们。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "拿冷库暗号与甜点绝招正面对决试菜", Tag = "Talk", RiskBadge = "终局决胜", BaseChance = 28, BranchMatch = 3,
                                SuccessCoins = 21,
                                SuccessText = "大厨被那套精准刁钻的点单彻底折服，骨骼咔哒散架行礼，亲自揭开黄金储藏室大门！",
                                FailHp = 5, FailO2 = 3,
                                FailText = "大厨判定这道试菜毫无灵魂，抡起巨型金平底锅连鱼带人轰飞进乱流！"
                            },
                            new EventOption
                            {
                                Label = "鱼鱼正面前去兜圈，自己潜入红帘盗金库", Tag = "Lock", RiskBadge = "终局豪劫", BaseChance = 26, BranchMatch = 2,
                                SuccessCoins = 24,
                                SuccessText = "趁大厨追着那条蓝色鲸尾满厅转圈的刹那，把红帘内成盒的金餐具全数扫空！",
                                FailHp = 5, FailO2 = 3,
                                FailText = "金库警报银铃猛然作响！大厨掀翻整张长桌追杀，千钧一发才挣脱门框！"
                            },
                            new EventOption
                            {
                                Label = "收好冷库情报与当前财宝见好就收返航", Tag = "Safe", RiskBadge = "必成·稳退", BaseChance = 0,
                                SuccessText = "你们趁骷髅大厨还没完全起身，顺着绳索把一路摸到的珍宝与菜单拓片妥善带回海面。"
                            }
                        }
                    }
                },
                MidNotes = new string[]
                {
                    "你记下了大厨厌恶甜酱与后厨动线的细节。",
                    "你在冷库用硬实力砸开了冰柜，大厨已警惕你的蛮力。",
                    "帮厨收了钱悄悄交出主厨口令与试菜破绽。"
                },
                EpilogueWin = "【真结局 · 深海食神】百年鬼厨甘拜下风，纯金餐具叮当作响塞满整只潜水囊！",
                EpilogueHeist = "【劫富结局 · 黄金大盗】宴会厅警铃在海沟回荡时，你们已经抱着金汤勺滑进上升洋流！",
                EpilogueSafe = "【保底结局 · 情报行家】不拿身家赌最后一口贪心，稳稳把前期摸到的财宝连菜单带回港！",
                EpilogueBattered = "【狼狈突围】被金锅盖擦着鼻尖追出宴会厅，险死还生只保住小半袋漏出来的碎金……"
            },

            // ==================== 剧本 1：珊瑚城邦的失窃星钟（中后段拿第2遗物） ====================
            new AbyssArc
            {
                Title = "珊瑚城邦的失窃星钟",
                Opening = "珊瑚城邦镇城之宝「星象水钟」一夜失踪，城主悬赏重金破案，但证人与城卫个个支支吾吾、似乎另有隐情。",
                Goal = "穿过城邦六处街区层层盘查线索，揪出真正把星钟藏进密室的内鬼！",
                Acts = new StoryAct[]
                {
                    new StoryAct
                    {
                        Title = "珊瑚城门报案处",
                        Location = "泛着微紫夜光石的城门口岗亭",
                        Npc = "急得直冒泡泡的海马巡卫队长",
                        Scene = "城门栏栅半放着，墙上还留有星钟底座被拖走时的几道深刮痕，海马队长一边核对巡逻簿一边直叹气。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "对照门口划痕与换班巡逻簿", Tag = "Scout", RiskBadge = "低危", BaseChance = 66,
                                SuccessCoins = 3, SuccessClues = 1, ClueNote = "昨晚三更后钟表作坊的灯亮过一刻钟",
                                SuccessText = "你在刮痕边缘找到一块钟表铜屑，海马队长当即拍出一小笔破案差旅费。",
                                FailHp = 2, FailO2 = 1,
                                FailText = "划痕早被潮水糊成一片，摸黑蹲查时还撞翻了岗亭珊瑚栏杆。"
                            },
                            new EventOption
                            {
                                Label = "顺着巡逻簿破绽套海马队长昨夜行踪", Tag = "Talk", RiskBadge = "中危", BaseChance = 56,
                                SuccessCoins = 4, SuccessClues = 1, ClueNote = "昨晚三更城门其实收到过城主手令免检放行",
                                SuccessText = "队长一时嘴快漏了内情，慌忙塞给你几枚封口茶水币。",
                                FailHp = 2, FailO2 = 1,
                                FailText = "海马队长恼羞成怒吹响警哨，硬是被盘问哨兵按着折腾了一通。"
                            },
                            new EventOption
                            {
                                Label = "跟巡卫打声招呼顺道摸进城墙内街", Tag = "Free", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1,
                                SuccessText = "趁他们交接班轻松进城，在门口悬赏栏边顺手领了点线人零钱。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "沉沙旧钟表作坊",
                        Location = "满屋停摆沙漏与铜制摆锤的工坊",
                        Npc = "躲在工作台底下发抖的发条小木偶学徒",
                        Scene = "昨夜星钟刚被劫走，这里的台钳上却还残留着新鲜研磨过的金色齿轮粉，桌角锁着一只工作日志铜盒。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "拆解台钳上的日志铜盒查清零件去向", Tag = "Lock", RiskBadge = "中危", BaseChance = 56,
                                SuccessCoins = 4, SuccessRelic = true,
                                SuccessText = "铜盒锁芯一挑即开，除了作坊零钱，还藏着师父留下的护身遗物。",
                                FailHp = 2, FailO2 = 1,
                                FailText = "盒子内置反冲发条突然弹开，锋利铜片划伤了手指！"
                            },
                            new EventOption
                            {
                                Label = "逼问发条学徒交出黑市销赃地址", Tag = "Gamble", RiskBadge = "高危", BaseChance = 48,
                                SuccessCoins = 7,
                                SuccessText = "小木偶吓得吱哇乱叫，交出偷攒的赏金袋和销赃单。",
                                FailHp = 2, FailO2 = 1,
                                FailText = "学徒拉动工作台机关释放出一大团防身墨雾，逃跑时猛撞门柱。"
                            },
                            new EventOption
                            {
                                Label = "顺着工坊气孔补满气罐冷静整理笔记", Tag = "Rest", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1, SuccessHp = 2, SuccessO2 = 1,
                                SuccessText = "工坊的过滤气阀居然还通着清凉氧气，顺便在桌面扫了一枚废旧金币。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "潮汐钟表广场",
                        Location = "两座巨型日晷交错投下阴影的集市广场",
                        Npc = "互相指着鼻子对骂的发条摊主与盲眼老海龟",
                        Scene = "广场正中挤满围观海族，发条摊主咬定昨晚看见老海龟搬过星钟底座，老海龟却慢悠悠晃着拐杖冷笑。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "逐句比对两人证词里的潮汐时间破绽", Tag = "Scout", RiskBadge = "中危", BaseChance = 56,
                                SuccessCoins = 4, SuccessClues = 1, ClueNote = "摊主的校准怀表慢了整整半小时",
                                SuccessText = "当众戳穿发条摊主表盘上人为拨慢的刻度，围观海众一阵喝彩打赏！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "摊主反咬一口煽动围观海蟹挡路，乱推搡中挨了一阵闷撞。"
                            },
                            new EventOption
                            {
                                Label = "趁两人拌嘴掀翻发条摊位的暗门锁箱", Tag = "Force", RiskBadge = "高危", BaseChance = 48,
                                SuccessCoins = 7,
                                SuccessText = "暗箱一脚踢裂，里面的私房走私金贝全进了防水袋！",
                                FailHp = 3, FailO2 = 1,
                                FailText = "护摊的几只机械寄居蟹冲出来咬住靴筒，费了好大劲才甩脱。"
                            },
                            new EventOption
                            {
                                Label = "私下掏钱包10币塞给盲眼老海龟问黑幕", Tag = "WalletBet", RiskBadge = "以小博大", BaseChance = 54,
                                WalletCost = 10, SuccessCoins = 23, SuccessClues = 1, ClueNote = "老海龟指明了幕后黑手就在城主密室",
                                SuccessText = "老海龟捏捏金币厚度嘿嘿一笑，不但吐出内鬼真名，还摸出一包前夜捡到的赏金大币包！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "老海龟刚把币收进龟壳就大喊抓行贿的！害你们顶着城卫追捕满场逃窜，血亏！"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "城主议事暗廊",
                        Location = "挂满历任城主水银画像的低矮石廊",
                        Npc = "正在用抹布擦去密门泥印的管家章鱼",
                        Scene = "密室水闸就在画像后方，管家章鱼八只触手各揣一串银钥匙，眼神闪烁地盯着你们。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "出示作坊和广场证据让管家章鱼坦白", Tag = "Talk", RiskBadge = "中危", BaseChance = 56,
                                SuccessCoins = 4, SuccessClues = 1, ClueNote = "城主密室的星钟底座装在假柱子里",
                                SuccessText = "章鱼管家八只触手一抖，立刻画下密室平面图连带几枚封口币交出来。",
                                FailHp = 2, FailO2 = 1,
                                FailText = "管家一口咬定你们诬告，喷出大片墨汁还拿黄铜钥匙抽在面罩上。"
                            },
                            new EventOption
                            {
                                Label = "从背后擒住章鱼触手抢走画像后铁匣", Tag = "Force", RiskBadge = "高危", BaseChance = 48,
                                SuccessCoins = 6, SuccessRelic = true,
                                SuccessText = "暗格铁匣被硬生生扯开，里面封着重金酬劳与一件极罕见的秘宝遗物！",
                                FailHp = 3, FailO2 = 1,
                                FailText = "章鱼顺势缠住氧管狠拽了一把，狼狈挣脱时浑身青紫！"
                            },
                            new EventOption
                            {
                                Label = "溜进档案小室整理证物顺便换换气", Tag = "Rest", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1, SuccessHp = 2, SuccessO2 = 1,
                                SuccessText = "档案室通风管道风力十足，顺便捡起地上没人要的铜勋章币。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "倒转齿轮水闸道",
                        Location = "巨大铜齿轮咬合转动的地下蓄水暗渠",
                        Npc = "按错误韵律卡死的几尊青铜守钟卫兵",
                        Scene = "再往下就是钟楼核心密室！这里齿轮咬合声震耳欲聋，稍有差池就会被倒灌水闸卷进深井。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "挑准反向齿距破开密道气密门", Tag = "Lock", RiskBadge = "中危", BaseChance = 52,
                                SuccessCoins = 5, SuccessClues = 1, ClueNote = "密室钟摆每响三声会露一次控制拉杆",
                                SuccessText = "铁闸缓缓滑开，通道壁龛里还放着前任调查员留下的银币补给袋。",
                                FailHp = 3, FailO2 = 1,
                                FailText = "闸门卡了一半骤然下坠，手肘擦着齿轮边才勉强钻过。"
                            },
                            new EventOption
                            {
                                Label = "趁卫兵卡死拆下它们臂上的黄金报时徽记", Tag = "Scout", RiskBadge = "高危", BaseChance = 48,
                                SuccessCoins = 7, SuccessClues = 1, ClueNote = "钟楼密室主电源就在底座左后方",
                                SuccessText = "不仅顺手抠出精纯金徽记，还在铭牌背面看清了密室机关布线图！",
                                FailHp = 3, FailO2 = 2,
                                FailText = "卫兵突然重启抡出铜矛！躲避不及被水压和长柄震得喘不过气。"
                            },
                            new EventOption
                            {
                                Label = "躲进检修气囊室调息检查证物", Tag = "Rest", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1, SuccessHp = 2, SuccessO2 = 1,
                                SuccessText = "躲在干燥石室换口气定定神，捡起脚边一枚掉落的工匠银币。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "珊瑚城钟楼密室",
                        Location = "挂着逆行星盘的巨型密室",
                        Npc = "披着黑披风、正把星钟装箱的幕后操盘手",
                        Scene = "镇城星象水钟就在头顶倒转，黑影身前架着一只塞满金齿轮的大箱，只要最后一口封箱就再也追不回来了！",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "抛出证据当场揭穿内鬼并夺回完整星钟", Tag = "Talk", RiskBadge = "终局决胜", BaseChance = 28, BranchMatch = 1,
                                SuccessCoins = 21,
                                SuccessText = "证据链啪啪砸实！城卫闻声破门擒贼，城主亲自捧上满袋悬赏金币！",
                                FailHp = 5, FailO2 = 3,
                                FailText = "黑影扯断星钟主发条引爆震荡水浪，你们勉强护着脑袋被震出钟楼！"
                            },
                            new EventOption
                            {
                                Label = "趁黑影封箱空档直接卷走一旁黄金齿轮箱", Tag = "Lock", RiskBadge = "终局豪劫", BaseChance = 26, BranchMatch = 2,
                                SuccessCoins = 24,
                                SuccessText = "管谁真凶呀！鱼鱼一尾掩护烟雾，你们抱起金齿轮箱沿排水暗管滑走大赚一笔！",
                                FailHp = 5, FailO2 = 3,
                                FailText = "机关钟摆横扫腰际，重箱脱手掉进深坑，只能含泪脱身！"
                            },
                            new EventOption
                            {
                                Label = "护紧手头线索原件直接上浮交案领赏", Tag = "Safe", RiskBadge = "必成·稳退", BaseChance = 0,
                                SuccessText = "你们趁密室机关尚未封死，携着一路证据和零钱稳妥浮回海岸！"
                            }
                        }
                    }
                },
                MidNotes = new string[]
                {
                    "你当众揪住了时间差破绽，手头证词链十分扎实。",
                    "你在广场砸开了黑金暗箱，钟楼方面已风声鹤唳。",
                    "老海龟悄悄透露的密室人影正隐约出现在前方。"
                },
                EpilogueWin = "【真结局 · 海底大侦探】星象水钟重新敲响整片珊瑚海，城邦悬赏全部落袋！",
                EpilogueHeist = "【黑吃黑结局 · 齿轮大亨】钟楼警报响成一团时，你们已经把金齿轮卖了个好价钱！",
                EpilogueSafe = "【稳健结局 · 王牌线人】全须全尾携证物返航，稳赚这趟安全赏金！",
                EpilogueBattered = "【带伤撤退】被发条暗器追着滚出钟楼密室，战利品颠散了大半，惨兮兮浮出海面……"
            },

            BuildRadioDistressArc(),
            BuildGhostFleetArc()
        };
    }

    static string VoyageArcTitle(Voyage v)
    {
        if (v != null && v.RulesVersion >= AbyssRulesVersion && v.CaseIndex >= 0 && v.CaseIndex < AbyssArcs.Length)
            return AbyssArcs[v.CaseIndex].Title;
        return "深海秘航";
    }

    static StoryAct CurrentStoryAct(Voyage v)
    {
        var arc = AbyssArcs[Math.Abs(v.CaseIndex) % AbyssArcs.Length];
        int idx = Math.Max(0, Math.Min(arc.Acts.Length - 1, v.Step));
        return arc.Acts[idx];
    }

    static AbyssAnomalyDef CurrentAnomaly(Voyage v)
    {
        int id = v != null ? Math.Abs(v.AnomalyId) % AbyssAnomalies.Length : 0;
        return AbyssAnomalies[id];
    }

    void AssignArc(UserAccount account, Voyage v)
    {
        int total = AbyssArcs.Length;
        if (account.CaseHistory == null) account.CaseHistory = new List<int>();
        int last = account.CaseHistory.Count > 0 ? account.CaseHistory[account.CaseHistory.Count - 1] : -1;
        var available = Enumerable.Range(0, total).Except(account.CaseHistory).ToList();
        if (available.Count == 0)
        {
            account.CaseHistory.Clear();
            available = Enumerable.Range(0, total).Where(i => i != last).ToList();
            if (available.Count == 0) available = Enumerable.Range(0, total).ToList();
        }
        int selected = available[rng.Next(available.Count)];
        account.CaseHistory.Add(selected);
        v.CaseIndex = selected;
        v.UsedEvents = 0;
        v.EventId = 0;
        v.StoryLog = new List<string>();
        v.Evidence = new List<string>();
        v.FreeformLog = new List<string>();
        v.CheeredBy = new List<string>();
        if (v.Relics == null) v.Relics = new List<string>();
    }

    static string ConditionMood(Voyage v)
    {
        int hMax = HealthMax(v);
        int oMax = OxygenMax(v);
        string hpDesc = v.Health <= 3 ? "伤痕累累、动作明显发沉" : (v.Health <= hMax / 2 ? "挂了点彩、还撑得住" : "精神抖擞、状态不错");
        string o2Desc = v.Oxygen <= 1 ? "氧气见底、喉咙发紧急得直冒气泡" : (v.Oxygen <= Math.Max(2, oMax / 2) ? "呼吸有些急促" : "供氧充足");
        return hpDesc + "，" + o2Desc;
    }

    static string BuildCaseScene(Voyage v, string lastOutcome, string nextBeat)
    {
        var text = new StringBuilder();
        var arc = AbyssArcs[Math.Abs(v.CaseIndex) % AbyssArcs.Length];
        var anom = CurrentAnomaly(v);
        text.AppendLine("当前剧目：《" + arc.Title + "》（" + arc.Goal + "）");
        text.AppendLine("本局海况异象：【" + anom.Name + "】（" + anom.ShortDesc + "）");
        text.AppendLine("体感状态：" + ConditionMood(v));
        if (v.StarSandActive || v.CheerBonus > 0)
            text.AppendLine("当前加持：" + (v.StarSandActive ? "幸运星砂正泛着微光；" : "") + (v.CheerBonus > 0 ? "群友正在水面热烈助威打气" : ""));
        if (v.Relics != null && v.Relics.Count > 0)
            text.AppendLine("携带遗物：" + string.Join("、", v.Relics.ToArray()));
        if (v.Evidence != null && v.Evidence.Count > 0)
        {
            int from = Math.Max(0, v.Evidence.Count - 3);
            text.AppendLine("已知线索：" + string.Join("；", v.Evidence.Skip(from).ToArray()));
        }
        if (v.StoryLog != null && v.StoryLog.Count > 0)
        {
            int from = Math.Max(0, v.StoryLog.Count - 2);
            text.AppendLine("前情脉络：" + string.Join(" -> ", v.StoryLog.Skip(from).ToArray()));
        }
        if (!string.IsNullOrWhiteSpace(lastOutcome))
            text.AppendLine("刚刚发生的真实结果（必须紧扣，不准篡改或脑补不存在的道具）：" + lastOutcome);
        if (!string.IsNullOrWhiteSpace(nextBeat))
            text.AppendLine("眼前衔接的场景与人物：" + nextBeat);
        if (!string.IsNullOrWhiteSpace(v.LastNarration))
            text.AppendLine("上一幕口吻参考（请换新鲜切入，别复读括号动作）：" + v.LastNarration);
        return text.ToString().TrimEnd();
    }
}
