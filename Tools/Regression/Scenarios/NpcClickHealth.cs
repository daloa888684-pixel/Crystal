using Server;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1009, "点 NPC 触发和生命命令")]
    public static async Task<string> NpcClickHealth(string root, string evidence, CancellationToken token)
    {
        string[] lines = ["HUMANHP = 20", "HUMANHP + 5", "HUMANHP - 5", "HUMANHP 50", "HUMANHP 100 HP", "HUMANHP +5", "HUMANHP - abc", "HUMANHP 101"];
        await using var lab = new Lab(root, Path.Combine(evidence, "点击"));
        await StartWithScripts(lab, "main", token, node =>
        {
            string links = string.Join(" ", lines.Select((_, i) => $"<{i}/@Do{i}>"));
            string pages = string.Join("\n", lines.Select((line, i) =>
                $"[@Do{i}]\n#ACT\n{line}\nLOCALMESSAGE \"QA-HP:<$HP>:<$MAXHP>\" System\n"));
            WriteNpc(node, "RegressionGuide", $"[@Main]\n#SAY\n首页内容\n{links}\n\n{pages}");
            WriteNpc(node, Settings.DefaultNPCFilename, "[@ClickNPC]\n#ACT\nINC U71 1\nLOCALMESSAGE \"QA-CLICK:<$STR(U71)>\" System\n");
        });
        using var bot = await Join(1, Lab.FirstPort, true, token);
        uint npc = await OpenGuide(bot, token);
        Check.That(await Click() == "QA-CLICK:1", "点开 NPC 应触发一次");

        int max = 0;
        var seen = new List<string>();
        for (int i = 0; i < lines.Length; i++)
        {
            await bot.Select(npc, "@Do" + i, token);
            var chat = await bot.Expect<S.Chat>(token, x => x.Message.StartsWith("QA-HP:", StringComparison.Ordinal));
            string[] parts = chat.Message.Split(':');
            max = int.Parse(parts[2]);
            seen.Add(parts[1]);
            await bot.Call(npc, token);
            Check.That(await Click() == $"QA-CLICK:{i + 2}", "点对话里的选项不应触发，点开 NPC 每次触发一次");
        }
        string expected = string.Join(",", 20, 25, 20, max / 2, max, max, max, max);
        Check.That(string.Join(",", seen) == expected, $"生命应依次为 {expected}，实际 {string.Join(",", seen)}");
        await lab.Stop();
        string log = File.ReadAllText(Path.Combine(evidence, "点击", $"server-{Lab.FirstPort}-reopen.log"));
        foreach (string bad in new[] { "页面 [@Do5]", "页面 [@Do6]", "页面 [@Do7]" })
            Check.That(log.Contains(bad, StringComparison.Ordinal), $"写错的那几行没有日志：{bad}");
        return $"点开 NPC 每次触发一次，点选项不触发；生命按数和按百分比都对，最大 {max}；写错的三种不改生命，日志有提示";

        async Task<string> Click() =>
            (await bot.Expect<S.Chat>(token, x => x.Message.StartsWith("QA-CLICK:", StringComparison.Ordinal))).Message;
    }
}
