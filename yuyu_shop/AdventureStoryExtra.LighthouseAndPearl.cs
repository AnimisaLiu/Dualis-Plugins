using System;

public partial class YuyuShopPlugin
{
            // ==================== 剧本 6：机械灯塔的逆流齿轮阵（硬核撬锁强攻，第5幕压轴加注） ====================
    static AbyssArc BuildClockworkLighthouseArc()
    {
            return new AbyssArc
            {
                Title = "机械灯塔的逆流齿轮阵",
                Opening = "沉入海沟百年的黄金灯塔昨晚突然重新点亮旋转光束！传说塔顶聚光穹顶下仍封着一箱未发的守塔人发条年金。",
                Goal = "硬闯六层机械蒸汽灯塔机关，撬开主发条或抢出黄金聚光核！",
                Acts = new StoryAct[]
                {
                    new StoryAct
                    {
                        Title = "涡流塔基水闸",
                        Location = "被巨大锈铁闸门封死的八角石塔底座",
                        Npc = "亮着「投 10 币核验守塔人年金」的门禁发条终端",
                        Scene = "强涡流绕着石塔呼呼旋转，塔基水闸锁着三重齿轮锁，旁边居然亮着台老式「10币发条年金开门终端」——进门就先博一把吗？",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "拧开机械锁盘读出主塔当年检修路线图", Tag = "Lock", RiskBadge = "低危", BaseChance = 64,
                                SuccessCoins = 3, SuccessClues = 1, ClueNote = "灯塔核心主发条只吃逆时针半圈拨动",
                                SuccessText = "机械卡齿嗒嗒跳动归位，锁格里滚出一小袋守塔人备用银币！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "锁环卡死瞬间震出一股急流，把面罩拍在锈铁柱上！"
                            },
                            new EventOption
                            {
                                Label = "直接扳断配电箱铜栓抢走纯铜稳压块", Tag = "Force", RiskBadge = "中危", BaseChance = 54,
                                SuccessCoins = 5,
                                SuccessText = "铜块啪叽拆断到手，这品相黑市收货绝对高价！",
                                FailHp = 3, FailO2 = 1,
                                FailText = "配电箱弹出高压气阀水箭，正撞在腰肋生生擦破一块！"
                            },
                            new EventOption
                            {
                                Label = "掏钱包10币塞进塔基发条年金终端兑换百年红利", Tag = "WalletBet", RiskBadge = "以小博大", BaseChance = 54,
                                WalletCost = 10, SuccessCoins = 23, SuccessClues = 1, ClueNote = "凭条打出了塔顶聚光核心保险箱直通码",
                                SuccessText = "老终端哗啦响彻底座！吐出厚厚一叠百年累计年金币加核心保险密匙！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "机器吞币转了半圈直接卡出一条「逾期百年作废」，不仅白丢10币还挨了一股蒸汽！"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "生锈钟摆升降井",
                        Location = "数十条铁链倒挂半空、摆锤轰鸣的竖井",
                        Npc = "随着摆锤卡点自动弹开的发条工具箱",
                        Scene = "巨大的铁摆锤三秒一晃掠过眼前，井壁上挂着一只标注「应急遗物盒」的黄铜维修柜。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "趁摆锤荡过去那秒撬开黄铜维修遗物柜", Tag = "Lock", RiskBadge = "中危", BaseChance = 58,
                                SuccessCoins = 4, SuccessRelic = true,
                                SuccessText = "卡点卡得丝滑无比！不仅拾到零散币，更抱出一件精良遗物！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "迟疑了半息！大铁锤擦肩呼啸掠过，气流掀翻了氧气罐！"
                            },
                            new EventOption
                            {
                                Label = "用铁钩硬拽井壁上悬着的重金配重块", Tag = "Force", RiskBadge = "高危", BaseChance = 50,
                                SuccessCoins = 7,
                                SuccessText = "金配重块砸进帆布袋里，沉得尾巴都要用力摆才浮得住！",
                                FailHp = 3, FailO2 = 1,
                                FailText = "配重链崩断反弹横扫胳膊，疼得直抽冷气！"
                            },
                            new EventOption
                            {
                                Label = "挤进升降井检修壁龛躲开摆锤调息", Tag = "Rest", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1, SuccessHp = 2, SuccessO2 = 1,
                                SuccessText = "安静避过几轮凶险铁锤，顺手清理工具盘捡起一枚工匠铜币。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "高压蒸汽调压室",
                        Location = "铜管密布、不时嗤嗤冒出白热气泡的轮机层",
                        Npc = "胸口亮着锅炉红灯的老式机械守卫",
                        Scene = "机械守卫死死守着炉芯暗盒，而蒸汽阀上方贴着半张泛黄的密码图纸。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "抄下锅炉气压表上刻着的塔顶紧急停机码", Tag = "Scout", RiskBadge = "中危", BaseChance = 56,
                                SuccessCoins = 4, SuccessClues = 1, ClueNote = "塔顶聚光核外罩有三颗隐蔽冷却扣",
                                SuccessText = "一眼认出停机规律并掏走气压表内藏的津贴币！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "高温铜管嗤地喷出滚水泡，烫红了护腕手背！"
                            },
                            new EventOption
                            {
                                Label = "鱼鱼一尾巴掀翻蒸汽守卫强夺炉芯遗物匣", Tag = "Force", RiskBadge = "高危", BaseChance = 48,
                                SuccessCoins = 6, SuccessRelic = true,
                                SuccessText = "漂亮一击放倒铁皮卫兵！当场拆出金条配件加一件珍稀遗物！",
                                FailHp = 3, FailO2 = 1,
                                FailText = "守卫铁臂重锤甩出一击！被硬碰硬震退三步憋得险些吐气。"
                            },
                            new EventOption
                            {
                                Label = "关小分气阀靠进干燥散热窗下换口气", Tag = "Rest", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1, SuccessHp = 2, SuccessO2 = 1,
                                SuccessText = "在干爽暖风旁边喘顺呼吸，顺带摸一枚窗台上卡着的纪念币。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "镜面折射回廊",
                        Location = "四周嵌满纯银凸面聚光镜的迷宫通道",
                        Npc = "随光线折射反复游移的三道机械反光哨兵",
                        Scene = "高纯度镜框镶着一圈真金花边，中央转盘锁只要拨对角度就能打开守塔人藏宝格。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "顺着凸面镜反光路径拆解中心密码锁盘", Tag = "Lock", RiskBadge = "中危", BaseChance = 54,
                                SuccessCoins = 5, SuccessClues = 1, ClueNote = "聚光穹顶的黄金透镜底座朝东偏十五度",
                                SuccessText = "光线汇聚叮一声打开暗格！取出一叠守塔补贴券和穹顶密钥！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "光束射偏触发聚热反烧！面罩边沿差点烤焦。"
                            },
                            new EventOption
                            {
                                Label = "抡起铁撬棍把镜框边整圈纯金饰条砸下来", Tag = "Force", RiskBadge = "高危", BaseChance = 48,
                                SuccessCoins = 7,
                                SuccessText = "一撬一个准！沉甸甸的纯金包边一条条进袋！",
                                FailHp = 3, FailO2 = 1,
                                FailText = "镜面碎裂炸出强刺眼光芒，机械哨兵趁黑撞上胸口！"
                            },
                            new EventOption
                            {
                                Label = "蹲到死角盲区包扎手指调整面罩气密性", Tag = "Rest", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1, SuccessHp = 2, SuccessO2 = 1,
                                SuccessText = "光照盲区极其隐蔽安全，趁机回复状态还摸到一枚掉落的金扣。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "主发条核心机房",
                        Location = "巨大黄金飞轮呼呼作响、震得鞋底发麻的中枢层",
                        Npc = "高速咬合的塔顶总闸齿轮组",
                        Scene = "再上一步就是塔顶暴风聚光穹顶！前面主飞轮震得人头皮发麻，旁边有处紧闭的减压隔舱可以喘口气整装。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "细拨发条棘轮精准解除塔顶最高戒备防护", Tag = "Lock", RiskBadge = "中危", BaseChance = 52,
                                SuccessCoins = 5, SuccessClues = 1, ClueNote = "最后总闸必须用双锁同步拉下",
                                SuccessText = "隆隆齿轮声忽然转为悦耳轻鸣，机房喷出津贴币并关闭塔顶警报！",
                                FailHp = 3, FailO2 = 1,
                                FailText = "手一抖棘轮反向卡飞，铁片割开潜水服灌了一股冰水。"
                            },
                            new EventOption
                            {
                                Label = "硬抢飞轮箱底下封存着的整块黄金平衡锤", Tag = "Force", RiskBadge = "高危", BaseChance = 46,
                                SuccessCoins = 8,
                                SuccessText = "惊险夺走重金飞轮锤！这么大块金子拿出去绝对震翻全场！",
                                FailHp = 3, FailO2 = 2,
                                FailText = "高速转轴擦过脚踝狠拽了一把！重伤退开猛掉两口氧气！"
                            },
                            new EventOption
                            {
                                Label = "躲进主发条减压隔舱调匀呼吸检查装备", Tag = "Rest", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1, SuccessHp = 2, SuccessO2 = 1,
                                SuccessText = "隔舱挡住了飞轮轰鸣，喘匀气摸出一枚掉在地板缝里的纪念铜币，整装准备冲顶！"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "塔顶暴风聚光穹顶",
                        Location = "深海乱流环绕、光芒刺破海沟的玻璃穹顶之巅",
                        Npc = "镇守灯塔中央的高速旋转黄金聚光核心机",
                        Scene = "穹顶内正中央亮如白昼！左边是锁死百年的守塔人年金保险箱，右边是价值连城的黄金聚光核心。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "用密钥拆开百年守塔人年金箱拿走合法继承赏", Tag = "Lock", RiskBadge = "终局决胜", BaseChance = 28, BranchMatch = 1,
                                SuccessCoins = 21,
                                SuccessText = "清脆的齿轮落锁声中保险箱自动滑开，百年黄金津贴齐刷刷归入你们囊中！",
                                FailHp = 5, FailO2 = 3,
                                FailText = "密码触发反锁机械臂横扫穹顶！直接被扫出碎玻璃外！"
                            },
                            new EventOption
                            {
                                Label = "关闸瞬间硬生生连底座拆走黄金聚光大核心", Tag = "Force", RiskBadge = "终局豪劫", BaseChance = 26, BranchMatch = 2,
                                SuccessCoins = 24,
                                SuccessText = "整座灯塔光束瞬间熄灭的刹那，你们抱起亮瞎眼的金球飞速降落逃遁！",
                                FailHp = 5, FailO2 = 3,
                                FailText = "暴风涡流灌入裂口！抱稳自己差点没被甩飞到无底深渊！"
                            },
                            new EventOption
                            {
                                Label = "停在安全回廊见好就收抓紧救生浮标升空", Tag = "Safe", RiskBadge = "必成·稳退", BaseChance = 0,
                                SuccessText = "没跟塔顶最后一只大铁兽硬碰硬，把机械塔沿途拆出来的好货全部妥妥带回！"
                            }
                        }
                    }
                },
                MidNotes = new string[]
                {
                    "你靠精湛机械手艺一路解开蒸汽与镜面机关。",
                    "一路硬拆过去把机房砸得叮当响，塔顶防护格外死硬。",
                    "你走谨慎检修路线在调压室稳住了状态，攒足精神迎战塔顶！"
                },
                EpilogueWin = "【真结局 · 百年灯塔新主】百年年金一丝不差悉数提现，黄金灯塔在你们身后温暖闪耀！",
                EpilogueHeist = "【神偷王结局】怀里的黄金聚光核心亮得能当手电用，回头能换一艘豪华大船！",
                EpilogueSafe = "【保底结局 · 聪明的技术官】懂得见好就收，袋里的铜稳压块和年金券照样够回本大赚！",
                EpilogueBattered = "【带伤降落】被塔顶暴风蒸汽掀翻下来，勉强扣住一点碎零件逃回岸边……"
            };
    }

            // ==================== 剧本 7：人鱼歌姬的失声珍珠剧场（第3&第5幕双遗物点，浪漫剧场风） ====================
    static AbyssArc BuildSilentPearlArc()
    {
            return new AbyssArc
            {
                Title = "人鱼歌姬的失声珍珠剧场",
                Opening = "沉入海沟的大贝壳歌剧院传出无声啜泣，听说谁能找回失声歌姬遗失的三枚共鸣真珠，就能获得整箱谢幕黄金礼盒。",
                Goal = "穿行剧场幕前幕后六处舞台机关，夺回真珠或盗空剧场后台金库！",
                Acts = new StoryAct[]
                {
                    new StoryAct
                    {
                        Title = "碎珠化妆间长廊",
                        Location = "缀满珍珠链与碎裂梳妆镜的珊瑚走廊",
                        Npc = "对着镜子拼命练嘴型的珍珠小侍女鱼",
                        Scene = "化妆台上到处是散落的首饰盒，角落一本演员曲目单折角夹着后台通行暗语。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "翻看梳妆台上的歌剧曲目单查清演出破绽", Tag = "Scout", RiskBadge = "低危", BaseChance = 64,
                                SuccessCoins = 3, SuccessClues = 1, ClueNote = "今夜第二幕曲谱被人恶意调高了一个八度",
                                SuccessText = "抓出曲谱被篡改的关键证据，小侍女递来一撮赏银饰零钱！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "一面镜子倒塌崩裂，镜框铁角正砸中肩头！"
                            },
                            new EventOption
                            {
                                Label = "安慰小侍女鱼问出失声那晚后台可疑人影", Tag = "Talk", RiskBadge = "中危", BaseChance = 58,
                                SuccessCoins = 4, SuccessClues = 1, ClueNote = "假面指挥官当晚带走过共鸣珍珠盒",
                                SuccessText = "侍女小声说出指挥官异常举动，并附赠一枚舞台通行铜币。",
                                FailHp = 2, FailO2 = 1,
                                FailText = "小侍女受惊哇地游飞，掀翻整排玻璃香水瓶碎片划伤脚踝！"
                            },
                            new EventOption
                            {
                                Label = "绕过台前化妆区悄悄贴近幕布侧道", Tag = "Free", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1,
                                SuccessText = "安静溜入幕后道具通道，脚下还踩着一枚演出旧金币。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "回音彩排幕布后",
                        Location = "红丝绒厚重帷幕垂落成海林的后场舞台",
                        Npc = "正在抛接夜明珠杂耍的幽灵龙套丑角",
                        Scene = "昏黄舞台灯把帷幕影子拉得老长，丑角手里捧着装满赏金的小帽，背后摆着一只没看管的戏服箱。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "配合丑角演一段无声哑剧博取掌声打赏", Tag = "Talk", RiskBadge = "低危", BaseChance = 60,
                                SuccessCoins = 4, SuccessClues = 1, ClueNote = "真珠被反锁在管风琴底座共鸣盒里",
                                SuccessText = "鱼鱼摆出一串搞笑鲸尾波浪！丑角乐得抛过一把打赏币并透露藏宝点！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "踩到幕布绳绊了一跤扑在台板上，引来一群嘲笑小丑海星戳人！"
                            },
                            new EventOption
                            {
                                Label = "和杂耍丑角赌这把夜明珠会停在哪只帽子里", Tag = "Gamble", RiskBadge = "高危", BaseChance = 50,
                                SuccessCoins = 7,
                                SuccessText = "眼睛根本跟得上假动作！直指中彩一举赢光丑角腰包！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "夜明珠居然直接炸成烟雾弹！呛了一大口彩粉咳嗽连连！"
                            },
                            new EventOption
                            {
                                Label = "蹲到幕布卷起的大气囊靠垫边歇一口气", Tag = "Rest", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1, SuccessHp = 2, SuccessO2 = 1,
                                SuccessText = "厚实幕垫阻挡了一切水流杂音，喘匀气顺走箱角枚演员硬币。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "海底管风琴乐池",
                        Location = "百根巨大海螺音管倒悬在水下的震撼乐池",
                        Npc = "把守着金库密码暗盒的蟹壳老乐师",
                        Scene = "琴键上卡着散发奇特星辉的剧场遗物盒；旁边售票窗口还贴着「10 币押注今夜歌姬是否开嗓复唱」的暗赌盘。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "按节拍撬开管风琴底座卡着的遗物琴盒", Tag = "Lock", RiskBadge = "中危", BaseChance = 56,
                                SuccessCoins = 4, SuccessRelic = true,
                                SuccessText = "音管嗡地低鸣放行！盒子里竟躺着一把音乐家筹码银币和秘宝遗物！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "敲错一个重低音引发声浪震裂面前玻璃护栏！"
                            },
                            new EventOption
                            {
                                Label = "直接扛起乐池角落镶金的整架镀金竖琴架", Tag = "Force", RiskBadge = "高危", BaseChance = 48,
                                SuccessCoins = 7,
                                SuccessText = "硬汉作风一把拆下镀金琴角塞包，份量十足！",
                                FailHp = 3, FailO2 = 1,
                                FailText = "老乐师抡起低音号铜管狠砸过来！闷挨一记倒退半丈！"
                            },
                            new EventOption
                            {
                                Label = "掏钱包10币顺道在暗盘买一口歌姬必复唱头彩", Tag = "WalletBet", RiskBadge = "以小博大", BaseChance = 54,
                                WalletCost = 10, SuccessCoins = 23, SuccessClues = 1, ClueNote = "暗盘老板悄悄交出了中央舞台金库暗锁口诀",
                                SuccessText = "老乐师一看你真金白银力挺歌姬，感动吐出隐藏金库赔率大包与密码！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "刚押完钱舞台大幕突然故障卡死！暗盘庄家摊手没收赌注，气得跳脚！"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "悬吊道具升降台",
                        Location = "靠珊瑚缆绳悬空吊在半深渊中的木制换景台",
                        Npc = "守着剧场总电源滑轮的两只海龟机械师",
                        Scene = "下面黑漆漆一片看不到底，滑轮上正挂着一串还没落地的黄金舞台道具箱。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "沿滑轮缆绳搜集换景备忘录找寻真珠流向", Tag = "Scout", RiskBadge = "中危", BaseChance = 56,
                                SuccessCoins = 4, SuccessClues = 1, ClueNote = "中央巨贝舞台左下角暗嵌着珍珠回音座",
                                SuccessText = "记牢回音座位置并从滑轮袋抽走一笔维修赏钱！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "缆绳滑扣没踩稳溜落两米！急拉才止住差点摔空！"
                            },
                            new EventOption
                            {
                                Label = "跟海龟机械师吹一通舞台光影布置套出舞台秘密", Tag = "Talk", RiskBadge = "中危", BaseChance = 54,
                                SuccessCoins = 5, SuccessClues = 1, ClueNote = "假面指挥官的指挥棒其实就是偷盗抓钩",
                                SuccessText = "两只老机械师直夸内行，塞来一叠剧场工卡币外加内幕大瓜！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "被看出压根不懂舞台灯光术语！机械师甩来一团麻绳砸青面庞！"
                            },
                            new EventOption
                            {
                                Label = "扒稳道具台顶梁安静喝水调均肺活量", Tag = "Rest", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1, SuccessHp = 2, SuccessO2 = 1,
                                SuccessText = "高台水清微暖，喘匀呼吸摸起梁上一枚前代剧务遗留银币。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "假面指挥官休息室",
                        Location = "缀满金穗垂帘但氛围压抑的后台贵宾室",
                        Npc = "藏在柜格后、挂着最后一道加密遗物锁的幕后箱",
                        Scene = "指挥官已提前一步登台！它仓促离开时桌上摊着共鸣珍珠盒，旁边保险小柜正透着稀罕遗物光泽。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "细致破解桌上指挥官私藏的加密遗物乐谱箱", Tag = "Lock", RiskBadge = "高危", BaseChance = 50,
                                SuccessCoins = 5, SuccessRelic = true,
                                SuccessText = "箱盖弹开！共鸣余韵带出一把黄金钞币与压箱底稀有遗物！",
                                FailHp = 3, FailO2 = 1,
                                FailText = "箱边暗藏涂了海胆刺毒液的暗针！手指被刺麻了一下！"
                            },
                            new EventOption
                            {
                                Label = "不管锁盘直接一拳打扁保险柜拿走镀金指挥金盒", Tag = "Force", RiskBadge = "高危", BaseChance = 46,
                                SuccessCoins = 8,
                                SuccessText = "柜壁凹塌掉出一捧整整齐齐的金铸剧场纪念章，大赚！",
                                FailHp = 3, FailO2 = 2,
                                FailText = "柜门反震弹出催泪珊瑚粉！一边剧烈咳嗽一边退到台口外。"
                            },
                            new EventOption
                            {
                                Label = "坐在丝绒扶手椅背暗处积蓄最后体力", Tag = "Rest", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1, SuccessHp = 2, SuccessO2 = 1,
                                SuccessText = "离压轴登场只剩最后一道门！喘顺气并在沙发垫缝摸走一枚金胸针。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "巨贝中央聚光舞台",
                        Location = "直径百米的璀璨粉白巨贝主舞台",
                        Npc = "握着盗声指挥棒的假面指挥官与流泪的人鱼歌姬",
                        Scene = "聚光灯猛地打在你们身上！指挥官正举手准备压碎最后一颗珍珠，后台黄金礼盒却大敞着门——怎么抉择？！",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "把真珠归回回音座奏响天籁重振舞台拿重赏", Tag = "Talk", RiskBadge = "终局决胜", BaseChance = 28, BranchMatch = 3,
                                SuccessCoins = 21,
                                SuccessText = "绝美鲸歌与人鱼高音震碎了假面！歌姬微笑亲手捧上一整箱谢幕黄金礼盒！",
                                FailHp = 5, FailO2 = 3,
                                FailText = "假面指挥官狠砸共鸣柱引发音波风暴，被生生拍下舞台高台！"
                            },
                            new EventOption
                            {
                                Label = "趁台前乱战直接把后台敞开的那整箱谢幕金盒拖走", Tag = "Force", RiskBadge = "终局豪劫", BaseChance = 26, BranchMatch = 2,
                                SuccessCoins = 24,
                                SuccessText = "鱼鱼猛摆巨尾拖稳金箱滑出剧场侧道，叮叮当当满箱纯金发大财！",
                                FailHp = 5, FailO2 = 3,
                                FailText = "舞台帷幕铁杆轰然坠落断了后路！差点被死死压在聚光灯底下！"
                            },
                            new EventOption
                            {
                                Label = "见好就收趁幕布还没闭合护紧当前战利品脱身", Tag = "Safe", RiskBadge = "必成·稳退", BaseChance = 0,
                                SuccessText = "不趟最后那场音浪混战，妥妥顺上升缆车带着收获飘然浮出海面！"
                            }
                        }
                    }
                },
                MidNotes = new string[]
                {
                    "你凑齐了调音证据，歌姬已经朝你的方向投来信任目光。",
                    "你沿途暴力拆解了不少乐池摆设，指挥官对台口虎视眈眈。",
                    "你用暗盘赌票赢来了舞台核心金库的直通绝密口诀！"
                },
                EpilogueWin = "【真结局 · 深海天籁之夜】整座剧场重新回响人鱼与小鲸鱼的合唱，黄金礼盒直塞满怀！",
                EpilogueHeist = "【剧场幽灵结局】歌剧落幕时后台金库不翼而飞，鱼鱼捂着鼓囊钱袋偷偷乐翻天！",
                EpilogueSafe = "【保底结局 · 从容的观演客】听够好戏拿稳银币就撤退，安稳过日子才是长久之道！",
                EpilogueBattered = "【狼狈离场】被音浪与舞台落幕铁架追着逃出海沟，包口撕裂只剩下寥寥几枚金币……"
            };
    }
}
