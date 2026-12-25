using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(137, "ET 行会名单与重启回读")]
    public static async Task<string> EtGuildLists(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "ET行会名单"));
        await lab.Start(Lab.FirstPort, token, "et-guild-list");
        string file = Path.Combine(lab.NodeDirectory(Lab.FirstPort), "Envir", "QuestDiary", "QA Guild List.txt");
        using (var first = await Join(1, Lab.FirstPort, true, token))
        using (var second = await Join(2, Lab.FirstPort, true, token))
        {
            await Page(first, "@EtGuildName", "QA-GUILD-NOT-RED");
            await Page(first, "@EtGuildLookup", "QA-GUILD-ABSENT");
            await Page(first, "@EtGuildAdd", "QA-GUILD-ADD-RAN");
            Check.That(!File.Exists(file), "无行会角色创建了行会名单");

            await CreateGuild(first, "QAGuildRed");
            await CreateGuild(second, "QAGuildBlue");
            await Page(first, "@EtGuildName", "QA-GUILD-RED");
            await Page(second, "@EtGuildName", "QA-GUILD-NOT-RED");
            await Page(first, "@EtGuildAdd", "QA-GUILD-ADD-RAN");
            await Page(first, "@EtGuildAdd", "QA-GUILD-ADD-RAN");
            await Page(first, "@EtGuildLookup", "QA-GUILD-FOUND");
            await Page(second, "@EtGuildLookup", "QA-GUILD-ABSENT");
            await Page(second, "@EtGuildAdd", "QA-GUILD-ADD-RAN");
            Check.That(File.ReadAllLines(file).SequenceEqual(new[] { "QAGuildRed", "QAGuildBlue" }),
                "名单出现重复行或遗漏行会");
        }

        await lab.Stop();
        await lab.Start(Lab.FirstPort, token, "resume-node");
        using var returning = await Join(1, Lab.FirstPort, false, token);
        using var other = await Join(2, Lab.FirstPort, false, token);
        await Page(returning, "@EtGuildLookup", "QA-GUILD-FOUND");
        await Page(returning, "@EtGuildDel", "QA-GUILD-DEL-RAN");
        await Page(returning, "@EtGuildLookup", "QA-GUILD-ABSENT");
        await Page(other, "@EtGuildLookup", "QA-GUILD-FOUND");
        Check.That(File.ReadAllLines(file).SequenceEqual(new[] { "QAGuildBlue" }), "移除一会后另一会的记录有误");
        return "双角色实际建两会，核对无行会拒绝、名称判断、重复登记、重启恢复和单会移除";

        async Task CreateGuild(Bot bot, string name)
        {
            await bot.Chat($"@CREATEGUILD {name}", token);
            await bot.Expect<S.GuildStatus>(token, packet => packet.GuildName == name);
        }

        async Task Page(Bot bot, string page, string expected)
        {
            uint guide = await OpenGuide(bot, token);
            await bot.Select(guide, page, token);
            var response = await bot.Expect<S.NPCResponse>(token, packet => packet.Page.Any(line => line.StartsWith("QA-GUILD-", StringComparison.Ordinal)));
            Check.That(response.Page.Contains(expected),
                $"行会页 {page} 应返回 {expected}，实际 {string.Join(", ", response.Page)}");
        }
    }
}
