using System.Drawing;
using Server.MirDatabase;
using Server.MirEnvir;
using S = ServerPackets;

namespace Regression;

internal class GuardPlayerProfile : FixtureProfile
{
    public override string Name => "qa-guard-player";
    public override void Config()
    {
        File.WriteAllText("Configs/MonsterRarity.ini", "[General]\nEnabled=False\n");
        // 玩家暴击封顶 18。仅此角色样例用 6 倍，确保第一次击杀能核对暴击包。
        if (Name == "qa-guard-player")
            File.AppendAllText("Configs/Setup.ini", "\n[Items]\nCriticalRateWeight=6\n");
    }
    public override void World(Envir world)
    {
        var target = world.MonsterInfoList.Single(m => m.Index == 1);
        target.Level = 10;
        target.Experience = 100;
        var sword = world.ItemInfoList.Single(i => i.Index == Fixture.Sword);
        sword.NeedIdentify = false;
        sword.Stats[Stat.MinDC] = sword.Stats[Stat.MaxDC] = 25;
        sword.Stats[Stat.Accuracy] = 100;
        if (Name == "qa-guard-player")
        {
            sword.Stats[Stat.CriticalRate] = 100;
            sword.Stats[Stat.CriticalDamage] = 5;
        }
        var role = Role(world, 1, true, 10);
        role.Equipment[(int)EquipmentSlot.Weapon] = world.CreateFreshItem(sword);
    }
}

internal class GuardHealthProfile : GuardPlayerProfile
{
    public override string Name => "qa-guard-health";
    public const int Life = 97;
    public override void World(Envir world)
    {
        base.World(world);
        var target = world.MonsterInfoList.Single(m => m.Index == 1);
        target.Stats[Stat.HP] = Life;
        target.Stats[Stat.MinAC] = target.Stats[Stat.MaxAC] = 0;
        target.Stats[Stat.Agility] = 0;
        target.ViewRange = 1;
        foreach (var (name, ai) in new[] { ("QaWatch", 6), ("QaArcher", 113), ("QaKeeper", 58) })
        {
            var guard = new MonsterInfo
            {
                Index = ++world.MonsterIndex, Name = name, AI = (byte)ai,
                Level = 10, ViewRange = 12, AttackSpeed = 1500, MoveSpeed = ushort.MaxValue
            };
            guard.Stats[Stat.HP] = 100;
            guard.Stats[Stat.MinDC] = guard.Stats[Stat.MaxDC] = 8;
            guard.Stats[Stat.Accuracy] = 100;
            // 守卫对怪走怪物结算。普通组固定高暴击属性，变异组关闭，分开验证血量上限。
            guard.Stats[Stat.CriticalRate] = this is UncommonGuardHealthProfile ? 0 : 100;
            guard.Stats[Stat.CriticalDamage] = 5;
            world.MonsterInfoList.Add(guard);
        }
    }
}

internal sealed class UncommonGuardHealthProfile : GuardHealthProfile
{
    public override string Name => "qa-guard-uncommon";
    public override void Config() => File.WriteAllText("Configs/MonsterRarity.ini",
        "[General]\nEnabled=True\nUncommonChancePercent=100\nRareChancePercent=0\nEliteChancePercent=0\n[Uncommon]\nHpMultiplier=1.25\n");
}

