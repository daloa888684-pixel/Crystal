using System.Drawing;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1494, "道士用符、骷髅召回和耗蓝")]
    public static Task<string> TaoistCastFeedback(string root, string evidence, CancellationToken token) =>
        FeedbackReport(root, evidence, token, nameof(TaoistCastFeedback), 12);

    internal static void RulesTaoistCastFeedback(Envir world, string report) => CheckFeedback(world, report, (p, sent, rows) =>
    {
        var map = p.CurrentMap;
        var template = new MonsterInfo { Index = 8401, Name = "验收护卫", AI = 0, Level = 12 };
        var other = new MonsterInfo { Index = 8402, Name = "验收普通怪", AI = 0, Level = 12 };
        world.MonsterInfoList.AddRange([template, other]);
        Settings.SkeletonName = "QaSummon";
        File.WriteAllText(Path.Combine(report, "GmDatabaseNameAliases.json"),
            """{"Monsters":[{"Index":8401,"OriginalName":"QaSummon","CurrentName":"验收护卫"}]}""");
        typeof(Envir).Assembly.GetType("Server.MirEnvir.GmDatabaseNameAliases")!
            .GetMethod("Load", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [report]);
        Check.That(world.GetMonsterInfo(Settings.SkeletonName) == template, "原名配置没有读到");

        MonsterObject Monster(MonsterInfo info, int x)
        {
            var m = MonsterObject.GetMonster(info);
            m.CurrentMap = map;
            m.CurrentLocation = new Point(x, 11);
            m.Stats[Stat.HP] = m.HP = 1000;
            m.Node = p.Node.List!.AddLast(m);
            map.AddObject(m);
            return m;
        }
        var target = Monster(other, 10);
        var guard = Monster(template, 9);
        guard.Master = p;
        var pet = Monster(other, 8);
        pet.Master = p;
        var second = Monster(other, 7);
        second.Master = p;
        const int slot = (int)EquipmentSlot.Amulet;
        var charm = new UserItem(new ItemInfo { Type = ItemType.Amulet, StackSize = 100 }) { Count = 5, UniqueID = 76 };
        void Run(string label, Action check) => RecordContinuity(rows, label, () =>
        {
            p.MP = 100;
            p.ActionTime = p.AttackTime = p.SpellTime = 0;
            p.Info.Magics.Clear();
            p.ActionList.Clear();
            guard.ActionList.Clear();
            guard.Dead = false;
            map.ActionList.Clear();
            p.Pets.Clear();
            map.Info.NoPets = false;
            Settings.SkeletonName = "QaSummon";
            charm.Count = 5;
            charm.Info.Shape = 0;
            p.Info.Equipment[slot] = charm;
            check();
        });
        UserMagic Cast(Spell skill)
        {
            var magic = new UserMagic(skill)
            {
                Info = new MagicInfo { Spell = skill, BaseCost = 4, Range = 9, DelayBase = 3000, Need1 = ushort.MaxValue }
            };
            p.Info.Magics.Add(magic);
            p.BeginMagic(skill, MirDirection.Up, target.ObjectID, target.CurrentLocation, false);
            return magic;
        }
        void Refused(Spell skill, string reason)
        {
            int before = sent.Count();
            var magic = Cast(skill);
            var hints = sent.Skip(before).OfType<S.Chat>().Select(m => m.Message).ToList();
            Check.That(p.MP == 100 && p.SpellTime == 0 && p.ActionTime == 0 && p.AttackTime == 0 && magic.CastTime == 0 &&
                charm.Count == 5 && p.ActionList.Count == 0 && map.ActionList.Count == 0 && guard.ActionList.Count == 0 &&
                hints.Count == 1 && hints[0].Contains(reason) && !sent.Skip(before).OfType<S.Magic>().Any(),
                $"剩蓝 {p.MP}，冷却 {magic.CastTime}，提示 {string.Join("、", hints)}");
        }
        const Spell fire = Spell.SoulFireBall, summon = Spell.SummonSkeleton;
        Run("火符缺符", () => { p.Info.Equipment[slot] = null; Refused(fire, "护身符"); });
        Run("火符不能拿毒药代替", () => { charm.Info.Shape = 1; Refused(fire, "护身符"); });
        Run("正常火符", () =>
        {
            var magic = Cast(fire);
            Check.That(p.MP == 96 && charm.Count == 4 && p.ActionList.Count == 1 &&
                p.ActionList[0].Params.Contains(target) && magic.CastTime == world.Time, "火符消耗或目标不对");
        });
        Run("召唤缺符", () => { p.Info.Equipment[slot] = null; Refused(summon, "护身符"); });
        Run("地图禁止", () => { map.Info.NoPets = true; Refused(summon, GameLanguage.ServerTextMap.GetLocalization(ServerTextKeys.CannotSummonPetsOnMap)); });
        Run("找不到召唤怪", () => { Settings.SkeletonName = "QaMissing"; Refused(summon, "骷髅"); });
        Run("数量已满", () => { p.Pets.AddRange([pet, second]); Refused(summon, "上限"); });
        void Created()
        {
            Cast(summon);
            Check.That(p.MP == 96 && charm.Count == 4 && map.ActionList.Count == 1 &&
                map.ActionList[0].Params.OfType<MonsterObject>().Single().Info == template && guard.ActionList.Count == 0, "新召唤不对");
        }
        Run("按原名新召唤", Created);
        Run("阵亡骷髅不召回", () => { guard.Dead = true; p.Pets.Add(guard); Created(); });
        void Recall()
        {
            p.Pets.Add(guard);
            Cast(summon);
            Check.That(p.MP == 96 && charm.Count == 5 && map.ActionList.Count == 0 && guard.ActionList.Count == 1 &&
                guard.ActionList[0].Type == DelayedType.Recall && guard.ActionList[0].Time == world.Time + 500,
                $"新召唤 {map.ActionList.Count}，召回 {guard.ActionList.Count}，符 {charm.Count}");
        }
        Run("原名召回同一只", Recall);
        Run("已有两只仍能召回", () => { p.Pets.Add(pet); p.Info.Equipment[slot] = null; Recall(); });
        Run("现名召回同一只", () => { Settings.SkeletonName = template.Name; Recall(); });
    });
}
