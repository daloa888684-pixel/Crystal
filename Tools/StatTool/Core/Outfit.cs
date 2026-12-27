// SPDX-License-Identifier: GPL-3.0-only
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

namespace StatTool;

/// <summary>按等级和职业给人穿衣服、学技能。能不能穿、穿上加多少，都问引擎。</summary>
public static class Outfit
{
    private static readonly (EquipmentSlot Slot, ItemType Type)[] Slots =
    [
        (EquipmentSlot.Weapon, ItemType.Weapon), (EquipmentSlot.Armour, ItemType.Armour), (EquipmentSlot.Helmet, ItemType.Helmet), (EquipmentSlot.Necklace, ItemType.Necklace), (EquipmentSlot.BraceletL, ItemType.Bracelet),
        (EquipmentSlot.BraceletR, ItemType.Bracelet), (EquipmentSlot.RingL, ItemType.Ring), (EquipmentSlot.RingR, ItemType.Ring), (EquipmentSlot.Belt, ItemType.Belt), (EquipmentSlot.Boots, ItemType.Boots), (EquipmentSlot.Stone, ItemType.Stone),
    ];

    public static bool IsGear(ItemType type) => Slots.Any(s => s.Type == type);

    public static (Stat Min, Stat Max) MainStat(MirClass job) => job switch { MirClass.Wizard => (Stat.MinMC, Stat.MaxMC), MirClass.Taoist => (Stat.MinSC, Stat.MaxSC), _ => (Stat.MinDC, Stat.MaxDC) };

    /// <summary>一件装备对这个职业有多好：主攻为主，防御、血量、准确、攻速为辅。只用来挑穿哪件，不参与算伤害。</summary>
    public static double Worth(Stats stats, MirClass job)
    {
        var (min, max) = MainStat(job);
        return 2.0 * (stats[min] + stats[max]) + 0.7 * (stats[Stat.MinAC] + stats[Stat.MaxAC] + stats[Stat.MinMAC] + stats[Stat.MaxMAC]) + stats[Stat.HP] / 15.0 + stats[Stat.MP] / 60.0
            + 1.5 * stats[Stat.Accuracy] + stats[Stat.Agility] + 3.0 * (stats[Stat.AttackSpeed] + stats[Stat.Luck]) + stats[Stat.CriticalRate] + stats[Stat.HPRatePercent]
            + 0.2 * (stats[Stat.MinDC] + stats[Stat.MaxDC]) // 法师道士刚出新手村没技能，也得有把刀砍
            + 2.0 * (stats[Stat.MaxDCRatePercent] * (min == Stat.MinDC ? 1 : 0) + stats[Stat.MaxMCRatePercent] * (min == Stat.MinMC ? 1 : 0) + stats[Stat.MaxSCRatePercent] * (min == Stat.MinSC ? 1 : 0));
    }

    public static Arena.Fighter Dress(MirClass job, ushort level, IEnumerable<ItemInfo> wardrobe)
    {
        var fighter = new Arena.Fighter(job, level);
        // 技能：等级够学就算学了，练到这个等级能练到的最高级
        foreach (var info in Envir.Main.MagicInfoList)
        {
            if (JobOf(info.Spell) != job || info.Level1 > level) continue;
            var magic = new UserMagic(info.Spell);
            magic.Level = (byte)(level >= info.Level3 ? 3 : level >= info.Level2 ? 2 : 1);
            fighter.Info.Magics.Add(magic);
        }
        fighter.Refresh();

        var need = job switch { MirClass.Warrior => RequiredClass.Warrior, MirClass.Wizard => RequiredClass.Wizard, MirClass.Taoist => RequiredClass.Taoist, MirClass.Assassin => RequiredClass.Assassin, _ => RequiredClass.Archer };
        var closet = wardrobe.Where(i => !i.IsFishingRod && i.RequiredClass.HasFlag(need) && (i.RequiredType != RequiredType.Level || i.RequiredAmount <= level))
            .Select(i => (Info: i, Real: Functions.GetRealItem(i, level, job, Envir.Main.ItemInfoList)))
            .Where(p => p.Info.Type != ItemType.Weapon || IsBow(p.Real) == (job == MirClass.Archer))
            .Select(p => (p.Info, Worth: Worth(p.Real.Stats, job))).Where(p => p.Worth > 0).OrderByDescending(p => p.Worth).ThenBy(p => p.Info.Weight).GroupBy(p => p.Info.Type).ToDictionary(g => g.Key, g => g.ToList());
        // 有的装备要攻击够了才能穿，所以穿两轮
        for (int round = 0; round < 2; round++)
            foreach (var (slot, type) in Slots)
            {
                var now = fighter.Info.Equipment[(int)slot];
                double worn = now == null ? 0 : closet[type].First(p => p.Info == now.Info).Worth;
                foreach (var (info, worth) in closet.GetValueOrDefault(type) ?? [])
                {
                    if (worth <= worn) break;
                    var item = Envir.Main.CreateFreshItem(info);
                    if (!fighter.CanEquipItem(item, (int)slot)) continue;
                    fighter.Info.Equipment[(int)slot] = item;
                    fighter.Refresh();
                    break;
                }
            }
        // 道士放符要有护身符
        if (job == MirClass.Taoist && Envir.Main.ItemInfoList.Find(i => i.Type == ItemType.Amulet && i.Shape == 0) is { } amulet)
        {
            var item = Envir.Main.CreateFreshItem(amulet);
            item.Count = Math.Max((ushort)1, amulet.StackSize);
            fighter.Info.Equipment[(int)EquipmentSlot.Amulet] = item;
            fighter.Refresh();
        }
        return fighter;
    }

