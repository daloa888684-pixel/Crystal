using System.Data;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1563, "M2 数据库名称、表格数值与职业属性校验")]
    public static Task<string> EditorChecksTests(string root, string evidence, CancellationToken token)
    {
        var world = new Envir();
        world.ItemInfoList.Add(new ItemInfo { Name = "长 剑" });
        world.MonsterInfoList.Add(new MonsterInfo { Name = "赤龙" });
        Check.That(!EditorChecks.Available(world, "长剑", true) && !EditorChecks.Available(world, "赤龙", false)
            && EditorChecks.Available(world, "新物品", true), "旧表命名校验");
        Check.That(!EditorChecks.ValidName("  ") && EditorChecks.DragonName(world, "赤龙", false)
            && !EditorChecks.DragonName(world, "未知", false) && EditorChecks.DragonName(world, "00", true), "技能和赤龙名称");
        var stats = new List<BaseStat> { new(Stat.HP), new(Stat.MP) };
        Check.That(!EditorChecks.ReplaceStats(stats, [new(Stat.MP), new(Stat.MP)]) && stats[0].Type == Stat.HP &&
                   stats.Count == 2, "重复属性保留原表");
        foreach (string prefix in new[] { "Item", "Monster" })
        {
            using var table = new DataTable();
            table.Columns.Add(prefix + "Index", typeof(int));
            table.Columns.Add(prefix + "Name");
            table.Columns.Add("StatMinDC", typeof(int));
            table.Columns.Add("StatAttackSpeed", typeof(int));
            table.Columns.Add("Modified", typeof(bool));
            table.Rows.Add(1, "原名", 10, 1, false);
            table.Rows.Add(2, "已有", 8, 1, false);
            bool renamed = false;
            string path = Path.Combine(evidence, prefix + ".csv");
            File.WriteAllLines(path, [$"{prefix}Index,{prefix}Name,StatMinDC,StatAttackSpeed,", "1,新名,-2,1,", "1,已有,3,1,", "2,已有,4,-1,"]);
            string report = EditorChecks.Import(path, table, prefix, (_, _, _) => renamed = true);
            Check.That(report.Contains("第 2 行") && report.Contains("第 3 行") && !renamed &&
                table.Rows[0].Field<string>(1) == "原名" && table.Rows[0].Field<int>(2) == 10 &&
                table.Rows[1].Field<int>(3) == (prefix == "Item" ? -1 : 1), report);
        }
        return Task.FromResult("重名和非法属性不写入，保留物品攻速例外及原职业属性");
    }
}
