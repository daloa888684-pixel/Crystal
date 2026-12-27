// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace StatTool;

/// <summary>打一轮的结果：平均每下掉多少血，每下隔多久（秒），打中几成；挨打的一方有多少血、每秒自己回多少。</summary>
public readonly record struct Blow(double Damage, double Seconds, double Hit, int Health, double Heal)
{
    public double PerSecond => Seconds > 0 ? Damage / Seconds : 0;
    /// <summary>几下能打死。打不动是无穷大。</summary>
    public double Hits => PerSecond > Heal ? Math.Max(1, Math.Ceiling(Health / (Damage - Heal * Seconds) - 1e-9)) : double.PositiveInfinity;
    /// <summary>打死要几秒。</summary>
    public double Kill => Hits * Seconds;
}

/// <summary>
/// 引擎里的一块空地：放一个真的人物和一只真的怪，走引擎自己的出手、命中、防御、掉血代码，这里只负责拨时间和看掉了多少血。
/// 伤害公式一条都没有抄，引擎改了公式，重新编译就跟着变。
/// </summary>
public static class Arena
{
    private const int Size = 25, Endless = 1_000_000_000;
    private static readonly Point There = new(12, 12);
    private static readonly Action<Envir, long> SetTime = EngineHost.Member(typeof(Envir).GetProperty(nameof(Envir.Time), EngineHost.Any)?.GetSetMethod(true), "Envir.Time").CreateDelegate<Action<Envir, long>>();
    private static readonly Action<MonsterObject> Act = EngineHost.Member(typeof(MonsterObject).GetMethod("ProcessTarget", EngineHost.Any, []), "MonsterObject.ProcessTarget").CreateDelegate<Action<MonsterObject>>();
    private static readonly Action<MonsterObject> Think = EngineHost.Member(typeof(MonsterObject).GetMethod("ProcessAI", EngineHost.Any, []), "MonsterObject.ProcessAI").CreateDelegate<Action<MonsterObject>>();
    private static readonly Action<MonsterObject> Regen = EngineHost.Member(typeof(MonsterObject).GetMethod("ProcessRegen", EngineHost.Any, []), "MonsterObject.ProcessRegen").CreateDelegate<Action<MonsterObject>>();
    private static readonly Action<MonsterObject> MonsterPoison = EngineHost.Member(typeof(MonsterObject).GetMethod("ProcessPoison", EngineHost.Any, []), "MonsterObject.ProcessPoison").CreateDelegate<Action<MonsterObject>>();
    private static readonly Action<HumanObject> HumanPoison = EngineHost.Member(typeof(HumanObject).GetMethod("ProcessPoison", EngineHost.Any, []), "HumanObject.ProcessPoison").CreateDelegate<Action<HumanObject>>();

    private static long Now { get => Envir.Main.Time; set => SetTime(Envir.Main, value); }

    /// <summary>不会死的人。</summary>
    public sealed class Fighter : PlayerObject
    {
        public Fighter(MirClass job, ushort level)
        {
            Info = new CharacterInfo { Index = 1, Name = "体检", Class = job, Gender = MirGender.Male, Level = level };
            Info.Player = this;
            Info.Mount = new MountInfo(this);
            Stats = new Stats();
            AMode = AttackMode.All;
        }
        /// <summary>真正的血量。打的时候血是加到打不完的，所以单独记着。</summary>
        public int RealHealth { get; private set; }
        public void Refresh() { RefreshStats(); RealHealth = Stats[Stat.HP]; }
        public override void Die() { }
        public override void Broadcast(Packet p) { } // 没有客户端在看
    }

    private static Point Away(int steps) => new(There.X, There.Y + steps);

