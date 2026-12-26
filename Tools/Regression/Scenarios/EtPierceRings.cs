using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(227, "ET 穿透护身和复活戒指分开判定")]
    public static async Task<string> EtPierceRings(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "ET特戒"));
        await lab.Start(port, token, "et-pierce-rings");
        ulong weapon;
        using (var a = await Join(1, port, true, token))
        using (var b = await Join(2, port, true, token))
        {
            weapon = await Equip(a, Fixture.Sword, EquipmentSlot.Weapon);
            var (ring, hp, mp) = await Ready(a, b);
            await Page(a, "@Attack", "ATK:0:0");
            await Hit(a, b, 30);
            await b.Expect<S.HealthChanged>(token, p => p.HP == hp && p.MP == mp - 30);
            await Page(a, "@Pierce", "PIERCE:100:0");
            await Hit(a, b, 30);
            await b.Expect<S.HealthChanged>(token, p => p.HP == hp - 30 && p.MP == mp - 30);
            await Page(a, "@Last", "LAST:100:100");
            await Hit(a, b, 5000);
            await b.Expect<S.Death>(token);
            await b.Ping(token);
            Check.That(!b.HasBuffered<S.DuraChanged>(p => p.UniqueID == ring && p.CurrentDura <= 4000),
                "被阻止后还扣了复活戒指的复活持久");
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var again = await Join(1, port, false, token);
        using var fresh = await Join(3, port, true, token);
        Check.That(again.InitialEquipment[(int)EquipmentSlot.Weapon]?.UniqueID == weapon, "重登武器编号变化");
        var (revival, full, mana) = await Ready(again, fresh);
        await Page(again, "@Read", "READ:100:0");
        await Hit(again, fresh, 5000);
        await fresh.Expect<S.DuraChanged>(token, p => p.UniqueID == revival && p.CurrentDura is > 3500 and <= 4000);
        await fresh.Ping(token);
        Check.That(!fresh.HasBuffered<S.Death>(_ => true) && fresh.Health == full, $"普通复活未恢复满血 {fresh.Health}/{full}");
        await Page(fresh, "@Drain", "DRAIN");
        await fresh.Expect<S.HealthChanged>(token, p => p.HP == full && p.MP == 0);
        Check.That(!fresh.HasBuffered<S.HealthChanged>(p => p.HP == full && p.MP > mana) &&
            !fresh.HasBuffered<S.Death>(_ => true), "超限百分比增减生效");
        await Page(fresh, "@Restore", "RESTORE");
        await fresh.Expect<S.HealthChanged>(token, p => p.HP == full && p.MP == mana);
        return "同一攻击者先扣蓝 30，再穿过护身扣血 30。致死阻止复活不花复活持久，重启原武器保留穿护身，限时阻复活清除，新角色正常扣复活持久并回满血";

        async Task<(ulong, int, int)> Ready(Bot actor, Bot victim)
        {
            await Equip(victim, 51, EquipmentSlot.RingL);
            ulong revival = await Equip(victim, 52, EquipmentSlot.RingR);
            foreach (var bot in new[] { actor, victim })
            {
                await bot.Chat("@GAMEMASTER", token);
                await bot.Expect<S.Chat>(token, p => p.Message is "Normal Mode." or "普通模式。");
            }
            await Place(actor, 19, 18, token);
            await Place(victim, 20, 18, token);
            await actor.Send(new C.ChangeAMode { Mode = AttackMode.All }, token);
            await actor.Expect<S.ChangeAMode>(token, p => p.Mode == AttackMode.All);
            await Page(victim, "@Defend", "DEF:0:0");
            var value = await victim.Expect<S.HealthChanged>(token, p => p.HP > 1000 && p.MP > 1000);
            return (revival, value.HP, value.MP);
        }

        async Task<ulong> Equip(Bot bot, int index, EquipmentSlot slot)
        {
            ulong id = bot.Bag.Values.Single(x => x.ItemIndex == index).UniqueID;
            await bot.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)slot, UniqueID = id }, token);
            await bot.Expect<S.EquipItem>(token, p => p.UniqueID == id && p.Success);
            return id;
        }

        async Task Page(Bot bot, string key, string expected)
        {
            await bot.Select(await OpenGuide(bot, token), key, token);
            var response = await bot.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-RING:", StringComparison.Ordinal));
            Check.That(response.Message == "QA-RING:" + expected, $"{bot.Name} {key} 应为 {expected}，实际 {response.Message}");
            await Task.Delay(210, token);
        }

        async Task Hit(Bot actor, Bot victim, int amount)
        {
            await Task.Delay(1370, token);
            await Swing(actor, MirDirection.Right, token);
            await victim.Expect<S.ObjectAttack>(token, p => p.ObjectID == actor.ObjectId);
            await victim.Expect<S.Struck>(token, p => p.AttackerID == actor.ObjectId);
            foreach (var bot in new[] { actor, victim })
            {
                var hit = await bot.Expect<S.DamageIndicator>(token, p => p.ObjectID == victim.ObjectId &&
                    p.Type == DamageType.Hit && p.Damage <= 0);
                Check.That(hit.Damage == -amount, $"{bot.Name} 预期 {-amount}，实际 {hit.Damage}");
            }
        }
    }
}