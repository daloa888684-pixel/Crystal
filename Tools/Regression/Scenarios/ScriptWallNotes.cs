using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1024, "传送和刷怪的坐标站不了人时的日志")]
    public static async Task<string> ScriptWallNotes(string root, string evidence, CancellationToken token)
    {
        const string mob = "PARAM1 regression\nPARAM2 {0}\nPARAM3 {0}\nMONGEN RegressionHen 1";
        (string Line, string Note)[] cases =
        [
            ("MOVE regression 500 500", "regression 的 500,500 站不了人，没有传过去"),
            ("INSTANCEMOVE regression 0 501 501", "regression 的 501,501 站不了人，没有传过去"),
            ("MOVEMAPPLAY regression regression 502 502", "regression 的 502,502 站不了人，没有传过去"),
            (string.Format(mob, 503), "regression 的 503,503 站不了人，怪没有刷出来"),
            ("ETMONESC regression RegressionHen 逃跑鸡 1 504 504 20 20", "regression 的 504,504 站不了人，没有刷"),
            ("ETMONESC regression RegressionHen 逃跑鸡 1 20 20 505 505", "regression 的 505,505 站不了人，没有刷"),
            ("ETMONESC regression 没有这种鸡 逃跑鸡 1 20 20 24 20", "没有「没有这种鸡」这种怪"),
            ("ETMONESC 没有这张图 RegressionHen 逃跑鸡 1 20 20 24 20", "没有「没有这张图」这张地图"),
            ("ADDNPC QaWallNpc 墙里的人 regression 506 506 8 RegressionGuide", "regression 的 506,506 站不了人，没有加上"),
            (string.Format(mob, 40), null),
            ("MOVE regression 18 15", null),
        ];
        await using var lab = new Lab(root, Path.Combine(evidence, "坐标"));
        await StartWithScripts(lab, "main", token, node => WriteNpc(node, "RegressionGuide",
            "[@Main]\n#SAY\n首页内容\n" + string.Concat(cases.Select((_, i) => $"<第{i}种/@P{i}>\n")) +
            string.Concat(cases.Select((x, i) => $"\n[@P{i}]\n#ACT\n{x.Line}\nLOCALMESSAGE \"QA-WALL:{i}:<$X_COORD>,<$Y_COORD>\" System\n"))));
        var wrong = new List<string>();
        using (var bot = await Join(1, Lab.FirstPort, true, token))
        {
            uint npc = await OpenGuide(bot, token);
            string before = null;
            for (int i = 0; i < cases.Length; i++)
            {
                await bot.Call(npc, token);
                await bot.Expect<S.NPCResponse>(token, response => response.Page.Count > 0);
                await bot.Select(npc, "@P" + i, token);
                string at = (await bot.Expect<S.Chat>(token, x => x.Message.StartsWith($"QA-WALL:{i}:", StringComparison.Ordinal))).Message.Split(':')[2];
                before ??= at;
                if (at != (i == cases.Length - 1 ? "18,15" : before)) wrong.Add($"「{cases[i].Line}」以后人在 {at}");
            }
        }
        string log = "";
        // 等最后一条预期报错，随后照常核对每条的内容和次数。
        string lastNote = cases.Last(item => item.Note != null).Note;
        for (int i = 0; i < 100 && !log.Contains(lastNote, StringComparison.Ordinal); i++)
        {
            await Task.Delay(100, token);
            log = await ReadLog();
        }
        string[] told = log.Split('\n').Where(x => x.Contains("脚本报错｜")).ToArray();
        foreach (var item in cases)
            if (item.Note != null && told.Count(x => x.Contains(item.Note)) != 1) wrong.Add($"「{item.Line}」应当写一行日志");
        if (told.Length != cases.Count(x => x.Note != null)) wrong.Add($"写对的也报了错：{string.Join("；", told)}");
        Check.That(wrong.Count == 0, string.Join("；", wrong));
        return "传送、整图传送、刷怪、逃跑怪、临时 NPC 的坐标站不了人时各写一行日志，写明地图和坐标，后面的动作照常执行；坐标对的不报错";

        async Task<string> ReadLog()
        {
            string file = Path.Combine(evidence, "坐标", $"server-{Lab.FirstPort}-reopen.log");
            await using var stream = LabFiles.Read(() => new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite), token);
            using var reader = new StreamReader(stream);
            return await reader.ReadToEndAsync(token);
        }
    }
}