    private static bool IsBow(ItemInfo weapon) => weapon.Shape / Globals.ClassWeaponCount == 2;

    // 引擎的技能编号是按职业一段一段排的
    public static MirClass? JobOf(Spell spell) => (byte)spell switch { >= 1 and < 31 => MirClass.Warrior, >= 31 and < 61 => MirClass.Wizard, >= 61 and < 91 => MirClass.Taoist, >= 91 and < 121 => MirClass.Assassin, >= 121 and < 151 => MirClass.Archer, _ => null };

    /// <summary>一种打法：名字，怎么出一次手，隔几格打。</summary>
    public sealed record Style(string Name, Func<Arena.Fighter, MonsterObject, bool> Use, int Steps = 1);

    /// <summary>这个人会哪几种打单只怪的办法。</summary>
    public static List<Style> Styles(Arena.Fighter fighter)
    {
        var styles = new List<Style>();
        bool Knows(Spell spell) => fighter.Info.Magics.Any(m => m.Spell == spell);
        string Name(Spell spell) => Names.Magic(Envir.Main.MagicInfoList.First(m => m.Spell == spell));
        if (fighter.Class == MirClass.Archer)
        {
            if (fighter.Info.Equipment[(int)EquipmentSlot.Weapon] == null) { styles.Add(new Style("空手打", (f, m) => { f.Attack(MirDirection.Up, Spell.None); return true; })); return styles; }
            styles.Add(new Style("普通射箭", (f, m) =>
            {
                long before = f.AttackTime;
                f.RangeAttack(MirDirection.Up, m.CurrentLocation, m.ObjectID);
                return f.AttackTime > before;
            }, 5));
        }
        else
            styles.Add(new Style(Knows(Spell.FlamingSword) ? $"平砍，{Name(Spell.FlamingSword)}好了就放" : "平砍", (f, m) =>
            {
                f.SpellToggle(Spell.FlamingSword, SpellToggleState.True);
                f.Attack(MirDirection.Up, f.FlamingSword ? Spell.FlamingSword : f.Slaying ? Spell.Slaying : Spell.None);
                return true;
            }));
        if (Knows(Spell.DoubleSlash)) styles.Add(new Style("一直用" + Name(Spell.DoubleSlash), (f, m) => { f.Attack(MirDirection.Up, Spell.DoubleSlash); return true; }));
        Spell[] casts = [Spell.FireBall, Spell.GreatFireBall, Spell.FrostCrunch, Spell.ThunderBolt, Spell.FlameDisruptor, Spell.Vampirism, Spell.SoulFireBall, Spell.StraightShot, Spell.DoubleShot, Spell.ElementalShot];
        foreach (var spell in casts)
            if (Knows(spell)) styles.Add(new Style("一直用" + Name(spell), (f, m) =>
            {
                long before = f.SpellTime;
                f.Magic(spell, MirDirection.Up, m.ObjectID, m.CurrentLocation);
                return f.SpellTime > before;
            }, 5));
        return styles;
    }
}
