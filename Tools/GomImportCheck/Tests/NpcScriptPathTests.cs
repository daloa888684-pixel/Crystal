namespace GomImportCheck.Tests;

internal static class NpcScriptPathTests
{
    public static void Run(string work, Action<string, bool, string> check)
    {
        string version = Path.Combine(work, "NPC 路径样例");
        Samples.Create(version);
        string envir = Path.Combine(version, "Mir200", "Envir");

        File.AppendAllText(Path.Combine(envir, "Merchant.txt"), """

            城内\货商 3 32 30 有地图专用店 0 12 0
            城内\货商 0 100 101 用通用店 0 12 0
            城内/货商 3 33 31 正斜杠 0 12 0
            城内\空柜 3 35 32 真缺文件 0 12 0
            """, Samples.Gbk);
        File.WriteAllText(Path.Combine(envir, "Npcs.txt"), @"村外\引导 0 3 41 42 0 13" + Environment.NewLine, Samples.Gbk);
        Put("Market_Def/城内/货商-3.txt", 131);
        Put("Market_Def/城内/货商.txt", 117);
        Put("Npc_def/村外/引导-3.txt", 103);

        var scanned = Scanner.Scan(version);
        string npcs = scanned.Output["导入用/NPC.csv"];
        check("商人路径识别反斜杠和地图专用脚本，保留原价倍率",
            npcs.Contains(",城内\\货商-3,3,32,30,有地图专用店,12,131,", StringComparison.Ordinal), npcs);
        check("地图专用脚本缺失时采用同目录通用页及价倍率",
            npcs.Contains(",城内\\货商,0,100,101,用通用店,12,117,", StringComparison.Ordinal), npcs);
        check("已统一的正斜杠仍指向相同脚本", npcs.Contains(",城内\\货商-3,3,33,31,正斜杠,12,131,",
            StringComparison.Ordinal), npcs);
        check("普通 NPC 保留所属目录及价倍率",
            npcs.Contains(",Npc_def\\村外\\引导-3,3,41,42,村外\\引导,13,103,", StringComparison.Ordinal), npcs);
        var pathMissing = scanned.Missing.Where(row => row.Kind == "脚本文件" && row.Name.Contains("城内")).ToArray();
        check("同目录缺失报告只留下确实不存在的脚本",
            pathMissing.Length == 1 && pathMissing[0].Name == "Market_Def/城内/空柜-3.txt",
            string.Join("、", pathMissing.Select(row => row.Name)));
        check("商人和普通 NPC 对照能关联实际载入原页",
            new[] { "Market_Def/城内/货商-3.txt", "Market_Def/城内/货商.txt", "Npc_def/村外/引导-3.txt" }
                .All(scanned.Sources.Interactive.Contains), string.Join("、", scanned.Sources.Interactive));

        void Put(string relative, int rate)
        {
            string file = Path.Combine(envir, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, $"%{rate}\r\n[@main]\r\n#SAY\r\n这是自行编写的样例页。\r\n", Samples.Gbk);
        }
    }
}
