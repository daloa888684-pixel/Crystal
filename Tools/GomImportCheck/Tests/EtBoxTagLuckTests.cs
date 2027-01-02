// SPDX-License-Identifier: GPL-3.0-only

namespace GomImportCheck.Tests;

internal static class EtBoxTagLuckTests
{
    public static void Run(string work, Action<string, bool, string> check)
    {
        string root = ImportSamples.Version(Path.Combine(work, "标签框幸运样例"));
        string file = Path.Combine(root, "Mir200", "Envir", "Market_Def", "标签框-3.txt");
        const string tag = "<ITEMBOX:3:0:47:50:30:36:15:19:251#放入样例项链>";
        const string script = """
            [@Main]
            #SAY
            框内读属性。
            {tag}

            [@ItemIntoBox3]
            #IF
            #ACT
            SETUPGRADEITEM 3
            #IF
            CHECKITEMADDVALUE -1 1 = 0
            #ACT
            MOV N$记录 0
            RETURNBOXITEM 3
            MESSAGEBOX 属性为零
            BREAK
            """;

        Inspect("同一格指定19，只读并原格退回", script.Replace("{tag}", tag), true, true);
        Inspect("标签允许多类型", script.Replace("{tag}", tag.Replace(":19:", ":19,20:")), true, false);
        Inspect("标签声明相冲突", script.Replace("{tag}", tag + " " + tag.Replace(":19:", ":20:")), true, false);
        Inspect("动作重新关联另一格", script.Replace("{tag}", tag).Replace("RETURNBOXITEM 3", "SETUPGRADEITEM 4"), true, false);
        Inspect("同一段另有扣款", script.Replace("{tag}", tag).Replace("RETURNBOXITEM 3", "TAKECREDIT 1"), true, false);
        Inspect("非ET模式", script.Replace("{tag}", tag), false, false);

        void Inspect(string title, string text, bool et, bool convert)
        {
            File.WriteAllText(file, text, Samples.Gbk);
            var scan = Scanner.Scan(root, etItemAttributes: et);
            var result = scan.Findings.Single(row => row.Name == "CHECKITEMADDVALUE");
            check(title, convert ? result.Outcome == Outcome.Auto && result.After == "ETCHECKBOXLUCK 3 = 0"
                : result.Outcome == Outcome.No, result.Note);
        }
    }
}
