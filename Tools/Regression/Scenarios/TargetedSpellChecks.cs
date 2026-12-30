using System.Drawing;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using Server.MirObjects.Monsters;
using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal sealed class SpellStatueProfile : FixtureProfile
{
    public override string Name => "qa-spell-statue";
    public override void Config() => File.WriteAllText("Configs/MonsterRarity.ini", "[General]\nEnabled=False\n");

    public override void World(Envir world)
    {
        var target = world.MonsterInfoList.Single(m => m.Index == 1);
        target.AI = 17;
        target.ViewRange = 8;
        target.Image = Monster.ZumaTaurus;
        target.Level = 60;
        target.CoolEye = 100;
        target.MoveSpeed = 1800;
        target.AttackSpeed = 1500;
        target.Stats[Stat.HP] = 2000;
        target.Stats[Stat.MinMAC] = target.Stats[Stat.MaxMAC] = 0;
        target.Stats[Stat.MagicResist] = 0;
        world.MagicInfoList.RemoveAll(m => m.Spell == Spell.ThunderBolt);
        world.MagicInfoList.Add(new MagicInfo
        {
            Name = "ThunderBolt", Spell = Spell.ThunderBolt, Level1 = 1, Level2 = 2, Level3 = 3,
            PowerBase = 55, BaseCost = 6, LevelCost = 2, DelayBase = 3000
        });
        var role = Role(world, 1, false, 55);
        role.Class = MirClass.Wizard;
        role.CurrentLocation = role.BindLocation = new Point(18, 15);
        role.Magics.Add(new UserMagic(Spell.ThunderBolt) { Level = 3 });
    }
}

