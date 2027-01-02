namespace GomImportCheck.Tests;

internal static class ListStringOutputTests
{
    public static void Run(Action<string, bool, string> check)
    {
        using var engine = new Engine();
        var rewriter = new Rewriter(engine, []);
        const string read = @"GETLISTSTRING ..\QuestDiary\样例.txt ";
        var cases = new (string Input, string Expected, Outcome Outcome)[]
        {
            ("0 <$GLOBAL(样例姓名)> <$GLOBAL(样例积分)>", "0 GLOBAL 样例姓名 GLOBAL 样例积分", Outcome.Auto),
            ("1 <$HUMAN(玩家消息)>", "1 HUMAN 玩家消息", Outcome.Auto),
            ("2 T7 U8", "2 T7 U8", Outcome.Ok),
            ("3 GLOBAL 样例姓名 GLOBAL 样例积分", "3 GLOBAL 样例姓名 GLOBAL 样例积分", Outcome.Ok),
            ("4 <$GLOBAL(动态<$STR(A1)>)> <$GLOBAL(样例积分)>", "", Outcome.No),
            ("5 <$GLOBAL()> <$GLOBAL(样例积分)>", "", Outcome.No)
        };

        foreach (var example in cases)
        {
            var rewrite = rewriter.Line(read + example.Input, false);
            var expected = example.Outcome == Outcome.No ? Array.Empty<string>() : [read + example.Expected];
            check(example.Input, rewrite.Outcome == example.Outcome && rewrite.Lines.SequenceEqual(expected), rewrite.Note);
        }
    }

    public static void Clear(string work, Action<string, bool, string> check)
    {
        string version = ImportSamples.Version(Path.Combine(work, "名单空行"));
        string file = Path.Combine(version, "Mir200", "Envir", "Market_Def", "样例店-3.txt");
        string[] lines =
        [
            "[@Main]", "#ACT",
            "VAR String GLOBAL 榜单文字", "VAR Integer GLOBAL 榜单整数",
            "VAR String GLOBAL 类型重复", "VAR Integer GLOBAL 类型重复", ";VAR String GLOBAL 注释掉的文字",
            "CALCVAR GLOBAL 榜单文字 =", "CALCVAR GLOBAL 榜单整数 =", "CALCVAR GLOBAL 无声明的名字 =",
            "CALCVAR GLOBAL 类型重复 =", "CALCVAR GLOBAL 注释掉的文字 =", "CALCVAR GLOBAL 榜单整数 = 0",
            "#SAY", "VAR String GLOBAL 对话里举的例子", "#ACT", "CALCVAR GLOBAL 对话里举的例子 ="
        ];
        File.WriteAllLines(file, lines, Samples.Gbk);
        var scan = Scanner.Scan(version);
        foreach (var row in scan.Findings.Where(row => row.File.EndsWith("样例店-3.txt") && row.Name == "CALCVAR"))
        {
            bool correct = row.Line switch
            {
                8 => row.Outcome == Outcome.Auto && row.After == "CALCVAR GLOBAL 榜单文字 = \"\"",
                13 => row.Outcome == Outcome.Ok,
                _ => row.Outcome == Outcome.No,
            };
            check($"空值赋写第 {row.Line} 行", correct, row.Note);
        }
        check("本批空值场景共七条", scan.Findings.Count(row => row.File.EndsWith("样例店-3.txt") && row.Name == "CALCVAR") == 7, file);
    }
}
