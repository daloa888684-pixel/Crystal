// SPDX-License-Identifier: GPL-3.0-only
using System.Text;
using Server.MirDatabase;

namespace DropTool;

/// <summary>越靠前越要紧。</summary>
public enum Level { 开不了服, 必须改, 建议改, 看一眼 }

/// <summary>检查出来的一条。Line 从 0 数，-1 是整个文件或者跟文件无关。</summary>
public sealed record Issue(Level Level, string Kind, string Message, string File = "", int Line = -1, string Text = "", string Who = "");

/// <summary>“几率明显过高”怎么算，用户可以改。</summary>
public sealed record HighOdds(int ItemLevel = 40, int EasierThan = 50, int TimesMedian = 10);

public static class Checker
{
    /// <summary>这一类按几率从高到低排，别的按文件排。</summary>
    public const string High = "几率可能太高";

    public static List<Issue> Run(World world, HighOdds high, Rates rates)
    {
        var issues = new List<Issue>();
        var seen = new HashSet<(string, int, string)>();
        void Add(Issue issue) { if (issue.Line < 0 || seen.Add((issue.File, issue.Line, issue.Kind))) issues.Add(issue); }

        var users = Users(world);
        string Who(string file) => users.TryGetValue(file, out var names) ? string.Join("、", names.Take(3)) + (names.Count > 3 ? $" 等 {names.Count} 个" : "") : "";

        foreach (var file in world.Files.Values.Where(f => f.Trouble.Length > 0 && users.ContainsKey(f.Name)))
            Add(new(Level.必须改, "编码", file.Trouble, file.Name, Who: Who(file.Name)));

        foreach (var table in world.Tables)
        {
            foreach (var bad in table.Bad.Where(b => world.Files[b.File].Trouble.Length == 0)) // 编码不对的先改编码，改好再看里面
                Add(new(bad.Fatal ? Level.开不了服 : bad.Serious ? Level.必须改 : Level.建议改,
                    bad.Fatal ? "会出错的行" : bad.Reason.StartsWith("物品库里没有") ? "物品不存在" : bad.Reason.Contains("引用") ? "引用" : bad.Reason.Contains("组") ? "组写错" : "读不了的行",
                    bad.Reason, bad.File, bad.Line, bad.Text, Who(bad.File)));
            foreach (var node in table.All) Look(node);
        }

        void Look(DropNode node)
        {
            string text = node.Text.Trim();
            var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            void Say(Level level, string kind, string message) => Add(new(level, kind, message, node.File, node.Line, text, Who(node.File)));
            if (!parts[0].StartsWith("1/")) Say(Level.建议改, "几率写错", $"引擎不看斜杠前面的数，这一行按 1/{node.Chance} 算。百分之几要换算成「1/几」，比如 5% 写 1/20");
            if (node.Gold > int.MaxValue / 3 * 2) Say(Level.必须改, "几率写错", "金币太多了，一行最多写 14 亿");
            if (node.Page is { } page)
            {
                if (page.Shut) Say(Level.必须改, "爆率页", page.Why);
                else if (page.Why.Length > 0) Say(Level.看一眼, "爆率页", page.Why);
            }
            // 分号后面是说明，前面的才算写了东西
            var words = parts.TakeWhile(p => p[0] != ';').ToList();
            if (node.Item == null && node.Level == 0 && words.Skip(2).Any(p => p.Equals("Q", StringComparison.OrdinalIgnoreCase)))
                Say(Level.必须改, "Q 不起作用", (node.Gold > 0 ? "金币" : "组") + "后面的 Q 不起作用，没接任务的人也会掉。Q 只能写在单独一件物品的后面");
            if (node.Item != null && node.Page == null && words.Skip(2).FirstOrDefault(p => p.StartsWith("|@")) is { } apart)
                Say(Level.必须改, "爆率页", $"「{apart}」要紧挨着物品名写，中间不能空格。现在引擎不看它，中了几率就掉，不限量");
            else if (node.Item != null && node.Level == 0 && parts.Length > 2 && !parts[2].Equals("Q", StringComparison.OrdinalIgnoreCase) && !parts[2].StartsWith(';'))
                Say(Level.看一眼, "多写的字", $"物品名后面的「{string.Join(' ', parts.Skip(2))}」引擎不看。数量、等级写在这里都不起作用，要掉几件就写几行");
            if (node.Item != null && node.Parent != null && node.Quest) Say(Level.看一眼, "组里的 Q", "写在组里面的 Q 不起作用，没接任务的人也会爆。Q 要写在单独的行上");
            if (node.Group != null && node.Closed && node.Children.Count == 0) Say(Level.看一眼, "空的组", "这个组里没有东西");
        }

        foreach (var monster in world.Monsters)
        {
            var table = world.TableOf(monster);
            bool any = table?.Leaves.Any() == true, spawned = world.Spawns.ContainsKey(monster);
            string file = world.FileOf[monster] ?? "", name = Names.Monster(monster);
            if (world.FileOf[monster] == null) Add(new(Level.必须改, "文件位置", "数据库里填的爆率文件指到 Drops 文件夹外面去了", Who: name));
            else if (any && !spawned && !world.InScripts(monster))
                Add(new(Level.看一眼, "没有刷的怪", "写了爆率，可是哪张地图都没刷，脚本和配置里也没提到它", file, Who: name));
            else if (!any && spawned)
                Add(new(Level.看一眼, "刷了但不掉东西", table == null ? "没有爆率文件" : "爆率文件是空的", file, Who: name));
        }

        if (Store.Unfinished(world) is { } half) Add(new(Level.必须改, "上次没写完", $"{half.Time:MM-dd HH:mm:ss} 的「{half.Title}」写到一半断了，有的文件改了有的没改。到「退回」里退掉那一次再重新改，直接再改一遍会改重"));
        FindHigh(world, high, rates, Add, Who);

        foreach (string name in world.Files.Keys.Where(f => !users.ContainsKey(f) && f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) && world.Files[f].Lines.Any(l => l.Length > 0 && !l.StartsWith(';'))))
            Add(new(Level.看一眼, "没人用的文件", "没有怪物、没有脚本、也没有别的文件用到它，改了也没效果", name));
        foreach (string item in world.Limits.Keys.Where(i => !world.Items.Any(x => x.Name.Equals(i, StringComparison.OrdinalIgnoreCase))))
            Add(new(Level.建议改, "限爆表", $"每日限爆表里的「{item}」在物品库里找不到，这一条不起作用", "", -1, item));

