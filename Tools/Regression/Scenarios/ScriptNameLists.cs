using System.Text;
using S = ServerPackets;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1026, "名单命令和手写的老名单")]
    public static async Task<string> ScriptNameLists(string root, string evidence, CancellationToken token)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Encoding old = Encoding.GetEncoding("GB18030"), utf = new UTF8Encoding(false);
        await using var lab = new Lab(root, Path.Combine(evidence, "名单"));
        await StartWithScripts(lab, "main", token, node =>
        {
            string folder = Path.Combine(node, "Envir", "NameLists");
            // 记事本里手写的名单，最后一行后面没有换行
            File.WriteAllText(Path.Combine(folder, "QaPlain.txt"), "张三\r\n李四", utf);
            File.WriteAllText(Path.Combine(folder, "QaOld.txt"), "张三\r\n李四", old);
            string pages = "";
            foreach (string list in new[] { "QaPlain", "QaOld", "QaNew" })
                pages += $"""

                    [@Add{list}]
                    #ACT
                    ADDNAMELIST {list}.txt
                    ADDNAMELIST {list}.txt
                    GOTO @Look{list}

                    [@Del{list}]
                    #ACT
                    DELNAMELIST {list}.txt
                    GOTO @Look{list}

                    [@Look{list}]
                    #IF
                    CHECKNAMELIST {list}.txt
                    #ACT
                    LOCALMESSAGE "QA-LIST:在" System
                    #ELSEACT
                    LOCALMESSAGE "QA-LIST:不在" System

                    """;
            WriteNpc(node, "RegressionGuide", "[@Main]\n#SAY\n首页内容\n" +
                string.Concat(new[] { "QaPlain", "QaOld", "QaNew" }.Select(x => $"<加/@Add{x}> <减/@Del{x}> <看/@Look{x}>\n")) + pages.Replace("\r", ""));
        });
        using var bot = await Join(1, Lab.FirstPort, true, token);
        uint npc = await OpenGuide(bot, token);
        string lists = Path.Combine(lab.NodeDirectory(Lab.FirstPort), "Envir", "NameLists");
        var wrong = new List<string>();
        foreach (var (list, coding, before) in new[] { ("QaPlain", utf, "张三|李四|"), ("QaOld", old, "张三|李四|"), ("QaNew", utf, "") })
        {
            await Step("Look", "不在", null);
            await Step("Add", "在", before + bot.Name + "|");
            await Step("Del", "不在", before);
            await Step("Add", "在", before + bot.Name + "|");

            async Task Step(string act, string said, string? text)
            {
                await bot.Call(npc, token);
                await bot.Expect<S.NPCResponse>(token, response => response.Page.Any(row => row.Contains("首页内容", StringComparison.Ordinal)));
                await bot.Select(npc, "@" + act + list, token);
                string seen = (await bot.Expect<S.Chat>(token, chat => chat.Message.StartsWith("QA-LIST:", StringComparison.Ordinal))).Message[8..];
                if (seen != said) wrong.Add($"{list} {act} 以后查到「{seen}」");
                if (text == null) return;
                string now = coding.GetString(File.ReadAllBytes(Path.Combine(lists, list + ".txt"))).ReplaceLineEndings("|");
                if (now != text) wrong.Add($"{list} {act} 以后文件是「{now}」");
            }
        }
        Check.That(wrong.Count == 0, string.Join("；", wrong));
        return "手写的名单最后一行没有换行，加名字另起一行；GBK 的老名单加了又减，中文名不变；重复加只有一行";
    }
}
