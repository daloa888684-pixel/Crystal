using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1594, "ET 缺穿戴物不弹窗，原行日志保留")]
    public static async Task<string> EtMissingWearMessage(string root, string evidence, CancellationToken token)
    {
        const int port = Lab.FirstPort;
        string directory = Path.Combine(evidence, "缺穿戴物提示");
        await using var lab = new Lab(root, directory);
        const string page = """
            [@Main]
            #SAY
            <验证/@Wear>

            [@Wear]
            #ACT
            ; SETSHOWITEMMSG 0（缺少指定穿戴物时默认不弹窗）
            #IF
            CHECKITEMSTATE 照明物 0
            #ACT
            LOCALMESSAGE "QA-WEAR:unexpected" System
            #ELSEACT
            LOCALMESSAGE "QA-WEAR:missing" System
            #IF
            CHECKITEM 未收录的样例物品 1
            #ACT
            LOCALMESSAGE "QA-WEAR:bad" System
            """;
        await StartWithScripts(lab, "main", token, node => WriteNpc(node, "RegressionGuide", page));
        using (var bot = await Join(1, port, true, token))
        {
            uint gold = bot.Gold, credit = bot.Credit;
            var inventory = bot.Bag.Keys.Order().ToArray();
            await ScriptMessage(bot, await OpenGuide(bot, token), "@Wear", "QA-WEAR:missing", token);
            await bot.Ping(token);
            Check.That(!bot.HasBuffered<S.NPCResponse>(response => response.Page.Any(text =>
                    text.Contains("未收录的样例物品", StringComparison.Ordinal))) &&
                !bot.HasBuffered<S.Chat>(chat => chat.Message is "QA-WEAR:unexpected" or "QA-WEAR:bad" ||
                    chat.Message.Contains("未收录的样例物品", StringComparison.Ordinal)),
                "缺装备条件给玩家多发了提示或执行了条件成立的动作");
            Check.That(bot.Gold == gold && bot.Credit == credit && inventory.SequenceEqual(bot.Bag.Keys.Order()),
                "空位检查改变了钱包或背包");
        }

        await lab.Stop();
        int line = Array.FindIndex(page.Split('\n'), text => text.StartsWith("CHECKITEM 未收录的样例物品", StringComparison.Ordinal)) + 1;
        string expected = $"RegressionGuide.txt｜第 {line} 行｜CHECKITEM｜";
        Check.That(File.ReadLines(Path.Combine(directory, $"server-{port}-reopen.log")).Any(text => text.Contains(expected, StringComparison.Ordinal) && text.Contains("找不到物品", StringComparison.Ordinal)),
            "无效物品名的诊断少了原文件、行号或原因");
        return "空位条件走原失败分支，玩家无额外提示，日志留原文件、行号和原因，钱包物品一致";
    }
}
