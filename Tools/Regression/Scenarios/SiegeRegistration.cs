// SPDX-License-Identifier: GPL-3.0-only
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using S = ServerPackets;

namespace Regression;

internal class SiegeEntryFixture : FixtureProfile
{
    public override string Name => "siege-entry";

    public override void World(Envir world)
    {
        var relic = Item(world, "祖玛头像", ItemType.CraftingMaterial, i => i.StackSize = 5);
        world.LoadGuilds();
        CharacterInfo Actor(int id)
        {
            if (id == 4) return Role(world, id, false, 40);
            var actor = Role(world, id, false, 40, relic);
            actor.Inventory[0].Count = 2;
            return actor;
        }
        GuildInfo Guild(int id)
        {
            var leader = Actor(id);
            leader.GuildIndex = ++world.NextGuildID;
            var guild = new GuildInfo(new PlayerObject { Info = leader }, "报名会" + id) { GuildIndex = leader.GuildIndex };
            world.GuildList.Add(guild);
            return guild;
        }
        var team = Guild(1);
        var member = Actor(2);
        member.GuildIndex = team.GuildIndex;
        team.Ranks.Add(new GuildRank { Name = "会员", Index = 1, Members = { new GuildMember { Id = member.Index, Name = member.Name } } });
        team.Membercount++;
        int owner = Guild(3).GuildIndex;
        Guild(4);
        Guild(5);
        Actor(6);
        int map = world.NPCInfoList.Single(n => n.FileName == "RegressionGuide").MapIndex;
        world.ConquestInfoList.Add(new ConquestInfo { Index = world.ConquestIndex = 9, Name = "样例城", MapIndex = map,
            PalaceIndex = map, FullMap = true, StartHour = 20, WarLength = 120,
            Game = ConquestGame.CapturePalace, Type = ConquestType.Request });
        Directory.CreateDirectory(Settings.ConquestsPath);
        using var writer = new BinaryWriter(File.Create(Path.Combine(Settings.ConquestsPath, "9.mcd")));
        new ConquestGuildInfo { Owner = owner, AttackerID = -1 }.Save(writer);
    }

    public override void Scripts()
    {
        string folder = Directory.CreateDirectory(Path.Combine(Settings.EnvirPath, "QuestDiary", "记录")).FullName;
        File.WriteAllText(Path.Combine(folder, "旧计数.ini"), "[进度]\n天数=17\n开放=1\n次数=2\n");
        const string read = """
            READCONFIGFILEITEM ..\QuestDiary\记录\旧计数.ini 进度 天数 N$GOM_N_开区_H天数
            READCONFIGFILEITEM ..\QuestDiary\记录\旧计数.ini 进度 开放 N$开放 FAST
            READCONFIGFILEITEM ..\QuestDiary\记录\旧计数.ini 进度 次数 N$GOM_N_已领_H次数
            LOCALMESSAGE "QA-STATE-<$STR(N$GOM_N_开区_H天数)>-<$STR(N$开放)>-<$STR(N$GOM_N_已领_H次数)>" System
            """;
        GuideScript(OldGomPages.Script(
            ("提交", "", "SUBMITCASTLEWAR 9 4 祖玛头像", "受理"),
            ("再报", "", "SUBMITCASTLEWAR 9 1 祖玛头像", "受理"),
            ("缺城", "", "SUBMITCASTLEWAR 88 2 祖玛头像", "受理"),
            ("坏日期", "", "SUBMITCASTLEWAR 9 -1 祖玛头像", "受理"),
            ("查记录", "", read, "好"),
            ("刷新记录", "", @"WRITECONFIGFILEITEM ..\QuestDiary\记录\旧计数.ini 进度 次数 3" + "\n" + read, "好")));
    }
}

internal sealed class AutomaticSiegeFixture : SiegeEntryFixture
{
    public override string Name => "automatic-siege-entry";
    public override void Scripts()
    {
        base.Scripts();
        string folder = Directory.CreateDirectory(Path.Combine(Settings.EnvirPath, "Robot_def")).FullName;
        File.WriteAllText(Path.Combine(folder, "RobotManage.txt"), """
            ;!RobotSchedulesEnabled=True
            #AutoRun NPC SEC 1 @行会登记
            [@行会登记]
            #ACT
            ADDTOCASTLEWARLIST 9 报名会1 3
            ADDATTACKSABUKALL 9 6
            """);
    }
}

