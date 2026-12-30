// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using GomImportCheck.Import;
using Server.MirEnvir;

namespace GomImportCheck.Tests;

internal static class SiegeImportTests
{
    public static void Run(string work, Action<string, bool, string> check)
    {
        void Test(string title, bool ok, string why = "") => check("城防 " + title, ok, why);
        string root = ImportSamples.Version(Path.Combine(work, "城防样例"));
        string server = ImportSamples.Server(Path.Combine(work, "城防底板"));
        string source = Path.Combine(root, "Mir200"), config = Path.Combine(source, "CASTLE", "0", "SabukW.txt");
        string map = Path.Combine(source, "Map", "3.map"), setup = Path.Combine(source, "!Setup.txt");
        var output = Path.Combine(work, "城防对照");
        var lines = File.ReadAllText(config, Samples.Gbk).Replace("Archer_1_X=78", "Archer_1_X=132")
            .Replace("Guard_1_X=80", "Guard_1_X=-6")
            .Replace("Guard_1_Y=22", "Guard_1_Y=60")
            .Split('\n').Select(s => s.TrimEnd('\r')).ToList();
        lines.AddRange([
            "Guard_2_X=75", "Guard_2_Y=38", "Guard_2_Name=样例卫士",
            "Guard_3_X=81", "Guard_3_Y=22", "Guard_3_Name=空缺卫士",
            "Guard_4_X=错", "Guard_4_Y=33", "Guard_4_Name=样例卫士",
            "Guard_5_X=88", "Guard_5_Y=36", "Guard_5_Name=样例弓手",
            "Archer_21_X=78", "Archer_21_Y=28", "Archer_21_Name=样例弓手",
            "Guard_7_X=75", "Guard_7_Y=38", "Guard_7_Name=样例卫士",
            "Guard_8_X=0", "Guard_8_Y=0", "Guard_8_Name=",
            "Guard_9_X=45", "Guard_9_Y=20", "Guard_9_Name=",
            "Guard_10_X=0", "Guard_10_Y=62", "Guard_10_Name=样例卫士"
        ]);
        string content = string.Join("\r\n", lines);
        File.WriteAllText(config, content, Samples.Gbk);
        File.WriteAllText(setup, File.ReadAllText(setup, Samples.Gbk).Replace("RepairDoor=777",
            "RepairDoor=777\r\nHireGuard=333\r\nHireArcher=888"), Samples.Gbk);
        var tiles = ImportSamples.Map(100, 100);
        foreach (var (x, y) in new[] { (80, 30), (75, 25), (99, 28) }) tiles[52 + (x * 100 + y) * 12 + 1] = 128;
        File.WriteAllBytes(map, tiles);
        ImportResult Trial(string target) => Importer.Run(new() { Version = root, Server = server, Output = target });
        var result = Trial(output);
        ImportReport.Write(result);
        var world = Envir.Main;
        var castle = world.ConquestInfoList.Single();
        var defenders = castle.ConquestGuards;
        var archer = defenders.SingleOrDefault(g => g.Name == "弓箭手1");
        var guards = defenders.Where(g => g.Name.StartsWith("卫士")).ToList();
        var soldier = guards.FirstOrDefault(g => g.Name == "卫士1");
        bool Issue(string line, string text) => result.Remarks.Any(x => x.Kind == "沙城" && x.Skipped &&
            x.Text.Contains("SabukW.txt") && x.Text.Contains($"第 {lines.IndexOf(line) + 1} 行") && x.Text.Contains(text));
        Test("复读后完整", guards.Count == 5 && defenders.Count == 7 && defenders.Select(g => g.Index).Distinct().Count() == 7,
            string.Join("，", defenders.Select(g => g.Name)));
        Test("留在各自位置", guards.Any(g => g.Name == "卫士2" && g.Location == new Point(75, 38)) &&
            defenders.Any(g => g.Name == "弓箭手21" && g.Location == new Point(78, 28)) &&
            guards.Any(g => g.Name == "卫士10" && g.Location == new Point(0, 62)));
        Test("城防位置不重叠", defenders.Count == 7 && defenders.Select(g => g.Location).Distinct().Count() == 7);
        Test("弓手选择最近的空格", archer?.Location == new Point(99, 27));
        Test("卫士选择最近的空格", soldier?.Location == new Point(0, 60));
        Test("门、墙移出障碍", castle.ConquestGates.Single().Location == new Point(79, 30) &&
            castle.ConquestWalls.Single().Location == new Point(74, 25));
        Test("报告给出来源和坐标", result.Checks.Positions.Examples.Any(m => m.Contains("SabukW.txt") &&
            m.Contains($"第 {lines.IndexOf("Archer_1_X=132") + 1} 行") && m.Contains("弓箭手1") &&
            m.Contains("132,28") && m.Contains("99,27")));
        Test("名称和原行号齐全", Issue("RightWallName=没这墙", "没这墙") && Issue("Guard_3_Name=空缺卫士", "空缺卫士"));
        Test("缺名和非法数字各有出处", Issue("Guard_4_X=错", "Guard_4_X") && Issue("Guard_9_Name=", "Guard_9_Name"));
        Test("未填的位置没有误报", !result.Remarks.Any(r => r.Text.Contains("Guard_8_") || r.Text.Contains("Archer_2_")));
        Test("雇用按各自的价", soldier?.RepairCost == 333 && archer?.RepairCost == 888 && castle.ConquestGates.Single().RepairCost == 777);
        Test("原守卫与弓手不变", world.GetMonsterInfo("样例卫士").AI == 6 && world.GetMonsterInfo("样例弓手").AI == 57);
        Test("近战与远程分开，重复使用同一配置", soldier != null && archer != null &&
            guards.Where(g => g.Name != "卫士5").All(g => g.MobIndex == soldier.MobIndex) &&
            guards.Any(g => g.Name == "卫士5" && g.MobIndex != archer.MobIndex) &&
            world.GetMonsterInfo(soldier.MobIndex) is { AI: 80 } defender &&
            defender.Stats[Stat.HP] == 9999 && defender.Effect != world.GetMonsterInfo(archer.MobIndex).Effect);
        Test("默认外观保持关闭", !result.Options.UseShandaNumbers &&
            defenders.All(g => (int)world.GetMonsterInfo(g.MobIndex).Image < 20000));
        Test("没有改原件", File.ReadAllText(config, Samples.Gbk) == content && File.ReadAllBytes(map).SequenceEqual(tiles));
        for (int i = 0; i < 10000; i++) tiles[53 + i * 12] = 128;
        File.WriteAllBytes(map, tiles);
        var blocked = Trial(Path.Combine(work, "城防无空格"));
        Test("无空格要提醒", blocked.Checks.Unplaced.Examples.Any(m => m.Contains("SabukW.txt") && m.Contains("城门")));
    }
}
