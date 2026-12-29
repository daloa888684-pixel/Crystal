using System.Text.Json;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Regression;

internal sealed class NumberedNamesProfile : FixtureProfile
{
    public override string Name => "qa-numbered-names";
    public override void Config()
    {
        File.WriteAllText("Configs/BossList.txt", "鹿[]\n");
        File.WriteAllText("Configs/BossTimer.ini", "[General]\nEnabled=True\n[Query]\nRefreshCooldown=0\n[Script]\nEnabled=True\n");
        File.WriteAllText("Configs/DropVisibility.json", """{"PreviewEnabled":true,"DropItemHint":"QA-NOTICE %Name"}""");
    }

    public override void World(Envir world)
    {
        world.MonsterInfoList.Single(m => m.Index == 1).Name = "鹿[30]";
        world.ItemInfoList.Single(i => i.Index == Fixture.Potion).GlobalDropNotify = true;
        world.NPCInfoList.Single(n => n.Index == 1).Name = "铁匠[5]";
    }

    public override void Scripts() => GuideScript("""
        [@Main]
        #SAY
        <查看/@Names>

        [@Names]
        #IF
        CHECKBOSSALIVE 鹿
        CHECKBOSSALIVE 鹿[30]
        CHECKBOSSALIVE 鹿[]
        #ACT
        LOCALMESSAGE "QA-ALL-NAMES" System
        OPENBOSSTIMER
        #ELSEACT
        LOCALMESSAGE "QA-NAME-MISSING" System
        """);
}

internal static partial class Scenarios
{
    [Scenario(1424, "怪物与商人显示名、任务记录和技能升级提示")]
    public static async Task<string> NumberedNames(string root, string evidence, CancellationToken token)
    {
        string folder = Path.Combine(evidence, "名称核对");
        await using (var initial = new Lab(root, folder)) await initial.Start(Lab.FirstPort, token, "storage-NumberedNames");
        var checks = File.ReadAllLines(Path.Combine(folder, "核对.txt"));
        Check.That(checks.Length == 5 && checks.All(row => row.StartsWith("通过 ")), string.Join("；", checks));

        await using var lab = new Lab(root, Path.Combine(evidence, "名称显示"));
        await lab.Start(Lab.FirstPort, token, "qa-numbered-names");
        using var actor = await Join(1, Lab.FirstPort, true, token);
        await actor.Until(() => actor.Monsters.Count > 0 && actor.Npcs.Count > 0, token);
        var monster = actor.Monsters.Values.Single(m => !m.Dead);
        Check.That(monster.Name == "鹿" && actor.Npcs.Values.Any(n => n.Name == "铁匠"), "头顶显示不符 " + monster.Name);
        await actor.Select(await OpenGuide(actor, token, "铁匠"), "@Names", token);
        var reply = await actor.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-"));
        Check.That(reply.Message == "QA-ALL-NAMES", "脚本名称查询不符 " + reply.Message);
        var list = await actor.Expect<S.BossTimerList>(token);
        Check.That(list.Open && list.Rows.Single().Name == "鹿" && list.Rows.Single().Alive == 1, "首领倒计时名字不符");
        foreach (string name in new[] { "鹿", "鹿[30]", "鹿[]" })
        {
            await actor.Chat("@爆率 " + name, token);
            var title = await actor.Expect<S.Chat>(token, p => p.Message.Contains("掉落表（") || p.Message.Contains("找不到可查看"));
            Check.That(title.Message.StartsWith("鹿 掉落表（"), "爆率查询显示不符 " + title.Message);
        }
        await Place(actor, 21, 15, token);
        await actor.Until(() => actor.Monsters.TryGetValue(monster.ObjectID, out var current) && !current.Dead, token);
        await WalkAndDefeat(actor, monster.ObjectID, new System.Drawing.Point(22, 15), token);
        var notice = await actor.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-NOTICE"));
        Check.That(notice.Message == "QA-NOTICE 鹿", "掉落提示不符 " + notice.Message);
        return "头顶、任务追踪、击杀数、首领面板、掉落提示和爆率均用显示名，脚本三种名字可用，技能提示标明所需人物等级和满级。";
    }

