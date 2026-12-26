using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;

public partial class YuyuShopPlugin
{
            // ==================== 剧本 2：深渊电台的第七号求救（第1幕就有机会出遗物，第4幕才加注博大） ====================
    static AbyssArc BuildRadioDistressArc()
    {
            return new AbyssArc
            {
                Title = "深渊电台的第七号求救",
                Opening = "深海监听站收到一段跟鱼鱼声线几乎一模一样的沙哑求救广播：「07号请求支援」。你们顺着声呐潜进了禁区。",
                Goal = "穿过六座声呐废墟，赶在主控室垮塌前弄清 07 号的真相！",
                Acts = new StoryAct[]
                {
                    new StoryAct
                    {
                        Title = "浅海断缆监听浮标",
                        Location = "缠着水草与高压电缆的铁球浮标",
                        Npc = "滋滋循环播放求救杂音的老式发报机",
                        Scene = "电缆表皮裂开处冒着细碎电火花，发报机底座拧着一把防水检修盒，里面隐约压着信号频道卡与应急箱。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "耐心调校发报机频率读取失联坐标", Tag = "Scout", RiskBadge = "低危", BaseChance = 64,
                                SuccessCoins = 3, SuccessClues = 1, ClueNote = "07号采用了双倍速鲸歌频段加密",
                                SuccessText = "电流声骤然清澈！你抄下了真实坐标，顺手从检修盒抠出应急铜币补助。",
                                FailHp = 2, FailO2 = 1,
                                FailText = "裸露电缆劈出一道小电弧麻翻手指，坐标也差点读偏。"
                            },
                            new EventOption
                            {
                                Label = "拆开浮标底部封印着的研究员应急密封盒", Tag = "Lock", RiskBadge = "中危", BaseChance = 50,
                                SuccessCoins = 4, SuccessRelic = true,
                                SuccessText = "密封锁弹出！不仅有老式津贴币，居然直接藏着一件高阶深海遗物！",
                                FailHp = 3, FailO2 = 1,
                                FailText = "防水螺栓锈死突然崩飞，金属棱角狠狠刮破潜水护腕。"
                            },
                            new EventOption
                            {
                                Label = "绕过高压区顺着主缆悄悄滑向深处", Tag = "Free", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1,
                                SuccessText = "安全避开漏电区滑入海沟斜坡，顺带捡起缆绳扣上的旧纪念币。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "声呐中继礁洞",
                        Location = "被发光珊瑚裹住的古老声波折射洞窟",
                        Npc = "顺着水纹反复弹出虚假回声的晶体音叉",
                        Scene = "洞窟里到处都是鱼鱼自己歌声变调后的回响，墙缝插着一份水下布线记录本和一箱废弃银线卷。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "比对回声衰减曲线摸清 07 号早期录音", Tag = "Talk", RiskBadge = "低危", BaseChance = 60,
                                SuccessCoins = 3, SuccessClues = 1, ClueNote = "07号听见温和的哼鸣不会触发警报",
                                SuccessText = "晶体音叉和鱼鱼轻轻唱出的调子共振起来！掉落了加密频谱与研究所银币。",
                                FailHp = 2, FailO2 = 1,
                                FailText = "音叉高音震碎一块钟乳石，尖石擦肩坠落砸伤膝盖。"
                            },
                            new EventOption
                            {
                                Label = "生生扯下洞壁整束高纯度镀银声呐线", Tag = "Force", RiskBadge = "中危", BaseChance = 50,
                                SuccessCoins = 6,
                                SuccessText = "银线成捆扯进背包，份量比想象中还要值钱得多！",
                                FailHp = 3, FailO2 = 1,
                                FailText = "拉扯断缆惊动了蛰伏洞缝的电鳗群，慌乱抽身挨了几下电击。"
                            },
                            new EventOption
                            {
                                Label = "借着暗流避风处检查气阀与护镜", Tag = "Rest", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1, SuccessHp = 2, SuccessO2 = 1,
                                SuccessText = "在岩架下顺平呼吸、排干净面罩积水，还摸到一枚遗落铜扣。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "旧海沟声呐哨站",
                        Location = "满墙亮着幽蓝指示灯的无人生还哨站",
                        Npc = "在角落空转录音带的旧声呐终端",
                        Scene = "玻璃窗外一片漆黑，哨站控制台前贴着「07号维护员禁止靠近」的泛黄纸条，磁带舱还在咯哒空转。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "破译磁带日志里的紧急休眠识别码", Tag = "Scout", RiskBadge = "中危", BaseChance = 56,
                                SuccessCoins = 4, SuccessClues = 1, ClueNote = "紧急唤醒口令与鲸歌尾音同频",
                                SuccessText = "屏幕跳出一行绿色通过提示，吐出实验经费补贴与一段重要唤醒频段！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "识别码错误触发刺耳次声波震荡，耳膜痛得眼前直冒金星。"
                            },
                            new EventOption
                            {
                                Label = "撬开墙角贴着封条的研究员金属金柜", Tag = "Force", RiskBadge = "高危", BaseChance = 48,
                                SuccessCoins = 7,
                                SuccessText = "金柜门被一把扯开，老旧津贴硬币哗啦滑出好几捧！",
                                FailHp = 3, FailO2 = 1,
                                FailText = "旧机柜密封条脆裂弹出铁弹簧，虎口被崩出了一道深印。"
                            },
                            new EventOption
                            {
                                Label = "打开哨站仅剩的一组便携氧阀歇一歇", Tag = "Rest", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1, SuccessHp = 2, SuccessO2 = 1,
                                SuccessText = "靠着墙根喘顺这口浑浊憋闷的气，把桌面那枚巡检代币收进袋里。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "废旧海底转播塔",
                        Location = "不断向深渊闪烁蓝白灯的半倾斜铁塔",
                        Npc = "带硬币投入口的古董密码校验终端",
                        Scene = "铁塔中控室连着主控广播室的气闸，锁柜里透出遗物微光，旁边那台投币直通调试槽正闪烁「投入10币解锁隐藏金库」。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "按频谱拆解转播塔主锁箱夺取保密遗物", Tag = "Lock", RiskBadge = "中危", BaseChance = 54,
                                SuccessCoins = 4, SuccessRelic = true,
                                SuccessText = "铜锁无声弹开！保险格里整整齐齐躺着银币与一件强力遗物！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "锁芯反冲释放残留静电，麻得半边肩膀暂时抬不起来。"
                            },
                            new EventOption
                            {
                                Label = "跟发哑的AI自动应答机套出早期实验内幕", Tag = "Talk", RiskBadge = "中危", BaseChance = 52,
                                SuccessCoins = 5, SuccessClues = 1, ClueNote = "07号一直把人类研究员当成船长",
                                SuccessText = "应答机居然被哄顺了脾气，顺嘴导出了一笔备用奖金券！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "应答机判定身份失败拉响静电警报，头昏脑胀退回梯口。"
                            },
                            new EventOption
                            {
                                Label = "掏钱包10币喂进投币调试槽强开秘密金库", Tag = "WalletBet", RiskBadge = "以小博大", BaseChance = 54,
                                WalletCost = 10, SuccessCoins = 23, SuccessClues = 1, ClueNote = "调试槽吐出07号人偶的真声认证码",
                                SuccessText = "老机器吞下硬币发出欢快嗡鸣！不仅刷出07号认证码，备用仓还吐出一整包赏金！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "调试机吞完硬币闪了两下直接黑屏冒青烟！钱打了水漂不说还差点触电。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "失压海沟气闸走廊",
                        Location = "水压警告灯红光频闪的耐压玻璃通道",
                        Npc = "在玻璃窗外一闪而过的半机械鱼尾影子",
                        Scene = "玻璃墙上出现细长白裂纹，前面那扇厚重的圆形潜艇门就是深渊主控广播室了，门边挂着最后一组配重门锁。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "按转播塔频段细调气闸压力平衡阀", Tag = "Lock", RiskBadge = "中危", BaseChance = 52,
                                SuccessCoins = 5, SuccessClues = 1, ClueNote = "主控室左边控制台压着07号的原生电源键",
                                SuccessText = "压力平稳降下，圆门悄然旋开，你在气压表下还搜到一份备用奖励券。",
                                FailHp = 3, FailO2 = 1,
                                FailText = "气闸内外压强差太大，铁门猛冲一下撞痛胸口，氧管也差点咬偏！"
                            },
                            new EventOption
                            {
                                Label = "抢在裂纹炸开前摘走走廊壁上的镀铱仪表盘", Tag = "Force", RiskBadge = "高危", BaseChance = 46,
                                SuccessCoins = 8,
                                SuccessText = "硬生生把这只值钱的稀有金属仪表拆进背包！",
                                FailHp = 3, FailO2 = 2,
                                FailText = "玻璃墙滋滋爆出一道冷高压水箭，正冲在背心上猛灌一口海水！"
                            },
                            new EventOption
                            {
                                Label = "靠进避险凹槽减压喘息稳住脉搏", Tag = "Rest", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1, SuccessHp = 2, SuccessO2 = 1,
                                SuccessText = "在减压槽安安静静歇了一会儿，从槽底缝里摸出枚旧工牌硬币。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "深渊主控广播室",
                        Location = "四壁堆满古老声呐屏幕的海底玻璃舱",
                        Npc = "玻璃休眠舱里电力将竭的蓝发机械人偶 07 号",
                        Scene = "广播室四壁开始掉灰，休眠舱微弱地一亮一灭，旁边冷光柜里静静躺着一块亮得晃眼的黄金核心内存块。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "对准原生电源与声纹码安全唤醒 07 号", Tag = "Talk", RiskBadge = "终局决胜", BaseChance = 28, BranchMatch = 1,
                                SuccessCoins = 21,
                                SuccessText = "休眠舱滋地敞开！07号睁开蓝眼睛朝鱼鱼笨拙晃起小尾巴，研究所大额悬赏即时打款！",
                                FailHp = 5, FailO2 = 3,
                                FailText = "旧电源负载彻底过载炸响！鱼鱼死命拽着你撞碎观察窗才逃出生天！"
                            },
                            new EventOption
                            {
                                Label = "趁电路未灭拔走高价黄金核心内存块", Tag = "Lock", RiskBadge = "终局豪劫", BaseChance = 26, BranchMatch = 2,
                                SuccessCoins = 24,
                                SuccessText = "管不了那么多啦！干脆拔出那块天价黄金内存芯塞进口袋冲向逃生舱！",
                                FailHp = 5, FailO2 = 3,
                                FailText = "警报防盗闸门哗啦落下，差半寸夹住尾鳍才惊险撤退！"
                            },
                            new EventOption
                            {
                                Label = "拷完声纹黑匣档案不恋战稳步上浮", Tag = "Safe", RiskBadge = "必成·稳退", BaseChance = 0,
                                SuccessText = "赶在玻璃舱出现更大裂缝前把黑匣副本与沿途元件妥妥带回海面。"
                            }
                        }
                    }
                },
                MidNotes = new string[]
                {
                    "你手里捏着经过校准的唤醒频段与加密参数。",
                    "你在前段强拆了供电管线，主控室现在靠备用电池撑着。",
                    "你查明了 07 号正是模仿鱼鱼声纹诞生的早期姐妹体。"
                },
                EpilogueWin = "【真结局 · 双子回声】07 号被安全接回海岸，还认真学着鱼鱼讨要大白米饭！",
                EpilogueHeist = "【机械猎人结局】古董黄金存储核心卖出了天价，钱包鼓得直响！",
                EpilogueSafe = "【归档结局 · 绝密频率】保留了全部黑匣数据与物资稳步撤出，一分不少落袋为安！",
                EpilogueBattered = "【狼狈突围】顶着坍塌广播室碎渣浮上水，袋子撕了个口子，只保住少许碎货……"
            };
    }

            // ==================== 剧本 3：幽灵舰队的未寄家书（第2幕可早搏大，第5幕拼后段遗物） ====================
    static AbyssArc BuildGhostFleetArc()
    {
            return new AbyssArc
            {
                Title = "幽灵舰队的未寄家书",
                Opening = "月圆退潮夜，沉没三百年的商船舰队带着磷火浮进迷雾海峡，听说船长礼堂里还封着压舱宝箱与未寄出的家书。",
                Goal = "穿过雾海船队六处甲板舱室，带走百年商船秘宝——或者全身而退！",
                Acts = new StoryAct[]
                {
                    new StoryAct
                    {
                        Title = "绿灯迷雾接驳艇",
                        Location = "挂着幽绿防风灯、在波峰间起伏的腐木小艇",
                        Npc = "漂在艇头空晃的生锈黄铜摇铃",
                        Scene = "冷雾把四周吞得几乎看不见桅杆，接驳艇底积了一洼暗水，长凳缝里塞着半块蜡封船票与一只沉重锚袋。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "捡起蜡封船票辨认主旗舰停泊方位", Tag = "Scout", RiskBadge = "低危", BaseChance = 64,
                                SuccessCoins = 3, SuccessClues = 1, ClueNote = "旗舰右舷邮包口是唯一不查活人口令的死角",
                                SuccessText = "蜡封底下还夹着几枚旧帆船金币，顺便锁定了主舰登船死角。",
                                FailHp = 2, FailO2 = 1,
                                FailText = "船板突然咔嚓朽断一角，小腿卡进木茬里挣扎着才拔出来。"
                            },
                            new EventOption
                            {
                                Label = "直接搬空艇底那只沉甸甸的水手锚袋", Tag = "Force", RiskBadge = "中危", BaseChance = 52,
                                SuccessCoins = 5,
                                SuccessText = "锚袋扯开滚出一捧沉水银币，手感极其扎实！",
                                FailHp = 3, FailO2 = 1,
                                FailText = "袋里卷出一条铁链死死缠住脚踝，拽断时把肌肉拉伤，还呛了一大口冷水。"
                            },
                            new EventOption
                            {
                                Label = "拽着系船索默默漂近主舰船腹", Tag = "Free", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1,
                                SuccessText = "顺着粗麻缆绳安安静静贴到旗舰船底，摸走绳扣边嵌着的古币。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "沉船货舱暗底",
                        Location = "摆满海盐木桶与帆布货箱的漆黑底舱",
                        Npc = "摇着紫铜骰盅招呼来客的幽灵水手头目",
                        Scene = "木桶缝里透出湿咸陈年酒味，角落压着贴船长私印的遗物箱；水手头目掀开桌布摆出「10币单挑紫铜骰」的赌局。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "顺着船歌拍点拧开船长私印货箱", Tag = "Lock", RiskBadge = "中危", BaseChance = 58,
                                SuccessCoins = 4, SuccessRelic = true,
                                SuccessText = "黄铜轮盘哒一声对齐！箱里不仅压着零散金币，还躺着一件百年遗物！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "锁环卡死反弹划伤了掌心，发出的响动还差点引来底舱水兵。"
                            },
                            new EventOption
                            {
                                Label = "掏钱包10币跟幽灵水手头目赌一把大骰盘", Tag = "WalletBet", RiskBadge = "以小博大", BaseChance = 54,
                                WalletCost = 10, SuccessCoins = 23, SuccessClues = 1, ClueNote = "水手头目输急眼漏了上层邮包暗号",
                                SuccessText = "三颗六点轰然开盅！老水手目瞪口呆输掉整箱见面赏金，还吐出上甲板通行密语！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "老水手咧嘴翻出一点二点三点！硬币被扫光不说还被起哄水手喷了一脸冷水。"
                            },
                            new EventOption
                            {
                                Label = "躲进干净帆布堆后面缓匀一口气", Tag = "Rest", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1, SuccessHp = 2, SuccessO2 = 1,
                                SuccessText = "藏进木箱夹角松了口气，从帆布折角兜里摸出枚压扁的小钱币。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "幽灵旗舰甲板厅",
                        Location = "磷火灯笼随海风轻摆的宽阔木甲板厅",
                        Npc = "来回清点航海信袋的幽灵老船员",
                        Scene = "半透明水手们围着圆桌起哄，主桅底下锁着未寄出的邮包袋，桌角堆着一把闪闪发亮的旧赌场筹码。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "趁船员吵闹溜去翻找主桅底下的邮政袋", Tag = "Scout", RiskBadge = "中危", BaseChance = 56,
                                SuccessCoins = 4, SuccessClues = 1, ClueNote = "未寄出的火漆信写了船长最愧疚的家事",
                                SuccessText = "悄悄摸走两枚压袋金币，更在夹层读到船长最牵挂的一封未寄家书。",
                                FailHp = 2, FailO2 = 1,
                                FailText = "木板发出嘎吱一声长响！看管船员回头一记木棍横扫擦过侧腰！"
                            },
                            new EventOption
                            {
                                Label = "跟老船员猜今夜雾潮何时散尽对赌", Tag = "Gamble", RiskBadge = "高危", BaseChance = 48,
                                SuccessCoins = 7,
                                SuccessText = "你精准算准海风停顿那秒！老船员哈哈大笑抓出一大把海盗币赔给你！",
                                FailHp = 2, FailO2 = 1,
                                FailText = "浓雾突然回扑，老船员撇嘴一把扫走彩头还挥桨拍了你一下。"
                            },
                            new EventOption
                            {
                                Label = "避到救生艇帆布蓬里歇脚透气", Tag = "Rest", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1, SuccessHp = 2, SuccessO2 = 1,
                                SuccessText = "船篷里风静了不少，喘匀气顺手从救生包扣了一枚铜币。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "沉锚炮台甲板",
                        Location = "青铜舰炮排成一列、布满藤壶的中层炮甲板",
                        Npc = "擦拭生锈火药桶的老炮手鬼魂",
                        Scene = "幽绿磷火贴着炮管流动，几箱百年海军军饷就堆在炮台尾栓底下。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "强行扳开炮车底部的青铜军饷锁闩", Tag = "Force", RiskBadge = "中危", BaseChance = 52,
                                SuccessCoins = 5,
                                SuccessText = "锁闩应声弹折，几串串好的殖民银币叮当坠进囊中！",
                                FailHp = 3, FailO2 = 1,
                                FailText = "沉重炮轮往后一溜正压在鞋面上，疼得龇牙咧嘴！"
                            },
                            new EventOption
                            {
                                Label = "替老炮手辨认船队家乡港航标套取秘辛", Tag = "Talk", RiskBadge = "中危", BaseChance = 56,
                                SuccessCoins = 4, SuccessClues = 1, ClueNote = "礼堂金箱底部有条防诅咒机关暗扣",
                                SuccessText = "老炮手眼眶发红递来几枚纪念银元，低声交代了船长宝箱的避咒扣门道。",
                                FailHp = 2, FailO2 = 1,
                                FailText = "说错了一个老海港名字，老炮手抡起通条把人撵出炮舱！"
                            },
                            new EventOption
                            {
                                Label = "躲在闲置弹药柜背面喘足一口气", Tag = "Rest", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1, SuccessHp = 2, SuccessO2 = 1,
                                SuccessText = "借着铁柜挡住穿堂寒风，顺便捡走柜角一枚银纽扣币。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "雾锁船长室走廊",
                        Location = "海藻沿着镀金扶手垂成幕帘的长廊",
                        Npc = "提着绿玻璃灯来回巡视的独眼水手长",
                        Scene = "只差一道橡木门就能推开船长礼堂，水手长身旁的红绒箱里闪动着稀有遗物的暗纹，绿灯每三息扫过一次。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "趁灯影错开半息拧开船长室旁小暗门", Tag = "Lock", RiskBadge = "中危", BaseChance = 52,
                                SuccessCoins = 5, SuccessClues = 1, ClueNote = "大副曾暗藏礼堂宝库总口令在门后",
                                SuccessText = "暗门无声滑动，桌面正好摆着一盘巡夜奖励银币与礼堂布防草图。",
                                FailHp = 3, FailO2 = 1,
                                FailText = "绿灯冷不防回照过来！急忙翻滚避开却撞翻珊瑚柱，肺里憋得生疼。"
                            },
                            new EventOption
                            {
                                Label = "拼死偷袭夺走水手长腰间锁着的秘宝红绒匣", Tag = "Force", RiskBadge = "高危", BaseChance = 44,
                                SuccessCoins = 7, SuccessRelic = true,
                                SuccessText = "在绿灯回扫前零点一秒抢到红绒匣！里面除金币竟还卧着一件珍稀遗物！",
                                FailHp = 3, FailO2 = 2,
                                FailText = "金铃撞出当啷巨响！走廊瞬间涌起冷浪把你们拍回壁角。"
                            },
                            new EventOption
                            {
                                Label = "屏息蹲在橡木柱暗影里蓄足一口气", Tag = "Rest", RiskBadge = "必成", BaseChance = 0,
                                SuccessCoins = 1, SuccessHp = 2, SuccessO2 = 1,
                                SuccessText = "稳住心跳和剩余氧气，还从地板暗缝扣出枚亮闪闪的金币。"
                            }
                        }
                    },
                    new StoryAct
                    {
                        Title = "船长藏宝礼堂",
                        Location = "堆满三百年银箱金币与旧航图的橡木礼堂",
                        Npc = "端坐宝座上、捏着褪色火漆信的百年幽灵船长",
                        Scene = "黎明第一缕微光快要刺破海底迷雾，幽灵舰队即将再次沉入泡沫；船长膝前摆着半箱未启封的皇家悬赏金。",
                        Options = new EventOption[]
                        {
                            new EventOption
                            {
                                Label = "替船长带回那封迟到三百年的家书换取谢礼", Tag = "Talk", RiskBadge = "终局决胜", BaseChance = 28, BranchMatch = 1,
                                SuccessCoins = 21,
                                SuccessText = "读到家书段落的船长长叹一口气，挥手把整箱百年航海赏金亲手推入你们包中！",
                                FailHp = 5, FailO2 = 3,
                                FailText = "船长怒斥外来者亵渎故人信件，掀起海啸般怒浪把人拍出舷窗！"
                            },
                            new EventOption
                            {
                                Label = "趁雾气消散前解开暗扣或硬撬皇家金宝箱", Tag = "Lock", RiskBadge = "终局豪劫", BaseChance = 26, BranchMatch = 2,
                                SuccessCoins = 24,
                                SuccessText = "暗扣咔哒解咒！一口气抱走箱里泛光的金砖和宝石皇冠逃离甲板！",
                                FailHp = 5, FailO2 = 3,
                                FailText = "箱盖诅咒黑雾轰然炸开，鱼鱼拽着你们咬牙夺路狂游上浮！"
                            },
                            new EventOption
                            {
                                Label = "见雾快散不再贪最后一口宝箱稳妥升空", Tag = "Safe", RiskBadge = "必成·稳退", BaseChance = 0,
                                SuccessText = "赶在船队化作泡沫前拽紧上升绳索，把一路收获安然全部带回！"
                            }
                        }
                    }
                },
                MidNotes = new string[]
                {
                    "你兜里揣着百年未寄出的泛黄家书与口令细节。",
                    "你在货舱或甲板豪赌惊动了水手，但手里也握紧了硬通货。",
                    "水手长眼睁睁看着秘匣失窃，礼堂已拉响戒备。"
                },
                EpilogueWin = "【真结局 · 跨越三百年的信使】晨光破海时幽灵舰队安详化作气泡，赏金却真金白银留在手心！",
                EpilogueHeist = "【海盗王结局】抱着黄金宝箱冲出迷雾，鱼鱼宣布今天起码干三大碗白米饭！",
                EpilogueSafe = "【保底王结局】绝不被最后一口宝箱冲昏头脑，安全带着战利品满载返航！",
                EpilogueBattered = "【狼狈撤离】被宝箱诅咒浪头轰出船长室，包底破了个大洞，只残余小半把散碎金币……"
            };
    }
}
