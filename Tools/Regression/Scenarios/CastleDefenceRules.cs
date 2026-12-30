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
    [Scenario(1302, "城门、城墙、卫士、弓箭手和攻城器械的布置与受伤")]
    public static async Task<string> CastleDefenceRules(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "城防规则");
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-CastleDefence");
        string[] rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        int bad = rows.Count(x => !x.StartsWith("通过 "));
        Check.That(rows.Length == 14 && bad == 0, $"{rows.Length} 项中 {bad} 项失败：{rows.FirstOrDefault(x => !x.StartsWith("通过 "))}");
        return $"{rows.Length} 项通过，核对停战、守方、攻方和没有城堡时的受伤，卫士的雇用与重启、重置后守兵数量，开着的门修理，以及填错的攻城器械";
    }

    internal static void RulesCastleDefence(Envir world, string report)
    {
        var rows = new List<string>();
        void Run(string label, Action check) => RecordContinuity(rows, label, check);
        Settings.Multithreaded = false;
        Directory.CreateDirectory(Settings.ConquestsPath);
        MonsterInfo Kind(int index, byte ai)
        {
            var info = new MonsterInfo { Index = index, Name = "QaKind" + index, AI = ai, Level = 10, ViewRange = 1, MoveSpeed = 1000, AttackSpeed = 1000 };
            info.Stats[Stat.HP] = 900;
            world.MonsterInfoList.Add(info);
            return info;
        }
        Kind(901, 80); Kind(902, 81).Effect = 1; Kind(903, 82); Kind(904, 72);
        Kind(906, 80).Effect = ConquestArcher.MeleeGuardEffect;
        var map = new Map(new MapInfo { Index = 9, FileName = "验收" }) { Width = 30, Height = 30, Cells = new Cell[30, 30] };
        for (int x = 0; x < 30; x++) for (int y = 0; y < 30; y++) map.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };
        var city = new ConquestInfo { Index = 61, Name = "验收城", MapIndex = 9, FullMap = true, Type = ConquestType.Auto };
        city.ConquestGuards.Add(new ConquestArcherInfo { Index = 1, Name = "弓箭手", MobIndex = 901, Location = new Point(5, 5) });
        city.ConquestGuards.Add(new ConquestArcherInfo { Index = 2, Name = "贴身防守", MobIndex = 906, Location = new Point(8, 5), RepairCost = 81 });
        city.ConquestGates.Add(new ConquestGateInfo { Index = 1, Name = "城门", MobIndex = 902, Location = new Point(12, 12) });
        city.ConquestWalls.Add(new ConquestWallInfo { Index = 1, Name = "城墙", MobIndex = 903, Location = new Point(20, 20) });
        var castle = new ConquestObject(new ConquestGuildInfo { Info = city, Owner = 71, AttackerID = -1 }) { ConquestMap = map, StartType = ConquestType.Auto };
        castle.Bind();
        PlayerObject Person(string name, int guild)
        {
            var info = new CharacterInfo { Name = name, Index = guild, AccountInfo = new AccountInfo(), Heroes = [] };
            var player = new PlayerObject { Info = info, Account = info.AccountInfo, CurrentMap = map, Stats = new Stats { [Stat.HP] = 100 }, HP = 100 };
            player.MyGuild = new GuildObject(new GuildInfo(player, name + "盟") { GuildIndex = guild });
            return player;
        }
        PlayerObject keeper = Person("守方", 71), raider = Person("攻方", 72);
        var pet = MonsterObject.GetMonster(Kind(905, 0));
        pet.Master = keeper;
        MonsterObject Archer() => castle.ArcherList[0].ArcherMonster;
        var slot = castle.ArcherList.Single(x => x.Index == 2);
        MonsterObject[] Defences() => [Archer(), slot.ArcherMonster, castle.GateList[0].Gate, castle.WallList[0].Wall];
        bool Poisoned(MonsterObject target, MapObject from)
        {
            target.PoisonList.Clear();
            target.ApplyPoison(new Poison { Owner = from, PType = PoisonType.Green, Duration = 9, TickSpeed = 1000, Value = 5 }, from);
            bool hit = target.PoisonList.Count > 0;
            target.PoisonList.Clear();
            return hit;
        }
        Run("布置齐全", () => Check.That(Defences().All(x => x != null && !x.Dead), "城防没有布置出来"));
        Run("停战时不中毒", () => Check.That(Defences().All(x => !Poisoned(x, raider)), "停战时也中了毒"));
        castle.StartWar(castle.Info.Game);
        Run("开战时攻方有效守方无效", () =>
        {
            foreach (var target in Defences())
                Check.That(Poisoned(target, raider) && !Poisoned(target, keeper) && !Poisoned(target, pet), target.GetType().Name + " 判断不对");
        });
        Run("卫士和弓手用不同距离", () =>
        {
            Check.That(slot.ArcherMonster is { AttackRange: 1 } guard && guard.Conquest == castle &&
                castle.ArcherList[0].ArcherMonster.AttackRange == 10, "布置后射程或所属城堡不符");
        });
        // 这个场景直接调用受伤方法，补上首个计时周期 ProcessPoison 设置的正常倍率。
        foreach (var unit in Defences()) unit.ArmourRate = unit.DamageRate = 1F;
        Run("守方宝宝不伤城防", () =>
        {
            foreach (var target in Defences())
            {
                int before = target.HP;
                Check.That(target.Attacked(pet, 11, DefenceType.None) == 0 && target.HP == before, target.GetType().Name + " 受了伤");
            }
        });
        Run("门的占位跟着门算", () =>
        {
            var block = map.Cells[12, 11].Objects?.OfType<BlockingObject>().FirstOrDefault();
            Check.That(block != null, "门没有占位");
            var gate = castle.GateList[0].Gate;
            gate.PoisonList.Clear();
            block!.ApplyPoison(new Poison { Owner = raider, PType = PoisonType.Green, Duration = 9, TickSpeed = 1000, Value = 5 }, raider);
            Check.That(block.PoisonList.Count == 0 && gate.PoisonList.Count == 1, "占位自己中了毒");
            gate.PoisonList.Clear();
        });
        Run("守城卫士阵亡写回原有城防记录", () =>
        {
            var guard = slot.ArcherMonster;
            Check.That(guard.Attacked(keeper, 980, DefenceType.None, false) == 0 && !guard.Dead, "守方打伤卫士");
            int hit = guard.Attacked(raider, 980, DefenceType.None, false);
            Check.That(hit > 0 && guard.Dead, $"攻方伤害 {hit}，卫士还剩 {guard.HP} 血");
            var saved = SavedCastle(castle.GuildInfo);
            Check.That(guard.Dead && !saved.ArcherList.Single(s => s.Index == 2).Alive &&
                saved.ArcherList.Single(s => s.Index == 1).Alive, "卫士阵亡未单独保存");
        });
        castle.WarIsOn = false;
        world.Conquests.Insert(0, castle);
        try
        {
            var hire = new NPCSegment(new NPCPage("[@雇用]"), [], [], [], [], []);
            hire.ParseAct(hire.ActList, "CONQUESTGUARD 61 2");
            keeper.MyGuild.Gold = raider.MyGuild.Gold = 230;
            Run("城外行会与未布置成功的雇用不动会金", () =>
            {
                if (!slot.ArcherMonster.Dead) slot.ArcherMonster.Die();
                hire.Check(raider);
                Check.That(raider.MyGuild.Gold == 230 && slot.ArcherMonster.Dead, "别的行会雇用了本城的卫士");
                slot.Info.MobIndex = 904;
                try { hire.Check(keeper); }
                finally { slot.Info.MobIndex = 906; }
                Check.That(keeper.MyGuild.Gold == 230 && slot.ArcherMonster.Dead, "布置未成功仍扣了会金");
            });
            Run("守方雇用并复读，已在岗不重复扣款", () =>
            {
                if (!slot.ArcherMonster.Dead) slot.ArcherMonster.Die();
                keeper.MyGuild.Gold = 230;
                hire.Check(keeper);
                hire.Check(keeper);
                Check.That(keeper.MyGuild.Gold == 149 && slot.ArcherMonster is { Dead: false, AttackRange: 1 } &&
                    SavedCastle(castle.GuildInfo).ArcherList.Single(s => s.Index == 2).Alive, "卫士状态或会金不符");
            });
        }
        finally { world.Conquests.Remove(castle); }
        Run("没有城堡的城防", () =>
        {
            foreach (int kind in new[] { 901, 902, 903 })
            {
                var lone = MonsterObject.GetMonster(world.GetMonsterInfo(kind));
                Check.That(lone.Spawn(map, new Point(25, 5 + kind - 900)), "没有放出来");
                Check.That(!Poisoned(lone, raider) && lone.Attacked(raider, 50, DefenceType.None, false) == 0 &&
                    lone.Attacked(pet, 50, DefenceType.None) == 0, lone.GetType().Name + " 受了伤");
                lone.Despawn();
            }
        });
        Run("重置不多出弓箭手", () =>
        {
            Archer().Die();
            castle.Reset();
            castle.Reset();
            Check.That(world.Objects.OfType<ConquestArcher>().Count() == 2 && !Archer().Dead && !slot.ArcherMonster.Dead, $"有 {world.Objects.OfType<ConquestArcher>().Count()} 个");
        });
        Run("开着的门修理", () =>
        {
            var gate = castle.GateList[0].Gate;
            gate.OpenDoor();
            var open = gate.Direction;
            gate.ChangeHP(-600);
            castle.GateList[0].Repair();
            Check.That(!gate.Closed && gate.Direction == open && gate.HP == 900, "开着的门换了朝向");
            gate.CloseDoor();
            Check.That(gate.Closed && gate.Direction != open, "关门后朝向没有恢复");
        });
        Run("填错的攻城器械", () =>
        {
            var queue = MessageQueue.Instance.MessageLog;
            queue.Clear();
            var siege = new ConquestGuildSiegeInfo { Index = 3, Health = 55, Conquest = castle,
                Info = new ConquestSiegeInfo { Index = 3, MobIndex = 904, Location = new Point(8, 20) } };
            siege.Spawn();
            Check.That(siege.Gate == null && siege.Health == 55, "放出了不该有的东西");
            siege.Repair();
            Check.That(siege.Gate == null, "修理时放出了不该有的东西");
        });
        Run("正确的攻城器械", () =>
        {
            var siege = new ConquestGuildSiegeInfo { Index = 4, Health = 55, Conquest = castle,
                Info = new ConquestSiegeInfo { Index = 4, MobIndex = 902, Location = new Point(8, 20) } };
            siege.Spawn();
            Check.That(siege.Gate != null && siege.Gate.HP == 55 && siege.Gate.Conquest == castle, "没有布置出来");
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }
}
