// SPDX-License-Identifier: GPL-3.0-only

namespace GomImportCheck.Tests;

internal static class EtThirdStoragePageTests
{
    public static void Run(string work, Action<string, bool, string> check)
    {
        string root = ImportSamples.Version(Path.Combine(work, "第三仓库样例"));
        string file = Path.Combine(root, "Mir200", "Envir", "Market_Def", "仓库-3.txt");
        const string second = "SETSTORAGEOPEN 20130801 20130802 20130803 20130804 2 20130806 20130807 20130808 1 20130810";
        const string third = "SETSTORAGEOPEN 20130801 20130802 20130803 20130804 3 20130806 20130807 20130808 1 20130810";
        const string before = "[@Main]\n#IF\nCHECKLEVELEX > 0\n#ACT\n";
        Inspect("同一免费动作连续开两页", second + "\n" + third, true, Outcome.Auto);
        Inspect("第三页单开仍停用", third, true, Outcome.No);
        Inspect("同页涉及收费仍停用", second + "\n" + third + "\nTAKECREDIT 1", true, Outcome.No);
        Inspect("隔了一条动作时第三页仍停用", second + "\nMOV U1 2\n" + third, true, Outcome.No);
        Inspect("未选择 ET 时保留拒绝", second + "\n" + third, false, Outcome.No);
        Inspect("关闭第三页仍停用", second + "\n" + third.Replace("1 20130810", "0 20130810"), true, Outcome.No);

        void Inspect(string title, string body, bool et, Outcome expected)
        {
            string last = body.Split('\n').Last(line => line.StartsWith("SETSTORAGEOPEN", StringComparison.Ordinal));
            File.WriteAllText(file, before + body, Samples.Gbk);
            var scan = Scanner.Scan(root, etItemAttributes: et);
            var result = scan.Findings.Single(row => row.Name == "SETSTORAGEOPEN" && row.Before == last);
            check(title, result.Outcome == expected &&
                (expected != Outcome.Auto || result.After == "SETSTORAGEOPEN 3 1"), result.Note);
        }
    }
}
