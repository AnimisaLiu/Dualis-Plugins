using System;

public partial class YuyuShopPlugin
{
    static AbyssArc[] BuildExtraArcs()
    {
        return new AbyssArc[]
        {
            // ==================== 剧本 4：发光水母的黑市拍卖会（交涉/博弈风） ====================
            new AbyssArc
            {
                Title = "发光水母的黑市拍卖会",
                Opening = "深海热泉峡谷底下每逢新月便会张开流动集市，据传今夜的压轴拍品是沉没王室的星辉权杖与成箱金币筹码。",
                Goal = "混进荧光黑市连过六道关卡，千术赢走或暗偷金库里的皇室珍宝！",
                Acts = new StoryAct[]
                {
                    new StoryAct
                    {
                        Title = "暗礁入场暗门",
                        Location = "挂着紫光海葵暗号的火山岩狭缝",
                        Npc = "戴单边贝壳眼镜的海胆保镖头目",
                        Scene = "幽暗的火山缝隙透出里面喧闹的铜锣声，海胆保镖手里攥着一把带刺的银质入场牌，上下打量没有请帖的你们。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "冒充远洋富商随从套出今夜拍卖口令", Tag = "Talk", RiskBadge = "低危", BaseChance = 64,
                                SuccessCoins = 3, SuccessClues = 1, ClueNote = "黑市贵宾席拍主最贪高价稀奇货",
                                SuccessText = "海胆头目被你一口一个大老板哄得心花怒放，塞给你临时宾客赏钱与号牌！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "保镖一摸请帖纸边就发现了假货，反手甩出一把海胆刺！"
                            },
                            new EventOption
                            {
                                Label = "跟门口黄牛水母赌一把盲摸贝壳筹码", Tag = "Gamble", RiskBadge = "中危", BaseChance = 52,
                                SuccessCoins = 6,
                                SuccessText = "指尖居然精准抓出金边大贝！黄牛当场按双倍赔给你黑市代用币！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "抓出一手咬人寄居蟹，赔了面子还挨了保镖一记闷棍。"
                            },
                            new EventOption
                            {
                                Label = "混在搬运珊瑚酒桶的杂役队里进场", Tag = "Free", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1,
                                SuccessText = "扛着酒桶低头混进大厅侧廊，顺道捡起桶边一枚遗落的小费币。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "夜光筹码兑币台",
                        Location = "泛着淡紫冷光的珍珠贝壳兑币柜台",
                        Npc = "把八只脚全敲在算盘珠上的盲眼乌贼庄家",
                        Scene = "台面上整齐码着红蓝黑三色夜光筹码，兑币台角落那只标着「神秘盲拍盒」的木箱正微微透着遗物气息。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "打探后台贵宾清单记下大买家落脚点", Tag = "Scout", RiskBadge = "低危", BaseChance = 60,
                                SuccessCoins = 4, SuccessClues = 1, ClueNote = "三号贵宾室老板带了假金库钥匙进场",
                                SuccessText = "乌贼算盘响个不停的空档，你顺手瞄完了账本还拾走两枚废筹码。",
                                FailHp = 2, FailO2 = 1,
                                FailText = "一根乌贼腕足突然甩出来抽中手背，算盘珠砸得生疼。"
                            },
                            new EventOption
                            {
                                Label = "押上台面半碟碎珠对赌庄家手里那只盲拍盒", Tag = "Gamble", RiskBadge = "高危", BaseChance = 50,
                                SuccessCoins = 5, SuccessRelic = true,
                                SuccessText = "点数压过庄家一头！盲拍盒里不仅藏着筹码币，还有一件真货遗物！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "乌贼暗地多算了一颗珠子！赢没赢到还被台边铁栏震磕青了胳膊。"
                            },
                            new EventOption
                            {
                                Label = "去热泉休憩池边吸口新鲜过滤氧", Tag = "Rest", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1, SuccessHp = 2, SuccessO2 = 1,
                                SuccessText = "躲在气泡帘后面悄悄缓神回血，捞走池边一只被冲上来的贝壳币。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "黑市珍品长廊",
                        Location = "摆满深海沉船古玩与假牙化石的荧光玻璃廊",
                        Npc = "偷偷朝你们竖三根指头的戴帽海狸鉴宝师",
                        Scene = "走廊暗影里摆着贵重秘宝锁柜；鉴宝海狸贼眉鼠眼压低嗓门：「掏 10 枚鱼鱼币买断今夜压轴庄家的老底，稳赚不赔！」",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "装成内行挑出展柜赝品敲诈鉴宝封口费", Tag = "Talk", RiskBadge = "中危", BaseChance = 56,
                                SuccessCoins = 4, SuccessClues = 1, ClueNote = "压轴拍卖的星辉权杖暗藏假底匣",
                                SuccessText = "海狸吓得立刻塞来几枚黄金闭嘴费，还老实交出了真品机关情报。",
                                FailHp = 2, FailO2 = 1,
                                FailText = "鉴宝师冷笑拆穿你连珊瑚年份都念反了，放出一窝小电蟹把人赶出长廊！"
                            },
                            new EventOption
                            {
                                Label = "趁换展牌瞬间挑开珍品玻璃展示柜暗锁", Tag = "Lock", RiskBadge = "高危", BaseChance = 50,
                                SuccessCoins = 7,
                                SuccessText = "丝毫不拖泥带水！摸走两枚沉甸甸的镶宝展品塞进兜里。",
                                FailHp = 3, FailO2 = 1,
                                FailText = "展示柜红外光束触发电击网格，浑身麻酥酥退回走廊拐角！"
                            },
                            new EventOption
                            {
                                Label = "掏钱包10币买断鉴宝海狸手里的内部赌票", Tag = "WalletBet", RiskBadge = "以小博大", BaseChance = 54,
                                WalletCost = 10, SuccessCoins = 23, SuccessClues = 1, ClueNote = "赌票背面记着拍卖厅底板逃生阀号",
                                SuccessText = "海狸激动得直拍扁尾巴！真给你换出冷门头彩赔付包与金库底门密钥！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "赌票开奖那一刻发现印着上周作废日期！海狸早就脚底抹油溜了，血亏！"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "竞拍贵宾包厢",
                        Location = "垂着半透明荧光丝绒帘幕的高台二层包厢",
                        Npc = "半醉半醒、抱着遗物酒壶炫耀的灯笼鱼富豪",
                        Scene = "楼下拍卖锤声已经敲响前奏，灯笼鱼富豪醉醺醺把玩着那件能保命的神秘遗物，身旁红木箱还没上栓。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "顺着富豪吹牛话头灌醉它顺手拿走赏玩遗物", Tag = "Talk", RiskBadge = "中危", BaseChance = 56,
                                SuccessCoins = 4, SuccessRelic = true,
                                SuccessText = "富豪喝高了大笑着拍肩说「这件小玩具连带酒钱全赏你们啦」！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "灯笼鱼醉眼朦胧突然亮起强光眩晕闪！脑袋嗡地撞在包厢栏杆上。"
                            },
                            new EventOption
                            {
                                Label = "趁楼下敲锤噪音狠踹开富豪脚边红木钱箱", Tag = "Force", RiskBadge = "高危", BaseChance = 48,
                                SuccessCoins = 7,
                                SuccessText = "木箱崩裂露出一捧亮闪闪的竞拍金币，趁乱一扫而空！",
                                FailHp = 3, FailO2 = 1,
                                FailText = "箱边藏着警报贝壳骤然合拢夹住袖口，狼狈甩脱擦掉一大截血条。"
                            },
                            new EventOption
                            {
                                Label = "拉紧包厢绒帘躲进去喘匀气息换气瓶", Tag = "Rest", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1, SuccessHp = 2, SuccessO2 = 1,
                                SuccessText = "借着暗影躲进软垫深处稳住心率，顺手抠了枚掉进缝里的银币。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "幕后金库换班道",
                        Location = "喷着暖白色矿物质热泉泡的后场窄道",
                        Npc = "正在打哈欠核对押送货单的锤头鲨护卫",
                        Scene = "拍卖厅正门和后台账房只剩这一道铁网闸门相连，押送压轴权杖的金车刚好在门口停顿五秒。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "偷换货单编号卡死后台金库转运轨", Tag = "Lock", RiskBadge = "中危", BaseChance = 52,
                                SuccessCoins = 5, SuccessClues = 1, ClueNote = "拍卖台主灯熄灭三秒时全场锁柜都会解锁",
                                SuccessText = "轨道卡住一瞬间，顺手摸清总闸位置还捞走一叠货票津贴！",
                                FailHp = 3, FailO2 = 1,
                                FailText = "锤头鲨猛一回头横扫尾鳍，把人掀翻进滚烫热泉泡里！"
                            },
                            new EventOption
                            {
                                Label = "和护卫外围庄家对赌最后一手压轴竞价翻倍", Tag = "Gamble", RiskBadge = "高危", BaseChance = 46,
                                SuccessCoins = 8,
                                SuccessText = "鱼鱼悄咪咪托了庄家一尾巴！漂亮吃下大盘翻倍筹码！",
                                FailHp = 3, FailO2 = 2,
                                FailText = "庄家当场掀桌抓老千，顶着热流乱拳强行突围，呛了不少气泡！"
                            },
                            new EventOption
                            {
                                Label = "蹲进后台杂物水草筐调呼吸养足精神", Tag = "Rest", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1, SuccessHp = 2, SuccessO2 = 1,
                                SuccessText = "清静躲过一波换班，捡起筐里漏出来的一枚贝壳银币。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "火山穹顶压轴拍卖厅",
                        Location = "千万只发光水母浮在穹顶充当吊灯的圆形剧场",
                        Npc = "高举黄金拍卖槌的九爪发光水母大拍卖师",
                        Scene = "红丝绒高台正中旋转着今夜压轴秘宝「星辉权杖」！台下满座海妖，后台金库闪着刺眼金光。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "用黑市赌票与假底匣铁证坐庄反向收割全场", Tag = "Gamble", RiskBadge = "终局决胜", BaseChance = 28, BranchMatch = 3,
                                SuccessCoins = 21,
                                SuccessText = "一锤定音揭穿庄家洗牌套路！全场掌声雷动按赔率抬上整箱黄金赔款！",
                                FailHp = 5, FailO2 = 3,
                                FailText = "水母大拍卖师触须齐亮爆出万伏电弧，把你们连鱼带人轰飞出穹顶！"
                            },
                            new EventOption
                            {
                                Label = "趁主灯熄灭三秒撬开高台底座抢完金库就跑", Tag = "Lock", RiskBadge = "终局豪劫", BaseChance = 26, BranchMatch = 2,
                                SuccessCoins = 24,
                                SuccessText = "漆黑三秒内鱼鱼精准拉起你滑过暗门，怀里塞满整箱皇室筹码金块！",
                                FailHp = 5, FailO2 = 3,
                                FailText = "主灯提前半秒恢复！数十只发光水母包围上来，拼死撞开侧门才保住小命！"
                            },
                            new EventOption
                            {
                                Label = "拿着前期赢到的筹码兑换成现金悄然撤离", Tag = "Safe", RiskBadge = "必成·稳退", BaseChance = 0,
                                SuccessText = "见好就收绝不贪这最后一槌！安安稳稳顺热泉上浮洋流满载回港！"
                            }
                        }
                    }
                },
                MidNotes = new string[]
                {
                    "鉴宝师乖乖摊开了权杖底匣构造，你在台上十分主动。",
                    "你撬展柜偷走了高价展品，拍卖厅保安已悄悄提高警惕。",
                    "海狸卖给你的内部赌票背后赫然写着庄家致命把柄！"
                },
                EpilogueWin = "【真结局 · 深海千王】一战赢光黑市庄家整座金库，全海沟的水母都知道鱼鱼小队惹不起！",
                EpilogueHeist = "【惊天盗宝结局】灯亮时高台空空如也，你们早已抱着黄金权杖顺热流扬长而去！",
                EpilogueSafe = "【保底结局 · 见好就收的大玩家】在赌场最喧闹时悄然抽身套现，一分不亏全带走！",
                EpilogueBattered = "【狼狈突围】顶着发光水母的电弧雨冲出黑市峡谷，衣服冒着焦烟只剩零星碎币……"
            },

