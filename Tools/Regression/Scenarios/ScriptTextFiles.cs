using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(189, "脚本文本、名单和 INI 文件逐项回归")]
    public static async Task<string> ScriptTextFiles(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "脚本文本名单"));
        const int port = Lab.FirstPort;
        await lab.Start(port, token, "script-text-files");
        using (var first = await Join(1, port, true, token))
        using (var second = await Join(2, port, true, token))
        {
            await Select(first, "@Write");
            await Observe(first, "WRITTEN");
            foreach (Bot client in new[] { first, second })
            {
                await Select(client, "@TextCheck");
                await Observe(client, "READ:4:4:1:9999999:甲:10::蓝宝石 2");
                await Observe(client, "CHECK:1:丙:30");
            }

            await Select(first, "@Remove");
            await Observe(first, "KEY::原样");
            await Observe(first, "REMOVED");

            await Select(first, "@NameAdd");
            await Observe(first, "NAME-ADDED");
            await Select(first, "@NameRead");
            await Observe(first, "NAME-FOUND");
            await Select(second, "@NameRead");
            await Observe(second, "NAME-MISSING");
            await Select(second, "@NameAdd");
            await Observe(second, "NAME-ADDED");
            await Select(first, "@NameDelete");
            await Observe(first, "NAME-DELETED");
            await Select(first, "@NameRead");
            await Observe(first, "NAME-MISSING");
            await Select(second, "@NameRead");
            await Observe(second, "NAME-FOUND");
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var one = await Join(1, port, false, token);
        using var two = await Join(2, port, false, token);
        foreach (Bot client in new[] { one, two })
        {
            await Select(client, "@Reopen");
            await Observe(client, "PERSIST:2:4::丙:30::保留:丙:30");
        }

        await Select(two, "@NameRead");
        await Observe(two, "NAME-FOUND");
        await Select(one, "@NameClear");
        await Observe(one, "NAME-CLEARED");
        await Select(two, "@NameRead");
        await Observe(two, "NAME-MISSING");
        return "双账号实测文本去重、行号、中英文读取、空值与越界、名单归属、INI 删键和删段，以及重启后共享内容";

        async Task Select(Bot client, string route)
        {
            uint npc = await OpenGuide(client, token);
            await client.Select(npc, route, token);
        }

        async Task Observe(Bot client, string expected)
        {
            var packet = await client.Expect<S.Chat>(token, chat => chat.Message.StartsWith("QA-FILES-", StringComparison.Ordinal));
            Check.That(packet.Message == "QA-FILES-" + expected, $"脚本文件实际回包 {packet.Message}，应为 QA-FILES-{expected}");
        }
    }
}
