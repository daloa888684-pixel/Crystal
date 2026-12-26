using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(228, "ET 诱惑、火墙、脚本火区和蛛网分别抵抗")]
    public static async Task<string> EtFieldResists(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "ET区域抵抗"));
        await lab.Start(port, token, "et-field-resists");
        using (var a = await Join(1, port, true, token, roleClass: MirClass.Wizard))
        using (var b = await Join(2, port, true, token))
        {
            foreach (var (id, spell) in new[] { (53, Spell.FireWall), (54, Spell.ElectricShock), (55, Spell.FireBall) })
            {
                await a.Use(a.Bag.Values.Single(i => i.ItemIndex == id).UniqueID, token);
                await a.Expect<S.NewMagic>(token, p => p.Magic.Spell == spell);
                await Task.Delay(650, token);
            }
            await Ready(a, b);
            int full = b.Health, caster = a.Health;
            await Page(a, "@Zone", "ZONE");
            var zone = await b.Expect<S.ObjectSpell>(token, p => p.Spell == Spell.FireWall && p.Location == b.Location);
            await Miss(b, b.ObjectId);
            await b.Ping(token);
            Check.That(b.Health == full, "满火墙抵抗仍被脚本火焰扣血");
            await Page(b, "@Drop", "OFF:0");
            await b.Expect<S.HealthChanged>(token, p => p.HP == full - 37);
            await b.Expect<S.ObjectRemove>(token, p => p.ObjectID == zone.ObjectID);
            await a.Ping(token);
            Check.That(a.Health == caster, "火焰伤害波及施法者");
            await Page(b, "@Guard", "GUARD:100:100:100:0");

            await Cast(a, b, Spell.FireWall, 0, b.Location);
            await b.Expect<S.ObjectSpell>(token, p => p.Spell == Spell.FireWall && p.Location == b.Location);
            await Miss(b, b.ObjectId);
            await b.Ping(token);
            Check.That(b.Health == full && !b.HasBuffered<S.Struck>(p => p.AttackerID == a.ObjectId),
                "抵抗火墙期间受到法师火墙伤害");
            await Cast(a, b, Spell.FireBall, b.ObjectId, b.Location);
            await b.Expect<S.Struck>(token, p => p.AttackerID == a.ObjectId);
            await b.Expect<S.HealthChanged>(token, p => p.HP < full);
            await b.Ping(token);
            int fireBall = b.Health;
            await Page(b, "@Drop", "OFF:0");
            await b.Expect<S.Struck>(token, p => p.AttackerID == a.ObjectId);
            await b.Expect<S.HealthChanged>(token, p => p.HP < fireBall);

            await Page(a, "@Charm", "TREE");
            var tree = await a.Expect<S.ObjectMonster>(token, p => p.Name == "WardTree");
            await Cast(a, b, Spell.ElectricShock, tree.ObjectID, tree.Location);
            await Miss(a, tree.ObjectID);
            await Miss(b, tree.ObjectID);
            await a.Ping(token);
            Check.That(!a.HasBuffered<S.ObjectName>(p => p.ObjectID == tree.ObjectID && p.Name != "WardTree"),
                "抵抗诱惑后仍被改成宠物");
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var one = await Join(1, port, false, token);
        using var two = await Join(2, port, false, token);
        await Page(two, "@Read", "READ:0:0:0:0");
        await Ready(one, two);
        int shielded = two.Health;
        await Page(one, "@Web", "SPIDER");
        var spider = await two.Expect<S.ObjectMonster>(token, p => p.Name == "WardSpider" && p.AI == 85);
        await two.Expect<S.ObjectRangeAttack>(token, p => p.ObjectID == spider.ObjectID);
        await two.Expect<S.Struck>(token, p => p.AttackerID == spider.ObjectID);
        // AI 85 会在攻击间隙追击。测试 NPC 仅定身怪物，保留真实远程攻击、伤害与随机蛛网判定。
        var waiting = System.Diagnostics.Stopwatch.StartNew();
        while (waiting.Elapsed < TimeSpan.FromSeconds(24))
        {
            await Task.WhenAll(one.Ping(token), two.Ping(token));
            if (two.HasBuffered<S.DamageIndicator>(p => p.ObjectID == two.ObjectId && p.Type == DamageType.Miss)
                && one.HasBuffered<S.Poisoned>(p => p.Poison.HasFlag(PoisonType.Paralysis))
                && two.HasBuffered<S.ObjectEffect>(p => p.ObjectID == one.ObjectId && p.Effect == SpellEffect.FlamingMutantWeb)) break;
            await Task.Delay(450, token);
        }
        Check.That(!two.HasBuffered<S.ObjectWalk>(p => p.ObjectID == spider.ObjectID), "蛛网对照组怪物离开了远程测试点");
        await Miss(two, two.ObjectId);
        await one.Expect<S.Poisoned>(token, p => p.Poison.HasFlag(PoisonType.Paralysis), 24);
        await two.Expect<S.ObjectEffect>(token, p => p.ObjectID == one.ObjectId && p.Effect == SpellEffect.FlamingMutantWeb);
        await two.Ping(token);
        Check.That(two.Health < shielded && !two.HasBuffered<S.Poisoned>(p => p.Poison.HasFlag(PoisonType.Paralysis)) &&
            !two.HasBuffered<S.ObjectEffect>(p => p.ObjectID == two.ObjectId && p.Effect == SpellEffect.FlamingMutantWeb),
            "防蛛网应承受普通伤害，仅抵抗网和缠身特效");
        return "两端实测可诱惑目标拒绝收服、法师和脚本火墙免伤、撤去后伤害及火球不受影响。AI 85 蛛网只由防蛛网挡下，普通防麻痹仍被网住，抗网者照常受击";

        async Task Ready(Bot a, Bot b)
        {
            foreach (var bot in new[] { a, b })
            {
                await bot.Chat("@GAMEMASTER", token);
                await bot.Expect<S.Chat>(token, p => p.Message is "Normal Mode." or "普通模式。");
            }
            await Place(a, 19, 18, token);
            await Place(b, 21, 18, token);
            await a.Send(new C.ChangeAMode { Mode = AttackMode.All }, token);
            await a.Expect<S.ChangeAMode>(token, p => p.Mode == AttackMode.All);
            await Page(a, "@Actor", "ACT:100:0:0");
            await Page(b, "@Guard", "GUARD:100:100:100:0");
            await b.Ping(token);
            Check.That(a.Health > 4000 && b.Health > 4000, "角色尚未补满");
        }

        async Task Cast(Bot a, Bot b, Spell spell, uint target, System.Drawing.Point location)
        {
            await Task.Delay(1950, token);
            await a.Send(new C.Magic { ObjectID = a.ObjectId, TargetID = target, Spell = spell,
                Location = location, Direction = MirDirection.Right }, token);
            await b.Expect<S.ObjectMagic>(token, p => p.ObjectID == a.ObjectId && p.Spell == spell && p.Cast);
        }

        async Task Miss(Bot bot, uint target) =>
            await bot.Expect<S.DamageIndicator>(token, p => p.ObjectID == target && p.Type == DamageType.Miss, 24);

        async Task Page(Bot bot, string page, string expected)
        {
            await bot.Select(await OpenGuide(bot, token), page, token);
            var msg = await bot.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-FIELD:", StringComparison.Ordinal));
            Check.That(msg.Message == "QA-FIELD:" + expected, $"{bot.Name} {page} 应为 {expected}，实际 {msg.Message}");
            await Task.Delay(200, token);
        }
    }
}