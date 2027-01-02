namespace GomImportCheck.Tests;

internal static class TooltipButtonAuditTests
{
    public static void Run(string work, Action<string, bool, string> check)
    {
        string root = Path.Combine(work, "提示按钮样例");
        Samples.Create(root);
        var version = new GameVersion(root);
        var scanned = new ScanResult { Version = version, Database = new GomDatabase(version) };
        scanned.Output["Envir/NPCs/两种按钮.txt"] = """
            [@main]
            #SAY
            <Text|x=9|y=18|text=＜兑换材料｜1 份^需要仓位^/@确认＞>
            <Text|x=9|y=32|tips=一份^直接兑换|text=领取|link=@领取>
            <Text|x=9|y=48|text=价格说明：一份/@原说明＞
            ;<Text|x=9|y=64|text=＜备用｜不会显示^/@备用＞>
            #ELSESAY
            <Text|x=9|y=80|text=＜继续｜说明^/~@继续＞>
            #ACT
            LOCALMESSAGE "＜普通消息｜内容/@消息＞" Hint
            """;
        scanned.Output["Envir/QuestDiary/文字.txt"] = """
            [@共享文字]
            #SAY
            <Text|x=9|y=18|text=＜说明｜内容/@说明＞>
            """;
        var got = Pitfalls.Find(scanned).Where(pit => pit.What == "提示中的按钮成了文字").ToList();
        string details = string.Join("、", got.Select(pit => pit.Text));
        check("支付入口的字样被写进提示时报告实际标签",
            got.Any(pit => pit.File == "NPCs/两种按钮.txt" && pit.Page == "[@main]" && pit.Text == "@确认"), details);
        check("条件失败时显示的老式链接也核对", got.Any(pit => pit.Text == "~@继续"), details);
        check("实际 link、普通文字、注释和命令不会误报", got.Count == 2 &&
            got.All(pit => pit.File == "NPCs/两种按钮.txt"), details);
    }
}
