namespace GomImportCheck.Tests;

internal static class RankNameTests
{
    public static void Run(string work, Action<string, bool, string> check)
    {
        string version = ImportSamples.Version(Path.Combine(work, "名字装饰"));
        string file = Path.Combine(version, "Mir200", "Envir", "Market_Def", "样例店-3.txt");
        string[] commands =
        [
            "SETRANKLEVELNAME [王者]%s", @"setranklevelname %S\等级:<$LEVEL>\转生:<$RELEVEL>·战绩:<$STR(U7)>",
            "SETRANKLEVELNAME <$TITLE>%s·<$REBIRTH>", "SETRANKLEVELNAME %s",
            @"SETRANKLEVELNAME %s\爆率:<$KILLMONBURSTRATE>",
            "SETRANKLEVELNAME", "SETRANKLEVELNAME 甲", "SETRANKLEVELNAME %S%s", "SETRANKLEVELNAME %d%s",
            "SETRANKLEVELNAME %s 乙", "SETRANKLEVELNAME %s<$没认出的参数>", "SETRANKLEVELNAME %s<$STR(G3)>",
            "SETRANKLEVELNAME <$STR(U10000)>%s", "SETRANKLEVELNAME <$STR(U1)%s", "SETRANKLEVELNAME %s%INPUTSTR",
            "SETRANKLEVELNAME %s<$USERNAME>", "SETRANKLEVELNAME %s<$STR(T1)>"
        ];
        File.WriteAllLines(file, ["[@main]", "#ACT", .. commands], Samples.Gbk);
        byte[] source = File.ReadAllBytes(file);
        var scan = Scanner.Scan(version);
        for (int i = 0; i < commands.Length; i++)
        {
            var found = scan.Findings.SingleOrDefault(f => f.File.EndsWith("样例店-3.txt") &&
                f.Line == i + 3 && f.Name == "SETRANKLEVELNAME");
            check($"名字格式第 {i + 3} 行", i < 5 ? found?.Outcome is Outcome.Ok or Outcome.Auto :
                found is { Outcome: Outcome.No, Note.Length: > 0 }, $"{commands[i]} 得到 {found?.Outcome} {found?.Note}");
        }
        check("保留原始版本", source.SequenceEqual(File.ReadAllBytes(file)), file);
        using var engine = new Engine();
        var rewrite = new Rewriter(engine, []);
        check("不赠送或佩戴称号", rewrite.Line(commands[0], false).Lines.SequenceEqual([commands[0]]), commands[0]);
        check("定时脚本里没有玩家", rewrite.Line(commands[3], false, true).Outcome == Outcome.No, commands[3]);
    }
}