namespace GomImportCheck.Tests;

internal static class HeadIconTests
{
    public static void Run(string work, Action<string, bool, string> check)
    {
        string version = ImportSamples.Version(Path.Combine(work, "头顶图标"));
        string folder = Path.Combine(version, "Mir200", "Envir");
        string script = Path.Combine(folder, "Market_Def", "样例店-3.txt");
        string table = Path.Combine(folder, DialogPictures.ListFile);
        File.WriteAllLines(table, ["Prguse.wil", "", @"Data\Title.lib", "UI_32bit.wzl", "未知|文件.wil", "SampleMotion.PAK"], Samples.Gbk);
        string[] commands =
        [
            "sEtIcon 0 2 7", "SETICON 0 0 0", "SETICON 9 3 65535", "SETICON 0 -1",
            "SETICON 0 1 7", "SETICON 0 10 1", "SETICON 0 4 1", "SETICON 0 1", "SETICON 0 -2",
            "SETICON 0 -1 3", "SETICON 10 2 3", "SETICON -1 2 3", "SETICON 2 3 -1",
            "SETICON 0 0 65536", "SETICON 2 N1 3", "SETICON 2 3 7 0", "SETICON 0 3 1 30 -30 3",
            "SETICON 0 3 1 30 -30 3 1", "SETICON 1 0 3.5", "SETICON 1 0 1x", "SETICON 0 0 2 0 0",
            "SETICON 1 5 3 8 -11 5 0 150 0", "SETICON 0 5 65535 0 0 2", "SETICON 0 5 1 0 0 2 0 0",
            "SETICON 0 5 1 0 0 2 0 150 1", "SETICON 0 5 1 0 0 2 0 150 0 1"
        ];
        File.WriteAllLines(script, ["[@main]", "#ACT", .. commands], Samples.Gbk);
        var before = File.ReadAllBytes(script);
        var list = File.ReadAllBytes(table);
        var scan = Scanner.Scan(version);
        Finding? At(int number) => scan.Findings.SingleOrDefault(f => f.File.EndsWith("样例店-3.txt") &&
            f.Name == "SETICON" && f.Line == number + 3);
        void Verify(string title, bool good, string detail = "") => check("头顶图标：" + title, good, detail);
        Verify("库号按原行取文件名", At(0) is { Outcome: Outcome.Auto, After: "SETICON 0 LIB:Title 7" });
        Verify("同位换图且图号零有效", At(1) is { Outcome: Outcome.Auto, After: "SETICON 0 LIB:Prguse 0" });
        Verify("最大位置和图号", At(2) is { Outcome: Outcome.Auto, After: "SETICON 9 LIB:UI_32bit 65535" });
        Verify("清除不需要图库", At(3) is { Outcome: Outcome.Ok });
        Verify("空行仍占一个库号，标出顺序表原行", At(4)?.Note.Contains("EffectImageList.txt 第 2 行") == true);
        Verify("只填横向偏移时其余参数按默认值", At(15) is { Outcome: Outcome.Auto, After: "SETICON 2 LIB:UI_32bit 7 0 0 1 0 300" });
        Verify("保留动画与负偏移", At(16) is { Outcome: Outcome.Auto, After: "SETICON 0 LIB:UI_32bit 1 30 -30 3 0 300" });
        Verify("保留显式的零偏移", At(20) is { Outcome: Outcome.Auto, After: "SETICON 0 LIB:Prguse 2 0 0 1 0 300" });
        Verify("PAK 只取库名，保留图号、帧数和间隔", At(21) is { Outcome: Outcome.Auto, After: "SETICON 1 LIB:SampleMotion 3 8 -11 5 0 150" });
        foreach (int i in Enumerable.Range(4, commands.Length - 4).Except([15, 16, 20, 21]))
            Verify($"第 {i + 3} 行保留待核", At(i) is { Outcome: Outcome.No, Note.Length: > 0 }, commands[i]);
        Verify("源文件未改写", before.SequenceEqual(File.ReadAllBytes(script)) && list.SequenceEqual(File.ReadAllBytes(table)));

        using var engine = new Engine();
        var standalone = new Rewriter(engine, []);
        Verify("没给表不猜库名", standalone.Line("SETICON 0 0 1", false) is { Outcome: Outcome.No } issue &&
            issue.Note.Contains(DialogPictures.ListFile));
        Verify("清除不依赖表", standalone.Line("SETICON 7 -1", false).Outcome == Outcome.Ok);
        Verify("定时脚本没有玩家", standalone.Line("SETICON 2 -1", false, true).Outcome == Outcome.No);
    }
}
