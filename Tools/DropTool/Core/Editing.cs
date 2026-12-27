// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Server.MirDatabase;

namespace DropTool;

/// <summary>挑出要改哪些条。空的条件不管。</summary>
public sealed record Filter
{
    public string Item { get; init; } = "";
    /// <summary>名字要一模一样。</summary>
    public bool WholeName { get; init; }
    public ItemType? Type { get; init; }
    public ItemGrade? Grade { get; init; }
    public int? MinItemLevel { get; init; }
    public int? MaxItemLevel { get; init; }
    public bool OnlyGold { get; init; }
    /// <summary>true 只要带脚本页的（物品|@页面），false 不要带的。</summary>
    public bool? Paged { get; init; }
    public string Monster { get; init; } = "";
    public bool? Boss { get; init; }
    public int? MinMonsterLevel { get; init; }
    public int? MaxMonsterLevel { get; init; }
    public string Map { get; init; } = "";
    /// <summary>“几分之一”的几在这个范围里。组里的按「组 × 自己」算，免得把稀有组里的 1/1 当成容易爆的。</summary>
    public int? MinChance { get; init; }
    public int? MaxChance { get; init; }

    public static bool Has(string name, string search) => search.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(word => name.Contains(word, StringComparison.OrdinalIgnoreCase));

    public bool Matches(DropNode node)
    {
        if (node.Overall < (MinChance ?? 0) || node.Overall > (MaxChance ?? double.MaxValue)) return false;
        if (Paged != null && Paged != (node.Page != null)) return false;
        if (OnlyGold) return node.Gold > 0;
        if (node.Item is not { } item) return false;
        if (Item.Length > 0 && !(WholeName ? item.Name.Replace(" ", "").Equals(Item.Replace(" ", ""), StringComparison.OrdinalIgnoreCase) || item.FriendlyName.Equals(Item, StringComparison.OrdinalIgnoreCase) : Has(Names.Item(item), Item))) return false;
        if (Type != null && item.Type != Type || Grade != null && item.Grade != Grade) return false;
        int level = item.RequiredType == RequiredType.Level ? item.RequiredAmount : 0;
        return level >= (MinItemLevel ?? int.MinValue) && level <= (MaxItemLevel ?? int.MaxValue);
    }

    public bool AnyMonster => Monster.Length == 0 && Boss == null && MinMonsterLevel == null && MaxMonsterLevel == null && Map.Length == 0;

    public bool Matches(World world, MonsterInfo monster) =>
        (Monster.Length == 0 || Has(Names.Monster(monster), Monster)) && (Boss == null || monster.IsBoss == Boss) &&
        monster.Level >= (MinMonsterLevel ?? 0) && monster.Level <= (MaxMonsterLevel ?? int.MaxValue) &&
        (Map.Length == 0 || world.Spawns.GetValueOrDefault(monster)?.Any(s => Has(Names.Map(s.Map), Map)) == true);
}

public enum EditKind { 更容易爆, 更难爆, 几率改成, 换成别的物品, 停掉不爆, 加一行 }

/// <summary>Number 是倍数或者新的“几分之一”；Item 是要换成、要加的物品名（写 Gold 5000 就是金币）。</summary>
public sealed record Edit(EditKind Kind, double Number = 0, string Item = "", bool Quest = false);

/// <summary>预览里的一行。</summary>
public sealed class PlanRow
{
    public required string File { get; init; }
    /// <summary>从 0 数；-1 是加在文件末尾。</summary>
    public required int Line { get; init; }
    public required string Old { get; init; }
    public required string New { get; init; }
    public required string Who { get; init; }
    /// <summary>物品的显示名。</summary>
    public string What { get; init; } = "";
    public string Note { get; set; } = "";
    public string Before { get; set; } = "";
    public string After { get; set; } = "";
    /// <summary>本来不是每只都掉，改完变成每只必掉。</summary>
    public bool Sure { get; set; }
}

