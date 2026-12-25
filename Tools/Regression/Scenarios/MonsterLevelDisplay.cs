using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(170, "怪物等级名牌设置及重启回读")]
    public static async Task<string> MonsterLevelDisplay(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "怪物等级名牌"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "monster-level-display");
        using (var first = await Join(1, port, true, token))
        {
            await Verify(first, string.Empty, 0);
            await lab.RequestConfiguration(port, "monster-level-enable", "QA-MONSTER-LEVEL-SAVED", token);
            using var beforeRestart = await Join(2, port, true, token);
            await Verify(beforeRestart, string.Empty, 0);
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using (var first = await Join(1, port, false, token))
        using (var second = await Join(2, port, false, token))
        {
            await Verify(first, "{level}级 · {name}", 17);
            await Verify(second, "{level}级 · {name}", 17);
            await lab.RequestConfiguration(port, "monster-level-disable", "QA-MONSTER-LEVEL-SAVED", token);
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using (var first = await Join(1, port, false, token))
            await Verify(first, string.Empty, 0);

        return "真实怪物原名保持，缺省和关闭没有名牌附加字段，整页改值后重启双端均收到真实 17 级与自定义格式";

        async Task Verify(Bot bot, string expectedFormat, ushort expectedLevel)
        {
            var monster = await bot.Expect<S.ObjectMonster>(token, p => p.Name == "验收鸡" && !p.Dead);
            Check.That(monster.LevelLabelFormat == expectedFormat && monster.LabelLevel == expectedLevel,
                $"怪物名牌回读不符，应为 {expectedFormat}/{expectedLevel}，实际 {monster.LevelLabelFormat}/{monster.LabelLevel}");
        }
    }
}
