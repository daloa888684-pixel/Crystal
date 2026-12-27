// SPDX-License-Identifier: GPL-3.0-only
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace StatTool.Tests;

/// <summary>拿一眼能算出来的数去核对空地里打出来的结果，看时间、命中、防御、回血接得对不对。</summary>
public static class Fights
{
    public static int Run(string server)
    {
        int bad = 0, good = 0;
        void Near(double got, double want, double slack, string what) { if (Math.Abs(got - want) <= slack) good++; else { bad++; Console.WriteLine($"不对：{what} 应该是 {want}，打出来 {got}"); } }
        EngineHost.Start(server);

        Arena.Fighter Bare(MirClass job, ushort level, int attack, int accuracy)
        {
            var fighter = new Arena.Fighter(job, level);
            fighter.Refresh();
            fighter.Stats[Stat.MinDC] = fighter.Stats[Stat.MaxDC] = fighter.Stats[Stat.MinMC] = fighter.Stats[Stat.MaxMC] = attack;
            fighter.Stats[Stat.Accuracy] = accuracy;
            return fighter;
        }
        MonsterInfo Dummy(int health, int armour, int agility, int attack = 0)
        {
            var monster = new MonsterInfo { Index = 900, Name = "木人", Level = 10, Experience = 100, AttackSpeed = 2500 };
            monster.Stats[Stat.HP] = health;
            monster.Stats[Stat.MinAC] = monster.Stats[Stat.MaxAC] = monster.Stats[Stat.MinMAC] = monster.Stats[Stat.MaxMAC] = armour;
            monster.Stats[Stat.Agility] = agility;
            monster.Stats[Stat.MinDC] = monster.Stats[Stat.MaxDC] = attack;
            return monster;
        }
        bool Swing(Arena.Fighter f, Server.MirObjects.MonsterObject m) { f.Attack(MirDirection.Up, Spell.None); return true; }

        var hit = Arena.Hit(Bare(MirClass.Warrior, 10, 50, 10), Dummy(1000, 20, 0), Swing, 50);
        Near(hit.Damage, 30, 0, "攻击 50 打防御 20");
        Near(hit.Hit, 1, 0, "敏捷 0 必中");
        Near(hit.Seconds, 1.26, 0.001, "10 级不加攻速，隔 1400 - 14×10 毫秒出一刀");
        Near(hit.Health, 1000, 0, "木人的血");
        Near(hit.Heal, 2.3, 0.01, "每 10 秒回 2.2% 加 1");
        Near(hit.Hits, 37, 0, "1000 血，每刀净掉 30 - 2.3×1.26");
        Near(Arena.Hit(Bare(MirClass.Warrior, 10, 50, 4), Dummy(1000, 20, 9), Swing, 6000).Hit, 0.5, 0.03, "准确 4 打敏捷 9，十次中五次");
        Near(Arena.Hit(Bare(MirClass.Warrior, 10, 50, 10), Dummy(1000, 50, 0), Swing, 50).Damage, 0, 0, "防御和攻击一样高就掉不了血");
        if (!double.IsInfinity(Arena.Hit(Bare(MirClass.Warrior, 10, 50, 10), Dummy(1000, 50, 0), Swing, 50).Hits)) { bad++; Console.WriteLine("不对：掉不了血要算打不死"); }

        // 法术：伤害拿引擎自己的 UserMagic.GetDamage 对
        var wizard = Bare(MirClass.Wizard, 30, 40, 5);
        var fire = new UserMagic(Spell.FireBall) { Level = 3 };
        (fire.Info.PowerBonus, fire.Info.MPowerBonus) = (0, 0);
        wizard.Info.Magics.Add(fire);
        var style = Outfit.Styles(wizard).First(s => s.Name.Contains(Names.Magic(fire.Info)));
        var burn = Arena.Hit(wizard, Dummy(5000, 10, 0), style.Use, 60, style.Steps);
        Near(burn.Damage, fire.GetDamage(40) - 10, fire.GetDamage(40) * 0.03, "火球术 3 级，魔法 40 打魔御 10");
        Near(burn.Seconds, 1.8, 0.05, "放法术隔 1.8 秒");

        var fighter = Bare(MirClass.Warrior, 10, 1, 1);
        (fighter.Stats[Stat.MinAC], fighter.Stats[Stat.MaxAC], fighter.Stats[Stat.Agility]) = (5, 5, 0);
        var taken = Arena.Struck(fighter, Dummy(1000, 0, 0, 25), 40);
        Near(taken.Damage, 20, 0, "怪攻击 25 打人防御 5");
        Near(taken.Seconds, 2.5, 0.05, "怪隔 2.5 秒打一下");
        Near(taken.Health, fighter.RealHealth, 0, "人的血按真的算");

        Near(Arena.Experience(fighter, Dummy(1, 0, 0)), 100, 0, "同级的怪给足经验");
        Near(Arena.Experience(Bare(MirClass.Warrior, 30, 1, 1), Dummy(1, 0, 0)), Bare(MirClass.Warrior, 30, 1, 1).ReduceExp(100, 10), 0, "高 20 级少给，按引擎的减法");

        // 穿衣服
        var stock = Stock.Read(server);
        var gear = Envir.Main.ItemInfoList.Where(i => Outfit.IsGear(i.Type) && stock.PerDay.ContainsKey(i)).ToList();
        string Weapon(ushort level) => Outfit.Dress(MirClass.Warrior, level, gear).Info.Equipment[(int)EquipmentSlot.Weapon]?.Info.Name ?? "空手";
        foreach (var (level, want) in new[] { ((ushort)1, "练习木剑"), ((ushort)9, "练习木剑"), ((ushort)10, "青石剑"), ((ushort)24, "寒铁剑"), ((ushort)30, "神威剑") })
            if (Weapon(level) == want) good++; else { bad++; Console.WriteLine($"不对：{level} 级应该拿 {want}，拿了 {Weapon(level)}"); }
        if (stock.IsCommon(Envir.Main.ItemInfoList.First(i => i.Name == "山里的盾"))) good++; else { bad++; Console.WriteLine("不对：带文件夹的爆率文件要读得到"); }
        Console.WriteLine($"引擎对打核对 {good} 项都对");
        return bad == 0 ? 0 : 1;
    }
}
