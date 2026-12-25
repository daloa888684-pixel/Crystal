using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(148, "灵符和金刚石独立发放及 M2 配置回读")]
    public static async Task<string> CurrencyIssuance(string root, string evidence, CancellationToken token)
    {
        foreach (bool open in new[] { true, false })
        {
            string profile = open ? "currency-issue-default" : "currency-issue-closed";
            await using var lab = new Lab(root, Path.Combine(evidence, profile));
            await lab.Start(Lab.FirstPort, token, profile);
            using var player = await Join(1, Lab.FirstPort, true, token);
            using var other = await Join(2, Lab.FirstPort, true, token);

            await player.Select(await OpenGuide(player, token), "@Grant", token);
            long tokens = open ? 7 : 0;
            await player.Expect<S.CurrencyDisplay>(token, packet =>
                packet.Entries[2].Balance == tokens && packet.Entries[3].Balance == 5);
            await player.Select(await OpenGuide(player, token), "@Spend", token);
            await player.Expect<S.CurrencyDisplay>(token, packet =>
                packet.Entries[2].Balance == tokens && packet.Entries[3].Balance == 3);
            await ScriptMessage(player, await OpenGuide(player, token), "@Balance", $"QA-CURRENCY-{tokens}-3", token);
            await ScriptMessage(other, await OpenGuide(other, token), "@Balance", "QA-CURRENCY-0-0", token);
            Check.That(player.Gold == Fixture.StartingGold && player.Credit == 0, "脚本发放影响了金币或元宝");
        }

        return "两端验证第三、第四货币槽分别发放或扣除，关闭灵符发放不影响金刚石，配置保存回读";
    }
}