/// <summary>一批改动。只是打算，没写进文件。</summary>
public sealed class Plan(World world, string title)
{
    public World World { get; } = world;
    public string Title { get; private set; } = title;
    /// <summary>备份清单里一眼看得出改了什么。</summary>
    internal void Describe() => Title += Rows.Count == 1 ? $"（{Rows[0].Who}：{(Rows[0].Old.Length > 0 ? Rows[0].Old : Rows[0].New)}）" : $"（{Rows.Count:N0} 行）";
    public List<PlanRow> Rows { get; } = [];
    /// <summary>挑中了但是没改的，和原因。</summary>
    public List<string> Skipped { get; } = [];
    internal Dictionary<string, SortedDictionary<int, string>> Replaced { get; } = new(StringComparer.OrdinalIgnoreCase);
    internal Dictionary<string, List<string>> Added { get; } = new(StringComparer.OrdinalIgnoreCase);

    public IEnumerable<string> FileNames => Replaced.Keys.Union(Added.Keys, StringComparer.OrdinalIgnoreCase);

    /// <summary>改完以后每个文件的样子。</summary>
    public Dictionary<string, TextFile> Result() => FileNames.ToDictionary(name => name, name =>
        (World.Files.GetValueOrDefault(name) ?? new TextFile(name, [])).With(Replaced.GetValueOrDefault(name) ?? [], Added.GetValueOrDefault(name) ?? []), StringComparer.OrdinalIgnoreCase);
}

public static partial class Planner
{
    // 引擎只按空格分段，所以这里也只认空格
    [GeneratedRegex(@"^(\s*)([^ ]+)( +)([^ ]+)")] private static partial Regex Head();

    /// <summary>按条件批量改。</summary>
    public static Plan Batch(World world, Filter filter, Edit edit, Rates rates)
    {
        if (edit.Kind == EditKind.加一行) return AddTo(world, world.Monsters.Where(m => filter.Matches(world, m)), edit, rates);
        var nodes = new List<DropNode>();
        foreach (var table in world.Tables)
        {
            if (table.Kind == TableKind.Monster ? !table.Monsters.Any(m => filter.Matches(world, m)) : !filter.AnyMonster || filter.Item.Length == 0) continue; // 宝箱、钓鱼这些只有点名某件物品才跟着改
            nodes.AddRange(table.Leaves.Where(filter.Matches));
        }
        return Change(world, nodes, edit, rates);
    }

