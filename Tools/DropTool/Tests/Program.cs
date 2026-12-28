// SPDX-License-Identifier: GPL-3.0-only
using System.Text;
using DropTool;
using DropTool.Tests;
using Server.MirDatabase;
using Server.MirEnvir;

// 不带参数：跑全部测试。
// --样例 文件夹：在那里生成一个自己编的小服务端，可以拿来试工具。
// --核对 服务端文件夹：只读，拿真实的服务端核对“工具读出来的”和“引擎读出来的”是不是一样。
if (args is ["--样例", var place]) { Samples.Create(Path.GetFullPath(place)); Console.WriteLine("样例服务端放在：" + place); return 0; }
if (args is ["--核对", var real]) return Verify.Server(real);
if (args is ["--核对", var other, var report]) { int code = Verify.Server(other, Path.GetFullPath(report)); return code; }

int passed = 0, failed = 0;
void Check(string what, bool good, object? detail = null)
{
    if (good) { passed++; return; }
    failed++;
    Console.WriteLine($"不对：{what}　{detail}");
}
string Throws(Action action) { try { action(); return ""; } catch (UserException error) { return error.Message; } }

string work = Path.Combine(Path.GetTempPath(), "DropToolTests_" + Guid.NewGuid().ToString("N")), home = Path.Combine(work, "服务端");
try
{
    Samples.Create(home);
    var world = World.Load(home);
    var plain = new Rates { Rarity = false };
    MonsterInfo Monster(string name) => world.Monsters.Single(m => m.Name == name);
    DropTable Table(string name) => world.TableOf(Monster(name))!;
    DropNode Leaf(string monster, string item, int nth = 0) => Table(monster).Leaves.Where(l => l.Item?.Name == item).ElementAt(nth);
    byte[] Bytes(string file) => File.ReadAllBytes(Path.Combine(home, "Envir", "Drops", file));
    string Text(string file) => Encoding.UTF8.GetString(Bytes(file));

    Reading();
    Exact();
    SameAsEngine();
    Rate();
    Limits();
    Checking();
    Editing();
    Fixing();
    OddWriting();
    Overall();
    Folders();
    Halfway();
    Pages();
    Safety();

    void Reading()
    {
        Check("从 Envir 里面选也找得到服务端", World.FindServer(Path.Combine(home, "Envir", "Drops")) == home);
        Check("选上一层也找得到", World.FindServer(work) == home);
        Check("选错文件夹有话说", Throws(() => World.FindServer(Path.GetTempPath())).Contains("Server.MirDB"));
        foreach (var table in world.Tables.Where(t => t.Kind != TableKind.Dragon && t.File != "写错的怪.txt"))
            Check("和引擎读出来的一样 " + table.File, Verify.Same(table, out string why), why);
        Check("共用一个文件的怪并在一起", Table("灰狼").Monsters.Count == 2 && Table("灰狼") == Table("灰狼2"));
        Check("引用的文件记住了出处", Leaf("灰狼", "小蓝药") is { File: "公用/药水.txt", Line: 0 });
        Check("任务专用", Leaf("灰狼", "破旧书页").Quest);
        Check("组里的几率写法", Leaf("石像守卫", "铜戒指").Odds == "随机组 1/40 → 1/2", Leaf("石像守卫", "铜戒指").Odds);
        Check("刷怪数量加在一起", world.Spawns[Monster("灰狼")].Single(s => s.Map.FileName == "m01").Count == 25);
        Check("挖尸体的怪认得出", World.IsHarvest(Monster("野鹿")) && !World.IsHarvest(Monster("草鸡")));
        Check("宝箱、火龙、脚本用的都读了", new[] { "00Strongbox.txt", "DragonItem.txt", "礼包/新手.txt" }.All(f => world.Tables.Any(t => t.File == f)));
        Check("火龙级数", world.Tables.Single(t => t.Kind == TableKind.Dragon).Nodes is [{ Level: 3, Chance: 10 }, { Gold: 1000, Level: 1 }]);
        foreach (var file in world.Files.Values) Check("读进来再写出去一个字节不变 " + file.Name, file.ToBytes().AsSpan().SequenceEqual(Bytes(file.Name)));
    }

    // 组的几率手算一遍对答案
    void Exact()
    {
        void Is(string what, double got, double want) => Check(what, Math.Abs(got - want) < 1e-12, $"{got} 应该是 {want}");
        var guard = Odds.PerKill(Table("石像守卫").Nodes, plain);
        // 随机组：1/1 青石剑、1/2 铜戒指、1/3 月光戒指，中了的里面挑一件
        Is("随机组 必中的", guard[Leaf("石像守卫", "青石剑")], 1 / 40.0 * (1 / 3.0 + (1 / 3.0 + 1 / 6.0) / 2 + 1 / 6.0 / 3));
        Is("随机组 1/2 的", guard[Leaf("石像守卫", "铜戒指")], 1 / 40.0 * (1 / 3.0 / 2 + 1 / 6.0 / 3));
        Is("随机组 合起来正好一件", guard.Where(g => g.Key.Parent != null).Sum(g => g.Value), 1 / 40.0);
        var boss = Odds.PerKill(Table("雷泽巨兽").Nodes, plain);
        Is("先到组 第一件", boss[Leaf("雷泽巨兽", "星河战甲")], 1 / 2.0 / 10);
        Is("先到组 第二件", boss[Leaf("雷泽巨兽", "苍雷刀")], 1 / 2.0 * 0.9 / 5);
        Is("先到组 里面的组", boss[Leaf("雷泽巨兽", "小红药")], 1 / 2.0 * 0.9 * 0.8 / 2);
        Is("先到组 最后一件", boss[Leaf("雷泽巨兽", "回城石")], 1 / 2.0 * 0.9 * 0.8 / 2);
        Check("九成把握", Odds.KillsFor90(0.01) == 230);
    }

    // 三方对账：算出来的、工具模拟的、引擎真怪物死亡时掉的
    void SameAsEngine()
    {
        foreach (string call in new[] { "Server.MirEnvir.MapParameters", "Server.MirEnvir.GomAdminRates" }) Verify.EngineLoad(call);
        Verify.EngineLimits(new Dictionary<string, int>());
        const int kills = 120_000;
        var cases = new (string Monster, Rates Rates, string Map)[]
        {
            ("草鸡", new Rates { Rarity = false }, "m01"),
            ("石像守卫", new Rates { Rarity = false }, "m01"),
            ("雷泽巨兽", new Rates { Rarity = false }, "m01"),
            ("组合怪", new Rates { Rarity = false }, "m01"),
            ("组合怪", new Rates { Rarity = true, Item = 30, Gold = 40 }, "m01"),
            ("草鸡", new Rates { Rarity = true }, "m01"),
            ("石像守卫", new Rates { Rarity = false, Global = 3.7f }, "m01"),
            ("石像守卫", new Rates { Rarity = false, Map = 250 }, "m02"),
            ("雷泽巨兽", new Rates { Rarity = true, Item = 25, Burst = 300, Map = 250, Global = 0.6f }, "m02"),
            ("草鸡", new Rates { Rarity = false, Burst = 50 }, "m01"),
            ("灰狼", new Rates { Rarity = false, Item = 100 }, "m01"),
        };
        foreach (var (name, rates, map) in cases)
        {
            string label = $"{name} 全服{rates.Global} 人物{rates.Item}% 个人{rates.Burst} 地图{rates.Map} 品级{rates.Rarity}";
            var simulated = Simulator.Run(Table(name), kills, rates);
            Victim.Kill(Monster(name), Table(name), kills, world.Maps.Single(m => m.FileName == map), rates);
            foreach (var row in simulated.Rows)
            {
                long real = Victim.Items.GetValueOrDefault(row.Item!.Name);
                double room = 5.5 * Math.Sqrt(row.Expected) + 2;
                Check($"{label}：{row.Name} 模拟的和算的对得上", Math.Abs(row.Got - row.Expected) < room, $"模拟 {row.Got}，算出来 {row.Expected:0}");
                if (row.Quest) Check($"{label}：{row.Name} 任务物品引擎不掉地上", real == 0 || simulated.Rows.Any(r => r.Item == row.Item && !r.Quest), real);
                else Check($"{label}：{row.Name} 引擎实际掉的和算的对得上", Math.Abs(real - row.Expected) < room, $"引擎 {real}，算出来 {row.Expected:0}");
            }
            Check($"{label}：引擎没掉别的东西", Victim.Items.Keys.All(i => simulated.Rows.Any(r => r.Item!.Name == i)));
            Check($"{label}：金币对得上", Math.Abs(simulated.Gold - simulated.ExpectedGold) <= simulated.ExpectedGold * 0.03 && Math.Abs(Victim.GoldTotal - simulated.ExpectedGold) <= simulated.ExpectedGold * 0.03,
                $"模拟 {simulated.Gold}，引擎 {Victim.GoldTotal}，算出来 {simulated.ExpectedGold:0}");
        }
        var deer = Simulator.Run(Table("野鹿"), 1000, new Rates { Harvest = true });
        Check("挖尸体的怪不给金币", deer.Gold == 0 && deer.ExpectedGold == 0 && deer.Rows[0].Got == 1000);
    }

    void Rate()
    {
        var rates = new Rates { Rarity = false };
        Check("全服倍数取整", (rates with { Global = 3 }).Denominator(100, 0) == 33 && (rates with { Global = 1000 }).Denominator(100, 0) == 1);
        Check("地图倍数往上取整", (rates with { Map = 300 }).Denominator(100, 0) == 34);
        Check("地图不许掉", Odds.PerKill(Table("草鸡").Nodes, rates with { Map = 0 }).Values.All(v => v == 0));
    }

    void Limits()
    {
        var capped = Simulator.Run(Table("灰狼"), 60_000, plain, world.Limits);
        var sword = capped.Rows.Single(r => r.Item!.Name == "青石剑");
        Check("限爆到 5 件就停", sword.Got == 5 && sword.Blocked > 50, sword);
        Verify.EngineLimits(world.Limits);
        Victim.Kill(Monster("灰狼"), Table("灰狼"), 60_000, world.Maps[0], plain);
        Check("引擎实际也是 5 件", Victim.Items["青石剑"] == 5, Victim.Items["青石剑"]);
    }

    void Checking()
    {
        var issues = Checker.Run(world, new HighOdds(), plain);
        bool Has(string kind, string file, int line = -1, string words = "") => issues.Any(i => i.Kind == kind && (file.Length == 0 || i.File == file) && (line < 0 || i.Line == line) && i.Message.Contains(words));
        const string bad = "写错的怪.txt";
        Check("标题没加分号", Has("读不了的行", bad, 0));
        Check("没有这件物品", Has("物品不存在", bad, 1, "倚天长剑"));
        Check("写成了显示名", Has("物品不存在", bad, 2, "RedHerb"));
        Check("注释粘在物品名上", Has("物品不存在", bad, 3, "空一格"));
        Check("分子不是 1", Has("几率写错", bad, 4, "1/100"));
        Check("分母是 0", Has("读不了的行", bad, 5, "大于 0"));
        Check("用了 Tab", Has("读不了的行", bad, 6, "Tab"));
        Check("后面多写了数量", Has("多写的字", bad, 7));
        Check("GOM 的组", Has("组写错", bad, 8, "GOM"));
        Check("物品名像组", Has("组写错", bad, 9, "GroupBadge"));
        Check("没有刷的怪", Has("没有刷的怪", "试验怪.txt"));
        Check("脚本刷的不算", !Has("没有刷的怪", "召唤小鬼.txt"));
        Check("刷了但不掉", issues.Any(i => i.Kind == "刷了但不掉东西" && i.Who == "空手怪"));
        Check("没人用的文件", Has("没人用的文件", "老版本.txt") && !Has("没人用的文件", "公用/药水.txt") && !Has("没人用的文件", "礼包/新手.txt"));
        Check("高级装备在普通怪身上太容易", Has("几率可能太高", "首领/石像守卫.txt", 7, "50 级衣服"));
        Check("首领爆得高不算", !Has("几率可能太高", "雷泽巨兽.txt"));
        Check("普通的不报", !issues.Any(i => i.Kind == "几率可能太高" && i.Text.Contains("小红药")));
        Check("限爆表写错名字", issues.Any(i => i.Kind == "限爆表" && i.Text == "没有这件"));
        Check("报告写得出来", Checker.Report(world, issues).Contains("【必须改】"));
    }

    void Editing()
    {
        string before = Text("灰狼.txt");
        var plan = Planner.Change(world, [Leaf("灰狼", "青石剑")], new Edit(EditKind.更容易爆, 2), plain);
        Check("预览不写文件", Text("灰狼.txt") == before);
        Check("预览有改前改后", plan.Rows is [{ Before: "300 只出 1 件", After: "150 只出 1 件", Note: var note }] && note.Contains("2 只怪共用"), plan.Rows[0].Before + plan.Rows[0].After + plan.Rows[0].Note);
        var backup = Store.Save(plan);
        Check("只有那一行变了", Text("灰狼.txt") == before.Replace("1/300 青石剑", "1/150 青石剑"));
        Check("改完马上查得到", Leaf("灰狼", "青石剑").Chance == 150);
        Check("引擎那边也是新的", Verify.Same(Table("灰狼"), out string why), why);
        Check("备份的是旧的", File.ReadAllText(Path.Combine(backup.Folder, "灰狼.txt")) == before);
        Store.Undo(world, Store.List(world)[0]);
        Check("退回以后一个字节都不差", Text("灰狼.txt") == before && Leaf("灰狼", "青石剑").Chance == 300);
        Store.Undo(world, Store.List(world)[0]);
        Check("退回也能再退回来", Leaf("灰狼", "青石剑").Chance == 150);
        Store.Undo(world, Store.List(world)[0]);

        // 批量：所有药水更难爆 3 倍。公用文件只改一次，BOM、换行、空格、注释都留着
        var old = world.Files.ToDictionary(f => f.Key, f => f.Value);
        plan = Planner.Batch(world, new Filter { Type = ItemType.Potion }, new Edit(EditKind.更难爆, 3), plain);
        Check("公用文件里的行只出现一次", plan.Rows.Count(r => r.File == "公用/药水.txt") == 1);
        Check("宝箱和脚本用的没点名就不动", plan.Rows.All(r => !r.File.StartsWith("00") && !r.File.StartsWith("礼包")));
        Store.Save(plan);
        Check("注释和空格留着", Text("草鸡.txt").Contains("1/9 小红药  ;常掉\r\n1/9   小蓝药\r\n"), Text("草鸡.txt"));
        Check("BOM 留着", Bytes("公用/药水.txt")[0] == 0xEF);
        foreach (var (name, file) in old)
            for (int i = 0; i < file.Lines.Length; i++)
                if (!plan.Rows.Any(r => r.File == name && r.Line == i)) Check($"没改的行不动 {name} {i + 1}", world.Files[name].Lines[i] == file.Lines[i]);
        Store.Undo(world, Store.List(world)[0]);
        Check("批量退回", old.All(f => world.Files[f.Key].Hash == f.Value.Hash));

        plan = Planner.Batch(world, new Filter { Item = "小红药", WholeName = true, Monster = "草鸡" }, new Edit(EditKind.换成别的物品, Item: "止血草"), plain);
        Check("换物品，写中文名也行", plan.Rows is [{ New: "1/3 RedHerb  ;常掉" }], plan.Rows[0].New);
        plan = Planner.Batch(world, new Filter { Item = "Lucky", Map = "石像殿" }, new Edit(EditKind.几率改成, 5), plain);
        Check("没有符合的就是空的", plan.Rows.Count == 0);
        plan = Planner.Change(world, [Leaf("石像守卫", "青石剑")], new Edit(EditKind.更容易爆, 2), plain);
        Check("组里已经 1/1 说明白", plan.Rows.Count == 0 && plan.Skipped[0].Contains("组那一行"));
        plan = Planner.Change(world, [Leaf("石像守卫", "青石剑").Top], new Edit(EditKind.更容易爆, 2), plain);
        Check("改组那一行", plan.Rows is [{ New: "1/20 GROUP*" }]);
        plan = Planner.Change(world, [Leaf("石像守卫", "青石剑").Top], new Edit(EditKind.停掉不爆), plain);
        Store.Save(plan);
        Check("整个组停掉", Table("石像守卫").Leaves.Count() == 3 && Text("首领/石像守卫.txt").StartsWith(";1/40 GROUP*\r\n;{\r\n;\t1/1 青石剑\r\n;    1/2 铜戒指"), Text("首领/石像守卫.txt"));
        Store.Undo(world, Store.List(world)[0]);

        plan = Planner.Batch(world, new Filter { Map = "青草坡" }, new Edit(EditKind.加一行, 88, "Lucky Coin"), plain);
        Check("按地图加一行", plan.Rows.Count == 4 && plan.Rows.All(r => r.New == "1/88 LuckyCoin") && plan.Rows.First(r => r.File == "灰狼.txt").After == "88 只出 1 件", string.Join("|", plan.Rows.Select(r => r.File + r.After)));
        Store.Save(plan);
        Check("末尾没换行的先补换行", Text("灰狼.txt").EndsWith("1/50 铜戒指\n1/88 LuckyCoin\n"));
        Check("没有文件的怪新建一个", world.TableOf(Monster("空手怪"))?.Leaves.Single().Item!.Name == "Lucky Coin");
        Store.Undo(world, Store.List(world)[0]);
        Check("新建的退回就没了", !File.Exists(Path.Combine(home, "Envir/Drops/空手怪.txt")) && world.TableOf(Monster("空手怪")) == null);
        plan = Planner.AddTo(world, [Monster("写错的怪")], new Edit(EditKind.加一行, 5, "Gold 300"), plain);
        Check("组没写完的文件不往后加", plan.Rows.Count == 0 && plan.Skipped.Count == 1);
    }

    void Fixing()
    {
        var plan = Planner.Fix(world, plain);
        string[] want = [";武器类", "1/10 RedHerb", "1/5 小红药 ;补血", "1/10 小红药"];
        Check("意思清楚的能自动改", plan.Rows.Select(r => r.New).SequenceEqual(want), string.Join("|", plan.Rows.Select(r => r.New)));
        Check("拿不准的留着", plan.Skipped.Any(s => s.Contains("倚天长剑")) && plan.Skipped.Any(s => s.Contains("GOM")) && plan.Skipped.Any(s => s.Contains("GroupBadge")), string.Join("|", plan.Skipped));
        int before = Table("写错的怪").Leaves.Count();
        Store.Save(plan);
        Check("改完引擎读得了", Table("写错的怪").Leaves.Count() == before + 3);
        Store.Undo(world, Store.List(world)[0]);
    }

    // 把一段写法放进「试验怪.txt」重新读，看检查怎么说、自动改改了什么。看完换回来
    (World World, List<Issue> Issues, Plan Fix) Try(string text)
    {
        string path = Path.Combine(home, "Envir", "Drops", "试验怪.txt");
        byte[] old = File.ReadAllBytes(path);
        File.WriteAllText(path, text.Replace("\n", "\r\n"));
        try
        {
            var tried = World.Load(home);
            return (tried, Checker.Run(tried, new HighOdds(), plain).Where(i => i.File == "试验怪.txt").ToList(), Planner.Fix(tried, plain));
        }
        finally { File.WriteAllBytes(path, old); }
    }

    void OddWriting()
    {
        // 从 GOM 搬来的组：里面的行单独改好会变成只只必爆，一行都不许动
        (string What, string Text)[] keep =
        [
            ("GOM 的随机组", "#CHILD 1/300 RANDOM\n(\n\t1/1 星河战甲\n\t1/2 苍雷刀\n)\n"),
            ("括号和开头写在一行", "#CHILD 1/300 RANDOM (\n\t1/1 星河战甲\n\t1/20\t苍雷刀\n)\n"),
            ("组里还有组", "#CHILD 1/300\n(\n\t#CHILD 1/2 RANDOM\n\t(\n\t\t1/5 星河战甲\n\t)\n\t1/5\t苍雷刀\n)\n"),
            ("只有圆括号", "(\n\t1/5 星河战甲\n)\n"),
            ("GOM 的组没写完", "#CHILD 1/300\n(\n\t1/5 星河战甲\n"),
            ("GOM 的组没有括号", "#CHILD 1/300 RANDOM\n\t1/5 星河战甲\n"),
            ("少了左括号", "\t1/5 星河战甲\n)\n"),
            ("右括号跟在后面", "#CHILD 1/300 (\n\t1/5 星河战甲 )\n"),
            ("左括号后面就写", "( \t1/5 星河战甲\n\t1/5 苍雷刀 )\n"),
            ("组那一行用了 Tab", "1/300\tGROUP*\n{\n1/5\t星河战甲\n\t1/1\t苍雷刀\n}\n"),
            ("星号没挨着", "1/300 GROUP *\n{\n1/5\t星河战甲\n}\n"),
            ("组没写完", "1/300 GROUP\n{\n1/5\t星河战甲\n"),
        ];
        foreach (var (what, text) in keep)
        {
            var (tried, issues, plan) = Try(text);
            Check($"{what}：不自动改", plan.Rows.All(r => r.File != "试验怪.txt"), string.Join("|", plan.Rows.Select(r => r.New)));
            Check($"{what}：说了原因", plan.Skipped.Any(s => s.StartsWith("试验怪.txt")) && issues.Any(i => i.Level <= Level.必须改), string.Join("|", issues));
        }
        {
            var (tried, _, plan) = Try("\t1/1\t星河战甲\n1/1\tGold 500\n1/50\t苍雷刀\n1/300 GROUP*\n{\n1/1\t铜戒指\n}\n");
            var mine = plan.Rows.Where(r => r.File == "试验怪.txt").ToList();
            Check("改完会必掉的只报不改，别的照改", mine.Select(r => r.New).SequenceEqual(["1/50 苍雷刀", "1/1 铜戒指"]), string.Join("|", mine.Select(r => r.New)));
            Check("规矩的组里面还是组的几率", mine[1].After == "300 只出 1 件" && !mine[1].Sure, mine[1].After);
            Check("必掉的说清楚", plan.Skipped.Count(s => s.StartsWith("试验怪.txt") && s.Contains("每只必掉")) == 2, string.Join("|", plan.Skipped));
            Check("对照表留着行首的 Tab", Try("\t1/50 苍雷刀\n").Fix.Rows.Any(r => r.Old == "\t1/50 苍雷刀"));
        }
        {
            world = World.Load(home);
            var made = Planner.Change(world, [Leaf("草鸡", "练习木剑")], new Edit(EditKind.几率改成, 1), plain);
            Check("改完必掉的标出来", made.Rows is [{ Sure: true }]);
            Check("本来就必掉的不标", Planner.Change(world, [Leaf("草鸡", "生肉块")], new Edit(EditKind.换成别的物品, Item: "小红药"), plain).Rows is [{ Sure: false }]);
        }

        (string Text, int Line, Level Level, string Words)[] told =
        [
            ("1/40 GROUP *\n{\n1/1 小红药\n}\n", 0, Level.必须改, "紧挨着"),
            ("1/40 GROUP*;说明\n{\n1/1 小红药\n}\n", 0, Level.必须改, "各抽各的"),
            ("1/40 GROUP* Q\n{\n1/1 小红药\n}\n", 0, Level.必须改, "Q 不起作用"),
            ("1/2 Gold 1000 Q\n", 0, Level.必须改, "Q 不起作用"),
            ("#INSERT 公用/药水.txt\n", 0, Level.必须改, "方括号"),
            ("#INSERT[公用/药水.txt]\n", 0, Level.必须改, "中间空一格"),
            (";#INSERT [公用/药水.txt]\n", 0, Level.必须改, "照样"),
            ("#INSERT [公用/药水.txt]\n#INSERT [公用/药水.txt]\n", 1, Level.必须改, "两份"),
            ("1/3 小红药\n#INSERT [没有.txt]\n", 1, Level.必须改, "不存在"),
            ("1/3 小红药\n#INSERT [试验怪.txt]\n", 1, Level.必须改, "绕成了圈"),
            ("1/3 小红药\n- 小蓝药\n", 1, Level.必须改, "几率写错"),
        ];
        foreach (var (text, line, level, words) in told)
        {
            var (tried, issues, plan) = Try(text);
            string label = text.Replace("\n", "⏎");
            Check("查得出 " + label, issues.Any(i => i.Line == line && i.Level == level && i.Message.Contains(words)), string.Join("|", issues));
            Check("排在最前 " + label, Checker.Run(tried, new HighOdds(), plain)[0].Level == level || level != Level.开不了服);
            // 说会出错的，引擎真的读一遍要真的出错；说不会的就不出错。绕圈的会一直读下去，不试
            if (!text.Contains("[试验怪.txt]"))
            {
                File.WriteAllText(Path.Combine(EngineHost.Drops, "试验怪.txt"), text);
                bool broke = false;
                try { EngineHost.ReadFile("试验怪.txt"); } catch (Exception) { broke = true; }
                Check("和引擎对得上 " + label, broke == (level == Level.开不了服));
            }
            Check("不碰它 " + label, plan.Rows.All(r => r.File != "试验怪.txt"));
        }
        foreach (string fine in new[] { "1/40 GROUP* ;说明 Q\n{\n1/1 小红药\n}\n", "1/2 Gold 1000 ;Q\n", ";说明\n#INSERT [公用/药水.txt]\n", "1/5 小红药 Q\n" })
            Check("没毛病的不报 " + fine.Replace("\n", "⏎"), Try(fine).Issues.All(i => i.Level > Level.建议改), string.Join("|", Try(fine).Issues));
        world = World.Load(home);
    }

    void Overall()
    {
        var easy = new Filter { MaxChance = 50 };
        var picked = Table("石像守卫").Leaves.Where(easy.Matches).Select(l => l.Item?.Name).ToList();
        Check("组里的按 组 × 自己 挑", picked.SequenceEqual(["青石剑", "星河战甲"]), string.Join(",", picked)); // 青石剑 40×1，铜戒指 40×2，月光戒指 40×3
        Check("难爆的也按乘起来的", Table("石像守卫").Leaves.Where(new Filter { MinChance = 100, MaxChance = 200 }.Matches).Select(l => l.Item!.Name).SequenceEqual(["月光戒指"]));
    }

    // 写到一半断电：清单还写着「正在写」，文件换了一部分
    void Halfway()
    {
        var old = world.Files.ToDictionary(f => f.Key, f => f.Value.Hash);
        var plan = Planner.Batch(world, new Filter { Type = ItemType.Potion }, new Edit(EditKind.更难爆, 3), plain);
        var saved = Store.Save(plan);
        string list = Path.Combine(saved.Folder, "清单.json"), whole = File.ReadAllText(list);
        Check("写完的不问", Store.Unfinished(world) == null && Store.List(world)[0].State == "" && saved.Files.Count > 3);
        void Broken() => File.WriteAllText(list, System.Text.RegularExpressions.Regex.Replace(whole, "\"State\": \"[^\"]*\"", "\"State\": \"正在写\""));
        Broken();
        Check("只差最后记一笔的算写完", Store.Unfinished(world) == null);
        foreach (var file in saved.Files.Skip(2)) File.Copy(Path.Combine(saved.Folder, file.Name), Path.Combine(home, "Envir", "Drops", file.Name), true);
        world = World.Load(home);
        Check("写到一半的认得出", Store.Unfinished(world)?.Folder == saved.Folder);
        Check("检查里也会说", Checker.Run(world, new HighOdds(), plain).Any(i => i.Kind == "上次没写完"));
        Store.Undo(world, Store.Unfinished(world)!);
        Check("退回一个字节不差，也不再问", world.Files.All(f => old[f.Key] == f.Value.Hash) && Store.Unfinished(world) == null);
        Directory.Delete(Store.List(world)[0].Folder, true);
        Check("一个都没来得及换的不问", Store.Unfinished(world) == null);
        File.WriteAllText(Path.Combine(home, "Envir", "Drops", saved.Files[0].Name), "1/9 小红药\r\n");
        world = World.Load(home);
        Check("和那次对不上的文件不算换过", Store.Unfinished(world) == null);
        File.Copy(Path.Combine(saved.Folder, saved.Files[0].Name), Path.Combine(home, "Envir", "Drops", saved.Files[0].Name), true);
        File.WriteAllText(list, whole);
        world = World.Load(home);

        saved = Store.Save(Planner.Batch(world, new Filter { Type = ItemType.Potion }, new Edit(EditKind.更难爆, 3), plain));
        (list, whole) = (Path.Combine(saved.Folder, "清单.json"), File.ReadAllText(Path.Combine(saved.Folder, "清单.json")));
        Broken();
        File.Copy(Path.Combine(saved.Folder, saved.Files[0].Name), Path.Combine(home, "Envir", "Drops", saved.Files[0].Name), true);
        world = World.Load(home);
        bool asked = Store.Unfinished(world) != null;
        Store.Settle(Store.List(world)[0]);
        Check("说了不退就不再问", asked && Store.Unfinished(world) == null);
        Store.Undo(world, Store.List(world)[0]);
        Check("不退的以后还能手工退", world.Files.All(f => old[f.Key] == f.Value.Hash));
    }

    void Folders()
    {
        Check("选的就是它，不多话", World.Elsewhere(home, home) == "" && World.Elsewhere(Path.Combine(home, "Envir", "Drops"), home) == "");
        string inner = Path.Combine(home, "备份", "测试服");
        Check("选了里面别的文件夹，说清楚打开的是外面那个", World.Elsewhere(inner, home).Contains("外面") && World.Elsewhere(work, home).Contains("里面"));
        // 对话框换掉当前文件夹以后，模拟还要是原来那个服的
        string other = Path.Combine(work, "别的服");
        Directory.CreateDirectory(Path.Combine(other, "Envir", "Drops"));
        File.WriteAllText(Path.Combine(other, "Envir", "Drops", "草鸡.txt"), "1/1 苍雷刀\r\n");
        string back = Environment.CurrentDirectory;
        foreach (string moved in new[] { other, work })
        {
            Environment.CurrentDirectory = moved;
            Check("换了当前文件夹，模拟照样对", Simulator.Run(Table("草鸡"), 100, plain).Rows.Single(r => r.Item!.Name == "生肉块").Got == 100);
            Environment.CurrentDirectory = moved;
            Check("带引用的也对", Simulator.Run(Table("灰狼"), 20_000, plain).Rows.Single(r => r.Item!.Name == "回城石").Got > 300);
        }
        Environment.CurrentDirectory = back;
        Check("同名的两件不替用户挑", world.InnerName("一样的名字") == null && world.Suggest("一样的名字").Contains("同甲") && world.Suggest("一样的名字").Contains("同乙") && world.FixLine("1/5 一样的名字") == null);
        Check("共用文件时挖尸体的单独算", plain.For(Table("野鹿"), Monster("野鹿")).Harvest && !plain.For(Table("草鸡"), Monster("草鸡")).Harvest && plain.For(Table("草鸡"), Monster("野鹿")).Harvest);
    }

    // 「物品|@页面」：几率中了再问 00Default.txt 里的那一页（精准爆率、限量）
    void Pages()
    {
        string place = Path.Combine(work, "限量服");
        foreach (string file in Directory.EnumerateFiles(home, "*", SearchOption.AllDirectories))
        {
            string to = Path.Combine(place, Path.GetRelativePath(home, file));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to);
        }
        void Write(string name, string text)
        {
            string path = Path.Combine(place, "Envir", name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text.Replace("\n", "\r\n"));
        }
        const string say = "GLOBALMESSAGE \"<$USERNAME> 爆出了 <$SCATTERITEMNAME>，第 <$STR(G61)> 件\" System\n";
        Write("NPCs/00Default.txt", "[@_LOGIN]\n#ACT\nLOCALMESSAGE 你好 Hint\n\n#INSERT [SystemScripts/限量.txt]\n"
            + "[@限三]\n#IF\nSMALL <$STR(G61)> 3\n#ACT\nINC G61 1\nALLOWDROP 1\n" + say
            + "\n[@限五]\n; 自己限自己的\n#IF\nSMALL U7 5\n#ACT\nINC U7\nALLOWDROP 1\n#ELSEACT\nALLOWDROP 0\n"
            + "[@总给]\n#ACT\nALLOWDROP 1\n[@不给]\n#ACT\nLOCALMESSAGE 没有 Hint\n[@写零]\n#ACT\nALLOWDROP 0\n[@光写]\n#ACT\nALLOWDROP\n"
            + "[@看等级]\n#IF\nLEVEL > 50\n#ACT\nALLOWDROP 1\n[@等级不够]\n#IF\nLEVEL > 99\n#ACT\nALLOWDROP 1\n"
            + "[@零件]\n#IF\nSMALL G62 0\n#ACT\nINC G62 1\nALLOWDROP 1\n[@两段]\n#IF\nSMALL G63 2\n#ACT\nINC G63 1\nALLOWDROP 1\n#IF\nLEVEL > 50\n#ACT\nMOV G63 0\n"
            + "[@加二]\n#IF\nSMALL G64 4\n#ACT\nINC G64 2\nALLOWDROP 1\n[@跳走]\n#ACT\nGOTO @总给\n[@两条件]\n#IF\nSMALL G65 4\nLEVEL > 1\n#ACT\nINC G65 1\nALLOWDROP 1\n[@缩进]\n\t#ACT\n\tALLOWDROP 1\n");
        Write("SystemScripts/限量.txt", "[@外面的]\n#ACT\nALLOWDROP 1\n[@外面限二]\n#IF\nSMALL G66 2\n#ACT\nINC G66 1\nALLOWDROP 1\n");
        const string drops = "1/10 月光戒指|@限三\n1/4 小红药|@总给\n1/5 小蓝药|@没这页\n1/3 RedHerb|@不给 ;停了\n1/6 青石剑|@看等级 Q\n1/6 青石剑|@看等级\n1/8 铜戒指|@限三\n1/20 铜戒指\n1/2 GROUP*\n{\n1/1 苍雷刀|@限五\n1/1 回城石\n\t\n}\n"
            + "1/2 GROUP^\n{\n1/2 星河战甲|@不给\n1/1 练习木剑\n}\n1/2 Gold 100\n";
        Write("Drops/试验怪.txt", drops);
        Write("Drops/00Strongbox.txt", "1/100 铜戒指\n1/10 小红药|@总给\n1/2 GROUP\n{\n1/2 小蓝药|@总给\n1/3 回城石\n}\n");
        Write("Drops/00Fishing.txt", "1/9 生肉块|@限三\n");
        Write("Drops/DragonItem.txt", "1/10 苍雷刀|@限三 3\n1/2 小红药 3\n");
        Write("Drops/写错的怪.txt", "1/5 小红药|@页;补血\n1/5 小红药 |@总给\n1/5 止血草|@总给\n1/5\t小红药|@总给\n1/5 倚天长剑|@总给\n1/5 Gold|@总给 100\n1/5 小红药|总给\n1/5 GroupBadge|@总给\n1/5 小红药|@带-横\n");
        Write("NPCs/商人.txt", "[@MAIN]\n#ACT\nDROP 礼包/新手.txt\n");

        world = World.Load(place);
        // 工具看懂的和引擎真跑出来的要一样
        (string Page, Gate Want, int Most)[] want = [("@限三", Gate.限量, 3), ("@限五", Gate.限量, 5), ("@总给", Gate.总是放行, 0), ("@外面的", Gate.总是放行, 0), ("@不给", Gate.从不放行, 0), ("@写零", Gate.从不放行, 0), ("@光写", Gate.从不放行, 0),
            ("@零件", Gate.从不放行, 0), ("@没这页", Gate.没有这一页, 0), ("@带-横", Gate.没有这一页, 0), ("@看等级", Gate.看脚本, 0), ("@等级不够", Gate.看脚本, 0), ("@两段", Gate.看脚本, 0), ("@加二", Gate.看脚本, 0), ("@跳走", Gate.看脚本, 0), ("@两条件", Gate.看脚本, 0), ("@缩进", Gate.看脚本, 0)];
        Verify.EngineScripts(place);
        var asked = new Dictionary<string, long>();
        foreach (var (page, gate, most) in want)
        {
            var rule = world.Pages.Rule(page);
            Check($"{page} 看成{gate}", rule.Gate == gate && rule.Most == most, rule);
            asked[page] = Victim.Ask(page, world.Items[0], 9);
            if (gate == Gate.限量) Check($"{page} 引擎真跑 9 次放行 {most} 次", asked[page] == most, asked[page]);
            else if (gate == Gate.总是放行) Check($"{page} 引擎每次都放行", asked[page] == 9, asked[page]);
            else if (rule.Shut) Check($"{page} 引擎一次都不放行", asked[page] == 0, asked[page]);
        }
        Check("看等级的引擎按等级放", asked["@看等级"] == 9 && asked["@等级不够"] == 0);
        Check("限五是每人的，限三是全服的", world.Pages.Rule("@限五").EachPlayer && !world.Pages.Rule("@限三").EachPlayer);
        Check("页名不分大小写", world.Pages.Rule("@限三") is { Var: "G61" });

        foreach (var table in world.Tables.Where(t => t.Kind != TableKind.Dragon && t.File != "写错的怪.txt")) Check("和引擎读出来的一样 " + table.File, Verify.Same(table, out string why), why);
        Check("页面记住了，写法照抄", Leaf("试验怪", "月光戒指") is { Kind: "月光戒指|@限三", Page.Page: "@限三" });
        var box = world.Tables.Single(t => t.File == "00Strongbox.txt");
        Check("宝箱里带页面的不算", box.Leaves.Count() == 2 && box.Bad.Count == 2 && box.Bad.All(b => b.Reason.Contains("宝箱的爆率不能带页面")), box.Bad.Count);
        Check("钓鱼的可以带", world.Tables.Single(t => t.File == "00Fishing.txt").Leaves.Single().Page!.Most == 3);
        Check("火龙的读不了，说清楚", world.Tables.Single(t => t.Kind == TableKind.Dragon) is { Nodes.Count: 1, Bad: [{ } hot] } && hot.Reason.Contains("不能带页面"));

        // 三方对账，这回引擎真的跑页面
        const int kills = 60_000;
        Verify.EngineLimits(new Dictionary<string, int>());
        foreach (var (rates, map) in new[] { (plain, "m01"), (plain with { Item = 40, Map = 250 }, "m02") })
        {
            Victim.Forget();
            Victim.Kill(Monster("试验怪"), Table("试验怪"), kills, world.Maps.Single(m => m.FileName == map), rates);
            var result = Simulator.Run(Table("试验怪"), kills, rates);
            foreach (var group in result.Rows.GroupBy(r => r.Item!.Name))
            {
                double room = 5.5 * Math.Sqrt(group.Sum(r => r.PerKill * kills)) + 2, expected = group.Where(r => !r.Quest).Sum(r => r.Expected);
                long real = Victim.Items.GetValueOrDefault(group.Key), got = group.Where(r => !r.Quest).Sum(r => r.Got);
                Check($"限量 {group.Key}：引擎和算的对得上", Math.Abs(real - expected) < room, $"引擎 {real}，算出来 {expected}");
                Check($"限量 {group.Key}：模拟和算的对得上", Math.Abs(got - expected) < room, $"模拟 {got}，算出来 {expected}");
            }
            SimRow Row(string name, bool page = true) => result.Rows.Single(r => r.Item!.Name == name && r.Page != null == page && !r.Quest);
            Check("限三件是两条合起来三件", Row("月光戒指").Got + Row("铜戒指").Got == 3 && Math.Abs(Row("月光戒指").Expected + Row("铜戒指").Expected - 3) < 1e-6 && Row("月光戒指").Refused > 100, Row("月光戒指"));
            Check("引擎也不超过三件", Victim.Items.GetValueOrDefault("月光戒指") <= 3);
            Check("同一件东西不带页面的那一条照掉", Row("铜戒指", false).Got > 1000);
            Check("每人五件", Row("苍雷刀").Got == 5 && Victim.Items["苍雷刀"] == 5, Victim.Items["苍雷刀"]);
            Check("没这一页、不放行的一件不掉", Row("小蓝药").Got == 0 && Row("RedHerb").Got == 0 && Row("星河战甲").Got == 0 && Row("小蓝药").Refused > 1000 && !Victim.Items.ContainsKey("小蓝药") && !Victim.Items.ContainsKey("RedHerb"));
            Check("先到组里被挡掉的占着位子", Math.Abs(Row("练习木剑", false).PerKill - 1.0 / rates.Denominator(2, rates.Item) * (1 - 1.0 / rates.Denominator(2, rates.Item))) < 1e-12);
        }
        var firm = Simulator.Run(Table("试验怪"), 5000, plain, allow: false);
        Check("要看脚本的当成不放行", firm.Rows.Where(r => r.Item!.Name == "青石剑").All(r => r is { Got: 0, Expected: 0, Refused: > 0 }));
        var few = Enumerable.Range(0, 4000).Average(_ => Simulator.Run(Table("试验怪"), 8, plain).Rows.Where(r => r.Page?.Page == "@限三").Sum(r => r.Got));
        Check("杀得少的时候平均数也准", Math.Abs(few - Odds.Capped(0.1 + 0.125, 8, 3)) < 0.1, $"{few} {Odds.Capped(0.225, 8, 3)}");
        Check("必中的限量", Odds.Capped(1, 10, 3) == 3 && Odds.Capped(1, 2, 3) == 2 && Odds.Capped(2, 5, 7) == 7 && Math.Abs(Odds.Capped(0.001, 1000, 1000) - 1) < 1e-9);
        var both = Simulator.Run(Table("试验怪"), 20_000, plain, new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["铜戒指"] = 50, ["小红药"] = 7 });
        Check("每日限爆和页面一起算", both.Rows.Where(r => r.Item!.Name == "铜戒指").Sum(r => r.Got) == 50 && both.Rows.Single(r => r.Item!.Name == "小红药") is { Got: 7, Blocked: > 1000 });

        // 检查
        var issues = Checker.Run(world, new HighOdds(), plain);
        bool Has(string file, int line, string kind, string words) => issues.Any(i => i.File == file && i.Line == line && i.Kind == kind && i.Message.Contains(words));
        Check("没有这一页", Has("试验怪.txt", 2, "爆率页", "没有 [@没这页]"));
        Check("页里没有放行", Has("试验怪.txt", 3, "爆率页", "ALLOWDROP 1"));
        Check("写对的不报", !issues.Any(i => i.File == "试验怪.txt" && i.Line is 0 or 1 or 5 or 6 && i.File == "试验怪.txt"), string.Join("|", issues.Where(i => i.File == "试验怪.txt")));
        Check("限量的不算爆得太高", !issues.Any(i => i.Kind == Checker.High && i.Text.Contains("|@")));
        const string bad = "写错的怪.txt";
        Check("注释粘在页名上", Has(bad, 0, "爆率页", "空一格"));
        Check("页面前面空了一格", Has(bad, 1, "爆率页", "不限量"));
        Check("显示名带页面", Has(bad, 2, "物品不存在", "RedHerb"));
        Check("没这件物品，不把页名当成物品名", Has(bad, 4, "物品不存在", "没有「倚天长剑」"));
        Check("金币不能带", Has(bad, 5, "读不了的行", "金币不能带页面"));
        Check("少了 @", Has(bad, 6, "读不了的行", "小红药|@页名"));
        Check("组名开头的物品带页面", Has(bad, 7, "组写错", "GroupBadge"));

        // 自动改、手工改、存盘：页面一个字都不丢
        string Raw(string file) => File.ReadAllText(Path.Combine(place, "Envir", "Drops", file));
        var fix = Planner.Fix(world, plain);
        Check("自动改只改物品名，页面留着", fix.Rows.Select(r => r.New).SequenceEqual(["1/5 RedHerb|@总给", "1/5 小红药|@总给"]), string.Join("|", fix.Rows.Select(r => r.New)));
        Check("宝箱里的不乱改", fix.Skipped.Count(s => s.StartsWith("00Strongbox")) == 2);
        string before = Raw("试验怪.txt");
        Plan Change(DropNode node, Edit edit) => Planner.Change(world, [node], edit, plain);
        var plan = Change(Leaf("试验怪", "月光戒指"), new Edit(EditKind.更难爆, 3));
        Check("改几率", plan.Rows is [{ New: "1/30 月光戒指|@限三", Before: "10.0 只出 1 件，全服最多 3 件", After: "30 只出 1 件，全服最多 3 件" }] || plan.Rows[0].Before.Contains("最多 3 件"), plan.Rows[0].Before + plan.Rows[0].After);
        Store.Save(plan);
        Check("别的行都没动", Raw("试验怪.txt") == before.Replace("1/10 月光戒指|@限三", "1/30 月光戒指|@限三") && Leaf("试验怪", "月光戒指").Page!.Most == 3);
        Store.Undo(world, Store.List(world)[0]);
        Check("退回一个字不差", Raw("试验怪.txt") == before);
        Check("停掉", Change(Leaf("试验怪", "RedHerb"), new Edit(EditKind.停掉不爆)).Rows is [{ New: ";1/3 RedHerb|@不给 ;停了" }]);
        plan = Change(Leaf("试验怪", "青石剑"), new Edit(EditKind.换成别的物品, Item: "Lucky Coin"));
        Check("换物品，页面跟着", plan.Rows is [{ New: "1/6 LuckyCoin|@看等级 Q" }] && plan.Rows[0].Note.Contains("[@看等级]"), plan.Rows[0].New);
        Check("换物品连页面一起换", Change(Leaf("试验怪", "小红药"), new Edit(EditKind.换成别的物品, Item: "止血草|@限五")).Rows is [{ New: "1/4 RedHerb|@限五", After: var capped }] && capped.Contains("每人最多 5 件"));
        Check("带页面的不换成金币", Change(Leaf("试验怪", "小红药"), new Edit(EditKind.换成别的物品, Item: "Gold 5")) is { Rows.Count: 0, Skipped.Count: 1 });
        Check("改到 1/1 的限量不标必掉", Change(Leaf("试验怪", "月光戒指"), new Edit(EditKind.几率改成, 1)).Rows is [{ Sure: false }] && Change(Leaf("试验怪", "小红药"), new Edit(EditKind.几率改成, 1)).Rows is [{ Sure: true }]);
        plan = Planner.AddTo(world, [Monster("草鸡")], new Edit(EditKind.加一行, 50, "苍雷刀|@限三"), plain);
        Check("加一行带页面", plan.Rows is [{ New: "1/50 苍雷刀|@限三", After: "50 只出 1 件，全服最多 3 件" }], plan.Rows[0].After);
        Check("加的页面还没写，说一声", Planner.AddTo(world, [Monster("草鸡")], new Edit(EditKind.加一行, 50, "苍雷刀|@还没写"), plain).Rows[0] is { After: "不会掉", Note: var warn } && warn.Contains("没有 [@还没写]"));
        Check("页名写错不让加", Throws(() => Planner.AddTo(world, [Monster("草鸡")], new Edit(EditKind.加一行, 5, "苍雷刀|限三"), plain)).Contains("|@页名") && Throws(() => Planner.AddTo(world, [Monster("草鸡")], new Edit(EditKind.加一行, 5, "金币 50|@限三"), plain)).Contains("金币"));
        plan = Planner.Batch(world, new Filter { Paged = false }, new Edit(EditKind.更难爆, 2), plain);
        Check("批量可以不动带脚本页的", plan.Rows.Any(r => r.File == "试验怪.txt") && !plan.Rows.Any(r => r.File == "试验怪.txt" && r.Old.Contains("|@")));
        Check("也可以只挑带脚本页的", Planner.Batch(world, new Filter { Paged = true }, new Edit(EditKind.更难爆, 2), plain).Rows is { Count: > 5 } only && only.All(r => r.New.Contains("|@")));

        // 别的脚本也动这个变量（每天清零最常见），就不说死「最多 3 件」
        Check("没别处改的不提醒", world.Pages.Rule("@限三") is { Elsewhere: false, Why: "" } && world.Pages.Rule("@限五") is { Elsewhere: false } && world.Pages.Rule("@外面限二") is { Most: 2, Elsewhere: false });
        Write("Robot/每天.txt", "[@问一下]\n#IF\nLARGE G61 2\n#ACT\nLOCALMESSAGE <$STR(G61)> Hint\n;MOV G61 0\nMOV G610 0\n");
        world = World.Load(place);
        Check("只看不改、注释、别的变量都不算", world.Pages.Rule("@限三") is { Elsewhere: false });
        Write("Robot/每天.txt", "[@比较]\n#IF\nNOT SMALL G61 3\nnot equal G61 2\n#ACT\nMOV G610 0\n");
        world = World.Load(place);
        Check("反向条件只读变量", world.Pages.Rule("@限三") is { Elsewhere: false });
        Write("Robot/每天.txt", "[@零点]\n#ACT\nCLEARVAR G60 5\n");
        world = World.Load(place);
        Check("按段清零要报原文件和行号", world.Pages.Rule("@限三") is { Elsewhere: true, Why: var clearReason } &&
            clearReason.Contains("Robot/每天.txt 第 3 行") && !world.Pages.Rule("@外面限二").Elsewhere && !world.Pages.Rule("@限五").Elsewhere);
        Write("Robot/每天.txt", "[@零点]\n#ACT\nclearvar g62 5\n");
        world = World.Load(place);
        Check("按段清零含最后一个，不含前一个", world.Pages.Rule("@外面限二").Elsewhere && !world.Pages.Rule("@限三").Elsewhere);
        Write("Robot/每天.txt", "[@零点]\n#ACT\nCLEARVAR G60 1\nCLEARVAR G60 1001\nCLEARVAR G61 0\n");
        world = World.Load(place);
        Check("清零数量不能越界", world.Pages.Rule("@限三") is { Elsewhere: false });

        foreach (string file in new[] { "Robot/每天.txt", "NPCs/商人.txt", "NPCs/00Default.txt", "SystemScripts/限量.txt", "Drops/试验怪.txt" })
        {
            string path = Path.Combine(place, "Envir", file);
            var originalBytes = File.ReadAllBytes(path);
            try
            {
                using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    world = World.Load(place);
                    var lockedIssues = Checker.Run(world, new HighOdds(), plain);
                    Check("逐文件提示 " + file, lockedIssues.Count(i => i.Level == Level.看一眼 &&
                        i.Message.Contains(file) && i.Message.Contains("跳过")) == 1 &&
                        world.Files.ContainsKey("00Fishing.txt") &&
                        (file != "NPCs/00Default.txt" || world.Pages.Rule("@限三").Gate == Gate.看脚本) &&
                        (file != "SystemScripts/限量.txt" || world.Pages.Rule("@外面限二").Gate == Gate.看脚本) &&
                        (file != "Drops/试验怪.txt" || !world.Files.ContainsKey("试验怪.txt")));
                }
                Check("跳过的原文件不变 " + file, originalBytes.SequenceEqual(File.ReadAllBytes(path)));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Check("其余文件照常读取 " + file, false, error.GetType().Name);
            }
        }
        Write("Robot/每天.txt", "[@零点]\n#ACT\nMOV G61 0\n");
        world = World.Load(place);
        Check("每天清零的提醒一句", world.Pages.Rule("@限三") is { Elsewhere: true, Most: 3, Words: "，全服最多 3 件，别处会改" } && Checker.Run(world, new HighOdds(), plain).Any(i => i is { Kind: "爆率页", Level: Level.看一眼, File: "试验怪.txt", Line: 0 } && i.Message.Contains("Robot/每天.txt 第 3 行") && i.Message.Contains("每天 3 件")), world.Pages.Rule("@限三"));
        Check("别的变量不受牵连", world.Pages.Rule("@限五") is { Elsewhere: false });

        // 引用了工具看不全的东西，就不说死
        Write("NPCs/00Default.txt", "[@_LOGIN]\n#INCLUDE [SystemScripts/别处.txt] @片段\n");
        world = World.Load(place);
        Check("有 #INCLUDE 时找不到页只提醒", world.Pages.Rule("@限三") is { Gate: Gate.看脚本, Why.Length: > 0 } && Checker.Run(world, new HighOdds(), plain).Any(i => i is { Kind: "爆率页", Level: Level.看一眼, File: "试验怪.txt", Line: 0 }));
        File.Delete(Path.Combine(place, "Envir", "NPCs", "00Default.txt"));
        world = World.Load(place);
        Check("没有 00Default.txt 也读得了", world.Pages.Rule("@限三").Gate == Gate.没有这一页);
        world = World.Load(home);
    }

    void Safety()
    {
        Check("不存在的物品不让写", Throws(() => Planner.AddTo(world, [Monster("草鸡")], new Edit(EditKind.加一行, 5, "倚天长剑"), plain)).Contains("没有"));
        Check("会被当成组的物品不让写", Throws(() => Planner.AddTo(world, [Monster("草鸡")], new Edit(EditKind.加一行, 5, "GroupBadge"), plain)).Contains("改名"));
        Check("倍数不能是 0", Throws(() => Planner.Batch(world, new Filter(), new Edit(EditKind.更容易爆, 0), plain)).Length > 0);
        var plan = Planner.Change(world, [Leaf("草鸡", "练习木剑")], new Edit(EditKind.几率改成, 50), plain);
        string path = Path.Combine(home, "Envir", "Drops", "草鸡.txt");
        byte[] original = File.ReadAllBytes(path);
        File.AppendAllText(path, ";别人加的\r\n");
        Check("别处改过就不写", Throws(() => Store.Save(plan)).Contains("别的地方") && File.ReadAllText(path).EndsWith(";别人加的\r\n"));
        File.WriteAllBytes(path, original);
        var saved = Store.Save(plan);
        File.AppendAllText(path, ";后来加的\r\n");
        Check("退回前看得出又动过", Store.ChangedSince(world, saved) is ["草鸡.txt"]);
        File.WriteAllBytes(path, original);

        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        File.WriteAllBytes(path, Encoding.GetEncoding("GB18030").GetBytes("1/3 小红药\r\n1/5 RedHerb\r\n"));
        world = World.Load(home);
        Check("GBK 的只查不改", Checker.Run(world, new HighOdds(), plain).Any(i => i.Kind == "编码" && i.File == "草鸡.txt") &&
            Planner.Change(world, [Leaf("草鸡", "RedHerb")], new Edit(EditKind.更难爆, 2), plain) is { Rows.Count: 0, Skipped.Count: 1 });
        Check("工具没往服务端里乱写", Directory.EnumerateFileSystemEntries(home).Select(Path.GetFileName).Order().SequenceEqual(new[] { "Configs", "Envir", "Localization", "Server.MirDB", Store.FolderName }.Order()),
            string.Join(",", Directory.EnumerateFileSystemEntries(home).Select(Path.GetFileName)));
    }
}
finally { Environment.CurrentDirectory = Path.GetTempPath(); try { Directory.Delete(work, true); } catch (IOException) { } }
Console.WriteLine(failed == 0 ? $"全部通过：{passed} 项" : $"{failed} 项不对，{passed} 项通过");
return failed == 0 ? 0 : 1;
