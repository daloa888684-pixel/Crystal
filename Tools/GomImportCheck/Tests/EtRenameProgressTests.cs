// SPDX-License-Identifier: GPL-3.0-only

namespace GomImportCheck.Tests;

internal static class EtRenameProgressTests
{
    public static void Run(string work, Action<string, bool, string> check)
    {
        string root = ImportSamples.Version(Path.Combine(work, "改名进度样例"));
        string file = Path.Combine(root, "Mir200", "Envir", "Market_Def", "QFunction-0.txt");
        const string page = "[@ChangeingHumName]\n";
        Inspect("旧版只显示的进度页", "样例正在改名\n<关闭/@exit>", Outcome.Ok);
        Inspect("写明 #SAY 的进度页", "#SAY\n样例正在改名", Outcome.Ok);
        Inspect("有收费动作的进度页", "#ACT\nTAKECREDIT 1", Outcome.No);
        Inspect("带其他跳转的进度页", "样例正在改名\n<领取/@award>", Outcome.No);

        void Inspect(string title, string text, Outcome expected)
        {
            File.WriteAllText(file, page + text, Samples.Gbk);
            var scan = Scanner.Scan(root);
            var result = scan.Findings.Single(row => row.Name.Equals("@ChangeingHumName", StringComparison.OrdinalIgnoreCase));
            check(title, result.Outcome == expected, result.Note);
        }
    }
}
