using System.Drawing;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using Server.MirObjects.Monsters;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1404, "地图边缘的技能和怪物动作")]
    public static async Task<string> MapBounds(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string path = Path.Combine(evidence, "地图边缘");
        await using (var sample = new Lab(root, path))
            await sample.Start(port, token, "storage-map-bounds");
        var rows = File.ReadAllLines(Path.Combine(path, "边缘.txt"));
        var failed = rows.Where(row => row.StartsWith("失败 ")).ToArray();
        Check.That(rows.Length > 0 && failed.Length == 0, string.Join("；", failed));
        return $"{rows.Length} 组地图边缘、技能状态和怪物动作检查通过，地图里面的结果不变";
    }

    internal static void CheckMapBounds(Envir world, string report)
    {
        const int size = 9;
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        var rows = new List<string>();
        void Run(string label, Action run) => RecordContinuity(rows, label, run);
        var nodes = new LinkedList<MapObject>();
        var map = new Map(new MapInfo { Index = 96, FileName = "qa-edges" })
            { Width = size, Height = size, Cells = new Cell[size, size], DoorIndex = new Door[size, size] };
        for (int x = 0; x < size; x++)
        for (int y = 0; y < size; y++)
            map.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };

        var actor = new PlayerObject
        {
            Info = new CharacterInfo { Name = "QaEdge", Level = 55, Heroes = [], AccountInfo = new AccountInfo() },
            Stats = new Stats { [Stat.HP] = 100 }, CurrentMap = map, CurrentLocation = new Point(1, 0), AMode = AttackMode.All
        };
        actor.Info.Player = actor;
        actor.Info.Mount = new MountInfo(actor);
        actor.Account = actor.Info.AccountInfo;
        actor.Report = new Reporting(actor);
        actor.HP = 100;
        actor.Node = nodes.AddLast(actor);

        Run("取格子", () => Check.That(new[] { new Point(-1, 0), new Point(0, -1), new Point(size, 0), new Point(0, size) }
            .All(p => !map.GetCell(p).Valid && !map.GetCell(p.X, p.Y).Valid) && map.GetCell(size - 1, size - 1) == map.Cells[size - 1, size - 1],
            "边缘格子不符"));
        Run("延迟出现", () =>
        {
            map.Process(new DelayedAction(DelayedType.Spawn, 0, Effect(new Point(size, 3))));
            Check.That(map.Spells.Count == 0, "地图外出现了效果");
            var inside = Effect(new Point(size - 1, 3));
            map.Process(new DelayedAction(DelayedType.Spawn, 0, inside));
            Check.That(map.Spells.Count == 1 && map.GetCell(size - 1, 3).Objects.Contains(inside), "地图里的效果没有出现");
            map.RemoveObject(inside);
        });
        Run("边缘技能一", () =>
        {
            actor.Direction = MirDirection.Right;
            Cast(Spell.ExplosiveTrap, 5, new Point(3, 0), 1);
            Check.That(map.Spells.Count == 2, $"数量不符 {map.Spells.Count}");
            foreach (var spell in map.Spells.ToArray()) map.RemoveObject(spell);
        });
        Run("技能已不在", () => map.Process(new DelayedAction(DelayedType.Magic, 0, actor, null!, 5, new Point(4, 4))));
        Run("边缘技能二", () =>
        {
            var center = Monster(typeof(MonsterObject), new Point(size - 2, size - 2));
            Cast(Spell.TrapHexagon, 5, center.CurrentLocation);
            Check.That(map.Spells.Count > 0 && map.Spells.All(spell => map.ValidPoint(spell.CurrentLocation)), "效果位置不符");
            foreach (var spell in map.Spells.ToArray()) map.RemoveObject(spell);
            map.GetCell(center.CurrentLocation).Remove(center);
        });
        Run("出招状态", () => WithRuntimeConnection(connection =>
        {
            actor.Connection = connection;
            try
            {
                actor.Slaying = true;
                actor.Attack(MirDirection.Down, Spell.Slaying);
                Check.That(!actor.Slaying, "状态没有收掉");
            }
            finally { actor.Connection = null!; }
        }));
        Run("回城地图", () =>
        {
            actor.Info.BindMapIndex = 987654;
            Check.That(!actor.MagicTeleport(new UserMagic(Spell.None)) && !actor.TeleportEscape(2), "没有地图也传送了");
        });
        Run("坐骑配件", () =>
        {
            var mount = new UserItem(new ItemInfo { Index = 970, Name = "QaMount", Type = ItemType.Mount, Shape = 14 });
            mount.SetSlotSize();
            actor.Info.Equipment[(int)EquipmentSlot.Mount] = mount;
            Check.That(!actor.Info.Mount.CanRide && !actor.Info.Mount.SlowLoyalty && actor.Info.Mount.CanAttack, "没有配件格的坐骑不符");
            mount.SetSlotSize(5);
            mount.Slots[(int)MountSlot.Saddle] = new UserItem(new ItemInfo { Index = 971, Name = "QaSaddle", Type = ItemType.Saddle });
            Check.That(actor.Info.Mount.CanRide, "有马鞍的坐骑不符");
            actor.Info.Equipment[(int)EquipmentSlot.Mount] = null;
        });

        actor.CurrentLocation = new Point(size - 1, 5);
        Run("怪物前冲", () => Move<HornedSorceror>("Thrust", new Point(size - 3, 5), 3, actor));
        Run("怪物后退", () => Move<Armadillo>("Retreat", new Point(1, 5), 2));
        foreach (var type in new[] { typeof(MutatedManworm), typeof(GlacierWarrior), typeof(SnowWolfKing) })
            Run("换目标 " + type.Name, () =>
            {
                var monster = Monster(type, new Point(4, 4));
                for (int i = 0; i < 3; i++)
                {
                    var other = Monster(typeof(MonsterObject), new Point(5, 3 + i));
                    other.Master = actor;
                }
                Call(monster, "FindWeakerTarget");
            });
        File.WriteAllLines(Path.Combine(report, "边缘.txt"), rows);

        SpellObject Effect(Point at) => new()
            { Spell = Spell.TucsonGeneralRock, CurrentMap = map, CurrentLocation = at, ExpireTime = long.MaxValue, TickSpeed = 1000 };

        void Cast(Spell spell, params object[] values) => map.Process(new DelayedAction(DelayedType.Magic, 0,
            new object[] { actor, new UserMagic(Spell.None) { Spell = spell, Info = new MagicInfo { Spell = spell } } }.Concat(values).ToArray()));

        MonsterObject Monster(Type type, Point at)
        {
            var info = new MonsterInfo { Index = 960, Name = "Qa" + type.Name, Level = 5, ViewRange = 7 };
            info.Stats[Stat.HP] = 1000;
            var monster = (MonsterObject)Activator.CreateInstance(type, BindingFlags.Public | hidden, null, [info], null)!;
            monster.Stats[Stat.HP] = monster.HP = 1000;
            monster.CurrentMap = map;
            monster.CurrentLocation = at;
            monster.ArmourRate = monster.DamageRate = 1F;
            monster.Node = nodes.AddLast(monster);
            map.GetCell(at).Add(monster);
            return monster;
        }
        void Move<T>(string name, Point from, int steps, params object[] values)
        {
            var monster = Monster(typeof(T), from);
            monster.Direction = MirDirection.Right;
            Call(monster, name, values);
            Check.That(monster.CurrentLocation == from, "离边缘太近时移动了");
            map.GetCell(from).Remove(monster);
            monster = Monster(typeof(T), new Point(4, 5));
            monster.Direction = MirDirection.Right;
            Call(monster, name, values);
            Check.That(Functions.InRange(monster.CurrentLocation, new Point(4, 5), steps) && monster.CurrentLocation != new Point(4, 5),
                "空地上没有移动");
        }
        static void Call(object target, string name, params object[] values)
        {
            for (var type = target.GetType(); type != null; type = type.BaseType)
                if (type.GetMethod(name, hidden | BindingFlags.DeclaredOnly) is { } method)
                {
                    method.Invoke(target, values);
                    return;
                }
            throw new MissingMethodException(name);
        }
    }
}