internal static partial class Scenarios
{
    [Scenario(1493, "单体技能拦截提示与回包")]
    public static async Task<string> SpellRejectionPackets(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "拦截回包"));
        await lab.Start(Lab.FirstPort, token, "qa-spell-statue");
        using var caster = await Join(1, Lab.FirstPort, false, token);
        await caster.Until(() => caster.Monsters.Values.Any(m => m.Name == "验收鸡" && !m.Dead), token);
        var statue = caster.Monsters.Values.Single(m => m.Name == "验收鸡" && !m.Dead);
        Check.That(statue.Extra && Functions.MaxDistance(statue.Location, caster.Location) == 5, "石像的初始状态或距离不符");
        Task Cast() => caster.Send(new C.Magic
        {
            ObjectID = caster.ObjectId, Spell = Spell.ThunderBolt, TargetID = statue.ObjectID,
            Location = statue.Location, Direction = MirDirection.Right
        }, token);

        await Cast();
        await caster.Expect<S.Chat>(token, c => c.Type == ChatType.Hint && c.Message == "它还没醒，走近一点再打");
        await Cast();
        await caster.Ping(token);
        Check.That(!caster.HasBuffered<S.Chat>(c => c.Message.Contains("它还没醒")) &&
            !caster.HasBuffered<S.Magic>(m => m.Spell == Spell.ThunderBolt), "重复提醒或提前回了施法包");
        return "两次施法只有一条提示，未发出成功施法包";
    }

    [Scenario(1492, "单体技能的目标、耗蓝和冷却")]
    public static async Task<string> TargetedSpellChecks(string root, string evidence, CancellationToken token)
    {
        var path = Path.Combine(evidence, "施法目标");
        await using (var lab = new Lab(root, path))
            await lab.Start(Lab.FirstPort, token, "storage-TargetedSpells");
        var lines = File.ReadAllLines(Path.Combine(path, "目标.txt"));
        var failed = lines.Where(line => line.StartsWith("失败 ")).ToList();
        Check.That(lines.Length == 43 && failed.Count == 0, string.Join("；", failed));
        return $"{lines.Length} 项通过，逐招核对单体技能，检查石像、地下、卫士、城门和免疫提示，以及提示间隔、范围和地面技能";
    }

    internal static void RulesTargetedSpells(Envir world, string report) => WithRuntimeConnection(connection =>
    {
        const int size = 24;
        const long start = 100000;
        const string hint = "它还没醒，走近一点再打";
        var lines = new List<string>();
        void Run(string label, Action test) => RecordContinuity(lines, label, test);
        void At(long time) => typeof(Envir).GetProperty(nameof(Envir.Time))!.SetValue(world, time);
        At(start);
        var map = new Map(new MapInfo { Index = 97, FileName = "qa-cast" })
            { Width = size, Height = size, Cells = new Cell[size, size], DoorIndex = new Door[size, size] };
        for (int x = 0; x < size; x++)
        for (int y = 0; y < size; y++)
            map.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };
        var nodes = new LinkedList<MapObject>();
        var player = new PlayerObject
        {
            Info = new CharacterInfo { Index = 33, Name = "QaCast", Level = 55, Class = MirClass.Wizard, Heroes = [], AccountInfo = new AccountInfo() },
            Stats = new Stats { [Stat.HP] = 2000, [Stat.MP] = 1536, [Stat.MinMC] = 24, [Stat.MaxMC] = 24 },
            CurrentMap = map, CurrentLocation = new Point(10, 12), Connection = connection
        };
        player.Info.Player = player;
        player.Info.Mount = new MountInfo(player);
        player.Account = player.Info.AccountInfo;
        player.Report = new Reporting(player);
        player.HP = 2000;
        player.Node = nodes.AddLast(player);
        map.AddObject(player);
        var sent = (IEnumerable<Packet>)connection.GetType().GetField("_sendList", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(connection)!;
        int Hints() => sent.OfType<S.Chat>().Count(m => m.Message == hint && m.Type == ChatType.Hint);
        MonsterObject Target(byte ai, int x)
        {
            var info = new MonsterInfo { Name = "QaTarget" + x, AI = ai, Level = 25 };
            info.Stats[Stat.HP] = 1000;
            var monster = MonsterObject.GetMonster(info);
            monster.CurrentMap = map;
            monster.CurrentLocation = new Point(x, 7);
            monster.Stats[Stat.HP] = monster.HP = 1000;
            monster.Node = nodes.AddLast(monster);
            map.AddObject(monster);
            return monster;
        }
        var statue = (ZumaMonster)Target(17, 10);
        var second = (ZumaMonster)Target(15, 11);
        var active = Target(0, 12);

        void Reset()
        {
            player.MP = 1536;
            player.ActionTime = player.AttackTime = player.SpellTime = 0;
            player.Info.Magics.Clear();
            player.ActionList.Clear();
            player.HasElemental = true;
        }
        UserMagic Cast(Spell spell, MonsterObject monster, bool locked = false)
        {
            var magic = player.GetMagic(spell);
            if (magic == null)
            {
                magic = new UserMagic(spell)
                {
                    Info = new MagicInfo { Spell = spell, BaseCost = 6, LevelCost = 2, Range = 9, DelayBase = 3000 },
                    Level = 3
                };
                player.Info.Magics.Add(magic);
            }
            player.BeginMagic(spell, MirDirection.Up, monster.ObjectID, monster.CurrentLocation, locked);
            return magic;
        }

        foreach (Spell spell in new[]
        {
            Spell.ThunderBolt, Spell.FireBall, Spell.GreatFireBall, Spell.FrostCrunch,
            Spell.ElectricShock, Spell.Poisoning, Spell.SoulFireBall, Spell.FlameDisruptor,
            Spell.TurnUndead, Spell.Vampirism, Spell.Entrapment, Spell.Hallucination,
            Spell.Trap, Spell.CatTongue, Spell.StraightShot, Spell.DoubleShot,
            Spell.DelayedExplosion, Spell.VampireShot, Spell.PoisonShot, Spell.CrippleShot,
            Spell.ElementalShot
        })
        {
            Run(spell.ToString(), () =>
            {
                Reset();
                var before = sent.OfType<S.Magic>().Count();
                var magic = Cast(spell, statue);
                Check.That(player.MP == 1536 && player.ActionTime == 0 && player.AttackTime == 0 && player.SpellTime == 0 &&
                    magic.CastTime == 0 && player.ActionList.Count == 0 && sent.OfType<S.Magic>().Count() == before,
                    $"剩蓝 {player.MP}，动作 {player.ActionTime}，施法 {player.SpellTime}，冷却 {magic.CastTime}");
            });
        }
        Run("同一目标", () => Check.That(Hints() == 1, $"提示 {Hints()} 次"));
        Run("切换再切回", () =>
        {
            Reset();
            Cast(Spell.FireBall, second);
            Cast(Spell.ThunderBolt, statue);
            Check.That(Hints() == 2 && player.MP == 1536, "不同目标的提示互相干扰");
        });
        Run("五秒边界", () =>
        {
            Reset();
            At(start + 4999);
            Cast(Spell.ThunderBolt, statue);
            Check.That(Hints() == 2, "未满五秒重发了提示");
            At(start + 5000);
            Cast(Spell.ThunderBolt, statue);
            Check.That(Hints() == 3 && player.MP == 1536, "满五秒应再次提示");
        });
        Run("苏醒后同一招立即可放", () =>
        {
            Reset();
            Cast(Spell.ThunderBolt, statue);
            statue.Wake();
            var magic = Cast(Spell.ThunderBolt, statue);
            Check.That(player.MP == 1524 && magic.CastTime == world.Time && player.ActionList.Count == 1, "苏醒后的雷电术不符");
        });
        Run("换可打目标后正常冷却", () =>
        {
            Reset();
            Cast(Spell.ThunderBolt, second);
            var magic = Cast(Spell.ThunderBolt, active);
            Check.That(player.MP == 1524 && magic.CastTime == world.Time && player.SpellTime > world.Time && player.ActionList.Count == 1, "可打目标没有正常出手");
            Cast(Spell.ThunderBolt, active);
            Check.That(player.MP == 1524, "冷却中的第二次出手又扣了蓝");
        });
        foreach (Spell spell in new[] { Spell.FireBang, Spell.IceStorm, Spell.FireWall, Spell.ThunderStorm, Spell.BindingShot, Spell.NapalmShot,
            Spell.Healing, Spell.MeteorShower, Spell.FireBounce, Spell.Revelation })
            Run(spell + "原有消耗", () =>
            {
                Reset();
                int hints = Hints();
                Cast(spell, second, true);
                Check.That(player.MP == 1524 && Hints() == hints, "范围、对地或辅助技能消耗不符");
            });
        const string unavailable = "这个目标现在打不了";
        foreach (var (label, ai, x, expected) in new[]
        {
            ("食人花未出现", 5, 4, hint), ("地下的触龙神", 14, 5, hint), ("地下的僵尸", 24, 6, hint),
            ("卫士", 6, 7, unavailable), ("定时恢复的首领", 52, 8, unavailable),
            ("暂时无敌的首领", 171, 9, unavailable), ("自家城门", 81, 13, unavailable)
        })
            Run(label, () =>
            {
                Reset();
                var blocked = Target((byte)ai, x);
                if (blocked is EvilMir boss) boss.Sleeping = true;
                if (blocked is HornedCommander commander)
                    typeof(HornedCommander).GetField("_Immune", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(commander, true);
                if (blocked is Gate gate)
                {
                    gate.Closed = true;
                    gate.Conquest = new ConquestObject(new ConquestGuildInfo
                    {
                        Info = new ConquestInfo { Index = 61, Name = "验收城", MapIndex = 97 },
                        Owner = 71, AttackerID = -1
                    });
                    player.MyGuild = new GuildObject(new GuildInfo(player, "守城盟") { GuildIndex = 71 }) { Conquest = gate.Conquest };
                }
                int before = sent.OfType<S.Chat>().Count();
                var magic = Cast(Spell.ThunderBolt, blocked);
                Cast(Spell.ThunderBolt, blocked);
                var replies = sent.OfType<S.Chat>().Skip(before).Where(c => c.Type == ChatType.Hint).Select(c => c.Message).ToList();
                Check.That(replies.SequenceEqual([expected]) && player.MP == 1536 && magic.CastTime == 0 &&
                    player.SpellTime == 0 && player.ActionList.Count == 0, $"提示 {string.Join("/", replies)}，剩蓝 {player.MP}");
            });
        File.WriteAllLines(Path.Combine(report, "目标.txt"), lines);
    });
}
