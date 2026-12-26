using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(230, "个人变量排行、离线清榜、字符串条件和分隔符")]
    public static async Task<string> PersonalRanking(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "在线及离线排行"));
        await lab.Start(port, token, "rank-text");
        string name, other;
        using (var a = await Join(1, port, true, token))
        using (var b = await Join(2, port, true, token))
        {
            name = a.Name;
            other = b.Name;
            await Verify(a, "@Check", "READ:0:0::0::0");
            await Verify(a, "@Big", "BIG:3000000001");
            await Verify(b, "@Small", "SMALL:-8");
            await Verify(a, "@Board", $"DESC:2:1:{name}:3000000001:{other}:-8::0", $"ASC:2:2:{other}:-8:{name}:3000000001");
            await Verify(b, "@Board", $"DESC:2:2:{name}:3000000001:{other}:-8::0", $"ASC:2:1:{other}:-8:{name}:3000000001");
            await Verify(a, "@Online", $"ONLINE:2:2:{other}:-8:{name}:3000000001");
            await Verify(a, "@Bound", "NOOP:7:保留:87", $"LAST:1:{name}:3000000001:末端:55");
            await Verify(b, "@Tie", "TIE:3000000001");
            await Verify(b, "@Board", $"DESC:2:2:{name}:3000000001:{other}:3000000001::0",
                $"ASC:2:2:{name}:3000000001:{other}:3000000001");
            await Verify(b, "@Zero", "ZERO:0");
            await Verify(a, "@Check", $"READ:1:1:{name}:3000000001::0");
            await Verify(b, "@Small", "SMALL:-8");
            await Verify(a, "@Text", "TEXT:3:青::白:乙:尾", "GOOD");
            await Verify(a, "@Empty", "NONEMPTY", "EMPTY");
            await Verify(a, "@Bad", "REJECT");
            await Verify(b, "@Own", "OWN:-8:24:2");
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using (var a = await Join(1, port, false, token))
        {
            await Verify(a, "@Online", $"ONLINE:1:1:{name}:3000000001::0");
            await Verify(a, "@Check", $"READ:2:1:{name}:3000000001:{other}:-8");
            await Verify(a, "@Reset", "RESET:0:13:0");
            await Verify(a, "@Check", "READ:0:0::0::0");
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var first = await Join(1, port, false, token);
        using var second = await Join(2, port, false, token);
        await Verify(first, "@Own", "OWN:0:13:0");
        await Verify(second, "@Own", "OWN:0:24:0");
        await Verify(second, "@Check", "READ:0:0::0::0");
        return "两人核验正负分、同分次序、大数、在线筛选、零分不入榜、最大编号、离线清榜重启保留相邻值。空与非空正反例、无效条件、空格和 TAB 通过";

        async Task Verify(Bot bot, string page, params string[] expected)
        {
            await bot.Select(await OpenGuide(bot, token), page, token);
            foreach (string text in expected)
            {
                var m = await bot.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-RANK:", StringComparison.Ordinal));
                Check.That(m.Message == "QA-RANK:" + text, $"{page} 应为 {text}，收到 {m.Message}");
            }
            await Task.Delay(220, token);
        }
    }
}
