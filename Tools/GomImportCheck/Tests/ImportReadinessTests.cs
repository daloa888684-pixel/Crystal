using GomImportCheck.Import;

namespace GomImportCheck.Tests;

internal static class ImportReadinessTests
{
    public static void Run(string work, string server, Action<string, bool, string> check)
    {
        void Check(string name, bool good, string note = "") => check("开服检查：" + name, good, note);
        OpeningChecksTests.Run(work, server, check);
        MappingChecksTests.Run(work, server, check);
        PlacementChecksTests.Run(work, server, check);
        ReferenceChecksTests.Run(work, server, check);
        var root = ImportSamples.Version(Path.Combine(work, "开服核对"));
        string Env(string file) => Path.Combine(root, "Mir200", "Envir", file);
        void Write(string file, string text) => File.WriteAllText(Env(file), text, Samples.Gbk);
        int round = 0;
        ImportResult Trial(StartChoice? chosen = null)
        {
            var r = Importer.Run(new() { Version = root, Server = server, SelectedStart = chosen, Output = Path.Combine(work, $"开服{++round}") });
            ImportReport.Write(r);
            return r;
        }

        var original = Trial();
        Check("缺一张支图仍可出生", ImportReport.Conclusion(original).Good && original.MissingMaps.SequenceEqual(["X9"]));
        Check("别名复用版本地图", original.MapFiles["K01"] == original.MapFiles["3"] && !original.Scan.BadLines.Any(b => b.Text.Contains("[K01|3")));
        Write("StartPoint.txt", "");
        var missing = Trial();
        var first = ImportReport.Conclusion(missing);
        Check("无出生点不能开服", !first.Good && first.Title.Contains("无法开服") && first.Text.Contains("StartPoint.txt"), first.Title);
        Write("StartPoint.txt", "3 190 180 0 4 0 0 0\n");
        var outside = ImportReport.Conclusion(Trial());
        Check("坐标越界时指出位置", !outside.Good && outside.Text.Contains("190") && outside.Text.Contains("180"), outside.Text);
        Write("StartPoint.txt", "X9 20 20 0 2 0 0 0\n");
        var absent = ImportReport.Conclusion(Trial());
        Check("出生图缺文件时说出地图名", !absent.Good && absent.Title.Contains("无法开服") && absent.Text.Contains("X9.map"), absent.Text);
        Write("StartPoint.txt", "3 30 30 0 5 0 0 0\n");
        File.AppendAllText(Env("Merchant.txt"), "路人 3 26 27 掌柜甲 0 12 0\n", Samples.Gbk);
        Write("Market_Def/样例店-3.txt", "[@main]\n<看看/@今日货架> <买东西/@buy> <走了/@exit>\n");
        var problems = Trial();
        string html = File.ReadAllText(problems.Report);
        Check("缺脚本定位到登记行和两种文件名", html.Contains("Merchant.txt 第 3 行") && html.Contains("路人-3.txt") && html.Contains("路人.txt"));
        Check("未落地的按钮指到原脚本原行", html.Contains("样例店-3.txt 第 2 行") && html.Contains("@今日货架"));
        Check("菜单引用、关闭和内置买卖不误报", original.Checks.Buttons.Count == 0 && original.Checks.Scripts.Count == 0 &&
            problems.Checks.Buttons.Count == 1 && !html.Contains("@exit 页不存在"));
        Write("Market_Def/路人.txt", "[@main]\n欢迎。\n");
        Write("Market_Def/样例店-3.txt", "[@main]\n<看看/@今日货架> <买东西/@buy> <走了/@exit>\n[@今日货架]\n到货了。\n");
        var fixedNpc = Trial();
        Check("无地图号的通用脚本和已补页面生效", fixedNpc.Checks.Scripts.Count == 0 && fixedNpc.Checks.Buttons.Count == 0);

        string map = Path.Combine(root, "Mir200", "Map", "3.map");
        byte[] wall = ImportSamples.Map(100, 100);
        void Block(int x, int y) => wall[52 + (x * 100 + y) * 12 + 1] = 0x80;
        Block(30, 30);
        File.WriteAllBytes(map, wall);
        var blocked = Trial();
        Check("墙上不能出生，建议改到安全区内", !ImportReport.Conclusion(blocked).Good &&
            blocked.Checks.Choices is [{ Map: "3" } nearby] && (nearby.X != 30 || nearby.Y != 30));
        var choice = blocked.Checks.Choices.FirstOrDefault();
        var accepted = Trial(choice);
        Check("采用建议要重新试搬", choice != null && accepted.Checks.Applied == choice && ImportReport.Conclusion(accepted).Good);
        if (choice != null) Block(choice.X, choice.Y);
        File.WriteAllBytes(map, wall);
        Check("旧建议不能套到换过的地图", !Trial(choice).Checks.CanStart);
        File.WriteAllBytes(map, ImportSamples.Map(100, 100));

        Write("StartPoint.txt", "");
        string setup = Path.Combine(root, "Mir200", "!Setup.txt");
        File.WriteAllText(setup, "[Setup]\nHomeMap=3\nHomeX=21\nHomeY=24\n", Samples.Gbk);
        Write("SafeZone.txt", "3 17 18 5\n3 210 33 1\n");
        var options = Trial();
        Check("回城点在前，另有安全区，越界的不推荐", options.Checks.Choices is [{ X: 21, Y: 24 }, { X: 17, Y: 18 }] &&
            !options.Checks.CanStart && options.Checks.Applied == null);
        var second = options.Checks.Choices.ElementAtOrDefault(1);
        Check("能改选安全区", second != null && Trial(second).Checks.Applied == second);
        var raw = Scanner.Scan(root);
        var firstPage = File.ReadAllText(Report.Write(raw, Path.Combine(work, "检查页")));
        Check("检查页顶部标红并指出表名", firstPage.Contains("verdict red") && firstPage.Contains("无法开服") && firstPage.Contains("StartPoint.txt"));
        File.WriteAllText(setup, "[Setup]\nHomeMap=3\nHomeX=错误\nHomeY=20\n", Samples.Gbk);
        Write("SafeZone.txt", "3 29 25 51\n");
        var badOptions = Trial().Checks;
        Check("错误的回城坐标和安全区范围保留来源行", badOptions.Choices.Count == 0 &&
            badOptions.InvalidStarts.Examples.Any(s => s.Contains("!Setup.txt 第 3 行")) &&
            badOptions.InvalidStarts.Examples.Any(s => s.Contains("SafeZone.txt 第 1 行")));
        Write("SafeZone.txt", "");
        File.WriteAllText(setup, "[Setup]\n", Samples.Gbk);
        Write("StartPoint.txt", "K01 10 10 0 2\n");
        Check("别名出生图用实际文件核对", Trial().Checks.CanStart);
        Write("MapInfo.txt", "[A|B 甲图 0]\n[B|A 乙图 0]\n[C|0 丙图 0]\nC 10,10 -> A 15,15\n");
        Write("StartPoint.txt", "C 15 15 0 3\n");
        var aliases = Trial();
        Check("别名环有尽头，指向底板的图能找到", aliases.Checks.CanStart && aliases.Checks.Maps.Count == 2 &&
            aliases.MapFiles["C"].EndsWith("0.map") && aliases.Checks.Maps.Examples.Any(s => s.Contains("第 4 行")));

        root = DialogSamples.Create(Path.Combine(work, "小店"));
        string db = Path.Combine(root, "Mud2", "DB");
        File.WriteAllText(Path.Combine(db, "Monster.csv"), "Name,Race,RaceImg,Appr,Lvl,HP\n样例鹿,51,19,1,4,42\n", Samples.Gbk);
        Write("MonGen.txt", "3 30 30 样例鹿 1 1 1\n");
        Write("Merchant.txt", "小店 3 20 20 药铺甲 0 10 0\n");
        Write("Market_Def/小店-3.txt", "[@main]\n<购买/@buy>\n[goods]\n样例药 88 3\n");
        var lacking = Trial();
        Check("库存不是单价，缺列指到药铺和物品表", lacking.Checks.Prices.Examples is [var which] &&
            which.Contains("药铺甲") && which.Contains("第 4 行") && which.Contains("StdItems.csv 第 3 行") && which.Contains("缺 Price 列"));
        void Price(string value) => File.WriteAllText(Path.Combine(db, "StdItems.csv"),
            $"Idx,Name,StdMode,Shape,Looks,Price\n\n1,样例药,0,1,10023,{value}\n", Samples.Gbk);
        Price("");
        Check("空单价和实际行号", Trial().Checks.Prices.Examples is [var blank] && blank.Contains("Price 为空") && blank.Contains("第 3 行"));
        Price("0");
        Check("明确为零另作提醒", Trial().Checks.Prices.Examples is [var free] && free.Contains("是否免费"));
        Price("15");
        Check("补价后提醒消失", Trial().Checks.Prices.Count == 0);
        Write("Merchant.txt", string.Concat(Enumerable.Range(1, 23).Select(i => $"路过{i} 3 {i} 10 路过的人{i} 0 1 0\n")));
        var many = Trial();
        Check("统计全部但只列二十处", many.Checks.Scripts.Count == 23 && many.Checks.Scripts.Examples.Count == 20 &&
            File.ReadAllText(many.Report).Contains("只列前 20 处"));
    }
}