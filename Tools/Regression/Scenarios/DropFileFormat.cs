using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1016, "爆率文件写法核对")]
    public static async Task<string> DropFileFormat(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "爆率写法");
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-DropFileFormat");
        string[] rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        Check.That(rows.Length == 7 && rows.All(row => row.StartsWith("通过 ")), string.Join("；", rows.Where(row => !row.StartsWith("通过 "))));
        return "短行、错的几率、老 GOM 的组、没收尾的组、找不到和重复的引用文件都能照常载入，对的行一条不少";
    }

    internal static void RulesDropFileFormat(Envir world, string report)
    {
        var rows = new List<string>();
        string folder = Settings.DropPath;
        Directory.CreateDirectory(folder);
        if (world.GetItemInfo("验收爆物") == null) world.ItemInfoList.Add(new ItemInfo { Index = 9001, Name = "验收爆物", Type = ItemType.Potion, StackSize = 1 });
        List<DropInfo> Read(params string[] lines)
        {
            string file = Path.Combine(folder, "验收写法.txt");
            File.WriteAllLines(file, lines);
            var list = new List<DropInfo>();
            var read = Task.Run(() => DropInfo.Load(list, "验收写法", file));
            Check.That(read.Wait(TimeSpan.FromSeconds(10)), "10 秒还没读完");
            return list;
        }
        RecordContinuity(rows, "短行和错的几率跳过", () =>
        {
            var list = Read("# 武器类", "a 验收爆物", "1/ 验收爆物", "1/0 验收爆物", "xx5 验收爆物", "1/-5 验收爆物", "1/20 验收爆物", "1/30 Gold 500");
            Check.That(list.Count == 2 && list.Any(x => x.Chance == 20) && list.Any(x => x.Gold == 500), $"读到 {list.Count} 条");
        });
        RecordContinuity(rows, "老 GOM 的随机组", () =>
        {
            var list = Read("#CHILD 1/300 RANDOM", "(", "1/1 验收爆物", "1/1 验收爆物", ")", "1/20 验收爆物");
            var group = list.SingleOrDefault(x => x.GroupedDrop != null);
            Check.That(list.Count == 2 && group is { Chance: 300 } && group.GroupedDrop.Random && group.GroupedDrop.Count == 2, $"读到 {list.Count} 条，最小几率 1/{list.Min(x => x.Chance)}");
        });
        RecordContinuity(rows, "老 GOM 的组里套组", () =>
        {
            var list = Read("#CHILD 1/50 (", "1/2 验收爆物", "#CHILD 1/3 RANDOM", "(", "1/1 验收爆物", ")", ")");
            Check.That(list.Count == 1 && list[0].Chance == 50 && !list[0].GroupedDrop.Random && list[0].GroupedDrop.Count == 2 &&
                list[0].GroupedDrop.Any(x => x.GroupedDrop is { Random: true, Count: 1 }), $"读到 {list.Count} 条");
        });
        RecordContinuity(rows, "圆括号的组不吞后面", () =>
        {
            var list = Read("1/10 GROUP", "(", "1/1 验收爆物", ")", "1/20 验收爆物", "1/30 验收爆物");
            Check.That(list.Count == 3 && list.Single(x => x.GroupedDrop != null).GroupedDrop.Count == 1, $"读到 {list.Count} 条");
        });
        RecordContinuity(rows, "组后面没有括号", () =>
        {
            var list = Read("#CHILD 1/300 RANDOM", "1/1 验收爆物", "1/2 验收爆物", "", "1/30 验收爆物");
            Check.That(list.Count == 1 && list[0].Chance == 30, $"读到 {list.Count} 条，最小几率 1/{list.Min(x => x.Chance)}");
        });
        RecordContinuity(rows, "原来的组照旧", () =>
        {
            var list = Read("1/10 GROUP*", "{", "1/2 验收爆物", ";说明", "1/3 GROUP^", "{", "1/1 验收爆物", "}", "}", "1/30 验收爆物 Q");
            var group = list.Single(x => x.GroupedDrop != null);
            Check.That(list.Count == 2 && group.GroupedDrop.Random && group.GroupedDrop.Count == 2 && list.Any(x => x.QuestRequired), $"读到 {list.Count} 条");
        });
        RecordContinuity(rows, "引用文件找不到或重复", () =>
        {
            var list = Read("#INSERT [没有这个.txt]", "#INSERT [验收写法.txt]", "1/20 验收爆物");
            Check.That(list.Count == 1 && list.All(x => x.Chance == 20), $"读到 {list.Count} 条");
            File.WriteAllLines(Path.Combine(folder, "验收甲.txt"), ["1/7 验收爆物", "#INSERT [验收乙.txt]"]);
            File.WriteAllLines(Path.Combine(folder, "验收乙.txt"), ["1/8 验收爆物", "#INSERT [验收甲.txt]"]);
            list = Read("#INSERT [验收甲.txt]", "1/20 验收爆物");
            Check.That(list.Select(x => x.Chance).Order().SequenceEqual([7, 8, 20]), $"互相引用读到 {list.Count} 条");
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }
}
