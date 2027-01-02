using Server.MirEnvir;

namespace GomImportCheck.Tests;

internal static class InputCallbackAuditTests
{
    public static void Run(Action<string, bool, string> check)
    {
        using var engine = new Engine();
        const string entry = """
            [@Main]
            #SAY
            <缺少/@@InputString8(测试标题)>
            <重复/@@INPUTSTRING8>
            <本地/@@InputInteger12>
            <旧式/@@InputString7>
            ;<注释/@@InputString9>
            <另一段/@菜单>
            [@InputInteger12]
            #ACT
            BREAK
            [@@InputString7]
            #ACT
            BREAK
            [@菜单]
            #INCLUDE [QuestDiary\共享.txt] @菜单
            [@InputInteger5]
            #INCLUDE [QuestDiary\共享.txt] @处理
            """;
        File.WriteAllText(Path.Combine(engine.EnvirFolder, "NPCs", "样例.txt"), entry, Samples.Utf8);
        File.WriteAllText(Path.Combine(engine.EnvirFolder, "NPCs", "另一个.txt"), """
            [@Main]
            #SAY
            <本地/@@InputString8>
            [@InputString8]
            #ACT
            BREAK
            """, Samples.Utf8);
        string diary = Path.Combine(engine.EnvirFolder, "QuestDiary");
        Directory.CreateDirectory(diary);
        File.WriteAllText(Path.Combine(diary, "共享.txt"), """
            [@菜单]
            {
            #INCLUDE [QuestDiary\明细.txt] @按钮
            }
            [@处理]
            {
            #ACT
            BREAK
            }
            [@InputString6]
            {
            #ACT
            BREAK
            }
            """, Samples.Utf8);
        File.WriteAllText(Path.Combine(diary, "明细.txt"), """
            [@按钮]
            {
            #SAY
            <仍缺少/@@InputString6>
            <已安装/@@InputInteger5>
            }
            """, Samples.Utf8);
        var own = engine.Load("样例", false);
        var other = engine.Load("另一个", false);
        var scripts = Envir.Main.Scripts.Values;
        var samplePages = scripts.Single(s => s.FileName == "样例").NPCPages;
        var faults = Pitfalls.InputCallbacks("NPCs/样例.txt", samplePages).ToList();
        string labels = string.Join("、", faults.Select(f => f.Text));

        check("样例全部用引擎载入", own.Messages.Count == 0 && other.Messages.Count == 0 && own.Pages >= 5,
            string.Join("、", own.Messages.Concat(other.Messages)));
        check("缺回调的重复按钮只报一次，且省去提示文字",
            faults.Count(f => f.Page.Equals("[@main]", StringComparison.OrdinalIgnoreCase) &&
                f.Text.Equals("@InputString8", StringComparison.OrdinalIgnoreCase)) == 1, labels);
        check("别的 NPC 同名回调不替代本 NPC",
            !Pitfalls.InputCallbacks("NPCs/另一个.txt", scripts.Single(s => s.FileName == "另一个").NPCPages).Any() &&
            faults.Any(f => f.Text.Equals("@InputString8", StringComparison.OrdinalIgnoreCase)), labels);
        check("本地数字回调和旧式回调都可用", !faults.Any(f => f.Text.EndsWith("12") || f.Text.EndsWith("7")), labels);
        check("注释里的按钮不检查", !faults.Any(f => f.Text.EndsWith("9")), labels);
        check("嵌套引用里的按钮应检查，日记中未挂载的同名回调无效",
            faults.Any(f => f.Page == "[@菜单]" && f.Text.Equals("@InputString6", StringComparison.OrdinalIgnoreCase)), labels);
        check("通过引用挂载到当前 NPC 的回调可用", !faults.Any(f => f.Text.EndsWith("5")) && faults.Count == 2, labels);
    }
}
