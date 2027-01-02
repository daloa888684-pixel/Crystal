using Server;
using Server.MirEnvir;
using S = ServerPackets;

namespace Regression;

internal sealed class TitleChangeFixture : FixtureProfile
{
    public override string Name => "title-changes";
    public override void Config()
    {
        File.WriteAllText("Configs/Titles.txt", "11|新兵|Gold|生命:1\n12|队正|Gold|生命:2\n13|校尉|Gold|生命:3\n");
        File.WriteAllText("Configs/RebirthTitle.ini", "[Rebirth]\nEnabled=True\nMaxRebirth=10\n");
    }

    public override void World(Envir world)
    {
        var powder = Item(world, "QaTitlePowder", ItemType.Potion, i => i.StackSize = 10);
        var scroll = Item(world, "QaTitleScroll", ItemType.Script, i => { i.Shape = 61; i.StackSize = 10; });
        var invalid = Item(world, "QaMissingScroll", ItemType.Script, i => i.Shape = 62);
        var role = Role(world, 1, false, 40, powder, scroll, invalid);
        role.AccountInfo.Credit = 30;
        role.Inventory[0].Count = 4;
        role.Inventory[1].Count = 2;
        Role(world, 2, false, 40);
        world.SaveAccounts();
    }

    public override void Scripts()
    {
        GuideScript(OldGomPages.Script(
            ("免费换称号", "", "DELTITLE 11\nCONFERTITLE 13", "好"),
            ("缺称号", "", "TAKEGOLD 7\nTAKEITEM QaTitlePowder 1\nCONFERTITLE 99", "好"),
            ("缺旧", "", "CONFERTITLE 12\nDELTITLE 11\nTAKECREDIT 2", "好"),
            ("缺料", "", "CONFERTITLE 12\nTAKECREDIT 7\nTAKEITEM QaTitlePowder 3\nTAKEITEM QaTitlePowder 2", "好"),
            ("缺钱", "", "TAKECREDIT 25\nCONFERTITLE 12\nTAKECREDIT 6", "好"),
            ("撤错", "", "TAKECREDIT 9\nCONFERTITLE 12\ndeprivetitle 13", "好"),
            ("重领", "", "TAKEGOLD 8\nCONFERTITLE 11", "好"),
            ("晋升", "CHECKTITLE 11", "CONFERTITLE 12\ndeprivetitle 11\nTAKECREDIT 7\nTAKEITEM QaTitlePowder 2\nWEARTITLE 12", ""),
            ("卸", "", "WEARTITLE 0", "好"),
            ("戴", "", "WEARTITLE 队正", "好"),
            ("转生", "", "TAKEITEM QaTitlePowder 1\nTAKEGOLD 21\nMOV U9999 <$REBIRTH>\nINC U9999 1\nRENEWLEVEL <$STR(U9999)> 0 0", "好"),
            ("命名次数", "", "TAKEGOLD 21\nMOV N$转 <$RELEVEL>\nINC N$转 1\nRENEWLEVEL <$STR(N$转)> 30", "好"),
            ("设升转目标", "", "MOV N$已确认转数 1", "好"),
            ("目标次数", "", "TAKEGOLD 21\nSETREBIRTH <$STR(N$已确认转数)>\nCONFERTITLE 13", "好"),
            ("同一次数", "", "TAKEGOLD 21\nSETREBIRTH 1", "好"),
            ("清转生", "", "TAKEGOLD 5\nSETREBIRTH 0", "好"),
            ("扣料清转生", "", "TAKEITEM QaTitlePowder 1\nSETREBIRTH 0\nTAKECREDIT 5", "好"),
            ("变量清转生", "", "MOV N$转 0\nSETREBIRTH <$STR(N$转)>\nTAKEGOLD 5", "好"),
            ("免费清转生", "", "SETREBIRTH 0", "好"),
            ("换级归零", "", "TAKEGOLD 5\nRENEWLEVEL 0 20", "好"),
            ("卸校尉", "", "DELTITLE 13", "好"),
            ("文字称号", "", "TAKEGOLD 21\nMOV S1 校尉\nCONFERTITLE <$STR(S1)>", "好"),
            ("文字无效", "", "TAKEGOLD 21\nMOV S1 校尉\nMOV S1 未设称号\nCONFERTITLE <$STR(S1)>", "好"),
            ("动态次数", "", "TAKEGOLD 2\nRENEWLEVEL <$LEVEL> 0", "好"),
            ("封顶", "", "TAKEGOLD 1\nMOV U9999 <$REBIRTH>\nINC U9999 20\nRENEWLEVEL <$STR(U9999)> 0 0", "好"),
            ("设榜", "", "MOV G90 7\nMOV G91 8", "好"),
            ("看榜", "CHECKCALC <$STR(G90)> = 0\nCHECKCALC <$STR(G91)> = 8", "BREAK", "")));
        DefaultScript("""
            [@_UseItem(61)]
            #IF
            NOT CHECKTITLE 11
            #ACT
            CONFERTITLE 11
            #ELSEACT
            GIVEITEM QaTitleScroll 1
            [@_UseItem(62)]
            #ACT
            CONFERTITLE 99
            [@_TitleOn(11)]
            #ACT
            LOCALMESSAGE "QA-新兵上" System
            [@_TitleOff(11)]
            #ACT
            LOCALMESSAGE "QA-新兵下" System
            [@_TitleOn(队正)]
            #ACT
            SETICON 2 LIB:Title 7
            LOCALMESSAGE "QA-队正上" System
            [@_TitleOff(12)]
            #ACT
            SETICON 2 -1
            LOCALMESSAGE "QA-队正下" System
            [@_Online(清榜)]
            #IF
            CHECKCALC <$STR(G90)> = 0
            #ACT
            SETICON 8 -1
            LOCALMESSAGE "QA-榜后" System
            [@_Online(越界)]
            #ACT
            GIVEGOLD 1
            """);
        string folder = Path.Combine(Settings.EnvirPath, "Robot_def");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "RobotManage.txt"), """
            ;!RobotSchedulesEnabled=True
            #AutoRun NPC SEC 2 @重算
            #AutoRun NPC SEC 2 @不清
            [@重算]
            #ACT
            MOV G90 0
            NOTIFYONLINE 清榜
            [@不清]
            #ACT
            MOV G91 0
            NOTIFYONLINE 越界
            """);
    }
}

