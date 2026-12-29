using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using Server.MirNetwork;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1448, "换天事件按游戏日期执行一次")]
    public static Task<string> QuestNewDay(string root, string evidence, CancellationToken token) =>
        RunQuestCase(root, evidence, token, nameof(QuestNewDay));

    [Scenario(1449, "升级事件按升级次数执行")]
    public static Task<string> QuestLevel(string root, string evidence, CancellationToken token) =>
        RunQuestCase(root, evidence, token, nameof(QuestLevel));

    [Scenario(1450, "地图和任务等系统事件逐项送达")]
    public static Task<string> QuestEvents(string root, string evidence, CancellationToken token) =>
        RunQuestCase(root, evidence, token, nameof(QuestEvents));

    [Scenario(1451, "自定义命令及当场跳转保持可用")]
    public static Task<string> QuestCommand(string root, string evidence, CancellationToken token) =>
        RunQuestCase(root, evidence, token, nameof(QuestCommand));

    [Scenario(1452, "按怪物显示名核对任务计数")]
    public static Task<string> QuestNames(string root, string evidence, CancellationToken token) =>
        RunQuestCase(root, evidence, token, nameof(QuestNames));

    [Scenario(1453, "单件和成对固定任务奖励的预览与发放")]
    public static Task<string> QuestSingles(string root, string evidence, CancellationToken token) =>
        RunQuestCase(root, evidence, token, nameof(QuestSingles));

    // 和一帧结束时一样，取出排好的页再执行。确认复活后队列里也没有多余的页。
    private static int RunNpcEvents(PlayerObject player)
    {
        int count = 0;
        while (player.ActionList.FirstOrDefault(a => a.Type == DelayedType.NPC && !a.FlaggedToRemove) is { } next)
        {
            Check.That(++count <= 20, "排队动作没有结束");
            player.ActionList.Remove(next);
            player.Process(next);
        }
        return count;
    }

    internal static void RulesQuestNewDay(Envir world, string report) => WithQuestCase(world, report, t =>
    {
        var p = t.Player;
        t.Run("跨日、复活、同日复查", () =>
        {
            var tick = typeof(Envir).GetMethod("ProcessDailyDate", QuestCase.Inner)!;
            var due = typeof(PlayerObject).GetMethod("DailyDue", QuestCase.Inner)!;
            typeof(Envir).GetField("dailyDate", QuestCase.Inner)!.SetValue(world, world.Now.Date.AddDays(-1));
            p.Dead = true;
            tick.Invoke(world, null);
            Check.That(RunNpcEvents(p) == 1 && p.Account.Gold == 7 && !p.Info.NewDay && !(bool)due.Invoke(p, null)!,
                $"换天入账 {p.Account.Gold}，日期标记 {p.Info.NewDay}");
            p.Dead = false;
            tick.Invoke(world, null);
            Check.That(!(bool)due.Invoke(p, null)! && RunNpcEvents(p) == 0 && p.Account.Gold == 7, "当天重复执行");
        });
    }, "[@_Daily]\n#ACT\nGIVEGOLD 7\n");

    internal static void RulesQuestLevel(Envir world, string report) => WithQuestCase(world, report, t =>
    {
        var p = t.Player;
        t.Run("升级和下一帧", () =>
        {
            p.Level++;
            p.LevelUp();
            p.Dead = true;
            Check.That(RunNpcEvents(p) == 1 && p.Account.Gold == 11, $"升级入账 {p.Account.Gold}");
            p.Dead = false;
            Check.That(RunNpcEvents(p) == 0 && p.Account.Gold == 11, "升级重复执行");
        });
    }, "[@_LevelUp]\n#ACT\nGIVEGOLD 11\n");

    internal static void RulesQuestEvents(Envir world, string report) => WithQuestCase(world, report, t =>
    {
        var p = t.Player;
        void Event(DefaultNPCType type, uint amount, params object[] args) => t.Run(type.ToString(), () =>
        {
            p.Dead = false;
            uint before = p.Account.Gold;
            p.CallDefaultNPC(type, args);
            p.Dead = true;
            Check.That(RunNpcEvents(p) == 1 && p.Account.Gold == before + amount, $"{type} 入账 {p.Account.Gold - before}");
            p.Dead = false;
            Check.That(RunNpcEvents(p) == 0 && p.Account.Gold == before + amount, $"{type} 多次执行");
        });
        Event(DefaultNPCType.Login, 1);
        Event(DefaultNPCType.UseItem, 2, 4);
        Event(DefaultNPCType.Trigger, 3, "Qa");
        Event(DefaultNPCType.MapEnter, 4, "QaQuest");
        t.Run("坐标登记", () => Check.That(p.CurrentMap.Info.ActiveCoords.Any(c => c.X == 10 && c.Y == 10), "地图未登记坐标"));
        Event(DefaultNPCType.MapCoord, 5, "QaQuest", 10, 10);
        Event(DefaultNPCType.OnAcceptQuest, 6, 42);
        Event(DefaultNPCType.OnFinishQuest, 7, 42);
        Event(DefaultNPCType.Die, 8);
        t.Run("接取和交付排好的通知", () =>
        {
            p.Dead = false;
            var quest = t.NewQuest();
            uint before = p.Account.Gold;
            t.Accept(quest);
            p.Dead = true;
            Check.That(RunNpcEvents(p) == 1 && p.Account.Gold == before + 16, "接取通知未执行");
            p.Dead = false;
            p.FinishQuest(quest.Index);
            p.Dead = true;
            Check.That(RunNpcEvents(p) == 1 && p.CurrentQuests.Count == 0 &&
                p.Account.Gold == before + 16 + quest.GoldReward + 17, "交付通知未执行");
        });
        t.Run("客户端旧请求", () =>
        {
            uint before = p.Account.Gold;
            p.Dead = false;
            p.CallDefaultNPC(DefaultNPCType.Client);
            p.Dead = true;
            Check.That(RunNpcEvents(p) == 1 && p.Account.Gold == before, "旧请求仍执行");
        });
        t.Run("客户端新请求", () =>
        {
            uint before = p.Account.Gold;
            p.Dead = true;
            typeof(MirConnection).GetMethod("CallNPC", QuestCase.Inner)!.Invoke(p.Connection,
                [new ClientPackets.CallNPC { ObjectID = uint.MaxValue, Key = "[@Main]" }]);
            Check.That(RunNpcEvents(p) == 1 && p.Account.Gold == before + 9, "新的客户端请求未送达");
        });
        t.Run("任务登录事件", () =>
        {
            uint before = p.Account.Gold;
            var mission = (NPCScript)typeof(Envir).GetField("QuestMissionNPC", QuestCase.Inner)!.GetValue(world)!;
            new QuestMissionSettings(true, "委托", "[@Login]\n#ACT\nGIVEGOLD 12\n\n[@委托]\n#SAY\n验收\n").Save();
            typeof(NPCScript).GetMethod("ReloadQuestMission", QuestCase.Inner)!.Invoke(mission, null);
            p.Dead = false;
            typeof(NPCScript).GetMethod("ScheduleQuestMissionLogin", QuestCase.Inner)!.Invoke(mission, [p]);
            p.Dead = true;
            Check.That(RunNpcEvents(p) == 1 && p.Account.Gold == before + 12, "任务登录事件未送达");
        });
        t.Run("自动触发的当场跳转", () =>
        {
            uint before = p.Account.Gold;
            p.Dead = true;
            Check.That(world.DefaultNPC.CallTrigger(p, "[@_QaAuto]") && RunNpcEvents(p) == 1 &&
                p.Account.Gold == before + 13, "当场跳转没有送达");
        });
    }, """
        [@_QaAuto]
        #ACT
        GOTO @QaImmediate

        [@QaImmediate]
        #ACT
        GIVEGOLD 13

        [@_Login]
        #ACT
        GIVEGOLD 1

        [@_UseItem(4)]
        #ACT
        GIVEGOLD 2

        [@_Trigger(Qa)]
        #ACT
        GIVEGOLD 3

        [@_MapEnter(QaQuest)]
        #ACT
        GIVEGOLD 4

        [@_MapCoord(QaQuest,10,10)]
        #ACT
        GIVEGOLD 5

        [@_OnAcceptQuest(42)]
        #ACT
        GIVEGOLD 6

        [@_OnFinishQuest(42)]
        #ACT
        GIVEGOLD 7

        [@_OnAcceptQuest(21001)]
        #ACT
        GIVEGOLD 16

        [@_OnFinishQuest(21001)]
        #ACT
        GIVEGOLD 17

        [@_Die]
        #ACT
        GIVEGOLD 8

        [@_Client]
        #ACT
        GIVEGOLD 9
        """);

    internal static void RulesQuestCommand(Envir world, string report) => WithQuestCase(world, report, t =>
    {
        var p = t.Player;
        t.Run("直接输入自定义命令", () =>
        {
            p.Dead = true;
            Check.That(world.CustomCommands.Count(name => name.Equals("QaReturn", StringComparison.OrdinalIgnoreCase)) == 1,
                "默认脚本应自动登记一次命令");
            p.Chat("@QaReturn");
            int actions = RunNpcEvents(p);
            Check.That(actions == 2 && p.Account.Gold == 15, $"命令和跳转共 {actions} 页，入账 {p.Account.Gold}");
            p.CallDefaultNPC("[@Confirm]");
            Check.That(p.Account.Gold == 16, "新页的复活选项失效");
            p.Dead = false;
            Check.That(RunNpcEvents(p) == 0 && p.Account.Gold == 16, "复活后命令重复执行");
        });
    }, """
        [@_CustomCommand(QaReturn)]
        #ACT
        GIVEGOLD 10
        GOTO @Return

        [@Return]
        #ACT
        GIVEGOLD 5
        #SAY
        <继续/@Confirm>

        [@Confirm]
        #ACT
        GIVEGOLD 1
        """);

    internal static void RulesQuestNames(Envir world, string report) => WithQuestCase(world, report, t =>
    {
        void Pair(string target, string name, bool match)
        {
            t.Run(target + "、" + name, () =>
            {
                var quest = t.NewQuest();
                quest.KillTasks.Add(new QuestKillTask { Monster = new MonsterInfo { Name = target }, Count = 2 });
                var progress = new QuestProgressInfo(quest.Index);
                var monster = new MonsterInfo { Name = name };
                bool needed = progress.NeedKill(monster);
                progress.ProcessKill(monster);
                Check.That(needed == match && progress.KillTaskCount.Single().Count == (match ? 1 : 0),
                    $"任务 {target}，实际 {name}，应计 {match}");
            });
        }
        Pair("祖玛卫士0", "祖玛卫士3", true);
        Pair("祖玛卫士3", "祖玛卫士[88]", true);
        Pair("祖玛卫士[2]", "祖玛卫士12", true);
        Pair("黑野猪", "黑野猪王0", false);
        Pair("黑野猪王0", "黑野猪王[12]", true);
        Pair("鹿[30]", "鹿王", false);
        Pair("Boar", "BOARKing", true);
        Pair("Boar0", "Boar3", false);
        Pair("鹿2-王[30]", "鹿王[31]", false);
    });

    internal static void RulesQuestSingles(Envir world, string report) => WithQuestCase(world, report, t =>
    {
        var p = t.Player;
        var coat = t.Item("QaCoatOnly(M)", ItemType.Armour);
        var skirt = t.Item("QaSkirtOnly(F)", ItemType.Armour);
        coat.RequiredGender = RequiredGender.Male;
        skirt.RequiredGender = RequiredGender.Female;
        var hat = t.Item("QaHat");
        hat.RequiredGender = RequiredGender.Female;
        var male = t.Item("QaPair(M)", ItemType.Armour);
        var female = t.Item("QaPair(F)", ItemType.Armour);
        male.RequiredGender = RequiredGender.Male;
        female.RequiredGender = RequiredGender.Female;
        ItemInfo[] all = [coat, skirt, hat, male, female];

        void Reward(MirGender gender, string[] lines, params ItemInfo[] expected)
        {
            t.Run(gender + " " + string.Join("、", lines), () =>
            {
                p.Info.Gender = gender;
                var quest = t.NewQuest();
                quest.ParseFile(["[@FIXEDREWARDS]", .. lines.Select(x => x + " 1")]);
                var preview = quest.CreateClientQuestInfo(p).RewardsFixedItem;
                int[] before = all.Select(t.Count).ToArray();
                uint gold = p.Account.Gold;
                t.Accept(quest);
                p.FinishQuest(quest.Index);
                p.FinishQuest(quest.Index);
                Check.That(preview.Select(r => r.Item).SequenceEqual(expected) &&
                    all.Select((item, i) => t.Count(item) - before[i]).SequenceEqual(all.Select(item => expected.Count(e => e == item))) &&
                    p.Account.Gold == gold + quest.GoldReward && p.CurrentQuests.Count == 0,
                    $"预览 {string.Join("、", preview.Select(r => r.Item.Name))}，到账 {string.Join(",", all.Select((v, i) => t.Count(v) - before[i]))}");
            });
        }

        Reward(MirGender.Female, ["QaCoatOnly"], coat);
        Reward(MirGender.Male, ["QaSkirtOnly"], skirt);
        Reward(MirGender.Male, ["QaHat"], hat);
        Reward(MirGender.Male, ["QaPair(F)"], female);
        Reward(MirGender.Female, ["QaPair(M)"], male);
        Reward(MirGender.Female, ["QaPair(M)", "QaPair(F)"], female);
        Reward(MirGender.Male, ["QaPair(M)", "QaPair(F)"], male);
        Reward(MirGender.Male, ["QaPair", "QaHat"], male, hat);
        Reward(MirGender.Female, ["QaCoatOnly", "QaPair"], coat, female);
    });
}