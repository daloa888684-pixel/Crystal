using System.Drawing;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

namespace Regression;

internal static partial class Scenarios
{
    [Scenario(1561, "数据库编辑：改爆率、新编号和导入")]
    public static async Task<string> DatabaseEditing(string root, string evidence, CancellationToken token)
    {
        string path = Path.Combine(evidence, "数据库编辑");
        await using (var lab = new Lab(root, path)) await lab.Start(Lab.FirstPort, token, "storage-DatabaseEditing");
        string[] rows = File.ReadAllLines(Path.Combine(path, "核对.txt"));
        Check.That(rows.Length == 6 && rows.All(row => row.StartsWith("通过 ")), string.Join("；", rows.Where(row => !row.StartsWith("通过 "))));
        return "加一件爆率只多一行，组和引用原样留着；换金币只换那一行；计数落后的库新建不撞编号；导入缺列的行不会带走半条";
    }

    internal static void RulesDatabaseEditing(Envir world, string report)
    {
        var rows = new List<string>();
        void Run(string label, Action check) => RecordContinuity(rows, label, check);
        string[] file =
        {
            "; 自己写的说明", "#INSERT [公共.txt]", ";Pots + Other", "1/5 太阳水", "", "", ";Weapons", "1/50 木剑", "",
            "1/300 GROUP*", "{", "1/1 Gold 9", ";Armour", "1/1 屠龙", "}", "", ";Shoes", "", "1/3 Gold 500", "1/90 Gold 80000",
        };
        string text = string.Concat(file.Select(line => line + Environment.NewLine));
        string[] Split(string value) => value.Split(Environment.NewLine, StringSplitOptions.None)[..^1];

        Run("加到已有的分类", () =>
        {
            foreach (var (type, line, after) in new[] { ("Potion", "1/9 甲", "1/5 太阳水"), ("Weapon", "1/9 乙 Q", "}"), ("Boots", "1/9 丙", "1/90 Gold 80000") })
            {
                var now = Split(DropFileText.AddItem(text, type, line)).ToList();
                int row = now.IndexOf(line);
                Check.That(row > 0 && now[row - 1] == after, $"{type} 放在了第 {row} 行");
                now.RemoveAt(row);
                Check.That(now.SequenceEqual(file), type + " 动了别的行");
            }
        });
        Run("没有的分类加在末尾", () =>
        {
            var now = Split(DropFileText.AddItem(text, "Ring", "1/9 丁"));
            Check.That(now.Take(file.Length).SequenceEqual(file) && now[^2] == ";Rings" && now[^1] == "1/9 丁", string.Join("|", now.Skip(file.Length)));
            Check.That(Split(DropFileText.AddItem("", "Armour", "1/2 戊")).SequenceEqual(new[] { ";Armours", "1/2 戊" }), "空文件");
        });
        Run("只换第一条金币", () =>
        {
            Check.That(DropFileText.Gold(text) == ("3", "500"), "读到 " + DropFileText.Gold(text));
            var now = Split(DropFileText.SetGold(text, 7, 600));
            Check.That(now.Length == file.Length && now[18] == "1/7 Gold 600" && now[19] == file[19] && now[11] == file[11], string.Join("|", now));
            Check.That(DropFileText.Gold(DropFileText.SetGold("1/2 甲", 5, 60)) == ("5", "60"), "没有金币时没加上");
        });
        Run("数量填 0 去掉金币", () =>
        {
            var now = Split(DropFileText.SetGold(text, 7, 0));
            Check.That(now.Length == file.Length - 1 && !now.Contains("1/3 Gold 500") && now.Contains("1/90 Gold 80000"), string.Join("|", now));
        });
        Run("计数落后的库", () =>
        {
            world.MonsterInfoList.Add(new MonsterInfo { Index = 9100, Name = "验收末号怪" });
            world.NPCInfoList.Add(new NPCInfo { Index = 9200, Name = "验收末号人", FileName = "x" });
            world.MonsterIndex = world.NPCIndex = 3;
            world.SaveDB();
            Check.That(world.LoadDB(), "库没读回来");
            world.CreateMonsterInfo();
            world.CreateNPCInfo();
            Check.That(world.MonsterInfoList[^1].Index == 9101 && world.NPCInfoList[^1].Index == 9201,
                $"新编号 {world.MonsterInfoList[^1].Index}、{world.NPCInfoList[^1].Index}");
        });
        Run("导入 NPC", () =>
        {
            var edit = Envir.Edit;
            edit.MapInfoList.Add(new MapInfo { Index = 77, FileName = "验收图" });
            int before = edit.NPCInfoList.Count;
            var whole = new NPCInfo { Index = 0, FileName = "a", MapIndex = 77, Name = "", Location = new Point(5, 6), Image = 3, Rate = 90, MinLev = 1, MaxLev = 40 };
            const string legacy = "-1,a,验收图,5,6,,3,90,False,0,False,True,1,40,False,0,0,0,1";
            NPCInfo.FromText(legacy);
            Check.That(edit.NPCInfoList.Count == before + 1, "名字空着的没导进来");
            var got = edit.NPCInfoList[^1];
            Check.That(got.Name == "" && got.Image == 3 && got.Rate == 90 && got.MaxLev == 40 && got.MapIndex == 77 && got.Location == whole.Location, "列错位");
            NPCInfo.FromText(legacy.Replace("验收图", "没有这张图"));
            NPCInfo.FromText("-1,a,验收图,5,6,名,3");
            Check.That(edit.NPCInfoList.Count == before + 1, "缺列或没有地图的行也进来了");
        });
        File.WriteAllLines(Path.Combine(report, "核对.txt"), rows);
    }
}
