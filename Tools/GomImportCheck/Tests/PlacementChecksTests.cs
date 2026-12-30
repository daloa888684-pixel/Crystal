using System.Drawing;
using GomImportCheck.Import;
using Server.MirEnvir;

namespace GomImportCheck.Tests;

internal static class PlacementChecksTests
{
    public static void Run(string work, string server, Action<string, bool, string> check)
    {
        void Check(string name, bool ok) => check("落点和配置：" + name, ok, "");
        string root = ImportSamples.Version(Path.Combine(work, "站位样例"));
        void Write(string file, string text) => File.WriteAllText(Path.Combine(root, "Mir200", "Envir", file), text, Samples.Gbk);
        var bytes = ImportSamples.Map(100, 100);
        void Block(int x, int y) => bytes[52 + (x * 100 + y) * 12 + 1] |= 128;
        bool Valid(Point p) => p.X is >= 0 and < 100 && p.Y is >= 0 and < 100 && bytes[52 + (p.X * 100 + p.Y) * 12 + 1] == 0;
        var npcs = Enumerable.Range(1, 13).Select(i => new Point(5 * i, 35)).ToArray();
        var guards = Enumerable.Range(1, 4).Select(i => new Point(5 * i, 45)).ToArray();
        foreach (Point p in npcs.Concat(guards)) Block(p.X, p.Y);
        foreach (Point p in npcs.TakeLast(2))
            for (int x = p.X - 1; x <= p.X + 1; x++)
                for (int y = p.Y - 1; y <= p.Y + 1; y++) Block(x, y);
        string file = Path.Combine(root, "Mir200", "Map", "3.map");
        File.WriteAllBytes(file, bytes);
        Write("Merchant.txt", "; 名字和坐标\n" + string.Concat(npcs.Select((p, i) => $"样例店 3 {p.X} {p.Y} 站位{i} 0 12 0\n")) +
            "样例店 3 4 35 原位掌柜 0 12 0\n样例店 K01 5 35 分店 0 12 0\n样例店 X9 99 101 缺图商人 0 1 0\n");
        Write("GuardList.txt", string.Concat(guards.Select(p => $"样例卫士 3 {p.X},{p.Y}:4\n")));
        Write("MonGen.txt", "; 范围、数量、间隔保留\n" +
            string.Concat(Enumerable.Range(1, 6).Select(i => $"3 {150 + i} {i * 10} 样例鸡 3 {i} 9\n")) + "3 50 51 样例鸡 2 7 20\n");
        string drop = "#CHILD 1/9\n(\n1/11 样例药 2\n1/17 金币 88\n)\n; 分隔\n)\n";
        Write("MonItems/样例鸡.txt", drop);
        int run = 0;
        ImportResult Trial()
        {
            var r = Importer.Run(new() { Version = root, Server = server, Output = Path.Combine(work, $"落点{++run}") });
            ImportReport.Write(r);
            return r;
        }
        var result = Trial();
        var world = Envir.Main;
        var map = world.MapInfoList.Single(m => m.FileName == "3");
        var placed = world.NPCInfoList.Where(n => n.MapIndex == map.Index).ToList();
        Point At(int i) => placed.Single(n => n.Name == "站位" + i).Location;
        int Steps(int i) => Math.Max(Math.Abs(At(i).X - npcs[i].X), Math.Abs(At(i).Y - npcs[i].Y));
        Check("障碍格上的十三人全部可站", placed.Count == 14 && placed.All(n => Valid(n.Location)));
        Check("十一人只挪一格，两人挪两格", Enumerable.Range(0, 13).All(i => Steps(i) == (i < 11 ? 1 : 2)));
        Check("避开留在原位的人", placed.Select(n => n.Location).Distinct().Count() == 14 &&
            placed.Single(n => n.Name == "原位掌柜").Location == new Point(4, 35));
        Check("别名图用同一份地形", Valid(world.NPCInfoList.Single(n => n.Name == "分店").Location));
        Check("缺图不猜落点", world.NPCInfoList.Single(n => n.Name == "缺图商人").Location == new Point(99, 101) &&
            result.Checks.Unplaced.Examples.Any(s => s.Contains("缺图商人") && s.Contains("X9")));
        Check("可复用导入表和重载结果一致", result.Scan.Output["导入用/MonGen.txt"].Contains("3,99,60,样例鸡,3,6,9,0") &&
            result.Scan.Output["导入用/NPC.csv"].Contains($",3,{At(0).X},{At(0).Y},站位0,"));
        string report = File.ReadAllText(result.Report);
        Check("报告有人名和原文件行", report.Contains("站位0") && report.Contains("Merchant.txt 第 2 行") && report.Contains("挪"));
        var spawns = map.Respawns.Where(s => s.MonsterIndex == world.GetMonsterInfo("样例鸡").Index).ToArray();
        Check("六组图外中心挪到最近的边界", spawns.Length == 7 && Enumerable.Range(1, 6).All(i => spawns.Any(s =>
            s.Location == new Point(99, i * 10) && s.Count == i && s.Spread == 3 && s.Delay == 9)));
        Check("可用中心和刷怪总数照旧", spawns.Sum(s => s.Count) == 28 && spawns.Any(s => s.Location == new Point(50, 51) && s.Count == 7));
        var moved = map.Respawns.Where(s => s.MonsterIndex == world.GetMonsterInfo("样例卫士").Index).ToList();
        Check("四名卫士可站且保持方向", moved.Count == 4 && moved.All(s => Valid(s.Location) && s.Direction == 4 && s.Count == 1 && s.Spread == 0));
        Check("落点逐条留位置，包括未显示的明细", result.Remarks.Any(m => m.Text.Contains("GuardList.txt 第 4 行")) &&
            result.Remarks.Any(m => m.Text.Contains("MonGen.txt 第 7 行")));
        Check("原图和掉落原件未动", bytes.SequenceEqual(File.ReadAllBytes(file)) &&
            File.ReadAllText(Path.Combine(root, "Mir200", "Envir", "MonItems", "样例鸡.txt"), Samples.Gbk) == drop);
        string[] ActualDrops(ImportResult r) => r.Scan.Output["Envir/Drops/样例鸡.txt"].Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries)
            .Where(l => !l.StartsWith(';')).ToArray();
        Check("只除多余结尾，概率和数量不改", ActualDrops(result).SequenceEqual(["1/9 GROUP", "{", "1/11 样例药", "1/11 样例药", "1/17 Gold 88", "}"]));
        Check("多余结束符指向第七行", result.Scan.Warnings.Any(w => w.Contains("样例鸡.txt") && w.Contains("第 7 行") && w.Contains("多余")));
        Write("MonItems/样例鸡.txt", "#CHILD 1/7\n(\n#CHILD 1/9\n(\n1/11 样例药\n)\n)\n");
        Write("Merchant.txt", "样例店 3 8 9 空图商人 0 12 0\n");
        Write("MonGen.txt", "");
        Write("GuardList.txt", "");
        for (int x = 0; x < 100; x++)
            for (int y = 0; y < 100; y++) Block(x, y);
        File.WriteAllBytes(file, bytes);
        var closed = Trial();
        Check("全图不可站给出原行，无凭据不造落点", closed.Remarks.Any(m => m.Text.Contains("Merchant.txt 第 1 行") && m.Text.Contains("没有可站")));
        Check("相邻嵌套结尾仍保留", ActualDrops(closed).SequenceEqual(["1/7 GROUP", "{", "1/9 GROUP", "{", "1/11 样例药", "}", "}"]));

