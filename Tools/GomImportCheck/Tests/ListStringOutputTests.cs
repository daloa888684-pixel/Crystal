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
}
