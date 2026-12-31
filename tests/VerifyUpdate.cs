using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using DSDream;
using DSPlugin;

public interface ITestShopHost : IPluginHostV2, IPluginRoster, IPluginModelHost, IPluginReceiptHost { }

public class ShopHostProxy : DispatchProxy
{
    internal string Folder;
    internal Action<object> Quota;
    internal int Narrations;
    internal string Prompt, AdventureModel, Scene;
    internal readonly Dictionary<string,string> Config = new Dictionary<string,string>();
    internal readonly List<string> Deliveries = new List<string>();
    internal string DeliveryReceipt;
    internal long Mention, CurUserId;
    internal static ITestShopHost Create(string folder, out ShopHostProxy proxy)
    {
        var host = DispatchProxy.Create<ITestShopHost, ShopHostProxy>();
        proxy = (ShopHostProxy)(object)host;
        proxy.Folder = folder;
        return host;
    }
    protected override object Invoke(MethodInfo targetMethod, object[] args)
    {
        object result=null;
        switch(targetMethod.Name)
        {
            case "get_DataDir": result=Folder; break;
            case "get_IsOwner": result=false; break;
            case "get_CurUserId": result=CurUserId; break;
            case "get_CurGroupId": result=100L; break;
            case "Config":
                string setting;result=Config.TryGetValue((string)args[0],out setting)?setting:args[1];break;
            case "AskConfiguredModel":
                AdventureModel=(string)args[0];Prompt=(string)args[2];Scene=(string)args[3];Narrations++;
                result="鱼鱼一脚踩进冰凉的潮水。";break;
            case "KnownUsers": result=new List<string>{"10101","20202","30303"}; break;
            case "SubscribeEvent": Quota=(Action<object>)args[1]; break;
            case "SendRawOneBot": Deliveries.Add((string)args[1]);result=true;break;
            case "SendTo": Deliveries.Add((string)args[1]);result=true;break;
            case "SendToWithHistory":
                Deliveries.Add((string)args[1]);DeliveryReceipt=(string)args[2];Mention=(long)args[3];
                result=true;break;
        }
        return result;
    }
}
internal sealed class PredictableDiveDice : Random
{
    public override int Next(int maxValue) { return 0; }
    public override int Next(int minValue, int maxValue) { return minValue; }
}
internal sealed class FixedRollDice : Random
{
    int roll;
    internal FixedRollDice(int fixedRoll) { roll = fixedRoll; }
    public override int Next(int maxValue) { return 0; }
    public override int Next(int minValue, int maxValue) { return maxValue > 50 ? roll : minValue; }
}
internal sealed class AnomalyDiveDice : Random
{
    int fixedAnomaly;
    internal AnomalyDiveDice(int anomalyId) { fixedAnomaly = anomalyId; }
    public override int Next(int maxValue) { return maxValue == 6 ? fixedAnomaly : 0; }
    public override int Next(int minValue, int maxValue) { return minValue; }
}
internal sealed class SequentialTarotDice : Random
{
    int tarotDraw;
    internal SequentialTarotDice(int startCard) { tarotDraw = startCard; }
    public override int Next(int maxValue) { return maxValue == 8 ? (tarotDraw++) % 8 : 0; }
    public override int Next(int minValue, int maxValue) { return minValue; }
}
internal sealed class FixedGachaDice : Random
{
    int val;
    internal FixedGachaDice(int fixedVal) { val = fixedVal; }
    public override int Next(int maxValue)
    {
        if (maxValue == 1000 || maxValue == 100) return Math.Min(maxValue - 1, Math.Max(0, val));
        return 0;
    }
    public override int Next(int minValue, int maxValue) { return minValue; }
}