    /// <summary>改挑好的几条。</summary>
    public static Plan Change(World world, IEnumerable<DropNode> nodes, Edit edit, Rates rates)
    {
        string title = edit.Kind switch
        {
            EditKind.更容易爆 or EditKind.更难爆 => $"{edit.Kind} {edit.Number:0.##} 倍",
            EditKind.几率改成 => $"几率改成 1/{edit.Number:0}",
            EditKind.换成别的物品 => "换成 " + edit.Item,
            _ => edit.Kind.ToString(),
        };
        var plan = new Plan(world, title);
        if (edit.Kind is EditKind.更容易爆 or EditKind.更难爆 && !(edit.Number is > 0 and <= 1_000_000)) throw new UserException("倍数要大于 0。");
        if (edit.Kind == EditKind.几率改成 && !(edit.Number is >= 1 and <= int.MaxValue && edit.Number == Math.Floor(edit.Number))) throw new UserException("几率要写成 1/几，斜杠后面是 1 以上的整数。");
        string swap = edit.Kind == EditKind.换成别的物品 ? ItemWord(world, edit.Item) : "";

        string shut = swap.Length > 0 ? PageTrouble(world, "1/1 " + swap) : "";

        var users = Checker.Users(world);
        foreach (var node in nodes.DistinctBy(n => (n.File.ToLowerInvariant(), n.Line)))
        {
            string where = $"{node.File} 第 {node.Line + 1} 行「{node.Text.Trim()}」";
            if (world.Files[node.File].Trouble is { Length: > 0 } trouble) { plan.Skipped.Add($"{where}：{trouble}"); continue; }
            var match = Head().Match(node.Text);
            string text = node.Text, note = "";
            switch (edit.Kind)
            {
                case EditKind.停掉不爆:
                    if (node.Group != null)
                    {
                        if (node.EndLine <= node.Line) { plan.Skipped.Add($"{where}：组跨了几个文件，要手工改"); continue; }
                        for (int line = node.Line + 1; line <= node.EndLine; line++) Put(plan, node.File, line, ";" + world.Files[node.File].Lines[line]);
                        note = $"整个组 {node.EndLine - node.Line + 1} 行都停掉";
                    }
                    text = ";" + text;
                    break;
                case EditKind.换成别的物品:
                    if (node.Item == null) { plan.Skipped.Add($"{where}：不是物品"); continue; }
                    string put = swap;
                    note = shut.TrimStart('；');
                    if (node.Page != null && !swap.Contains("|@"))
                    {
                        if (swap.StartsWith("Gold ")) { plan.Skipped.Add($"{where}：带着脚本页，换成金币就没有页面管着了，要手工改"); continue; }
                        put += LineReader.SplitPage(match.Groups[4].Value).Page;
                        note = $"还是由 [{node.Page.Page}] 这一页管着，页里写了旧物品的名字要自己改";
                    }
                    text = text[..match.Groups[4].Index] + put + text[(match.Groups[4].Index + match.Groups[4].Length)..];
                    break;
                default:
                    double chance = Math.Max(1, node.Chance);
                    double wanted = edit.Kind == EditKind.几率改成 ? edit.Number : edit.Kind == EditKind.更容易爆 ? chance / edit.Number : chance * edit.Number;
                    int next = (int)Math.Clamp(Math.Round(wanted, MidpointRounding.AwayFromZero), 1, int.MaxValue);
                    if (next == node.Chance && match.Groups[2].Value.StartsWith("1/"))
                    {
                        plan.Skipped.Add($"{where}：" + (next == 1 && wanted < 1 ? "已经是 1/1，不能再高了" + (node.Parent != null ? "，要改组那一行" : "") : "改完四舍五入还是一样"));
                        continue;
                    }
                    if (edit.Kind != EditKind.几率改成 && Math.Abs(next - wanted) > wanted * 0.1) note = wanted < 1 ? "到 1/1 就到头了" : "数太小，四舍五入后不是正好这个倍数";
                    text = text[..match.Groups[2].Index] + "1/" + next + text[(match.Groups[2].Index + match.Groups[2].Length)..];
                    break;
            }
            if (node.Parent?.Group is GroupMode.Random or GroupMode.First) note += (note.Length > 0 ? "；" : "") + "在组里，同组别的东西也会跟着变一点";
            if (text == node.Text) { plan.Skipped.Add($"{where}：本来就是这样"); continue; }
            Put(plan, node.File, node.Line, text);
            var who = users.GetValueOrDefault(node.File) ?? [];
            if (who.Count > 1) note += (note.Length > 0 ? "；" : "") + $"{who.Count} 只怪共用这一行，会一起变";
            plan.Rows.Add(new PlanRow { File = node.File, Line = node.Line, Old = node.Text.Trim(), New = text.Trim(), Who = Short(who), What = node.Kind, Note = note });
        }
        return Finish(plan, rates);
    }

