using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(191, "脚本人物标识、状态和攻击模式逐项回归")]
    public static async Task<string> ScriptCharacterConditions(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "脚本人物状态"));
        await lab.Start(port, token, "script-character-conditions");
        using (var first = await Join(1, port, true, token))
        using (var second = await Join(2, port, true, token))
        {
            foreach (var role in new[] { first, second }) await Baseline(role);

            foreach (var role in new[] { first, second })
            {
                await Select(role, "@Vitals");
                await Observe(role, "VITALS-FULL");
                await Observe(role, "VITALS-LOW");
                await Observe(role, "VITALS-RESTORED");
            }

            await Select(first, "@Change");
            await first.Expect<S.LevelChanged>(token, packet => packet.Level == 17 && packet.Experience == 0);
            await Observe(first, "CHANGED");
            await Changed(first);
            await Baseline(second);

            await Select(first, "@Pk");
            await Observe(first, "PK-RED");
            await Observe(first, "PK-ZERO");
            await Observe(first, "PK-SEVEN");
            await Baseline(second);

            await Select(first, "@Modes");
            await first.Expect<S.ChangeAMode>(token, packet => packet.Mode == AttackMode.Peace);
            await Observe(first, "MODE-PEACE");
            await first.Expect<S.ChangeAMode>(token, packet => packet.Mode == AttackMode.All);
            await Observe(first, "MODE-ALL");
            await Observe(first, "MODE-OTHER");
            await second.Expect<S.ChangeAMode>(token, packet => packet.Mode == AttackMode.Guild);
            await Select(second, "@ReadMode");
            await Observe(second, "MODE-TARGET");
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var one = await Join(1, port, false, token);
        using var two = await Join(2, port, false, token);
        var seen = await two.Expect<S.ObjectPlayer>(token, packet => packet.ObjectID == one.ObjectId);
        Check.That(seen.Class == MirClass.Wizard && seen.Gender == MirGender.Female && seen.Hair == 7 && seen.Level == 17,
            $"重启后外观或等级不符：{seen.Class}、{seen.Gender}、发型 {seen.Hair}、等级 {seen.Level}");
        await Changed(one);
        await Select(one, "@ReadPk");
        await Observe(one, "PK-PERSIST");
        await Baseline(two);
        return "双账号核对标识、职业、性别、元宝、生命魔法、等级发型、PK 点数和当前及目标攻击模式，重启读回人物与 PK 值";

        async Task Select(Bot role, string route)
        {
            uint npc = await OpenGuide(role, token);
            await role.Select(npc, route, token);
        }

        async Task Observe(Bot role, string expected)
        {
            var packet = await role.Expect<S.Chat>(token, chat => chat.Message.StartsWith("QA-CHAR-", StringComparison.Ordinal));
            Check.That(packet.Message == "QA-CHAR-" + expected, $"人物脚本实际回包 {packet.Message}，应为 QA-CHAR-{expected}");
        }

        async Task Baseline(Bot role)
        {
            await Select(role, "@Initial");
            await Observe(role, "INITIAL");
            await Observe(role, "FAIL-WRONG-CLASS");
        }

        async Task Changed(Bot role)
        {
            await Select(role, "@Changed");
            await Observe(role, "CHANGED-READ");
            await Observe(role, "FAIL-WRONG-GENDER");
        }
    }
}
