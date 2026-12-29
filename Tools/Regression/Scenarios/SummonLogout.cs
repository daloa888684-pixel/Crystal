using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class SummonTitles : FixtureProfile
{
    public override string Name => "summon-titles";
    public override void World(Envir world)
    {
        foreach (string name in new[] { "BoneFamiliar", "Shinsu", "HolyDeva", "Clone", "QaOther", "QaTimed" })
        {
            var info = new MonsterInfo { Name = name, Index = ++world.MonsterIndex, Image = Monster.Hen,
                Level = 1, ViewRange = 1, MoveSpeed = ushort.MaxValue };
            info.Stats[Stat.HP] = 100;
            world.MonsterInfoList.Add(info);
        }
        Role(world, 1, false, 40).Class = MirClass.Taoist;
        Role(world, 2, false, 40).Class = MirClass.Wizard;
    }

    public override void Scripts() => File.AppendAllText("Localization/Chinese/Monsters.txt",
        "BoneFamiliar\t验收骷髅\nShinsu\t验收神兽\nHolyDeva\t验收月灵\nClone\t验收分身\nQaOther\tBoneFamiliar\nQaTimed\t验收野兽\n");
}

internal static partial class Scenarios
{
    [Scenario(1475, "召唤物与法师分身的汉化名和重登")]
    public static async Task<string> SummonLogout(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, evidence);
        Task Verify(string step) => lab.RequestConfiguration(port, "summons-" + step, "QA-SUMMONS-" + step, token);
        await lab.Start(port, token, "summon-titles");
        using (var tao = await Join(1, port, false, token))
        using (var mage = await Join(2, port, false, token))
        {
            await Verify("setup");
            foreach (string step in new[] { "database", "display" })
            {
                var ids = new List<(Bot Bot, int Id)>();
                foreach (var bot in new[] { tao, mage })
                {
                    await bot.Send(new C.LogOut(), token);
                    ids.Add((bot, (await bot.Expect<S.LogOutSuccess>(token)).Characters.Single().Index));
                }
                if (step == "database") await Verify("saved");
                foreach (var (bot, id) in ids)
                {
                    await bot.Send(new C.StartGame { CharacterIndex = id }, token);
                    await bot.Expect<S.UserInformation>(token);
                }
                await Verify(step);
            }
        }
        await lab.Stop();
        Check.That(new FileInfo(Path.Combine(evidence, $"server-{port}-errors.log")).Length == 0, "召唤物下线报错");
        await lab.Start(port, token, "resume-node");
        using var first = await Join(1, port, false, token);
        using var second = await Join(2, port, false, token);
        await Verify("reopen");
        string[] rows = File.ReadAllLines(Path.Combine(evidence, "召唤核对.txt"));
        Check.That(rows.Length == 8 && rows.All(x => x.StartsWith("通过 ")), string.Join("，", rows.Where(x => !x.StartsWith("通过 "))));
        return "库名、显示名各重登一次，再停服重开，核对召唤物编号、分身、同名普通宝宝和剩余时间";
    }

    internal static void InspectSummons(Envir world, string report, string step)
    {
        var rows = new List<string>();
        lock (world.Connections)
        {
            var tao = world.GetCharacterInfo("QaRole001").Player;
            var mage = world.GetCharacterInfo("QaRole002").Player;
            string[] names = ["BoneFamiliar", "Shinsu", "HolyDeva"];
            void Add(PlayerObject owner, string name, long time = 0)
            {
                var pet = MonsterObject.GetMonster(world.GetMonsterInfo(name, true));
                pet.Master = owner;
                pet.TameTime = time;
                Check.That(pet.Spawn(owner.CurrentMap, owner.Back), "宝宝未落地");
                owner.Pets.Add(pet);
            }

            if (step == "setup")
            {
                Settings.PetSave = false;
                foreach (string name in names) Add(tao, name);
                Add(tao, "QaOther");
                Add(mage, "Clone");
                Add(mage, "QaTimed", world.Time + 180_000);
                RecordContinuity(rows, "中文名", () => Check.That(tao.Pets.Select(p => p.Info.GameName)
                    .SequenceEqual(["验收骷髅", "验收神兽", "验收月灵", "BoneFamiliar"]) &&
                    mage.Pets[0].Info.GameName == "验收分身", "汉化资料未生效"));
            }
            else if (step == "saved")
            {
                RecordContinuity(rows, "分身存档", () =>
                {
                    var saved = world.GetCharacterInfo("QaRole002").Pets;
                    int clone = world.GetMonsterInfo("Clone", true).Index;
                    Check.That(saved.Count == 2 && saved.Single(p => p.MonsterIndex == clone).TameTime == 0,
                        "分身被记成普通宝宝");
                });
            }
            else
            {
                RecordContinuity(rows, step + " 道士", () => Check.That(tao.Pets.Select(p => p.Info.Name).Order()
                    .SequenceEqual(names.Order()) && tao.Pets.All(p => p.Master == tao), "道士宝宝编号或数量不符"));
                RecordContinuity(rows, step + " 法师", () =>
                {
                    var clone = mage.Pets.Single(p => p.Info.Name == "Clone");
                    var timed = mage.Pets.Single(p => p.Info.Name == "QaTimed");
                    long left = timed.TameTime - world.Time;
                    Check.That(mage.Pets.Count == 2 && clone.Master == mage && clone.TameTime == 0 &&
                        left > 0 && left <= (step == "reopen" ? 3_600_000 : 180_000), "分身或普通宝宝的计时不符");
                });
                if (step == "database")
                {
                    Settings.SkeletonName = "验收骷髅";
                    Settings.ShinsuName = "验收神兽";
                    Settings.AngelName = "验收月灵";
                    Settings.CloneName = "验收分身";
                }
            }
        }
        File.AppendAllLines(Path.Combine(report, "召唤核对.txt"), rows);
    }
}
