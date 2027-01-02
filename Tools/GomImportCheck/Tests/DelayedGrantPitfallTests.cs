namespace GomImportCheck.Tests;

internal static class DelayedGrantPitfallTests
{
    public static void Run(string work, Action<string, bool, string> check)
    {
        string root = Path.Combine(work, "延迟提示样例");
        Samples.Create(root);
        var version = new GameVersion(root);
        var scanned = new ScanResult { Version = version, Database = new GomDatabase(version) };
        scanned.Output["Envir/NPCs/样例.txt"] = """
            [@先到账]
            #ACT
            GIVECREDIT 100
            DELAYGOTO 5 @补血魔

            [@补血魔]
            #ACT
            GIVEHP 100
            GIVEMP 50

            [@晚发物]
            #ACT
            DELAYGOTO 3 @给实物

            [@给实物]
            #ACT
            GIVE 样例药 1

            [@晚发币]
            #ACT
            DELAYGOTO 3 @给元宝

            [@给元宝]
            #ACT
            GIVECREDIT 100

            [@付费晚恢复]
            #ACT
            TAKECREDIT 100
            DELAYGOTO 5 @补血魔
            """;
        var pages = Pitfalls.Find(scanned).Where(f => f.What == "等几秒再发货")
            .Select(f => f.Page).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string seen = string.Join("、", pages);
        check("奖励已到账后仅延迟恢复血魔，不报延迟发货", !pages.Contains("[@先到账]"), seen);
        check("延迟给物品仍报告", pages.Contains("[@晚发物]"), seen);
        check("延迟给元宝仍报告", pages.Contains("[@晚发币]"), seen);
        check("已扣款才延迟恢复血魔，仍报告", pages.Contains("[@付费晚恢复]"), seen);
    }
}