    private static Map Place(Fighter fighter, int steps = 1)
    {
        var here = Away(steps);
        var map = new Map(new MapInfo { Index = 1, FileName = "体检", Title = "体检" }) { Width = Size, Height = Size, Cells = new Cell[Size, Size] };
        for (int x = 0; x < Size; x++) for (int y = 0; y < Size; y++) map.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };
        fighter.CurrentMap = map;
        fighter.CurrentLocation = here;
        fighter.Direction = MirDirection.Up;
        map.GetCell(here).Add(fighter);
        map.Players.Add(fighter);
        fighter.Node ??= Envir.Main.Objects.AddLast(fighter);
        return map;
    }

    private static MonsterObject? Put(Map map, MonsterInfo info)
    {
        var monster = MonsterObject.GetMonster(info);
        if (monster == null || !monster.Spawn(map, There)) return null;
        // 石像、埋在土里的怪要等人走近才醒，让它按自己的习惯先动几下，再摆回原位
        var fighter = (Fighter)map.Players[0];
        var place = fighter.CurrentLocation;
        Move(map, fighter, Away(1));
        for (int i = 0; i < 6; i++)
        {
            Now += 2100;
            Refill(fighter);
            monster.Target = fighter;
            Think(monster);
            Run(monster.ActionList, map.ActionList, monster, map, Now + 1000);
        }
        if (monster.Node == null || monster.Dead) return null;
        Move(map, monster, There);
        Move(map, fighter, place);
        return monster;
    }

    private static void Move(Map map, MapObject one, Point to)
    {
        if (one.CurrentLocation == to) return;
        map.GetCell(one.CurrentLocation).Remove(one);
        one.CurrentLocation = to;
        map.GetCell(to).Add(one);
    }

    private static void Clear(Map map)
    {
        for (int x = 0; x < Size; x++) for (int y = 0; y < Size; y++)
            foreach (var one in map.Cells[x, y].Objects.ToArray())
                if (one is not Fighter && one.Node != null) one.Despawn();
        Envir.Main.MonsterCount = 0;
    }

    /// <summary>人打怪。use 出一次手，打不出去返回 false；steps 是隔几格打。</summary>
    public static Blow Hit(Fighter fighter, MonsterInfo info, Func<Fighter, MonsterObject, bool> use, int times, int steps = 1)
    {
        Steady(fighter, info, times);
        var map = Place(fighter, steps);
        try
        {
            if (Put(map, info) is not { } monster || !monster.IsAttackTarget(fighter)) return default;
            Now += 60_000;
            fighter.PoisonList.Clear();
            HumanPoison(fighter);
            // 让它掉到只剩一滴血，看引擎一次给它回多少
            int health = monster.Stats[Stat.HP];
            monster.HP = Math.Min(1, health);
            Regen(monster);
            double heal = (monster.HP - 1) / (Math.Max(1, monster.RegenTime - Now) / 1000.0);
            long start = Now, total = 0;
            int hits = 0;
            for (int i = 0; i < times; i++)
            {
                Refill(fighter);
                monster.Stats[Stat.HP] = Endless;
                monster.HP = Endless;
                foreach (var magic in fighter.Info.Magics) magic.Experience = 0;
                MonsterPoison(monster); // 减防、流血这些状态，引擎每一轮都要算
                long began = Now;
                if (!use(fighter, monster)) return default;
                long next = Math.Max(fighter.ActionTime, Math.Max(fighter.AttackTime, fighter.SpellTime));
                foreach (var magic in fighter.Info.Magics) if (magic.CastTime >= began) next = Math.Max(next, magic.CastTime + magic.GetDelay());
                Run(fighter.ActionList, map.ActionList, fighter, map, next);
                Now = next;
                int lost = Endless - monster.HP;
                if (lost > 0) { hits++; total += lost; }
            }
            return new Blow((double)total / times, (Now - start) / 1000.0 / times, (double)hits / times, health, heal);
        }
        finally { Clear(map); }
    }

    /// <summary>
    /// 把引擎的随机数定死，同一份数据每次体检结果都一样，改完再查前后才好比。
    /// 每一对（谁打哪只怪）用自己的一串，加减别的怪不影响它。
    /// </summary>
    private static void Steady(Fighter fighter, MonsterInfo info, int times) =>
        Dice.Value = new Random(unchecked(((info.Index * 397 + fighter.Level) * 397 + (int)fighter.Class) * 397 + times));

    private static readonly ThreadLocal<Random> Dice = (ThreadLocal<Random>)typeof(RandomProvider).GetField("RandomWrapper", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;

    /// <summary>怪打人，times 次出手。</summary>
    public static Blow Struck(Fighter fighter, MonsterInfo info, int times)
    {
        Steady(fighter, info, times);
        Steady(fighter, info, times);
        var map = Place(fighter);
        try
        {
            if (Put(map, info) is not { } monster) return default;
            Now += 60_000;
            fighter.PoisonList.Clear();
            long start = Now, total = 0;
            int hits = 0, blows = 0;
            // 有的怪要先走两步、换个姿势才出手，所以多给它几轮
            for (int i = 0; i < times * 4 && blows < times; i++)
            {
                Refill(fighter);
                Move(map, monster, There);
                Move(map, fighter, Away(1));
                monster.Target = fighter;
                HumanPoison(fighter);
                long before = monster.AttackTime;
                Act(monster);
                long next = Math.Max(Now, Math.Max(monster.ActionTime, monster.AttackTime)) + 1;
                Run(monster.ActionList, map.ActionList, monster, map, next);
                Now = next;
                if (monster.AttackTime > before) blows++;
                int lost = Endless - fighter.HP;
                if (lost > 0) { hits++; total += lost; }
            }
            return blows == 0 ? default : new Blow((double)total / blows, (Now - start) / 1000.0 / blows, Math.Min(1, (double)hits / blows), fighter.RealHealth, 0);
        }
        finally { Clear(map); fighter.PoisonList.Clear(); }
    }

    /// <summary>打死这只怪，引擎实际给多少经验（算上服务器倍数和等级差）。</summary>
    public static long Experience(Fighter fighter, MonsterInfo info)
    {
        var map = Place(fighter);
        fighter.Experience = 0;
        fighter.MaxExperience = long.MaxValue;
        fighter.WinExp(info.Experience, info.Level);
        long got = fighter.Experience;
        fighter.Experience = 0;
        Clear(map);
        return got;
    }

    private static void Refill(Fighter fighter)
    {
        fighter.Stats[Stat.HP] = Endless;
        fighter.Stats[Stat.MP] = Endless;
        fighter.HP = Endless;
        fighter.MP = Endless;
        foreach (var item in fighter.Info.Equipment) if (item != null) { item.CurrentDura = item.MaxDura; if (item.Info.StackSize > 1) item.Count = item.Info.StackSize; }
    }

    private static void Run(List<DelayedAction> own, List<DelayedAction> ground, MapObject owner, Map map, long until)
    {
        while (true)
        {
            var a = own.Count == 0 ? null : own.MinBy(d => d.Time);
            var b = ground.Count == 0 ? null : ground.MinBy(d => d.Time);
            var next = a == null || b != null && b.Time < a.Time ? b : a;
            if (next == null || next.Time > until) return;
            Now = Math.Max(Now, next.Time);
            if (next == a) { own.Remove(next); owner.Process(next); } else { ground.Remove(next); map.Process(next); }
        }
    }
}
