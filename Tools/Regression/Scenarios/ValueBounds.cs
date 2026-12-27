using System.Drawing;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1403, "属性和血量的数值范围")]
    public static async Task<string> ValueBounds(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string path = Path.Combine(evidence, "数值范围");
        await using (var sample = new Lab(root, path))
            await sample.Start(port, token, "storage-value-bounds");
        var rows = File.ReadAllLines(Path.Combine(path, "数值.txt"));
        var failed = rows.Where(row => row.StartsWith("失败 ")).ToArray();
        Check.That(rows.Length > 0 && failed.Length == 0, string.Join("；", failed));
        return $"{rows.Length} 组属性、攻防、血量和持续伤害的边界都按上下限处理，平常的数值不变";
    }

    internal static void CheckValueBounds(Envir world, string report)
    {
        var rows = new List<string>();
        void Run(string label, Action run) => RecordContinuity(rows, label, run);
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        var map = OpenMap(12);
        var nodes = new LinkedList<MapObject>();
        PlayerObject one = Actor("QaValueA", 3), two = Actor("QaValueB", 4);

        Run("随机范围", () => Check.That(world.Random.Next(0) == 0 && world.Random.Next(-5) == 0 && world.Random.Next(9, 3) == 9 &&
            Enumerable.Range(0, 200).All(_ => world.Random.Next(2, 4) is 2 or 3), "随机结果不符"));
        Run("攻击防御", () => Check.That(one.GetAttackPower(int.MaxValue, int.MaxValue) == int.MaxValue &&
            one.GetAttackPower(0, int.MaxValue) >= 0 && one.GetDefencePower(int.MaxValue, int.MaxValue) == int.MaxValue &&
            one.GetDefencePower(-3, -9) == 0 && one.GetAttackPower(7, 7) == 7 && one.GetRangeAttackPower(int.MaxValue, 5, 50) >= 0,
            "攻防结果不符"));
        Run("命中", () =>
        {
            foreach (int agility in new[] { int.MinValue, -1, 0, int.MaxValue })
            {
                one.Stats[Stat.Agility] = agility;
                one.GetArmour(DefenceType.Agility, two, out _);
            }
            one.Stats[Stat.Agility] = 0;
            one.GetArmour(DefenceType.Agility, two, out bool hit);
            Check.That(hit, "普通命中不符");
        });
        Run("属性相加", () =>
        {
            var sum = new Stats { [Stat.MaxDC] = int.MaxValue, [Stat.MinDC] = 5 };
            sum.Add(new Stats { [Stat.MaxDC] = 10, [Stat.MinDC] = 6 });
            Check.That(sum[Stat.MaxDC] == int.MaxValue && sum[Stat.MinDC] == 11, "属性合计不符");
        });
        Run("回血", () =>
        {
            one.Stats[Stat.HP] = int.MaxValue;
            one.HP = int.MaxValue - 10;
            one.ChangeHP(int.MaxValue);
            Check.That(one.HP == int.MaxValue && !one.Dead && one.PercentHealth == 100, "血量上限不符");
            one.ChangeHP(-7);
            Check.That(one.HP == int.MaxValue - 7, "普通扣血不符");
            one.Stats[Stat.MP] = int.MaxValue;
            one.MP = int.MaxValue - 10;
            one.ChangeMP(int.MaxValue);
            Check.That(one.MP == int.MaxValue, "魔法上限不符");
            one.Stats[Stat.HP] = 0;
            Check.That(one.PercentHealth == 0, "空血量上限不符");
            Reset(one);
        });
        Run("属性整理", () =>
        {
            one.Stats[Stat.Agility] = one.Stats[Stat.Accuracy] = one.Stats[Stat.Freezing] = one.Stats[Stat.PoisonAttack] = -9;
            one.Stats[Stat.Reflect] = 300;
            one.Stats[Stat.Strong] = 3;
            one.RefreshStatCaps();
            Check.That(one.Stats[Stat.Agility] == 0 && one.Stats[Stat.Accuracy] == 0 && one.Stats[Stat.Freezing] == 0 &&
                one.Stats[Stat.PoisonAttack] == 0 && one.Stats[Stat.Reflect] is >= 0 and <= 80, "属性上下限不符");
            Reset(one);
        });
        Run("持续伤害", () =>
        {
            var spared = new SparedActor();
            Prepare(spared, "QaValueC", 6);
            spared.HP = 5;
            for (int i = 0; i < 3; i++)
                spared.PoisonList.Add(new Poison { PType = PoisonType.Green, Value = 9, Duration = 5, TickSpeed = 1000, TickTime = -1 });
            typeof(HumanObject).GetMethod("ProcessPoison", hidden)!.Invoke(spared, null);
            Check.That(spared.Calls == 1 && spared.PoisonList.Count == 0 && spared.HP == 1, "状态清除后仍在处理");
        });
        Run("互相反弹", () =>
        {
            one.Stats[Stat.Reflect] = two.Stats[Stat.Reflect] = 100;
            for (int i = 0; i < 20; i++) one.Attacked(two, 1, DefenceType.None, false);
            Check.That(!one.Dead && !two.Dead && two.HP == 80, $"反弹次数不符 {two.HP}");
        });
        File.WriteAllLines(Path.Combine(report, "数值.txt"), rows);

        PlayerObject Actor(string name, int x)
        {
            var actor = new PlayerObject();
            Prepare(actor, name, x);
            return actor;
        }
        void Prepare(PlayerObject actor, string name, int x)
        {
            actor.Info = new CharacterInfo { Name = name, Level = 55, Heroes = [], AccountInfo = new AccountInfo() };
            actor.Stats = new Stats();
            actor.CurrentMap = map;
            actor.CurrentLocation = new Point(x, 3);
            actor.Info.Player = actor;
            actor.Info.Mount = new MountInfo(actor);
            actor.Account = actor.Info.AccountInfo;
            actor.Report = new Reporting(actor);
            actor.AMode = AttackMode.All;
            actor.ArmourRate = actor.DamageRate = 1F;
            actor.Node = nodes.AddLast(actor);
            Reset(actor);
        }
        static void Reset(PlayerObject actor)
        {
            actor.Stats.Clear();
            actor.Stats[Stat.HP] = actor.Stats[Stat.MP] = 100;
            actor.HP = actor.MP = 100;
        }
    }

    private static Map OpenMap(int size)
    {
        var map = new Map(new MapInfo { Index = 95, FileName = "qa-bounds" })
            { Width = size, Height = size, Cells = new Cell[size, size], DoorIndex = new Door[size, size] };
        for (int x = 0; x < size; x++)
        for (int y = 0; y < size; y++)
            map.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };
        return map;
    }

    private sealed class SparedActor : PlayerObject
    {
        internal int Calls;
        public override void Die()
        {
            Calls++;
            PoisonList.Clear();
            HP = 1;
        }
    }
}
