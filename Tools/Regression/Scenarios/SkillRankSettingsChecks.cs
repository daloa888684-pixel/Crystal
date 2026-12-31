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
    [Scenario(1629, "调重后目标玩家同步技能和冷却")]
    public static async Task<string> SkillRanksOnline(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "技能通知"));
        await lab.Start(port, token, "equipment-names");
        await lab.Stop();
        File.WriteAllText(Path.Combine(lab.NodeDirectory(port), "Configs", "技能分重.ini"),
            "[31]\n冷却毫秒=5500,4250,3200,2100\n施法距离=2,4,6,8\n");
        await lab.Start(port, token, "resume-node");
        using var gm = await Join(2, port, false, token);
        using var player = await Join(1, port, true, token, roleClass: MirClass.Wizard);
        async Task Give(int level)
        {
            await gm.Chat($"@GIVESKILL {player.Name} FireBall {level}", token);
            await gm.Ping(token);
            await player.Ping(token);
        }

        await Give(1);
        Check.That(player.HasBuffered<S.NewMagic>(p => p.Magic is { Spell: Spell.FireBall, Level: 1, Delay: 4250, Range: 4 }),
            "新学技能没有收到一重参数");
        await Give(3);
        Check.That(player.HasBuffered<S.MagicLeveled>(p => p.ObjectID == player.ObjectId && p.Spell == Spell.FireBall && p.Level == 3) &&
            player.HasBuffered<S.MagicDelay>(p => p.ObjectID == player.ObjectId && p.Spell == Spell.FireBall && p.Delay == 2100),
            "调重后本人缺等级或冷却通知");
        Check.That(!gm.HasBuffered<S.MagicLeveled>(p => p.Spell == Spell.FireBall) &&
            !gm.HasBuffered<S.MagicDelay>(p => p.Spell == Spell.FireBall), "技能通知发给了管理员");
        return "新学一重、升至三重，两条通知都只发给目标玩家";
    }

    [Scenario(1628, "玩家技能分重加伤、冷却、施法距离和群攻范围")]
    public static async Task<string> SkillRankSettingsChecks(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "分重参数");
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-SkillRankSettings");
        string[] rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        string? failed = rows.FirstOrDefault(row => !row.StartsWith("通过 "));
        Check.That(rows.Length == 15 && failed == null, failed ?? "缺少分重记录");
        return $"分重参数 {rows.Length} 项通过";
    }

    internal static void RulesSkillRankSettings(Envir world, string report)
    {
        var rows = new List<string>();
        void Run(string name, Action check) => RecordContinuity(rows, name, check);

        Directory.CreateDirectory(Settings.ConfigPath);
        string file = Path.Combine(Settings.ConfigPath, "技能分重.ini");
        File.WriteAllText(file, """
            [31]
            额外伤害=0,4,9,16
            冷却毫秒=5500,4250,3200,2100
            施法距离=2,4,6,8
            [8]
            额外伤害=0,5,7,9
            冷却毫秒=5000,4500,4000,3500
            [2]
            额外伤害=1,2,3,4
            [3]
            额外伤害=3,6,9,12
            [4]
            额外伤害=1,2,3,4
            [10]
            额外伤害=4,8,12,16
            [34]
            额外伤害=1,2,3,4
            [36]
            额外伤害=1,2,3,4
            [41]
            额外伤害=1,2,3,4
            [49]
            作用半径=0,1,2,3
            额外伤害=1,2,3,4
            [38]
            作用半径=0,1,2,3
            施法距离=2,3,4,5
            额外伤害=2,5,8,11
            [46]
            作用半径=0,1,2,3
            [35]
            直线长度=1,2,3,4
            [40]
            直线长度=2,3,4,5
            [42]
            作用半径=1,1,1,1
            [64]
            施法距离=2,3,4,5
            额外伤害=2,4,6,8
            [75]
            作用半径=1,2,2,3
            施法距离=1,2,3,4
            [9]
            作用半径=1,2,2,3
            """);
        Settings.Load();
        var fire = new UserMagic(Spell.FireBall)
        {
            Info = new MagicInfo { Spell = Spell.FireBall, Name = "火球术", Range = 9, DelayBase = 1800 },
            Level = 1
        };
        Run("分重施法参数", () =>
        {
            var view = ((S.NewMagic)fire.GetInfo(false)).Magic;
            Check.That(view.Delay == 4250 && view.Range == 4, $"技能分重未生效，收到冷却 {view.Delay}，施法格 {view.Range}");
        });
        Run("四档取值和旧职业路径", () =>
        {
            for (byte i = 0; i < 4; i++)
            {
                fire.Level = i;
                var player = ((S.NewMagic)fire.GetInfo(false)).Magic;
                var other = ((S.NewMagic)fire.GetInfo(true)).Magic;
                Check.That(player.Delay == new[] { 5500, 4250, 3200, 2100 }[i] && player.Range == i * 2 + 2, $"第 {i} 档");
                Check.That(other.Range == 9 && other.Delay == 1800, "非玩家路径误读分重");
            }
            fire.Level = 1;
        });

        WithRuntimeConnection(connection => CheckRankCombat(world, connection, rows));
        Run("越界、非法技能、错列及重复项逐行报错", () =>
        {
            File.WriteAllText(file, """
                [31]
                额外伤害=0,1,2,10001
                冷却毫秒=0,0,0,600001
                施法距离=1,2,3,11
                作用半径=1,1,1,1
                冷却毫秒=0,1,2,600000
                冷却毫秒=0,1,2,3
                [54]
                施法距离=1,2,3,4
                [38]
                作用半径=1,2,3,4
                施法距离=0,1,2,3
                额外伤害=0,1,2
                [40]
                直线长度=2,3,4,坏
                [31]
                额外伤害=0,1,2,3
                """);
            var errors = new List<string>();
            SkillRankConfig.Load(errors.Add);
            int[] bad = [2, 3, 4, 5, 7, 8, 11, 12, 13, 15, 16];
            Check.That(errors.Count == bad.Length && errors.Select((text, i) => text.Contains($"技能分重.ini｜第 {bad[i]} 行｜")).All(ok => ok),
                string.Join("；", errors));
            Check.That(SkillRankConfig.Skills.Count == 1 && fire.GetDelay() == 1 &&
                ((S.NewMagic)fire.GetInfo(false)).Magic.Range == 9, "非法配置覆盖有效值或丢掉默认值");
        });
        Run("移走配置恢复世界库", () =>
        {
            File.Delete(file);
            SkillRankConfig.Load();
            var normal = ((S.NewMagic)fire.GetInfo(false)).Magic;
            Check.That(normal.Delay == 1800 && normal.Range == 9 && SkillRankConfig.Skills.Count == 0, "移走后仍残留");
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }

    private sealed class RankedSpellUser : PlayerObject
    {
        public readonly List<Packet> Received = [];
        public override void Enqueue(Packet packet) => Received.Add(packet);
        public override void Broadcast(Packet packet) { }
        public override void ReceiveChat(string text, ChatType type) { }
    }

    private sealed class RankTarget() : MonsterObject(new MonsterInfo { Index = 960, Name = "验收靶", Level = 1 })
    {
        public readonly List<int> Hits = [];
        public bool Friendly;
        public override int MaxHealth => 1000;
        public override bool IsAttackTarget(HumanObject attacker) => !Friendly;
        public override bool IsFriendlyTarget(HumanObject actor) => Friendly;
        public override int Attacked(HumanObject actor, int damage, DefenceType defence, bool damageWeapon)
        {
            Hits.Add(damage);
            return damage;
        }
    }

    private static void CheckRankCombat(Envir world, MirConnection connection, List<string> rows)
    {
        void Run(string name, Action check) => RecordContinuity(rows, name, check);
        var map = new Map(new MapInfo { FileName = "分重试场", Index = 996 })
        {
            Width = 26, Height = 26, Cells = new Cell[26, 26], DoorIndex = new Door[26, 26]
        };
        for (int x = 0; x < map.Width; x++)
        for (int y = 0; y < map.Height; y++)
            map.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };

        var player = new RankedSpellUser
        {
            Info = new CharacterInfo { Name = "分重验收", Level = 50, Heroes = [], AccountInfo = new AccountInfo(), GuildIndex = -1 },
            Connection = connection, CurrentMap = map, CurrentLocation = new Point(10, 10),
            AMode = AttackMode.All, HP = 100, MP = 500,
            Stats = new Stats
            {
                [Stat.HP] = 100, [Stat.MP] = 500, [Stat.MinMC] = 100, [Stat.MaxMC] = 100,
                [Stat.MinDC] = 50, [Stat.MaxDC] = 50, [Stat.MinSC] = 80, [Stat.MaxSC] = 80
            }
        };
        player.Info.Player = player;
        player.Info.Mount = new MountInfo(player);
        player.Account = player.Info.AccountInfo;
        player.Report = new Reporting(player);
        var nodes = new LinkedList<MapObject>();
        player.Node = nodes.AddLast(player);

        RankTarget Target(int x, int y)
        {
            var t = new RankTarget { CurrentMap = map, CurrentLocation = new Point(x, y), HP = 500 };
            t.Node = nodes.AddLast(t);
            map.GetCell(t.CurrentLocation).Add(t);
            return t;
        }

        UserMagic Learn(Spell spell, byte level)
        {
            var magic = new UserMagic(spell)
            {
                Info = new MagicInfo { Name = spell.ToString(), Spell = spell, Range = 9, DelayBase = 1800,
                    BaseCost = 10, Need1 = ushort.MaxValue, Need2 = ushort.MaxValue, Need3 = ushort.MaxValue },
                Level = level, CastTime = int.MinValue
            };
            player.Info.Magics.Add(magic);
            return magic;
        }

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var cast = typeof(HumanObject).GetMethod("CastMagic", flags)!;
        var settle = typeof(Map).GetMethod("CompleteMagic", flags)!;
        void At(long time)
        {
            typeof(Envir).GetProperty("Time")!.SetValue(world, time);
            player.ActionTime = player.AttackTime = player.SpellTime = 0;
            player.ActionList.Clear();
            map.ActionList.Clear();
            player.MP = 500;
        }
        void Cast(UserMagic magic, Point position, uint id = 0, bool locked = false) =>
            cast.Invoke(player, [magic, MirDirection.Right, id, position, locked, false, false]);
        void Finish(DelayedAction action) => settle.Invoke(map, [action.Params]);

        var near = Target(14, 10);
        var far = Target(15, 10);
        Run("火球目标距离、实际伤害和冷却边界", () =>
        {
            var magic = Learn(Spell.FireBall, 1);
            At(100000);
            Cast(magic, player.CurrentLocation, far.ObjectID);
            Check.That(player.MP == 500 && magic.CastTime == int.MinValue && player.ActionList.Count == 0, "超距单体被放行");
            Cast(magic, near.CurrentLocation, near.ObjectID);
            Check.That(player.MP == 490 && magic.CastTime == 100000 && (int)player.ActionList.Single().Params[1] == 104,
                $"四格火球应为 104，剩蓝 {player.MP}，冷却起点 {magic.CastTime}");
            At(104249);
            Cast(magic, near.CurrentLocation, near.ObjectID);
            Check.That(player.MP == 500 && player.ActionList.Count == 0, "还差 1 毫秒被放行");
            At(104250);
            Cast(magic, near.CurrentLocation, near.ObjectID);
            Check.That(player.MP == 490 && player.ActionList.Count == 1, "到点未放行");
            GomMovePet.SetSkillDec(player, magic, "=", 2);
            Check.That(magic.GetDelay() == 2250 && player.Received.OfType<S.MagicDelay>().Last().Delay == 2250, "减冷却未与客户端同步");
        });
        Run("爆裂火焰按出手时的等级命中方形边角", () =>
        {
            At(110000);
            var magic = Learn(Spell.FireBang, 2);
            Cast(magic, new Point(0, 10));
            Cast(magic, player.CurrentLocation, far.ObjectID, true);
            Check.That(player.MP == 500 && map.ActionList.Count == 0 && magic.CastTime == int.MinValue, "越界落点或锁定目标被放行");
            var edge = Target(12, 8);
            var outside = Target(13, 8);
            Cast(magic, player.CurrentLocation);
            var action = map.ActionList.Single();
            magic.Level = 3;
            Finish(action);
            Check.That(edge.Hits.SequenceEqual([108]) && outside.Hits.Count == 0, "施放后升重改变了伤害或范围");
        });
        Run("冰咆哮四档半径与零坐标", () =>
        {
            var magic = Learn(Spell.IceStorm, 0);
            var targets = Enumerable.Range(0, 5).Select(i => Target(i, i)).ToArray();
            var saved = player.CurrentLocation;
            player.CurrentLocation = new Point(1, 2);
            try
            {
                for (byte level = 0; level < 4; level++)
                {
                    At(120000 + level * 5000);
                    magic.Level = level;
                    foreach (var t in targets) t.Hits.Clear();
                    Cast(magic, Point.Empty);
                    Finish(map.ActionList.Single());
                    for (int i = 0; i < targets.Length; i++)
                        Check.That(targets[i].Hits.Count == (i <= level ? 1 : 0), $"冰咆哮 {level} 重，坐标 {i},{i} 命中数不符");
                }
            }
            finally { player.CurrentLocation = saved; }
        });
        Run("烈火的十秒蓄力和出刀后冷却分开", () =>
        {
            var skill = Learn(Spell.FlamingSword, 1);
            At(150000);
            player.SpellToggle(skill.Spell, SpellToggleState.True);
            Check.That(player.FlamingSword && player.FlamingSwordTime == 160000 && player.MP == 490 &&
                player.Received.OfType<S.MagicCast>().Any(p => p.Spell == skill.Spell), "开启或冷却提示不对");
            Target(10, 11);
            player.Attack(MirDirection.Down, skill.Spell);
            Check.That(!player.FlamingSword && (int)player.ActionList.Single(x => x.Type == DelayedType.Damage).Params[1] == 55,
                "烈火出刀伤害不符");
            At(154499);
            player.SpellToggle(skill.Spell, SpellToggleState.True);
            Check.That(!player.FlamingSword && player.MP == 500, "烈火冷却没到又扣蓝");
            At(154500);
            player.SpellToggle(skill.Spell, SpellToggleState.True);
            Check.That(player.FlamingSword && player.MP == 490, "烈火出刀后仍固定等十秒");
            player.FlamingSword = false;
        });
        Run("灵魂火符超距不消耗，边界用一张", () =>
        {
            At(170000);
            var skill = Learn(Spell.SoulFireBall, 2);
            var charm = new UserItem(new ItemInfo { Type = ItemType.Amulet, Shape = 0, StackSize = 100 }) { Count = 2, UniqueID = 960 };
            player.Info.Equipment[(int)EquipmentSlot.Amulet] = charm;
            Cast(skill, player.CurrentLocation, far.ObjectID);
            Check.That(charm.Count == 2 && player.MP == 500 && skill.CastTime == int.MinValue, "超距扣符、扣蓝或进入冷却");
            Cast(skill, near.CurrentLocation, near.ObjectID);
            Check.That(charm.Count == 1 && player.MP == 490 && (int)player.ActionList.Single().Params[1] == 86, "命中扣符或加伤不符");
        });
        Run("疾光电影按四格结算，地狱火按三格推进", () =>
        {
            At(180000);
            var beam = Learn(Spell.Lightning, 2);
            near.Hits.Clear();
            far.Hits.Clear();
            Cast(beam, player.CurrentLocation);
            Finish(map.ActionList.Single());
            Check.That(near.Hits.SequenceEqual([100]) && far.Hits.Count == 0, "直线多打或少打了一格");
            At(190000);
            var fireLine = Learn(Spell.HellFire, 2);
            var third = Target(13, 10);
            near.Hits.Clear();
            Cast(fireLine, player.CurrentLocation);
            for (int i = 0; i < 3; i++)
            {
                var next = map.ActionList.Single();
                map.ActionList.Clear();
                Finish(next);
            }
            Check.That(third.Hits.SequenceEqual([100]) && near.Hits.Count == 0 && map.ActionList.Count == 0, "地狱火长度错误");
        });
        Run("群体治疗只治疗范围内的友方", () =>
        {
            At(200000);
            var heal = Learn(Spell.MassHealing, 3);
            var edge = Target(13, 13);
            var outside = Target(14, 14);
            var enemy = Target(12, 12);
            edge.Friendly = outside.Friendly = true;
            Cast(heal, player.CurrentLocation);
            Finish(map.ActionList.Single());
            Check.That(edge.HealAmount == 80 && outside.HealAmount == 0 && enemy.HealAmount == 0, "群疗半径或阵营判定错误");
        });
        Run("狮子吼和地狱雷光范围分别在施法时取值", () =>
        {
            At(210000);
            var roar = Learn(Spell.LionRoar, 3);
            Cast(roar, player.CurrentLocation);
            Check.That((int)map.ActionList.Single().Params[3] == 3, "狮子吼未取半径");
            At(220000);
            var storm = Learn(Spell.ThunderStorm, 2);
            var inside = Target(9, 9);
            var outside = Target(8, 8);
            Cast(storm, player.CurrentLocation);
            Finish(map.ActionList.Single());
            Check.That(inside.Hits.Count == 1 && outside.Hits.Count == 0, "地狱雷光仍沿用旧范围");
        });
        Run("大火球、雷电、寒冰掌只加当前重数一次", () =>
        {
            long time = 230000;
            foreach (var spell in new[] { Spell.GreatFireBall, Spell.ThunderBolt, Spell.FrostCrunch })
            {
                At(time += 5000);
                Cast(Learn(spell, 2), near.CurrentLocation, near.ObjectID);
                Check.That((int)player.ActionList.Single().Params[1] == 103, $"{spell} 二重伤害不符");
            }
        });
        Run("火龙气焰的近身伤害和外圈", () =>
        {
            At(250000);
            var edge = Target(9, 11);
            var outside = Target(8, 12);
            Cast(Learn(Spell.FlameField, 1), player.CurrentLocation);
            Finish(map.ActionList.Single());
            Check.That(edge.Hits.SequenceEqual([102]) && outside.Hits.Count == 0, "火龙气焰伤害或范围错误");
        });
        Run("正面攻杀、刺杀第二格和两种弯刀的侧面", () =>
        {
            var second = Target(10, 12);
            var side = Target(11, 11);
            var back = Target(10, 9);
            int Strike(long time, Spell spell)
            {
                At(time);
                Learn(spell, 2);
                player.Slaying = spell == Spell.Slaying;
                player.Attack(MirDirection.Down, spell);
                return (int)player.ActionList.Single(x => x.Type == DelayedType.Damage).Params[1];
            }
            Check.That(Strike(260000, Spell.Thrusting) == 50 && second.Hits.SequenceEqual([59]), "刺杀应只加第二格");
            Check.That(Strike(270000, Spell.HalfMoon) == 50 && side.Hits.SequenceEqual([53]) && back.Hits.Count == 0,
                "半月应只加侧面，身后不受击");
            Check.That(Strike(280000, Spell.CrossHalfMoon) == 50 && side.Hits.SequenceEqual([53, 62]) && back.Hits.SequenceEqual([62]),
                "圆月侧面或身后伤害错误");
            Check.That(Strike(290000, Spell.Slaying) == 53, "攻杀正面加伤错误");
        });
    }
}