internal static partial class Scenarios
{
    [Scenario(1425, "守卫攻击的掉血数字和玩家战斗显示")]
    public static async Task<string> GuardHealthDisplay(string root, string evidence, CancellationToken token)
    {
        var hits = new List<string>();
        await using (var ordinary = new Lab(root, Path.Combine(evidence, "玩家打怪")))
        {
            await ordinary.Start(Lab.FirstPort, token, "qa-guard-player");
            using var player = await Join(1, Lab.FirstPort, false, token);
            await DefeatFixtureChicken(player, token);
            var shown = await player.Expect<S.DamageIndicator>(token,
                p => p.ObjectID != player.ObjectId && p.Type == DamageType.Hit && p.Damage < 0);
            await player.Expect<S.DamageIndicator>(token, p => p.ObjectID == shown.ObjectID && p.Type == DamageType.Critical);
            Check.That(shown.Number == CombatNumber.Critical, "暴击伤害应带暴击数字样式");
            Check.That(shown.Damage < -1, "玩家致命一击未显示打出的数字 " + shown.Damage);
            var exp = await player.Expect<S.GainExperience>(token);
            await player.Expect<S.ObjectItem>(token, p => p.Name == "验收药水");
            Check.That(exp.Amount > 0, "玩家击杀没有获得经验");
            hits.Add($"玩家暴击打 1 点血的怪 {shown.Damage}，经验 {exp.Amount}，药水正常掉落");
        }

        var errors = new List<string>();
        foreach (var (name, wounded, uncommon) in new[]
        {
            ("QaWatch", false, false), ("QaArcher", false, false), ("QaKeeper", false, false),
            ("QaWatch", true, false), ("QaWatch", false, true), ("QaWatch", true, true)
        })
        {
            string label = name + (uncommon ? "变异" : "普通") + (wounded ? "残血" : "满血");
            await using var lab = new Lab(root, Path.Combine(evidence, label));
            await lab.Start(Lab.FirstPort, token, uncommon ? "qa-guard-uncommon" : "qa-guard-health");
            using var actor = await Join(1, Lab.FirstPort, false, token);
            await Place(actor, 19, 15, token);
            await actor.Until(() => actor.Monsters.Values.Any(m => m.Name == "验收鸡" && !m.Dead), token);
            uint id = actor.Monsters.Values.Single(m => m.Name == "验收鸡" && !m.Dead).ObjectID;
            var type = uncommon ? MonsterType.Uncommon : MonsterType.Normal;
            Check.That(actor.Monsters[id].Rarity == type, "目标品级与设定不符");
            int full = type == MonsterType.Uncommon ? 121 : GuardHealthProfile.Life; // 97 × 1.25，按变异配置取整
            int left = full;
            if (wounded)
            {
                Point target = actor.Monsters[id].Location;
                await Place(actor, target.X - 1, target.Y, token);
                await actor.Until(() => actor.Monsters.ContainsKey(id), token);
                await Swing(actor, Functions.DirectionFromPoint(actor.Location, actor.Monsters[id].Location), token);
                var first = await actor.Expect<S.DamageIndicator>(token, p => p.ObjectID == id && p.Damage < 0);
                left += first.Damage;
                Check.That(left > 0 && left < full, "玩家第一击后的血量不符");
                await Place(actor, 19, 15, token);
                await actor.Until(() => actor.Monsters.ContainsKey(id), token);
            }
            await actor.Chat("@MOB " + name, token);
            var guard = await actor.Expect<S.ObjectMonster>(token, p => p.Name == name);
            await actor.Expect<S.ObjectStruck>(token, p => p.ObjectID == id && p.AttackerID == guard.ObjectID);
            var hit = await actor.Expect<S.DamageIndicator>(token, p => p.ObjectID == id && p.Type == DamageType.Hit && p.Damage < 0);
            await actor.Expect<S.ObjectDied>(token, p => p.ObjectID == id);
            // 若在两击之间自然回血，把同一目标的回血包也计入。
            while (actor.HasBuffered<S.DamageIndicator>(p => p.ObjectID == id && p.Damage > 0))
            {
                var healed = await actor.Expect<S.DamageIndicator>(token, p => p.ObjectID == id && p.Damage > 0);
                left = Math.Min(full, left + healed.Damage);
            }
            await actor.Ping(token);
            Check.That(!actor.HasBuffered<S.GainExperience>(_ => true) && actor.Drops.Count == 0,
                "守卫击杀的经验或掉落归属变化");
            if (wounded) Check.That(left < full, "守卫攻击前应仍是残血");
            Check.That(!actor.HasBuffered<S.DamageIndicator>(p => p.ObjectID == id && p.Damage < 0), "同一击多次飘字");
            if (hit.Damage != -left) errors.Add($"{label} 血量 {left}，显示 {hit.Damage}");
            hits.Add(label + " " + hit.Damage);
        }
        Check.That(errors.Count == 0, string.Join("；", errors));
        return string.Join("，", hits);
    }
}