    /// <summary>给几只怪各加一行。</summary>
    public static Plan AddTo(World world, IEnumerable<MonsterInfo> monsters, Edit edit, Rates rates)
    {
        if (!(edit.Number is >= 1 and <= int.MaxValue && edit.Number == Math.Floor(edit.Number))) throw new UserException("几率要写成 1/几，斜杠后面是 1 以上的整数。");
        string line = $"1/{edit.Number:0} {ItemWord(world, edit.Item)}{(edit.Quest ? " Q" : "")}";
        string shut = PageTrouble(world, line);
        var plan = new Plan(world, "加一行 " + line);
        foreach (var group in monsters.GroupBy(m => world.FileOf[m], StringComparer.OrdinalIgnoreCase))
        {
            string who = Short(group.Select(Names.Monster).ToList());
            if (group.Key == null) { plan.Skipped.Add($"{who}：爆率文件指到 Drops 外面去了"); continue; }
            var table = world.TableOf(group.First());
            if (world.Files.GetValueOrDefault(group.Key) is { Trouble.Length: > 0 } file) { plan.Skipped.Add($"{who}：{file.Trouble}"); continue; }
            if (table?.OpenGroup == true) { plan.Skipped.Add($"{who}：文件里有没写完的组，加在后面不起作用，先改好组"); continue; }
            if (!plan.Added.TryGetValue(group.Key, out var added)) plan.Added[group.Key] = added = [];
            added.Add(line);
            int all = table?.Monsters.Count ?? group.Count();
            plan.Rows.Add(new PlanRow
            {
                File = group.Key, Line = -1, What = edit.Item, Old = "", New = line, Who = table == null ? who : Short(table.Monsters.Select(Names.Monster).ToList()),
                Note = (table == null ? "这只怪还没有爆率文件，会新建一个" : "") + (all > group.Count() ? $"{all} 只怪共用这个文件，会一起加" : "") + shut,
            });
        }
        return Finish(plan, rates);
    }

    /// <summary>把引擎读不了、但意思很清楚的行改好。</summary>
    public static Plan Fix(World world, Rates rates)
    {
        var plan = new Plan(world, "改好写错的行");
        var users = Checker.Users(world);
        var unsure = new Dictionary<string, HashSet<int>>(StringComparer.OrdinalIgnoreCase);
        foreach (var bad in world.Tables.Where(t => t.Kind != TableKind.Dragon).SelectMany(t => t.Bad).DistinctBy(b => (b.File.ToLowerInvariant(), b.Line)))
        {
            string where = $"{bad.File} 第 {bad.Line + 1} 行「{bad.Text.Trim()}」：";
            if (world.Files[bad.File].Trouble is { Length: > 0 } trouble) { plan.Skipped.Add(where + trouble); continue; }
            if (world.ReadLine(bad.Text) is { Page: not null } || bad.Text.Contains("|@") && world.Tables.Any(t => t.NoPages && t.Files.Contains(bad.File, StringComparer.OrdinalIgnoreCase))) { plan.Skipped.Add(where + bad.Reason); continue; }
            if (world.FixLine(bad.Text) is not { } text || text == bad.Text) { plan.Skipped.Add(where + bad.Reason); continue; }
            if (!unsure.TryGetValue(bad.File, out var kept)) unsure[bad.File] = kept = LineReader.Unsure(world.Files[bad.File].Lines);
            if (kept.Contains(bad.Line)) { plan.Skipped.Add(where + "在组里，组的写法引擎不认得或者不规矩。单独改好这一行，它会脱开组的几率自己掉，要连组一起手工改"); continue; }
            if (!text.StartsWith(';') && world.ReadLine(text) is { } fixedLine && !Grouped(world, bad) && rates.Denominator(fixedLine.Chance, 0) <= 1) { plan.Skipped.Add(where + "改好以后每只必掉，不替你改。确定要必掉就自己改：" + bad.Reason); continue; }
            Put(plan, bad.File, bad.Line, text);
            plan.Rows.Add(new PlanRow { File = bad.File, Line = bad.Line, Old = bad.Text.Trim(' '), New = text.Trim(), Who = Short(users.GetValueOrDefault(bad.File) ?? []), Note = text.StartsWith(';') ? "当成标题，前面加了分号" : "改好以后这一行开始起作用" });
        }
        return Finish(plan, rates);
    }

    /// <summary>这一行在一个写完整的组里面。</summary>
    private static bool Grouped(World world, BadLine bad) => world.Tables.Any(t => t.All.Any(n => n.Group != null && n.Closed && n.File.Equals(bad.File, StringComparison.OrdinalIgnoreCase) && n.Line < bad.Line && bad.Line < n.EndLine));

