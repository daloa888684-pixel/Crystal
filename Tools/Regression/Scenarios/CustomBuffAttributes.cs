using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(216, "自定义 BUFF、层数边界和人物属性来源")]
    public static async Task<string> CustomBuffAttributes(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        await using var lab = new Lab(root, Path.Combine(evidence, "自定义BUFF"));
        await lab.Start(port, token, "player-attr-buff");
        using (var a = await Join(1, port, true, token))
        using (var b = await Join(2, port, true, token))
        {
            await Page(a, "@None", "NONE:0:0:0:0:0");
            var mismatches = new List<string>();
            foreach (var (page, expect) in new[]
            {
                ("@Edges", "EDGES:3:0:0:3"), ("@Invalid", "INVALID:0:0:0:9"),
                ("@Limits", "LIMIT:2147483647:2147483647"), ("@Wide", "WIDE:3:2147483647"),
                ("@Balance", "BAL:2147483646:2147483646:1999999995"),
                ("@Drop", "DROP:0:0:0"), ("@Clear", "CLEAR:0:0"), ("@Zero", "ZERO:0:0")
            })
            {
                string actual = await Read(b, page);
                if (actual != "QA-PA:" + expect) mismatches.Add($"{page} 应为 {expect}，实际 {actual}");
            }
            Check.That(mismatches.Count == 0, string.Join(" / ", mismatches));
            await b.Expect<S.PlayerAttrState>(token, p => p.Buffs.Any(x => x.Id == 713 &&
                x.Layers == 3 && x.Stats[Stat.EtCustom14] == int.MaxValue));
            await b.Expect<S.PlayerAttrState>(token, p => p.AttrStats[Stat.EtCustom15] == int.MaxValue &&
                p.Buffs.Any(x => x.Id == 713 && x.Layers == 3));
            await b.Expect<S.PlayerAttrState>(token, p => p.AttrStats[Stat.EtCustom15] == int.MaxValue - 1 &&
                p.Buffs.Any(x => x.Id == 713 && x.Layers == 2 && x.Stats[Stat.EtCustom14] == 1999999995));
            await Page(b, "@None", "NONE:0:0:0:0:0");
            await Page(a, "@Source", "SRC:6:11:1:5:11");
            await Page(a, "@Start", "START:999999999:2:22");
            await Packet(a, 2, 11, 11);
            await Page(a, "@Cap", "CAP:3:24");
            await Packet(a, 3, 13, 11);
            await Page(a, "@Inspect", "YES:24:0");
            await Page(a, "@Reduce", "LESS:2:22");
            await Page(a, "@NoExtra", "EXTRA:15");
            await Packet(a, 2, 4, 11);
            await Page(a, "@Cap", "CAP:3:17");
            await Page(a, "@Time", "TIME:3");
            await Packet(a, 3, 6, 11, 3);
            await Page(a, "@Inspect", "YES:17:3");
            await Page(b, "@None", "NONE:0:0:0:0:0");
            await Page(b, "@Short", "SHORT:1");
            await b.Expect<S.PlayerAttrState>(token, p => p.Buffs.Any(x => x.Id == 712 &&
                x.Layers == 1 && x.RemainMs is > 0 and <= 2000 && x.Stats[Stat.EtCustom13] == 1));
            await Task.Delay(3200, token);
            await Page(b, "@None", "NONE:0:0:0:0:0");
            await Page(b, "@Limits", "LIMIT:2147483647:2147483647");
            await b.Expect<S.PlayerAttrState>(token, p => p.AttrStats[Stat.EtCustom15] == int.MaxValue);
            await Page(b, "@Clear", "CLEAR:0:0");
            await Page(b, "@Zero", "ZERO:0:0");
        }

        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using (var a = await Join(1, port, false, token))
        using (var b = await Join(2, port, false, token))
        {
            await Page(a, "@Query", "NOW:999999999:3:17:0:0");
            await Packet(a, 3, 6, 11);
            await Page(a, "@Inspect", "YES:17:0");
            await Page(a, "@Some", "SOME:0:0:6:12");
            await Page(a, "@Persist", "GONE:6:0");
            await Page(a, "@Clear", "CLEAR:0:0");
            await Page(b, "@None", "NONE:0:0:0:0:0");
            await Page(b, "@Start", "START:999999999:2:11");
            await Page(b, "@Time", "TIME:3");
            await Page(b, "@Cancel", "DONE:0:3");
            await Page(b, "@Drop", "DROP:0:0:0");
        }
        await lab.Stop();
        await lab.Start(port, token, "resume-node");
        using var first = await Join(1, port, false, token);
        using var second = await Join(2, port, false, token);
        await Page(first, "@None", "NONE:0:0:0:0:0");
        await Page(second, "@None", "NONE:0:0:0:0:0");
        return "人物按来源加减、范围读回、定向清除、三种叠加策略、显隐回包、层数边界、计时到期及两次重启通过";

        async Task Packet(Bot bot, int layers, int buffValue, int attributes, int hidden = 0)
        {
            await bot.Expect<S.PlayerAttrState>(token, p => p.AttrStats[Stat.EtCustom11] == attributes &&
                p.AttrStats[Stat.EtCustom12] == hidden && p.Buffs.Count == 1 && p.Buffs[0].Id == 710 &&
                p.Buffs[0].Layers == layers && p.Buffs[0].Stats[Stat.EtCustom11] == buffValue && p.Buffs[0].RemainMs == -1);
        }

        async Task<string> Read(Bot bot, string page)
        {
            await bot.Select(await OpenGuide(bot, token), page, token);
            var packet = await bot.Expect<S.Chat>(token, p => p.Message.StartsWith("QA-PA:", StringComparison.Ordinal));
            await Task.Delay(260, token);
            return packet.Message;
        }

        async Task Page(Bot bot, string page, string expected)
        {
            string message = await Read(bot, page);
            Check.That(message == "QA-PA:" + expected, $"{bot.Name} {page} 应为 {expected}，实际 {message}");
        }
    }
}
