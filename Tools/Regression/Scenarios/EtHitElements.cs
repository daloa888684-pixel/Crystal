using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(220, "ET 增伤抵扣、物魔减伤与忽视防御")]
    public static async Task<string> EtHitElements(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET攻防元素"));
        string log = Path.Combine(evidence, "ET攻防元素", "攻防拆分.log");
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "et-hit-elements");
        using (var a = await Join(1, port, true, token, roleClass: MirClass.Wizard))
        using (var b = await Join(2, port, true, token))
        {
            await Page(a, "@Safe", "SAFE");
            await Page(a, "@Skill", "NOSKILL:101:102", "NOSPELL");
            await a.Use(a.Bag.Values.Single(i => i.ItemIndex == 33).UniqueID, token);
            await a.Expect<S.NewMagic>(token, p => p.Magic.Spell == Spell.FireBall);
            await Page(a, "@Skill", "SKILL:0:0", "SPELL");
            ulong sword = a.Bag.Values.Single(i => i.ItemIndex == Fixture.Sword).UniqueID;
            await a.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)EquipmentSlot.Weapon, UniqueID = sword }, token);
            await a.Expect<S.EquipItem>(token, p => p.UniqueID == sword && p.Success);
            await Ready(a, b);
            await Page(a, "@Actor", "ACTOR:40:40:20:20");
            await Page(b, "@Defender", "DEF:10:10:10:10");
            await Page(a, "@Check", "ATTR-YES", "DC", "MC", "SC");
            await Page(a, "@Safe", "FIELD");
            await Audit(a, b);
            await Strike(a, b, 30);
            await Strike(a, b, 30, spell: true);
            await Page(a, "@Bonus", "BONUS:80");
            await Page(b, "@Shield", "SHIELD:50:25:40");
            await Strike(a, b, 21);
            await Strike(a, b, 31, spell: true);
            await Page(b, "@Resist", "RESIST:100");
            await Strike(a, b, 15);
            await Page(a, "@Ignore", "IGNORE:100");
            await Strike(a, b, 20);
            await Strike(a, b, 30, spell: true);
            await Page(a, "@Plain", "PLAIN:0:0");
            await Page(b, "@Clear", "CLEAR:0:0:0");
            await Page(a, "@Script", "SCRIPT");
            await Page(b, "@Absorb", "ABSORB");
            await Strike(a, b, 21);
            await Strike(a, b, 43);
            await Page(a, "@Bonus", "BONUS:80");
        }

        await lab.Stop();
        File.AppendAllText(log, File.ReadAllText(Path.Combine(lab.NodeDirectory(port), "Server.MirPlayerAttr.json")) + Environment.NewLine);
        await lab.Start(port, token, "resume-node");
        using var first = await Join(1, port, false, token);
        using var other = await Join(2, port, false, token);
        await Ready(first, other);
        await Page(first, "@Totals", "SUM:60:0:0:0:0");
        await Page(other, "@Totals", "SUM:0:0:0:0:0");
        await Audit(first, other);
        await Strike(first, other, 48);
        return "物理和火球各 30，抵扣后 21 与 31，高抗性 15，忽视后 20 与 30，一次覆盖和吸收后 21 与 43，重启保留永久 60% 实得 48";

        async Task Ready(Bot one, Bot two)
        {
            foreach (var bot in new[] { one, two })
            {
                await bot.Chat("@GAMEMASTER", token);
                await bot.Expect<S.Chat>(token, p => p.Message is "Normal Mode." or "普通模式。");
            }
            await Place(one, 19, 18, token);
            await Place(two, 20, 18, token);
            await one.Send(new C.ChangeAMode { Mode = AttackMode.All }, token);
            await one.Expect<S.ChangeAMode>(token, p => p.Mode == AttackMode.All);
        }

        async Task Page(Bot bot, string page, params string[] messages)
        {
            await bot.Select(await OpenGuide(bot, token), page, token);
            foreach (string expected in messages)
            {
                var packet = await bot.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-HIT:", StringComparison.Ordinal));
                Check.That(packet.Message == "QA-HIT:" + expected, $"{bot.Name} {page} 应为 {expected}，实际 {packet.Message}");
            }
            await Task.Delay(200, token);
        }

        async Task Audit(Bot one, Bot two)
        {
            foreach (var bot in new[] { one, two })
            {
                await bot.Select(await OpenGuide(bot, token), "@Audit", token);
                var fields = await bot.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-HIT:AUDIT:", StringComparison.Ordinal));
                File.AppendAllText(log, bot.Name + " " + fields.Message + Environment.NewLine);
                Check.That(fields.Message.Contains(bot == one ? "DC=40~40," : "AC=10~10,"), $"攻防读回异常 {fields.Message}");
            }
        }

        async Task Strike(Bot attacker, Bot target, int damage, bool spell = false)
        {
            await Task.Delay(1350, token);
            if (spell)
            {
                await attacker.Send(new C.Magic { ObjectID = attacker.ObjectId, TargetID = target.ObjectId,
                    Spell = Spell.FireBall, Location = target.Location, Direction = MirDirection.Right }, token);
                await target.Expect<S.ObjectMagic>(token, p => p.ObjectID == attacker.ObjectId &&
                    p.Spell == Spell.FireBall && p.Cast && p.TargetID == target.ObjectId);
            }
            else
            {
                await Swing(attacker, MirDirection.Right, token);
                await target.Expect<S.ObjectAttack>(token, p => p.ObjectID == attacker.ObjectId);
            }
            await target.Expect<S.Struck>(token, p => p.AttackerID == attacker.ObjectId);
            var stats = await attacker.Expect<S.Chat>(token, p => p.Message.StartsWith("[新属性]", StringComparison.Ordinal));
            File.AppendAllText(log, stats.Message + Environment.NewLine);
            foreach (var bot in new[] { attacker, target })
            {
                // 自动回血和扣血共用 Hit 类别。只略过正值回血，第一条非正值必须精确相符。
                S.DamageIndicator hit;
                do
                {
                    hit = await bot.Expect<S.DamageIndicator>(token, p => p.ObjectID == target.ObjectId && p.Type == DamageType.Hit);
                    File.AppendAllText(log, $"{bot.Name} {(hit.Damage > 0 ? "回复" : "受击")} {hit.Damage}{Environment.NewLine}");
                } while (hit.Damage > 0);
                Check.That(hit.Damage == -damage, $"{bot.Name} {(spell ? "火球" : "物理")}预期 {-damage}，实际 {hit.Damage}");
            }
        }
    }
}