    /// <summary>新写的这一行带着页面，可是那一页不会放行，先说一声。</summary>
    private static string PageTrouble(World world, string line) => world.ReadLine(line)?.Page is { } page && world.Pages.Rule(page) is { Why.Length: > 0 } rule ? "；" + rule.Why : "";

    /// <summary>写进爆率文件的那个字。可以带脚本页，写成「屠龙|@爆屠龙」。</summary>
    private static string ItemWord(World world, string name)
    {
        name = name.Trim().Replace('｜', '|');
        if (name.IndexOf('|') is >= 0 and var bar)
        {
            string label = name[(bar + 1)..].Trim(), word = ItemWord(world, name[..bar]);
            if (word.StartsWith("Gold ")) throw new UserException("金币不能带脚本页。");
            if (!EngineHost.IsLabel(label)) throw new UserException($"脚本页「{label}」写得不对。要写成「物品名|@页名」，@ 后面只能是中文、字母、数字和下划线，最多 25 个字。");
            return word + "|" + label;
        }
        var gold = Regex.Match(name, @"^(?:Gold|金币)\s*(\d+)$", RegexOptions.IgnoreCase);
        if (gold.Success && uint.TryParse(gold.Groups[1].Value, out uint amount) && amount is > 0 and <= 1_400_000_000) return "Gold " + amount;
        var shown = world.Items.Where(i => i.FriendlyName.Equals(name, StringComparison.OrdinalIgnoreCase) || Names.Item(i).Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
        var item = world.FindItem(name) ?? (shown.Count == 1 ? shown[0] : null);
        if (item == null) throw new UserException(shown.Count > 1 ? $"叫「{name}」的物品有 {shown.Count} 件，请写内部名：{string.Join("、", shown.Take(8).Select(i => i.Name))}" : name.Length == 0 ? "还没写物品名。" : $"物品库里没有「{name}」。");
        string plain = item.Name.Replace(" ", "");
        // 问一遍引擎：名字特别的物品（比如 GROUP 开头）写进爆率会被当成别的东西
        if (EngineHost.ReadLine("1/1 " + plain)?.Item != item) throw new UserException($"「{item.Name}」这个名字写在爆率里引擎认不出来，要先在数据库里改名。");
        return plain;
    }

    private static string Short(IReadOnlyList<string> names) => string.Join("、", names.Take(3)) + (names.Count > 3 ? $" 等 {names.Count} 只" : "");

    private static void Put(Plan plan, string file, int line, string text)
    {
        if (!plan.Replaced.TryGetValue(file, out var lines)) plan.Replaced[file] = lines = [];
        lines[line] = text;
    }

    /// <summary>把改完的样子按引擎的规矩重读一遍，算出改前改后实际多少只出一件。</summary>
    private static Plan Finish(Plan plan, Rates rates)
    {
        if (plan.Rows.Count == 0) return plan;
        plan.Describe();
        var world = plan.World;
        var result = plan.Result();
        var names = result.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var before = Collect(world.Tables.Where(t => t.Files.Any(names.Contains)));
        var after = Collect(world.Parse(name => result.GetValueOrDefault(name) ?? world.Files.GetValueOrDefault(name), names));
        var appended = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in plan.Rows)
        {
            int line = row.Line;
            if (line < 0)
            {
                int nth = appended.GetValueOrDefault(row.File);
                appended[row.File] = nth + 1;
                line = result[row.File].Lines.Length - plan.Added[row.File].Count + nth;
            }
            else row.Before = Say(before.GetValueOrDefault((row.File.ToLowerInvariant(), line)));
            var (now, then) = (row.Line < 0 ? default : before.GetValueOrDefault((row.File.ToLowerInvariant(), line)), after.GetValueOrDefault((row.File.ToLowerInvariant(), line)));
            row.Sure = !row.New.StartsWith(';') && (then.Leaf?.Page is null or { Gate: Gate.总是放行 }) && then.PerKill >= 0.995 && now.PerKill < 0.995;
            row.After = row.New.StartsWith(';') ? row.Before.Length > 0 ? "不爆" : "" : Say(after.GetValueOrDefault((row.File.ToLowerInvariant(), line)));
        }
        return plan;

        static string Say((DropNode? Leaf, double PerKill) value) => value.Leaf?.Say(value.PerKill) ?? "";

        Dictionary<(string, int), (DropNode? Leaf, double PerKill)> Collect(IEnumerable<DropTable> tables)
        {
            var found = new Dictionary<(string, int), (DropNode?, double)>();
            foreach (var table in tables.Where(t => t.Kind == TableKind.Monster))
                foreach (var (leaf, odds) in Odds.PerKill(table.Nodes, rates.For(table))) found.TryAdd((leaf.File.ToLowerInvariant(), leaf.Line), (leaf, odds));
            return found;
        }
    }
}

