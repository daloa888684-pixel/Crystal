using System.Drawing;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1306, "怪物血量和属性的数值范围")]
    public static async Task<string> MonsterBounds(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "怪物数值范围");
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-MonsterBounds");
        string[] rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        int bad = rows.Count(x => !x.StartsWith("通过 "));
        Check.That(rows.Length == 8 && bad == 0, $"{rows.Length} 项中 {bad} 项失败：{rows.FirstOrDefault(x => !x.StartsWith("通过 "))}");
        return $"{rows.Length} 项通过，核对怪物加减血、受伤、持续伤害和宝宝属性的上下限，平常的数值不变";
    }

    internal static void RulesMonsterBounds(Envir world, string report)
    {
        var rows = new List<string>();
        void Run(string label, Action check) => RecordContinuity(rows, label, check);
        var here = new Map(new MapInfo { Index = 9, FileName = "验收甲" })
            { Width = 20, Height = 20, Cells = new Cell[20, 20], DoorIndex = new Door[20, 20] };
        for (int x = 0; x < 20; x++) for (int y = 0; y < 20; y++) here.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };
        var info = new MonsterInfo { Index = 801, Name = "QaTarget", AI = 0, Level = 1 };
        T Place<T>(T mob, int top, int now) where T : MonsterObject
        {
            mob.CurrentMap = here;
            mob.CurrentLocation = new Point(11, 10);
            mob.ArmourRate = mob.DamageRate = 1F;
            mob.Stats[Stat.HP] = top;
            mob.HP = now;
            return mob;
        }
        MonsterObject Mob(int top, int now) => Place(MonsterObject.GetMonster(info), top, now);
        PlayerObject Hitter()
        {
            var info = new CharacterInfo { Name = "验收打手", Level = 40, AccountInfo = new AccountInfo(), Heroes = [] };
            var player = new PlayerObject { Account = info.AccountInfo, Info = info, CurrentMap = here, CurrentLocation = new Point(10, 10), Stats = new Stats { [Stat.HP] = 100 }, HP = 100 };
            player.Node = new LinkedListNode<MapObject>(player);
            return player;
        }
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;

        Run("加血", () =>
        {
            var mob = Mob(int.MaxValue, int.MaxValue - 10);
            mob.ChangeHP(int.MaxValue);
            Check.That(mob.HP == int.MaxValue && !mob.Dead, $"剩 {mob.HP}");
            mob.ChangeHP(-7);
            Check.That(mob.HP == int.MaxValue - 7, "普通扣血不符");
        });
        Run("设血", () =>
        {
            var mob = Mob(100, 50);
            mob.SetHP(500);
            Check.That(mob.HP == 100 && !mob.Dead, "没有按上限");
            mob.SetHP(-5);
            Check.That(mob.HP == 0 && mob.Dead, $"剩 {mob.HP}");
        });
        Run("血量上限是零的怪", () =>
        {
            var mob = Mob(0, 0);
            mob.ChangeHP(5);
            Check.That(!mob.Dead, "加血反而没了");
            mob.ChangeHP(-5);
            Check.That(mob.Dead, "打不死");
        });
        Run("受伤", () =>
        {
            var mob = Mob(int.MaxValue, int.MaxValue);
            var hitter = Hitter();
            hitter.Stats[Stat.AttackBonus] = 1000;
            int hurt = mob.Attacked(hitter, int.MaxValue, DefenceType.None, false);
            Check.That(hurt == int.MaxValue && mob.HP == 0 && mob.Dead, $"伤害 {hurt}，剩 {mob.HP}");
            mob = Mob(1000, 1000);
            hitter.Stats[Stat.AttackBonus] = 5;
            Check.That(mob.Attacked(hitter, 100, DefenceType.None, false) == 105 && mob.HP == 895, "普通伤害不符");
        });
        Run("吸血", () =>
        {
            var hitter = Hitter();
            hitter.HP = 10;
            hitter.Stats[Stat.HPDrainRatePercent] = 1000;
            Mob(int.MaxValue, int.MaxValue).Attacked(hitter, int.MaxValue - 10, DefenceType.None, true);
            Check.That(hitter.HP == 100 && !hitter.Dead, $"剩 {hitter.HP}");
        });
        Run("宝宝属性", () =>
        {
            var strong = new MonsterInfo { Index = 802, Name = "QaPet", AI = 0, Level = 1 };
            strong.Stats[Stat.HP] = strong.Stats[Stat.MaxDC] = int.MaxValue;
            strong.Stats[Stat.MaxAC] = 10;
            var pet = MonsterObject.GetMonster(strong);
            pet.PetLevel = 7;
            pet.RefreshAll();
            Check.That(pet.Stats[Stat.HP] == int.MaxValue && pet.Stats[Stat.MaxDC] == int.MaxValue && pet.Stats[Stat.MaxAC] == 24, "宝宝属性不符");
        });
        Run("稀有怪属性", () =>
        {
            var mob = Mob(int.MaxValue, 1);
            mob.Stats[Stat.MaxDC] = 100;
            var scale = typeof(MonsterObject).GetMethod("ScaleStat", hidden)!;
            scale.Invoke(mob, [Stat.HP, 3D]);
            scale.Invoke(mob, [Stat.MaxDC, 1.5D]);
            Check.That(mob.Stats[Stat.HP] == int.MaxValue && mob.Stats[Stat.MaxDC] == 150, $"血 {mob.Stats[Stat.HP]}");
        });
        Run("持续伤害", () =>
        {
            var mob = Place(new SparedMonster(info), 100, 5);
            for (int i = 0; i < 3; i++)
                mob.PoisonList.Add(new Poison { PType = PoisonType.Green, Value = 9, Duration = 5, TickSpeed = 1000, TickTime = -1 });
            typeof(MonsterObject).GetMethod("ProcessPoison", hidden)!.Invoke(mob, null);
            Check.That(mob.Calls == 1 && mob.PoisonList.Count == 0 && mob.HP == 1, "状态清除后仍在处理");
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }

    private sealed class SparedMonster(MonsterInfo info) : MonsterObject(info)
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