internal static partial class Scenarios
{
    [Scenario(1608, "定时报名沿用首报日期、排除城主和重启防重")]
    public static async Task<string> AutomaticSiegeEntry(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "定时报名"));
        DateTime before = DateTime.UtcNow.Date;
        await lab.Start(port, token, "automatic-siege-entry");
        await Task.Delay(2700, token);
        await lab.Stop();
        string file = Path.Combine(lab.NodeDirectory(port), "Conquests", "9.script-war.json");
        using var data = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file));
        var state = data.RootElement;
        var time = state.GetProperty("StartsAt").GetDateTime();
        var groups = state.GetProperty("Applicants").EnumerateArray().Select(i => i.GetInt32()).Order().ToArray();
        Check.That(groups.SequenceEqual(new[] { 1, 3, 4 }), "应只有三家可报名行会，实际 " + string.Join(",", groups));
        Check.That(time.Hour == 20 && time.Date >= before.AddDays(3) && time.Date <= DateTime.UtcNow.Date.AddDays(3), $"首报日期 {time:s}");
        await lab.Start(port, token, "resume-node");
        using var back = await Join(5, port, false, token);
        var item = back.InitialInventory[0]!.UniqueID;
        await OldGomPages.Stops(back, "提交", token);
        await back.Expect<S.Chat>(token, c => c.Message.Contains("已报名") && c.Message.Contains(time.ToString("yyyy-MM-dd HH:mm")), 3);
        Check.That(back.Bag[item].Count == 2 && back.Gold == Fixture.StartingGold, "自动报名后又收了原物");
        return "无玩家时定时登记指定行会再报全部，排除守方。重启后原日期、报名和材料均保留";
    }
    [Scenario(1607, "攻城交件报名、日期、领奖计数与重启")]
    public static async Task<string> SiegeEntry(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string report = Path.Combine(evidence, "交件报名");
        await using var lab = new Lab(root, report);
        await lab.Start(port, token, "siege-entry");

        async Task Reject(int id, string reason)
        {
            using var bot = await Join(id, port, false, token);
            ulong item = bot.InitialInventory[0]?.UniqueID ?? 0;
            await OldGomPages.Stops(bot, "提交", token);
            await bot.Expect<S.Chat>(token, c => c.Message.Contains(reason), 3);
            Check.That(bot.Gold == Fixture.StartingGold && (item == 0 ? bot.Bag.Count == 0 : bot.Bag[item].Count == 2),
                $"报名未受理时金额或原件改变，角色 {id}");
        }
        await Reject(2, "会长");
        await Reject(3, "守城");
        await Reject(4, "祖玛头像");
        await Reject(6, "行会");

        async Task<string> Apply(Bot bot, string page)
        {
            await OldGomPages.Page(bot, page, "受理", token);
            var notice = await bot.Expect<S.Chat>(token, p => p.Message.Contains("开战时间"), 3);
            Check.That(bot.Gold == Fixture.StartingGold && bot.Bag[bot.InitialInventory[0]!.UniqueID].Count == 1,
                "成功报名应只收同一叠的一件");
            return notice.Message;
        }
        ulong original;
        string date;
        using (var first = await Join(1, port, false, token))
        {
            original = first.InitialInventory[0]!.UniqueID;
            await OldGomPages.Stops(first, "缺城", token);
            await OldGomPages.Stops(first, "坏日期", token);
            Check.That(first.Bag[original].Count == 2, "无效城或天数误收材料");
            date = await Apply(first, "提交");
            Check.That(date.Contains("样例城") && date.Contains("20:00"), date);
            await OldGomPages.Stops(first, "再报", token);
            Check.That(first.Bag[original].Count == 1, "重复报名收了第二件");
            await OldGomPages.Page(first, "查记录", "好", token);
            await first.Expect<S.Chat>(token, c => c.Message == "QA-STATE-17-1-2", 3);
            await OldGomPages.Page(first, "刷新记录", "好", token);
            await first.Expect<S.Chat>(token, c => c.Message == "QA-STATE-17-1-3", 3);
        }
        using (var second = await Join(5, port, false, token))
            Check.That(await Apply(second, "再报") == date, "后续报名改动了首报日期");
        await lab.Stop();
        OldGomPages.Logs(Path.Combine(report, $"server-{port}.log"), "RegressionGuide.txt", "SUBMITCASTLEWAR", "找不到编号为 88 的城堡", "报名天数");
        await lab.Start(port, token, "resume-node");
        using var back = await Join(1, port, false, token);
        await OldGomPages.Stops(back, "提交", token);
        await back.Expect<S.Chat>(token, c => c.Message.Contains("已报名") && c.Message.Contains("20:00"), 3);
        Check.That(back.Bag[original].Count == 1 && back.Gold == Fixture.StartingGold, "重启后原件或金币不符");
        await OldGomPages.Page(back, "查记录", "好", token);
        await back.Expect<S.Chat>(token, c => c.Message == "QA-STATE-17-1-3", 3);
        return "会长交一件，第二会沿用日期，重复、无会、非会长、守城和缺件均未收取。重启保留登记、编号和旧计数。";
    }
}