/// <summary>一次备份。Before 是空的表示那时候还没有这个文件。</summary>
public sealed record BackupFile(string Name, string? Before, string? After);
public sealed record Backup(DateTime Time, string Title, List<BackupFile> Files)
{
    [System.Text.Json.Serialization.JsonIgnore] public string Folder { get; init; } = "";
    /// <summary>写之前先记「正在写」，全部写完再去掉。打开时还是「正在写」，就是上次写到一半断了。</summary>
    public string State { get; init; } = "";
}

/// <summary>写文件：先核对没人动过，再备份，再换。中途出错就全部换回来。</summary>
public static class Store
{
    public const string FolderName = "爆率工具备份";
    private const string ListName = "清单.json";
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static Backup Save(Plan plan)
    {
        var result = plan.Result();
        foreach (string name in result.Keys)
        {
            string path = PathOf(plan.World, name);
            string now = File.Exists(path) ? TextFile.HashOf(File.ReadAllBytes(path)) : "";
            if (now != (plan.World.Files.GetValueOrDefault(name)?.Hash ?? "")) throw new UserException($"{name} 在别的地方被改过了，点「重新读取」再改一次。什么都没写。");
        }
        return Write(plan.World, plan.Title, result.ToDictionary(r => r.Key, r => (byte[]?)r.Value.ToBytes()));
    }

