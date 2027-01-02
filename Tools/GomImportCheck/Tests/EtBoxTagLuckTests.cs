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

        string fee = """
            [@Main]
            #SAY
            <ITEMBOX:3:0:47:50:30:36:15:*:251#放入样例项链> <确认/@Fee>
            [@ItemIntoBox3]
            #ACT
            SETUPGRADEITEM 3
            #OR
            EQUAL <$BOXITEM[3].STDMODE> 19
            #ACT
            GOTO @Welcome
            BREAK
            #ELSEACT
            RETURNBOXITEM 3
            MESSAGEBOX 只允许放入项链
            BREAK
            [@Welcome]
            #SAY
            已放入
            [@Fee]
            #IF
            CHECKGAMEGOLD > 99
            CHECKITEMADDVALUE -1 1 < 10
            #ACT
            GOTO @Pay
            #ELSEACT
            MESSAGEBOX 条件不足
            BREAK
            [@Pay]
            #ACT
            GAMEGOLD - 100
            UnsupportedSampleAction
            """;
        Fee("同一格明确接收19，转换读幸运，目标扣款页仍保护", fee, true);
        Fee("另一格出现后保留原保护", fee.Replace("<确认/@Fee>", tag.Replace(":3:", ":4:") + " <确认/@Fee>"), false);
        Fee("原放入允许的类型对不上，保留原保护", fee.Replace("STDMODE> 19", "STDMODE> 20"), false);
        Fee("判断后本段直接扣款，保留原保护", fee.Replace("GOTO @Pay", "GAMEGOLD - 100\nGOTO @Pay"), false);

        const string pickup = "[@Main]\n#IF\nNOT CHECKCONTAINSTEXT <$G_CURRTEMNAME> ";
        const string feedback = "\n#ACT\nMESSAGEBOX 条件成立\nBREAK";
        Space("单独的全角空格保留原否定条件", pickup + "\u3000" + feedback, true);
        Space("普通行尾空格不作为实参", pickup + "  " + feedback, false);
        Space("带奖励的原拾取页仍停用", pickup + "\u3000\n#ACT\nGAMEPOINT + 10\nBREAK", true, stop: true);

        void Inspect(string title, string text, bool et, bool convert)
        {
            File.WriteAllText(file, text, Samples.Gbk);
            var scan = Scanner.Scan(root, etItemAttributes: et);
            var result = scan.Findings.Single(row => row.Name == "CHECKITEMADDVALUE");
            check(title, convert ? result.Outcome == Outcome.Auto && result.After == "ETCHECKBOXLUCK 3 = 0"
                : result.Outcome == Outcome.No, result.Note);
        }

        void Fee(string title, string text, bool convert)
        {
            File.WriteAllText(file, text, Samples.Gbk);
            var scan = Scanner.Scan(root, etItemAttributes: true);
            var result = scan.Findings.Single(row => row.Name == "CHECKITEMADDVALUE");
            check(title, convert
                ? result.Outcome == Outcome.Auto && result.After == "ETCHECKBOXLUCK 3 < 10" &&
                    scan.Stopped.Any(page => page.Page == "[@Pay]")
                : result.Outcome == Outcome.No, result.Note);
        }

        void Space(string title, string text, bool convert, bool stop = false)
        {
            File.WriteAllText(file, text, Samples.Gbk);
            var scan = Scanner.Scan(root, etItemAttributes: true);
            var result = scan.Findings.Single(row => row.Name == "CHECKCONTAINSTEXT");
            check(title, convert
                ? result.Outcome == Outcome.Auto && result.After == "NOT CHECKCONTAINSTEXT <$G_CURRTEMNAME> \"\u3000\"" &&
                    scan.Stopped.Any(page => page.Page == "[@Main]") == stop
                : result.Outcome == Outcome.No, result.Note);
        }
    }
}
