// SPDX-License-Identifier: GPL-3.0-only

using GomImportCheck.Import;

namespace GomImportCheck.Tests;

internal static class EtPointRecyclingLimitTests
{
    internal static void Run(string folder, Action<string, bool, string> check)
    {
        string root = ImportSamples.Version(Path.Combine(folder, "样例回收版本"));
        string engine = ImportSamples.Server(Path.Combine(folder, "样例回收底板"));
        string scriptFile = Path.Combine(root, "Mir200", "Envir", "Market_Def", "样例回收-3.txt");
        string currencyFile = Path.Combine(engine, "Configs", "Currencies.ini");
        const string source = """
            [@Main]
            #IF
            CHECKITEM 木剑 1
            #ACT
            TAKE 木剑 1
            GAMEPOINT + 37
            LOCALMESSAGE "已回收" Hint
            BREAK
            #ELSEACT
            MESSAGEBOX 没找到原物。
            BREAK
            """;

        var (normal, _) = Read("配置一", source, "1000");
        const string guard = "CHECKGAMEPOINT > 963";
        check("按目标泡点上限在扣原物前判断容量",
            normal.Contains($"CHECKITEM 木剑 1\r\n{guard}\r\n#ACT\r\n") &&
            normal.IndexOf(guard, StringComparison.Ordinal) < normal.IndexOf("TAKE 木剑 1", StringComparison.Ordinal) &&
            normal.Contains("GAMEPOINT + 37"), normal);

        var (tooLarge, _) = Read("配置二", source, "20");
        check("单笔奖励本身就超上限时拦截", tooLarge.Contains("CHECKGAMEPOINT >= 0"), tooLarge);

        var (customized, _) = Read("已有泡点条件", source.Replace("CHECKITEM 木剑 1", "CHECKITEM 木剑 1\r\nCHECKGAMEPOINT > 555"), "1000");
        check("已有泡点条件保留原样", customized.Contains("CHECKGAMEPOINT > 555") && !customized.Contains(guard), customized);
        var (compound, _) = Read("还有另一笔", source.Replace("GAMEPOINT + 37", "GAMEPOINT + 37\r\nGAMEPOINT + 20"), "1000");
        check("复合处理不自动加限制", !compound.Contains("CHECKGAMEPOINT"), compound);
        var (mismatch, _) = Read("不同物品数量", source.Replace("TAKE 木剑 1", "TAKE 木剑 2"), "1000");
        check("检查和取物数量不同不套用", !mismatch.Contains("CHECKGAMEPOINT"), mismatch);
        var (invalid, scan) = Read("无效上限", source, "错误");
        check("无效目标上限留核对提示", !invalid.Contains("CHECKGAMEPOINT") &&
            scan.Warnings.Any(message => message.Contains("Currency2.Maximum", StringComparison.Ordinal)), invalid);
        var (unlinked, _) = Read("未连接的页面", source.Replace("[@Main]", "[@旧回收]"), "1000");
        check("没有启用入口的旧页不主动介入", !unlinked.Contains("CHECKGAMEPOINT"), unlinked);
        var (regular, _) = Read("一般转换", source, "1000", false);
        check("一般转换保留原行为", !regular.Contains("CHECKGAMEPOINT"), regular);

        (string Output, ScanResult Scan) Read(string label, string script, string maximum, bool et = true)
        {
            File.WriteAllText(scriptFile, script, Samples.Gbk);
            File.WriteAllText(currencyFile, $"[Currency2]\r\nMaximum={maximum}\r\n");
            var trial = Importer.Run(new() { Version = root, Server = engine, Output = Path.Combine(folder, label),
                Trial = true, EtItemAttributes = et });
            return (trial.Scan.Output["Envir/NPCs/样例回收-3.txt"], trial.Scan);
        }
    }
}
