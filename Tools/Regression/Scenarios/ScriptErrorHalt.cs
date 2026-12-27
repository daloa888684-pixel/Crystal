using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1021, "出错的那一次整个停下")]
    public static async Task<string> ScriptErrorHalt(string root, string evidence, CancellationToken token)
    {
        await using var lab = new Lab(root, Path.Combine(evidence, "停下"));
        await StartWithScripts(lab, "main", token, node =>
        {
            WriteNpc(node, "RegressionGuide", """
                [@Main]
                #SAY
                首页内容 <错/@Wrong> <带/@Carry> <好/@Fine>

                [@Wrong]
                #ACT
                GOTO @Next
                DELAYGOTO 1 @Later
                MOV C1 5
                CALC C1 / 0

                [@Next]
                #ACT
                LOCALMESSAGE "QA-HALT:排好的页" System
                #SAY
                排好的页

                [@Later]
                #ACT
                LOCALMESSAGE "QA-HALT:延时页" System

                [@Carry]
                #ACT
                GOTO @Next
                GIVEITEM RegressionPotion 1

                [@Fine]
                #ACT
                GOTO @Next
                """);
            WriteNpc(node, "00Default", """
                [@AddBag]
                #ACT
                MOV C1 5
                CALC C1 / 0
                """);
        });
        using var bot = await Join(1, Lab.FirstPort, true, token);
        uint npc = await OpenGuide(bot, token);

        await Click("Wrong");
        await bot.Expect<S.Chat>(token, chat => chat.Message.Contains("没有执行完", StringComparison.Ordinal));
        // 延时页是另一次执行，付了钱等着的东西不能丢；它到了，马上要跑的那页还没到，就是停住了。
        string first = (await bot.Expect<S.Chat>(token, chat => chat.Message.StartsWith("QA-HALT:", StringComparison.Ordinal))).Message;
        Check.That(first == "QA-HALT:延时页", $"出错以后先到的是「{first}」");
        foreach (string key in new[] { "Fine", "Carry" })
        {
            await Click(key);
            await bot.Expect<S.Chat>(token, chat => chat.Message == "QA-HALT:排好的页");
        }

        for (int i = 0; i < 4; i++)
        {
            await Click("Wrong");
            await bot.Expect<S.Chat>(token, chat => chat.Message.Contains("没有执行完", StringComparison.Ordinal));
        }
        string file = Directory.GetFiles(Path.Combine(evidence, "停下"), "server-*.log").OrderByDescending(File.GetLastWriteTimeUtc).First();
        string[] rows = [];
        for (int i = 0; i < 90 && !rows.Any(row => row.Contains("又出了", StringComparison.Ordinal)); i++)
        {
            await Task.Delay(1000, token);
            rows = (await Shared(file)).Split('\n').Where(row => row.Contains("RegressionGuide.txt｜", StringComparison.Ordinal)).ToArray();
        }
        Check.That(rows.Length == 2 && rows[1].Contains("这一分钟里又出了 4 次", StringComparison.Ordinal), "日志应当一行原话、一行次数：" + string.Join("\n", rows));
        return "出错以后马上要跑的页不再跑，延时页和触发页外面的那一页照常；同一处一分钟只写一行，到点补上又出了几次";

        async Task Click(string key)
        {
            await bot.Call(npc, token);
            await bot.Expect<S.NPCResponse>(token, response => response.Page.Any(row => row.Contains("首页内容", StringComparison.Ordinal)));
            await bot.Select(npc, "@" + key, token);
        }

        async Task<string> Shared(string path)
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            return await reader.ReadToEndAsync(token);
        }
    }
}
