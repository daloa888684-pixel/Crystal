using System.Text;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    private const string PanelPages = """
        [@_CustomCommand(QaOpen)]
        #ACT
        ADDDLG 1 1 440 1 10:20 30:40 0 @面板一 0:0
        ADDDLG 活动 MyUI1 12 0 900:5 -3:0 0 @面板二
        ADDDLG 3 0 -1 0 5:300 2:2 9 @引导 0:1
        LOCALMESSAGE "QA-PANEL:开完" System

        [@_CustomCommand(QaFourth)]
        #ACT
        ADDDLG 4 MyUI1 1 0 0:0 0:0 0 @引导

        [@_CustomCommand(QaRefresh)]
        #ACT
        REFRESHDLG 活动

        [@_CustomCommand(QaCount)]
        #ACT
        MOV S5 第二遍
        REFRESHDLG 活动

        [@_CustomCommand(QaMoveOne)]
        #ACT
        ADDDLG 1 MyUI1 441 0 11:21 30:40 0 @面板一 0:1

        [@_CustomCommand(QaClose)]
        #ACT
        DELDLG 活动

        [@_CustomCommand(QaAll)]
        #ACT
        DELDLG ALL

        [@_CustomCommand(QaWrong)]
        #ACT
        ADDDLG 1 7 1 0 0:0 0:0 0 @引导
        ADDDLG 1 MyUI1 一 0 0:0 0:0 0 @引导
        ADDDLG 1 MyUI1 1 0 0 0:0 0 @引导
        ADDDLG 1 MyUI1 1 0 0:0 0:0 20 @引导
        ADDDLG 1 MyUI1 1 0 0:0 0:0 0 @没写的页
        LOCALMESSAGE "QA-PANEL:写错的都跳过" System

        [@_CustomCommand(QaSelf)]
        #ACT
        ADDDLG 1 MyUI1 1 0 0:0 0:0 0 @自己开自己
        LOCALMESSAGE "QA-PANEL:没卡住" System

        [@自己开自己]
        #ACT
        ADDDLG 1 MyUI1 1 0 0:0 0:0 0 @自己开自己

        [@_CustomCommand(QaTalk)]
        #SAY
        普通对话
        <接着说/@接着说>

        [@接着说]
        #SAY
        普通对话第二页

        [@_CustomCommand(QaTravel)]
        #ACT
        MOVE regression-route 15 15

        [@面板一]
        #SAY
        第一个面板
        <看看/@看看> <做事/@只做事> <当场跳/@跳> <过一秒跳/@等等> <填名字/@@InputString1> <退出/@exit> <关掉/@关>
        <Button|x=5|y=6|text=充值|link=@看看>

        [@看看]
        #SAY
        换了一页
        <回去/@面板一>

        [@只做事]
        #ACT
        LOCALMESSAGE "QA-PANEL:做了" System

        [@跳]
        #ACT
        GOTO @看看

        [@等等]
        #ACT
        DELAYGOTO 1 @看看

        [@InputString1]
        #SAY
        你填的是<$STR(S1)>
        <回去/@面板一>

        [@关]
        #ACT
        DELDLG 1

        [@面板二]
        #SAY
        活动 <$STR(S5)>
        <看看/@看看>

        [@_CustomCommand(QaDemo)]
        #IF
        #ACT
        ADDDLG 图标 0 -1 0 400:8 0:0 0 @图标栏

        [@图标栏]
        #SAY
        <Img|x=0|y=0|img=NewopUI/10|link=@开首充|tips=首充礼包>
        <Img|x=60|y=0|img=NewopUI/11|link=@开签到|tips=每日签到>

        [@开首充]
        #IF
        #ACT
        ADDDLG 首充 NewopUI 440 1 300:200 30:40 0 @首充

        [@首充]
        #SAY
        首充礼包
        <领取/@领首充>  <关掉/@关首充>

        [@领首充]
        #IF
        CHECK [350] 0
        #ACT
        SET [350] 1
        GIVE 金币 10000
        #SAY
        领到了
        <关掉/@关首充>
        #ELSESAY
        已经领过了
        <关掉/@关首充>

        [@关首充]
        #IF
        #ACT
        DELDLG 首充

        [@_CustomCommand(QaStore)]
        #ACT
        ADDDLG 首充 0 -1 0 0:0 0:0 0 @办事

        [@办事]
        #SAY
        <仓库/@STORAGE>

        [@引导]
        #SAY
        跟着做
        <INPUTTEXT:甲:1:1:50:8>

        """;

    [Scenario(1692, "脚本面板：同时挂多个、单独换内容、单独关，不顶掉正开着的对话")]
    public static async Task<string> ScriptPanelsTogether(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string report = Path.Combine(evidence, "脚本面板");
        await using var lab = new Lab(root, report);
        await lab.Start(port, token, "et-routes");
        await lab.Stop();
        string folder = lab.NodeDirectory(port), config = Path.Combine(folder, "Configs", "ScriptPanels.ini");
        var encoding = new UTF8Encoding(false);
        Check.That(File.ReadAllText(config).Contains("Enabled=False"), "第一次开服应生成关着的配置");
        File.AppendAllText(Path.Combine(folder, "Envir", "NPCs", "00Default.txt"), "\r\n\r\n" + PanelPages, encoding);

        // 关着：写了也不挂，后面的照跑
        await lab.Start(port, token, "resume-node");
        using (var bot = await Join(1, port, true, token, uiVersion: C.ClientVersion.ScriptPanelVersion))
        {
            await bot.Chat("@QaOpen", token);
            await Heard(bot, "开完");
            Check.That(!bot.HasBuffered<S.ScriptPanel>(_ => true), "没打开时也挂了面板");
            Check.That((await Logged("脚本面板没打开")).Length == 0, "没打开时写了 ADDDLG，日志里没有说明");
        }
        await lab.Stop();
        File.WriteAllText(config, File.ReadAllText(config).Replace("Enabled=False", "Enabled=True").Replace("MaxPanels=20", "MaxPanels=3").Replace("Screen=0x0", "Screen=1024x768") + "1=NewopUI\r\n", encoding);
        await lab.Start(port, token, "resume-node");

        // 老客户端：一个包都不发，不断线
        using (var old = await Join(1, port, false, token, uiVersion: C.ClientVersion.EightItemBoxVersion))
        {
            await old.Chat("@QaOpen", token);
            await Heard(old, "开完");
            await old.Ping(token);
            Check.That(!old.HasBuffered<S.ScriptPanel>(_ => true) && old.ClosedReason == null, "老客户端收到了不认识的包，或者断线了");
        }
        await Task.Delay(1500, token);

        int firstLife;
        using (var bot = await Join(1, port, false, token, uiVersion: C.ClientVersion.ScriptPanelVersion))
        {
            await bot.Chat("@QaOpen", token);
            var one = await Panel(bot, "1");
            var two = await Panel(bot, "活动");
            var three = await Panel(bot, "3");
            await Heard(bot, "开完");
            firstLife = one.Instance;
            Check.That(one is { Library: "NewopUI", Image: 440, X: 10, Y: 20, TextX: 30, TextY: 40, Anchor: 0, Movable: true, ScreenWidth: 1024, ScreenHeight: 768 } &&
                one.Lines[0] == "第一个面板", "第一个面板的图、位置或内容不对");
            Check.That(two is { Library: "MyUI1", Image: 12, X: 900, Y: 5, TextX: -3, Movable: false } && two.Lines[0].StartsWith("活动"), "第二个面板不对");
            Check.That(three is { Library: "", Image: -1, Anchor: 9, Reset: true } && three.Lines.All(line => !line.Contains("INPUTTEXT")), "挂在包裹上的面板不对，或者输入框没去掉");
            Check.That(new[] { one.Instance, two.Instance, three.Instance }.Distinct().Count() == 3, "三个面板应当各有各的号");

            await bot.Chat("@QaFourth", token);
            await Quiet(bot, "超过上限的第四个也挂上了");

            // 先开一段普通对话，下面在面板里点来点去都不能动它
            await bot.Chat("@QaTalk", token);
            await bot.Expect<S.NPCResponse>(token, p => p.Page.Contains("普通对话"));
            while (bot.HasBuffered<S.NPCResponse>(_ => true)) await bot.Expect<S.NPCResponse>(token); // 前面几条 @命令 发的空页

            // 链接只换自己这一个
            await Click(bot, one, "@看看");
            var next = await Panel(bot, "1");
            Check.That(next.Instance == one.Instance && next.Lines[0] == "换了一页", "点了链接没有在原来的面板里换页");
            await Click(bot, one, "@只做事");
            await Quiet(bot, "已经不在这一页上的链接还能点");
            Check.That(!bot.HasBuffered<S.Chat>(chat => chat.Message == "QA-PANEL:做了"), "已经不在这一页上的链接还能点");
            await Click(bot, one, "@面板一");
            await Panel(bot, "1");
            await Click(bot, one, "@只做事");
            await Heard(bot, "做了");
            await Quiet(bot, "只做事的页不该重发面板");

            // 编出来的
            await Click(bot, two, "@只做事");
            await Click(bot, new S.ScriptPanel { Name = "1", Instance = one.Instance + 50 }, "@看看");
            await Click(bot, new S.ScriptPanel { Name = "没开的", Instance = one.Instance }, "@看看");
            await Click(bot, one, "@_CustomCommand(QaAll)");
            await Quiet(bot, "编出来的链接、面板号或名字起了作用");
            Check.That(!bot.HasBuffered<S.Chat>(chat => chat.Message == "QA-PANEL:做了"), "别的面板上的链接也能从这里点");

            // 当场跳、过一会儿跳、填字，都回到这个面板
            await Click(bot, one, "@跳");
            Check.That((await Panel(bot, "1")).Lines[0] == "换了一页", "GOTO 没有回到这个面板");
            await Click(bot, one, "@面板一");
            await Panel(bot, "1");
            await Click(bot, one, "@等等");
            Check.That((await Panel(bot, "1")).Lines[0] == "换了一页", "DELAYGOTO 没有回到这个面板");
            await Click(bot, one, "@面板一");
            await Panel(bot, "1");
            await Click(bot, one, "@@InputString1");
            var ask = await bot.Expect<S.NPCRequestInput>(token);
            await bot.Send(new C.NPCConfirmInput { NPCID = ask.NPCID, PageName = ask.PageName, Value = "大雄<关/@关>" }, token);
            var typed = await Panel(bot, "1");
            Check.That(typed.Lines[0].StartsWith("你填的是大雄"), "填的字没有回到这个面板");
            await Click(bot, one, "@关");
            await Quiet(bot, "玩家自己填的链接能点");

            // 普通对话从头到尾没被动过，还能接着点
            Check.That(!bot.HasBuffered<S.NPCResponse>(_ => true), "面板里点来点去，普通对话被换掉了");
            await bot.Select(ask.NPCID, "@接着说", token);
            await bot.Expect<S.NPCResponse>(token, p => p.Page.Contains("普通对话第二页"));

            // 单独更新。没变的不重发
            await bot.Chat("@QaRefresh", token);
            await Quiet(bot, "内容没变也重发了");
            await bot.Chat("@QaCount", token);
            var counted = await Panel(bot, "活动");
            Check.That(counted.Instance == two.Instance && counted.Lines[0].Contains("第二遍") && counted.X == 900, "单独刷新不对");
            await bot.Chat("@QaMoveOne", token);
            var moved = await Panel(bot, "1");
            Check.That(moved is { Library: "MyUI1", Image: 441, X: 11, Reset: true, Movable: false } && moved.Instance == one.Instance, "同一个名字再开，应当原地改图和位置");

            // 写错的
            await bot.Chat("@QaWrong", token);
            await Heard(bot, "写错的都跳过");
            await Quiet(bot, "写错的也发了面板");
            await bot.Chat("@QaSelf", token);
            await Heard(bot, "没卡住");
            await Panel(bot, "1");

            // 换地图还在，还能点
            await bot.Chat("@QaTravel", token);
            await bot.Expect<S.MapChanged>(token, map => map.FileName == "regression-route");
            await bot.Ping(token);
            Check.That(!bot.HasBuffered<S.ScriptPanel>(panel => !panel.Open), "换地图把面板收掉了");
            await Click(bot, two, "@看看");
            Check.That((await Panel(bot, "活动")).Lines[0] == "换了一页", "换了地图，面板点不动了");

            // 单独关
            await bot.Chat("@QaClose", token);
            Check.That(!(await Panel(bot, "活动")).Open, "DELDLG 没有关掉");
            await Click(bot, two, "@面板一");
            await Quiet(bot, "关掉的面板还能点");
            await bot.Chat("@QaFourth", token);
            Check.That((await Panel(bot, "4")).Open, "关掉一个以后，空出来的名额应当能用");
        }
        await Task.Delay(1500, token);

        // 断线重进：上一次的都没了，旧号点不动，再开是新的
        using (var back = await Join(1, port, false, token, uiVersion: C.ClientVersion.ScriptPanelVersion))
        {
            await back.Ping(token);
            Check.That(!back.HasBuffered<S.ScriptPanel>(_ => true), "重进以后自己冒出了面板");
            await Click(back, new S.ScriptPanel { Name = "1", Instance = firstLife }, "@看看");
            await Quiet(back, "重进以后还能点上一次的面板");
            await back.Chat("@QaOpen", token);
            var again = await Panel(back, "1");
            Check.That(again.Open && again.Instance != firstLife, "重进以后再开，应当是新的面板");
            await Panel(back, "活动");
            await Panel(back, "3");
            await Click(back, again, "@exit");
            Check.That(!(await Panel(back, "1")).Open, "面板上的 @exit 应当关掉它自己");
            await back.Chat("@QaAll", token);
            var left = new[] { await Any(back), await Any(back) };
            Check.That(left.All(panel => !panel.Open) && left.Select(panel => panel.Name).ToHashSet().SetEquals(["活动", "3"]), "DELDLG ALL 应当把剩下的都关掉");

            // 手册里的例子照抄能跑，老格式的领取标记只给一次
            await back.Chat("@QaDemo", token);
            var bar = await Panel(back, "图标");
            Check.That(bar is { Image: -1, Lines.Count: 2 }, "手册例子的图标栏不对");
            await Click(back, bar, "@开首充");
            var gift = await Panel(back, "首充");
            Check.That(gift is { Library: "NewopUI", Image: 440, Movable: true }, "手册例子的首充面板不对");
            await Click(back, gift, "@领首充");
            Check.That((await Panel(back, "首充")).Lines[0] == "领到了", "手册例子第一次应当领到");
            await Click(back, gift, "@关首充");
            Check.That(!(await Panel(back, "首充")).Open, "手册例子关不掉");
            await Click(back, bar, "@开首充");
            gift = await Panel(back, "首充");
            await Click(back, gift, "@领首充");
            Check.That((await Panel(back, "首充")).Lines[0] == "已经领过了", "手册例子领了两次");

            // 引擎自带的页从面板上点，照常开窗口
            await back.Chat("@QaStore", token);
            var desk = await Panel(back, "首充");
            await Click(back, desk, "@STORAGE");
            await back.Expect<S.NPCStorage>(token);
        }

        var missing = await Logged("已经挂了 3 个面板", "图片文件序号 7 不知道是哪个图库", "图号「一」不对", "坐标要写成", "位置「20」还挂不了", "找不到 @没写的页", "套了超过", "放不了输入框");
        Check.That(missing.Length == 0, "没有写进日志：" + string.Join("、", missing));
        return "三个面板一起挂，互不顶掉，也不动正开着的对话；链接、跳转、延时、填字都留在自己的面板里；能单独换内容、换图、关掉；换地图还在，重进没有残影；" +
            "第四个按上限拦下，编造的点击不算数；没打开时和老客户端一个包都不发";

        async Task<string[]> Logged(params string[] notes)
        {
            string[] absent = notes;
            for (int i = 0; i < 100 && absent.Length > 0; i++) // 日志隔一会才写进文件
            {
                await Task.Delay(100, token);
                string log = string.Concat(Directory.GetFiles(report, "server-*.log").Select(Read));
                absent = notes.Where(note => !log.Contains(note)).ToArray();
            }
            return absent;
        }
        static string Read(string file)
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        Task<S.ScriptPanel> Panel(Bot bot, string name) => bot.Expect<S.ScriptPanel>(token, panel => panel.Name == name);
        Task<S.ScriptPanel> Any(Bot bot) => bot.Expect<S.ScriptPanel>(token);
        Task Heard(Bot bot, string text) => bot.Expect<S.Chat>(token, chat => chat.Message == "QA-PANEL:" + text);
        async Task Click(Bot bot, S.ScriptPanel panel, string link)
        {
            await Task.Delay(250, token); // 连点有间隔
            await bot.Send(new C.ScriptPanelClick { Name = panel.Name, Instance = panel.Instance, Link = link }, token);
        }
        async Task Quiet(Bot bot, string wrong)
        {
            await Task.Delay(400, token);
            await bot.Ping(token);
            Check.That(!bot.HasBuffered<S.ScriptPanel>(_ => true), wrong);
        }
    }
}