internal static class VerifyUpdate
{
    const long ShopAdmin = 6060606;
    static void Check(bool value,string name) {if(!value)throw new Exception(name);Console.WriteLine("[PASS] "+name);}
    static IncomingMessageEvent Send(YuyuShopPlugin shop,long id,long group,string text,long message,bool directed=false,bool blocked=false,bool owner=false)
    {
        var ev=new IncomingMessageEvent {UserId=id,GroupId=group,SenderName="测试员",Text=text,MessageId=message,Directed=directed,QuotaBlocked=blocked,IsOwner=owner};
        shop.OnIncomingMessage(ev);return ev;
    }
    static Dictionary<string,object> Ledger(string dir)
    {
        return new CompatJsonSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(Path.Combine(dir,"ledger.json")));
    }
    static long Balance(string dir,string id)
    {
        return Convert.ToInt64(((System.Collections.IEnumerable)Ledger(dir)["Users"]).Cast<Dictionary<string,object>>().Single(u=>(string)u["Id"]==id)["Coins"]);
    }
    static void VerifyTransferReplay(string parent)
    {
        string dir = Directory.CreateDirectory(Path.Combine(parent, "transfer-replay")).FullName;
        File.WriteAllText(Path.Combine(dir, "ledger.json"), "{\"UpdateGiftPaid\":true,\"Users\":["
            + "{\"Id\":\"10101\",\"Coins\":200},{\"Id\":\"20202\",\"Coins\":50}]}");
        Func<YuyuShopPlugin> open = () => {
            var p = new YuyuShopPlugin();
            ShopHostProxy initProxy;
        p.Init(ShopHostProxy.Create(dir, out initProxy));
            return p;
        };
        var first = open();
        long start = Balance(dir,"10101"), recipient = Balance(dir,"20202");
        const long tax = 0;
        string cmd = "/转账 20202 20";
        Check(Send(first,10101,100,cmd,-811).HistoryNote.Contains("转账成功"), "Transfer commits before host receipt");
        first.Shutdown();
        var second = open();
        var duplicate = Send(second,10101,100,cmd,-811);
        Check(duplicate.Handled && duplicate.HistoryNote == "" && string.IsNullOrEmpty(duplicate.ReplyText)
            && Balance(dir,"10101")==start-20 && Balance(dir,"20202")==recipient+19
            && Convert.ToInt64(Ledger(dir)["TotalTaxBurned"])==tax+1, "Replaying a negative ID after reopening cannot duplicate debit, credit or tax");
        System.Threading.Tasks.Parallel.For(0, 4, i => Send(second,10101,100,cmd,812));
        Check(Balance(dir,"10101")==start-40 && Balance(dir,"20202")==recipient+38, "A new concurrent transfer is applied exactly once");
        Send(second,10101,100,cmd,0);
        Send(second,10101,100,cmd,0);
        Check(Balance(dir,"10101")==start-80, "Legacy events without message IDs remain separate");
        second.Shutdown();
    }
    static void VerifyReceiptStorage(Type form, string dir)
    {
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var newForm = new Func<object>(() => {
            var instance = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(form);
            var chatFieldInit = form.GetField("chat", flags);
            chatFieldInit.SetValue(instance, Activator.CreateInstance(chatFieldInit.FieldType));
            form.GetField("chatLock", flags).SetValue(instance, new object());
            form.GetField("dataDir", flags).SetValue(instance, dir);
            return instance;
        });

        var host = newForm();
        var chatField = form.GetField("chat", flags);
        var msg = form.GetNestedType("Msg", BindingFlags.NonPublic);
        var text = msg.GetField("Text");
        var promptText = msg.GetField("PromptText");
        var chat = (System.Collections.IList)chatField.GetValue(host);
        var fullReply = Activator.CreateInstance(msg);
        text.SetValue(fullReply, "完整帮助\n钱包说明");
        promptText.SetValue(fullReply, "鱼鱼已发帮助。");
        chat.Add(fullReply);
        var hiddenReply = Activator.CreateInstance(msg);
        text.SetValue(hiddenReply, "冒险旁白");
        promptText.SetValue(hiddenReply, "");
        chat.Add(hiddenReply);
        form.GetMethod("SaveChat", flags).Invoke(host, null);
        form.GetMethod("RememberQqPluginReceipt", flags).Invoke(host, new object[] { 123L, 42L, "鱼鱼已发帮助。" });
        form.GetMethod("RememberQqPluginReceipt", flags).Invoke(host, new object[] { -456L, 42L, "" });

        var restarted = newForm();
        form.GetMethod("LoadChat", flags).Invoke(restarted, null);
        var loaded = (System.Collections.IList)chatField.GetValue(restarted);
        var prompt = form.GetMethod("MsgContentForPrompt", flags);
        Check(loaded.Count == 2 && (string)text.GetValue(loaded[0]) == "完整帮助\n钱包说明"
            && (string)prompt.Invoke(restarted, new[] { loaded[0] }) == "鱼鱼已发帮助。"
            && (string)prompt.Invoke(restarted, new[] { loaded[1] }) == "",
            "Desktop reload keeps the full display, the short prompt and an explicit skip");
        var lookup = form.GetMethod("QqPluginReceipt", flags);
        Check((string)lookup.Invoke(restarted, new object[] { 123L, 0L, 42L }) == "鱼鱼已发帮助。"
            && (string)lookup.Invoke(restarted, new object[] { 0L, 456L, 42L }) == ""
            && lookup.Invoke(restarted, new object[] { 789L, 0L, 42L }) == null,
            "QQ command reply IDs survive restart and stay isolated between conversations");
    }

    // Exercise the real QQ dispatch and quota-page action, never the network or installed plugin data.
    sealed class OfflineShop : YuyuShopPlugin, IPluginHooks
    {
        public string LastReply;
        void IPluginHooks.OnBeforeSendMessage(OutgoingMessageEvent ev) { LastReply = ev.Text; ev.Cancel = true; }
    }

    static void VerifyShopPause(Type form, string dir)
    {
        const BindingFlags fields = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        Directory.CreateDirectory(dir);
        var app = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(form);
        // Initialize only the WinForms base for Invalidate(), not DreamForm's startup or network.
        typeof(System.Windows.Forms.Form).GetConstructor(Type.EmptyTypes).Invoke(app, new object[0]);
        foreach (string key in ("chatLock qqHist grps qqLog pluginCatalog people "
            + "qqSendGen qqPausedLock qqPausedPeers qqUncommittedGroupPauses usageLock hourlyLimits usageRows warnedPeers contactNames "
            + "qqClients").Split(' '))
        {
            var field = form.GetField(key, fields);
            field.SetValue(app, Activator.CreateInstance(field.FieldType, true));
        }
        Func<string, object> read = key => form.GetField(key, fields).GetValue(app);
        form.GetField("dataDir", fields).SetValue(app, dir);
        form.GetField("usageLoaded", fields).SetValue(app, true);
        form.GetField("ownerQq", fields).SetValue(app, "10101");
        form.GetField("chatMaxTurns", fields).SetValue(app, 20);
        // Align with 2.1.37+ single source of truth: PersonStore defines group_control admins.
        var peopleStore = read("people");
        var peopleType = peopleStore.GetType();
        peopleType.GetMethod("EnsureSelfCard", fields).Invoke(peopleStore, new object[] { "测试", "10101", null, false });
        peopleType.GetMethod("SetRole", fields).Invoke(peopleStore, new object[] { "self", "user", "10101" });
        peopleType.GetMethod("Observe", fields).Invoke(peopleStore, new object[] { ShopAdmin, "协管", 100L, null, null, false });
        peopleType.GetMethod("SetRole", fields).Invoke(peopleStore, new object[] { ShopAdmin.ToString(), "admin", "10101" });
        var config = new Dictionary<string,string> { {"adminQq",ShopAdmin.ToString()}, {"enableCardImages","false"} };
        var runtime = form.GetMethod("EnsurePluginRuntime", fields).Invoke(app, new object[0]);
        var cfgCache = (System.Collections.IDictionary)runtime.GetType().GetField("pluginCfgCache",fields).GetValue(runtime);
        cfgCache["yuyu_shop"] = config;
        cfgCache["group_control"] = new Dictionary<string,string> { {"adminQq","20202"} };
        var host = (IPluginHost)Activator.CreateInstance(form.GetNestedType("HostImpl", fields), app, "yuyu_shop");
        var ctlHost = (IPluginHost)Activator.CreateInstance(form.GetNestedType("HostImpl", fields), app, "group_control");
        var shop = new OfflineShop();
        typeof(YuyuShopPlugin).GetField("host", fields).SetValue(shop, host);
        var ctl = new GroupControlPlugin();
        typeof(GroupControlPlugin).GetField("host", fields).SetValue(ctl, ctlHost);
        var assistant = typeof(YuyuShopPlugin).GetProperty("AssistantName", fields);
        form.GetField("agentName",fields).SetValue(app, "小蓝");
        Check((string)assistant.GetValue(shop,null) == "小蓝", "Shop reads the host identity without caching a fixed name");
        form.GetField("agentName",fields).SetValue(app, "");
        Check((string)assistant.GetValue(shop,null) == "bot", "Shop follows reset to bot");
        var type = form.GetNestedType("LoadedPlugin", fields);
        var plugin = Activator.CreateInstance(type);
        type.GetField("Id", fields).SetValue(plugin, "yuyu_shop");
        type.GetField("Host", fields).SetValue(plugin, host);
        type.GetField("Inst", fields).SetValue(plugin, shop);
        ((List<PluginCmd>)type.GetField("Cmds", fields).GetValue(plugin)).AddRange(shop.Commands);
        var ctlPlugin = Activator.CreateInstance(type);
        type.GetField("Id", fields).SetValue(ctlPlugin, "group_control");
        type.GetField("Host", fields).SetValue(ctlPlugin, ctlHost);
        type.GetField("Inst", fields).SetValue(ctlPlugin, ctl);
        ((List<PluginCmd>)type.GetField("Cmds", fields).GetValue(ctlPlugin)).AddRange(ctl.Commands);
        var catalog = read("pluginCatalog");
        var rows = (System.Collections.IList)catalog.GetType().GetField("rows", fields).GetValue(catalog);
        rows.Add(plugin);
        rows.Add(ctlPlugin);
        var json = form.Assembly.GetType("DSDream.JsonUtil");
        var parse = json.GetMethod("ParseOneBotEvent", new[] {typeof(string),typeof(string),typeof(long)});
        int messageId = 800;
        Func<long,long,string,string> dispatch = (group,user,text) =>
        {
            string packet = new CompatJsonSerializer().Serialize(new { post_type="message", self_id=88888,
                message_type=group>0?"group":"private", group_id=group, user_id=user, message_id=++messageId,
                sender=new { nickname="测试" }, message=new[] { new { type="text", data=new { text=text } } } });
            var ev = parse.Invoke(null,new object[] { packet,"",0L });
            shop.LastReply = "";
            form.GetMethod("DispatchIncoming",fields).Invoke(app,new object[] { ev,group,user,"测试",
                ev.GetType().GetField("Text").GetValue(ev),new List<string>(),new List<string>() });
            return shop.LastReply;
        };

        Check(dispatch(100,ShopAdmin,"//shop 状态") == "", "Stopped service drops stale shop ingress before plugin dispatch");
        // An active synthetic service, without a listener or any real connection.
        var serverOwner = form.GetMethod("EnsureOneBotWsServer", fields).Invoke(app, new object[0]);
        serverOwner.GetType().GetField("running", fields).SetValue(serverOwner, true);
        form.GetField("grpEnable", fields).SetValue(app, true);
        var paused = (HashSet<string>)read("qqPausedPeers");
        Check(dispatch(100,10101,"//shop 状态").Contains("管理员") && dispatch(100,ShopAdmin,"//shop 状态").Contains("注册玩家"),
            "Registered //shop status checks actual QQ, not the memory owner");
        Check(dispatch(100,10101,"/silence").Contains("管理员") && dispatch(0,ShopAdmin,"/silence").Contains("群里")
            && dispatch(100,ShopAdmin,"/silence 200").Contains("不要附加群号") && paused.Count==0,
            "Actual dispatcher blocks owner-only, private and cross-group pause attempts");
        form.GetMethod("TogglePeerPaused",fields).Invoke(app,new object[]{"u100"});
        Check(dispatch(100,ShopAdmin,"/silence").Contains("已暂停") && paused.SetEquals(new[]{"g100","u100"})
            && !((IPluginGroupPauseHost)ctlHost).TryPauseCurrentGroup()
            && (string)read("ownerQq")=="10101" && ((System.Collections.IDictionary)read("hourlyLimits")).Count==0,
            "Only current group pauses via group_control; memory owner, user pause and quotas stay independent; callback scope closes");
        paused.Clear();
        ((System.Collections.IDictionary)read("qqHist")).Clear();
        ((System.Collections.IDictionary)read("grps")).Clear();
        form.GetMethod("LoadPausedPeers",fields).Invoke(app,null);
        var keys=(List<string>)form.GetMethod("QuotaKeys",fields).Invoke(app,null);
        Check(paused.SetEquals(new[]{"g100","u100"}) && keys.Contains("g100"),
            "Paused group survives reload and is visible in the quota UI even without history or usage");
        form.GetMethod("TogglePeerPaused",fields).Invoke(app,new object[]{"g100"});
        form.GetMethod("LoadPausedPeers",fields).Invoke(app,null);
        Check(paused.SetEquals(new[]{"u100"}) && dispatch(100,ShopAdmin,"/help").Contains("/二十一点"),
            "Resuming a session restores only that group, persists and permits plugins again");
        ((IDisposable)app).Dispose();
    }

    public static int Main()
    {
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        string hostPath = null;
        foreach (var candidate in new[] { "DS-Dream.dll", "Dualis.dll", "Dualis.exe" })
        {
            string p = Path.Combine(dir, candidate);
            if (File.Exists(p)) { hostPath = p; break; }
        }
        var host = Assembly.LoadFrom(hostPath);
        AppDomain.CurrentDomain.AssemblyResolve += (sender, eventArgs) =>
            host.FullName == eventArgs.Name ? host : null;
        return Run();
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static int Run()
    {
        string dir=Path.Combine(Path.GetTempPath(),"yuyu-update-test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir,"ledger.json"),"{\"Version\":1,\"Users\":[{\"Id\":\"10101\",\"Coins\":20}]}");
            VerifyShopPause(typeof(IPluginHost).Assembly.GetType("DSDream.DreamForm"),Path.Combine(dir,"pause-host"));
            ShopHostProxy proxy;
            var host=ShopHostProxy.Create(dir, out proxy);
            var shop=new YuyuShopPlugin();shop.Init(host);
            Check(Balance(dir,"10101")==60,"Existing wallet receives one update gift");
            shop.Shutdown();shop=new YuyuShopPlugin();shop.Init(host);
            Check(Balance(dir,"10101")==60,"Reload does not issue the update gift twice");
            proxy.Config["enableCardImages"] = "false";
            var help=Send(shop,10101,100,"@鱼鱼 /help",1);
            Check(help.Handled&&help.HistoryNote.Contains("已发")&&help.ReplyText.Contains("/冒险"),"Mentioned help returns concise history receipt");
            Check(new[]{"/签到","/运势","/投喂","/盲盒","/抽奖","/卡册","/冒险","/冒险规则","/单飞"}.All(help.ReplyText.Contains)
                && !help.ReplyText.Contains("/撤离") && !help.ReplyText.Contains("/助威") && !help.ReplyText.Contains("/状态")
                && help.ReplyText.Contains("每日限 5 局") && help.ReplyText.Contains("每日限 3 次") && !help.ReplyText.Contains("/发币"),"Public /help stays concise with enabled wallet/shop items and main adventure entries");
            var privateCommands = new[] { "发币", "扣币", "重置签到", "商店状态" };
            Check(new[] {"/二十一点","要牌","停牌","/骗子酒馆","加入","/出牌 对应牌的数字（可一次出多张）","质疑","手牌只私发","每轮自动私发","可用指令补看","当前玩家超时 10 分钟","/结束游戏","/离开"}.All(help.ReplyText.Contains)
                && !privateCommands.Any(s => help.ReplyText.Contains("/" + s)), "Public guide covers both games without admin commands");
            var adminAlias = shop.Commands.Single();
            Check(!adminAlias.Run("状态").Contains("注册玩家")
                && Send(shop,10101,100,"/发币 10101 100",22,owner:true).HistoryNote.Contains("没有权限"),
                "Unset admin never falls back to the owner or a missing //shop call context");
            foreach (var bad in new[] { "", " ", "0", "-10101", "+10101", "010101", "10101,20202", "10101abc", "1010", "123456789012" })
            {
                proxy.Config["adminQq"] = bad;
                long sender = bad == "1010" ? 1010L : bad == "123456789012" ? 123456789012L : 10101L;
                Check(Send(shop,sender,100,"/商店状态",23,owner:true).HistoryNote.Contains("没有权限")
                    && Send(shop,sender,100,"/help 管理",24,owner:true).HistoryNote.Contains("没有权限"),
                    "Malformed admin setting fails closed: " + bad);
            }
            proxy.Config["adminQq"] = ShopAdmin.ToString();
            Check(!privateCommands.Any(s => Send(shop,ShopAdmin,100,"/help",25).ReplyText.Contains("/"+s)),
                "Configured admin also gets only public commands by default");
            Check(privateCommands.All(s => Send(shop,10101,100,"/"+s,27,owner:true).HistoryNote.Contains("没有权限"))
                && Balance(dir,"10101")==60, "Memory owner alone has no admin rights for shop ledger changes");
            Check(!Send(shop,ShopAdmin,100,"/silence",28).Handled && !Send(shop,ShopAdmin,0,"/notice",29).Handled,
                "Shop gameplay plugin no longer intercepts /silence or /notice (moved to group_control)");
            proxy.Config["enableBox"]="false";
            proxy.Config["enableGacha"]="false";
            proxy.Config["priceFortune"]="7";
            proxy.Config["prefix"]="!";
            var ownerHelp=Send(shop,10101,100,"!help",12,false,false,true);
            Check(!ownerHelp.ReplyText.Contains("!发币")&&ownerHelp.ReplyText.Contains("7 鱼鱼币")
                && ownerHelp.ReplyText.Contains("!二十一点") && ownerHelp.ReplyText.Contains("!骗子酒馆")
                && !ownerHelp.ReplyText.Contains("!盲盒") && !ownerHelp.ReplyText.Contains("!抽奖"),"Owner still gets public help with configured prefix, pricing and enabled items");
            var adminGuide = Send(shop,ShopAdmin,100,"!help 管理",34);
            Check(privateCommands.All(s=>adminGuide.ReplyText.Contains("!"+s)) && !adminGuide.ReplyText.Contains("!签到")
                && !adminGuide.ReplyText.Contains("!骗子酒馆") && !adminGuide.ReplyText.Contains(ShopAdmin.ToString())
                && Send(shop,10101,100,"!help 管理",35,owner:true).HistoryNote.Contains("没有权限"),
                "Explicit management guide includes only admin commands, uses the configured prefix and never exposes a QQ number");
            proxy.Config.Clear();
            proxy.Config["adminQq"] = ShopAdmin.ToString();
            proxy.Config["enableCardImages"] = "false";
            Check(!Send(shop,10101,100,"/夸我",2).Handled,"Removed duplicate command is no longer registered");
            var plugin=typeof(YuyuShopPlugin);
            var rollField=plugin.GetField("rng",BindingFlags.NonPublic|BindingFlags.Instance);
            rollField.SetValue(shop,new PredictableDiveDice());
            var tutorial=Send(shop,10101,100,"/冒险规则",13);
            Check(tutorial.Handled && tutorial.ReplyText.Contains("6 幕") && tutorial.ReplyText.Contains("撤离")
                && tutorial.ReplyText.Contains("秘语学者") && tutorial.ReplyText.Contains("加注")
                && tutorial.ReplyText.Contains("力竭") && tutorial.ReplyText.Contains("氧气上限 +1")
                && new[]{"/购买","/行囊","/牌面","/战绩","/助威","/状态","/装备"}.All(tutorial.ReplyText.Contains)
                && tutorial.ReplyText.Contains("老千筹码") && Balance(dir,"10101")==60 && proxy.Narrations==0,
                "New player tutorial absorbs full adventure commands, dual-resource rules, relics, and is free");
            var game=Send(shop,10101,100,"/冒险 机械潜师",3);
            Check(game.MentionSender && Balance(dir,"10101")==40 && game.ReplyText.Contains("第 1/6 幕")
                && game.ReplyText.Contains("机械潜师｜体 8/8") && game.ReplyText.Contains("铁锚护符")
                && game.ReplyText.Contains("本局异象") && game.ReplyText.Contains("回复数字")
                && !game.ReplyText.Contains("64%") && !game.ReplyText.Contains("52%"),
                "Game starts with one 20-coin entry, act 1/6, 8/8 diver stamina, relic usage, anomaly, spoiler-free choices, and a mention");
            Check(proxy.Narrations==1 && proxy.AdventureModel=="deepseek-flash" && proxy.Prompt.Contains("深海秘航") &&
                game.ReplyText.StartsWith("鱼鱼一脚"),"RPG uses its dedicated model and prepends narration to authoritative state");
            Send(shop,10101,100,"/冒险",3);
            Check(Balance(dir,"10101")==40,"Replayed start does not charge twice");
            Check(!Send(shop,10101,100,"今晚吃什么",4).Handled && !Send(shop,20202,100,"1",5).Handled,"Other conversations and other players do not advance the game");
            var sparkUse=Send(shop,10101,100,"5",14);
            Check(sparkUse.Handled && sparkUse.ReplyText.Contains("专注加护") && sparkUse.ReplyText.Contains("第 1/6 幕"),
                "Option 5 spends 1 Spark to empower focus on the same act");
            var action=Send(shop,10101,100,"2",6);
            Check(action.ReplyText.Contains("专注加护") && action.ReplyText.Contains("第 2/6 幕"),"Empowered choice advances cleanly to act 2/6");
            Check(proxy.Narrations==2 && action.HistoryNote=="","Numeric actions update current public status without adding a separate historical receipt");
            var occupied = Send(shop,20202,100,"/冒险",7);
            Check(occupied.Handled && occupied.ReplyText.Contains("正在下潜") &&
                !((System.Collections.IEnumerable)Ledger(dir)["Users"]).Cast<Dictionary<string,object>>().Any(u=>(string)u["Id"]=="20202"),
                "A second player cannot take over a group or get charged for entry");
            Check(!Send(shop,10101,100,"@鱼鱼 帮我调查一下游戏版本",16,true).Handled &&
                !Send(shop,20202,100,"鱼鱼，你吃饭了吗",17,true).Handled,
                "Directed ordinary chat from the player and spectators passes through without advancing the game");
            var playerContext = new PromptBuildEvent { GroupId=100, UserId=10101 };
            var spectatorContext = new PromptBuildEvent { GroupId=100, UserId=20202 };
            var unrelatedContext = new PromptBuildEvent { GroupId=101, UserId=10101 };
            shop.OnBeforePromptBuild(playerContext);
            shop.OnBeforePromptBuild(spectatorContext);
            shop.OnBeforePromptBuild(unrelatedContext);
            Check(playerContext.SystemPrompt == spectatorContext.SystemPrompt && playerContext.SystemPrompt.Contains("第 2/6 幕")
                && playerContext.SystemPrompt.Length<115 && !playerContext.SystemPrompt.Contains("装备")
                && unrelatedContext.SystemPrompt=="",
                "Normal replies get only lightweight game status in the occupied conversation");
            shop.Shutdown();shop=new YuyuShopPlugin();shop.Init(host);
            rollField.SetValue(shop,new PredictableDiveDice());
            var heal=Send(shop,10101,100,"4",15);
            Check(heal.Handled && heal.ReplyText.Contains("秘制饭团") && heal.ReplyText.Contains("第 2/6 幕"),
                "Option 4 uses rice ball to restore condition without advancing act");
            var exit=Send(shop,10101,100,"0",8);
            Check(exit.Handled&&exit.MentionSender&&exit.ReplyText.Contains("见好就收")&&exit.ReplyText.Contains("返航结算"),"Push-your-luck option 0 cashes out 100% loot cleanly");
            long coins=Balance(dir,"10101");
            Send(shop,10101,100,"不想继续玩了",8);
            Check(Balance(dir,"10101")==coins,"Redelivered exit does not pay twice");
            var newPlayer = Send(shop,20202,100,"/冒险",18);
            Check(newPlayer.ReplyText.Contains("第 1/6 幕") && Balance(dir,"20202")==20,
                "Once the seat is released another player may start and receive any pending gift");
            var explicitMove = Send(shop,20202,100,"/行动 2",19);
            Check(explicitMove.Handled && explicitMove.ReplyText.Contains("第 2/6 幕")
                && explicitMove.HistoryNote.StartsWith("对方执行了冒险行动。"),
                "Explicit action puts only its public outcome in normal history");
            long afterAction = Balance(dir,"20202");
            var activeLedger=(Dictionary<string,object>)Ledger(dir)["Voyages"];
            var played=(Dictionary<string,object>)activeLedger["100/20202"];
            long heldLoot=Convert.ToInt64(played["Loot"]);
            proxy.Quota(100L);proxy.Quota(100L);
            Check(Balance(dir,"20202")==afterAction+heldLoot && proxy.Deliveries.Count==1 && proxy.Mention==20202
                && proxy.DeliveryReceipt.Contains("限额结束") && !proxy.DeliveryReceipt.Contains("余额"),
                "Quota event settles once without bonus minting, mentions the player, and leaves a short receipt");
            Send(shop,20202,100,"/冒险",9,false,true);
            Check(Balance(dir,"20202")==afterAction+heldLoot,"Limited peer cannot buy another ticket");
            var solo=Send(shop,20202,0,"/单飞",10);
            long after=Balance(dir,"20202");
            Check(solo.Handled && solo.ReplyText.Contains("收获") && new long[]{afterAction+heldLoot-10,afterAction+heldLoot-2,afterAction+heldLoot+8,afterAction+heldLoot+28}.Contains(after),"Solo adventure bare 10-coin dive returns a valid award");
            Send(shop, ShopAdmin, 100, "/发币 20202 200", 109);
            var solo2=Send(shop,20202,100,"/单飞 老千筹码",11);
            var solo3=Send(shop,20202,0,"/单飞",112);
            long after3=Balance(dir,"20202");
            var solo4=Send(shop,20202,100,"/单飞 老千筹码",113);
            Check(solo2.Handled && solo2.ReplyText.Contains("今日 2/3") && solo3.Handled && solo3.ReplyText.Contains("今日 3/3")
                && solo4.Handled && solo4.ReplyText.Contains("3 次") && Balance(dir,"20202")==after3,
                "Daily 3x solo limit is shared across conversations and blocks 4th run");
            var v=new YuyuShopPlugin.Voyage { Gear="网",Loot=3,Step=1,Event=0 };
            var init=plugin.GetMethod("EnsureCharacter",BindingFlags.NonPublic|BindingFlags.Static);
            init.Invoke(null,new object[]{v,"游侠"});
            Check(v.Health==8 && v.Oxygen==6 && v.Job=="寻宝猎人" && v.Potions==1 && v.Loot==3 && v.Step==1,"Existing voyages retain progress and loot during migration");
            var drop=plugin.GetMethod("GrantRandomRelic",BindingFlags.NonPublic|BindingFlags.Instance);
            for(int i=0;i<10;i++)drop.Invoke(shop,new object[]{v});
            Check(v.Relics.Count==8 && v.Loot>3 && v.Potions>1,"Relic pool grants unique relics and converts duplicates cleanly");
            var roll=plugin.GetMethod("IsSuccessfulDiveRoll",BindingFlags.NonPublic|BindingFlags.Static);
            Check((bool)roll.Invoke(null,new object[]{65,65}) && !(bool)roll.Invoke(null,new object[]{66,65}),"Percentile success includes the displayed target number");
            var legacy=new YuyuShopPlugin.Voyage { RulesVersion=2, Job="卫士", Health=12, Sanity=7, Step=2,
                Potions=2,Loot=9, Weapon="水银长枪", Armor="蟹壳盾", Charm="隔音耳塞" };
            init.Invoke(null,new object[]{legacy,"调查员"});
            Check(legacy.Job=="机械潜师" && legacy.Health==8 && legacy.Oxygen==7 && legacy.Step==2
                && legacy.Loot==9 && legacy.Potions==2 && legacy.Relics.Contains("铁锚护符") && legacy.Relics.Contains("回声海螺"),
                "An in-progress legacy RPG save retains progress, condition, relics and coins after migration");
            rollField.SetValue(shop,new PredictableDiveDice());
            var intro=Send(shop,30303,777,"/冒险 秘语学者",30);
            Check(intro.ReplyText.Contains("沉船大厨的黄金菜单") && intro.ReplyText.Contains("第 1/6 幕")
                && intro.ReplyText.Contains("沉没头等舱走廊") && intro.ReplyText.Contains("回声海螺"),
                "Opening establishes the story arc, act 1/6 cohesive location, and scholar relic");
            var l2=Send(shop,30303,777,"1",31);
            Check(l2.ReplyText.Contains("第 2/6 幕") && l2.ReplyText.Contains("倾斜的红酒品鉴室") && l2.ReplyText.Contains("★必掉遗物") && l2.ReplyText.Contains("见好就收"),
                "Act 1 -> Act 2 stays in cohesive campaign, surfaces ★必掉遗物 badge, and unlocks push-your-luck escape");
            shop.Shutdown();shop=new YuyuShopPlugin();shop.Init(host);
            rollField.SetValue(shop,new PredictableDiveDice());
            var l3=Send(shop,30303,777,"1",32);
            Check(proxy.Scene.Contains("沉船大厨的黄金菜单") && proxy.Scene.Contains("本局海况异象")
                && proxy.Scene.Contains("刚刚发生的真实结果") && proxy.Scene.Contains("眼前衔接的场景与人物") && proxy.Scene.Contains("携带遗物"),
                "Narration after reload receives arc context, anomaly, real outcome beat, next room, and relics");
            Check(l3.ReplyText.Contains("第 3/6 幕") && l3.ReplyText.Contains("幽灵后厨冷库"),"Act 3 opens the bespoke branching dilemma");
            var l4=Send(shop,30303,777,"1",33);
            Check(l4.ReplyText.Contains("第 4/6 幕") && l4.ReplyText.Contains("沉没甜品冷房"),"Act 3 -> Act 4 reaches dessert cold room");
            var l5=Send(shop,30303,777,"1",34);
            Check(l5.ReplyText.Contains("第 5/6 幕") && l5.ReplyText.Contains("传菜升降井与火炉回廊"),"Act 4 -> Act 5 reaches dumbwaiter bridge act");
            var l6=Send(shop,30303,777,"1",3401);
            Check(l6.ReplyText.Contains("第 6/6 幕") && l6.ReplyText.Contains("皇家黄金宴会厅"),"Act 6 reaches the arc finale with branch continuity");
            var resolved=Send(shop,30303,777,"1",35);
            Check(resolved.ReplyText.Contains("深海大丰收") && resolved.ReplyText.Contains("斩获"),
                "Completing Act 6 awards high-risk victory epilogue and coins");
            string nextCase=Send(shop,30303,777,"/冒险",36).ReplyText;
            Check(!nextCase.Contains("沉船大厨的黄金菜单") && nextCase.Contains("珊瑚城邦的失窃星钟"),
                "Consecutive runs rotate through distinct story arcs without repeating");
            Send(shop,30303,777,"1",37);
            Send(shop,30303,777,"0",38);
            Send(shop, ShopAdmin, 777, "/发币 30303 200", 3801);
            for (int runNo = 3; runNo <= 5; runNo++)
            {
                var rStart = Send(shop,30303,777,"/冒险",3810 + runNo * 10);
                Check(rStart.Handled && rStart.ReplyText.Contains("第 1/6 幕"), "Daily default allows run #" + runNo + " of 5");
                Send(shop,30303,777,"1",3811 + runNo * 10);
                Send(shop,30303,777,"0",3812 + runNo * 10);
            }
            long beforeDailyLimit = Balance(dir,"30303");
            var hitDailyLim = Send(shop,30303,777,"/冒险",39);
            Check(hitDailyLim.Handled && hitDailyLim.ReplyText.Contains("5 局") && Balance(dir,"30303")==beforeDailyLimit,
                "Daily adventure limit blocks 6th run of the day (default 5/day) without charging coins");

            // Deep-Sea Anomalies: 星辉顺流 (id=4, 2 Spark) & 遗物漂流带 (id=5, 2 starter relics) + Card option transparency
            Send(shop, ShopAdmin, 313, "/发币 31313 100", 3901);
            rollField.SetValue(shop,new AnomalyDiveDice(4));
            var anomSpark = Send(shop,31313,313,"/冒险 寻宝猎人",3902);
            Check(anomSpark.Handled && anomSpark.ReplyText.Contains("星辉顺流") && anomSpark.ReplyText.Contains("灵光 2"),
                "Deep-Sea Anomaly 星辉顺流 grants 2 starting Spark and displays on adventure state");
            Send(shop,31313,313,"1",3903); Send(shop,31313,313,"0",3904);
            rollField.SetValue(shop,new AnomalyDiveDice(5));
            var anomDrift = Send(shop,31313,313,"/冒险 寻宝猎人",3905);
            Check(anomDrift.Handled && anomDrift.ReplyText.Contains("遗物漂流带") && anomDrift.ReplyText.Contains("磁力捞钩") && anomDrift.ReplyText.Contains("潮汐提灯"),
                "Deep-Sea Anomaly 遗物漂流带 grants an extra starter relic and displays relic usages");
            var buildCard = plugin.GetMethod("BuildAdventureCard",BindingFlags.NonPublic|BindingFlags.Static);
            var sampleV = new YuyuShopPlugin.Voyage { Job="寻宝猎人", CaseIndex=0, Step=1, AnomalyId=2, Relics=new List<string>{"潮汐提灯","老千筹码"} };
            init.Invoke(null,new object[]{sampleV,"寻宝猎人"});
            sampleV.Step = 1; sampleV.Relics = new List<string>{"潮汐提灯","老千筹码"};
            var sampleModel = (YuyuShopPlugin.AdventureCardModel)buildCard.Invoke(null, new object[]{ sampleV, "测试", "", "info", false, "", "", -1, false, false });
            Check(sampleModel.TotalActs == 6 && sampleModel.AnomalyName == "黄金潮汐"
                && sampleModel.Relics.Contains("90+失手翻面") && sampleModel.OptionCards.Count == 3
                && sampleModel.OptionCards[0].DropsRelic && sampleModel.OptionCards[0].RiskTag == "中危"
                && sampleModel.OptionCards[1].RiskTag == "高危" && sampleModel.OptionCards[2].RiskLevel == "safe",
                "BuildAdventureCard exposes 6-act anomaly, relic usages, ★必掉遗物 flag, and clear risk levels");
            Send(shop,31313,313,"1",3906); Send(shop,31313,313,"0",3907);
            rollField.SetValue(shop,new PredictableDiveDice());

            // ExtraStake (Acts 1-2 wallet bet), Act 3 WalletBet, and Freeform TRPG action
            Send(shop, ShopAdmin, 666, "/发币 60606 200", 50);
            var stStart = Send(shop,60606,666,"/冒险 机械潜师",51);
            Check(stStart.Handled && Balance(dir,"60606")==180, "ExtraStake test player starts voyage with 20 entry");
            var stQuick = Send(shop,60606,666,"6",52);
            Check(stQuick.Handled && Balance(dir,"60606")==165 && stQuick.ReplyText.Contains("加码 15"), "Option 6 stakes 15 wallet coins");
            var stAdd = Send(shop,60606,666,"加注 25",53);
            Check(stAdd.Handled && Balance(dir,"60606")==140 && stAdd.ReplyText.Contains("累计 40"), "Explicit stake adds up to 40 cap");
            var stOver = Send(shop,60606,666,"加注 10",54);
            Check(stOver.Handled && Balance(dir,"60606")==140 && stOver.ReplyText.Contains("封顶"), "ExtraStake enforces 40-coin cap");
            Send(shop,60606,666,"1",55);
            Send(shop,60606,666,"1",56);
            var stLate = Send(shop,60606,666,"加注 10",57);
            Check(stLate.Handled && Balance(dir,"60606")==140 && stLate.ReplyText.Contains("前两幕"), "ExtraStake closes after Act 2");
            var stAct3Wallet = Send(shop,60606,666,"3",58);
            Check(stAct3Wallet.Handled && Balance(dir,"60606")==130 && (stAct3Wallet.ReplyText.Contains("+24币") || stAct3Wallet.ReplyText.Contains("+26币")) && stAct3Wallet.ReplyText.Contains("线索+1"), "Act 3 WalletBet spends 10 wallet coins and awards high loot on success");
            Send(shop,60606,666,"1",59);
            Send(shop,60606,666,"1",590);
            var stWin = Send(shop,60606,666,"1",60);
            Check(stWin.Handled && stWin.ReplyText.Contains("契约翻1.8倍 72币") && Balance(dir,"60606") > 130 + 72,
                "High-risk Act 6 clear pays 1.8x ExtraStake bonus");

            string jfTag, jfTier, jfBrief; int jfClever;
            YuyuShopPlugin.ParseFreeformJudgeJson("{\"tag\":\"Talk\",\"tier\":\"hard\",\"clever\":12,\"coins\":999,\"brief\":\"装作大厨助手套话\\n\"}", "原话", out jfTag, out jfTier, out jfClever, out jfBrief);
            Check(jfTag == "Talk" && jfTier == "hard" && jfClever == 8 && jfBrief == "装作大厨助手套话",
                "ParseFreeformJudgeJson clamps clever, sanitizes brief, and ignores injected coin fields");
            YuyuShopPlugin.ParseFreeformJudgeJson("非JSON乱码", "撬开后门铜锁找线索", out jfTag, out jfTier, out jfClever, out jfBrief);
            Check(jfTag == "Lock" && jfTier == "normal" && jfBrief.Contains("撬开"),
                "ParseFreeformJudgeJson falls back cleanly when model output is non-JSON");
            Send(shop, ShopAdmin, 777, "/发币 70707 100", 61);
            Send(shop,70707,777,"/冒险 寻宝猎人",62);
            var ffAct = Send(shop,70707,777,"行动让鱼鱼装晕引开守卫我去撬锁",63);
            Check(ffAct.Handled && ffAct.ReplyText.Contains("第 2/6 幕") && ffAct.HistoryNote.StartsWith("对方执行了冒险行动。")
                && proxy.Scene.Contains("装晕引开守卫"),
                "No-space freeform '行动...' advances the campaign and feeds real action beat to DM");
            var ffTry = Send(shop,70707,777,"试试把胡椒粉撒进汤锅",631);
            Check(ffTry.Handled && ffTry.ReplyText.Contains("第 3/6 幕"), "No-space freeform '试试...' advances the campaign");
            var ffGt = Send(shop,70707,777,">撬开暗锁摸线索",632);
            Check(ffGt.Handled && ffGt.ReplyText.Contains("第 4/6 幕"), "No-space freeform '>...' advances the campaign");
            Check(!Send(shop,70707,777,"今晚吃什么啊",64).Handled && !Send(shop,70707,777,"梭哈！",641).Handled,
                "Ordinary chat stays ignored even when player is in an active TRPG voyage");
            Send(shop,70707,777,"0",65);

            // Tarot Card Collection (random 8-card draw; duplicates yield +2 coins both before & after full set -> 【星穹护符】)
            Send(shop, ShopAdmin, 778, "/发币 80808 500", 700);
            proxy.Config["adventureDailyLimit"] = "20";
            Send(shop,80808,778,"/冒险 寻宝猎人",710);
            for (int mv = 1; mv <= 5; mv++) Send(shop,80808,778,"1",710 + mv);
            var tarotFirst = Send(shop,80808,778,"3",716);
            var u80First = ((System.Collections.IEnumerable)Ledger(dir)["Users"]).Cast<Dictionary<string,object>>().Single(u => (string)u["Id"] == "80808");
            Check(tarotFirst.ReplyText.Contains("点亮塔罗星牌")
                && ((System.Collections.IEnumerable)u80First["TarotCards"]).Cast<object>().Count() == 1
                && Convert.ToInt32(u80First["TarotStars"]) == 0,
                "First Act 6 clear lights up a new Tarot card without duplicate star");

            // Second clear with PredictableDiveDice rolls card 0 again -> duplicate converts to +2 coins even before 8/8!
            Send(shop,80808,778,"/冒险 寻宝猎人",720);
            for (int mv = 1; mv <= 5; mv++) Send(shop,80808,778,"1",720 + mv);
            long balBeforeDupPre = Balance(dir,"80808");
            var vPre = (Dictionary<string,object>)((Dictionary<string,object>)Ledger(dir)["Voyages"])["778/80808"];
            long lootPre = Convert.ToInt64(vPre["Loot"]), cluesPre = Convert.ToInt64(vPre["Clues"]);
            var tarotDupPre = Send(shop,80808,778,"3",726);
            var u80DupPre = ((System.Collections.IEnumerable)Ledger(dir)["Users"]).Cast<Dictionary<string,object>>().Single(u => (string)u["Id"] == "80808");
            Check(tarotDupPre.ReplyText.Contains("重复塔罗") && tarotDupPre.ReplyText.Contains("+2 币")
                && ((System.Collections.IEnumerable)u80DupPre["TarotCards"]).Cast<object>().Count() == 1
                && Convert.ToInt32(u80DupPre["TarotStars"]) == 1
                && Balance(dir,"80808") == balBeforeDupPre + lootPre + cluesPre + 2,
                "Duplicate Tarot draw converts into +2 coins cleanly before full set");

            rollField.SetValue(shop,new SequentialTarotDice(1));
            for (int tRun = 1; tRun < 8; tRun++)
            {
                Send(shop,80808,778,"/冒险 寻宝猎人",730 + tRun * 10);
                for (int mv = 1; mv <= 5; mv++) Send(shop,80808,778,"1",730 + tRun * 10 + mv);
                Send(shop,80808,778,"3",730 + tRun * 10 + 6);
            }
            var u80 = ((System.Collections.IEnumerable)Ledger(dir)["Users"]).Cast<Dictionary<string,object>>().Single(u => (string)u["Id"] == "80808");
            var tc80 = ((System.Collections.IEnumerable)u80["TarotCards"]).Cast<object>().Select(x => Convert.ToInt32(x)).Distinct().ToArray();
            Check(tc80.Length == 8, "Collecting cards 0..7 unlocks all 8 distinct Tarot cards");

            var charmedStart = Send(shop,80808,778,"/冒险 寻宝猎人",810);
            Check(charmedStart.Handled && charmedStart.ReplyText.Contains("星穹护符") && charmedStart.ReplyText.Contains("体 8/8") && charmedStart.ReplyText.Contains("氧 7/7") && charmedStart.ReplyText.Contains("饭团 1"),
                "Collecting all 8 Tarot cards automatically grants 【星穹护符】(+1 MaxO2 only) on dive start");
            for (int mv = 1; mv <= 5; mv++) Send(shop,80808,778,"1",810 + mv);
            long balBeforeDupFull = Balance(dir,"80808");
            var vFull = (Dictionary<string,object>)((Dictionary<string,object>)Ledger(dir)["Voyages"])["778/80808"];
            long lootFull = Convert.ToInt64(vFull["Loot"]), cluesFull = Convert.ToInt64(vFull["Clues"]);
            var tarotDupFull = Send(shop,80808,778,"3",816);
            var u80After = ((System.Collections.IEnumerable)Ledger(dir)["Users"]).Cast<Dictionary<string,object>>().Single(u => (string)u["Id"] == "80808");
            Check(tarotDupFull.ReplyText.Contains("重复塔罗") && tarotDupFull.ReplyText.Contains("+2 币")
                && Convert.ToInt32(u80After["TarotStars"]) == 2
                && Balance(dir,"80808") == balBeforeDupFull + lootFull + cluesFull + 2,
                "Act 6 clear after full Tarot set awards +2 duplicate coins and increments TarotStars");
            Send(shop,80808,778,"/冒险",820);
            Send(shop,80808,778,"1",821);
            Send(shop,80808,778,"0",822);
            var u80Extract = ((System.Collections.IEnumerable)Ledger(dir)["Users"]).Cast<Dictionary<string,object>>().Single(u => (string)u["Id"] == "80808");
            Check(Convert.ToInt32(u80Extract["TarotStars"]) == 2, "Early Act 2 extraction does not award a Tarot card");
            rollField.SetValue(shop,new PredictableDiveDice());
            proxy.Config["adventureDailyLimit"] = "5";

            // Group adventure occupancy must not block /单飞 for other members or active player, and idle runs auto-settle.
            proxy.Deliveries.Clear();
            Send(shop, ShopAdmin, 888, "/发币 40404 100", 40);
            Send(shop, ShopAdmin, 888, "/发币 50505 100", 41);
            var startGroup888 = Send(shop,40404,888,"/冒险",42);
            Check(startGroup888.Handled && startGroup888.ReplyText.Contains("第 1/6 幕"),"Player starts a group voyage in group 888");
            long beforeSoloOther = Balance(dir,"50505");
            var otherSolo = Send(shop,50505,888,"/单飞 潮汐提灯",43);
            long afterSoloOther = Balance(dir,"50505");
            Check(otherSolo.Handled && !otherSolo.ReplyText.Contains("正在下潜") && otherSolo.ReplyText.Contains("收获")
                && new long[]{beforeSoloOther-20,beforeSoloOther-6,beforeSoloOther+10,beforeSoloOther+44}.Contains(afterSoloOther),
                "Another group member can run /单飞 even while a voyage occupies the group");
            long beforeSoloSelf = Balance(dir,"40404");
            var selfSolo = Send(shop,40404,888,"/单飞 老千筹码",44);
            long afterSoloSelf = Balance(dir,"40404");
            Check(selfSolo.Handled && selfSolo.ReplyText.Contains("收获")
                && new long[]{beforeSoloSelf-40,beforeSoloSelf-20,beforeSoloSelf+15,beforeSoloSelf+60,beforeSoloSelf+240}.Contains(afterSoloSelf),
                "Active adventure player can also run /单飞 without being redirected to /状态");
            var beforeTickLedger = (Dictionary<string,object>)Ledger(dir)["Voyages"];
            Check(beforeTickLedger.ContainsKey("888/40404"),"Group voyage stays active before AFK timeout");
            shop.OnTick(DateTime.UtcNow.AddMinutes(10));
            Check(((Dictionary<string,object>)Ledger(dir)["Voyages"]).ContainsKey("888/40404"),
                "OnTick keeps voyage active within 20 minutes of inactivity");
            long beforeTimeoutCoins = Balance(dir,"40404");
            long activeLoot = Convert.ToInt64(((Dictionary<string,object>)((Dictionary<string,object>)Ledger(dir)["Voyages"])["888/40404"])["Loot"]);
            shop.OnTick(DateTime.UtcNow.AddMinutes(21));
            var afterTimeoutLedger = (Dictionary<string,object>)Ledger(dir)["Voyages"];
            Check(!afterTimeoutLedger.ContainsKey("888/40404")
                && Balance(dir,"40404") == beforeTimeoutCoins + activeLoot
                && proxy.Deliveries.Count > 0 && proxy.DeliveryReceipt.Contains("超时") && proxy.Mention == 40404,
                "Idle voyage auto-settles after 20 minutes with zero bonus and notifies player");
            var nextAfterTimeout = Send(shop,50505,888,"/冒险",45);
            Check(nextAfterTimeout.Handled && nextAfterTimeout.ReplyText.Contains("第 1/6 幕"),
                "Released group allows a new adventure after AFK auto-settlement");
            Send(shop,50505,888,"/撤离",46);

            var acceptNarration = plugin.GetMethod("IsAcceptableNarration",BindingFlags.NonPublic|BindingFlags.Static);
            Check((bool)acceptNarration.Invoke(null,new object[]{"17年前的3艘渔船在雾里返航。"})
                && !(bool)acceptNarration.Invoke(null,new object[]{"@张三 掉了3点血"})
                && !(bool)acceptNarration.Invoke(null,new object[]{"HP只剩5"})
                && !(bool)acceptNarration.Invoke(null,new object[]{"成功率 65%"})
                && !(bool)acceptNarration.Invoke(null,new object[]{"获得10鱼鱼币"})
                && !(bool)acceptNarration.Invoke(null,new object[]{"战利品 8币"})
                && !(bool)acceptNarration.Invoke(null,new object[]{"氧气-2"}),
                "NarrateVoyage allows narrative numerals while blocking game stats, coins and mentions");

            var assign=plugin.GetMethod("AssignArc",BindingFlags.NonPublic|BindingFlags.Instance);
            var accountType=plugin.GetNestedType("UserAccount",BindingFlags.NonPublic);
            var deckAccount=Activator.CreateInstance(accountType,true);
            var firstEightArcs=new HashSet<int>();
            var wbActIndices=new HashSet<int>();
            var act6Tags=new HashSet<string>();
            int prevArc = -1;
            bool noImmediateRepeat = true;
            for(int k=0;k<16;k++)
            {
                var run=new YuyuShopPlugin.Voyage();
                assign.Invoke(shop,new object[]{deckAccount,run});
                if(k<8)firstEightArcs.Add(run.CaseIndex);
                if(run.CaseIndex==prevArc)noImmediateRepeat=false;
                prevArc=run.CaseIndex;
            }
            var arcsField = plugin.GetField("AbyssArcs", BindingFlags.NonPublic | BindingFlags.Static);
            var allArcs = (Array)arcsField.GetValue(null);
            for (int ai = 0; ai < allArcs.Length; ai++)
            {
                var arcObj = allArcs.GetValue(ai);
                var actsArr = (Array)arcObj.GetType().GetField("Acts").GetValue(arcObj);
                if (actsArr.Length != 6) throw new Exception("Arc " + ai + " does not have 6 acts");
                for (int si = 0; si < actsArr.Length; si++)
                {
                    var actObj = actsArr.GetValue(si);
                    var optsArr = (Array)actObj.GetType().GetField("Options").GetValue(actObj);
                    for (int oi = 0; oi < optsArr.Length; oi++)
                    {
                        var oObj = optsArr.GetValue(oi);
                        if (Convert.ToInt32(oObj.GetType().GetField("WalletCost").GetValue(oObj)) > 0)
                            wbActIndices.Add(si);
                        if (si == 5 && oi < 2)
                            act6Tags.Add((string)oObj.GetType().GetField("Tag").GetValue(oObj));
                    }
                }
            }
            Check(allArcs.Length==8 && firstEightArcs.Count==8 && noImmediateRepeat && wbActIndices.Count >= 4 && act6Tags.Count >= 4,
                "All 8 bespoke 6-act campaigns appear before repeating with non-isomorphic WalletBet acts and finale tags");
            VerifyTransferReplay(dir);
            string legacyDir=Path.Combine(dir,"old-concurrent");
            Directory.CreateDirectory(legacyDir);
            string legacyLedger="{\"UpdateGiftPaid\":true,\"Users\":[{\"Id\":\"10101\",\"Coins\":5},{\"Id\":\"20202\",\"Coins\":7}],"
                + "\"Voyages\":{\"999/10101\":{\"Group\":999,\"Player\":\"10101\",\"Loot\":2,\"Step\":1},"
                + "\"999/20202\":{\"Group\":999,\"Player\":\"20202\",\"Loot\":9,\"Step\":3}}}";
            File.WriteAllText(Path.Combine(legacyDir,"ledger.json"),legacyLedger);
            var migratedShop=new YuyuShopPlugin();
            ShopHostProxy migratedProxy;
            migratedShop.Init(ShopHostProxy.Create(legacyDir, out migratedProxy));
            var migrated=(Dictionary<string,object>)Ledger(legacyDir)["Voyages"];
            Check(migrated.Count==1 && migrated.ContainsKey("999/20202") && Balance(legacyDir,"10101")==27,
                "Migration keeps the most advanced old game and refunds the displaced player with earned loot");

            var checks = new[] { "/签到", "/签到", "/钱包", "/排行", "/投喂榜", "/转账 @20202 1", "/投喂", "/运势",
                "/盲盒", "/发币 10101 50", "/扣币 10101 1", "/商店状态", "/重置签到 10101", "/冒险规则", "/状态", "/装备", "/撤离", "/结束游戏", "/行动", "/单飞 假装备" };
            for (int i = 0; i < checks.Length; i++)
            {
                bool management = privateCommands.Any(c => checks[i] == "/" + c || checks[i].StartsWith("/" + c + " "));
                var receipt = Send(shop, management ? ShopAdmin : 10101, 123, checks[i], 200 + i);
                Check(receipt.Handled && !String.IsNullOrEmpty(receipt.ReplyText) && !String.IsNullOrEmpty(receipt.HistoryNote)
                    && receipt.HistoryNote.Length < 64 && !receipt.HistoryNote.Contains("余额") && !receipt.HistoryNote.Contains("\n")
                    && !String.Equals(receipt.ReplyText, receipt.HistoryNote, StringComparison.Ordinal),
                    "Command returns a separate brief receipt: " + checks[i]);
            }
            var denied = Send(shop, 10101, 123, "/发币 20202 50", 300);
            Check(denied.HistoryNote.Contains("没有权限"), "Denied admin commands leave an accurate receipt");
            var shopCommand = shop.Commands.Single();
            proxy.CurUserId = 10101;
            Check(shopCommand.HistoryNote("状态", shopCommand.Run("状态")).Contains("没有权限")
                && !shopCommand.Run("status").Contains("注册玩家"), "Double slash shop status denies unauthorised QQs");
            proxy.CurUserId = ShopAdmin;
            Check(shopCommand.HistoryNote("状态", shopCommand.Run("状态")).Contains("运营状态")
                && shopCommand.Run("status").Contains("注册玩家") && !shopCommand.Run("").Contains("/发币")
                && shopCommand.HistoryNote("", shopCommand.Run("")).Contains("帮助"), "Double slash shop gates status and keeps help public");
            proxy.CurUserId = 0;

            var repeatedView = Send(shop, 10101, 123, "/钱包", 302);
            Check(repeatedView.Handled && !String.IsNullOrWhiteSpace(repeatedView.ReplyText)
                && repeatedView.HistoryNote == "" && Send(shop, 10101, 123, "/排行", 303).HistoryNote == ""
                && Send(shop, 10101, 124, "/钱包", 304).HistoryNote.Contains("钱包")
                && Send(shop, 20202, 123, "/钱包", 305).HistoryNote.Contains("钱包"),
                "Repeated views keep the actual response and merge receipts only for the same viewer and group");
            Check(Send(shop, 10101, 123, "/签到", 306).HistoryNote.Length > 0
                && Send(shop, 10101, 123, "/签到", 307).HistoryNote.Length > 0,
                "Read-only coalescing does not swallow sign-in outcomes");

            var form=typeof(IPluginHost).Assembly.GetType("DSDream.DreamForm");
            var flags=BindingFlags.Static|BindingFlags.NonPublic;
            const string separator = "\n──── 前情分段 ────\n";
            string legacySummary = "最近约定周五见" + separator + "较早开始备考" + separator + "最早提到搬家";
            var buildSummaryPrompt = form.GetMethod("BuildRollingSummaryPrompt",flags);
            string ask = (string)buildSummaryPrompt.Invoke(null,new object[]{legacySummary,"新消息说周五改到周六",1000});
            Check(ask.Contains("最近约定周五见") && ask.Contains("较早开始备考") && ask.Contains("最早提到搬家")
                && ask.Contains("新消息说周五改到周六") && !ask.Contains(separator),
                "First rolling compression includes all legacy recaps and the newly evicted dialogue");
            var summaryHost=System.Runtime.Serialization.FormatterServices.GetUninitializedObject(form);
            var instanceFlags=BindingFlags.Instance|BindingFlags.NonPublic;
            form.GetField("chatLock",instanceFlags).SetValue(summaryHost,new object());
            var storedRecaps=new Dictionary<string,string>{{"g100",legacySummary}};
            form.GetField("qqSummaries",instanceFlags).SetValue(summaryHost,storedRecaps);
            form.GetField("chatSummaryMax",instanceFlags).SetValue(summaryHost,1000);
            var getSummary=form.GetMethod("GetPeerSummary",instanceFlags);
            var currentSummary=(string)getSummary.Invoke(summaryHost,new object[]{"g100"});
            Check(currentSummary.Contains("最近约定周五见")&&currentSummary.Contains("最早提到搬家")
                && !currentSummary.Contains("\n"),"Existing three-part storage renders as one recap before migration");
            storedRecaps["g100"]="已经搬家，正在备考，约定周六见。";
            ask=(string)buildSummaryPrompt.Invoke(null,new object[]{storedRecaps["g100"],"补充说约在书店见",1000});
            Check(ask.Contains("约定周六见")&&ask.Contains("约在书店见")&&!ask.Contains("最近约定周五见"),
                "Subsequent rolling updates use the single merged recap and the new dialogue");
            string fallback=(string)form.GetMethod("BuildRollingSummaryFallback",flags).Invoke(null,
                new object[]{legacySummary,"新话题"+new string('甲',1500)+"结束",1000});
            Check(fallback.Length<=1000 && fallback.Contains("最近约定周五见") && fallback.Contains("最早提到搬家")
                && fallback.Contains("新话题") && !fallback.Contains("\n"),"Offline fallback preserves both old and new material in one bounded recap");
            string timeline=String.Join("\n",Enumerable.Repeat("鱼鱼: [发了表情包：不许学我] "+new string('甲',200),10));
            string context=(string)form.GetMethod("CleanMemeForSpeech",flags).Invoke(null,new object[]{timeline});
            Check(context.Length>1500 && context.Split('\n').Length==10 && !context.Contains("不许学我") && context.Contains("回了张表情"),"All 10 recent lines survive even above 1500 characters, with outgoing meme captions hidden");
            VerifyReceiptStorage(form, dir);

            int bRew; string bTier, bFlav; bool bPoke;
            var boxSamples = new[] { 0.05, 0.20, 0.50, 0.75, 0.95, 0.99 };
            var boxGot = new int[boxSamples.Length];
            for (int bi = 0; bi < boxSamples.Length; bi++)
            {
                YuyuShopPlugin.RollBlindBox(boxSamples[bi], 20, out bRew, out bTier, out bPoke, out bFlav);
                boxGot[bi] = bRew;
            }
            double evSum = 0.0;
            for (int ui = 0; ui < 1000; ui++)
            {
                YuyuShopPlugin.RollBlindBox((ui + 0.5) / 1000.0, 20, out bRew, out bTier, out bPoke, out bFlav);
                evSum += bRew;
            }
            Check(boxGot.SequenceEqual(new[] { 0, 10, 16, 24, 40, 100 }) && Math.Abs(evSum / 1000.0 - 18.0) < 1e-9,
                "Blind box tiers match 0/10/16/24/40/100 and exact 90.0% RTP");

            double soloEvSum = 0.0;
            for (int si = 0; si < 100; si++) soloEvSum += YuyuShopPlugin.RollSoloReward(si);
            Check(YuyuShopPlugin.SoloGearCost("") == 10 && Math.Abs(soloEvSum / 100.0 - 10.0) < 1e-9,
                "/单飞 default 10-coin solo voyage maintains exact 100.0% RTP (EV = 10.0 / 10 coins)");

            string[] advJobs = new[] { "寻宝猎人", "机械潜师", "秘语学者" };
            bool advEconOk = true;
            foreach (string jName in advJobs)
            {
                double r0 = YuyuShopPlugin.SimulateAdventureRtp(4000, jName, 0, false, 123, false);
                double r40 = YuyuShopPlugin.SimulateAdventureRtp(4000, jName, 40, false, 456, false);
                double rw = YuyuShopPlugin.SimulateAdventureRtp(4000, jName, 20, true, 789, false);
                double rt0 = YuyuShopPlugin.SimulateAdventureRtp(4000, jName, 0, false, 321, true);
                double rt40 = YuyuShopPlugin.SimulateAdventureRtp(4000, jName, 40, false, 654, true);
                if (r0 < 90.0 || r0 > 112.0 || r40 < 85.0 || r40 > 108.0 || rw < 80.0 || rw > 105.0 || rt0 < 95.0 || rt0 > 128.0 || rt40 < 90.0 || rt40 > 118.0)
                    advEconOk = false;
            }
            Check(advEconOk, "Deep-Sea Adventure Monte Carlo RTP stays around ~100% break-even (80%~112% normal, 90%~128% full Tarot)");

            // Constellation Cards PNG + Animated d100 GIF Delivery Tests
            Func<string, byte[]> decodeOneBotImg = json =>
            {
                var serImg = new CompatJsonSerializer { MaxJsonLength = 16 * 1024 * 1024 };
                var obj = serImg.DeserializeObject(json) as Dictionary<string, object>;
                var msgArr = (System.Collections.IEnumerable)obj["message"];
                foreach (Dictionary<string, object> seg in msgArr)
                {
                    if ((string)seg["type"] == "image")
                    {
                        var data = (Dictionary<string, object>)seg["data"];
                        string fUri = (string)data["file"];
                        return Convert.FromBase64String(fUri.Substring("base64://".Length));
                    }
                }
                return null;
            };

            proxy.Config["enableCardImages"] = "true";
            Send(shop, ShopAdmin, 999, "/发币 90909 300", 900);
            Send(shop,90909,999,"/投喂",9001);
            proxy.Deliveries.Clear();
            var imgStart = Send(shop,90909,999,"/冒险 机械潜师",901);
            Check(imgStart.Handled && imgStart.ReplyText == null && proxy.Deliveries.Count == 1, "Adventure start sends single Constellation PNG card");
            byte[] startPng = decodeOneBotImg(proxy.Deliveries[0]);
            using (var msStart = new MemoryStream(startPng))
            using (var imStart = Image.FromStream(msStart))
            {
                Check(imStart.RawFormat.Equals(ImageFormat.Png) && imStart.Width == 700 && imStart.Height > 260,
                    "Adventure card PNG decodes cleanly at 700px width");
            }

            proxy.Deliveries.Clear();
            var imgTurn = Send(shop,90909,999,"1",902);
            Check(imgTurn.Handled && imgTurn.ReplyText == null && proxy.Deliveries.Count == 2,
                "Dice-checked turn emits animated d100 GIF followed by Constellation Adventure PNG");
            byte[] gifBytes = decodeOneBotImg(proxy.Deliveries[0]);
            byte[] turnPng = decodeOneBotImg(proxy.Deliveries[1]);
            using (var msGif = new MemoryStream(gifBytes))
            using (var imGif = Image.FromStream(msGif))
            using (var msTurn = new MemoryStream(turnPng))
            using (var imTurn = Image.FromStream(msTurn))
            {
                int frames = imGif.GetFrameCount(FrameDimension.Time);
                Check(imGif.RawFormat.Equals(ImageFormat.Gif) && imGif.Width == 340 && imGif.Height == 176 && frames >= 12
                    && imTurn.RawFormat.Equals(ImageFormat.Png) && imTurn.Width == 700,
                    "Animated d100 GIF contains >=12 valid frames (340x176) and follow-up PNG is 700px");
            }
            Send(shop,90909,999,"0",903);

            int publicHelpH = 0;
            foreach (var imgCmd in new[] { "/牌面", "/钱包", "/商店", "/排行", "/投喂榜", "/help", "/冒险规则" })
            {
                proxy.Deliveries.Clear();
                var cr = Send(shop,90909,999,imgCmd,910 + imgCmd.Length);
                byte[] cp = decodeOneBotImg(proxy.Deliveries[0]);
                using (var msC = new MemoryStream(cp))
                using (var imC = Image.FromStream(msC))
                {
                    Check(cr.Handled && cr.ReplyText == null && !String.IsNullOrEmpty(cr.HistoryNote)
                        && proxy.Deliveries.Count == 1 && imC.RawFormat.Equals(ImageFormat.Png) && imC.Width >= 620,
                        "Command renders and sends valid Constellation PNG card: " + imgCmd);
                    if (imgCmd == "/help") publicHelpH = imC.Height;
                }
            }
            proxy.Deliveries.Clear();
            var ownerHelpImg = Send(shop,90909,999,"/help",919,owner:true);
            using (var msOH = new MemoryStream(decodeOneBotImg(proxy.Deliveries[0])))
            using (var imOH = Image.FromStream(msOH))
            {
                Check(ownerHelpImg.Handled && ownerHelpImg.ReplyText == null && imOH.RawFormat.Equals(ImageFormat.Png) && imOH.Height == publicHelpH,
                    "Owner /help PNG is the same public guide");
            }
            proxy.Deliveries.Clear();
            Check(Send(shop,90909,999,"/help 管理",923,owner:true).HistoryNote.Contains("没有权限")
                && proxy.Deliveries.Count == 0, "Denied management help does not send a card");
            var adminHelpImg = Send(shop,ShopAdmin,999,"/help 管理",924);
            using (var msAdmin = new MemoryStream(decodeOneBotImg(proxy.Deliveries.Single())))
            using (var imAdmin = Image.FromStream(msAdmin))
            {
                Check(adminHelpImg.Handled && adminHelpImg.ReplyText == null && imAdmin.RawFormat.Equals(ImageFormat.Png) && imAdmin.Height < publicHelpH,
                    "Only the independently configured admin gets a separate, compact management guide PNG");
            }

            proxy.Deliveries.Clear();
            var deskTarot = Send(shop,0,0,"/牌面",920);
            var deskHelp = Send(shop,0,0,"/help",921);
            var deskRules = Send(shop,0,0,"/冒险规则",922);
            Check(deskTarot.Handled && proxy.Deliveries.Count == 0 && !String.IsNullOrEmpty(deskTarot.ReplyText)
                && deskTarot.ReplyText.Contains("深海星穹塔罗图鉴")
                && deskHelp.Handled && deskHelp.ReplyText.Contains("鱼鱼小卖部")
                && deskRules.Handled && deskRules.ReplyText.Contains("指令大全"),
                "Desktop chat falls back cleanly to readable text for /牌面, /help, and /冒险规则");

            string lzTag, lzTier, lzBrief;
            int lzClever;
            YuyuShopPlugin.ParseFreeformJudgeJson("{\"tag\":\"Safe\",\"tier\":\"easy\",\"clever\":5,\"brief\":\"装死混过关\"}", "装死", out lzTag, out lzTier, out lzClever, out lzBrief);
            Check(lzTier == "bad" && lzClever <= -15 && lzTag != "Safe",
                "ParseFreeformJudgeJson overrides hallucinated Safe/easy judge for bare '装死' into tier=bad penalty");
            YuyuShopPlugin.ParseFreeformJudgeJson("{\"tag\":\"Safe\",\"tier\":\"easy\",\"clever\":4,\"brief\":\"继续躺平\"}", "继续躺平", out lzTag, out lzTier, out lzClever, out lzBrief);
            Check(lzTier == "bad" && lzClever <= -15,
                "ParseFreeformJudgeJson rejects '继续躺平' as tier=bad");
            YuyuShopPlugin.ParseFreeformJudgeJson("{\"tag\":\"Talk\",\"tier\":\"normal\",\"clever\":6,\"brief\":\"装晕引开守卫再去撬锁\"}", "让鱼鱼装晕引开守卫我去撬锁", out lzTag, out lzTier, out lzClever, out lzBrief);
            Check(lzTier == "normal" && lzClever == 6,
                "ParseFreeformJudgeJson preserves multi-step tactical freeform ideas without false positive");

            proxy.Config["enableCardImages"] = "false";
            rollField.SetValue(shop, new PredictableDiveDice());
            Send(shop, ShopAdmin, 998, "/发币 91919 200", 950);
            Send(shop, 91919, 998, "/冒险 机械潜师", 951);
            var zStartV = (Dictionary<string, object>)((Dictionary<string, object>)Ledger(dir)["Voyages"])["998/91919"];
            long startHp91 = Convert.ToInt64(zStartV["Health"]);
            var z1 = Send(shop, 91919, 998, "行动装死", 952);
            var vz1 = (Dictionary<string, object>)((Dictionary<string, object>)Ledger(dir)["Voyages"])["998/91919"];
            Check(z1.Handled && z1.ReplyText.Contains("半枚硬币也没摸着")
                && Convert.ToInt64(vz1["Loot"]) == 0 && Convert.ToInt64(vz1["Clues"]) == 0
                && ((System.Collections.IEnumerable)vz1["FreeformLog"]).Cast<object>().Count() == 1,
                "First '行动装死' gets flagged as 敷衍拖延 and grants 0 coins and 0 clues");

            var z2 = Send(shop, 91919, 998, "行动继续装死", 953);
            var vz2 = (Dictionary<string, object>)((Dictionary<string, object>)Ledger(dir)["Voyages"])["998/91919"];
            Check(z2.Handled && Convert.ToInt64(vz2["Loot"]) == 0 && Convert.ToInt64(vz2["Clues"]) == 0
                && ((System.Collections.IEnumerable)vz2["FreeformLog"]).Cast<object>().Count() == 2,
                "Repeated '行动继续装死' is recorded in FreeformLog and grants 0 loot");

            rollField.SetValue(shop, new FixedRollDice(16));
            var z3 = Send(shop, 91919, 998, "行动躺在地上装死", 954);
            var vz3 = (Dictionary<string, object>)((Dictionary<string, object>)Ledger(dir)["Voyages"])["998/91919"];
            Check(z3.Handled && z3.ReplyText.Contains("判定 16/15，败！") && z3.ReplyText.Contains("彻底穿帮") && Convert.ToInt64(vz3["Health"]) == startHp91 - 3,
                "3rd repeated '装死' triggers 彻底识破 capped at 15% (roll=16 fails and deals 3 HP damage after 铁锚护符)");

            rollField.SetValue(shop, new FixedRollDice(80));
            var z4 = Send(shop, 91919, 998, "行动稳妥绕开机关", 955);
            Check(z4.Handled && z4.ReplyText.Contains("判定 80/") && z4.ReplyText.Contains("败！") && !z4.ReplyText.Contains("散落硬币"),
                "Non-retreat 'Safe' phrasing on Act 4 no longer gives 100% auto-win or free coins (fails 80/66 roll)");

            rollField.SetValue(shop, new PredictableDiveDice());
            Send(shop, ShopAdmin, 998, "/发币 93939 200", 9560);
            Send(shop, 93939, 998, "/冒险 机械潜师", 9561);
            for (int mv = 1; mv <= 5; mv++) Send(shop, 93939, 998, "1", 9561 + mv);
            rollField.SetValue(shop, new FixedRollDice(55));
            var z6 = Send(shop, 93939, 998, "行动装死", 957);
            Check(z6.Handled && z6.ReplyText.Contains("败！") && !z6.ReplyText.Contains("安全返航"),
                "Act 6 '行动装死' cannot abuse Safe auto-retreat ending and fails roll=55");
            Send(shop, 93939, 998, "0", 958);

            rollField.SetValue(shop, new PredictableDiveDice());
            Send(shop, ShopAdmin, 998, "/发币 92929 200", 960);
            Send(shop, 92929, 998, "/冒险 寻宝猎人", 961);
            var pep1 = Send(shop, 92929, 998, "行动把胡椒粉撒进汤锅", 9610);
            var vPep1 = (Dictionary<string, object>)((Dictionary<string, object>)Ledger(dir)["Voyages"])["998/92929"];
            long lootAfterPep1 = Convert.ToInt64(vPep1["Loot"]);
            var pep2 = Send(shop, 92929, 998, "行动再次把胡椒粉撒进汤锅", 9611);
            var vPep2 = (Dictionary<string, object>)((Dictionary<string, object>)Ledger(dir)["Voyages"])["998/92929"];
            Check(pep1.Handled && lootAfterPep1 > 0 && pep2.Handled
                && pep2.ReplyText.Contains("老办法威力大减") && Convert.ToInt64(vPep2["Loot"]) == lootAfterPep1,
                "Repeated non-lazy freeform trick triggers 老招失效 with zero extra loot");
            for (int mv = 3; mv <= 5; mv++) Send(shop, 92929, 998, "1", 961 + mv);
            var retreatOk = Send(shop, 92929, 998, "行动见好就收撤离", 967);
            Check(retreatOk.Handled && retreatOk.ReplyText.Contains("安全返航"),
                "Act 6 genuine retreat phrasing still triggers 安全返航 properly");

            // ===== v1.8.0 Tests: All 8 Relic Solo Gears, Consumables, Cheer, Crits, High-Risk Tarot, Career & Context =====
            var relicSoloSpecs = new[]
            {
                Tuple.Create("磁力捞钩", 15, 43),
                Tuple.Create("水母气囊", 15, 40),
                Tuple.Create("回声海螺", 20, 84),
                Tuple.Create("潮汐提灯", 20, 64),
                Tuple.Create("铁锚护符", 25, 70),
                Tuple.Create("万能铜匙", 30, 100),
                Tuple.Create("珊瑚罗盘", 35, 200),
                Tuple.Create("老千筹码", 40, 280)
            };
            bool allSoloRtpOk = true;
            foreach (var rs in relicSoloSpecs)
            {
                int cost = YuyuShopPlugin.SoloGearCost(rs.Item1);
                double sum = 0.0;
                int maxSeen = 0;
                for (int r = 0; r < 100; r++)
                {
                    int rw = YuyuShopPlugin.RollSoloReward(rs.Item1, r);
                    sum += rw;
                    if (rw > maxSeen) maxSeen = rw;
                }
                if (cost != rs.Item2 || maxSeen != rs.Item3 || Math.Abs(sum / 100.0 - cost) > 1e-9)
                    allSoloRtpOk = false;
            }
            Check(allSoloRtpOk, "/单飞 all 8 relic gears have exact 100.0% RTP and distinct ceilings (40~280)");

            Send(shop, ShopAdmin, 997, "/发币 94949 300", 970);
            long bal94 = Balance(dir, "94949");
            var buyO2 = Send(shop, 94949, 997, "/购买 氧气瓶", 971);
            var buySand = Send(shop, 94949, 997, "/购买 星砂", 972);
            var buyRice = Send(shop, 94949, 997, "/购买 饭团", 973);
            Check(buyO2.Handled && buySand.Handled && buyRice.Handled
                && Balance(dir, "94949") == bal94 - (8 + 8 + 7)
                && Send(shop, 94949, 997, "/行囊", 974).ReplyText.Contains("便携氧气瓶：1/3"),
                "Shop consumables deduct coins accurately (8/8/7) and display in /行囊");
            Send(shop, 94949, 997, "/购买 氧气瓶", 975);
            Send(shop, 94949, 997, "/购买 氧气瓶", 976);
            var overStock = Send(shop, 94949, 997, "/购买 氧气瓶", 977);
            Check(overStock.Handled && overStock.ReplyText.Contains("3/3") && Balance(dir, "94949") == bal94 - (8 + 8 + 7 + 16),
                "Consumable stock enforces 3/3 cap without overcharging");

            rollField.SetValue(shop, new FixedRollDice(3));
            Send(shop, 94949, 997, "/冒险 寻宝猎人", 978);
            var selfCheer = Send(shop, 94949, 997, "/助威", 979);
            var cheer1 = Send(shop, 95959, 997, "/助威", 980);
            var cheerDup = Send(shop, 95959, 997, "/助威", 981);
            Check(selfCheer.Handled && selfCheer.ReplyText.Contains("敲锣打鼓") && cheer1.Handled && cheer1.ReplyText.Contains("+4%")
                && cheerDup.Handled && cheerDup.ReplyText.Contains("已经"),
                "Group social /助威 grants +4% morale from bystanders and blocks self/duplicate cheers");

            var cheerCtx = new PromptBuildEvent { GroupId = 997, UserId = 94949 };
            shop.OnBeforePromptBuild(cheerCtx);
            Check(cheerCtx.SystemPrompt.Contains("助威") && cheerCtx.SystemPrompt.Length < 115 && !cheerCtx.SystemPrompt.Contains("装备"),
                "OnBeforePromptBuild syncs concrete LastActionSummary cleanly within 115 chars");

            var useSand = Send(shop, 94949, 997, "8", 982);
            var useSandAgain = Send(shop, 94949, 997, "8", 983);
            Check(useSand.Handled && useSand.ReplyText.Contains("幸运星砂") && useSandAgain.Handled && useSandAgain.ReplyText.Contains("单局限用"),
                "Choice 8 activates 幸运星砂 once per voyage");

            var critTurn = Send(shop, 94949, 997, "1", 984);
            Check(critTurn.Handled && critTurn.ReplyText.Contains("【✦大成功！】") && critTurn.ReplyText.Contains("✦幸运星砂")
                && critTurn.ReplyText.Contains("📣群友应援") && critTurn.ReplyText.Contains("灵光 2"),
                "Roll 3 triggers 【✦大成功！】 with StarSand+Cheer badges and awards +1 Spark");

            var useO2 = Send(shop, 94949, 997, "7", 985);
            var useO2Dup = Send(shop, 94949, 997, "7", 986);
            Check(useO2.Handled && useO2.ReplyText.Contains("恢复") && useO2Dup.Handled && useO2Dup.ReplyText.Contains("只能使用 1 次"),
                "Choice 7 consumes 1 便携氧气瓶 to restore O2 once per voyage");

            rollField.SetValue(shop, new FixedRollDice(98));
            var critFailTurn = Send(shop, 94949, 997, "1", 987);
            Check(critFailTurn.Handled && critFailTurn.ReplyText.Contains("【💥大失败！】") && critFailTurn.ReplyText.Contains("大失败滑落"),
                "Roll 98 triggers 【💥大失败！】 with extra damage and coin drop");

            // End 94949 voyage cleanly
            Send(shop, 94949, 997, "0", 988);

            // Verify Crit GIF renders validly (340x176 >= 12 frames)
            var critGifBytes = YuyuShopPlugin.RenderDiceRollGif(new YuyuShopPlugin.DiceRollInfo
            {
                Roll = 97, FlippedRoll = 3, Chance = 64, Success = true, UsedCheatFlip = true,
                IsCritSuccess = true, UsedStarSand = true, UsedCheer = true, ActionLabel = "测试大成功"
            });
            using (var msCG = new MemoryStream(critGifBytes))
            using (var imCG = Image.FromStream(msCG))
            {
                Check(imCG.RawFormat.Equals(ImageFormat.Gif) && imCG.Width == 340 && imCG.Height == 176
                    && imCG.GetFrameCount(FrameDimension.Time) >= 12,
                    "Crit + Cheat-flip d100 GIF renders validly at 340x176 with >=12 frames");
            }

            // Act 6 High-Risk Victory guarantees unowned Tarot cards in 8 clears under constant rng(0), and +4 dup after full set
            rollField.SetValue(shop, new PredictableDiveDice());
            proxy.Config["adventureDailyLimit"] = "20";
            Send(shop, ShopAdmin, 996, "/发币 96969 500", 9900);
            for (int h = 0; h < 8; h++)
            {
                Send(shop, 96969, 996, "/冒险 寻宝猎人", 9910 + h * 10);
                for (int mv = 1; mv <= 5; mv++) Send(shop, 96969, 996, "1", 9910 + h * 10 + mv);
                var hw = Send(shop, 96969, 996, "1", 9910 + h * 10 + 6);
                Check(hw.Handled && hw.ReplyText.Contains("险胜保底点亮新塔罗"), "High-risk clear #" + (h + 1) + " unlocks guaranteed unowned Tarot card");
            }
            var u96 = ((System.Collections.IEnumerable)Ledger(dir)["Users"]).Cast<Dictionary<string, object>>().Single(u => (string)u["Id"] == "96969");
            Check(((System.Collections.IEnumerable)u96["TarotCards"]).Cast<object>().Count() == 8 && Convert.ToInt32(u96["AdvHighWins"]) == 8,
                "8 high-risk Act 6 wins unlock all 8 Tarot cards with zero duplicates and track AdvHighWins");

            Send(shop, 96969, 996, "/冒险 寻宝猎人", 9990);
            for (int mv = 1; mv <= 5; mv++) Send(shop, 96969, 996, "1", 9990 + mv);
            var hwDup = Send(shop, 96969, 996, "1", 9996);
            Check(hwDup.Handled && hwDup.ReplyText.Contains("+3 币"), "Full-set high-risk Act 6 clear pays +3 duplicate Tarot coins");

            // Career card (/战绩) PNG + Desktop fallback + dynamic AdventureRules daily limit 7
            proxy.Config["adventureDailyLimit"] = "7";
            Check(Send(shop, 96969, 0, "/冒险规则", 9997).ReplyText.Contains("每日限 7 局"),
                "/冒险规则 text fallback reflects configured adventureDailyLimit=7");
            var deskCareer = Send(shop, 96969, 0, "/战绩", 9998);
            Check(deskCareer.Handled && deskCareer.ReplyText.Contains("星穹航海王") && deskCareer.ReplyText.Contains("出海总计：9 局"),
                "Desktop /战绩 displays upgraded 星穹航海王 title and accurate career summary");
            proxy.Config["enableCardImages"] = "true";
            proxy.Deliveries.Clear();
            var imgCareer = Send(shop, 96969, 996, "/战绩", 9999);
            using (var msCar = new MemoryStream(decodeOneBotImg(proxy.Deliveries[0])))
            using (var imCar = Image.FromStream(msCar))
            {
                Check(imgCareer.Handled && imgCareer.ReplyText == null && imCar.RawFormat.Equals(ImageFormat.Png) && imCar.Width >= 660,
                    "Group /战绩 renders valid Constellation Career PNG card");
            }

            // /单飞 老千筹码 sends detailed Illustrated Diary PNG card (700px) & WalletBet insufficient coins sends PNG card instead of plain text
            Send(shop, ShopAdmin, 995, "/发币 97979 50", 10001);
            long bal97BeforeSolo = Balance(dir, "97979");
            proxy.Deliveries.Clear();
            rollField.SetValue(shop, new FixedRollDice(0));
            var soloPngEv = Send(shop, 97979, 995, "/单飞 老千筹码", 10002);
            long bal97AfterSolo = Balance(dir, "97979");
            using (var msSolo = new MemoryStream(decodeOneBotImg(proxy.Deliveries[0])))
            using (var imSolo = Image.FromStream(msSolo))
            {
                Check(soloPngEv.Handled && soloPngEv.ReplyText == null && proxy.Deliveries.Count == 1
                    && bal97AfterSolo == bal97BeforeSolo - 40
                    && soloPngEv.HistoryNote.Contains("老千筹码")
                    && imSolo.RawFormat.Equals(ImageFormat.Png) && imSolo.Width == 700 && imSolo.Height >= 320,
                    "/单飞 老千筹码 deducts 40 coins and renders detailed 700px Illustrated Diary PNG card");
            }

            // WalletBet insufficient coins (player gets 25 coins -> /冒险 costs 20 -> 5 coins left; Act 3 option 3 costs 10 wallet coins)
            Send(shop, ShopAdmin, 994, "/发币 98989 25", 10010);
            rollField.SetValue(shop, new PredictableDiveDice());
            Send(shop, 98989, 994, "/冒险 寻宝猎人", 10012);
            var stakeZero = Send(shop, 98989, 994, "押 0", 10013);
            var stakeNeg = Send(shop, 98989, 994, "加注 -5", 10014);
            Check(Balance(dir, "98989") == 5 && stakeZero.Handled && stakeNeg.Handled,
                "Stake commands '押 0' and '加注 -5' do not coerce to 15-coin stake");
            Send(shop, 98989, 994, "1", 10015);
            Send(shop, 98989, 994, "1", 10016); // now at Act 3 (Case 0 Act 3 Option 3 is WalletBet cost 10)
            proxy.Deliveries.Clear();
            var poorBetEv = Send(shop, 98989, 994, "3", 10017);
            Check(poorBetEv.Handled && poorBetEv.ReplyText == null && proxy.Deliveries.Count == 1,
                "WalletBet insufficient coins sends Constellation PNG card instead of falling back to plain text");
            using (var msPoor = new MemoryStream(decodeOneBotImg(proxy.Deliveries[0])))
            using (var imPoor = Image.FromStream(msPoor))
            {
                Check(imPoor.RawFormat.Equals(ImageFormat.Png) && imPoor.Width == 700 && imPoor.Height >= 300,
                    "WalletBet insufficient-coins PNG card decodes cleanly at 700px width");
            }

            // QuickActions dock populates prominent tiles and renders cleanly
            var qaModel = new YuyuShopPlugin.AdventureCardModel
            {
                ArcTitle = "测试海域", ActIndex = 1, TotalActs = 6, ActTitle = "第二幕",
                Job = "寻宝猎人", PlayerName = "鱼鱼", Health = 8, HealthMax = 10, Oxygen = 5, OxygenMax = 6,
                Spark = 1, Potions = 1, Loot = 12, SceneText = "测试场景"
            };
            qaModel.OptionCards.Add(new YuyuShopPlugin.AdventureOptionCard { Num = 1, Label = "测试选项", RiskTag = "稳健 65%", RiskLevel = "low" });
            qaModel.QuickActions.Add(new YuyuShopPlugin.AdventureQuickAction { Key = "4", Title = "吃秘制饭团", Effect = "+4体 +1氧", Theme = "rice" });
            qaModel.QuickActions.Add(new YuyuShopPlugin.AdventureQuickAction { Key = "5", Title = "耗灵光专注", Effect = "大幅提权+半伤", Theme = "spark" });
            qaModel.QuickActions.Add(new YuyuShopPlugin.AdventureQuickAction { Key = "6", Title = "掏钱包加注", Effect = "发6加15币 · 1.8x", Theme = "stake" });
            qaModel.QuickActions.Add(new YuyuShopPlugin.AdventureQuickAction { Key = "7", Title = "便携氧气瓶", Effect = "+2氧", Theme = "o2" });
            qaModel.QuickActions.Add(new YuyuShopPlugin.AdventureQuickAction { Key = "8", Title = "撒幸运星砂", Effect = "+10%", Theme = "sand" });
            qaModel.QuickActions.Add(new YuyuShopPlugin.AdventureQuickAction { Key = "0", Title = "见好就收撤离", Effect = "安全返航", Theme = "retreat" });
            byte[] qaPng = YuyuShopPlugin.RenderAdventureCardPng(qaModel);
            using (var msQa = new MemoryStream(qaPng))
            using (var imQa = Image.FromStream(msQa))
            {
                Check(imQa.RawFormat.Equals(ImageFormat.Png) && imQa.Width == 700 && imQa.Height > 450,
                    "Adventure card with prominent 6-tile QuickActions dock renders cleanly at 700px width");
            }

            // Stamina rework, RiceBall (+4 HP, +1 O2), Iron Anchor vs Exhaustion, Low/Mid Fail Split, Arc 6 Act 5 Rest
            proxy.Config["enableCardImages"] = "false";
            proxy.Config["adventureDailyLimit"] = "20";
            rollField.SetValue(shop, new FixedRollDice(88));
            Send(shop, ShopAdmin, 993, "/发币 99119 200", 10100);
            Send(shop, 99119, 993, "/冒险 寻宝猎人", 10101);
            var failLow = Send(shop, 99119, 993, "1", 10102); // BaseChance >= 60 -> fails at 88: HP -3 (2+1), extra O2 = 0 (only dive -1)
            var vLow = (Dictionary<string, object>)((Dictionary<string, object>)Ledger(dir)["Voyages"])["993/99119"];
            Check(failLow.Handled && Convert.ToInt32(vLow["Health"]) == 5 && Convert.ToInt32(vLow["Oxygen"]) == 5,
                "Low/mid failure drains +1 extra stamina (8->5) without extra O2 loss (6->5 dive only)");

            var calcChance = plugin.GetMethod("CalcOptionChance", BindingFlags.NonPublic | BindingFlags.Static);
            var optType = plugin.GetNestedType("EventOption", BindingFlags.NonPublic);
            var vExh = new YuyuShopPlugin.Voyage { Job = "寻宝猎人", Health = 2, Oxygen = 4, Relics = new List<string> { "潮汐提灯" } };
            var vAnc = new YuyuShopPlugin.Voyage { Job = "机械潜师", Health = 3, Oxygen = 4, Relics = new List<string> { "铁锚护符" } };
            var sampleOpt = Activator.CreateInstance(optType);
            optType.GetField("Tag").SetValue(sampleOpt, "Force");
            optType.GetField("BaseChance").SetValue(sampleOpt, 50);
            int chExh = (int)calcChance.Invoke(null, new object[] { vExh, sampleOpt, 0 });
            int chAnc = (int)calcChance.Invoke(null, new object[] { vAnc, sampleOpt, 0 });
            Check(chExh == 44 && chAnc == 66,
                "Stamina<=2 triggers -6% exhaustion without 铁锚护符 (44%), while 铁锚护符<=3 grants +10% & ignores exhaustion (66%)");

            var eatLow = Send(shop, 99119, 993, "4", 10103); // 5 -> min(8, 5+4)=8 HP, 5 -> min(6, 5+1)=6 O2
            var vAfterEat = (Dictionary<string, object>)((Dictionary<string, object>)Ledger(dir)["Voyages"])["993/99119"];
            Check(eatLow.Handled && eatLow.ReplyText.Contains("恢复 3 体力、1 氧气") && Convert.ToInt32(vAfterEat["Health"]) == 8 && Convert.ToInt32(vAfterEat["Oxygen"]) == 6,
                "Rice ball restores up to +4 HP and +1 O2 cleanly");
            Send(shop, 99119, 993, "0", 10104);

            var curActFn = plugin.GetMethod("CurrentStoryAct", BindingFlags.NonPublic | BindingFlags.Static);
            var vArc6Act5 = new YuyuShopPlugin.Voyage { CaseIndex = 6, Step = 4 };
            var arc6Act5Obj = curActFn.Invoke(null, new object[] { vArc6Act5 });
            var arc6Opts = (Array)arc6Act5Obj.GetType().GetField("Options").GetValue(arc6Act5Obj);
            bool arc6HasRest = false;
            foreach (var ao in arc6Opts)
            {
                string aTag = (string)optType.GetField("Tag").GetValue(ao);
                int aBc = (int)optType.GetField("BaseChance").GetValue(ao);
                if (aTag == "Rest" && aBc == 0) { arc6HasRest = true; break; }
            }
            Check(arc6HasRest,
                "Arc 6 (机械灯塔) Act 5 provides a Rest option before finale");

            // Option B: Act 6 survival -> FinalSecondChance (second-try vs 45% battered retreat vs EpilogueBattered, and AdvClears accuracy)
            Send(shop, ShopAdmin, 991, "/发币 99220 300", 10200);
            Send(shop, 99220, 991, "/购买 氧气瓶", 10201);
            Send(shop, 99220, 991, "/购买 氧气瓶", 10202);
            Send(shop, 99220, 991, "/购买 氧气瓶", 10203);

            // Run 1: fail Act 6 with HP & O2 remaining -> FinalSecondChance -> exit with 0 (45% kept, AdvClears=0)
            rollField.SetValue(shop, new PredictableDiveDice());
            Send(shop, 99220, 991, "/冒险 机械潜师", 10210);
            Send(shop, 99220, 991, "6", 10211); // stake 15
            Send(shop, 99220, 991, "1", 10212); // Act 1 -> O2=6
            Send(shop, 99220, 991, "1", 10213); // Act 2 -> O2=5
            Send(shop, 99220, 991, "7", 10214); // O2 bottle -> O2=7
            Send(shop, 99220, 991, "1", 10215); // Act 3 -> O2=6
            Send(shop, 99220, 991, "1", 10216); // Act 4 -> O2=5
            Send(shop, 99220, 991, "1", 10217); // Act 5 -> O2=4
            var vPreA6 = (Dictionary<string, object>)((Dictionary<string, object>)Ledger(dir)["Voyages"])["991/99220"];
            int lootPreA6 = Convert.ToInt32(vPreA6["Loot"]);
            rollField.SetValue(shop, new FixedRollDice(88));
            var failA6_1 = Send(shop, 99220, 991, "1", 10218);
            var vSec = (Dictionary<string, object>)((Dictionary<string, object>)Ledger(dir)["Voyages"])["991/99220"];
            var u992_1 = ((System.Collections.IEnumerable)Ledger(dir)["Users"]).Cast<Dictionary<string, object>>().Single(u => (string)u["Id"] == "99220");
            Check(failA6_1.Handled && failA6_1.ReplyText.Contains("终局绝境") && (bool)vSec["FinalSecondChance"]
                && Convert.ToInt32(vSec["Step"]) == 5 && Convert.ToInt32(u992_1["AdvClears"]) == 0 && Convert.ToInt32(u992_1["AdvWipes"]) == 0,
                "Surviving Act 6 failure enters FinalSecondChance without ending run or counting AdvClears");

            long balBeforeRet45 = Balance(dir, "99220");
            var ret45 = Send(shop, 99220, 991, "0", 10219);
            var u992_1b = ((System.Collections.IEnumerable)Ledger(dir)["Users"]).Cast<Dictionary<string, object>>().Single(u => (string)u["Id"] == "99220");
            Check(ret45.Handled && ret45.ReplyText.Contains("带伤强行撤离")
                && Balance(dir, "99220") == balBeforeRet45 + (int)(lootPreA6 * 0.55)
                && Convert.ToInt32(u992_1b["AdvClears"]) == 0,
                "Option 0 during FinalSecondChance retreats with 55% loot, 0 stake refund, and AdvClears unchanged");

            // Run 2: survive Act 6 fail #1 -> win 2nd chance (50% finale coins + 1.0x stake refund + Tarot + AdvClears=1)
            rollField.SetValue(shop, new PredictableDiveDice());
            Send(shop, 99220, 991, "/冒险 机械潜师", 10220);
            Send(shop, 99220, 991, "6", 10221);
            Send(shop, 99220, 991, "1", 10222);
            Send(shop, 99220, 991, "1", 10223);
            Send(shop, 99220, 991, "7", 10224);
            Send(shop, 99220, 991, "1", 10225);
            Send(shop, 99220, 991, "1", 10226);
            Send(shop, 99220, 991, "1", 10227);
            rollField.SetValue(shop, new FixedRollDice(88));
            Send(shop, 99220, 991, "1", 10228);
            rollField.SetValue(shop, new PredictableDiveDice());
            var win2nd = Send(shop, 99220, 991, "1", 10229);
            var u992_2 = ((System.Collections.IEnumerable)Ledger(dir)["Users"]).Cast<Dictionary<string, object>>().Single(u => (string)u["Id"] == "99220");
            Check(win2nd.Handled && win2nd.ReplyText.Contains("绝境翻盘") && win2nd.ReplyText.Contains("契约翻1.25倍 19币")
                && Convert.ToInt32(u992_2["AdvClears"]) == 1 && Convert.ToInt32(u992_2["AdvHighWins"]) == 1
                && ((System.Collections.IEnumerable)u992_2["TarotCards"]).Cast<object>().Count() == 1,
                "Winning on FinalSecondChance awards 1.25x stake refund, Tarot unlock, and increments AdvClears & AdvHighWins");

            // Run 3: survive Act 6 fail #1 -> fail #2 while still alive -> EpilogueBattered (20% loot, AdvClears still 1)
            rollField.SetValue(shop, new PredictableDiveDice());
            Send(shop, 99220, 991, "/冒险 机械潜师", 10230);
            Send(shop, 99220, 991, "1", 10231); // O2=6
            Send(shop, 99220, 991, "3", 10232); // Act 2 Rest +1 O2 -> 7 -> 6
            Send(shop, 99220, 991, "1", 10233); // Act 3 -> O2=5
            Send(shop, 99220, 991, "3", 10234); // Act 4 Rest +1 O2 -> 6 -> 5
            Send(shop, 99220, 991, "7", 10235); // O2 bottle -> O2=7
            Send(shop, 99220, 991, "3", 10236); // Act 5 Rest +1 O2 -> 7 -> 6
            var vPreBatt = (Dictionary<string, object>)((Dictionary<string, object>)Ledger(dir)["Voyages"])["991/99220"];
            int lootPreBatt = Convert.ToInt32(vPreBatt["Loot"]);
            rollField.SetValue(shop, new FixedRollDice(88));
            Send(shop, 99220, 991, "1", 10237); // fail #1 -> 4 HP, 3 O2
            Send(shop, 99220, 991, "4", 10238); // RiceBall -> 7 HP (wait: 4+4=8), 4 O2
            long balBeforeBatt = Balance(dir, "99220");
            var fail2nd = Send(shop, 99220, 991, "1", 10239); // fail #2 -> 4 HP, 1 O2 -> EpilogueBattered
            var u992_3 = ((System.Collections.IEnumerable)Ledger(dir)["Users"]).Cast<Dictionary<string, object>>().Single(u => (string)u["Id"] == "99220");
            Check(fail2nd.Handled && fail2nd.ReplyText.Contains("绝境反扑依然失手")
                && Balance(dir, "99220") == balBeforeBatt + (int)(lootPreBatt * 0.20)
                && Convert.ToInt32(u992_3["AdvClears"]) == 1 && Convert.ToInt32(u992_3["AdvWipes"]) == 0,
                "Failing 2nd Act 6 chance while alive settles EpilogueBattered (20% loot) and does not increment AdvClears");

            // ===== v1.9.0 Tests: Single-Player /抽奖 (100% EV), Polaroid Album, Visual Bag & 单飞改运签 =====
            double gachaSum = 0.0;
            for (int gr = 0; gr < 1000; gr++)
            {
                int gt, gdc, geq;
                string grar, gtit, gpk, gak, gsk, gcr, gsd, gyl;
                YuyuShopPlugin.RollGachaTier(gr, 20, out gt, out grar, out gtit, out gpk, out gak, out gdc, out geq, out gsk, out gcr, out gsd, out gyl);
                gachaSum += geq;
            }
            Check(Math.Abs(gachaSum / 1000.0 - 19.0) < 1e-9,
                "Gacha item-inclusive estimate averages 19 per 20, excluding one-time milestones");

            proxy.Config.Clear();
            proxy.Config["adminQq"] = ShopAdmin.ToString();
            Send(shop, ShopAdmin, 990, "/发币 99550 500", 11000);
            long bal995Before = Balance(dir, "99550");
            proxy.Deliveries.Clear();
            rollField.SetValue(shop, new FixedGachaDice(930)); // SSR unowned Polaroid + 8 coins
            var gachaPngEv = Send(shop, 99550, 990, "/抽奖", 11001);
            long bal995After1 = Balance(dir, "99550");
            Check(gachaPngEv.Handled && gachaPngEv.ReplyText == null && proxy.Deliveries.Count == 1
                && bal995After1 == bal995Before - 20 + 8 && gachaPngEv.HistoryNote.Contains("SSR"),
                "/抽奖 draws SSR Polaroid card + 8 coins and sends 700px Gacha PNG card");
            using (var msG = new MemoryStream(decodeOneBotImg(proxy.Deliveries[0])))
            using (var imG = Image.FromStream(msG))
            {
                Check(imG.RawFormat.Equals(ImageFormat.Png) && imG.Width == 700 && imG.Height >= 340,
                    "Gacha result card PNG decodes cleanly at 700px width");
            }

            // Pull charm box (roll=700 -> +8 coins, +1 StockLuckyCharm) & jackpot (roll=990 -> +108 coins, +1 StockLuckyCharm)
            proxy.Config["enableCardImages"] = "false";
            rollField.SetValue(shop, new FixedGachaDice(700));
            var gachaCharmEv = Send(shop, 99550, 990, "/抽奖", 11002);
            rollField.SetValue(shop, new FixedGachaDice(990));
            var gachaUrEv = Send(shop, 99550, 990, "/抽奖", 11003);
            var u995 = ((System.Collections.IEnumerable)Ledger(dir)["Users"]).Cast<Dictionary<string, object>>().Single(u => (string)u["Id"] == "99550");
            Check(gachaCharmEv.Handled && gachaCharmEv.ReplyText.Contains("单飞改运签")
                && gachaUrEv.Handled && gachaUrEv.ReplyText.Contains("鲸海星辉头奖")
                && Convert.ToInt32(u995["StockLuckyCharm"]) == 2
                && Convert.ToInt32(u995["DailyGachaCount"]) == 3,
                "Gacha grants 单飞改运签 from both SR charm box and UR jackpot cleanly");

            // Complete pulls 4 & 5 then verify 6th pull is blocked by daily limit (default 5)
            rollField.SetValue(shop, new FixedGachaDice(100)); // coin bag +8
            Send(shop, 99550, 990, "/抽奖", 11004);
            Send(shop, 99550, 990, "/抽奖", 11005);
            long bal995Lim = Balance(dir, "99550");
            var gachaLimEv = Send(shop, 99550, 990, "/抽奖", 11006);
            Check(gachaLimEv.Handled && gachaLimEv.ReplyText.Contains("5 次") && Balance(dir, "99550") == bal995Lim,
                "/抽奖 enforces 5/day limit without charging coins on 6th attempt");

            // Check /单飞 with StockLuckyCharm: (a) 0-reward dive turns into 10 coins rescue; (b) winning dive gets +12 bonus
            rollField.SetValue(shop, new FixedRollDice(0)); // 老千筹码 normally rolls 0 (<48)
            long balBeforeCharmSolo1 = Balance(dir, "99550");
            var charmSolo1 = Send(shop, 99550, 990, "/单飞 老千筹码", 11010);
            Check(charmSolo1.Handled && charmSolo1.ReplyText.Contains("单飞改运签生效") && charmSolo1.ReplyText.Contains("10")
                && Balance(dir, "99550") == balBeforeCharmSolo1 - 40 + 10,
                "单飞改运签 rescues a 0-reward /单飞 run to 10 coins minimum");

            rollField.SetValue(shop, new FixedGachaDice(99)); // 老千筹码 jackpot 280 + 12 = 292
            long balBeforeCharmSolo2 = Balance(dir, "99550");
            var charmSolo2 = Send(shop, 99550, 990, "/单飞 老千筹码", 11011);
            var u995AfterSolo = ((System.Collections.IEnumerable)Ledger(dir)["Users"]).Cast<Dictionary<string, object>>().Single(u => (string)u["Id"] == "99550");
            Check(charmSolo2.Handled && charmSolo2.ReplyText.Contains("+12")
                && Balance(dir, "99550") == balBeforeCharmSolo2 - 40 + 292
                && Convert.ToInt32(u995AfterSolo["StockLuckyCharm"]) == 0,
                "单飞改运签 adds +12 coins to winning /单飞 runs and decrements stock to 0");

            // Duplicate SSR refund + 6/12 & 12/12 Album milestones
            Send(shop, ShopAdmin, 990, "/发币 99660 200", 11020);
            proxy.Config["gachaDailyLimit"] = "30";
            rollField.SetValue(shop, new FixedGachaDice(930)); // SSR #1, #2, #3 then duplicate SSR #4 (+8 +52 = +60)
            Send(shop, 99660, 990, "/抽奖", 11021);
            Send(shop, 99660, 990, "/抽奖", 11022);
            Send(shop, 99660, 990, "/抽奖", 11023);
            long balPreDup = Balance(dir, "99660");
            var dupSsrEv = Send(shop, 99660, 990, "/抽奖", 11024);
            Check(dupSsrEv.Handled && dupSsrEv.ReplyText.Contains("折算 +52") && Balance(dir, "99660") == balPreDup - 20 + 60,
                "SSR Polaroid never duplicates until all 3 SSR owned, then refunds +52 coins on dup");

            // Direct PNG render checks for /卡册 (partial & full 12/12), /抽奖 奖池, /行囊, /钱包, /商店, /help
            proxy.Config.Clear();
            proxy.Deliveries.Clear();
            var albumEv = Send(shop, 99660, 990, "/卡册", 11025);
            var poolEv = Send(shop, 99660, 990, "/抽奖 奖池", 11026);
            var bagPngEv = Send(shop, 99660, 990, "/行囊", 11027);
            var shopPngEv = Send(shop, 99660, 990, "/商店", 11028);
            var walletPngEv = Send(shop, 99660, 990, "/钱包", 11029);
            var helpPngEv = Send(shop, 99660, 990, "/help", 11030);
            Check(albumEv.Handled && albumEv.ReplyText == null
                && poolEv.Handled && poolEv.ReplyText == null
                && bagPngEv.Handled && bagPngEv.ReplyText == null
                && shopPngEv.Handled && shopPngEv.ReplyText == null
                && walletPngEv.Handled && walletPngEv.ReplyText == null
                && helpPngEv.Handled && helpPngEv.ReplyText == null
                && proxy.Deliveries.Count == 6,
                "/卡册, /抽奖 奖池, /行囊, /商店, /钱包, and /help all render PNG images cleanly");
            foreach (var payload in proxy.Deliveries)
            {
                using (var msAll = new MemoryStream(decodeOneBotImg(payload)))
                using (var imAll = Image.FromStream(msAll))
                {
                    Check(imAll.RawFormat.Equals(ImageFormat.Png) && imAll.Width >= 660 && imAll.Height >= 300,
                        "Rendered PNG card payload decodes cleanly at expected resolution");
                }
            }
            var fullAlbumPng = YuyuShopPlugin.RenderGachaAlbumCardPng("全图鉴大师", Enumerable.Range(0, 12).ToList(), 3, "/");
            using (var msFull = new MemoryStream(fullAlbumPng))
            using (var imFull = Image.FromStream(msFull))
            {
                Check(imFull.RawFormat.Equals(ImageFormat.Png) && imFull.Width == 700 && imFull.Height == 640,
                    "Full 12/12 Gacha Polaroid Album PNG decodes at 700x640");
            }

            VerifyBlackjack.Run();
            VerifyLiarsDeck.Run();
            VerifyCardTableCommentary.Run();
            VerifyCardEconomy.Run();
            VerifyShopReturns.Run();
            VerifyGroupControl.Run();
            VerifyAdventureEconomy.Run();
            Console.WriteLine(YuyuShopPlugin.VerifyCardTableVisuals(Path.Combine(dir, "table-art-preview")));

            return 0;
        }
        catch(Exception ex){Console.WriteLine("[FAIL] "+ex);return 1;}
        finally{Directory.Delete(dir,true);}
    }
}
