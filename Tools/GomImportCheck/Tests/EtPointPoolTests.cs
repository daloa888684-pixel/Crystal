// SPDX-License-Identifier: GPL-3.0-only

using GomImportCheck.Import;

namespace GomImportCheck.Tests;

internal static class EtPointPoolTests
{
    public static void Run(string work, Action<string, bool, string> check)
    {
        string root = ImportSamples.Version(Path.Combine(work, "样例奖池版本"));
        string engine = ImportSamples.Server(Path.Combine(work, "样例奖池底板"));
        string sourceFile = Path.Combine(root, "Mir200", "Envir", "Market_Def", "样例奖池-3.txt");
        string configFile = Path.Combine(engine, "Configs", "Currencies.ini");
        const string source = """
            [@main]
            #SAY
            <领取/@领奖>

            [@领奖]
            #IF
            EQUAL G99 0
            CHKTIME 22:00 22:59
            CHECKCALC <$TIME(mm)> >= 25
            CHECKMAPHUMANCOUNT 3 < 2
            #ACT
            MOV A99 <$USERNAME>
            MOV G99 1
            GAMEPOINT + <$STR(G497)>
            LOCALMESSAGE "领取成功" System
            MOV G497 0
            BREAK
            """;

        var (normal, facts) = Read("一般奖池", source, "1000");
        const string guard = "CHECKGAMEPOINT > <$STR(N9900)>";
        check("空奖池和少一空间均在标记及发放前拦住",
            normal.Contains("NOT LARGE G497 0") && normal.Contains("MOV N9900 1000") &&
            normal.Contains("DEC N9900 <$STR(G497)>") && normal.IndexOf(guard, StringComparison.Ordinal) >= 0 &&
            normal.IndexOf(guard, StringComparison.Ordinal) < normal.IndexOf("MOV G99 1", StringComparison.Ordinal), normal);
        check("原有时段、地图人数、奖池清空和发奖值保留且可载入",
            normal.Contains("CHKTIME 22:00 22:59") && normal.Contains("CHECKMAPHUMANCOUNT 3 < 2") &&
            normal.Contains("GAMEPOINT + <$STR(G497)>") && normal.Contains("MOV G497 0") &&
            !facts.LoadProblems.Any(row => row.File == "样例奖池-3"), normal);

        var (reserved, _) = Read("编号已占用", source.Replace("#SAY", "#ACT\r\nMOV N9900 4\r\n#SAY"), "1000");
        check("不覆盖其他脚本已有的临时编号",
            reserved.Contains("MOV N9900 4") && reserved.Contains("DEC N9901 <$STR(G497)>"), reserved);
        var (twoMoves, _) = Read("另有交易", source.Replace("LOCALMESSAGE", "TAKECREDIT 100\r\nLOCALMESSAGE"), "1000");
        check("领取后还会扣款的复合流程不自动套用", !twoMoves.Contains("DEC N9900"), twoMoves);
        var (shared, _) = Read("同一变量", source.Replace("G497", "G99"), "1000");
        check("同一变量同时当标记和奖池时不自动套用", !shared.Contains("DEC N9900"), shared);
        var (custom, _) = Read("已有空间检查", source.Replace("CHKTIME", "CHECKGAMEPOINT < 500\r\nCHKTIME"), "1000");
        check("已有泡点条件保留", custom.Contains("CHECKGAMEPOINT < 500") && !custom.Contains("DEC N9900"), custom);
        var (bad, invalid) = Read("无效上限", source, "错误");
        check("目标配置无效时报告并保持原页",
            !bad.Contains("DEC N9900") && invalid.Warnings.Any(warning => warning.Contains("Currency2.Maximum")), bad);
        var (plain, _) = Read("其他版本转换", source, "1000", false);
        check("普通模式和手动脚本费用范围不变", !plain.Contains("DEC N9900"), plain);

        (string Body, ScanResult Scan) Read(string label, string script, string maximum, bool et = true)
        {
            File.WriteAllText(sourceFile, script, Samples.Gbk);
            File.WriteAllText(configFile, $"[Currency2]\r\nMaximum={maximum}\r\n");
            var trial = Importer.Run(new() { Version = root, Server = engine, Output = Path.Combine(work, label),
                Trial = true, EtItemAttributes = et });
            return (trial.Scan.Output["Envir/NPCs/样例奖池-3.txt"], trial.Scan);
        }
    }
}
