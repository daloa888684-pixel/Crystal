namespace GomImportCheck.Tests;

internal static class DiaryDisplayJumpTests
{
    internal static void Run(string folder, Action<string, bool, string> check)
    {
        string version = Path.Combine(folder, "调用页版本");
        Samples.Create(version);
        string envir = Path.Combine(version, "Mir200", "Envir");
        void Put(string name, string text) => File.WriteAllText(Path.Combine(envir, name), text, Samples.Gbk);

        Put("Market_Def/只读入口-3.txt", """
            [@Main]
            #ACT
            #CALL [\显示链.txt] @入口
            """);
        Put("Market_Def/重名入口-3.txt", """
            [@Main]
            #ACT
            #CALL [\显示链.txt] @入口

            [@展示]
            #SAY
            原有展示。
            """);
        Put("Market_Def/收费入口-3.txt", """
            [@Main]
            #ACT
            #CALL [\另一条链.txt] @收费入口
            """);
        Put("QuestDiary/显示链.txt", """
            [@入口]
            #ACT
            MOV N$查询行 1
            GOTO @读数

            [@读数]
            #IF
            CHECK [0] 0
            #ACT
            INC N$查询行 1
            GOTO @展示

            [@展示]
            #SAY
            查到<$STR(N$查询行)>条。
            """);
        Put("QuestDiary/另一条链.txt", """
            [@收费入口]
            #ACT
            GOTO @发货

            [@发货]
            #ACT
            GIVE 样例药 1
            """);

        var result = Scanner.Scan(version);
        string view = result.Output["Envir/NPCs/只读入口-3.txt"];
        string collision = result.Output["Envir/NPCs/重名入口-3.txt"];
        string reward = result.Output["Envir/NPCs/收费入口-3.txt"];
        check("同文件只读子页逐层引用", view.Contains("[@读数]\r\n#INCLUDE [QuestDiary\\显示链.txt] @读数") &&
            view.Contains("[@展示]\r\n#INCLUDE [QuestDiary\\显示链.txt] @展示"), "");
        check("保留原文件定位", result.Output["Envir/QuestDiary/显示链.txt"].Contains("GOTO @读数"), "");
        check("重名不拼进半条链", !collision.Contains("[@读数]") && collision.Contains("原有展示。"), "");
        check("有发放动作的子页不自动引入", !reward.Contains("[@发货]"), "");
    }
}