            // ==================== 剧本 5：沉眠巨鲸的腹中图书馆（侦查/续航风，第1幕稳拿遗物，第4幕可博大） ====================
            new AbyssArc
            {
                Title = "沉眠巨鲸的腹中图书馆",
                Opening = "活了千年的星辰巨鲸偶尔会张开鲸须吞下失传航海图，学者传说它腹中藏着一座漂浮的古代图书馆。",
                Goal = "在古鲸苏醒前穿过六层腹腔书海，带出珍贵星图或者绝密孤本！",
                Acts = new StoryAct[]
                {
                    new StoryAct
                    {
                        Title = "鲸须门廊浅涡",
                        Location = "如白玉琴弦般排开的百米巨大鲸须丛",
                        Npc = "正在打理浮游微光的古代领航灯笼鱼",
                        Scene = "温热海流伴着悠长低频呼吸轻轻穿过鲸须，入口珊瑚礁卡着一只镀金前人探索包，似乎封存着一件珍贵遗物。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "顺水流摸索卡在鲸须间的探索者遗物包", Tag = "Scout", RiskBadge = "中危", BaseChance = 60,
                                SuccessCoins = 3, SuccessRelic = true,
                                SuccessText = "防水油布还没腐坏！居然第一站就摸出古代探索币和一件护身遗物！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "巨鲸打了个小喷嚏，乱流直接把人拍在粗硬鲸须上撞青肩背。"
                            },
                            new EventOption
                            {
                                Label = "模仿巨鲸低频呼吸跟领航灯笼鱼套近乎", Tag = "Talk", RiskBadge = "中危", BaseChance = 58,
                                SuccessCoins = 4, SuccessClues = 1, ClueNote = "古鲸每隔两刻钟会安静沉睡，不许大声敲打",
                                SuccessText = "灯笼鱼摇着脑袋帮你照亮内道暗礁，顺嘴吐出两枚吞错的硬币！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "学走音的低频喉音吓坏了灯笼鱼，狠撞一下灯笼差点爆掉护镜！"
                            },
                            new EventOption
                            {
                                Label = "顺着顺流暗沟无声滑进前庭内部", Tag = "Free", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1,
                                SuccessText = "借着巨鲸缓慢吸气的温和流向滑入腹腔走廊，顺道拾走一枚沉水旧币。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "潮汐吞咽回道",
                        Location = "挂满防水羊皮卷与发光水苔的软壁长廊",
                        Npc = "抱着湿漉漉海图卷轴打瞌睡的海獭馆员",
                        Scene = "四周回荡着缓慢沉稳的心跳声，书架漂在水流中间，一座带黄铜锁扣的海图箱漂过你们手边。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "整理漂浮散落的航海图拼出安全书库路线", Tag = "Scout", RiskBadge = "低危", BaseChance = 60,
                                SuccessCoins = 4, SuccessClues = 1, ClueNote = "中心阅览厅的真藏书阁躲在漩涡正眼",
                                SuccessText = "拼好泛黄残卷发现捷径，夹页里还夹着古代水手留的黄金书签！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "图卷里窜出专啃羊皮的食纸盲虾，手指被咬了两口！"
                            },
                            new EventOption
                            {
                                Label = "挑开飘过手边的黄铜带锁海图箱", Tag = "Lock", RiskBadge = "中危", BaseChance = 52,
                                SuccessCoins = 6,
                                SuccessText = "细铜丝一挑锁舌跳开！整盒密封古航海银元顺利进账！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "箱盖被吸力突然合死，猛磕了手指还引来一小股逆向暗流。"
                            },
                            new EventOption
                            {
                                Label = "躲进半浮空的气泡穹顶歇口气调氧气", Tag = "Rest", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1, SuccessHp = 2, SuccessO2 = 1,
                                SuccessText = "这儿有天然积蓄的干净气室，喘顺这口气还在沙底捡起枚古钱。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "漂浮古卷阅览厅",
                        Location = "数百个玻璃漂流瓶书筒悬浮旋转的静谧大厅",
                        Npc = "戴着玻璃厚眼镜的幽灵老馆长",
                        Scene = "幽蓝水母灯悬在书架中央，老馆长对一切噪音零容忍，正轻声对着书册自言自语。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "轻手轻脚替老馆长归档散乱孤本换答谢", Tag = "Talk", RiskBadge = "中危", BaseChance = 58,
                                SuccessCoins = 4, SuccessClues = 1, ClueNote = "禁书夹层的星图真迹必须用干布裹着拿",
                                SuccessText = "老馆长满意点点头，送来几枚学士徽章币，并悄悄告知真迹收藏法则。",
                                FailHp = 2, FailO2 = 1,
                                FailText = "不小心把一本诗集插倒排了！馆长抡起黄铜镇纸追着敲脑袋！"
                            },
                            new EventOption
                            {
                                Label = "仔细排查所有漂流瓶底座寻找藏私金格", Tag = "Scout", RiskBadge = "中危", BaseChance = 52,
                                SuccessCoins = 6, SuccessClues = 1, ClueNote = "心跳共鸣室内有块活板直通星仪台",
                                SuccessText = "眼神贼尖发现三个伪装成重锤的金砖底座，美滋滋揣兜带走！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "拆瓶底时触动了防盗荧光墨水瓶，呛得半天睁不开眼。"
                            },
                            new EventOption
                            {
                                Label = "坐在空书桌角喝口热茶似的调匀呼吸", Tag = "Rest", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1, SuccessHp = 2, SuccessO2 = 1,
                                SuccessText = "静静听着巨鲸平稳的心跳节律恢复了活力，顺手捡一枚馆藏旧币。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "珊瑚禁书夹层",
                        Location = "书架尽头必须侧身钻入的发光珊瑚密室",
                        Npc = "缩在书盒里的古老机械星象蟹",
                        Scene = "密室四壁嵌满发光化石书页，中间有只锁严实了的秘宝遗物柜，旁边角落却蹲着那位「10币换真星图」的馆长私密弟子。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "排查机关石砖读取星辰巨鲸最安稳的心跳规律", Tag = "Scout", RiskBadge = "中危", BaseChance = 56,
                                SuccessCoins = 4, SuccessClues = 1, ClueNote = "巨鲸呼气长停三秒正是取书黄金空窗期",
                                SuccessText = "算出古鲸呼吸规律，还顺手从石砖缝扣出几片高价古代金叶！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "踩错了半格防盗地砖，机械星象蟹夹着铁钳凶狠扑了上来！"
                            },
                            new EventOption
                            {
                                Label = "撬开密室中央那只闪烁蓝光的星纹遗物柜", Tag = "Lock", RiskBadge = "高危", BaseChance = 48,
                                SuccessCoins = 6, SuccessRelic = true,
                                SuccessText = "星纹锁应声打开！除了一串古金币，还抱出一件极品稀有遗物！",
                                FailHp = 3, FailO2 = 1,
                                FailText = "柜体释放出震耳声波震退两人，浑身骨头差点散架！"
                            },
                            new EventOption
                            {
                                Label = "掏钱包10币跟私密弟子押注孤本真迹盲盒", Tag = "WalletBet", RiskBadge = "以小博大", BaseChance = 54,
                                WalletCost = 10, SuccessCoins = 23, SuccessClues = 1, ClueNote = "真迹盲盒夹页写明尾流闸手动解锁口令",
                                SuccessText = "居然一眼蒙中装满纯金古钞的孤本宝盒！里面还夹着尾流闸暗门秘钥！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "打开里面是一整匣白蚁啃空的木屑！10枚鱼鱼币全打水漂不说还被嘲笑一阵！"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "共鸣心室星仪台",
                        Location = "穹顶吊着巨大铜制浑天仪的心跳回音厅",
                        Npc = "随着心跳微微张合的巨大星图贝壳箱",
                        Scene = "整座图书馆开始微微震颤——千年巨鲸快要转醒翻身了！前面星仪台正浮着半截黄金日晷。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "稳住语速向馆长灵影借阅终幕通行许可", Tag = "Talk", RiskBadge = "中危", BaseChance = 54,
                                SuccessCoins = 5, SuccessClues = 1, ClueNote = "星图真本就在尾流闸正左方的铜筒里",
                                SuccessText = "老馆长感佩你们全程守礼，破例盖章发了大额研究补助金与准确坐标！",
                                FailHp = 3, FailO2 = 1,
                                FailText = "巨鲸一声长鸣打断对话，馆长灵影消散并掀起震荡波撞痛胸口。"
                            },
                            new EventOption
                            {
                                Label = "抢在古鲸翻身前把整座铜制星仪台黄金指针扳下", Tag = "Force", RiskBadge = "高危", BaseChance = 46,
                                SuccessCoins = 8,
                                SuccessText = "鱼鱼咬牙狠踹底座，纯金天体指针嘎嘣断落塞满背包！",
                                FailHp = 3, FailO2 = 2,
                                FailText = "整厅水流骤然倒卷砸在胸口，猛呛两口温海水氧罐红灯直闪！"
                            },
                            new EventOption
                            {
                                Label = "躲到心脏瓣膜避震凹处稳息备战", Tag = "Rest", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1, SuccessHp = 2, SuccessO2 = 1,
                                SuccessText = "稳住呼吸节奏没有浪费一丝体力，顺道拾走一块嵌在石壁的古代金币。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "古鲸苏醒前的尾流闸",
                        Location = "巨鲸即将摆尾吐水的巨大拱门泄流口",
                        Npc = "正在缓缓合拢的古代航海星图金库闸门",
                        Scene = "轰隆的深海心跳如战鼓炸响！金库大门前的黄金航图原版正随着上升水柱轻轻晃动——现在决定怎么收尾！",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "算准呼吸三秒空窗无伤摘走镇馆黄金星图", Tag = "Scout", RiskBadge = "终局决胜", BaseChance = 28, BranchMatch = 1,
                                SuccessCoins = 21,
                                SuccessText = "就在巨鲸吐气冲海的那一瞬抽走无价黄金星图，借着冲天水柱优雅冲出水面！",
                                FailHp = 5, FailO2 = 3,
                                FailText = "空窗期提前半拍结束！万斤涡流直接把你们翻滚着喷出深海！"
                            },
                            new EventOption
                            {
                                Label = "死死抱住沉甸甸的古代书海纯金镇库箱冲出", Tag = "Force", RiskBadge = "终局豪劫", BaseChance = 26, BranchMatch = 2,
                                SuccessCoins = 24,
                                SuccessText = "鱼鱼大鲸尾爆发逆流推背，两人死扛整只金库箱炸开水花升空暴富！",
                                FailHp = 5, FailO2 = 3,
                                FailText = "镇库箱卡在门闸缝隙差点把人拖留鲸腹，忍痛撒手拼命挣扎逃生！"
                            },
                            new EventOption
                            {
                                Label = "见鲸尾即将摆动立刻乘上升暖流安全退场", Tag = "Safe", RiskBadge = "必成·稳退", BaseChance = 0,
                                SuccessText = "带着满袋古钞和抄录完好的全部星图笔记，安安稳稳顺暖流游出鲸口！"
                            }
                        }
                    }
                },
                MidNotes = new string[]
                {
                    "你安静整理了古卷并记牢巨鲸呼吸节律，手头线索极准。",
                    "你靠硬实力撬开星纹锁拆走了星仪指针，大鲸已有苏醒征兆。",
                    "神秘弟子交出的孤本正写着尾流闸暗门的关键口令。"
                },
                EpilogueWin = "【真结局 · 千年鲸歌的见证者】黄金航海图惊艳岸上学者会，千金悬赏直接打满钱包！",
                EpilogueHeist = "【重金满载结局】那只沉甸甸的黄金书库箱砸得甲板直响，白米饭足够吃到明年！",
                EpilogueSafe = "【保底结局 · 从容的抄书客】趁古鲸彻底翻身前带着抄录全本与沿途金币安全逃离！",
                EpilogueBattered = "【惊险逃生】被千年巨鲸一个喷嚏狠狠冲出十里海沟，只捂着几枚残币爬上礁石……"
            },

            BuildClockworkLighthouseArc(),
            BuildSilentPearlArc()
        };
    }
}