        foreach (string file in world.Skipped)
        {
            string relative = Path.GetRelativePath(world.Server, file).Replace('\\', '/');
            Add(new(Level.看一眼, "读取文件", $"{relative} 读不了，这次已跳过，检查结果可能不全。请检查文件占用或权限，再点「重新读取」。"));
        }

        return issues.OrderBy(i => i.Level).ThenBy(i => i.Kind, StringComparer.Ordinal).ThenBy(i => i.Kind == High ? "" : i.File, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Kind == High ? 0 : i.Line).ToList();
    }

    /// <summary>
    /// 只看等级够高或者传说以上的装备，中一条就列出来：
    /// 普通怪的实际几率比设的线还容易；或者同一件装备，在这里比在别的怪身上（取中间那个）容易很多倍。
    /// 首领爆得高多半是故意的，所以首领只看后一条。带脚本页的由脚本管着，不算在内。
    /// </summary>
    private static void FindHigh(World world, HighOdds high, Rates rates, Action<Issue> add, Func<string, string> who)
    {
        var found = new List<(DropNode Node, DropTable Table, double PerKill)>();
        foreach (var table in world.Tables.Where(t => t.Kind == TableKind.Monster))
            foreach (var (node, odds) in Odds.PerKill(table.Nodes, rates.For(table)))
                if (node.Item != null && (node.Page is null or { Gate: Gate.总是放行 }) && !node.Top.Quest && Names.IsEquipment(node.Item.Type) && odds > 0) found.Add((node, table, odds));
        var medians = found.GroupBy(f => f.Node.Item!).Where(g => g.Count() >= 3).ToDictionary(g => g.Key, g => g.Select(f => f.PerKill).Order().ElementAt(g.Count() / 2));

        foreach (var (node, table, odds) in found.OrderByDescending(f => f.PerKill))
        {
            var item = node.Item!;
            int level = item.RequiredType == RequiredType.Level ? item.RequiredAmount : 0;
            if (level < high.ItemLevel && item.Grade < ItemGrade.Legendary || !table.Monsters.Any(m => world.Spawns.ContainsKey(m) || world.InScripts(m))) continue;
            bool boss = table.Monsters.All(m => m.IsBoss), absolute = !boss && odds > 1.0 / high.EasierThan;
            bool relative = medians.TryGetValue(item, out double median) && odds > median * high.TimesMedian && odds > (boss ? 1.0 : 0.2) / high.EasierThan;
            if (!absolute && !relative) continue;
            string why = absolute ? $"{(level >= high.ItemLevel ? $"{level} 级" : Names.Grade(item.Grade))}{Names.Type(item.Type)}，{Odds.Plain(odds)}" : $"{Odds.Plain(odds)}，别的怪身上一般是 {Odds.Plain(median)}";
            add(new(Level.看一眼, High, $"{Names.Item(item)}：{why}" + (boss ? "（首领）" : ""), node.File, node.Line, node.Text.Trim(), who(node.File)));
        }
    }

    /// <summary>每个文件是谁在用（引用进来的也算）。</summary>
    public static Dictionary<string, List<string>> Users(World world)
    {
        var users = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var table in world.Tables)
            foreach (string file in table.Files)
            {
                if (!users.TryGetValue(file, out var list)) users[file] = list = [];
                if (table.Kind == TableKind.Monster) list.AddRange(table.Monsters.Select(Names.Monster)); else list.Add(table.Label);
            }
        return users;
    }

    public static string Report(World world, IReadOnlyList<Issue> issues)
    {
        var text = new StringBuilder();
        text.AppendLine($"雄哥引擎 爆率检查　{DateTime.Now:yyyy-MM-dd HH:mm}");
        text.AppendLine("服务端：" + world.Server);
        text.AppendLine($"物品 {world.Items.Count}，怪物 {world.Monsters.Count}，爆率文件 {world.Files.Count}，全服爆率倍数 {world.DropRate}");
        foreach (var level in issues.GroupBy(i => i.Level))
        {
            text.AppendLine().AppendLine($"【{level.Key}】{level.Count()} 条");
            foreach (var kind in level.GroupBy(i => i.Kind))
            {
                text.AppendLine().AppendLine($"  {kind.Key}（{kind.Count()}）");
                foreach (var i in kind)
                    text.AppendLine($"    {(i.File.Length > 0 ? i.File + (i.Line >= 0 ? $" 第 {i.Line + 1} 行" : "") + "　" : "")}{(i.Text.Length > 0 ? $"「{i.Text.Trim(' ').Replace("\t", "［Tab］")}」　" : "")}{i.Message}{(i.Who.Length > 0 ? "　用到它的：" + i.Who : "")}");
            }
        }
        if (issues.Count == 0) text.AppendLine().AppendLine("没有发现问题。");
        return text.ToString();
    }
}
