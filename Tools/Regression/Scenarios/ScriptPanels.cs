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
        GIVEGOLD 10000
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

    private const string PanelEdgePages = """
        [@_CustomCommand(RevOpen)]
        #ACT
        ADDDLG 甲 0 -1 0 10:20 0:0 0 @甲
        ADDDLG 乙 0 -1 0 10:20 0:0 0 @乙

        [@_CustomCommand(RevTalk)]
        #SAY
        普通对话
        <接着说/@接着说>

        [@接着说]
        #SAY
        普通对话第二页
        <回去/@接着说>

        [@甲]
        #SAY
        甲首页
        <1/@跳仓库> <2/@跳填字> <3/@晚> <4/@二页> <5/@序> <6/@收不到> <7/@@InputString2> <8/@死跳> <9/@外>

        [@乙]
        #SAY
        乙首页
        <1/@关甲> <2/@刷甲> <3/@开甲>

        [@关甲]
        #ACT
        DELDLG 甲

        [@刷甲]
        #ACT
        REFRESHDLG 甲

        [@开甲]
        #ACT
        ADDDLG 甲 0 -1 0 10:20 0:0 0 @甲

        [@跳仓库]
        #ACT
        GOTO @STORAGE

        [@跳填字]
        #ACT
        GOTO @@InputString1

        [@InputString1]
        #ACT
        LOCALMESSAGE "QA-PANEL:填了<$STR(S1)>" System

        [@InputString2]
        #ACT
        GOTO @填完跳

        [@填完跳]
        #ACT
        LOCALMESSAGE "QA-PANEL:填完跳到了" System
        #SAY
        填完的字

        [@晚]
        #ACT
        DELAYGOTO 1 @晚到

        [@晚到]
        #ACT
        GOTO @晚到二

        [@晚到二]
        #ACT
        LOCALMESSAGE "QA-PANEL:晚到了" System
        #SAY
        晚到的字

        [@二页]
        #SAY
        甲二页
        <回/@甲>

        [@序]
        #ACT
        GOTO @序跳
        REFRESHDLG 甲 @空面
        LOCALMESSAGE "QA-PANEL:序末" System

        [@序跳]
        #ACT
        LOCALMESSAGE "QA-PANEL:序跳" System

        [@空面]
        #SAY
        空面
        <回/@甲>

        [@收不到]
        #ACT
        GOTO @给钱
        REFRESHDLG 甲 @空面
        TAKE 金币 999999999

        [@给钱]
        #ACT
        LOCALMESSAGE "QA-PANEL:给钱页跑了" System

        [@死跳]
        #ACT
        KILL
        GOTO @死后

        [@死后]
        #ACT
        LOCALMESSAGE "QA-PANEL:死后页跑了" System

        [@外]
        #ACT
        CALL PanelExt

        [@_CustomCommand(RevMore)]
        #ACT
        ADDDLG 丁 0 -1 0 10:20 0:0 0 @丁

        [@丁]
        #SAY
        丁首页
        <1/@开改名> <2/@领> <3/@走了> <4/@等刷>

        [@开改名]
        #ACT
        ADDDLG 改名 0 -1 0 10:20 0:0 0 @改名

        [@改名]
        #ACT
        GOTO @@InputString1

        [@领]
        #IF
        CHECK [351] 1
        #SAY
        领过了
        <回/@丁>
        #ELSEACT
        GOTO @真领

        [@真领]
        #ACT
        SET [351] 1
        REFRESHDLG 丁 @领

        [@走了]
        #ACT
        GOTO @exit

        [@等刷]
        #ACT
        DELAYGOTO 1 @刷自己

        [@刷自己]
        #ACT
        LOCALMESSAGE "QA-PANEL:刷了一遍" System
        REFRESHDLG 丁 @刷自己

        [@_CustomCommand(RevNest)]
        #SAY
        前半段
        <接着说/@接着说>
        #ACT
        ADDDLG 丙 0 -1 0 10:20 0:0 0 @跳仓库
        #IF
        CHECKLEVELEX > 0
        #SAY
        后半段

        """;

    [Scenario(1693, "脚本面板：跳转、填字、收不到、关掉以后、死了、别的脚本里的页")]
    public static async Task<string> ScriptPanelEdges(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string report = Path.Combine(evidence, "脚本面板细处");
        await using var lab = new Lab(root, report);
        await lab.Start(port, token, "et-routes");
        await lab.Stop();
        string folder = lab.NodeDirectory(port), config = Path.Combine(folder, "Configs", "ScriptPanels.ini");
        // 公共菜单互相连着的几百页：开着面板开服也要很快
        var many = new StringBuilder(PanelEdgePages);
        for (int i = 0; i < 600; i++)
        {
            many.Append($"[@活动{i}]\r\n#IF\r\nCHECKLEVELEX > 1\r\n#SAY\r\n第{i}页\r\n<返回/@活动{i % 20}>\r\n");
            for (int k = 0; i < 20 && k < 20; k++) many.Append($"<去{k}/@活动{i * 20 + k}>\r\n");
            many.Append("\r\n");
        }
        File.AppendAllText(Path.Combine(folder, "Envir", "NPCs", "00Default.txt"), "\r\n\r\n" + many, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(folder, "Envir", "NPCs", "PanelExt.txt"), "[@MAIN]\r\n#SAY\r\n外部首页\r\n<下一页/@外部二>\r\n\r\n[@外部二]\r\n#SAY\r\n外部二页\r\n", new UTF8Encoding(false));
        File.WriteAllText(config, File.ReadAllText(config).Replace("Enabled=False", "Enabled=True"), new UTF8Encoding(false));
        string setup = Path.Combine(folder, "Configs", "Setup.ini");
        File.WriteAllText(setup, File.ReadAllText(setup).Replace("AllowObserve=False", "AllowObserve=True"));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        await lab.Start(port, token, "resume-node");
        long started = watch.ElapsedMilliseconds;

        using var bot = await Join(1, port, true, token, uiVersion: C.ClientVersion.ScriptPanelVersion);
        using var old = await Join(2, port, true, token, uiVersion: C.ClientVersion.EightItemBoxVersion);
        await bot.Chat("@ALLOWOBSERVE", token);
        await Task.Delay(300, token);
        await old.Send(new C.Observe { Name = bot.Name }, token);
        await Task.Delay(500, token);

        await bot.Chat("@RevOpen", token);
        var one = await Panel("甲");
        var two = await Panel("乙");

        await Click(one, "@跳仓库");
        await bot.Expect<S.NPCStorage>(token);
        await Click(one, "@跳填字");
        var ask = await bot.Expect<S.NPCRequestInput>(token);
        await bot.Send(new C.NPCConfirmInput { NPCID = ask.NPCID, PageName = ask.PageName, Value = "大雄" }, token);
        await Heard("填了大雄");

        await Click(one, "@外");
        Check.That((await Panel("甲")).Lines[0] == "外部首页", "别的脚本里的页没有放进面板");
        await Click(one, "@外部二");
        Check.That((await Panel("甲")).Lines[0] == "外部二页", "别的脚本里的页，上面的链接点不动");

        await Click(two, "@开甲");
        await Panel("甲");
        await Click(one, "@序");
        await Heard("序末");
        await Heard("序跳");
        Check.That((await Panel("甲")).Lines[0] == "空面", "跳转以后换的内容不对");
        await Click(two, "@开甲");
        await Panel("甲");
        await Click(one, "@收不到");
        await Panel("甲");
        await Silent("给钱页跑了", 600, "钱没收到，前面排的 GOTO 还是跑了");

        // 面板里开面板、领完刷自己、跳 @exit
        await bot.Chat("@RevMore", token);
        var four = await Panel("丁");
        await Click(four, "@开改名");
        ask = await bot.Expect<S.NPCRequestInput>(token);
        await bot.Send(new C.NPCConfirmInput { NPCID = ask.NPCID, PageName = ask.PageName, Value = "新名" }, token);
        await Heard("填了新名");
        await Click(four, "@领");
        Check.That((await Panel("丁")).Lines[0] == "领过了", "领完刷新自己这一页，没有显示领过了");
        await Click(four, "@丁");
        await Panel("丁");
        await Click(four, "@等刷");
        await Heard("刷了一遍");
        await Silent("刷了一遍", 600, "自己刷自己，整页多做了一遍");
        await Click(four, "@走了");
        Check.That(!(await Panel("丁")).Open, "GOTO @exit 没有关掉面板");

        // 对话跑到一半开的面板去开仓库，对话前后两段都在
        await Drain();
        await bot.Chat("@RevNest", token);
        var halves = await bot.Expect<S.NPCResponse>(token, p => p.Page.Count > 0);
        Check.That(halves.Page.Contains("前半段") && halves.Page.Contains("后半段"), "对话里开面板，对话的字少了：" + string.Join("|", halves.Page));
        await bot.Expect<S.NPCStorage>(token);
        await Panel("改名");
        await Panel("丙");
        await Drain();

        // 普通对话开着，面板关掉以后才到的页：照样跑完，不弹字，也不动普通对话
        await Click(two, "@开甲");
        await Panel("甲");
        await bot.Chat("@RevTalk", token);
        uint npc = (await bot.Expect<S.NPCUpdate>(token)).NPCID;
        await bot.Expect<S.NPCResponse>(token, p => p.Page.Contains("普通对话"));
        await Drain();
        await Click(one, "@晚");
        await Click(two, "@关甲");
        Check.That(!(await Panel("甲")).Open, "没关掉");
        await Heard("晚到了");
        await Untouched("晚到的页");
        await Click(two, "@开甲");
        one = await Panel("甲");
        await Click(one, "@@InputString2");
        ask = await bot.Expect<S.NPCRequestInput>(token);
        await Click(two, "@关甲");
        await Panel("甲");
        await bot.Send(new C.NPCConfirmInput { NPCID = ask.NPCID, PageName = ask.PageName, Value = "x" }, token);
        await Silent("填完跳到了", 400, "面板收掉了，填的字还算数");
        await Untouched("填完字的页");

        await Click(two, "@开甲");
        one = await Panel("甲");
        await Click(one, "@死跳");
        await bot.Expect<S.Death>(token);
        await Silent("死后页跑了", 600, "人死了，后面的 GOTO 还是跑了");

        await old.Ping(token);
        Check.That(!old.HasBuffered<S.ScriptPanel>(_ => true) && old.ClosedReason == null, "旁观的老客户端收到了面板");
        return $"跳仓库、跳填字都照常；别的脚本里的页能接着点；收不到钱不跑后面的；面板关掉以后到的页跑完不弹字，也不动普通对话；人死了不接着跑；面板里开面板也能填字，领完刷自己、跳 @exit 都对；旁观的人收不到；600 页互相连着，开服 {started / 1000.0:0.0} 秒";

        async Task Untouched(string what)
        {
            await Task.Delay(400, token);
            await bot.Ping(token);
            Check.That(!bot.HasBuffered<S.NPCResponse>(_ => true) && !bot.HasBuffered<S.ScriptPanel>(_ => true), what + "动了普通对话，或者又弹出了面板");
            await bot.Select(npc, "@接着说", token);
            await bot.Expect<S.NPCResponse>(token, p => p.Page.Contains("普通对话第二页"));
            await Drain();
        }
        async Task Drain()
        {
            await bot.Ping(token);
            while (bot.HasBuffered<S.NPCResponse>(_ => true)) await bot.Expect<S.NPCResponse>(token);
        }
        async Task Silent(string text, int wait, string wrong)
        {
            await Task.Delay(wait, token);
            await bot.Ping(token);
            Check.That(!bot.HasBuffered<S.Chat>(chat => chat.Message == "QA-PANEL:" + text), wrong);
        }
        Task<S.ScriptPanel> Panel(string name) => bot.Expect<S.ScriptPanel>(token, panel => panel.Name == name);
        Task Heard(string text) => bot.Expect<S.Chat>(token, chat => chat.Message == "QA-PANEL:" + text);
        async Task Click(S.ScriptPanel panel, string link)
        {
            await Task.Delay(250, token);
            await bot.Send(new C.ScriptPanelClick { Name = panel.Name, Instance = panel.Instance, Link = link }, token);
        }
    }

    private const string PanelRepeatPages = """
        [@_CustomCommand(CkOpen)]
        #ACT
        ADDDLG 甲 0 -1 0 10:20 0:0 0 @甲

        [@_CustomCommand(CkFresh)]
        #ACT
        REFRESHDLG 甲 @甲

        [@_CustomCommand(CkTick)]
        #ACT
        ADDDLG 乙 0 -1 0 10:20 0:0 0 @倒

        [@_CustomCommand(CkStop)]
        #ACT
        DELDLG 乙

        [@倒]
        #SAY
        倒数中
        #ACT
        LOCALMESSAGE "QA-PANEL:滴" System
        DELAYGOTO 1 @倒

        [@甲]
        #SAY
        甲首页
        <1/@白领> <2/@买> <3/@跳领> <4/@晚领> <5/@开填> <6/@开二页> <7/@开了就给>

        [@白领]
        #ACT
        GIVEGOLD 100

        [@买]
        #ACT
        TAKEGOLD 10
        LOCALMESSAGE "QA-PANEL:买了" System

        [@跳领]
        #ACT
        GOTO @白领

        [@晚领]
        #ACT
        DELAYGOTO 1 @白领

        [@开二页]
        #ACT
        ADDDLG 二页 0 -1 0 10:20 0:0 0 @二页

        [@二页]
        #SAY
        二页

        [@开了就给]
        #ACT
        ADDDLG 签到 0 -1 0 10:20 0:0 0 @签到

        [@签到]
        #ACT
        GIVEGOLD 1
        #SAY
        签到好了

        [@开填]
        #ACT
        ETOPENINPUTBOX @@InputString4

        [@InputString4]
        #ACT
        LOCALMESSAGE "QA-PANEL:填了<$STR(S4)>" System

        """;

    [Scenario(1694, "脚本面板：关了倒数就停，领取只认一次，两千页开服不变慢")]
    public static async Task<string> ScriptPanelRepeats(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string report = Path.Combine(evidence, "脚本面板重复");
        await using var lab = new Lab(root, report);
        await lab.Start(port, token, "et-routes");
        await lab.Stop();
        string folder = lab.NodeDirectory(port), config = Path.Combine(folder, "Configs", "ScriptPanels.ini");
        var many = new StringBuilder(PanelRepeatPages);
        for (int i = 0; i < 2000; i++)
        {
            many.Append($"[@大页{i}]\r\n#IF\r\nCHECKLEVELEX > {i % 50}\r\n#ACT\r\nMOV S1 {i}\r\n#SAY\r\n第{i}页\r\n");
            for (int k = 0; k < 8; k++) many.Append($"第{k}行字\r\n");
            many.Append($"<下一页/@大页{(i + 1) % 2000}> <没写的/@没写{i}>\r\n\r\n");
        }
        File.AppendAllText(Path.Combine(folder, "Envir", "NPCs", "00Default.txt"), "\r\n\r\n" + many, new UTF8Encoding(false));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        await lab.Start(port, token, "resume-node");
        long off = watch.ElapsedMilliseconds;
        await lab.Stop();
        File.WriteAllText(config, File.ReadAllText(config).Replace("Enabled=False", "Enabled=True"), new UTF8Encoding(false));
        watch.Restart();
        await lab.Start(port, token, "resume-node");
        long on = watch.ElapsedMilliseconds;
        Check.That(on < off + 5000, $"两千页的脚本，关着开服 {off} 毫秒，打开以后 {on} 毫秒");

        using var bot = await Join(1, port, true, token, uiVersion: C.ClientVersion.ScriptPanelVersion);
        // 开开关关：关了就停，重开只有一份
        for (int i = 0; i < 10; i++)
        {
            await bot.Chat("@CkTick", token);
            await Task.Delay(60, token);
            await bot.Chat("@CkStop", token);
            await Task.Delay(60, token);
        }
        await Task.Delay(1500, token);
        await Count("滴");
        await Task.Delay(3000, token);
        int left = await Count("滴");
        Check.That(left == 0, $"面板都关了，3 秒里倒数还跑了 {left} 次");
        for (int i = 0; i < 5; i++)
        {
            await bot.Chat("@CkTick", token);
            await Task.Delay(60, token);
        }
        await Task.Delay(300, token);
        await Count("滴");
        await Task.Delay(4000, token);
        int alive = await Count("滴");
        Check.That(alive is >= 3 and <= 5, $"开着一个倒数，4 秒应当跑 4 次左右，跑了 {alive} 次");
        await bot.Chat("@CkStop", token);

        // 没查条件的领取：连着点只给一次，重新开过才能再点
        await bot.Chat("@CkOpen", token);
        var panel = await bot.Expect<S.ScriptPanel>(token, p => p.Name == "甲");
        await Gold();
        foreach (string link in new[] { "@白领", "@跳领", "@晚领" })
        {
            await Clicks(link, 6);
            await Task.Delay(1200, token);
            await Clicks(link, 2);
            await Task.Delay(1200, token);
            int given = await Gold();
            Check.That(given == 1, $"面板上连点 {link}，给了 {given} 次");
        }
        await bot.Chat("@CkFresh", token); // 定时刷新，字没变，不算重新开过
        await Clicks("@白领", 2);
        Check.That(await Gold() == 0, "面板自己刷新一下，领过的又能领了");
        await bot.Chat("@CkOpen", token);
        await Clicks("@白领", 3);
        Check.That(await Gold() == 1, "重新开过的面板，应当和普通对话一样能再点一次");
        // 花钱买的、开面板的不受影响
        await Count("买了");
        await Clicks("@买", 3);
        Check.That(await Count("买了") == 3, "再买一个的按钮点不动了");
        await Clicks("@开二页", 1);
        await bot.Expect<S.ScriptPanel>(token, p => p.Name == "二页");

        // 图标点开一个面板，那一页顺手给了东西：图标下回还要点得开
        await Gold();
        await Clicks("@开了就给", 2);
        Check.That(await Gold() == 2, "点开面板时给过东西，图标就点不开了");

        await Clicks("@开填", 1);
        var ask = await bot.Expect<S.NPCRequestInput>(token);
        await bot.Send(new C.NPCConfirmInput { NPCID = ask.NPCID, PageName = ask.PageName, Value = "大雄" }, token);
        await bot.Expect<S.Chat>(token, chat => chat.Message == "QA-PANEL:填了大雄");
        return $"开关十次，面板关了倒数就停，重开只有一份；没查条件的领取连点只给一次，重新开过才能再点，花钱买的照常；两千页的脚本关着开服 {off / 1000.0:0.0} 秒，打开 {on / 1000.0:0.0} 秒";

        async Task Clicks(string link, int times)
        {
            for (int i = 0; i < times; i++)
            {
                await Task.Delay(230, token);
                await bot.Send(new C.ScriptPanelClick { Name = panel.Name, Instance = panel.Instance, Link = link }, token);
            }
            await Task.Delay(150, token);
        }
        async Task<int> Count(string text)
        {
            await bot.Ping(token);
            int count = 0;
            for (; bot.HasBuffered<S.Chat>(chat => chat.Message == "QA-PANEL:" + text); count++) await bot.Expect<S.Chat>(token, chat => chat.Message == "QA-PANEL:" + text);
            return count;
        }
        async Task<int> Gold()
        {
            await bot.Ping(token);
            int count = 0;
            for (; bot.HasBuffered<S.GainedGold>(_ => true); count++) await bot.Expect<S.GainedGold>(token);
            return count;
        }
    }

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
            Check.That((await back.Expect<S.GainedGold>(token)).Gold == 10000, "手册例子领到的钱不对");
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

        var missing = await Logged("已经挂了 3 个面板", "图片文件序号 7 不知道是哪个图库", "图号「一」不对", "坐标要写成", "位置「20」还挂不了", "找不到 @没写的页", "又让它从头跑一遍", "放不了输入框");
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
