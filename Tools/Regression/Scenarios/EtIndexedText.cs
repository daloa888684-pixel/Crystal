using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1595, "ET 按行写入角色记录文字")]
    public static async Task<string> EtIndexedText(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string directory = Path.Combine(evidence, "逐行文字");
        await using var lab = new Lab(root, directory);
        await StartWithScripts(lab, "main", token, node => WriteNpc(node, "RegressionGuide", """
            [@Main]
            #SAY
            <写记录/@Write> <读记录/@Read>

            [@Write]
            #ACT
            MOV S$样例列 不带序号
            MOV N$序号 1
            MOV S$来源 "甲 有空格"
            ETSETINDEXEDTEXT S$样例列 N$序号 S$来源
            MOV N$序号 2
            MOV S$来源 临时文字
            ETSETINDEXEDTEXT S$样例列 N$序号 S$来源
            MOV S$来源 ""
            ETSETINDEXEDTEXT S$样例列 N$序号 S$来源
            MOV N$序号 -1
            MOV S$来源 不应该写入
            ETSETINDEXEDTEXT S$样例列 N$序号 S$来源
            LOCALMESSAGE "QA-INDEXED:done" System

            [@Read]
            #ACT
            LOCALMESSAGE "QA-INDEXED:<$STR(S$样例列)>|<$STR(S$样例列1)>|<$STR(S$样例列2)>" System
            """));
        using (var first = await Join(1, port, true, token))
        using (var second = await Join(2, port, true, token))
        {
            uint gold = first.Gold, credit = first.Credit;
            var ids = first.Bag.Keys.Order().ToArray();
            await ScriptMessage(first, await OpenGuide(first, token), "@Write", "QA-INDEXED:done", token);
            await Read(first, "不带序号|甲 有空格|");
            await Read(second, "||");
            Check.That(first.Gold == gold && first.Credit == credit && ids.SequenceEqual(first.Bag.Keys.Order()),
                "写入个人索引文字改变了钱物");
        }

        await lab.Stop();
        const string error = "｜ETSETINDEXEDTEXT｜ETSETINDEXEDTEXT 的序号不能为负数";
        Check.That(File.ReadLines(Path.Combine(directory, $"server-{port}-reopen.log")).Any(line =>
            line.Contains("RegressionGuide.txt｜第 ", StringComparison.Ordinal) && line.Contains(error, StringComparison.Ordinal)),
            "负序号没有记录原文件和原因");
        await lab.Start(port, token, "resume-node");
        using var again = await Join(1, port, false, token);
        await Read(again, "不带序号|甲 有空格|");
        return "按序号写入、清空、保留无后缀值、隔离双角色及停开回读通过";

        async Task Read(Bot bot, string expected) =>
            await ScriptMessage(bot, await OpenGuide(bot, token), "@Read", "QA-INDEXED:" + expected, token);
    }
}