internal static partial class Scenarios
{
    [Scenario(1603, "称号与转生逐笔结算、换戴通知和重启")]
    public static async Task<string> TitleChanges(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "称号结算"));
        await lab.Start(port, token, "title-changes");
        ulong powder, scroll, invalid;
        using (var a = await Join(1, port, false, token, scriptVisuals: true))
        {
            powder = a.InitialInventory[0]!.UniqueID;
            scroll = a.InitialInventory[1]!.UniqueID;
            invalid = a.InitialInventory[2]!.UniqueID;
            Task Act(string page, string result = "好") => OldGomPages.Page(a, page, result, token);
            Task Message(string message) => a.Expect<S.Chat>(token, p => p.Message == message, 4);
            async Task Use(ulong id, bool success)
            {
                await a.Use(id, token);
                var reply = await a.Expect<S.UseItem>(token, p => p.UniqueID == id);
                Check.That(reply.Success == success, $"卷轴 {id} 使用结果错误");
                await Task.Delay(550, token);
            }

            foreach (string page in new[] { "缺称号", "缺旧", "缺料", "缺钱", "撤错", "文字无效" })
            {
                await OldGomPages.Stops(a, page, token);
                await Message("晋升没有完成，原称号、材料和费用均保留。");
                Ledger(a, 1000, 30, 4, 2);
            }
            await Panel(a, 0);
            await Use(invalid, false);
            await Use(scroll, true);
            await Message("QA-新兵上");
            await Use(scroll, false);
            await OldGomPages.Stops(a, "重领", token);
            Ledger(a, 1000, 30, 4, 1);
            await Panel(a, 0, 11);
            await Act("晋升", "Y");
            var off = await a.Expect<S.Chat>(token, c => c.Message is "QA-新兵下" or "QA-队正上");
            Check.That(off.Message == "QA-新兵下", "应先卸下旧称号");
            await Message("QA-队正上");
            await a.Expect<S.ScriptHeadIcons>(token, p => p.ObjectId == a.ObjectId && p.Icons.SequenceEqual([new HeadIconCommand(2, "Title", 7)]));
            await Act("晋升", "N");
            await Act("戴");
            Check.That(!a.HasBuffered<S.Chat>(p => p.Message == "QA-队正上"), "重复佩戴不应重复通知");
            await Act("卸");
            await Message("QA-队正下");
            await a.Expect<S.ScriptHeadIcons>(token, p => p.ObjectId == a.ObjectId && p.Icons.Length == 0);
            await Act("戴");
            await Message("QA-队正上");
            await Act("转生");
            Ledger(a, 979, 23, 1, 1);
            await Panel(a, 1, 12);
            await Act("命名次数");
            Ledger(a, 958, 23, 1, 1);
            await Panel(a, 2, 12);
            foreach (string page in new[] { "清转生", "扣料清转生", "变量清转生", "同一次数", "换级归零" })
            {
                await OldGomPages.Stops(a, page, token);
                await Message("晋升没有完成，原称号、材料和费用均保留。");
                Ledger(a, 958, 23, 1, 1);
            }
            await Panel(a, 2, 12);
            await Act("封顶");
            Ledger(a, 957, 23, 1, 1);
            await Panel(a, 10, 12);
            foreach (string page in new[] { "封顶", "命名次数", "动态次数", "目标次数", "清转生", "扣料清转生" })
            {
                await OldGomPages.Stops(a, page, token);
                Ledger(a, 957, 23, 1, 1);
            }
            await Panel(a, 10, 12);
        }
        using (var b = await Join(2, port, false, token))
        {
            // 免费页缺旧称号也要继续，重复打开仍能执行到页末。
            await OldGomPages.Page(b, "免费换称号", "好", token);
            await OldGomPages.Page(b, "免费换称号", "好", token);
            await Panel(b, 0, 13);
            Check.That(b.Gold == 1000, "免费换称号不改余额");
            await OldGomPages.Page(b, "卸校尉", "好", token);
            await OldGomPages.Page(b, "设升转目标", "好", token);
            await OldGomPages.Page(b, "目标次数", "好", token);
            await Panel(b, 1, 13);
            Check.That(b.Gold == 979, "指定转数并授称号的余额不符");
            await OldGomPages.Stops(b, "同一次数", token);
            await OldGomPages.Page(b, "卸校尉", "好", token);
            await Panel(b, 1);
            Check.That(b.Gold == 979, "重复设置转数时余额改变");
            await OldGomPages.Page(b, "文字称号", "好", token);
            await Panel(b, 1, 13);
            Check.That(b.Gold == 958, "按本段文字授称号的余额不符");
            await OldGomPages.Stops(b, "文字称号", token);
            await OldGomPages.Page(b, "动态次数", "好", token);
            await Panel(b, 10, 13);
            Check.That(b.Gold == 956, "重复领称号或动态目标结算不符");
            await OldGomPages.Page(b, "免费清转生", "好", token);
            await Panel(b, 0, 13);
            await OldGomPages.Stops(b, "清转生", token);
            await Panel(b, 0, 13);
            Check.That(b.Gold == 956, "免费清零或已清零时余额改变");
        }
        await lab.Stop();
        OldGomPages.Logs(Path.Combine(evidence, "称号结算", $"server-{port}.log"), "RENEWLEVEL",
            "清转生不能收取费用或材料", "SETREBIRTH");
        await lab.Start(port, token, "resume-node");
        using var back = await Join(1, port, false, token);
        Ledger(back, 957, 23, 1, 1);
        await Panel(back, 10, 12);
        Check.That(back.EnteredLevel == 30, "转后等级未保留");
        using var cleared = await Join(2, port, false, token);
        await Panel(cleared, 0, 13);
        Check.That(cleared.Gold == 956 && cleared.EnteredLevel == 40, "清转生后重启，余额或等级不符");
        return "编号、命名和文字变量晋升按次结算。到顶后、无效称号、重复领取或累计缺钱缺料不收取。卷轴原编号保留，换戴先卸后戴，重启后称号、转数、等级和余额一致";

        void Ledger(Bot bot, uint gold, uint credit, int pieces, int rolls)
        {
            Check.That(bot.Gold == gold && bot.Credit == credit && bot.Bag.Count == 3 &&
                bot.Bag.GetValueOrDefault(powder)?.Count == pieces && bot.Bag.GetValueOrDefault(scroll)?.Count == rolls &&
                bot.Bag.GetValueOrDefault(invalid)?.Count == 1, $"余额 {bot.Gold}/{bot.Credit}，背包 {string.Join(",", bot.Bag.Select(p => $"{p.Key}×{p.Value.Count}"))}");
        }
        async Task Panel(Bot bot, int rebirth, params short[] titles)
        {
            await bot.Chat("@称号", token);
            var panel = await bot.Expect<S.UserExtraInfo>(token, p => p.OpenDialog);
            var owned = panel.Entries.Where(e => e.Kind == 0).ToList();
            Check.That(panel.RebirthLevel == rebirth && owned.All(e => e.Active) &&
                owned.Select(e => e.Index).SequenceEqual(titles), "称号、佩戴状态或转数不符");
            await Task.Delay(510, token);
        }
    }

    [Scenario(1604, "定时清榜后通知在线角色并校验目标页")]
    public static async Task<string> OnlineTitleChanges(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "定时称号"));
        await lab.Start(port, token, "title-changes");
        using var a = await Join(1, port, false, token);
        using var b = await Join(2, port, false, token);
        await OldGomPages.Page(a, "设榜", "好", token);
        foreach (var bot in new[] { a, b })
        {
            await bot.Ping(token);
            while (bot.HasBuffered<S.Chat>(p => p.Message == "QA-榜后"))
                await bot.Expect<S.Chat>(token, p => p.Message == "QA-榜后");
        }
        foreach (var bot in new[] { a, b })
        {
            await bot.Expect<S.Chat>(token, p => p.Message == "QA-榜后", 6);
            Check.That(bot.Gold == Fixture.StartingGold, "通知页不得发钱");
        }
        await OldGomPages.Page(a, "看榜", "Y", token);
        return "两个在线角色都在清榜后收到通知，含其他操作的通知页连同前面的清榜一起取消";
    }
}
