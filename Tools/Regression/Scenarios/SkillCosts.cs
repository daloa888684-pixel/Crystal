using System.Drawing;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1305, "状态续上、技能冷却和耗蓝")]
    public static async Task<string> SkillCosts(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "状态技能规则");
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-SkillCosts");
        string[] rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        int bad = rows.Count(x => !x.StartsWith("通过 "));
        Check.That(rows.Length == 8 && bad == 0, $"{rows.Length} 项中 {bad} 项失败：{rows.FirstOrDefault(x => !x.StartsWith("通过 "))}");
        return $"{rows.Length} 项通过，核对状态掉了马上再加、流星火雨冷却、双龙斩耗蓝、群体隐身用符和复活术";
    }

    internal static void RulesSkillCosts(Envir world, string report) => WithRuntimeConnection(line => SkillCostRules(world, report, line));

    private static void SkillCostRules(Envir world, string report, MirConnection line)
    {
        var rows = new List<string>();
        void Run(string label, Action check) => RecordContinuity(rows, label, check);
        world.BuffInfoList.Clear();
        world.BuffInfoList.AddRange(BuffInfo.Load());
        Map here = new(new MapInfo { Index = 9, FileName = "验收甲" })
        {
            Width = 20, Height = 20, Cells = new Cell[20, 20], DoorIndex = new Door[20, 20]
        };
        for (int x = 0; x < 20; x++) for (int y = 0; y < 20; y++) here.Cells[x, y] = new Cell { Attribute = CellAttribute.Walk };
        int number = 700;
        PlayerObject Person(string name)
        {
            var account = new AccountInfo();
            var info = new CharacterInfo { Name = name, Index = ++number, Level = 40, AccountInfo = account, Heroes = new HeroInfo[1], GuildIndex = -1 };
            world.CharacterList.Add(info);
            var player = new PlayerObject { Account = account, Connection = line, Info = info, CurrentMap = here, CurrentLocation = new Point(10, 10) };
            player.Stats = new Stats { [Stat.HP] = 100, [Stat.MP] = 500 };
            info.Mount = new MountInfo(player);
            player.Node = new LinkedListNode<MapObject>(player);
            world.Players.Add(player);
            return player;
        }
        void At(long time) => typeof(Envir).GetProperty("Time")!.SetValue(world, time);
        const BindingFlags inner = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static MethodInfo Method(string name) => typeof(HumanObject).GetMethods(inner).First(x => x.Name == name);
        PlayerObject person = Person("验收法师");
        long now = 100000;
        At(now);

        Run("状态刚去掉马上再加", () =>
        {
            person.AddBuff(BuffType.Haste, person, 5000, new Stats { [Stat.AttackSpeed] = 2 }, false);
            person.RemoveBuff(BuffType.Haste);
            person.AddBuff(BuffType.Haste, person, 9000, new Stats { [Stat.AttackSpeed] = 4 }, false);
            Method("ProcessBuffs").Invoke(person, null);
            Check.That(person.HasBuff(BuffType.Haste, out Buff left) && left.ExpireTime > 0 && left.Stats[Stat.AttackSpeed] == 4, "新加的状态没留住");
            Check.That(person.Buffs.Count(x => x.Type == BuffType.Haste) == 1, "同一种状态有两份");
        });
        Run("叠加时间的状态不多加", () =>
        {
            var kind = world.BuffInfoList.First(x => x.StackType == BuffStackType.StackDuration && x.Type != BuffType.Skill);
            person.AddBuff(kind.Type, person, 4000, new Stats(), false);
            person.RemoveBuff(kind.Type);
            person.AddBuff(kind.Type, person, 4000, new Stats(), false);
            Check.That(person.HasBuff(kind.Type, out Buff left) && left.ExpireTime == 4000 && !left.FlagForRemoval, "时间不对");
            person.AddBuff(kind.Type, person, 4000, new Stats(), false);
            Check.That(left.ExpireTime == 8000, "正常叠加变了");
        });
        UserMagic Learn(PlayerObject who, Spell spell, byte cost, uint delay)
        {
            var magic = new UserMagic(spell) { Info = new MagicInfo { Spell = spell, BaseCost = cost, DelayBase = delay, Range = 0, Need1 = ushort.MaxValue } };
            who.Info.Magics.Add(magic);
            return magic;
        }
        Run("流星火雨记冷却", () =>
        {
            var magic = Learn(person, Spell.MeteorShower, 10, 60000);
            var target = MonsterObject.GetMonster(new MonsterInfo { Index = 801, Name = "QaTarget", AI = 0, Level = 1 });
            target.CurrentMap = here;
            target.CurrentLocation = new Point(10, 10);
            target.Node = new LinkedListNode<MapObject>(target);
            bool sent = (bool)Method("MeteorShower").Invoke(person, [target, magic])!;
            Check.That(sent, "测试条件不对，技能没放出来");
            person.ActionList.Clear();
            Invoke(person, magic, target);
            Check.That(magic.CastTime == world.Time, $"没有记下施放时间：{magic.CastTime}");
        });
        Run("双龙斩只扣一次蓝", () =>
        {
            Learn(person, Spell.TwinDrakeBlade, 20, 0);
            person.MP = 500;
            person.SpellToggle(Spell.TwinDrakeBlade, SpellToggleState.True);
            int opened = person.MP;
            Check.That(opened == 480 && person.TwinDrakeBlade, $"开启后剩 {opened}");
            At(now += 5000);
            person.ActionTime = 0; person.AttackTime = 0;
            person.Attack(MirDirection.Up, Spell.TwinDrakeBlade);
            Check.That(person.MP == opened, $"出手后剩 {person.MP}");
        });

        PlayerObject healer = Person("验收道士"), fallen = Person("验收倒地"), other = Person("验收旁人");
        Run("群体隐身用符", () =>
        {
            var magic = Learn(healer, Spell.MassHiding, 1, 0);
            int slot = (int)EquipmentSlot.Amulet;
            bool Cast()
            {
                object?[] args = [magic, healer.CurrentLocation, null];
                int before = here.ActionList.Count;
                Method("MassHiding").Invoke(healer, args);
                bool cast = args[2] is true;
                Check.That(here.ActionList.Count == before + (cast ? 1 : 0), "动作与施法结果不符");
                return cast;
            }
            var charm = new UserItem(new ItemInfo { Type = ItemType.Amulet, Shape = 1, StackSize = 100 }) { Count = 2, UniqueID = 76 };
            healer.Info.Equipment[slot] = charm;
            Check.That(!Cast() && charm.Count == 2, "符不适用时有消耗");
            charm.Info.Shape = 0;
            Check.That(Cast() && charm.Count == 1 && healer.Info.Equipment[slot] == charm, "一次施法应扣一张符");
            Check.That(Cast() && charm.Count == 0 && healer.Info.Equipment[slot] == null, "最后一张符未清空");
            Check.That(!Cast(), "空符位仍可施法");
        });

        void Begin(PlayerObject target)
        {
            var pouch = new UserItem(new ItemInfo { Type = ItemType.Amulet, Shape = 3, StackSize = 100, Durability = 1 }) { Count = 50, UniqueID = 77 };
            healer.Info.Equipment[(int)EquipmentSlot.Amulet] = pouch;
            target.Dead = true;
            var magic = new UserMagic(Spell.Reincarnation) { Info = new MagicInfo { Spell = Spell.Reincarnation, Need1 = ushort.MaxValue }, Level = 3 };
            Method("Reincarnation").Invoke(healer, [magic, target, null]);
            Check.That(healer.ReincarnationTarget == target, "没有念出来");
        }
        void Finish() => Method("CompleteMagic").Invoke(healer, [new object[] { healer.ActionList.Last(x => x.Type == DelayedType.Magic).Params[0] }]);
        Run("复活术没念完不能同意", () =>
        {
            Begin(fallen);
            Check.That(!healer.ReincarnationReady && fallen.ReincarnationHost == null, "刚开始念就能同意");
            At(now += 20000 - 5000);
            Finish();
            Check.That(healer.ReincarnationReady && fallen.ReincarnationHost == healer, "念完了却不能同意");
        });
        Run("同意的只能是被救的人", () =>
        {
            fallen.Dead = false;
            healer.ReincarnationExpireTime = 0; Method("Process").Invoke(healer, null);
            healer.ActionList.Clear();
            Begin(other);
            At(now += 15000);
            Finish();
            fallen.Dead = true;
            Check.That(fallen.ReincarnationHost == null && other.ReincarnationHost == healer, "前一个人还能用");
        });
        Run("被打断就作废", () =>
        {
            other.Dead = false; Method("Process").Invoke(healer, null);
            healer.ActionList.Clear();
            Begin(other);
            Method("BreakReincarnation").Invoke(healer, null);
            At(now += 15000);
            Finish();
            Check.That(!healer.ReincarnationReady && other.ReincarnationHost == null, "打断了还能同意");
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);

        void Invoke(PlayerObject who, UserMagic magic, MapObject target)
        {
            who.MP = 500;
            who.ActionTime = who.SpellTime = 0;
            MethodInfo cast = Method("CastMagic");
            cast.Invoke(who, [magic, MirDirection.Up, target.ObjectID, new Point(10, 10), false, false, false]);
        }
    }
}