    public static List<Backup> List(World world)
    {
        var list = new List<Backup>();
        string root = Path.Combine(world.Server, FolderName);
        if (!Directory.Exists(root)) return list;
        foreach (string folder in Directory.EnumerateDirectories(root))
            try
            {
                string path = Path.Combine(folder, ListName);
                if (File.Exists(path) && JsonSerializer.Deserialize<Backup>(File.ReadAllText(path)) is { Files: not null } backup) list.Add(backup with { Folder = folder });
            }
            catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException) { }
        return list.OrderByDescending(b => b.Time).ThenByDescending(b => b.Folder, StringComparer.Ordinal).ToList();
    }

    /// <summary>最近一次是不是写到一半断了：清单还是「正在写」，而且有的文件换了、有的没换。</summary>
    public static Backup? Unfinished(World world)
    {
        if (List(world).FirstOrDefault() is not { State: Writing } last) return null;
        int left = ChangedSince(world, last).Count;
        return left > 0 && left < last.Files.Count ? last : null;
    }

    /// <summary>用户说不退，以后不再问。</summary>
    public static void Settle(Backup backup) => Mark(backup, "用户说不退");

    private const string Writing = "正在写";

    private static void Mark(Backup backup, string state)
    {
        try { Put(Path.Combine(backup.Folder, ListName), JsonSerializer.SerializeToUtf8Bytes(backup with { State = state }, Json)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { } // 记不上也没关系，打开时还会看文件本身换全了没有
    }

    /// <summary>那次改完以后又被动过的文件。</summary>
    public static List<string> ChangedSince(World world, Backup backup) => backup.Files.Where(f =>
    {
        string path = PathOf(world, f.Name);
        return (File.Exists(path) ? TextFile.HashOf(File.ReadAllBytes(path)) : null) != f.After;
    }).Select(f => f.Name).ToList();

    /// <summary>退回到那次改之前。退回本身也备份，所以退错了还能再退。</summary>
    public static Backup Undo(World world, Backup backup)
    {
        var files = new Dictionary<string, byte[]?>();
        foreach (var file in backup.Files)
        {
            byte[]? bytes = null;
            if (file.Before != null)
            {
                string path = Path.Combine(backup.Folder, file.Name);
                if (!File.Exists(path) || TextFile.HashOf(bytes = File.ReadAllBytes(path)) != file.Before) throw new UserException($"备份里的 {file.Name} 不见了或者被改过，没有退回。");
            }
            files[file.Name] = bytes;
        }
        return Write(world, $"退回 {backup.Time:MM-dd HH:mm:ss} 的「{backup.Title}」", files);
    }

    private static string PathOf(World world, string name)
    {
        if (World.Normal(name) != name) throw new UserException("文件位置不对：" + name);
        return Path.Combine(world.DropsFolder, name.Replace('/', Path.DirectorySeparatorChar));
    }

    private static Backup Write(World world, string title, Dictionary<string, byte[]?> files)
    {
        var time = DateTime.Now;
        string folder = Path.Combine(world.Server, FolderName, time.ToString("yyyy-MM-dd HH.mm.ss"));
        for (int n = 2; Directory.Exists(folder); n++) folder = Path.Combine(world.Server, FolderName, $"{time:yyyy-MM-dd HH.mm.ss} ({n})");
        Directory.CreateDirectory(folder);

        var before = new Dictionary<string, byte[]?>();
        var entries = new List<BackupFile>();
        foreach (var (name, bytes) in files)
        {
            string path = PathOf(world, name);
            byte[]? old = before[name] = File.Exists(path) ? File.ReadAllBytes(path) : null;
            entries.Add(new BackupFile(name, old == null ? null : TextFile.HashOf(old), bytes == null ? null : TextFile.HashOf(bytes)));
            if (old == null) continue;
            string copy = Path.Combine(folder, name.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.WriteAllBytes(copy, old);
        }
        var backup = new Backup(time, title, entries) { Folder = folder, State = Writing };
        File.WriteAllText(Path.Combine(folder, ListName), JsonSerializer.Serialize(backup, Json));

        var done = new List<string>();
        try
        {
            foreach (var (name, bytes) in files) { done.Add(name); Put(PathOf(world, name), bytes); }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            var stuck = new List<string>();
            foreach (string name in done)
                try { Put(PathOf(world, name), before[name]); }
                catch (Exception again) when (again is IOException or UnauthorizedAccessException) { if (name != done[^1]) stuck.Add(name); }
            if (stuck.Count == 0) Mark(backup, "没写成，换回来了");
            throw new UserException($"{done[^1]} 写不进去：{error.Message}\n" + (stuck.Count == 0 ? "已经写的都换回来了，等于没改。" : $"这几个没换回来，备份在 {folder}：{string.Join("、", stuck)}"));
        }
        Mark(backup, "");
        try { world.Update(files.ToDictionary(f => f.Key, f => f.Value == null ? null : new TextFile(f.Key, f.Value))); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new UserException($"文件已经写好了，改之前的也备份了，只是工具自己没刷新成：{error.Message}\n点「重新读取」就行，不用再改一遍。");
        }
        return backup with { State = "" };
    }

    /// <summary>先写到旁边的临时文件，再一下子换过去，中途断电也不会只剩半个文件。</summary>
    private static void Put(string path, byte[]? bytes)
    {
        if (bytes == null) { File.Delete(path); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string pending = Path.Combine(Path.GetDirectoryName(path)!, "~爆率工具" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllBytes(pending, bytes);
            File.Move(pending, path, true);
        }
        finally { if (File.Exists(pending)) File.Delete(pending); }
    }
}