    internal static void RulesNumberedNames(Envir world, string report)
    {
        var rows = new List<string>();
        MonsterInfo monster = world.MonsterInfoList.Single(m => m.Index == 1);
        monster.Name = "鹿[30]";
        var npc = world.NPCInfoList.Single(n => n.Index == 1);
        npc.Name = "肉店老板[7]";
        RecordContinuity(rows, "显示名和原名", () =>
        {
            Check.That(monster.Name == "鹿[30]" && monster.GameName == "鹿" && monster.ClientInformation.GameName == "鹿" &&
                monster.ClientInformation.Name == "鹿[30]" && npc.Name == "肉店老板[7]" &&
                npc.GameName == "肉店老板" && npc.ClientInformation.Name == "肉店老板", $"实际 {monster.GameName}、{npc.GameName}");
            foreach (var name in new[] { "鹿[]", "鹿[甲]", "鹿[30]王", "铁匠[5] " })
                Check.That(new NPCInfo { Name = name }.GameName == name, "多删了名字 " + name);
            Check.That(new MonsterInfo { Name = "鹿2-王[30]" }.GameName == "鹿2-王" &&
                new MonsterInfo { Name = "Zombie-3" }.GameName == "Zombie", "原有怪物编号规则变化");
        });
        RecordContinuity(rows, "商人查询", () =>
        {
            var map = new Map(new MapInfo { Index = 1 });
            npc.ShowOnBigMap = true;
            var shop = new Server.MirObjects.NPCObject(npc) { CurrentMap = map };
            map.NPCs.Add(shop);
            world.MapList.Add(map);
            foreach (string name in new[] { "肉店老板", "肉店老板[7]", "肉店老板[]" })
                Check.That(world.GetNPC(name) == shop && world.GetWorldMapNPC(name) == shop, "未认出商人 " + name);
        });
        RecordContinuity(rows, "任务和击杀进度", () =>
        {
            var quest = new QuestInfo { Index = 954, KillTasks = [new QuestKillTask { Monster = monster, Count = 3 }] };
            world.QuestInfoList.Add(quest);
            var progress = new QuestProgressInfo(quest.Index);
            progress.ProcessKill(monster);
            var other = new MonsterInfo { Name = "鹿[31]", Index = 31 };
            var king = new MonsterInfo { Name = "鹿王", Index = 32 };
            Check.That(progress.NeedKill(other) && !progress.NeedKill(king), "同名鹿或鹿王的判定不符");
            progress.ProcessKill(other);
            progress.ProcessKill(king);
            Check.That(progress.KillTaskCount.Single().Count == 2 && progress.NeedKill(monster), "击杀进度或重名判断不符");
            progress.UpdateKillTasks();
            string text = progress.TaskList.Single();
            Check.That(text.Contains("鹿") && !text.Contains('[') && text.Contains('2') && text.Contains('3'), text);
        });
        RecordContinuity(rows, "查找和重名", () =>
        {
            foreach (string name in new[] { "鹿", "鹿[30]", "鹿[]" })
                Check.That(world.GetMonsterInfo(name) == monster, "未认出 " + name);
            Check.That(world.GetMonsterInfo("鹿", true) == null && world.GetMonsterInfo("鹿[30]", true) == monster,
                "精确查找有变化");
            world.MonsterInfoList.Add(new MonsterInfo { Name = "鹿[31]", Index = 31 });
            Check.That(world.GetMonsterInfo("鹿") == null && world.GetMonsterInfo("鹿[]") == null &&
                world.GetMonsterInfo("鹿[30]") == monster, "重名时不能挑第一只");
        });
        RecordContinuity(rows, "技能等级和满级", () =>
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "ClientChinese.json");
            var map = JsonSerializer.Deserialize<TextMap>(File.ReadAllText(path))!;
            var keys = Enum.GetValues<ClientTextKeys>().Where(k => k.ToString().EndsWith("SkillDescription")).ToArray();
            Check.That(keys.Length >= 111, "技能提示不全");
            foreach (var key in keys)
            {
                string next = map.GetLocalization(key, 0, 7, 13);
                string full = map.GetLocalization(key, 3, 0, 13);
                Check.That(next.Contains("升下一级要人物 7 级") && full.Contains("已满级") && !full.Contains("升下一级"), key.ToString());
            }
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }
}
