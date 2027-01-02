using System.Drawing;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1630, "首领追加掉落、击杀喊话和护卫经验")]
    public static async Task<string> BossPlayChecks(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "首领玩法");
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-BossPlay");
        string[] rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        string[] bad = rows.Where(row => !row.StartsWith("通过 ")).ToArray();
        Check.That(rows.Length == 15 && bad.Length == 0, bad.Length == 0 ? "缺少首领记录" : string.Join(" / ", bad));
        return $"首领玩法 {rows.Length} 项通过";
    }

    [Scenario(1631, "首领双人实战与掉落回读")]
    public static async Task<string> BossPlaySession(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "首领实战"));
        await lab.Start(port, token, "qa-boss-timer");
        await lab.Stop();
        File.WriteAllText(Path.Combine(lab.NodeDirectory(port), "Configs", "首领玩法.ini"),
            "[1]\n鞭尸次数=1\n鞭尸折扣=10\n击杀喊话={boss}由{killer}击败");
        await lab.Start(port, token, "resume-node");
        using var owner = await Join(1, port, true, token);
        using var witness = await Join(2, port, true, token);
        await DefeatFixtureChicken(owner, token);
        var corpse = (await witness.Expect<S.ObjectDied>(token)).Location;
        string message = $"演示首领由{owner.Name}击败";
        await witness.Expect<S.Chat>(token, p => p.Message == message);
        int Count() => owner.Drops.Values.Count(d => d.Name == "验收药水");
        await owner.Until(() => Count() == 1, token);

        // 站在归属人对面，等首次攻击冷却，再由旁人先出刀。
        await Place(witness, 2 * corpse.X - owner.Location.X, 2 * corpse.Y - owner.Location.Y, token);
        await Task.Delay(1600, token);
        await Swing(witness, Functions.DirectionFromPoint(witness.Location, corpse), token);
        await owner.Ping(token);
        Check.That(Count() == 1 && !witness.HasBuffered<S.Chat>(p => p.Message.StartsWith("鞭尸第")), "旁人抢了次数");
        var direction = Functions.DirectionFromPoint(owner.Location, corpse);
        await Swing(owner, direction, token);
        await owner.Expect<S.Chat>(token, c => c.Message.Contains("剩余 0 次"));
        await owner.Until(() => Count() == 2, token);
        await Task.Delay(1600, token);
        await Swing(owner, direction, token);
        await witness.Ping(token);
        Check.That(Count() == 2 && !witness.HasBuffered<S.Chat>(c => c.Message == message), "额外物品或重复公告");
        return "双人同场，首次一件、追加一件、旁人不占刀、只喊一次";
    }

    private sealed class BossPlayUser : PlayerObject
    {
        public readonly List<Packet> Received = [];
        public int Awards;
        public override void Enqueue(Packet packet) => Received.Add(packet);
        public override void Broadcast(Packet packet) { }
        public override void ReceiveChat(string text, ChatType type) { }
        public override void WinExp(uint amount, uint targetLevel = 0)
        {
            Awards++;
            base.WinExp(amount, targetLevel);
        }
    }

    // 只在当前验收线程控制折扣那一抽，其余照常，验证五折边界不用反复碰运气。
    private sealed class BossPlayRandom(int roll) : Random(1234)
    {
        public override int Next(int upper) => upper == 10 ? roll : base.Next(upper);
    }

    internal static void RulesBossPlay(Envir world, string report)
    {
        var rows = new List<string>();
        WithRuntimeConnection(connection => CheckBossPlay(world, connection, rows));
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }

    private static void CheckBossPlay(Envir world, MirConnection connection, List<string> rows)
    {
        void Run(string name, Action check) => RecordContinuity(rows, name, check);
        void At(long time) => typeof(Envir).GetProperty("Time")!.SetValue(world, time);
        At(100000);
        Settings.ExpRate = 14;
        Settings.DropGold = true;
        // 规则检查不启动游戏循环，按开服顺序准备怪物所属的线程队列。
        for (int i = 0; i < world.MobThreads.Length; i++) world.MobThreads[i] = new MobThread { Id = i };
        const int size = 41;
        var map = new Map(new MapInfo { FileName = "BossTrial", Title = "试场", Index = 997 })
        {
            Width = size, Height = size, Cells = new Cell[size, size], DoorIndex = new Door[size, size]
        };
        for (int x = 0; x < size; x++)
        for (int y = 0; y < size; y++)
            map.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };
        BossPlayUser User(int index)
        {
            var player = new BossPlayUser
            {
                Info = new CharacterInfo { Index = index, Name = "验收" + index, Level = 30, Heroes = [], AccountInfo = new AccountInfo(), GuildIndex = -1 },
                CurrentMap = map, CurrentLocation = new Point(20, 20), Connection = connection, AMode = AttackMode.All, AttackSpeed = 900, MaxExperience = 1000000,
                Stats = new Stats { [Stat.HP] = 100, [Stat.MP] = 500, [Stat.MinDC] = 50, [Stat.MaxDC] = 50 }, HP = 100, MP = 500
            };
            player.Info.Player = player;
            player.Info.Mount = new MountInfo(player);
            player.Account = player.Info.AccountInfo;
            player.Report = new Reporting(player);
            player.Node = world.Objects.AddLast(player);
            world.Players.Add(player);
            return player;
        }
        var owner = User(1);
        var other = User(2);
        MonsterInfo Add(int index, string name, uint exp)
        {
            var info = new MonsterInfo { Index = index, Name = name, Level = 30, Experience = exp, Image = Monster.Hen };
            info.Stats[Stat.HP] = 100;
            world.MonsterInfoList.Add(info);
            return info;
        }
        var boss = Add(9701, "QaBoss", 100);
        var guard = Add(9702, "QaGuard", 0);
        var prize = new ItemInfo { Index = 9501, Type = ItemType.Nothing, Name = "QaMedal", StackSize = 1 };
        boss.Drops.Add(new DropInfo { Chance = 1, Item = prize });
        Directory.CreateDirectory(Settings.ConfigPath);
        string config = Path.Combine(Settings.ConfigPath, "首领玩法.ini");
        File.WriteAllText(config, """
            [9701]
            鞭尸次数=2
            鞭尸折扣=10
            击杀喊话={killer}击败{boss}
            [9702]
            零经验护卫=开
            """);
        File.WriteAllText(Path.Combine(Settings.ConfigPath, "BossList.txt"), "QaBoss=验收首领");
        BossNotice.LoadConfig();
        ItemObject[] Loot() => map.Cells.Cast<Cell>().Where(c => c.Objects != null)
            .SelectMany(c => c.Objects).OfType<ItemObject>().ToArray();
        void Hit(BossPlayUser actor, MirDirection dir = MirDirection.Down)
        {
            At(world.Time + 3000);
            actor.Attack(dir, Spell.None);
        }
        void SetRules(string rules)
        {
            File.WriteAllText(config, rules);
            BossNotice.LoadConfig();
        }
        MonsterObject Summon(MonsterInfo info, int x)
        {
            var spawn = typeof(NPCSegment).GetMethod("SpawnScriptMonsters", BindingFlags.Static | BindingFlags.NonPublic)!;
            spawn.Invoke(null, [owner, new List<string> { "MONGENEX", "SELF", x.ToString(), "22", info.Name, "0", "1" }]);
            var escort = map.Cells[x, 22].Objects.OfType<MonsterObject>().Single();
            escort.EXPOwner = owner;
            return escort;
        }
        MonsterObject Kill(MonsterInfo info, int x)
        {
            owner.CurrentLocation = new Point(x, 20);
            var mob = MonsterObject.GetMonster(info);
            Check.That(mob.Spawn(map, new Point(x, 21)), "怪物未入场");
            mob.EXPOwner = owner;
            mob.Die();
            return mob;
        }
        var target = MonsterObject.GetMonster(boss);
        Check.That(target.Spawn(map, new Point(20, 21)), "首领未入场");
        target.EXPOwner = owner;
        target.Die();
        Run("追加掉落", () =>
        {
            Check.That(Loot().Length == 1, "首次没有按原表掉落");
            owner.Attack(MirDirection.Down, Spell.None);
            Check.That(Loot().Length == 2, "首刀没有按十折再掉一件");
            owner.Attack(MirDirection.Down, Spell.None);
            Check.That(Loot().Length == 2, "攻击间隔内重复结算");
        });
        Run("归属、次数和实例", () =>
        {
            target.EXPOwner = null;
            Hit(other);
            Hit(owner, MirDirection.Up);
            owner.CurrentLocation = new Point(20, 19);
            Hit(owner);
            Check.That(Loot().Length == 2, "旁人、背对或隔格也能打");
            owner.CurrentLocation = other.CurrentLocation;
            Hit(owner);
            Hit(other);
            Hit(owner);
            var loot = Loot();
            Check.That(loot.Length == 3 && loot.All(i => i.Owner == owner) && loot.Select(i => i.Item.UniqueID).Distinct().Count() == 3,
                "次数或物品归属、实例编号不对");
            Check.That(target.EXPOwner == null && owner.Awards == 1 && other.Awards == 0, "多发经验或改变了过期归属");
        });
        Run("单只喊话", () =>
        {
            Check.That(other.Received.OfType<S.Chat>().Count(p => p.Message == "验收1击败验收首领") == 1, "未收到本只首领的喊话");
        });
        Run("零经验护卫", () =>
        {
            int before = owner.Awards;
            long exp = owner.Experience;
            owner.GroupMembers = other.GroupMembers = [owner, other];
            Summon(guard, 24).Die();
            owner.GroupMembers = other.GroupMembers = null;
            Check.That(before == owner.Awards && exp == owner.Experience && other.Experience == 0, "零经验护卫仍进入保底结算");
        });
        Run("保底和有经验护卫", () =>
        {
            long exp = owner.Experience;
            Kill(guard, 22);
            Check.That(owner.Experience == exp + 14, $"同号自然怪保底应为14，实得{owner.Experience - exp}");
            Summon(Add(9703, "QaNormal", 0), 25).Die();
            Check.That(owner.Experience == exp + 28, "未标记的脚本怪丢了保底");
            guard.Experience = 10;
            Summon(guard, 26).Die();
            Check.That(owner.Experience == exp + 168, "有经验的护卫不应清零");
        });
        Run("按刀折扣与空掉", () =>
        {
            SetRules("[9701]\n鞭尸次数=3\n鞭尸折扣=0，10,0");
            Kill(boss, 10);
            int start = Loot().Length;
            Hit(owner);
            Check.That(Loot().Length == start, "零折出物");
            Hit(owner);
            Hit(owner);
            Hit(owner);
            Check.That(Loot().Length == start + 1, "空掉没有用掉次数");
        });
        Run("活怪优先和移除", () =>
        {
            SetRules("[9701]\n鞭尸次数=2\n鞭尸折扣=10");
            var fallen = Kill(boss, 11);
            var live = MonsterObject.GetMonster(guard);
            Check.That(live.Spawn(map, fallen.CurrentLocation), "同格怪未入场");
            int start = Loot().Length;
            Hit(owner);
            Check.That(Loot().Length == start, "同格活怪和尸体都结算");
            map.RemoveObject(live);
            live.Despawn();
            Hit(owner);
            Check.That(Loot().Length == start + 1, "同格活怪先消耗了次数");
            map.RemoveObject(fallen);
            fallen.Despawn();
            Hit(owner);
            Check.That(Loot().Length == start + 1, "移除后仍能出物");
        });
        Run("复活、到期和禁掉", () =>
        {
            var revived = Kill(boss, 12);
            revived.Revive(100, false);
            int start = Loot().Length;
            Hit(owner);
            Check.That(Loot().Length == start, "复活后仍结算");
            var expired = Kill(boss, 13);
            At(expired.DeadTime);
            owner.Attack(MirDirection.Down, Spell.None);
            Check.That(Loot().Length == start + 1, "过期仍结算");
            map.Info.NoDropMonster = true;
            Kill(boss, 14);
            Hit(owner);
            map.Info.NoDropMonster = false;
            Hit(owner);
            Check.That(Loot().Length == start + 1, "禁掉地图留下了次数");
        });
        Run("只剩一刀", () =>
        {
            var fallen = Kill(boss, 15);
            Hit(owner);
            int start = Loot().Length;
            other.CurrentLocation = owner.CurrentLocation;
            other.Direction = MirDirection.Down;
            var strike = typeof(MonsterObject).GetMethod("StrikeCorpse", BindingFlags.NonPublic | BindingFlags.Instance)!;
            Parallel.For(0, 32, i => strike.Invoke(fallen, [i % 2 == 0 ? owner : other]));
            Check.That(Loot().Length == start + 1 && Loot().All(item => item.Owner == owner), "最后一刀归属或次数不对");
        });
        Run("公告开关和隐藏地点", () =>
        {
            SetRules("[9701]\n击杀喊话=关\n[9702]\n击杀喊话={boss} {killer} {map} {x} {y}");
            other.Received.Clear();
            Kill(boss, 16);
            Check.That(!other.Received.OfType<S.Chat>().Any(c => c.Message.Contains("击杀")), "单只关闭仍有喊话");
            BossNotice.ShowMap = false;
            Kill(guard, 17);
            BossNotice.ShowMap = true;
            string hide = BossNotice.HiddenPlace;
            Check.That(other.Received.OfType<S.Chat>().Count(c => c.Message == $"QaGuard 验收1 {hide} {hide} {hide}") == 1, "单独设置或隐藏地点无效");
            BossNotice.KillNotice = false;
            Kill(guard, 18);
            BossNotice.KillNotice = true;
            Check.That(other.Received.OfType<S.Chat>().Count(c => c.Message.StartsWith("QaGuard ")) == 1, "未服从全局开关");
        });
        Run("五折边界、混合组和金币", () =>
        {
            var mixed = Add(9704, "QaMixed", 1);
            mixed.Drops.Add(new DropInfo { Chance = 1, GroupedDrop =
            [
                new DropInfo { Chance = 1, Item = prize },
                new DropInfo { Chance = 1, Gold = 100 },
                new DropInfo { Chance = 1, Item = prize, QuestRequired = true },
                new DropInfo { Chance = 1, Item = prize, Page = "@OnlyOnce" }
            ] });
            SetRules("[9704]\n鞭尸次数=2\n鞭尸折扣=5");
            Kill(mixed, 29);
            var prior = Loot();
            var random = (ThreadLocal<Random>)typeof(RandomProvider)
                .GetField("RandomWrapper", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
            var save = random.Value!;
            try
            {
                random.Value = new BossPlayRandom(5);
                Hit(owner);
                Check.That(Loot().Length == prior.Length, "五折不应包含第六档");
                random.Value = new BossPlayRandom(4);
                Hit(owner);
                var added = Loot().Except(prior).ToArray();
                Check.That(added.Length == 2 && added.Count(item => item.Item?.Info == prize) == 1 &&
                    added.Count(item => item.Gold is >= 50 and < 150) == 1 && added.All(item => item.Owner == owner),
                    "五折边界、组内任务、脚本物品或金币归属不对");
            }
            finally { random.Value = save; }
        });
        Run("每日限爆和脚本重抽", () =>
        {
            var limited = Add(9705, "QaLimited", 1);
            var item = new ItemInfo { Index = 9502, Type = ItemType.Nothing, Name = "QaLimitedMedal", StackSize = 1 };
            limited.Drops.Add(new DropInfo { Chance = 1, Item = item });
            SetRules("[9705]\n鞭尸次数=2\n鞭尸折扣=10");
            File.WriteAllText(Path.Combine(Settings.ConfigPath, "MonDropLimitList.txt"), "QaLimitedMedal=2");
            typeof(Envir).Assembly.GetType("Server.MirEnvir.DropVisibility")!.GetMethod("Load")!.Invoke(null, null);
            var fallen = Kill(limited, 30);
            int Count() => Loot().Count(i => i.Item?.Info == item);
            typeof(MonsterObject).GetMethod("ScriptReDrop", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(fallen, [owner]);
            Check.That(Count() == 1, "脚本又抽了一次");
            Hit(owner);
            Hit(owner);
            Check.That(Count() == 2, "未共用当日限爆次数");
        });
        Run("副本、采集和同名不同号", () =>
        {
            SetRules("[9701]\n鞭尸次数=5\n鞭尸折扣=10");
            var same = Add(9706, boss.Name, 100);
            same.Drops.Add(boss.Drops[0]);
            Kill(same, 31);
            int start = Loot().Length;
            Hit(owner);
            Check.That(Loot().Length == start, "按名字误开");
            Kill(boss, 32).Harvested = true;
            Hit(owner);
            Check.That(Loot().Length == start + 1, "采集后还能打");
            map.DungeonInstance = true;
            try
            {
                Kill(boss, 33);
                int original = Loot().Length;
                Hit(owner);
                Check.That(Loot().Length == original, "副本误开");
            }
            finally { map.DungeonInstance = false; }
        });
        Run("追加掉落走任务包，已齐或无空间落地", () =>
        {
            var corpseQuest = Add(9707, "QaQuestBoss", 100);
            var questItem = new ItemInfo { Index = 9511, Name = "QaQuestToken", Type = ItemType.Nothing, StackSize = 1 };
            var filler = new ItemInfo { Index = 9512, Name = "QaQuestFiller", Type = ItemType.Quest, StackSize = 1 };
            world.ItemInfoList.AddRange([questItem, filler]);
            corpseQuest.Drops.Add(new DropInfo { Chance = 1, Item = questItem });
            SetRules("[9707]\n鞭尸次数=3\n鞭尸折扣=10");
            QuestProgressInfo Goal(int index, ushort number)
            {
                var task = new QuestInfo { Index = index, Name = "收集样例" };
                task.ItemTasks.Add(new QuestItemTask { Item = questItem, Count = number, Message = "" });
                world.QuestInfoList.Add(task);
                var progress = new QuestProgressInfo(index) { Owner = owner };
                owner.CurrentQuests.Add(progress);
                return progress;
            }

            int InQuestBag() => owner.Info.QuestInventory.Count(item => item?.Info == questItem);
            int OnGround() => Loot().Count(item => item.Item?.Info == questItem);
            var initial = Goal(9701, 2);
            Kill(corpseQuest, 35);
            Check.That(InQuestBag() == 1 && OnGround() == 0, "首次掉落未进入任务包");
            Hit(owner);
            Check.That(InQuestBag() == 2 && OnGround() == 0 && initial.Completed, "追加掉落未更新任务包与进度");
            Hit(owner);
            Check.That(InQuestBag() == 2 && OnGround() == 1, "任务已齐仍进任务包");

            var more = Goal(9702, 3);
            for (int i = 0; i < owner.Info.QuestInventory.Length; i++)
                owner.Info.QuestInventory[i] ??= world.CreateFreshItem(filler);
            Hit(owner);
            Check.That(InQuestBag() == 2 && OnGround() == 2 &&
                !more.Completed && owner.Info.Inventory.All(item => item?.Info != questItem),
                "任务包满时没有保留普通掉落，或改了背包和进度");
        });
        Run("配置来源、重载与默认", () =>
        {
            MessageQueue.Instance.MessageLog.Clear();
            SetRules("[9701]\n鞭尸次数=6\n鞭尸折扣=10\n击杀喊话={oops}\n[9702]\n鞭尸次数=1\n鞭尸折扣=11\n零经验护卫=错\n[9702]\n[9800]");
            foreach (int line in new[] { 2, 4, 7, 8, 9, 10 })
                Check.That(MessageQueue.Instance.MessageLog.Any(row => row.Contains($"{config}｜第 {line} 行｜")), $"错误行号缺失 {line}");
            Kill(boss, 19);
            int start = Loot().Length;
            Hit(owner);
            File.Delete(config);
            BossNotice.LoadConfig();
            Kill(boss, 28);
            Hit(owner);
            Check.That(Loot().Length == start + 1, "错误或缺省配置仍然生效");
        });
    }
}
