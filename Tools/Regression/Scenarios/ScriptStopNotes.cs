using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1017, "动作写错时的日志")]
    public static async Task<string> ScriptStopNotes(string root, string evidence, CancellationToken token)
    {
        (string Line, bool Goes, string Note)[] cases =
        [
            ("MOVE 没有这张图 10 10", false, "没有这张地图"),
            ("MOVE regression 十 10", false, "第 2 个参数「十」写错了"),
            ("GIVEHP 很多", false, "第 1 个参数「很多」写错了"),
            ("SET [99999] 1", false, "标记号要在 0 到"),
            ("LOCALMESSAGE \"看不见\" 大红色", true, "第 2 个参数「大红色」写错了"),
            ("没有这个动作 1", true, "没有这个命令，或者后面少写了"),
            ("TAKENOTHING 5", false, "没有这个命令，或者后面少写了"),
            ("NOSUCHMONEY - 1000", false, "没有这个命令，或者后面少写了"),
            ("LOCALMESSAGE \"看得见\" System", true, null),
        ];
        await using var lab = new Lab(root, Path.Combine(evidence, "动作"));
        await StartWithScripts(lab, "main", token, node => WriteNpc(node, "RegressionGuide",
            "[@Main]\n#SAY\n首页内容\n" + string.Concat(cases.Select((_, i) => $"<第{i}种/@P{i}>\n")) +
            string.Concat(cases.Select((x, i) => $"\n[@P{i}]\n#ACT\n{x.Line}\nLOCALMESSAGE \"QA-NEXT:{i}\" System\n"))));
        var wrong = new List<string>();
        using (var bot = await Join(1, Lab.FirstPort, true, token))
        {
            uint npc = await OpenGuide(bot, token);
            for (int i = 0; i < cases.Length; i++)
            {
                await bot.Call(npc, token);
                await bot.Expect<S.NPCResponse>(token, response => response.Page.Count > 0);
                await bot.Select(npc, "@P" + i, token);
                await bot.Ping(token);
                bool goes = bot.HasBuffered<S.Chat>(packet => packet.Message == "QA-NEXT:" + i);
                if (goes != cases[i].Goes) wrong.Add($"「{cases[i].Line}」后面{(goes ? "还在执行" : "没有执行")}");
            }
        }
        string log = "";
        // 日志隔一会才写进文件
        for (int i = 0; i < 100 && !log.Contains(cases[4].Note, StringComparison.Ordinal); i++)
        {
            await Task.Delay(100, token);
            log = await ReadLog();
        }
        foreach (var item in cases)
            if (item.Note != null && !log.Split('\n').Any(x => x.Contains("脚本报错") && x.Contains(item.Note) && x.Contains("｜" + item.Line.Split(' ')[0] + "｜")))
                wrong.Add($"「{item.Line}」没有写日志");
        Check.That(wrong.Count == 0, string.Join("；", wrong));
        return "地图、数字、标记号写错停在那一行，提示颜色写错只跳过那一行，认不出的收取停下，都写了文件和行号";

        async Task<string> ReadLog()
        {
            string file = Directory.GetFiles(Path.Combine(evidence, "动作"), "server-*.log").OrderByDescending(File.GetLastWriteTimeUtc).First();
            await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            return await reader.ReadToEndAsync(token);
        }
    }
}
