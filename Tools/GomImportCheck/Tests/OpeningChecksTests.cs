using GomImportCheck.Import;
using Server.MirEnvir;

namespace GomImportCheck.Tests;

internal static class OpeningChecksTests
{
    public static void Run(string work, string server, Action<string, bool, string> check)
    {
        void Check(string what, bool ok) => check("开局核对：" + what, ok, "");
        var root = ImportSamples.Version(Path.Combine(work, "开局样例"));
        string mir = Path.Combine(root, "Mir200");
        void Write(string name, string text) => File.WriteAllText(Path.Combine(mir, "Envir", name), text, Samples.Gbk);
        void Home(string values) => File.WriteAllText(Path.Combine(mir, "!Setup.txt"), "[Setup]\n" + values, Samples.Gbk);
        int round = 0;
        ImportResult Run(StartChoice? selected = null, bool trial = true, bool keep = false)
        {
            var result = Importer.Run(new()
            {
                Version = root, Server = server, Output = Path.Combine(work, "开局核验" + ++round),
                SelectedStart = selected, Trial = trial, KeepWorld = keep
            });
            ImportReport.Write(result);
            return result;
        }
        string Report(ImportResult result) => File.ReadAllText(result.Report);
        const string points = ";多张图都有安全区\nN0 8 8 0 2\n3 30 30 0 5\n0 20 20 0 3\n3 20 20 0 3\nK01 5 6 0 2\n3 15 15 0 2\n0 29 31 0 3\n";
        Write("StartPoint.txt", points);
        Home("HomeMap=3\nHomeX=31\nHomeY=30\n");
        var scan = Scanner.Scan(root);
        string maps = scan.Output["导入用/MapInfo.txt"];
        Check("七处只留一个出生区", maps.Split("STARTZONE(").Length == 2 &&
            maps.Contains("STARTZONE(3,5,30,30)") && maps.Split("SAFEZONE(").Length == 7);
        var result = Run(trial: false);
        Check("回城位置落入唯一安全区", result.Checks.Applied is { Map: "3", X: 30, Y: 30 } &&
            result.Checks.Choices.Count == 7 && Report(result).Contains("其他 6 处仍是安全区"));
        using (var engine = new Engine())
        {
            File.Copy(Path.Combine(result.TestServer, "Server.MirDB"), Path.Combine(engine.Sandbox, "Server.MirDB"));
            Envir.Main.MagicInfoList.Clear();
            Envir.Main.LoadDB();
            var zones = Envir.Main.MapInfoList.SelectMany(m => m.SafeZones).ToList();
            Check("落盘只改出生标记，不丢其他安全区", zones.Count == 7 && zones.Count(z => z.StartPoint) == 1 &&
                zones.Any(z => z.StartPoint && z.Info.FileName == "3" && z.Location.X == 30 && z.Location.Y == 30 && z.Size == 5));
        }
        Home("");
        var unknown = Run(trial: false);
        Check("多处不明时不随机挑选或写出服务器", !ImportReport.Conclusion(unknown).Good && unknown.TestServer.Length == 0 &&
            unknown.Checks.Choices.Count == 7 && unknown.Checks.Choices[0].Source.Contains("第 2 行") &&
            Report(unknown).Contains("新角色出生点"));
        var chosen = unknown.Checks.Choices.FirstOrDefault(c => c.Map == "0" && c.X == 20);
        var selected = Run(chosen);
        Check("可改选其他地图", selected.Checks.Applied != null && selected.Checks.Applied == chosen && selected.Checks.CanStart);
        Write("StartPoint.txt", points.Replace("0 20 20", "0 21 20"));
        Check("试搬后坐标变了要重新核对", !Run(chosen).Checks.CanStart);
        Write("StartPoint.txt", "3 30 30 0 5\n0 99 88 0 2\n");
        Check("仅一处站得住", Run().Checks.Applied is { Map: "3", X: 30 });
        Write("StartPoint.txt", "3 30 30 0 5\n");
        var mixed = Run(keep: true);
        Check("加入已有世界保留原来的出生选择", mixed.Checks.CanStart && mixed.Checks.Applied == null);

        Home("HomeMap=3\nHomeX=31\nHomeY=30\n");
        Write("StartPoint.txt", "3 30 30 0 5\n3 32 30 0 5\n");
        Check("两处都覆盖回城点仍需选择", Run().Checks.NeedsStartChoice);
        Write("StartPoint.txt", "3 40000 30 0 5\n3 30 30 0 坏值\n3 31 30 0 65536\n3 30 30 0 5\n");
        var range = Run();
        Check("坐标和半径按原文件行号分别报错", range.Scan.BadLines.Where(b => b.File == "StartPoint.txt")
            .Select(b => b.Line).SequenceEqual([1, 2, 3]) && range.Checks.CanStart);
        Write("StartPoint.txt", "3 30 30 0 5\n");

        const string shop = "药材铺 3 32 30 . 0 12 0\n";
        Write("Merchant.txt", shop + "123 3 30 31 … 0 12 0\n");
        Write("Market_Def/药材铺-3.txt", "[@main]\n<补给/@buy>\n[@buy]\n挑选。\n[goods]\n样例药 100 1\n");
        Write("Market_Def/123-3.txt", "[@main]\n请进。\n");
        var names = Run();
        var npcs = names.Scan.Output["导入用/NPC.csv"];
        Check("只用实际对话对应的明确中文脚本名补空名", npcs.Contains(",32,30,药材铺,") && npcs.Contains(",30,31,…,") &&
            Report(names).Contains("Merchant.txt 第 2 行") && Report(names).Contains("名称待核"));
        Check("有实际购药入口", Report(names).Contains("已核到购药入口") && Report(names).Contains("样例药"));
        Write("Market_Def/药材铺-3.txt", "[@main]\n欢迎。\n; <买/@buy>\n[@buy]\n随便挑。\n[goods]\n样例药 100 1\n");
        Check("只有物品表和商城不算药铺", Report(Run()).Contains("未核到购药入口"));
        Write("Merchant.txt", shop + "药材铺 3 33 31 药材铺 0 12 0\n");
        var clash = Run();
        Check("与现有名字冲突时保留原名", clash.Scan.Output["导入用/NPC.csv"].Contains(",32,30,.,") &&
            Report(clash).Contains("名称待核"));
        Write("Market_Def/药材铺-3.txt", "[@main]\n<买/@buy>\n[@buy]\n随便挑。\n[goods]\n木剑 100 1\n");
        Check("只卖装备的商店不算药铺", Report(Run()).Contains("未核到购药入口"));
        const string indirect = "[@main]\n<看看/@菜单>\n[@菜单]\n<补药/@buy> <继续/@菜单>\n[@buy]\n请选。\n[goods]\n样例药 100 1\n";
        Write("Merchant.txt", shop);
        Write("Market_Def/药材铺-3.txt", indirect);
        Check("菜单有环仍只算一个入口", Run().Checks.Pharmacies.Count == 1);
        Write("Merchant.txt", shop.Replace(" 3 ", " 0 "));
        Write("Market_Def/药材铺-0.txt", indirect);
        Check("药铺在另一张图不能算作出生图补给", Run().Checks.Pharmacies.Count == 0);
        Write("Merchant.txt", shop);
        byte[] blocked = ImportSamples.Map(100, 100);
        blocked[52 + (32 * 100 + 30) * 12 + 1] = 0x80;
        File.WriteAllBytes(Path.Combine(mir, "Map", "3.map"), blocked);
        Check("只读检查时受阻的药铺不算可用入口", Scanner.Scan(root).Checks.Pharmacies.Count == 0);
        var fixedShop = Run();
        Check("试搬挪到可站处后才算补给", fixedShop.Checks.Pharmacies.Count == 1 &&
            fixedShop.Checks.Pharmacies.Examples.All(v => !v.Contains("（32,30）")) && fixedShop.Scan.Output["导入用/NPC.csv"].IndexOf(",32,30,", StringComparison.Ordinal) < 0);
    }
}
