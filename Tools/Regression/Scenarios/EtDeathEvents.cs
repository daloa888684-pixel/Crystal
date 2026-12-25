using C = ClientPackets;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(161, "ET 死亡前拦截与人物、怪物击杀回调")]
    public static async Task<string> EtDeathEvents(string root, string evidence, CancellationToken token)
    {
        await using (var lab = new Lab(root, Path.Combine(evidence, "玩家击杀")))
        {
            await lab.Start(Lab.FirstPort, token, "et-death");
            using var first = await Join(1, Lab.FirstPort, true, token);
            using var victim = await Join(2, Lab.FirstPort, true, token);

            await NormalMode(first);
            await NormalMode(victim);
            uint npc = await OpenGuide(victim, token);
            await ScriptMessage(victim, npc, "@Guard", "QA-ET-DEATH-GUARD", token);
            await victim.Expect<S.HealthChanged>(token, packet => packet.HP == 1);
            var sword = first.Bag.Values.Single(item => item.ItemIndex == Fixture.Sword);
            await first.Send(new C.EquipItem { Grid = MirGridType.Inventory, To = (int)EquipmentSlot.Weapon, UniqueID = sword.UniqueID }, token);
            await first.Expect<S.EquipItem>(token, response => response.Success && response.UniqueID == sword.UniqueID);
            await Place(first, 24, 19, token);
            await Place(victim, 25, 19, token);
            await first.Send(new C.ChangeAMode { Mode = AttackMode.All }, token);
            await first.Expect<S.ChangeAMode>(token, packet => packet.Mode == AttackMode.All);

            await AttackUntil(first, Chat(victim, "QA-ET-PRE-QaRole001"));
            await victim.Expect<S.HealthChanged>(token, packet => packet.HP == 1);
            Check.That(!victim.HasBuffered<S.Death>(_ => true) &&
                !victim.HasBuffered<S.Chat>(packet => packet.Message.StartsWith("QA-ET-DEAD-", StringComparison.Ordinal)),
                "免死仍然触发了真正死亡");
            await first.Ping(token);
            Check.That(!first.HasBuffered<S.Chat>(packet => packet.Message.StartsWith("QA-ET-KILLED-", StringComparison.Ordinal)),
                "被拦截的死亡算作了击杀");

            await Task.Delay(950, token);
            await AttackUntil(first, victim.Expect<S.Death>(token, seconds: 18));
            await Chat(victim, "QA-ET-PLAYER-QaRole001");
            await Chat(victim, "QA-ET-DEAD-0-QaRole001-QaRole001");
            await Chat(first, "QA-ET-KILLED-QaRole002");
        }

        await using (var lab = new Lab(root, Path.Combine(evidence, "怪物击杀")))
        {
            await lab.Start(Lab.FirstPort, token, "et-death-monster");
            using var target = await Join(1, Lab.FirstPort, true, token);
            using var observer = await Join(2, Lab.FirstPort, true, token);
            await NormalMode(target);
            uint npc = await OpenGuide(target, token);
            await ScriptMessage(target, npc, "@Weak", "QA-ET-DEATH-WEAK", token);
            await target.Expect<S.HealthChanged>(token, packet => packet.HP == 1);
            await target.Until(() => target.Monsters.Values.Any(monster => monster.Name == "验收鸡"), token);
            await target.Ping(token);
            var spider = target.Monsters.Values.Single(monster => monster.Name == "验收鸡");
            await Place(target, spider.Location.X - 1, spider.Location.Y, token);
            await target.Expect<S.Struck>(token, packet => packet.AttackerID == spider.ObjectID, 18);
            await target.Expect<S.Death>(token, seconds: 18);
            await Chat(target, "QA-ET-NOT-PLAYER");
            await Chat(target, "QA-ET-MONSTER-验收鸡");
            await Chat(target, "QA-ET-DEAD-2-RegressionHen-验收鸡");
            await observer.Ping(token);
            Check.That(!observer.HasBuffered<S.Chat>(packet => packet.Message.StartsWith("QA-ET-KILLED-", StringComparison.Ordinal)),
                "野怪击杀误计给另一个角色");
        }

        return "实测被玩家击杀前拦截和保留 1 点血，真实玩家击杀记录双方，怪物死亡原因和中文名正确";
        async Task NormalMode(Bot bot)
        {
            await bot.Chat("@GAMEMASTER", token);
            await bot.Expect<S.Chat>(token, packet => packet.Message is "Normal Mode." or "普通模式。");
        }

        async Task AttackUntil(Bot attacker, Task result)
        {
            for (int attempt = 0; attempt < 8 && !result.IsCompleted; attempt++)
            {
                await Swing(attacker, MirDirection.Right, token);
                await Task.WhenAny(result, Task.Delay(1500, token));
            }
            await result;
        }

        Task<S.Chat> Chat(Bot bot, string text) => bot.Expect<S.Chat>(token, packet => packet.Message == text, 18);
    }
}
