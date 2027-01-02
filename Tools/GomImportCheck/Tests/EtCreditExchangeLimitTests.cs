// SPDX-License-Identifier: GPL-3.0-only

namespace GomImportCheck.Tests;

internal static class EtCreditExchangeLimitTests
{
    internal static void Run(string folder, Action<string, bool, string> check)
    {
        string root = Path.Combine(folder, "兑换样例");
        Samples.Create(root);
        string file = Path.Combine(root, "Mir200", "Envir", "Market_Def", "游戏兑换-3.txt");

        const string script = """
            [@Main]
            #IF
            CHECKGAMEPOINT < 7
            #ACT
            MESSAGEBOX 样例点数不足。
            BREAK
            #IF
            CHECKGAMEPOINT > 6
            #ACT
            GAMEPOINT - 7
            GAMEGOLD + 321
            MESSAGEBOX 样例兑换完成。
            BREAK
            """;
        const string guard = "CHECKCREDIT > 4294966974";
        string converted = Read(script);
        check("固定兑换在扣除之前加元宝空间判断",
            converted.Contains($"CHECKGAMEPOINT > 6\r\n{guard}\r\n#ACT\r\n") &&
            converted.IndexOf(guard, StringComparison.Ordinal) < converted.IndexOf("GAMEPOINT - 7", StringComparison.Ordinal) &&
            converted.Contains("GIVECREDIT 321"), converted);

        string inclusive = Read(script.Replace("CHECKGAMEPOINT > 6", "CHECKGAMEPOINT >= 7"));
        check("足额判断用大于等于时仍保护", inclusive.Contains(guard), inclusive);

        string existing = Read(script.Replace("CHECKGAMEPOINT > 6", $"CHECKGAMEPOINT > 6\r\n{guard}"));
        check("已有元宝条件不追加", existing.Split(guard).Length == 2, existing);
        string dynamicGrant = Read(script.Replace("GAMEGOLD + 321", "GAMEGOLD + <$STR(U1)>"));
        check("变量金额不推断", !dynamicGrant.Contains("CHECKCREDIT >"), dynamicGrant);
        string secondAction = Read(script.Replace("GAMEGOLD + 321", "GAMEGOLD + 321\r\nGAMEGOLD + 20"));
        check("复合交易不追加判断", !secondAction.Contains("CHECKCREDIT >"), secondAction);
        string differentFee = Read(script.Replace("CHECKGAMEPOINT > 6", "CHECKGAMEPOINT > 4"));
        check("足额条件与扣费不合时不自动改", !differentFee.Contains("CHECKCREDIT >"), differentFee);
        string otherProfile = Read(script, false);
        check("默认转换规则保持原行为", !otherProfile.Contains("CHECKCREDIT >"), otherProfile);

        string Read(string contents, bool et = true)
        {
            File.WriteAllText(file, contents, Samples.Gbk);
            return Scanner.Scan(root, etItemAttributes: et).Output["Envir/NPCs/游戏兑换-3.txt"];
        }
    }
}