        root = DialogSamples.Create(Path.Combine(work, "中文材料"));
        string[] ores = ["金矿", "银矿", "铜矿", "黑铁矿", "白金矿", "红宝石矿", "软玉矿", "紫水晶矿"];
        string db = Path.Combine(root, "Mud2", "DB");
        File.WriteAllText(Path.Combine(db, "StdItems.csv"), "Idx,Name,StdMode,Shape,Looks,Price\n1,沃玛号角,41,0,11,50\n" +
            string.Concat(ores.Select((name, i) => $"{i + 2},{name},43,0,21,200\n")), Samples.Gbk);
        File.WriteAllText(Path.Combine(db, "Monster.csv"), "Name,Race,RaceImg,Appr,Lvl,HP\n样例鹿,51,19,1,4,42\n", Samples.Gbk);
        File.WriteAllText(Path.Combine(root, "Mir200", "!Setup.txt"), "[Setup]\nBuildGuild=5150\n", Samples.Gbk);
        var config = Trial();
        string Apply(string path, string old = "") => config.Edits.Where(e => e.Path == "Configs/" + path).Aggregate(old, (t, e) => e.Change(t));
        string guild = Apply("GuildSettings.ini");
        Check("号角用唯一引擎物品，保留费用和数量", Ini.Get(guild, "Required-1", "ItemName") == "沃玛号角" &&
            Ini.Get(guild, "Required-0", "Amount") == "5150" && Ini.Get(guild, "Required-1", "Amount") == "1");
        string custom = Apply("GuildSettings.ini", "[Required-0]\r\nItemName=特别令牌\r\nAmount=8\r\n");
        Check("自订条件不替换", Ini.Get(custom, "Required-0", "ItemName") == "特别令牌" && Ini.Get(custom, "Required-0", "Amount") == "8");
        string mines = Apply("Mines.ini");
        Check("两组八种矿物逐个认名", ores.Select((name, i) => Ini.Get(mines, "Mine" + i / 4, $"D{i % 4}-ItemName") == name).All(v => v));
        Check("概率槽位用引擎原值", Ini.Get(mines, "Mine0", "TotalSlots") == "120" && Ini.Get(mines, "Mine1", "TotalSlots") == "100" &&
            Ini.Get(mines, "Mine1", "D3-MaxSlot") == "56" && Ini.Get(mines, "Mine0", "D1-BonusChance") == "20");
        const string oldMine = "[Mine0]\r\nSpotRegenRate=7\r\nD0-ItemName=GoldOre\r\nD0-MinSlot=6\r\nD0-MaxSlot=9\r\nD1-ItemName=已有矿\r\n";
        Check("旧配置只改确认的名称", Apply("Mines.ini", oldMine) == oldMine.Replace("GoldOre", "金矿"));
        File.AppendAllText(Path.Combine(db, "StdItems.csv"), "99,金 矿,43,0,30,18\n", Samples.Gbk);
        config = Trial();
        Check("中文材料重名保留原配置并报位置", Ini.Get(Apply("Mines.ini"), "Mine0", "D0-ItemName") == "GoldOre" &&
            config.Remarks.Any(m => m.Name == "GoldOre" && m.Text.Contains("Mines.ini 第") && m.Text.Contains("唯一")));
        Check("底板已有材料不重复造", config.Items.Count(i => i.Name.Replace(" ", "") == "金矿") == 1);
    }
}
